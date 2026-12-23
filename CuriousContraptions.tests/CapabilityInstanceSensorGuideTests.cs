using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using Xunit;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-CAPABILITY-INSTANCES Q9 (D11): a package declares residence sensors and planar guides as lists, each with its local
/// id and its own frame body, and every instance runs on the production engine (<see cref="LawWorld"/>) on its own. Each scene compiles
/// a fixture package through the production compiler, then launches one catalogue Ball weightless and drag-free, so its path is the
/// straight line the scene sets up and the only lateral force is a guide's.</summary>
public sealed class CapabilityInstanceSensorGuideTests
{
    private static readonly TargetSelector CapturePayloads = TargetSelector.OfClasses(new TargetClassId("capture-payload"));
    private static readonly GpuBodyId Rig = new(1);
    private static readonly GpuBodyId Ball = new(2);
    private static readonly LocalResidenceSensorId SensorA = new(1);
    private static readonly LocalResidenceSensorId SensorB = new(2);
    /// <summary>The rig's root, 1 m above the bench; each volume's centre sits 2 m above it, 0.8 m either side of the root.</summary>
    private static readonly Vector3 RigAt = new(0f, 1f, 0f);
    private const float VolumeSide = .8f;

    /// <summary>A two-body package (the Windmill: root frame 0 and its hinged rotor, frame 1, which nothing turns here) carrying
    /// <paramref name="sensors"/> in the listed order, with the participation choice a residence sensor binds.</summary>
    private static BundleEntry TwoFrameRig(string id, params ResidenceSensorDescriptor[] sensors)
    {
        var source = TestBundle.Entry(new PartId("windmill"));
        return source with
        {
            Metadata = source.Metadata with
            {
                Id = id, PaletteOrder = 951,
                Parameters = [.. source.Metadata.Parameters,
                    new("capture_participation", ParameterUnit.None, ParameterKind.Choice, Minimum: 0f, Maximum: 1f, Default: 1f,
                        Options: ["Disabled", "Enabled"])]
            },
            Mechanical = source.Mechanical! with { ResidenceSensors = sensors }
        };
    }

    /// <summary>A 0.6 m cube volume 2 m above the rig root at <paramref name="x"/>, on <paramref name="frame"/>: speed limit 1.5 m/s,
    /// dwell 0.2 s.</summary>
    private static ResidenceSensorDescriptor Sensor(LocalResidenceSensorId id, int frame, float x) => new(id, new(frame),
        new(-.3f, -.3f, -.3f), new(.3f, .3f, .3f), MechanicalValue.Fixed(1.5f), MechanicalValue.Fixed(.2f),
        MechanicalValue.Fixed(CaptureAdmission.MarginFloor), "capture_participation", ResidenceOccupancy.CentreInVolume,
        CapturePayloads, new(x, 2f, 0f));

