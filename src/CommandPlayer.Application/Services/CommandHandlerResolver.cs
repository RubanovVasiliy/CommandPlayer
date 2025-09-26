using CommandPlayer.Application.Contracts;

namespace CommandPlayer.Application.Services;

public sealed class CommandHandlerResolver
{
    private readonly Dictionary<string, ICommandHandler> _map;

    public CommandHandlerResolver(IEnumerable<ICommandHandler> handlers)
        => _map = handlers.ToDictionary(h => h.Command, StringComparer.OrdinalIgnoreCase);

    public bool TryGet(string cmd, out ICommandHandler handler) => _map.TryGetValue(cmd, out handler);
}