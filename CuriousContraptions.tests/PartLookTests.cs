using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>How a part in hand, and a part at another depth in the front view, is drawn, and what ends a drag. The look is read from the
/// materials that the meshes are drawn with: the project's renderer ignores a node's own transparency.</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>The time that the search for a place goes by. It stands still until a test moves it on.</summary>
    private sealed class SearchClock : TimeProvider
    {
        private TimeSpan _now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _now.Ticks;
        public void Wait(double seconds) => _now += TimeSpan.FromSeconds(seconds);
    }

    /// <summary>What a part's meshes are drawn with, without the ring of a selected part, which is the last child.</summary>
    private static StandardMaterial3D[] Drawn(MachinePart part) =>
        part.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Where(mesh => mesh != part.GetChild(part.GetChildCount() - 1))
            .SelectMany(mesh => Enumerable.Range(0, mesh.Mesh.GetSurfaceCount()).Select(mesh.GetActiveMaterial)).OfType<StandardMaterial3D>().ToArray();

    private static float Opacity(StandardMaterial3D material) =>
        material.Transparency == BaseMaterial3D.TransparencyEnum.Disabled ? 1f : material.AlbedoColor.A;

    /// <summary>The opacity of the part's most solid surface.</summary>
    private static float Opacity(MachinePart part) => Drawn(part).Max(Opacity);

    /// <summary>Every surface of every part is drawn with the given share of its own opacity, another part of the same kind keeps its look, and
    /// at 1 all is as it was. failure: a part in hand looks like one that stands there, a collar or a mark stays solid, a placed part keeps
    /// a pale look, or parts of the same kind pale together.</summary>
    [Fact]
    public void EveryPartCanBeSeenThroughAndGetsItsOwnLookBack()
    {
        var (scene, _) = BenchScene(new PartId("ball"));
        try
        {
            var registry = scene.World.Registry;
            foreach (var id in registry.Definitions.Keys)
            {
                var (part, other) = (registry.Create(id), registry.Create(id));
                part.PreparePreview();
                other.PreparePreview();
                static (Color, float, BaseMaterial3D.DepthDrawModeEnum)[] Look(MachinePart of) =>
                    Drawn(of).Select(material => (material.AlbedoColor, Opacity(material), material.DepthDrawMode)).ToArray();
                var (own, others) = (Look(part), Look(other));
                Assert.NotEmpty(own);

                part.SetOpacity(.5f);
                Assert.All(Drawn(part).Zip(own), pair => Assert.Equal(pair.Second.Item2 * .5f, Opacity(pair.First), 3));
                Assert.Equal(others, Look(other));

                part.SetOpacity(1f);
                Assert.Equal(own, Look(part));
                part.Free();
                other.Free();
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>What decides which shader a material needs. A picture on it does not: every shader reads one.</summary>
    private static (BaseMaterial3D.CullModeEnum, bool, BaseMaterial3D.ShadingModeEnum) Shader(StandardMaterial3D material) =>
        (material.CullMode, material.EmissionEnabled, material.ShadingMode);

    /// <summary>The bench draws a pale material of every kind that a solid surface of some part needs, from the first picture on. failure: the first
    /// press that makes such a part pale waits for the renderer to make a shader, 50 ms and more.</summary>
    [Fact]
    public void TheBenchAlreadyDrawsEveryKindOfPaleMaterial()
    {
        var (scene, _) = BenchScene(new PartId("ball"));
        try
        {
            var ready = scene.GetNode("Workbench").GetChildren().OfType<MeshInstance3D>().Select(mesh => mesh.MaterialOverride).OfType<StandardMaterial3D>()
                .Where(material => material.Transparency == BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass).Select(Shader).ToHashSet();
            foreach (var id in scene.World.Registry.Definitions.Keys)
            {
                var part = scene.World.Registry.Create(id);
                part.PreparePreview();
                part.SetOpacity(.5f);
                Assert.All(Drawn(part).Where(material => material.Transparency == BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass),
                    material => Assert.True(ready.Contains(Shader(material)), $"{id} needs {Shader(material)}"));
                part.Free();
            }
        }
        finally { Release(scene); }
    }

    /// <summary>Many pale parts of one kind draw with the same few materials. failure: with a large machine on the bench, the press that takes a strand
    /// in hand makes materials for every part and holds up the page.</summary>
    [Fact]
    public void PalePartsOfOneKindShareTheirMaterials()
    {
        var (scene, _) = BenchScene(new PartId("ball"));
        try
        {
            var dominoes = Enumerable.Range(0, 3).Select(_ => scene.World.Registry.Create(new PartId("domino"))).ToArray();
            foreach (var domino in dominoes)
            {
                domino.PreparePreview();
                domino.SetOpacity(.5f);
            }
            Assert.Equal(Drawn(dominoes[0]).Distinct().Count(), dominoes.SelectMany(Drawn).Distinct().Count());
            foreach (var domino in dominoes) domino.Free();
        }
        finally { Release(scene); }
    }

    /// <summary>A Basket's ring that lights up while the Basket is seen through shows its declared colour and stays as pale. failure: a lamp
    /// keeps its old colour, or a lit part is solid again.</summary>
    [Fact]
    public void ADeclaredColourReachesAPartThatIsSeenThrough()
    {
        var (scene, _) = BenchScene(new PartId("ball"));
        try
        {
            var basket = scene.World.Registry.Create(new PartId("basket"));
            basket.PreparePreview();
            basket.SetOpacity(.5f);
            var ring = basket.Visual.GetChildren().OfType<MeshInstance3D>().Single(mesh => mesh.Mesh is TorusMesh);
            var bindings = basket.Definition.Presentation.Bindings;
            for (var i = 0; i < bindings.Count; i++)
                basket.ApplyDeclaredProperty(i, AnimationValue.Blend(WorkshopDeclaredPresentation.Value(bindings[i].Property, bindings[i].From),
                    WorkshopDeclaredPresentation.Value(bindings[i].Property, bindings[i].To), new(1f)));
            Assert.Equal(new Color(1f, 1f, 1f, .5f), Assert.IsType<StandardMaterial3D>(ring.GetActiveMaterial(0)).AlbedoColor);
            basket.Free();
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A Bumper at another depth of the front view is pale. The page's index of animated values reaches its ring there, and also the ring
    /// of the new Bumper that Undo brings back after Remove. failure: the ring keeps its resting colour, is solid again, or the values
    /// go to artwork that is gone.</summary>
    [Fact]
    public async Task APaleBumpersRingLightsAlsoAfterRemoveAndUndo()
    {
        var (bumper, id) = (new PartId("bumper"), new GpuBodyId(50));
        var (scene, _) = BenchScene(bumper, PlacementAnswer.Applied);
        await using var session = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        try
        {
            Install(scene, scene.World.Construction with
            {
                Instances = new(WorkshopInput.Generic(RuntimeTestServices.Bundle, bumper, id, 0f, 1f, -2f, 0, 0, 0, 1))
            });
            Action(scene, "Front view");
            var first = await LitWhilePale();

            Action(scene, "3D view");
            Assert.Empty(Cancel(scene));
            Assert.Empty(Select(scene, first));
            Action(scene, "Remove");
            Assert.Empty(scene.World.Parts);
            await session.Construct(scene.World.Construction);
            await scene.UndoAsync();
            // Selecting the Bumper had brought its depth forward.
            Action(scene, "Front view");
            PressKey(scene, Key.Pageup);
            Assert.NotSame(first, await LitWhilePale());
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }

        async Task<MachinePart> LitWhilePale()
        {
            await session.Construct(scene.World.Construction);
            var part = Assert.Single(scene.World.Parts);
            var bindings = part.Definition.Presentation.Bindings;
            session.Show(default, [.. Enumerable.Range(0, bindings.Count).Select(i => session.Declared(id, i))]);
            // As the world does in each display frame.
            session.Client.SetDeclaredVisible(id, part.IsVisibleInTree());
            session.Frame();
            Assert.True(session.Client.TryDeclaredFrame(session.At(default), id, out var samples));
            foreach (var sample in samples) part.ApplyDeclaredProperty(sample.Binding, sample.Value);
            var ring = part.Visual.GetNode<MeshInstance3D>("ImpactRing");
            var drawn = Assert.IsType<StandardMaterial3D>(ring.GetActiveMaterial(0));
            float Lit(PresentationProperty colour) => bindings.Single(binding => binding.Property == colour).To;
            Assert.Equal((Lit(PresentationProperty.AlbedoRed), Lit(PresentationProperty.AlbedoGreen), Lit(PresentationProperty.AlbedoBlue)),
                (drawn.AlbedoColor.R, drawn.AlbedoColor.G, drawn.AlbedoColor.B));
            Assert.InRange(Opacity(drawn), .05f, .5f);
            return part;
        }
    }

    /// <summary>In the front view a ball 2 m behind the chosen depth is pale and the one at that depth is not; in the 3D view both have their own
    /// look. failure: the player cannot tell which parts are at the depth where the next one goes.</summary>
    [Fact]
    public void TheFrontViewPalesThePartsAtOtherDepths()
    {
        var ball = new PartId("ball");
        var (scene, _) = BenchScene(ball, PlacementAnswer.Applied);
        try
        {
            Install(scene, scene.World.Construction with
            {
                Instances = new(WorkshopInput.Generic(RuntimeTestServices.Bundle, ball, new(50), -2f, BallStanding, 0f, 0, 0, 0, 1),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, ball, new(51), 2f, BallStanding, -2f, 0, 0, 0, 1))
            });
            float Of(ulong id) => Opacity(scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(id)));

            Action(scene, "Front view");
            Assert.Equal(1f, Of(50));
            Assert.InRange(Of(51), .05f, .5f);
            Action(scene, "3D view");
            Assert.Equal((1f, 1f), (Of(50), Of(51)));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A click or a release beside another ball, where the search takes many frames: the ball stands pale where the pointer was, also when
    /// the pointer goes on, and then the ball stands beside the other one. Escape gives it up. failure: the page
    /// hangs until the place is found, the click is lost, or the ball lands where the pointer went afterwards.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AClickOrAReleaseGetsItsPlaceOverSeveralFrames(bool drag, bool givenUp)
    {
        var viewport = new SubViewport { Size = new(1440, 900), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var ball = new PartId("ball");
        var (scene, _) = BenchScene(ball, PlacementAnswer.Applied, viewport: viewport);
        try
        {
            var (taken, start) = (new Vector3(-3f, BallStanding, 0f), new Vector3(0f, BallStanding, 0f));
            WorkshopGenericInstance Ball(ulong id, Vector3 at) => WorkshopInput.Generic(RuntimeTestServices.Bundle, ball, new(id), at.X, at.Y, at.Z, 0, 0, 0, 1);
            Install(scene, scene.World.Construction with { Instances = drag ? new(Ball(50, taken), Ball(51, start)) : new(Ball(50, taken)) });
            godot.Engine.Iteration();
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var middle = camera.UnprojectPosition(BenchMiddle);
            var grabbed = drag ? camera.UnprojectPosition(start) : middle;
            Vector2 On(float x, float z) => grabbed + camera.UnprojectPosition(new(x, BenchMiddle.Y, z)) - middle;
            void MoveTo(Vector2 at)
            {
                using var slide = new InputEventMouseMotion { Position = at, GlobalPosition = at };
                viewport.PushInput(slide, true);
            }
            void Button(Vector2 at, bool down)
            {
                using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at };
                viewport.PushInput(press, true);
            }
            if (drag) { Assert.Empty(Cancel(scene)); Button(grabbed, true); }
            var part = drag ? scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(51))
                : Assert.Single(Descendants<MachinePart>(scene).Except(scene.World.Parts));
            var judged = Opacity(part);
            scene.SearchTime = scene.FinishTime = TimeSpan.Zero; // One step in each frame.

            MoveTo(On(-3f, .4f));
            if (drag) Button(On(-3f, .4f), false);
            else Assert.Empty(Click(scene, On(-3f, .4f)));
            var waits = part.Position;
            void Waits()
            {
                Assert.Equal(drag ? 2 : 1, scene.World.Parts.Count);
                Assert.True(Opacity(part) < judged && part.Visible);
                Assert.InRange(part.Position.DistanceTo(waits), 0f, .002f);
                Assert.InRange(part.Position.DistanceTo(taken), 0f, .67f);
            }
            Waits();
            MoveTo(On(3f, 1f));
            for (var frame = 0; frame < 3; frame++) scene._Process(0);
            Waits();

            if (givenUp) Assert.Empty(Cancel(scene));
            for (var frame = 0; frame < 5000 && (givenUp ? frame < 3 : drag ? Opacity(part) < judged : scene.World.Parts.Count == 1); frame++) scene._Process(0);
            var placed = scene.World.Parts.Where(placed => placed.AuthoredId != new GpuBodyId(50)).ToArray();
            if (givenUp && !drag) Assert.Empty(placed);
            else
            {
                var only = Assert.Single(placed);
                Assert.Equal(1f, Opacity(only));
                if (givenUp) Assert.InRange(only.Position.DistanceTo(start), 0f, .002f);
                else Assert.InRange(only.Position.DistanceTo(taken), .67f, 1.2f);
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>A button that ends a drag puts the part back where it stood, also when it was pressed by the keyboard while the mouse button is
    /// down. failure: the part stays shown at a place where the machine does not have it.</summary>
    [Theory]
    [InlineData("ball", "Front view")]
    [InlineData("ball", "Reset camera")]
    [InlineData("ball", "View ↷")]
    [InlineData("ball", "Move mode")]
    [InlineData("wall", "Resize mode")]
    [InlineData("battery", "Power")]
    [InlineData("ball", "Choose a part")]
    public void AButtonThatEndsADragPutsThePartBack(string kind, string label)
    {
        var viewport = new SubViewport { Size = new(1440, 900), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var (scene, _) = BenchScene(new PartId(kind), PlacementAnswer.Applied, viewport: viewport);
        try
        {
            Assert.Empty(ClickBench(scene));
            Assert.Empty(Cancel(scene));
            godot.Engine.Iteration();
            var part = Assert.Single(scene.World.Parts);
            var start = part.Position;
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var (grabbed, away) = (camera.UnprojectPosition(start), camera.UnprojectPosition(start + new Vector3(2f, 0f, 1f)));
            void Button(Vector2 at, bool down)
            {
                using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at };
                viewport.PushInput(press, true);
            }

            Button(grabbed, true);
            using (var slide = new InputEventMouseMotion { Position = away, GlobalPosition = away }) viewport.PushInput(slide, true);
            Assert.True(part.Position.DistanceTo(start) > 1f, $"{part.Position}");
            if (label == "Power") Tool(scene, label).EmitSignal(BaseButton.SignalName.Pressed);
            else if (label == "Choose a part") Choose(scene, new PartId("weight"));
            else Action(scene, label);
            Assert.InRange(part.Position.DistanceTo(start), 0f, .002f);

            Button(away, false);
            Assert.InRange(part.Position.DistanceTo(start), 0f, .002f);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }
}
