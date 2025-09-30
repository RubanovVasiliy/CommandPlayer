namespace CommandPlayer.Application.Contracts;

public sealed record SnapshotDto(
    string State, int Position, int Total,
    string? LastCommand, string? LastError, string[] Log,
    bool EmergencyButton, bool SafetyDoorOpen, bool CassetteInserted, bool SerialPortError,
    int Sensor1, int Sensor2, int Sensor3,
    bool EmergencyAggregate, string[] ActiveErrors,
    string[] Warnings
);