using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>A player's edit finishes between display frames, when the worker answers it. The next display frame must still present
/// and leave the bench editable, whatever the worker sends in between.</summary>
public sealed partial class PalettePlacementTests
{
    private const long NanosecondsPerMillisecond = 1_000_000;
    private static readonly float[] HintFade = [.4f, .7f];

    public enum PlayerEdit { Place, Drag, Raise, Lower, Turn, Tilt, Resize, Connect, Configure, Atmosphere, Undo, Remove, SwitchLesson, Load }

    /// <summary>The order of the reported fault: the edit's answer redraws the bench between frames, a worker message follows, then the
    /// display frame comes. Defect excluded: the frame presents at the time of the redraw, which the worker message has already
    /// passed, so the clock refuses it and the bench stops with its editor controls disabled.</summary>
    [Theory]
    [InlineData(PlayerEdit.Place)]
    [InlineData(PlayerEdit.Drag)]
    [InlineData(PlayerEdit.Raise)]
    [InlineData(PlayerEdit.Lower)]
    [InlineData(PlayerEdit.Turn)]
    [InlineData(PlayerEdit.Tilt)]
    [InlineData(PlayerEdit.Resize)]
    [InlineData(PlayerEdit.Connect)]
    [InlineData(PlayerEdit.Configure)]
    [InlineData(PlayerEdit.Atmosphere)]
    [InlineData(PlayerEdit.Undo)]
    [InlineData(PlayerEdit.Remove)]
    [InlineData(PlayerEdit.SwitchLesson)]
    [InlineData(PlayerEdit.Load)]
    public async Task AnEditAnsweredBetweenFramesLeavesTheBenchEditable(PlayerEdit edit)
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var scene = await LiveBench(transport);
        try
        {
            var before = scene.World.Construction;
            await AnswerBetweenFrames(scene, transport,() => Perform(scene, edit));
            await _laid;
            var edited = scene.World.Construction;
            Assert.NotEqual((before.Instances, before.Connections, before.Atmosphere, before.Puzzle.Id),
                (edited.Instances, edited.Connections, edited.Atmosphere, edited.Puzzle.Id));

            WorkerMessage(transport, 5);
            godot.Engine.Iteration();

            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.Empty(scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>());
            Assert.False(LevelPicker(scene).Disabled, "the bench no longer accepts edits");
            Assert.Equal(edited, scene.World.Construction);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>Control: a native clock that really runs backwards between frames is still refused, and the player is told.</summary>
    [Fact]
    public async Task AReversedClockStillStopsTheBenchAfterAnEdit()
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var scene = await LiveBench(transport);
        try
        {
            await AnswerBetweenFrames(scene, transport,() => Perform(scene, PlayerEdit.Raise));
            WorkerMessage(transport, 5);
            godot.Engine.Iteration();
            transport.ReverseBrowserClock(1);
            godot.Engine.Iteration();

            Assert.Equal(WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
            var fault = Assert.Single(scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>());
            Assert.Equal(FaultSite.Presentation, fault.Site);
            Assert.Contains("The page's own clock ran backwards.", fault.Detail, StringComparison.Ordinal);
            godot.Errors.Expect("The page's own clock ran backwards.");
        }
        finally { Release(scene); }
    }

    /// <summary>Display frames go on while an edit waits for the worker. Defect excluded: no frame begins until the answer comes, so a hint
    /// shown just before the edit stays faint and then jumps.</summary>
    [Fact]
    public async Task AHintKeepsFadingInWhileAnEditWaitsForItsAnswer()
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var scene = await LiveBench(transport);
        try
        {
            transport.Output(transport.Controls[^1], AnimationOutputKind.Acknowledgement); // The level that opened put its hint away.
            foreach (var control in new[] { WorkshopUiControl.Goal, WorkshopUiControl.ShowHint })
                Assert.Single(Descendants<Button>(scene), node => node.Name == WorkshopUiControlBoundary.NodeName(control))
                    .EmitSignal(Button.SignalName.Pressed);
            var hint = Assert.Single(Descendants<Label>(scene), node => node.Name == WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Hint));
            Assert.True(hint.IsVisibleInTree(), "precondition: the hint is shown");
            var reveal = transport.Controls.Last(control => control.Target == RuntimeTestServices.Core.UiCurves.Hint.AnimationTarget);
            transport.Output(reveal, AnimationOutputKind.Acknowledgement);
            transport.ShowInterface(reveal with { To = .1f });
            WorkerMessage(transport, 40);
            godot.Engine.Iteration();
            Assert.Equal(.1f, hint.Modulate.A);

            var shown = new List<float>();
            await HoldNativeEditorAcknowledgement(transport, () => ObserveEditorCompletion(scene, () => Perform(scene, PlayerEdit.Raise)), () =>
            {
                foreach (var opacity in HintFade)
                {
                    WorkerMessage(transport, 40);
                    transport.ShowInterface(reveal with { To = opacity });
                    CollectUnused();
                    RenderingServer.ForceDraw(false);
                    godot.Engine.Iteration();
                    Assert.True(RenderingServer.HasChanged(), $"the hint at {opacity} was not drawn");
                    shown.Add(hint.Modulate.A);
                }
            });

            Assert.Equal(HintFade, shown);
            Assert.NotEqual(WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
        }
        finally { Release(scene); }
    }

