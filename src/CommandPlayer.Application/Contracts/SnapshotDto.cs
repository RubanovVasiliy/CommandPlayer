namespace CommandPlayer.Application.Contracts;

public sealed record SnapshotDto(
    string State, 
    int Position,
    int Total,
    string? LastCommand,
    string? LastError, 
    string[] Log,
    bool Emergency,
    bool SafetyDoorOpen,
    bool CassetteInserted
);