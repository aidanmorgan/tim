using System.Collections.Immutable;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What is drawn over the bench while the player connects parts (PLAY-CONNECT-1b: A37 and "Connection Kinds" of the visual
/// design). The page does not use the drawing yet.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class BenchDrawingTests(NativeSceneFixture godot)
{
    private static readonly Vector2 Here = new(100, 100), There = new(200, 140);
    private static readonly Color Navy = new("#293954"), Cream = new("#fff8e9");

    public static TheoryData<WorkshopConnectionDomain> Domains() => [.. Enum.GetValues<WorkshopConnectionDomain>()];

    private static ImmutableArray<BenchPaint> Drawn(Action<BenchPicture> tell)
    {
        var picture = new BenchPicture();
        tell(picture);
        return picture.Paints;
    }

    /// <summary>Colour is never the only difference between two kinds. failure: a colour-blind player cannot tell power from rope.</summary>
    [Fact]
    public void EveryKindHasItsOwnWordColourShapeSymbolAndStrand()
    {
        var kinds = Enum.GetValues<WorkshopConnectionDomain>().Select(ConnectionKinds.Of).ToArray();
        Assert.Distinct(kinds.Select(kind => kind.Word));
        Assert.Distinct(kinds.Select(kind => kind.Colour));
        Assert.Distinct(kinds.Select(kind => kind.Outline.Length));
        Assert.Distinct(kinds.Select(kind => (kind.StrandWidth, kind.StrandGap)));
        Assert.All(kinds, kind => Assert.NotEmpty(kind.Symbol));
        Assert.Throws<ArgumentOutOfRangeException>(() => ConnectionKinds.Of((WorkshopConnectionDomain)99));
    }

    /// <summary>A giving mark is filled with the kind's colour, a taking one is open. failure: the player tries to connect two parts that
    /// both take.</summary>
    [Theory]
    [MemberData(nameof(Domains))]
    public void AMarkShowsWhetherItsSocketTakes(WorkshopConnectionDomain domain)
    {
        var kind = ConnectionKinds.Of(domain);
        Color Ground(WorkshopPortDirection direction) => Drawn(picture => picture.Mark(kind, direction, Here, false)).OfType<BenchFill>().Last().Colour;
        Assert.Equal(kind.Colour, Ground(WorkshopPortDirection.Output));
        Assert.Equal(kind.Colour, Ground(WorkshopPortDirection.Bidirectional));
        Assert.Equal(Cream, Ground(WorkshopPortDirection.Input));
    }

    /// <summary>Every line of a mark stands out from the ground under it. failure: the arrow of a giving turning mark is navy on navy.</summary>
    [Theory]
    [MemberData(nameof(Domains))]
    public void TheSymbolOfAMarkCanBeSeenOnItsGround(WorkshopConnectionDomain domain)
    {
        foreach (var direction in Enum.GetValues<WorkshopPortDirection>())
        {
            var paints = Drawn(picture => picture.Mark(ConnectionKinds.Of(domain), direction, Here, false));
            var ground = paints.OfType<BenchFill>().Last().Colour;
            Assert.All(paints.OfType<BenchLine>().Skip(1), line => Assert.NotEqual(ground, line.Colour));
        }
    }

    /// <summary>A mark is no more than 28 units wide, and with its ring no more than the place that the points keep free for it. failure:
    /// marks 48 apart, or a mark and its name, overlap.</summary>
    [Theory]
    [MemberData(nameof(Domains))]
    public void AMarkKeepsToItsPlace(WorkshopConnectionDomain domain)
    {
        foreach (var direction in Enum.GetValues<WorkshopPortDirection>())
            foreach (var (lit, reach) in new[] { (false, 14f), (true, BenchPoints.MarkReach) })
                foreach (var paint in Drawn(picture => picture.Mark(ConnectionKinds.Of(domain), direction, Here, lit)))
                {
                    var (line, half) = paint switch
                    {
                        BenchFill fill => (fill.Outline, 0f),
                        BenchLine drawn => (drawn.Line, drawn.Width / 2),
                        _ => throw new InvalidOperationException(paint.ToString())
                    };
                    Assert.All(line, at => Assert.True(MathF.Max(MathF.Abs(at.X - Here.X), MathF.Abs(at.Y - Here.Y)) + half <= reach + .01f,
                        $"{domain} {direction} reaches {at - Here}"));
                }
    }

    /// <summary>What the player aims at lies on top, whatever the page tells first. failure: the strand in hand hides the mark it runs to,
    /// or a point's name hides what would be taken.</summary>
    [Fact]
    public void MarksLieOverStrandsAndTheNameAtTheFingerOverEverything()
    {
        var kind = ConnectionKinds.Of(WorkshopConnectionDomain.Electrical);
        var paints = Drawn(picture =>
        {
            picture.AtFinger(new(0, 0, 80, 20), "Lamp: Power in", false);
            picture.Point(kind, WorkshopPortDirection.Output, new(0, Here, new(120, 90, 60, 20)), Here + new Vector2(0, 40), "Power out", true);
            picture.Strand(kind, Here, There);
        });
        var order = paints.ToList();
        var line = order.FindIndex(paint => paint is BenchLine { Line: var at } && at.Contains(Here + new Vector2(0, 40)));
        var strand = order.FindIndex(paint => paint is BenchLine { Line: var at } && at.Contains(There));
        var mark = order.FindIndex(paint => paint is BenchFill);
        var name = order.FindIndex(paint => paint is BenchWords { Words: "Power out" });
        Assert.True(line >= 0 && line < strand && strand < mark && mark < name);
        Assert.Equal("Lamp: Power in", Assert.IsType<BenchWords>(order[^1]).Words);
    }

    /// <summary>The strand runs from the point to the finger, in the kind's colour with a navy edge; turning has two strands beside each
    /// other. failure: a pale strand is lost on the pale bench, or a belt looks like a wire.</summary>
    [Theory]
    [MemberData(nameof(Domains))]
    public void AStrandRunsFromThePointToTheFinger(WorkshopConnectionDomain domain)
    {
        var kind = ConnectionKinds.Of(domain);
        var lines = Drawn(picture => picture.Strand(kind, Here, There)).Cast<BenchLine>().ToArray();
        var strands = domain == WorkshopConnectionDomain.Mechanical ? 2 : 1;
        Assert.Equal(2 * strands, lines.Length);
        Assert.All(lines[..strands], edge => Assert.Equal(Navy, edge.Colour));
        Assert.All(lines[strands..], strand => Assert.Equal(kind.Colour, strand.Colour));
        Assert.True(lines[0].Width > lines[^1].Width);
        Assert.Equal(Here, lines[strands..].Aggregate(Vector2.Zero, (sum, strand) => sum + strand.Line[0]) / strands);
        Assert.Equal(There, lines[strands..].Aggregate(Vector2.Zero, (sum, strand) => sum + strand.Line[^1]) / strands);
    }

    /// <summary>A refusal has the coral edge that a plain name does not have.</summary>
    [Theory]
    [InlineData(false, "#293954")]
    [InlineData(true, "#de7058")]
    public void ARefusalStandsOut(bool refused, string edge) => Assert.Equal(new Color(edge), Assert.Single(
        Drawn(picture => picture.AtFinger(new(0, 0, 80, 20), "This part takes something else.", refused)).OfType<BenchLine>()).Colour);

    /// <summary>A37. Wherever the finger is, and wherever the mark it has snapped to lies within its reach, the words are whole on the page
    /// and clear of both. failure: at an edge of a phone the words leave the page or lie under the finger.</summary>
    [Theory]
    [InlineData(343, 763), InlineData(763, 343), InlineData(267, 473), InlineData(473, 267), InlineData(1440, 900)]
    public void TheWordsAtTheFingerAreWholeAndClearOfIt(float width, float height)
    {
        var page = new Vector2(width, height);
        Vector2?[] marks = [null, new(0, 0), new(24, 0), new(-24, 0), new(0, 24), new(0, -24), new(17, -17)];
        foreach (var words in new Vector2[] { new(60, 26), new(200, 26), new(240, 46) })
            for (var x = 0f; x <= width; x += width / 24)
                for (var y = 0f; y <= height; y += height / 24)
                    foreach (var mark in marks)
                    {
                        var finger = new Vector2(x, y);
                        var place = BenchPoints.AtFinger(page, finger, finger + mark, words);
                        var where = $"finger {finger}, mark {mark}, words {place}";
                        Assert.True(new Rect2(Vector2.Zero, page).Grow(.01f).Encloses(place), $"{where}: off the page");
                        Assert.True(Distance(place, finger) >= 27.9f, $"{where}: under the finger");
                        if (mark is { } by) Assert.True(Distance(place, finger + by) >= 27.9f, $"{where}: on the mark");
                    }
        static float Distance(Rect2 place, Vector2 at) => at.DistanceTo(at.Clamp(place.Position, place.End));
    }

    /// <summary>Away from the top edge the words stand above the finger, where the hand does not cover them.</summary>
    [Fact]
    public void TheWordsStandAboveTheFingerAndAtTheTopBesideIt()
    {
        Vector2 page = new(343, 763), words = new(80, 26);
        Assert.True(BenchPoints.AtFinger(page, new(170, 400), null, words).End.Y < 400);
        Assert.True(BenchPoints.AtFinger(page, new(40, 20), null, words).Position.X > 40);
        Assert.True(BenchPoints.AtFinger(page, new(300, 20), null, words).End.X < 300);
    }

    /// <summary>The engine draws every kind of paint without an error, and the drawing takes no press from the bench under it.</summary>
    [Fact]
    public void ThePageDrawsAPictureAndPressesPassThroughIt()
    {
        var drawing = new BenchDrawing { Size = new(400, 300) };
        try
        {
            godot.Tree.Root.AddChild(drawing);
            var drawn = 0;
            drawing.Draw += () => drawn++;
            var picture = new BenchPicture();
            foreach (var domain in Enum.GetValues<WorkshopConnectionDomain>())
            {
                picture.Strand(ConnectionKinds.Of(domain), Here, There);
                picture.Point(ConnectionKinds.Of(domain), WorkshopPortDirection.Input, new(0, Here, new(120, 90, 60, 20)), There, "Power in", true);
            }
            picture.AtFinger(new(new(10, 10), BenchDrawing.NameBox("Lamp: Power in")), "Lamp: Power in", true);
            drawing.Paint(picture);
            godot.Engine.Iteration();
            Assert.True(drawn > 0);
            Assert.Equal(Control.MouseFilterEnum.Ignore, drawing.MouseFilter);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { drawing.Free(); }
    }
}
