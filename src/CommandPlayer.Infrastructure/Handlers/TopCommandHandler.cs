
using CommandPlayer.Application.Contracts;

namespace CommandPlayer.Infrastructure.Handlers;

public sealed class TopCommandHandler : ICommandHandler
{
    public string Command => "top";
    public Task ExecuteAsync(string command, CancellationToken ct)
    {
        Console.WriteLine($"TOP: {DateTimeOffset.Now:O}");
        return Task.CompletedTask;
    }
}