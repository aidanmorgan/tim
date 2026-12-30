using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Gpu;

/// <summary>Why a machine does not take a connection whose sockets fit each other, and what is in the way.</summary>
internal readonly record struct ConnectionObstacle(WorkshopEditRejection Cause, ConnectionFault Fault,
    ImmutableArray<WorkshopConnection> Connections, ImmutableArray<GpuBodyId> Parts);

/// <summary>What a machine's connections of one kind say of one more. It only translates between sockets and the one graph law of its
/// kind.</summary>
internal abstract class ConnectionLaw
{
    /// <summary>Why the connection does not fit; null when it does. Nothing changes.</summary>
    public abstract ConnectionObstacle? Obstacle(ConnectionSocket first, ConnectionSocket second, WorkshopConnection link);
    /// <summary>Why this socket takes no further connection, whatever is at the other end; null while it may take one.</summary>
    public abstract WorkshopEditRejection? Full(ConnectionSocket socket);
    /// <summary>Adds a connection that <see cref="Obstacle"/> admits.</summary>
    public abstract void Add(ConnectionSocket first, ConnectionSocket second, WorkshopConnection link);

    protected static ImmutableArray<GpuBodyId> Owners(IEnumerable<GpuBodyId> parts) => [.. parts.Distinct().OrderBy(part => part.Value)];
}

/// <summary>Power: <see cref="ISupplyAdmission"/> over the parts' own supply graphs and the wires between them.</summary>
internal sealed class SupplyLaw : ConnectionLaw
{
    private readonly ISupplyAdmission _admission;
    private readonly WorkshopInstances _instances;
    private readonly Dictionary<SupplyNodeId, GpuBodyId> _owners;
    private readonly List<(SupplyEdge Edge, WorkshopConnection Wire)> _wires = [];

    public SupplyLaw(ISupplyQueries supply, WorkshopInstances instances)
    {
        _instances = instances;
        var (nodes, edges) = WorkshopSupplyCompiler.Parts(instances, DeclaredPhysics.Of);
        _owners = nodes.ToDictionary(node => node.Id, node => node.Owner);
        _admission = WorkshopSupplyCompiler.Admitted(() =>
        {
            var admission = supply.CreateAdmission(nodes);
            foreach (var edge in edges) admission.Add(edge);
            return admission;
        });
    }

    private SupplyEdge Edge(ConnectionSocket first, ConnectionSocket second) => WorkshopSupplyCompiler.Edge(_instances.Identities,
        first.Part.Id, first.Supply!.Value, second.Part.Id, second.Supply!.Value, DeclaredPhysics.Of(second.Part.PartId));

    public override ConnectionObstacle? Obstacle(ConnectionSocket first, ConnectionSocket second, WorkshopConnection link)
    {
        var edge = Edge(first, second);
        if (_admission.Refusal(edge) is not { } refusal) return null;
        var supplied = refusal.Reason == SupplyTopologyRefusal.InputSupplied;
        return new(WorkshopSupplyCompiler.Rejection(refusal.Reason), supplied ? ConnectionFault.Second : ConnectionFault.Neither,
            [.. _wires.Where(row => row.Edge == edge || supplied && row.Edge.Target == edge.Target).Select(row => row.Wire)],
            Owners(refusal.Nodes.Select(node => _owners[node])));
    }

    public override WorkshopEditRejection? Full(ConnectionSocket socket) =>
        !socket.Gives && _admission.IsSupplied(_instances.Identities[socket.Part.Id].Supply[socket.Supply!.Value.Node].Node)
            ? WorkshopSupplyCompiler.Rejection(SupplyTopologyRefusal.InputSupplied) : null;

    public override void Add(ConnectionSocket first, ConnectionSocket second, WorkshopConnection link)
    {
        var edge = Edge(first, second);
        _admission.Add(edge);
        _wires.Add((edge, link));
    }
}

/// <summary>Signals: <see cref="SignalAdmission"/> over the parts' own signal graphs and the wires between them. Two sockets of one part
/// that are bound to one terminal give one delivery, which a machine may have twice.</summary>
internal sealed class SignalLaw : ConnectionLaw
{
    private readonly SignalAdmission _admission;
    private readonly Dictionary<(GpuBodyId Owner, SignalNodeId Node), int> _slots = [];
    private readonly List<GpuBodyId> _owners = [];
    private readonly List<(SignalTopologyEdge Edge, WorkshopConnection Wire)> _wires = [];

    public SignalLaw(WorkshopInstances instances)
    {
        var nodes = new List<SignalTopologyNode>();
        foreach (var part in instances)
            foreach (var node in DeclaredPhysics.Of(part.PartId).Signal?.Nodes ?? [])
            {
                _slots.Add((part.Id, node.Id), nodes.Count);
                _owners.Add(part.Id);
                nodes.Add(new(nodes.Count, SignalDescriptorRoute.Delays(node)));
            }
        _admission = new(nodes);
        foreach (var part in instances)
        {
            if (DeclaredPhysics.Of(part.PartId).Signal is not { } signal) continue;
            var declared = signal.Nodes.ToDictionary(node => node.Id);
            foreach (var edge in signal.Edges)
                _admission.Add(Edge(part.Id, declared[edge.Source.Node], edge.Source, part.Id, declared[edge.Target.Node], edge.Target));
        }
    }

