using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Bundle;

namespace CuriousContraptions.Gpu;

/// <summary>Why a port declaration, or a question about one, is refused (Story 9A.17). Closed set; the message names the element
/// and the port.</summary>
public enum ElementPortRejection : uint
{
    /// <summary>The element is not in the loaded bundle.</summary>
    UnknownElement = 1,
    /// <summary>Two declarations name the same element.</summary>
    DuplicateElement = 2,
    /// <summary>One element declares the same port twice.</summary>
    DuplicateSocket = 3,
    /// <summary>The port has no identity or names an undefined role.</summary>
    UndefinedSocket = 4,
    /// <summary>The engine connects only the Signal (activation), Electrical, Rope and Mechanical domains.</summary>
    UnsupportedDomain = 5,
    /// <summary>A port is an input, an output, or bidirectional; the engine connects only supported directions per domain.</summary>
    UnsupportedDirection = 6,
    /// <summary>The declared domain or direction is not the role's own (an activation output is Signal and Output, and so on).</summary>
    SocketDisagrees = 7,
    /// <summary>A Signal port without a defined signal kind, or an Electrical or Rope port with one.</summary>
    SignalKindDisagrees = 8,
    /// <summary>The anchor position is not finite.</summary>
    NonFinitePosition = 9,
    /// <summary>The element does not declare the port asked about.</summary>
    UndeclaredSocket = 10,
    /// <summary>A declared parameter, radius, or coordinate is out of range.</summary>
    OutOfRange = 11,
}

/// <summary>A refused port declaration or port question. The registry reports a refused declaration as an invalid bundle, with this
/// exception as its cause, so start-up stops as for any other invalid bundle.</summary>
public sealed class ElementPortRejectedException : Exception
{
    public ElementPortRejection Reason { get; }
    public ElementPortRejectedException(ElementPortRejection reason, string message) : base(message) => Reason = reason;
}

/// <summary>Every loaded element's declared ports, in declaration (drawer) order, read only from the element bundle's
/// <see cref="PortDescriptor"/> lists (Story 9A.17). It is immutable and has no other source: there is no per-element table and
/// no default port set.</summary>
public sealed class ElementPortCatalogue : IEquatable<ElementPortCatalogue>
{
    private readonly ImmutableSortedDictionary<PartId, ImmutableArray<WorkshopPort>> _ports;

    private ElementPortCatalogue(ImmutableSortedDictionary<PartId, ImmutableArray<WorkshopPort>> ports) => _ports = ports;

    /// <summary>The ports of every delivered element in these bundle entries (an undelivered element is never admitted).</summary>
    public static ElementPortCatalogue FromBundle(IEnumerable<BundleEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return Declare(entries.Select(entry => (Element: new PartId(entry.Metadata.Id), entry.Ports)));
    }

    /// <summary>Admits each element's declared ports, or refuses the whole set naming the first invalid port.</summary>
    public static ElementPortCatalogue Declare(IEnumerable<(PartId Element, IReadOnlyList<PortDescriptor> Ports)> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        var ports = ImmutableSortedDictionary.CreateBuilder<PartId, ImmutableArray<WorkshopPort>>();
        foreach (var (element, declared) in elements)
        {
            ArgumentNullException.ThrowIfNull(declared);
            if (ports.ContainsKey(element))
                throw new ElementPortRejectedException(ElementPortRejection.DuplicateElement, $"The element '{element}' declares its ports twice.");
            var admitted = ImmutableArray.CreateBuilder<WorkshopPort>(declared.Count);
            for (var i = 0; i < declared.Count; i++)
            {
                var port = Admit(element, i, declared[i]);
                if (admitted.Any(previous => previous.Id == port.Id))
                    throw Refused(ElementPortRejection.DuplicateSocket, element, i, $"declares {port.Id} more than once");
                admitted.Add(port);
            }
            ports.Add(element, admitted.MoveToImmutable());
        }
        return new(ports.ToImmutable());
    }

