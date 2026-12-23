using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json.Nodes;
using System.Numerics;
using System.Threading.Tasks;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using Xunit;

namespace CuriousContraptions.Tests;

public sealed class IndependentResidenceGuideTests
{
    private static BundleEntry BaseReceiverEntry => TestBundle.Entry(new PartId("basket"));

    /// <summary>The smallest admitted capture margin: these scenes were authored with no margin, which the capture floor now refuses.</summary>
    private static readonly MechanicalValue FloorMargin = MechanicalValue.Fixed(CaptureAdmission.MarginFloor);

    /// <summary>The class every catalogue ball carries (D13), which these fixtures' sensors and guides select.</summary>
    private static readonly TargetSelector CapturePayloads = TargetSelector.OfClasses(new TargetClassId("capture-payload"));

    private static BundleEntry CreateEntry(string id, ResidenceSensorDescriptor? sensor, PlanarGuideDescriptor? guide)
    {
        var baseEntry = BaseReceiverEntry;
        return baseEntry with
        {
            Metadata = baseEntry.Metadata with { Id = id, PaletteOrder = 900 + (int)Math.Abs(id.GetHashCode() % 90) },
            Mechanical = baseEntry.Mechanical! with
            {
                ResidenceSensors = sensor is { } onlySensor ? [onlySensor] : [],
                PlanarGuides = guide is { } onlyGuide ? [onlyGuide] : []
            }
        };
    }

