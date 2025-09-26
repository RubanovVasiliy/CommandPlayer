using CommandPlayer.Application.Contracts;

namespace CommandPlayer.Infrastructure.Handlers;

public sealed class BottomCommandHandler : ICommandHandler
{
    public string Command => "bottom";
    public Task ExecuteAsync(string command, CancellationToken ct)
    {
        Console.WriteLine("BOTTOM");
        return Task.CompletedTask;
    }
}