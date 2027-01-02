using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>One thing to draw over the bench, in layout units.</summary>
internal abstract record BenchPaint;
internal sealed record BenchFill(ImmutableArray<Vector2> Outline, Color Colour) : BenchPaint;
internal sealed record BenchLine(ImmutableArray<Vector2> Line, Color Colour, float Width) : BenchPaint;
internal sealed record BenchWords(Rect2 Place, string Words) : BenchPaint;

/// <summary>How a mark stands out: as it is, in a ring because it can be taken, in a wide ring because a click takes it now, or faint because
/// the strand in hand does not fit.</summary>
internal enum MarkLook { Plain, Lit, Aimed, Faint }

/// <summary>Collects what stands over the bench: points, marks and names while the player connects parts (visual-and-ux-design.md,
/// "Connection Kinds"), and the name of a part that the line calls marked (player-experience.md, "Lessons"). Whatever the order it is told, marks lie over the thin lines, and names over marks.</summary>
internal sealed class BenchPicture
{
    public static readonly Color Edge = new("#293954"), Open = new("#fff8e9"), Lit = new("#efffbd");
    public const float EdgeWidth = 2;
    private const float LineWidth = 1.5f, RimWidth = 5, SymbolWidth = 2, Round = 6, AimedReach = BenchPoints.MarkReach + 4;

    private readonly ImmutableArray<BenchPaint>.Builder _lines = ImmutableArray.CreateBuilder<BenchPaint>(),
        _marks = ImmutableArray.CreateBuilder<BenchPaint>(), _names = ImmutableArray.CreateBuilder<BenchPaint>();

    public ImmutableArray<BenchPaint> Paints => [.. _lines, .. _marks, .. _names];

    /// <summary>The mark of a socket. One that only takes is open; every other is filled.</summary>
    public void Mark(ConnectionKind kind, WorkshopPortDirection direction, Vector2 at, MarkLook look)
    {
        var takes = direction == WorkshopPortDirection.Input;
        // Navy shows on every colour but navy.
        var symbol = !takes && kind.Colour == Edge ? Open : Edge;
        Stand(kind, at, takes, look, kind.Symbol.Select(line => new BenchLine(Moved(line, at), symbol, SymbolWidth)));
    }

    /// <summary>One mark for all points of a part that have no room of their own, with their number.</summary>
    public void Group(ConnectionKind kind, Vector2 at, int count, MarkLook look)
    {
        var words = count.ToString(CultureInfo.InvariantCulture);
        var size = BenchDrawing.NameBox(words, float.PositiveInfinity);
        Stand(kind, at, true, look, [new BenchWords(new(at - size / 2, size), words)]);
    }

    /// <summary>The thin line to a mark, from its socket when it has moved aside or from its name when that stands off.</summary>
    public void Lead(Vector2 from, Vector2 mark) => _lines.Add(new BenchLine([from, mark], Edge, LineWidth));

    /// <summary>The name of a point or of a marked part. That of the mark that a click takes is lit like the mark, and so is that of a marked
    /// part.</summary>
    public void Label(Rect2 place, string words, bool aimed) =>
        _names.AddRange(aimed ? Name(place, words, Lit, Edge, 2) : Name(place, words, Open, Edge, 1));

    private void Stand(ConnectionKind kind, Vector2 at, bool open, MarkLook look, IEnumerable<BenchPaint> symbol)
    {
        if (look == MarkLook.Lit) Ring(at, BenchPoints.MarkReach, 1);
        if (look == MarkLook.Aimed) Ring(at, AimedReach, 2);
        var outline = Moved(kind.Outline, at);
        BenchPaint[] mark = [new BenchFill(outline, kind.Colour),
            .. open ? [new BenchFill(Moved([.. kind.Outline.Select(corner => corner * (1 - RimWidth / BenchPoints.MarkReach))], at), Open)] : (BenchPaint[])[],
            new BenchLine(Closed(outline), Edge, EdgeWidth), .. symbol];
        _marks.AddRange(look == MarkLook.Faint ? mark.Select(Faint) : mark);
    }

    /// <summary>A bright ring round a mark, with an edge.</summary>
    private void Ring(Vector2 at, float reach, float edge)
    {
        _marks.Add(new BenchFill(Disc(at, reach), Edge));
        _marks.Add(new BenchFill(Disc(at, reach - edge), Lit));
    }

    /// <summary>At a third of its strength, as the parts that do not fit are.</summary>
    private static BenchPaint Faint(BenchPaint paint) => paint switch
    {
        BenchFill fill => fill with { Colour = new(fill.Colour, 1 / 3f) },
        BenchLine line => line with { Colour = new(line.Colour, 1 / 3f) },
        _ => paint
    };

