using System.Numerics;
using System.Text.Json.Nodes;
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
                    new("capture_participation", "Capture participation", ParameterUnit.None, ParameterKind.Choice, Minimum: 0f, Maximum: 1f, Default: 1f,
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
    /// qualifies and latches its capture while b reads Outside; later b qualifies and latches, after the ball has left a. The same
    /// holds with the declared list reversed: each is its own row, found by its local id. Failure: sensors shared one row (b reads
    /// the ball inside a), or the compiler bound rows by list position (reversed, a's id would report b's volume, which the ball
    /// reaches second).</summary>
    [Fact]
    public void EachListedSensorQualifiesOnItsOwnFrameAndTheOrderOfTheListChangesNoResult()
    {
        var a = Sensor(SensorA, 0, VolumeSide);
        var b = Sensor(SensorB, 1, -VolumeSide);
        AssertAThenBEachOnItsOwn(RunAcross(a, b));
        AssertAThenBEachOnItsOwn(RunAcross(b, a));
    }

    private static void AssertAThenBEachOnItsOwn(
        List<(ResidencePhase A, CaptureLatchPhase LatchA, ResidencePhase B, CaptureLatchPhase LatchB)> reads)
    {
        var aQualified = reads.FindIndex(read => read.A == ResidencePhase.Qualified);
        var bQualified = reads.FindIndex(read => read.B == ResidencePhase.Qualified);
        Assert.True(aQualified >= 0, "sensor a never qualified the ball dwelling in it");
        Assert.True(bQualified > aQualified, "sensor b did not qualify the ball after it passed through a");
        Assert.Contains(reads, read => read.LatchA == CaptureLatchPhase.Latched);
        Assert.Equal(CaptureLatchPhase.Latched, reads[^1].LatchB);
        Assert.All(reads.Where(read => read.A != ResidencePhase.Outside), read => Assert.Equal(ResidencePhase.Outside, read.B));
        Assert.All(reads.Where(read => read.B != ResidencePhase.Outside), read => Assert.Equal(ResidencePhase.Outside, read.A));
    }

    private static WorkshopPuzzle GoalPuzzle(WorkshopGoal goal) =>
        new(new("test"), WorkshopPlacementMode.Manual, new(1f), default, goal, default, default, default);

    /// <summary>The rig's sensors on the listed frames (a, then b), all centred 0.8 m to +x of the root and 2 m above it.</summary>
    private static BundleEntry RigWithSensorsOn(int[] frames) =>
        TwoFrameRig("two_frame_rig", [.. frames.Select((frame, i) => Sensor(i == 0 ? SensorA : SensorB, frame, VolumeSide))]);

    /// <summary>The rotor launched at rest and weightless at its authored position moved by <paramref name="shift"/>, so nothing but
    /// the test moves it.</summary>
    private static (GpuBodyId Body, Vector3 Position, Vector3 Velocity) RotorAt(IPhysicsSceneDeclaration compiled, GpuBodyId rotor,
        Vector3 shift)
    {
        var row = compiled.Bodies.ToArray().Single(body => body.Id == rotor);
        return (rotor, new Vector3(row.Cell.X + row.Local.X, row.Cell.Y + row.Local.Y, row.Cell.Z + row.Local.Z) / 16f + shift, Vector3.Zero);
    }

    /// <summary>Q9 sensor installation (Sensors §3, Capture Target Selection). A <c>Captured</c> goal names an owner and a body, never
    /// a sensor, and an authored goal's target is always its owner's root body (owners retarget to instance ids), so a sensor on the
    /// rotor can never be the target's. Expected: with one sensor on the root (frame 0) the goal is admitted and solved once the ball
    /// rests in the volume past its 0.2 s dwell; with one sensor on the rotor (frame 1) the engine still latches that pair, but content
    /// admission refuses the goal and it is never solved; with both sensors it is refused as ambiguous. Failure: an admitted goal that
    /// can never be solved, or a goal that silently binds the first listed sensor.</summary>
    [Theory]
    [InlineData(new[] { 0 }, CaptureInstallation.Installed, null)]
    [InlineData(new[] { 1 }, CaptureInstallation.FrameIsNotTarget, AdmissionRefusal.CaptureFrameIsNotGoalTarget)]
    [InlineData(new[] { 0, 1 }, CaptureInstallation.AmbiguousSensor, AdmissionRefusal.AmbiguousCaptureSensor)]
    public void ACapturedGoalIsAdmittedOnlyWhenItsOwnersOneSensorRidesTheGoalTarget(int[] frames, CaptureInstallation expected,
        AdmissionRefusal? refusal)
    {
        var entry = RigWithSensorsOn(frames);
        var (physics, ports) = Install(entry);
        using (physics)
        using (ports)
        {
            var centre = RigAt + new Vector3(VolumeSide, 2f, 0f);
            var goal = new WorkshopGoal(WorkshopGoalKind.Captured, Ball, Rig);
            var construction = Bench(entry, centre, GoalPuzzle(goal));
            // The goal names no scene row, so the scene is the construction's without its puzzle (a test puzzle is not in the catalogue).
            var compiled = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction with { Puzzle = default }, new(1, 2));
            var identities = construction.Instances.Identities;
            Assert.Equal(expected, WorkshopGoalEvaluator.Installation(goal, identities, compiled, out var pair));
            if (refusal is null) PuzzleDefinitionReader.CheckCapture(construction, compiled, "test");
            else
            {
                var refused = Assert.Throws<InvalidDataException>(() => PuzzleDefinitionReader.CheckCapture(construction, compiled, "test"));
                Assert.StartsWith("Puzzle 'test', field 'goal'", refused.Message);
                Assert.Equal(refusal, Assert.IsType<AdmissionRefusedException>(refused.InnerException).Reason);
            }
            if (expected == CaptureInstallation.AmbiguousSensor) return;

            // The ball at rest in the volume for 0.5 s, more than twice the dwell.
            var rotor = identities[Rig].Hinges.Single().Body;
            var end = PassageWorlds.Launched(compiled, [(Ball, centre, Vector3.Zero), RotorAt(compiled, rotor, Vector3.Zero)]).Step(60);
            var captures = PhysicsGpuAbi.ReadCaptures(end.Interactions);
            Assert.True(captures.TryGet(pair, out var latch) && latch.Phase == CaptureLatchPhase.Latched,
                "the engine did not latch the ball resting in the owner's one volume");
            Assert.Equal(expected == CaptureInstallation.Installed, WorkshopGoalEvaluator.Capture(goal, captures, identities, compiled).HasValue);
        }
    }

    /// <summary>Q9 at the scene install boundary, where a lesson's or a save's goal is installed. The first lesson is admitted with the
    /// rig as its receiver, one sensor on its root; then the receiver's declaration changes before the goal is installed. Expected: a
    /// receiver whose sensors could never satisfy the goal (several, or one riding its rotor) is refused as a puzzle-settings edit
    /// whose cause carries the typed admission reason; one sensor on the root installs; a receiver with no sensor installs too, the
    /// goal waiting as it does for a receiver not placed yet. Failure: an uninstallable goal installs and silently never completes,
    /// or a receiver without a sensor blocks the scene.</summary>
    [Theory]
    [InlineData(new int[0], null)]
    [InlineData(new[] { 0 }, null)]
    [InlineData(new[] { 1 }, AdmissionRefusal.CaptureFrameIsNotGoalTarget)]
    [InlineData(new[] { 0, 1 }, AdmissionRefusal.AmbiguousCaptureSensor)]
    public void InstallingACapturedGoalRefusesAnOwnerWhoseSensorsCouldNeverSatisfyIt(int[] frames, AdmissionRefusal? refusal)
    {
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        var id = new PuzzleId("first_principles");
        var admitted = RigWithSensorsOn([0]);
        PuzzleDefinition definition;
        var (physics, ports) = Install(admitted);
        using (physics)
        using (ports)
        {
            var lesson = JsonNode.Parse(File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json")))!.AsArray()
                .Single(row => row!["id"]!.GetValue<string>() == "first_principles")!.DeepClone();
            var receiver = lesson["placements"]![1]!["instance"]!; // fixture_2, the goal's target
            receiver["part"] = admitted.Metadata.Id;
            receiver["parameters"] = new JsonObject(admitted.Metadata.Parameters.Select(parameter =>
                KeyValuePair.Create(parameter.Key, (JsonNode?)JsonValue.Create(parameter.Default))));
            receiver["assistance_bindings"] = new JsonArray(); // the Basket's bind Basket parameters the rig does not declare
            definition = PuzzleCatalogue.ReadDefinitions(core, bundle, new JsonArray(lesson).ToJsonString())[id];
        }
        (physics, ports) = Install(RigWithSensorsOn(frames));
        using (physics)
        using (ports)
        using (PuzzleCatalogue.Scoped(new Dictionary<PuzzleId, PuzzleDefinition> { [id] = definition }))
        {
            var construction = PuzzleCatalogue.CreateSolution(definition, core.Supply, bundle, new(1), WorkshopCadenceSettings.Default(),
                new(1), new(.45f));
            ICompiledScene InstallScene() => WorkshopSceneCompiler.Compile(core, bundle, construction, new(1, 2), new(1));
            if (refusal is null)
            {
                var installed = InstallScene().Physics;
                var rig = installed.Bodies.ToArray().Where(body => body.Owner == construction.Puzzle.Goal.Target).Select(body => body.Id).ToHashSet();
                Assert.Equal(frames.Length, installed.Sensors.ToArray().Count(row => rig.Contains(row.Frame)));
                return;
            }
            var rejected = Assert.Throws<WorkshopEditRejectedException>(InstallScene);
            Assert.Equal(WorkshopEditRejection.PuzzleSettings, rejected.Reason);
            Assert.Equal(refusal, Assert.IsType<AdmissionRefusedException>(rejected.InnerException).Reason);
        }
    }

    /// <summary>A guide on <paramref name="frame"/> of the rig: a 3 m square region around its axis, 1 m deep below to 2 m above its
    /// position, support at its position with 0.1 m margin, saturating at 0.8 m/s².</summary>
    private static PlanarGuideDescriptor Guide(uint id, float x, int frame = 0) => new(new(id), new(frame), new(-1.5f, -.5f, -1.5f), new(1.5f, 2f, 1.5f),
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

    /// <summary>The ball's lateral (x, z) velocity 0.1 s after it is placed at rest at <paramref name="ball"/> beside the Windmill rig
    /// carrying one guide on its rotor (frame 1), 3.5 m to +x of its root, with the rotor held weightless at its authored pose moved
    /// by <paramref name="rotorShift"/>.</summary>
    private static Vector2 RotorGuidedLateralVelocity(Vector3 ball, Vector3 rotorShift)
    {
        var rig = TwoFrameRig("rotor_guide_rig");
        var entry = rig with
        {
            Metadata = rig.Metadata with { PaletteOrder = 953 },
            Mechanical = rig.Mechanical! with { PlanarGuides = [Guide(1, 3.5f, frame: 1)] }
        };
        Assert.Empty(BundleValidator.Validate([new(entry.Metadata.Id, entry)]));
        var (physics, ports) = Install(entry);
        using (physics)
        using (ports)
        {
            var construction = Bench(entry, ball);
            var compiled = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
            var rotor = construction.Instances.Identities[Rig].Hinges.Single().Body;
            Assert.Equal(rotor, Assert.Single(compiled.Guides.ToArray()).Frame); // setup precondition: the guide rides the rotor
            var end = PassageWorlds.Launched(compiled, [(Ball, ball, Vector3.Zero), RotorAt(compiled, rotor, rotorShift)]).Step(12);
            return new(end[Ball].Velocity.X, end[Ball].Velocity.Z);
        }
    }

    /// <summary>Q9 guides on a frame that moves. One guide rides the rig's rotor (frame 1), and the rotor is moved 4 m to +z of its
    /// authored pose. Expected: a ball 1.2 m off the guide's moved axis inside its moved region is centred toward that axis at the
    /// saturated 0.08 m/s after 0.1 s (the same ±0.01 m/s band as above), and a ball at the same place relative to the guide's
    /// authored pose gains no lateral speed (below a tenth of the guided response). Positive control: with the rotor at its authored
    /// pose, that authored place is guided. Failure: the guide was placed from the instance root or its authored pose instead of its
    /// frame body's current pose.</summary>
    [Fact]
    public void AGuideOnTheRotorFollowsTheRotorsPose()
    {
        var axis = RigAt + new Vector3(3.5f, 0f, 0f);
        var offAxis = new Vector3(1.2f, 2f, 0f);
        var shift = new Vector3(0f, 0f, 4f);

        var moved = RotorGuidedLateralVelocity(axis + shift + offAxis, shift);
        Assert.InRange(moved.Length(), .07f, .09f);
        Assert.True(moved.X < 0f, $"the ball moved away from the guide's moved axis: {moved}");

        var left = RotorGuidedLateralVelocity(axis + offAxis, shift);
        Assert.True(left.Length() < .008f, $"a ball where the moved guide no longer reaches gained lateral speed: {left}");

        var authored = RotorGuidedLateralVelocity(axis + offAxis, Vector3.Zero);
        Assert.InRange(authored.Length(), .07f, .09f);
        Assert.True(authored.X < 0f, $"the ball moved away from the guide's authored axis: {authored}");
    }
}