    private SignalTopologyEdge Edge(GpuBodyId from, SignalNodeDescriptor source, SignalEndpoint output, GpuBodyId to,
        SignalNodeDescriptor target, SignalEndpoint input) => new(_slots[(from, output.Node)], _slots[(to, input.Node)], input.Terminal,
            SignalTerminals.Kind(source, output) == PortSignalKind.Level, SignalTerminals.InputOrdinal(target, input)!.Value);

    private SignalTopologyEdge Edge(ConnectionSocket first, ConnectionSocket second) => Edge(first.Part.Id, first.Signal!.Value.Node,
        first.Signal.Value.Endpoint, second.Part.Id, second.Signal!.Value.Node, second.Signal.Value.Endpoint);

    public override ConnectionObstacle? Obstacle(ConnectionSocket first, ConnectionSocket second, WorkshopConnection link)
    {
        var edge = Edge(first, second);
        if (_admission.Contains(edge) || _admission.Refusal(edge) is not { } refusal) return null;
        var taken = refusal.Reason != SignalTopologyRejection.InstantaneousCycle;
        return new(WorkshopSignalGraph.Rejection(refusal.Reason), taken ? ConnectionFault.Second : ConnectionFault.Neither,
            taken ? [.. _wires.Where(row => (row.Edge.TargetSlot, row.Edge.Input, row.Edge.InputOrdinal) ==
                (edge.TargetSlot, edge.Input, edge.InputOrdinal)).Select(row => row.Wire)] : [],
            Owners(refusal.Slots.Select(slot => _owners[slot])));
    }

    /// <summary>What an input still takes depends on the signal that is offered.</summary>
    public override WorkshopEditRejection? Full(ConnectionSocket socket) => null;

    public override void Add(ConnectionSocket first, ConnectionSocket second, WorkshopConnection link)
    {
        var edge = Edge(first, second);
        if (!_admission.Contains(edge)) _admission.Add(edge);
        _wires.Add((edge, link));
    }
}

/// <summary>Ropes: <see cref="RopeTopology.Admission"/>.</summary>
internal sealed class RopeLaw : ConnectionLaw
{
    private readonly RopeTopology.Admission _admission;

    public RopeLaw(WorkshopInstances instances)
    {
        var parts = instances.ToDictionary(part => part.Id, part => part.PartId);
        _admission = new(endpoint => DeclaredPorts.Current.Attachment(parts[endpoint.Body], endpoint.Socket));
    }

    public override ConnectionObstacle? Obstacle(ConnectionSocket first, ConnectionSocket second, WorkshopConnection link)
    {
        if (_admission.Refusal(link with { Source = first.End.Part, Output = first.End.Socket, Target = second.End.Part, Input = second.End.Socket })
            is not { } refusal) return null;
        var fault = refusal.Full is not { } full ? ConnectionFault.Neither
            : full == new RopeTopology.Endpoint(first.End.Part, first.End.Socket) ? ConnectionFault.First : ConnectionFault.Second;
        return new(refusal.Cause, fault, refusal.Spans, refusal.Parts);
    }

    public override WorkshopEditRejection? Full(ConnectionSocket socket) => _admission.Full(new(socket.End.Part, socket.End.Socket))?.Cause;

    public override void Add(ConnectionSocket first, ConnectionSocket second, WorkshopConnection link) => _admission.Add(link);
}

/// <summary>Turning: each coordinate is driven by one connection, and drives one.</summary>
internal sealed class DriveLaw : ConnectionLaw
{
    private readonly Dictionary<(GpuBodyId, CoordinateReference), WorkshopConnection> _inputs = [];
    private readonly Dictionary<(GpuBodyId, CoordinateReference), WorkshopConnection> _outputs = [];

    private static (GpuBodyId, CoordinateReference) Coordinate(ConnectionSocket socket) => (socket.Part.Id, socket.Port!.Value.Coordinate!.Value);

    public override ConnectionObstacle? Obstacle(ConnectionSocket first, ConnectionSocket second, WorkshopConnection link)
    {
        if (Full(second) is { } driven) return new(driven, ConnectionFault.Second, [_inputs[Coordinate(second)]], [_inputs[Coordinate(second)].Source]);
        if (Full(first) is { } drives) return new(drives, ConnectionFault.First, [_outputs[Coordinate(first)]], [_outputs[Coordinate(first)].Target]);
        return null;
    }

    public override WorkshopEditRejection? Full(ConnectionSocket socket) => socket.Gives
        ? _outputs.ContainsKey(Coordinate(socket)) ? WorkshopEditRejection.DriveOutputTaken : null
        : _inputs.ContainsKey(Coordinate(socket)) ? WorkshopEditRejection.DriveInputTaken : null;

    public override void Add(ConnectionSocket first, ConnectionSocket second, WorkshopConnection link)
    {
        _inputs.Add(Coordinate(second), link);
        _outputs.Add(Coordinate(first), link);
    }
}
