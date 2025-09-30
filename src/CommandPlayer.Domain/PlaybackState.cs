namespace CommandPlayer.Domain;

public enum PlaybackState
{
    Idle,
    Running,
    Paused,   
    Emergency,
    Error,     
    Resetting
}