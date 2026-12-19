using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>
/// ENGINE-ROW-KERNEL acceptance (epics :4613), the Run cases of the drive request's split (Multi-Domain §1, drive request and which
/// sources pay a drive): two drives on one source share its tick budget in proportion to their rated power, and one drive fed by two
/// sources through an Either gate is paid by both in proportion to their rated power, or by the one that still holds charge; an ample
/// source grants each of its drives its whole request. The tick inputs' refusal of a paying list no compiled route produces stays on
/// its interface, <see cref="DriveSourceSplitTests.TickInputsRefuseAPayingListThatIsNotAdmittedEnabledAndAscending"/>.
/// </summary>
public sealed class DriveRequestSplitTests(ITestOutputHelper output)
{
    // :4613. With zero gravity, two non-catalogue PrismaticDrive servos, each moving a 10 kg box from rest along a frictionless guide (a
    // prismatic joint to a static frame, nothing else touching the box), each commanded to a travel of 1 m: A with force cap 200 N,
    // maximum speed 2 m/s and power rating 300 W (rated min(200 N, 300 W ÷ 2 m/s) × (2 + 10⁻⁴) m/s = 300.015 W), B with 100 N, 1 m/s and
    // 400 W (rated min(100 N, 400 W ÷ 1 m/s) × 1.0001 m/s = 100.01 W), both through one route from one source rated 120 W. Its tick budget,
    // 120 W × 1/120 s = 1 J, against requests of 2.500 J and 0.833 J, is granted 0.750 J and 0.250 J (3 : 1), so G_sub = 0.1875 J and
    // 0.0625 J: at its 2 m/s target A's bound is 0.1875 J ÷ 2.0001 m/s = 0.0937 N·s per substep (45 N) and B's 0.0625 J ÷ 1.0001 m/s =
    // 0.0625 N·s (30 N), neither force cap (0.417 and 0.208 N·s) nor P_max·h ÷ |v_t| (0.3125 and 0.833 N·s) binding (predicted, 0.1 s
    // after the start: A at 0.45 m/s, B at 0.30 m/s). Each bound is its grant spent at the drive's target speed, so on the frictionless
    // guide each box's momentum times its target speed, m·v·v_max, is its drive's grant over the 0.1 s. Asserted as relations: the
    // A : B ratio of m·v·v_max is the ratio of the declared ratings min(F_max·v_max, P_max), 300 W : 100 W = 3 (the declared offer
    // share; predicted 3.0), within 10 %; and their sum over the 0.1 s is the source's rated 120 W, within 10 %. Each other reading of
    // the rating gives a different ratio: F_max·v_max alone 4 : 1 (0.48 and 0.24 m/s, ratio 4.0), the declared P_max alone 3 : 4 (0.26
    // and 0.69 m/s, 0.75), an equal split (0.30 and 0.60 m/s, 1.0); the nearest, 1.0 away, puts ±0.3 inside half of it. A grant spent
    // twice or half spent moves the sum to 240 W or 60 W, against ±12 W. Each tick's summed committed work of the two stays within the
    // 1 J budget plus any shortfall the solver diagnostics read reports for the tick (moving drives have no ledger allowance).
    // Failure: one of two drives on a shared supply favoured, a rating read other than min(F_max, P_max ÷ v_max)·(v_max + ε_v), or the
    // budget overdrawn.
    //
    // The stopping acceleration is chosen so that the servo's command slew never binds: the case isolates the power split, and its
    // expected speeds take each bound at the drive's maximum speed from the first substep over the whole 0.1 s. The servo command slews at
    // the declared stopping acceleration a (Constraints, servo law), moving by at most a·h per substep, and the bound is set at the
    // command (G_sub ÷ |v_t|), so a command still slewing below v_max would raise the bound and the speeds. The slew never binds when the
    // first substep already reaches the larger maximum speed: a·h ≥ 2 m/s, so a ≥ 2 m/s × 480 Hz = 960 m/s² (a smaller a, such as
    // v_max ÷ 0.1 s = 20 m/s², would leave the command slewing through the measured 0.1 s). The rig declares 1000 m/s², which clears it
    // (1000 m/s² ÷ 480 Hz = 2.083 m/s); over the 0.1 s the drives move at most 0.0225 m, so √(2a|d|) ≥ √(2 × 1000 × 0.9775) = 44 m/s and
    // |d| ÷ h ≥ 469 m/s stay far above both maximum speeds and the stopping term never binds either.
    //
    // Run in forward and reverse declaration order (epics :4651): reversed, B's box, joint and drive are declared before A's and the
    // consumer names B first; the split and the budget are the same.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoDrivesOnOneSourceShareItsTickBudgetByRatedPower(bool reversed)
    {
        var speeds = DrivesOnOneSource(reversed, 120f);
        float Spent(int i) => BoxMass * speeds[i] * MaximumSpeeds[i];
        float Rated(int i) => MathF.Min(Efforts[i] * MaximumSpeeds[i], Powers[i]);
        var ratio = Spent(0) / Spent(1);
        Assert.True(MathF.Abs(ratio - Rated(0) / Rated(1)) <= .1f * Rated(0) / Rated(1),
            $"A moves at {speeds[0]:F4} m/s and B at {speeds[1]:F4} m/s: their m·v·v_max ratio is {ratio:F3}, the ratings' {Rated(0) / Rated(1):F3}");
        var power = (Spent(0) + Spent(1)) / Seconds;
        Assert.True(MathF.Abs(power - 120f) <= .1f * 120f,
            $"the two boxes' m·v·v_max over {Seconds} s is {power:F2} W against the source's rated 120 W");
    }