    /// <summary>Words on an opaque ground, or nothing where there are none.</summary>
    public static ImmutableArray<BenchPaint> Name(Rect2 place, string words, Color colour, Color edge, float width)
    {
        if (words.Length == 0) return [];
        var ground = Rounded(place);
        return [new BenchFill(ground, colour), new BenchLine(Closed(ground), edge, width), new BenchWords(place, words)];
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

/// <summary>What shows a strand under the pointer or a chosen one, along its whole length and in front of everything
/// (visual-and-ux-design.md, "Connection Kinds").</summary>
internal sealed class StrandPicture
{
    private const float Beside = 4, EndReach = 17, EndInner = 11;
    private readonly ImmutableArray<BenchPaint>.Builder _bands = ImmutableArray.CreateBuilder<BenchPaint>(), _rings = ImmutableArray.CreateBuilder<BenchPaint>();

    public ImmutableArray<BenchPaint> Paints => [.. _bands, .. _rings];

    /// <summary>The light band of one strand with the strand itself on it. A chosen one has an edge too.</summary>
    /// <param name="width">How wide the strand is drawn on the page.</param>
    public void Band(ReadOnlySpan<StrandPiece> pieces, Color colour, float width, bool chosen)
    {
        if (pieces.Length == 0) return;
        var line = ImmutableArray.CreateBuilder<Vector2>(pieces.Length + 1);
        line.Add(pieces[0].From);
        // A piece that points at the player has no length on the page, and a line cannot turn in one place.
        foreach (var piece in pieces) if (piece.To.DistanceTo(line[^1]) > .1f) line.Add(piece.To);
        if (line.Count < 2) return;
        var way = line.ToImmutable();
        if (chosen) _bands.Add(new BenchLine(way, BenchPicture.Edge, width + 2 * (Beside + BenchPicture.EdgeWidth)));
        _bands.Add(new BenchLine(way, BenchPicture.Lit, width + 2 * Beside));
        _bands.Add(new BenchLine(way, colour, width));
    }

    /// <summary>The ring at an end of the chosen strand, as large as that of a lit mark and open in the middle.</summary>
    public void Ring(Vector2 at)
    {
        const float Middle = (EndReach + EndInner) / 2, Width = EndReach - EndInner;
        ImmutableArray<Vector2> circle = [.. Enumerable.Range(0, 33).Select(i => at + Vector2.FromAngle(Mathf.Tau * i / 32) * Middle)];
        _rings.Add(new BenchLine(circle, BenchPicture.Edge, Width));
        _rings.Add(new BenchLine(circle, BenchPicture.Lit, Width - BenchPicture.EdgeWidth));
    }
}

/// <summary>What moves with the finger: the strand in hand, and the words about what it would do there.</summary>
internal sealed class HandPicture
{
    public static readonly Color Refused = new("#de7058");

    public ImmutableArray<BenchPaint> Strands { get; private set; } = [];
    public ImmutableArray<BenchPaint> Words { get; private set; } = [];

    /// <summary>The strand in hand, from its first point over those that it lies over to the finger or to the mark it has snapped to.</summary>
    public void Strand(ConnectionKind kind, params ImmutableArray<Vector2> way)
    {
        var sides = way.Zip(way.Skip(1)).SelectMany(piece =>
        {
            var (from, to) = piece;
            var aside = (to - from).Orthogonal().Normalized() * kind.StrandGap / 2;
            ImmutableArray<Vector2> beside = kind.StrandGap > 0 ? [aside, -aside] : [Vector2.Zero];
            return beside.Select(side => ImmutableArray.Create(from + side, to + side));
        }).ToArray();
        Strands = [.. Strands, .. sides.Select(side => new BenchLine(side, BenchPicture.Edge, kind.StrandWidth + BenchPicture.EdgeWidth)),
            .. sides.Select(side => new BenchLine(side, kind.Colour, kind.StrandWidth))];
    }

    /// <summary>What would be taken, or why it does not fit, at the finger (<see cref="BenchPoints.AtFinger"/>).</summary>
    public void AtFinger(Rect2 place, string words, bool refused) =>
        Words = BenchPicture.Name(place, words, BenchPicture.Open, refused ? Refused : BenchPicture.Edge, refused ? 2 : 1);
}

/// <summary>Draws the pictures over the bench and takes no press: what a press means is decided by <see cref="BenchPoints.Press"/>. The
/// strand lies under everything else and the words at the finger over it, each on a sheet of its own, so that a moving finger draws no
/// mark again.</summary>
public partial class BenchDrawing : Control
{
    private const int NameSize = 14;
    private static readonly Vector2 NameRoom = new(12, 6);
    private readonly Sheet _bands, _strand, _still, _words;

    public BenchDrawing()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        (_bands, _strand, _still, _words) = (Over(), Over(), Over(), Over());
    }

    /// <summary>A sheet over those that are there already.</summary>
    private Sheet Over()
    {
        var control = new Control { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(control);
        return new(control);
    }

    /// <summary>All that is shown, from the bottom to the top.</summary>
    internal ImmutableArray<BenchPaint> Paints => [.. _bands.Paints, .. _strand.Paints, .. _still.Paints, .. _words.Paints];

    /// <summary>Replaces the bands of the strand under the pointer and of the chosen one.</summary>
    internal void Band(StrandPicture picture) => _bands.Show(picture.Paints);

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
                    default: throw new System.Diagnostics.UnreachableException($"The bench cannot draw a {paint.GetType().Name}.");
                }
        }
    }
}
