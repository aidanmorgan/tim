using System.Collections.Generic;
using System.Numerics;

namespace CuriousContraptions.Abstractions;

/// <summary>Geometry ownership in the authored scene, in package body order: entry zero owns the base body, then one entry per slider
/// body, then one per hinge body. The base root is "."; moving roots are disjoint subtrees excluded from the base.</summary>
public readonly record struct SceneBodyGeometry(string Root, MaterialProperties Material);

public interface ISceneGeometryElement
{
    IReadOnlyList<SceneBodyGeometry> SceneBodies { get; }
}

/// <summary>A rigid shaft clipped by an explicitly named prismatic support frame; local Y is axial.</summary>
public readonly record struct ClippedExtrusionDescriptor(CoordinateReference Coordinate, PackageBodyIndex MaterialBody,
    PackageBodyIndex ClippingBody, Mechanical.BodyColliderIndex Collider, float Cut, float DistalOffset, Vector2 HalfExtents);

public interface IClippedExtrusionElement : IPuzzleElementDeclaration
{
    IReadOnlyList<ClippedExtrusionDescriptor> Extrusions { get; }
}

public enum GeometryComponent : byte { HalfExtentX, HalfExtentY, HalfExtentZ, OffsetX, OffsetY, OffsetZ, Radius }

/// <summary>A bounded declared real parameter drives one collider component: multiplier * value + offset.</summary>
public readonly record struct ColliderParameterBinding(int Collider, GeometryComponent Component, string Parameter, float Multiplier, float Offset);

public interface IParameterizedGeometryElement : IPuzzleElementDeclaration
{
    IReadOnlyList<ColliderParameterBinding> ColliderBindings { get; }
}

/// <summary>A snap socket's package-local id (ENGINE-CAPABILITY-INSTANCES D15), the <c>&lt;Id&gt;</c> of its <c>Loc_Socket_&lt;Id&gt;</c>
/// locator.</summary>
public readonly record struct LocalSnapSocketId(string Value)
{
    /// <summary>1–64 ASCII letters, digits or underscores, so the id is a scene node-name suffix as written.</summary>
    public static bool IsValid(string? value) => SceneLocatorIds.IsValid(value);
}

/// <summary>An immersed port's package-local id, the <c>&lt;Id&gt;</c> of its <c>Loc_Immersed_&lt;Id&gt;</c> locator. Its runtime join
/// waits for ENGINE-LIQUID; here it is declared, extracted and admitted.</summary>
public readonly record struct LocalImmersedPortId(string Value)
{
    public static bool IsValid(string? value) => SceneLocatorIds.IsValid(value);
}

internal static class SceneLocatorIds
{
    public static bool IsValid(string? value)
    {
        if (value is null || value.Length is 0 or > 64) return false;
        foreach (var c in value)
            if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) return false;
        return true;
    }
}

/// <summary>A joinable socket snaps to another joinable socket; an outlet is a declared opening that never snaps.</summary>
public enum SnapSocketKind : byte { Joinable, Outlet }

/// <summary>A declared snap socket (D15): its id, kind, and capture distance (m) and angle (radians, in (0, π/2]). Its pose and bore
/// come from its scene locator.</summary>
public readonly record struct SnapSocketDescriptor(LocalSnapSocketId Id, SnapSocketKind Kind, float CaptureDistance, float CaptureAngle);

/// <summary>A bounded declared real parameter drives one offset component of a socket's locator position: multiplier * value + offset,
/// the <see cref="ColliderParameterBinding"/> rule restricted to the <c>Offset*</c> components.</summary>
public readonly record struct SocketParameterBinding(LocalSnapSocketId Socket, GeometryComponent Component, string Parameter, float Multiplier,
    float Offset);

/// <summary>A part with snap sockets declares 1–8 of them, outlets included, and the parameter bindings of its socket offsets.</summary>
public interface ISnapSocketElement : IPuzzleElementDeclaration
{
    IReadOnlyList<SnapSocketDescriptor> SnapSockets { get; }
    IReadOnlyList<SocketParameterBinding> SocketBindings { get; }
}

/// <summary>A part with immersed ports declares one or more of them, with or without snap sockets.</summary>
public interface IImmersedPortElement : IPuzzleElementDeclaration
{
    IReadOnlyList<LocalImmersedPortId> ImmersedPorts { get; }
}

/// <summary>A socket's baked scene locator: its part-local position, its rotation (outward local +X) and its bore radius.</summary>
public readonly record struct SocketLocator(LocalSnapSocketId Id, Vector3 Position, Quaternion Rotation, float BoreRadius);

/// <summary>An immersed port's baked scene locator.</summary>
public readonly record struct ImmersedPortLocator(LocalImmersedPortId Id, Vector3 Position, Quaternion Rotation);

/// <summary>The snap-socket capability in the bundle: the declarations and the locators the bundle tool bakes from the scene. An
/// entry without the capability carries none of it; an entry with it declares 1–8 sockets.</summary>
public sealed record SnapSocketPayload(IReadOnlyList<SnapSocketDescriptor> Sockets, IReadOnlyList<SocketParameterBinding> Bindings)
{
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<SocketLocator> SocketLocators { get; init; } = [];
}

/// <summary>The immersed-port capability in the bundle, independent of the snap sockets: the declared ports and their baked locators.
/// An entry without the capability carries none of it; an entry with it declares at least one port.</summary>
public sealed record ImmersedPortPayload(IReadOnlyList<LocalImmersedPortId> Ports)
{
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<ImmersedPortLocator> Locators { get; init; } = [];
}

/// <summary>A socket evaluated at a part's parameters: its declaration with its locator's pose, bindings applied, and bore.</summary>
public readonly record struct SnapSocket(LocalSnapSocketId Id, SnapSocketKind Kind, float CaptureDistance, float CaptureAngle,
    Vector3 Position, Quaternion Rotation, float BoreRadius);
