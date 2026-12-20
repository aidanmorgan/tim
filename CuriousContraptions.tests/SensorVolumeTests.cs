using System.Buffers.Binary;
using System.Numerics;
using System.Text.RegularExpressions;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using GpuShape = CuriousContraptions.Gpu.ColliderShapeKind;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-SENSOR-VOLUMES G1: residence sensors and guides inside the tick, against shapes, relative to their frame. Each scene
/// is a package-free fixture stepped by the production engine (<see cref="LawWorld"/>) or run on the production device
/// (<see cref="WorkshopIntegrationHarness"/>), and each assertion reads the committed residence level and capture latch through their
/// defined interfaces. A <c>Captured</c> event is the latch's Clear→Latched edge (<c>EventRecordProducer</c>), so a latch that latches
/// once and keeps its first event time is one <c>Captured</c>.</summary>
public sealed class SensorVolumeTests
{
    /// <summary>The canonical physical step profile's substep rate (<see cref="PhysicalStepProfile.Canonical480Hz"/>): the fixtures'
    /// declared motion is laid out on it.</summary>
    private const int SubstepsPerSecond = 480;
    private static readonly LawMaterial Grip = new(0f, 1f, .8f, 0f);
    private static readonly LawMaterial Bouncy = new(.5f, .05f, 0f, 0f);
    /// <summary>A prismatic's slide axis, local y, turned onto world +x.</summary>
    private static readonly Quaternion AlongX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);
    /// <summary>A revolute's axis, local z, turned onto world +y.</summary>
    private static readonly Quaternion Vertical = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f);
    private static readonly BodyTargetSet AnyDynamic = new(BodyTargetKind.AllDynamic, default);

    private static CapturePairState Pair(LawState state, GpuSensorId sensor, GpuBodyId target) =>
        state.Interactions.Capture(new(sensor, target));

    /// <summary>Whether <paramref name="point"/> lies in the box [<paramref name="minimum"/>, <paramref name="maximum"/>] placed at
    /// <paramref name="offset"/> in <paramref name="frame"/>'s axes: the fixtures' independent geometry for setup preconditions.</summary>
    private static bool InVolume(LawBody frame, Vector3 offset, Vector3 minimum, Vector3 maximum, Vector3 point)
    {
        var local = Vector3.Transform(point - frame.Position, Quaternion.Conjugate(frame.Rotation)) - offset;
        return local.X >= minimum.X && local.X <= maximum.X && local.Y >= minimum.Y && local.Y <= maximum.Y &&
            local.Z >= minimum.Z && local.Z <= maximum.Z;
    }

    // ---- V1: a moving frame ---------------------------------------------------------------------------------------------------------

    /// <summary>V1 (story case 1; EL-192 A7). A 2 kg weightless tray on a prismatic drive along +x (8 N effort, so about 3.8 m/s² to its
    /// cruise speed) carries a 0.1 kg box rider resting on it by friction (0.8, above the 0.39 the ramp needs). Its one centre-in-volume
    /// sensor (dwell 0.35 s, limit 1.5 m/s) spans 0.8 m along the drive and covers the tray and a collider-free lane beside it, where a
    /// weightless bystander rests in the world 2.5 m ahead, past the ramp's 0.5 m, so the volume sweeps it at the cruise speed in
    /// 0.8 m ÷ v (≥ the dwell at every case). Expected: the rider (relative speed about 0) is Captured once at every speed; the bystander
    /// (relative speed v) is Captured at 1.4 m/s (under the limit, 0.57 s inside) and never leaves Outside at 1.6 and 2 m/s. Control,
    /// drive speed 0: the held tray's rider is Captured and the bystander, outside the volume, is not. Failure: a world-speed limit sees
    /// the bystander at 0 m/s and captures it at 1.6 and 2 m/s, and sees the rider at the drive speed and misses it there.</summary>
    [Theory]
    [InlineData(0f, false)]
    [InlineData(1.4f, true)]
    [InlineData(1.6f, false)]
    [InlineData(2f, false)]
    public void APayloadRidingAMovingFrameIsResidentAfterItsDwellAndABystanderSweptByTheFrameIsNot(float driveSpeed,
        bool bystanderCaptured)
    {
        var scene = new LawScene(bench: false);
        var anchor = scene.StaticBox(new(0f, 5f, -1f), new(.05f));
        var tray = scene.Box(new(0f, 5f, 0f), new(.3f, .05f, .3f), 2f, Grip, gravity: 0f);
        var joint = scene.Prismatic(anchor, tray, new(new(0f, 0f, 1f), AlongX), new(Vector3.Zero, AlongX), -1f, 10f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, driveSpeed > 0f ? 6f : 0f, driveSpeed > 0f ? driveSpeed : 2f, 8f, 8f, 50f);
        var rider = scene.Box(new(0f, 5.101f, 0f), new(.05f), .1f, Grip);
        var bystander = scene.Sphere(new(2.5f, 5.1f, .6f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        Vector3 offset = new(0f, .1f, 0f), minimum = new(-.4f, -.2f, -.35f), maximum = new(.4f, .2f, .8f);
        var sensor = scene.Residence(tray, AnyDynamic, offset, minimum, maximum, 1.5f, .35f, ResidenceOccupancy.CentreInVolume);
        var world = scene.Admit();

        var (riderOccurrences, bystanderLeftOutside, bystanderSwept) = (0u, false, false);
        var end = world.Step(480, (_, state) =>
        {
            riderOccurrences += Pair(state, sensor, rider).Residence.OccurrenceCount;
            bystanderLeftOutside |= Pair(state, sensor, bystander).Residence.Phase != ResidencePhase.Outside;
            bystanderSwept |= InVolume(state[tray], offset, minimum, maximum, state[bystander].Position);
        }, supplied: true);

        // Setup precondition: the moving tray's volume passed over the bystander, and the held one never reached it.
        Assert.Equal(driveSpeed > 0f, bystanderSwept);
        Assert.Equal(1u, riderOccurrences);
        Assert.Equal(CaptureLatchPhase.Latched, Pair(end, sensor, rider).Latch.Phase);
        Assert.Equal(bystanderCaptured, Pair(end, sensor, bystander).Latch.Phase == CaptureLatchPhase.Latched);
        if (!bystanderCaptured) Assert.False(bystanderLeftOutside, $"the bystander left Outside at drive speed {driveSpeed} m/s");
    }

    // ---- V2: a rotating frame -------------------------------------------------------------------------------------------------------

    /// <summary>V2. A weightless 2 kg rotor on a revolute drive about world +y spins up (10 N·m on about 0.65 kg·m², under 0.3 s) to
    /// 4 rad/s. Its sensor (dwell 0.1 s, limit 1.5 m/s) is centred 0.5 m from the axis (ωr = 2 m/s) and spans 0.3 m along the circle; a
    /// box rider sits in a walled pocket at its centre, and a weightless bystander rests on the swept circle opposite, in a lane above
    /// the pocket, so the volume reaches it after half a turn at full speed and passes in 0.15 s (≥ the dwell). Expected: the rider is
    /// Captured and the bystander never leaves Outside. Failure: a relative velocity without ω × r sees the bystander at 0 m/s (Captured)
    /// and the rider at 2 m/s (never Captured).</summary>
    [Fact]
    public void ARiderOnARotatingFrameIsCapturedAndABystanderOnItsCircleIsNot()
    {
        var scene = new LawScene(bench: false);
        var support = scene.StaticBox(new(0f, 4f, 0f), new(.05f));
        var rotor = scene.Box(new(0f, 5f, 0f), new(.7f, .05f, .7f), 2f, Grip, gravity: 0f);
        var hinge = scene.Revolute(support, rotor, new(new(0f, 1f, 0f), Vertical), new(Vector3.Zero, Vertical), -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(hinge, 4f, 10f, 6f);
        scene.ChildCollider(rotor, GpuShape.Box, new(.42f, .1f, 0f), 0f, new(.02f, .05f, .1f));
        scene.ChildCollider(rotor, GpuShape.Box, new(.58f, .1f, 0f), 0f, new(.02f, .05f, .1f));
        scene.ChildCollider(rotor, GpuShape.Box, new(.5f, .1f, -.07f), 0f, new(.1f, .05f, .02f));
        scene.ChildCollider(rotor, GpuShape.Box, new(.5f, .1f, .07f), 0f, new(.1f, .05f, .02f));
        var rider = scene.Box(new(.5f, 5.091f, 0f), new(.04f), .1f, Grip);
        var bystander = scene.Sphere(new(-.5f, 5.4f, 0f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        Vector3 offset = new(.5f, .25f, 0f), minimum = new(-.1f, -.25f, -.15f), maximum = new(.1f, .25f, .15f);
        var sensor = scene.Residence(rotor, AnyDynamic, offset, minimum, maximum, 1.5f, .1f, ResidenceOccupancy.CentreInVolume);

        var (bystanderLeftOutside, bystanderSwept) = (false, false);
        var end = scene.Admit().Step(240, (_, state) =>
        {
            bystanderLeftOutside |= Pair(state, sensor, bystander).Residence.Phase != ResidencePhase.Outside;
            bystanderSwept |= InVolume(state[rotor], offset, minimum, maximum, state[bystander].Position);
        }, supplied: true);

        Assert.True(bystanderSwept, "setup precondition: the rotating volume passed over the bystander");
        Assert.InRange(MathF.Abs(end[rotor].Angular.Y), 3.5f, 4.5f); // setup precondition: the rotor turns at its 4 rad/s
        Assert.Equal(CaptureLatchPhase.Latched, Pair(end, sensor, rider).Latch.Phase);
        Assert.False(bystanderLeftOutside, "the bystander, 2 m/s relative to the volume, left Outside");
        Assert.Equal(CaptureLatchPhase.Clear, Pair(end, sensor, bystander).Latch.Phase);
    }

    // ---- V3: the occupancy rule -----------------------------------------------------------------------------------------------------

    /// <summary>V3 (story case 2). Two static fixtures carry coincident ±0.1 m volumes (dwell 0.02 s), one declaring
    /// <see cref="ResidenceOccupancy.ShapeOverlap"/> and one <see cref="ResidenceOccupancy.CentreInVolume"/>. (a) A weightless 0.1 m
    /// ball rests with its centre 0.05 m outside the +x face, so its shape overlaps the volume by 0.05 m. (b) A weightless dumbbell (two
    /// 0.05 m spheres 0.4 m apart) has its origin, in the gap, at the volume's centre and both spheres 0.05 m beyond its faces.
    /// Expected: (a) ShapeOverlap Captured, CentreInVolume never leaves Outside; (b) the reverse. Failure: one rule for both
    /// declarations, or centre-in-volume candidates taken from the shape query, which never returns (b)'s body.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShapeOverlapAndCentreInVolumeAnswerDifferentlyOnTheSameScene(bool dumbbell)
    {
        var scene = new LawScene(bench: false);
        Vector3 minimum = new(-.1f), maximum = new(.1f);
        var shapeFrame = scene.StaticBox(new(0f, 5f, -1f), new(.05f));
        var centreFrame = scene.StaticBox(new(0f, 5f, 1f), new(.05f));
        var shape = scene.Residence(shapeFrame, AnyDynamic, new(0f, 0f, 1f), minimum, maximum, 1.5f, .02f, ResidenceOccupancy.ShapeOverlap);
        var centre = scene.Residence(centreFrame, AnyDynamic, new(0f, 0f, -1f), minimum, maximum, 1.5f, .02f,
            ResidenceOccupancy.CentreInVolume);
        GpuBodyId body;
        if (dumbbell)
        {
            body = scene.Sphere(new(0f, 5f, 0f), .05f, .2f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f, new(-.2f, 0f, 0f));
            scene.ChildCollider(body, GpuShape.Sphere, new(.2f, 0f, 0f), .05f);
        }
        else body = scene.Sphere(new(.15f, 5f, 0f), .1f, .2f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);

        var (shapeLeftOutside, centreLeftOutside) = (false, false);
        var end = scene.Admit().Step(12, (_, state) =>
        {
            shapeLeftOutside |= Pair(state, shape, body).Residence.Phase != ResidencePhase.Outside;
            centreLeftOutside |= Pair(state, centre, body).Residence.Phase != ResidencePhase.Outside;
        });

        var (inside, outsideLeft) = dumbbell ? (centre, shapeLeftOutside) : (shape, centreLeftOutside);
        Assert.Equal(ResidencePhase.Qualified, Pair(end, inside, body).Residence.Phase);
        Assert.Equal(CaptureLatchPhase.Latched, Pair(end, inside, body).Latch.Phase);
        Assert.False(outsideLeft, $"the {(dumbbell ? "shape-overlap" : "centre-in-volume")} sensor left Outside");
    }

    // ---- V5: substep endpoints ------------------------------------------------------------------------------------------------------

    /// <summary>V5. At the 60 Hz cadence (eight substeps a tick) a weightless ball crosses a 0.012 m volume at a constant 1.4 m/s (limit
    /// 1.5, dwell 1/1024 s, under one substep). The volume sits between the tick endpoints at 0.0233 m and 0.0467 m and holds four
    /// substep endpoints. Expected: Captured, its event at the second inside substep endpoint (the first that has dwelt), which is not a
    /// tick boundary. Failure: evaluation once per tick never sees the ball inside.</summary>
    [Fact]
    public void ACrossingBetweenTickEndpointsIsCapturedAtItsSubstep()
    {
        const float speed = 1.4f, near = .0295f, far = .0415f;
        const int substepsPerTick = 8;
        var scene = new LawScene(bench: false);
        var ball = scene.Sphere(new(0f, 5f, 0f), .05f, .1f, Grip, new(speed, 0f, 0f), Vector3.Zero, 0f, 0f);
        var frame = scene.StaticBox(new((near + far) / 2f, 5f, -1f), new(.05f));
        var half = (far - near) / 2f;
        var sensor = scene.Residence(frame, new(BodyTargetKind.NamedBody, ball), new(0f, 0f, 1f), new(-half, -.1f, -.1f),
            new(half, .1f, .1f), 1.5f, 1f / 1024f, ResidenceOccupancy.CentreInVolume);

        var step = (double)speed / SubstepsPerSecond;
        var firstInside = (int)Math.Ceiling(near / step);
        var lastInside = (int)Math.Floor(far / step);
        // Setup preconditions: no tick endpoint lies inside, and at least two substep endpoints do.
        Assert.True(lastInside - firstInside >= 1, "at least two substep endpoints lie inside the volume");
        Assert.True(Enumerable.Range(firstInside, lastInside - firstInside + 1).All(k => k % substepsPerTick != 0),
            "no tick endpoint lies inside the volume");

        var end = scene.Admit(SimulationCadence.Hz60).Step(3);
        var latch = Pair(end, sensor, ball).Latch;
        Assert.Equal(CaptureLatchPhase.Latched, latch.Phase);
        Assert.Equal((uint)(firstInside + 1), latch.EventOrdinal);
        Assert.NotEqual(0u, latch.EventOrdinal % substepsPerTick);
    }

    // ---- V6: the level --------------------------------------------------------------------------------------------------------------

    /// <summary>V6. A weightless ball at 1 m/s crosses a 0.4 m volume (dwell 0.11 s), rebounds from a wall (restitution 0.5) and comes
    /// back through it. Expected committed phases, in order: Dwelling, Qualified exactly ⌈0.11 × 480⌉ = 53 substeps after the first
    /// inside endpoint (the declared hold), Outside on the exit, Dwelling and Qualified again on the return, with a later latest
    /// qualification; the latch latches once and keeps the first qualification's time (one <c>Captured</c>). Failure: a sticky
    /// Qualified stays Qualified outside the volume; a re-capture moves the latch or publishes a second <c>Captured</c>.</summary>
    [Fact]
    public void ResidenceFallsWhenTheBodyLeavesAndRequalifiesWithoutASecondCapture()
    {
        const float dwell = .11f, start = -.001f, near = .2f;
        var scene = new LawScene(bench: false);
        var ball = scene.Sphere(new(start, 5f, 0f), .05f, .1f, Bouncy, Vector3.UnitX, Vector3.Zero, 0f, 0f);
        scene.StaticBox(new(1f, 5f, 0f), new(.1f, .5f, .5f), material: Bouncy);
        var frame = scene.StaticBox(new(.4f, 5f, -1f), new(.05f));
        var sensor = scene.Residence(frame, new(BodyTargetKind.NamedBody, ball), new(0f, 0f, 1f), new(-.2f), new(.2f), 1.5f, dwell,
            ResidenceOccupancy.CentreInVolume);

        var phases = new List<ResidencePhase> { ResidencePhase.Outside };
        var latchEdges = 0;
        var latched = false;
        ResidenceRead first = default;
        var end = scene.Admit().Step(360, (_, state) =>
        {
            var pair = Pair(state, sensor, ball);
            if (phases[^1] != pair.Residence.Phase) phases.Add(pair.Residence.Phase);
            if (first.OccurrenceCount == 0 && pair.Residence.OccurrenceCount != 0) first = pair.Residence;
            if (!latched && pair.Latch.Phase == CaptureLatchPhase.Latched) { latched = true; latchEdges++; }
            else if (latched && pair.Latch.Phase != CaptureLatchPhase.Latched) latched = false;
        });

        Assert.Equal([ResidencePhase.Outside, ResidencePhase.Dwelling, ResidencePhase.Qualified, ResidencePhase.Outside,
            ResidencePhase.Dwelling, ResidencePhase.Qualified], phases.Take(6));
        var firstInside = (uint)Math.Ceiling((near - (double)start) * SubstepsPerSecond);
        Assert.Equal(firstInside, first.StartOrdinal);
        Assert.Equal((uint)Math.Ceiling(dwell * SubstepsPerSecond), first.EventOrdinal - first.StartOrdinal);
        var final = Pair(end, sensor, ball);
        Assert.Equal(1, latchEdges);
        Assert.Equal((first.EventOrdinal, first.EventPhase), (final.Latch.EventOrdinal, final.Latch.EventPhase));
        Assert.True(final.Residence.LatestOrdinal > first.EventOrdinal,
            $"latest qualification {final.Residence.LatestOrdinal} is not after the first, {first.EventOrdinal}");
    }

    // ---- V7: a guide on a moving frame ----------------------------------------------------------------------------------------------

    /// <summary>V7. A guide (maximum acceleration 0.8 m/s², region ±2 m, any support height) on a frame and a weightless ball inside it
    /// 1.2 m from its axis moving down at 1 m/s in the world. The guide's centring is saturated beyond 1 m from its axis (its
    /// acceleration is the maximum × r ÷ max(1 m, r)), so the ball sits at 1.2 m rather than the matrix's 0.4 m, where it would get
    /// 0.32 m/s² (latitude recorded in the run log). Moving: the frame descends at 2 m/s on a vertical prismatic drive, so the ball rises
    /// relative to it and is not guided: lateral speed at most 0.02 m/s after 0.1 s (analytic 0). Control, static frame: the ball
    /// descends relative to it and is guided, at least 0.05 m/s (analytic 0.8 × 0.1 = 0.08). Failure: a descent test on the world
    /// velocity guides the moving case to 0.08 m/s.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGuideOnADescendingFrameIgnoresABodyRisingRelativeToIt(bool movingFrame)
    {
        var scene = new LawScene(bench: false);
        GpuBodyId frame;
        if (movingFrame)
        {
            var anchor = scene.StaticBox(new(0f, 10f, -1f), new(.05f));
            frame = scene.Box(new(0f, 5f, 0f), new(.05f), 1f, Grip, velocity: new(0f, -2f, 0f), gravity: 0f);
            var joint = scene.Prismatic(anchor, frame, new(new(0f, -5f, 1f), Quaternion.Identity), ConstraintFrame.Identity, -10f, 10f, 0f,
                0f, ConnectedCollision.Disabled);
            // The drive's command slews from rest at its stopping acceleration (64 m/s², 0.03 s to 2 m/s) while its 10 N effort lets
            // the 1 kg frame lose at most 10 m/s²: the admitted 2 m/s dips to about 1.73 m/s and returns, never below the ball's 1 m/s.
            scene.Drive(joint, -10f, 2f, 64f, 10f, 50f);
        }
        else frame = scene.StaticBox(new(0f, 5f, 0f), new(.05f));
        scene.Guide(frame, new(-2f), new(2f), -16f, 0f, .8f);
        var ball = scene.Sphere(new(1.2f, 5f, 0f), .05f, .1f, Grip, new(0f, -1f, 0f), Vector3.Zero, 0f, 0f);

        var end = scene.Admit().Step(12, supplied: true);
        var lateral = MathF.Sqrt(end[ball].Velocity.X * end[ball].Velocity.X + end[ball].Velocity.Z * end[ball].Velocity.Z);
        if (movingFrame)
        {
            Assert.InRange(end[frame].Velocity.Y, -2.1f, -1.9f); // setup precondition: the frame descends at its 2 m/s
            Assert.True(lateral <= .02f, $"a ball rising relative to its guide's frame was guided to {lateral} m/s");
        }
        else Assert.True(lateral >= .05f, $"a ball descending through a static guide reached only {lateral} m/s");
    }

    // ---- V11: discard, Reset and Load -----------------------------------------------------------------------------------------------

    /// <summary>V11 (residence). A Tennis Ball resting in a Basket is Captured after the basket's dwell. The plain Run is compared tick
    /// by tick with a Run that discards the qualifying tick's candidate before committing it, the same Run after Reset, and a Run of
    /// the construction saved and loaded: every committed residence level (phase and latest qualification), every capture latch and
    /// the <c>Captured</c> events in order are the same. Control: the discarded candidate had captured the ball. Failure: residence
    /// working state that outlives a discard, a Reset or a load (a carried dwell start or qualification) moves the capture or the
    /// level.</summary>
    [Fact]
    public async Task DiscardResetAndLoadLeaveTheSameSensorOccurrences()
    {
        const int ticks = 120;
        var receiver = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("basket"), new(2), 0, 1, 0, 0, 0, 0, 1);
        var bench = TennisBallTests.Scene(receiver, TennisBallTests.Ball(1, 0, 1.1f));

        await using var fresh = await WorkshopIntegrationHarness.Running(bench);
        var plain = await fresh.Advance(ticks);
        var captured = Assert.Single(fresh.Of(SimulationEventKind.Captured));
        var qualifying = (int)captured.Tick;
        Assert.InRange(qualifying, 2, ticks);

        await using (var discarding = await WorkshopIntegrationHarness.Running(bench))
        {
            var reads = await discarding.Advance(qualifying - 1);
            var before = discarding.Committed;
            var staged = await discarding.Device.Advance(before, new(900001UL), TickControlComposition.For(before.Electrical, before.DriveTargets, []));
            Assert.True(Enumerable.Range(0, staged.Read.Captures.Count).Any(i => staged.Read.Captures[i].Target.Value == captured.Other &&
                staged.Read.Captures[i].Phase == CaptureLatchPhase.Latched), "control: the discarded candidate captured the ball");
            discarding.Device.Discard(staged.Sequence);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await discarding.AdvanceOne()).Outcome);
            reads.Add(discarding.Committed);
            reads.AddRange(await discarding.Advance(ticks - qualifying));
            AssertSameOccurrences("a discarded qualifying tick", plain, reads, [captured], discarding.Of(SimulationEventKind.Captured).ToArray());

            var recorded = discarding.Records.Count;
            await discarding.Reset();
            await discarding.Run();
            var replay = await discarding.Advance(ticks);
            AssertSameOccurrences("the replay after Reset", plain, replay, [captured],
                discarding.Records.Skip(recorded).Where(record => record.Kind == SimulationEventKind.Captured).ToArray());
        }

        var restored = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply,
            RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply,
                RuntimeTestServices.Bundle, new WorkshopSavedConstruction(bench, new(9)))).Construction;
        await using var loaded = await WorkshopIntegrationHarness.Running(restored);
        var loadedReads = await loaded.Advance(ticks);
        AssertSameOccurrences("the loaded Run", plain, loadedReads, [captured], loaded.Of(SimulationEventKind.Captured).ToArray());
    }

    private static void AssertSameOccurrences(string phase, List<WorkshopRead> expected, List<WorkshopRead> actual,
        SimulationEventRecord[] expectedCaptures, SimulationEventRecord[] actualCaptures)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (var tick = 0; tick < expected.Count; tick++)
        {
            Assert.True(Levels(expected[tick]).SequenceEqual(Levels(actual[tick])), $"{phase}: tick {tick + 1}'s residence levels differ");
            Assert.True(Latches(expected[tick]).SequenceEqual(Latches(actual[tick])), $"{phase}: tick {tick + 1}'s capture latches differ");
        }
        Assert.Equal(expectedCaptures.Select(Occurrence), actualCaptures.Select(Occurrence));

        static IEnumerable<ResidenceLevelRead> Levels(WorkshopRead read) => Enumerable.Range(0, read.Residences.Count).Select(i => read.Residences[i]);
        static IEnumerable<CaptureLatch> Latches(WorkshopRead read) => Enumerable.Range(0, read.Captures.Count).Select(i => read.Captures[i]);
        static (ulong, uint, float, ulong, ulong) Occurrence(SimulationEventRecord record) =>
            (record.Tick, record.Ordinal, record.Phase, record.Source.Value, record.Other);
    }

    // ---- V12: admission -------------------------------------------------------------------------------------------------------------

    public enum SensorAdmission
    {
        LimitAtTheFloor, LimitBelowTheFloor, UndefinedOccupancy, UndefinedOccupancyInTheWorld, DynamicResidenceFrame, DynamicGuideFrame,
        FrameEqualToTarget, SavedMarginBelowTheFloor, SavedSpeedBelowTheFloor
    }

    /// <summary>V12 (story case 4; residence, guide and assistance). Admitted: a speed limit at the 1.125 m/s floor; a dynamic frame for a
    /// residence sensor and for a guide. Refused with their typed reasons: a limit of 1.12 m/s; an undefined occupancy value in the
    /// declaration and in the admitted world's sensor record; a frame equal to its target; a hand-made save whose assistance knot
    /// carries a capture margin of 0.015 m or a capture speed of 1.12 m/s (below the 1/64 m and 1.125 m/s floors). The bundle's margin
    /// and limit floors are in <c>BundleValidatorTests</c>. Failure: a floor not applied at a source, or a refusal kept for dynamic
    /// frames.</summary>
    [Theory]
    [InlineData(SensorAdmission.LimitAtTheFloor)]
    [InlineData(SensorAdmission.LimitBelowTheFloor)]
    [InlineData(SensorAdmission.UndefinedOccupancy)]
    [InlineData(SensorAdmission.UndefinedOccupancyInTheWorld)]
    [InlineData(SensorAdmission.DynamicResidenceFrame)]
    [InlineData(SensorAdmission.DynamicGuideFrame)]
    [InlineData(SensorAdmission.FrameEqualToTarget)]
    [InlineData(SensorAdmission.SavedMarginBelowTheFloor)]
    [InlineData(SensorAdmission.SavedSpeedBelowTheFloor)]
    public void SensorAdmissionAcceptsItsFloorsAndAnyFrameAndRefusesTheRest(SensorAdmission admission)
    {
        if (admission is SensorAdmission.SavedMarginBelowTheFloor or SensorAdmission.SavedSpeedBelowTheFloor)
        {
            var construction = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new PuzzleId("first_principles"),
                new(2), WorkshopCadenceSettings.Default(), new(1), new(.45f));
            var profile = construction.Puzzle.TargetAssistance;
            Assert.Equal(new WorkshopSavedConstruction(construction, new(3)), WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands,
                RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, SaveFixture.Forged(construction, 3)));
            var changed = admission == SensorAdmission.SavedMarginBelowTheFloor
                ? profile with { Balanced = profile.Balanced with { CaptureMargin = new(.015f) } }
                : profile with { Balanced = profile.Balanced with { CaptureSpeed = new(1.12f) } };
            var save = SaveFixture.Forged(construction with { Puzzle = construction.Puzzle with { TargetAssistance = changed } }, 3);
            SaveFixture.Refused(WorkshopSaveRejection.OutOfRange, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands,
                RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, save));
            return;
        }

        var scene = new LawScene(bench: false);
        var anchor = scene.StaticBox(new(0f, 5f, -1f), new(.05f));
        var dynamicFrame = scene.Box(new(0f, 5f, 0f), new(.1f), 1f, Grip, gravity: 0f);
        var target = scene.Sphere(new(0f, 6f, 0f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var named = new BodyTargetSet(BodyTargetKind.NamedBody, target);
        void Residence(GpuBodyId frame, BodyTargetSet targets, float limit, ResidenceOccupancy occupancy) =>
            scene.Residence(frame, targets, Vector3.Zero, new(-.5f), new(.5f), limit, .1f, occupancy);
        switch (admission)
        {
            case SensorAdmission.LimitAtTheFloor:
                Residence(anchor, named, CaptureAdmission.SpeedLimitFloor, ResidenceOccupancy.CentreInVolume);
                Assert.Equal(CaptureAdmission.SpeedLimitFloor, Assert.Single(scene.Admit().Scene.Sensors.ToArray()).SpeedLimit.Value);
                return;
            case SensorAdmission.LimitBelowTheFloor:
                Residence(anchor, named, 1.12f, ResidenceOccupancy.CentreInVolume);
                Assert.Equal(AdmissionRefusal.CaptureSpeedLimitBelowFloor, Assert.Throws<AdmissionRefusedException>(() => scene.Admit()).Reason);
                return;
            case SensorAdmission.UndefinedOccupancy:
                Residence(anchor, named, 1.5f, (ResidenceOccupancy)3);
                Assert.Equal(AdmissionRefusal.UndefinedResidenceOccupancy, Assert.Throws<AdmissionRefusedException>(() => scene.Admit()).Reason);
                return;
            case SensorAdmission.UndefinedOccupancyInTheWorld:
            {
                Residence(anchor, named, 1.5f, ResidenceOccupancy.ShapeOverlap);
                var bytes = scene.Admit().Admitted;
                PhysicsGpuAbi.ValidateCandidate(bytes, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
                var forged = (byte[])bytes.Clone();
                BinaryPrimitives.WriteUInt32LittleEndian(
                    forged.AsSpan(PhysicsGpuAbi.Layout(forged).SensorOffset(0) + PhysicsGpuAbi.SensorOccupancyOffset), 3u);
                var refused = Assert.ThrowsAny<ArgumentException>(() =>
                    PhysicsGpuAbi.ValidateCandidate(forged, forged, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
                Assert.Equal(AdmissionRefusal.UndefinedResidenceOccupancy, Assert.IsType<AdmissionRefusedException>(refused).Reason);
                return;
            }
            case SensorAdmission.DynamicResidenceFrame:
                Residence(dynamicFrame, named, 1.5f, ResidenceOccupancy.ShapeOverlap);
                Assert.Equal(dynamicFrame, Assert.Single(scene.Admit().Scene.Sensors.ToArray()).Frame);
                return;
            case SensorAdmission.DynamicGuideFrame:
                scene.Guide(dynamicFrame, new(-.5f), new(.5f), -1f, 0f, 1f);
                Assert.Equal(dynamicFrame, Assert.Single(scene.Admit().Scene.Guides.ToArray()).Frame);
                return;
            case SensorAdmission.FrameEqualToTarget:
                Residence(target, named, 1.5f, ResidenceOccupancy.CentreInVolume);
                Assert.ThrowsAny<ArgumentException>(() => scene.Admit());
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(admission), admission, "Undefined admission case.");
        }
    }

    // ---- V13: no scan ---------------------------------------------------------------------------------------------------------------

    /// <summary>V13 (residence; Performance). R4's capability fixture with 1 and then 4 residence sensors and 8 and then 64 bodies
    /// beside every volume and outside every cull box: the residence stage's query visits per tick are the same at 8 and 64. Positive
    /// control: one body inside the first sensor's volume raises them (its one collider). Failure: a stage that tests every dynamic
    /// body (the deleted all-bodies loop) visits 56 more bodies at 64.</summary>
    [Fact]
    public void SensorWorkIgnoresBodiesOutsideItsVolume()
    {
        foreach (var instances in (int[])[1, 4])
        {
            var few = Visits(RowKernelPerformanceFixtures.CapabilityVolumes(instances, 8, false));
            var many = Visits(RowKernelPerformanceFixtures.CapabilityVolumes(instances, 64, false));
            var inside = Visits(RowKernelPerformanceFixtures.CapabilityVolumes(instances, 64, true));
            Assert.True(few > 0, $"{instances} instance(s): the residence stage made no box query");
            Assert.Equal(few, many);
            Assert.True(inside > many, $"{instances} instance(s): residence visits {inside} with a body inside, {many} without");
        }

        static long Visits(FixtureScene fixture)
        {
            var visits = 0L;
            SpatialQueryTests.StepFixture(fixture.Physics, 10, (_, diagnostics, _) => visits = diagnostics.Visits(QueryUser.Residence));
            return visits;
        }
    }

    // ---- AC5: the replaced paths are gone (architecture guard) ----------------------------------------------------------------------

    private static readonly Regex StaticFrameRefusal = new(@"""(Residence|Guide)[^""]*\bstatic\b[^""]*""", RegexOptions.CultureInvariant);
    private static readonly Regex StaticFrameReader = new(@"\bReadStaticSpatialFrame\b", RegexOptions.CultureInvariant);
    private static readonly Regex WorldSpeedResidence = new(@"targetBody\.LinearVelocity\.Length\(\)", RegexOptions.CultureInvariant);

    /// <summary>Architecture guard (AC5, G1 part): no production C# source (the simulation, the engine's GPU layer, the abstractions and
    /// the bundle) keeps a static-frame refusal for a residence sensor or guide, the static spatial-frame reader or the world-speed
    /// residence test. Positive controls: each pattern matches its replaced form.</summary>
    [Fact]
    public void SensorsRunInsideTheTick()
    {
        var root = twodog.Engine.ResolveProjectDir();
        var production = CSharpStaticGateTests.RepositoryFiles().Where(path => path.EndsWith(".cs", StringComparison.Ordinal) &&
            (path.StartsWith("CuriousContraptions.Simulation/", StringComparison.Ordinal) || path.StartsWith("engine/", StringComparison.Ordinal) ||
             path.StartsWith("CuriousContraptions.Abstractions/", StringComparison.Ordinal) ||
             path.StartsWith("CuriousContraptions.Bundle/", StringComparison.Ordinal))).ToList();
        Assert.Contains("CuriousContraptions.Simulation/WorkshopPhysicsEngine.Sensors.cs", production);
        foreach (var path in production)
        {
            var text = File.ReadAllText(Path.Combine(root, path));
            Assert.False(StaticFrameRefusal.IsMatch(text), $"{path} keeps a static-frame refusal for a sensor or guide");
            Assert.False(StaticFrameReader.IsMatch(text), $"{path} keeps the static spatial-frame reader");
            Assert.False(WorldSpeedResidence.IsMatch(text), $"{path} keeps the world-speed residence test");
        }

        Assert.Matches(StaticFrameRefusal, "throw new ArgumentException(\"Residence requires an admitted static frame and dynamic target.\");");
        Assert.Matches(StaticFrameRefusal, "\"Guide requires an admitted static frame and unique admitted target policy.\"");
        Assert.Matches(StaticFrameReader, "var frame = ReadStaticSpatialFrame(layout, source, offset);");
        Assert.Matches(WorldSpeedResidence, "if (targetBody.LinearVelocity.Length() > speedLimit) continue;");
    }
}