    // Ample source (T6 and pass-2 T8, test-quality-cleanup A): the same drives on a 480 W source, whose 4 J tick budget covers their
    // 3.333 J of requests, are each granted their whole request (Multi-Domain §1, source reservation: each lane its whole request when
    // the requests fit), in both declaration orders. A whole request is the drive's own rated power over the tick, so each box moves as
    // its own declared rating alone allows: min(F_max, P_max ÷ v_max) ÷ m for 0.1 s, at most v_max, asserted against that declared
    // requirement. Predicted: A's G_sub, 2.500 J ÷ 4 = 0.625 J, bounds it at 0.625 J ÷ 2.0001 m/s = 0.3125 N·s per substep (150 N,
    // its P_max ÷ v_max), 1.50 m/s at 0.1 s; B's 0.2083 N·s (100 N, its force cap) brings it to its 1 m/s maximum speed at 0.1 s.
    // Failure: an ample source granting a lane less than its request, for example an equal split, 2 J each, which bounds A at
    // 0.5 J ÷ 2.0001 m/s per substep, 1.20 m/s, or a split by declared P_max alone (3 : 4, A 1.714 J), A at 1.03 m/s; the ±1 % tolerance
    // (0.015 m/s) sits inside half the nearest 0.3 m/s gap. B's request is covered by each of those splits, so A carries the row. A grant
    // above a lane's request is never spent (the drive's own rating binds at the same per-substep bound), so a rating split of an ample
    // budget leaves the motion unchanged; the shared allocation rule's whole-request branch is asserted on a Run by
    // AirflowGeneralityTests.OneOfFourOccludedSamplesRemovesItsOwnQuarterOfDemand (three branches requesting within their source's limit
    // are paid 81 W, not the limit's 108 W).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAmpleSourceGrantsEachOfItsDrivesItsWholeRequest(bool reversed)
    {
        var speeds = DrivesOnOneSource(reversed, 480f);
        for (var i = 0; i < 2; i++)
        {
            var rated = MathF.Min(MathF.Min(Efforts[i], Powers[i] / MaximumSpeeds[i]) / BoxMass * Seconds, MaximumSpeeds[i]);
            Assert.True(MathF.Abs(speeds[i] - rated) <= .01f * rated,
                $"drive {(i == 0 ? 'A' : 'B')} moves at {speeds[i]:F4} m/s at 0.1 s; its own rating alone gives {rated:F2} m/s");
        }
    }

