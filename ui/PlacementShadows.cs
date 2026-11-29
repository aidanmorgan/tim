using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CuriousContraptions;

// Dashed projection boxes only: no filled surfaces, shadow maps, or physics objects.
public partial class PlacementShadows : Node3D
{
    private sealed class Projection
    {
        public Node3D Root = null!;
        public ImmediateMesh Mesh = null!;
        public Aabb? Bounds;
        public bool Highlighted;
    }
    private readonly Dictionary<MachinePart, Projection> _projections = new(16);
    private static readonly Color[] Colors = [new("#a5823b"), new("#527c98"), new("#a96f5c")];
    public static Vector3 Project(Vector3 point, int axis) => axis switch
    {
        0 => new(point.X, -.42f, point.Z),
        1 => new(point.X, point.Y, -4.65f),
        _ => new(-7.65f, point.Y, point.Z)
    };

    public override void _Ready()
    {
        Name = "PlacementShadows";
        Visible = false;
        // Reference walls intentionally have no geometry: completely transparent.
    }

    public static Aabb? ArtworkBounds(MachinePart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (!GodotObject.IsInstanceValid(part) || !part.IsInsideTree() || part.Visual is null)
            throw new ArgumentException("Artwork bounds require a live constructed part in the scene tree.", nameof(part));
        Aabb? bounds = null;
        foreach (var source in part.AuthoredRenderMeshes)
        {
            // The native instance owns the render base and AABB. Sampling never creates Mesh resource wrappers.
            if (!GodotObject.IsInstanceValid(source) || !part.IsAncestorOf(source) ||
                !source.IsVisibleInTree() || !source.GetBase().IsValid) continue;
            var box = source.GlobalTransform * source.GetAabb();
            bounds = bounds is { } previous ? previous.Merge(box) : box;
        }
        return bounds;
    }

    public void Follow(IEnumerable<MachinePart> parts, MachinePart? preview, MachinePart? selected, bool enabled)
    {
        Visible = enabled;
        var current = parts.Where(GodotObject.IsInstanceValid).ToHashSet();
        if (GodotObject.IsInstanceValid(preview)) current.Add(preview!);
        foreach (var removed in _projections.Keys.Where(part => !current.Contains(part)).ToArray())
        {
            var projection = _projections[removed];
            RemoveChild(projection.Root);
            projection.Root.Free();
            _projections.Remove(removed);
        }
        if (!enabled) return;
        foreach (var part in current)
        {
            if (!_projections.TryGetValue(part, out var projection))
            {
                var mesh = new ImmediateMesh();
                var root = new MeshInstance3D
                {
                    Name = "Projection_" + part.Uid, Mesh = mesh,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                root.SetMeta("part_id", part.Uid);
                AddChild(root);
                projection = new Projection { Root = root, Mesh = mesh };
                _projections.Add(part, projection);
            }
            var bounds = part.Visible ? ArtworkBounds(part) : null;
            UpdateProjection(projection, bounds, part == selected || part == preview);
        }
    }

    private static void UpdateProjection(Projection projection, Aabb? bounds, bool highlighted)
    {
        projection.Root.Visible = bounds.HasValue;
        if (projection.Bounds == bounds && (bounds is null || projection.Highlighted == highlighted)) return;
        projection.Bounds = bounds;
        projection.Highlighted = highlighted;
        projection.Mesh.ClearSurfaces();
        if (bounds is not { } box) return;
        for (var axis = 0; axis < 3; axis++)
        {
            var material = new StandardMaterial3D
            {
                AlbedoColor = highlighted ? Colors[axis].Darkened(.2f) : Colors[axis],
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
            projection.Mesh.SurfaceBegin(Mesh.PrimitiveType.Lines, material);
            var min = box.Position;
            var max = box.End;
            var a = Project(min, axis);
            var c = Project(max, axis);
            var b = axis == 2 ? new Vector3(a.X, c.Y, a.Z) : new Vector3(c.X, a.Y, a.Z);
            var d = axis == 2 ? new Vector3(a.X, a.Y, c.Z) : new Vector3(a.X, c.Y, c.Z);
            Dash(projection.Mesh, a, b);
            Dash(projection.Mesh, b, c);
            Dash(projection.Mesh, c, d);
            Dash(projection.Mesh, d, a);
            projection.Mesh.SurfaceEnd();
        }
    }

    private static void Dash(ImmediateMesh mesh, Vector3 from, Vector3 to)
    {
        var length = from.DistanceTo(to);
        if (length < .0001f) return;
        // World-space spacing stays consistent as parts move, rotate, or grow.
        var count = Mathf.Max(1, Mathf.CeilToInt(length / .22f));
        for (var i = 0; i < count; i++)
        {
            mesh.SurfaceAddVertex(from.Lerp(to, (float)i / count));
            mesh.SurfaceAddVertex(from.Lerp(to, (i + .6f) / count));
        }
    }
}
