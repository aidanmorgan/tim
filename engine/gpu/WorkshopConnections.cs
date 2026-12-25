using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

public enum WorkshopConnectionDomain : uint { Activation = 1, Electrical = 2, Rope = 3, Mechanical = 4 }
public enum WorkshopPortDirection : uint { Input = 1, Output = 2, Bidirectional = 3 }
/// <summary>What an activation port carries (Story 9R.5): an output declares what it emits, an input the strongest signal it admits.
/// A Pulse is one occurrence; a Level is a committed high/low value (the latch's memory, a declared sensor's held contact load). An input that
/// admits a Level also admits a Pulse.</summary>
public enum WorkshopSignalKind : uint { Pulse = 1, Level = 2 }
/// <summary>One declared socket, admitted from the element bundle (<see cref="ElementPortCatalogue"/>). Signal is declared on every
/// activation port and absent (null) on every electrical port; LocalPosition is the declared f32 anchor in the part's local frame
/// (metres), the wire artwork's endpoint.</summary>
public readonly record struct WorkshopPort(PortId Id, PortRole Role, SocketPresentation Presentation, WorkshopConnectionDomain Domain, WorkshopPortDirection Direction,
    WorkshopSignalKind? Signal, Vector3 LocalPosition, RopeAttachmentRole AttachmentRole = RopeAttachmentRole.None, PortPositionBinding? PositionBinding = null,
    CuriousContraptions.Abstractions.PackageBodyIndex Body = default,
    float GuideRadius = 0f,
    Vector3 GuideOffset = default,
    CoordinateReference? Coordinate = null,
    float CoordinatePerRadian = 0f, MechanicalRimDescriptor? MechanicalRim = null, ChoicePredicate? Availability = null)
{
    public bool IsAvailable(WorkshopGenericInstance instance) =>
        Availability is not { } selection || instance.Parameters[selection.Parameter] == selection.Option;
}
public readonly record struct WorkshopConnection(GpuBodyId Source, PortId Output, GpuBodyId Target,
    PortId Input, WorkshopConnectionDomain Domain, float? RopeLength = null);

