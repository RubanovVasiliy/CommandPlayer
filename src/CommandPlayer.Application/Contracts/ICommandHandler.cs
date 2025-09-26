namespace CommandPlayer.Application.Contracts;

public interface ICommandHandler
{
    string Command { get; }                 
    Task ExecuteAsync(string command, CancellationToken ct);
}