    /// <summary>Returns a new catalogue containing these ports plus the additional declarations.</summary>
    public ElementPortCatalogue Extend(IEnumerable<(PartId Element, IReadOnlyList<PortDescriptor> Ports)> additional)
    {
        ArgumentNullException.ThrowIfNull(additional);
        var builder = _ports.ToBuilder();
        foreach (var (element, declared) in additional)
        {
            ArgumentNullException.ThrowIfNull(declared);
            if (builder.ContainsKey(element))
                throw new ElementPortRejectedException(ElementPortRejection.DuplicateElement, $"The element '{element}' declares its ports twice.");
            var admitted = ImmutableArray.CreateBuilder<WorkshopPort>(declared.Count);
            for (var i = 0; i < declared.Count; i++)
            {
                var port = Admit(element, i, declared[i]);
                if (admitted.Any(previous => previous.Id == port.Id))
                    throw Refused(ElementPortRejection.DuplicateSocket, element, i, $"declares {port.Id} more than once");
                admitted.Add(port);
            }
            builder.Add(element, admitted.MoveToImmutable());
        }
        return new(builder.ToImmutable());
    }

    /// <summary>The engine's typed port for one declaration: validates port identity, role, domain, direction, and signal kind.</summary>
    private static WorkshopPort Admit(PartId element, int index, PortDescriptor port)
    {
        if (string.IsNullOrWhiteSpace(port.Id.Value))
            throw Refused(ElementPortRejection.UndefinedSocket, element, index, "A port needs an identity.");
        if (!ClosedSet.IsDefined(port.Role))
            throw Refused(ElementPortRejection.UndefinedSocket, element, index, $"names the undefined role {(uint)port.Role}");
        if (string.IsNullOrWhiteSpace(port.Presentation.Label))
            throw Refused(ElementPortRejection.UndefinedSocket, element, index, "declares missing or undefined socket presentation");
        if (!ConnectionDomains.TryGetDeclared(port.Domain, out var domain))
            throw Refused(ElementPortRejection.UnsupportedDomain, element, index, $"declares the domain {port.Domain}, which the engine does not connect");
        if (!WorkshopPortDirections.TryGetDeclared(port.Direction, out var direction))
            throw Refused(ElementPortRejection.UnsupportedDirection, element, index, $"declares the direction {port.Direction}, which the engine does not connect");
        ValidateRole(element, index, port);
        var signal = SignalKind(element, index, port);
        if (!float.IsFinite(port.LocalPosition.X) || !float.IsFinite(port.LocalPosition.Y) || !float.IsFinite(port.LocalPosition.Z))
            throw Refused(ElementPortRejection.NonFinitePosition, element, index, "declares a non-finite anchor");
        ValidateAttachment(element, index, port);
        ValidateMechanical(element, index, port);
        return new(port.Id, port.Role, port.Presentation, domain, direction, signal, port.LocalPosition, port.AttachmentRole, port.Body,
            port.GuideRadius, port.GuideOffset, port.GuideGroove, port.Coordinate, port.CoordinatePerRadian, port.MechanicalRim, port.Availability);
    }

    /// <summary>A mechanical port declares its revolute coordinate, a finite nonzero ratio and optionally a rim; no other port does.</summary>
    private static void ValidateMechanical(PartId element, int index, PortDescriptor port)
    {
        var coordinate = SimulationDomains.CarriesCoordinate(port.Domain);
        if (port.MechanicalRim is { } rim)
        {
            if (!coordinate)
                throw Refused(ElementPortRejection.OutOfRange, element, index, "Rim belongs to a mechanical port.");
            rim.Validate();
        }
        if (coordinate)
        {
            if (port.Coordinate is not { Kind: CoordinateKind.Revolute, Index: >= 0 })
                throw Refused(ElementPortRejection.OutOfRange, element, index, "declares no coordinate reference or an unsupported coordinate kind");
            if (!float.IsFinite(port.CoordinatePerRadian) || port.CoordinatePerRadian == 0f)
                throw Refused(ElementPortRejection.OutOfRange, element, index, "declares a non-finite or zero coordinate-per-radian ratio");
        }
        else
        {
            if (port.Coordinate is not null)
                throw Refused(ElementPortRejection.OutOfRange, element, index, "declares a coordinate reference on a non-mechanical port");
            if (port.CoordinatePerRadian != 0f)
                throw Refused(ElementPortRejection.OutOfRange, element, index, "declares coordinate-per-radian on a non-mechanical port");
        }
    }

    /// <summary>A port's signal kind: declared, and defined, exactly on a domain whose ports carry one.</summary>
    private static WorkshopSignalKind? SignalKind(PartId element, int index, PortDescriptor port)
    {
        var carries = SimulationDomains.CarriesSignalKind(port.Domain);
        if (!carries && port.Signal is null) return null;
        if (carries && port.Signal is { } declared && WorkshopSignalKinds.TryGetDeclared(declared, out var kind)) return kind;
        throw Refused(ElementPortRejection.SignalKindDisagrees, element, index, $"declares the signal kind '{port.Signal}' on a {port.Domain} port");
    }

