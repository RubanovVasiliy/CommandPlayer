using CommandPlayer.Application.Contracts;
using CommandPlayer.Domain;
using Microsoft.Extensions.Logging;
using Stateless;
using Stateless.Graph;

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
    private readonly Queue<String> _logLines = new();
    private const int MaxLog = 200;
    private DateTimeOffset _lastExec = DateTimeOffset.MinValue; 

    private bool _emergency = false;
    private bool _safetyDoorOpen = false;
    private bool _cassetteInserted = false;

    public CommandPlayerService(ILogger<CommandPlayerService> log, ICommandsRepository repo, CommandHandlerResolver resolver)
    {
        _log = log; _repo = repo; _resolver = resolver;

        _sm = new StateMachine<PlaybackState, Trigger>(PlaybackState.Idle);
        _sm.OnTransitioned(t => _log.LogInformation("[FSM] {From} -({Trig})-> {To}", t.Source, t.Trigger, t.Destination));

        _sm.Configure(PlaybackState.Idle)
           .Permit(Trigger.Start, PlaybackState.Running)
           .Permit(Trigger.SafetyOn, PlaybackState.Safety)
           .Permit(Trigger.EmergencyOn, PlaybackState.Emergency);

        _sm.Configure(PlaybackState.Running)
           .OnEntryFromAsync(Trigger.Start, async () =>
           {
               var cmds = await _repo.LoadCommandsAsync(default);
               lock (_lock)
               {
                   _lastError = null;
                   _commands = cmds.ToList();
                   _pos = 0;
                   _lastExec = DateTimeOffset.MinValue;
                   AppendLogLocked($"▶ START ({_commands.Count} cmds)");
               }
           })
           .OnEntryFrom(Trigger.Resume, () => { lock (_lock) AppendLogLocked("▶ RESUME"); })
           .Permit(Trigger.Pause,      PlaybackState.Paused)
           .Permit(Trigger.SafetyOn,   PlaybackState.Safety)
           .Permit(Trigger.EmergencyOn,PlaybackState.Emergency)
           .Permit(Trigger.Cancel,     PlaybackState.Resetting)
           .Permit(Trigger.Error,      PlaybackState.Resetting)
           .Permit(Trigger.Completed,  PlaybackState.Resetting);

        _sm.Configure(PlaybackState.Paused)
           .OnEntry(() => { lock (_lock) AppendLogLocked("⏸ PAUSE"); })
           .Permit(Trigger.Resume,     PlaybackState.Running)
           .Permit(Trigger.SafetyOn,   PlaybackState.Safety)
           .Permit(Trigger.EmergencyOn,PlaybackState.Emergency)
           .Permit(Trigger.Cancel,     PlaybackState.Resetting);

        _sm.Configure(PlaybackState.Safety)
           .OnEntry(() =>
           {
               lock (_lock) AppendLogLocked("⚠ safety door is open");
           })
           .Permit(Trigger.SafetyOff,  PlaybackState.Paused)
           .Permit(Trigger.EmergencyOn,PlaybackState.Emergency)
           .Permit(Trigger.Cancel,     PlaybackState.Resetting);

        _sm.Configure(PlaybackState.Emergency)
           .OnEntry(() =>
           {
               lock (_lock)
               {
                   _lastError = "emergency stop";
                   AppendLogLocked("EMERGENCY STOP");
               }
           })
           .Permit(Trigger.EmergencyOff, PlaybackState.Resetting);

        _sm.Configure(PlaybackState.Resetting)
           .OnEntry(() =>
           {
               lock (_lock)
               {
                   AppendLogLocked("↻ RESET QUEUE");
                   _commands.Clear();
                   _pos = 0;
               }
               _sm.Fire(Trigger.ResetDone);
           })
           .Permit(Trigger.ResetDone, PlaybackState.Idle);
    }
    
    public async Task<bool> TryStartAsync()
    {
        var graph = MermaidGraph.Format(_sm.GetInfo());
        Console.WriteLine(graph);
        
        var (ok, reason) = ValidateStart();
        if (!ok)
        {
            lock (_lock) { _lastError = reason; }
            return false;
        }
        if (_sm.State != PlaybackState.Idle) return false;
        await _sm.FireAsync(Trigger.Start);
        return true;
    }

    public bool TryResume()
    {
        var (ok, reason) = ValidateResume();
        if (!ok)
        {
            lock (_lock) { _lastError = reason; }
            return false;
        }
        if (_sm.State == PlaybackState.Paused)
        {
            _sm.Fire(Trigger.Resume);
            return true;
        }
        return false;
    }

    public void Pause()
    {
        if (_sm.State == PlaybackState.Running) _sm.Fire(Trigger.Pause);
    }

    public void Cancel()
    {
        lock (_lock) AppendLogLocked("⏹ CANCEL");
        if (_sm.State == PlaybackState.Emergency)
        {
            // уже в emergency — ждём EmergencyOff или инициируем Reset?
            _sm.Fire(Trigger.Reset); // опционально; можно оставить как есть
        }
        else
        {
            if (_sm.CanFire(Trigger.Cancel)) _sm.Fire(Trigger.Cancel);
        }
    }

    public void UpdateToggles(bool? emergency = null, bool? safetyDoorOpen = null, bool? cassetteInserted = null)
    {
        if (emergency.HasValue && emergency.Value != _emergency)
        {
            _emergency = emergency.Value;
            if (_emergency) _sm.Fire(Trigger.EmergencyOn);
            else            _sm.Fire(Trigger.EmergencyOff);
        }
        if (safetyDoorOpen.HasValue && safetyDoorOpen.Value != _safetyDoorOpen)
        {
            _safetyDoorOpen = safetyDoorOpen.Value;
            if (_safetyDoorOpen) _sm.Fire(Trigger.SafetyOn);
            else                 _sm.Fire(Trigger.SafetyOff);
        }
        if (cassetteInserted.HasValue)
            _cassetteInserted = cassetteInserted.Value;
    }

    private (bool ok, string? reason) ValidateStart()
    {
        if (_emergency)       return (false, "emergency stop");
        if (_safetyDoorOpen)  return (false, "safety door is open");
        if (!_cassetteInserted) return (false, "cassette is not inserted");
        return (true, null);
    }

    private (bool ok, string? reason) ValidateResume()
    {
        if (_emergency)      return (false, "emergency stop");
        if (_safetyDoorOpen) return (false, "safety door is open");
        return (true, null);
    }

    public async Task<TimeSpan> TickAsync(CancellationToken ct)
    {
        if (_sm.State != PlaybackState.Running) return TimeSpan.FromSeconds(1);

        var now = DateTimeOffset.UtcNow;
        if (now - _lastExec < TimeSpan.FromSeconds(1))
            return TimeSpan.FromMilliseconds(100);

        string? cmd; int pos; int total;
        lock (_lock)
        {
            if (_pos >= _commands.Count)
            {
                AppendLogLocked("✓ DONE");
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
                AppendLogLocked($"ERROR: {_lastError}");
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
                AppendLogLocked($"ERROR: {_lastError}");
            }
            _sm.Fire(Trigger.Error);
            return TimeSpan.FromSeconds(1);
        }

        lock (_lock)
        {
            _lastCommand = cmd;
            _pos++;
            _lastExec = DateTimeOffset.UtcNow;
            AppendLogLocked($"→ {cmd}");
        }
        return TimeSpan.FromMilliseconds(100);
    }

    public SnapshotDto GetSnapshot()
    {
        lock (_lock)
        {
            return new SnapshotDto(
                _sm.State.ToString(), _pos, _commands.Count,
                _lastCommand, _lastError, _logLines.ToArray(),
                _emergency, _safetyDoorOpen, _cassetteInserted);
        }
    }

    private void AppendLogLocked(string line)
    {
        _logLines.Enqueue($"{DateTimeOffset.Now:HH:mm:ss} {line}");
        while (_logLines.Count > MaxLog) _logLines.Dequeue();
        _log.LogInformation(line);
    }
}
