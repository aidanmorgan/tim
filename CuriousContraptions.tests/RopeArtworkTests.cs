using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What the player sees of a rope, and which rope Cut takes, when a part ties it to a body that moves on that part.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class RopeArtworkTests(NativeSceneFixture godot)
{
    /// <summary>A drawn end this far from its tie, in metres, still looks tied: the strand's radius is 5 cm.</summary>
    private const float Tied = .01f;
    /// <summary>The Impact lever's ties lie 1.8 m from its hinge, at the ends of its beam.</summary>
    private const float Arm = 1.8f;
    private static readonly GpuBodyId Lever = new(1);
    private static readonly PortId Tie = new("Tie");
    private static readonly PortId TieA = new("TieA");
    private static readonly PortId TieB = new("TieB");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task RopesOfAMovingBeamAreDrawnFromItsTiesAndCutTakesTheChosenOne(bool fromLever) => InWorkshop(async (scene, harness) =>
    {
        var weight = WeightTests.Placed(2, -Arm, 1, 0, 4);
        var anchor = Part("rope_anchor", 3, Arm, 5, 0);
        // The later-compiled rope is connected first, so its place among the connections is not its place among the ropes.
        await Build(scene, [Part("impact_lever", 1, 0, 3, 0), weight, anchor],
            Rope(Lever, TieB, anchor.Id, Tie, fromLever), Rope(Lever, TieA, weight.Id, Tie, fromLever));
        (Vector3, Vector3) Weighted() => (BeamPoint(scene, harness, Lever, -Arm), BodyPoint(harness, weight.Id, new(0, .5771f, 0)));
        (Vector3, Vector3) Anchored() => (BeamPoint(scene, harness, Lever, Arm), new(Arm, 5, 0));

        AssertDrawn(scene, Weighted(), Anchored());
        var authored = Knots(scene);

        Run(scene);
        await harness.Advance(30); Frame(scene);
        // The falling Weight turns the beam: a rope drawn to the part instead of the beam would keep its authored end.
        Assert.True(Weighted().Item1.DistanceTo(new(-Arm, 3, 0)) > .05f, "precondition: the beam has turned");
        AssertDrawn(scene, Weighted(), Anchored());

        await scene.World.PlaybackWorkshop(WorkshopCommandKind.Pause);
        await Cut(scene, Weighted());
        AssertDrawn(scene, Anchored());

        await scene.World.ResetWorkshop(); Frame(scene);
        Assert.Equal(authored, Knots(scene));
        AssertDrawn(scene, Weighted(), Anchored());
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public Task CutTakesTheChosenOneOfTwoRopesBetweenTheSameTwoParts(int chosen) => InWorkshop(async (scene, harness) =>
    {
        var lower = new GpuBodyId(2);
        await Build(scene, [Part("impact_lever", 1, 0, 6, 0), Part("impact_lever", 2, 0, 3, 0)],
            Rope(Lever, TieB, lower, TieB, true), Rope(Lever, TieA, lower, TieA, false));
        (Vector3, Vector3)[] Ropes() =>
        [
            (BeamPoint(scene, harness, Lever, Arm), BeamPoint(scene, harness, lower, Arm)),
            (BeamPoint(scene, harness, Lever, -Arm), BeamPoint(scene, harness, lower, -Arm))
        ];
        AssertDrawn(scene, Ropes());

        Run(scene);
        await scene.World.PlaybackWorkshop(WorkshopCommandKind.Pause);
        await Cut(scene, Ropes()[chosen]);

        AssertDrawn(scene, Ropes()[1 - chosen]);
    });

    /// <summary>The rope is already cut when the player's Cut arrives, so the machine refuses it, and it has been drawn again before the
    /// refusal is read. A page that drops such a refusal tells the player nothing.</summary>
    [Fact]
    public Task ACutRefusedByARunningMachineIsToldAndLeavesTheOtherRopeUsable() => InWorkshop(async (scene, harness) =>
    {
        var lower = new GpuBodyId(2);
        await Build(scene, [Part("impact_lever", 1, 0, 6, 0), Part("impact_lever", 2, 0, 3, 0)],
            Rope(Lever, TieB, lower, TieB, true), Rope(Lever, TieA, lower, TieA, false));
        Run(scene);
        Choose(scene, BetweenLevers(0));
        var span = scene.World.RopeOf(scene.World.Construction.Connections[0]).Span;
        harness.CutOnItsWay = async () => await harness.Require(WorkshopCommandKind.CutRope, cut: span);
        harness.CutAnswerOnItsWay = async () => { await harness.Advance(1); Frame(scene); };

        PressCut(scene);

        Assert.Contains(Descendants(scene).OfType<Label>(), label => label.Text == "This rope is already cut.");
        Assert.Empty(CutWords(scene));
        Choose(scene, BetweenLevers(1));
        Assert.Equal([("Cut rope", true)], CutWords(scene));
    });

    /// <summary>The middle of the rope between the right ends of two levers that hang at 6 m and 3 m, or of the one between their left ends.</summary>
    private static (Vector3, Vector3) BetweenLevers(int rope) => rope == 0 ? (new(Arm, 6, 0), new(Arm, 3, 0)) : (new(-Arm, 6, 0), new(-Arm, 3, 0));

    /// <summary>A running machine is drawn again while a Cut travels to the worker or its answer travels back. A page that then drops the
    /// answer keeps offering "Cut rope" for the rope that is cut.</summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public Task ACutInARunningMachineIsShownOnTheChosenRopeOnly(int chosen, bool answerIsLate) => InWorkshop(async (scene, harness) =>
    {
        var lower = new GpuBodyId(2);
        await Build(scene, [Part("impact_lever", 1, 0, 6, 0), Part("impact_lever", 2, 0, 3, 0)],
            Rope(Lever, TieB, lower, TieB, true), Rope(Lever, TieA, lower, TieA, false));
        var meanwhile = new List<(string, bool)>();
        async Task RunOn()
        {
            meanwhile.AddRange(CutWords(scene));
            await harness.Advance(3); Frame(scene);
        }
        if (answerIsLate) harness.CutAnswerOnItsWay = RunOn; else harness.CutOnItsWay = RunOn;

        for (var run = 1; run <= 2; run++)
        {
            Run(scene);
            foreach (var rope in new[] { chosen, 1 - chosen })
            {
                Choose(scene, BetweenLevers(rope));
                Assert.Equal([("Cut rope", true)], CutWords(scene));
                meanwhile.Clear();
                PressCut(scene);
                await harness.Advance(1); Frame(scene);
                Assert.Empty(CutWords(scene));
                Assert.Contains(Descendants(scene).OfType<Label>(), label => label.Text == "Rope cut.");
                Assert.Equal([("Cut in a moment", false)], meanwhile);
                Assert.Equal(rope == chosen ? 2 : 0, Knots(scene).Length);
            }

            using var reset = new InputEventKey { Keycode = Key.Space, Pressed = true };
            scene._UnhandledInput(reset);
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Frame(scene);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ARopeFromABeamOverAPulleyIsKnottedOnlyAtItsEndsAndCutTakesTheChosenSpan(bool fromLever) => InWorkshop(async (scene, harness) =>
    {
        var weight = WeightTests.Placed(2, 4, 3, 0, 4);
        var pulley = Part("pulley", 3, 3, 6, 0);
        await Build(scene, [Part("impact_lever", 1, 0, 3, 0), weight, pulley],
            Rope(pulley.Id, Tie, weight.Id, Tie, fromLever), Rope(Lever, TieB, pulley.Id, Tie, fromLever));
        Vector3 LeverEnd() => BeamPoint(scene, harness, Lever, Arm);
        Vector3 WeightEnd() => BodyPoint(harness, weight.Id, new(0, .5771f, 0));
        // The rope leaves the 0.4 m wheel on the Weight's side, where its leg touches the rim at a right angle to the radius.
        var centre = new Vector3(3, 6, 0);
        var leg = WeightEnd() - centre;
        var leaves = centre + .4f * (leg / leg.Length()).Rotated(new(0, 0, 1), MathF.Acos(.4f / leg.Length()));

        AssertPoints([LeverEnd(), WeightEnd()], Knots(scene));
        AssertStrands(scene, (LeverEnd(), leaves), (leaves, WeightEnd()));

        Run(scene);
        await scene.World.PlaybackWorkshop(WorkshopCommandKind.Pause);
        await Cut(scene, (leaves, WeightEnd()));

        AssertPoints([LeverEnd()], Knots(scene));
    });

    /// <summary>A rope tied to a tilted beam is as long as the gap it spans, so it starts neither slack nor pulling. Measured to the level
    /// beam's tie instead, the anchor's rope is 4.00 m at every tilt: 0.89 m too long at +30 degrees and 0.91 m too short at -30, where it
    /// turns the lever as the Run starts; the Weight's rope is wrong the other way round.</summary>
    [Theory]
    [InlineData(0f, Arm, true)]
    [InlineData(30f, Arm, true)]
    [InlineData(-30f, Arm, true)]
    [InlineData(30f, -Arm, true)]
    [InlineData(0f, Arm, false)]
    [InlineData(30f, Arm, false)]
    [InlineData(-30f, Arm, false)]
    public async Task ARopeTiedToATiltedBeamIsAsLongAsItsGapAndLeavesTheBeamAtRest(float degrees, float arm, bool toAnchor)
    {
        // The anchor's eye is 4 m above the level beam's tie; the 4 kg Weight stands on the bench at -0.46 m, its tie 0.5771 m up.
        var end = toAnchor ? new Vector3(arm, 9, 0) : new(arm, -.46f + .5771f, 0);
        var parts = new WorkshopInstances(TiltedLever(5, degrees),
            toAnchor ? Part("rope_anchor", 2, arm, 9, 0) : WeightTests.Placed(2, arm, -.46f, 0, 4));
        var (tie, socket) = (TiltedTie(5, degrees, arm), arm < 0 ? TieA : TieB);
        var rope = Measured(parts, Lever, socket, new(2), Tie);
        Assert.InRange(rope.RopeLength!.Value, tie.DistanceTo(end) - Tied, tie.DistanceTo(end) + Tied);
        Assert.Equal(rope.RopeLength, Measured(parts, new(2), Tie, Lever, socket).RopeLength);
        await AssertBeamRests(parts, arm, tie, rope);
    }

    /// <summary>Both ends of the route lie level with the top of the wheel, so its spans are the whole rope. Measured to the level beam's
    /// tie, the first span is 2.38 m, 6 cm short, and the rope turns the lever.</summary>
    [Theory]
    [InlineData(30f)]
    [InlineData(-30f)]
    public async Task ARopeFromATiltedBeamOverAPulleyIsAsLongAsItsGapsAndLeavesTheBeamAtRest(float degrees)
    {
        var tie = TiltedTie(5, degrees);
        var parts = new WorkshopInstances(TiltedLever(5, degrees), Part("pulley", 2, 4, tie.Y - .4f, 0),
            Part("rope_anchor", 3, 7, tie.Y, 0));
        var first = Measured(parts, Lever, TieB, new(2), Tie);
        var second = Measured(parts, new(2), Tie, new(3), Tie);
        Assert.InRange(first.RopeLength!.Value, 4 - tie.X - Tied, 4 - tie.X + Tied);
        Assert.InRange(second.RopeLength!.Value, 3 - Tied, 3 + Tied);
        await AssertBeamRests(parts, Arm, tie, first, second);
    }

    /// <summary>The tie lies on the beam, and a setting tilts the beam. failure: the rope keeps the length for the level beam and hangs
    /// loose.</summary>
    [Fact]
    public Task ARopeFollowsTheBeamThatIsTiltedAfterTying() => InWorkshop(async (scene, harness) =>
    {
        var rope = Rope(Lever, TieB, new(2), Tie, true);
        await Build(scene, [TiltedLever(5, 0), Part("rope_anchor", 2, Arm, 9, 0)], rope);
        WorkshopConnection Tied() => Assert.Single(scene.World.Construction.Connections);
        Assert.InRange(Tied().RopeLength!.Value, 3.99f, 4.01f);

        await scene.Ask(_ => scene.ApplyDeclaredParametersAsync(Lever, TiltedLever(5, 30).Parameters)); Frame(scene);
        // From (1.8 cos 30, 5 + 1.8 sin 30) to (1.8, 9).
        Assert.InRange(Tied().RopeLength!.Value, 3.10f, 3.12f);
        AssertDrawn(scene, (TiltedTie(5, 30), new(Arm, 9, 0)));
    });

    private static WorkshopGenericInstance TiltedLever(float y, float degrees)
    {
        var lever = Part("impact_lever", Lever.Value, 0, y, 0);
        return lever with { Parameters = new(new Dictionary<ParameterId, float>(lever.Parameters.ToDictionary()) { [new("initial_angle")] = degrees }) };
    }

    private static Vector3 TiltedTie(float y, float degrees, float arm = Arm) =>
        new(arm * MathF.Cos(degrees * MathF.PI / 180f), y + arm * MathF.Sin(degrees * MathF.PI / 180f), 0);

    private static WorkshopConnection Measured(WorkshopInstances parts, GpuBodyId source, PortId output, GpuBodyId target, PortId input) =>
        RopeSections.Leg(parts, new(source, output, target, input, WorkshopConnectionDomain.Rope));

    /// <summary>In the first second of the Run the beam's tie stays where it started, within 2 cm.</summary>
    private static async Task AssertBeamRests(WorkshopInstances parts, float arm, Vector3 tie, params WorkshopConnection[] ropes)
    {
        await using var harness = await WorkshopIntegrationHarness.Running(
            new(new(2), WorkshopCadenceSettings.Default(), parts, Connections: new(ropes)));
        var beam = Assert.Single(parts.Identities[Lever].Hinges).Body;
        for (var step = 0; step < 12; step++)
        {
            await harness.Advance(10);
            Assert.InRange(BodyPoint(harness, beam, new(arm, 0, 0)).DistanceTo(tie), 0f, .02f);
        }
    }

    private async Task InWorkshop(Func<Workshop, WorkshopIntegrationHarness, Task> play)
    {
        var scene = new Workshop { Name = "Workshop", SaveStore = new MemoryStore() };
        scene.StartObservation = _ => Task.CompletedTask; // Explicit native stand-in for browser registration.
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness));
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            await play(scene, harness);
            Assert.Empty(scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>());
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
        Assert.Empty(godot.Errors.Drain());
    }

    private static WorkshopGenericInstance Part(string id, ulong body, float x, float y, float z) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(id), new(body), x, y, z, 0, 0, 0, 1);

    private static WorkshopConnection Rope(GpuBodyId a, PortId socketA, GpuBodyId b, PortId socketB, bool fromA) => fromA
        ? new(a, socketA, b, socketB, WorkshopConnectionDomain.Rope)
        : new(b, socketB, a, socketA, WorkshopConnectionDomain.Rope);

    private static async Task Build(Workshop scene, IWorkshopInstance[] parts, params WorkshopConnection[] ropes)
    {
        await scene.World.ReplaceConstruction(new(new(2), WorkshopCadenceSettings.Default(), new(parts)));
        foreach (var rope in ropes) await scene.ChangeConnectionAsync(rope, true);
        Assert.Equal(ropes.Length, scene.World.Construction.Connections.Count);
        Frame(scene);
    }

    private static void Frame(Workshop scene) { scene.World._Process(0); scene._Process(0); }

    private static void Run(Workshop scene)
    {
        using var run = new InputEventKey { Keycode = Key.Space, Pressed = true };
        scene._UnhandledInput(run);
        Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
    }

    /// <summary>Clicks the rope between these two places, presses its Cut, and takes one physical step.</summary>
    private static async Task Cut(Workshop scene, (Vector3 From, Vector3 To) rope)
    {
        Choose(scene, rope);
        Assert.Equal([("Cut rope", true)], CutWords(scene));
        PressCut(scene);
        Assert.Equal([("Cut in a moment", false)], CutWords(scene));
        await scene.World.PlaybackWorkshop(WorkshopCommandKind.Step);
        Frame(scene);
    }

    /// <summary>Clicks the strand that is drawn nearest to the middle between these two places.</summary>
    private static void Choose(Workshop scene, (Vector3 From, Vector3 To) rope)
    {
        Frame(scene);
        var middle = (rope.From + rope.To) / 2;
        var piece = scene.GetNode("WorkshopConnections").GetChildren().OfType<MeshInstance3D>().Where(piece => piece.Visible && piece.Mesh is CylinderMesh)
            .MinBy(piece => piece.Position.DistanceTo(middle))!;
        using var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true,
            Position = Assert.Single(Descendants(scene).OfType<Camera3D>()).UnprojectPosition(piece.Position) };
        scene._UnhandledInput(click);
        Frame(scene); // The panel opens.
    }

    /// <summary>What the panel says for the chosen rope, and whether it takes a press.</summary>
    private static (string Words, bool Usable)[] CutWords(Workshop scene) =>
        [.. Descendants(scene).OfType<Control>().Where(control => control.IsVisibleInTree())
            .Select(control => control switch { Button button => (button.Text, !button.Disabled), Label label => (label.Text, false), _ => ("", false) })
            .Where(choice => choice.Item1 is "Cut rope" or "Cut in a moment" or "Cut when the machine goes on")];

    private static void PressCut(Workshop scene) =>
        Assert.Single(Descendants(scene).OfType<Button>(), button => button.Text == "Cut rope").EmitSignal(BaseButton.SignalName.Pressed);

    private static Vector3 BeamPoint(Workshop scene, WorkshopIntegrationHarness harness, GpuBodyId lever, float x) =>
        BodyPoint(harness, Assert.Single(scene.World.Construction.Instances.Identities[lever].Hinges).Body, new(x, 0, 0));

    private static Vector3 BodyPoint(WorkshopIntegrationHarness harness, GpuBodyId id, Vector3 local)
    {
        Assert.True(harness.Committed.Bodies.TryGet(id, out var body));
        var rotation = new Quaternion(body.Rotation.X, body.Rotation.Y, body.Rotation.Z, body.Rotation.W);
        return new Vector3((body.Body.Cell.X + body.Body.Local.X) / 16f, (body.Body.Cell.Y + body.Body.Local.Y) / 16f,
            (body.Body.Cell.Z + body.Body.Local.Z) / 16f) + rotation * local;
    }

    /// <summary>Exactly these ropes are drawn, each with a knot at both ends and an unbroken strand between them.</summary>
    private static void AssertDrawn(Workshop scene, params (Vector3 A, Vector3 B)[] ropes)
    {
        AssertPoints([.. ropes.SelectMany(rope => new[] { rope.A, rope.B })], Knots(scene));
        AssertStrands(scene, ropes);
    }

    private static void AssertPoints(Vector3[] expected, Vector3[] drawn)
    {
        Assert.Equal(expected.Length, drawn.Length);
        Assert.All(expected, point => Assert.Contains(drawn, end => end.DistanceTo(point) <= Tied));
    }

    /// <summary>The visible cylinders, joined where one starts at the end of the last, are exactly these strands.</summary>
    private static void AssertStrands(Workshop scene, params (Vector3 A, Vector3 B)[] expected)
    {
        var strands = new List<(Vector3 From, Vector3 To)>();
        foreach (var node in Shown(scene))
        {
            if (node.Mesh is not CylinderMesh cylinder) continue;
            var half = node.Quaternion * (Vector3.Up * (cylinder.Height * .5f));
            var (from, to) = (node.Position - half, node.Position + half);
            if (strands.Count != 0 && strands[^1].To.DistanceTo(from) <= Tied) strands[^1] = (strands[^1].From, to);
            else strands.Add((from, to));
        }
        Assert.Equal(expected.Length, strands.Count);
        foreach (var (a, b) in expected)
            Assert.Contains(strands, strand => (strand.From.DistanceTo(a) <= Tied && strand.To.DistanceTo(b) <= Tied) ||
                (strand.From.DistanceTo(b) <= Tied && strand.To.DistanceTo(a) <= Tied));
    }

    private static Vector3[] Knots(Workshop scene) => [.. Shown(scene).Where(node => node.Mesh is SphereMesh).Select(node => node.Position)];

    private static IEnumerable<MeshInstance3D> Shown(Workshop scene) =>
        scene.GetNode<Node3D>("WorkshopConnections").GetChildren().OfType<MeshInstance3D>().Where(node => node.Visible);

    private static IEnumerable<Node> Descendants(Node node)
    {
        foreach (var child in node.GetChildren()) { yield return child; foreach (var below in Descendants(child)) yield return below; }
    }
}
