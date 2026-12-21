using System.Buffers.Binary;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ISLANDS-SLEEP D9 (Constraints §2): a prismatic position drive keeps one arrival state. A new command is pending
/// until the drive is within its 0.5 mm arrival bound of its target, then arrived, which commands no speed, so its island may sleep;
/// it leaves arrival only beyond twice the bound. Read in Runs of a supplied Fixed drive on a 1 kg box (no gravity) on a frictionless
/// prismatic joint to a static frame, through the drive record's committed arrival lane.</summary>
public sealed class PositionDriveArrivalTests
{
    private static (LawWorld World, PrismaticConstraintId Joint, GpuBodyId Slider) FixedDrive(float target)
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.2f));
        var slider = scene.Box(new(0f, 5f, 0f), new(.25f), 1f, LawMaterial.Domino, gravity: 0f);
        var joint = scene.Prismatic(frame, slider, ConstraintFrame.Identity, ConstraintFrame.Identity, -.2f, .2f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, target, .5f, 4f, 20f, 20f);
        return (scene.Admit(), joint, slider);
    }

    /// <summary>The drive's arrival on its committed motor read (D13's committed read, not the raw lane).</summary>
    private static DriveArrival Arrival(LawWorld world, LawState state, PrismaticConstraintId joint) =>
        ArrivalIn(world.Scene, state.World, joint);

    // S5: a Fixed target commanded 0.1 m away. The drive travels (not arrived while more than the bound away), arrives, and its island
    // then sleeps within the 10 s guard with the slider within the 0.5 mm bound of its target. Failures excluded: an arrived drive still
    // commanding speed, so its island never sleeps; an arrival read before the slider reaches its target (arrived on tick 1, 0.1 m off).
    [Fact]
    public void AFixedTargetIsTravelledToArrivedAndItsIslandSleeps()
    {
        var (world, joint, slider) = FixedDrive(.1f);
        var start = world.Initial(slider).Position;
        DriveArrival? first = null;
        int? arrived = null, asleep = null;
        var end = world.Step(10 * world.TicksPerSecond, (tick, state) =>
        {
            var arrival = Arrival(world, state, joint);
            first ??= arrival;
            if (arrival == DriveArrival.Arrived) arrived ??= tick;
            if (state.Asleep(slider)) asleep ??= tick;
        }, supplied: true);
        Assert.Equal(DriveArrival.Travelling, first);
        Assert.NotNull(arrived);
        Assert.True(asleep >= arrived, $"the island slept at tick {asleep}, the drive arrived at tick {arrived}");
        Assert.InRange(Vector3.Distance(end[slider].Position, start), .1f - .0005f, .1f + .0005f);
    }

    // S5 Run-start boundary: a drive whose Fixed target is 0.4 mm away at Run start is arrived on the first tick (within the 0.5 mm
    // bound); one 0.75 mm away is not (beyond the bound, inside twice it), so it travels first. Failure excluded: an arrival read with
    // the leave threshold (twice the bound) at Run start, so 0.75 mm reads arrived and never travels.
    [Theory]
    [InlineData(.0004f, true)]
    [InlineData(.00075f, false)]
    public void ADriveWithinItsBoundAtRunStartIsArrivedOnTheFirstTick(float target, bool arrives)
    {
        var (world, joint, _) = FixedDrive(target);
        DriveArrival? first = null;
        Assert.Equal(DriveArrival.Pending, ArrivalIn(world.Scene, world.Admitted, joint)); // the admission (and so Reset) state
        world.Step(1, (_, state) => first = Arrival(world, state, joint), supplied: true);
        Assert.Equal(arrives ? DriveArrival.Arrived : DriveArrival.Travelling, first);
    }

    // S5 disturbance with hysteresis: the drive of AFixedTargetIsTravelledToArrivedAndItsIslandSleeps, arrived and asleep at 2 s, is shoved
    // back along its axis by a one-tick pulse of an electrical jet above it (its source enabled for one tick through the source-enable run
    // control; the jet's onset wakes the slider through the airflow delivery comparison). A 30 N shove that leaves it 0.6–0.9 mm off its target
    // (precondition) keeps it arrived: it rests where it was left, beyond the 0.5 mm bound, and falls asleep again. A 38 N shove that
    // carries it 1.2–1.8 mm off (precondition, the largest offset reached) takes it out of arrival: it travels back within the bound and
    // sleeps there. Failures excluded: an arrival left inside twice the bound (the small shove is driven back inside 0.5 mm), and a
    // disturbance past twice the bound that keeps the drive arrived (it rests more than 1 mm off target, no return).
    [Theory]
    [InlineData(30f, false)]
    [InlineData(38f, true)]
    public void ADisturbanceInsideTwiceTheBoundKeepsTheDriveArrivedAndOneBeyondItDoesNot(float force, bool leaves)
    {
        var scene = new LawScene(bench: false);
        // A small frame, so the jet's line of sight to the slider's centre (y = 5.1 m once arrived) crosses no frame material.
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.05f));
        var slider = scene.Box(new(0f, 5f, 0f), new(.25f), 1f, LawMaterial.Domino, gravity: 0f);
        var joint = scene.Prismatic(frame, slider, ConstraintFrame.Identity, ConstraintFrame.Identity, -.2f, .2f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, .1f, .5f, 4f, 20f, 20f);
        var nozzle = scene.StaticBox(new(0f, 6.5f, 0f), new(.05f));
        var jet = scene.Source(nozzle, ElectricalEnable.Disabled, power: 10000f);
        scene.ElectricalAirflow(nozzle, jet, force, 12f, axis: -Vector3.UnitY);
        scene.AirflowTarget(slider);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var (asleepBefore, maxOffset) = (false, 0f);
        var travelled = false;
        HeldControls Jet(ElectricalEnable enable) => new([(jet.Id, enable)], new Dictionary<SupplyNodeId, bool>());
        var end = world.Step(5 * tps, (tick, state) =>
        {
            if (tick == 2 * tps) asleepBefore = state.Asleep(slider);
            if (tick <= 2 * tps) return;
            maxOffset = MathF.Max(maxOffset, .1f - (state[slider].Position.Y - 5f));
            travelled |= Arrival(world, state, joint) == DriveArrival.Travelling;
        }, supplied: true, edit: (tick, source, inputs) => tick == 2 * tps + 1 ? world.Inputs(source, Jet(ElectricalEnable.Enabled)) :
            tick == 2 * tps + 2 ? world.Inputs(source, Jet(ElectricalEnable.Disabled)) : inputs);
        var offset = .1f - (end[slider].Position.Y - 5f);
        Assert.True(asleepBefore, "precondition: the arrived drive was not asleep before the shove");
        Assert.True(end.Asleep(slider), "the slider was awake 3 s after the shove");
        if (!leaves)
        {
            Assert.InRange(offset, .0006f, .0009f); // precondition and outcome: it rests where the shove left it
            Assert.False(travelled, "a shove inside twice the bound took the drive out of arrival");
            return;
        }
        Assert.InRange(maxOffset, .0012f, .0018f); // precondition
        Assert.True(travelled, "a shove beyond twice the bound left the drive arrived");
        Assert.True(offset <= .0005f, $"the drive returned to {offset} m off its target");
    }

    private static DriveArrival ArrivalIn(IPhysicsSceneDeclaration scene, byte[] world, PrismaticConstraintId joint)
    {
        // Admission writes the world's prismatic table in declaration order.
        for (var i = 0; i < scene.Prismatics.Length; i++)
            if (scene.Prismatics[i].Id == joint) return PhysicsGpuAbi.ReadPrismaticMotor(world, i).Arrival;
        throw new ArgumentException($"Prismatic {joint.Value} is not declared in the scene.");
    }

    // S5 Directional boundary: a Directional drive's target is its travel limit on the commanded side. Commanded Positive on the first
    // tick with its upper limit 0.4 mm away it is arrived (within the 0.5 mm bound); 0.75 mm away it is travelling. Failure excluded: a
    // Directional arrival read against the wrong limit or with the leave threshold (0.75 mm read arrived, so it never closes the gap).
    [Theory]
    [InlineData(.0004f, true)]
    [InlineData(.00075f, false)]
    public void ADirectionalFirstTickCommandIsArrivedOnlyWithinTheBoundOfItsLimit(float upper, bool arrives)
    {
        var drive = new DirectionalDrive(upper);
        drive.Step(1, PrismaticCommand.Positive);
        Assert.Equal(arrives ? DriveArrival.Arrived : DriveArrival.Travelling, drive.Arrival);
    }

    // S5 re-command and re-send: a Directional drive on a 1.25 mm stroke, commanded Positive, arrives within the 0.5 mm bound of its upper
    // limit, so at least 0.75 mm from its lower one (precondition: more than the bound away); the same command sent every tick for 2 s
    // keeps it arrived every tick and its island falls asleep; a re-command Negative, toward the lower limit, is a new command and reads
    // travelling on its first tick. Failures excluded: a re-sent command read as new (arrival restarting, the island never sleeping), and a
    // re-command that keeps the previous arrival (arrived though beyond the bound of its new target).
    [Fact]
    public void AResentCommandStaysArrivedAndARecommandBeyondTheBoundIsNot()
    {
        var drive = new DirectionalDrive(.00125f);
        drive.Step(120, PrismaticCommand.Positive);
        Assert.Equal(DriveArrival.Arrived, drive.Arrival);
        var left = 0;
        for (var tick = 0; tick < 240; tick++)
        {
            drive.Step(1, PrismaticCommand.Positive);
            if (drive.Arrival != DriveArrival.Arrived) left++;
        }
        Assert.Equal(0, left);
        Assert.True(drive.Asleep, "the arrived drive's island never fell asleep under a re-sent command");
        Assert.True(drive.Coordinate > .0005f, $"precondition: the slider stopped {drive.Coordinate} m from its lower limit");
        drive.Step(1, PrismaticCommand.Negative);
        Assert.Equal(DriveArrival.Travelling, drive.Arrival);
    }

    /// <summary>A supplied Directional drive (SelfLock) on a 0.5 kg slider (no gravity) whose prismatic stroke runs from 0 at the slider's
    /// start to <paramref name="upper"/>, its direction contacts powered by a separate control battery, as in
    /// <c>DirectionalPrismaticTests</c>. Each tick is composed from the world before it with the command's contacts held closed.</summary>
    private sealed class DirectionalDrive
    {
        private static readonly SupplyNodeId Positive = new(100), Negative = new(101);
        private readonly PhysicsSceneDeclaration _scene;
        private readonly GpuBodyId _slider;
        private readonly PrismaticConstraintId _joint;
        private readonly ElectricalSourceId _battery;
        private readonly WorkshopPhysicsEngine _engine = new();
        private PhysicsInteractionSnapshot _interactions = PhysicsInteractionSnapshot.Empty;
        private byte[] _current, _next;

        public DirectionalDrive(float upper)
        {
            var source = new LawScene(false);
            var frame = source.StaticBox(new(0, 5, 0), new(.1f));
            _slider = source.Box(new(0, 5, 0), new(.1f), .5f, LawMaterial.Domino, gravity: 0f);
            _joint = source.Prismatic(frame, _slider, ConstraintFrame.Identity, ConstraintFrame.Identity, 0f, upper, 0f, 0f,
                ConnectedCollision.Disabled);
            var baseScene = source.Admit().Scene;
            ElectricalSourceDeclaration battery = new(new(103), frame, new(1000f), new(100f), 1f, ElectricalEnable.Enabled,
                ElectricalSourcePayment.Store);
            ElectricalSourceDeclaration control = new(new(105), frame, new(1000f), new(100f), 1f, ElectricalEnable.Enabled,
                ElectricalSourcePayment.Store);
            _battery = battery.Id;
            SupplyNodeDeclaration[] nodes = [new(Positive, frame, SupplyNodeKind.Contact), new(Negative, frame, SupplyNodeKind.Contact),
                new(new(102), frame, SupplyNodeKind.Consumer, Consumers: [SupplyConsumer.Prismatic(_joint)]),
                new(new(104), frame, SupplyNodeKind.Source, battery.Id), new(new(106), frame, SupplyNodeKind.Source, control.Id)];
            PrismaticDriveDeclaration[] drives = [new(_joint, upper, .5f, 2f, 20f, 10f, PrismaticTargetSelection.Directional,
                PrismaticInactiveResponse.SelfLock, Positive, Negative)];
            const CuriousContraptions.Abstractions.Electrical.SupplyTerminal powerIn = CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn;
            _scene = new(baseScene.Document, 107, baseScene.Bodies, baseScene.Colliders, baseScene.Materials, [], [],
                prismatics: baseScene.Prismatics, prismaticDrives: drives, electricalSources: [battery, control], supplyNodes: nodes,
                supplyEdges: [new(new(104), new(102), powerIn), new(new(106), Positive, powerIn), new(new(106), Negative, powerIn)]);
            _current = PhysicsGpuAbi.Admission(_scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
            _next = new byte[_current.Length];
        }

        public DriveArrival Arrival => ArrivalIn(_scene, _current, _joint);

        /// <summary>The slider's travel from its start (y = 5 m), the stroke's lower limit, along the joint's axis, world +Y (m).</summary>
        public float Coordinate => LawState.Read(_scene, _current, _slider).Position.Y - 5f;

        public bool Asleep => (BodySleepPhase)BinaryPrimitives.ReadUInt32LittleEndian(
            _current.AsSpan(_scene.Layout.GetBodyOffset(_slider) + PhysicsGpuAbi.BodySleepPhaseOffset)) == BodySleepPhase.Asleep;

        public void Step(int ticks, PrismaticCommand command)
        {
            var held = new HeldControls([(_battery, ElectricalEnable.Enabled)], new Dictionary<SupplyNodeId, bool>
            {
                [Positive] = command is PrismaticCommand.Positive or PrismaticCommand.Conflict,
                [Negative] = command is PrismaticCommand.Negative or PrismaticCommand.Conflict
            });
            for (var tick = 0; tick < ticks; tick++)
            {
                _interactions = _engine.Advance(_current, _next, SupplyRoutes.Compose(_scene, _current, held), _interactions);
                (_current, _next) = (_next, _current);
            }
        }
    }
}
