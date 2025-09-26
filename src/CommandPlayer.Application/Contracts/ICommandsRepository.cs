namespace CommandPlayer.Application.Contracts;

public interface ICommandsRepository
{
    Task<IReadOnlyList<string>> LoadCommandsAsync(CancellationToken ct);
}