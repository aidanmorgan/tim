using System.Buffers.Binary;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;
using ChannelControl = CuriousContraptions.Gpu.WorkshopAnimationControl;

namespace CuriousContraptions.Tests;

/// <summary>The main thread's animation channel. Story 9A.23/9A.25b: it relays no one-shot cue (every one is a declared binding the
/// Animation worker drives from the event ring), so its controls are the UI clips, the goal cue and declared visibility.</summary>
public sealed class WorkshopActivationAnimationTests
{
    private static readonly RuntimeSessionId Session = new(101, 206);
    private static ChannelControl Control => new(new(4), new(1), 1, 1, AnimationControlKind.Endpoint,
        true, 1, 1, 1, AnimationCurve.Linear, 10, 0, AnimationProperty.ColourBlend);

    // The removed timer control (5), retired relay kinds (Impulse 6, Transition 7) and the impulse envelope words (bytes 84..87) are refused, never read.
    [Theory]
    [InlineData(40, 5u)]
    [InlineData(40, 6u)]
    [InlineData(40, 7u)]
    [InlineData(84, 2u)]
    [InlineData(86, 1u)]
    public void TheRetiredOneShotRelayControlsAreRefused(int offset, uint value)
    {
        var bytes = WorkshopAnimationWire.Control(Session, new(1), Control);
        Assert.Equal(Control, WorkshopAnimationWire.ReadControl(bytes, Session, new(1)));
        var changed = (byte[])bytes.Clone();
        if (offset == WorkshopAnimationWire.ControlKindOffset) BinaryPrimitives.WriteUInt32LittleEndian(changed.AsSpan(offset), value);
        else BinaryPrimitives.WriteUInt16LittleEndian(changed.AsSpan(offset), (ushort)value);
        Assert.Throws<ArgumentException>(() => WorkshopAnimationWire.ReadControl(changed, Session, new(1)));
        Assert.False(Enum.IsDefined((AnimationControlKind)6));
        Assert.False(Enum.IsDefined((AnimationControlKind)7));
    }