    /// <summary>The bench presents the edited world, however many frames began while the edit waited. Defect excluded: a waiting frame
    /// uses up the new world's only pose sample, so the bench goes on answering for the world before the edit.</summary>
    [Fact]
    public async Task TheEditedWorldIsPresentedThoughAFrameBeganBeforeTheAnswer()
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var scene = await LiveBench(transport);
        try
        {
            var movable = new PartId("weight");
            await scene.Ask(_ => scene.PlaceAsync(movable, new(new(-2f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None)));
            Assert.Empty(Select(scene, scene.World.Parts.Single(part => part.PartId == new PartId("wall"))));
            await HoldNativeEditorAcknowledgement(transport, () => ObserveEditorCompletion(scene, () => Perform(scene, PlayerEdit.Raise)), () =>
            {
                WorkerMessage(transport, 40);
                godot.Engine.Iteration();
            });
            var weight = scene.World.Parts.Single(part => part.PartId == movable);
            var drawn = weight.PhysicalVisual(weight.AuthoredId)!;
            var placed = drawn.Position;
            // Only a pose sample of the edited world puts it back.
            drawn.Position = placed + Vector3.Up;
            WorkerMessage(transport, 40);
            godot.Engine.Iteration();

            Assert.True(placed.IsEqualApprox(drawn.Position), $"the Weight is drawn at {drawn.Position}, not at {placed}");
        }
        finally { Release(scene); }
    }