/// <summary>Immutable authored edges; neither storage nor connection validation executes activation. There is no connection limit
/// (Story 9R.5b).</summary>
public sealed class WorkshopConnections : IReadOnlyList<WorkshopConnection>, IEquatable<WorkshopConnections>
{
    private readonly WorkshopConnection[] _items;
    public static WorkshopConnections Empty { get; } = new();
    public WorkshopConnections(params WorkshopConnection[] items) => _items = (WorkshopConnection[])items.Clone();
    public static WorkshopConnection MeasureRope(ISupplyQueries supply, WorkshopInstances instances, GpuBodyId source, GpuBodyId target, PortId output, PortId input)
    {
        WorkshopGenericInstance Tied(GpuBodyId owner, PortId portId)
        {
            if (instances.SingleOrDefault(p => p.Id == owner) is not WorkshopGenericInstance instance)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.InvalidConnection, "Absent rope endpoint.");
            if (!DeclaredPorts.Current.Has(instance.PartId, portId, WorkshopConnectionDomain.Rope, WorkshopPortDirection.Bidirectional))
                throw new WorkshopEditRejectedException(WorkshopEditRejection.InvalidConnection, "Absent or incompatible rope socket.");
            return instance;
        }
        var link = new WorkshopConnection(source, output, target, input, WorkshopConnectionDomain.Rope,
            Distance(Tied(source, output), output, Tied(target, input), input));
        new WorkshopConnections(link).Validate(supply, instances);
        return link;
    }

    /// <summary>The distance in metres between two sockets as the machine starts. A socket lies on one body of its part, and a jointed
    /// body starts where the compiled scene puts it: at its joint.</summary>
    internal static float Distance(WorkshopGenericInstance source, PortId output, WorkshopGenericInstance target, PortId input)
    {
        static Vector3 Start(WorkshopGenericInstance part, PortId socket)
        {
            var (body, local) = DeclaredPorts.Current.Anchor(part, socket);
            var mechanical = DeclaredPhysics.Of(part.PartId).Mechanical;
            var start = WorkshopPhysicsCompiler.AssembleInitialBodies(new(part.Cell, part.Local, part.Rotation),
                DeclaredPhysics.Parameters(part), mechanical?.Sliders ?? [], mechanical?.Hinges ?? []).Slots[body.Value];
            return start.Position + Vector3.Transform(local, start.Orientation);
        }
        return Vector3.Distance(Start(source, output), Start(target, input));
    }
    public int Count => _items.Length;
    public WorkshopConnection this[int index] => _items[index];
    public IEnumerator<WorkshopConnection> GetEnumerator() => ((IEnumerable<WorkshopConnection>)_items).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public WorkshopConnections With(WorkshopConnection connection) => new([.. _items, connection]);
    public WorkshopConnections Without(GpuBodyId id) => new(_items.Where(link => link.Source != id && link.Target != id).ToArray());
    public WorkshopConnections Without(WorkshopConnection connection) => new(_items.Where(link => link != connection).ToArray());
    public bool HasSource(GpuBodyId id)
    {
        foreach (var link in _items) if (link.Source == id) return true;
        return false;
    }
    public void Validate(ISupplyQueries supply, WorkshopInstances instances)
    {
        ArgumentNullException.ThrowIfNull(instances);
        Validate(id => instances.FirstOrDefault(part => part.Id == id)?.PartId);
        foreach (var link in _items)
        {
            RequireAvailable(instances, link.Source, link.Output);
            RequireAvailable(instances, link.Target, link.Input);
        }
        _ = new WorkshopSignalGraph(instances, this);
        var topology = WorkshopSupplyCompiler.Compile(supply, instances, this, DeclaredPhysics.Of);
        _ = WorkshopSupplyCompiler.StorageBindings(topology);
        _ = WorkshopSupplyCompiler.StandingDrawBindings(topology);
    }

    /// <summary>The connection rules over the parts the construction names: a typed refusal for every inadmissible connection.
    /// The ports are the loaded bundle's declared ports (Story 9A.17). A stored save's pre-validation applies them to its saved
    /// part identities before any instance is constructed.</summary>
    private static void RequireAvailable(WorkshopInstances instances, GpuBodyId owner, PortId socket)
    {
        var instance = (WorkshopGenericInstance)instances.Single(part => part.Id == owner);
        var port = DeclaredPorts.Current.Of(instance.PartId).ToArray().Single(p => p.Id == socket);
        if (!port.IsAvailable(instance))
            throw new WorkshopEditRejectedException(WorkshopEditRejection.InactivePort,
                "Connection names a port inactive in the selected configuration.");
    }

    internal void Validate(Func<GpuBodyId, PartId?> partOf)
    {
        ArgumentNullException.ThrowIfNull(partOf);
        if (_items.Length == 0) return;
        var ports = DeclaredPorts.Current;
        var seen = new HashSet<WorkshopConnection>(16);
        var mechanicalOutputs = new HashSet<(GpuBodyId, CoordinateReference)>();
        var mechanicalInputs = new HashSet<(GpuBodyId, CoordinateReference)>();
        foreach (var link in _items)
        {
            var route = ValidateIdentity(link, seen);
            var source = partOf(link.Source);
            var target = partOf(link.Target);
            if (source is null || target is null ||
                !ports.Has(source.Value, link.Output, link.Domain, route.From) ||
                !ports.Has(target.Value, link.Input, link.Domain, route.To))
                throw new WorkshopEditRejectedException(WorkshopEditRejection.InvalidConnection, "Connection does not own matching declared ports.");
            if (!route.CarriesLength && link.RopeLength is not null)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.InvalidConnection, "Only rope connections carry length.");
            route.Rule(new(ports, source.Value, target.Value, link, mechanicalOutputs, mechanicalInputs));
        }
        _ = RopeTopology.Compile(_items, endpoint =>
            ports.Of(partOf(endpoint.Body)!.Value).ToArray().Single(port => port.Id == endpoint.Socket).AttachmentRole);
    }

    private static ConnectionDomainRoute ValidateIdentity(WorkshopConnection link, HashSet<WorkshopConnection> seen)
    {
        if (link.Source.Value == 0 || link.Target.Value == 0 || !ConnectionDomains.TryGet(link.Domain, out var route) ||
            (link.Source == link.Target && !route.SelfConnects) ||
            string.IsNullOrWhiteSpace(link.Output.Value) || string.IsNullOrWhiteSpace(link.Input.Value) || !seen.Add(link))
            throw new WorkshopEditRejectedException(WorkshopEditRejection.InvalidConnection, "Unsupported or duplicate connection.");
        return route;
    }

    /// <summary>A level output (the latch, a declared contact-load sensor) drives only an input that admits a level (a declared
    /// indicator input), and such an input then follows that one level alone. The rule reads the declared port kinds, never the part
    /// identity.</summary>
    internal static void ValidateActivation(ConnectionCheck check)
    {
        if (check.Ports.Signal(check.Source, check.Link.Output, WorkshopPortDirection.Output) == WorkshopSignalKind.Level &&
            check.Ports.Signal(check.Target, check.Link.Input, WorkshopPortDirection.Input) != WorkshopSignalKind.Level)
            throw new WorkshopEditRejectedException(WorkshopEditRejection.LevelDrivesLevelInputOnly, "A level output connects only to an input that admits a level.");
    }

    internal static void ValidateElectrical(ConnectionCheck check)
    {
        var output = WorkshopSupplyCompiler.Endpoint(DeclaredPhysics.Of(check.Source), check.Link.Output);
        var input = WorkshopSupplyCompiler.Endpoint(DeclaredPhysics.Of(check.Target), check.Link.Input);
        if (output.Terminal != SupplyTerminal.Output || input.Terminal == SupplyTerminal.Output)
            throw new WorkshopEditRejectedException(WorkshopEditRejection.InvalidConnection, "Unsupported electrical endpoint.");
    }

    internal static void ValidateRope(ConnectionCheck check)
    {
        if (check.Link.RopeLength is not { } length || !float.IsFinite(length) || length < .05f || length > 200f)
            throw new WorkshopEditRejectedException(WorkshopEditRejection.InvalidConnection, "Rope length must be between 0.05 and 200 metres.");
    }

    internal static void ValidateMechanical(ConnectionCheck check)
    {
        var output = check.Ports.Of(check.Source).ToArray().Single(port => port.Id == check.Link.Output);
        var input = check.Ports.Of(check.Target).ToArray().Single(port => port.Id == check.Link.Input);
        var sourceCoordinate = MechanicalCoordinate(check.Source, output);
        var targetCoordinate = MechanicalCoordinate(check.Target, input);
        var ratio = output.CoordinatePerRadian / input.CoordinatePerRadian;
        if (!float.IsFinite(ratio) || ratio == 0f)
            throw new WorkshopEditRejectedException(WorkshopEditRejection.InvalidConnection, "Mechanical ratio must be representable, finite and nonzero.");
        if (!check.MechanicalOutputs.Add((check.Link.Source, sourceCoordinate)) || !check.MechanicalInputs.Add((check.Link.Target, targetCoordinate)))
            throw new WorkshopEditRejectedException(WorkshopEditRejection.InvalidConnection, "Duplicate mechanical drive connection to the same coordinate role.");
    }

    internal static CoordinateReference MechanicalCoordinate(PartId part, WorkshopPort port)
    {
        if (port.Coordinate is not { Kind: CoordinateKind.Revolute } coordinate ||
            coordinate.Index < 0 || coordinate.Index >= (DeclaredPhysics.Of(part).Mechanical?.Hinges.Count ?? 0) ||
            !float.IsFinite(port.CoordinatePerRadian) || port.CoordinatePerRadian == 0f)
            throw new WorkshopEditRejectedException(WorkshopEditRejection.InvalidConnection, "Mechanical endpoint requires an existing revolute coordinate and finite nonzero scale.");
        return coordinate;
    }

    /// <summary>How many part ids a feedback refusal names before it counts the remainder.</summary>
    internal const int LoopPartsNamed = 4;
    public bool Equals(WorkshopConnections? other) =>
        other is not null && _items.Length == other._items.Length && _items.SequenceEqual(other._items);
    public override bool Equals(object? obj) => Equals(obj as WorkshopConnections);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var item in _items) hash.Add(item);
        return hash.ToHashCode();
    }
}
