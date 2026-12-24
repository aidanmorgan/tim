using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What the player sees of a rope, and which rope Cut takes, when a part ties it to a body that moves on that part.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class RopeArtworkTests(NativeSceneFixture godot)
{
    /// <summary>A drawn end this far from its tie, in metres, still looks tied: the strand's radius is 2.5 cm.</summary>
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
        var anchor = Part("rope_anchor", 3, Arm, 5, -.18f);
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
        await Cut(scene, Lever, connection: 1);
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
        await Cut(scene, Lever, chosen);

        AssertDrawn(scene, Ropes()[1 - chosen]);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ARopeFromABeamOverAPulleyIsKnottedOnlyAtItsEndsAndCutTakesTheChosenSpan(bool fromLever) => InWorkshop(async (scene, harness) =>
    {
        var weight = WeightTests.Placed(2, 4, 3, 0, 4);
        var pulley = Part("pulley", 3, 3, 6, -.12f);
        await Build(scene, [Part("impact_lever", 1, 0, 3, 0), weight, pulley],
            Rope(pulley.Id, Tie, weight.Id, Tie, fromLever), Rope(Lever, TieB, pulley.Id, Tie, fromLever));
        // The pulley's tie is the top of its 0.4 m wheel, 0.12 m before the part.
        var guide = new Vector3(3, 6.4f, 0);
        Vector3 LeverEnd() => BeamPoint(scene, harness, Lever, Arm);
        Vector3 WeightEnd() => BodyPoint(harness, weight.Id, new(0, .5771f, 0));

        AssertPoints([LeverEnd(), WeightEnd()], Knots(scene));
        AssertStrands(scene, (LeverEnd(), guide), (guide, WeightEnd()));

        Run(scene);
        await scene.World.PlaybackWorkshop(WorkshopCommandKind.Pause);
        await Cut(scene, weight.Id, connection: 0);

        AssertPoints([LeverEnd()], Knots(scene));
    });

    private async Task InWorkshop(Func<Workshop, WorkshopIntegrationHarness, Task> play)
    {
        var scene = new Workshop { Name = "Workshop" };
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

    /// <summary>Selects a part, presses its Cut for the rope at place <paramref name="connection"/> among its connections, and takes one
    /// physical step.</summary>
    private static async Task Cut(Workshop scene, GpuBodyId part, int connection)
    {
        var camera = Assert.Single(Descendants(scene).OfType<Camera3D>());
        var target = scene.World.Parts.Single(item => item.AuthoredId == part);
        using (var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true,
            Position = camera.UnprojectPosition(target.GlobalPosition) }) scene._UnhandledInput(click);
        var ropes = scene.World.Construction.Connections.Count(link => link.Source == part || link.Target == part);
        var offered = Descendants(scene).OfType<Button>().Where(button => button.Text == "Cut rope").ToArray();
        Assert.Equal(ropes, offered.Length);
        offered[connection].EmitSignal(BaseButton.SignalName.Pressed);
        Assert.Single(Descendants(scene).OfType<Button>(), button => button.Text == "Cut queued" && button.Disabled);
        await scene.World.PlaybackWorkshop(WorkshopCommandKind.Step);
        Frame(scene);
    }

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
