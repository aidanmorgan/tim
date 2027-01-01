using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Abstractions;

/// <summary>The one size or position lane a geometry binding sets, along the target's own frame.</summary>
public enum GeometryComponent : byte { HalfExtentX, HalfExtentY, HalfExtentZ, OffsetX, OffsetY, OffsetZ, Radius }

/// <summary>What a geometry binding moves: a collider of one package body, a hinge's base frame, a port's anchor, a port's mechanical
/// rim centre or a snap socket's locator. Only a collider has a size to bind; the others have a position.</summary>
public enum GeometryTargetKind : byte { Collider = 1, Hinge = 2, Port = 3, Rim = 4, Socket = 5 }

/// <summary>One declared geometry target, named by its own typed handle: exactly the handle of <see cref="Kind"/> is present (a port
/// and a rim are both named by their port).</summary>
public readonly record struct GeometryTarget(GeometryTargetKind Kind, LocalColliderReference? Collider = null,
    CoordinateReference? Coordinate = null, PortId? Port = null, LocalSnapSocketId? Socket = null)
{
    public static GeometryTarget ForCollider(int collider, int body = 0) => new(GeometryTargetKind.Collider, Collider: new(new(body), new(collider)));
    public static GeometryTarget ForHinge(int hinge) => new(GeometryTargetKind.Hinge, Coordinate: new(CoordinateKind.Revolute, hinge));
    public static GeometryTarget ForPort(PortId port) => new(GeometryTargetKind.Port, Port: port);
    public static GeometryTarget ForRim(PortId port) => new(GeometryTargetKind.Rim, Port: port);
    public static GeometryTarget ForSocket(LocalSnapSocketId socket) => new(GeometryTargetKind.Socket, Socket: socket);

    /// <summary>Whether the target carries its kind's handle and no other; a hinge's is a revolute coordinate.</summary>
    public bool IsWellFormed() => Kind switch
    {
        GeometryTargetKind.Collider => Collider is { } collider && this == ForCollider(collider.Collider.Value, collider.Body.Value),
        GeometryTargetKind.Hinge => Coordinate is { } coordinate && this == ForHinge(coordinate.Index),
        GeometryTargetKind.Port => Port is { } port && this == ForPort(port),
        GeometryTargetKind.Rim => Port is { } rim && this == ForRim(rim),
        GeometryTargetKind.Socket => Socket is { } socket && this == ForSocket(socket),
        _ => false
    };
}

/// <summary>A bounded declared real parameter drives one component of one target: multiplier * value + offset, in metres.</summary>
public readonly record struct GeometryParameterBinding(GeometryTarget Target, GeometryComponent Component, ParameterId Parameter,
    float Multiplier, float Offset)
{
    public float Evaluate(float value) => Multiplier * value + Offset;
}

/// <summary>A part whose parameters resize or move its geometry declares every such binding in this one list.</summary>
public interface IParameterizedGeometryElement : IPuzzleElementDeclaration
{
    IReadOnlyList<GeometryParameterBinding> GeometryBindings { get; }
}

/// <summary>The one evaluator of bound positions. An unbound component keeps its declared value.</summary>
public static class GeometryPositions
{
    /// <summary>The position of <paramref name="target"/>, declared at <paramref name="declared"/>, with its bindings applied.</summary>
    public static Vector3 Resolve(IReadOnlyList<GeometryParameterBinding> bindings, GeometryTarget target, Vector3 declared,
        Func<ParameterId, float> value)
    {
        foreach (var binding in bindings)
            if (binding.Target == target)
                declared = WithOffset(declared, binding.Component, binding.Evaluate(value(binding.Parameter)));
        return declared;
    }

    /// <summary>The position with one offset lane replaced; a size component is refused.</summary>
    public static Vector3 WithOffset(Vector3 position, GeometryComponent component, float value) => component switch
    {
        GeometryComponent.OffsetX => position with { X = value },
        GeometryComponent.OffsetY => position with { Y = value },
        GeometryComponent.OffsetZ => position with { Z = value },
        GeometryComponent.HalfExtentX or GeometryComponent.HalfExtentY or GeometryComponent.HalfExtentZ or GeometryComponent.Radius or _ =>
            throw new ArgumentException($"The geometry component {component} is not an offset.")
    };

    /// <summary>The entry's hinges with each base frame at <paramref name="parameters"/>; none for a part without hinges.</summary>
    public static IReadOnlyList<RevoluteHingeDescriptor> Hinges(BundleEntry entry, IReadOnlyDictionary<string, float> parameters)
    {
        var declared = entry.Mechanical?.Hinges ?? [];
        if (!entry.GeometryBindings.Any(binding => binding.Target.Kind == GeometryTargetKind.Hinge)) return declared;
        return declared.Select((hinge, index) => hinge with
        {
            BaseFrame = hinge.BaseFrame with
            {
                Position = Resolve(entry.GeometryBindings, GeometryTarget.ForHinge(index), hinge.BaseFrame.Position, key => parameters[key.Value])
            }
        }).ToArray();
    }
}
