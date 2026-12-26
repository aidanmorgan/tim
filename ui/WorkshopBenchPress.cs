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
    private bool InChosenLayer(MachinePart part) => _inRun || !_buildView || Mathf.Abs(part.Position.Z - (float)_depth.Value) <= LayerReach;

    private BenchPage BenchPageNow()
    {
        Control[] panels = [_heading, _picker, _toolBar, _goalButton, _menuButton, _partsPanel, _objectivePanel, _optionsPanel, _mainActions, _statusBox, _slowRun];
        return new(Layout.Page, [.. panels.Where(panel => panel.IsVisibleInTree()).Select(panel => panel.GetGlobalRect())]);
    }

    /// <summary>The one rule of what a press takes, with these marks on the page (<see cref="BenchPoints.Press"/>).</summary>
    private TakenPlace TakenAt(Vector2 at, ReadOnlySpan<Vector2> marks)
    {
        if (BenchPoints.Press(at, marks, []) is { Target: BenchTarget.Point } mark) return new(BenchTarget.Point, mark.Index, null);
        var (page, view) = (BenchPageNow(), BenchView.Of(_camera));
        var parts = World.Parts.Where(part => part.Visible && InChosenLayer(part)).OrderBy(part => view.Depth(part.GlobalPosition)).ToArray();
        var shapes = parts.Select(part => BenchPoints.Shape(page, Outline(part, view))).ToArray();
        var press = BenchPoints.Press(at, [], shapes);
        return new(press.Target, press.Index, press.Target == BenchTarget.Part ? parts[press.Index] : null);
    }

    private MachinePart? PartAt(Vector2 at) => TakenAt(at, []).Part;

    private static ImmutableArray<Vector2> Outline(MachinePart part, BenchView view)
    {
        Vector2[] corners = [.. Corners(part).Select(view.On)];
        // The engine closes the outline with its first corner.
        return corners.Length < 3 ? [.. corners] : [.. Geometry2D.ConvexHull(corners).Distinct()];
    }
}
