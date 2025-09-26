using CommandPlayer.Application.Contracts;
using CommandPlayer.Domain;
using Microsoft.Extensions.Logging;
using Stateless;

namespace CommandPlayer.Application.Services;

public sealed class CommandPlayerService
{
    private readonly object _lock = new();
    private readonly ILogger<CommandPlayerService> _log;
    private readonly ICommandsRepository _repo;
    private readonly CommandHandlerResolver _resolver;

    private readonly StateMachine<PlaybackState, Trigger> _sm;

    private List<string> _commands = new();
    private int _pos = 0;
    private string? _lastError;
    private string? _lastCommand;
    private readonly Queue<string> _logLines = new();
    private const int MaxLog = 200;
    private DateTimeOffset _lastExec = DateTimeOffset.MinValue;

    public CommandPlayerService(ILogger<CommandPlayerService> log, ICommandsRepository repo, CommandHandlerResolver resolver)
    {
        _log = log; _repo = repo; _resolver = resolver;

        _sm = new StateMachine<PlaybackState, Trigger>(PlaybackState.Idle);
        _sm.OnTransitioned(t => _log.LogInformation("[FSM] {From} -({Trig})-> {To}", t.Source, t.Trigger, t.Destination));

        _sm.Configure(PlaybackState.Idle)
           .Permit(Trigger.Start, PlaybackState.Running);

        _sm.Configure(PlaybackState.Running)
           .OnEntryFromAsync(Trigger.Start, async () =>
           {
               var cmds = await _repo.LoadCommandsAsync(default);
               lock (_lock)
               {
                   _lastError = null; _commands = cmds.ToList(); _pos = 0;
                   _lastExec = DateTimeOffset.MinValue;
                   AppendLogLocked($"▶ START ({_commands.Count} cmds)");
               }
           })
           .OnEntryFrom(Trigger.Resume, () => { lock (_lock) AppendLogLocked("▶ RESUME"); })
           .Permit(Trigger.Pause, PlaybackState.Paused)
           .Permit(Trigger.Cancel, PlaybackState.Idle)
           .Permit(Trigger.Error, PlaybackState.Idle)
           .Permit(Trigger.Completed, PlaybackState.Idle);

        _sm.Configure(PlaybackState.Paused)
           .OnEntry(() => { lock (_lock) AppendLogLocked("⏸ PAUSE"); })
           .Permit(Trigger.Resume, PlaybackState.Running)
           .Permit(Trigger.Cancel, PlaybackState.Idle);
    }

    public Task StartAsync()
        => _sm.State == PlaybackState.Idle ? _sm.FireAsync(Trigger.Start) : Task.CompletedTask;

    public void Pause()  { if (_sm.State == PlaybackState.Running) _sm.Fire(Trigger.Pause); }
    public void Resume() { if (_sm.State == PlaybackState.Paused)  _sm.Fire(Trigger.Resume); }
    public void Cancel()
    {
        lock (_lock) { _lastError = null; _commands.Clear(); _pos = 0; AppendLogLocked("⏹ CANCEL"); }
        if (_sm.State != PlaybackState.Idle) _sm.Fire(Trigger.Cancel);
    }
    
    public async Task<TimeSpan> TickAsync(CancellationToken ct)
    {
        if (_sm.State != PlaybackState.Running) return TimeSpan.FromSeconds(1);

        /*var now = DateTimeOffset.UtcNow;
        if (now - _lastExec < TimeSpan.FromSeconds(1))
            return TimeSpan.FromMilliseconds(100);*/

        string? cmd; int pos; int total;

        lock (_lock)
        {
            if (_pos >= _commands.Count)
            {
                _commands.Clear(); _pos = 0; AppendLogLocked("✓ DONE");
                _sm.Fire(Trigger.Completed);
                return TimeSpan.FromSeconds(1);
            }
            cmd = _commands[_pos]; pos = _pos + 1; total = _commands.Count;
        }

        if (!_resolver.TryGet(cmd!, out var handler))
        {
            lock (_lock)
            {
                _lastError = $"Неизвестная команда '{cmd}' на позиции {pos}/{total}. Отмена.";
                AppendLogLocked($"⛔ ERROR: {_lastError}");
                _commands.Clear(); _pos = 0;
            }
            _sm.Fire(Trigger.Error);
            return TimeSpan.FromSeconds(1);
        }

        try { await handler.ExecuteAsync(cmd!, ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            lock (_lock)
            {
                _lastError = $"Ошибка в '{cmd}': {ex.Message}";
                AppendLogLocked($"⛔ ERROR: {_lastError}");
                _commands.Clear(); _pos = 0;
            }
            _sm.Fire(Trigger.Error);
            return TimeSpan.FromSeconds(100);
        }

        lock (_lock)
        {
            _lastCommand = cmd; _pos++; _lastExec = DateTimeOffset.UtcNow;
            AppendLogLocked($"→ {cmd}");
        }

        return TimeSpan.FromMilliseconds(500);
    }

    public SnapshotDto GetSnapshot()
    {
        lock (_lock)
        {
            return new SnapshotDto(
                _sm.State.ToString(), _pos, _commands.Count, _lastCommand, _lastError, _logLines.ToArray());
        }
    }

    private void AppendLogLocked(string line)
    {
        _logLines.Enqueue($"{DateTimeOffset.Now:HH:mm:ss} {line}");
        while (_logLines.Count > MaxLog) _logLines.Dequeue();
        _log.LogInformation(line);
    }
}