    /// <summary>An edit that replaces the machine: each body of the new one moves its own node, and a part that is gone is never reached.
    /// Defect excluded: the frame still finds a body at the node of the machine before, which stops the bench.</summary>
    [Theory]
    [InlineData(PlayerEdit.Undo)]
    [InlineData(PlayerEdit.SwitchLesson)]
    [InlineData(PlayerEdit.Load)]
    public async Task AReplacedMachineMovesItsOwnPartsOnly(PlayerEdit edit)
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var scene = await LiveBench(transport);
        try
        {
            var weight = new PartId("weight");
            await scene.Ask(_ => scene.PlaceAsync(weight, new(new(-2f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None)));
            await SettleEditor(() => ObserveEditorCompletion(scene, () => Action(scene, "Save")));
            await scene.Ask(_ => scene.PlaceAsync(weight, new(new(-2f, 5f, 0f), Quaternion.Identity, null, PlacementRefusal.None)));
            var gone = scene.World.Parts.Where(part => part.PartId == weight).MaxBy(part => part.AuthoredId.Value)!;
            await AnswerBetweenFrames(scene, transport, () => Perform(scene, edit));
            Assert.False(GodotObject.IsInstanceValid(gone), "precondition: the edit took the second Weight away");

            var read = scene.World.WorkshopRead;
            var moving = Enumerable.Range(0, read.Bodies.Count).Select(body => read.Bodies[body].Body.Id).Select(id =>
                Assert.Single(scene.World.Parts.Select(part => part.PhysicalVisual(id)).OfType<Node3D>())).ToArray();
            Assert.NotEmpty(moving);
            var placed = moving.Select(node => node.Position).ToArray();
            // Only the new machine's own poses put them back.
            foreach (var node in moving) node.Position += Vector3.Up;
            WorkerMessage(transport, 40);
            godot.Engine.Iteration();

            Assert.NotEqual(WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
            for (var i = 0; i < moving.Length; i++)
                Assert.True(placed[i].IsEqualApprox(moving[i].Position), $"{moving[i].Name} is drawn at {moving[i].Position}, not at {placed[i]}");
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>Display frames and animation samples leave nothing behind in the session's journal. Defect excluded: each one is kept, so
    /// the page's memory grows by thousands of records a second for as long as the game is open.</summary>
    [Fact]
    public async Task ADisplayFrameLeavesNoRecordBehind()
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var scene = await LiveBench(transport);
        try
        {
            foreach (var pressed in new[] { WorkshopUiControl.Goal, WorkshopUiControl.ShowHint })
                Assert.Single(Descendants<Button>(scene), node => node.Name == WorkshopUiControlBoundary.NodeName(pressed))
                    .EmitSignal(Button.SignalName.Pressed);
            var control = transport.Controls.Last(sent => sent.Target == RuntimeTestServices.Core.UiCurves.Hint.AnimationTarget);
            transport.Output(control, AnimationOutputKind.Acknowledgement);
            var before = Records();
            for (ulong frame = 1; frame <= 50; frame++)
            {
                WorkerMessage(transport, 20);
                transport.ShowInterface(control with { To = frame / 50f });
                godot.Engine.Iteration();
            }
            Assert.NotEqual(WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
            Assert.Equal(before, Records());
        }
        finally { Release(scene); }

        int Records() => transport.Client.Diagnostics.Snapshot().Length;
    }

    /// <summary>A running shaft turns in each frame that shows a later moment, and a redraw between frames leaves it where it is.
    /// Defects excluded: the shaft is drawn from the frame before; the redraw hides it or moves it ahead of its wheels.</summary>
    [Fact]
    public async Task AShaftTurnsWithItsFrameAndStaysThroughARedrawBetweenFrames()
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var scene = await BeltBench(transport);
        try
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, (await scene.World.RunWorkshop()).Result.Outcome);
            WorkerMessage(transport, 40);
            godot.Engine.Iteration(); // the start of the run, at which nothing has turned
            var before = DrawnShaftEnds(scene);
            for (var frame = 0; frame < 7; frame++)
            {
                await transport.AdvanceWithoutDelivery(6);
                godot.Engine.Iteration();
                var drawn = DrawnShaftEnds(scene);
                Assert.Equal(2, drawn.Length);
                // The picture stands until a second group of ticks tells how fast the machine runs.
                if (frame > 0) Assert.NotEqual(before, drawn);
                before = drawn;
            }

            await transport.Advance(1);
            scene.RefreshConnectionArtwork(scene.World.WorkshopRead.Presentation.Ropes);
            Assert.Equal(before, DrawnShaftEnds(scene));
            Assert.NotEqual(WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A belt stands at its wheels in every drawn frame of an edit that moves one of them. Defect excluded: the parts wait for the
    /// edit's answer while the belt changes at the Commit, so a frame between the two draws the belt beside its wheel; or a disconnected belt stays on the bench.</summary>
    [Fact]
    public async Task ABeltMovesInTheSameFrameAsThePartAnEditMoves()
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var scene = await BeltBench(transport);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            transport.BeforeTerminalIngress = _ => { arrived.TrySetResult(); return answer.Task; };
            var committed = transport.Client.Epoch;
            var edit = scene.World.ReplaceConstruction(scene.World.Construction with
                { Instances = MechanicalLinkPresentationTests.Construction(System.Numerics.Quaternion.Identity, new(3f, 4f, 0f)).Instances });
            await arrived.Task;
            Assert.True(transport.Client.Epoch.Value > committed.Value, "precondition: the edit is committed and its answer is not here");
            WorkerMessage(transport, 40);
            godot.Engine.Iteration();
            AssertDrawnTogetherAt(0f);

            transport.BeforeTerminalIngress = null;
            answer.SetResult();
            Assert.Equal(WorkshopCommandOutcome.Applied, (await edit).Result.Outcome);
            scene.RefreshConnectionArtwork(scene.World.WorkshopRead.Presentation.Ropes);
            AssertDrawnTogetherAt(3f);
            WorkerMessage(transport, 40);
            godot.Engine.Iteration();
            AssertDrawnTogetherAt(3f);

            Assert.Equal(WorkshopCommandOutcome.Applied, (await scene.World.ReplaceConstruction(scene.World.Construction with
                { Connections = new(ReverseTransmissionTests.Power(2)) })).Result.Outcome);
            scene.RefreshConnectionArtwork(scene.World.WorkshopRead.Presentation.Ropes);
            Assert.Empty(DrawnShaftEnds(scene));
            Assert.NotEqual(WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
        }
        finally
        {
            answer.TrySetResult();
            Release(scene);
        }

        // A rim lies well inside a metre of its part's centre, and the part moves by three.
        void AssertDrawnTogetherAt(float x)
        {
            var driven = scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(3));
            Assert.Equal(x, driven.Position.X);
            Assert.Contains(DrawnShaftEnds(scene), end => end.DistanceTo(driven.GlobalPosition) < 1f);
        }
    }

    /// <summary>A Commit that no display frame has shown yet leaves the belt where the wheels are. Defect excluded: while the clock renews,
    /// the poses wait for the next admitted frame and the belt runs ahead of them.</summary>
    [Fact]
    public async Task ABeltWaitsWithItsWheelsForTheNextAdmittedFrame()
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var scene = await BeltBench(transport);
        try
        {
            await scene.World.RunWorkshop();
            await transport.Advance(60);
            await scene.World.PlaybackWorkshop(WorkshopCommandKind.Pause);
            WorkerMessage(transport, 40);
            godot.Engine.Iteration();
            var paused = DrawnShaftEnds(scene);
            var shown = scene.World.DisplaySimulationTime;

            await scene.World.PlaybackWorkshop(WorkshopCommandKind.Step);
            godot.Engine.Iteration();
            Assert.Equal(shown, scene.World.DisplaySimulationTime);
            Assert.Equal(paused, DrawnShaftEnds(scene));

            WorkerMessage(transport, 40);
            godot.Engine.Iteration();
            Assert.True(scene.World.DisplaySimulationTime > shown, "the step is shown");
            Assert.NotEqual(paused, DrawnShaftEnds(scene));
        }
        finally { Release(scene); }
    }

