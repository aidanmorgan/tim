using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ONE-TICK: an answer comes between two frames, and the page handles it only after the next ones. The picture is behind the
/// machine then, so those frames draw ticks from before the answer.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class FrameBeforeAnAnswerTests(NativeSceneFixture godot)
{
    private static readonly GpuBodyId Anchor = new(1), Weight = new(2), Motor = new(3);
    /// <summary>A stall guard for answers that are on their way; it measures nothing.</summary>
    private static readonly TimeSpan Stall = TimeSpan.FromSeconds(30);
    /// <summary>Ticks that no frame has drawn when the press falls; with 41 the ring has lost some of them.</summary>
    private static readonly int[] Undrawn = [1, 4, 41];

    private sealed class Page(NativeSceneFixture godot, MachineWorld world, WorkshopActivationAnimationTests.NativeClient machine)
    {
        public MachineWorld World => world;
        public WorkshopActivationAnimationTests.NativeClient Machine => machine;

        /// <summary>One frame of a 60 Hz screen, while a machine that runs makes one tick more.</summary>
        public async Task Frame()
        {
            if (machine.SimulationPhase == WorkshopSimulationPhase.Running) await machine.AdvanceWithoutDelivery();
            machine.StallBrowser(1000 / 60d);
            godot.Engine.Iteration();
            world._Process(0);
        }

        public Task<WorkshopCompletion> Press(WorkshopCommandKind kind) => kind switch
        {
            WorkshopCommandKind.CutRope => world.CutRope(machine.Committed.Presentation.Ropes[0].Id),
            WorkshopCommandKind.ConfigureRunControl => world.ConfigureRunControl(Slowest(world.RunControls.First(row => row.Owner == Motor))),
            WorkshopCommandKind.Save => world.AcknowledgeConstructionSave(),
            WorkshopCommandKind.Run => world.RunWorkshop(),
            WorkshopCommandKind.Reset => world.ResetWorkshop(),
            _ => world.PlaybackWorkshop(kind)
        };

        private static WorkshopRunControl Slowest(RunControlRow row) => new(row.Owner, row.Id, RunControlValue.Of(row.Minimum));
    }

    /// <summary>A Weight on a rope and a Motor. Unless it is still being built, the machine has run for a third of a second.</summary>
    private async Task Play(WorkshopSimulationPhase start, int undrawn, Func<Page, Task> play)
    {
        await using var machine = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var world = RuntimeTestServices.CreateWorld();
        world.Registry.Load();
        godot.Tree.Root.AddChild(world);
        try
        {
            world.SetProcess(false);
            await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(machine.Client));
            var rope = new WorkshopConnection(Anchor, new PortId("Tie"), Weight, new PortId("Tie"), WorkshopConnectionDomain.Rope, 3f);
            await world.ReplaceConstruction(new(new(2), WorkshopCadenceSettings.Default(), new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), Anchor, 0f, 6f, 0f, 0f, 0f, 0f, 1f),
                WeightTests.Placed(Weight.Value, 0, 2.4f, 0, 4f),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("motor"), Motor, 5f, 4f, 0f, 0f, 0f, 0f, 1f)), Connections: new(rope)));
            var page = new Page(godot, world, machine);
            if (start != WorkshopSimulationPhase.Building)
            {
                await world.RunWorkshop();
                for (var frame = 0; frame < 40; frame++) await page.Frame();
                await machine.AdvanceWithoutDelivery(undrawn);
                if (start == WorkshopSimulationPhase.Paused) await world.PlaybackWorkshop(WorkshopCommandKind.Pause);
            }
            await play(page);
        }
        finally { godot.Tree.Root.RemoveChild(world); world.Free(); }
        Assert.Empty(godot.Errors.Drain());
    }

    /// <summary>Defect excluded: the frame between an answer and its handling refuses the tick that it draws, and a fault that the machine
    /// does not have stops the player's game.</summary>
    [Theory]
    [InlineData(WorkshopSimulationPhase.Running, WorkshopCommandKind.CutRope, WorkshopCommandOutcome.Applied, WorkshopSimulationPhase.Running)]
    [InlineData(WorkshopSimulationPhase.Running, WorkshopCommandKind.ConfigureRunControl, WorkshopCommandOutcome.Applied, WorkshopSimulationPhase.Running)]
    [InlineData(WorkshopSimulationPhase.Running, WorkshopCommandKind.Pause, WorkshopCommandOutcome.Applied, WorkshopSimulationPhase.Paused)]
    [InlineData(WorkshopSimulationPhase.Running, WorkshopCommandKind.Reset, WorkshopCommandOutcome.Applied, WorkshopSimulationPhase.Building)]
    [InlineData(WorkshopSimulationPhase.Running, WorkshopCommandKind.Save, WorkshopCommandOutcome.Rejected, WorkshopSimulationPhase.Running)]
    [InlineData(WorkshopSimulationPhase.Running, WorkshopCommandKind.Run, WorkshopCommandOutcome.Rejected, WorkshopSimulationPhase.Running)]
    [InlineData(WorkshopSimulationPhase.Running, WorkshopCommandKind.Resume, WorkshopCommandOutcome.Rejected, WorkshopSimulationPhase.Running)]
    [InlineData(WorkshopSimulationPhase.Running, WorkshopCommandKind.Step, WorkshopCommandOutcome.Rejected, WorkshopSimulationPhase.Running)]
    [InlineData(WorkshopSimulationPhase.Paused, WorkshopCommandKind.CutRope, WorkshopCommandOutcome.Applied, WorkshopSimulationPhase.Paused)]
    [InlineData(WorkshopSimulationPhase.Paused, WorkshopCommandKind.Step, WorkshopCommandOutcome.Applied, WorkshopSimulationPhase.Paused)]
    [InlineData(WorkshopSimulationPhase.Paused, WorkshopCommandKind.Resume, WorkshopCommandOutcome.Applied, WorkshopSimulationPhase.Running)]
    [InlineData(WorkshopSimulationPhase.Paused, WorkshopCommandKind.Reset, WorkshopCommandOutcome.Applied, WorkshopSimulationPhase.Building)]
    [InlineData(WorkshopSimulationPhase.Paused, WorkshopCommandKind.Pause, WorkshopCommandOutcome.Rejected, WorkshopSimulationPhase.Paused)]
    [InlineData(WorkshopSimulationPhase.Building, WorkshopCommandKind.Run, WorkshopCommandOutcome.Applied, WorkshopSimulationPhase.Running)]
    [InlineData(WorkshopSimulationPhase.Building, WorkshopCommandKind.Save, WorkshopCommandOutcome.Applied, WorkshopSimulationPhase.Building)]
    public async Task FramesGoOnWhileAnAnswerWaits(WorkshopSimulationPhase start, WorkshopCommandKind kind, WorkshopCommandOutcome outcome,
        WorkshopSimulationPhase end)
    {
        foreach (var undrawn in Undrawn)
            await Play(start, undrawn, async page =>
            {
                var world = page.World;
                var shown = world.DisplaySimulationTime;
                page.Machine.HoldNextAcknowledgement = true;
                var press = page.Press(kind);
                for (var frame = 0; frame < 3; frame++) await page.Frame();
                Assert.True(Faults(world).Length == 0, $"{undrawn} undrawn ticks: {string.Join("; ", Faults(world))}");
                if (start == end && end == WorkshopSimulationPhase.Running)
                    Assert.True(world.DisplaySimulationTime.Ordinal > shown.Ordinal, $"{undrawn} undrawn ticks: the picture stands while the answer waits");

                page.Machine.ReleaseAcknowledgement();
                Assert.Equal(outcome, (await press.WaitAsync(Stall, TestContext.Current.CancellationToken)).Result.Outcome);
                shown = world.DisplaySimulationTime;
                // Thirty frames: long enough for the picture to come to the tick at which a machine stands.
                for (var frame = 0; frame < 30; frame++) await page.Frame();
                Assert.Empty(Faults(world));
                Assert.Equal(end, world.WorkshopPhase);
                if (end == WorkshopSimulationPhase.Running) Assert.True(world.DisplaySimulationTime.Ordinal > shown.Ordinal, "the picture stands after the answer");
                else Assert.Equal(page.Machine.Committed.Tick, world.WorkshopRead.Tick);
                Assert.Equal(WorkshopTransportState.Ready, page.Machine.Client.TransportState);
            });
    }

    /// <summary>The worker is lost after its answer has come and before the page handles it. The player reads that, and not a fault of the
    /// machine.</summary>
    [Theory]
    [InlineData(WorkshopCommandKind.CutRope)]
    [InlineData(WorkshopCommandKind.Save)]
    [InlineData(WorkshopCommandKind.Reset)]
    public Task ALostWorkerIsNamedWhileAnAnswerWaits(WorkshopCommandKind kind) => Play(WorkshopSimulationPhase.Running, 4, async page =>
    {
        page.Machine.HoldNextAcknowledgement = true;
        var press = page.Press(kind);
        await page.Frame();
        Assert.Empty(Faults(page.World));
        page.Machine.RetireTransport("the worker is gone");
        godot.Engine.Iteration();
        page.World._Process(0);
        Assert.Contains("Worker session is unavailable", Assert.Single(Faults(page.World)), StringComparison.Ordinal);
        page.Machine.ReleaseAcknowledgement();
        await Assert.ThrowsAsync<WorkshopTransportException>(() => press.WaitAsync(Stall, TestContext.Current.CancellationToken));
    });

    /// <summary>What the page has logged as a fault.</summary>
    private static string[] Faults(MachineWorld world) => [.. world.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>().Select(fault => fault.Detail)];
}