    /// <summary>The two drives' declared ratings (A, B): force caps (N), maximum speeds (m/s) and power ratings (W), each moving a box
    /// of <see cref="BoxMass"/> kg, read after <see cref="Seconds"/> s.</summary>
    private static readonly float[] Efforts = [200f, 100f], MaximumSpeeds = [2f, 1f], Powers = [300f, 400f];
    private const float BoxMass = 10f, Seconds = .1f;

    /// <summary>The two drives of this class's cases on one source rated <paramref name="sourcePower"/> W, declared in forward or
    /// <paramref name="reversed"/> order, stepped <see cref="Seconds"/> s (12 ticks), each tick's summed committed work within the
    /// source's tick budget plus the tick's recorded shortfall. Returns each box's speed, A then B.</summary>
    private static float[] DrivesOnOneSource(bool reversed, float sourcePower)
    {
        var budget = sourcePower / 120f;
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var battery = scene.StaticBox(new(0f, 5f, -4f), new(.1f));
        var boxes = new GpuBodyId[2];
        var joints = new PrismaticConstraintId[2];
        int[] order = reversed ? [1, 0] : [0, 1];
        foreach (var i in order)
        {
            var x = i == 0 ? -2f : 2f;
            boxes[i] = scene.Box(new(x, 5f, 0f), new(.1f), BoxMass, LawMaterial.Domino, gravity: 0f);
            joints[i] = scene.Prismatic(frame, boxes[i], new(new(x, 0f, 0f), Quaternion.Identity), ConstraintFrame.Identity, -.2f, 1.5f, 0f,
                0f, ConnectedCollision.Disabled);
            scene.Drive(joints[i], 1f, MaximumSpeeds[i], 1000f, Efforts[i], Powers[i]);
        }
        scene.Consumer(frame, scene.Source(battery, power: sourcePower), [.. order.Select(i => SupplyConsumer.Prismatic(joints[i]))]);
        var world = scene.Admit();
        WorkshopPhysicsEngine engine = null!;
        var final = world.Step(12, (tick, state) =>
        {
            var work = PhysicsGpuAbi.ReadPrismaticMotor(state.World, 0).TickWork + PhysicsGpuAbi.ReadPrismaticMotor(state.World, 1).TickWork;
            var shortfall = 0f;
            foreach (var record in engine.RowDiagnostics.Shortfalls) shortfall += record.Joules;
            Assert.True(work <= budget + shortfall, $"tick {tick}: the two drives did {work:E4} J against the source's {budget} J budget");
        }, supplied: true, prepare: e => engine = e);
        return [final[boxes[0]].Velocity.Y, final[boxes[1]].Velocity.Y];
    }

    private const ulong FirstBattery = 1, SecondBattery = 2, ConditionBattery = 3, Gate = 8, Motor = 9;