    /// <summary>A supplied motor drives a reverse gear five metres away, on a bench driven by the engine's own frames.</summary>
    private async Task<Workshop> BeltBench(WorkshopActivationAnimationTests.NativeClient transport)
    {
        var scene = BenchSceneWithClient(new("motor"), () => Task.FromResult<IWorkshopClient>(transport.Client));
        try
        {
            scene.CancelTool();
            var bench = MechanicalLinkPresentationTests.Construction(System.Numerics.Quaternion.Identity, new(0f, 4f, 0f));
            var completion = await scene.World.ReplaceConstruction(scene.World.Construction with
                { Instances = bench.Instances, Connections = bench.Connections });
            Assert.Equal(WorkshopCommandOutcome.Applied, completion.Result.Outcome);
            scene.SetProcess(true);
            WorkerMessage(transport, 40);
            godot.Engine.Iteration();
            Assert.Equal(2, DrawnShaftEnds(scene).Length);
            return scene;
        }
        catch { Release(scene); throw; }
    }

    private static Vector3[] DrawnShaftEnds(Workshop scene) => scene.GetNode<Node3D>("WorkshopConnections").GetChildren().OfType<MeshInstance3D>()
        .Where(node => node.Mesh is SphereMesh && node.Visible).Select(node => node.Position).ToArray();

