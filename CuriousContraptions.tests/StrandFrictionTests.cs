using System.Buffers.Binary;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;
using Google.FlatBuffers;
using Wire = CuriousContraptions.Wire;

namespace CuriousContraptions.Tests;

/// <summary>A taut strand rubs where it is held (Constraints §4, strand friction): what hangs on it stops tipping and spinning about its
/// knot and goes on swinging, and over a wheel a sideways swing dies down. Runs last 30 s, the length of a Run.</summary>
public sealed class StrandFrictionTests
{
    private const int Second = 120, Run = 30 * Second;

    /// <summary>A Weight on a straight rope of 1.8 m below a Hook: the rope's swing from straight down and the Weight's tip against the
    /// rope, both in radians, at the start and as the greatest of the last 3 s, and the most energy gained at any time.</summary>
    private static async Task<(float Swing, float Tip, float Gained)> Hang(float mass, float swing, float tip, bool rubs = true)
    {
        var eye = 1.8f * new Vector3(MathF.Sin(swing), -MathF.Cos(swing), 0);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, tip);
        var tie = DeclaredPorts.Current.LocalPosition(WeightTests.Placed(2, 0, 0, 0, mass), new PortId("Tie"));
        var at = WheelRopes.Wheel + eye - Vector3.Transform(tie, turn);
        var weight = WeightTests.Placed(2, at.X, at.Y, at.Z, mass, turn.X, turn.Y, turn.Z, turn.W);
        var machine = WheelRopes.Roped(WheelRopes.Anchor(1, Vector3.Zero), weight);
        var turning = WheelRopes.Spin(machine, weight);
        float Energy(WorkshopRead read) => WheelRopes.Energy(read, (weight, mass)) + turning(read);
        (float Swing, float Tip) Lean(WorkshopRead read)
        {
            var rope = Assert.Single(read.Presentation.Ropes.ToArray());
            var along = rope.AttachmentB - rope.AttachmentA;
            Assert.True(read.Bodies.TryGet(weight.Id, out var body));
            var own = Vector3.Transform(-tie, new Quaternion(body.Rotation.X, body.Rotation.Y, body.Rotation.Z, body.Rotation.W));
            return (Angle(along, -Vector3.UnitY), Angle(along, own));
        }
        await using var world = await WorkshopIntegrationHarness.Initialized(machine.Settings);
        var command = world.Command(WorkshopCommandKind.Construct, machine);
        if (!rubs) command = command with { Scene = WithoutFriction(command.Scene!) };
        Assert.Equal(WorkshopCommandOutcome.Applied, (await world.Dispatch(command)).Result.Outcome);
        await world.Run();
        var reads = await world.AdvanceIncludingCurrent(Run);
        var start = Energy(reads[0]);
        var last = Enumerable.Range(Run - 3 * Second, 3 * Second).Select(i => Lean(reads[i])).ToArray();
        return (last.Max(lean => lean.Swing), last.Max(lean => lean.Tip), Enumerable.Range(0, reads.Count).Max(i => Energy(reads[i]) - start));
    }

    /// <summary>The same machine, every place of its ropes without friction.</summary>
    private static WorkshopCompiledScene WithoutFriction(ICompiledScene scene) => new(scene.Identity, scene.Revision, scene.Settings,
        Respanned(scene.Physics, [.. scene.Physics.TensileSpans.ToArray().Select(span => span with { FrictionArmA = 0f, FrictionArmB = 0f })]),
        scene.Activation, scene.Presentation, scene.Owners, scene.RunControls);

    private static float Angle(Vector3 a, Vector3 b) => MathF.Atan2(Vector3.Cross(a, b).Length(), Vector3.Dot(a, b));

    // A Weight put down upright at the end of a slanting rope tips by .5 rad about its knot. Where nothing rubs it tips as far at the end
    // as at the start; the friction has to take at least half of that from the same machine. Some tip always stays, because a swing of two
    // links bends a little between them. The swing must not die with it: a drag on the swing would end it, so half of it has to be left.
    // No gain: a friction that pushed would add what it should take, up to .003 m × the tension × 2 rad in every swing, .015 J for .25 kg
    // and .5 J for 8 kg. The limits are under half of one such swing.
    [Theory]
    [InlineData(.25f, .006f)]
    [InlineData(1f, .025f)]
    [InlineData(8f, .2f)]
    public async Task AWeightStopsTippingAboutItsKnotAndGoesOnSwinging(float mass, float rounding)
    {
        var (swing, tip, gained) = await Hang(mass, swing: .5f, tip: 0f);
        var (_, free, _) = await Hang(mass, swing: .5f, tip: 0f, rubs: false);
        Assert.True(tip < .5f * free, $"{mass} kg still tips by {tip} rad about its knot, by {free} where nothing rubs");
        Assert.True(swing > .25f, $"{mass} kg swings by only {swing} rad");
        Assert.True(gained < rounding, $"{mass} kg gained {gained} J");
    }

    // A Weight in line with its rope turns with it, so there is nothing to rub. A loss against the world instead of against the strand
    // would take .003 m × m·g through 2 rad in each of ten swings, a quarter of the .25 m²/s² × m that the swing holds: .43 rad left of .5.
    [Theory]
    [InlineData(.25f)]
    [InlineData(1f)]
    public async Task AWeightThatSwingsInLineWithItsRopeKeepsItsSwing(float mass)
    {
        var (swing, _, _) = await Hang(mass, swing: .5f, tip: .5f);
        Assert.True(swing > .46f, $"{mass} kg swings by only {swing} rad");
    }

    // The friction must not hold a Weight crooked. Its moment is .003 m × the tension, its weight's lever .28 m for the smallest Weight,
    // so at most .011 rad are left, .6 degrees. A rope as stiff as its own radius of 5 cm would hold it at .18 rad.
    [Fact]
    public async Task ATippedWeightComesToHangStraightUnderItsRope()
    {
        var (_, tip, _) = await Hang(.25f, swing: 0f, tip: .5f);
        Assert.True(tip < .09f, $"the Weight hangs {tip} rad out of its rope's line");
    }

    // Spun about its rope at 3 rad/s a Weight kept all of it for the whole Run.
    [Theory]
    [InlineData(.25f, false)]
    [InlineData(.25f, true)]
    [InlineData(8f, false)]
    [InlineData(8f, true)]
    public void AWeightThatSpinsAboutItsRopeComesToRest(float mass, bool overAPulley)
    {
        var (world, weight) = HungStraight(mass, overAPulley);
        world.SetVelocity(weight, Vector3.Zero, new(0, 3f, 0));
        var end = world.Step(Run)[weight];
        Assert.True(MathF.Abs(end.Angular.Y) < 1.5f, $"still spins at {end.Angular.Y} rad/s");
    }

    // A Weight that hangs still with its real knot and wheel falls asleep, as it did before its rope rubbed. Friction that pushed it to and
    // fro would keep it, and all that hangs on it, awake for the whole Run.
    [Theory]
    [InlineData(.25f, false)]
    [InlineData(.25f, true)]
    [InlineData(8f, false)]
    [InlineData(8f, true)]
    public void AWeightThatHangsStillFallsAsleep(float mass, bool overAPulley)
    {
        var (world, weight) = HungStraight(mass, overAPulley);
        Assert.True(world.Step(3 * Second).Asleep(weight), $"{mass} kg is still awake after 3 s");
    }

    /// <summary>A Weight at rest straight under a Hook, or under the side of a Pulley whose rope comes from a Hook, as the game compiles it.</summary>
    private static (LawWorld World, GpuBodyId Weight) HungStraight(float mass, bool overAPulley)
    {
        var weight = WheelRopes.Weight(3, new(.4f, -1.8f, 0), mass);
        var machine = overAPulley
            ? WheelRopes.Roped(WheelRopes.Anchor(1, new(-1.1f, .3f, 0)), WheelRopes.Pulley(2, default), weight)
            : WheelRopes.Roped(WheelRopes.Anchor(1, new(.4f, 0, 0)), weight);
        var scene = CompiledSceneFixture.Compile(machine).Physics;
        return (new(scene, PhysicsGpuAbi.Admission(scene, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1))), SimulationCadence.Hz120), weight.Id);
    }

    // Two balls of 1 kg circle each other at 1 rad/s on a rope of 2 m, with no weight; one of them spins at 5 rad/s. The rope turns with
    // them, so the friction brings the spin down to the rope's 1 rad/s and not to 0, and what one ball loses the other and the circling
    // get: without the forces that answer the moment the pair would drift at .003 m/s, and its turning would lose the spin's .016 kg m²/s
    // against the same pair without friction.
    [Fact]
    public void TwoFreeBodiesOnARopeKeepTheirMotionTogetherWhileTheSpinOfOneDiesDown()
    {
        static (LawBody One, LawBody Other) Circle(float lever)
        {
            var scene = new LawScene(bench: false);
            var (one, other) = (scene.Sphere(new(-1, 5, 0), .1f, 1f, new(0, .1f, 0, 0), -Vector3.UnitY, 5f * Vector3.UnitZ, 0f, 0f),
                scene.Sphere(new(1, 5, 0), .1f, 1f, new(0, .1f, 0, 0), Vector3.UnitY, Vector3.Zero, 0f, 0f));
            scene.Tensile(one, other, 2f, lever, lever);
            var end = scene.Admit().Step(10 * Second);
            return (end[one], end[other]);
        }
        static float Turning((LawBody One, LawBody Other) pair) => .004f * (pair.One.Angular.Z + pair.Other.Angular.Z) +
            Vector3.Cross(pair.One.Position - pair.Other.Position, pair.One.Velocity - pair.Other.Velocity).Z / 2f;
        var (free, rubbed) = (Circle(0f), Circle(.003f));
        Assert.InRange(rubbed.One.Angular.Z, .5f, 3f);
        Assert.True(rubbed.Other.Angular.Z > .5f, $"the other ball turns at {rubbed.Other.Angular.Z} rad/s");
        var drift = (rubbed.One.Velocity + rubbed.Other.Velocity) / 2f;
        Assert.True(drift.Length() < .0015f, $"the pair drifts at {drift} m/s");
        Assert.True(MathF.Abs(Turning(rubbed) - Turning(free)) < .008f, $"the turning is {Turning(rubbed)} kg m²/s, without friction {Turning(free)}");
    }

    // A slack rope pulls on nothing and so rubs on nothing, and a place whose lever is 0 has no friction: in both the spin of 5 rad/s
    // stays. Circling at 2 rad/s the taut, knotted rope pulls with 4 N, and .003 m × 4 N take 3 rad/s² from the ball's .004 kg m²: 3.5 rad/s
    // are left after half a second. Twice the friction would leave 2.
    [Theory]
    [InlineData(3f, .003f, 4.5f, 5.5f)]
    [InlineData(2f, 0f, 4.5f, 5.5f)]
    [InlineData(2f, .003f, 2.75f, 4f)]
    public void OnlyATautStrandThatIsHeldWithFrictionSlowsASpin(float rope, float lever, float least, float most)
    {
        var scene = new LawScene(bench: false);
        var one = scene.Sphere(new(-1, 5, 0), .1f, 1f, new(0, .1f, 0, 0), -2f * Vector3.UnitY, 5f * Vector3.UnitZ, 0f, 0f);
        scene.Tensile(one, scene.Sphere(new(1, 5, 0), .1f, 1f, new(0, .1f, 0, 0), 2f * Vector3.UnitY, Vector3.Zero, 0f, 0f), rope, lever, lever);
        // The slack case ends while the balls, which pass each other at 4 m/s, are 2.8 m apart: the rope is still loose.
        Assert.InRange(scene.Admit().Step(Second / 2)[one].Angular.Z, least, most);
    }

    // The friction goes by the lever of the place, not by what stands there: a place on a body that stands still takes its share of the
    // swing of a ball of 1 kg on 2 m of rope, 2 × lever / 2 m in each half swing, .14 rad of .5 in 10 s; with a lever of 0 it takes none.
    [Fact]
    public void APlaceThatStandsStillRubsByItsLeverToo()
    {
        static float Swing(float lever)
        {
            var scene = new LawScene(bench: false);
            var eye = scene.StaticBox(new(0, 5, 0), new(.05f));
            var ball = scene.Sphere(new(2f * MathF.Sin(.5f), 5f - 2f * MathF.Cos(.5f), 0), .1f, 1f, new(0, .1f, 0, 0), default, default, 0f, LawScene.Gravity);
            scene.Tensile(eye, ball, 2f, frictionArmA: lever);
            var most = 0f;
            scene.Admit().Step(13 * Second, (tick, state) => { if (tick > 10 * Second) most = MathF.Max(most, MathF.Abs(state[ball].Position.X)); });
            return most / 2f;
        }
        var (free, rubbed) = (Swing(0f), Swing(.02f));
        Assert.True(free > .44f, $"without friction the ball swings only {free} of .48");
        Assert.True(rubbed < free - .07f && rubbed > .1f, $"with friction the ball swings {rubbed} of .48, without {free}");
    }

    // A ball of 1 kg and 3.5 cm has a moment of inertia of 4.9e-4 kg m², so 5 cm × its weight could take 2 rad/s from its spin in each
    // substep. A moment that is not held to what stops it would throw the spin from 1 rad/s to one side to 1 to the other, for ever.
    [Fact]
    public void ABodyThatHardlyResistsTurningComesToRestWithoutShaking()
    {
        var scene = new LawScene(bench: false);
        var eye = scene.StaticBox(new(0, 5, 0), new(.05f));
        var ball = scene.Sphere(new(0, 3, 0), .035f, 1f, new(0, .1f, 0, 0), default, new(4f, 3f, 0), 0f, LawScene.Gravity);
        scene.Tensile(eye, ball, 2f, 0f, .05f);
        scene.Admit().Step(5 * Second, (tick, state) =>
        {
            var at = state[ball];
            Assert.True(at.Angular.Length() < (tick < Second ? 5.5f : .5f), $"turns at {at.Angular} rad/s after {tick} ticks");
            Assert.True(at.Velocity.Length() < .05f, $"moves at {at.Velocity} m/s after {tick} ticks");
        });
    }

    // Over three Pulleys every wheel has its own friction. Two Weights of 2 kg that hang 30 cm towards the player swing in and out; the
    // friction takes from that and never adds. Without it they swing as far at the end as at the start.
    [Fact]
    public async Task ARopeOverThreePulleysCalmsDownAndGainsNothing()
    {
        WorkshopGenericInstance Hung(ulong body, float x) => WheelRopes.Weight(body, new(x, -2f, .3f), 2f);
        var (left, right) = (Hung(1, -2.4f), Hung(5, 2.4f));
        var machine = WheelRopes.Roped(left, WheelRopes.Pulley(2, new(-2, 0, 0)), WheelRopes.Pulley(3, new(0, .6f, 0)), WheelRopes.Pulley(4, new(2, 0, 0)), right);
        var turning = WheelRopes.Spin(machine, left, right);
        float Energy(WorkshopRead read) => WheelRopes.Energy(read, (left, 2f), (right, 2f)) + turning(read);
        await using var world = await WorkshopIntegrationHarness.Running(machine);
        var reads = await world.AdvanceIncludingCurrent(Run);
        Assert.All(reads, read => Assert.All(read.Presentation.Ropes.ToArray()[..3], rope => Assert.True(rope.Lay.Sweep > 0f, "the rope came off a Pulley")));
        var start = Energy(reads[0]);
        // Out of 2 × 2 kg × 9.81 m/s² × 2.2 cm, .9 J, that the two can swing with.
        Assert.True(reads.Max(Energy) - start < .05f, $"the machine gained {reads.Max(Energy) - start} J");
        float Side(IEnumerable<WorkshopRead> part) => part.Max(read => MathF.Abs(WheelRopes.LastEye(read).Z));
        Assert.True(Side(reads.Skip(Run - 3 * Second)) < .15f, $"still swings {Side(reads.Skip(Run - 3 * Second))} m in and out, {Side(reads.Take(3 * Second))} at first");
    }

    // The wheel rubs only on what leaves its plane, so a Weight a twentieth heavier than the other still pulls it up: at
    // 9.81 × .05 / 2.05 = .24 m/s² it is .48 m lower after 2 s. A friction of 5 % along the wheel too would hold both where they are.
    [Fact]
    public async Task AWeightALittleHeavierThanTheOtherStillDrawsItUpOverAPulley()
    {
        var (heavy, light) = (WheelRopes.Weight(1, new(-.4f, -1.5f, 0), 1.05f), WheelRopes.Weight(3, new(.4f, -1.5f, 0), 1f));
        await using var world = await WorkshopIntegrationHarness.Running(WheelRopes.Roped(heavy, WheelRopes.Pulley(2, default), light));
        var reads = await world.AdvanceIncludingCurrent(2 * Second);
        var risen = WheelRopes.LastEye(reads[^1]).Y - WheelRopes.LastEye(reads[0]).Y;
        Assert.True(risen > .3f, $"the lighter Weight rose {risen} m");
    }

    private static WorkshopConstruction HookPulleyAndWeight() => WheelRopes.Roped(WheelRopes.Anchor(1, new(-1.1f, .3f, 0)),
        WheelRopes.Pulley(2, default), WheelRopes.Weight(3, new(.4f, -1.8f, 0), 1f));

    // The friction arms come from the sockets and reach the engine, and these numbers are the contract (Constraints §4, strand friction): a
    // Hook's eye 0, a knot 3 mm, a wheel 5 % of its radius, 2 cm on the Pulley of .4 m, the same on both sides of it.
    [Fact]
    public void EveryPlaceOfARopeReachesTheEngineWithItsOwnLever()
    {
        var scene = CompiledSceneFixture.Compile(HookPulleyAndWeight()).Physics; // through the command's wire record
        var world = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var (hook, weight) = (PhysicsGpuAbi.ReadTensileSpan(world, 0), PhysicsGpuAbi.ReadTensileSpan(world, 1));
        Assert.Equal(0f, hook.FrictionArmA);
        Assert.Equal(.02f, hook.FrictionArmB, 1e-5f);
        Assert.Equal(.02f, weight.FrictionArmA, 1e-5f);
        Assert.Equal(.003f, weight.FrictionArmB, 1e-5f);
    }

    // A message that lacks a friction arm is damaged. Read as 0 it would start a machine without its friction.
    [Theory]
    [InlineData("friction_arm_a")]
    [InlineData("friction_arm_b")]
    public void ASpanThatArrivesWithoutAFrictionArmIsRefused(string field)
    {
        var scene = CompiledSceneFixture.Compile(HookPulleyAndWeight());
        var bytes = WorkshopWireFlatBuffers.EncodeCommand(new(new(1), WorkshopCommandKind.Construct, new(1), default, scene,
            Session: new(101, 206), Cadence: new(1), Projection: new(1)));
        Assert.Equal(2, WorkshopWireFlatBuffers.DecodeCommand(bytes).Scene!.Physics.TensileSpans.Length);
        var buffer = new ByteBuffer(bytes);
        var command = new Table(4 + buffer.GetInt(4), buffer);
        var compiled = new Table(command.__indirect(command.bb_pos + command.__offset(WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("scene"))), buffer);
        var span = new Table(compiled.__indirect(compiled.__vector(compiled.__offset(WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("tensile_spans")))), buffer);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(span.bb_pos - buffer.GetInt(span.bb_pos) + WireSchemaLayout.VtableOffset<Wire.TensileSpanRecord>(field)), 0);
        Assert.Equal(WireFaultReason.MissingField, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeCommand(bytes)).Reason);
    }

    // The Pulley is one place, so the two spans that meet on it must give it one friction arm. Otherwise the engine would silently take one.
    [Fact]
    public void TwoSpansThatGiveTheirWheelDifferentLeversAreRefused()
    {
        var scene = CompiledSceneFixture.Compile(HookPulleyAndWeight()).Physics;
        TensileSpanDeclaration[] spans = [.. scene.TensileSpans];
        Assert.Equal(2, Respanned(scene, spans).TensileSpans.Length);
        spans[1] = spans[1] with { FrictionArmA = .5f * spans[1].FrictionArmA };
        Assert.Contains("one ordered acyclic chain", Assert.Throws<ArgumentException>(() => Respanned(scene, spans)).Message, StringComparison.Ordinal);
    }

    private static PhysicsSceneDeclaration Respanned(IPhysicsSceneDeclaration scene, TensileSpanDeclaration[] spans) => new(scene.Document,
        scene.NextIdentity, scene.Bodies, scene.Colliders, scene.Materials, scene.Sensors, scene.Guides, tensileSpans: spans, ropeGuides: scene.RopeGuides);

    private const float KnotArm = .003f, FirstWheelArm = .02f, SecondWheelArm = .03f;

    /// <summary>The friction rows of a taut strand between two balls over two wheels, all free bodies, with a knot at its end only. The path
    /// is given by hand, because in a Run the grooves of the wheels decide when a strand leaves one and keep it from running along an axle.</summary>
    private static RowTable Rubbed(bool overTheFirst = true, bool firstPieceAlongTheAxle = false)
    {
        static SimBody Body(int slot, Vector3 at)
        {
            var body = new SimBody { Motion = RigidMotionKind.Dynamic, Mass = 1, InvMass = 1, InvI = Vector3.One, Qw = 1,
                Principal = Quaternion.Identity, BodySlot = slot, Px = at.X, Py = at.Y, Pz = at.Z };
            WorkshopCollisionKernels.UpdateDynamicFrame(body);
            return body;
        }
        var route = new SimTensileRoute { A = Body(0, new(-3, 0, 0)), B = Body(3, new(3, 0, 0)), FrictionArmB = KnotArm, Complete = true };
        route.Guides.Add(new(Body(1, new(-1, 2, 0)), .4f, Vector3.Zero, default, FirstWheelArm));
        route.Guides.Add(new(Body(2, new(1, 2, 0)), .4f, Vector3.Zero, default, SecondWheelArm));
        var entry = new Vector3(-1.4f, 2, 0);
        RouteGuideArc[] arcs = [new(entry, new(-1, 2.4f, 0), firstPieceAlongTheAxle ? Vector3.Normalize(entry - route.PointA) : Vector3.UnitZ,
            overTheFirst ? MathF.PI / 2f : 0f, 0f), new(new(1, 2.4f, 0), new(1.4f, 2, 0), Vector3.UnitZ, MathF.PI / 2f, 0f)];
        var table = new RowTable();
        var block = 0;
        StrandFriction.Add(table, route, slot: 0, span: 0, new(default, default, default, arcs, default, 0f), ref block);
        return table;
    }

    private static RowOrderKey[] PlacesWith(RowTable table, float arm) =>
        [.. table.Rows.ToArray().Where(row => table.Coefficient[row] == arm).Select(row => table.Key[row]).OrderBy(key => key.Pair).ThenBy(key => key.RowIndex)];

    // A row's key is what its impulse is kept by from one substep to the next. When the strand leaves the first wheel, the friction of
    // the second wheel and of the knot behind it goes on, so their keys must stay. Counted along the strand they would move up by two
    // places, and each would start from another's impulse.
    [Fact]
    public void APlaceKeepsItsOwnImpulseWhenTheStrandLeavesAnotherWheel()
    {
        var (both, left) = (Rubbed(), Rubbed(overTheFirst: false));
        Assert.NotEmpty(PlacesWith(both, FirstWheelArm));
        Assert.Empty(PlacesWith(left, FirstWheelArm));
        Assert.NotEmpty(PlacesWith(both, SecondWheelArm));
        Assert.Equal(PlacesWith(both, SecondWheelArm), PlacesWith(left, SecondWheelArm));
        Assert.Equal(PlacesWith(both, KnotArm), PlacesWith(left, KnotArm));
    }

    // A straight piece along the axle has no turning out of the strand's plane. A direction made from nothing is not a number, and from
    // one row it would spread to every body of the machine.
    [Fact]
    public void APieceOfStrandAlongTheAxleOfItsWheelLeavesEveryFrictionANumber()
    {
        var table = Rubbed(firstPieceAlongTheAxle: true);
        Assert.NotEmpty(PlacesWith(table, SecondWheelArm));
        Assert.All(Enumerable.Range(0, table.Entries), entry => Assert.True(
            float.IsFinite(table.EntryTranslation[entry].LengthSquared() + table.EntryAngular[entry].LengthSquared()),
            $"body {table.EntryBody[entry]} is pushed by {table.EntryTranslation[entry]} and turned by {table.EntryAngular[entry]}"));
    }

    // A negative lever would push instead of rub.
    [Theory]
    [InlineData(-.001f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void ALeverThatIsNoFrictionIsRefused(float lever)
    {
        var span = new TensileSpanDeclaration(new(1), new(1), 0, new(1), Vector3.Zero, new(2), Vector3.Zero, 1f, true, 0f, 0f);
        span.Validate();
        Assert.Contains("friction arm", Assert.Throws<ArgumentException>(() => (span with { FrictionArmA = lever }).Validate()).Message, StringComparison.Ordinal);
        Assert.Contains("friction arm", Assert.Throws<ArgumentException>(() => (span with { FrictionArmB = lever }).Validate()).Message, StringComparison.Ordinal);
    }

    // A Hook to the left and a Weight to the right, level with a Pulley that stands a little askew. The Weight swings along the wheel;
    // without the loss at the wheel the swing turned sideways, from .1 to .8 m, and the rope slipped off in every one of these machines
    // but the first, after 6.6 to 21 s. The swing along the wheel, 1.1 m to one side, has to stay.
    [Theory]
    [InlineData(0f, -2.4f, 1.5f, 1f)]
    [InlineData(8f, -2.4f, 1.5f, 1f)]
    [InlineData(12f, -2.4f, 1.5f, 1f)]
    [InlineData(-10f, -2.4f, 1.5f, 1f)]
    [InlineData(4f, -2.5f, 1.6f, 1f)]
    [InlineData(5f, -2.4f, 1.6f, 1f)]
    [InlineData(10f, -2.5f, 1.5f, 1f)]
    [InlineData(11f, -2.3f, 1.6f, 1f)]
    [InlineData(4f, -2.5f, 1.6f, 8f)]
    public async Task ARopeStaysOnAPulleyThatStandsALittleAskew(float degrees, float left, float right, float mass)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * MathF.PI / 180f);
        var centre = new Vector3(0, 3.4f, 0);
        var pulley = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("pulley"), new(2), centre.X, centre.Y, centre.Z, turn.X, turn.Y, turn.Z, turn.W);
        var hook = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(1), centre.X + left, centre.Y, centre.Z, 0, 0, 0, 1);
        var weight = WeightTests.Placed(3, centre.X + right, centre.Y, centre.Z, mass);
        await using var world = await WorkshopIntegrationHarness.Running(WheelRopes.Roped(hook, pulley, weight));
        var reads = await world.AdvanceIncludingCurrent(Run);
        // A big Weight is tied above the top of the wheel, so its rope comes to lie on the wheel only as the Weight begins to fall.
        Assert.All(reads.Skip(Second), read => Assert.True(read.Presentation.Ropes[0].Lay.Sweep > 0f, "the rope came off the Pulley"));
        var last = reads.Skip(Run - 5 * Second).Select(read => read.Presentation.Ropes[^1].AttachmentB - centre).ToArray();
        float Most(Vector3 way) => last.Max(eye => MathF.Abs(Vector3.Dot(eye, Vector3.Transform(way, turn))));
        Assert.True(Most(Vector3.UnitZ) < .4f, $"the Weight swings {Most(Vector3.UnitZ)} m to the side of the wheel");
        // Near 12 degrees a layout can come close to this limit with its rope still on, because the groove holds a rope up to 11.5
        // degrees askew: with the Weight 1.55 m out the way was .61 m at 11.7 degrees. The case of 12 degrees here reaches 1.0 m.
        Assert.True(Most(Vector3.UnitX) > .7f, $"the Weight reaches only {Most(Vector3.UnitX)} m along the wheel");
    }
}
