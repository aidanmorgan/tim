using Godot;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions;

/// <summary>Where the tools of a selected part and Run stand on a drawer page (player-experience.md, rule 1.5). An open panel ends at
/// <paramref name="PanelsEnd"/>, above the tools.</summary>
internal readonly record struct ToolRow(ImmutableArray<Rect2> Tools, Rect2 Run, float PanelsEnd)
{
    public const float ToolWidth = 60, CancelWidth = 96;
    /// <summary>"Settings" fits in this width at 12 units.</summary>
    public const float NarrowestTool = 44;
    private const float Height = 48, Gap = 8, LowPage = 500;
    private const int MostTools = 5;

    /// <summary>On a low page the tools stand to the left of Run where five of them fit, else above it. Run stands where five tools
    /// leave it, also without a tool, so that it does not move under a finger when a part is selected.</summary>
    public static ToolRow Place(Vector2 page, Rect2 run, int count, float width = ToolWidth)
    {
        run.Position = new(Mathf.Min(run.Position.X, page.X - Gap - run.Size.X), run.Position.Y);
        var room = (page.X - run.Size.X - 3 * Gap) / MostTools;
        if (page.Y < LowPage && room >= NarrowestTool)
        {
            run.Position = new(Mathf.Max(run.Position.X, 2 * Gap + MostTools * Mathf.Min(ToolWidth, room)), run.Position.Y);
            var narrow = Mathf.Min(width, count > 1 ? room : MostTools * room);
            return Row(run.Position.X - Gap - count * narrow, run.Position.Y, narrow);
        }
        width = Mathf.Min(width, (page.X - 2 * Gap) / count);
        var all = count * width;
        // On a narrow page the tools fill the width, and rounding may leave their right end a hair short of it.
        var left = Mathf.Max(Gap, Mathf.Min(run.Position.X + run.Size.X / 2 - all / 2, page.X - Gap - all));
        return Row(left, run.Position.Y - Gap - Height, width);

        ToolRow Row(float start, float top, float each) =>
            new([.. Enumerable.Range(0, count).Select(i => new Rect2(start + i * each, top, each, Height))], run, top - Gap);
    }
}
