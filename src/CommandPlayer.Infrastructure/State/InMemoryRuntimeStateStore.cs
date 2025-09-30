using CommandPlayer.Application.Contracts;

namespace CommandPlayer.Infrastructure.State;

public sealed class InMemoryRuntimeStateStore : IRuntimeStateStore
{
    private readonly object _lock = new();

    private bool _emergencyButton;
    private bool _safetyDoorOpen;
    private bool _cassetteInserted;
    private bool _pausedRequested;
    private bool _serialPortError;

    private int _s1 = 5, _s2 = 5, _s3 = 5;

    public event Action<PlantStateSnapshot>? Changed;

    public PlantStateSnapshot Get()
    {
        lock (_lock) return Build();
    }

    public PlantStateSnapshot Update(
        bool? emergencyButton = null,
        bool? safetyDoorOpen = null,
        bool? cassetteInserted = null,
        bool? pausedRequested = null,
        bool? serialPortError = null,
        int? sensor1 = null,
        int? sensor2 = null,
        int? sensor3 = null)
    {
        PlantStateSnapshot snap;
        lock (_lock)
        {
            if (emergencyButton.HasValue)  _emergencyButton  = emergencyButton.Value;
            if (safetyDoorOpen.HasValue)   _safetyDoorOpen   = safetyDoorOpen.Value;
            if (cassetteInserted.HasValue) _cassetteInserted = cassetteInserted.Value;
            if (pausedRequested.HasValue)  _pausedRequested  = pausedRequested.Value;
            if (serialPortError.HasValue)  _serialPortError  = serialPortError.Value;

            if (sensor1.HasValue) _s1 = sensor1.Value;
            if (sensor2.HasValue) _s2 = sensor2.Value;
            if (sensor3.HasValue) _s3 = sensor3.Value;

            snap = Build();
        }
        Changed?.Invoke(snap);
        return snap;
    }

    private PlantStateSnapshot Build() => new(
        _emergencyButton, _safetyDoorOpen, _cassetteInserted, _pausedRequested, _serialPortError,
        _s1, _s2, _s3, DateTimeOffset.UtcNow
    );
}