    /// <summary>A bench driven by the engine's own frames over the production browser client: a supply, a receiver, a wall placed by the
    /// player and selected, and a save of the bench without the wall.</summary>
    private async Task<Workshop> LiveBench(WorkshopActivationAnimationTests.NativeClient transport)
    {
        var wall = new PartId("wall");
        var scene = BenchSceneWithClient(wall, () => Task.FromResult<IWorkshopClient>(transport.Client), new MemoryStore());
        try
        {
            scene.CancelTool();
            await scene.Ask(_ => scene.PlaceAsync(new("battery"), At(new(-4f, 3f, 0f))));
            await scene.Ask(_ => scene.PlaceAsync(new("cannon"), At(new(4f, 3f, 0f))));
            await SettleEditor(() => ObserveEditorCompletion(scene, () => Action(scene, "Save")));
            await scene.Ask(_ => scene.PlaceAsync(wall, At(new(0f, 3f, 0f))));
            Assert.Equal(3, scene.World.Parts.Count);
            Assert.Empty(Select(scene, scene.World.Parts.Single(part => part.PartId == wall)));
            scene.SetProcess(true);
            WorkerMessage(transport, 40);
            godot.Engine.Iteration();
            Assert.NotEqual(WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
            return scene;
        }
        catch { Release(scene); throw; }

        static ComposedPlacement At(Vector3 position) => new(position, Quaternion.Identity, null, PlacementRefusal.None);
    }

    /// <summary>Holds the worker's answer until a display frame is due, then lets the edit finish before that frame is drawn.</summary>
    private static Task AnswerBetweenFrames(Workshop scene, WorkshopActivationAnimationTests.NativeClient transport, Action edit) =>
        HoldNativeEditorAcknowledgement(transport, () => ObserveEditorCompletion(scene, edit), () => WorkerMessage(transport, 40));

    private static void WorkerMessage(WorkshopActivationAnimationTests.NativeClient transport, long afterMilliseconds) =>
        transport.AdvanceBrowserClockTo(new(transport.BrowserNow().Value + afterMilliseconds * NanosecondsPerMillisecond));

    private static OptionButton LevelPicker(Workshop scene) => Assert.Single(Descendants<OptionButton>(scene),
        node => node.Name == WorkshopUiControlBoundary.NodeName(WorkshopUiControl.LevelPicker));

    /// <summary>The strand that <see cref="Perform"/> laid last. Its answer may come later than the press.</summary>
    private Task _laid = Task.CompletedTask;

    /// <summary>One edit through the control a player uses; its last input starts the command.</summary>
    private void Perform(Workshop scene, PlayerEdit edit)
    {
        var wall = scene.World.Parts.Single(part => part.PartId == new PartId("wall"));
        switch (edit)
        {
            case PlayerEdit.Place:
                Choose(scene, new("rope_anchor"));
                using (var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true,
                    Position = Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(BenchMiddle with { X = -5.8f }) })
                    scene._UnhandledInput(click);
                break;
            case PlayerEdit.Drag: PerformSelectedPoseGesture(scene, wall, SelectedPoseGesture.Slide); break;
            case PlayerEdit.Raise: Press(Key.Pageup); break;
            case PlayerEdit.Lower: Press(Key.Pagedown); break;
            case PlayerEdit.Turn: Action(scene, "Turn 90°"); break;
            case PlayerEdit.Tilt: Action(scene, "Tilt ↷"); break;
            case PlayerEdit.Resize:
                DragResizeX(scene, wall, .5f);
                Assert.Empty(EndGesture(scene, false));
                break;
            case PlayerEdit.Connect:
                _laid = InvokeUndoableEdit(scene, CappedEditorAction.Connect, wall, Owner("battery"), Owner("cannon"));
                break;
            case PlayerEdit.Configure: EditParameter(scene, "width", "4")(); break;
            case PlayerEdit.Atmosphere: SelectVacuum(scene); break;
            case PlayerEdit.Undo: Press(Key.Z, control: true); break;
            case PlayerEdit.Remove: Action(scene, "Remove"); break;
            case PlayerEdit.SwitchLesson:
                var picker = LevelPicker(scene);
                var index = LevelList.Item(picker, new("first_principles"));
                picker.Select(index);
                picker.EmitSignal(OptionButton.SignalName.ItemSelected, index);
                break;
            case PlayerEdit.Load: LoadFirst(scene); break;
            default: throw new ArgumentOutOfRangeException(nameof(edit));
        }

        GpuBodyId Owner(string part) => scene.World.Parts.Single(candidate => candidate.PartId == new PartId(part)).AuthoredId;
        void Press(Key code, bool control = false)
        {
            using var key = new InputEventKey { Keycode = code, CtrlPressed = control, Pressed = true };
            scene._UnhandledInput(key);
        }
    }
}
