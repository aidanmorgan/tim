using Godot;
using System;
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
        var shown = ShapesFor(aim);
        var press = BenchPoints.Press(aim.At, [], shown.Shapes.AsSpan());
        return new(press.Target, press.Index, press.Target == BenchTarget.Part ? shown.Parts[press.Index] : null);
    }

    private static TakenPlace? MarkAt(Vector2 at, ReadOnlySpan<Vector2> marks) =>
        BenchPoints.Press(at, marks, []) is { Target: BenchTarget.Point } mark ? new(BenchTarget.Point, mark.Index, null) : null;

    /// <summary>What the outline of a part on the page depends on, besides the view.</summary>
    private readonly record struct DrawnPart(MachinePart Part, Transform3D Pose, ulong ArtworkChanges);

    /// <summary>The parts of one picture of the bench front to back, with their shapes, and what they were worked out from.</summary>
    private sealed record PartShapes(BenchView View, BenchPage Page, ImmutableArray<DrawnPart> Drawn, ImmutableArray<MachinePart> Parts, ImmutableArray<BenchShape> Shapes);

    private PartShapes? _partShapes;

    /// <summary>The shapes that this aim finds. They are worked out once for a picture of the bench, because the pointer asks at each of its moves.</summary>
    private PartShapes ShapesFor(BenchAim aim)
    {
        var drawn = World.Parts.Where(part => part.Visible && InLayer(part, aim.Layer)).Select(part => new DrawnPart(part, part.GlobalTransform, part.ArtworkChanges));
        if (_partShapes is { } kept && kept.View == aim.View && kept.Page.IsSameAs(aim.Page) && drawn.SequenceEqual(kept.Drawn)) return kept;
        ImmutableArray<DrawnPart> now = [.. drawn];
        ImmutableArray<MachinePart> parts = [.. now.OrderBy(row => aim.View.Depth(row.Pose.Origin)).Select(row => row.Part)];
        return _partShapes = new(aim.View, aim.Page, now, parts, [.. parts.Select(part => BenchPoints.Shape(aim.Page, Outline(part, aim.View)))]);
    }

    private MachinePart? PartAt(BenchAim aim) => TakenAt(aim, []).Part;

    /// <summary>A place in front of everything on the bench lies this far towards the player.</summary>
    private const float InFrontOfAll = 100;

    /// <summary>Whether a part hides this place of the bench from the player. One that is seen through does not.</summary>
    private bool IsHidden(Vector3 place, BenchAim aim)
    {
        var (at, shown, player) = (aim.View.On(place), ShapesFor(aim), place - aim.View.Forward * InFrontOfAll);
        for (var i = 0; i < shown.Parts.Length; i++)
            if (BenchPoints.Contains(shown.Shapes[i].Outline, at) && OpacityOf(shown.Parts[i]) >= 1f && StandsBetween(shown.Parts[i], place, player)) return true;
        return false;
    }

    /// <summary>Whether something solid of this part is drawn between the two places. The outline cannot tell: it covers empty space too, as
    /// that under a handle.</summary>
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
