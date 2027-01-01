using System.Collections.Immutable;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What is drawn over the bench while the player connects parts (PLAY-CONNECT-1b: A37 and "Connection Kinds" of the visual
/// design).</summary>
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

    private static HandPicture InHand(Action<HandPicture> tell)
    {
        var hand = new HandPicture();
        tell(hand);
        return hand;
    }

    /// <summary>A point as the page shows it when it has moved aside: a lit mark, the line to its socket, and its name.</summary>
    private static void Point(BenchPicture picture, ConnectionKind kind, Vector2 socket, string name)
    {
        picture.Lead(socket, Here);
        picture.Mark(kind, WorkshopPortDirection.Output, Here, MarkLook.Lit);
        picture.Label(new(120, 90, 60, 20), name, false);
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
        Color Ground(WorkshopPortDirection direction) => Drawn(picture => picture.Mark(kind, direction, Here, MarkLook.Plain)).OfType<BenchFill>().Last().Colour;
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
            var paints = Drawn(picture => picture.Mark(ConnectionKinds.Of(domain), direction, Here, MarkLook.Plain));
            var ground = paints.OfType<BenchFill>().Last().Colour;
            Assert.All(paints.OfType<BenchLine>().Skip(1), line => Assert.NotEqual(ground, line.Colour));
        }
    }

    /// <summary>A mark is no more than 28 units wide, and with its ring no more than the place that the points keep free for it. The wide ring
    /// of the one that a click takes ends where names begin. failure: marks 48 apart, or a mark and its name, overlap.</summary>
    [Theory]
    [MemberData(nameof(Domains))]
    public void AMarkKeepsToItsPlace(WorkshopConnectionDomain domain)
    {
        foreach (var direction in Enum.GetValues<WorkshopPortDirection>())
            foreach (var (look, reach) in new[] { (MarkLook.Plain, 14f), (MarkLook.Lit, BenchPoints.MarkReach), (MarkLook.Aimed, 21f) })
                foreach (var paint in Drawn(picture => picture.Mark(ConnectionKinds.Of(domain), direction, Here, look)))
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
        var picture = new BenchPicture();
        Point(picture, kind, Here + new Vector2(0, 40), "Power out");
        var drawing = new BenchDrawing();
        drawing.Hold(InHand(hand =>
        {
            hand.AtFinger(new(0, 0, 80, 20), "Lamp: Power in", false);
            hand.Strand(kind, Here, There);
        }));
        drawing.Paint(picture);
        var order = drawing.Paints.ToList();
        drawing.Free();
        var line = order.FindIndex(paint => paint is BenchLine { Line: var at } && at.Contains(Here + new Vector2(0, 40)));
        var strand = order.FindIndex(paint => paint is BenchLine { Line: var at } && at.Contains(There));
        var mark = order.FindIndex(paint => paint is BenchFill);
        var name = order.FindIndex(paint => paint is BenchWords { Words: "Power out" });
        Assert.True(line >= 0 && line < mark && strand >= 0 && strand < mark && mark < name);
        Assert.Equal("Lamp: Power in", Assert.IsType<BenchWords>(order[^1]).Words);
    }

    /// <summary>The strand runs from the point to the finger, in the kind's colour with a navy edge; turning has two strands beside each
    /// other. failure: a pale strand is lost on the pale bench, or a belt looks like a wire.</summary>
    [Theory]
    [MemberData(nameof(Domains))]
    public void AStrandRunsFromThePointToTheFinger(WorkshopConnectionDomain domain)
    {
        var kind = ConnectionKinds.Of(domain);
        var lines = InHand(hand => hand.Strand(kind, Here, There)).Strands.Cast<BenchLine>().ToArray();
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
        InHand(hand => hand.AtFinger(new(0, 0, 80, 20), "This part takes something else.", refused)).Words.OfType<BenchLine>()).Colour);

    /// <summary>A name without words draws no empty box.</summary>
    [Fact]
    public void AnEmptyNameDrawsNothing()
    {
        Assert.Empty(InHand(hand => hand.AtFinger(new(0, 0, 80, 20), "", true)).Words);
        Assert.Empty(Drawn(picture => picture.Label(new(120, 90, 60, 20), "", false)));
        Assert.NotEmpty(Drawn(picture => picture.Label(new(120, 90, 60, 20), "Hook", false)));
    }

    /// <summary>A mark that the strand in hand does not fit is a third as strong as one that waits to be judged. failure: the player cannot
    /// tell what fits.</summary>
    [Theory]
    [MemberData(nameof(Domains))]
    public void AMarkThatDoesNotFitIsFaint(WorkshopConnectionDomain domain)
    {
        float Strength(MarkLook look) => Drawn(picture => picture.Mark(ConnectionKinds.Of(domain), WorkshopPortDirection.Output, Here, look))
            .Max(paint => paint switch { BenchFill fill => fill.Colour.A, BenchLine line => line.Colour.A, _ => 0 });
        Assert.Equal(1, Strength(MarkLook.Plain));
        Assert.InRange(Strength(MarkLook.Faint), .3f, .37f);
    }

    /// <summary>One mark for several points carries their number, in its middle. failure: the player sees one point where a press asks for a
    /// choice.</summary>
    [Fact]
    public void AMarkForSeveralPointsShowsTheirNumber()
    {
        var words = Assert.Single(Drawn(picture => picture.Group(ConnectionKinds.Of(WorkshopConnectionDomain.Activation), Here, 5, MarkLook.Plain)).OfType<BenchWords>());
        Assert.Equal("5", words.Words);
        Assert.True(words.Place.GetCenter().DistanceTo(Here) < 1);
    }

    /// <summary>A finger that moves with a strand draws the strand and the words again, and neither the marks nor the bands of a chosen strand.
    /// failure: every movement draws every mark and name of the machine, and the strand lags behind the finger on a phone.</summary>
    [Fact]
    public void AMovingFingerDrawsOnlyTheStrandAndTheWordsAgain()
    {
        var kind = ConnectionKinds.Of(WorkshopConnectionDomain.Rope);
        var drawing = new BenchDrawing { Size = new(400, 300) };
        try
        {
            godot.Tree.Root.AddChild(drawing);
            HandPicture Hand(Vector2 at) => InHand(hand =>
            {
                hand.Strand(kind, Here, at);
                hand.AtFinger(new(at, new(80, 20)), "Weight: Hook", false);
            });
            var picture = new BenchPicture();
            Point(picture, kind, There, "Hook");
            drawing.Paint(picture);
            drawing.Hold(Hand(There));
            var bands = new StrandPicture();
            bands.Band([new(0, Here, There)], kind.Colour, 6, chosen: true);
            drawing.Band(bands);
            godot.Engine.Iteration();
            var drawn = new List<Control>();
            foreach (var sheet in drawing.GetChildren().Cast<Control>()) sheet.Draw += () => drawn.Add(sheet);
            Control[] DrawnBy(Action show)
            {
                drawn.Clear();
                show();
                godot.Engine.Iteration();
                return [.. drawn];
            }
            var (finger, marks, chosen) = (DrawnBy(() => drawing.Hold(Hand(There + new Vector2(5, 5)))), DrawnBy(() => drawing.Paint(picture)),
                DrawnBy(() => drawing.Band(bands)));
            Assert.All([finger, marks, chosen], Assert.NotEmpty);
            Assert.Distinct([.. finger, .. marks, .. chosen]);
            Assert.True(finger.Length > 1, "The strand lies under the marks and the words lie over them, so both have to be drawn again.");
        }
        finally { drawing.Free(); }
    }

    /// <summary>What can stand at the finger: a point's name, the reasons of player-experience.md, rule 6, and the second line under one.</summary>
    private static readonly string[] Said =
    [
        "Lamp: Power in",
        "Impact switch and Delay give a signal.",
        "Both of these give power. One has to take it.",
        "Delay needs a short signal. Latch gives one that stays on.",
        "Electric motor already gets power from Battery.",
        "This already follows a signal that stays on.",
        "This already gets short signals. One that stays on needs it alone.",
        "These are too far apart for a rope.",
        "This already gets short signals. One that stays on needs it alone.\nLatch and Reverse transmission take a signal."
    ];

    /// <summary>Words too long for the page take more lines, and the box holds all of them. failure: on a phone the player reads half a
    /// reason.</summary>
    [Theory]
    [InlineData(343), InlineData(267), InlineData(473)]
    public void WordsAtTheFingerFitTheWidthOfThePage(float page)
    {
        var line = BenchDrawing.NameBox("Lamp", page).Y;
        Assert.All(Said, said =>
        {
            var (box, whole) = (BenchDrawing.NameBox(said, page), BenchDrawing.NameBox(said, 10_000));
            Assert.True(box.X <= page, $"\"{said}\" is {box.X} wide on a page of {page}");
            Assert.True(whole.X <= page || box.Y > whole.Y, $"\"{said}\" loses words: {whole} became {box}");
            // The drawing knows the box and not the page.
            Assert.Equal(box, BenchDrawing.NameBox(said, box.X));
        });
        Assert.True(BenchDrawing.NameBox(Said[^1], 10_000).Y > line, "the second line stands under the reason");
    }

    /// <summary>A37. Wherever the finger is, and wherever the mark it has snapped to lies within its reach, the words are whole on the page
    /// and clear of both. failure: at an edge of a phone the words leave the page or lie under the finger.</summary>
    [Theory]
    [InlineData(343, 763), InlineData(763, 343), InlineData(267, 473), InlineData(473, 267), InlineData(1440, 900)]
    public void TheWordsAtTheFingerAreWholeAndClearOfIt(float width, float height)
    {
        var page = new Vector2(width, height);
        Vector2?[] marks = [null, new(0, 0), new(24, 0), new(-24, 0), new(0, 24), new(0, -24), new(17, -17)];
        foreach (var words in Said.Select(said => BenchDrawing.NameBox(said, width)))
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

    /// <summary>On the body of a part a click can take a mark farther away. The words stay at the pointer and leave that mark in sight.
    /// failure: they float beside a mark that the player does not point at, or cover the mark that stands out.</summary>
    [Theory]
    [InlineData(0, -41), InlineData(40, -40), InlineData(-60, 0), InlineData(60, 0), InlineData(0, 41), InlineData(0, -400)]
    public void TheWordsStayAtThePointerAndOffAMarkFartherAway(float across, float down)
    {
        Vector2 page = new(1440, 900), words = new(200, 26), by = new(across, down);
        for (var x = 0f; x <= page.X; x += 60)
            for (var y = 0f; y <= page.Y; y += 60)
            {
                Vector2 pointer = new(x, y), mark = pointer + by;
                var place = BenchPoints.AtFinger(page, pointer, mark, words);
                Assert.True(new Rect2(Vector2.Zero, page).Grow(.01f).Encloses(place), $"pointer {pointer}, words {place}: off the page");
                // In a corner only two places at the pointer are on the page, and a mark less than 28 + 26 + 17 away can lie on both. Only
                // there the words may stand past it.
                var corner = Mathf.Min(pointer.Y, page.Y - pointer.Y) < 28 + words.Y && Mathf.Min(pointer.X, page.X - pointer.X) < 28 + words.X;
                var farthest = corner && by.Length() < 28 + 26 + 17 ? by.Length() + 28.1f : 28.1f;
                Assert.InRange(pointer.DistanceTo(pointer.Clamp(place.Position, place.End)), 27.9f, farthest);
                // The drawn mark reaches 17 from its middle.
                Assert.True(mark.DistanceTo(mark.Clamp(place.Position, place.End)) >= 16.9f, $"pointer {pointer}, mark {mark}, words {place}: on the mark");
            }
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
            var sheets = drawing.GetChildren().Cast<Control>().ToArray();
            var drawn = new HashSet<Control>();
            foreach (var sheet in sheets) sheet.Draw += () => drawn.Add(sheet);
            var (bands, picture, hand) = (new StrandPicture(), new BenchPicture(), new HandPicture());
            foreach (var domain in Enum.GetValues<WorkshopConnectionDomain>())
            {
                bands.Band([new(0, Here, There)], ConnectionKinds.Of(domain).Colour, 6, chosen: true);
                hand.Strand(ConnectionKinds.Of(domain), Here, There);
                Point(picture, ConnectionKinds.Of(domain), There, "Power in");
                picture.Group(ConnectionKinds.Of(domain), There, 3, MarkLook.Faint);
            }
            hand.AtFinger(new(new(10, 10), BenchDrawing.NameBox(Said[^1], 400)), Said[^1], true);
            bands.Ring(There);
            drawing.Band(bands);
            drawing.Paint(picture);
            drawing.Hold(hand);
            godot.Engine.Iteration();
            Assert.All(sheets, sheet => Assert.Contains(sheet, drawn));
            Assert.All([drawing, .. sheets], sheet => Assert.Equal(Control.MouseFilterEnum.Ignore, sheet.MouseFilter));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { drawing.Free(); }
    }
}
