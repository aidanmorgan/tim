using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CuriousContraptions;

// Dashed projection boxes only: no filled surfaces, shadow maps, or physics objects.
public partial class PlacementShadows : Node3D
{
    /// <summary>What a part's dashed lines are drawn from. While it stays the same, neither its bounds nor its dashes are worked out again.</summary>
    private readonly record struct Source(Transform3D At, ulong Artwork, bool Visible, bool InHand);
    /// <summary>One straight dashed line on the bench or on a wall.</summary>
    private readonly record struct DashedLine(Vector3 From, Vector3 To, Color Colour);
    private sealed class Projection
    {
        public Source Source;
        public readonly List<Vector3> Points = [];
        public readonly List<Color> Colours = [];
    }
    private readonly Dictionary<MachinePart, Projection> _projections = new(16);
    // One mesh for all parts: each surface is a drawing call of its own, for every part and every wall, in each pass of the picture.
    // A second one for the chosen part and the ghost: they change at every step of a drag, and the others are not sent again.
    private readonly ArrayMesh _resting = new(), _inHand = new();
    // A mesh is due from a change of its lines until it has taken them, also when a picture between them fails.
    private bool _restingDue, _inHandDue;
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
        using var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true
        };
        foreach (var (name, mesh) in new[] { ("Resting", _resting), ("InHand", _inHand) })
            AddChild(new MeshInstance3D { Name = name, Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = material });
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
        if (!enabled) return;
        var current = parts.Where(GodotObject.IsInstanceValid).ToHashSet();
        if (GodotObject.IsInstanceValid(preview)) current.Add(preview!);
        void Changed(bool hand) { if (hand) _inHandDue = true; else _restingDue = true; }
        foreach (var gone in _projections.Keys.Where(part => !current.Contains(part)).ToArray())
        {
            Changed(_projections[gone].Source.InHand);
            _projections.Remove(gone);
        }
        foreach (var part in current)
        {
            var source = new Source(part.GlobalTransform, part.ArtworkChanges, part.Visible, part == selected || part == preview);
            var known = _projections.TryGetValue(part, out var projection);
            if (known && projection!.Source == source) continue;
            var bounds = source.Visible ? ArtworkBounds(part) : null; // Measured before anything is kept of it.
            if (known) Changed(projection!.Source.InHand);
            else _projections.Add(part, projection = new());
            Changed(source.InHand);
            projection!.Source = source;
            projection.Points.Clear(); projection.Colours.Clear();
            if (bounds is { } box)
                foreach (var line in Outlines(box, source.InHand)) Dash(projection, line);
        }
        if (_restingDue) _restingDue = !Publish(_resting, false);
        if (_inHandDue) _inHandDue = !Publish(_inHand, true);
    }

    /// <summary>Gives a mesh its lines and says whether it has taken them.</summary>
    private bool Publish(ArrayMesh mesh, bool ofHand)
    {
        mesh.ClearSurfaces();
        var shown = _projections.Values.Where(projection => projection.Source.InHand == ofHand).ToArray();
        var points = shown.SelectMany(projection => projection.Points).ToArray();
        if (points.Length == 0) return true;
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Color] = shown.SelectMany(projection => projection.Colours).ToArray();
        WorkshopArtwork.AddSurface(mesh, Mesh.PrimitiveType.Lines, arrays);
        return mesh.GetSurfaceCount() == 1;
    }

    /// <summary>The part's box, seen on the bench and on both walls.</summary>
    private static IEnumerable<DashedLine> Outlines(Aabb box, bool highlighted)
    {
        for (var axis = 0; axis < 3; axis++)
        {
            var colour = highlighted ? Colors[axis].Darkened(.2f) : Colors[axis];
            var a = Project(box.Position, axis);
            var c = Project(box.End, axis);
            var b = axis == 2 ? new Vector3(a.X, c.Y, a.Z) : new Vector3(c.X, a.Y, a.Z);
            var d = axis == 2 ? new Vector3(a.X, a.Y, c.Z) : new Vector3(a.X, c.Y, c.Z);
            yield return new(a, b, colour);
            yield return new(b, c, colour);
            yield return new(c, d, colour);
            yield return new(d, a, colour);
        }
    }

    private static void Dash(Projection projection, DashedLine line)
    {
        var length = line.From.DistanceTo(line.To);
        if (length < .0001f) return;
        // World-space spacing stays consistent as parts move, rotate, or grow.
        var count = Mathf.Max(1, Mathf.CeilToInt(length / .22f));
        for (var i = 0; i < count; i++)
        {
            projection.Points.Add(line.From.Lerp(line.To, (float)i / count));
            projection.Points.Add(line.From.Lerp(line.To, (i + .6f) / count));
            projection.Colours.Add(line.Colour); projection.Colours.Add(line.Colour);
        }
    }
}
