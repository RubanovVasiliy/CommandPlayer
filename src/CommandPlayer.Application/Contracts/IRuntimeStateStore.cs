namespace CommandPlayer.Application.Contracts;

public interface IRuntimeStateStore
{
    event Action<PlantStateSnapshot>? Changed;

    PlantStateSnapshot Get();

    PlantStateSnapshot Update(
        bool? emergencyButton = null,
        bool? safetyDoorOpen = null,
        bool? cassetteInserted = null,
        bool? pausedRequested = null,
        bool? serialPortError = null,
        int? sensor1 = null,
        int? sensor2 = null,
        int? sensor3 = null);
}

public sealed record PlantStateSnapshot(
    bool EmergencyButton,
    bool SafetyDoorOpen,
    bool CassetteInserted,
    bool PausedRequested,
    bool SerialPortError,
    int Sensor1,    
    int Sensor2,    
    int Sensor3,    
    DateTimeOffset UpdatedAt
);