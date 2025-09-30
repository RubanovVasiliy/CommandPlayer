namespace CommandPlayer.Domain;

public enum Trigger
{
    Start,
    Pause,
    Resume,
    Cancel,
    CommandError,
    Completed,
    EmergencyOn,
    EmergencyOff,
    ResetDone,
    Informed
}