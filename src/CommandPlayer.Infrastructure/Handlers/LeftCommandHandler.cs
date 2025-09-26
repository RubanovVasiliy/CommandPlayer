using CommandPlayer.Application.Contracts;

namespace CommandPlayer.Infrastructure.Handlers;

public sealed class LeftCommandHandler : ICommandHandler
{
    public string Command => "left";

    public async Task ExecuteAsync(string command, CancellationToken ct)
    {
        Console.WriteLine("LEFT");

        await Task.Delay(800, ct);
    }
}