    private static void ValidateRole(PartId element, int index, PortDescriptor port)
    {
        if (!PortRoles.TryGet(port.Role, out var role) || role.Domain != port.Domain || role.Direction != port.Direction)
            throw Refused(ElementPortRejection.SocketDisagrees, element, index, $"declares {port.Role} as {port.Domain} {port.Direction}");
    }

    private static void ValidateAttachment(PartId element, int index, PortDescriptor port)
    {
        if (!ClosedSet.IsDefined(port.AttachmentRole) ||
            SimulationDomains.CarriesRopeAttachment(port.Domain) != (port.AttachmentRole != RopeAttachmentRole.None))
            throw Refused(ElementPortRejection.SocketDisagrees, element, index, "declares an invalid attachment role");
        if (port.AttachmentRole == RopeAttachmentRole.Guide)
        {
            if (!float.IsFinite(port.GuideRadius) || port.GuideRadius <= 0f)
                throw Refused(ElementPortRejection.OutOfRange, element, index, "declares a non-positive or non-finite guide radius");
            if (!float.IsFinite(port.GuideOffset.X) || !float.IsFinite(port.GuideOffset.Y) || !float.IsFinite(port.GuideOffset.Z))
                throw Refused(ElementPortRejection.NonFinitePosition, element, index, "declares a non-finite guide offset");
            if (!port.GuideGroove.IsValid(port.GuideRadius))
                throw Refused(ElementPortRejection.OutOfRange, element, index,
                    "declares a guide groove without a unit axle, a positive finite height and a positive half width up to the guide radius");
        }
        else
        {
            if (port.GuideRadius != 0f)
                throw Refused(ElementPortRejection.OutOfRange, element, index, "declares a guide radius on a non-guide port");
            if (port.GuideOffset != Vector3.Zero)
                throw Refused(ElementPortRejection.OutOfRange, element, index, "declares a guide offset on a non-guide port");
            if (port.GuideGroove != default)
                throw Refused(ElementPortRejection.OutOfRange, element, index, "declares a guide groove on a non-guide port");
        }
    }

    private static ElementPortRejectedException Refused(ElementPortRejection reason, PartId element, int index, string detail) =>
        new(reason, $"'{element}'.Ports[{index}] {detail}.");

    /// <summary>Whether the bundle declares this element (with or without ports).</summary>
    public bool Declares(PartId element) => _ports.ContainsKey(element);

    /// <summary>The element's declared ports in declaration order.</summary>
    public ReadOnlySpan<WorkshopPort> Of(PartId element) =>
        _ports.TryGetValue(element, out var ports) ? ports.AsSpan()
            : throw new ElementPortRejectedException(ElementPortRejection.UnknownElement, $"The element '{element}' is not in the loaded bundle.");

    /// <summary>Whether the element declares this port in this domain and direction; an element the bundle does not declare owns
    /// no port.</summary>
    public bool Has(PartId element, PortId portId, WorkshopConnectionDomain domain, WorkshopPortDirection direction)
    {
        if (!_ports.TryGetValue(element, out var ports)) return false;
        foreach (var port in ports)
            if (port.Id == portId && port.Domain == domain && port.Direction == direction) return true;
        return false;
    }

    /// <summary>Whether the element declares a port a rope attaches to: admission gives a port an attachment role exactly when its
    /// domain carries rope attachment (<see cref="SimulationDomains.CarriesRopeAttachment"/>). An element the bundle does not
    /// declare owns no port.</summary>
    public bool HasRopeAttachment(PartId element)
    {
        if (!_ports.TryGetValue(element, out var ports)) return false;
        foreach (var port in ports)
            if (port.AttachmentRole != RopeAttachmentRole.None) return true;
        return false;
    }

    /// <summary>What a rope finds at one port: how it holds there, and which of the element's bodies it holds.</summary>
    public RopeTopology.Attachment Attachment(PartId element, PortId portId)
    {
        foreach (var port in Of(element))
            if (port.Id == portId) return new(port.AttachmentRole, port.Body);
        throw new ElementPortRejectedException(ElementPortRejection.UndeclaredSocket, $"'{element}' declares no port '{portId}'.");
    }

