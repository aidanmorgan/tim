using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What the status line says of a part that falls off the bench, on the real page over the shipped engine, and the drawn bench.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class FallenPartTests(NativeSceneFixture godot)
{
    private const string Fell = "The Basketball fell off the bench.";

    // Defects: the player does not learn why the ball is gone; or the page says it again and again over newer words, also of a part that
    // lies on the bench (the Bowling ball) or hangs over the edge by a rope (the Weight, 3 m below its anchor and so below the bench).
    [Fact]
    public async Task APartThatFallsOffTheBenchIsNamedOnceInEachRun()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var scene = new Workshop { Name = "Workshop" };
        scene.StartObservation = _ => Task.CompletedTask; // Explicit native stand-in for browser registration.
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(transport.Client);
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            scene.SetProcess(false); scene.World.SetProcess(false);
            await scene.World.ReplaceConstruction(new(new(2), WorkshopCadenceSettings.Default(),
                new([PlayRun.Part("ball", 101, new(9.5f, 1, 0)), PlayRun.Part("bowling", 102, new(0, 0, 0)),
                    PlayRun.Part("rope_anchor", 103, new(10, 1, 3)), PlayRun.Part("weight", 104, new(10, -3, 3))]),
                Connections: new([new(new(103), new PortId("Tie"), new(104), new PortId("Tie"), WorkshopConnectionDomain.Rope, 3f)])));
            for (var run = 0; run < 2; run++)
            {
                Press("▶  Run machine");
                await Until(() => scene.World.WorkshopPhase == WorkshopSimulationPhase.Running);
                await Until(() => Status() == Fell);

                Press("Pause");
                await Until(() => scene.World.WorkshopPhase == WorkshopSimulationPhase.Paused && Status() != Fell);
                Press("Resume");
                await Until(() => scene.World.WorkshopPhase == WorkshopSimulationPhase.Running);
                var drawn = scene.World.DisplaySimulationTime;
                await Until(() => scene.World.DisplaySimulationTime.SecondsSince(drawn) > .5f);
                Assert.DoesNotContain("fell off", Status(), StringComparison.Ordinal);

                Press("↶ Reset");
                await Until(() => scene.World.WorkshopPhase == WorkshopSimulationPhase.Building);
                Assert.DoesNotContain("fell off", Status(), StringComparison.Ordinal);
            }
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
        Assert.Empty(godot.Errors.Drain());

        string Status() => Assert.Single(All<Label>(), label => label.Name == "WorkshopStatus").Text;
        void Press(string label) => Assert.Single(All<Button>(), button => button.Text == label ||
            (button.HasMeta("action_label") && button.GetMeta("action_label").AsString() == label)).EmitSignal(BaseButton.SignalName.Pressed);
        IEnumerable<T> All<T>() where T : Node => scene.FindChildren("*", "", true, false).OfType<T>().Where(node => !node.IsQueuedForDeletion());
        async Task Until(Func<bool> shown)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                // One frame of a 60 Hz screen, while a machine that runs makes its two ticks.
                if (transport.SimulationPhase == WorkshopSimulationPhase.Running) await transport.AdvanceWithoutDelivery(2);
                transport.StallBrowser(1000 / 60d);
                godot.Engine.Iteration();
                scene.World._Process(0); scene._Process(0);
                if (shown()) return;
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"The page stays at {scene.World.WorkshopPhase}, \"{Status()}\".");
                await Task.Delay(1, TestContext.Current.CancellationToken);
            }
        }
    }

    // Defect: the picture of the bench and its solid are two lists, and one of them changes alone. Every solid is drawn at its place, in
    // its size.
    [Fact]
    public void TheBenchIsDrawnWhereItIsSolid()
    {
        var stage = new Node3D();
        godot.Tree.Root.AddChild(stage);
        try
        {
            Workbench.Draw(stage);
            var construction = PlayRun.Scene();
            var scene = PlayRun.Compiled(construction).Scene;
            var bench = scene.Bodies.ToArray().Single(body => body.Id == construction.Instances.Identities.Bench);
            Assert.Equal((new CellOrigin(0, 0, 0), new LocalPosition(0, 0, 0), CanonicalRotation.Identity), (bench.Cell, bench.Local, bench.Rotation));
            var solids = scene.Colliders.ToArray().Where(collider => collider.Body == bench.Id).ToArray();
            var pictures = stage.GetChildren().OfType<MeshInstance3D>().ToArray();
            Assert.NotEmpty(solids);
            Assert.Equal(solids.Length, pictures.Length);
            foreach (var solid in solids)
            {
                var at = new Vector3(solid.Pose.Translation.X, solid.Pose.Translation.Y, solid.Pose.Translation.Z);
                var size = solid.Shape == CuriousContraptions.Abstractions.ColliderShapeKind.Sphere ? Vector3.One * solid.Radius.Value * 2
                    : new Vector3(solid.HalfExtents.X, solid.HalfExtents.Y, solid.HalfExtents.Z) * 2;
                Assert.Single(pictures, picture => picture.Position.DistanceTo(at) < .001f && picture.Mesh.GetAabb().Size.DistanceTo(size) < .01f);
            }
        }
        finally { stage.Free(); }
        Assert.Empty(godot.Errors.Drain());
    }
}