    [Fact]
    public void TypedAnimationChannelRejectsRetiredSchemaUnknownPropertyAndForeignIdentity()
    {
        var bytes = WorkshopAnimationWire.Control(Session, new(1), Control);
        Assert.Equal(Control, WorkshopAnimationWire.ReadControl(bytes, Session, new(1)));
        // Story 9A.1 (F.10): bytes 94..95 are zero padding where the version was; the retired version 5 now rejects.
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(94)));
        foreach (var (offset, value) in new[] { (94, 5), (94, 1), (92, 0), (92, 99), (84, 1) })
        {
            var changed = (byte[])bytes.Clone(); BinaryPrimitives.WriteUInt16LittleEndian(changed.AsSpan(offset), (ushort)value);
            Assert.Throws<ArgumentException>(() => WorkshopAnimationWire.ReadControl(changed, Session, new(1)));
        }
        Assert.Throws<ArgumentException>(() => WorkshopAnimationWire.ReadControl(bytes, new(1, 2), new(1)));
        var output = Output(Control, new(1), AnimationOutputKind.Acknowledgement);
        Assert.Equal(AnimationProperty.ColourBlend, WorkshopAnimationWire.Read(output, Session, new(1), out _).Property);
        output[80] = 5; // the retired output version, where zero padding now stands
        Assert.Throws<ArgumentException>(() => WorkshopAnimationWire.Read(output, Session, new(1), out _));
    }

    [Fact]
    public void SharedBindingEvaluationPreservesCanonicalNeutralActiveAndIntermediateValues()
    {
        var neutral = new AnimationValue(new AnimationMetres((float).06));
        var active = new AnimationValue(new AnimationMetres((float)(-.02)));
        Assert.Equal(neutral, AnimationValue.Blend(neutral, active, new(0)));
        Assert.Equal(active, AnimationValue.Blend(neutral, active, new(1)));
        Assert.Equal((float)(((double).06f + (double)(-.02f)) * .5),
            AnimationValue.Blend(neutral, active, new((float).5)).Metres.Value);
        Assert.Throws<ArgumentException>(() => AnimationValue.Blend(neutral, new(new AnimationOpacity(1)), new(1)));
    }

    [Fact]
    public async Task AnAnswerThatNoControlAskedForAndAnUnknownInterfaceChannelAreRefused()
    {
        await using var session = await NativeClient.CreateAsync();
        Assert.Throws<ArgumentException>(() => session.Output(Control, AnimationOutputKind.Acknowledgement));
        Assert.Throws<ArgumentException>(() => session.ShowInterface(Control));
    }

    // engine-run-control-table: the production client's run-control table (the one the UI reads) is the installed worker scene's; a
    // control built from its row and sent through the client applies, and the next committed source enable flips.
    [Fact]
    public async Task TheClientRunControlTableIsTheInstalledTableAndItsRowDrivesTheNextCommittedEnable()
    {
        await using var session = await NativeClient.CreateAsync();
        var battery = PlacedParts.Battery(new(1), 0, 1, 0, enabled: ElectricalEnable.Disabled);
        await session.Construct(new(new(1), WorkshopCadenceSettings.Default(), new(battery)));
        var row = Assert.Single(session.Client.RunControls);
        Assert.Equal(session.InstalledScene.RunControls, session.Client.RunControls);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
        var sent = await session.Client.Execute(WorkshopCommandKind.ConfigureRunControl,
            runControl: new(battery.Id, row.Id, RunControlValue.Of(ElectricalEnable.Enabled)));
        Assert.Equal(WorkshopCommandOutcome.Applied, sent.Response.Result.Outcome);
        const CuriousContraptions.Abstractions.RunControlLane lane = CuriousContraptions.Abstractions.RunControlLane.SourceEnable;
        Assert.Throws<ArgumentException>(() => session.Committed.RunControl(session.InstalledScene.Physics, battery.Id, lane));
        Assert.Equal(RunControlValue.Of(ElectricalEnable.Disabled), session.Committed.RunControl(session.InstalledScene.Physics, battery.Id, lane, row.Source));
        await session.Advance(1);
        Assert.Equal(RunControlValue.Of(ElectricalEnable.Enabled), session.Committed.RunControl(session.InstalledScene.Physics, battery.Id, lane, row.Source));
    }

    [Fact]
    public async Task EveryOneShotBindingIsADeclaredTargetOfItsOwner()
    {
        var bumper = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bumper"), new(1), 0, 1, 0, 0, 0, 0, 1);
        var receiver = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), new(2), 3, 1, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(bumper, receiver));
        var targets = CompiledSceneFixture.Compile(construction).Presentation;
        Assert.Equal(DeclaredPhysics.Of(new PartId("bumper")).Presentation.Bindings.Count + DeclaredPhysics.Of(new PartId("basket")).Presentation.Bindings.Count,
            targets.Length);
        Assert.Equal([new GpuBodyId(1)], targets.Take(5).Select(target => target.Owner).Distinct());
        await using var session = await NativeClient.CreateAsync();
        await session.Construct(construction);
        var halo = session.Declared(receiver.Id, 1);
        session.Show(default, halo);
        Assert.False(session.Client.TryDeclaredFrame(session.At(default), bumper.Id, out _));
        Assert.True(session.Client.TryDeclaredFrame(session.At(default), receiver.Id, out var samples));
        var sample = Assert.Single(samples);
        Assert.Equal((halo.Target, receiver.Id, 1), (sample.Target, sample.Owner, sample.Binding));
        Assert.Equal(halo.To, BitConverter.UInt32BitsToSingle(sample.Value.CanonicalBits));
    }


    // Run keeps the worker's presentation, and with it the hidden part; Reset builds a new one, which shows every part until it is told.
    [Theory]
    [InlineData(WorkshopCommandKind.Run, false)]
    [InlineData(WorkshopCommandKind.Reset, true)]
    public async Task AHiddenPartStaysHiddenAndOnlyANewWorldIsToldAgain(WorkshopCommandKind command, bool toldAgain)
    {
        await using var session = await NativeClient.CreateAsync();
        var battery = PlacedParts.Battery(new(1), 0, 1, 0);
        await session.Construct(new(new(1), WorkshopCadenceSettings.Default(), new(battery)));
        session.Client.SetDeclaredVisible(battery.Id, false);
        var hidden = Assert.Single(session.Controls);
        Assert.False(hidden.Visible);
        session.Output(hidden, AnimationOutputKind.Acknowledgement);
        await session.Client.Execute(command);
        session.Client.SetDeclaredVisible(battery.Id, false);
        session.Frame();
        var again = session.Controls.Skip(1).ToArray();
        Assert.Equal(toldAgain, again.Length == 1);
        foreach (var control in again)
        {
            Assert.Equal((hidden.Target, false), (control.Target, control.Visible));
            session.Output(control, AnimationOutputKind.Acknowledgement);
        }
        session.Show(default, session.Declared(battery.Id, 0));
        Assert.False(session.Client.TryDeclaredFrame(session.At(default), battery.Id, out _));
        session.Client.SetDeclaredVisible(battery.Id, true);
        session.Output(session.Controls[^1], AnimationOutputKind.Acknowledgement);
        Assert.True(session.Client.TryDeclaredFrame(session.At(default), battery.Id, out _));
    }


    [Fact]
    public async Task WrongPropertyOrOccurrenceCannotReleaseOwnedAnimationLease()
    {
        await using var session = await NativeClient.CreateAsync();
        var goal = await session.Solve();
        foreach (var invalid in new[] { goal with { Property = AnimationProperty.ColourBlend },
            goal with { EventOrdinal = goal.EventOrdinal + 1 } })
        {
            Assert.Throws<ArgumentException>(() => session.Output(invalid, AnimationOutputKind.Acknowledgement));
            session.Client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Reveal, true);
            session.Frame();
            Assert.Single(session.Controls);
        }
        session.Output(goal, AnimationOutputKind.Acknowledgement);
        session.Frame();
        Assert.Equal(RuntimeTestServices.Core.UiCurves.Hint.AnimationTarget, session.Controls[1].Target);
    }


    [Fact]
    public async Task DeclaredPropertyRejectsForeignChannelAndResetCannotReviveOldWorld()
    {
        await using var session = await NativeClient.CreateAsync();
        var timer = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"), new(1), 0, 1, 0, 0, 0, 0, 1);
        await session.Construct(new(new(1), WorkshopCadenceSettings.Default(), new(timer)));
        var control = session.Declared(timer.Id, 0);
        session.Show(new(4), control with { Property = AnimationProperty.Opacity, To = .5f });
        Assert.Throws<ArgumentException>(() => session.Client.TryDeclaredFrame(session.At(new(4)), timer.Id, out _));
        await session.Client.Execute(WorkshopCommandKind.Run);
        await session.Client.Execute(WorkshopCommandKind.Reset);
        session.DeliverChannels(new(Session, control.World, new(8), [new(control.Target, 0, control.Property, control.To)]));
        Assert.False(session.Client.TryDeclaredFrame(session.At(new(8)), timer.Id, out _));
        var fresh = session.Declared(timer.Id, 0);
        Assert.NotEqual(control.World, fresh.World);
        session.Show(default, fresh);
        Assert.True(session.Client.TryDeclaredFrame(session.At(default), timer.Id, out var samples));
        Assert.Equal(timer.Id, Assert.Single(samples).Owner);
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GoalFeedbackOwnsOccurrenceAcrossProjectionRetryAndReset(bool integrityGoal)
    {
        await using var session = await NativeClient.CreateAsync();
        if (integrityGoal)
            await session.Construct(PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
                new("burst_of_motion"), new(2), WorkshopCadenceSettings.Default(), new(1), new(1f)));
        var goal = await session.Solve(construct: !integrityGoal);
        var rejectedCadence = await session.Client.Execute(WorkshopCommandKind.ConfigureCadence,
            settings: WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 });
        Assert.Equal(WorkshopRejection.WrongPhase, rejectedCadence.Response.Result.Reason);
        session.Output(goal, AnimationOutputKind.Rejected);
        session.Frame();
        var retry = session.Controls[^1];
        Assert.Equal((goal.World, goal.EventOrdinal, goal.EventPhase), (retry.World, retry.EventOrdinal, retry.EventPhase));
        Assert.True(retry.Sequence > goal.Sequence);
        await session.Client.Execute(WorkshopCommandKind.Pause);
        session.Output(retry, AnimationOutputKind.Rejected);
        session.Frame();
        var projected = session.Controls[^1];
        Assert.Equal((goal.World, goal.EventOrdinal, goal.EventPhase), (projected.World, projected.EventOrdinal, projected.EventPhase));
        session.Output(projected, AnimationOutputKind.Acknowledgement);
        var count = session.Controls.Count;
        session.Frame();
        Assert.Equal(count, session.Controls.Count);
        // Reset retires goal state; changing cadence is supported only in this Building phase.
        await session.Client.Execute(WorkshopCommandKind.Reset);
        await session.Client.Execute(WorkshopCommandKind.ConfigureCadence,
            settings: WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 });
        session.ShowInterface(projected);
        session.Frame();
        Assert.Equal(count, session.Controls.Count);
        Assert.False(session.Client.TryUiFrame(session.At(default), WorkshopUiTarget.Goal, out _));
        var fresh = await session.Solve(construct: false);
        Assert.NotEqual(goal.World, fresh.World);
        Assert.Equal(RuntimeTestServices.Core.UiCurves.Goal.AnimationTarget, fresh.Target);
        session.Output(fresh, AnimationOutputKind.Acknowledgement);
    }

    // One lesson per goal kind (Captured, ActivatedAfter, IntegrityBroken): the client's own control crosses to the real Animation
    // worker and the worker's own reply comes back. Defect: a goal target inside the declared range makes the worker refuse the control,
    // which retires it in a browser, so SOLVED never shows and every part stops animating; correct: SOLVED shows at full opacity.
    [Theory]
    [InlineData("first_principles")]
    [InlineData("delayed_signal")]
    [InlineData("burst_of_motion")]
    public async Task ASolvedLessonShowsSolvedThroughTheRealAnimationWorkerUntilReset(string lesson)
    {
        await using var session = await NativeClient.CreateAsync();
        await session.Construct(PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
            new(lesson), new(2), WorkshopCadenceSettings.Default(), new(1), new(.45f)));
        Assert.False(ShowsSolved(session, out _));

        await SolveUnshown(session);
        Assert.Equal(AnimationOutputKind.Acknowledgement, session.AnswerFromAnimationWorker());
        Assert.Equal(new AnimationOpacity(1f), await ShownOpacity(session));

        await session.Client.Execute(WorkshopCommandKind.Reset);
        Assert.False(ShowsSolved(session, out _));

        // The reset world solves again, with a goal control of its own.
        await SolveUnshown(session);
        Assert.Equal(AnimationOutputKind.Acknowledgement, session.AnswerFromAnimationWorker());
        Assert.Equal(new AnimationOpacity(1f), await ShownOpacity(session));
    }

    private static bool ShowsSolved(NativeClient session, out AnimationOpacity opacity) => ShowsSolved(session, out opacity, out _);

    private static bool ShowsSolved(NativeClient session, out AnimationOpacity opacity, out bool moving)
    {
        session.ServiceAnimation();
        session.FrameNow(out var sample);
        moving = sample.Moment != default;
        return session.Client.TryUiFrame(sample, WorkshopUiTarget.Goal, out opacity);
    }

    /// <summary>Runs to the goal control, a display frame after every delivered tick; the running machine is drawn and SOLVED shows in
    /// none of those frames.</summary>
    private static async Task SolveUnshown(NativeClient session)
    {
        Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
        var before = session.Controls.Count;
        var stall = 10 * WorkshopCadenceSettings.Default().SimulationRate.Numerator;
        var drawn = false;
        for (var tick = 0; tick < stall && session.Controls.Count == before; tick++)
        {
            await session.Advance(1);
            Assert.False(ShowsSolved(session, out _, out var moving));
            drawn |= moving;
        }
        Assert.Equal(WorkshopUiTarget.Goal, session.ControlledUiTarget());
        Assert.True(drawn, "No running frame was drawn before the solve.");
    }

    /// <summary>The first shown SOLVED opacity, within a second of the worker's reply.</summary>
    private static async Task<AnimationOpacity> ShownOpacity(NativeClient session)
    {
        for (var tick = 0; tick < WorkshopCadenceSettings.Default().SimulationRate.Numerator; tick++)
        {
            await session.Advance(1);
            if (ShowsSolved(session, out var opacity)) return opacity;
        }
        throw new Xunit.Sdk.XunitException("SOLVED never showed.");
    }

    /// <summary>The ball is caught in one tick. The picture that is still behind it shows neither the catch nor SOLVED; one that passed over
    /// that tick shows both. Defects excluded: SOLVED before the ball is seen to arrive, and a solved lesson that never says so.</summary>
    /// <param name="passedOver">More ticks at once than the picture is behind; with 41 the tick of the catch is lost from the ring.</param>
    [Theory]
    [InlineData(6)]
    [InlineData(41)]
    public async Task ACatchIsShownByThePictureThatPassedOverItsTick(int passedOver)
    {
        await using var session = await NativeClient.CreateAsync();
        var bench = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
            new("first_principles"), new(2), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        await session.Construct(bench);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
        var before = session.Controls.Count;
        var stall = 10 * WorkshopCadenceSettings.Default().SimulationRate.Numerator;
        for (var tick = 0; tick < stall && Caught() is null; tick++)
        {
            await session.AdvanceWithoutDelivery();
            Assert.False(ShowsSolved(session, out _));
        }
        Assert.NotNull(Caught());
        Assert.Equal(before, session.Controls.Count);
        var caught = session.Committed.Tick.Value;

        await session.AdvanceWithoutDelivery(passedOver);
        session.ServiceAnimation();
        Assert.True(session.FrameNow(out var sample));
        Assert.True(sample.Moment.Ordinal / WorkshopCadenceSettings.Default().PhysicalStepsPerCommit > caught,
            "precondition: the picture passed over the tick of the catch");
        Assert.Equal(Caught(), WorkshopGoalEvaluator.Occurrence(bench.Puzzle.Goal, sample, bench.Instances.Identities, session.InstalledScene.Physics));
        for (var tick = 0; tick < 5 && session.Controls.Count == before; tick++)
        {
            await session.AdvanceWithoutDelivery();
            session.FrameNow(out _);
        }
        Assert.Equal(WorkshopUiTarget.Goal, session.ControlledUiTarget());
        Assert.Equal(AnimationOutputKind.Acknowledgement, session.AnswerFromAnimationWorker());
        Assert.Equal(new AnimationOpacity(1f), await ShownOpacity(session));

        ActivationTime? Caught() => WorkshopGoalEvaluator.Occurrence(bench.Puzzle.Goal, session.Committed, session.Client.Epoch,
            bench.Instances.Identities, session.InstalledScene.Physics);
    }

    // Every other control the client sends: the hint's Reveal, Visibility and Hide before a Run, during it and after Reset, and a
    // part's declared visibility. The real worker acknowledges each; a refused one would retire it and stop every animation.
    [Fact]
    public async Task TheRealAnimationWorkerAcceptsEveryHintAndPartVisibilityControlAcrossRunAndReset()
    {
        await using var session = await NativeClient.CreateAsync();
        var battery = PlacedParts.Battery(new(1), 0, 1, 0);
        await session.Construct(new(new(1), WorkshopCadenceSettings.Default(), new(battery)));
        foreach (var transition in new WorkshopCommandKind?[] { null, WorkshopCommandKind.Run, WorkshopCommandKind.Reset })
        {
            if (transition is { } command)
                Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(command)).Response.Result.Outcome);
            foreach (var (kind, visible) in new[] { (AnimationControlKind.Reveal, true), (AnimationControlKind.Visibility, false),
                (AnimationControlKind.Visibility, true), (AnimationControlKind.Hide, false) })
            {
                session.Client.ControlUi(WorkshopUiTarget.Hint, kind, visible);
                Assert.Equal((kind, visible), (session.Controls[^1].Kind, session.Controls[^1].Visible));
                Assert.Equal(WorkshopUiTarget.Hint, session.ControlledUiTarget());
                Assert.Equal(AnimationOutputKind.Acknowledgement, session.AnswerFromAnimationWorker());
            }
            session.Client.SetDeclaredVisible(battery.Id, false);
            Assert.Equal(session.Declared(battery.Id, 0).Target, session.Controls[^1].Target);
            Assert.Equal(AnimationOutputKind.Acknowledgement, session.AnswerFromAnimationWorker());
            session.Client.SetDeclaredVisible(battery.Id, true);
            Assert.Equal(AnimationOutputKind.Acknowledgement, session.AnswerFromAnimationWorker());
        }
    }

    [Fact]
    public async Task AuthoredNamedCaptureAppliesGoalOpacityOnlyToItsPresentedOccurrence()
    {
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        var settings = WorkshopCadenceSettings.Default();
        var unrelated = await ReadUnrelatedCapture();
        await using var session = await NativeClient.CreateAsync();
        var basket = new PartId("basket");
        var entry = DeclaredPhysics.Of(basket);
        var residence = entry.Mechanical!.ResidenceSensors.Single() with { Target = TargetSelector.Named("interaction_target") };
        using var declaration = DeclaredPhysics.Scoped([entry with { Mechanical = entry.Mechanical with { ResidenceSensors = [residence] } }]);
        var bench = PuzzleCatalogue.CreateSolution(core.Supply, bundle, new("bumper_sidekick"), new(2), settings, new(1), new(.45f));
        var goal = bench.Puzzle.Goal;
        Assert.Equal(WorkshopGoalKind.Captured, goal.Kind);
        Assert.Equal(goal.Body, bench.Puzzle.InteractionTarget);
        Assert.Equal(basket, bench.Instances.Single(instance => instance.Id == goal.Target).PartId);
        await session.Construct(bench);
        Assert.Equal(CaptureInstallation.Installed, WorkshopGoalEvaluator.Installation(goal, bench.Instances.Identities, session.InstalledScene.Physics, out _));
        var sensor = Assert.Single(session.InstalledScene.Physics.Sensors.ToArray(), row => row.Frame == goal.Target);
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, goal.Body), sensor.Targets);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
        var epoch = session.Client.Epoch;

        Assert.True(session.Frame(out var earlier));
        Assert.Equal(epoch, earlier.World);
        Assert.Equal(0, earlier.Captures.Count);
        var before = session.Controls.Count;
        var stall = 10 * settings.SimulationRate.Numerator;
        for (var tick = 0; tick < stall && session.Controls.Count == before; tick++)
        {
            await session.Advance(1);
            session.Frame();
        }
        var cue = Assert.Single(session.Controls.Skip(before));
        Assert.Equal((core.UiCurves.Goal.AnimationTarget, epoch, AnimationControlKind.Endpoint, AnimationProperty.Opacity),
            (cue.Target, cue.World, cue.Kind, cue.Property));
        Assert.Equal(1f, cue.To);
        var capture = NamedCaptureRecord(session, goal);
        Assert.True(session.Committed.Captures.TryGet(new(sensor.Id, goal.Body), out var latch));
        Assert.Equal(CaptureLatchPhase.Latched, latch.Phase);
        Assert.Equal((capture.Ordinal, capture.Phase), (latch.EventOrdinal, latch.EventPhase));
        Assert.Equal((capture.Ordinal, capture.Phase), (cue.EventOrdinal, cue.EventPhase));

        Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(WorkshopCommandKind.Pause)).Response.Result.Outcome);
        var matching = session.FrameUntil(sample => sample.Captures.TryGet(new(sensor.Id, goal.Body), out _));
        Assert.Equal(epoch, matching.World);
        Assert.True(earlier.Moment < matching.Moment);
        Assert.True(matching.Captures.TryGet(new(sensor.Id, goal.Body), out var displayed));
        Assert.Equal(latch, displayed);
        var decoded = WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(session.LatestWorkerRead)).Read;
        Assert.True(decoded.Captures.TryGet(new(sensor.Id, goal.Body), out var decodedLatch));
        Assert.Equal(displayed, decodedLatch);
        session.Output(cue, AnimationOutputKind.Acknowledgement);
        session.ShowInterface(cue);
        Assert.False(session.Client.TryUiFrame(earlier, WorkshopUiTarget.Goal, out _));
        // Keep the actual current timestamp, epoch and poses while withholding the selected capture.
        var withoutCapture = matching with { Captures = default };
        Assert.False(session.Client.TryUiFrame(withoutCapture, WorkshopUiTarget.Goal, out _));
        Assert.NotEqual(sensor.Id, unrelated.Sensor);
        Assert.NotEqual(goal.Body, unrelated.Target);
        var unrelatedSample = matching with { Captures = new([unrelated]) };
        Assert.False(session.Client.TryUiFrame(unrelatedSample, WorkshopUiTarget.Goal, out _));
        var wrongBody = bench.Instances.Single(instance => instance.PartId == new PartId("bumper")).Id;
        Assert.Contains(session.InstalledScene.Physics.Bodies.ToArray(), body => body.Id == wrongBody);
        var wrongTarget = matching with { Captures = new([displayed with { Target = wrongBody }]) };
        Assert.False(session.Client.TryUiFrame(wrongTarget, WorkshopUiTarget.Goal, out _));
        Assert.True(session.Client.TryUiFrame(matching, WorkshopUiTarget.Goal, out var opacity));
        Assert.Equal(new AnimationOpacity(1f), opacity);
    }

    private static async Task<CaptureLatch> ReadUnrelatedCapture()
    {
        GpuBodyId owner = new(101), ball = new(102);
        var receiver = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), owner, 0, 1, 0, 0, 0, 0, 1);
        var bench = TennisBallTests.Scene(receiver, PayloadInstanceTests.Place(new PartId("ball"), ball.Value, 0, 1.1, 0));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        // The low-drop capture control leaves a full second for the standard receiver's settle and dwell.
        await host.Advance((int)bench.Settings.SimulationRate.Numerator);
        var read = WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(host.Latest)).Read;
        WorkshopMessages.ValidatePresentationOwners(read, host.Simulation.Scene);
        var sensor = Assert.Single(host.Simulation.Scene.Physics.Sensors.ToArray(), row => row.Frame == owner);
        Assert.True(read.Captures.TryGet(new(sensor.Id, ball), out var found));
        Assert.Equal(CaptureLatchPhase.Latched, found.Phase);
        return found;
    }

    private static SimulationEventRecord NamedCaptureRecord(NativeClient session, WorkshopGoal goal)
    {
        const int client = 1;
        var cursor = session.OpenObservationEvents(client);
        try
        {
            var epoch = session.Client.Epoch.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var records = EventRingDelivery.Read(session.ReadObservationEvents(client, cursor, epoch));
            return Assert.Single(records.Records, row => row.Kind == SimulationEventKind.Captured &&
                row.Source.Value == goal.Target.Value && row.Other == goal.Body.Value);
        }
        finally { session.CloseObservationEvents(client, cursor); }
    }

    [Fact]
    public void DeclaredImpulseEnvelopeCombinesOverlapInTheSharedBatchAndReturnsToNeutral()
    {
        var declaration = DeclaredPhysics.Of(new PartId("bumper")).Presentation.Bindings[0];
        Assert.Equal((CuriousContraptions.Abstractions.PresentationCurve.SineSquaredPulse, CuriousContraptions.Abstractions.PresentationOverlap.SaturatingSum),
            (declaration.Curve, declaration.Overlap));
        var envelope = new AnimationImpulseDefinition(new(declaration.Duration), AnimationImpulseCurve.SineSquaredPulse, AnimationImpulseOverlap.SaturatingSum,
            AnimationImpulseVisibility.AdvanceWhileHidden, AnimationClock.Presentation,
            AnimationImpulseTiming.EventTime, AnimationImpulseDefinition.CanonicalPeak(AnimationImpulseCurve.SineSquaredPulse));
        var batch = new AnimationBatch();
        var handle = batch.RegisterImpulses(new(new(3), AnimationProperty.ColourBlend), envelope,
            new(new AnimationColourBlend(0)), new(new AnimationColourBlend(1)));
        float Value() => BitConverter.UInt32BitsToSingle(batch.Read(handle).Value.CanonicalBits);
        var period = (double)declaration.Duration;
        batch.EnqueueImpulse(handle, new(1), new(1), AnimationTestTime.Seconds(1));
        batch.Advance(1, AnimationTestTime.Seconds(1 + period / 8), AnimationTestTime.Seconds(0));
        var single = (double)Value();
        Assert.InRange(single, .14, .16); // sin²(π/8) of the declared SineSquaredPulse
        batch.EnqueueImpulse(handle, new(2), new(1), AnimationTestTime.Seconds(1 + period / 8));
        batch.Advance(2, AnimationTestTime.Seconds(1 + period / 4), AnimationTestTime.Seconds(0));
        Assert.InRange((double)Value(), .5 + single - .01, .5 + single + .01); // saturating sum exceeds either contribution
        batch.Advance(3, AnimationTestTime.Seconds(1 + period / 2), AnimationTestTime.Seconds(0));
        Assert.Equal(1f, Value()); // peak + partner is clamped to the admitted unit range
        batch.Advance(4, AnimationTestTime.Seconds(1 + period * 1.5), AnimationTestTime.Seconds(0));
        Assert.Equal(0f, Value());
        Assert.Equal(0, batch.ReadImpulses(handle).Playing);
        Assert.Throws<ArgumentException>(() => batch.EnqueueImpulse(handle, new(2), new(1), AnimationTestTime.Seconds(3)));
    }

    [Fact]
    public async Task TheHintShowsItsNewestOpacityInEveryFrameAndNeverWhileHidden()
    {
        await using var session = await NativeClient.CreateAsync();
        var client = session.Client;
        client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Reveal, true);
        var reveal = Assert.Single(session.Controls);
        session.Output(reveal, AnimationOutputKind.Acknowledgement);
        Assert.False(client.TryUiFrame(default, WorkshopUiTarget.Hint, out _));
        foreach (var shown in new[] { .25f, .5f })
        {
            session.ShowInterface(reveal with { To = shown });
            for (var frame = 0; frame < 2; frame++)
            {
                Assert.True(client.TryUiFrame(default, WorkshopUiTarget.Hint, out var opacity));
                Assert.Equal(new AnimationOpacity(shown), opacity);
            }
        }
        client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Visibility, false);
        session.Output(session.Controls[^1], AnimationOutputKind.Acknowledgement);
        Assert.False(client.TryUiFrame(default, WorkshopUiTarget.Hint, out _));
        client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Visibility, true);
        Assert.True(client.TryUiFrame(default, WorkshopUiTarget.Hint, out _));
        Assert.False(client.TryUiFrame(default, WorkshopUiTarget.Goal, out _));
    }

    /// <summary>A hint that is opened again starts from nothing. Defect: the last opacity of its earlier fade is drawn until the worker has
    /// evaluated the new one, so the hint flashes.</summary>
    [Fact]
    public async Task AnOpacityOfAnEarlierRevealIsNotDrawn()
    {
        await using var session = await NativeClient.CreateAsync();
        session.Client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Reveal, true);
        var first = Assert.Single(session.Controls);
        session.Output(first, AnimationOutputKind.Acknowledgement);
        session.ShowInterface(first);
        session.Client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Reveal, true);
        Assert.False(session.Client.TryUiFrame(default, WorkshopUiTarget.Hint, out _));
    }

    [Fact]
    public async Task QueuedRevealSurvivesAPendingPreparationAndSendsOnceItClears()
    {
        await using var session = await NativeClient.CreateAsync();
        session.HoldPreparation = true;
        var run = session.Client.Execute(WorkshopCommandKind.Run);
        Assert.False(run.IsCompleted);
        session.Client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Reveal, true);
        session.Frame();
        Assert.Empty(session.Controls);
        session.CompletePreparation();
        Assert.True((await run).Applicable);
        session.Frame();
        var reveal = Assert.Single(session.Controls);
        Assert.Equal(AnimationControlKind.Reveal, reveal.Kind);
        session.Output(reveal, AnimationOutputKind.Acknowledgement);
        session.Frame();
        Assert.Single(session.Controls);
    }

    [Fact]
    public async Task UiControlQueuesBehindTheLeaseAndSendsTheDeclaredHintClipWhenFree()
    {
        await using var session = await NativeClient.CreateAsync();
        var client = session.Client;
        Assert.Throws<ArgumentException>(() => client.ControlUi(WorkshopUiTarget.Goal, AnimationControlKind.Reveal, true));
        Assert.Throws<ArgumentException>(() => client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Endpoint, true));
        client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Reveal, true);
        var first = Assert.Single(session.Controls);
        client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Visibility, false);
        client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Reveal, true);
        session.Frame();
        Assert.Single(session.Controls);
        session.Output(first, AnimationOutputKind.Acknowledgement);
        session.Frame();
        Assert.Equal(2, session.Controls.Count);
        var hint = RuntimeTestServices.Core.UiCurves.Hint;
        var next = session.Controls[1];
        Assert.Equal(hint.AnimationTarget, next.Target);
        Assert.Equal(AnimationControlKind.Reveal, next.Kind);
        Assert.True(next.Visible);
        Assert.Equal(2ul, next.Generation);
        Assert.Equal((0f, 1f, hint.Duration, hint.Curve), (next.From, next.To, next.Duration, next.Curve));
        session.Output(next, AnimationOutputKind.Acknowledgement);
        session.Frame();
        Assert.Equal(2, session.Controls.Count);
    }

    /// <summary>Story 9A.1 (F.10): with no version word, a channel record is admitted by its exact length; a truncated or extended
    /// control or output rejects, and the exact records are the controls.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void AnAnimationChannelRecordOfAnyOtherLengthRejects(int change)
    {
        var control = WorkshopAnimationWire.Control(Session, new(1), Control);
        var output = Output(Control, new(1), AnimationOutputKind.Acknowledgement);
        Assert.Equal(Control, WorkshopAnimationWire.ReadControl(control, Session, new(1)));
        WorkshopAnimationWire.Read(output, Session, new(1), out _);
        byte[] Resized(byte[] bytes) => change < 0 ? bytes[..^1] : [.. bytes, 0];
        Assert.Throws<ArgumentException>(() => WorkshopAnimationWire.ReadControl(Resized(control), Session, new(1)));
        Assert.Throws<ArgumentException>(() => WorkshopAnimationWire.Read(Resized(output), Session, new(1), out _));
    }

    // Every reserved word in the current output frame is zero padding and rejects nonzero data.
    [Fact]
    public void AnimationOutputRejectsNonzeroPadding()
    {
        var output = Output(Control, new(1), AnimationOutputKind.Acknowledgement);
        WorkshopAnimationWire.Read(output, Session, new(1), out _);
        foreach (var mutate in new Action<byte[]>[] {
            bytes => BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(40), 1),
            bytes => BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(80), (float).32),
            bytes => BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(90), 1),
            bytes => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(92), 1) })
        {
            var changed = (byte[])output.Clone(); mutate(changed);
            Assert.Throws<ArgumentException>(() => WorkshopAnimationWire.Read(changed, Session, new(1), out _));
        }
    }

    [Fact]
    public async Task RejectedConstructionKeepsItsFaultAndDisposeReusesTheUnadmittedSequence()
    {
        await using var transport = await NativeClient.CreateAsync();
        var current = transport.Committed;
        var rejected = new WorkshopCommand(new(2), WorkshopCommandKind.Construct, current.Epoch, current.Revision,
            transport.InstalledScene, Session: Session, Cadence: new(1), Projection: new(1));
        var bytes = WorkshopWireFlatBuffers.EncodeCommand(rejected);
        bytes[8] = 0; // Unsupported frame identifier: refusal happens before nested command admission.
        static byte[] Sequence(ulong value)
        {
            var result = new byte[sizeof(ulong)];
            BinaryPrimitives.WriteUInt64LittleEndian(result, value);
            return result;
        }
        var refusal = await Assert.ThrowsAsync<WireFaultException>(() => transport.Send(0, bytes, Sequence(2), () => { }));
        Assert.Equal(WireFaultReason.UnknownIdentifier, refusal.Reason);
        Assert.Throws<KeyNotFoundException>(() => transport.Acknowledgement(0, Sequence(2)));
        WorkshopResponse response = default;
        transport.OnTerminal = terminal => response = terminal;
        await transport.Client.DisposeAsync();
        Assert.Equal(rejected.Sequence, response.Sequence);
        Assert.Equal(WorkshopCommandOutcome.Applied, response.Result.Outcome);
        Assert.Equal(WorkshopSimulationPhase.Disposed, response.Phase);
    }

    // Failure: a machine with another cadence than the session's is installed under the session's cadence revision -> its first read does
    // not fit -> the session faults, instead of a refusal. A level's own Run length is no other cadence.
    [Theory]
    [InlineData(SimulationCadence.Hz60, 30f, false)]
    [InlineData(SimulationCadence.Hz120, 30f, true)]
    [InlineData(SimulationCadence.Hz120, 5f, true)]
    public async Task AConstructWithAnotherCadenceIsRefusedAndTheSessionGoesOn(SimulationCadence cadence, float seconds, bool taken)
    {
        await using var session = await NativeClient.CreateAsync();
        var settings = WorkshopCadenceSettings.Default();
        await session.Construct(new(new(1), settings, new(PlacedParts.Battery(new(1), 0, 1, 0))));
        var (installed, committed) = (session.InstalledScene, session.Committed);
        var next = new WorkshopConstruction(new(installed.Revision.Value + 1),
            settings with { Simulation = cadence, RunLength = new(seconds) }, new(PlacedParts.Battery(new(2), 2, 1, 0)));
        var answer = (await session.Client.Execute(WorkshopCommandKind.Construct, next)).Response.Result;
        Assert.Equal(taken ? new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None)
            : new(WorkshopCommandOutcome.Rejected, WorkshopRejection.InvalidConstruction), answer);
        Assert.Equal((WorkshopSimulationPhase.Building, WorkshopRejection.None), (session.SimulationPhase, session.SimulationFault));
        if (!taken)
        {
            Assert.Same(installed, session.InstalledScene);
            Assert.Equal((committed.Epoch, committed.Revision), (session.Committed.Epoch, session.Committed.Revision));
            await session.Construct(next with { Settings = settings });
        }
        Assert.Equal(new GpuBodyId(2), Assert.Single(session.InstalledScene.Presentation.Select(track => track.Owner).Distinct()));
        Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
    }

    // A deterministic browser/worker boundary around the shared native integration harness.
    // The production client owns startup, clocks, schedule admission, animation leases and disposal.
    internal sealed class NativeClient : IWorkshopBrowserTransport, IAsyncDisposable
    {
        private WorkshopIntegrationHarness _world = null!;
        private Action _physicalRead = null!, _scheduleControl = null!, _animationOutput = null!, _animationBatch = null!, _observation = null!;
        private Action<string> _retired = null!;
        private byte[] _event = [];
        private WorkshopSchedule? _installed;
        private Action? _commit;
        private ScheduleTransition _browserTransition;
        private TaskCompletionSource<WorkshopResponse>? _nextInjection;
        private TaskCompletionSource<WorkshopResponse>? _activeInjection;
        private Task<WorkshopResponse>? _injectedDispatch;
        /// <summary>How far the page's own clock and the Animation worker's are ahead of the Simulation's, whose time the tests count in.
        /// Each thread has its own time in every test here, and none may matter to another.</summary>
        private static readonly TimeSpan PageClockAhead = TimeSpan.FromHours(2), AnimationClockAhead = TimeSpan.FromHours(5);
        private double _milliseconds;
        public BrowserWorkshopClient Client { get; private set; } = null!; // CreateAsync sets it before it hands this out.
        public ICompiledScene InstalledScene => _world.Simulation.Scene;
        public WorkshopRead Committed => _world.Committed;
        public WorkshopSimulationPhase SimulationPhase => _world.Simulation.Phase;
        public WorkshopRejection SimulationFault => _world.Simulation.Fault;
        public int DeliveredPhysicalReads { get; private set; }
        public WorkshopResponse LatestWorkerRead => _world.Latest;
        public IWorkshopDeclaredPresentation Presentation => _world.Presentation!;
        public WorkshopSchedule Schedule => _installed!.Value;
        public IWorkshopScheduleInstallation Installation => _world.Installation;
        public List<ChannelControl> Controls { get; } = [];
        public bool HoldPreparation { get; set; }
        private TaskCompletionSource? _heldEgress;
        public TaskCompletionSource? NextAnimationCommit { get; set; }
        private readonly Lock _scheduleLog = new();
        private readonly List<ScheduleControlHeader> _scheduleControls = [];
        public IReadOnlyList<ScheduleControlHeader> ScheduleControls
        {
            get { lock (_scheduleLog) return _scheduleControls.ToArray(); }
        }
        public List<CommandSequence> ProducedAcknowledgements { get; } = [];
        public IWorkshopTrace EnableTrace() => _world.Trace = RuntimeTestServices.Core.CreateTrace();
        public Action<WorkshopResponse>? BeforeRecipientCommit { get => _world.BeforeCommit; set => _world.BeforeCommit = value; }
        /// <summary>The Simulation's own time at which the installed run began or was resumed.</summary>
        public long RunStarted => _world.RunStarted;
        public MonotonicNanoseconds WorkerNow() => new(_world.Time.Nanoseconds);
        public void AdvanceWorkerClock(long nanoseconds) => _world.Time.AdvanceTo(checked(_world.Time.Nanoseconds + nanoseconds));

        public void HoldInjectedAcknowledgement() => _nextInjection = new();
        public void InjectAcknowledgement(WorkshopResponse response) => _activeInjection!.SetResult(response);
        public Task<WorkshopResponse> InjectedDispatch => _injectedDispatch!;
        public TaskCompletionSource? NextAcknowledgementArrival { get; set; }
        public Action<WorkshopResponse, ScheduleTransition>? BeforePrepareEndpoint { get; set; }
        public Action<byte[]>? BeforeNextPrepare { get; set; }
        public Action<byte[]>? BrowserScheduleOutput { get; set; }
        public Action<byte[]>? AnimationScheduleDelivery { get; set; }
        public WorkerHostStartupTests.AnimationHost Animation => _world.Animation;
        public Action<WorkshopPhysicalPublication>? AnimationReadDelivery { set => _world.AnimationReadDelivery = value; }
        public void DeliverAnimationRead(WorkshopPhysicalPublication publication) => _world.DeliverAnimationRead(publication);
        public Action<WorkshopPhysicalPublication>? PhysicalPublication
        {
            set => _world.PhysicalProduced = value is null ? null : (_, packet) => value(packet);
        }
        public int SentCommands { get; private set; }
        /// <summary>The kinds of the commands that reached the worker, in order.</summary>
        public List<WorkshopCommandKind> SentKinds { get; } = [];
        public Action<byte[], byte[], bool>? TerminalReservation { set => _world.TerminalReservation = value; }
        public List<CommandSequence> CompletedAcknowledgements { get; } = [];
        public int Disposals { get; private set; }
        public Func<WorkshopResponse, ValueTask>? BeforeWorkerPrepared { set => _world.BeforePrepared = value; }
        public Func<WorkshopResponse, ValueTask>? AfterRecipientPrepared { set => _world.AfterPrepared = value; }
        public Action<byte[]>? CorruptNextPhysicalCandidate { set => _world.ChangeNextCandidate = value; }
        private int _eventCursor;
        private readonly Dictionary<int, CuriousContraptions.Abstractions.EventRingConsumer> _observers = new();
        private int _observerId;
        private readonly Dictionary<CommandSequence, byte[]> _produced = new();
        private readonly Dictionary<CommandSequence, (byte[] Bytes, bool Taken)> _acknowledgements = new();
        public bool HoldNextAcknowledgement { get; set; }
        public bool HoldNextDispatch { get; set; }
        public Func<WorkshopResponse, byte[]>? TransformNextAcknowledgement { get; set; }
        public Action<WorkshopResponse>? OnTerminal { get; set; }
        public Func<WorkshopResponse, Task>? BeforeTerminalIngress { get; set; }
        public Func<byte[], string, byte[], Task<byte[]>>? TransitAcknowledgement { get; set; }
        public Func<WorkshopCommand, WorkshopCommand>? RewriteNextDispatch { get; set; }
        private readonly Queue<(CommandSequence Sequence, TaskCompletionSource Completion)> _heldAcknowledgements = new();
        private TaskCompletionSource? _heldDispatch;

        public void RewriteHeldAcknowledgement(Func<WorkshopResponse, WorkshopResponse> rewrite)
        {
            var sequence = _heldAcknowledgements.Peek().Sequence;
            var held = _acknowledgements[sequence];
            _acknowledgements[sequence] = (WorkshopWireFlatBuffers.EncodeResponse(
                rewrite(WorkshopWireFlatBuffers.DecodeResponse(held.Bytes))), held.Taken);
        }
        public void ReleaseAcknowledgement() => _heldAcknowledgements.Dequeue().Completion.SetResult();
        public void ReleaseDispatch() { var held = _heldDispatch!; _heldDispatch = null; held.SetResult(); }
        /// <summary>The page takes a result of the machine: a failed attempt as a message, a committed tick as it does when the picture comes to
        /// it. A tick that it refuses leaves the ring as it was. False: the page shows no Run, so it takes no tick.</summary>
        public bool DeliverRead(WorkshopResponse read)
        {
            var taken = true;
            if (read.Result.Outcome == WorkshopCommandOutcome.Applied)
            {
                var ring = _ring.ToArray();
                Store(read);
                try { taken = ((ITickSource)Client).Read(read.Read.Epoch, read.Read.Tick, TickContent.Whole) is not null; }
                catch { _ring.Clear(); _ring.AddRange(ring); throw; }
            }
            else
            {
                _event = WorkshopWireFlatBuffers.EncodeResponse(read);
                _physicalRead();
            }
            if (taken) DeliveredPhysicalReads++;
            return taken;
        }
        /// <summary>The Simulation's ring of committed ticks, as deep as the shipped one. The page reads it when it draws.</summary>
        private readonly List<WorkshopResponse> _ring = [];
        private void Store(WorkshopResponse tick)
        {
            _ring.RemoveAll(held => held.Read.Epoch == tick.Read.Epoch && held.Read.Tick == tick.Read.Tick);
            _ring.Add(tick);
            var depth = WorkshopTickRing.Depth(InstalledScene.Settings.SimulationRate);
            if (_ring.Count > depth) _ring.RemoveRange(0, _ring.Count - depth);
        }
        public int NewestTick(int client, SimulationEpoch world) =>
            _ring.FindLastIndex(tick => tick.Read.Epoch == world) is var found and >= 0 ? checked((int)_ring[found].Read.Tick.Value) : -1;
        public byte[]? ReadTick(int client, SimulationEpoch world, SimulationTick tick) =>
            _ring.FindIndex(held => held.Read.Epoch == world && held.Read.Tick == tick) is var found and >= 0
                ? WorkshopWireFlatBuffers.EncodeResponse(_ring[found]) : null;
        /// <summary>Frames follow each other until one is as it was waited for, for two seconds at the most.</summary>
        public WorkshopPresentationSample FrameUntil(Func<WorkshopPresentationSample, bool> shown)
        {
            for (var frame = 0; frame < 100; frame++)
                if (Frame(out var sample) && shown(sample)) return sample;
            throw new Xunit.Sdk.XunitException("The picture never came to the moment that was waited for.");
        }
        /// <summary>Frames follow each other until nothing new is drawn; the last picture that was.</summary>
        public WorkshopPresentationSample FrameToTheEnd()
        {
            var last = FrameUntil(_ => true);
            for (var frame = 0; frame < 100; frame++)
                if (Frame(out var sample)) last = sample; else return last;
            throw new Xunit.Sdk.XunitException("The picture of a machine that stands never stood.");
        }
        public async Task<ChannelControl> Solve(bool construct = true)
        {
            if (construct)
                await Construct(PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("first_principles"), new(2),
                    WorkshopCadenceSettings.Default(), new(1), new(1f)));
            Assert.Equal(WorkshopCommandOutcome.Applied, (await Client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
            var before = Controls.Count;
            for (var tick = 0; tick < 1200 && Controls.Count == before; tick++)
            {
                await Advance(1);
                Frame();
            }
            Assert.Equal(before + 1, Controls.Count);
            var goal = Controls[^1];
            Assert.Equal(RuntimeTestServices.Core.UiCurves.Goal.AnimationTarget, goal.Target);
            return goal;
        }
        private readonly WorkshopObservationTests.StartupFailure _startupFailure;
        private readonly Action? _beforeReady;
        private readonly Action<NativeClient>? _configureTransport;
        private readonly CommandSequence _initialOperation;
        /// <summary>The end of the workers, which the page starts when it gives up its client and cannot wait for itself.</summary>
        private Task _workersRetired = Task.CompletedTask;
        private NativeClient(WorkshopObservationTests.StartupFailure failure, Action? beforeReady, Action<NativeClient>? configureTransport,
            CommandSequence initialOperation)
        {
            _startupFailure = failure; _beforeReady = beforeReady; _configureTransport = configureTransport;
            _initialOperation = initialOperation;
        }
        public static async Task<NativeClient> CreateAsync(WorkshopObservation? observation = null, WorkshopDiagnostics? diagnostics = null,
            WorkshopObservationTests.StartupFailure failure = WorkshopObservationTests.StartupFailure.None, Action? beforeReady = null,
            Action<NativeClient>? configureTransport = null, CommandSequence initialOperation = default)
        {
            var native = new NativeClient(failure, beforeReady, configureTransport, initialOperation);
            var journal = diagnostics ?? new WorkshopDiagnostics();
            // A page that could not start has given up its client, so only the workers and the world are left to end.
            await Web.OwnedStart.RunAsync(async () => native.Client = await BrowserWorkshopClient.Create(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
                observation ?? new WorkshopObservation(RuntimeTestServices.Core, Session, journal), native, journal),
                native.DisposeAsync);
            return native;
        }
        /// <summary>Ends the client, the workers and the world, each whatever became of the one before. One failure is thrown as it was,
        /// several are thrown together. After a failed start there may be no client and no world.</summary>
        public async ValueTask DisposeAsync()
        {
            var ends = new List<Task>();
            if (Client is not null) ends.Add(Client.DisposeAsync().AsTask());
            await Task.WhenAny(Task.WhenAll(ends));
            ends.Add(_workersRetired); // The end of the client has started it.
            await Task.WhenAny(Task.WhenAll(ends));
            if (_world is not null) ends.Add(_world.DisposeAsync().AsTask());
            await Task.WhenAny(Task.WhenAll(ends));
            var failures = ends.Where(end => end.IsFaulted).SelectMany(end => end.Exception!.InnerExceptions).ToArray();
            if (failures.Length > 1) throw new AggregateException(failures);
            await Task.WhenAll(ends);
        }
        public async Task<WorkshopDelivery> Construct(WorkshopConstruction construction)
        {
            var delivery = await Client.Execute(WorkshopCommandKind.Construct,
                construction with { Revision = new(_world.Simulation.Scene.Revision.Value + 1) });
            Assert.Equal(WorkshopCommandOutcome.Applied, delivery.Response.Result.Outcome);
            return delivery;
        }
        public ulong FrameNumber { get; private set; } = 1;
        public bool Frame() => Frame(out _);
        /// <summary>One display frame in the world's order: the world presents, then the Workshop reads its UI frame.</summary>
        public bool Frame(out WorkshopPresentationSample sample)
        {
            _milliseconds += 20;
            return FrameNow(out sample);
        }
        /// <summary>One display frame at the browser's present time, which <see cref="Advance"/> keeps level with the worker's: the
        /// display delay then lies inside the delivered motion, as it does in a browser fed by a running worker.</summary>
        public bool FrameNow(out WorkshopPresentationSample sample)
        {
            var presented = Client.TryPresent(++FrameNumber, out sample);
            Client.TryUiFrame(default, WorkshopUiTarget.Goal, out _);
            return presented;
        }

        /// <summary>The machine makes these ticks, and the page takes the newest of them.</summary>
        public async Task Advance(int ticks)
        {
            await AdvanceWithoutDelivery(ticks);
            DeliverRead(_world.Latest);
        }
        public async Task CompleteRun()
        {
            await _world.CompleteRun();
            ObserveWorkerTime();
        }
        public async Task AdvanceWithRunScheduleFailure(Exception cause)
        {
            _world.BeforeRunScheduleRead = () => throw cause;
            try { await _world.AdvanceOne(); }
            finally { _world.BeforeRunScheduleRead = null; }
        }
        public Action<Exception> CaptureRunLoopFailure() => _world.CaptureRunLoopFailure();
        public IWorkshopDiagnostics SimulationDiagnostics => _world.Simulation.Diagnostics;
        public List<WorkshopPublicationException> RunTransportFailures { get; } = [];


        public async Task<WorkshopResponse> AdvanceFault()
        {
            await _world.AdvanceOne();
            ObserveWorkerTime();
            return _world.Latest;
        }

        /// <summary>The machine makes these ticks, and they lie in the ring until the page draws or hears of them.</summary>
        public async Task<WorkshopRead> AdvanceWithoutDelivery(int ticks = 1)
        {
            for (var tick = 0; tick < ticks; tick++)
            {
                await _world.Advance(1);
                Store(_world.Latest);
            }
            ObserveWorkerTime();
            return _world.Committed;
        }

        /// <summary>Commits one tick at the worker clock's present time, however late that is.</summary>
        public async Task CommitNow()
        {
            _world.ClockHeld = true;
            try { await AdvanceWithoutDelivery(); }
            finally { _world.ClockHeld = false; }
        }

        private void ObserveWorkerTime() => AdvanceBrowserClockTo(WorkerNow());

        public void AdvanceBrowserClockTo(MonotonicNanoseconds target) => _milliseconds = Math.Max(_milliseconds, target.Value / 1_000_000d);

        /// <summary>Runs the native clock backwards, which no browser's own clock may do.</summary>
        public void ReverseBrowserClock(double milliseconds) => _milliseconds -= milliseconds;
        /// <summary>The page stands still: time passes and none of its own work runs.</summary>
        public void StallBrowser(double milliseconds) => _milliseconds += milliseconds;

        public Task<WorkshopCommandResult> AdvanceWithHeldDelivery(Task releaseTick, Action pauseDraining,
            Action? beforePhysicalDelivery = null, Action<WorkshopPhysicalPublication>? recordPacket = null)
        {
            _world.BeforeAdvanceCandidate = () => releaseTick;
            _world.PauseDraining = pauseDraining;
            _world.PhysicalProduced = (_, packet) =>
            {
                ObserveWorkerTime();
                _queuedPhysicalRead = packet;
                recordPacket?.Invoke(packet);
                beforePhysicalDelivery?.Invoke();
            };
            return _world.AdvanceOne();
        }

        private WorkshopPhysicalPublication? _queuedPhysicalRead;
        public WorkshopResponse ReleasePhysicalRead()
        {
            var packet = _queuedPhysicalRead ?? throw new InvalidOperationException("No worker physical publication.");
            _queuedPhysicalRead = null;
            _world.PhysicalProduced = null;
            _world.PauseDraining = null;
            DeliverRead(packet.Response);
            return packet.Response;
        }

        public void DeliverScheduleControl(byte[] control) { _event = control; _scheduleControl(); }

        public ChannelControl Declared(GpuBodyId owner, int binding)
        {
            var track = _world.Simulation.Scene.Presentation.Single(value => value.Owner == owner && value.Binding == binding);
            var declaration = track.Declaration;
            var target = track.Target;
            return Control with { Target = target, World = Client.Epoch, Generation = Schedule.World.Epoch.Value,
                Property = WorkshopDeclaredPresentation.Property(declaration.Property), From = declaration.From, To = declaration.To };
        }
        /// <summary>The Animation worker's answer to one control.</summary>
        public void Output(ChannelControl control, AnimationOutputKind kind)
        {
            _event = WorkshopActivationAnimationTests.Output(control, Schedule.Revision, kind);
            _animationOutput();
        }
        /// <summary>The page receives a batch of channels, as the Animation worker sends it.</summary>
        public void DeliverChannels(AnimationChannelBatch batch)
        {
            _event = RuntimeTestServices.Core.Codecs.Animation.Channels(batch);
            _animationBatch();
        }
        /// <summary>A batch of the installed world at this moment, in which each channel has the end value of its control.</summary>
        public void Show(PhysicalTime moment, params ChannelControl[] channels) =>
            DeliverChannels(new(Session, Client.Epoch, moment, [.. channels.Select(channel => new AnimationChannelValue(channel.Target, 0, channel.Property, channel.To))]));
        /// <summary>A batch of the player interface, in which each channel has the end value of its control.</summary>
        public void ShowInterface(params ChannelControl[] channels) => DeliverChannels(new(Session, default, default,
            [.. channels.Select(channel => new AnimationChannelValue(channel.Target, channel.Generation, channel.Property, channel.To))]));
        /// <summary>A frame that draws the installed world at this moment.</summary>
        public WorkshopPresentationSample At(PhysicalTime moment) => new(Client.Epoch, default, moment);
        public void CompletePreparation()
        {
            var commit = _commit!;
            _commit = null;
            commit();
            var egress = _heldEgress;
            _heldEgress = null;
            egress?.TrySetResult();
        }
        /// <summary>Holds the next candidate between its Prepare controls and its physical Commit; the returned action releases
        /// it. Retiring the candidate fails the hold, so a cancelled candidate never commits.</summary>
        public Action HoldPreparedCandidate()
        {
            var window = _world.HoldPreparedCandidate();
            return () => window.TrySetResult();
        }
        /// <summary>The page's present moment, counted as the Simulation counts.</summary>
        public MonotonicNanoseconds BrowserNow() => MonotonicNanoseconds.FromMilliseconds(_milliseconds);
        MonotonicNanoseconds IWorkshopBrowserTransport.NativeNow() =>
            MonotonicNanoseconds.FromMilliseconds(_milliseconds + PageClockAhead.TotalMilliseconds);
        public Task<int> CreateClient(byte[] bootstrap, int captureMode, bool admitDisplay,
            Action physicalRead, Action scheduleControl, Action animationOutput, Action animationBatch, Action observation, Action<string> observationUnavailable, Action<string> retired,
            Action<string> animationRetired)
        {
            if (_startupFailure == WorkshopObservationTests.StartupFailure.Bootstrap)
                throw new InvalidOperationException("external bootstrap failure");
            _physicalRead = physicalRead; _scheduleControl = scheduleControl;
            _animationOutput = animationOutput; _animationBatch = animationBatch; _observation = observation;
            _observationUnavailable = observationUnavailable; _retired = retired; _animationRetired = animationRetired;
            _world = new(initialOperation: _initialOperation)
            {
                AnimationClockAhead = AnimationClockAhead.Ticks * TimeSpan.NanosecondsPerTick,
                TerminalProduced = (sequence, response) =>
                {
                    ProducedAcknowledgements.Add(sequence);
                    _produced.Add(sequence, response);
                },
                ScheduleControl = DriveSchedule,
                TransportRetired = failure =>
                {
                    RunTransportFailures.Add(failure);
                    _badPublication = failure;
                    RetireTransport(failure.Message);
                }
            };
            _configureTransport?.Invoke(this);
            _beforeReady?.Invoke();
            return Task.FromResult(1);
        }
        public void DeliverObservation(byte[] bytes) { _event = bytes; _observation(); }
        private Action<string> _observationUnavailable = null!;
        public void ReportObservationFailure(string detail) => _observationUnavailable(detail);
        private Action<string> _animationRetired = null!;
        /// <summary>The browser client's report that its qualified Animation worker failed and was retired (ENGINE-ONE-WAY-INSTALL D7).</summary>
        public void RetireAnimation(string detail) => _animationRetired(detail);
        public void RetireTransport(string detail)
        {
            _retiredTransport = new InvalidOperationException(detail);
            _acknowledgements.Clear();
            _retired(detail);
        }
        public void ActivateClient(int client) { }
        /// <summary>One turn of the real Animation worker; the page receives what the worker has sent by then.</summary>
        public void ServiceAnimation()
        {
            _world.AnimationTurn();
            foreach (var reply in Animation.TakeReleasedReplies()) { _event = reply; _animationOutput(); }
            foreach (var batch in Animation.TakeBatches()) { _event = batch; _animationBatch(); }
        }
        public byte[] EventBytes(int client) => _event;
        public bool AnimationReady(int client) => _startupFailure != WorkshopObservationTests.StartupFailure.Qualification;
        public int[] DisplayRate(int client) => [60, 1];
        private WorkshopPublicationException? _badPublication;
        private InvalidOperationException? _retiredTransport;
        public int Status(int client) => (int)(_badPublication is not null || _retiredTransport is not null ||
            _startupFailure == WorkshopObservationTests.StartupFailure.Qualification ? WorkshopTransportState.Indeterminate :
            AnswerOverdue ? WorkshopTransportState.TimedOut : WorkshopTransportState.Ready);
        /// <summary>The oldest command has waited longer for its answer than workshop-client.ts allows before it says so.</summary>
        public bool AnswerOverdue { get; set; }
        public void SendAnimationControl(int client, byte[] bytes)
        {
            Controls.Add(WorkshopAnimationWire.ReadControl(bytes, Session, Schedule.Revision));
            _unansweredControl = bytes;
        }
        private byte[]? _unansweredControl;
        /// <summary>Passes the client's last control to the real Animation worker and the worker's own reply back to the client.</summary>
        public AnimationOutputKind AnswerFromAnimationWorker()
        {
            var control = _unansweredControl ?? throw new InvalidOperationException("The client sent no animation control.");
            _unansweredControl = null;
            var reply = _world.ReplyToAnimationControl(control)
                ?? throw new InvalidOperationException("The Animation worker deferred the control.");
            _event = reply;
            _animationOutput();
            return (AnimationOutputKind)BinaryPrimitives.ReadUInt32LittleEndian(reply.AsSpan(WorkshopAnimationWire.OutputKindOffset));
        }
        /// <summary>The UI target the client's last control names.</summary>
        public WorkshopUiTarget ControlledUiTarget() => Enum.GetValues<WorkshopUiTarget>()
            .Single(target => target != WorkshopUiTarget.None &&
                RuntimeTestServices.Core.UiCurves.CurveFor(target).AnimationTarget == Controls[^1].Target);
        public byte[] ReadEvents(int client, string epoch)
        {
            var generation = ulong.Parse(epoch, System.Globalization.CultureInfo.InvariantCulture);
            var records = _world.Records.Skip(_eventCursor).ToArray();
            _eventCursor = _world.Records.Count;
            return CuriousContraptions.Abstractions.EventRingDelivery.Write(generation, 0, records);
        }
        public int OpenObserverCount => _observers.Count;
        public int OpenObservationEvents(int client) { var id = ++_observerId; _observers.Add(id, new()); return id; }
        public byte[] ReadObservationEvents(int client, int cursor, string epoch)
        {
            var admitted = ulong.Parse(epoch, System.Globalization.CultureInfo.InvariantCulture);
            var records = new List<CuriousContraptions.Abstractions.SimulationEventRecord>();
            var consumer = _observers[cursor]; var before = consumer.Lapped;
            if (_world.Shared is { } memory && memory.Epoch == admitted)
                while (consumer.TryRead(memory, CuriousContraptions.Abstractions.SimulationDomain.None, out var record)) records.Add(record);
            return CuriousContraptions.Abstractions.EventRingDelivery.Write(admitted, consumer.Lapped - before, records.ToArray());
        }
        public void CloseObservationEvents(int client, int cursor) => _observers.Remove(cursor);
        private static CommandSequence Sequence(byte[] key) => new(BinaryPrimitives.ReadUInt64LittleEndian(key));
        public byte[] Acknowledgement(int client, byte[] key)
        {
            var sequence = Sequence(key);
            var receipt = _acknowledgements[sequence];
            if (receipt.Taken) throw new InvalidOperationException("Acknowledgement already taken.");
            _acknowledgements[sequence] = (receipt.Bytes, true);
            return receipt.Bytes;
        }
        public void CompleteAcknowledgement(int client, byte[] key)
        {
            var sequence = Sequence(key);
            if (!_acknowledgements[sequence].Taken) throw new InvalidOperationException("Acknowledgement was not taken.");
            _acknowledgements.Remove(sequence);
            CompletedAcknowledgements.Add(sequence);
        }
        public void DisposeClient(int client)
        {
            Disposals++;
            _acknowledgements.Clear();
            _workersRetired = _world.RetireBrowser().AsTask();
        }

        public async Task Send(int client, byte[] bytes, byte[] key, Action arrived)
        {
            SentCommands++;
            if (_badPublication is { } failure) throw failure;
            if (_retiredTransport is { } retired) throw retired;
            var command = WorkshopWireFlatBuffers.DecodeCommand(bytes);
            Assert.Equal(command.Sequence, Sequence(key));
            SentKinds.Add(command.Kind);
            if (command.Kind == WorkshopCommandKind.Initialize && _startupFailure == WorkshopObservationTests.StartupFailure.Initialize)
                throw new InvalidOperationException("external initialize failure");
            var holdAcknowledgement = HoldNextAcknowledgement; HoldNextAcknowledgement = false;
            var transform = TransformNextAcknowledgement; TransformNextAcknowledgement = null;
            if (HoldNextDispatch)
            {
                HoldNextDispatch = false;
                _heldDispatch = new();
                await _heldDispatch.Task;
            }

            _world.Time.AdvanceTo(BrowserNow().Value);
            var injection = _nextInjection;
            _nextInjection = null;
            var rewrite = RewriteNextDispatch;
            RewriteNextDispatch = null;
            var outgoingCommand = rewrite?.Invoke(command) ?? command;
            var outgoing = rewrite is null ? bytes : WorkshopWireFlatBuffers.EncodeCommand(outgoingCommand);
            var dispatch = _world.Dispatch(outgoingCommand, outgoing, out var routed);
            if (injection is not null)
            {
                _activeInjection = injection;
                _injectedDispatch = dispatch;
                if (await Task.WhenAny(dispatch, injection.Task) == injection.Task)
                {
                    _acknowledgements.Add(command.Sequence, (WorkshopWireFlatBuffers.EncodeResponse(await injection.Task), false));
                    await FormArrival(command.Sequence, arrived, holdAcknowledgement);
                    return;
                }
            }

            var response = await dispatch;
            var produced = _produced[command.Sequence];
            _produced.Remove(command.Sequence);
            OnTerminal?.Invoke(response);
            if (BeforeTerminalIngress is { } gate) await gate(response);
            var incoming = transform?.Invoke(response) ?? produced;
            if (TransitAcknowledgement is { } transit)
                incoming = await transit(outgoing, await routed.AwaitOriginalReservation(), incoming);
            _acknowledgements.Add(command.Sequence, (incoming, false));
            await FormArrival(command.Sequence, arrived, holdAcknowledgement);
        }

        private async Task FormArrival(CommandSequence sequence, Action arrived, bool holdAcknowledgement)
        {
            // The production egress orders browser-bound controls with acknowledgements: an acknowledgement produced after a
            // held browser Commit reaches the client only once that Commit has been delivered.
            if (_heldEgress is { } egress) await egress.Task;
            Arrive(sequence, arrived);
            var arrival = NextAcknowledgementArrival;
            NextAcknowledgementArrival = null;
            if (!holdAcknowledgement)
            {
                arrival?.TrySetResult();
                return;
            }
            var completion = new TaskCompletionSource();
            _heldAcknowledgements.Enqueue((sequence, completion));
            arrival?.TrySetResult();
            await completion.Task;
        }

        private void Arrive(CommandSequence sequence, Action callback)
        {
            _event = _acknowledgements[sequence].Bytes;
            callback();
        }

        public ScheduleControlHeader DeliverPrepare(WorkshopResponse endpoint, ScheduleTransition transition)
        {
            var (header, payload) = EncodePrepare(endpoint, transition);
            DeliverScheduleControl(payload);
            return header;
        }

        /// <summary>Where a Prepare's fields name its transition.</summary>
        private const int TransitionField = 48;

        private (ScheduleControlHeader Header, byte[] Payload) EncodePrepare(WorkshopResponse endpoint, ScheduleTransition transition)
        {
            var installation = WorkshopWireFlatBuffers.EncodeResponse(endpoint);
            var payload = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.PrepareBytes(installation.Length)];
            var header = new ScheduleControlHeader(ScheduleControlKind.Prepare, Session, endpoint.Cadence,
                endpoint.Projection, WorkshopRuntimeRole.Simulation, WorkshopRuntimeRole.Browser);
            WorkshopScheduleWire.WriteHeader(header, payload.AsSpan(0, WorkshopScheduleWire.HeaderBytes), payload.Length - WorkshopScheduleWire.HeaderBytes);
            var fields = payload.AsSpan(WorkshopScheduleWire.HeaderBytes, WorkshopScheduleWire.PrepareFieldBytes);
            WorkshopCadenceWire.Write((endpoint.Scene ?? InstalledScene).Settings, fields[..32]);
            BinaryPrimitives.WriteUInt64LittleEndian(fields[32..], _installed?.Revision.Value ?? 0);
            BinaryPrimitives.WriteUInt64LittleEndian(fields[40..], _installed?.World.Epoch.Value ?? 0);
            BinaryPrimitives.WriteUInt32LittleEndian(fields[TransitionField..], (uint)transition);
            BinaryPrimitives.WriteUInt64LittleEndian(fields[56..], endpoint.Read.Epoch.Value);
            BinaryPrimitives.WriteUInt64LittleEndian(fields[64..], endpoint.Read.Tick.Value);
            BinaryPrimitives.WriteUInt64LittleEndian(fields[72..], endpoint.Publication.Value);
            installation.CopyTo(payload, WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.PrepareFieldBytes);
            return (header, payload);
        }

        private void DriveSchedule(byte[] bytes, WorkshopRuntimeRole recipient)
        {
            if (_retiredTransport is not null) return;
            var header = WorkshopScheduleWire.ReadHeader(bytes);
            lock (_scheduleLog) _scheduleControls.Add(header);
            if (recipient == WorkshopRuntimeRole.Animation)
            {
                if (AnimationScheduleDelivery is { } deliver) deliver(bytes);
                else DeliverAnimationControl(bytes);
                return;
            }
            BrowserScheduleOutput?.Invoke(bytes);
            switch (header.Kind)
            {
                case ScheduleControlKind.Prepare:
                    InspectPrepare(bytes);
                    DeliverScheduleControl(bytes);
                    break;
                case ScheduleControlKind.Commit:
                    if (HoldPreparation)
                    {
                        _commit = () => ApplySchedule(bytes);
                        _heldEgress ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
                    }
                    else ApplySchedule(bytes);
                    break;
                case ScheduleControlKind.Abort:
                    DeliverScheduleControl(bytes);
                    break;
            }
        }

        private void InspectPrepare(byte[] bytes)
        {
            _browserTransition = (ScheduleTransition)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(WorkshopScheduleWire.HeaderBytes + TransitionField));
            var endpoint = WorkshopWireFlatBuffers.DecodeResponse(bytes.AsSpan(WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.PrepareFieldBytes));
            var before = BeforePrepareEndpoint;
            BeforePrepareEndpoint = null;
            before?.Invoke(endpoint, _browserTransition);
            var inspect = BeforeNextPrepare;
            BeforeNextPrepare = null;
            inspect?.Invoke(bytes);
        }

        public void DeliverAnimationControl(byte[] control)
        {
            var kind = WorkshopScheduleWire.ReadHeader(control).Kind;
            _world.DeliverAnimationControl(control);
            if (kind != ScheduleControlKind.Commit) return;
            NextAnimationCommit?.TrySetResult();
            NextAnimationCommit = null;
        }

        private void ApplySchedule(byte[] control)
        {
            var schedule = WorkshopScheduleWire.ReadCommit(control, out _);
            if (_installed?.World.WorldGeneration != schedule.World.WorldGeneration) _eventCursor = _world.Records.Count;
            DeliverScheduleControl(control);
            _installed = schedule;
        }
    }

    private static byte[] Output(ChannelControl control, CadenceRevision cadence, AnimationOutputKind kind)
    {
        var bytes = new byte[WorkshopAnimationWire.OutputBytes];
        U64(0, Session.Low); U64(8, Session.High); U64(16, cadence.Value);
        U64(24, control.Generation); U64(32, control.Sequence);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(48), control.To);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(WorkshopAnimationWire.OutputPropertyOffset), (ushort)control.Property);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(52), (uint)kind);
        U64(56, control.Target.Value); U64(64, control.World.Value);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(72), control.EventOrdinal);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(76), control.EventPhase);
        return bytes;
        void U64(int offset, ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(offset), value);
    }
}
