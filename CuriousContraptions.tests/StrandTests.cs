using CuriousContraptions.Abstractions;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>Laying a strand with a tool, by mouse and keys on the real page (player-experience.md, rules 1, 2, 5 and 6; PLAY-TOOLS: T3 to
/// T8 and T10 to T13). What the player sees is read from what the page draws.</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>A mark as it is drawn.</summary>
    private readonly record struct SeenMark(Vector2 At, bool Lit, bool Faint);
    private static readonly bool[] EitherWay = [true, false];
    private static readonly float[] ShortDrags = [8, 30];
    private static readonly string[] EndSignals = ["ExtendedOut", "RetractedOut"];

    private static BenchDrawing Drawing(Workshop scene) => Assert.IsType<BenchDrawing>(Named(scene, "ConnectionPoints"));

    private static Color ColourOf(string tool) => new(tool switch
    {
        "Rope" => "#9c743f", "Power" => "#de7058", "Signal" => "#f7cb52", "Belt" => "#293954", _ => throw new ArgumentOutOfRangeException(nameof(tool))
    });

    private static SeenMark[] Marks(Workshop scene, string tool)
    {
        static bool Same(Color one, Color other) => new Color(one, 1).IsEqualApprox(new Color(other, 1));
        static Vector2 Middle(BenchFill fill) => fill.Outline.Aggregate((a, b) => a + b) / fill.Outline.Length;
        var fills = Drawing(scene).Paints.OfType<BenchFill>().ToArray();
        var rings = fills.Where(fill => Same(fill.Colour, new("#efffbd"))).Select(Middle).ToArray();
        // A lit ring has a navy edge, and only the mark of a belt is navy with six corners.
        return [.. fills.Where(fill => Same(fill.Colour, ColourOf(tool)) && (tool != "Belt" || fill.Outline.Length == 6))
            .Select(fill => (At: Middle(fill), fill.Colour.A)).Select(mark => new SeenMark(mark.At, rings.Any(ring => ring.DistanceTo(mark.At) < 1), mark.A < .5f))];
    }

    /// <summary>The mark of the socket at this place. One that had to move apart has a line from its socket.</summary>
    private static SeenMark MarkAt(Workshop scene, string tool, Vector2 socket)
    {
        var stands = Drawing(scene).Paints.OfType<BenchLine>().Where(line => line.Colour == new Color("#293954") && line.Line.Length == 2 && line.Line[0].DistanceTo(socket) < 1)
            .Select(line => line.Line[1]).DefaultIfEmpty(socket).Single();
        return Assert.Single(Marks(scene, tool), mark => mark.At.DistanceTo(stands) < 1);
    }
    private static string[] Names(Workshop scene) => [.. Drawing(scene).Paints.OfType<BenchWords>().Select(words => words.Words)];
    /// <summary>Where the strand in hand reaches to, or nothing. Its last piece is drawn last.</summary>
    private static Vector2? StrandEnd(Workshop scene, string tool) => Drawing(scene).Paints.OfType<BenchLine>()
        .Where(line => line.Colour == ColourOf(tool) && line.Line.Length == 2).Select(line => (Vector2?)line.Line[1]).LastOrDefault();

    /// <summary>Puts these parts on the bench, with the identities 1, 2 and so on.</summary>
    private void Lay(Workshop scene, params (string Part, float X, float Y)[] parts)
    {
        Ended(scene.World.ReplaceConstruction(new(new(2), WorkshopCadenceSettings.Default(),
            new([.. parts.Select((part, i) => WorkshopInput.Generic(RuntimeTestServices.Bundle, new(part.Part), new((ulong)i + 1), part.X, part.Y, 0, 0, 0, 0, 1))]))));
        Frame(scene);
    }

    private static MachinePart PartOf(Workshop scene, ulong id) => scene.World.Parts.Single(part => part.AuthoredId.Value == id);

    private static Vector2 SocketAt(Workshop scene, ulong part, string socket)
    {
        var instance = Assert.IsType<WorkshopGenericInstance>(scene.World.Construction.Instances.Single(row => row.Id.Value == part));
        var place = DeclaredPorts.Current.LocalPosition(instance, new(socket));
        return Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(PartOf(scene, part).ToGlobal(new(place.X, place.Y, place.Z)));
    }

    private static Vector2 BodyAt(Workshop scene, ulong part) =>
        Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(PartOf(scene, part).GlobalPosition);

    /// <summary>The place on a part of about a metre that is farthest from every mark: a press there means the part and no point.</summary>
    private static Vector2 BetweenMarks(Workshop scene, string tool, ulong part)
    {
        var camera = Assert.Single(Descendants<Camera3D>(scene));
        var marks = Marks(scene, tool);
        float Nearest(Vector2 at) => marks.Min(mark => mark.At.DistanceTo(at));
        var place = Enumerable.Range(0, 99).Select(i => new Vector3(i % 11 - 5, i / 11 - 4, 0) * .1f)
            .Select(at => camera.UnprojectPosition(PartOf(scene, part).ToGlobal(at))).MaxBy(Nearest);
        Assert.True(Nearest(place) > 24, $"precondition: the part shows a place that no mark takes, and the best is {Nearest(place)} from {string.Join(' ', marks)}");
        return place;
    }

    /// <summary>An empty place of the bench near its lower left corner.</summary>
    private static Vector2 EmptyBench(Workshop scene) => new(On(Named(scene, "PartsPanel")).End.X + 40, scene.GetViewport().GetVisibleRect().Size.Y - 150);

    /// <summary>The pointer comes to this place. With the right button held the view turns by <paramref name="turn"/>.</summary>
    private void MoveTo(Workshop scene, Vector2 at, Vector2 turn = default)
    {
        var place = godot.Tree.Root.GetFinalTransform() * at;
        using var move = new InputEventMouseMotion { Position = place, GlobalPosition = place, Relative = turn };
        Send(move);
        Frame(scene);
    }

    private void Drag(Workshop scene, Vector2 from, Vector2 to)
    {
        MoveTo(scene, from);
        Mouse(from, MouseButton.Left, true);
        Frame(scene);
        MoveTo(scene, (from + to) / 2);
        MoveTo(scene, to);
        Mouse(to, MouseButton.Left, false);
        Frame(scene);
    }

    private void TakeTool(Workshop scene, string word)
    {
        ActionButton(scene, word).EmitSignal(Button.SignalName.Pressed);
        Frame(scene);
        Assert.Equal(word, ToolTaken(scene));
    }

    /// <summary>T4. Two presses or one drag connect two parts, from either end, and the machine gets the same connection each time.
    /// failure: a beginner cannot connect a battery to a motor, or a wire laid from the motor works differently.</summary>
    [Theory]
    [InlineData("Power", "battery", "Supply", "motor", "PowerIn")]
    [InlineData("Belt", "motor", "Drive", "conveyor", "DriveIn")]
    [InlineData("Signal", "switch", "ActivationOut", "lamp", "ActivationIn")]
    [InlineData("Rope", "rope_anchor", "Tie", "weight", "Tie")]
    public async Task TwoPointsAreConnectedByPressesAndByADrag(string tool, string giver, string output, string taker, string input)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        OnPageOf(() => BenchSceneWithClient(new("ball"), () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness))), 1366, 650, 1, scene => ConnectEachWay(scene, tool, giver, output, taker, input));
    }

    private void ConnectEachWay(Workshop scene, string tool, string giver, string output, string taker, string input)
    {
        Lay(scene, (giver, -2, 5), (taker, 2, 2.5f));
        var bare = scene.World.Construction;
        TakeTool(scene, tool);
        var (from, to) = (SocketAt(scene, 1, output), SocketAt(scene, 2, input));
        foreach (var (start, end) in new[] { (from, to), (to, from) })
            foreach (var drags in EitherWay)
            {
                if (drags) Drag(scene, start, end);
                else
                {
                    Press(scene, start);
                    Press(scene, end);
                }
                Assert.Empty(godot.Errors.Drain());
                var link = Assert.Single(scene.World.Construction.Connections);
                Assert.Equal((1ul, new PortId(output), 2ul, new PortId(input)), (link.Source.Value, link.Output, link.Target.Value, link.Input));
                Assert.Equal($"Connected: {PartOf(scene, 1).Definition.Title} to {PartOf(scene, 2).Definition.Title}.", Status(scene));
                Assert.Equal(tool, ToolTaken(scene));
                Assert.Empty(Undo(scene));
                Frame(scene);
                Assert.Equal(bare.Connections, scene.World.Construction.Connections);
                Assert.Equal(bare.Instances, scene.World.Construction.Instances);
            }
    }

    /// <summary>T3 and T10. A taken tool shows every point of its kind on every part and none of another kind, and names the one under the
    /// pointer. failure: the player does not see where a rope may begin, or a selected part is covered by rings and points that nobody
    /// asked for.</summary>
    [Fact]
    public void ATakenToolShowsThePointsOfItsKind() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", -4, 3), ("latch", 0, 3), ("weight", 4, 3), ("rope_anchor", 4, 6), ("ramp", -4, 6));
        Assert.Empty(Select(scene, PartOf(scene, 2)));
        Frame(scene);
        Assert.Empty(Drawing(scene).Paints);

        TakeTool(scene, "Power");
        Assert.Equal(3, Marks(scene, "Power").Length); // The battery, and the latch takes power and gives it.
        Assert.Empty(Marks(scene, "Rope"));
        Assert.Empty(Marks(scene, "Signal"));
        MoveTo(scene, SocketAt(scene, 1, "Supply"));
        Assert.True(MarkAt(scene, "Power", SocketAt(scene, 1, "Supply")).Lit);
        Assert.Equal([PartOf(scene, 1).Definition.Title], Names(scene));

        TakeTool(scene, "Rope");
        Assert.Equal(2, Marks(scene, "Rope").Length);
        Assert.Empty(Marks(scene, "Power"));
        TakeTool(scene, "Signal");
        Assert.Equal(3, Marks(scene, "Signal").Length);
        Strike(scene, Key.Escape, Key.Escape);
        Assert.Empty(Drawing(scene).Paints);
    });

    /// <summary>T5. With nothing in hand a press on a part takes its only point, shows the names of several, and says why there is none.
    /// failure: the game picks one of two points for the player, or a press does nothing and does not say why.</summary>
    [Fact]
    public void APressOnAPartTakesItsOnlyPoint() => OnPage(1366, 650, 1, (scene, _) =>
    {
        // With a switch and a lamp beside it, each of the latch's three points can begin a wire.
        Lay(scene, ("motor", -4, 3), ("latch", 0, 3), ("ramp", 4, 3), ("lamp", 4, 6), ("switch", -4, 6));
        TakeTool(scene, "Power");
        Press(scene, BodyAt(scene, 1));
        MoveTo(scene, EmptyBench(scene));
        Assert.Equal(EmptyBench(scene), StrandEnd(scene, "Power"));

        Strike(scene, Key.Escape, Key.Escape);
        TakeTool(scene, "Signal");
        Press(scene, BodyAt(scene, 2));
        MoveTo(scene, EmptyBench(scene));
        Assert.Null(StrandEnd(scene, "Signal"));
        Assert.Equal(3, Names(scene).Length);
        Assert.All(Names(scene), name => Assert.StartsWith(PartOf(scene, 2).Definition.Title + ": ", name, StringComparison.Ordinal));

        foreach (var (part, why) in new[] { (3ul, "This part has nothing to connect."), (1ul, "This part takes something else.") })
        {
            Press(scene, BodyAt(scene, part));
            Assert.Equal(why, Status(scene));
            Assert.Contains(why, Names(scene));
            Assert.Null(StrandEnd(scene, "Signal"));
        }
    });

    /// <summary>T5. With a strand in hand every point that fits is lit and no other. A part with one that fits takes the press on its body, one
    /// with two shows both, and one with none says why while the strand stays. failure: the player connects by trying, or the game sets
    /// the latch where the player wanted to reset it.</summary>
    [Fact]
    public void AStrandInHandShowsWhatFits() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("switch", -4, 3), ("latch", 0, 3), ("lamp", 4, 3), ("ramp", 4, 1), ("domino", -4, 1));
        TakeTool(scene, "Signal");
        Press(scene, SocketAt(scene, 1, "ActivationOut"));
        MoveTo(scene, EmptyBench(scene));
        foreach (var (part, socket, fits) in new[] { (2ul, "SetIn", true), (2ul, "ResetIn", true), (3ul, "ActivationIn", true), (2ul, "ActivationOut", false), (5ul, "ActivationOut", false) })
        {
            var mark = MarkAt(scene, "Signal", SocketAt(scene, part, socket));
            Assert.Equal((fits, !fits), (mark.Lit, mark.Faint));
        }

        Press(scene, BodyAt(scene, 2));
        Assert.Empty(scene.World.Construction.Connections);
        Assert.Contains(Names(scene), name => name.EndsWith("Set", StringComparison.OrdinalIgnoreCase) || name.Contains(": Set", StringComparison.Ordinal));
        Press(scene, BodyAt(scene, 4));
        Assert.Equal("This part has nothing to connect.", Status(scene));
        Press(scene, BodyAt(scene, 5));
        Assert.Equal("Both of these give, or both take. One has to do the other.", Status(scene));
        MoveTo(scene, EmptyBench(scene));
        Assert.Equal(EmptyBench(scene), StrandEnd(scene, "Signal"));
        MoveTo(scene, SocketAt(scene, 3, "ActivationIn") + new Vector2(20, 0));
        Assert.True(StrandEnd(scene, "Signal")?.DistanceTo(SocketAt(scene, 3, "ActivationIn")) < 1, "the strand does not snap to the lit point");
        Press(scene, BodyAt(scene, 3));
        Assert.Equal(3ul, Assert.Single(scene.World.Construction.Connections).Target.Value);
    });

    /// <summary>T6. The empty bench puts away the strand and not the tool, and Escape goes one step back each time. failure: the player loses
    /// the tool with each wrong press, or cannot get rid of a strand.</summary>
    [Fact]
    public void TheEmptyBenchPutsTheStrandAway() => OnPage(1366, 650, 1, (scene, client) =>
    {
        Lay(scene, ("battery", -2, 3), ("motor", 2, 3));
        TakeTool(scene, "Power");
        var commands = client.Commands.Count;
        Press(scene, SocketAt(scene, 1, "Supply"));
        Assert.NotNull(StrandEnd(scene, "Power"));
        for (var turn = 0; turn < 2; turn++)
        {
            Press(scene, EmptyBench(scene));
            Assert.Null(StrandEnd(scene, "Power"));
            Assert.Equal("Power", ToolTaken(scene));
        }
        Assert.Equal(commands, client.Commands.Count);

        Press(scene, SocketAt(scene, 1, "Supply"));
        Strike(scene, Key.Escape, Key.Escape);
        Assert.Null(StrandEnd(scene, "Power"));
        Assert.Equal("Power", ToolTaken(scene));
        Strike(scene, Key.Escape, Key.Escape);
        Assert.Null(ToolTaken(scene));
    });

    /// <summary>T7. With a tool a drag moves no part, and the right button turns the view in any case. failure: the part slides away under the
    /// rope that the player lays.</summary>
    [Fact]
    public void WithAToolADragMovesNoPart() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", 0, 3), ("motor", 4, 6));
        var camera = Assert.Single(Descendants<Camera3D>(scene));
        foreach (var taken in EitherWay)
        {
            if (taken) TakeTool(scene, "Power");
            else for (var step = 0; step < 2; step++) Strike(scene, Key.Escape, Key.Escape); // The strand, then the tool.
            var before = scene.World.Construction.Instances[0];
            var body = BodyAt(scene, 1) + new Vector2(0, 6);
            Drag(scene, body, body + new Vector2(120, 0));
            Assert.Equal(taken, before == scene.World.Construction.Instances[0]);

            var turned = camera.Rotation;
            var place = godot.Tree.Root.GetFinalTransform() * EmptyBench(scene);
            Mouse(EmptyBench(scene), MouseButton.Right, true);
            using (var move = new InputEventMouseMotion { Position = place + new Vector2(60, 0), GlobalPosition = place + new Vector2(60, 0), Relative = new(60, 0) }) Send(move);
            Mouse(EmptyBench(scene) + new Vector2(60, 0), MouseButton.Right, false);
            Assert.NotEqual(turned, camera.Rotation);
        }
    });

    public enum Interruption { Undo, Run, Remove, Save, Load, Lesson }

    /// <summary>T8. Whatever uses the machine puts the strand in hand away and does its work. failure: Run starts with a rope hanging from the
    /// pointer, or the first Undo does nothing.</summary>
    [Theory]
    [InlineData(Interruption.Undo), InlineData(Interruption.Run), InlineData(Interruption.Remove)]
    [InlineData(Interruption.Save), InlineData(Interruption.Load), InlineData(Interruption.Lesson)]
    public void AStrandInHandGivesWay(Interruption interruption)
    {
        var (scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied, new MemoryStore());
        try
        {
            scene.CancelTool();
            PlaceAt(scene, new("battery"), new(-2, 3, 0));
            Action(scene, "Save");
            PlaceAt(scene, new("motor"), new(2, 3, 0));
            Frame(scene);
            TakeTool(scene, "Power");
            Press(scene, SocketAt(scene, 1, "Supply"));
            Assert.NotNull(StrandEnd(scene, "Power"));
            var commands = client.Commands.Count;
            switch (interruption)
            {
                case Interruption.Undo: Strike(scene, Key.Z, Key.Z, control: true); break;
                case Interruption.Run: Press(scene, Middle(RunButton(scene))); break;
                case Interruption.Remove: Strike(scene, Key.Delete, Key.Delete); break;
                case Interruption.Save: Action(scene, "Save"); break;
                case Interruption.Load: LoadFirst(scene); break;
                case Interruption.Lesson: Open(scene, new("domino_effect")); break;
            }
            Frame(scene);
            Assert.Null(StrandEnd(scene, "Power"));
            Assert.Empty(scene.World.Construction.Connections);
            var parts = scene.World.Construction.Instances.Count;
            switch (interruption)
            {
                case Interruption.Undo or Interruption.Load: Assert.Equal(1, parts); break;
                case Interruption.Run: Assert.Contains(client.Commands.Skip(commands), command => command.Kind == WorkshopCommandKind.Run); break;
                case Interruption.Remove: Assert.Equal((2, "Choose a part or a connection first."), (parts, Status(scene))); break;
                case Interruption.Save: Assert.Equal(SavedWords, Status(scene)); break;
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>T8. A connection that is asked for while another change is on its way is made after it. failure: the press is lost, or the
    /// connection is made in a machine that is replaced a moment later.</summary>
    [Fact]
    public void AConnectionWaitsForItsTurn() => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        Lay(scene, ("battery", -2, 3), ("motor", 2, 3));
        var battery = scene.World.Construction.Instances[0].Id;
        TakeTool(scene, "Power");
        Press(scene, SocketAt(scene, 1, "Supply"));
        client.HoldNextCompletion = true;
        var edit = scene.Ask(_ => scene.ApplyDeclaredParametersAsync(battery, new(new Dictionary<ParameterId, float>(
            ((WorkshopGenericInstance)scene.World.Construction.Instances[0]).Parameters.ToDictionary()) { [new("capacity")] = 900f })));
        Press(scene, SocketAt(scene, 2, "PowerIn"));
        Assert.Empty(scene.World.Construction.Connections);
        client.Complete();
        Ended(edit);
        Frame(scene);
        Assert.Equal(2ul, Assert.Single(scene.World.Construction.Connections).Target.Value);
        Assert.Equal(900f, ((WorkshopGenericInstance)scene.World.Construction.Instances[0]).Parameters[new("capacity")]);
        Assert.StartsWith("Connected: ", Status(scene), StringComparison.Ordinal);
    }));

    /// <summary>T5. Each point of a part with several connects its own socket, and so it does on a part with other names for them. failure: the
    /// wire that shall pull the pusher back pushes it out, or only the parts that the page was written for can be connected.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachPointConnectsItsOwnSocket(bool unfamiliar)
    {
        var source = TestBundle.Entry(new("linear_pusher"));
        var kind = new PartId(unfamiliar ? "unfamiliar_pusher" : "linear_pusher");
        PortId Name(PortId port) => unfamiliar ? new("own_" + port.Value) : port;
        var entry = source with
        {
            Metadata = source.Metadata with { Id = kind.Value, PaletteOrder = 1001 },
            Ports = [.. source.Ports.Select(port => port with { Id = Name(port.Id) }).Reverse()],
            Electrical = source.Electrical! with { SupplyGraph = source.Electrical.SupplyGraph! with
                { Ports = [.. source.Electrical.SupplyGraph.Ports.Select(binding => binding with { Port = Name(binding.Port) })] } }
        };
        OnPage(1366, 650, 1, (scene, _) =>
        {
            using var declared = DeclaredPhysics.Scoped(unfamiliar ? [entry] : []);
            using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend(unfamiliar ? [(kind, entry.Ports)] : []));
            if (unfamiliar) scene.World.Registry.Load(BundleSchema.WriteEntries([.. TestBundle.Entries, entry]));
            Lay(scene, ("battery", -4, 3), ("linear_pusher", 0, 3), ("powered_gate", 4, 3));
            var laid = scene.World.Construction;
            Ended(scene.World.ReplaceConstruction(laid with
                { Instances = new([.. laid.Instances.Select(part => part.Id.Value == 2 ? (WorkshopGenericInstance)part with { PartId = kind } : part)]) }));
            Frame(scene);
            TakeTool(scene, "Power");
            void PressPoint(ulong part, string socket) => Press(scene, MarkAt(scene, "Power", SocketAt(scene, part, socket)).At);

            foreach (var (label, socket) in new[] { ("Push out", "ExtendIn"), ("Pull back", "RetractIn"), ("Power in", "PowerIn") })
            {
                PressPoint(1, "Supply");
                Press(scene, BetweenMarks(scene, "Power", 2));
                Assert.Empty(scene.World.Construction.Connections);
                Assert.Contains($"{PartOf(scene, 2).Definition.Title}: {label}", Names(scene));
                PressPoint(2, Name(new(socket)).Value);
                Assert.Equal(Name(new(socket)), Assert.Single(scene.World.Construction.Connections).Input);
                Assert.Empty(Undo(scene));
                Frame(scene);
            }
            foreach (var socket in EndSignals)
            {
                PressPoint(2, Name(new(socket)).Value);
                Press(scene, BodyAt(scene, 3));
                Assert.Equal(Name(new(socket)), Assert.Single(scene.World.Construction.Connections).Output);
                Assert.Empty(Undo(scene));
                Frame(scene);
            }
        });
    }

    /// <summary>T5. A wire that closes a loop is made if the gates settle, and otherwise refused with the reason while the machine and Undo stay as
    /// they are. failure: the player builds a machine that can never start, or cannot build a memory.</summary>
    [Theory]
    [InlineData("electrical_or", true)]
    [InlineData("electrical_nand", false)]
    public void ALoopIsMadeOnlyIfItSettles(string gate, bool settles) => OnPage(1366, 650, 1, (scene, client) =>
    {
        Lay(scene, (gate, -3, 3), ("electrical_or", 3, 3));
        TakeTool(scene, "Power");
        void Connect(ulong from, ulong to)
        {
            Press(scene, MarkAt(scene, "Power", SocketAt(scene, from, "Supply")).At);
            Press(scene, MarkAt(scene, "Power", SocketAt(scene, to, "FirstIn")).At);
        }
        Connect(1, 2);
        Assert.Single(scene.World.Construction.Connections);
        var edits = client.EditCount;
        Connect(2, 1);
        Assert.Equal(settles ? (2, edits + 1) : (1, edits), (scene.World.Construction.Connections.Count, client.EditCount));
        Assert.StartsWith(settles ? "Connected: " : "This wire would make a loop that never stops switching. Connect it to another part.", Status(scene), StringComparison.Ordinal);
        Assert.Empty(Undo(scene));
        Assert.Equal(settles ? 1 : 0, scene.World.Construction.Connections.Count);
    });

    /// <summary>T11. A point that has not been judged yet is neither lit nor faint, and a press on it still connects, or says why not. failure:
    /// in a large machine the player must wait before the second press.</summary>
    [Fact]
    public void AnUnjudgedPointCanBePressed() => OnPage(1366, 650, 1, (scene, _) =>
    {
        scene.JudgingTime = TimeSpan.Zero;
        Lay(scene, ("battery", -4, 3), ("battery", -4, 6), ("latch", 0, 3), ("motor", 4, 3));
        TakeTool(scene, "Power");
        foreach (var (part, socket, connects) in new[] { (2ul, "Supply", false), (4ul, "PowerIn", true) })
        {
            var (start, end) = (SocketAt(scene, 1, "Supply"), SocketAt(scene, part, socket));
            Mouse(start, MouseButton.Left, true);
            Mouse(start, MouseButton.Left, false);
            MoveTo(scene, EmptyBench(scene)); // One frame, and so one point, of eight.
            var waiting = MarkAt(scene, "Power", SocketAt(scene, 4, "PowerIn"));
            Assert.False(waiting.Lit || waiting.Faint);
            Mouse(end, MouseButton.Left, true);
            Mouse(end, MouseButton.Left, false);
            Frame(scene);
            Assert.Equal(connects ? 1 : 0, scene.World.Construction.Connections.Count);
            if (connects) continue;
            Assert.StartsWith("Both of these give", Status(scene), StringComparison.Ordinal);
            Strike(scene, Key.Escape, Key.Escape);
        }
    });

    /// <summary>T12. A drag that ends on its own part keeps the strand in hand, unless it ends on a lit point, and a second press on the start
    /// changes nothing. failure: a trembling hand connects a part to itself.</summary>
    [Fact]
    public void ADragThatEndsOnItsOwnPartKeepsTheStrand() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("delay", 0, 3), ("lamp", 4, 6)); // The lamp is what makes a wire from the Delay possible.
        for (var turn = 0; turn < 8; turn++) Wheel(scene, BodyAt(scene, 1), MouseButton.WheelUp); // So near that both points leave room between them.
        TakeTool(scene, "Signal");
        var (start, end) = (SocketAt(scene, 1, "ActivationOut"), SocketAt(scene, 1, "ActivationIn"));
        Assert.True(start.DistanceTo(end) > 60, "precondition: there is a place on the body away from both");
        foreach (var length in ShortDrags)
        {
            Drag(scene, start, start.MoveToward(end, length));
            Assert.NotNull(StrandEnd(scene, "Signal"));
            Assert.Empty(scene.World.Construction.Connections);
            Press(scene, start);
            Assert.NotNull(StrandEnd(scene, "Signal"));
            Assert.Empty(scene.World.Construction.Connections);
            Strike(scene, Key.Escape, Key.Escape);
        }
        Press(scene, start);
        MoveTo(scene, EmptyBench(scene));
        Assert.True(MarkAt(scene, "Signal", end).Lit);
        Strike(scene, Key.Escape, Key.Escape);
        Drag(scene, start, end);
        Assert.Equal((1ul, 1ul), (Assert.Single(scene.World.Construction.Connections).Source.Value, scene.World.Construction.Connections.Single().Target.Value));
    });

    /// <summary>T13. Without a tool a press takes what is drawn under it, or a small part close to its middle, and the empty bench beside a
    /// part lets go of it. failure: the player cannot let go of a part, or cannot hit a ball.</summary>
    [Fact]
    public void WithoutAToolAPressTakesWhatLiesUnderIt() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("ball", 0, 3), ("ramp", 3, 5));
        bool Selected() => ActionButton(scene, "Remove").IsVisibleInTree();
        Press(scene, BodyAt(scene, 1) + new Vector2(-20, 0));
        Assert.True(Selected());
        Press(scene, BodyAt(scene, 1) + new Vector2(-50, 0));
        Assert.False(Selected());
        var ramp = PartOf(scene, 2);
        var mesh = ramp.AuthoredRenderMeshes[0];
        var box = mesh.GetAabb();
        var edge = Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(mesh.GlobalTransform * (box.GetCenter() + new Vector3(box.Size.X * .45f, 0, 0)));
        Assert.True(edge.DistanceTo(BodyAt(scene, 2)) > 24, "precondition: only the outline lies under the press");
        Press(scene, edge);
        Assert.True(Selected());
    });

    /// <summary>T10. A chosen part has no handles until the player asks for them by their word, a second press takes them away, and another
    /// part starts without them. failure: rings and arrows cover the part that the player only wanted to look at.</summary>
    [Fact]
    public void HandlesShowOnlyWhenAskedFor() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("weight", -2, 3), ("ramp", 3, 3));
        bool Handles() => Descendants<MeshInstance3D>(Assert.Single(Descendants<RotationGizmo>(scene))).Any(mesh => mesh.IsVisibleInTree());
        Press(scene, BodyAt(scene, 1));
        Assert.False(Handles());
        foreach (var (action, word) in new[] { ("Move mode", "Move"), ("Rotate mode", "Turn") })
        {
            var button = ActionButton(scene, action);
            Assert.Equal((word, false), (button.Text, button.ButtonPressed));
            Press(scene, Middle(button));
            Assert.Equal((true, true), (Handles(), button.ButtonPressed));
            Press(scene, Middle(button));
            Assert.Equal((false, false), (Handles(), button.ButtonPressed));
        }
        Press(scene, Middle(ActionButton(scene, "Move mode")));
        Press(scene, BodyAt(scene, 2));
        Assert.False(Handles());
    });

    /// <summary>T2. A part whose only socket of the kind is switched off shows no mark, and a press on it names the setting that switches it on,
    /// with nothing in hand and with a strand in hand. failure: the player presses a fan again and again and never learns that it runs on its
    /// own power, or looks for the setting in vain. Control: a part that belongs to the puzzle cannot be set, so no setting is named.</summary>
    [Theory]
    [InlineData("Power", "battery", "Supply", "motor", "PowerIn")]
    [InlineData("Belt", "motor", "Drive", "conveyor", "DriveIn")]
    public void APartThatIsSetOtherwiseNamesTheSetting(string tool, string giver, string output, string taker, string switchedOff) => OnPage(1366, 650, 1, (scene, _) =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, (giver, -3, 3), ("fan", 2, 3), (taker, -1, 6));
        TakeTool(scene, tool);
        Assert.Contains(Marks(scene, tool), mark => mark.At.DistanceTo(SocketAt(scene, 1, output)) < 1);
        Assert.DoesNotContain(Marks(scene, tool), mark => mark.At.DistanceTo(SocketAt(scene, 2, switchedOff)) < 1);
        Press(scene, BodyAt(scene, 2));
        AssertRefused($"This part is not set to use that. In its settings, set \"Runs on\" to \"{tool}\".");
        Press(scene, SocketAt(scene, 1, output));
        Press(scene, BodyAt(scene, 2));
        AssertRefused($"This part is not set to use that. In its settings, set \"Runs on\" to \"{tool}\".");

        Strike(scene, Key.Escape, Key.Escape);
        FixInPlace(scene, 2);
        Press(scene, BodyAt(scene, 2));
        AssertRefused("This part is not set to use that. This part belongs to the puzzle and stays as it is.");

        void AssertRefused(string words)
        {
            Assert.Equal(words, Status(scene));
            Assert.Contains(words, Names(scene));
        }
    });

    private static WorkshopGenericInstance InstanceOf(Workshop scene, ulong id) =>
        Assert.IsType<WorkshopGenericInstance>(scene.World.Construction.Instances.Single(part => part.Id.Value == id));

    /// <summary>Makes the part one of the puzzle's own.</summary>
    private static void FixInPlace(Workshop scene, ulong id) => Install(scene, scene.World.Construction with
    {
        Instances = new([.. scene.World.Construction.Instances.Select(part => part.Id.Value == id ? InstanceOf(scene, id) with { Locked = true } : part)])
    });

    /// <summary>What the tool has no use for fades and comes back, and so do strands of another kind. failure: on a full bench the player cannot
    /// find the points among everything else.</summary>
    [Fact]
    public void OtherPartsAndStrandsFadeWhileAToolIsTaken() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", -4, 3), ("motor", 0, 3), ("ramp", 4, 3), ("conveyor", 4, 6));
        bool[] AllFaded() => [.. Enumerable.Range(1, 4).Select(part =>
            Opacity(PartOf(scene, (ulong)part)) < 1f)];
        int FadedStrands() => Descendants<MeshInstance3D>(scene.FindChild("WorkshopConnections", true, false)).Count(mesh =>
            mesh is { Visible: true, MaterialOverride: StandardMaterial3D material } && Opacity(material) < 1f);
        TakeTool(scene, "Power");
        Press(scene, SocketAt(scene, 1, "Supply"));
        Press(scene, SocketAt(scene, 2, "PowerIn"));
        Frame(scene);
        Assert.Equal([false, false, true, true], AllFaded());
        Assert.Equal(0, FadedStrands());
        TakeTool(scene, "Belt");
        Frame(scene);
        Assert.Equal([true, false, true, false], AllFaded());
        Assert.True(FadedStrands() > 0);
        Strike(scene, Key.Escape, Key.Escape);
        Frame(scene);
        Assert.Equal([false, false, false, false], AllFaded());
        Assert.Equal(0, FadedStrands());
    });
}