    // The Run of the Either gate fed by two batteries (ruling R1). Batteries of 120 W and 60 W both feed the gate's PowerIn and a third
    // battery its condition input FirstIn; the gate supplies a default Motor (6 rad/s, 20 N·m, rated at 20 rad/s: a 400 W request).
    // Only the PowerIn path pays: the request splits 2 : 1 over the two supplies by their rated power, each grants its whole tick
    // allowance (1 J and 0.5 J, a grant term of 0.375 J ÷ 6.0001 rad/s per substep, 30 N·m, above the 20 N·m cap), and L8 settles each
    // substep's charge over the two lanes in proportion to those shares. On every tick of a second the first battery is debited twice
    // what the second is, within 10 % of their sum (failure: an equal split misses by half the sum, a split by order or one supply
    // paying everything by the whole sum or more, so 10 % sits inside half the nearest gap); their debits together are the Motor's
    // committed positive work of the tick within 1 mJ plus 10 % (failure: the work paid by each supply in full, double it, or a supply
    // billed its grant, up to 1 J a tick); and the condition battery is debited exactly nothing (failure: a drive paid by a condition
    // input). The Motor is paid on more than 100 of the 120 ticks.
    //
    // Second row, the second battery empty (initial charge 0): a source with no balance closes no route, so the first battery alone
    // pays the whole drive, its lane the whole request: the second battery is debited exactly 0 and the first the Motor's whole tick
    // work, and the Motor is still paid on more than 100 ticks (failure: the empty battery debited at all; the Motor never paid while
    // the first battery delivers; or L8 settling by rated fraction, the first paying only two thirds of the work, a gap of a third of
    // it, which the 1 mJ + 10 % tolerance sits inside half of on every tick doing more than 15 mJ, as the spin-up's ticks do).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEitherGateFedByTwoBatteriesIsPaidByBothByTheirRatings(bool secondCharged)
    {
        var parts = new IWorkshopInstance[]
        {
            PlacedParts.Battery(new(FirstBattery), -16, 3, 0, powerLimit: 120f),
            PlacedParts.Battery(new(SecondBattery), -10, 3, 0, powerLimit: 60f, initialCharge: secondCharged ? 1f : 0f),
            PlacedParts.Battery(new(ConditionBattery), -4, 3, 0),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, ElectricalOrTests.Kind, new(Gate), 8, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), new(Motor), 14, 3, 0, 0, 0, 0, 1,
                new([new(new("speed"), 6f), new(new("torque"), 20f)])),
        };
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(parts), Connections: new(
            BothGateTests.Link(FirstBattery, Gate), BothGateTests.Link(SecondBattery, Gate),
            BothGateTests.Link(ConditionBattery, Gate, PortId.FirstIn), BothGateTests.Link(Gate, Motor)));
        await using var harness = await WorkshopIntegrationHarness.Running(construction);
        ElectricalSourceRead Source(WorkshopRead read, ulong owner) =>
            Enumerable.Range(0, read.Electrical.Count).Select(i => read.Electrical[i]).Single(row => row.Owner == new GpuBodyId(owner));
        var previous = 0f;
        var paid = 0;
        for (var tick = 1; tick <= 120; tick++)
        {
            var read = (await harness.Advance(1))[0];
            var work = PhysicsGpuAbi.ReadRevoluteState(harness.Device.CommittedWorld.ToArray(), 0).Work;
            var (first, second) = (Source(read, FirstBattery).Debit.Value, Source(read, SecondBattery).Debit.Value);
            Assert.Equal(0f, Source(read, ConditionBattery).Debit.Value);
            if (secondCharged)
                Assert.True(MathF.Abs(first - 2f * second) <= .1f * (first + second),
                    $"tick {tick}: the 120 W battery was debited {first:E5} J and the 60 W battery {second:E5} J");
            else
                Assert.True(second == 0f, $"tick {tick}: the empty battery was debited {second:E5} J");
            Assert.True(MathF.Abs(first + second - (work - previous)) <= 1e-3f + .1f * (work - previous),
                $"tick {tick}: the batteries were debited {first + second:E5} J for {work - previous:E5} J of Motor work");
            if (first > 0f) paid++;
            previous = work;
        }
        Assert.True(paid > 100, $"guard: the Motor was paid on {paid} ticks");
    }

    private const ulong SharedBattery = 1, FirstGate = 2, SecondGate = 3;

    // Owner decision 24aj item 3 (extending 24ab): every enabled drive requests its rated power, so two default Powered gates (60 N,
    // 2.8 m/s, 120 W: a request of min(60 N, 120 W ÷ 2.8 m/s) × 2.8001 m/s = 120.004 W each) on one default 120 W Battery are granted
    // half its 1 J tick budget each, 0.125 J a substep: at the 2.8 m/s cruise command a bound of 0.125 J ÷ 2.8001 m/s = 0.04464 N·s a
    // substep, 21.43 N. Each 1 kg blade, lifted along +Y against its weight and its 14 N/m return spring, comes to hold where
    // 14·x + 9.81 = 21.43 N, x = 0.830 m (predicted), short of its 1.55 m stroke, and keeps half the budget while it holds (its command
    // stays at 2.8 m/s: √(2 × 14 m/s² × 0.72 m) = 4.5 m/s does not bind). Asserted as equivalence with a control: each shared gate holds
    // within 0.1 m of where one gate alone on a 60 W Battery holds, the same 0.5 J tick grant, and that lone gate holds at least 0.1 m
    // short of its declared 1.55 m stroke (so the two cannot agree by both opening fully). Alone on the 120 W Battery a gate's 42.86 N
    // opens it fully (the control on the budget). Failure: a holding gate requesting less than its rating (the other rises above 0.83 m,
    // fully open with the whole budget, 0.72 m off) or each gate granted the whole budget (both fully open, 0.72 m off); a quarter share
    // holds at 0.064 m, 0.77 m off, so ±0.1 m sits inside half the nearest gap. Four seconds is a stall guard: the blade's damped spring
    // (ζ = 4 ÷ (2√14) = 0.53) settles in about 2 s.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoPoweredGatesOnOneBatteryEachHoldAtHalfForce(bool reversed)
    {
        IWorkshopInstance Gate(ulong id, float x) =>
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(id), x, 3, 0, 0, 0, 0, 1);
        var battery = PlacedParts.Battery(new(SharedBattery), -6, 3, 0);
        IWorkshopInstance[] shared = [battery, Gate(FirstGate, 0), Gate(SecondGate, 4)];
        if (reversed) Array.Reverse(shared);
        var pair = await WorkshopIntegrationHarness.Observe(new(new(2), WorkshopCadenceSettings.Default(), new(shared))
            { Connections = new(BothGateTests.Link(SharedBattery, FirstGate), BothGateTests.Link(SharedBattery, SecondGate)) }, 480);
        var alone = await WorkshopIntegrationHarness.Observe(new(new(2), WorkshopCadenceSettings.Default(), new(battery, Gate(FirstGate, 0)))
            { Connections = new(BothGateTests.Link(SharedBattery, FirstGate)) }, 480);
        var halved = await WorkshopIntegrationHarness.Observe(new(new(2), WorkshopCadenceSettings.Default(),
            new(PlacedParts.Battery(new(SharedBattery), -6, 3, 0, powerLimit: 60f), Gate(FirstGate, 0)))
            { Connections = new(BothGateTests.Link(SharedBattery, FirstGate)) }, 480);
        static float Coordinate(WorkshopRead read, ulong gate) =>
            read.Presentation.Actuators.ToArray().Single(row => row.Owner == new GpuBodyId(gate)).Coordinate;
        var held = Coordinate(halved[^1], FirstGate);
        Assert.True(held <= 1.55f - .1f, $"control: a gate alone on a 60 W Battery opens to {held:F3} m, at its 1.55 m stroke");
        foreach (var gate in new[] { FirstGate, SecondGate })
        {
            var final = Coordinate(pair[^1], gate);
            Assert.True(MathF.Abs(final - held) <= .1f, $"gate {gate} sharing the Battery holds at {final:F3} m; alone on half the power it holds at {held:F3} m");
        }
        Assert.True(Coordinate(alone[^1], FirstGate) >= 1.55f - .01f,
            $"control: a gate alone on the Battery opens to {Coordinate(alone[^1], FirstGate):F3} m, short of its 1.55 m stroke");
    }

    private const int ParityTicks = 120;

    // Each tick's drive routes are resolved from the committed world before it (law-harness-supply-per-tick A1, parity with the device;
    // Multi-Domain §1, which sources pay a drive). A revolute drive (6 rad/s, 20 N·m, rated 20 rad/s) turns a 0.6 kg·m² rotor against
    // 15 N·m of hinge friction, fed through Or gate G2, whose condition is an always-on source C and whose PowerIn takes source B2
    // (120 W, 1000 J) and the output of Or gate G1; G1's PowerIn takes source B1 (120 W, 1000 J) and its condition is source A (60 W,
    // 2 J), which also powers a 48 W electrical fan (4 N at 12 m/s) blowing on a 1000 kg receiver. A condition pays nothing, so the fan
    // spends A's whole balance, 0.4 J a tick, and A reads exactly 0 after tick k (predicted 6); G1 is then unpowered and B1 leaves the
    // drive's paying list from tick k + 1, the drive keeping B2's route. Asserted on the committed reads: the guard 2 ≤ k ≤ 60 (a post-k
    // window of at least 60 ticks); control, ticks 1 to k: B1 and B2 each debited (a rig in which B1 never pays would pass the
    // post-k case vacuously), tick k the boundary (B1's route was resolved from tick k − 1's read, A still charged); every tick after
    // k: B1 debited exactly 0 (a source off every route has no lane; zero is the contract) and B2 debited, the drive's whole tick work,
    // the per-tick difference of its committed cumulative work, within 0.1 mJ + 10 %, the work at tick k + 1 at least 0.67 mJ (a drive
    // that lost all supply after k, B2 and the work both 0, fails here). Failure: a harness resolving the routes once per Run keeps B1
    // on the list, B1 paying half the tick work (about 0.04 J at tick 7, the first discriminating tick) and B2 the other half;
    // 0.1 mJ + 10 % stays within half the gap, a quarter of the tick work, whenever the work exceeds 0.67 mJ (predicted 0.08 J at tick
    // 7 and rising). Floor basis: the tick work differences a cumulative f32 work of tens of joules, resolved to about 10⁻⁵ J.
    [Fact]
    public void AGateWhoseConditionRunsDryStopsItsSourcePayingTheDriveFromTheNextTick()
    {
        const CuriousContraptions.Abstractions.Electrical.LogicGateOperation or = CuriousContraptions.Abstractions.Electrical.LogicGateOperation.Or;
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var rotor = scene.Box(new(0f, 5f, -2f), new(.3f), 10f, LawMaterial.Domino, gravity: 0f);
        var hinge = scene.Revolute(frame, rotor, new(new(0f, 0f, -2f), Quaternion.Identity), ConstraintFrame.Identity, -MathF.PI,
            MathF.PI, 15f, travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(hinge, 6f, 20f, 20f);
        var condition = scene.LimitedSource(scene.StaticBox(new(0f, 8f, 0f), new(.1f)), 2f, 60f);
        var first = scene.Source(scene.StaticBox(new(0f, 11f, 0f), new(.1f)), power: 120f);
        var second = scene.Source(scene.StaticBox(new(3f, 11f, 0f), new(.1f)), power: 120f);
        var alwaysOn = scene.Source(scene.StaticBox(new(6f, 11f, 0f), new(.1f)));
        var firstGate = scene.Gate(scene.StaticBox(new(3f, 5f, 0f), new(.1f)), or, scene.NodeOf(condition), scene.NodeOf(first));
        var secondGate = scene.Gate(scene.StaticBox(new(6f, 5f, 0f), new(.1f)), or, scene.NodeOf(alwaysOn), scene.NodeOf(second), firstGate);
        scene.ConsumerFedBy(frame, secondGate, SupplyConsumer.Revolute(hinge));
        var receiver = scene.Sphere(new(1f, 14f, 0f), .1f, 1000f, LawMaterial.Domino, default, default, 0f, 0f);
        scene.AirflowTarget(receiver);
        scene.ElectricalAirflow(scene.StaticBox(new(0f, 14f, 0f), new(.1f)), condition, 4f, 12f);
        var (remaining, firstDebit, secondDebit, work) =
            (new float[ParityTicks + 1], new float[ParityTicks + 1], new float[ParityTicks + 1], new float[ParityTicks + 1]);
        scene.Admit().Step(ParityTicks, (tick, state) =>
        {
            var sources = PhysicsGpuAbi.ReadElectrical(state.World);
            ElectricalSourceRead Source(ElectricalSourceDeclaration declared) =>
                Enumerable.Range(0, sources.Count).Select(i => sources[i]).Single(row => row.Id == declared.Id);
            remaining[tick] = Source(condition).Remaining.Value;
            (firstDebit[tick], secondDebit[tick]) = (Source(first).Debit.Value, Source(second).Debit.Value);
            work[tick] = PhysicsGpuAbi.ReadRevoluteState(state.World, 0).Work;
        }, supplied: true);
        AssertConditionDrainParity(remaining, firstDebit, secondDebit, work, output);
    }

    private const ulong DrainingBattery = 1, GatedBattery = 2, DirectBattery = 3, AlwaysOnBattery = 4, DrainGate = 5, DriveGate = 6,
        DrainMotor = 7, DrainFan = 8, FanTarget = 9;

    // The device counterpart of AGateWhoseConditionRunsDryStopsItsSourcePayingTheDriveFromTheNextTick (law-harness-supply-per-tick A1d):
    // the same topology as placed parts, so the device's own per-tick composition is held to the same consequences. Battery A (60 J at
    // 0.01 charge, 0.6 J, 60 W) supplies an electrical Fan with a ball in its reach and is the condition (FirstIn) of Or gate G1, whose
    // PowerIn takes B1 (120 W); G1 and B2 (120 W) feed Or gate G2's PowerIn, an always-on Battery C its condition; G2 supplies a Motor
    // (6 rad/s, 20 N·m). Predicted k = 3 (A debited 0.5 J and then 0.1 J by the fan, run log E6), then the guard, control, boundary and
    // post-k assertions of the law Run, the tick work the per-tick difference of the Motor drive's committed cumulative work. Failure: a
    // device composing once per Run keeps B1 paying half the Motor's 2.5 mJ tick work, 1.25 mJ at tick k + 1, outside the 0.1 mJ + 10 %
    // tolerance (2.5 mJ is above 0.67 mJ).
    [Fact]
    public async Task ADeviceGateWhoseConditionRunsDryStopsItsSourcePayingTheMotorFromTheNextTick()
    {
        var parts = new IWorkshopInstance[]
        {
            PlacedParts.Battery(new(DrainingBattery), -22, 3, 0, capacity: 60f, powerLimit: 60f, initialCharge: .01f),
            PlacedParts.Battery(new(GatedBattery), -16, 3, 0, powerLimit: 120f),
            PlacedParts.Battery(new(DirectBattery), -10, 3, 0, powerLimit: 120f),
            PlacedParts.Battery(new(AlwaysOnBattery), -4, 3, 0),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, ElectricalOrTests.Kind, new(DrainGate), 2, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, ElectricalOrTests.Kind, new(DriveGate), 8, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), new(DrainMotor), 14, 3, 0, 0, 0, 0, 1,
                new([new(new("speed"), 6f), new(new("torque"), 20f)])),
            FanIntegrationTests.Fan(FanIntegrationTests.Supply.Electrical) with { Id = new(DrainFan) },
            TennisBallTests.Ball(id: FanTarget, x: 2, y: 5),
        };
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(parts), Connections: new(
            BothGateTests.Link(DrainingBattery, DrainFan), BothGateTests.Link(DrainingBattery, DrainGate, PortId.FirstIn),
            BothGateTests.Link(GatedBattery, DrainGate), BothGateTests.Link(DrainGate, DriveGate), BothGateTests.Link(DirectBattery, DriveGate),
            BothGateTests.Link(AlwaysOnBattery, DriveGate, PortId.FirstIn), BothGateTests.Link(DriveGate, DrainMotor)));
        await using var harness = await WorkshopIntegrationHarness.Running(construction);
        var physics = harness.Simulation.Scene.Physics;
        var membership = new PackageBodyMembership(physics);
        var revolutes = physics.Revolutes.ToArray();
        var drives = physics.RevoluteDrives.ToArray();
        // The revolute state is indexed by revolute, not by drive (the Fan's hinge is another revolute): the Motor's revolute is the
        // one its drive turns.
        var motorJoint = Assert.Single(drives, drive =>
            membership.Root(revolutes.Single(revolute => revolute.Id == drive.Joint).BodyB) == new GpuBodyId(DrainMotor)).Joint;
        var motorRevolute = Array.FindIndex(revolutes, revolute => revolute.Id == motorJoint);
        ElectricalSourceRead Source(WorkshopRead read, ulong owner) =>
            Enumerable.Range(0, read.Electrical.Count).Select(i => read.Electrical[i]).Single(row => row.Owner == new GpuBodyId(owner));
        var (remaining, firstDebit, secondDebit, work) =
            (new float[ParityTicks + 1], new float[ParityTicks + 1], new float[ParityTicks + 1], new float[ParityTicks + 1]);
        for (var tick = 1; tick <= ParityTicks; tick++)
        {
            var read = (await harness.Advance(1))[0];
            remaining[tick] = Source(read, DrainingBattery).Remaining.Value;
            (firstDebit[tick], secondDebit[tick]) = (Source(read, GatedBattery).Debit.Value, Source(read, DirectBattery).Debit.Value);
            work[tick] = PhysicsGpuAbi.ReadRevoluteState(harness.Device.CommittedWorld.ToArray(), motorRevolute).Work;
        }
        AssertConditionDrainParity(remaining, firstDebit, secondDebit, work, output);
    }

    /// <summary>The consequences A1 and A1d share, over ticks 1 to <see cref="ParityTicks"/> (index 0 unused): k, the first tick after
    /// which the condition source's committed balance is exactly 0, lies in [2, 60]; the gated source <paramref name="first"/> and the
    /// direct source <paramref name="second"/> are each debited on ticks 1 to k; after k the gated source is debited exactly nothing and
    /// the direct source is debited, the drive's tick work (the per-tick difference of <paramref name="work"/>) within 0.1 mJ + 10 %;
    /// and the tick work at k + 1 is at least <see cref="DiscriminatingWork"/>.</summary>
    private static void AssertConditionDrainParity(float[] remaining, float[] first, float[] second, float[] work, ITestOutputHelper output)
    {
        var k = Array.FindIndex(remaining, 1, value => value == 0f);
        Assert.True(k is >= 2 and <= 60, $"guard: the condition source reads exactly 0 after tick {k}; predicted within ticks 2 to 60");
        output.WriteLine($"k = {k}; tick 1: gated {first[1]:E4} J, direct {second[1]:E4} J; tick k: gated {first[k]:E4} J; tick k + 1: " +
            $"gated {first[k + 1]:E4} J, direct {second[k + 1]:E4} J, drive work {work[k + 1] - work[k]:E4} J");
        for (var tick = 1; tick <= k; tick++)
            Assert.True(first[tick] > 0f && second[tick] > 0f,
                $"control, tick {tick} of {k}: the gated source was debited {first[tick]:E5} J and the direct source {second[tick]:E5} J");
        Assert.True(work[k + 1] - work[k] >= DiscriminatingWork,
            $"tick {k + 1}: the drive did {work[k + 1] - work[k]:E5} J, under the {DiscriminatingWork} J at which 0.1 mJ + 10 % stays within half the gap");
        for (var tick = k + 1; tick <= ParityTicks; tick++)
        {
            var tickWork = work[tick] - work[tick - 1];
            Assert.True(first[tick] == 0f, $"tick {tick}, after k = {k}: the gated source was debited {first[tick]:E5} J");
            Assert.True(second[tick] > 0f && MathF.Abs(second[tick] - tickWork) <= 1e-4f + .1f * tickWork,
                $"tick {tick}, after k = {k}: the direct source was debited {second[tick]:E5} J for {tickWork:E5} J of drive work");
        }
    }

    /// <summary>The tick work above which the 0.1 mJ + 10 % tolerance stays within half the stale-list gap, a quarter of the tick work
    /// (10⁻⁴ + 0.1·W ≤ 0.25·W): 0.67 mJ.</summary>
    private const float DiscriminatingWork = 6.7e-4f;
}
