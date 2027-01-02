using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What the status line says of a part that falls off the bench, on the real page over the shipped engine, and the drawn bench.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed partial class FallenPartTests(NativeSceneFixture godot)
{
    private const string Fell = "The Basketball fell off the bench.";

    // Defects: the player does not learn why the ball is gone; or the page says it again and again over newer words, also of a part that
    // lies on the bench (the Bowling ball) or hangs over the edge by a rope (the Weight, 3 m below its anchor and so below the bench).
    [Fact]
    public Task APartThatFallsOffTheBenchIsNamedOnceInEachRun() => Play(new(new(2), WorkshopCadenceSettings.Default(),
        new([PlayRun.Part("ball", 101, new(9.5f, 1, 0)), PlayRun.Part("bowling", 102, new(0, 0, 0)),
            PlayRun.Part("rope_anchor", 103, new(10, 1, 3)), PlayRun.Part("weight", 104, new(10, -3, 3))]),
        Connections: new([new(new(103), new PortId("Tie"), new(104), new PortId("Tie"), WorkshopConnectionDomain.Rope, 3f)])), async page =>
    {
        for (var run = 0; run < 2; run++)
        {
            await page.Run();
            await page.Until(() => page.Status == Fell);

            page.Press("Pause");
            await page.Until(() => page.Phase == WorkshopSimulationPhase.Paused && page.Status != Fell);
            page.Press("Resume");
            await page.Until(() => page.Phase == WorkshopSimulationPhase.Running);
            var drawn = page.Scene.World.DisplaySimulationTime;
            await page.Until(() => page.Scene.World.DisplaySimulationTime.SecondsSince(drawn) > .5f);
            Assert.DoesNotContain("fell off", page.Status, StringComparison.Ordinal);

            page.Press("↶ Reset");
            await page.Until(() => page.Phase == WorkshopSimulationPhase.Building);
            Assert.DoesNotContain("fell off", page.Status, StringComparison.Ordinal);
        }
    });

    // Defects: a part that falls later is never named, or the first name comes back over it; or the second Basketball gives the words of the
    // first, so that the player does not notice it. They start 9 and 17 m higher and so fall past the bench one after the other.
    [Fact]
    public Task OfSeveralPartsTheLastToFallIsNamedLast() => Play(PlayRun.Scene(PlayRun.Part("bowling", 101, new(9.5f, 10, 2)),
        PlayRun.Part("ball", 102, new(9.5f, 1, -2)), PlayRun.Part("ball", 103, new(9.5f, 18, 0))), async page =>
    {
        const string again = "Another Basketball fell off the bench, 2 so far.";
        await page.Run();
        await page.Until(() => page.Status == Fell);
        await page.Until(() => page.Status == "The Bowling ball fell off the bench.");
        await page.Until(() => page.Status == again);
        await page.Until(() => page.Height(103) < -20);
        Assert.Equal(again, page.Status);
    });

    // Defect: of parts that fall in one frame only the last is named. A rope makes the Weight wait for the Balloon that it pulls down; two
    // Basketballs fall side by side.
    [Theory]
    [InlineData("weight", "balloon", "The Weight and the Balloon fell off the bench.")]
    [InlineData("ball", "ball", "2 parts fell off the bench.")]
    public Task PartsThatFallTogetherAreToldTogether(string low, string high, string words)
    {
        var roped = low != high;
        var machine = PlayRun.Scene(PlayRun.Part(low, 101, new(9.5f, 1, roped ? 0 : -2)), PlayRun.Part(high, 102, new(9.5f, roped ? 3 : 1, roped ? 0 : 2)));
        if (roped) machine = machine with { Connections = new([new(new(101), new PortId("Tie"), new(102), new PortId("Tie"), WorkshopConnectionDomain.Rope, 2f)]) };
        return Play(machine, async page =>
        {
            await page.Run();
            await page.Until(() => page.Status.Contains("fell off", StringComparison.Ordinal));
            Assert.Equal(words, page.Status);
            await page.Until(() => page.Height(102) < -20);
            Assert.Equal(words, page.Status);
        });
    }

    // Defect: the words of the button under a resting mouse cover the fall, of the first part or of the one that falls after it. Control:
    // before the first fall the line holds the button's words.
    [Fact]
    public Task EachFallIsReadWhileTheMouseRestsOnAButton() => Play(PlayRun.Scene(PlayRun.Part("bowling", 101, new(9.5f, 14, 2)),
        PlayRun.Part("ball", 102, new(9.5f, 5, -2))), async page =>
    {
        await page.Run();
        page.Rest("Goal");
        await page.Until(() => page.Seen.StartsWith("Goal: ", StringComparison.Ordinal));
        Assert.True(page.Height(102) > 0, "the ball fell before the mouse rested on the button");
        await page.Until(() => page.Status == Fell);
        while (page.Status == Fell)
        {
            Assert.Equal(Fell, page.Seen);
            await page.Until(() => true);
        }
        await page.Until(() => page.Height(101) < -20);
        Assert.Equal("The Bowling ball fell off the bench.", page.Seen);
    });

    // Defect: the sentence takes the place of a refusal that the player has not read. The worker refuses the press on Pause while the ball is
    // still in the air; the ball falls past the bench, and is named only after the next press.
    [Fact]
    public Task ARefusalStandsBeforeTheSentenceUntilTheNextPress() => Play(PlayRun.Scene(PlayRun.Part("ball", 101, new(9.5f, 3, 0))), async page =>
    {
        const string refused = "That rope is no longer there.";
        await page.Run();
        page.Transport.RewriteNextDispatch = command => command with { Kind = WorkshopCommandKind.CutRope, Cut = new(ulong.MaxValue) };
        page.Press("Pause");
        await page.Until(() => page.Status == refused);
        Assert.True(page.Height(101) > 0, "the ball fell before the refusal came");
        await page.Until(() => page.Height(101) < -10);
        Assert.Equal(refused, page.Status);

        page.Transport.HoldNextDispatch = true;
        page.Press("Pause");
        var frames = 0;
        await page.Until(() => ++frames == 3);
        Assert.Equal("Pausing.", page.Status);
        page.Transport.ReleaseDispatch();
        await page.Until(() => page.Status == Fell);
        await page.Until(() => ++frames == 60);
        Assert.Equal((WorkshopSimulationPhase.Paused, Fell), (page.Phase, page.Status));
    });

    // Defect: a number that the player himself dropped with Escape holds the sentence back, as a refusal does, until he presses something else.
    [Fact]
    public Task ADroppedNumberDoesNotHoldTheSentenceBack() => Play(PlayRun.Scene(
        PlayRun.Part("ball", 101, new(9.5f, 3, 0)), PlayRun.Part("motor", 102, new(0, 3, 0))), async page =>
    {
        await page.Run();
        page.Choose(new(102));
        await page.Until(() => page.Speed is { Editable: true } speed && speed.IsVisibleInTree());
        page.TypeSpeedAndDropIt();
        Assert.Equal("The typed number is not taken.", page.Status);
        Assert.True(page.Height(101) > 0, "the ball fell before the number was dropped");
        await page.Until(() => page.Height(101) < -10);
        Assert.Equal(Fell, page.Status);
    });

    // Defect: the sentence takes the place of a refusal that the page itself gives. Save is refused while the ball is still in the air.
    [Fact]
    public Task WhyAMachineThatRunsIsNotSavedStandsBeforeTheSentence() => Play(PlayRun.Scene(PlayRun.Part("ball", 101, new(9.5f, 3, 0))), async page =>
    {
        const string refused = "Press Back to building before saving.";
        await page.Run();
        page.Press("Save");
        Assert.Equal(refused, page.Status);
        Assert.True(page.Height(101) > 0, "the ball fell before Save was refused");
        await page.Until(() => page.Height(101) < -10);
        Assert.Equal(refused, page.Status);
        page.Press("Pause");
        await page.Until(() => page.Status == Fell);
    });

    // Defect: a machine that has reached its goal is told of what falls off afterwards, as if something had gone wrong. The lesson is the one
    // whose balloon a Bowling ball bursts after 0.7 s, with a second Bowling ball that falls beside the bench from 8 m and passes it after
    // about 1.4 s. Control: without the first ball the goal is not reached, and the same fall is told.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnceTheGoalIsReachedNoFallIsTold(bool reached)
    {
        var content = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json"), TestContext.Current.CancellationToken))!.AsArray();
        content.Single(lesson => lesson!["id"]!.GetValue<string>() == "burst_of_motion")!["inventory"]![0]!["count"] = 2;
        await Play(PlayRun.Scene(), async page =>
        {
            // The page installs the shipped lessons when it starts, so this one takes their place only now.
            using var catalogue = PuzzleCatalogue.Scoped(PuzzleCatalogue.ReadDefinitions(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
                content.ToJsonString()));
            var lesson = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("burst_of_motion"), new(3),
                WorkshopCadenceSettings.Default(), new(101), new(1f));
            if (!reached) lesson = lesson.WithoutInstance(lesson.Instances.Single(part => !part.Locked).Id);
            await page.Scene.World.ReplaceConstruction(lesson.WithInstance(RuntimeTestServices.Bundle, PlayRun.Part("bowling", 201, new(9.5f, 8, 0))));
            await page.Run();
            var told = false;
            await page.Until(() =>
            {
                told |= page.Status.Contains("fell off", StringComparison.Ordinal);
                return page.Height(201) < -10;
            });
            Assert.Equal(reached ? WorkshopGoalPhase.Solved : WorkshopGoalPhase.Waiting, page.Scene.World.GoalPhase);
            Assert.Equal(!reached, told);
        });
    }

    // Defect: a Tennis ball made larger grows into the bench, which pushes it up slowly in the Run; a ball of 1 m rises by up to 0.75 m. Limit:
    // a tenth of that, which also holds its first small bounce. Control: it stands on the bench, so its middle is a radius above the top.
    [Theory]
    [InlineData(1f)]
    [InlineData(2f)]
    public Task ABallMadeLargerRestsOnTheBenchInARun(float radius) => Play(PlayRun.Scene(PlayRun.Part("tennis", 101, new(0, Workbench.Corners[0].Y + .25f, 0))), async page =>
    {
        var ball = (WorkshopGenericInstance)page.Scene.World.Construction.Instances.Single();
        var parameters = ball.Parameters.ToDictionary();
        parameters[new("radius")] = radius;
        var resized = page.Scene.Ask(_ => page.Scene.ApplyDeclaredParametersAsync(ball.Id, new(parameters)));
        await page.Until(() => resized.IsCompleted);
        await page.Run();
        var (start, highest, began) = (page.Height(101), float.MinValue, page.Scene.World.DisplaySimulationTime);
        await page.Until(() =>
        {
            highest = MathF.Max(highest, page.Height(101));
            return page.Scene.World.DisplaySimulationTime.SecondsSince(began) > 3;
        });
        Assert.Equal(Workbench.Corners[0].Y + radius, start, .05f);
        Assert.True(highest < start + .075f, $"the ball rose from {start} to {highest}");
    });

    private async Task Play(WorkshopConstruction machine, Func<Page, Task> play, MemoryStore? store = null)
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var scene = new Workshop { Name = "Workshop", SaveStore = store ?? new MemoryStore() };
        scene.StartObservation = _ => Task.CompletedTask; // Explicit native stand-in for browser registration.
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(transport.Client);
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            scene.SetProcess(false); scene.World.SetProcess(false);
            await scene.World.ReplaceConstruction(machine);
            await play(new(godot, scene, transport));
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
        Assert.Empty(godot.Errors.Drain());
    }

    private sealed class Page(NativeSceneFixture godot, Workshop scene, WorkshopActivationAnimationTests.NativeClient transport)
    {
        public Workshop Scene => scene;
        public WorkshopActivationAnimationTests.NativeClient Transport => transport;
        public WorkshopSimulationPhase Phase => scene.World.WorkshopPhase;
        /// <summary>How many of its 120 ticks a second the machine makes in one frame: 2 on a screen of 60 Hz, more on a slow page.</summary>
        public int TicksPerFrame { get; set; } = 2;
        public string Status => Assert.Single(All<Label>(), label => label.Name == "WorkshopStatus").Text;

        /// <summary>The height of a part's body in the picture's tick (m).</summary>
        public float Height(ulong part) => scene.World.WorkshopRead.Bodies.TryGet(new(part), out var body)
            ? (body.Body.Cell.Y + body.Body.Local.Y) / 16f : throw new InvalidOperationException($"No body {part}.");

        /// <summary>The words that the player sees on the hint line: the page's own, or those of a button.</summary>
        public string Seen => Assert.Single(Assert.Single(All<Label>(), label => label.Name == "WorkshopStatus").GetParent().GetChildren()
            .OfType<Label>(), label => label.IsVisibleInTree()).Text;

        /// <summary>The parts that wear the ring of a chosen part.</summary>
        public IEnumerable<GpuBodyId> Ringed => scene.World.Parts.Where(part =>
            part.GetChildren().OfType<MeshInstance3D>().Any(mesh => mesh is { Mesh: TorusMesh, Visible: true })).Select(part => part.AuthoredId);

        /// <summary>Holds a key of the camera for ten seconds of frames, as far as the view goes.</summary>
        public void Hold(Key code)
        {
            using var down = new InputEventKey { Keycode = code, Pressed = true };
            using var up = new InputEventKey { Keycode = code, Pressed = false };
            scene._UnhandledInput(down);
            for (var frame = 0; frame < 600; frame++) scene._Process(.016);
            scene._UnhandledInput(up);
        }

        /// <summary>Whether the middle of a part is on the page.</summary>
        public bool IsOnPage(GpuBodyId id) => scene.GetViewport().GetVisibleRect().HasPoint(
            Assert.Single(All<Camera3D>()).UnprojectPosition(scene.World.Parts.Single(part => part.AuthoredId == id).GlobalPosition));

        /// <summary>The names that stand in boxes on the bench.</summary>
        public IEnumerable<string> Named => Assert.Single(All<BenchDrawing>()).Paints.OfType<BenchWords>().Select(name => name.Words);

        /// <summary>That one name stands on the bench, with a line to this part: on the page, and clear of the part and of everything that can be
        /// pressed or read there. Gives its place.</summary>
        public Rect2 NamedOnlyAndClear(GpuBodyId id, string title, string when)
        {
            var (drawing, camera) = (Assert.Single(All<BenchDrawing>()), Assert.Single(All<Camera3D>()));
            var name = Assert.Single(drawing.Paints.OfType<BenchWords>());
            Assert.Equal(title, name.Words);
            Assert.Equal(Control.MouseFilterEnum.Ignore, drawing.MouseFilter);
            var seen = scene.World.Parts.Single(part => part.AuthoredId == id).FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>()
                .Where(mesh => mesh is { Mesh: not TorusMesh } && mesh.IsVisibleInTree())
                .SelectMany(mesh => mesh.Mesh.GetFaces().Select(corner => camera.UnprojectPosition(mesh.GlobalTransform * corner))).ToArray();
            var part = seen.Aggregate(new Rect2(seen[0], Vector2.Zero), static (box, corner) => box.Expand(corner));
            Assert.True(scene.GetViewport().GetVisibleRect().Encloses(name.Place), $"{when}: the name at {name.Place} leaves the page");
            Assert.False(part.Intersects(name.Place), $"{when}: the name at {name.Place} covers its part at {part}");
            foreach (var control in All<Control>().Where(control => control is BaseButton or PanelContainer or Label && control.IsVisibleInTree()))
                Assert.False(control.GetGlobalRect().Intersects(name.Place), $"{when}: the name at {name.Place} lies under {control.Name} at {control.GetGlobalRect()}");
            var line = Assert.Single(drawing.Paints.OfType<BenchLine>(), line => line.Line.Length == 2).Line;
            Assert.True(name.Place.Grow(1).HasPoint(line[0]), $"{when}: the line begins at {line[0]}, away from the name at {name.Place}");
            Assert.True(part.HasPoint(line[1]), $"{when}: the line ends at {line[1]}, away from the part at {part}");
            return name.Place;
        }

        /// <summary>Presses a part where the camera shows it.</summary>
        public void Choose(GpuBodyId id) => PressAt(scene.World.Parts.Single(part => part.AuthoredId == id).GlobalPosition);

        /// <summary>Presses the picture where the camera shows this place of the bench.</summary>
        public void PressAt(Vector3 place)
        {
            using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true,
                Position = Assert.Single(All<Camera3D>()).UnprojectPosition(place) };
            scene._UnhandledInput(press);
        }

        public void Press(string label) => Button(label).EmitSignal(BaseButton.SignalName.Pressed);

        /// <summary>The field for the speed of the chosen part.</summary>
        public LineEdit Speed => Assert.Single(All<LineEdit>(), number => number.Name == "speed");

        /// <summary>Types a digit for the speed of the chosen part and then presses Escape, both as the game gets its keys.</summary>
        public void TypeSpeedAndDropIt()
        {
            Speed.GrabFocus();
            Assert.True(Speed.HasFocus(), "the field does not take the keyboard");
            Speed.Edit();
            foreach (var key in new[] { Key.Key9, Key.Escape })
            {
                using var press = new InputEventKey { Keycode = key, Unicode = key == Key.Key9 ? '9' : 0, Pressed = true };
                Godot.Input.ParseInputEvent(press);
                Godot.Input.FlushBufferedEvents();
            }
        }

        /// <summary>Moves the mouse to the middle of a button, where it stays.</summary>
        public void Rest(string label)
        {
            var button = Button(label);
            var at = godot.Tree.Root.GetFinalTransform() * (button.GetGlobalTransformWithCanvas() * (button.Size / 2));
            using var move = new InputEventMouseMotion { Position = at, GlobalPosition = at };
            Godot.Input.ParseInputEvent(move);
            Godot.Input.FlushBufferedEvents();
        }

        public bool Shows(string label) => Button(label).IsVisibleInTree();

        /// <summary>Where a control stands on the page, by its name or by what its button says.</summary>
        public Rect2 Place(string name)
        {
            var control = All<Control>().SingleOrDefault(control => control.Name == name) ?? Button(name);
            return control.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, control.Size);
        }

        /// <summary>Looks at the page in a window of this size.</summary>
        public async Task OnWindow(Vector2I size, Action look)
        {
            var (root, frames) = (godot.Tree.Root, 0);
            var before = root.Size;
            try
            {
                root.Size = size;
                await Until(() => ++frames == 3);
                look();
            }
            finally { root.Size = before; }
        }

        /// <summary>The lessons that have a tick in the list.</summary>
        public IEnumerable<PuzzleId> Ticked
        {
            get
            {
                var picker = Assert.Single(All<OptionButton>(), list => list.Name == "LevelPicker");
                return PuzzleCatalogue.Playable.Append(default).Where(level => picker.GetItemIcon(LevelList.Item(picker, level)) is not null);
            }
        }

        private Button Button(string label) => Assert.Single(All<Button>(), button => button.Text == label ||
            (button.HasMeta("action_label") && button.GetMeta("action_label").AsString() == label));

        public async Task Run()
        {
            Press("▶  Run machine");
            await Until(() => Phase == WorkshopSimulationPhase.Running);
        }

        public async Task Until(Func<bool> shown)
        {
            var guard = new StallGuard(transport);
            while (true)
            {
                // One frame of the screen, while a machine that runs makes its ticks.
                if (transport.SimulationPhase == WorkshopSimulationPhase.Running)
                {
                    // The worker's own loop ends a Run that has had all its ticks.
                    if (transport.Schedule.Settings.RunTickLimit - transport.Committed.Tick.Value is > 0 and var left)
                        await transport.AdvanceWithoutDelivery((int)Math.Min((ulong)TicksPerFrame, left));
                    else await transport.CompleteRun();
                }
                transport.StallBrowser(1000d * TicksPerFrame / 120);
                godot.Engine.Iteration();
                scene.World._Process(0); scene._Process(0);
                if (shown()) return;
                Assert.False(guard.Stalls(), $"The page stays at {Phase}, \"{Status}\".");
                await Task.Delay(1, TestContext.Current.CancellationToken);
            }
        }

        private IEnumerable<T> All<T>() where T : Node => scene.FindChildren("*", "", true, false).OfType<T>().Where(node => !node.IsQueuedForDeletion());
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
