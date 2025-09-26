namespace CommandPlayer.Domain;

public enum PlaybackState
{
    Idle,
    Running,
    Paused,
    Safety,   
    Emergency,
    Resetting
}