    /// <summary>The declared role of one port.</summary>
    public PortRole Role(PartId element, PortId portId)
    {
        foreach (var port in Of(element))
            if (port.Id == portId) return port.Role;
        throw new ElementPortRejectedException(ElementPortRejection.UndeclaredSocket, $"'{element}' declares no port '{portId}'.");
    }

    /// <summary>The declared signal kind of one activation port: what an output emits, or the strongest an input admits.</summary>
    public WorkshopSignalKind Signal(PartId element, PortId portId, WorkshopPortDirection direction)
    {
        foreach (var port in Of(element))
            if (port.Id == portId && port.Domain == WorkshopConnectionDomain.Activation && port.Direction == direction && port.Signal is { } signal)
                return signal;
        throw new ElementPortRejectedException(ElementPortRejection.UndeclaredSocket, $"'{element}' declares no activation {direction} port '{portId}'.");
    }

    /// <summary>The declared f32 anchor of one port in the element's local frame (metres).</summary>
    public Vector3 LocalPosition(PartId element, PortId portId)
    {
        foreach (var port in Of(element))
            if (port.Id == portId) return port.LocalPosition;
        throw new ElementPortRejectedException(ElementPortRejection.UndeclaredSocket, $"'{element}' declares no port '{portId}'.");
    }

    /// <summary>Evaluates the port using this instance's admitted parameter values.</summary>
    public Vector3 LocalPosition(WorkshopGenericInstance instance, PortId portId) => Anchor(instance, portId).Local;

    /// <summary>Where a port lies on this instance: the body of the part that carries it, and its place in that body's frame at the
    /// instance's admitted parameter values.</summary>
    public (PackageBodyIndex Body, Vector3 Local) Anchor(WorkshopGenericInstance instance, PortId portId)
    {
        foreach (var port in Of(instance.PartId))
            if (port.Id == portId)
            {
                var position = GeometryPositions.Resolve(DeclaredPhysics.Of(instance.PartId).GeometryBindings, GeometryTarget.ForPort(port.Id),
                    port.LocalPosition, key => instance.Parameters[key]);
                if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
                    throw new ElementPortRejectedException(ElementPortRejection.NonFinitePosition, "Port evaluation is not finite.");
                return (port.Body, position);
            }
        throw new ElementPortRejectedException(ElementPortRejection.UndeclaredSocket, $"The instance does not declare port '{portId}'.");
    }

    public bool Equals(ElementPortCatalogue? other) =>
        other is not null && _ports.Count == other._ports.Count &&
        _ports.All(pair => other._ports.TryGetValue(pair.Key, out var ports) && ports.SequenceEqual(pair.Value));
    public override bool Equals(object? obj) => Equals(obj as ElementPortCatalogue);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var (element, ports) in _ports)
        {
            hash.Add(element);
            foreach (var port in ports) hash.Add(port);
        }
        return hash.ToHashCode();
    }
}

/// <summary>The ports of the bundle this process loaded, installed once: by the Workshop after its registry loads the bundle, and by
/// the Simulation worker from the bundle it carries. Construction validation and the activation compiler read them here. A second
/// installation must be the same catalogue; a different one is refused and the installed one is kept.</summary>
public static class DeclaredPorts
{
    private static ElementPortCatalogue? _current;
    private static readonly Lock Gate = new();

    public static ElementPortCatalogue Current =>
        Volatile.Read(ref _current) ?? throw new InvalidOperationException("No element bundle's ports are installed in this process.");

    public static void Install(ElementPortCatalogue catalogue)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        lock (Gate)
        {
            if (_current is { } installed && !installed.Equals(catalogue))
                throw new InvalidOperationException("A different element bundle's ports are already installed in this process.");
            Volatile.Write(ref _current, catalogue);
        }
    }

    internal static IDisposable Scoped(ElementPortCatalogue catalogue)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        lock (Gate)
        {
            var previous = _current;
            Volatile.Write(ref _current, catalogue);
            return new Scope(previous);
        }
    }

    private sealed class Scope : IDisposable
    {
        private ElementPortCatalogue? _previous;
        private bool _disposed;
        public Scope(ElementPortCatalogue? previous) => _previous = previous;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (Gate)
            {
                Volatile.Write(ref _current, _previous);
                _previous = null;
            }
        }
    }
}