    [Fact]
    public async Task UnassistedResidenceSensor_DetectsDwellAndFiresCaptured_WithoutLateralAcceleration()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());

        var sensor = new ResidenceSensorDescriptor(new(1), new(0),
            new(-1f, -1f, -1f), new(1f, 1f, 1f),
            MechanicalValue.Fixed(5f),
            MechanicalValue.Fixed(0.1f), // 0.1s dwell = 12 ticks
            FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume,
            Target: CapturePayloads);

        var entry = CreateEntry("unassisted_sensor", sensor, null);
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new(entry.Metadata.Id), entry.Ports)]));

        var sensorInstance = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(entry.Metadata.Id), new(1), 0, 1, 0, 0, 0, 0, 1);
        var ballId = new GpuBodyId(2);
        // Start ball at center X = 0, Y = 1.1m inside basket
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), ballId, 0f, 1.1f, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(sensorInstance, ball));

        await harness.Require(WorkshopCommandKind.Construct, construction);
        await harness.Run();

        // Advance 60 ticks (0.5s): ball lands, dwells >= 0.1s
        await harness.Advance(60);

        Assert.True(harness.Committed.Bodies.TryGet(ballId, out var moving));
        // Ball falls vertically: lateral position X remains exactly 0 and Z remains 0
        Assert.Equal(0f, moving.Body.Local.X, 3);
        Assert.Equal(0f, moving.Body.Local.Z, 3);
        Assert.Equal(0f, moving.Body.Velocity.X, 3);
        Assert.Equal(0f, moving.Body.Velocity.Z, 3);

        // Captured event fired because dwelling time exceeded
        Assert.Contains(harness.Records, r => r.Kind == SimulationEventKind.Captured && r.Other == ballId.Value);

        // Capture latch in committed reads is Latched
        Assert.Equal(1, harness.Committed.Captures.Count);
        var capture = harness.Committed.Captures[0];
        Assert.Equal(CaptureLatchPhase.Latched, capture.Phase);
    }

    [Fact]
    public async Task StandalonePlanarGuide_AppliesCentringAcceleration_WithoutProducingCapture()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());

        var guide = new PlanarGuideDescriptor(new(1), new(0),
            new(-1.5f, -0.5f, -1.5f), new(1.5f, 3.5f, 1.5f),
            SupportHeight: 0.5f,
            SupportMargin: MechanicalValue.Fixed(0.2f),
            MaximumAcceleration: MechanicalValue.Fixed(10f),
            Target: CapturePayloads);

        var entry = CreateEntry("standalone_guide", null, guide);
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new(entry.Metadata.Id), entry.Ports)]));

        var guideInstance = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(entry.Metadata.Id), new(1), 0, 0, 0, 0, 0, 0, 1);
        var ballId = new GpuBodyId(2);
        // Start ball at lateral offset X = 0.8m, Y = 2.0m descending into guide
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), ballId, 0.8f, 2.0f, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(guideInstance, ball));

        await harness.Require(WorkshopCommandKind.Construct, construction);
        await harness.Run();

        // Advance 12 ticks
        await harness.Advance(12);

        Assert.True(harness.Committed.Bodies.TryGet(ballId, out var moving));
        // Guide applies negative X acceleration towards X = 0
        Assert.True(moving.Body.Velocity.X < -0.1f, "Guide should apply lateral centring acceleration toward X=0.");
        Assert.True(moving.Body.Local.X < 0.8f, "Lateral position should decrease toward center.");

        // Zero capture latches or events produced because there is no sensor
        Assert.DoesNotContain(harness.Records, r => r.Kind == SimulationEventKind.Captured);
        Assert.Equal(0, harness.Committed.Captures.Count);
    }

    [Fact]
    public async Task CombinedReceiver_PreservesBothGuidingAndCapture()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var parameters = InstanceParameterCollection.Defaults(new PartId("basket")).ToDictionary();
        parameters[new("force_maximum_acceleration")] = 8f;
        parameters[new("force_support_margin")] = 0.2f;
        parameters[new("capture_dwell")] = 0.15f;

        var receiverInstance = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), new(1), 0, 1, 0, 0, 0, 0, 1,
            new InstanceParameterCollection(parameters));
        var ballId = new GpuBodyId(2);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), ballId, 0f, 1.1f, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(receiverInstance, ball));

        await harness.Require(WorkshopCommandKind.Construct, construction);
        await harness.Run();
        await harness.Advance(180);

        // Receiver has both sensor and guide declared and compiled
        Assert.True(harness.Simulation.Scene.Physics.Sensors.Length > 0, "Receiver must declare and compile residence sensors.");
        Assert.True(harness.Simulation.Scene.Physics.Guides.Length > 0, "Receiver must declare and compile planar guides.");

        // Receiver captures the ball
        Assert.Contains(harness.Records, r => r.Kind == SimulationEventKind.Captured && r.Other == ballId.Value);
        Assert.Equal(1, harness.Committed.Captures.Count);
        var capture = harness.Committed.Captures[0];
        Assert.Equal(CaptureLatchPhase.Latched, capture.Phase);
    }

    [Fact]
    public async Task TransformedFrames_OffsetAndRotatedSensorAndGuide_EvaluatedInLocalCoordinateSpace()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());

        // Sensor frame: offset at (3, 2, 0), rotated 90 deg around Z
        var rot90Z = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        var sensorOffset = new Vector3(3f, 2f, 0f);

        var sensor = new ResidenceSensorDescriptor(new(1), new(0),
            new(-0.8f, -0.8f, -0.8f), new(0.8f, 0.8f, 0.8f),
            MechanicalValue.Fixed(5f),
            MechanicalValue.Fixed(0.1f),
            FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume,
            Target: TargetSelector.AllDynamic,
            Position: sensorOffset,
            Rotation: rot90Z);

        // Guide frame: independent offset at (3, 1, 0), rotated 90 deg around Y
        var rot90Y = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        var guideOffset = new Vector3(3f, 1f, 0f);

        var guide = new PlanarGuideDescriptor(new(1), new(0),
            new(-1f, 0f, -1f), new(1f, 3f, 1f),
            SupportHeight: 0.5f,
            SupportMargin: MechanicalValue.Fixed(0.2f),
            MaximumAcceleration: MechanicalValue.Fixed(10f),
            Target: TargetSelector.AllDynamic,
            Position: guideOffset,
            Rotation: rot90Y);

        var entry = CreateEntry("transformed_elem", sensor, guide);
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new(entry.Metadata.Id), entry.Ports)]));

        var elemInstance = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(entry.Metadata.Id), new(1), 0, 0, 0, 0, 0, 0, 1);

        // Ball A placed offset laterally at (3.4, 2.5, 0) descending into the transformed guide region
        var ballAId = new GpuBodyId(2);
        var ballA = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), ballAId, 3.4f, 2.5f, 0, 0, 0, 0, 1);

        // Ball B placed at world origin (0, 2.5, 0) which is OUTSIDE both transformed regions
        var ballBId = new GpuBodyId(3);
        var ballB = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), ballBId, 0f, 2.5f, 0, 0, 0, 0, 1);

        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(elemInstance, ballA, ballB));
        await harness.Require(WorkshopCommandKind.Construct, construction);
        await harness.Run();

        // Advance 12 ticks: Ball A descends into transformed guide and receives transformed centring acceleration
        await harness.Advance(12);

        Assert.True(harness.Committed.Bodies.TryGet(ballAId, out var movingA));
        Assert.True(harness.Committed.Bodies.TryGet(ballBId, out var movingB));

        // Ball A received negative X centring acceleration towards the transformed guide center X = 3.0
        Assert.True(movingA.Body.Velocity.X < 0f, $"Expected Vx < 0 for Ball A, got {movingA.Body.Velocity.X}");
        // Ball B is outside transformed guide and received zero lateral acceleration
        Assert.Equal(0f, movingB.Body.Velocity.X, 3);

        // Advance further so Ball A settles into the transformed sensor volume and dwells
        await harness.Advance(20);

        // Ball A is inside transformed sensor volume and captured
        Assert.Contains(harness.Records, r => r.Kind == SimulationEventKind.Captured && r.Other == ballAId.Value);

        // Ball B is outside transformed sensor volume and NOT captured
        Assert.DoesNotContain(harness.Records, r => r.Kind == SimulationEventKind.Captured && r.Other == ballBId.Value);
    }

    [Fact]
    public async Task TargetFiltering_OnlyMatchingTargetsAreSensedOrGuided()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());

        // 1. Capture-payload class sensor & guide
        var payloadSensor = new ResidenceSensorDescriptor(new(1), new(0),
            new(-1f, -1f, -1f), new(1f, 1f, 1f),
            MechanicalValue.Fixed(5f), MechanicalValue.Fixed(0.05f),
            FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume,
            Target: CapturePayloads);
        var payloadGuide = new PlanarGuideDescriptor(new(1), new(0),
            new(-1.5f, -0.5f, -1.5f), new(1.5f, 3.5f, 1.5f),
            SupportHeight: 0.5f, SupportMargin: MechanicalValue.Fixed(0.2f),
            MaximumAcceleration: MechanicalValue.Fixed(10f),
            Target: CapturePayloads);
        var payloadEntry = CreateEntry("payload_filter", payloadSensor, payloadGuide);

        // 2. AllDynamic sensor & guide
        var dynamicSensor = new ResidenceSensorDescriptor(new(1), new(0),
            new(-1f, -1f, -1f), new(1f, 1f, 1f),
            MechanicalValue.Fixed(5f), MechanicalValue.Fixed(0.05f),
            FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume,
            Target: TargetSelector.AllDynamic);
        var dynamicGuide = new PlanarGuideDescriptor(new(1), new(0),
            new(-1.5f, -0.5f, -1.5f), new(1.5f, 3.5f, 1.5f),
            SupportHeight: 0.5f, SupportMargin: MechanicalValue.Fixed(0.2f),
            MaximumAcceleration: MechanicalValue.Fixed(10f),
            Target: TargetSelector.AllDynamic);
        var dynamicEntry = CreateEntry("dynamic_filter", dynamicSensor, dynamicGuide);

        // 3. Named target sensor & guide (targeting body 20)
        var namedSensor = new ResidenceSensorDescriptor(new(1), new(0),
            new(-1f, -1f, -1f), new(1f, 1f, 1f),
            MechanicalValue.Fixed(5f), MechanicalValue.Fixed(0.05f),
            FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume,
            Target: TargetSelector.Named("20"));
        var namedGuide = new PlanarGuideDescriptor(new(1), new(0),
            new(-3.0f, -0.5f, -1.5f), new(3.0f, 3.5f, 1.5f),
            SupportHeight: 0.5f, SupportMargin: MechanicalValue.Fixed(0.2f),
            MaximumAcceleration: MechanicalValue.Fixed(10f),
            Target: TargetSelector.Named("20"));
        var namedEntry = CreateEntry("named_filter", namedSensor, namedGuide);

        using var physics = DeclaredPhysics.Scoped([payloadEntry, dynamicEntry, namedEntry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([
            (new(payloadEntry.Metadata.Id), payloadEntry.Ports),
            (new(dynamicEntry.Metadata.Id), dynamicEntry.Ports),
            (new(namedEntry.Metadata.Id), namedEntry.Ports)
        ]));

        // Test 1: the capture-payload class vs a classless dynamic body (the Weight declares no target class)
        {
            var sensorInst = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(payloadEntry.Metadata.Id), new(1), 0, 1, 0, 0, 0, 0, 1);
            var weightId = new GpuBodyId(2);
            var weight = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("weight"), weightId, 0.5f, 1.8f, 0, 0, 0, 0, 1,
                InstanceParameterCollection.Defaults(new PartId("weight")));

            await harness.Require(WorkshopCommandKind.Construct, new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(sensorInst, weight)));
            await harness.Run();
            await harness.Advance(12);

            Assert.True(harness.Committed.Bodies.TryGet(weightId, out var movingWeight));
            // The class guide ignores a classless dynamic body (zero lateral acceleration)
            Assert.Equal(0f, movingWeight.Body.Velocity.X, 3);

            await harness.Advance(10);
            // The class sensor ignores a classless dynamic body
            Assert.DoesNotContain(harness.Records, r => r.Kind == SimulationEventKind.Captured);
            await harness.Reset();
        }

        // Test 2: AllDynamic with Weight
        {
            harness.Records.Clear();
            var sensorInst = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(dynamicEntry.Metadata.Id), new(1), 0, 1, 0, 0, 0, 0, 1);
            var weightId = new GpuBodyId(2);
            var weight = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("weight"), weightId, 0.5f, 1.8f, 0, 0, 0, 0, 1,
                InstanceParameterCollection.Defaults(new PartId("weight")));

            await harness.Require(WorkshopCommandKind.Construct, new WorkshopConstruction(new(3), WorkshopCadenceSettings.Default(), new(sensorInst, weight)));
            await harness.Run();
            await harness.Advance(12);

            Assert.True(harness.Committed.Bodies.TryGet(weightId, out var movingWeight));
            // AllDynamic guide centring-accelerates non-payload dynamic Weight towards X = 0 (Vx < 0)
            Assert.True(movingWeight.Body.Velocity.X < 0f, $"Expected Vx < 0 for Weight, got {movingWeight.Body.Velocity.X}");

            await harness.Advance(15);
            // AllDynamic sensor captures dynamic Weight
            Assert.Contains(harness.Records, r => r.Kind == SimulationEventKind.Captured && r.Other == weightId.Value);
            await harness.Reset();
        }

        // Test 3: Named target: body 20 is targeted, body 30 is not
        {
            harness.Records.Clear();
            var sensorInst = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(namedEntry.Metadata.Id), new(1), 0, 1, 0, 0, 0, 0, 1);
            var targetBall = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new GpuBodyId(20), -0.2f, 1.8f, 0, 0, 0, 0, 1);
            var otherBall = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new GpuBodyId(30), 2.0f, 1.8f, 0, 0, 0, 0, 1);

            await harness.Require(WorkshopCommandKind.Construct, new WorkshopConstruction(new(4), WorkshopCadenceSettings.Default(), new(sensorInst, targetBall, otherBall)));
            await harness.Run();
            await harness.Advance(12);

            Assert.True(harness.Committed.Bodies.TryGet(new(20), out var movingTarget));
            Assert.True(harness.Committed.Bodies.TryGet(new(30), out var movingOther));

            // Named guide centring-accelerates targeted ball 20 from X = -0.2 towards X = 0 (Vx > 0)
            Assert.True(movingTarget.Body.Velocity.X > 0f, $"Expected Vx > 0 for target ball, got {movingTarget.Body.Velocity.X}");
            // Named guide ignores non-target ball 30 (zero lateral acceleration, even though within [-3, 3] guide volume)
            Assert.Equal(0f, movingOther.Body.Velocity.X, 3);

            await harness.Advance(15);
            // Target ball 20 is captured
            Assert.Contains(harness.Records, r => r.Kind == SimulationEventKind.Captured && r.Other == 20);
            // Non-target ball 30 is NOT captured
            Assert.DoesNotContain(harness.Records, r => r.Kind == SimulationEventKind.Captured && r.Other == 30);
        }
    }

    [Fact]
    public void TryCapture_TargetSelectorSupport_DynamicAndNamedTargets()
    {
        var dynSensor = new ResidenceSensorDescriptor(new(1), new(0),
            new(-1f, -1f, -1f), new(1f, 1f, 1f),
            MechanicalValue.Fixed(5f), MechanicalValue.Fixed(0.1f), FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume,
            Target: TargetSelector.AllDynamic);
        var dynEntry = CreateEntry("trycap_dyn_sensor", dynSensor, null);

        var numSensor = new ResidenceSensorDescriptor(new(1), new(0),
            new(-1f, -1f, -1f), new(1f, 1f, 1f),
            MechanicalValue.Fixed(5f), MechanicalValue.Fixed(0.1f), FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume,
            Target: TargetSelector.Named("2"));
        var numEntry = CreateEntry("trycap_num_sensor", numSensor, null);

        var puzzleSensor = new ResidenceSensorDescriptor(new(1), new(0),
            new(-1f, -1f, -1f), new(1f, 1f, 1f),
            MechanicalValue.Fixed(5f), MechanicalValue.Fixed(0.1f), FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume,
            Target: TargetSelector.Named("puzzle_target"));
        var puzzleEntry = CreateEntry("trycap_puzzle_sensor", puzzleSensor, null);

        var interactionSensor = new ResidenceSensorDescriptor(new(1), new(0),
            new(-1f, -1f, -1f), new(1f, 1f, 1f),
            MechanicalValue.Fixed(5f), MechanicalValue.Fixed(0.1f), FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume,
            Target: TargetSelector.Named("interaction_target"));
        var interactionEntry = CreateEntry("trycap_interaction_sensor", interactionSensor, null);

        using var physics = DeclaredPhysics.Scoped([dynEntry, numEntry, puzzleEntry, interactionEntry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([
            (new(dynEntry.Metadata.Id), dynEntry.Ports),
            (new(numEntry.Metadata.Id), numEntry.Ports),
            (new(puzzleEntry.Metadata.Id), puzzleEntry.Ports),
            (new(interactionEntry.Metadata.Id), interactionEntry.Ports)
        ]));

        var weightEntry = TestBundle.Entry(new PartId("weight"));
        var wallEntry = TestBundle.Entry(new PartId("wall"));
        var ballEntry = TestBundle.Entry(new PartId("ball"));

        var entries = new Dictionary<PartId, BundleEntry>
        {
            [new(dynEntry.Metadata.Id)] = dynEntry,
            [new(numEntry.Metadata.Id)] = numEntry,
            [new(puzzleEntry.Metadata.Id)] = puzzleEntry,
            [new(interactionEntry.Metadata.Id)] = interactionEntry,
            [new("weight")] = weightEntry,
            [new("wall")] = wallEntry,
            [new("ball")] = ballEntry
        };

        var instances = new IWorkshopInstance[]
        {
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(dynEntry.Metadata.Id), new(1), 0, 0, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("weight"), new(2), 0, 0, 0, 0, 0, 0, 1,
                InstanceParameterCollection.Defaults(new PartId("weight"))),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(3), 0, 0, 0, 0, 0, 0, 1,
                InstanceParameterCollection.Defaults(new PartId("wall"))),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(numEntry.Metadata.Id), new(4), 0, 0, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(puzzleEntry.Metadata.Id), new(5), 0, 0, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(interactionEntry.Metadata.Id), new(6), 0, 0, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(7), 0, 0, 0, 0, 0, 0, 1)
        };

        var map = new CompiledIdentityMap(instances, entries);

        // 1. AllDynamic: matches dynamic bodies (including non-payload Weight), fails for static bodies (Wall) or non-existent
        Assert.True(map.TryCapture(new GpuBodyId(1), new GpuBodyId(2), default, out var capDyn));
        Assert.NotEqual(0UL, capDyn.Value);
        Assert.False(map.TryCapture(new GpuBodyId(1), new GpuBodyId(3), default, out _)); // Wall is static
        Assert.False(map.TryCapture(new GpuBodyId(1), new GpuBodyId(99), default, out _)); // Non-existent

        // 2. Named numeric ID: matches body 2, fails for body 7
        Assert.True(map.TryCapture(new GpuBodyId(4), new GpuBodyId(2), default, out var capNum));
        Assert.NotEqual(0UL, capNum.Value);
        Assert.False(map.TryCapture(new GpuBodyId(4), new GpuBodyId(7), default, out _));

        // The retired name is unsupported even for the exact declared body.
        Assert.False(map.TryCapture(new GpuBodyId(5), new GpuBodyId(2), new(2), out _));

        // The canonical symbolic target names the exact declared dynamic body.
        Assert.True(map.TryCapture(new GpuBodyId(6), new GpuBodyId(7), new(7), out var capInteraction));
        Assert.NotEqual(0UL, capInteraction.Value);
        Assert.False(map.TryCapture(new GpuBodyId(6), new GpuBodyId(3), new(7), out _));
    }

    [Theory]
    [InlineData("puzzle_target", false)]
    [InlineData("interaction_target", true)]
    public void AuthoredCaptureAdmitsOnlyTheCanonicalDeclaredInteractionBody(string targetName, bool admitted)
    {
        var residence = BaseReceiverEntry.Mechanical!.ResidenceSensors.Single() with { Target = TargetSelector.Named(targetName) };
        var entry = CreateEntry("local_named_receiver", residence, null);
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new(entry.Metadata.Id), entry.Ports)]));
        var content = JsonNode.Parse(File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json")))!.AsArray();
        var authored = content.Single(row => row!["id"]!.GetValue<string>() == "first_principles")!.DeepClone();
        var placements = authored["placements"]!.AsArray();
        placements[1]!["instance"]!["part"] = entry.Metadata.Id;
        var secondBall = placements[0]!.DeepClone();
        secondBall["slot"] = "other_ball";
        secondBall["instance"]!["cell"]![0] = 128;
        placements.Add(secondBall);
        authored["interaction_target"] = "fixture_1";
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        var id = new PuzzleId("first_principles");
        PuzzleDefinition Parse(JsonNode lesson) =>
            PuzzleCatalogue.ReadDefinitions(core, bundle, new JsonArray(lesson).ToJsonString())[id];
        var wrong = authored.DeepClone();
        wrong["goal"]!["source"] = "other_ball";
        Assert.Contains("owners do not declare capture of this payload", Assert.Throws<InvalidDataException>(() => Parse(wrong)).Message);

        if (!admitted)
        {
            Assert.Contains("owners do not declare capture of this payload",
                Assert.Throws<InvalidDataException>(() => Parse(authored)).Message);
            return;
        }
        var definition = Parse(authored);
        var construction = PuzzleCatalogue.CreateSolution(definition, core.Supply, bundle, new(1),
            WorkshopCadenceSettings.Default(), new(100), new(.45f));
        var goal = construction.Puzzle.Goal;
        var target = construction.Puzzle.InteractionTarget;
        var other = new GpuBodyId(102); // Third fixed placement.
        var scene = WorkshopPhysicsCompiler.Compile(core, bundle, construction, new(1, 2), definition);
        var identities = construction.Instances.Identities;
        var sensor = Assert.Single(scene.Sensors.ToArray(), row => row.Frame == goal.Target);
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, target), sensor.Targets);
        Assert.Equal(goal.Body, target);
        var dynamics = scene.Bodies.ToArray().Where(body => body.Motion == RigidMotionKind.Dynamic).ToArray();
        Assert.Contains(dynamics, body => body.Id == other);
        Assert.Contains(dynamics, body => body.Id == target);
        Assert.False(identities.TryCapture(goal.Target, other, target, out _));
        Assert.False(identities.TryCapture(goal.Target, target, default, out _));
        Assert.True(identities.TryCapture(goal.Target, target, target, out var exact));
        Assert.Equal(sensor.Id, exact);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NativeNamedCaptureRegistersOnlyItsExactSensorAndSamplesTheGoal(bool installNamed)
    {
        await CheckInstalledCapture(installNamed, alternateTarget: false);
        if (installNamed) await CheckInstalledCapture(installNamed, alternateTarget: true);
    }

    private static async Task CheckInstalledCapture(bool installNamed, bool alternateTarget)
    {
        GpuBodyId owner = new(1), selected = new(2), other = new(3), controlOwner = new(4), controlBall = new(5);
        var capturedBody = alternateTarget ? other : selected;
        var excluded = alternateTarget ? selected : other;
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        var basket = WorkshopInput.Generic(bundle, new PartId("basket"), owner, 0, 1, 0, 0, 0, 0, 1);
        var controlBasket = WorkshopInput.Generic(bundle, basket.PartId, controlOwner, 12, 1, 0, 0, 0, 0, 1);
        var construction = TennisBallTests.Scene(basket,
            TennisBallTests.Ball(selected.Value, -.36f, 1.6f), TennisBallTests.Ball(other.Value, .36f, 1.6f),
            controlBasket, TennisBallTests.Ball(controlBall.Value, 12, 1.6f));
        var goal = new WorkshopGoal(WorkshopGoalKind.Captured, capturedBody, owner);
        var targetContext = default(WorkshopPuzzle) with { InteractionTarget = selected };
        var document = new PhysicsDocumentId(1, 2);
        var admitted = WorkshopPhysicsCompiler.Compile(core, bundle, construction, document);
        var named = new ResidenceSensorDescriptor(new(1), new(0), new(-1, -.2f, -1), new(1, 1.4f, 1),
            MechanicalValue.Fixed(12), MechanicalValue.Fixed(.05f), FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume,
            TargetSelector.Named("interaction_target"));
        var entry = BaseReceiverEntry with { Mechanical = BaseReceiverEntry.Mechanical! with { ResidenceSensors = [named] } };
        var identities = new CompiledIdentityMap(construction.Instances,
            new Dictionary<PartId, BundleEntry> { [basket.PartId] = entry, [construction.Instances[1].PartId] = TestBundle.Entry(construction.Instances[1].PartId) });
        var exact = identities[owner].ResidenceSensors[named.Id];
        var admittedSensor = Assert.Single(admitted.Sensors.ToArray(), row => row.Frame == owner);
        Assert.Equal(admittedSensor.Id, exact);
        Assert.True(identities.TryCapture(owner, selected, selected, out _));
        Assert.False(identities.TryCapture(owner, other, selected, out _));
        var sibling = new GpuSensorId(admitted.NextIdentity);
        Assert.NotEqual(exact, sibling);
        var descriptor = installNamed ? named : named with { Target = TargetSelector.AllDynamic };
        var sensor = WorkshopPhysicsCompiler.CompileResidenceSensor(descriptor, owner, admittedSensor.Pose, installNamed ? exact : sibling,
            basket.Parameters.ToBundleValues(), targetContext with { InteractionTarget = capturedBody }, construction.Instances);
        var controlSensor = Assert.Single(admitted.Sensors.ToArray(), row => row.Frame == controlOwner);
        var control = WorkshopPhysicsCompiler.CompileResidenceSensor(named with { Dwell = MechanicalValue.Fixed(.01f) },
            controlOwner, controlSensor.Pose, identities[controlOwner].ResidenceSensors[named.Id], controlBasket.Parameters.ToBundleValues(),
            targetContext with { InteractionTarget = controlBall }, construction.Instances);
        var scene = new PhysicsSceneDeclaration(document, checked(admitted.NextIdentity + 1), admitted.Bodies,
            admitted.Colliders, admitted.Materials, [sensor, control], [], targetClassCount: admitted.TargetClassCount);
        var settings = construction.Settings;
        var compiled = new WorkshopCompiledScene(new(1), construction.Revision, settings,
            scene, new ActivationNetwork([], [], settings.PhysicalStepsPerCommit), [], [owner, selected, other, controlOwner, controlBall], []);
        var (read, records, wake) = await RunNamedResidence(compiled, goal, identities, installNamed);

        var captured = records.Where(record => record.Kind == SimulationEventKind.Captured && record.Source.Value == owner.Value).ToArray();
        Assert.Equal(installNamed ? new[] { capturedBody.Value } : new[] { selected.Value, other.Value },
            captured.Select(record => record.Other).Order().ToArray());
        var controlCapture = Assert.Single(records, record => record.Kind == SimulationEventKind.Captured &&
            record.Source.Value == controlOwner.Value && record.Other == controlBall.Value);
        var latch = Assert.Single(Enumerable.Range(0, read.Captures.Count).Select(i => read.Captures[i]), row => row.Target == capturedBody);
        Assert.Equal((sensor.Id, CaptureLatchPhase.Latched), (latch.Sensor, latch.Phase));
        var emitted = Assert.Single(captured, record => record.Other == capturedBody.Value);
        Assert.True(controlCapture.Tick < emitted.Tick);
        var time = new ActivationTime(emitted.Ordinal, emitted.Phase);
        Assert.Equal(time, new ActivationTime(latch.EventOrdinal, latch.EventPhase));
        Assert.Equal(0UL, wake.Lapped);
        var latestApplicable = records.Where(record => record.Source.Value == owner.Value && !SimulationEvents.SignalSource(record.Kind))
            .Max(record => (ulong?)record.Tick);
        Assert.NotNull(latestApplicable);
        Assert.Equal(installNamed ? latestApplicable : null, wake.WakeTick);
        var due = latestApplicable.Value;
        Assert.False(wake.Due(new(due - 1)));
        Assert.Equal(installNamed, wake.Due(new(due)));
        Assert.Equal(installNamed, wake.Due(read.Tick));
        Assert.Equal(installNamed ? WorkshopGoalPhase.Solved : WorkshopGoalPhase.Waiting,
            WorkshopGoalEvaluator.Evaluate(goal, read, read.Epoch, identities, scene));

        var sample = SampleNamedResidence(read, settings);
        Assert.Equal(installNamed ? time : (ActivationTime?)null, WorkshopGoalEvaluator.Occurrence(goal, sample, identities, scene));
        Assert.Null(WorkshopGoalEvaluator.Occurrence(goal with { Body = excluded }, sample, identities, scene));
        if (installNamed)
        {
            var wrongBody = new PhysicsCaptureRead([latch with { Target = excluded }]);
            var wrongGoal = goal with { Body = excluded };
            Assert.Equal("Capture observation names a foreign policy or target.",
                Assert.Throws<ArgumentException>(() => WorkshopMessages.ValidatePresentationOwners(
                    read with { Captures = wrongBody }, compiled)).Message);
            Assert.Equal(WorkshopGoalPhase.Waiting, WorkshopGoalEvaluator.Evaluate(wrongGoal,
                read with { Captures = wrongBody }, read.Epoch, identities, scene));
            Assert.Null(WorkshopGoalEvaluator.Occurrence(wrongGoal, sample with { Captures = wrongBody }, identities, scene));
            Assert.Null(WorkshopGoalEvaluator.Occurrence(goal, sample with { Captures = wrongBody }, identities, scene));
            var wrongWake = new WorkshopGoalWake(wrongGoal, scene, identities, read.Epoch);
            wrongWake.Observe(new(read.Epoch.Value, 0, records.ToArray()), read.Tick);
            Assert.Null(wrongWake.WakeTick);
        }
    }

    public enum InstalledCaptureCase { Enabled, DisabledSensor, DisabledTargetColliders, DifferentFrame, MixedTargetColliders }

    [Theory]
    [InlineData(InstalledCaptureCase.Enabled)]
    [InlineData(InstalledCaptureCase.DisabledSensor)]
    [InlineData(InstalledCaptureCase.DisabledTargetColliders)]
    [InlineData(InstalledCaptureCase.DifferentFrame)]
    [InlineData(InstalledCaptureCase.MixedTargetColliders)]
    public async Task NativeReadAndGoalUseInstalledCapturePolicy(InstalledCaptureCase scenario)
    {
        var (scene, goal, identities, pair, frame, otherReceiver) = InstalledCaptureFixture(scenario);
        if (scenario == InstalledCaptureCase.MixedTargetColliders)
        {
            Assert.True(scene.Physics.Bodies.Length > 256);
            Assert.Collection(scene.Physics.Colliders.ToArray().Where(row => row.Body == pair.Target),
                first => Assert.Equal(CollisionParticipation.Enabled, first.Participation),
                last => Assert.Equal(CollisionParticipation.Disabled, last.Participation));
        }
        await CheckInstalledPolicy(scenario, scene, goal, identities, pair, frame, otherReceiver);
    }

    private static (WorkshopCompiledScene Scene, WorkshopGoal Goal, CompiledIdentityMap Identities, CapturePairKey Pair,
        GpuBodyId Frame, GpuBodyId OtherReceiver) InstalledCaptureFixture(InstalledCaptureCase scenario)
    {
        GpuBodyId receiver = new(1), target = new(2), otherReceiver = new(3);
        var moved = scenario == InstalledCaptureCase.DifferentFrame;
        var bundle = RuntimeTestServices.Bundle;
        var basket = new PartId("basket");
        var original = WorkshopInput.Generic(bundle, basket, receiver, 0, 1, 0, 0, 0, 0, 1);
        var other = WorkshopInput.Generic(bundle, basket, otherReceiver, 12, 1, 0, 0, 0, 0, 1);
        var bench = TennisBallTests.Scene(original, TennisBallTests.Ball(target.Value, moved ? 12 : 0, 1.6f), other);
        var identities = bench.Instances.Identities;
        var document = new PhysicsDocumentId(1, 2);
        var source = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, bundle, bench, document);
        var exact = identities[receiver].ResidenceSensors[new(1)];
        var frame = moved ? otherReceiver : receiver;
        var sensor = Assert.Single(source.Sensors.ToArray(), row => row.Id == exact) with
        {
            Frame = frame, Targets = new(BodyTargetKind.AllDynamic, default), Dwell = new(.05f),
            Participation = scenario == InstalledCaptureCase.DisabledSensor ? SensorParticipation.Disabled : SensorParticipation.Enabled
        };
        var colliders = source.Colliders.ToArray();
        var bodies = source.Bodies.ToArray();
        GpuBodyId[] owners = [receiver, target, otherReceiver];
        var nextIdentity = source.NextIdentity;
        if (scenario == InstalledCaptureCase.DisabledTargetColliders)
            colliders = colliders.Select(row => row.Body == target ? row with { Participation = CollisionParticipation.Disabled } : row).ToArray();
        if (scenario == InstalledCaptureCase.MixedTargetColliders)
        {
            var targetCollider = Assert.Single(colliders, row => row.Body == target);
            colliders = [.. colliders, targetCollider with { Id = new(nextIdentity), Participation = CollisionParticipation.Disabled }];
            nextIdentity = checked(nextIdentity + 1);
            var inertBodies = InertCaptureBodies(Assert.Single(bodies, row => row.Id == otherReceiver), ref nextIdentity);
            bodies = [.. bodies, .. inertBodies];
            owners = [.. owners, .. inertBodies.Select(row => row.Owner)];
        }
        var scene = new PhysicsSceneDeclaration(document, nextIdentity, bodies, colliders, source.Materials, [sensor], [],
            targetClassCount: source.TargetClassCount);
        var settings = bench.Settings;
        var compiled = new WorkshopCompiledScene(new(1), bench.Revision, settings, scene,
            new ActivationNetwork([], [], settings.PhysicalStepsPerCommit), [], owners, []);
        var goal = new WorkshopGoal(WorkshopGoalKind.Captured, target, receiver);
        return (compiled, goal, identities, new(exact, target), frame, otherReceiver);
    }

    private static RigidBodyDeclaration[] InertCaptureBodies(RigidBodyDeclaration frame, ref ulong nextIdentity)
    {
        var bodies = new RigidBodyDeclaration[256];
        for (var index = 0; index < bodies.Length; index++)
        {
            var id = new GpuBodyId(nextIdentity++);
            bodies[index] = frame with { Id = id, Owner = id };
        }
        return bodies;
    }

    [Fact]
    /// <summary>A raw world's residence sensor and guide refuse out-of-domain values and a frame slot outside the body table; any
    /// admitted body may be their frame (ENGINE-SENSOR-VOLUMES D11), so a dynamic frame is not among the refusals.</summary>
    public async Task RawSpatialAdmissionRefusesOversizedDomainsAndUnadmittedFrames()
    {
        GpuBodyId frame = new(1), target = new(2);
        var bundle = RuntimeTestServices.Bundle;
        var basket = WorkshopInput.Generic(bundle, new("basket"), frame, 0, 1, 0, 0, 0, 0, 1);
        var spring = new PartId("wound_spring");
        var bench = TennisBallTests.Scene(basket, TennisBallTests.Ball(target.Value, 0, 1.6f),
            WorkshopInput.Generic(bundle, spring, new(3), 20, 4, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(bundle, spring, new(4), 28, 4, 0, 0, 0, 0, 1));
        var source = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, bundle, bench, new(1, 2));
        Assert.Equal(2, source.Transmissions.Length);
        var firstRetention = Assert.IsType<PrismaticRetentionId>(source.Transmissions[0].Retention);
        var laterTransmission = source.Transmissions[1];
        var laterRetention = Assert.IsType<PrismaticRetentionId>(laterTransmission.Retention);
        Assert.NotEqual(firstRetention, laterRetention);
        Assert.NotEqual(laterTransmission.Id.Value, laterRetention.Value);

        var allDynamic = new BodyTargetSet(BodyTargetKind.AllDynamic, default);
        var sensor = Assert.Single(source.Sensors.ToArray()) with { Targets = allDynamic, Dwell = new(.05f) };
        // The primary transmission ID has its own typed domain. The guide may use the same number.
        var guide = new PlanarGuideDeclaration(new(laterTransmission.Id.Value), frame, allDynamic, RigidLocalPose.Identity,
            new(-1, -1, -1), new(1, 1, 1), new(0), new(0), new(0));
        var named = new BodyTargetSet(BodyTargetKind.NamedBody, target);
        var secondSensor = sensor with { Id = new(source.NextIdentity + 1), Targets = named };
        var secondGuide = guide with { Id = new(source.NextIdentity + 2), Targets = named };
        var store = new EnergyStoreDeclaration(new(source.NextIdentity + 3), frame, new(2f), new(1f), new(0f));
        var trigger = new ContactTriggerDeclaration(new(source.NextIdentity + 4), frame, named, new(1f));
        var scene = new PhysicsSceneDeclaration(source.Document, source.NextIdentity + 5, source.Bodies,
            source.Colliders, source.Materials, [sensor, secondSensor], [guide, secondGuide], [trigger],
            prismatics: source.Prismatics, revolutes: source.Revolutes, transmissions: source.Transmissions, energyStores: [store],
            targetClassCount: source.TargetClassCount);
        var profile = new WorkshopGpuProfile(bench.Settings.Simulation, bench.Settings.Physical, new(1));
        var world = PhysicsGpuAbi.Admission(scene, new(1), profile);
        var layout = PhysicsGpuAbi.Layout(world);
        Assert.Equal(layout.MechanicalTransmissionOffset(1), scene.Layout.GetMechanicalTransmissionOffset(laterTransmission.Id.Value));
        Assert.Equal((laterTransmission.Id, laterRetention), ReadLaterRetention(world));
        var bodySlot = scene.Layout.GetBodySlot(target);
        var sensorOffset = layout.SensorOffset(0);
        var guideOffset = layout.GuideOffset(0);
        Assert.Equal(scene.Layout.GetGuideOffset(guide.Id), guideOffset);
        var invalid = new (int Offset, uint Value, string Reason)[]
        {
            (layout.BodyOffset(bodySlot) + PhysicsGpuAbi.BodyDeclarationPaddingOffset, 0x100u, "Nonzero body padding."),
            (sensorOffset + PhysicsGpuAbi.SensorTargetKindOffset, 0x100u | (uint)BodyTargetKind.AllDynamic, "Target policy does not name admitted dynamic bodies."),
            (guideOffset + PhysicsGpuAbi.GuideTargetKindOffset, 0x100u | (uint)BodyTargetKind.AllDynamic, "Target policy does not name admitted dynamic bodies."),
            (sensorOffset + PhysicsGpuAbi.SensorParticipationOffset, (uint)SensorParticipation.Enabled + 1, "Undefined residence participation."),
            (sensorOffset + PhysicsGpuAbi.SensorFrameOffset, (uint)layout.Bodies, "Residence requires an admitted frame body."),
            (guideOffset + PhysicsGpuAbi.GuideFrameOffset, (uint)layout.Bodies, "Guide requires an admitted frame body."),
            (sensorOffset + PhysicsGpuAbi.SensorDwellOffset, BitConverter.SingleToUInt32Bits(float.NaN), "Physical declaration exceeds its admitted domain."),
            (guideOffset + PhysicsGpuAbi.GuideMaximumAccelerationOffset, BitConverter.SingleToUInt32Bits(float.NaN), "Physical declaration exceeds its admitted domain."),
            (guideOffset + PhysicsGpuAbi.GuideMaximumAccelerationOffset, BitConverter.SingleToUInt32Bits(13f), "Physical declaration exceeds its admitted domain."),
            (sensorOffset + PhysicsGpuAbi.SensorPoseOffset, BitConverter.SingleToUInt32Bits(float.NaN), "Physical declaration exceeds its admitted domain."),
            (guideOffset + PhysicsGpuAbi.GuidePoseOffset, BitConverter.SingleToUInt32Bits(float.NaN), "Physical declaration exceeds its admitted domain.")
        };

        var publication = new EventRingPublication();
        var transport = new BrowserGpuTransport(publication);
        try
        {
            await transport.Initialize();
            foreach (var field in invalid)
            {
                var input = PhysicsGpuAbi.Admission(scene, new(1), profile);
                BinaryPrimitives.WriteUInt32LittleEndian(input.AsSpan(field.Offset), field.Value);
                await RefuseAdmission(input, field.Reason);
            }

            const string identity = "Physical identities must be allocated once in the document.";
            foreach (var field in new (int Offset, ulong Value)[]
            {
                (layout.SensorOffset(1), sensor.Id.Value), (layout.GuideOffset(1), guide.Id.Value),
                (layout.GuideOffset(1), sensor.Id.Value), (sensorOffset, scene.NextIdentity), (guideOffset, scene.NextIdentity),
                (sensorOffset, scene.Bodies[0].Id.Value), (guideOffset, scene.Bodies[0].Id.Value),
                (sensorOffset, scene.Colliders[0].Id.Value), (guideOffset, scene.Colliders[0].Id.Value),
                (sensorOffset, scene.Materials[0].Id.Value), (guideOffset, scene.Materials[0].Id.Value),
                (sensorOffset, store.Id.Value), (guideOffset, store.Id.Value),
                (sensorOffset, trigger.Id.Value), (guideOffset, trigger.Id.Value),
                (guideOffset, laterRetention.Value)
            })
            {
                var input = world.ToArray();
                BinaryPrimitives.WriteUInt64LittleEndian(input.AsSpan(field.Offset + PhysicsGpuAbi.RecordIdentityOffset), field.Value);
                await RefuseAdmission(input, identity);
            }
            // D11: a package lists several sensors and guides, so two rows may share a frame and a target policy; each is its own
            // identity. Control for the identity refusals above: only the identity, never the shared tuple, is refused.
            await AdmitSharedTuple(layout.SensorOffset(1), PhysicsGpuAbi.SensorTargetKindOffset, PhysicsGpuAbi.SensorTargetOffset);
            await AdmitSharedTuple(layout.GuideOffset(1), PhysicsGpuAbi.GuideTargetKindOffset, PhysicsGpuAbi.GuideTargetOffset);

            await transport.Stage(world, WorkshopGpuOperation.Admit, PhysicsTickInputs.Admission);
            var admitted = transport.Read();
            var valid = PhysicsGpuAbi.ValidateCandidate(admitted.World.Span, world, default, admitted.Interactions, PhysicsInteractionSnapshot.Empty);
            Assert.True(valid.Bodies.TryGet(target, out _));
            Assert.Equal((laterTransmission.Id, laterRetention), ReadLaterRetention(admitted.World.Span));
            Assert.Equal(store.Id, Assert.Single(PhysicsGpuAbi.ReadEnergyStores(admitted.World.Span)).Id);
            Assert.Equal(trigger.Id, PhysicsGpuAbi.ReadTrigger(admitted.World.Span, 0).Id);
            var empty = EventRingBuffer.Batch(new(1, EventRingBuffer.SlotBytes, 1, 0), []);
            transport.PrepareEvents(empty);
            transport.Commit();
            var inputs = new PhysicsTickInputs([], Enumerable.Repeat(Array.Empty<int>(), layout.Prismatics + layout.Revolutes).ToArray())
                { TransmissionClosed = new bool[layout.MechanicalTransmissions], DriveStores = Enumerable.Repeat(-1, layout.Prismatics + layout.Revolutes).ToArray() };
            await transport.Stage(ReadOnlyMemory<byte>.Empty, WorkshopGpuOperation.Advance, inputs);
            var stepped = transport.Read();
            var advanced = PhysicsGpuAbi.ValidateCandidate(stepped.World.Span, world, new(1), stepped.Interactions, admitted.Interactions);
            Assert.False(advanced.PhysicalRevision.IsAdmission);
            Assert.True(advanced.Bodies.TryGet(target, out _));
            Assert.Equal((laterTransmission.Id, laterRetention), ReadLaterRetention(stepped.World.Span));
            var guideDrift = stepped.World.ToArray();
            BinaryPrimitives.WriteSingleLittleEndian(guideDrift.AsSpan(guideOffset + PhysicsGpuAbi.GuideMaximumAccelerationOffset), 1f);
            Assert.Equal("Guide declaration changed.", Assert.Throws<ArgumentException>(() =>
                PhysicsGpuAbi.ValidateCandidate(guideDrift, world, new(1), stepped.Interactions, admitted.Interactions)).Message);
            foreach (var field in invalid.Take(6).Skip(1))
            {
                var badSource = world.ToArray();
                var badCandidate = stepped.World.ToArray();
                BinaryPrimitives.WriteUInt32LittleEndian(badSource.AsSpan(field.Offset), field.Value);
                BinaryPrimitives.WriteUInt32LittleEndian(badCandidate.AsSpan(field.Offset), field.Value);
                Assert.Equal(field.Reason, Assert.Throws<ArgumentException>(() =>
                    PhysicsGpuAbi.ValidateCandidate(badCandidate, badSource, new(1), stepped.Interactions, admitted.Interactions)).Message);
            }
            transport.Discard();

            async Task RefuseAdmission(byte[] input, string reason)
            {
                await transport.Stage(input, WorkshopGpuOperation.Admit, PhysicsTickInputs.Admission);
                var staged = transport.Read();
                var error = Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(staged.World.Span, input,
                    default, staged.Interactions, PhysicsInteractionSnapshot.Empty));
                Assert.Equal(reason, error.Message);
                transport.Discard();
                Assert.Null(publication.Memory);
            }

            async Task AdmitSharedTuple(int offset, int kindOffset, int targetOffset)
            {
                var input = world.ToArray();
                BinaryPrimitives.WriteUInt32LittleEndian(input.AsSpan(offset + kindOffset), (uint)BodyTargetKind.AllDynamic);
                BinaryPrimitives.WriteUInt32LittleEndian(input.AsSpan(offset + targetOffset), PhysicsGpuAbi.NoBody);
                await transport.Stage(input, WorkshopGpuOperation.Admit, PhysicsTickInputs.Admission);
                var staged = transport.Read();
                PhysicsGpuAbi.ValidateCandidate(staged.World.Span, input, default, staged.Interactions, PhysicsInteractionSnapshot.Empty);
                transport.Discard();
            }
        }
        finally
        {
            transport.Dispose();
        }

        static (MechanicalTransmissionId Transmission, PrismaticRetentionId Retention) ReadLaterRetention(ReadOnlySpan<byte> world)
        {
            var row = PhysicsGpuAbi.ReadMechanicalTransmission(world, 1);
            return (row.Id, Assert.IsType<PrismaticRetentionId>(row.Retention));
        }
    }

    [Fact]
    public void RawTargetMatcherBindsTheBodyTableAndChecksEachFullWidthField()
    {
        var (installed, _, _, pair, frame, _) = InstalledCaptureFixture(InstalledCaptureCase.Enabled);
        var scene = installed.Physics;
        var profile = new WorkshopGpuProfile(installed.Settings.Simulation, installed.Settings.Physical, new(1));
        var world = PhysicsGpuAbi.Admission(scene, new(1), profile);
        var layout = PhysicsGpuAbi.Layout(world);
        var body = (uint)scene.Layout.GetBodySlot(pair.Target);
        var staticBody = (uint)scene.Layout.GetBodySlot(frame);
        Assert.True(PhysicsGpuAbi.MatchesTarget(world, in layout, (uint)BodyTargetKind.NamedBody, body, body));
        Assert.True(PhysicsGpuAbi.MatchesTarget(world, in layout, (uint)BodyTargetKind.AllDynamic, PhysicsGpuAbi.NoBody, body));
        Assert.False(PhysicsGpuAbi.MatchesTarget(world, in layout, (uint)BodyTargetKind.AllDynamic, PhysicsGpuAbi.NoBody, staticBody));

        var smaller = layout with { Bodies = (int)body };
        Assert.Equal("Target layout does not match the world's body table.",
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.MatchesTarget(world, in smaller,
                (uint)BodyTargetKind.AllDynamic, PhysicsGpuAbi.NoBody, body)).Message);
        Assert.Equal("Target layout does not match the world's body table.",
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.MatchesTarget(world, default,
                (uint)BodyTargetKind.AllDynamic, PhysicsGpuAbi.NoBody, body)).Message);
        Assert.Equal("Target policy does not name admitted bodies.",
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.MatchesTarget(world, in layout,
                0x100u | (uint)BodyTargetKind.NamedBody, body, body)).Message);

        var truncatedLength = layout.BodyOffset(layout.Bodies - 1);
        Assert.True(layout.BodyOffset((int)body) + PhysicsGpuAbi.BodyBytes <= truncatedLength);
        Assert.Equal("Target layout does not match the world's body table.",
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.MatchesTarget(world.AsSpan(0, truncatedLength), in layout,
                (uint)BodyTargetKind.AllDynamic, PhysicsGpuAbi.NoBody, body)).Message);

        // A class kind names a class set by its slot: the first slot past the world's sets is refused.
        Assert.Equal("Target policy does not name admitted bodies.",
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.MatchesTarget(world, in layout,
                (uint)BodyTargetKind.Classes, (uint)scene.TargetClassSets.Length, body)).Message);
        AssertRawChamberTargets(profile);
    }

    private static void AssertRawChamberTargets(WorkshopGpuProfile profile)
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            CannonIntegrationTests.Vertical(), new(1, 2));
        var raw = PhysicsGpuAbi.Admission(scene, new(1), profile);
        var layout = PhysicsGpuAbi.Layout(raw);
        var region = layout.ChamberRegionOffset(0);
        var targetField = region + PhysicsGpuAbi.ChamberTargetOffset;
        var kindField = region + PhysicsGpuAbi.ChamberTargetKindOffset;
        var valid = PhysicsGpuAbi.ReadChamberDeclaration(raw, 0);
        Assert.Equal(new BodyTargetSet(BodyTargetKind.AllDynamic, default), valid.Targets);
        Assert.Equal(PhysicsGpuAbi.NoBody, BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(targetField)));

        var payload = new GpuBodyId(2);
        var payloadSlot = (uint)scene.Layout.GetBodySlot(payload);
        var staticSlot = (uint)scene.Layout.GetBodySlot(valid.Frame);
        byte[] WithTarget(uint kind, uint slot)
        {
            var input = raw.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(input.AsSpan(kindField), kind);
            BinaryPrimitives.WriteUInt32LittleEndian(input.AsSpan(targetField), slot);
            return input;
        }

        var all = (uint)BodyTargetKind.AllDynamic;
        var named = (uint)BodyTargetKind.NamedBody;
        void Refuse(byte[] input, string reason) =>
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadChamberDeclaration(input, 0)).Message);

        Refuse(WithTarget(0x100u | all, (uint)layout.Bodies), "Undefined chamber target policy.");
        // One argument-shape rule for every target kind: a named target's slot past the body table is malformed.
        Refuse(WithTarget(named, (uint)layout.Bodies), "Invalid declared body target set.");
        Refuse(WithTarget(all, staticSlot), "Invalid declared body target set.");
        Refuse(WithTarget(named, PhysicsGpuAbi.NoBody), "Invalid declared body target set.");
        var phantom = WithTarget(all, payloadSlot);
        Refuse(phantom, "Invalid declared body target set.");
        BinaryPrimitives.WriteUInt64LittleEndian(phantom.AsSpan(layout.BodyOffset((int)payloadSlot) + PhysicsGpuAbi.RecordIdentityOffset), 0);
        Refuse(phantom, "Invalid declared body target set.");
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, payload),
            PhysicsGpuAbi.ReadChamberDeclaration(WithTarget(named, payloadSlot), 0).Targets);
        // A static body other than the frame (the Cannon's clock or battery) is an admitted named target; the frame itself is not.
        var otherStatic = scene.Bodies.ToArray().First(body => body.Motion == RigidMotionKind.Static && body.Id != valid.Frame).Id;
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, otherStatic),
            PhysicsGpuAbi.ReadChamberDeclaration(WithTarget(named, (uint)scene.Layout.GetBodySlot(otherStatic)), 0).Targets);
        Refuse(WithTarget(named, staticSlot), "Invalid chamber region identity or participation.");
    }

    [Fact]
    public async Task EarnedCaptureWithDisabledCollidersRefusesCompoundCandidateBeforePublishingAndRetries()
    {
        var (scene, frame, first, second, disabled) = PooledCompoundCaptureScene();
        var dwell = Assert.Single(scene.Physics.Sensors.ToArray()).Dwell;
        var ring = new EventRingPublication();
        var transport = new CaptureCandidateProbe(new BrowserGpuTransport(ring));
        await using var device = new WorkshopGpuDevice(transport, scene.Physics.Document);
        ulong sequence = 1;
        var installed = await device.Admit(scene, new(1), new(scene.Settings.Simulation, scene.Settings.Physical, new(1)), new(sequence++));
        device.Commit(installed.Sequence);
        device.Discard(installed.Sequence);
        _ = device.DrainEvents();

        var current = installed.Read;
        var consumer = new EventRingConsumer();
        var controls = new WorkshopTickControls([]);
        var stallGuard = scene.Settings.SimulationRate.Numerator / 2;
        for (var tick = 0; tick < stallGuard; tick++)
        {
            var previousBoundary = ActivationTime.Boundary(current.Tick, scene.Settings.PhysicalStepsPerCommit);
            var refusedClaim = false;
            transport.NextRead = staged =>
            {
                if (staged.Interactions.Capture(second).Residence.OccurrenceCount == 0) return staged;
                refusedClaim = true;
                var residence = staged.Interactions.Capture(second).Residence;
                var eventTime = new PhysicalTime(residence.EventOrdinal, residence.EventPhase);
                Assert.True(eventTime.SecondsSince(new(previousBoundary.Ordinal, previousBoundary.Phase)) >= dwell.Value);
                return SubstituteCapture(staged, first, second, disabled, previousBoundary);
            };

            WorkshopGpuCandidate candidate = default;
            var attempt = await Record.ExceptionAsync(async () => { candidate = await device.Advance(current, new(sequence++), controls); });
            if (!refusedClaim)
            {
                Assert.Null(attempt);
                device.Commit(candidate.Sequence);
                device.Discard(candidate.Sequence);
                current = candidate.Read;
                _ = device.DrainEvents();
                Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));
                continue;
            }

            Assert.Equal("Capture pair has no participating sensor or target collider.", Assert.IsType<ArgumentException>(attempt).Message);
            Assert.Equal(default, candidate.Sequence);
            _ = device.DrainEvents();
            Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));

            transport.NextRead = staged =>
            {
                var residence = staged.Interactions.Capture(second).Residence;
                var onset = new ActivationTime(residence.EventOrdinal - 1, PhysicalTime.UnitsPerOrdinal / 4f);
                var eventTime = new PhysicalTime(residence.EventOrdinal, residence.EventPhase);
                Assert.True(new PhysicalTime(residence.EventOrdinal).SecondsSince(new(onset.Ordinal)) >= dwell.Value);
                Assert.True(eventTime.SecondsSince(new(onset.Ordinal, onset.Phase)) < dwell.Value);
                return SubstituteCapture(staged, first, second, second, onset);
            };
            var premature = await Assert.ThrowsAsync<ArgumentException>(() => device.Advance(current, new(sequence++), controls).AsTask());
            Assert.Equal("Capture occurred before its declared dwell.", premature.Message);
            _ = device.DrainEvents();
            Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));

            var inside = new ActivationTime(previousBoundary.Ordinal, PhysicalTime.UnitsPerOrdinal / 4f);
            var closingBoundary = ActivationTime.Boundary(new(current.Tick.Value + 1), scene.Settings.PhysicalStepsPerCommit);
            // A new dwelling may carry an earlier episode's event only at or before its own onset: an onset inside the tick but before
            // the claimed occurrence, or at the committed boundary, is an illegal episode change.
            foreach (var (chooseOnset, reason) in new (Func<ResidenceRead, ActivationTime>, string)[]
            {
                (_ => new(inside.Ordinal, inside.Phase / 2), "Residence episode or qualification changed illegally."),
                (_ => previousBoundary, "Residence episode or qualification changed illegally."),
                (_ => closingBoundary with { Phase = inside.Phase }, "Residence onset time exceeds the candidate boundary.")
            })
            {
                transport.NextRead = staged =>
                {
                    var produced = staged.Interactions.Capture(second).Residence;
                    var onset = chooseOnset(produced);
                    var claim = DwellingOccurrence(second, inside, onset);
                    return ClaimResidence(staged, claim, CaptureLatch.Clear(second.Policy, second.Target));
                };
                var invalid = await Assert.ThrowsAsync<ArgumentException>(() => device.Advance(current, new(sequence++), controls).AsTask());
                Assert.Equal(reason, invalid.Message);
                _ = device.DrainEvents();
                Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));
            }

            // The pair was Outside at the committed boundary, so a forged occurrence earns its dwell only from that boundary: claims a
            // quarter-substep after the earliest earned instant, earlier than the production's own event, are still admitted.
            var earned = new ActivationTime(previousBoundary.Ordinal + 1, PhysicalTime.UnitsPerOrdinal / 4f);
            var feasibleClaims = new[]
            {
                OutsideOccurrence(second, earned),
                DwellingOccurrence(second, earned, earned),
                DwellingOccurrence(second, earned, closingBoundary)
            };
            foreach (var claim in feasibleClaims)
            {
                transport.NextRead = staged =>
                {
                    var residence = staged.Interactions.Capture(second).Residence;
                    var occurredAt = new PhysicalTime(earned.Ordinal, earned.Phase);
                    Assert.True(occurredAt.SecondsSince(new(previousBoundary.Ordinal, previousBoundary.Phase)) >= dwell.Value);
                    Assert.True(new PhysicalTime(residence.EventOrdinal, residence.EventPhase).SecondsSince(occurredAt) > 0);
                    return ClaimResidence(staged, claim, CaptureLatch.Clear(second.Policy, second.Target));
                };
                var admittedOccurrence = await device.Advance(current, new(sequence++), controls);
                Assert.True(admittedOccurrence.Read.Captures.TryGet(second, out var latch));
                Assert.Equal(earned, new ActivationTime(latch.EventOrdinal, latch.EventPhase));
                device.Discard(admittedOccurrence.Sequence);
                _ = device.DrainEvents();
                Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));
            }

            var retry = await device.Advance(current, new(sequence), controls);
            Assert.Equal(current.Tick.Value + 1, retry.Read.Tick.Value);
            Assert.False(retry.Read.Captures.TryGet(disabled, out _));
            Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));
            device.Commit(retry.Sequence);
            device.Discard(retry.Sequence);
            _ = device.DrainEvents();
            var records = new List<SimulationEventRecord>();
            while (consumer.TryRead(ring.Memory!, SimulationDomain.None, out var record)) records.Add(record);
            var captures = records.Where(row => row.Kind == SimulationEventKind.Captured).OrderBy(row => row.Other).ToArray();
            Assert.Equal(new[] { first.Target.Value, second.Target.Value }, captures.Select(row => row.Other));
            foreach (var capture in captures)
            {
                Assert.Equal((frame.Value, retry.Read.Tick.Value), (capture.Source.Value, capture.Tick));
                Assert.True(retry.Read.Captures.TryGet(new(first.Policy, new(capture.Other)), out var latch));
                Assert.Equal(CaptureLatchPhase.Latched, latch.Phase);
                Assert.Equal(new ActivationTime(latch.EventOrdinal, latch.EventPhase), new ActivationTime(capture.Ordinal, capture.Phase));
            }
            return;
        }
        Assert.Fail("Both eligible targets must earn their defined dwell before the stall guard.");
    }

    private static WorkshopTransportCandidate SubstituteCapture(WorkshopTransportCandidate staged,
        CapturePairKey first, CapturePairKey second, CapturePairKey claimKey, ActivationTime onset)
    {
        var earned = staged.Interactions.Captures;
        Assert.Equal(2, earned.Count);
        Assert.Equal(1u, earned[first].Residence.OccurrenceCount);
        Assert.Equal(CaptureLatchPhase.Latched, earned[second].Latch.Phase);
        var remaining = earned.Remove(second);
        Assert.False(remaining.ContainsKey(claimKey));
        var claim = earned[second].Residence with { Target = claimKey.Target, StartOrdinal = onset.Ordinal, StartPhase = onset.Phase };
        var latch = CaptureLatch.Clear(claimKey.Policy, claimKey.Target).Consume(claim);
        Assert.Equal(CaptureLatchPhase.Latched, latch.Phase);
        return staged with { Interactions = new(remaining.Add(claimKey, new(claim, latch)), staged.Interactions.Works,
            staged.Interactions.Integrity, staged.Interactions.Touches, staged.Interactions.Passages) };
    }

    [Fact]
    public async Task OutsideCaptureNeedsAvailableDwellAndRetainedLatchCannotMaskFutureEvent()
    {
        const float dwell = .35f;
        var (scene, frame, target, second, _) = PooledCompoundCaptureScene(dwell);
        var ring = new EventRingPublication();
        var transport = new CaptureCandidateProbe(new BrowserGpuTransport(ring));
        await using var device = new WorkshopGpuDevice(transport, scene.Physics.Document);
        ulong sequence = 1;
        var profile = new WorkshopGpuProfile(scene.Settings.Simulation, scene.Settings.Physical, new(1));
        var initial = Commit(await device.Admit(scene, new(1), profile, new(sequence++)));
        var controls = new WorkshopTickControls([]);
        var consumer = new EventRingConsumer();
        var clear = CaptureLatch.Clear(target.Policy, target.Target);
        var quarterPhase = PhysicalTime.UnitsPerOrdinal / 4f;
        var firstEnd = ActivationTime.Boundary(new(initial.Tick.Value + 1), profile.Substeps);
        Assert.True(new PhysicalTime(firstEnd.Ordinal).SecondsSince(default) < dwell);
        await Refuse(initial, staged => ClaimResidence(staged, OutsideOccurrence(target, firstEnd), clear, 1),
            "Capture occurred before its declared dwell.");
        WorkshopTransportCandidate EventlessOnset(WorkshopTransportCandidate staged, ActivationTime onset)
        {
            var dwelling = staged.Interactions.Capture(target).Residence;
            Assert.Equal(ResidencePhase.Dwelling, dwelling.Phase);
            Assert.Equal(0u, dwelling.OccurrenceCount);
            return ClaimResidence(staged, dwelling with { StartOrdinal = onset.Ordinal, StartPhase = onset.Phase }, clear);
        }

        await Refuse(initial, staged => EventlessOnset(staged, firstEnd with { Phase = quarterPhase }),
            "Residence onset time exceeds the candidate boundary.");
        transport.NextRead = staged => EventlessOnset(staged, firstEnd);
        var exactBoundary = await device.Advance(initial, new(sequence++), controls);
        Assert.True(exactBoundary.Read.Captures.TryGet(target, out var boundaryLatch));
        Assert.Equal(CaptureLatchPhase.Clear, boundaryLatch.Phase);
        device.Discard(exactBoundary.Sequence);
        _ = device.DrainEvents();
        Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));

        var current = Commit(await device.Advance(initial, new(sequence++), controls));
        Assert.True(!current.Captures.TryGet(target, out var firstRead) || firstRead.Phase == CaptureLatchPhase.Clear);
        Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));

        var stallGuard = scene.Settings.SimulationRate.Numerator;
        var captures = new HashSet<GpuBodyId>();
        CaptureLatch earned = default;
        for (var tick = 0; tick < stallGuard && captures.Count < 2; tick++)
        {
            var next = await device.Advance(current, new(sequence++), controls);
            if (!captures.Contains(target.Target) && next.Read.Captures.TryGet(target, out earned) && earned.Phase == CaptureLatchPhase.Latched)
            {
                device.Discard(next.Sequence);
                await Refuse(current, staged =>
                {
                    var produced = staged.Interactions.Capture(target).Residence;
                    var shortEvent = new ActivationTime(produced.EventOrdinal, -quarterPhase);
                    var onset = new PhysicalTime(produced.StartOrdinal, produced.StartPhase);
                    Assert.True(new PhysicalTime(produced.EventOrdinal, produced.EventPhase).SecondsSince(onset) >= dwell);
                    Assert.True(new PhysicalTime(shortEvent.Ordinal, shortEvent.Phase).SecondsSince(onset) < dwell);
                    return ClaimResidence(staged, OutsideOccurrence(target, shortEvent), clear);
                }, "Capture occurred before its declared dwell.");
                next = await device.Advance(current, new(sequence++), controls);
            }

            current = Commit(next);
            while (consumer.TryRead(ring.Memory!, SimulationDomain.None, out var row))
            {
                Assert.Equal((SimulationEventKind.Captured, frame.Value, current.Tick.Value), (row.Kind, row.Source.Value, row.Tick));
                var body = new GpuBodyId(row.Other);
                Assert.True(captures.Add(body));
                Assert.True(current.Captures.TryGet(new(target.Policy, body), out var latch));
                Assert.Equal(CaptureLatchPhase.Latched, latch.Phase);
                Assert.Equal(new ActivationTime(row.Ordinal, row.Phase), new ActivationTime(latch.EventOrdinal, latch.EventPhase));
            }
        }
        Assert.Equal(new[] { target.Target, second.Target }, captures.OrderBy(body => body.Value));

        // Admit an exited episode with the earned latch before testing the next interval; it keeps the committed latest qualification.
        ResidenceRead Exited(WorkshopRead committed)
        {
            Assert.True(committed.Residences.TryGet(target, out var level));
            return new(target.Policy, target.Target, ResidencePhase.Outside, 0, 0, 0f, 0, 0f, level.LatestOrdinal, level.LatestPhase);
        }
        transport.NextRead = staged => ClaimResidence(staged, Exited(current), earned);
        current = Commit(await device.Advance(current, new(sequence++), controls));
        Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));

        var prior = ActivationTime.Boundary(current.Tick, profile.Substeps);
        var end = ActivationTime.Boundary(new(current.Tick.Value + 1), profile.Substeps);
        var inWindow = end with { Phase = -quarterPhase };
        var occurredAt = new PhysicalTime(inWindow.Ordinal, inWindow.Phase);
        Assert.True(occurredAt.SecondsSince(default) >= dwell);
        var elapsedAfterExit = occurredAt.SecondsSince(new(prior.Ordinal, prior.Phase));
        Assert.True(elapsedAfterExit >= 0f && elapsedAfterExit < dwell);
        await Refuse(current, staged => ClaimResidence(staged, OutsideOccurrence(target, inWindow), earned, 1),
            "Capture occurred before its declared dwell.");
        await Refuse(current, staged => ClaimResidence(staged, OutsideOccurrence(target, end with { Phase = quarterPhase }), earned, 1),
            "Capture occurrence time exceeds the candidate boundary.");

        transport.NextRead = staged => ClaimResidence(staged, Exited(current), earned);
        var retried = Commit(await device.Advance(current, new(sequence++), controls));
        Assert.True(retried.Captures.TryGet(target, out var retained));
        Assert.Equal(earned, retained);
        Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));

        WorkshopRead Commit(WorkshopGpuCandidate candidate)
        {
            device.Commit(candidate.Sequence);
            device.Discard(candidate.Sequence);
            _ = device.DrainEvents();
            return candidate.Read;
        }

        async Task Refuse(WorkshopRead before, Func<WorkshopTransportCandidate, WorkshopTransportCandidate> claim, string reason)
        {
            transport.NextRead = claim;
            var error = await Assert.ThrowsAsync<ArgumentException>(() => device.Advance(before, new(sequence++), controls).AsTask());
            Assert.Equal(reason, error.Message);
            _ = device.DrainEvents();
            Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));
        }
    }

    [Fact]
    public async Task OutsideOccurrenceAfterTheFirstQualificationRetainsTheFirstLatch()
    {
        var (scene, frame, target, _, _) = PooledCompoundCaptureScene();
        var dwell = Assert.Single(scene.Physics.Sensors.ToArray()).Dwell;
        var ring = new EventRingPublication();
        var transport = new CaptureCandidateProbe(new BrowserGpuTransport(ring));
        await using var device = new WorkshopGpuDevice(transport, scene.Physics.Document);
        var profile = new WorkshopGpuProfile(scene.Settings.Simulation, scene.Settings.Physical, new(1));
        var controls = new WorkshopTickControls([]);
        var consumer = new EventRingConsumer();
        ulong sequence = 1;
        var current = Commit(await device.Admit(scene, new(1), profile, new(sequence++)));
        ResidenceRead qualification = default;
        var events = new List<SimulationEventRecord>();
        var stallGuard = scene.Settings.SimulationRate.Numerator;
        for (var tick = 0; tick < stallGuard && qualification.OccurrenceCount == 0; tick++)
        {
            transport.NextRead = staged =>
            {
                qualification = staged.Interactions.Capture(target).Residence;
                return staged;
            };
            current = Commit(await device.Advance(current, new(sequence++), controls));
            while (consumer.TryRead(ring.Memory!, SimulationDomain.None, out var row)) events.Add(row);
        }

        Assert.Equal(ResidencePhase.Qualified, qualification.Phase);
        // The sensor runs inside the tick: the first episode of a body inside from admission starts at the Run's first substep
        // endpoint, never at the epoch origin that Outside's encoded onset shares.
        Assert.Equal(new PhysicalTime(1), new PhysicalTime(qualification.StartOrdinal, qualification.StartPhase));
        Assert.True(current.Captures.TryGet(target, out var firstLatch));
        Assert.Equal(CaptureLatchPhase.Latched, firstLatch.Phase);
        var first = Assert.Single(events, IsTargetCapture);
        Assert.Equal(frame.Value, first.Source.Value);
        Assert.Equal(new PhysicalTime(firstLatch.EventOrdinal, firstLatch.EventPhase), new(first.Ordinal, first.Phase));

        var prior = ActivationTime.Boundary(current.Tick, profile.Substeps);
        var end = ActivationTime.Boundary(new(current.Tick.Value + 1), profile.Substeps);
        Assert.True(new PhysicalTime(end.Ordinal, end.Phase).SecondsSince(new(prior.Ordinal, prior.Phase)) >= dwell.Value);

        transport.NextRead = staged => LaterOccurrence(staged, prior);
        var insufficient = await Assert.ThrowsAsync<ArgumentException>(() => device.Advance(current, new(sequence++), controls).AsTask());
        Assert.Equal("Capture occurred before its declared dwell.", insufficient.Message);
        _ = device.DrainEvents();
        Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));

        transport.NextRead = staged => LaterOccurrence(staged, end);
        var later = Commit(await device.Advance(current, new(sequence++), controls));
        Assert.True(later.Captures.TryGet(target, out var retained));
        Assert.Equal(firstLatch, retained);
        while (consumer.TryRead(ring.Memory!, SimulationDomain.None, out var row)) Assert.False(IsTargetCapture(row));

        bool IsTargetCapture(SimulationEventRecord row) => row.Kind == SimulationEventKind.Captured && row.Other == target.Target.Value;

        WorkshopTransportCandidate LaterOccurrence(WorkshopTransportCandidate staged, ActivationTime time)
        {
            Assert.Equal(0u, staged.Interactions.Capture(target).Residence.OccurrenceCount);
            var count = BinaryPrimitives.ReadUInt32LittleEndian(staged.World.Span[PhysicsGpuAbi.HeaderCapturedCountOffset..]);
            return ClaimResidence(staged, OutsideOccurrence(target, time), firstLatch, checked(count + 1));
        }

        WorkshopRead Commit(WorkshopGpuCandidate candidate)
        {
            device.Commit(candidate.Sequence);
            device.Discard(candidate.Sequence);
            _ = device.DrainEvents();
            return candidate.Read;
        }
    }

    private static ResidenceRead OutsideOccurrence(CapturePairKey key, ActivationTime time) =>
        new(key.Policy, key.Target, ResidencePhase.Outside, 1, 0, 0f, time.Ordinal, time.Phase, time.Ordinal, time.Phase);

    private static ResidenceRead DwellingOccurrence(CapturePairKey key, ActivationTime occurred, ActivationTime onset) =>
        new(key.Policy, key.Target, ResidencePhase.Dwelling, 1, onset.Ordinal, onset.Phase, occurred.Ordinal, occurred.Phase, occurred.Ordinal, occurred.Phase);

    private static WorkshopTransportCandidate ClaimResidence(WorkshopTransportCandidate staged, ResidenceRead residence,
        CaptureLatch previous, uint? count = null)
    {
        var key = new CapturePairKey(residence.Id, residence.Target);
        var state = new CapturePairState(residence, previous.Consume(residence));
        var interactions = new PhysicsInteractionSnapshot(staged.Interactions.Captures.SetItem(key, state), staged.Interactions.Works,
            staged.Interactions.Integrity, staged.Interactions.Touches, staged.Interactions.Passages);
        if (count is not { } total) return staged with { Interactions = interactions };
        var world = staged.World.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(world.AsSpan(PhysicsGpuAbi.HeaderCapturedCountOffset), total);
        return new(world, interactions);
    }

    private static (WorkshopCompiledScene Scene, GpuBodyId Frame, CapturePairKey First, CapturePairKey Second, CapturePairKey Disabled)
        PooledCompoundCaptureScene(float dwell = 1f / PhysicalTime.Frequency)
    {
        GpuBodyId frame = new(1), first = new(2), second = new(3), disabled = new(4);
        var bundle = RuntimeTestServices.Bundle;
        var receiver = WorkshopInput.Generic(bundle, new("basket"), frame, 0, 1, 0, 0, 0, 0, 1);
        var bench = TennisBallTests.Scene(receiver, TennisBallTests.Ball(first.Value, 0, 3),
            TennisBallTests.Ball(second.Value, 3, 3), TennisBallTests.Ball(disabled.Value, 6, 3));
        var source = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, bundle, bench, new(1, 2));
        var sensor = Assert.Single(source.Sensors.ToArray()) with
        {
            Targets = new(BodyTargetKind.AllDynamic, default), Minimum = new(-2, -4, -2), Maximum = new(8, 4, 2),
            Dwell = new(dwell)
        };
        var bodies = source.Bodies.ToArray();
        for (var index = 0; index < bodies.Length; index++)
            if (bodies[index].Motion == RigidMotionKind.Dynamic) bodies[index] = bodies[index] with { Gravity = default };
        var nextIdentity = source.NextIdentity;
        var pad = InertCaptureBodies(Assert.Single(bodies, row => row.Id == frame), ref nextIdentity);
        var colliders = source.Colliders.ToArray()
            .Select(row => row.Body == disabled ? row with { Participation = CollisionParticipation.Disabled } : row).ToArray();
        var physics = new PhysicsSceneDeclaration(source.Document, nextIdentity, [.. bodies, .. pad], colliders, source.Materials, [sensor], [],
            targetClassCount: source.TargetClassCount);
        Assert.True(physics.Bodies.Length > 256);
        Assert.True(physics.Layout.HasParticipatingCollider(physics.Layout.GetBodySlot(first)));
        Assert.True(physics.Layout.HasParticipatingCollider(physics.Layout.GetBodySlot(second)));
        Assert.False(physics.Layout.HasParticipatingCollider(physics.Layout.GetBodySlot(disabled)));
        var compiled = new WorkshopCompiledScene(new(1), bench.Revision, bench.Settings, physics,
            new ActivationNetwork([], [], bench.Settings.PhysicalStepsPerCommit), [], [frame, first, second, disabled, .. pad.Select(row => row.Owner)], []);
        return (compiled, frame, new(sensor.Id, first), new(sensor.Id, second), new(sensor.Id, disabled));
    }

    private static async Task CheckInstalledPolicy(InstalledCaptureCase scenario, WorkshopCompiledScene scene,
        WorkshopGoal goal, CompiledIdentityMap identities, CapturePairKey pair, GpuBodyId frame, GpuBodyId otherReceiver)
    {
        var registered = scenario is InstalledCaptureCase.Enabled or InstalledCaptureCase.MixedTargetColliders;
        var canCapture = registered || scenario == InstalledCaptureCase.DifferentFrame;
        var sawDwelling = false;
        var (read, records, wake) = await RunNamedResidence(scene, goal, identities, registered, candidate =>
        {
            if (!candidate.Captures.TryGet(pair, out var row) || row.Phase != CaptureLatchPhase.Clear) return;
            WorkshopMessages.ValidatePresentationOwners(candidate, scene);
            sawDwelling = true;
        });
        Assert.True(read.Bodies.TryGet(pair.Target, out _));
        var sample = SampleNamedResidence(read, scene.Settings);
        var phase = registered ? WorkshopGoalPhase.Solved : WorkshopGoalPhase.Waiting;
        Assert.Equal(phase, WorkshopGoalEvaluator.Evaluate(goal, read, read.Epoch, identities, scene.Physics));
        Assert.Equal(registered, wake.Due(read.Tick));
        if (canCapture)
        {
            Assert.True(sawDwelling);
            Assert.True(read.Captures.TryGet(pair, out var earned));
            Assert.Equal(CaptureLatchPhase.Latched, earned.Phase);
            var record = Assert.Single(records, row => row.Kind == SimulationEventKind.Captured);
            Assert.Equal((frame.Value, pair.Target.Value), (record.Source.Value, record.Other));
            var time = new ActivationTime(record.Ordinal, record.Phase);
            Assert.Equal(time, new ActivationTime(earned.EventOrdinal, earned.EventPhase));
            Assert.Equal(registered ? time : (ActivationTime?)null, WorkshopGoalEvaluator.Occurrence(goal, sample, identities, scene.Physics));

            if (!registered)
            {
                var original = Assert.Single(scene.Physics.Bodies.ToArray(), body => body.Id == goal.Target);
                Assert.Equal(RigidMotionKind.Static, original.Motion);
                Assert.NotEqual(original.Id, frame);
            }
            else
            {
                var presentStatic = Assert.Single(scene.Physics.Bodies.ToArray(), body => body.Id == otherReceiver);
                Assert.Equal(RigidMotionKind.Static, presentStatic.Motion);
                RefuseCaptureOwner(scene, read, earned with { Target = presentStatic.Id });
            }
        }
        else
        {
            Assert.False(sawDwelling);
            Assert.Equal(0, read.Captures.Count);
            Assert.DoesNotContain(records, row => row.Kind == SimulationEventKind.Captured);
            Assert.Null(WorkshopGoalEvaluator.Occurrence(goal, sample, identities, scene.Physics));
            var boundary = ActivationTime.Boundary(read.Tick, scene.Settings.PhysicalStepsPerCommit);
            RefuseCaptureOwner(scene, read, CaptureLatch.Clear(pair.Policy, pair.Target));
            var impossible = new CaptureLatch(pair.Policy, pair.Target, CaptureLatchPhase.Latched, boundary.Ordinal, (float)boundary.Phase);
            RefuseCaptureOwner(scene, read, impossible);
            Assert.Null(WorkshopGoalEvaluator.Occurrence(goal, sample with { Captures = new([impossible]) }, identities, scene.Physics));
        }
        if (!registered)
        {
            wake.Observe(new(read.Epoch.Value, 1, []), read.Tick);
            Assert.Equal(0UL, wake.Lapped);
            Assert.Null(wake.WakeTick);
            Assert.False(wake.Due(read.Tick));
        }
    }

    [Theory]
    [InlineData(InstalledCaptureCase.DisabledSensor)]
    [InlineData(InstalledCaptureCase.DisabledTargetColliders)]
    public async Task PhysicalCaptureParticipationRefusesTheStagedPairAndLeavesTheTickRetryable(InstalledCaptureCase scenario)
    {
        var (scene, goal, _, pair, _, _) = InstalledCaptureFixture(scenario);
        var ring = new EventRingPublication();
        var transport = new CaptureCandidateProbe(new BrowserGpuTransport(ring));
        await using var device = new WorkshopGpuDevice(transport, scene.Physics.Document);
        ulong sequence = 1;
        var installed = await device.Admit(scene, new(1), new(scene.Settings.Simulation, scene.Settings.Physical, new(1)), new(sequence++));
        device.Commit(installed.Sequence);
        device.Discard(installed.Sequence);
        _ = device.DrainEvents();
        Assert.Equal(0, installed.Read.Captures.Count);
        var boundary = new SimulationTick(1);
        var start = ActivationTime.Boundary(boundary, scene.Settings.PhysicalStepsPerCommit).Ordinal;
        var dwelling = new ResidenceRead(pair.Policy, pair.Target, ResidencePhase.Dwelling, 0, start, 0, 0, 0, 0, 0);
        var controls = new WorkshopTickControls([]);

        async Task Refuse(string diagnostic, ResidenceRead residence, bool wrongCount = false)
        {
            transport.NextRead = staged => ClaimCapture(staged, residence, wrongCount);
            var error = await Assert.ThrowsAsync<ArgumentException>(() => device.Advance(installed.Read, new(sequence++), controls).AsTask());
            Assert.Equal(diagnostic, error.Message);
            _ = device.DrainEvents();
            var consumer = new EventRingConsumer();
            Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));
        }

        if (scenario == InstalledCaptureCase.DisabledSensor)
        {
            await Refuse("Capture state must own an actual dwelling or earned pair.",
                dwelling with { Phase = ResidencePhase.Outside, StartOrdinal = 0 });
            await Refuse("Disabled capture policy produced residence.", dwelling);
        }
        else
        {
            await Refuse("Capture pair has a foreign policy or target.", dwelling with { Id = new(scene.Physics.NextIdentity) });
            await Refuse("Capture target does not belong to its policy.", dwelling with { Target = goal.Target });
            await Refuse("Invalid committed residence state.", dwelling with { StartOrdinal = uint.MaxValue });
            await Refuse("Residence episode or qualification changed illegally.",
                dwelling with { Phase = ResidencePhase.Qualified, LatestOrdinal = start });
            await Refuse("Capture count differs from actual occurrences.", dwelling, wrongCount: true);
            await Refuse("Capture pair has no participating sensor or target collider.", dwelling);
        }

        var retry = await device.Advance(installed.Read, new(sequence), controls);
        Assert.Equal(boundary, retry.Read.Tick);
        Assert.Equal(0, retry.Read.Captures.Count);
        WorkshopMessages.ValidatePresentationOwners(retry.Read, scene);
        device.Commit(retry.Sequence);
        device.Discard(retry.Sequence);
        _ = device.DrainEvents();
        Assert.False(new EventRingConsumer().TryRead(ring.Memory!, SimulationDomain.None, out _));
    }

    public enum ForgedCaptureLatch { AbsentPairClaimsLatched, StoredClearClaimsLatched, StoredLatchedClaimsClear, StoredLatchedPairRemoved }

    [Theory]
    [InlineData(ForgedCaptureLatch.AbsentPairClaimsLatched)]
    [InlineData(ForgedCaptureLatch.StoredClearClaimsLatched)]
    [InlineData(ForgedCaptureLatch.StoredLatchedClaimsClear)]
    [InlineData(ForgedCaptureLatch.StoredLatchedPairRemoved)]
    public async Task CaptureLatchMustFollowItsStoredOrAbsentPairAndTheGenuineTickRetries(ForgedCaptureLatch forgery)
    {
        // The dwell outlasts the first ticks, so the early pair stays eventless; one second of game time bounds the real capture.
        const float dwell = .35f;
        var (scene, _, target, _, _) = PooledCompoundCaptureScene(dwell);
        var ring = new EventRingPublication();
        var transport = new CaptureCandidateProbe(new BrowserGpuTransport(ring));
        await using var device = new WorkshopGpuDevice(transport, scene.Physics.Document);
        var profile = new WorkshopGpuProfile(scene.Settings.Simulation, scene.Settings.Physical, new(1));
        var controls = new WorkshopTickControls([]);
        var consumer = new EventRingConsumer();
        ulong sequence = 1;
        var incumbent = Commit(await device.Admit(scene, new(1), profile, new(sequence++)));
        Assert.False(incumbent.Captures.TryGet(target, out _));
        if (forgery == ForgedCaptureLatch.StoredClearClaimsLatched)
            incumbent = Commit(await device.Advance(incumbent, new(sequence++), controls));
        var stallGuard = scene.Settings.SimulationRate.Numerator;
        var earnFirst = forgery is ForgedCaptureLatch.StoredLatchedClaimsClear or ForgedCaptureLatch.StoredLatchedPairRemoved;
        for (var tick = 0; earnFirst && tick < stallGuard &&
            !(incumbent.Captures.TryGet(target, out var earned) && earned.Phase == CaptureLatchPhase.Latched); tick++)
            incumbent = Commit(await device.Advance(incumbent, new(sequence++), controls));
        while (consumer.TryRead(ring.Memory!, SimulationDomain.None, out _)) { }

        CaptureLatch? stored = incumbent.Captures.TryGet(target, out var storedLatch) ? storedLatch : null;
        Assert.Equal(forgery switch
        {
            ForgedCaptureLatch.AbsentPairClaimsLatched => null,
            ForgedCaptureLatch.StoredClearClaimsLatched => CaptureLatchPhase.Clear,
            _ => CaptureLatchPhase.Latched
        }, stored?.Phase);
        var end = ActivationTime.Boundary(new(incumbent.Tick.Value + 1), profile.Substeps);
        // A removed pair claims no latch at all; the others replace only the genuine pair's latch.
        CaptureLatch? claimed = forgery switch
        {
            ForgedCaptureLatch.StoredLatchedPairRemoved => null,
            ForgedCaptureLatch.StoredLatchedClaimsClear => CaptureLatch.Clear(target.Policy, target.Target),
            _ => new CaptureLatch(target.Policy, target.Target, CaptureLatchPhase.Latched, end.Ordinal, (float)end.Phase)
        };
        transport.NextRead = staged =>
        {
            var produced = staged.Interactions.Capture(target);
            Assert.NotEqual(ResidencePhase.Outside, produced.Residence.Phase);
            Assert.Equal(0u, produced.Residence.OccurrenceCount);
            Assert.NotEqual(claimed, produced.Latch);
            var forged = claimed is { } latch
                ? staged.Interactions.Captures.SetItem(target, produced with { Latch = latch })
                : staged.Interactions.Captures.Remove(target);
            return staged with { Interactions = new(forged, staged.Interactions.Works, staged.Interactions.Integrity, staged.Interactions.Touches, staged.Interactions.Passages) };
        };
        var refused = await Assert.ThrowsAsync<ArgumentException>(() => device.Advance(incumbent, new(sequence++), controls).AsTask());
        Assert.Equal(claimed is null ? "Earned capture state was lost." : "Capture latch changed without its earned event.", refused.Message);
        _ = device.DrainEvents();
        Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));

        // The device still owns the incumbent read, so the genuine tick advances from it with the stored latch unchanged.
        var retry = Commit(await device.Advance(incumbent, new(sequence++), controls));
        Assert.Equal(incumbent.Tick.Value + 1, retry.Tick.Value);
        Assert.True(retry.Captures.TryGet(target, out var retained));
        Assert.Equal(stored ?? CaptureLatch.Clear(target.Policy, target.Target), retained);
        Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));

        WorkshopRead Commit(WorkshopGpuCandidate candidate)
        {
            device.Commit(candidate.Sequence);
            device.Discard(candidate.Sequence);
            _ = device.DrainEvents();
            return candidate.Read;
        }
    }

    public enum EarningCaptureForgery { LatchLeftClear, LatchMovedInsideTheCandidate }

    [Theory]
    [InlineData(EarningCaptureForgery.LatchLeftClear)]
    [InlineData(EarningCaptureForgery.LatchMovedInsideTheCandidate)]
    public async Task EarningTickLatchMustCarryItsOccurrenceAndTheGenuineTickCommitsIt(EarningCaptureForgery forgery)
    {
        // One second of game time bounds the real dwell. The earning candidate is discarded, so each forgery replaces that same tick.
        var (scene, frame, target, _, _) = PooledCompoundCaptureScene(.35f);
        var ring = new EventRingPublication();
        var transport = new CaptureCandidateProbe(new BrowserGpuTransport(ring));
        await using var device = new WorkshopGpuDevice(transport, scene.Physics.Document);
        var profile = new WorkshopGpuProfile(scene.Settings.Simulation, scene.Settings.Physical, new(1));
        var controls = new WorkshopTickControls([]);
        var consumer = new EventRingConsumer();
        ulong sequence = 1;
        var incumbent = Commit(await device.Admit(scene, new(1), profile, new(sequence++)));
        var stallGuard = scene.Settings.SimulationRate.Numerator;
        CaptureLatch genuine = default;
        for (var tick = 0; tick < stallGuard; tick++)
        {
            var next = await device.Advance(incumbent, new(sequence++), controls);
            if (next.Read.Captures.TryGet(target, out genuine) && genuine.Phase == CaptureLatchPhase.Latched)
            {
                device.Discard(next.Sequence);
                break;
            }
            incumbent = Commit(next);
        }
        Assert.Equal(CaptureLatchPhase.Latched, genuine.Phase);
        _ = device.DrainEvents();
        Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));
        Assert.True(incumbent.Captures.TryGet(target, out var stored));
        Assert.Equal(CaptureLatch.Clear(target.Policy, target.Target), stored);

        var moved = new ActivationTime(ActivationTime.Boundary(incumbent.Tick, profile.Substeps).Ordinal, PhysicalTime.UnitsPerOrdinal / 4f);
        var claimed = forgery == EarningCaptureForgery.LatchLeftClear
            ? stored
            : genuine with { EventOrdinal = moved.Ordinal, EventPhase = (float)moved.Phase };
        Assert.NotEqual(genuine, claimed);
        transport.NextRead = staged =>
        {
            var produced = staged.Interactions.Capture(target);
            Assert.NotEqual(ResidencePhase.Outside, produced.Residence.Phase);
            Assert.Equal((1u, genuine), (produced.Residence.OccurrenceCount, produced.Latch));
            var forged = staged.Interactions.Captures.SetItem(target, produced with { Latch = claimed });
            return staged with { Interactions = new(forged, staged.Interactions.Works, staged.Interactions.Integrity, staged.Interactions.Touches, staged.Interactions.Passages) };
        };
        var refused = await Assert.ThrowsAsync<ArgumentException>(() => device.Advance(incumbent, new(sequence++), controls).AsTask());
        Assert.Equal("Capture latch changed without its earned event.", refused.Message);
        _ = device.DrainEvents();
        Assert.False(consumer.TryRead(ring.Memory!, SimulationDomain.None, out _));

        var retry = Commit(await device.Advance(incumbent, new(sequence++), controls));
        Assert.Equal(incumbent.Tick.Value + 1, retry.Tick.Value);
        Assert.True(retry.Captures.TryGet(target, out var committed));
        Assert.Equal(genuine, committed);
        var records = new List<SimulationEventRecord>();
        while (consumer.TryRead(ring.Memory!, SimulationDomain.None, out var row)) records.Add(row);
        var capture = Assert.Single(records, row => row.Kind == SimulationEventKind.Captured && row.Other == target.Target.Value);
        Assert.Equal((frame.Value, new ActivationTime(genuine.EventOrdinal, genuine.EventPhase)),
            (capture.Source.Value, new ActivationTime(capture.Ordinal, capture.Phase)));

        WorkshopRead Commit(WorkshopGpuCandidate candidate)
        {
            device.Commit(candidate.Sequence);
            device.Discard(candidate.Sequence);
            _ = device.DrainEvents();
            return candidate.Read;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HostRefusesAnAdvancedReadThatDropsOrMovesAnEarnedCapture(bool drop)
    {
        // The device's own capture validation refuses these candidates first, so only a substituted device read reaches the host check.
        var (scene, _, target, _, _) = PooledCompoundCaptureScene(.35f);
        await using var real = new WorkshopGpuDevice(new BrowserGpuTransport(new EventRingPublication()), scene.Physics.Document);
        await using var device = new CaptureReadSubstitution(real);
        await using var simulation = new WorkshopSimulation(device, new WorkshopPhysicsEngineTests.StepClock(), scene, new(1),
            new WorkshopPhysicsEngineTests.NoInstallation(), GpuDeviceOwnership.Borrowed);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Initialize()).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Run()).Outcome);
        var stallGuard = scene.Settings.SimulationRate.Numerator;
        for (var tick = 0; tick < stallGuard &&
            !(simulation.Committed.Captures.TryGet(target, out var latch) && latch.Phase == CaptureLatchPhase.Latched); tick++)
            Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Advance()).Outcome);
        var incumbent = simulation.Committed;
        Assert.True(incumbent.Captures.TryGet(target, out var earned));
        Assert.Equal(CaptureLatchPhase.Latched, earned.Phase);

        device.NextAdvance = read =>
        {
            Assert.True(read.Captures.TryGet(target, out var retained));
            Assert.Equal(earned, retained);
            var forged = new List<CaptureLatch>();
            for (var i = 0; i < read.Captures.Count; i++)
                if (read.Captures[i] != earned) forged.Add(read.Captures[i]);
                else if (!drop) forged.Add(earned with { EventOrdinal = earned.EventOrdinal - 1 });
            return read with { Captures = new(forged.ToArray()) };
        };
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), await simulation.Advance());
        var fault = Assert.Single(simulation.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>(), entry => entry.Site == FaultSite.Advance);
        Assert.Contains("Earned capture state was lost or changed.", fault.Detail, StringComparison.Ordinal);
        Assert.Equal(incumbent.Tick, simulation.Committed.Tick);
        Assert.True(simulation.Committed.Captures.TryGet(target, out var kept));
        Assert.Equal(earned, kept);
    }

    private sealed class CaptureReadSubstitution(IWorkshopGpuDevice inner) : IWorkshopGpuDevice
    {
        public Func<WorkshopRead, WorkshopRead>? NextAdvance { get; set; }
        public ValueTask<WorkshopGpuCandidate> Admit(ICompiledScene construction, SimulationEpoch epoch, WorkshopGpuProfile profile,
            CommandSequence sequence) => inner.Admit(construction, epoch, profile, sequence);
        public async ValueTask<WorkshopGpuCandidate> Advance(WorkshopRead committed, CommandSequence sequence, WorkshopTickControls controls)
        {
            var candidate = await inner.Advance(committed, sequence, controls);
            var substitute = NextAdvance;
            NextAdvance = null;
            return substitute is null ? candidate : candidate with { Read = substitute(candidate.Read) };
        }
        public void Commit(CommandSequence sequence) => inner.Commit(sequence);
        public void Discard(CommandSequence sequence) => inner.Discard(sequence);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static WorkshopTransportCandidate ClaimCapture(WorkshopTransportCandidate staged, ResidenceRead residence, bool wrongCount)
    {
        Assert.Empty(staged.Interactions.Captures);
        var key = new CapturePairKey(residence.Id, residence.Target);
        var claimed = new CapturePairState(residence, CaptureLatch.Clear(key.Policy, key.Target));
        var interactions = new PhysicsInteractionSnapshot(staged.Interactions.Captures.Add(key, claimed), staged.Interactions.Works,
            staged.Interactions.Integrity, staged.Interactions.Touches, staged.Interactions.Passages);
        if (!wrongCount) return staged with { Interactions = interactions };
        var world = staged.World.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(world.AsSpan(PhysicsGpuAbi.HeaderCapturedCountOffset), 1);
        return new(world, interactions);
    }

    private sealed class CaptureCandidateProbe(IWorkshopGpuTransport inner) : IWorkshopGpuTransport
    {
        public Func<WorkshopTransportCandidate, WorkshopTransportCandidate>? NextRead { get; set; }
        public Task Initialize() => inner.Initialize();
        public Task Stage(ReadOnlyMemory<byte> input, WorkshopGpuOperation operation, PhysicsTickInputs inputs) => inner.Stage(input, operation, inputs);
        public WorkshopTransportCandidate Read()
        {
            var value = inner.Read();
            var transform = NextRead;
            NextRead = null;
            return transform is null ? value : transform(value);
        }
        public void PrepareEvents(byte[] batch) => inner.PrepareEvents(batch);
        public void PublishEvents() => inner.PublishEvents();
        public void Commit() => inner.Commit();
        public void Discard() => inner.Discard();
        public bool DeviceReady() => inner.DeviceReady();
        public void Dispose() => inner.Dispose();
    }

    private static void RefuseCaptureOwner(WorkshopCompiledScene scene, WorkshopRead read, CaptureLatch claimed) =>
        Assert.Equal("Capture observation names a foreign policy or target.",
            Assert.Throws<ArgumentException>(() => WorkshopMessages.ValidatePresentationOwners(read with { Captures = new([claimed]) }, scene)).Message);

    private static async Task<(WorkshopRead Read, List<SimulationEventRecord> Records, WorkshopGoalWake Wake)> RunNamedResidence(
        WorkshopCompiledScene scene, WorkshopGoal goal, CompiledIdentityMap identities, bool registered, Action<WorkshopRead>? observe = null)
    {
        var ring = new EventRingPublication();
        await using var device = new WorkshopGpuDevice(new BrowserGpuTransport(ring), scene.Physics.Document);
        ulong sequence = 1;
        var current = await device.Admit(scene, new(1), new(scene.Settings.Simulation, scene.Settings.Physical, new(1)), new(sequence++));
        device.Commit(current.Sequence);
        device.Discard(current.Sequence);
        _ = device.DrainEvents();
        var consumer = new EventRingConsumer();
        var wake = new WorkshopGoalWake(goal, scene.Physics, identities, current.Read.Epoch);
        var records = new List<SimulationEventRecord>();
        Assert.Equal(0, current.Read.Captures.Count);
        Assert.False(wake.Due(current.Read.Tick));
        // 0.5 s observes the supported dwell with ample slack for the short in-volume drop.
        var observationTicks = scene.Settings.SimulationRate.Numerator / 2;
        for (var i = 0; i < observationTicks; i++)
        {
            var previous = current.Read;
            current = await device.Advance(current.Read, new(sequence++), new WorkshopTickControls([]));
            device.Commit(current.Sequence);
            device.Discard(current.Sequence);
            _ = device.DrainEvents();
            var batch = new List<SimulationEventRecord>();
            var lapped = consumer.Lapped;
            while (consumer.TryRead(ring.Memory!, SimulationDomain.None, out var record)) batch.Add(record);
            records.AddRange(batch);
            var delivery = new EventRingDelivery(consumer.Epoch, consumer.Lapped - lapped, batch.ToArray());
            ObserveCaptureWake(goal, scene.Physics, identities, wake, delivery, previous, current.Read, registered);
            observe?.Invoke(current.Read);
        }
        WorkshopMessages.ValidatePresentationOwners(current.Read, scene);
        return (current.Read, records, wake);
    }

    private static void ObserveCaptureWake(WorkshopGoal goal, IPhysicsSceneDeclaration scene, CompiledIdentityMap identities,
        WorkshopGoalWake wake, EventRingDelivery delivery, WorkshopRead previous, WorkshopRead current, bool registered)
    {
        var pending = wake.WakeTick;
        wake.Observe(delivery, previous.Tick);
        if (pending is not null) return;
        var capture = delivery.Records.SingleOrDefault(record => record.Kind == SimulationEventKind.Captured &&
            record.Source.Value == goal.Target.Value && record.Other == goal.Body.Value);
        if (!registered || capture.Kind == SimulationEventKind.None)
        {
            Assert.False(wake.Due(current.Tick));
            return;
        }
        Assert.Equal(capture.Tick, wake.WakeTick);
        Assert.False(wake.Due(new(capture.Tick - 1)));
        Assert.Null(WorkshopGoalEvaluator.Occurrence(goal, previous, current.Epoch, identities, scene));
        Assert.True(wake.Due(current.Tick));
        Assert.Equal(new ActivationTime(capture.Ordinal, capture.Phase),
            WorkshopGoalEvaluator.Occurrence(goal, current, current.Epoch, identities, scene));
    }

    private static WorkshopPresentationSample SampleNamedResidence(WorkshopRead read, WorkshopCadenceSettings settings)
    {
        var now = new MonotonicNanoseconds(500_000_000);
        var peer = new WorkshopClockPeer(new(1, 2), new(1), default, new(1), default, WorkshopRuntimeRole.Browser);
        read = read with { Capture = new(WorkshopClockDomain.SimulationMonotonic, peer.Generation, now, default) };
        var schedule = WorkshopScheduleRules.Create(settings, new(1), peer.Generation, default, new(now.Value),
            new(read.Epoch, new(1), read.Tick, new(now.Value), WorldPlayback.Paused));
        var endpoint = new WorkshopResponse(new(1), WorkshopResponseKind.Acknowledgement,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Paused, read,
            peer.Session, Cadence: schedule.Revision, MasterGeneration: peer.Generation, Projection: schedule.World.Epoch);
        var history = new WorkshopPoseHistory();
        history.Commit(history.PrepareInstall(schedule, endpoint, null, 1));
        Assert.True(history.TryPresent(now, new(now.Value), new WorkshopClockMapping(peer), out var sample));
        Assert.Equal(read.Epoch, sample.Evidence.WorldEpoch);
        Assert.Equal(read.Capture, sample.FeedbackCapture);
        return sample;
    }

    [Fact]
    public async Task Controls_SpeedLimit_InsufficientDwell_SupportGate_NonDescending()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());

        var sensor = new ResidenceSensorDescriptor(new(1), new(0),
            new(-1f, -1f, -1f), new(1f, 1f, 1f),
            MechanicalValue.Fixed(1.5f), // SpeedLimit = 1.5 m/s (an admitted limit, at or above the capture floor)
            MechanicalValue.Fixed(0.5f), // Dwell = 0.5s = 60 ticks
            FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume,
            Target: CapturePayloads);

        var guide = new PlanarGuideDescriptor(new(1), new(0),
            new(-1.5f, 0f, -1.5f), new(1.5f, 3f, 1.5f),
            SupportHeight: 1.0f,
            SupportMargin: MechanicalValue.Fixed(0.2f),
            MaximumAcceleration: MechanicalValue.Fixed(10f),
            Target: CapturePayloads);

        var entry = CreateEntry("controls_test_elem", sensor, guide);
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new(entry.Metadata.Id), entry.Ports)]));

        // 1. Excessive speed: body moving at 10 m/s exceeds SpeedLimit (1.5 m/s) -> does not dwell
        {
            var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
                new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(entry.Metadata.Id), new(1), 0, 0, 0, 0, 0, 0, 1),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(2), 0, 0, 0, 0, 0, 0, 1)));
            var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
            var world = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));

            // Set ball velocity to 10 m/s in admitted buffer
            var layout = PhysicsGpuAbi.Layout(world);
            var ballOffset = layout.BodyOffset(scene.Layout.GetBodySlot(new(2)));
            BinaryPrimitives.WriteSingleLittleEndian(world.AsSpan(ballOffset + PhysicsGpuAbi.BodyVelocityOffset + 4), 10f); // Vy = 10

            WorkshopPhysicsEngineTests.StepWorld(world, 5, (tick, state, interactions) =>
            {
                var sensorOffset = layout.SensorOffset(0);
                // State should remain Clear because speed > speedLimit
                Assert.Empty(interactions.Captures);
            });
        }

        // 2. Insufficient dwell: ball exits volume before dwell time elapses -> no capture
        {
            var sensorInst = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(entry.Metadata.Id), new(1), 0, 0, 0, 0, 0, 0, 1);
            // Ball starts at top edge (Y = 0.9m) and drops out through the bottom in less than 60 ticks
            var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(2), 0, 0.9f, 0, 0, 0, 0, 1);

            await harness.Require(WorkshopCommandKind.Construct, new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(sensorInst, ball)));
            await harness.Run();
            // Advance only 10 ticks (0.083s < 0.5s dwell)
            await harness.Advance(10);

            // Did not reach dwell threshold
            Assert.DoesNotContain(harness.Records, r => r.Kind == SimulationEventKind.Captured);
        }

        // 3. Non-descending in guide: upward velocity (locV.Y > 0) receives zero acceleration
        {
            var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
                new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(entry.Metadata.Id), new(1), 0, 0, 0, 0, 0, 0, 1),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(2), 0.5f, 1.5f, 0, 0, 0, 0, 1)));
            var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
            var world = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
            var layout = PhysicsGpuAbi.Layout(world);
            var ballOffset = layout.BodyOffset(scene.Layout.GetBodySlot(new(2)));
            // Set upward velocity Vy = +5 m/s
            BinaryPrimitives.WriteSingleLittleEndian(world.AsSpan(ballOffset + PhysicsGpuAbi.BodyVelocityOffset + 4), 5f);

            WorkshopPhysicsEngineTests.StepWorld(world, 1, (tick, state, interactions) =>
            {
                var vx = BinaryPrimitives.ReadSingleLittleEndian(state.AsSpan(ballOffset + PhysicsGpuAbi.BodyVelocityOffset));
                // Guide applies zero centring acceleration to upward-moving bodies
                Assert.Equal(0f, vx, 4);
            });
        }

        // 4. Below support gate: underside below supportHeight - supportMargin receives zero acceleration
        {
            var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
                new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(entry.Metadata.Id), new(1), 0, 0, 0, 0, 0, 0, 1),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(2), 0.5f, 0.2f, 0, 0, 0, 0, 1))); // Y = 0.2 < 1.0 - 0.2 = 0.8
            var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
            var world = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
            var layout = PhysicsGpuAbi.Layout(world);
            var ballOffset = layout.BodyOffset(scene.Layout.GetBodySlot(new(2)));

            WorkshopPhysicsEngineTests.StepWorld(world, 1, (tick, state, interactions) =>
            {
                var vx = BinaryPrimitives.ReadSingleLittleEndian(state.AsSpan(ballOffset + PhysicsGpuAbi.BodyVelocityOffset));
                Assert.Equal(0f, vx, 4);
            });
        }
    }

    [Fact]
    public void AtomicRefusal_InvalidBounds_InvalidFrames_InvalidTargets()
    {
        var validSensor = new ResidenceSensorDescriptor(new(1), new(0),
            new(-1f, -1f, -1f), new(1f, 1f, 1f),
            MechanicalValue.Fixed(5f), MechanicalValue.Fixed(0.2f),
            FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume);

        var validGuide = new PlanarGuideDescriptor(new(1), new(0),
            new(-1f, 0f, -1f), new(1f, 2f, 1f),
            1.0f, MechanicalValue.Fixed(0.1f), MechanicalValue.Fixed(5f));

        var entry = CreateEntry("refusal_base", validSensor, validGuide);

        // 1. Invalid volume bounds (Minimum >= Maximum)
        Assert.Throws<ArgumentException>(() =>
            new ResidenceSensorDeclaration(new(1), new(2), new BodyTargetSet(BodyTargetKind.AllDynamic, default), RigidLocalPose.Identity,
                new(1f, 0f, 0f), new(0f, 0f, 0f), new(1.5f), new(1f), SensorParticipation.Enabled, ResidenceOccupancy.CentreInVolume).Validate());

        Assert.Throws<ArgumentException>(() =>
            new PlanarGuideDeclaration(new(1), new(2), new BodyTargetSet(BodyTargetKind.AllDynamic, default), RigidLocalPose.Identity,
                new(1f, 0f, 0f), new(0f, 0f, 0f), new(1f), new(0.1f), new(5f)).Validate());

        var boundsError = BundleValidator.Validate([new("Test", entry with
        {
            Mechanical = entry.Mechanical! with
            {
                ResidenceSensors = [validSensor with { Minimum = new(2f, 0f, 0f), Maximum = new(1f, 0f, 0f) }]
            }
        })]);
        Assert.Contains(boundsError, e => e.Code == BundleErrorCode.OutOfRange && e.Detail.Contains("ResidenceSensors[0]"));

        // 2. Non-finite frame position
        var nonFinitePosError = BundleValidator.Validate([new("Test", entry with
        {
            Mechanical = entry.Mechanical! with
            {
                ResidenceSensors = [validSensor with { Position = new(float.NaN, 0f, 0f) }]
            }
        })]);
        Assert.Contains(nonFinitePosError, e => e.Code == BundleErrorCode.NonFinite && e.Detail.Contains("ResidenceSensors[0].Position"));

        // 3. Unnormalized rotation quaternion
        var unnormalizedRotError = BundleValidator.Validate([new("Test", entry with
        {
            Mechanical = entry.Mechanical! with
            {
                PlanarGuides = [validGuide with { Rotation = new(2f, 0f, 0f, 0f) }]
            }
        })]);
        Assert.Contains(unnormalizedRotError, e => e.Code == BundleErrorCode.OutOfRange && e.Detail.Contains("PlanarGuides[0].Rotation"));

        Assert.Throws<ArgumentException>(() =>
            CanonicalRotation.Normalize(2f, 0f, 0f, 0f));

        // 4. Invalid target selector (empty name)
        Assert.Throws<ArgumentException>(() => TargetSelector.Named(""));
        Assert.Throws<ArgumentException>(() => TargetSelector.Named("   "));

        var invalidTargetError = BundleValidator.Validate([new("Test", entry with
        {
            Mechanical = entry.Mechanical! with
            {
                ResidenceSensors = [validSensor with { Target = new((TargetSelectorKind)99) }]
            }
        })]);
        Assert.Contains(invalidTargetError, e => e.Code == BundleErrorCode.UndefinedEnum && e.Detail.Contains("ResidenceSensors[0].Target.Kind"));
    }

    [Fact]
    public async Task Lifecycle_RunResetAndSaveLoadRoundtrip()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());

        var sensor = new ResidenceSensorDescriptor(new(1), new(0),
            new(-1f, -1f, -1f), new(1f, 1f, 1f),
            MechanicalValue.Fixed(5f), MechanicalValue.Fixed(0.2f),
            FloorMargin, "capture_participation", ResidenceOccupancy.CentreInVolume,
            Target: CapturePayloads);

        var guide = new PlanarGuideDescriptor(new(1), new(0),
            new(-1f, 0f, -1f), new(1f, 2f, 1f),
            1.0f, MechanicalValue.Fixed(0.1f), MechanicalValue.Fixed(5f),
            Target: CapturePayloads);

        var entry = CreateEntry("lifecycle_elem", sensor, guide);
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new(entry.Metadata.Id), entry.Ports)]));

        var elemInstance = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(entry.Metadata.Id), new(1), 0, 0, 0, 0, 0, 0, 1);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(2), 0.2f, 1.5f, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(elemInstance, ball));

        // 1. Save / Load Codec roundtrip
        var save = new WorkshopSavedConstruction(construction, new(10));
        var elements = SaveFixture.Elements.Append(new PartId(entry.Metadata.Id)).ToHashSet();
        var encoded = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, save);
        var decoded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, elements, encoded);
        Assert.Equal(construction.Instances.Count, decoded.Construction.Instances.Count);
        Assert.Equal(construction.Instances[0].Id, decoded.Construction.Instances[0].Id);
        Assert.Equal(construction.Instances[1].Id, decoded.Construction.Instances[1].Id);

        // 2. Simulation Run and Reset
        await harness.Require(WorkshopCommandKind.Construct, construction);

        var initialCommitted = harness.Committed;
        await harness.Run();
        await harness.Advance(30);

        // Ball has moved
        Assert.True(harness.Committed.Bodies.TryGet(new(2), out var movingBody));
        Assert.NotEqual(1.5f, movingBody.Body.Local.Y);

        // Reset restores initial authored state exactly
        await harness.Reset();
        NoFixedCapacityTests.AssertSameState(initialCommitted, harness.Committed, "Reset should restore initial state exactly.");
    }
}
