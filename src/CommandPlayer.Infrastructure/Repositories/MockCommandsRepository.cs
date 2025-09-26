using CommandPlayer.Application.Contracts;

namespace CommandPlayer.Infrastructure.Repositories;

public sealed class MockCommandsRepository : ICommandsRepository
{
    private static readonly string[] Valid = ["right","left","top","bottom"];
    private static readonly string[] InvalidPool = ["noop","foo","bar","???","skip"];

    public Task<IReadOnlyList<string>> LoadCommandsAsync(CancellationToken ct)
    {
        var rnd = Random.Shared;
        var n = rnd.Next(10, 16);
        var list = new List<string>(n);
        for (int i = 0; i < n; i++)
        {
            var invalid = rnd.NextDouble() < 0.02;
            list.Add(invalid ? InvalidPool[rnd.Next(InvalidPool.Length)]
                : Valid[rnd.Next(Valid.Length)]);
        }
        return Task.FromResult<IReadOnlyList<string>>(list);
    }
}