using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Bundle;

/// <summary>The shared bounded evaluator used by placement, decoding and worker compilation.</summary>
public static class BundleGeometry
{
    public static IReadOnlyDictionary<string, float> Parameters(BundleEntry entry, IReadOnlyDictionary<string, float>? supplied = null)
    {
        var values = entry.Metadata.Parameters.ToDictionary(p => p.Key, p => p.Default, StringComparer.Ordinal);
        if (supplied is not null)
            foreach (var (key, value) in supplied)
            {
                var parameter = entry.Metadata.Parameters.SingleOrDefault(p => p.Key == key);
                if (!values.ContainsKey(key) || !float.IsFinite(value) || value < parameter.Minimum || value > parameter.Maximum)
                    throw new ArgumentException($"'{entry.Metadata.Id}' has an invalid parameter '{key}'.");
                values[key] = value;
            }
        return values;
    }

    /// <summary>One package body's colliders at <paramref name="supplied"/> parameters, its geometry and material bindings applied.</summary>
    public static IReadOnlyList<ColliderDescriptor> Colliders(BundleEntry entry, PackageBodyIndex body, IReadOnlyDictionary<string, float>? supplied = null)
    {
        var parameters = Parameters(entry, supplied);
        return BundleMaterial.Apply(entry, body, Shapes(entry, body, parameters), parameters);
    }

    /// <summary>One package body's collider shapes with every parameter binding evaluated at <paramref name="parameters"/>. Each collider a
    /// binding drives must admit under the declaration's one dimension rule (<see cref="CuriousContraptions.Gpu.ColliderDeclaration.ValidateDimensions"/>
    /// through the one descriptor mapping, <see cref="CuriousContraptions.Gpu.ExtractedCollider.Admit"/>): a dimension below its floor
    /// throws <see cref="AdmissionRefusedException"/> with its typed reason (Physics Core §3.1, Thinnest Admitted Solid).</summary>
    internal static ColliderDescriptor[] Shapes(BundleEntry entry, PackageBodyIndex body, IReadOnlyDictionary<string, float> parameters)
    {
        if (body.Value == 0 && entry.Colliders.Count == 0 && (entry.Footprint.Bodies != 0 || entry.Mechanical is not null))
            throw new ArgumentException($"'{entry.Metadata.Id}' has no baked colliders.");
        var colliders = (PackageBodyGeometry.Colliders(entry, body) ?? throw new ArgumentException("The collider body is unresolved.")).ToArray();
        var driven = new SortedSet<int>();
        foreach (var binding in entry.GeometryBindings)
        {
            if (binding.Target.Collider is not { } target || target.Body != body) continue;
            var index = target.Collider.Value;
            if ((uint)index >= (uint)colliders.Length) throw new ArgumentException("Collider binding is out of range.");
            var value = binding.Evaluate(parameters[binding.Parameter.Value]);
            if (!float.IsFinite(value)) throw new ArgumentException("Evaluated collider has invalid geometry.");
            colliders[index] = With(colliders[index], binding.Component, value);
            driven.Add(index);
        }
        foreach (var index in driven) CuriousContraptions.Gpu.ExtractedCollider.Admit(colliders[index]).ValidateDimensions();
        return colliders;
    }

    private static ColliderDescriptor With(ColliderDescriptor collider, GeometryComponent component, float value) => component switch
    {
        GeometryComponent.Radius => collider with { Radius = value },
        GeometryComponent.HalfExtentX => collider with { HalfExtents = collider.HalfExtents with { X = value } },
        GeometryComponent.HalfExtentY => collider with { HalfExtents = collider.HalfExtents with { Y = value } },
        GeometryComponent.HalfExtentZ => collider with { HalfExtents = collider.HalfExtents with { Z = value } },
        GeometryComponent.OffsetX or GeometryComponent.OffsetY or GeometryComponent.OffsetZ =>
            collider with { Offset = GeometryPositions.WithOffset(collider.Offset, component, value) },
        _ => throw new ArgumentOutOfRangeException(nameof(component), component, null)
    };

    /// <summary>The entry's snap sockets at <paramref name="supplied"/> parameters (ENGINE-CAPABILITY-INSTANCES D15), in declaration
    /// order: each declared socket with its locator's pose and bore, each bound offset component set to multiplier * value + offset. A
    /// part without the capability has none. The admitted correspondence (<see cref="SnapSocketValidation"/>) gives every socket one
    /// locator.</summary>
    public static IReadOnlyList<SnapSocket> Sockets(BundleEntry entry, IReadOnlyDictionary<string, float>? supplied = null)
    {
        if (entry.SnapSockets is not { } payload) return [];
        var parameters = Parameters(entry, supplied);
        return payload.Sockets.Select(socket =>
        {
            var locator = payload.SocketLocators.FirstOrDefault(row => row.Id == socket.Id);
            if (locator.Id != socket.Id) throw new ArgumentException($"'{entry.Metadata.Id}' socket '{socket.Id.Value}' has no locator.");
            var position = GeometryPositions.Resolve(entry.GeometryBindings, GeometryTarget.ForSocket(socket.Id), locator.Position,
                key => parameters[key.Value]);
            return new SnapSocket(socket.Id, socket.Kind, socket.CaptureDistance, socket.CaptureAngle, position, locator.Rotation,
                locator.BoreRadius);
        }).ToArray();
    }
}
