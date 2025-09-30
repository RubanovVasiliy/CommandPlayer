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
    private readonly IRuntimeStateStore _store;

    private PlantStateSnapshot _plant;
    private readonly StateMachine<PlaybackState, Trigger> _sm;

    private List<string> _commands = new();
    private int _pos = 0;

    private string? _lastError;
    private string? _lastWarning;
    private string? _lastCommand;

    private readonly Queue<string> _logLines = new();
    private const int MaxLog = 200;
    private DateTimeOffset _lastExec = DateTimeOffset.MinValue;

    public CommandPlayerService(
        ILogger<CommandPlayerService> log,
        ICommandsRepository repo,
        CommandHandlerResolver resolver,
        IRuntimeStateStore store)
    {
        _log = log; _repo = repo; _resolver = resolver; _store = store;

        _plant = _store.Get();
        _store.Changed += OnPlantChanged;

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
                   _lastError = null; _lastWarning = null;
                   _commands = cmds.ToList();
                   _pos = 0; _lastExec = DateTimeOffset.MinValue;
                   AppendLogLocked($"▶ START ({_commands.Count} cmds)");
               }
               if (HasPauseReasons(_plant, out _)) _sm.Fire(Trigger.Pause);
               if (AggregatedEmergency(_plant, fsmIsError:false).aggregateByInputs)
                   _sm.Fire(Trigger.EmergencyOn);
           })
           .OnEntryFrom(Trigger.Resume, () => { lock (_lock) AppendLogLocked("▶ RESUME"); })
           .Permit(Trigger.Pause,        PlaybackState.Paused)
           .Permit(Trigger.Cancel,       PlaybackState.Resetting)
           .Permit(Trigger.Completed,    PlaybackState.Resetting)
           .Permit(Trigger.CommandError, PlaybackState.Error)
           .Permit(Trigger.EmergencyOn,  PlaybackState.Emergency);

        _sm.Configure(PlaybackState.Paused)
           .OnEntry(() => { lock (_lock) AppendLogLocked("⏸ PAUSE"); })
           .Permit(Trigger.Resume,       PlaybackState.Running)
           .Permit(Trigger.Cancel,       PlaybackState.Resetting)
           .Permit(Trigger.EmergencyOn,  PlaybackState.Emergency);

        _sm.Configure(PlaybackState.Emergency)
           .OnEntry(() =>
           {
               lock (_lock) { _lastError = "emergency stop"; AppendLogLocked("⛔ EMERGENCY STOP"); }
           })
           .Permit(Trigger.EmergencyOff, PlaybackState.Resetting);

        _sm.Configure(PlaybackState.Error)
           .OnEntry(() => { lock (_lock) AppendLogLocked("❗ COMMAND ERROR — waiting for informed"); })
           .Permit(Trigger.Informed,     PlaybackState.Resetting);

        _sm.Configure(PlaybackState.Resetting)
            .OnEntry(() =>
            {
                lock (_lock)
                {
                    AppendLogLocked("↻ RESET QUEUE");
                    _commands.Clear();
                    _pos = 0;
                    _lastCommand = null;
                    _lastError = null;
                    _lastWarning = null;
                }

                _store.Update(pausedRequested: false);

                _sm.Fire(Trigger.ResetDone);
            })
            .Permit(Trigger.ResetDone, PlaybackState.Idle);
    }

    private void OnPlantChanged(PlantStateSnapshot snap)
    {
        var prev = _plant;
        _plant = snap;

        if (_sm.State == PlaybackState.Idle) return;

        bool aggEmergency = snap.EmergencyButton || snap.SerialPortError;

        if (_sm.State == PlaybackState.Emergency)
        {
            if (!aggEmergency && _sm.CanFire(Trigger.EmergencyOff))
                _sm.Fire(Trigger.EmergencyOff);
            return;
        }
        else
        {
            if (aggEmergency && _sm.CanFire(Trigger.EmergencyOn))
            {
                _sm.Fire(Trigger.EmergencyOn);
                return;
            }
        }

        if (_sm.State == PlaybackState.Running)
        {
            if (HasPauseReasons(snap, out var warnings))
            {
                if (snap.PausedRequested && !prev.SafetyDoorOpen && snap.SafetyDoorOpen)
                {
                    lock (_lock) { _lastWarning = "pause was requested, then safety door opened"; AppendLogLocked("⚠ " + _lastWarning); }
                }
                _sm.Fire(Trigger.Pause);
                return;
            }
        }
    }

    public async Task<bool> TryStartAsync()
    {
        string graph = MermaidGraph.Format(_sm.GetInfo());
        Console.WriteLine(graph);
        
        var (ok, reason) = ValidateStart();
        if (!ok) { lock (_lock) _lastError = reason; return false; }
        if (_sm.State != PlaybackState.Idle) return false;
        await _sm.FireAsync(Trigger.Start);
        return true;
    }

    public bool TryResume()
    {
        _store.Update(pausedRequested: false);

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
        _store.Update(pausedRequested: true);
        if (_sm.State == PlaybackState.Running) _sm.Fire(Trigger.Pause);
    }

    public void Cancel()
    {
        lock (_lock) AppendLogLocked("⏹ CANCEL");
        if (_sm.CanFire(Trigger.Cancel)) _sm.Fire(Trigger.Cancel);
    }

    public void AcknowledgeError()
    {
        if (_sm.State == PlaybackState.Error) _sm.Fire(Trigger.Informed);
    }

    private (bool ok, string? reason) ValidateStart()
    {
        var p = _store.Get();
        if (p.EmergencyButton || p.SerialPortError) return (false, "emergency stop");
        if (p.SafetyDoorOpen) return (false, "safety door is open");
        if (!p.CassetteInserted) return (false, "cassette is not inserted");
        return (true, null);
    }

    private (bool ok, string? reason) ValidateResume()
    {
        var p = _store.Get();
        if (p.EmergencyButton || p.SerialPortError) return (false, "emergency stop");
        if (HasPauseReasons(p, out var msgs)) return (false, string.Join("; ", msgs));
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
            if (_pos >= _commands.Count) { AppendLogLocked("✓ DONE"); _sm.Fire(Trigger.Completed); return TimeSpan.FromSeconds(1); }
            cmd = _commands[_pos]; pos = _pos + 1; total = _commands.Count;
        }

        if (!_resolver.TryGet(cmd!, out var handler))
        {
            lock (_lock) { _lastError = $"Unknown command '{cmd}' at {pos}/{total}."; AppendLogLocked($"⛔ ERROR: {_lastError}"); }
            _sm.Fire(Trigger.CommandError);
            return TimeSpan.FromSeconds(1);
        }

        try { await handler.ExecuteAsync(cmd!, ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            lock (_lock) { _lastError = $"Handler error '{cmd}': {ex.Message}"; AppendLogLocked($"⛔ ERROR: {_lastError}"); }
            _sm.Fire(Trigger.CommandError);
            return TimeSpan.FromSeconds(1);
        }

        lock (_lock)
        {
            _lastCommand = cmd; _pos++; _lastExec = DateTimeOffset.UtcNow;
            AppendLogLocked($"→ {cmd}");
        }
        return TimeSpan.FromMilliseconds(100);
    }

    public SnapshotDto GetSnapshot()
    {
        lock (_lock)
        {
            var p = _store.Get();

            var errors = new List<string>();
            if (p.EmergencyButton) errors.Add("emergency button");
            if (p.SerialPortError) errors.Add("serial port error");
            if (_sm.State == PlaybackState.Error) errors.Add(_lastError ?? "command error");

            var warns = new List<string>();
            if (HasPauseReasons(p, out var w2)) warns.AddRange(w2);
            if (!string.IsNullOrEmpty(_lastWarning)) warns.Add(_lastWarning!);

            var emerg = errors.Count > 0; 

            return new SnapshotDto(
                _sm.State.ToString(), _pos, _commands.Count,
                _lastCommand, _lastError, _logLines.ToArray(),
                p.EmergencyButton, p.SafetyDoorOpen, p.CassetteInserted, p.SerialPortError,
                p.Sensor1, p.Sensor2, p.Sensor3,
                emerg, errors.ToArray(),
                warns.ToArray()
            );
        }
    }

    private static bool HasPauseReasons(PlantStateSnapshot p, out List<string> reasons)
    {
        reasons = new List<string>();
        if (p.PausedRequested) reasons.Add("paused by user");
        if (p.SafetyDoorOpen) reasons.Add("safety door is open");
        if (p.Sensor1 <= 4) reasons.Add($"sensor1={p.Sensor1} (≤4)");
        if (p.Sensor2 <= 3) reasons.Add($"sensor2={p.Sensor2} (≤3)");
        if (p.Sensor3 <= 2) reasons.Add($"sensor3={p.Sensor3} (≤2)");
        return reasons.Count > 0;
    }

    private static (bool aggregateByInputs, bool aggregateAll) AggregatedEmergency(PlantStateSnapshot p, bool fsmIsError)
    {
        var byInputs = p.EmergencyButton || p.SerialPortError;
        var all = byInputs || fsmIsError;
        return (byInputs, all);
    }

    private void AppendLogLocked(string line)
    {
        _logLines.Enqueue($"{DateTimeOffset.Now:HH:mm:ss} {line}");
        while (_logLines.Count > MaxLog) _logLines.Dequeue();
        _log.LogInformation(line);
    }
}
