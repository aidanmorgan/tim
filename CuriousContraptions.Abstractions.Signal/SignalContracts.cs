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
    private readonly record struct TerminalRoute(PortDirection Direction, System.Func<SignalDescriptorRoute, SignalNodeDescriptor, PortSignalKind?> Select);

    private static readonly FrozenDictionary<SignalTerminal, TerminalRoute> Routes =
        new Dictionary<SignalTerminal, TerminalRoute>
        {
            [SignalTerminal.Input] = new(PortDirection.Input, static (route, _) => route.Input),
            [SignalTerminal.Set] = new(PortDirection.Input, static (route, _) => Pulse(route.Sets)),
            [SignalTerminal.Reset] = new(PortDirection.Input, static (route, _) => Pulse(route.Resets)),
            [SignalTerminal.Output] = new(PortDirection.Output, static (route, node) => route.OutputWhen(node.DeclaredElapsedSignal())),
            [SignalTerminal.Crossing] = new(PortDirection.Output, static (_, node) => Pulse(node.EmitsCrossing())),
        }.ToFrozenDictionary();

    private static PortSignalKind? Pulse(bool present) => present ? PortSignalKind.Pulse : null;

    public static PortSignalKind? Kind(SignalNodeDescriptor node, SignalTerminal terminal) =>
        Routes.TryGetValue(terminal, out var route) && node is not null && node.TryGetKind(out var kind) &&
        SignalDescriptorRoute.TryGet(kind, out var descriptor) ? route.Select(descriptor, node) : null;

    /// <summary>The kind of one endpoint; null when its node has no such terminal, or it names an input its node does not declare, or
    /// leaves out the name of one of several.</summary>
    public static PortSignalKind? Kind(SignalNodeDescriptor node, SignalEndpoint endpoint) =>
        InputOrdinal(node, endpoint) is null ? null : Kind(node, endpoint.Terminal);

    /// <summary>The position of the declared input an endpoint names, 0 for an endpoint of a node that names no inputs; null when the
    /// endpoint and its node disagree.</summary>
    public static int? InputOrdinal(SignalNodeDescriptor node, SignalEndpoint endpoint)
    {
        if (endpoint.Terminal != SignalTerminal.Input || node is not SignalBooleanDescriptor boolean) return endpoint.Input is null ? 0 : null;
        if (endpoint.Input is not { } input || boolean.Inputs is null) return null;
        for (var i = 0; i < boolean.Inputs.Count; i++) if (boolean.Inputs[i] == input) return i;
        return null;
    }

    public static PortDirection? Direction(SignalTerminal terminal) =>
        Routes.TryGetValue(terminal, out var route) ? route.Direction : null;

    public static bool CanConnect(SignalNodeDescriptor source, SignalEndpoint output,
        SignalNodeDescriptor target, SignalEndpoint input)
    {
        var sourceKind = Kind(source, output);
        var targetKind = Kind(target, input);
        return Direction(output.Terminal) == PortDirection.Output && Direction(input.Terminal) == PortDirection.Input &&
            sourceKind is not null && targetKind is not null &&
            (sourceKind == targetKind || sourceKind == PortSignalKind.Pulse && target.Kind == SignalNodeKind.Indicator);
    }
}
