using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>Choosing a laid rope, belt, power wire or signal wire by a click on it, and letting it go (player-experience.md, rules 2 to 5;
/// PLAY-STRANDS part 1). What the player sees is read from what the page draws.</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>A band as it is drawn along a strand. Only that of a chosen strand has an edge.</summary>
    private sealed record SeenBand(Vector2[] Way, bool Chosen)
    {
        public float From(Vector2 at) => Enumerable.Range(1, Way.Length - 1).Min(i => at.DistanceTo(Geometry2D.GetClosestPointToSegment(at, Way[i - 1], Way[i])));
    }

    private static IEnumerable<BenchLine> Drawn(Workshop scene, string colour) => Drawing(scene).Paints.OfType<BenchLine>().Where(line => line.Colour == new Color(colour));
    /// <summary>A ring around the end of a strand: all of it is as far from its middle as that of a lit mark.</summary>
    private static bool IsRing(BenchLine line) => line.Line.Length > 16 && Middle(line) is var middle && line.Line.All(at => Math.Abs(at.DistanceTo(middle) - 14) < .5f);
    private static Vector2 Middle(BenchLine line) => line.Line.Skip(1).Aggregate(Vector2.Zero, (sum, at) => sum + at) / (line.Line.Length - 1);

    private static SeenBand[] Bands(Workshop scene)
    {
        var edges = Drawn(scene, "#293954").Select(line => line.Line).ToArray();
        return [.. Drawn(scene, "#efffbd").Where(line => !IsRing(line)).Select(line => new SeenBand([.. line.Line], edges.Any(edge => edge.SequenceEqual(line.Line))))];
    }
    private static Vector2[] EndRings(Workshop scene) => [.. Drawn(scene, "#efffbd").Where(IsRing).Select(Middle)];

    /// <summary>The words of the thing under the pointer, or nothing.</summary>
    private static string? WordsAtPointer(Workshop scene) => Named(scene, "ButtonWords") is Label { Visible: true } words ? words.Text : null;

    /// <summary>Places along all drawn strands that stand higher than this, in the world.</summary>
    private static Vector3[] StrandPlaces(Workshop scene, float above) => [.. scene.GetNode("WorkshopConnections").GetChildren().OfType<MeshInstance3D>()
        .Where(piece => piece.Visible && piece.Mesh is CylinderMesh).SelectMany(piece => Enumerable.Range(0, 21)
            .Select(i => piece.ToGlobal(new(0, ((CylinderMesh)piece.Mesh).Height * (i / 20f - .5f), 0)))).Where(at => at.Y > above)];

    /// <summary>Clicks the one wire of the machine in its middle, if it is drawn.</summary>
    private static bool ChooseWire(Workshop scene)
    {
        scene._Process(0);
        if (StrandPlaces(scene, above: 0) is not { Length: > 0 } places) return false;
        Assert.Empty(Click(scene, OnPage(scene, places[places.Length / 2])));
        return true;
    }

    private static Vector2 OnPage(Workshop scene, Vector3 place) => Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(place);

    private static WorkshopConnection Link(string tool, ulong giver, ulong taker) => tool switch
    {
        "Power" => new(new(giver), new("Supply"), new(taker), new("PowerIn"), WorkshopConnectionDomain.Electrical),
        "Belt" => new(new(giver), new("Drive"), new(taker), new("DriveIn"), WorkshopConnectionDomain.Mechanical),
        "Signal" => new(new(giver), new("ActivationOut"), new(taker), new("ActivationIn"), WorkshopConnectionDomain.Activation),
        "Rope" => new(new(giver), new("Tie"), new(taker), new("Tie"), WorkshopConnectionDomain.Rope),
        _ => throw new ArgumentOutOfRangeException(nameof(tool))
    };
    private static (string Giver, string Taker) PartsOf(string tool) => tool switch
    {
        "Power" => ("battery", "motor"), "Belt" => ("motor", "conveyor"), "Signal" => ("switch", "lamp"), "Rope" => ("rope_anchor", "weight"),
        _ => throw new ArgumentOutOfRangeException(nameof(tool))
    };

    /// <summary>Two strands of one kind, one well above the other. A rope has room to sag.</summary>
    private void LayTwo(Workshop scene, string tool)
    {
        var (giver, taker) = PartsOf(tool);
        Lay(scene, (giver, -3, 5.5f), (taker, 3, 5.5f), (giver, -3, 2), (taker, 3, 2));
        Ended(scene.LayStrand(Link(tool, 1, 2)));
        Ended(scene.LayStrand(Link(tool, 3, 4)));
        if (tool == "Rope")
        {
            var tight = scene.World.Construction;
            Install(scene, tight with { Connections = new([.. tight.Connections.Select(leg => leg with { RopeLength = leg.RopeLength + .5f })]) });
        }
        Frame(scene);
        Assert.Equal(2, scene.World.Construction.Connections.Count);
    }

    /// <summary>R1. A click on a strand chooses that strand alone, and the page names its kind and its two ends. failure: a player cannot take
    /// hold of a rope, belt or wire, takes another than the one clicked, or cannot tell which one is chosen.</summary>
    [Theory]
    [InlineData("Power", "Power wire", "Battery to Electric motor")]
    [InlineData("Belt", "Belt", "Electric motor to Conveyor belt")]
    [InlineData("Signal", "Signal wire", "Impact switch to Signal lamp")]
    [InlineData("Rope", "Rope", "Rope anchor to Weight")]
    public Task AClickOnAStrandChoosesIt(string tool, string kind, string ends) => OnTheRealMachine(scene =>
    {
        LayTwo(scene, tool);
        var places = StrandPlaces(scene, above: 3.75f);
        var middle = places.MinBy(at => Math.Abs(at.X));
        var clicked = new List<Vector3> { middle, places.MinBy(at => Math.Abs(at.X + 1.2f)), places.Where(at => Math.Abs(at.X) < 1.2f).MinBy(at => at.Y) };
        if (tool == "Belt") clicked.Add(places.MinBy(at => at.X)); // Round the wheel, in front of the motor.
        foreach (var place in clicked)
        {
            Assert.Empty(Select(scene, PartOf(scene, 3)));
            Frame(scene);
            Assert.Equal(DescriptionOf(PartsOf(tool).Giver), PanelWords(scene));
            var at = OnPage(scene, place);

            Press(scene, at);

            Assert.True(Bands(scene) is [{ Chosen: true } band] && band.From(at) < 1, $"one marked strand at {place}, {at}: {Status(scene)}");
            Assert.Equal(2, EndRings(scene).Length);
            Assert.Equal((kind, ends), (Assert.IsType<Label>(Named(scene, "PartName")).Text, PanelWords(scene)));
            Assert.Equal($"{kind}: {ends}. Delete or Remove takes it away.", Status(scene));
        }

        Strike(scene, Key.Escape, Key.Escape);
        Press(scene, OnPage(scene, places.Where(at => Math.Abs(at.X) < .2f).MaxBy(at => at.Y)) + Vector2.Up * 40); // Control: beside it.
        Assert.Empty(Bands(scene));
        Assert.Null(PanelWords(scene));
    });

    /// <summary>R1 and R7 at the end of a strand: from the giver outwards, the first place where the strand shows lies still over the giver. A
    /// click there takes the strand and a further one the giver. failure: near its ends a strand gives way to the part and cannot be
    /// clicked where it is most easily seen.</summary>
    [Theory]
    [InlineData("Power", "Supply", "Battery to Electric motor")]
    [InlineData("Belt", "Drive", "Electric motor to Conveyor belt")]
    [InlineData("Signal", "ActivationOut", "Impact switch to Signal lamp")]
    [InlineData("Rope", "Tie", "Rope anchor to Weight")]
    public Task AStrandIsChosenOverThePartThatItBeginsAt(string tool, string socket, string ends) => OnTheRealMachine(scene =>
    {
        LayTwo(scene, tool);
        var giver = SocketAt(scene, 3, socket);
        var outwards = StrandPlaces(scene, above: 0).Where(at => at.Y < 3.75f).Select(at => OnPage(scene, at)).OrderBy(at => at.DistanceTo(giver));

        var first = outwards.First(at =>
        {
            Press(scene, EmptyBench(scene));
            Press(scene, at);
            return PanelWords(scene) == ends;
        });

        Press(scene, first);
        Assert.Equal(DescriptionOf(PartsOf(tool).Giver), PanelWords(scene));
    });

    /// <summary>R2. Before the click the page shows which strand it would take. failure: the player clicks on trust, or a strand stays marked
    /// that the pointer has left.</summary>
    [Fact]
    public Task TheStrandUnderThePointerIsMarkedAndNamed() => OnTheRealMachine(scene =>
    {
        LayTwo(scene, "Power");
        var at = OnPage(scene, StrandPlaces(scene, above: 3.75f).MinBy(at => Math.Abs(at.X)));
        var below = OnPage(scene, StrandPlaces(scene, above: 0).Where(at => at.Y < 3.75f).MinBy(at => Math.Abs(at.X)));

        MoveTo(scene, at);
        var pointed = Assert.Single(Bands(scene));
        Assert.False(pointed.Chosen);
        Assert.Empty(EndRings(scene));
        Assert.Equal("Power wire: Battery to Electric motor. Click to choose it.", WordsAtPointer(scene));

        MoveTo(scene, EmptyBench(scene));
        Assert.Empty(Bands(scene));
        Assert.Null(WordsAtPointer(scene));

        MoveTo(scene, at);
        Press(scene, at);
        var taken = Assert.Single(Bands(scene));
        Assert.True(taken.Chosen);
        Assert.Equal(pointed.Way, taken.Way);
        Assert.Null(WordsAtPointer(scene)); // The line says what the click has done.

        // Newer words come while the pointer is on the strand: the strand from before the lower one was laid is still there after the Undo.
        Strike(scene, Key.Escape, Key.Escape);
        MoveTo(scene, EmptyBench(scene));
        MoveTo(scene, at);
        Assert.StartsWith("Power wire", WordsAtPointer(scene), StringComparison.Ordinal);
        Ended(scene.UndoAsync());
        Frame(scene);
        Assert.StartsWith("Undone", Status(scene), StringComparison.Ordinal);
        MoveTo(scene, at + Vector2.Right * 2);
        Assert.Null(WordsAtPointer(scene)); // A hand that only trembles leaves the newer words to be read.
        MoveTo(scene, at + Vector2.Right * 12);
        Assert.Equal("Power wire: Battery to Electric motor. Click to choose it.", WordsAtPointer(scene));

        // A wire that is laid under the resting pointer leaves the words of its own laying to be read.
        MoveTo(scene, below);
        Assert.Empty(Bands(scene));
        Ended(scene.LayStrand(Link("Power", 3, 4)));
        Frame(scene);
        Frame(scene);
        Assert.Single(Bands(scene));
        Assert.Equal("Connected: Battery to Electric motor.", Status(scene));
        Assert.Null(WordsAtPointer(scene));
        MoveTo(scene, below + Vector2.Right * 12);
        Assert.Equal("Power wire: Battery to Electric motor. Click to choose it.", WordsAtPointer(scene));
    });

    /// <summary>What lets go of a chosen strand.</summary>
    public enum LettingGo { Escape, Bench, Part, Run }

    /// <summary>R5. A chosen strand is let go as a part is, and nothing happens to it. failure: the player cannot get rid of the mark, or a
    /// click elsewhere takes the strand away.</summary>
    [Theory]
    [InlineData(LettingGo.Escape)]
    [InlineData(LettingGo.Bench)]
    [InlineData(LettingGo.Part)]
    [InlineData(LettingGo.Run)]
    public Task AChosenStrandIsLetGo(LettingGo by) => OnTheRealMachine(scene =>
    {
        LayTwo(scene, "Power");
        var built = scene.World.Construction;
        Press(scene, OnPage(scene, StrandPlaces(scene, above: 3.75f).MinBy(at => Math.Abs(at.X))));
        Assert.True(Assert.Single(Bands(scene)).Chosen);

        switch (by)
        {
            case LettingGo.Escape: Strike(scene, Key.Escape, Key.Escape); break;
            case LettingGo.Bench: Press(scene, EmptyBench(scene)); break;
            case LettingGo.Part: Press(scene, BodyAt(scene, 3)); break;
            case LettingGo.Run: Phase(scene, WorkshopSimulationPhase.Running); break;
            default: throw new ArgumentOutOfRangeException(nameof(by), by, null);
        }

        Assert.DoesNotContain(Bands(scene), band => band.Chosen); // The pointer may still rest on the strand.
        Assert.Empty(EndRings(scene));
        Assert.Equal(by == LettingGo.Part ? DescriptionOf("battery") : null, PanelWords(scene));
        AssertBuiltAs(built, scene);
    });

    /// <summary>R6. Further clicks where two strands cross go from one to the other, and the page shows each time which one comes next.
    /// failure: of two crossing wires one cannot be chosen.</summary>
    [Fact]
    public Task FurtherClicksGoOnToTheOtherStrand() => OnTheRealMachine(scene =>
    {
        Lay(scene, ("battery", -3, 5), ("motor", 3, 3), ("switch", -3, 3), ("lamp", 3, 5));
        Ended(scene.LayStrand(Link("Power", 1, 2)));
        Ended(scene.LayStrand(Link("Signal", 3, 4)));
        Frame(scene);
        var (from, to) = (SocketAt(scene, 1, "Supply"), SocketAt(scene, 2, "PowerIn"));
        var (across, over) = (SocketAt(scene, 3, "ActivationOut"), SocketAt(scene, 4, "ActivationIn"));
        var crossing = Geometry2D.SegmentIntersectsSegment(from, to, across, over).AsVector2();
        var at = crossing + (from - to).Normalized() * 12; // On the power wire, and close to the signal wire.
        MoveTo(scene, at);

        var seen = new List<string?>();
        for (var click = 0; click < 3; click++)
        {
            Press(scene, at);
            seen.Add(PanelWords(scene));
        }

        Assert.Equal(["Battery to Electric motor", "Impact switch to Signal lamp", "Battery to Electric motor"], seen);
    });

    /// <summary>Towards the back of the picture.</summary>
    private static Vector3 Away(Workshop scene) => -Assert.Single(Descendants<Camera3D>(scene)).GlobalBasis.Z;

    /// <summary>A power wire from a battery to a motor, and one more part with its middle there. Gives back the middle of the wire.</summary>
    private Vector3 WireWith(Workshop scene, string part, Func<Vector3, Vector3> there)
    {
        Lay(scene, ("battery", -3, 5.5f), ("motor", 3, 5.5f));
        Ended(scene.LayStrand(Link("Power", 1, 2)));
        Frame(scene);
        var middle = StrandPlaces(scene, above: 3.75f).MinBy(at => Math.Abs(at.X));
        var (built, at) = (scene.World.Construction, there(middle));
        Install(scene, built with
        {
            Instances = new([.. built.Instances, WorkshopInput.Generic(RuntimeTestServices.Bundle, new(part), new(3), at.X, at.Y, at.Z, 0, 0, 0, 1)])
        });
        Frame(scene);
        return middle;
    }

    /// <summary>R7. In front of a part a strand is taken on its line alone, and a further click there takes the part. What the part hides is not
    /// taken. failure: a wire before a wall cannot be chosen, the wall beside it cannot be grabbed, or a click takes a wire that nobody
    /// sees.</summary>
    [Fact]
    public Task AClickTakesAStrandInFrontOfAPartAndNoneBehindIt() => OnTheRealMachine(scene =>
    {
        var (wire, wall) = ("Battery to Electric motor", DescriptionOf("wall"));
        var at = OnPage(scene, WireWith(scene, "wall", middle => middle + Away(scene) * 1.5f));
        Assert.Equal([wire, wall, wire], Clicks(at, 3));
        Assert.Equal([wall], Clicks(at + Vector2.Down * 20, 1)); // Control: beside the wire.

        at = OnPage(scene, WireWith(scene, "wall", middle => middle - Away(scene) * 1.5f));
        Assert.Equal([wall], Clicks(at, 1));

        // The outline of a bucket covers what its handle leaves open, 1.33 m over its floor. Its shell hides what is behind it.
        at = OnPage(scene, WireWith(scene, "hanging_bucket", middle => middle - Away(scene) * 1.5f + Vector3.Down * 1.33f));
        Assert.Equal([wire, DescriptionOf("hanging_bucket")], Clicks(at, 2));
        at = OnPage(scene, WireWith(scene, "hanging_bucket", middle => middle - Away(scene) * 1.5f + Vector3.Down * .4f));
        Assert.Equal([DescriptionOf("hanging_bucket")], Clicks(at, 1));

        string[] Clicks(Vector2 there, int count) => [.. Enumerable.Range(0, count).Select(_ =>
        {
            Press(scene, there);
            return PanelWords(scene) ?? "nothing";
        })];
    });

    /// <summary>R7 beside a part: the wire runs behind a wall, close under its upper edge. failure: a click on the empty bench above the wall
    /// takes, or the pointer there marks, a wire that nobody sees.</summary>
    [Fact]
    public Task AStrandHiddenByAPartIsNotTakenBesideThePart() => OnTheRealMachine(scene =>
    {
        var wall = DescriptionOf("wall");
        var at = OnPage(scene, WireWith(scene, "wall", middle => middle - Away(scene) * 1.5f + Vector3.Down * .9f)); // The wall is 2 m high.

        var beside = TakenAbove();
        Assert.Contains(wall, beside);
        Assert.Contains("nothing", beside);
        Assert.DoesNotContain("Battery to Electric motor", beside);

        Press(scene, EmptyBench(scene));
        MoveTo(scene, at);
        Assert.Empty(Bands(scene));
        Install(scene, scene.World.Construction with { Instances = new([.. scene.World.Construction.Instances.Take(2)]) });
        Frame(scene);
        Assert.Single(Bands(scene)); // The wall is gone from before the wire, and the pointer has not moved.
        Assert.Null(WordsAtPointer(scene)); // The player has not come to the wire.
        Assert.All(TakenAbove(), taken => Assert.Equal("Battery to Electric motor", taken)); // Control: nothing hides the wire.

        // The places up to 18 units above the wire, all within the reach of a click and below the tools at the top of the page.
        string[] TakenAbove() => [.. Enumerable.Range(0, 7).Select(step =>
        {
            Press(scene, EmptyBench(scene));
            MoveTo(scene, at + Vector2.Up * step * 3);
            var marked = Bands(scene).Length;
            Press(scene, at + Vector2.Up * step * 3);
            Assert.Equal(marked, Bands(scene).Length); // The mark and the click go by one rule.
            return PanelWords(scene) ?? "nothing";
        })];
    });

    /// <summary>In a Run a ball falls past in front of a wire while the pointer rests on it: the mark goes and comes with what a click there
    /// takes, and the wire's words do not come back over what was said since. failure: the wire stays marked while the ball covers it, and the
    /// click takes the ball; or the player never reads that another ball fell off the bench, which is said only once.</summary>
    [Fact]
    public Task TheMarkUnderARestingPointerFollowsAPartThatFallsPast() => OnTheRealMachine((scene, harness) =>
    {
        const string wire = "Power wire: Battery to Electric motor. Click to choose it.", fell = "The Basketball fell off the bench.";
        const ulong first = 3, offTheBench = 4, second = 5;
        var before = Vector3.Zero;
        var at = OnPage(scene, WireWith(scene, "ball", middle => (before = middle - Away(scene) * 1.5f) + Vector3.Up * 8));
        Install(scene, scene.World.Construction with
        {
            Instances = new([.. scene.World.Construction.Instances, Ball(offTheBench, new(9.5f, 1, 0)), Ball(second, before + Vector3.Up * 14)])
        });
        Phase(scene, WorkshopSimulationPhase.Running);
        MoveTo(scene, at);
        Assert.Single(Bands(scene));
        Assert.Equal(wire, WordsAtPointer(scene));

        RunUntil(() => Status(scene) == fell);
        Assert.True(PlaceOf(first).Y < at.Y - 40, "precondition: the first ball has not reached the wire yet");
        Assert.Single(Bands(scene));
        Assert.Null(WordsAtPointer(scene));

        RunUntil(() => PlaceOf(first).DistanceTo(at) < 12); // The ball is over 20 units wide on the page to each side.
        Assert.Empty(Bands(scene));
        RunUntil(() => PlaceOf(first).Y > at.Y + 80);
        Assert.Single(Bands(scene));
        Assert.Null(WordsAtPointer(scene));
        Assert.Equal(fell, Status(scene));

        MoveTo(scene, EmptyBench(scene));
        MoveTo(scene, at);
        Assert.Equal(wire, WordsAtPointer(scene)); // Control: now the player has come to the wire again.
        Press(scene, at);
        Assert.Equal("Battery to Electric motor", PanelWords(scene));

        Strike(scene, Key.Escape, Key.Escape);
        RunUntil(() => PlaceOf(second).DistanceTo(at) < 12);
        Assert.Empty(Bands(scene));
        Press(scene, at);
        Assert.Equal(DescriptionOf("ball"), PanelWords(scene));

        Vector2 PlaceOf(ulong ball) => OnPage(scene, PartOf(scene, ball).GlobalPosition);

        void RunUntil(Func<bool> there)
        {
            for (var tick = 0; !there(); tick++)
            {
                Assert.True(tick < 360, $"it did not happen in 3 s: {PlaceOf(first)}, {PlaceOf(second)}, pointer {at}, {Status(scene)}");
                Ended(harness.Advance(1));
                Frame(scene);
            }
        }

        static IWorkshopInstance Ball(ulong id, Vector3 at) => WorkshopInput.Generic(RuntimeTestServices.Bundle, new("ball"), new(id), at.X, at.Y, at.Z, 0, 0, 0, 1);
    });

    /// <summary>player-experience.md, 4.8, in the front view: a part at another depth is pale, takes no press and hides nothing. failure: the
    /// player sees a wire through a pale wall and cannot choose it, or the mark under a resting pointer stays when the depth changes.</summary>
    [Fact]
    public Task AStrandBehindAPalePartIsChosenInTheFrontView() => OnTheRealMachine(scene =>
    {
        var at = WireWith(scene, "wall", middle => middle with { Z = 1.5f });
        Action(scene, "Front view");
        Frame(scene);
        Press(scene, OnPage(scene, at));
        Assert.Equal("Battery to Electric motor", PanelWords(scene));

        Strike(scene, Key.Escape, Key.Escape);
        MoveTo(scene, OnPage(scene, at));
        Assert.Single(Bands(scene));
        for (var step = 0; step < 3; step++) Strike(scene, Key.Pageup, Key.Pageup);
        Frame(scene);
        Assert.Empty(Bands(scene)); // The pointer has not moved, and a click takes the wall now.
        Press(scene, OnPage(scene, at));
        Assert.Equal(DescriptionOf("wall"), PanelWords(scene)); // Control: at the wall's own depth it is solid.
    });

    /// <summary>A strand in front of a locked part, as a lesson has it: a click takes the strand and a further one the part, and a drag moves
    /// nothing. failure: a wire before a fixed wall cannot be chosen, or a drag begun on it moves the wall of the lesson.</summary>
    [Fact]
    public Task AStrandBeforeALockedPartIsChosenAndADragMovesNothing() => OnTheRealMachine(scene =>
    {
        var at = OnPage(scene, WireWith(scene, "wall", middle => middle + Away(scene) * 1.5f));
        var built = scene.World.Construction;
        built = Install(scene, built with
        {
            Instances = new([.. built.Instances.Select(part => part is WorkshopGenericInstance { Id.Value: 3 } wall ? wall with { Locked = true } : part)])
        });
        Frame(scene);

        Press(scene, at);
        Assert.Equal("Battery to Electric motor", PanelWords(scene));
        Press(scene, at);
        Assert.Equal(DescriptionOf("wall"), PanelWords(scene));
        Press(scene, EmptyBench(scene));

        Drag(scene, at, at + new Vector2(-80, 30));
        AssertBuiltAs(built, scene);
        Assert.Equal(DescriptionOf("wall"), PanelWords(scene));
    });

    /// <summary>R8. A part is dragged by every place of it, also where a strand lies in front, and nothing shows as chosen before the player has
    /// let go or moved on. failure: a part with a rope over it can no longer be grabbed there, or jumps, or a shaky click on the strand
    /// shifts the part.</summary>
    [Fact]
    public Task ADragBegunOnAStrandMovesThePartBehindIt() => OnTheRealMachine(scene =>
    {
        var at = OnPage(scene, WireWith(scene, "wall", middle => middle + Away(scene) * 1.5f));
        var (built, start, way) = (scene.World.Construction, PartOf(scene, 3).Position, new Vector2(-80, 30));
        Drag(scene, at + Vector2.Down * 20, at + Vector2.Down * 20 + way);
        var beside = PartOf(scene, 3).Position - start;
        Assert.True(beside.Length() > 1, $"precondition: the drag beside the wire moved the wall, by {beside}");
        Assert.Empty(Undo(scene));
        Press(scene, EmptyBench(scene));

        Hold();
        Assert.Null(PanelWords(scene));
        Assert.DoesNotContain(Bands(scene), band => band.Chosen);
        LetGoAt(at + way);
        Assert.True((PartOf(scene, 3).Position - start).DistanceTo(beside) < .02f, $"{PartOf(scene, 3).Position - start}, beside the wire {beside}");
        Assert.Equal(DescriptionOf("wall"), PanelWords(scene));
        Assert.Empty(Undo(scene));
        Press(scene, EmptyBench(scene));

        Hold();
        LetGoAt(at + Vector2.Right * 4);
        Assert.Equal("Battery to Electric motor", PanelWords(scene));
        AssertBuiltAs(built, scene);
        Press(scene, EmptyBench(scene));

        Hold();
        Strike(scene, Key.Escape, Key.Escape);
        LetGoAt(at + way);
        Assert.Null(PanelWords(scene));
        AssertBuiltAs(built, scene);

        void Hold()
        {
            MoveTo(scene, at);
            Mouse(at, MouseButton.Left, true);
            Frame(scene);
        }
        void LetGoAt(Vector2 there)
        {
            MoveTo(scene, (at + there) / 2);
            MoveTo(scene, there);
            Mouse(there, MouseButton.Left, false);
            Frame(scene);
        }
    });

    /// <summary>R3. Delete, Backspace and Remove take the chosen strand away and nothing else, and one Undo brings it back as it was. failure:
    /// the player cannot get rid of a connection, loses another one with it, or gets a rope of another length back.</summary>
    [Theory]
    [InlineData("Power", "Battery", "Electric motor")]
    [InlineData("Belt", "Electric motor", "Conveyor belt")]
    [InlineData("Signal", "Impact switch", "Signal lamp")]
    [InlineData("Rope", "Rope anchor", "Weight")]
    public Task AChosenStrandIsRemovedAndBroughtBack(string tool, string giver, string taker) => OnTheRealMachine(scene =>
    {
        LayTwo(scene, tool);
        var built = scene.World.Construction;
        var at = OnPage(scene, StrandPlaces(scene, above: 3.75f).MinBy(at => Math.Abs(at.X)));
        foreach (var remove in new Action[] { () => Strike(scene, Key.Delete, Key.Delete), () => Strike(scene, Key.Backspace, Key.Backspace), () => Action(scene, "Remove") })
        {
            Press(scene, at);
            remove();
            Frame(scene);

            Assert.Equal([built.Connections[1]], scene.World.Construction.Connections);
            Assert.Equal(built.Instances, scene.World.Construction.Instances);
            Assert.Equal($"Disconnected: {giver} from {taker}.", Status(scene));
            Assert.Null(PanelWords(scene));

            Assert.Empty(Undo(scene));
            Frame(scene);
            AssertBuiltAs(built, scene);
            Assert.Equal($"Undone: {giver} disconnected from {taker}.", Status(scene));
        }

        Press(scene, at);
        Strike(scene, Key.Delete, Key.Delete);
        Strike(scene, Key.Delete, Key.Delete); // Nothing is chosen any more.
        Assert.Equal([built.Connections[1]], scene.World.Construction.Connections);
        Assert.Equal("Choose a part or a connection first.", Status(scene));
    });

    /// <summary>R4. A rope over Pulleys is one thing to the player: a click on any of its legs chooses it from end to end, and it goes and comes
    /// back whole. failure: a piece of the rope stays hanging, or the player has to undo leg by leg.</summary>
    [Fact]
    public Task ARopeOverPulleysIsChosenAndRemovedWhole() => OnTheRealMachine(scene =>
    {
        LayRope(scene, RopeBench.OverTwoPulleys);
        var built = scene.World.Construction;
        Press(scene, OnPage(scene, StrandPlaces(scene, above: 4).MinBy(at => Math.Abs(at.X))));

        Assert.Equal(3, Bands(scene).Count(band => band.Chosen));
        Assert.Equal(2, EndRings(scene).Length);
        Assert.Equal("Rope anchor to Weight", PanelWords(scene));

        Strike(scene, Key.Delete, Key.Delete);
        Assert.Empty(scene.World.Construction.Connections);
        Assert.Equal("Disconnected: Rope anchor from Weight.", Status(scene));

        Assert.Empty(Undo(scene));
        AssertBuiltAs(built, scene);
        Assert.Equal("Undone: Rope anchor disconnected from Weight.", Status(scene));
    });

    /// <summary>R9, the strands of the tool's kind, and R5 with a tool: the strand is chosen also where a part hides it, and the tool stays in
    /// use. The first Escape lets go of the strand and the second puts the tool away. failure: the player has to put the tool away to
    /// correct a wrong connection, or loses the tool with the strand.</summary>
    [Fact]
    public Task AToolChoosesTheStrandsOfItsKind() => OnTheRealMachine(scene =>
    {
        var at = OnPage(scene, WireWith(scene, "wall", middle => middle - Away(scene) * 1.5f));
        var built = scene.World.Construction;
        Press(scene, at);
        Assert.Equal(DescriptionOf("wall"), PanelWords(scene)); // Control: without the tool the wall hides the wire.
        Press(scene, EmptyBench(scene));
        TakeTool(scene, "Power");

        MoveTo(scene, at);
        Assert.Equal("Power wire: Battery to Electric motor. Click to choose it.", WordsAtPointer(scene));
        Press(scene, at);
        Assert.Equal(("Battery to Electric motor", "Power"), (PanelWords(scene), ToolTaken(scene)));
        Assert.True(Assert.Single(Bands(scene)).Chosen);

        Strike(scene, Key.Escape, Key.Escape);
        Assert.Equal((null, "Power"), (PanelWords(scene), ToolTaken(scene)));
        Strike(scene, Key.Escape, Key.Escape);
        Assert.Null(ToolTaken(scene));
        AssertBuiltAs(built, scene);

        TakeTool(scene, "Power");
        Press(scene, at);
        Strike(scene, Key.Delete, Key.Delete);
        Assert.Empty(scene.World.Construction.Connections);
    });

    /// <summary>R9, a strand of another kind: on the free bench the page says what it is and how it is chosen. While the player holds a strand
    /// the press puts that away, as everywhere on the bench. failure: the player clicks a wire again and again and nothing happens.</summary>
    [Fact]
    public Task AToolNamesAStrandOfAnotherKind() => OnTheRealMachine(scene =>
    {
        Lay(scene, ("battery", -3, 5.5f), ("motor", 3, 5.5f), ("rope_anchor", -3, 2), ("weight", 3, 2));
        Ended(scene.LayStrand(Link("Power", 1, 2)));
        Frame(scene);
        var at = OnPage(scene, StrandPlaces(scene, above: 3.75f).MinBy(at => Math.Abs(at.X)));
        TakeTool(scene, "Rope");

        Press(scene, at);
        Assert.Equal("This is a power wire. Put the Rope tool away to choose it.", Status(scene));
        Assert.Equal((null, "Rope"), (PanelWords(scene), ToolTaken(scene)));
        Assert.Empty(Bands(scene));

        Press(scene, SocketAt(scene, 3, "Tie"));
        Press(scene, at);
        Assert.Equal("The rope is put away. Choose where a new one starts.", Status(scene));
    });

    /// <summary>R9, a full point: the press there chooses the connection that takes the room, so that Remove takes it away and the point is free.
    /// failure: the page refuses, and the player has to look for the connection that is in the way.</summary>
    [Fact]
    public Task AFullPointChoosesWhatTakesItsRoom() => OnTheRealMachine(scene =>
    {
        LayRope(scene, RopeBench.OverAPulley);
        Strike(scene, Key.Escape, Key.Escape);
        Strike(scene, Key.Escape, Key.Escape);
        TakeTool(scene, "Rope");

        Press(scene, SocketAt(scene, 2, "Tie"));
        Assert.Equal("Pulley already has a rope running over it. It is chosen now, and Remove takes it away.", Status(scene));
        Assert.Equal(("Rope anchor to Weight", "Rope"), (PanelWords(scene), ToolTaken(scene)));
        Action(scene, "Remove");
        Assert.Empty(scene.World.Construction.Connections);
        Press(scene, SocketAt(scene, 2, "Tie"));
        Assert.StartsWith("Rope: choose where it ends.", Status(scene), StringComparison.Ordinal); // The point is free.
    });

    /// <summary>S6. Of three ropes in a row the middle one, which runs over a pulley, goes with all its legs, and its neighbours stay. failure:
    /// a click on one rope takes the row away, or leaves a loose leg at the pulley, or Undo brings it back in pieces.</summary>
    [Fact]
    public Task OneRopeOfARowIsTakenAwayAlone() => OnTheRealMachine(scene =>
    {
        Lay(scene, ("rope_anchor", -5, 3), ("rope_anchor", -2.5f, 3), ("pulley", 0, 5), ("rope_anchor", 2.5f, 3), ("weight", 5, 3));
        for (ulong end = 2; end <= 5; end++) Ended(scene.LayStrand(Link("Rope", end - 1, end)));
        Frame(scene);
        var row = scene.World.Construction;
        Assert.Equal(4, row.Connections.Count);

        Press(scene, OnPage(scene, StrandPlaces(scene, above: 3.5f).MinBy(at => Math.Abs(at.X + 1.25f))));
        Assert.Equal("Rope anchor to Rope anchor", PanelWords(scene));
        Action(scene, "Remove");

        Assert.Equal([(1ul, 2ul), (4ul, 5ul)], scene.World.Construction.Connections.Select(leg => (leg.Source.Value, leg.Target.Value)));
        Assert.Equal("Disconnected: Rope anchor from Rope anchor.", Status(scene));
        Assert.Empty(Undo(scene));
        Assert.Equal("Undone: Rope anchor disconnected from Rope anchor.", Status(scene));
        AssertBuiltAs(row, scene);
    });

    /// <summary>R10, a wire in a Run: it is named and offers no button, a key takes nothing away, and it is let go in Build. failure: the player
    /// presses a button that does nothing, or believes that the wire is gone.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AWireInARunIsNamedAndStays(bool paused) => OnTheRealMachine(scene =>
    {
        LayTwo(scene, "Power");
        var built = scene.World.Construction;
        var at = OnPage(scene, StrandPlaces(scene, above: 3.75f).MinBy(at => Math.Abs(at.X)));
        Phase(scene, WorkshopSimulationPhase.Running);
        if (paused) Phase(scene, WorkshopSimulationPhase.Paused);

        Press(scene, at);
        Frame(scene);
        Assert.Equal("Battery to Electric motor", PanelWords(scene));
        Assert.Equal("Power wire: Battery to Electric motor. Press Back to building to remove it.", Status(scene));
        Assert.DoesNotContain(Descendants<Button>(Named(scene, "PartSettings")), button => button.IsVisibleInTree());
        Strike(scene, Key.Delete, Key.Delete);
        Assert.Equal("Press Back to building first.", Status(scene));

        Phase(scene, WorkshopSimulationPhase.Building);
        Frame(scene);
        Assert.Null(PanelWords(scene));
        AssertBuiltAs(built, scene);
    });

    /// <summary>R10, a rope of two legs in a Run that stands still: once its cut is asked for, the panel and the line say so, on that leg and on
    /// the other one, and once it is cut they say that. failure: the page offers "Press Cut rope to cut it.", and the press does nothing.</summary>
    [Fact]
    public Task ARopeIsOfferedItsCutOnce() => OnTheRealMachine(scene =>
    {
        LayRope(scene, RopeBench.OverAPulley);
        Phase(scene, WorkshopSimulationPhase.Running);
        Phase(scene, WorkshopSimulationPhase.Paused);
        const string First = "Rope: Rope anchor to Pulley. ", Second = "Rope: Pulley to Weight. ";

        ChooseLeg(-1);
        Assert.Equal((First + "Press Cut rope to cut it.", "Cut rope"), (Status(scene), Cut()));
        Assert.Single(Descendants<Button>(scene), button => button.IsVisibleInTree() && button.Text == "Cut rope").EmitSignal(BaseButton.SignalName.Pressed);
        Frame(scene);
        Assert.Equal(("The rope is cut when the machine goes on.", "Cut when the machine goes on"), (Status(scene), Cut()));

        Press(scene, EmptyBench(scene));
        ChooseLeg(-1);
        Assert.Equal((First + "It is cut when the machine goes on.", "Cut when the machine goes on"), (Status(scene), Cut()));
        ChooseLeg(1);
        Assert.Equal((Second + "It is cut when the machine goes on.", "Cut when the machine goes on"), (Status(scene), Cut()));

        Ended(scene.World.PlaybackWorkshop(WorkshopCommandKind.Step));
        Frame(scene);
        // The leg was chosen after the cut was asked for, so the line goes on telling of it.
        Assert.Equal((Second + "It is cut. Press Back to building to bring it back.", "Rope cut"), (Status(scene), Cut()));
        Press(scene, EmptyBench(scene));
        ChooseLeg(1);
        Assert.Equal((Second + "It is cut. Press Back to building to bring it back.", "Rope cut"), (Status(scene), Cut()));

        void ChooseLeg(int side) => Press(scene, OnPage(scene, StrandPlaces(scene, above: 3.5f).Where(at => at.Y < 4.5f && at.X * side > 0).MinBy(at => at.Y)));

        // What the panel says of the cut: the button, or the words in its place.
        string Cut() => Assert.Single(Descendants<Control>(Named(scene, "PartSettings")).Where(control => control.IsVisibleInTree())
            .Select(control => control switch { Button button => button.Text, Label label => label.Text, _ => "" }), words => words.StartsWith("Cut", StringComparison.Ordinal) || words == "Rope cut");
    });

    /// <summary>Every connection that two parts of the list admit is drawn, so that it can be clicked. failure: a part declares a wheel without
    /// its rim, its belt is not drawn, and the player can no longer take it away.</summary>
    [Theory]
    [InlineData("Power")]
    [InlineData("Belt")]
    [InlineData("Signal")]
    [InlineData("Rope")]
    public Task EveryConnectionThatTwoPartsAdmitIsDrawn(string tool) => OnTheRealMachine(scene =>
    {
        var domain = Link(tool, 1, 2).Domain;
        var sockets = scene.World.Registry.Definitions.Keys.SelectMany(part => scene.World.Registry.Ports.Of(part).ToArray()
            .Where(port => port.Domain == domain).Select(port => (Part: part, Port: port))).ToArray();
        var admitted = new HashSet<(PartId, PortId)>();
        foreach (var socket in sockets)
        {
            if (admitted.Contains((socket.Part, socket.Port.Id))) continue;
            // One partner is enough: whether a strand is drawn lies with each end by itself.
            foreach (var other in sockets.OrderByDescending(other => admitted.Contains((other.Part, other.Port.Id))))
            {
                if (!Admits(socket, other) && !Admits(other, socket)) continue;
                admitted.UnionWith([(socket.Part, socket.Port.Id), (other.Part, other.Port.Id)]);
                Frame(scene);
                Assert.True(StrandPlaces(scene, above: float.MinValue).Length > 0, $"{socket.Part}, {socket.Port.Id} with {other.Part}, {other.Port.Id} is not drawn");
                break;
            }
        }
        var (giver, taker) = PartsOf(tool);
        Assert.Superset(new HashSet<PartId> { new(giver), new(taker) }, admitted.Select(socket => socket.Item1).ToHashSet());

        bool Admits((PartId Part, WorkshopPort Port) gives, (PartId Part, WorkshopPort Port) takes)
        {
            Lay(scene, (gives.Part.Value, -2.5f, 5), (takes.Part.Value, 2.5f, 5));
            Ended(scene.LayStrand(new(new(1), gives.Port.Id, new(2), takes.Port.Id, domain)));
            return scene.World.Construction.Connections.Count == 1;
        }
    });
}
