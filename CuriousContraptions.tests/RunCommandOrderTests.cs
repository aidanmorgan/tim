using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What becomes of a press while the worker has not yet answered the press before it. The page runs over the browser client, whose
/// next answer the test holds back, as a slow phone does.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class RunCommandOrderTests(NativeSceneFixture godot)
{
    private static readonly GpuBodyId Lever = new(1);
    private static readonly GpuBodyId Motor = new(9);
    private static readonly PortId TieA = new("TieA");
    private static readonly PortId TieB = new("TieB");
    /// <summary>A stall guard for answers that are on their way; it measures nothing.</summary>
    private static readonly TimeSpan Stall = TimeSpan.FromSeconds(30);

    public enum Press { Space, Reset, Pause, Resume, Step, Cut, Speed }

    /// <summary>Defect excluded: the second press meets "A Workshop command is pending", so the player reads a fault, or nothing, and the
    /// machine does not do what was asked.</summary>
    [Theory]
    [InlineData(Press.Cut, Press.Space)]
    [InlineData(Press.Cut, Press.Reset)]
    [InlineData(Press.Cut, Press.Pause)]
    [InlineData(Press.Cut, Press.Resume)]
    [InlineData(Press.Cut, Press.Step)]
    [InlineData(Press.Speed, Press.Space)]
    [InlineData(Press.Speed, Press.Reset)]
    [InlineData(Press.Speed, Press.Pause)]
    [InlineData(Press.Speed, Press.Resume)]
    [InlineData(Press.Speed, Press.Step)]
    public Task APressBeforeTheLastAnswerIsShownAtOnceAndThenDone(Press first, Press second) => Play(async bench =>
    {
        await bench.Start(paused: second is Press.Resume or Press.Step);
        bench.Select(first == Press.Cut ? Lever : Motor);
        var tick = bench.Scene.World.WorkshopRead.Tick.Value;
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Do(first);

        bench.Do(second);
        var button = second == Press.Space ? WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Run) : Label(second);
        Assert.True(bench.LooksPressed(button), "the button does not show that it is wanted");
        Assert.Equal(second switch
        {
            Press.Pause => "Pausing.", Press.Resume => "Resuming.", Press.Step => "Taking one step.", _ => "Going back to building."
        }, bench.Status);

        bench.Transport.ReleaseAcknowledgement();
        var expected = second switch
        {
            Press.Pause or Press.Step => WorkshopSimulationPhase.Paused, Press.Resume => WorkshopSimulationPhase.Running,
            _ => WorkshopSimulationPhase.Building
        };
        await bench.Until(() => bench.Scene.World.WorkshopPhase == expected && !bench.LooksPressed(button));
        if (second == Press.Step) Assert.Equal(tick + 1, bench.Scene.World.WorkshopRead.Tick.Value);
    });

    /// <summary>Defect excluded: a later press pushes an earlier one out, although its button says that it is queued.</summary>
    [Fact]
    public Task PressesAreDoneInTheirOrder() => Play(async bench =>
    {
        await bench.Start();
        bench.Select(Lever);
        var sent = bench.Transport.SentKinds.Count;
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Cut(0);
        bench.Cut(1);
        Assert.Equal(["Cut queued", "Cut queued"], bench.CutWords);
        bench.Do(Press.Pause);

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Paused);
        Assert.Equal([WorkshopCommandKind.CutRope, WorkshopCommandKind.CutRope, WorkshopCommandKind.Pause], bench.Transport.SentKinds.Skip(sent));
        bench.Do(Press.Step);
        await bench.Until(() => bench.CutWords.SequenceEqual(["Rope cut", "Rope cut"]));
    });

    /// <summary>Defect excluded: a machine that the player sends back to building is first paused, or stopped by a refused Pause.</summary>
    [Fact]
    public Task ResetTakesThePlaceOfEveryWaitingPress() => Play(async bench =>
    {
        await bench.Start();
        bench.Select(Lever);
        var sent = bench.Transport.SentKinds.Count;
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Cut(0);
        bench.Do(Press.Pause);
        bench.Do(Press.Reset);
        bench.Do(Press.Pause);
        Assert.Equal((false, true), (bench.LooksPressed("Pause"), bench.LooksPressed("↶ Reset")));

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Building);
        Assert.Equal([WorkshopCommandKind.CutRope, WorkshopCommandKind.Reset], bench.Transport.SentKinds.Skip(sent));
    });

    /// <summary>Defect excluded: Resume reaches a machine that never paused, and the player reads that it was refused.</summary>
    [Fact]
    public Task ResumeTakesBackAWaitingPause() => Play(async bench =>
    {
        await bench.Start();
        bench.Select(Lever);
        var sent = bench.Transport.SentKinds.Count;
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Cut(0);
        bench.Do(Press.Pause);
        bench.Do(Press.Resume);
        Assert.Equal((false, false), (bench.LooksPressed("Pause"), bench.LooksPressed("Resume")));

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => { bench.Tick(); return bench.CutWords.SequenceEqual(["Rope cut", "Cut rope"]); });
        Assert.Equal(WorkshopSimulationPhase.Running, bench.Scene.World.WorkshopPhase);
        Assert.Equal([WorkshopCommandKind.CutRope], bench.Transport.SentKinds.Skip(sent));
    });

    /// <summary>Defect excluded: a Cut or a speed that is pressed before Pause is answered is dropped without a word.</summary>
    [Theory]
    [InlineData(Press.Cut)]
    [InlineData(Press.Speed)]
    public Task AChangePressedBeforePauseIsAnsweredIsKept(Press change) => Play(async bench =>
    {
        await bench.Start();
        bench.Select(change == Press.Cut ? Lever : Motor);
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Do(Press.Pause);
        bench.Do(change);
        if (change == Press.Cut) Assert.Equal(["Cut queued", "Cut rope"], bench.CutWords);
        else Assert.Equal("speed: 6 rad/s (queued)", bench.Speed);

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Paused);
        bench.Do(Press.Step);
        await bench.Until(() => change == Press.Cut ? bench.CutWords.SequenceEqual(["Rope cut", "Cut rope"]) : bench.Speed == "speed: 7 rad/s");
    });

    /// <summary>Defect excluded: the panel is drawn anew while Resume or Step waits for its answer, and "Set speed" then stays off for the
    /// rest of the Run.</summary>
    [Theory]
    [InlineData(Press.Resume)]
    [InlineData(Press.Step)]
    public Task TheMotorCanStillBeSetAfterACutLandsBeforeTheAnswer(Press playback) => Play(async bench =>
    {
        await bench.Start(paused: true);
        bench.Select(Lever);
        bench.Cut(0);
        bench.Select(Motor);
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Do(playback);
        if (playback == Press.Resume) await bench.Transport.Advance(2);
        bench.Frame();
        Assert.False(bench.SetSpeed.Disabled);

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => !bench.LooksPressed(Label(playback)));
        Assert.False(bench.SetSpeed.Disabled);
    });

    /// <summary>Defect excluded: Reset pressed before the machine has started is lost, and the machine runs on.</summary>
    [Fact]
    public Task ResetPressedWhileTheMachineStartsIsDone() => Play(async bench =>
    {
        var sent = bench.Transport.SentKinds.Count;
        bench.Transport.HoldNextAcknowledgement = true;
        bench.Do(Press.Space);
        bench.Do(Press.Reset);

        bench.Transport.ReleaseAcknowledgement();
        await bench.Until(() => bench.Scene.World.WorkshopPhase == WorkshopSimulationPhase.Building);
        Assert.Equal([WorkshopCommandKind.Run, WorkshopCommandKind.Reset], bench.Transport.SentKinds.Skip(sent));
    });

    private static string Label(Press press) => press switch
    {
        Press.Reset => "↶ Reset", Press.Pause => "Pause", Press.Resume => "Resume", Press.Step => "Step",
        _ => throw new ArgumentOutOfRangeException(nameof(press), press, "This press has no one button.")
    };

    /// <summary>Two levers joined by two ropes, and a Motor beside them.</summary>
    private async Task Play(Func<Bench, Task> play)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var scene = new Workshop { Name = "Workshop" };
        scene.StartObservation = _ => Task.CompletedTask; // Explicit native stand-in for browser registration.
        scene.ClientFactory = () => Task.FromResult<IWorkshopClient>(transport.Client);
        godot.Tree.Root.AddChild(scene);
        try
        {
            await scene.Startup;
            // Each test draws its own frames, so none comes between a press and what the test reads after it.
            scene.SetProcess(false); scene.SetPhysicsProcess(false); scene.World.SetProcess(false);
            await scene.World.ReplaceConstruction(new(new(2), WorkshopCadenceSettings.Default(),
                new([Part("impact_lever", Lever, 0, 6), Part("impact_lever", new(2), 0, 3), Part("motor", Motor, 5, 4)])));
            foreach (var tie in new[] { TieB, TieA })
                await scene.ChangeConnectionAsync(new(Lever, tie, new(2), tie, WorkshopConnectionDomain.Rope), true);
            Assert.Equal(2, scene.World.Construction.Connections.Count);
            await play(new(scene, transport));
            Assert.Empty(scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>());
        }
        finally { scene.Free(); godot.Engine.Iteration(); }
        Assert.Empty(godot.Errors.Drain());
    }

    private static WorkshopGenericInstance Part(string id, GpuBodyId body, float x, float y) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(id), body, x, y, 0, 0, 0, 0, 1, InstanceParameterCollection.Defaults(new PartId(id)));

    private sealed class Bench(Workshop scene, WorkshopActivationAnimationTests.NativeClient transport)
    {
        public Workshop Scene => scene;
        public WorkshopActivationAnimationTests.NativeClient Transport => transport;
        public string Status => Assert.Single(All<Label>(), label => label.Name == "WorkshopStatus").Text;
        public string Speed => Assert.Single(All<Label>(), label => label.Text.StartsWith("speed:", StringComparison.Ordinal)).Text;
        public Button SetSpeed => Assert.Single(All<Button>(), button => button.Text == "Set speed");
        public string[] CutWords => [.. Cuts.Select(button => button.Text)];
        private Button[] Cuts => [.. All<Button>().Where(button => button.Text is "Cut rope" or "Cut queued" or "Rope cut")];

        public async Task Start(bool paused = false)
        {
            Do(Press.Space);
            await Until(() => scene.World.WorkshopPhase == WorkshopSimulationPhase.Running);
            await transport.Advance(2);
            if (paused) Do(Press.Pause);
            await Until(() => scene.World.WorkshopPhase == (paused ? WorkshopSimulationPhase.Paused : WorkshopSimulationPhase.Running));
        }

        public void Do(Press press)
        {
            if (press == Press.Cut) { Cut(0); return; }
            if (press == Press.Speed)
            {
                Assert.Single(All<LineEdit>(), field => field.Name == "speed").Text = "7";
                Click(SetSpeed);
                return;
            }
            if (press == Press.Space)
            {
                using var key = new InputEventKey { Keycode = Key.Space, Pressed = true };
                scene._UnhandledInput(key);
                return;
            }
            Click(Named(Label(press)));
        }

        public void Cut(int rope) => Click(Cuts[rope]);

        /// <summary>As the pointer does it: a button that is off takes no press.</summary>
        private static void Click(Button button)
        {
            Assert.False(button.Disabled, $"\"{button.Text}\" takes no press");
            button.EmitSignal(BaseButton.SignalName.Pressed);
        }

        public bool LooksPressed(string label)
        {
            var button = Named(label);
            return button.GetThemeStylebox("normal") == button.GetThemeStylebox("pressed");
        }

        private Button Named(string label) => Assert.Single(All<Button>(), button => button.Text == label || button.Name == label ||
            (button.HasMeta("action_label") && button.GetMeta("action_label").AsString() == label));

        public void Select(GpuBodyId part)
        {
            var camera = Assert.Single(All<Camera3D>());
            using var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true,
                Position = camera.UnprojectPosition(scene.World.Parts.Single(item => item.AuthoredId == part).GlobalPosition) };
            scene._UnhandledInput(click);
        }

        public void Tick() => transport.Advance(1).GetAwaiter().GetResult();
        public void Frame() { scene.World._Process(0); scene._Process(0); scene._PhysicsProcess(0); }

        /// <summary>Draws frames until the page shows what the answers on their way bring.</summary>
        public async Task Until(Func<bool> shown)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (Frame(); !shown(); Frame())
            {
                Assert.True(clock.Elapsed < Stall, $"The page stays at {scene.World.WorkshopPhase}, \"{Status}\".");
                await Task.Delay(1, TestContext.Current.CancellationToken);
            }
        }

        private IEnumerable<T> All<T>() where T : Node =>
            scene.FindChildren("*", "", true, false).OfType<T>().Where(node => !node.IsQueuedForDeletion());
    }
}
