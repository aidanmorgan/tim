using System.Buffers.Binary;
using System.Numerics;
using System.Text.RegularExpressions;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CapabilityPassageSensorDeclarationRecord = CuriousContraptions.Wire.CapabilityPassageSensorDeclarationRecord;
using CapabilityPassageSensorDeclarationRecordVerify = CuriousContraptions.Wire.CapabilityPassageSensorDeclarationRecordVerify;
using FlatBufferBuilder = Google.FlatBuffers.FlatBufferBuilder;
using WireRootIdentifier = CuriousContraptions.Wire.WireRootIdentifier;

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

        var (riderOccurrences, bystanderLeftOutside, bystanderSwept, bystanderAsleepWhenSwept) = (0u, false, false, false);
        int? bystanderCapturedAt = null;
        var bystanderAsleepAfterCapture = false;
        var end = world.Step(480, (tick, state) =>
        {
            riderOccurrences += Pair(state, sensor, rider).Residence.OccurrenceCount;
            bystanderLeftOutside |= Pair(state, sensor, bystander).Residence.Phase != ResidencePhase.Outside;
            if (!bystanderSwept && InVolume(state[tray], offset, minimum, maximum, state[bystander].Position))
                (bystanderSwept, bystanderAsleepWhenSwept) = (true, state.Asleep(bystander));
            if (Pair(state, sensor, bystander).Residence.OccurrenceCount != 0) bystanderCapturedAt ??= tick;
            if (tick == bystanderCapturedAt + 1) bystanderAsleepAfterCapture = state.Asleep(bystander);
        }, supplied: true);

        // Setup preconditions: the moving tray's volume passed over the bystander, asleep by then (D19), and the held one never
        // reached it.
        Assert.Equal(driveSpeed > 0f, bystanderSwept);
        Assert.Equal(driveSpeed > 0f, bystanderAsleepWhenSwept);
        // D19: a Captured wakes nothing; the sleeping bystander captured at 1.4 m/s is still asleep on the tick after.
        Assert.Equal(bystanderCaptured, bystanderAsleepAfterCapture);
        Assert.Equal(1u, riderOccurrences);
        Assert.Equal(CaptureLatchPhase.Latched, Pair(end, sensor, rider).Latch.Phase);
        Assert.Equal(bystanderCaptured, Pair(end, sensor, bystander).Latch.Phase == CaptureLatchPhase.Latched);
        if (!bystanderCaptured) Assert.False(bystanderLeftOutside, $"the bystander left Outside at drive speed {driveSpeed} m/s");
    }

    // ---- D5: relative velocity at the centre of mass --------------------------------------------------------------------------------

    /// <summary>D5 (ruling 7.3 as revised 21 December 2026). A weightless 1 kg frame turns on a continuous hinge, driven to 10 rad/s
    /// (20 N·m, so it passes 5 rad/s within about 0.05 s), and carries a weightless 0.1 kg rider held 1 m off the hinge by a prismatic
    /// joint limited to ±1 mm, the rider's centre of mass declared 0.25 m from its origin. A named-target centre-in-volume sensor around the
    /// rider has a 1.25 m/s limit and a 1 s dwell. Expected: the rider, moving rigidly with the frame, reads a relative speed near 0, so
    /// it dwells unbroken from the start and is Captured once, at 10 rad/s within 10 %. Failure: the frame's velocity taken at the
    /// rider's origin while the rider's velocity is its centre of mass's reads ω × 0.25 m = 2.5 m/s, twice the limit, from about
    /// 0.05 s on, so the rider drops to Outside before its dwell and is never Captured.</summary>
    [Fact]
    public void ARiderCarriedRigidlyByASpinningFrameReadsNoRelativeSpeed()
    {
        const float spin = 10f;
        var scene = new LawScene(bench: false);
        var anchor = scene.StaticBox(new(0f, 5f, 0f), new(.05f));
        var frame = scene.Box(new(0f, 5f, 0f), new(.1f), 1f, Grip, gravity: 0f);
        var hinge = scene.Revolute(anchor, frame, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(hinge, spin, 20f, spin);
        var rider = scene.Box(new(1f, 5f, 0f), new(.05f), .1f, Grip, gravity: 0f);
        scene.DeclareMassFrame(rider, new(1e-3f), new(.25f, 0f, 0f));
        scene.Prismatic(frame, rider, new(new(1f, 0f, 0f), AlongX), new(Vector3.Zero, AlongX), -.001f, .001f, 0f, 0f,
            ConnectedCollision.Disabled);
        var sensor = scene.Residence(frame, new(BodyTargetKind.NamedBody, rider), new(1f, 0f, 0f), new(-.4f), new(.4f), 1.25f, 1f,
            ResidenceOccupancy.CentreInVolume);
        var world = scene.Admit();

        var (dwelt, broken, occurrences, spinAtCapture, farthest) = (false, false, 0u, 0f, 0f);
        world.Step(2 * world.TicksPerSecond, (_, state) =>
        {
            var phase = Pair(state, sensor, rider).Residence.Phase;
            broken |= dwelt && phase == ResidencePhase.Outside;
            dwelt |= phase != ResidencePhase.Outside;
            var occurred = Pair(state, sensor, rider).Residence.OccurrenceCount;
            if (occurred != 0) spinAtCapture = state[frame].Angular.Z;
            occurrences += occurred;
            farthest = MathF.Max(farthest, MathF.Abs(Vector3.Distance(state[rider].Position, state[frame].Position) - 1f));
        }, supplied: true);

        Assert.True(farthest < .01f, $"setup precondition: the rider stayed 1 m off the hinge (moved {farthest} m)");
        Assert.False(broken, "the rigidly carried rider was judged over the limit after it began to dwell");
        Assert.Equal(1u, occurrences);
        Assert.InRange(spinAtCapture, .9f * spin, 1.1f * spin); // the capture came while the frame turned at its drive speed
    }

    // ---- V1b: a frame is never its own sensor's target ------------------------------------------------------------------------------

    /// <summary>V1b (ruling 1, change log 7.1). A weightless 2 kg dynamic tray carries an every-dynamic-body centre-in-volume sensor
    /// (dwell 0.05 s, limit 1.5 m/s) whose ±0.4 m box holds the tray's own centre and a weightless 0.05 m ball at rest 0.2 m above it,
    /// clear of the tray. Expected: the ball is Captured and the tray's pair never leaves Outside. Failure: a frame admitted as its own
    /// target captures the tray, which is always inside its volume at relative speed 0.</summary>
    [Fact]
    public void ASensorOnADynamicTrayIgnoresItsTrayAndDetectsABallInside()
    {
        var scene = new LawScene(bench: false);
        var tray = scene.Box(new(0f, 5f, 0f), new(.3f, .05f, .3f), 2f, Grip, gravity: 0f);
        var ball = scene.Sphere(new(0f, 5.2f, 0f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var sensor = scene.Residence(tray, AnyDynamic, Vector3.Zero, new(-.4f), new(.4f), 1.5f, .05f, ResidenceOccupancy.CentreInVolume);

        var trayLeftOutside = false;
        var end = scene.Admit().Step(30, (_, state) =>
            trayLeftOutside |= Pair(state, sensor, tray).Residence.Phase != ResidencePhase.Outside);

        Assert.Equal(CaptureLatchPhase.Latched, Pair(end, sensor, ball).Latch.Phase);
        Assert.False(trayLeftOutside, "the sensor's own tray left Outside");
        Assert.Equal(CaptureLatchPhase.Clear, Pair(end, sensor, tray).Latch.Phase);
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
        scene.ChildCollider(rotor, ColliderShapeKind.Box, new(.42f, .1f, 0f), 0f, new(.02f, .05f, .1f));
        scene.ChildCollider(rotor, ColliderShapeKind.Box, new(.58f, .1f, 0f), 0f, new(.02f, .05f, .1f));
        scene.ChildCollider(rotor, ColliderShapeKind.Box, new(.5f, .1f, -.07f), 0f, new(.1f, .05f, .02f));
        scene.ChildCollider(rotor, ColliderShapeKind.Box, new(.5f, .1f, .07f), 0f, new(.1f, .05f, .02f));
        var rider = scene.Box(new(.5f, 5.091f, 0f), new(.04f), .1f, Grip);
        var bystander = scene.Sphere(new(-.5f, 5.4f, 0f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        Vector3 offset = new(.5f, .25f, 0f), minimum = new(-.1f, -.25f, -.15f), maximum = new(.1f, .25f, .15f);
        var sensor = scene.Residence(rotor, AnyDynamic, offset, minimum, maximum, 1.5f, .1f, ResidenceOccupancy.CentreInVolume);

        var (bystanderLeftOutside, bystanderSwept, bystanderAsleepWhenSwept) = (false, false, false);
        var end = scene.Admit().Step(240, (_, state) =>
        {
            bystanderLeftOutside |= Pair(state, sensor, bystander).Residence.Phase != ResidencePhase.Outside;
            if (!bystanderSwept && InVolume(state[rotor], offset, minimum, maximum, state[bystander].Position))
                (bystanderSwept, bystanderAsleepWhenSwept) = (true, state.Asleep(bystander));
        }, supplied: true);

        Assert.True(bystanderSwept, "setup precondition: the rotating volume passed over the bystander");
        Assert.True(bystanderAsleepWhenSwept, "setup precondition (D19): the bystander is asleep when the volume reaches it");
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
            scene.ChildCollider(body, ColliderShapeKind.Sphere, new(.2f, 0f, 0f), .05f);
        }
        else body = scene.Sphere(new(.15f, 5f, 0f), .1f, .2f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);

        var (shapeLeftOutside, centreLeftOutside) = (false, false);
        var end = scene.Admit().Step(120, (_, state) =>
        {
            shapeLeftOutside |= Pair(state, shape, body).Residence.Phase != ResidencePhase.Outside;
            centreLeftOutside |= Pair(state, centre, body).Residence.Phase != ResidencePhase.Outside;
        });

        Assert.True(end.Asleep(body), "setup precondition (D19): the resting body is asleep while the sensors evaluate it");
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
        const float near = .2f;
        var (scene, ball, sensor) = ReboundFixture();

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
        var firstInside = (uint)Math.Ceiling((near - (double)ReboundStart) * SubstepsPerSecond);
        Assert.Equal(firstInside, first.StartOrdinal);
        Assert.Equal((uint)Math.Ceiling(ReboundDwell * SubstepsPerSecond), first.EventOrdinal - first.StartOrdinal);
        var final = Pair(end, sensor, ball);
        Assert.Equal(1, latchEdges);
        Assert.Equal((first.EventOrdinal, first.EventPhase), (final.Latch.EventOrdinal, final.Latch.EventPhase));
        Assert.True(final.Residence.LatestOrdinal > first.EventOrdinal,
            $"latest qualification {final.Residence.LatestOrdinal} is not after the first, {first.EventOrdinal}");
    }

    private const float ReboundStart = -.001f, ReboundDwell = .11f;

    /// <summary>V6's scene: a weightless ball at 1 m/s through a 0.4 m <c>CentreInVolume</c> volume (dwell 0.11 s, limit 1.5 m/s) on a
    /// static frame, towards a wall (restitution 0.5 with the ball's) that sends it back through.</summary>
    private static (LawScene Scene, GpuBodyId Ball, GpuSensorId Sensor) ReboundFixture()
    {
        var scene = new LawScene(bench: false);
        var ball = scene.Sphere(new(ReboundStart, 5f, 0f), .05f, .1f, Bouncy, Vector3.UnitX, Vector3.Zero, 0f, 0f);
        scene.StaticBox(new(1f, 5f, 0f), new(.1f, .5f, .5f), material: Bouncy);
        var frame = scene.StaticBox(new(.4f, 5f, -1f), new(.05f));
        var sensor = scene.Residence(frame, new(BodyTargetKind.NamedBody, ball), new(0f, 0f, 1f), new(-.2f), new(.2f), 1.5f, ReboundDwell,
            ResidenceOccupancy.CentreInVolume);
        return (scene, ball, sensor);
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

    // ---- V16–V18: sensors and guides under sleep (G3) -------------------------------------------------------------------------------

    /// <summary>V16 (D19). V1's 2 kg weightless tray and box rider, its drive (target 6 m, 0.5 m/s) unsupplied for the first 5 s, so
    /// the tray rests free along its slide and tray and rider fall asleep with the rider inside the tray's centre-in-volume sensor
    /// (dwell 0.35 s, limit 1.5 m/s). At 5 s the supply opens and the drive carries the tray at 0.5 m/s. Expected: from the tick the
    /// pair sleeps the rider stays Qualified, asleep and then carried (relative speed about 0), with one Captured over the Run.
    /// Control: a weightless ball resting 1.5 m beside the tray never leaves Outside. Failure: an awake-only sensor filter drops the
    /// sleeping rider to Outside (a second entry and Captured follow when it wakes); a world-speed rule is not involved (0.5 &lt; 1.5).
    /// </summary>
    [Fact]
    public void ARiderOnASleepingFrameStaysQualifiedAndIsCarriedAfterTheFrameWakes()
    {
        var scene = new LawScene(bench: false);
        var anchor = scene.StaticBox(new(0f, 5f, -1f), new(.05f));
        var tray = scene.Box(new(0f, 5f, 0f), new(.3f, .05f, .3f), 2f, Grip, gravity: 0f);
        var joint = scene.Prismatic(anchor, tray, new(new(0f, 0f, 1f), AlongX), new(Vector3.Zero, AlongX), -1f, 10f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, 6f, .5f, 8f, 8f, 50f);
        var rider = scene.Box(new(0f, 5.101f, 0f), new(.05f), .1f, Grip);
        var outsider = scene.Sphere(new(0f, 5.1f, 1.5f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var sensor = scene.Residence(tray, AnyDynamic, new(0f, .1f, 0f), new(-.4f, -.2f, -.35f), new(.4f, .2f, .35f), 1.5f, .35f,
            ResidenceOccupancy.CentreInVolume);
        var world = scene.Admit();
        var opens = 5 * world.TicksPerSecond;

        var (occurrences, outsiderLeftOutside, asleepAtOpen) = (0u, false, false);
        int? slept = null;
        var leftQualified = new List<int>();
        var end = world.Step(7 * world.TicksPerSecond, (tick, state) =>
        {
            var pair = Pair(state, sensor, rider);
            occurrences += pair.Residence.OccurrenceCount;
            outsiderLeftOutside |= Pair(state, sensor, outsider).Residence.Phase != ResidencePhase.Outside;
            if (state.Asleep(tray) && state.Asleep(rider)) slept ??= tick;
            if (slept is not null && pair.Residence.Phase != ResidencePhase.Qualified) leftQualified.Add(tick);
            if (tick == opens) asleepAtOpen = state.Asleep(tray) && state.Asleep(rider);
        }, edit: (tick, _, inputs) => tick > opens ? world.Inputs(world.Admitted, world.Held(true)) : inputs);

        Assert.True(asleepAtOpen, "setup precondition: tray and rider are asleep when the drive's supply opens");
        Assert.InRange(end[tray].Velocity.X, .4f, .6f); // setup precondition: the woken drive carries the tray at its 0.5 m/s
        Assert.Empty(leftQualified);
        Assert.Equal(1u, occurrences);
        Assert.Equal(CaptureLatchPhase.Latched, Pair(end, sensor, rider).Latch.Phase);
        Assert.False(outsiderLeftOutside, "the ball beside the tray left Outside");
    }

    /// <summary>V17 (D20). A weightless 0.05 m ball rests 0.5 m above a weightless 1 kg carriage, on the axis of the carriage's guide
    /// (maximum acceleration 0.8 m/s²), with no contact between them. The carriage's prismatic drive along +x (target 0.2 m, 0.5 m/s)
    /// is unsupplied for 1 s, so ball and carriage fall asleep. Moving: the supply opens at 1 s, which wakes the carriage's island, and
    /// the carriage translates 0.2 m and stops; the guide's acceleration on the now off-axis ball changes from zero, and the load
    /// comparison wakes the ball strictly after the carriage, within 0.1 s of the supply opening (the carriage's first 1.5 mm put the
    /// guide's load past the comparison's threshold 2⁻¹³ · (|F₀| + m · g_ref), with F₀ = 0, in a few ticks). Guides are not rows, so
    /// ball and carriage never share an island and the later wake is the load comparison's. 2 s after the supply opens the ball has
    /// moved toward the new axis by at least 0.1 m, half the new axis's 0.2 m offset (the gap to the 0 m defect).
    /// Control: the supply stays off, the guide delivers zero on the axis every substep, and the ball stays asleep from its first
    /// asleep tick to 5 s. Failure: no guide wake, so the sleeping ball holds still off-axis (0 m); a wake shared with the carriage
    /// (same tick) is island membership, not the load comparison; a wake on an unchanged load keeps the control ball awake.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGuideWhoseFrameMovesWakesASleepingBallAndCentresIt(bool moves)
    {
        var scene = new LawScene(bench: false);
        var anchor = scene.StaticBox(new(0f, 5f, -1f), new(.05f));
        var carriage = scene.Box(new(0f, 5f, 0f), new(.05f), 1f, Grip, gravity: 0f);
        var joint = scene.Prismatic(anchor, carriage, new(new(0f, 0f, 1f), AlongX), new(Vector3.Zero, AlongX), -1f, 1f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, .2f, .5f, 8f, 8f, 50f);
        scene.Guide(carriage, new(-2f), new(2f), -16f, 0f, .8f);
        var ball = scene.Sphere(new(0f, 5.5f, 0f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;

        var asleepAtStart = false;
        int? slept = null, woke = null, carriageWoke = null;
        var end = world.Step(moves ? 3 * tps : 5 * tps, (tick, state) =>
        {
            if (state.Asleep(ball)) slept ??= tick;
            else if (slept is not null) woke ??= tick;
            if (tick > tps && !state.Asleep(carriage)) carriageWoke ??= tick;
            if (tick == tps) asleepAtStart = state.Asleep(ball) && state.Asleep(carriage);
        }, edit: (tick, _, inputs) => moves && tick > tps ? world.Inputs(world.Admitted, world.Held(true)) : inputs);

        Assert.True(asleepAtStart, "setup precondition: ball and carriage are asleep at 1 s");
        if (!moves)
        {
            Assert.Null(woke);
            return;
        }
        Assert.InRange(end[carriage].Position.X, .15f, .25f); // setup precondition: the carriage translated its 0.2 m
        Assert.NotNull(woke);
        Assert.NotNull(carriageWoke); // setup precondition: the opened supply woke the carriage
        Assert.True(woke > carriageWoke, $"the ball woke at tick {woke}, not after the carriage (tick {carriageWoke})");
        Assert.InRange(woke.Value, tps + 1, tps + tps / 10);
        Assert.True(end[ball].Position.X >= .1f, $"the guided ball moved only {end[ball].Position.X} m toward the new axis");
    }

    /// <summary>V18 (D19). V9's scene with the drive's supply off for the first second: the tray, its rider and the weightless ball
    /// on the aperture's axis rest and fall asleep; the supply then opens and the aperture sweeps the sleeping ball at 2 m/s.
    /// Expected: one Passage naming the ball at 2 m/s within 5 %, and the ball asleep on the crossing tick and the tick after (the
    /// sensor wakes nothing). Failure: a sleep-gated passage stage publishes nothing; a sensor-issued wake wakes the ball.</summary>
    [Fact]
    public void APassageFrameCountsASleepingBodyWithoutWakingIt()
    {
        var scene = new LawScene(bench: false);
        var anchor = scene.StaticBox(new(0f, 5f, -1f), new(.05f));
        var tray = scene.Box(new(0f, 5f, 0f), new(.3f, .05f, .3f), 2f, Grip, gravity: 0f);
        var joint = scene.Prismatic(anchor, tray, new(new(0f, 0f, 1f), AlongX), new(Vector3.Zero, AlongX), -1f, 10f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, 6f, 2f, 8f, 8f, 50f);
        scene.Box(new(.2f, 5.101f, 0f), new(.05f), .1f, Grip);
        var ball = scene.Sphere(new(1.5f, 5.3f, 0f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var aperture = scene.Passage(tray, new(0f, .3f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI), .2f, .05f, 1f);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;

        var fired = new List<PassageSensorRead>();
        var asleepAtOpen = false;
        int? crossed = null;
        var asleepAround = new List<bool>();
        world.Step(tps + 180, (tick, state) =>
        {
            if (tick == tps) asleepAtOpen = state.Asleep(ball) && state.Asleep(tray);
            if (state.Interactions.Passages.Fired.Length != 0) crossed ??= tick;
            if (crossed is { } at && tick <= at + 1) asleepAround.Add(state.Asleep(ball));
            fired.AddRange(state.Interactions.Passages.Fired);
        }, edit: (tick, _, inputs) => tick > tps ? world.Inputs(world.Admitted, world.Held(true)) : inputs);

        Assert.True(asleepAtOpen, "setup precondition: the ball and the tray are asleep when the drive's supply opens");
        var pass = Assert.Single(fired);
        Assert.Equal((aperture, ball, tray), (pass.Id, pass.Body, pass.Frame));
        Assert.InRange(pass.Speed.Value, 1.9f, 2.1f);
        Assert.Equal([true, true], asleepAround);
    }

    // ---- V8–V10: passage apertures (G2) ---------------------------------------------------------------------------------------------

    private static readonly PartId PassageFixturePart = new("passage_fixture");

    /// <summary>A package-free passage fixture: the Ball detector's baked entry re-identified, its aperture's minimum crossing speed
    /// replaced by <paramref name="minimum"/>, with one Real parameter <c>minimum</c> (m/s, 0 to 10, default 1) for a binding.</summary>
    private static BundleEntry PassageFixture(MechanicalValue minimum, float lowest = 0f, float highest = 10f)
    {
        var source = TestBundle.Entry(new PartId("ball_detector"));
        var signal = source.Signal!;
        return source with
        {
            Metadata = source.Metadata with
            {
                Id = PassageFixturePart.Value,
                Parameters = [new("minimum", "Minimum", ParameterUnit.MetrePerSecond, ParameterKind.Real, lowest, highest, 1f, [])]
            },
            Signal = signal with
            {
                Nodes = [.. signal.Nodes.Select(node => node is SignalPassageDescriptor passage ? passage with { MinimumCrossingSpeed = minimum } : node)]
            }
        };
    }

    /// <summary>V8 (story case 3; EL-109). Two passage fixtures: minimum crossing speed 1.0 m/s as a constant, and bound to the
    /// fixture's Real parameter, placed at 2.5 m/s (its default is 1). A weightless Basketball crosses each along the axis at 0.9× and
    /// 1.1× its minimum. Expected: only 1.1× publishes a Passage, at the crossing speed within 5 % (a speed timed per tick instead of
    /// per substep is 8× off); at 0.9× nothing, and the pair is still Armed with no pass once the ball is past the plane. Failure: the
    /// minimum ignored (0.9× counts), or the binding read from the parameter's default (the bound 0.9× crossing, 2.25 m/s, counts
    /// against 1 m/s). Minimum 0 counting every forward crossing is the Ball detector's rows.</summary>
    [Theory]
    [InlineData(false, .9f)]
    [InlineData(false, 1.1f)]
    [InlineData(true, .9f)]
    [InlineData(true, 1.1f)]
    public void APassageBelowItsMinimumCrossingSpeedPublishesNothing(bool bound, float fraction)
    {
        var minimum = bound ? 2.5f : 1f;
        var entry = PassageFixture(bound ? MechanicalValue.FromParameter("minimum") : MechanicalValue.Fixed(1f));
        Assert.Empty(BundleValidator.Validate([new(PassageFixturePart.Value, entry)]));
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(PassageFixturePart, entry.Ports)]));
        var fixture = WorkshopInput.Generic(RuntimeTestServices.Bundle, PassageFixturePart, new(10), 0, 3, 0, 0, 0, 0, 1,
            bound ? new InstanceParameterCollection([new(new ParameterId("minimum"), minimum)]) : null);
        var ballId = new GpuBodyId(2);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), ballId, -1, 3, 0, 0, 0, 0, 1);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new WorkshopInstances(ball, fixture)), new(1, 2));
        var aperture = Assert.Single(scene.PassageSensors.ToArray());
        var speed = fraction * minimum;

        var fired = new List<PassageSensorRead>();
        var armedPast = false;
        var end = PassageWorlds.Launched(scene, ballId, new(-1f, 3f, 0f), new(speed, 0f, 0f)).Step(
            (int)MathF.Ceiling(1.5f / speed * 120f), (_, state) =>
            {
                fired.AddRange(state.Interactions.Passages.Fired);
                armedPast |= state[ballId].Position.X > 0f &&
                    state.Interactions.Passages.States.TryGetValue(new(aperture.Id, ballId), out var pair) &&
                    pair is { Phase: PassageSensorPhase.Armed, PassedCount: 0 };
            });

        Assert.True(end[ballId].Position.X > .4f, "setup precondition: the ball ran through the plane");
        if (fraction < 1f)
        {
            Assert.Empty(fired);
            Assert.True(armedPast, "the pair was not Armed with no pass once the ball was past the plane");
        }
        else Assert.InRange(Assert.Single(fired).Speed.Value, speed * .95f, speed * 1.05f);
    }

    /// <summary>V9. A weightless 2 kg tray on a prismatic drive along +x (target 6 m, 2 m/s, 8 N effort: about 4 m/s² to cruise, within
    /// 0.5 m) carries a passage aperture (radius 0.2 m, rearm 0.05 m, minimum 1 m/s) 0.3 m above its centre facing back along −x, and a
    /// box rider resting on it by friction 0.2 m upstream of the aperture. A weightless 0.05 m ball rests in the world on the
    /// aperture's axis 1.5 m ahead, clear of the tray and the rider. Expected: one Passage, naming the ball, at the 2 m/s relative speed
    /// within 5 %; the rider, at rest relative to the aperture, never crosses. Failure: a world-speed measure reads the resting ball at
    /// 0 m/s and publishes nothing.</summary>
    [Fact]
    public void AMovingPassageFrameCountsTheCrossingAtItsRelativeSpeed()
    {
        var scene = new LawScene(bench: false);
        var anchor = scene.StaticBox(new(0f, 5f, -1f), new(.05f));
        var tray = scene.Box(new(0f, 5f, 0f), new(.3f, .05f, .3f), 2f, Grip, gravity: 0f);
        var joint = scene.Prismatic(anchor, tray, new(new(0f, 0f, 1f), AlongX), new(Vector3.Zero, AlongX), -1f, 10f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, 6f, 2f, 8f, 8f, 50f);
        var rider = scene.Box(new(.2f, 5.101f, 0f), new(.05f), .1f, Grip);
        var ball = scene.Sphere(new(1.5f, 5.3f, 0f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var aperture = scene.Passage(tray, new(0f, .3f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI), .2f, .05f, 1f);

        var fired = new List<PassageSensorRead>();
        var (frameSpeed, asleepWhenCrossed) = (0f, false);
        var end = scene.Admit().Step(180, (_, state) =>
        {
            if (state.Interactions.Passages.Fired.Length != 0) (frameSpeed, asleepWhenCrossed) = (state[tray].Velocity.X, state.Asleep(ball));
            fired.AddRange(state.Interactions.Passages.Fired);
        }, supplied: true);

        Assert.True(asleepWhenCrossed, "setup precondition (D19): the resting ball is asleep when the aperture crosses it");
        Assert.True(end[tray].Position.X > 1.6f, "setup precondition: the aperture passed the ball");
        Assert.True(MathF.Abs(end[ball].Position.X - 1.5f) < .01f, "setup precondition: the ball stayed at rest in the world");
        Assert.InRange(frameSpeed, 1.9f, 2.1f); // setup precondition: the frame crossed at its cruise speed
        var pass = Assert.Single(fired);
        Assert.Equal((aperture, ball, tray), (pass.Id, pass.Body, pass.Frame));
        Assert.InRange(pass.Speed.Value, 1.9f, 2.1f);
        Assert.DoesNotContain(fired, read => read.Body == rider);
    }

    /// <summary>E11 ruling 3 (V14 style). A detector (radius 0.65 m, rearm 0.02 m, minimum 0) mounted 5 m off the centre of a weightless
    /// cube frame, facing along the frame's +x, which is its direction of travel reversed when the frame spins about +z. Spinning: the
    /// frame turns at ω = (π/2) ÷ 6.5 substeps of the canonical 480 Hz step (about 116 rad/s, so the aperture travels about 1.2 m per
    /// substep), and a weightless ball rests in the world where the aperture arrives a quarter turn later, in the middle of a substep:
    /// only the rotation carries the aperture over it. Expected: one Passage naming the ball, at ω × 5 m within 5 % (the ball's world
    /// speed is 0). Control, not spinning: the same detector on the same frame at rest, with the ball launched through it at 2 m/s,
    /// still counts once at 2 m/s. Failure: an approach box grown only by linear travel (2 × 64 m/s per substep) never holds the
    /// ball at a substep start, so the swept crossing is missed (a wheel-mounted gate that skips its count).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADetectorOffsetOnASpinningFrameCountsTheBallItsRotationSweepsThrough(bool spinning)
    {
        const float arm = 5f, launch = 2f;
        var centre = new Vector3(0f, 20f, 0f);
        var omega = MathF.PI / 2f * SubstepsPerSecond / 6.5f;
        var scene = new LawScene(bench: false);
        var frame = scene.Box(centre, new(.05f), 1f, Grip, angular: spinning ? new(0f, 0f, omega) : Vector3.Zero, gravity: 0f);
        var aperture = scene.Passage(frame, new(0f, arm, 0f), Quaternion.Identity, .65f, .02f, 0f);
        var ball = spinning
            ? scene.Sphere(centre + new Vector3(-arm, 0f, 0f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f)
            : scene.Sphere(centre + new Vector3(-1f, arm, 0f), .05f, .1f, Grip, new(launch, 0f, 0f), Vector3.Zero, 0f, 0f);

        var fired = new List<PassageSensorRead>();
        var world = scene.Admit();
        var end = world.Step(spinning ? 4 : world.TicksPerSecond, (_, state) => fired.AddRange(state.Interactions.Passages.Fired));

        Assert.True(Vector3.Distance(end[frame].Position, centre) < .001f, "setup precondition: the frame stayed on its centre");
        var pass = Assert.Single(fired);
        Assert.Equal((aperture, ball, frame), (pass.Id, pass.Body, pass.Frame));
        if (spinning)
        {
            Assert.True(end[frame].Angular.Z > .95f * omega, "setup precondition: the frame kept spinning");
            Assert.True(Vector3.Distance(end[ball].Position, centre + new Vector3(-arm, 0f, 0f)) < .001f,
                "setup precondition: the ball stayed at rest in the world");
            Assert.InRange(pass.Speed.Value, .95f * omega * arm, 1.05f * omega * arm);
        }
        else Assert.InRange(pass.Speed.Value, .95f * launch, 1.05f * launch);
    }

    /// <summary>Multi-turn counting (review repair, 21 December 2026). The spinning frame of
    /// <see cref="ADetectorOffsetOnASpinningFrameCountsTheBallItsRotationSweepsThrough"/> runs 0.2 s, more than three turns: the
    /// aperture sweeps the resting ball a quarter turn after the start and once every turn after, and between sweeps the ball leaves
    /// the approach box, so its pair is forgotten (its pass kept) and seen again. Expected: one Passage per sweep, the count derived
    /// from the angle the frame turned (summed from its spin each tick), each naming the ball at ω × 5 m within 5 %. Failure: a pair
    /// forgotten between sweeps that never arms again, or loses its passes, so the wheel-mounted gate counts only its first turn.
    /// The approach box D13 grows holds the ball at the head of the substep before each crossing, so the ball arms from that
    /// endpoint; the re-arming from a start upstream is <see cref="AForgottenPairFirstSeenInItsCrossingSubstepArmsFromItsStart"/>.</summary>
    [Fact]
    public void ASpinningDetectorCountsTheBallOnEveryTurn()
    {
        const float arm = 5f;
        var centre = new Vector3(0f, 20f, 0f);
        var omega = MathF.PI / 2f * SubstepsPerSecond / 6.5f;
        var scene = new LawScene(bench: false);
        var frame = scene.Box(centre, new(.05f), 1f, Grip, angular: new(0f, 0f, omega), gravity: 0f);
        var aperture = scene.Passage(frame, new(0f, arm, 0f), Quaternion.Identity, .65f, .02f, 0f);
        var ball = scene.Sphere(centre + new Vector3(-arm, 0f, 0f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var world = scene.Admit();

        var fired = new List<PassageSensorRead>();
        var (turned, slowest) = (0f, omega);
        var end = world.Step(world.TicksPerSecond / 5, (_, state) =>
        {
            fired.AddRange(state.Interactions.Passages.Fired);
            turned += state[frame].Angular.Z / world.TicksPerSecond;
            slowest = MathF.Min(slowest, state[frame].Angular.Z);
        });

        // Sweeps happen at a quarter turn and every full turn after it; a fractional sweep count away from a whole number keeps the
        // tick-sampled angle from deciding the last sweep.
        var sweeps = (turned - MathF.PI / 2f) / (2f * MathF.PI);
        Assert.True(turned >= 3f * 2f * MathF.PI, $"setup precondition: the frame turned {turned / (2f * MathF.PI)} times");
        Assert.InRange(sweeps - MathF.Floor(sweeps), .1f, .9f);
        Assert.True(Vector3.Distance(end[ball].Position, centre + new Vector3(-arm, 0f, 0f)) < .001f,
            "setup precondition: the ball stayed at rest in the world");
        Assert.Equal(Enumerable.Repeat((aperture, ball, frame), (int)MathF.Floor(sweeps) + 1), fired.Select(read => (read.Id, read.Body, read.Frame)));
        Assert.All(fired, read => Assert.InRange(read.Speed.Value, .95f * slowest * arm, 1.05f * omega * arm));
    }

    /// <summary>B-F1 (coordinator ruling 2, 21 December 2026). A weightless frame flies sideways (+y) at 63 m/s carrying a small
    /// aperture (radius 0.08 m, rearm 0.01 m, axis +x, minimum 0) 1 m off its body; a weightless 0.05 m ball flies at (45, −44, 0)
    /// m/s, so relative to the aperture it moves at (45, −107) m/s: 0.094 m along the axis and 0.223 m sideways per substep. It
    /// is placed to cross the plane on the bore's axis nine-tenths of the way through substep 8, the first of tick 3. The approach box
    /// is grown by 0.004 + 2 × 64 m/s × h = 0.271 m. At the head of substep 7 the ball's edge is 0.374 m off the axis, beyond the grown
    /// box's 0.351 m, so it is unseen; at the head of substep 8 its edge is 0.151 m off, inside, and its start lies 0.084 m upstream, past
    /// the arming line at 0.06 m, and its end 0.009 m downstream. The first sighting is the crossing substep, so only its start can
    /// arm it. Remembered: the Run begins from the committed state a forgotten pair leaves after one pass (Unarmed, one pass; the
    /// aperture's sequence 1). Control: no committed state, a new pair. Precondition: the remembered pair is still committed Unarmed
    /// after tick 2, which a sighting at substep 7 (end upstream) would have armed. Expected from that geometry: one Passage either
    /// way, numbered after the earlier pass (2, the pair's passes 2) or first (1), and the candidate check admits the crossing tick.
    /// Failure: a remembered pair kept Unarmed until an endpoint reads upstream never arms here, so the gate misses every pass after
    /// its first that a fast sideways frame brings to it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AForgottenPairFirstSeenInItsCrossingSubstepArmsFromItsStart(bool remembered)
    {
        var scene = new LawScene(bench: false);
        var frame = scene.Box(new(0f, 5f, 1f), new(.02f), 1f, Grip, velocity: new(0f, 63f, 0f), gravity: 0f);
        var aperture = scene.Passage(frame, new(0f, 0f, -1f), Quaternion.Identity, .08f, .01f, 0f);
        // The crossing at 8.9 substeps: the ball starts that far back along its path relative to the aperture.
        var crossing = 8.9f / SubstepsPerSecond;
        var ball = scene.Sphere(new Vector3(0f, 5f, 0f) - new Vector3(45f, -107f, 0f) * crossing, .05f, .1f, Grip, new(45f, -44f, 0f),
            Vector3.Zero, 0f, 0f);
        var world = scene.Admit();
        Assert.Equal(4, SubstepsPerSecond / world.TicksPerSecond); // setup precondition: substep 8 opens tick 3
        var pair = new PassagePairKey(aperture, ball);
        var before = remembered
            ? new PhysicsPassageState(
                System.Collections.Immutable.ImmutableDictionary<PassagePairKey, PassageBodyState>.Empty
                    .Add(pair, new(aperture, ball, PassageSensorPhase.Unarmed, 1)),
                System.Collections.Immutable.ImmutableDictionary<GpuPassageSensorId, PassageSequence>.Empty.Add(aperture, new(1)), [])
            : PhysicsPassageState.Empty;
        var empty = PhysicsInteractionSnapshot.Empty;
        world.InitialInteractions = new(empty.Captures, empty.Works, empty.Integrity, empty.Touches, before);

        var fired = new List<PassageSensorRead>();
        PassageBodyState? beforeCrossing = null;
        var (previous, prior) = ((byte[])world.Admitted.Clone(), world.InitialInteractions);
        var end = world.Step(6, (tick, state) =>
        {
            if (tick == 2) beforeCrossing = state.Interactions.Passages.States.GetValueOrDefault(pair);
            if (state.Interactions.Passages.Fired.Length != 0)
                PhysicsGpuAbi.ValidateCandidate(state.World, previous, new((ulong)tick), state.Interactions, prior);
            fired.AddRange(state.Interactions.Passages.Fired);
            (previous, prior) = ((byte[])state.World.Clone(), state.Interactions);
        });

        if (remembered)
            Assert.Equal(new PassageBodyState(aperture, ball, PassageSensorPhase.Unarmed, 1), beforeCrossing); // setup precondition: unseen before
        Assert.True(end[ball].Position.X > 0f, "setup precondition: the ball went past the aperture plane");
        var pass = Assert.Single(fired);
        Assert.Equal((aperture, ball, frame), (pass.Id, pass.Body, pass.Frame));
        Assert.Equal(remembered ? 2UL : 1UL, pass.Sequence.Value);
        Assert.Equal(remembered ? 2UL : 1UL, end.Interactions.Passages.States[pair].PassedCount);
    }

    /// <summary>V10 (D13, intended change). A static aperture (radius 0.65 m, rearm 0.3 m) and a weightless 0.05 m ball, so its arming
    /// line is 0.35 m upstream. Lateral: the ball starts 0.3 m upstream (inside the band) and 2.5 m to the side, outside the approach
    /// box, and slides in diagonally (2 m/s across, 0.24 m/s along) to cross the plane at the bore's centre, never beyond the line.
    /// Axial: it starts 1 m upstream on the axis and crosses along it at 2 m/s. Expected: lateral none, axial one Passage. Failure:
    /// arming kept from anywhere upstream (the deleted sparse rule) counts the lateral entry.</summary>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void OnlyAnApproachThroughTheApertureArmsThePassage(bool lateral, int expected)
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 8f, 0f), new(.05f));
        var aperture = scene.Passage(frame, new(0f, -3f, 0f), Quaternion.Identity, .65f, .3f, 0f);
        var (start, velocity) = lateral
            ? (new Vector3(-.3f, 5f, 2.5f), new Vector3(.24f, 0f, -2f))
            : (new Vector3(-1f, 5f, 0f), new Vector3(2f, 0f, 0f));
        var ball = scene.Sphere(start, .05f, .1f, Grip, velocity, Vector3.Zero, 0f, 0f);

        var (fired, end) = PassageWorlds.Run(scene.Admit(), 180);

        Assert.True(end[ball].Position.X > 0f, "setup precondition: the ball crossed the plane");
        Assert.Equal(Enumerable.Repeat((aperture, ball), expected), fired.Select(read => (read.Id, read.Body)));
    }

    /// <summary>D14: a ball dropped 1.5 m through a downward-facing aperture (rearm 0.1 m, so with its 0.05 m radius the arming line
    /// is 0.15 m above the plane) onto a floor (restitution 1) where it rests 0.01 m past the plane, the ball's restitution 0.25 and
    /// 0.5 (the pair's is their product). Each rebound peaking
    /// inside the band (above the plane, below the line) recrosses without rearming; one rising beyond the line rearms. Expected:
    /// passes = 1 + the rebounds observed beyond the line, with at least one rebound peaking inside the band in each case and one
    /// beyond it at 0.5. Failure: a jitter across the plane counted again (more passes than rearming rebounds), or a rearmed return
    /// lost.</summary>
    [Theory]
    [InlineData(.25f, false)]
    [InlineData(.5f, true)]
    public void ABounceInsideTheRearmBandDoesNotCountAgain(float restitution, bool rearmingRebound)
    {
        const float floorTop = 5f, radius = .05f, line = .15f;
        var plane = floorTop + radius + .01f;
        var scene = new LawScene(bench: false);
        var floor = new LawMaterial(1f, .05f, 0f, 0f);
        scene.StaticBox(new(0f, floorTop - .5f, 0f), new(1f, .5f, 1f), material: floor);
        var frame = scene.StaticBox(new(0f, 8f, 0f), new(.05f));
        scene.Passage(frame, new(0f, plane - 8f, 0f), AlongX, .65f, .1f, 0f);
        var ball = scene.Sphere(new(0f, floorTop + radius + 1.5f, 0f), radius, .1f, floor with { Restitution = restitution }, Vector3.Zero,
            Vector3.Zero, 0f, LawScene.Gravity);

        var fired = new List<PassageSensorRead>();
        var (passed, aboveLine, abovePlane, peakSinceCrossing) = (false, false, false, float.NegativeInfinity);
        var (rearms, bandRebounds) = (0, 0);
        var heights = new List<float>();
        scene.Admit().Step(240, (_, state) =>
        {
            fired.AddRange(state.Interactions.Passages.Fired);
            var height = state[ball].Position.Y - plane;
            heights.Add(height);
            // The first pass is the occurrence itself: the first impact can cross and rebound inside one tick.
            if (!passed) { passed = fired.Count != 0; return; }
            if (height > line && !aboveLine) rearms++;
            aboveLine = height > line;
            if (height > 0f) { abovePlane = true; peakSinceCrossing = MathF.Max(peakSinceCrossing, height); }
            else if (abovePlane)
            {
                if (peakSinceCrossing <= line) bandRebounds++;
                (abovePlane, peakSinceCrossing) = (false, float.NegativeInfinity);
            }
        });

        var trace = string.Join(", ", heights.Where((_, i) => i % 4 == 0).Select(h => h.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.True(bandRebounds >= 1, $"setup precondition: no rebound peaked inside the band (restitution {restitution}; heights {trace})");
        Assert.True(rearmingRebound == rearms >= 1, $"setup precondition: {rearms} rebounds beyond the line (restitution {restitution}; heights {trace})");
        Assert.Equal(1 + rearms, fired.Count);
    }

    public enum PassageForgery
    {
        SequenceSkips, OccurrenceWithoutSequence, ForeignAperture, OrdinalBeforeTheTick, PassesDropped, PassesLowered,
        PassesRiseWithoutOccurrence, FrameAsParticipant, AbsentBody
    }

    /// <summary>D14's candidate check (<c>PhysicsGpuAbi.ValidateCandidate</c>) on V10's axial crossing: the engine's candidates of the
    /// crossing tick and of the tick after are admitted, and each forged passage state on the same candidate world is refused. On the
    /// crossing tick: a sequence rising by 2 for one occurrence, the occurrence dropped while its sequence still rises, an occurrence on
    /// an aperture the world does not declare, and an occurrence at ordinal 0, before the tick's substeps. On the tick after, whose
    /// committed pair has 1 pass (B-F2): the pair dropped, its passes lowered to 0 (kept Armed), its passes raised to 2 with no
    /// occurrence, an Armed pair naming the aperture's static frame, and an Armed pair naming a body the world does not hold.
    /// Failure: a host or device that admits a passage state the candidate world cannot have produced (a lost or invented count).
    /// An Armed pair dropped inside its band is not refused: the check would have to re-run the crossing law, since a pair forgotten
    /// mid-tick is dropped lawfully.</summary>
    [Theory]
    [InlineData(PassageForgery.SequenceSkips)]
    [InlineData(PassageForgery.OccurrenceWithoutSequence)]
    [InlineData(PassageForgery.ForeignAperture)]
    [InlineData(PassageForgery.OrdinalBeforeTheTick)]
    [InlineData(PassageForgery.PassesDropped)]
    [InlineData(PassageForgery.PassesLowered)]
    [InlineData(PassageForgery.PassesRiseWithoutOccurrence)]
    [InlineData(PassageForgery.FrameAsParticipant)]
    [InlineData(PassageForgery.AbsentBody)]
    public void AForgedPassageStateIsRefusedByTheCandidateCheck(PassageForgery forgery)
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 8f, 0f), new(.05f));
        var aperture = scene.Passage(frame, new(0f, -3f, 0f), Quaternion.Identity, .65f, .3f, 0f);
        var ball = scene.Sphere(new(-1f, 5f, 0f), .05f, .1f, Grip, new(2f, 0f, 0f), Vector3.Zero, 0f, 0f);
        var world = scene.Admit();
        var (previous, prior) = ((byte[])world.Admitted.Clone(), PhysicsInteractionSnapshot.Empty);
        var (crossing, source, candidate, before, after) = (0, Array.Empty<byte>(), Array.Empty<byte>(), prior, prior);
        var (nextCandidate, nextAfter) = (Array.Empty<byte>(), prior);
        world.Step(90, (tick, state) =>
        {
            if (crossing == 0 && state.Interactions.Passages.Fired.Length != 0)
                (crossing, source, candidate, before, after) = (tick, previous, (byte[])state.World.Clone(), prior, state.Interactions);
            else if (crossing != 0 && tick == crossing + 1) (nextCandidate, nextAfter) = ((byte[])state.World.Clone(), state.Interactions);
            (previous, prior) = ((byte[])state.World.Clone(), state.Interactions);
        });
        Assert.True(crossing > 1, "setup precondition: the ball crossed after the first tick");
        var tick = new SimulationTick((ulong)crossing);
        var next = new SimulationTick((ulong)crossing + 1);
        PhysicsGpuAbi.ValidateCandidate(candidate, source, tick, after, before);
        PhysicsGpuAbi.ValidateCandidate(nextCandidate, candidate, next, nextAfter, after);
        var pair = new PassagePairKey(aperture, ball);
        Assert.Equal(1UL, nextAfter.Passages.States[pair].PassedCount); // setup precondition: the pair keeps its pass
        Assert.Empty(nextAfter.Passages.Fired); // setup precondition: the tick after has no crossing

        var pass = Assert.Single(after.Passages.Fired);
        var sequences = after.Passages.Sequences;
        var states = nextAfter.Passages.States;
        PassageBodyState Armed(GpuBodyId body) => new(aperture, body, PassageSensorPhase.Armed, 0);
        var forged = forgery switch
        {
            PassageForgery.SequenceSkips => new PhysicsPassageState(after.Passages.States, sequences.SetItem(pass.Id, new(2)),
                [pass with { Sequence = new(2) }]),
            PassageForgery.OccurrenceWithoutSequence => new PhysicsPassageState(after.Passages.States, sequences, []),
            PassageForgery.ForeignAperture => new PhysicsPassageState(after.Passages.States,
                sequences.Add(new(999_999), new(1)), [pass, pass with { Id = new(999_999), Sequence = new(1) }]),
            PassageForgery.OrdinalBeforeTheTick => new PhysicsPassageState(after.Passages.States, sequences, [pass with { EventOrdinal = 0 }]),
            PassageForgery.PassesDropped => new PhysicsPassageState(states.Remove(pair), sequences, []),
            PassageForgery.PassesLowered => new PhysicsPassageState(states.SetItem(pair, Armed(ball)), sequences, []),
            PassageForgery.PassesRiseWithoutOccurrence => new PhysicsPassageState(states.SetItem(pair, states[pair] with { PassedCount = 2 }),
                sequences, []),
            PassageForgery.FrameAsParticipant => new PhysicsPassageState(states.Add(new(aperture, frame), Armed(frame)), sequences, []),
            PassageForgery.AbsentBody => new PhysicsPassageState(states.Add(new(aperture, new(999_999)), Armed(new(999_999))), sequences, []),
            _ => throw new ArgumentOutOfRangeException(nameof(forgery), forgery, "Undefined forgery.")
        };
        var onCrossing = forgery is PassageForgery.SequenceSkips or PassageForgery.OccurrenceWithoutSequence or
            PassageForgery.ForeignAperture or PassageForgery.OrdinalBeforeTheTick;
        var basis = onCrossing ? after : nextAfter;
        var interactions = new PhysicsInteractionSnapshot(basis.Captures, basis.Works, basis.Integrity, basis.Touches, forged);
        Assert.ThrowsAny<ArgumentException>(() => onCrossing
            ? PhysicsGpuAbi.ValidateCandidate(candidate, source, tick, interactions, before)
            : PhysicsGpuAbi.ValidateCandidate(nextCandidate, candidate, next, interactions, after));
    }

    /// <summary>B-F3 (review repair, 21 December 2026). V10's axial crossing with a second weightless ball resting inside the band
    /// beside the axis: after 1.5 s the crossed ball has left the approach box and its pair keeps its pass, and the resting ball is a
    /// candidate every substep that never arms. One further tick, measured fully optimised inside a no-GC region
    /// (<see cref="ThreadAllocations"/>), allocates exactly what the same tick allocates in the same scene without the aperture, and
    /// so does the candidate check of that tick. Preconditions: the measured tick tested a passage candidate and committed the crossed
    /// pair's one pass. Failure: a passage commit or candidate check that rebuilds its maps or its state every tick (an allocation per
    /// tick that grows with the sensors and the Run).</summary>
    [Fact]
    public void AQuietApertureTickAddsNoAllocation()
    {
        var (quiet, check, before, after, visits) = QuietTick(aperture: true);
        var (baseline, baselineCheck, _, _, _) = QuietTick(aperture: false);

        Assert.True(visits > 0, "setup precondition: the measured tick tested a passage candidate");
        Assert.Equal(1UL, Assert.Single(after.Passages.States.Values).PassedCount); // setup precondition: the crossed pair kept its pass
        Assert.Empty(after.Passages.Fired); // setup precondition: nothing crossed on the measured tick
        Assert.Same(before.Passages, after.Passages);
        Assert.Equal(baseline, quiet);
        Assert.Equal(baselineCheck, check);

        static (long Bytes, long CheckBytes, PhysicsInteractionSnapshot Before, PhysicsInteractionSnapshot After, long Visits) QuietTick(bool aperture)
        {
            var scene = new LawScene(bench: false);
            var frame = scene.StaticBox(new(0f, 8f, 0f), new(.05f));
            if (aperture) scene.Passage(frame, new(0f, -3f, 0f), Quaternion.Identity, .65f, .3f, 0f);
            scene.Sphere(new(-1f, 5f, 0f), .05f, .1f, Grip, new(2f, 0f, 0f), Vector3.Zero, 0f, 0f);
            scene.Sphere(new(-.2f, 5f, .4f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
            var world = scene.Admit();
            var engine = new WorkshopPhysicsEngine(world.Scene.DrivenSurfaces);
            var (source, candidate) = ((byte[])world.Admitted.Clone(), new byte[world.Admitted.Length]);
            var interactions = world.InitialInteractions;
            var held = world.Held(true);
            var ticks = world.TicksPerSecond * 3 / 2;
            for (var tick = 0; tick < ticks; tick++)
            {
                interactions = engine.Advance(source, candidate, world.Inputs(source, held), interactions);
                engine.KeepCarriedState();
                (source, candidate) = (candidate, source);
            }
            var inputs = world.Inputs(source, held);
            var committed = interactions;
            var bytes = ThreadAllocations.During([System.Runtime.CompilerServices.MethodImpl(
                System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)] () =>
                interactions = engine.Advance(source, candidate, inputs, interactions));
            var proposed = interactions;
            var measured = new SimulationTick((ulong)ticks + 1);
            // The check is pure. Its first call after the class's earlier tests allocated a one-time 240 B more than every later call:
            // Enum.IsDefined's member table, held weakly by the enum type's runtime cache, rebuilt after a full collection (cause
            // established in ENGINE-SUPPLY-DEMAND run log E12, removed by ClosedSet). The measured call is the second, the steady
            // per-tick cost.
            PhysicsGpuAbi.ValidateCandidate(candidate, source, measured, proposed, committed);
            var check = ThreadAllocations.During([System.Runtime.CompilerServices.MethodImpl(
                System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)] () =>
                PhysicsGpuAbi.ValidateCandidate(candidate, source, measured, proposed, committed));
            return (bytes, check, committed, interactions, engine.RowDiagnostics.Visits(QueryUser.Passage));
        }
    }

    // ---- V11: discard, Reset and Load -----------------------------------------------------------------------------------------------

    public enum SensorRun { Basket, BallDetector, PassageFixture, ReboundFixture }

    /// <summary>V11 (ruling 7). Basket: a Tennis Ball resting in a Basket is Captured after the basket's dwell. BallDetector and V8's
    /// passage fixture (minimum bound to 2.5 m/s): each turned to face down 0.62 m above the bench and wired to a lamp, with a
    /// Basketball dropped from 3 m above it through the bore. The plain Run is compared tick by tick with a Run that discards the
    /// candidate of the first occurrence's tick before committing it, the same Run after Reset, and a Run of the construction saved
    /// and loaded: every committed residence level, capture latch and activation, and the occurrences (Captured, or Passage with its
    /// sequence) in order are the same, and the first Passage is sequence 1. Control: the discarded candidate had the occurrence (the
    /// ball latched, or the lamp lit). Failure: sensor working state that outlives a discard, a Reset or a load (a carried dwell
    /// start, arming or sequence) moves an occurrence or numbers it on from the earlier Run. V6's rebound fixture (E11 ruling 1) is a
    /// weightless law scene with an initial velocity, which a construction cannot carry, so it runs on the engine without a save:
    /// <see cref="DiscardsOnTheReboundLeaveItsResidenceAndLatch"/>.</summary>
    [Theory]
    [InlineData(SensorRun.Basket)]
    [InlineData(SensorRun.BallDetector)]
    [InlineData(SensorRun.PassageFixture)]
    [InlineData(SensorRun.ReboundFixture)]
    public async Task DiscardResetAndLoadLeaveTheSameSensorOccurrences(SensorRun subject)
    {
        if (subject == SensorRun.ReboundFixture)
        {
            DiscardsOnTheReboundLeaveItsResidenceAndLatch();
            return;
        }
        // Each harness installs the process bundle as it is made, so the fixture's declarations are scoped in after that (acquired).
        using var fixture = new PassageFixtureScope(PassageFixture(MechanicalValue.FromParameter("minimum")));
        fixture.Enter();
        var (bench, kind, ticks, lamp) = SensorBench(subject);
        Task<WorkshopIntegrationHarness> Running(WorkshopConstruction construction)
        {
            fixture.Exit();
            return WorkshopIntegrationHarness.Running(construction, _ => fixture.Enter());
        }

        await using var fresh = await Running(bench);
        var plain = await fresh.Advance(ticks);
        var occurrences = fresh.Of(kind).ToArray();
        Assert.NotEmpty(occurrences);
        if (kind == SimulationEventKind.Passage) Assert.Equal(1u, occurrences[0].Count);
        var first = (int)occurrences[0].Tick;
        Assert.InRange(first, 2, ticks);
        bool Occurred(WorkshopRead read) => kind == SimulationEventKind.Captured
            ? Enumerable.Range(0, read.Captures.Count).Any(i => read.Captures[i].Target.Value == occurrences[0].Other &&
                read.Captures[i].Phase == CaptureLatchPhase.Latched)
            : Enumerable.Range(0, read.Activations.Count).Any(i => read.Activations[i].Owner == lamp &&
                read.Activations[i].Phase == ActivationPhase.Latched);

        await using (var discarding = await Running(bench))
        {
            var reads = await discarding.Advance(first - 1);
            var before = discarding.Committed;
            var staged = await discarding.Device.Advance(before, new(900001UL), TickControlComposition.For(before.Electrical, before.DriveTargets, []));
            Assert.True(Occurred(staged.Read), "control: the discarded candidate had the occurrence");
            discarding.Device.Discard(staged.Sequence);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await discarding.AdvanceOne()).Outcome);
            reads.Add(discarding.Committed);
            reads.AddRange(await discarding.Advance(ticks - first));
            AssertSameOccurrences("a discarded occurrence tick", plain, reads, occurrences, discarding.Of(kind).ToArray());

            var recorded = discarding.Records.Count;
            await discarding.Reset();
            await discarding.Run();
            var replay = await discarding.Advance(ticks);
            AssertSameOccurrences("the replay after Reset", plain, replay, occurrences,
                discarding.Records.Skip(recorded).Where(record => record.Kind == kind).ToArray());
        }

        var supported = SaveFixture.Elements.Concat([PassageFixturePart]).ToHashSet();
        var restored = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply,
            RuntimeTestServices.Bundle, supported, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply,
                RuntimeTestServices.Bundle, new WorkshopSavedConstruction(bench, new(9)))).Construction;
        Assert.Equal(bench, restored);
        await using var loaded = await Running(restored);
        var loadedReads = await loaded.Advance(ticks);
        AssertSameOccurrences("the loaded Run", plain, loadedReads, occurrences, loaded.Of(kind).ToArray());
    }

    /// <summary>V11's rebound case on the engine: V6's Run is compared tick by tick with a Run that discards the candidate of the first
    /// qualifying tick and of the re-qualifying tick (after the rebound) before advancing each again, and with the same Run on a
    /// fresh engine: every committed residence read and capture latch is the same. Control: each discarded candidate had its tick's
    /// qualification (Qualified, with the latch latched at the first). Failure: residence working state that outlives a discarded
    /// candidate (a dwell start, a qualification or a latch carried from it) moves the re-qualification or latches a second time.</summary>
    private static void DiscardsOnTheReboundLeaveItsResidenceAndLatch()
    {
        var (scene, ball, sensor) = ReboundFixture();
        var world = scene.Admit();
        const int ticks = 360;
        List<CapturePairState> Run(Func<int, bool>? discard = null, Action<int, LawState>? discarded = null)
        {
            var reads = new List<CapturePairState>();
            world.Step(ticks, (_, state) => reads.Add(Pair(state, sensor, ball)), discard: discard, discarded: discarded);
            return reads;
        }

        var plain = Run();
        var qualifying = Enumerable.Range(1, ticks - 1)
            .Where(i => plain[i].Residence.Phase == ResidencePhase.Qualified && plain[i - 1].Residence.Phase != ResidencePhase.Qualified)
            .Select(i => i + 1).ToArray();
        Assert.Equal(2, qualifying.Length); // setup precondition: the first qualification and the re-qualification after the rebound
        var staged = new Dictionary<int, CapturePairState>();
        var discarding = Run(qualifying.Contains, (tick, state) => staged[tick] = Pair(state, sensor, ball));
        Assert.All(qualifying, tick => Assert.Equal(ResidencePhase.Qualified, staged[tick].Residence.Phase));
        Assert.Equal(CaptureLatchPhase.Latched, staged[qualifying[0]].Latch.Phase);
        Assert.Equal(plain, discarding);
        Assert.Equal(plain, Run());
    }

    /// <summary>V8's passage fixture's declarations and ports, scoped in and out around each harness's own bundle install.</summary>
    private sealed class PassageFixtureScope(BundleEntry entry) : IDisposable
    {
        private IDisposable? _physics, _ports;
        public void Enter()
        {
            Exit();
            _physics = DeclaredPhysics.Scoped([entry]);
            _ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(PassageFixturePart, entry.Ports)]));
        }
        public void Exit()
        {
            _ports?.Dispose();
            _physics?.Dispose();
            (_ports, _physics) = (null, null);
        }
        public void Dispose() => Exit();
    }

    /// <summary>V11's benches: the construction, the occurrence kind it produces, the Run length and the wired lamp (passage
    /// benches).</summary>
    private static (WorkshopConstruction Bench, SimulationEventKind Kind, int Ticks, GpuBodyId Lamp) SensorBench(SensorRun subject)
    {
        if (subject == SensorRun.Basket)
        {
            var receiver = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("basket"), new(2), 0, 1, 0, 0, 0, 0, 1);
            return (TennisBallTests.Scene(receiver, TennisBallTests.Ball(1, 0, 1.1f)), SimulationEventKind.Captured, 120, default);
        }
        var floor = WorkshopConstruction.WorkbenchSurface.Value;
        var down = MathF.Sqrt(.5f);
        IWorkshopInstance detector = subject == SensorRun.BallDetector
            ? PlacedParts.Detector(new(1), 0, floor + .62f, 0, 0, 0, -down, down)
            : WorkshopInput.Generic(RuntimeTestServices.Bundle, PassageFixturePart, new(1), 0, floor + .62f, 0, 0, 0, -down, down,
                new InstanceParameterCollection([new(new ParameterId("minimum"), 2.5f)]));
        var lamp = PlacedParts.Lamp(new(2), 4, 1, 0, 0, 0, 0, 1);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(3), 0, floor + .34f + 3f, 0, 0, 0, 0, 1);
        var wire = new WorkshopConnection(detector.Id, new PortId("ActivationOut"), lamp.Id, new PortId("ActivationIn"), WorkshopConnectionDomain.Activation);
        return (new(new(2), WorkshopCadenceSettings.Default(), new WorkshopInstances(detector, lamp, ball), Connections: new(wire)),
            SimulationEventKind.Passage, 240, lamp.Id);
    }

    private static void AssertSameOccurrences(string phase, List<WorkshopRead> expected, List<WorkshopRead> actual,
        SimulationEventRecord[] expectedOccurrences, SimulationEventRecord[] actualOccurrences)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (var tick = 0; tick < expected.Count; tick++)
        {
            Assert.True(Levels(expected[tick]).SequenceEqual(Levels(actual[tick])), $"{phase}: tick {tick + 1}'s residence levels differ");
            Assert.True(Latches(expected[tick]).SequenceEqual(Latches(actual[tick])), $"{phase}: tick {tick + 1}'s capture latches differ");
            Assert.True(Activations(expected[tick]).SequenceEqual(Activations(actual[tick])), $"{phase}: tick {tick + 1}'s activations differ");
        }
        Assert.Equal(expectedOccurrences.Select(Occurrence), actualOccurrences.Select(Occurrence));

        static IEnumerable<ResidenceLevelRead> Levels(WorkshopRead read) => Enumerable.Range(0, read.Residences.Count).Select(i => read.Residences[i]);
        static IEnumerable<CaptureLatch> Latches(WorkshopRead read) => Enumerable.Range(0, read.Captures.Count).Select(i => read.Captures[i]);
        static IEnumerable<ActivationLatch> Activations(WorkshopRead read) => Enumerable.Range(0, read.Activations.Count).Select(i => read.Activations[i]);
        static (ulong, uint, float, ulong, ulong, uint) Occurrence(SimulationEventRecord record) =>
            (record.Tick, record.Ordinal, record.Phase, record.Source.Value, record.Other, record.Count);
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
                Assert.Equal(AdmissionRefusal.ResidenceFrameIsTarget, Assert.Throws<AdmissionRefusedException>(() => scene.Admit()).Reason);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(admission), admission, "Undefined admission case.");
        }
    }

    public enum PassageAdmission { MinimumZero, MinimumAtTheCeiling, MinimumNegative, MinimumAboveTheCeiling, MinimumNaN, DynamicFrame, OldWireShape }

    /// <summary>V12 (story case 4; passage). Admitted at the bundle and at scene admission: a minimum crossing speed of 0 and of the
    /// 64 m/s speed ceiling; a passage on a dynamic frame. Refused: a minimum of −0.1 m/s, 64.1 m/s or NaN by the bundle validator on
    /// the fixture's field (and −0.1 or 64.1 m/s reachable through a bound parameter's declared range) and by scene admission with
    /// its typed reason, and 64.1 m/s forged into an admitted world's passage row by the candidate check; a
    /// passage record in the old wire shape (<c>cell</c>/<c>local</c>/<c>rotation</c> tables, the radius in slot 5) refused
    /// VerifierRejected at the decode boundary, which admits the current shape. Failure: a range applied at one source only, a refusal
    /// kept for dynamic frames, or an old record decoded with its radius read as the pose.</summary>
    [Theory]
    [InlineData(PassageAdmission.MinimumZero)]
    [InlineData(PassageAdmission.MinimumAtTheCeiling)]
    [InlineData(PassageAdmission.MinimumNegative)]
    [InlineData(PassageAdmission.MinimumAboveTheCeiling)]
    [InlineData(PassageAdmission.MinimumNaN)]
    [InlineData(PassageAdmission.DynamicFrame)]
    [InlineData(PassageAdmission.OldWireShape)]
    public void PassageAdmissionAcceptsItsRangeAndAnyFrameAndRefusesTheRest(PassageAdmission admission)
    {
        if (admission == PassageAdmission.OldWireShape)
        {
            WorkshopWireFlatBuffers.OpenFrame(PassageRecord(), WireRootIdentifier.WorkshopCommand, CapabilityPassageSensorDeclarationRecordVerify.Verify);
            Assert.Equal(WireFaultReason.VerifierRejected, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.OpenFrame(
                OldLayoutSaves.PassageRecord(), WireRootIdentifier.WorkshopCommand, CapabilityPassageSensorDeclarationRecordVerify.Verify)).Reason);
            return;
        }
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.05f));
        if (admission == PassageAdmission.DynamicFrame)
        {
            var dynamicFrame = scene.Box(new(0f, 6f, 0f), new(.1f), 1f, Grip, gravity: 0f);
            scene.Passage(dynamicFrame, Vector3.Zero, Quaternion.Identity, .65f, .02f, 0f);
            Assert.Equal(dynamicFrame, Assert.Single(scene.Admit().Scene.PassageSensors.ToArray()).Frame);
            return;
        }
        var minimum = admission switch
        {
            PassageAdmission.MinimumZero => 0f,
            PassageAdmission.MinimumAtTheCeiling => 64f,
            PassageAdmission.MinimumNegative => -.1f,
            PassageAdmission.MinimumAboveTheCeiling => 64.1f,
            _ => float.NaN
        };
        var bundle = BundleValidator.Validate([new(PassageFixturePart.Value, PassageFixture(MechanicalValue.Fixed(minimum)))]);
        if (admission is PassageAdmission.MinimumZero or PassageAdmission.MinimumAtTheCeiling)
        {
            Assert.Empty(bundle);
            scene.Passage(frame, Vector3.Zero, Quaternion.Identity, .65f, .02f, minimum);
            Assert.Equal(minimum, Assert.Single(scene.Admit().Scene.PassageSensors.ToArray()).MinimumCrossingSpeed.Value);
            return;
        }
        Assert.Contains(bundle, error => error.Detail.Contains("Signal.Passage.MinimumCrossingSpeed", StringComparison.Ordinal));
        if (admission != PassageAdmission.MinimumNaN)
        {
            // Bound to a parameter, the minimum is whatever construction's parameter editor admits inside the declared range, so a
            // declared range reaching the refused value is itself refused (V8's bound 0–10 m/s range is the admitted control).
            var (lowest, highest) = minimum < 0f ? (minimum, 10f) : (0f, minimum);
            Assert.Contains(BundleValidator.Validate([new(PassageFixturePart.Value, PassageFixture(MechanicalValue.FromParameter("minimum"),
                lowest, highest))]), error => error.Detail.Contains("Signal.Passage.MinimumCrossingSpeed", StringComparison.Ordinal));
        }
        var reason = admission == PassageAdmission.MinimumNaN
            ? AdmissionRefusal.NonFinitePassageMinimumSpeed
            : AdmissionRefusal.PassageMinimumSpeedOutsideRange;
        Assert.Equal(reason, Assert.Throws<AdmissionRefusedException>(() =>
        {
            scene.Passage(frame, Vector3.Zero, Quaternion.Identity, .65f, .02f, minimum);
            scene.Admit();
        }).Reason);
        if (admission != PassageAdmission.MinimumAboveTheCeiling) return;
        var lawful = new LawScene(bench: false);
        lawful.Passage(lawful.StaticBox(new(0f, 5f, 0f), new(.05f)), Vector3.Zero, Quaternion.Identity, .65f, .02f, 64f);
        var bytes = lawful.Admit().Admitted;
        PhysicsGpuAbi.ValidateCandidate(bytes, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        var forged = (byte[])bytes.Clone();
        BinaryPrimitives.WriteSingleLittleEndian(
            forged.AsSpan(PhysicsGpuAbi.Layout(forged).PassageOffset(0) + PhysicsGpuAbi.PassageMinimumSpeedOffset), minimum);
        var refused = Assert.ThrowsAny<ArgumentException>(() =>
            PhysicsGpuAbi.ValidateCandidate(forged, forged, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        Assert.Equal(AdmissionRefusal.PassageMinimumSpeedOutsideRange, Assert.IsType<AdmissionRefusedException>(refused).Reason);
    }

    /// <summary>A size-prefixed buffer whose root is one current passage record, with its required identity pose; the old shape is
    /// <see cref="OldLayoutSaves.PassageRecord"/>.</summary>
    private static byte[] PassageRecord()
    {
        var builder = new FlatBufferBuilder(256);
        var pose = CuriousContraptions.Wire.CapabilityRigidLocalPoseRecord.CreateCapabilityRigidLocalPoseRecord(builder,
            CuriousContraptions.Wire.CapabilityMetreVectorRecord.CreateCapabilityMetreVectorRecord(builder, 0f, 0f, 0f),
            CuriousContraptions.Wire.CapabilityCanonicalRotationRecord.CreateCapabilityCanonicalRotationRecord(builder, 0f, 0f, 0f, 1f));
        CapabilityPassageSensorDeclarationRecord.StartCapabilityPassageSensorDeclarationRecord(builder);
        CapabilityPassageSensorDeclarationRecord.AddId(builder, 9);
        CapabilityPassageSensorDeclarationRecord.AddFrame(builder, 2);
        CapabilityPassageSensorDeclarationRecord.AddRadius(builder, .65f);
        CapabilityPassageSensorDeclarationRecord.AddRearmClearance(builder, .02f);
        CapabilityPassageSensorDeclarationRecord.AddPose(builder, pose);
        var root = CapabilityPassageSensorDeclarationRecord.EndCapabilityPassageSensorDeclarationRecord(builder);
        builder.FinishSizePrefixed(root.Value, WorkshopWireFlatBuffers.FileIdentifier(WireRootIdentifier.WorkshopCommand));
        return builder.SizedByteArray();
    }

    // ---- V13: no scan ---------------------------------------------------------------------------------------------------------------

    /// <summary>V13 (Performance). R4's capability fixture with 1 and then 4 residence sensors and passage apertures and 8 and then 64
    /// bodies beside every volume and outside every cull box: the residence and passage stages' query visits per tick are each the
    /// same at 8 and 64. Positive control: one body inside the first sensor's volume, and one in the first aperture's approach box,
    /// raises each stage's visits (its one collider). Failure: a stage that tests every dynamic body (the deleted all-bodies loop, or
    /// the deleted host tracker's sensors × participants) visits 56 more bodies at 64.</summary>
    [Fact]
    public void SensorWorkIgnoresBodiesOutsideItsVolume()
    {
        foreach (var user in (QueryUser[])[QueryUser.Residence, QueryUser.Passage])
        foreach (var instances in (int[])[1, 4])
        {
            var few = Visits(RowKernelPerformanceFixtures.CapabilityVolumes(instances, 8, false), user);
            var many = Visits(RowKernelPerformanceFixtures.CapabilityVolumes(instances, 64, false), user);
            var inside = Visits(RowKernelPerformanceFixtures.CapabilityVolumes(instances, 64, true), user);
            Assert.True(few > 0, $"{instances} instance(s): the {user} stage made no box query");
            Assert.Equal(few, many);
            Assert.True(inside > many, $"{instances} instance(s): {user} visits {inside} with a body inside, {many} without");
        }

        static long Visits(FixtureScene fixture, QueryUser user)
        {
            var visits = 0L;
            SpatialQueryTests.StepFixture(fixture.Physics, 10, (_, diagnostics, _) => visits = diagnostics.Visits(user));
            return visits;
        }
    }

    // ---- AC5: the replaced paths are gone (architecture guard) ----------------------------------------------------------------------

    private static readonly Regex StaticFrameRefusal = new(@"""(Residence|Guide)[^""]*\bstatic\b[^""]*""", RegexOptions.CultureInvariant);
    private static readonly Regex StaticFrameReader = new(@"\bReadStaticSpatialFrame\b", RegexOptions.CultureInvariant);
    private static readonly Regex WorldSpeedResidence = new(@"targetBody\.LinearVelocity\.Length\(\)", RegexOptions.CultureInvariant);
    private static readonly Regex HostPassageTracker = new(@"\b(PassageSensorTracker|RenderPosition|OwnedReach)\b", RegexOptions.CultureInvariant);
    private static readonly Regex StaticPassageFrame = new(@"Body\(entry, passage\.Frame, KinematicMode\.Static\)", RegexOptions.CultureInvariant);

    /// <summary>Architecture guard (AC5): no production C# source (the simulation, the engine's GPU layer, the abstractions and
    /// the bundle) keeps a static-frame refusal for a residence sensor, guide or passage frame, the static spatial-frame reader, the
    /// world-speed residence test or the host passage tracker; the sensor stage queries passage candidates through the index.
    /// Positive controls: each pattern matches its replaced form.</summary>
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
            Assert.False(HostPassageTracker.IsMatch(text), $"{path} keeps the host passage tracker");
            Assert.False(StaticPassageFrame.IsMatch(text), $"{path} keeps a static-frame refusal for a passage");
        }
        Assert.Contains("QueryUser.Passage", File.ReadAllText(Path.Combine(root, "CuriousContraptions.Simulation/WorkshopPhysicsEngine.Sensors.cs")));

        Assert.Matches(StaticFrameRefusal, "throw new ArgumentException(\"Residence requires an admitted static frame and dynamic target.\");");
        Assert.Matches(StaticFrameRefusal, "\"Guide requires an admitted static frame and unique admitted target policy.\"");
        Assert.Matches(StaticFrameReader, "var frame = ReadStaticSpatialFrame(layout, source, offset);");
        Assert.Matches(WorldSpeedResidence, "if (targetBody.LinearVelocity.Length() > speedLimit) continue;");
        Assert.Matches(HostPassageTracker, "var tracker = PassageSensorTracker.Create(sensors, scene, initial);");
        Assert.Matches(StaticPassageFrame, "if (!Body(entry, passage.Frame, KinematicMode.Static) ||");
    }
}
