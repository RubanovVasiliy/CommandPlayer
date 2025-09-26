using CommandPlayer.Application.Contracts;
using CommandPlayer.Application.Services;
using Microsoft.Extensions.Logging.Abstractions;

file sealed class MockRepoOk : ICommandsRepository
{
    public Task<IReadOnlyList<string>> LoadCommandsAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<string>>(["left", "top", "right"]);
}
file sealed class MockRepoBad : ICommandsRepository
{
    public Task<IReadOnlyList<string>> LoadCommandsAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<string>>(["left", "???", "right"]);
}
file sealed class OkHandler : ICommandHandler { public string Command => "left"; public Task ExecuteAsync(string c, CancellationToken ct)=>Task.CompletedTask; }
file sealed class TopHandler : ICommandHandler { public string Command => "top"; public Task ExecuteAsync(string c, CancellationToken ct)=>Task.CompletedTask; }
file sealed class RightHandler : ICommandHandler { public string Command => "right"; public Task ExecuteAsync(string c, CancellationToken ct)=>Task.CompletedTask; }

public class CommandPlayerServiceTests
{
    [Fact]
    public async Task Start_Run_Complete()
    {
        var svc = new CommandPlayerService(
            NullLogger<CommandPlayerService>.Instance,
            new MockRepoOk(),
            new CommandHandlerResolver([new OkHandler(), new TopHandler(), new RightHandler()])
        );

        await svc.StartAsync();
        // имитация 4 тиков с шагом >=1с
        await svc.TickAsync(default);
        await Task.Delay(1000);
        await svc.TickAsync(default);
        await Task.Delay(1000);
        await svc.TickAsync(default);
        await Task.Delay(1000);
        await svc.TickAsync(default);

        var snap = svc.GetSnapshot();
        Assert.Equal("Idle", snap.State); // Completed -> Idle
        Assert.Equal(0, snap.Total); // очищено
    }

    [Fact]
    public async Task Unknown_Command_Triggers_Error()
    {
        var svc = new CommandPlayerService(
            NullLogger<CommandPlayerService>.Instance,
            new MockRepoBad(),
            new CommandHandlerResolver([new OkHandler(), new TopHandler(), new RightHandler()])
        );

        await svc.StartAsync();
        await svc.TickAsync(CancellationToken.None);
        await Task.Delay(1000);
        await svc.TickAsync(CancellationToken.None); // вторая команда "???": ошибка и Idle
        var snap = svc.GetSnapshot();
        Assert.Equal("Idle", snap.State);
        Assert.Contains("Неизвестная команда", snap.LastError ?? "");
    }
}
