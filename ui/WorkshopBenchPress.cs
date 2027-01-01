using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions;

/// <summary>What lies under a press on the bench: the parts as they are drawn, and the panels that cover them.</summary>
public partial class Workshop
{
    /// <summary>What a press takes, with the place of the mark among the marks, or the part.</summary>
    private readonly record struct TakenPlace(BenchTarget Target, int Index, MachinePart? Part);

    /// <summary>A part this far from the chosen layer still counts to it.</summary>
    private const float LayerReach = .26f;

    /// <summary>Whether the part is one to work with now. While building in the front view that is the chosen layer; all others are pale and
    /// take no press.</summary>
    private bool InChosenLayer(MachinePart part) => InLayer(part, LayerNow);
    private bool InLayer(MachinePart part, float? layer) => _inRun || layer is not { } depth || Mathf.Abs(part.Position.Z - depth) <= LayerReach;
    private float? LayerNow => _buildView ? (float)_depth.Value : null;

    /// <summary>What a press at this place of the page points at now.</summary>
    private BenchAim AimAt(Vector2 at) =>
        new(at, _camera.ProjectRayOrigin(at), _camera.ProjectRayNormal(at), BenchView.Of(_camera), BenchPageNow(), LayerNow);

    private BenchPage BenchPageNow()
    {
        Control[] panels = [_heading, _picker, _toolBar, _goalButton, _menuButton, _nextLesson, _partsPanel, _objectivePanel, _optionsPanel, _savesPanel, _mainActions, _statusBox, _slowRun];
        return new(Layout.Page, [.. panels.Where(panel => panel.IsVisibleInTree()).Select(panel => panel.GetGlobalRect())]);
    }

    /// <summary>The one rule of what a press takes, with these marks on the page (<see cref="BenchPoints.Press"/>).</summary>
    private TakenPlace TakenAt(BenchAim aim, ReadOnlySpan<Vector2> marks)
    {
        if (MarkAt(aim.At, marks) is { } mark) return mark;
        var near = PartsNear(aim);
        var press = BenchPoints.Press(aim.At, [], near.Shapes.AsSpan());
        return new(press.Target, press.Index, press.Target == BenchTarget.Part ? near.Parts[press.Index] : null);
    }

    private static TakenPlace? MarkAt(Vector2 at, ReadOnlySpan<Vector2> marks) =>
        BenchPoints.Press(at, marks, []) is { Target: BenchTarget.Point } mark ? new(BenchTarget.Point, mark.Index, null) : null;

    /// <summary>What the outline of a part on the page depends on, besides the view.</summary>
    private readonly record struct DrawnPart(MachinePart Part, Transform3D Pose, ulong ArtworkChanges);

    /// <summary>The parts near an aim front to back, with their shapes.</summary>
    private readonly record struct NearParts(ImmutableArray<MachinePart> Parts, ImmutableArray<BenchShape> Shapes);

    /// <summary>The shapes of parts in one view of one page, each with what it was worked out from.</summary>
    private sealed record PartShapes(BenchView View, BenchPage Page, Dictionary<MachinePart, (DrawnPart Drawn, BenchShape Shape)> Of);

    private PartShapes? _partShapes;
    /// <summary>How far the artwork of a part reaches from the part's own place, and the state of the artwork for which that holds.</summary>
    private readonly Dictionary<MachinePart, (ulong ArtworkChanges, float Reach)> _partReach = [];
    private InstalledParts? _shapesOf;

    /// <summary>The parts that a press here can take or that can hide a strand there. In a Run many parts move in each frame, so only these few
    /// get a shape, and they get a new one only when they are drawn in another way.</summary>
    private NearParts PartsNear(BenchAim aim)
    {
        if (_shapesOf != World.InstalledParts)
        {
            (_shapesOf, _partShapes) = (World.InstalledParts, null);
            _partReach.Clear();
        }
        if (_partShapes is not { } kept || kept.View != aim.View || !kept.Page.IsSameAs(aim.Page)) _partShapes = kept = new(aim.View, aim.Page, []);
        var near = new List<(MachinePart Part, BenchShape Shape, float Depth)>();
        foreach (var part in World.Parts)
        {
            if (!part.Visible || !InLayer(part, aim.Layer)) continue;
            var now = new DrawnPart(part, part.GlobalTransform, part.ArtworkChanges);
            if (aim.View.On(now.Pose.Origin).DistanceTo(aim.At) > ReachOf(now) * aim.View.Scale + BenchPoints.Reach) continue;
            if (!kept.Of.TryGetValue(part, out var known) || known.Drawn != now)
                kept.Of[part] = known = (now, BenchPoints.Shape(aim.Page, Outline(part, aim.View)));
            near.Add((part, known.Shape, aim.View.Depth(now.Pose.Origin)));
        }
        var ordered = near.OrderBy(row => row.Depth).ToArray();
        return new([.. ordered.Select(row => row.Part)], [.. ordered.Select(row => row.Shape)]);
    }

    private float ReachOf(DrawnPart drawn)
    {
        if (_partReach.TryGetValue(drawn.Part, out var known) && known.ArtworkChanges == drawn.ArtworkChanges) return known.Reach;
        var reach = Corners(drawn.Part).Select(drawn.Pose.Origin.DistanceTo).DefaultIfEmpty().Max();
        _partReach[drawn.Part] = (drawn.ArtworkChanges, reach);
        return reach;
    }

    private MachinePart? PartAt(BenchAim aim) => TakenAt(aim, []).Part;

    /// <summary>A place in front of everything on the bench lies this far towards the player.</summary>
    private const float InFrontOfAll = 100;

    /// <summary>Whether a part hides this place near the aim from the player. One that is seen through does not.</summary>
    private bool IsHidden(Vector3 place, BenchAim aim)
    {
        var (at, near, player) = (aim.View.On(place), PartsNear(aim), place - aim.View.Forward * InFrontOfAll);
        for (var i = 0; i < near.Parts.Length; i++)
            if (BenchPoints.Contains(near.Shapes[i].Outline, at) && OpacityOf(near.Parts[i]) >= 1f && StandsBetween(near.Parts[i], place, player)) return true;
        return false;
    }

    /// <summary>Whether something solid of this part is drawn between the two places. The outline cannot tell: it covers empty space too, as
    /// that under a handle. Each mesh of the delivered parts has one surface.</summary>
    private static bool StandsBetween(MachinePart part, Vector3 from, Vector3 to)
    {
        foreach (var drawn in part.AuthoredRenderMeshes)
        {
            if (!drawn.IsVisibleInTree() || drawn.GetActiveMaterial(0) is BaseMaterial3D { Transparency: not BaseMaterial3D.TransparencyEnum.Disabled }) continue;
            var inside = drawn.GlobalTransform.AffineInverse();
            var (start, end) = (inside * from, inside * to);
            if (!drawn.GetAabb().IntersectsSegment(start, end)) continue;
            using var faces = drawn.Mesh.GenerateTriangleMesh();
            using var met = faces.IntersectSegment(start, end);
            if (met.Count > 0) return true;
        }
        return false;
    }

    private static ImmutableArray<Vector2> Outline(MachinePart part, BenchView view)
    {
        Vector2[] corners = [.. Corners(part).Select(view.On)];
        // The engine closes the outline with its first corner.
        return corners.Length < 3 ? [.. corners] : [.. Geometry2D.ConvexHull(corners).Distinct()];
    }
}
