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

/// <summary>Collects what stands over the bench while the player connects parts: points, marks and names (visual-and-ux-design.md,
/// "Connection Kinds"). Whatever the order it is told, marks lie over the thin lines, and names over marks.</summary>
internal sealed class BenchPicture
{
    public static readonly Color Edge = new("#293954"), Open = new("#fff8e9"), Lit = new("#efffbd");
    public const float EdgeWidth = 2;
    private const float LineWidth = 1.5f, RimWidth = 5, SymbolWidth = 2, Round = 6;

    private readonly ImmutableArray<BenchPaint>.Builder _lines = ImmutableArray.CreateBuilder<BenchPaint>(),
        _marks = ImmutableArray.CreateBuilder<BenchPaint>(), _names = ImmutableArray.CreateBuilder<BenchPaint>();

    public ImmutableArray<BenchPaint> Paints => [.. _lines, .. _marks, .. _names];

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
        _names.AddRange(Name(point.Name, name, Edge, 1));
    }

    /// <summary>Words on an opaque ground, or nothing where there are none.</summary>
    public static ImmutableArray<BenchPaint> Name(Rect2 place, string words, Color edge, float width)
    {
        if (words.Length == 0) return [];
        var ground = Rounded(place);
        return [new BenchFill(ground, Open), new BenchLine(Closed(ground), edge, width), new BenchWords(place, words)];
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

/// <summary>What moves with the finger: the strand in hand, and the words about what it would do there.</summary>
internal sealed class HandPicture
{
    public static readonly Color Refused = new("#de7058");

    public ImmutableArray<BenchPaint> Strands { get; private set; } = [];
    public ImmutableArray<BenchPaint> Words { get; private set; } = [];

    /// <summary>The strand in hand, from its point to the finger or to the mark it has snapped to.</summary>
    public void Strand(ConnectionKind kind, Vector2 from, Vector2 to)
    {
        var aside = (to - from).Orthogonal().Normalized() * kind.StrandGap / 2;
        ImmutableArray<Vector2> sides = kind.StrandGap > 0 ? [aside, -aside] : [Vector2.Zero];
        BenchLine Side(Vector2 side, Color colour, float width) => new([from + side, to + side], colour, width);
        Strands = [.. Strands, .. sides.Select(side => Side(side, BenchPicture.Edge, kind.StrandWidth + BenchPicture.EdgeWidth)),
            .. sides.Select(side => Side(side, kind.Colour, kind.StrandWidth))];
    }

    /// <summary>What would be taken, or why it does not fit, at the finger (<see cref="BenchPoints.AtFinger"/>).</summary>
    public void AtFinger(Rect2 place, string words, bool refused) =>
        Words = BenchPicture.Name(place, words, refused ? Refused : BenchPicture.Edge, refused ? 2 : 1);
}

/// <summary>Draws the pictures over the bench and takes no press: what a press means is decided by <see cref="BenchPoints.Press"/>. The
/// strand lies under everything else and the words at the finger over it, each on a sheet of its own, so that a moving finger draws no
/// mark again.</summary>
public partial class BenchDrawing : Control
{
    private const int NameSize = 14;
    private static readonly Vector2 NameRoom = new(12, 6);
    private readonly Sheet _strand, _still, _words;

    public BenchDrawing()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        (_strand, _still, _words) = (Over(), Over(), Over());
    }

    /// <summary>A sheet over those that are there already.</summary>
    private Sheet Over()
    {
        var control = new Control { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(control);
        return new(control);
    }

    /// <summary>All that is shown, from the bottom to the top.</summary>
    internal ImmutableArray<BenchPaint> Paints => [.. _strand.Paints, .. _still.Paints, .. _words.Paints];

    /// <summary>The place that words take on a page that wide, with a little room around them.</summary>
    internal static Vector2 NameBox(string words, float page)
    {
        using var set = Set(words, page - NameRoom.X);
        var size = set.GetSize();
        return new Vector2(Mathf.Min(size.X, page - NameRoom.X), size.Y) + NameRoom;
    }

    /// <summary>Replaces what stands on the bench.</summary>
    internal void Paint(BenchPicture picture) => _still.Show(picture.Paints);

    /// <summary>Replaces what moves with the finger.</summary>
    internal void Hold(HandPicture hand)
    {
        _strand.Show(hand.Strands);
        _words.Show(hand.Words);
    }

    /// <summary>The words as they are measured and drawn. Words too long for the width take more lines. The width is a little more than was
    /// asked for, so that the same words break in the same places in their own box.</summary>
    private static TextParagraph Set(string words, float width)
    {
        var set = new TextParagraph { Width = width + .5f };
        set.AddString(words, ThemeDB.Singleton.FallbackFont, NameSize);
        return set;
    }

    /// <summary>A layer that is drawn again each time it is shown something, and not when the others are.</summary>
    private sealed class Sheet
    {
        private readonly Control _control;
        public ImmutableArray<BenchPaint> Paints { get; private set; } = [];

        public Sheet(Control control)
        {
            _control = control;
            _control.Draw += Draw;
        }

        public void Show(ImmutableArray<BenchPaint> paints)
        {
            if (Paints.IsEmpty && paints.IsEmpty) return;
            Paints = paints;
            _control.QueueRedraw();
        }

        private void Draw()
        {
            foreach (var paint in Paints)
                switch (paint)
                {
                    case BenchFill fill: _control.DrawColoredPolygon([.. fill.Outline], fill.Colour); break;
                    case BenchLine line: _control.DrawPolyline([.. line.Line], line.Colour, line.Width, true); break;
                    case BenchWords words:
                        using (var set = Set(words.Words, words.Place.Size.X - NameRoom.X))
                            set.Draw(_control.GetCanvasItem(), words.Place.Position + NameRoom / 2, BenchPicture.Edge);
                        break;
                }
        }
    }
}
