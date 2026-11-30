using System.Collections.Generic;
using System.Collections.Frozen;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Abstractions.Signal;

public interface ISignalElement : IPuzzleElementDeclaration
{
    IReadOnlyList<SignalNodeDescriptor> SignalNodes { get; }
    IReadOnlyList<SignalEdge> SignalEdges { get; }
    IReadOnlyList<SignalPortBinding> SignalPorts { get; }
}

public static class SignalTerminals
{
    private readonly record struct TerminalRoute(PortDirection Direction, System.Func<SignalDescriptorRoute, TimerElapsedSignal, PortSignalKind?> Select);

    private static readonly FrozenDictionary<SignalTerminal, TerminalRoute> Routes =
        new Dictionary<SignalTerminal, TerminalRoute>
        {
            [SignalTerminal.Input] = new(PortDirection.Input, static (route, _) => route.Input),
            [SignalTerminal.Set] = new(PortDirection.Input, SetOrReset),
            [SignalTerminal.Reset] = new(PortDirection.Input, SetOrReset),
            [SignalTerminal.Output] = new(PortDirection.Output, static (route, elapsed) => route.OutputWhen(elapsed)),
        }.ToFrozenDictionary();

    private static PortSignalKind? SetOrReset(SignalDescriptorRoute route, TimerElapsedSignal _) =>
        route.SetReset ? PortSignalKind.Pulse : null;

    public static PortSignalKind? Kind(SignalNodeDescriptor node, SignalTerminal terminal) =>
        Routes.TryGetValue(terminal, out var route) && node is not null && node.TryGetKind(out var kind) &&
        SignalDescriptorRoute.TryGet(kind, out var descriptor) ? route.Select(descriptor, node.DeclaredElapsedSignal()) : null;

    public static PortDirection? Direction(SignalTerminal terminal) =>
        Routes.TryGetValue(terminal, out var route) ? route.Direction : null;

    public static bool CanConnect(SignalNodeDescriptor source, SignalEndpoint output,
        SignalNodeDescriptor target, SignalEndpoint input)
    {
        var sourceKind = Kind(source, output.Terminal);
        var targetKind = Kind(target, input.Terminal);
        return Direction(output.Terminal) == PortDirection.Output && Direction(input.Terminal) == PortDirection.Input &&
            sourceKind is not null && targetKind is not null &&
            (sourceKind == targetKind || sourceKind == PortSignalKind.Pulse && target.Kind == SignalNodeKind.Indicator);
    }
}
