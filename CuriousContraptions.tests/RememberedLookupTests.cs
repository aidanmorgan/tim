using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What the page looks up once and uses in every picture: the material of an animated colour, what a body hangs in, the ends of a
/// connection, and the height of the parts list. Each test changes what the looked-up thing comes from.</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>A Basket's ring lights up, the Basket goes pale, and the ring goes out again. failure: the colour goes on to the material that
    /// the ring drew with before it went pale, and the ring stays lit.</summary>
    [Fact]
    public void AColourReachesAPartThatWentPaleAfterItWasLit()
    {
        var (scene, _) = BenchScene(new PartId("ball"));
        try
        {
            var basket = scene.World.Registry.Create(new PartId("basket"));
            basket.PreparePreview();
            var ring = basket.Visual.GetChildren().OfType<MeshInstance3D>().Single(mesh => mesh.Mesh is TorusMesh);
            Color Shown() => Assert.IsType<StandardMaterial3D>(ring.GetActiveMaterial(0)).AlbedoColor with { A = 1f };
            void Light(float share)
            {
                var bindings = basket.Definition.Presentation.Bindings;
                for (var i = 0; i < bindings.Count; i++)
                    basket.ApplyDeclaredProperty(i, AnimationValue.Blend(WorkshopDeclaredPresentation.Value(bindings[i].Property, bindings[i].From),
                        WorkshopDeclaredPresentation.Value(bindings[i].Property, bindings[i].To), new(share)));
            }
            Light(0f);
            var resting = Shown();
            Light(1f);
            var lit = Shown();
            Assert.NotEqual(resting, lit);

            basket.SetOpacity(.5f);
            Assert.Equal(lit, Shown());
            Light(0f);
            Assert.Equal(resting, Shown());
            basket.SetOpacity(1f);
            Light(1f);
            Assert.Equal(lit, Shown());
            basket.Free();
        }
        finally { Release(scene); }
        Assert.Empty(godot.Errors.Drain());
    }

    /// <summary>A body stands where the simulation has it, also after the part or the world that it hangs in was moved. failure: the body is
    /// drawn away from its place by the way that its part went.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABodyIsDrawnAtItsPlaceWhateverItHangsIn(bool worldMoves) => OnADrawnBench((scene, parts) =>
    {
        var id = parts.Ball.AuthoredId;
        var body = Assert.IsAssignableFrom<Node3D>(parts.Ball.PhysicalVisual(id));
        var poses = new PresentedBodySet([new PresentedBody(id, default, new(16f, 32f, 0f), new(0f, 0f, 0f, 1f))]);
        var presentation = new WorkshopPhysicalPresentation();
        var world = scene.World.GlobalTransform;
        presentation.Apply(scene.World.InstalledParts, world, poses);
        var place = body.GlobalPosition;
        Assert.InRange(place.DistanceTo(world * new Vector3(1f, 2f, 0f)), 0f, .001f);

        Node3D holder = worldMoves ? scene.World : parts.Ball;
        holder.Position += new Vector3(.5f, 1f, 0f);
        presentation.Apply(scene.World.InstalledParts, world, poses);
        Assert.InRange(body.GlobalPosition.DistanceTo(place), 0f, .001f);
    });

    public enum WireChange { PartReplaced, AnotherSocket, Emptied }

    /// <summary>A wire runs between the sockets of the parts that are there now. failure: it ends at a part that was removed or replaced, or
    /// at the socket where it was before.</summary>
    [Theory]
    [InlineData(WireChange.PartReplaced)]
    [InlineData(WireChange.AnotherSocket)]
    [InlineData(WireChange.Emptied)]
    public void AWireEndsAtThePartsThatAreThere(WireChange change)
    {
        var (scene, _) = BenchScene(BothGateTests.Kind, PlacementAnswer.Applied);
        try
        {
            Assert.Empty(Cancel(scene));
            var wired = BothGateTests.Machine();
            Install(scene, wired);
            Frame(scene);
            var before = WireMiddles(scene);
            Assert.NotEmpty(before);

            switch (change)
            {
                case WireChange.PartReplaced:
                    Install(scene, wired with { Instances = WorkshopInstances.Empty, Connections = WorkshopConnections.Empty });
                    Frame(scene);
                    Install(scene, wired);
                    Frame(scene);
                    Assert.Equal(before, WireMiddles(scene));
                    // The wires hang on the new parts: they go with them.
                    foreach (var part in scene.World.Parts) part.Position += Vector3.Up;
                    Frame(scene);
                    Assert.All(before.Zip(WireMiddles(scene)), pair => Assert.InRange(pair.Second.DistanceTo(pair.First + Vector3.Up), 0f, .001f));
                    break;
                case WireChange.AnotherSocket:
                    var link = wired.Connections[0];
                    Install(scene, wired with { Connections = WorkshopConnections.Empty.With(link) });
                    Frame(scene);
                    var kept = Assert.Single(WireMiddles(scene));
                    Install(scene, wired with { Connections = WorkshopConnections.Empty.With(wired.Connections[1]) });
                    Frame(scene);
                    Assert.NotEqual(kept, Assert.Single(WireMiddles(scene)));
                    break;
                case WireChange.Emptied:
                    Install(scene, wired with { Instances = WorkshopInstances.Empty, Connections = WorkshopConnections.Empty });
                    Frame(scene);
                    Assert.Empty(WireMiddles(scene));
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(change));
            }
        }
        finally { Release(scene); }
        Assert.Empty(godot.Errors.Drain());
    }

    private static Vector3[] WireMiddles(Workshop scene) => Descendants<Node3D>(scene).Single(node => node.Name == "WorkshopConnections").GetChildren()
        .OfType<MeshInstance3D>().Where(mesh => mesh.Visible && mesh.Mesh is CylinderMesh).Select(mesh => mesh.GlobalPosition).ToArray();

    /// <summary>The parts list makes room for the settings of a chosen part and takes the room back, and follows the window. failure: the panel
    /// runs out of the page, or stays short after the settings are gone.</summary>
    [Fact]
    public void ThePartsListFitsBesideWhatElseThePanelShows() => OnADrawnBench((scene, parts) =>
    {
        var root = godot.Tree.Root;
        var window = root.Size;
        var list = Named(scene, "PartsScroll");
        var panel = Assert.Single(Descendants<PanelContainer>(scene), panel => panel.IsAncestorOf(list));
        void OnThePage()
        {
            var drawn = panel.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, panel.Size);
            Assert.True(root.GetVisibleRect().Encloses(drawn), $"the panel leaves the page: {drawn}");
        }
        try
        {
            var alone = (List: list.Size.Y, Panel: panel.Size.Y);
            OnThePage();

            Assert.Empty(Select(scene, parts.Wall));
            Settle(scene);
            Assert.True(list.Size.Y < alone.List, "precondition: the settings of a wall take room from the list");
            OnThePage();

            Assert.Empty(Cancel(scene));
            Settle(scene);
            Assert.InRange(list.Size.Y, alone.List - 1f, alone.List + 1f);
            Assert.InRange(panel.Size.Y, alone.Panel - 1f, alone.Panel + 1f);

            root.Size = new(915, 412);
            Settle(scene);
            OnThePage();
        }
        finally { root.Size = window; godot.Engine.Iteration(); }
    });
}
