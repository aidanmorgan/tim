using Godot;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>One thing to draw over the bench, in layout units.</summary>
internal abstract record BenchPaint;
internal sealed record BenchFill(ImmutableArray<Vector2> Outline, Color Colour) : BenchPaint;
internal sealed record BenchLine(ImmutableArray<Vector2> Line, Color Colour, float Width) : BenchPaint;
internal sealed record BenchWords(Rect2 Place, string Words) : BenchPaint;

/// <summary>Collects what is drawn over the bench while the player connects parts: points, marks, the strand in hand and names
/// (visual-and-ux-design.md, "Connection Kinds"). Whatever the order it is told, strands lie over the thin lines, marks over strands,
/// names over marks, and the name at the finger over everything.</summary>
internal sealed class BenchPicture
{
    public static readonly Color Edge = new("#293954"), Open = new("#fff8e9"), Lit = new("#efffbd"), Refused = new("#de7058");
    private const float EdgeWidth = 2, LineWidth = 1.5f, RimWidth = 5, SymbolWidth = 2, Round = 6;

    private readonly ImmutableArray<BenchPaint>.Builder _lines = ImmutableArray.CreateBuilder<BenchPaint>(),
        _strands = ImmutableArray.CreateBuilder<BenchPaint>(), _marks = ImmutableArray.CreateBuilder<BenchPaint>(),
        _names = ImmutableArray.CreateBuilder<BenchPaint>(), _finger = ImmutableArray.CreateBuilder<BenchPaint>();

    public ImmutableArray<BenchPaint> Paints => [.. _lines, .. _strands, .. _marks, .. _names, .. _finger];

    /// <summary>The mark of a socket, or of a part that has sockets that fit. One that only takes is open; every other is filled.</summary>
    public void Mark(ConnectionKind kind, WorkshopPortDirection direction, Vector2 at, bool lit)
    {
        if (lit)
        {
            _marks.Add(new BenchFill(Disc(at, BenchPoints.MarkReach), Edge));
            _marks.Add(new BenchFill(Disc(at, BenchPoints.MarkReach - 1), Lit));
        }
        var takes = direction == WorkshopPortDirection.Input;
        var outline = Moved(kind.Outline, at);
        _marks.Add(new BenchFill(outline, kind.Colour));
        if (takes) _marks.Add(new BenchFill(Moved([.. kind.Outline.Select(corner => corner * (1 - RimWidth / BenchPoints.MarkReach))], at), Open));
        _marks.Add(new BenchLine(Closed(outline), Edge, EdgeWidth));
        // Navy shows on every colour but navy.
        var symbol = !takes && kind.Colour == Edge ? Open : Edge;
        foreach (var line in kind.Symbol) _marks.Add(new BenchLine(Moved(line, at), symbol, SymbolWidth));
    }

    /// <summary>A point of a part: its mark, the thin line to its true socket, and its name.</summary>
    public void Point(ConnectionKind kind, WorkshopPortDirection direction, StandingPoint point, Vector2 socket, string name, bool lit)
    {
        _lines.Add(new BenchLine([socket, point.At], Edge, LineWidth));
        Mark(kind, direction, point.At, lit);
        Name(_names, point.Name, name, Edge, 1);
    }

    /// <summary>The strand in hand, from its point to the finger or to the mark it has snapped to.</summary>
    public void Strand(ConnectionKind kind, Vector2 from, Vector2 to)
    {
        var aside = (to - from).Orthogonal().Normalized() * kind.StrandGap / 2;
        ImmutableArray<Vector2> sides = kind.StrandGap > 0 ? [aside, -aside] : [Vector2.Zero];
        foreach (var side in sides) _strands.Add(new BenchLine([from + side, to + side], Edge, kind.StrandWidth + EdgeWidth));
        foreach (var side in sides) _strands.Add(new BenchLine([from + side, to + side], kind.Colour, kind.StrandWidth));
    }

    /// <summary>What would be taken, or why it does not fit, at the finger (<see cref="BenchPoints.AtFinger"/>).</summary>
    public void AtFinger(Rect2 place, string words, bool refused) => Name(_finger, place, words, refused ? Refused : Edge, refused ? 2 : 1);

    private static void Name(ImmutableArray<BenchPaint>.Builder layer, Rect2 place, string words, Color edge, float width)
    {
        var ground = Rounded(place);
        layer.Add(new BenchFill(ground, Open));
        layer.Add(new BenchLine(Closed(ground), edge, width));
        layer.Add(new BenchWords(place, words));
    }

    private static ImmutableArray<Vector2> Moved(ImmutableArray<Vector2> line, Vector2 by) => [.. line.Select(at => at + by)];
    private static ImmutableArray<Vector2> Closed(ImmutableArray<Vector2> outline) => [.. outline, outline[0]];
    private static ImmutableArray<Vector2> Disc(Vector2 at, float radius) =>
        [.. Enumerable.Range(0, 32).Select(i => at + Vector2.FromAngle(Mathf.Tau * i / 32) * radius)];

    private static ImmutableArray<Vector2> Rounded(Rect2 place)
    {
        var round = Mathf.Min(Round, Mathf.Min(place.Size.X, place.Size.Y) / 2);
        var inner = place.Grow(-round);
        Vector2[] corners = [inner.End, new(inner.Position.X, inner.End.Y), inner.Position, new(inner.End.X, inner.Position.Y)];
        return [.. corners.SelectMany((corner, turn) => Enumerable.Range(0, 5)
            .Select(i => corner + Vector2.FromAngle(Mathf.Pi / 2 * (turn + i / 4f)) * round))];
    }
}

/// <summary>Draws a picture over the bench and takes no press: what a press means is decided by <see cref="BenchPoints.Press"/>.</summary>
public partial class BenchDrawing : Control
{
    private const int NameSize = 14;
    private static readonly Vector2 NameRoom = new(12, 6);
    private ImmutableArray<BenchPaint> _paints = [];

    public BenchDrawing() => MouseFilter = MouseFilterEnum.Ignore;

    /// <summary>The place that a written name takes, with a little room around it.</summary>
    internal static Vector2 NameBox(string name) =>
        ThemeDB.Singleton.FallbackFont.GetStringSize(name, HorizontalAlignment.Left, -1, NameSize) + NameRoom;

    /// <summary>Replaces what is shown.</summary>
    internal void Paint(BenchPicture picture)
    {
        _paints = picture.Paints;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var font = ThemeDB.Singleton.FallbackFont;
        foreach (var paint in _paints)
            switch (paint)
            {
                case BenchFill fill: DrawColoredPolygon([.. fill.Outline], fill.Colour); break;
                case BenchLine line: DrawPolyline([.. line.Line], line.Colour, line.Width, true); break;
                case BenchWords words:
                    DrawString(font, words.Place.Position + NameRoom / 2 + new Vector2(0, font.GetAscent(NameSize)), words.Words,
                        HorizontalAlignment.Left, -1, NameSize, BenchPicture.Edge);
                    break;
            }
    }
}
