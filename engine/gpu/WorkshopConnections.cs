using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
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
/// (Story 9R.5b). What may be connected is <see cref="ConnectionAdmission"/>'s question.</summary>
public sealed class WorkshopConnections : IReadOnlyList<WorkshopConnection>, IEquatable<WorkshopConnections>
{
    private readonly WorkshopConnection[] _items;
    public static WorkshopConnections Empty { get; } = new();
    public WorkshopConnections(params WorkshopConnection[] items) => _items = (WorkshopConnection[])items.Clone();

    /// <summary>The rope between two ties as their parts are placed: its length is their distance. It says nothing of whether the rope
    /// fits.</summary>
    public static WorkshopConnection MeasureRope(WorkshopInstances instances, GpuBodyId source, GpuBodyId target, PortId output, PortId input)
    {
        WorkshopGenericInstance Tied(GpuBodyId owner, PortId portId)
        {
            if (instances.SingleOrDefault(p => p.Id == owner) is not WorkshopGenericInstance instance)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.MalformedConnection, "Absent rope endpoint.");
            if (!DeclaredPorts.Current.Has(instance.PartId, portId, WorkshopConnectionDomain.Rope, WorkshopPortDirection.Bidirectional))
                throw new WorkshopEditRejectedException(WorkshopEditRejection.MalformedConnection, "Absent or incompatible rope socket.");
            return instance;
        }
        return new(source, output, target, input, WorkshopConnectionDomain.Rope, Distance(Tied(source, output), output, Tied(target, input), input));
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

    /// <summary>Admits these connections between these parts, outside any puzzle, or refuses the first that does not fit.</summary>
    public void Validate(ISupplyQueries supply, WorkshopInstances instances) => ConnectionAdmission.Require(supply, instances, this, allowed: true);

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
