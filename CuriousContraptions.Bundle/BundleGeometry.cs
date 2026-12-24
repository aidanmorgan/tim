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

    public static IReadOnlyList<ColliderDescriptor> Colliders(BundleEntry entry, IReadOnlyDictionary<string, float>? supplied = null)
    {
        var parameters = Parameters(entry, supplied);
        return BundleMaterial.Apply(entry, new PackageBodyIndex(0), Shapes(entry, parameters), parameters);
    }

    /// <summary>The base body's collider shapes with every parameter binding evaluated at <paramref name="parameters"/>. Each collider a
    /// binding drives must admit under the declaration's one dimension rule (<see cref="CuriousContraptions.Gpu.ColliderDeclaration.ValidateDimensions"/>
    /// through the one descriptor mapping, <see cref="CuriousContraptions.Gpu.ExtractedCollider.Admit"/>): a dimension below its floor
    /// throws <see cref="AdmissionRefusedException"/> with its typed reason (Physics Core §3.1, Thinnest Admitted Solid).</summary>
    internal static ColliderDescriptor[] Shapes(BundleEntry entry, IReadOnlyDictionary<string, float> parameters)
    {
        if (entry.Colliders.Count == 0 && (entry.Footprint.Bodies != 0 || entry.Mechanical is not null)) throw new ArgumentException($"'{entry.Metadata.Id}' has no baked colliders.");
        var colliders = entry.Colliders.ToArray();
        var driven = new SortedSet<int>();
        foreach (var binding in entry.ColliderBindings)
        {
            if ((uint)binding.Collider >= (uint)colliders.Length) throw new ArgumentException("Collider binding is out of range.");
            var value = binding.Multiplier * parameters[binding.Parameter] + binding.Offset;
            if (!float.IsFinite(value)) throw new ArgumentException("Evaluated collider has invalid geometry.");
            var collider = colliders[binding.Collider];
            colliders[binding.Collider] = binding.Component switch
            {
                GeometryComponent.Radius => collider with { Radius = value },
                GeometryComponent.HalfExtentX => collider with { HalfExtents = collider.HalfExtents with { X = value } },
                GeometryComponent.HalfExtentY => collider with { HalfExtents = collider.HalfExtents with { Y = value } },
                GeometryComponent.HalfExtentZ => collider with { HalfExtents = collider.HalfExtents with { Z = value } },
                GeometryComponent.OffsetX => collider with { Offset = collider.Offset with { X = value } },
                GeometryComponent.OffsetY => collider with { Offset = collider.Offset with { Y = value } },
                GeometryComponent.OffsetZ => collider with { Offset = collider.Offset with { Z = value } },
                _ => throw new ArgumentException("Undefined geometry component.")
            };
            driven.Add(binding.Collider);
        }
        foreach (var index in driven) CuriousContraptions.Gpu.ExtractedCollider.Admit(colliders[index]).ValidateDimensions();
        return colliders;
    }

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
            var position = locator.Position;
            foreach (var binding in payload.Bindings.Where(row => row.Socket == socket.Id))
            {
                var value = binding.Multiplier * parameters[binding.Parameter] + binding.Offset;
                position = binding.Component switch
                {
                    GeometryComponent.OffsetX => position with { X = value },
                    GeometryComponent.OffsetY => position with { Y = value },
                    GeometryComponent.OffsetZ => position with { Z = value },
                    _ => throw new ArgumentException("A socket binding drives an offset component only.")
                };
            }
            return new SnapSocket(socket.Id, socket.Kind, socket.CaptureDistance, socket.CaptureAngle, position, locator.Rotation,
                locator.BoreRadius);
        }).ToArray();
    }
}
