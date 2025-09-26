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
   
}
