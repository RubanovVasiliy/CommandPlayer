using CommandPlayer.Application.Contracts;

namespace CommandPlayer.Infrastructure.Handlers;

public sealed class RightCommandHandler : ICommandHandler
{
    public string Command => "right";
    public Task ExecuteAsync(string command, CancellationToken ct)
    {
        Console.WriteLine("RIGHT");
        return Task.CompletedTask;
    }
}