    private static (IDisposable Physics, IDisposable Ports) Install(BundleEntry entry) =>
        (DeclaredPhysics.Scoped([entry]), DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new(entry.Metadata.Id), entry.Ports)])));

    private static WorkshopConstruction Bench(BundleEntry rig, Vector3 ball, WorkshopPuzzle puzzle = default) =>
        new(new(1), WorkshopCadenceSettings.Default(), new WorkshopInstances(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(rig.Metadata.Id), Rig, RigAt.X, RigAt.Y, RigAt.Z, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), Ball, ball.X, ball.Y, ball.Z, 0, 0, 0, 1)), puzzle);

    /// <summary>Each tick's (phase, latch) of sensors a and b for the ball, read by local id through the compiled identities.</summary>
    private static List<(ResidencePhase A, CaptureLatchPhase LatchA, ResidencePhase B, CaptureLatchPhase LatchB)> RunAcross(
        params ResidenceSensorDescriptor[] sensors)
    {
        var entry = TwoFrameRig("two_frame_rig", sensors);
        Assert.Empty(BundleValidator.Validate([new(entry.Metadata.Id, entry)]));
        var (physics, ports) = Install(entry);
        using (physics)
        using (ports)
        {
            var start = RigAt + new Vector3(VolumeSide + .8f, 2f, 0f);
            var construction = Bench(entry, start);
            var compiled = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
            var identities = construction.Instances.Identities;
            var a = identities[Rig].ResidenceSensors[SensorA];
            var b = identities[Rig].ResidenceSensors[SensorB];
            var frames = compiled.Sensors.ToArray().ToDictionary(row => row.Id, row => row.Frame);
            Assert.NotEqual(frames[a], frames[b]); // setup precondition: the two volumes ride different bodies of the rig
            // 1 m/s along -x: through a (0.6 s inside), then 1 m of gap, then through b; 3.2 s ends past b.
            var world = PassageWorlds.Launched(compiled, Ball, start, new(-1f, 0f, 0f));
            var reads = new List<(ResidencePhase, CaptureLatchPhase, ResidencePhase, CaptureLatchPhase)>();
            world.Step(384, (_, state) =>
            {
                var pairA = state.Interactions.Capture(new(a, Ball));
                var pairB = state.Interactions.Capture(new(b, Ball));
                reads.Add((pairA.Residence.Phase, pairA.Latch.Phase, pairB.Residence.Phase, pairB.Latch.Phase));
            });
            return reads;
        }
    }

    /// <summary>Q9 sensors. Sensor a on the rig's root and sensor b on its rotor; a ball passes slowly through a, then b. Expected: a
    /// qualifies and latches its capture while b reads Outside; later b qualifies and latches, after the ball has left a. Reversing
    /// the declared list changes no instance's result: each is its own row, found by its local id. Failure: sensors shared one row
    /// (b reads the ball inside a), or the compiler bound rows by list position (reversed, a's id would report b's volume).</summary>
    [Fact]
    public void EachListedSensorQualifiesOnItsOwnFrameAndTheOrderOfTheListChangesNoResult()
    {
        var a = Sensor(SensorA, 0, VolumeSide);
        var b = Sensor(SensorB, 1, -VolumeSide);
        var forward = RunAcross(a, b);

        var aQualified = forward.FindIndex(read => read.A == ResidencePhase.Qualified);
        var bQualified = forward.FindIndex(read => read.B == ResidencePhase.Qualified);
        Assert.True(aQualified >= 0, "sensor a never qualified the ball dwelling in it");
        Assert.True(bQualified > aQualified, "sensor b did not qualify the ball after it passed through a");
        Assert.Contains(forward, read => read.LatchA == CaptureLatchPhase.Latched);
        Assert.Equal(CaptureLatchPhase.Latched, forward[^1].LatchB);
        Assert.All(forward.Where(read => read.A != ResidencePhase.Outside), read => Assert.Equal(ResidencePhase.Outside, read.B));
        Assert.All(forward.Where(read => read.B != ResidencePhase.Outside), read => Assert.Equal(ResidencePhase.Outside, read.A));

        Assert.Equal(forward, RunAcross(b, a));
    }

    /// <summary>Q9 sensor control and refusal. A <c>Captured</c> goal names an owner, not a sensor (D11): on the two-sensor rig it is
    /// refused with <see cref="AdmissionRefusal.AmbiguousCaptureSensor"/> before any sensor is chosen, and on the same rig with one
    /// sensor it is admitted. Failure: the goal silently binds the first listed sensor.</summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void ACapturedGoalOnAnOwnerWithSeveralSensorsIsRefusedAsAmbiguous(int sensors, bool refused)
    {
        ResidenceSensorDescriptor[] declared = sensors == 1
            ? [Sensor(SensorA, 0, VolumeSide)]
            : [Sensor(SensorA, 0, VolumeSide), Sensor(SensorB, 1, -VolumeSide)];
        var entry = TwoFrameRig("two_frame_rig", declared);
        var (physics, ports) = Install(entry);
        using (physics)
        using (ports)
        {
            var puzzle = new WorkshopPuzzle(new("test"), WorkshopPlacementMode.Manual, new(1f), default,
                new WorkshopGoal(WorkshopGoalKind.Captured, Ball, Rig), default, default, default);
            var construction = Bench(entry, RigAt + new Vector3(VolumeSide, 2f, 0f), puzzle);
            if (refused)
                Assert.Equal(AdmissionRefusal.AmbiguousCaptureSensor,
                    Assert.Throws<AdmissionRefusedException>(() => PuzzleDefinitionReader.CheckCapture(construction, "test")).Reason);
            else PuzzleDefinitionReader.CheckCapture(construction, "test");
        }
    }

    /// <summary>A guide on the rig: a 3 m square region around its axis, 1 m deep below to 2 m above its position, support at its
    /// position with 0.1 m margin, saturating at 0.8 m/s².</summary>
    private static PlanarGuideDescriptor Guide(uint id, float x) => new(new(id), new(0), new(-1.5f, -.5f, -1.5f), new(1.5f, 2f, 1.5f),
        0f, MechanicalValue.Fixed(.1f), MechanicalValue.Fixed(.8f), CapturePayloads, new(x, 1f, 0f));

    /// <summary>The ball's lateral (x, z) velocity 0.1 s after it is placed at rest at <paramref name="ball"/> beside a weightless
    /// static element carrying guides g1 (2.5 m to −x of its root) and g2 (2.5 m to +x), listed in that order or
    /// <paramref name="reversed"/>.</summary>
    private static Vector2 LateralVelocityAfterATenthOfASecond(Vector3 ball, bool reversed = false)
    {
        var source = TestBundle.Entry(new PartId("basket"));
        PlanarGuideDescriptor[] guides = reversed ? [Guide(2, 2.5f), Guide(1, -2.5f)] : [Guide(1, -2.5f), Guide(2, 2.5f)];
        var entry = source with
        {
            Metadata = source.Metadata with { Id = "guide_pair_rig", PaletteOrder = 952 },
            Mechanical = source.Mechanical! with { ResidenceSensors = [], PlanarGuides = guides }
        };
        Assert.Empty(BundleValidator.Validate([new(entry.Metadata.Id, entry)]));
        var (physics, ports) = Install(entry);
        using (physics)
        using (ports)
        {
            var construction = Bench(entry, ball);
            var compiled = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
            Assert.Equal(2, compiled.Guides.Length); // setup precondition: both listed guides compiled as rows
            var end = PassageWorlds.Launched(compiled, Ball, ball, Vector3.Zero).Step(12);
            return new(end[Ball].Velocity.X, end[Ball].Velocity.Z);
        }
    }

    /// <summary>Q9 guides. A ball at rest 1.2 m off g1's axis inside g1's region (and outside g2's). Expected: g1's saturated centring,
    /// −0.8·(x, z)/max(1, r) = 0.8 m/s² toward its axis, gives 0.08 m/s after 0.1 s; the ±0.01 m/s band excludes no guide (0), g2's
    /// pull (away from g1's axis) and an unsaturated pull (0.8 × 1.2 m/s², 0.096 m/s). Control: a ball in neither region gains no
    /// lateral speed; below a tenth of the guided response excludes either guide reaching it. The reversed list gives the same
    /// result: each guide is its own row wherever it is listed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachListedGuideCentresTheBallInItsOwnRegionAndNoneReachesABallOutsideThem(bool reversed)
    {
        var g1Axis = RigAt + new Vector3(-2.5f, 0f, 0f);
        var guided = LateralVelocityAfterATenthOfASecond(g1Axis + new Vector3(1.2f, 2f, 0f), reversed);
        Assert.InRange(guided.Length(), .07f, .09f);
        Assert.True(guided.X < 0f, $"the guided ball moved away from g1's axis: {guided}");

        var free = LateralVelocityAfterATenthOfASecond(RigAt + new Vector3(0f, 2f, 3f), reversed);
        Assert.True(free.Length() < .008f, $"a ball outside both regions gained lateral speed: {free}");
    }
}
