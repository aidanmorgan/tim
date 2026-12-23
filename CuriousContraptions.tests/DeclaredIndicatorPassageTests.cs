using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>C-Lamp+Detector (Stories 9A.36 and 9A.37): the Signal lamp and the Ball detector are generic instances whose nodes are
/// selected by their packages' declared capabilities: the lamp's indicator input and the detector's passage aperture. Each compile
/// law is one shared helper (<see cref="WorkshopActivationCompiler.IndicatorKind"/>) that the production compile calls, so a
/// synthetic declaration (a second level input) is observable through it; the detector's aperture compiles into the physics scene
/// in its frame body's coordinates, and the production engine counts its crossings. Lamp and detector saves written by the
/// record-path encoder at 54ffd9f0 load as the same generic instances at both decode
/// boundaries; since 9A.32's slot renumbering, one holding a counter is refused with the typed reason.</summary>
public sealed class DeclaredIndicatorPassageTests
{
    private static readonly double H = Math.Sqrt(.5);
    private static WorkshopConnection Signal(GpuBodyId source, GpuBodyId target, PortId input = default) =>
        new(source, new PortId("ActivationOut"), target, input == default ? new PortId("ActivationIn") : input, WorkshopConnectionDomain.Activation);
    private static WorkshopConstruction Bench(IWorkshopInstance[] instances, params WorkshopConnection[] links) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(instances), Connections: new(links));
    private static ActivationNodeDeclaration Node(IActivationProgram network, GpuBodyId owner) =>
        Assert.Single(network.Nodes.ToArray(), node => node.Owner == owner);

    // ---------- selection by declaration ----------

    // The placed lamp and detector are their packages' generic instances with no parameters; the compiler selects their nodes from
    // the declarations: an unwired or pulse-fed lamp holds its first input, a level-fed one follows the level, and the detector compiles
    // one passage sensor from its aperture. Control: a Wall (a generic instance with no signal capability) compiles no node.
    [Fact]
    public void TheLampAndDetectorCompileTheNodesTheirDeclarationsSelect()
    {
        var lamp = PlacedParts.Lamp(new(1), 3, 1, 0, 0, 0, 0, 1);
        var fed = PlacedParts.Lamp(new(2), 3, 4, 0, 0, 0, 0, 1);
        var level = PlacedParts.Lamp(new(3), 3, 7, 0, 0, 0, 0, 1);
        var detector = PlacedParts.Detector(new(4), -3, 1, 0, 0, 0, (float)(-H), (float)(H));
        var latch = PlacedParts.Latch(new(5), -6, 1, 0, 0, 0, 0, 1);
        var wall = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(6), 9, 1, 0, 0, 0, 0, 1);
        foreach (var part in new[] { lamp, fed, level, detector })
            Assert.Empty(Assert.IsType<WorkshopGenericInstance>(part).Parameters);
        var bench = Bench([lamp, fed, level, detector, latch, wall], Signal(detector.Id, fed.Id), Signal(latch.Id, level.Id));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, bench);
        Assert.Equal(ActivationNodeKind.StickyFirstInput, Node(network, lamp.Id).Kind);
        Assert.Equal(ActivationNodeKind.StickyFirstInput, Node(network, fed.Id).Kind);
        Assert.Equal(ActivationNodeKind.Level, Node(network, level.Id).Kind);
        var sensor = Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, bench, new(1, 2)).PassageSensors.ToArray());
        Assert.Equal((ActivationNodeKind.PassageSource, sensor.Id), (Node(network, detector.Id).Kind, Node(network, detector.Id).Passage));
        // The aperture is in the turned detector body's own frame: at its origin with no turn of its own (an aperture turned by its
        // owner twice is 90° off, W 0.71; one left at the instance's cell origin is centimetres off).
        Assert.Equal(detector.Id, sensor.Frame);
        Assert.True(MathF.Abs(sensor.Pose.Rotation.W) > .9999f, $"aperture turned {sensor.Pose.Rotation} in its frame");
        Assert.True(new System.Numerics.Vector3(sensor.Pose.Translation.X, sensor.Pose.Translation.Y, sensor.Pose.Translation.Z).Length() < 1e-4f);
        Assert.DoesNotContain(network.Nodes.ToArray(), node => node.Owner == wall.Id);
    }

    // The indicator follows a level only through its declared input. On the lamp's own ActivationIn a latch makes it follow; the same
    // wiring read through a synthetic indicator on SetIn (a second level-admitting input) holds the first input instead.
    [Fact]
    public void AnIndicatorFollowsALevelOnlyOnItsDeclaredInput()
    {
        var lamp = PlacedParts.Lamp(new(1), 3, 1, 0, 0, 0, 0, 1);
        var latch = PlacedParts.Latch(new(2), -3, 1, 0, 0, 0, 0, 1);
        var hit = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(3), 0, 4, 0, 0, 0, 0, 1);
        var level = Bench([lamp, latch, hit], Signal(latch.Id, lamp.Id));
        var levelGraph = new WorkshopSignalGraph(level.Instances, level.Connections);
        Assert.Equal(ActivationNodeKind.Level, WorkshopActivationCompiler.IndicatorKind(level.Instances.Identities[lamp.Id].Signals[new("signal")].Node, levelGraph));
        var unwired = level with { Connections = WorkshopConnections.Empty };
        Assert.Equal(ActivationNodeKind.StickyFirstInput, WorkshopActivationCompiler.IndicatorKind(unwired.Instances.Identities[lamp.Id].Signals[new("signal")].Node, new(unwired.Instances, unwired.Connections)));
        var pulse = Bench([lamp, latch, hit], Signal(hit.Id, lamp.Id));
        Assert.Equal(ActivationNodeKind.StickyFirstInput, WorkshopActivationCompiler.IndicatorKind(pulse.Instances.Identities[lamp.Id].Signals[new("signal")].Node, new(pulse.Instances, pulse.Connections)));
        Assert.Throws<ArgumentException>(() => new SignalIndicatorDescriptor(new("")));
    }

    // ---------- the aperture law (production engine, compiled aperture) ----------

    /// <summary>Forward Passages by one Basketball launched weightless along the detector's +X at 2 m/s, <paramref name="y"/> above
    /// the bore axis, from <paramref name="from"/> to <paramref name="to"/> (the detector frame at (0, detectorY, 0), unrotated), with
    /// the compiled aperture shaped by <paramref name="aperture"/>. The collar's colliders are left out: these cases test the aperture
    /// law on the ball's centre line, which a solid collar would deflect.</summary>
    private static int Crossings(Func<PassageSensorDeclaration, PassageSensorDeclaration> aperture, float from, float to, float y,
        double detectorY = 3)
    {
        var detector = PlacedParts.Detector(new(10), 0, (float)detectorY, 0, 0, 0, 0, 1);
        var ball = new GpuBodyId(2);
        var start = new System.Numerics.Vector3(from, (float)(detectorY + y), 0f);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Bench([detector,
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), ball, start.X, start.Y, 0, 0, 0, 0, 1)]), new(1, 2));
        var world = PassageWorlds.Launched(scene, ball, start, new(2f, 0f, 0f),
            apertures: [aperture(Assert.Single(scene.PassageSensors.ToArray()))], frameColliders: false);
        return PassageWorlds.Run(world, (int)MathF.Ceiling((to - from) / 2f * 120f)).Fired.Count;
    }

    private static PassageSensorDeclaration Shipped(PassageSensorDeclaration compiled) => compiled;

    // C-Lamp F3 (Story 9A.44 T12): a detector placed off the cell grid at y = 3.03 m (cell 48, remainder 0.48 cells = 0.03 m) has its
    // aperture at that placed pose, so a ball crossing 0.64 m above the placed axis is inside the 0.65 m bore and counts. Were the
    // remainder dropped (the aperture at the cell origin, 3.0 m), the same path would run 0.67 m off the axis and count nothing;
    // control: crossing 0.66 m above the placed axis does not count.
    [Theory]
    [InlineData(.64f, 1)]
    [InlineData(.66f, 0)]
    public void AnOffGridDetectorCountsACrossingAtItsPlacedPose(float above, int expected)
    {
        const double y = 3.03;
        var detector = PlacedParts.Detector(new(10), 0, (float)(y), 0, 0, 0, 0, 1);
        Assert.Equal(48, detector.Cell.Y);
        // 0.1 mm preserves the authored pose, well below the 1 cm aperture controls.
        Assert.InRange((detector.Cell.Y + (double)detector.Local.Y) / 16, y - .0001, y + .0001);
        Assert.Equal(expected, Crossings(Shipped, -1f, 1f, above, y));
    }

    // CAT-002 boundary: a centre crossing just inside the 0.65 m bore counts once, just outside counts nothing.
    [Theory]
    [InlineData(.64f, 1)]
    [InlineData(.66f, 0)]
    public void ACrossingJustInsideTheBoreCountsAndJustOutsideDoesNot(float offset, int expected) =>
        Assert.Equal(expected, Crossings(Shipped, -1f, 1f, offset));

    // An aperture's own radius and clearance govern it: a crossing 0.5 m off the axis counts in the 0.65 m bore but not in a 0.3 m
    // one; a ball first seen 0.6 m upstream is armed by the 0.02 m clearance (its line is that plus the ball's 0.34 m reach, 0.36 m)
    // but not by a 0.5 m one (0.84 m line), which arms it from 0.9 m.
    [Fact]
    public void AnAperturesOwnRadiusAndClearanceGovernIt()
    {
        static PassageSensorDeclaration Narrow(PassageSensorDeclaration compiled) => compiled with { Radius = new(.3f) };
        static PassageSensorDeclaration Wide(PassageSensorDeclaration compiled) => compiled with { RearmClearance = new(.5f) };
        Assert.Equal(1, Crossings(Shipped, -1f, 1f, .5f));
        Assert.Equal(0, Crossings(Narrow, -1f, 1f, .5f));
        Assert.Equal(1, Crossings(Shipped, -.6f, 1f, 0f));
        Assert.Equal(0, Crossings(Wide, -.6f, 1f, 0f));
        Assert.Equal(1, Crossings(Wide, -.9f, 1f, 0f));
    }

    // Frame-local compile (D12), V14: a detector placed off the grid at (0.03, 3.01, −0.02) m and turned 45° about Z. Its aperture is
    // the detector body's origin, so by hand it sits at the placed point and faces forward = (cos 45°, sin 45°, 0). A ball launched
    // along forward through a point 0.6 m to the side of the placed axis (inside the 0.65 m bore) counts once; 0.7 m to the side
    // (outside) counts nothing. Failure: an unturned aperture (facing +X) meets the 0.6 m path 0.85 m off its axis and counts nothing.
    [Theory]
    [InlineData(.6f, 1)]
    [InlineData(.7f, 0)]
    public void ATurnedOffGridDetectorCountsAtItsPlacedPointAlongItsTurnedAxis(float lateral, int expected)
    {
        var turn = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitZ, MathF.PI / 4f);
        var placed = new System.Numerics.Vector3(.03f, 3.01f, -.02f);
        var detector = PlacedParts.Detector(new(11), placed.X, placed.Y, placed.Z, turn.X, turn.Y, turn.Z, turn.W);
        Assert.NotEqual(default, detector.Local);
        var forward = new System.Numerics.Vector3(MathF.Sqrt(.5f), MathF.Sqrt(.5f), 0f);
        var side = new System.Numerics.Vector3(-MathF.Sqrt(.5f), MathF.Sqrt(.5f), 0f);
        var ball = new GpuBodyId(2);
        var start = placed + side * lateral - forward;
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Bench([detector,
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), ball, start.X, start.Y, start.Z, 0, 0, 0, 1)]), new(1, 2));
        Assert.Equal(detector.Id, Assert.Single(scene.PassageSensors.ToArray()).Frame);

        var (fired, _) = PassageWorlds.Run(PassageWorlds.Launched(scene, ball, start, forward * 2f, frameColliders: false), 120);

        Assert.Equal(expected, fired.Count);
    }

    // ---------- D6: record-path saves load as the generic instances; forged records are refused at both boundaries ----------

    // Written by the production save encoder at 54ffd9f0 on the record path (evidence-c-lamp-detector/baseline/capture/old-saves; the
    // provenance is that directory's old-saves.sha256): a lamp, a locked rotated detector, and a detector wired to a lamp and to a
    // counter that lights a second lamp, beside one Basketball.
    private const string LampSave = "vAAAABQAAABDQ1dTAAAAAAgAFAAIAAQACAAAABwAAAAJAAAAAAAAAAAAAAAMACgAIAAIAAAABAAMAAAAJAAAAAIAAAABAAAAAgAAAAIAAAA8AAAAAQAAAAIAAAAAAAAAAQAAABQAAAAQADwAMAAsAAAAIAAUAAQAEAAAAAAAAAAAAAAAAAAAAAAAgD8AAAAAAAAAAAAAAAAAAAAAEAAAAAAAAAAQAAAAAQAAAAAAAAAAAAAABAAAAGxhbXAAAAAA";
    private const string DetectorSave = "zAAAABQAAABDQ1dTAAAAAAgAFAAIAAQACAAAABwAAAAJAAAAAAAAAAAAAAAMACwAIAAIAAAABAAMAAAAKAAAAAIAAAABAAAAAgAAAAIAAAA8AAAAAQAAAAIAAAAAAAAAAAAAAAEAAAAUAAAAEABAADQAMAAvACAAFAAEABAAAAAAAAAAAAAAAPQENb/0BDU/AAAAAAAAAAAAAAAAKAAAABAAAADs////AAAAARAAAAABAAAAAAAAAAAAAAANAAAAYmFsbF9kZXRlY3RvcgAAAA==";
    private const string WiredSave = "rAIAABQAAABDQ1dTAAAAAAgAFgAIAAQACAAAACAAAAAJAAAAAAAAAAAAAAAAAA4AMAAkAAwAAAAIAAQADgAAACwAAACMAAAAAgAAAAEAAAACAAAAAgAAADwAAAABAAAAAgAAAAAAAAAAAAAAAwAAAAEAAAAAAAAAAgAAAAAAAAABAAAAAQAAAAQAAAAAAAAAAQAAAAAAAAAEAAAAAAAAAAEAAAABAAAABAAAAAAAAAAEAAAAAAAAAAUAAAAAAAAAAQAAAAEAAAAEAAAAAAAAAAUAAACMAQAAMAEAANwAAABsAAAABAAAAJj+//8AAAAAAAAAAAAAAAAAAIA/AAAAAAAAAAAAAAAAQAAAABAAAAAwAAAAEAAAAAUAAAAAAAAAAAAAAAQAAABsYW1wAAAeAEAANAAwAAAAJAAYAAgAAAAAAAAAAAAAAAAABAAeAAAAAgAAAAAAAAAAAAAAAAAAAAAAgD8AAAAAAAAAAAAAAADA////EAAAAAAAAAAQAAAABAAAAAAAAAAAAAAABwAAAGNvdW50ZXIAIABAADAALAAAACAAFAAEAAAAAAAAAAAAAAAAAAAAPAAgAAAAAAAAAAAAAAAAAAAAAACAPwAAAAC4HqU9AAAAAAAAAAAuAAAAAAAAABgAAAADAAAAAAAAAAAAAAAEAAAAAAAAAAQAAABiYWxsAAAAALj///8AAAAAAAAAAAAAAAAAAIA/AAAAAAAAAAAAAAAAQAAAABAAAAAAAAAAEAAAAAIAAAAAAAAAAAAAAAQAAABsYW1wAAAAABAAPAAwACwAAAAgABQABAAQAAAAAAAAAAAAAAD0BDW/9AQ1PwAAAADD9eC+AAAAAAAAAAADAAAAAAAAABAAAAABAAAAAAAAAAAAAAANAAAAYmFsbF9kZXRlY3RvcgAAAA==";

    private static WorkshopConstruction WiredBench()
    {
        var floor = (double)WorkshopConstruction.WorkbenchSurface.Value;
        var detector = PlacedParts.Detector(new(1), 0, (float)(floor + .62), 0, 0, 0, (float)(-H), (float)(H));
        var counter = PlacedParts.Counter(new(4), -4, 1, 0, 0, 0, 0, 1, 2);
        return Bench([detector, PlacedParts.Lamp(new(2), 4, 1, 0, 0, 0, 0, 1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(3), 0, (float)(floor + .34 + 3), 0, 0, 0, 0, 1), counter, PlacedParts.Lamp(new(5), 4, 1, 3, 0, 0, 0, 1)],
            Signal(detector.Id, new(2)), Signal(detector.Id, counter.Id), Signal(counter.Id, new(5)));
    }

    public static TheoryData<string, string> RecordPathSaves() => new()
    {
        { "lamp", LampSave },
        { "detector", DetectorSave }
    };

    // 9A.32 removed four InstanceRecord fields and renumbered the later slots, so the wired save's counter target count (slot 12 at
    // 54ffd9f0) now lies beyond the table (10 fields at 9A.32, 8 since C-Memory). S5c: the verifier refuses a vtable entry beyond the
    // current table, so the save is VerifierRejected at the save boundary.
    [Fact]
    public void TheWiredRecordPathSaveIsRefusedAfterTheSlotRenumbering()
    {
        var bytes = Convert.FromBase64String(WiredSave);
        SaveFixture.Refused(WorkshopSaveRejection.VerifierRejected, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, bytes));
    }

    [Theory]
    [MemberData(nameof(RecordPathSaves))]
    public void HistoricalSaveIsRefusedAndCurrentGenericInstancesLoadAtBothBoundaries(string name, string base64)
    {
        var bytes = Convert.FromBase64String(base64);
        var expected = name switch
        {
            "lamp" => Bench([PlacedParts.Lamp(new(1), 0, 1, 0, 0, 0, 0, 1)]),
            "detector" => Bench([PlacedParts.Detector(new(1), 2.5f, 1, -1.25f, 0, 0, (float)(-H), (float)(H), locked: true)]),
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
        SaveFixture.Refused(WorkshopSaveRejection.MissingField, () => WorkshopSaveCodec.Decode(
            RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, bytes));
        var current = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(expected, new(9)));
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, current);
        Assert.Equal(new WorkshopSavedConstruction(expected, new(9)), loaded);
        var records = WorkshopSaveCodec.Open(RuntimeTestServices.Core.Codecs.Commands, current).Construction!.Value;
        for (var i = 0; i < records.InstancesLength; i++)
            Assert.Equal(expected.Instances[i], WorkshopAuthoringFlatBuffers.MapInstance(records.Instances(i)!.Value));
    }

    // The saved and loaded wired bench runs: the ball passes the detector twice, so the first lamp is lit and the counter (target 2) lit
    // the second. (Until 9A.32 this loaded the record-path save; that save is now refused above, so the bench is saved by the current
    // encoder.)
    [Fact]
    public async Task TheSavedAndLoadedWiredBenchPassesTwice()
    {
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,
            WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new WorkshopSavedConstruction(WiredBench(), new(9)))).Construction;
        Assert.Equal(WiredBench(), loaded);
        var (_, reads, _, _) = await WorkshopIntegrationHarness.ObserveReset(loaded, 4 * 120);
        bool Lit(GpuBodyId owner) => Enumerable.Range(0, reads[^1].Activations.Count)
            .Any(i => reads[^1].Activations[i].Owner == owner && reads[^1].Activations[i].Phase == ActivationPhase.Latched);
        Assert.True(Lit(new(2)) && Lit(new(5)));
    }

    // Reset is exact in one simulation: the passage cursor, the detector's pulse, the lamp's latch and the counter all return to the
    // built state, so the same run replays tick for tick, both passes included (a cursor left unarmed would miss the second run's
    // first pass and the counter's lamp would stay dark).
    [Fact]
    public async Task ResetRestoresThePassageCursorPulseLatchAndCountInOneSimulation()
    {
        await using var device = new WorkshopGpuDevice(new CuriousContraptions.Simulation.BrowserGpuTransport(new CuriousContraptions.Abstractions.EventRingPublication()), new(101, 206));
        await using var simulation = new WorkshopSimulation(device, new WorkshopPhysicsEngineTests.StepClock(), CompiledSceneFixture.Compile(new(new(1), WorkshopCadenceSettings.Default(), WorkshopInstances.Empty)),
            new(1), new WorkshopPhysicsEngineTests.NoInstallation(), GpuDeviceOwnership.Borrowed);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Initialize()).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Construct(CompiledSceneFixture.Compile(WiredBench()))).Outcome);
        var built = simulation.Committed;
        async Task<List<WorkshopRead>> Run()
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Run()).Outcome);
            var reads = new List<WorkshopRead>();
            for (var tick = 0; tick < 4 * 120; tick++)
            {
                Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Advance()).Outcome);
                reads.Add(simulation.Committed);
            }
            return reads;
        }
        static int FirstLit(List<WorkshopRead> reads, GpuBodyId owner) => reads.FindIndex(read => Enumerable.Range(0, read.Activations.Count)
            .Any(i => read.Activations[i].Owner == owner && read.Activations[i].Phase == ActivationPhase.Latched));
        var first = await Run();
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Reset()).Outcome);
        var reset = simulation.Committed;
        NoFixedCapacityTests.AssertSameState(built, reset, "Reset");
        for (var i = 0; i < reset.Memory.Count; i++) Assert.Equal(built.Memory[i], reset.Memory[i]);
        Assert.Equal(Enumerable.Range(0, built.Activations.Count).Select(i => built.Activations[i]),
            Enumerable.Range(0, reset.Activations.Count).Select(i => reset.Activations[i]));
        var second = await Run();
        var (lamp, counted) = (FirstLit(second, new(2)), FirstLit(second, new(5)));
        Assert.True(lamp > 0 && counted > lamp, $"both passes after Reset: first at read {lamp}, second at read {counted}");
        Assert.True(FirstLit(first, new(2)) > 0 && FirstLit(first, new(5)) > FirstLit(first, new(2)), "both passes occur in causal order in the first run");
    }

    // A lamp or detector record carries no typed field and no parameter: each is refused OutOfRange by the save pre-validation and by
    // the command decoder's instance mapping. (On the record path the command boundary admitted a typed field.) Control: the bare record
    // loads as the generic instance at both.
    [Theory]
    [InlineData("lamp")]
    [InlineData("ball_detector")]
    public void ARecordCarryingATypedFieldOrAParameterIsRefusedAtBothBoundaries(string part)
    {
        void Refused(byte[] bytes, string what)
        {
            var save = Assert.Throws<WorkshopSaveRejectedException>(() => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, bytes));
            Assert.True(save.Reason == WorkshopSaveRejection.OutOfRange, $"{part} {what}: {save.Reason}");
            var record = WorkshopSaveCodec.Open(RuntimeTestServices.Core.Codecs.Commands, bytes).Construction!.Value.Instances(0)!.Value;
            Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => WorkshopAuthoringFlatBuffers.MapInstance(record)).Reason);
        }
        Refused(PayloadInstanceTests.GenericSave(part, [("radius", .5f)]), "parameter");
        var bare = PayloadInstanceTests.GenericSave(part);
        var loaded = Assert.IsType<WorkshopGenericInstance>(Assert.Single(WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, bare).Construction.Instances));
        Assert.Equal((new PartId(part), 0), (loaded.PartId, loaded.Parameters.Count));
        Assert.Equal(loaded, WorkshopAuthoringFlatBuffers.MapInstance(WorkshopSaveCodec.Open(RuntimeTestServices.Core.Codecs.Commands, bare).Construction!.Value.Instances(0)!.Value));
    }

    // D5: the two level-wiring refusals keep their ordinals and display text under their capability names.
    [Fact]
    public void TheLevelWiringRefusalsKeepTheirOrdinalsAndText()
    {
        Assert.Equal((7u, 8u), ((uint)WorkshopEditRejection.LevelDrivesLevelInputOnly, (uint)WorkshopEditRejection.LevelInputFollowsOneLevel));
        var latch = PlacedParts.Latch(new(1), 0, 0, 0, 0, 0, 0, 1);
        var lamp = PlacedParts.Lamp(new(2), 3, 0, 0, 0, 0, 0, 1);
        var counter = PlacedParts.Counter(new(3), -3, 0, 0, 0, 0, 0, 1, 3);
        var instances = new WorkshopInstances(latch, lamp, counter);
        Assert.Equal("A level output connects only to an input that admits a level.", EditRefusal.Is(WorkshopEditRejection.LevelDrivesLevelInputOnly,
            () => new WorkshopConnections(Signal(latch.Id, counter.Id)).Validate(RuntimeTestServices.Core.Supply, instances)).Message);
        Assert.Equal("A level input takes exactly one source.", EditRefusal.Is(WorkshopEditRejection.LevelInputFollowsOneLevel,
            () => new WorkshopConnections(Signal(latch.Id, lamp.Id), Signal(counter.Id, lamp.Id)).Validate(RuntimeTestServices.Core.Supply, instances)).Message);
    }
}
