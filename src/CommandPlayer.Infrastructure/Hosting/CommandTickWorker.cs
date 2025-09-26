using CommandPlayer.Application.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CommandPlayer.Infrastructure.Hosting;

public sealed class CommandTickWorker(CommandPlayerService svc, ILogger<CommandTickWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        log.LogInformation("Tick worker started");
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var delay = await svc.TickAsync(stoppingToken);
                await Task.Delay(delay, stoppingToken);
               // Console.WriteLine($"{DateTime.UtcNow:O} {delay}");
            }
        }
        catch (OperationCanceledException) { }

        log.LogInformation("Tick worker stopped");
    }
}