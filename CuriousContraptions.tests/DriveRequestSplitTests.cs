using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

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
            BothGateTests.Link(ConditionBattery, Gate, GatePorts.First), BothGateTests.Link(Gate, Motor)));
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
    // spends A's whole balance, 0.4 J a tick, and A reads unavailable after tick k (empty: below its minimum payable work, 2 J × 2⁻¹⁸ =
    // 7.63 µJ, Multi-Domain §1, empty source; predicted 6, its tick-5 13 µJ still payable); G1 is then unpowered and B1 leaves the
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
        var (available, firstDebit, secondDebit, work) =
            (new bool[ParityTicks + 1], new float[ParityTicks + 1], new float[ParityTicks + 1], new float[ParityTicks + 1]);
        scene.Admit().Step(ParityTicks, (tick, state) =>
        {
            var sources = PhysicsGpuAbi.ReadElectrical(state.World);
            ElectricalSourceRead Source(ElectricalSourceDeclaration declared) =>
                Enumerable.Range(0, sources.Count).Select(i => sources[i]).Single(row => row.Id == declared.Id);
            available[tick] = Source(condition).Available;
            (firstDebit[tick], secondDebit[tick]) = (Source(first).Debit.Value, Source(second).Debit.Value);
            work[tick] = PhysicsGpuAbi.ReadRevoluteState(state.World, 0).Work;
        }, supplied: true);
        AssertConditionDrainParity(available, firstDebit, secondDebit, work, output);
    }

    private const ulong DrainingBattery = 1, GatedBattery = 2, DirectBattery = 3, AlwaysOnBattery = 4, DrainGate = 5, DriveGate = 6,
        DrainMotor = 7, DrainFan = 8, FanTarget = 9;

    // The device counterpart of AGateWhoseConditionRunsDryStopsItsSourcePayingTheDriveFromTheNextTick (law-harness-supply-per-tick A1d):
    // the same topology as placed parts, so the device's own per-tick composition is held to the same consequences. Battery A (60 J at
    // 0.01 charge, 0.6 J, 60 W) supplies an electrical Fan with a ball in its reach and is the condition (FirstIn) of Or gate G1, whose
    // PowerIn takes B1 (120 W); G1 and B2 (120 W) feed Or gate G2's PowerIn, an always-on Battery C its condition; G2 supplies a Motor
    // (6 rad/s, 20 N·m). Predicted k = 2 (A debited 0.5 J and then its last 0.1 J by the fan, `law-harness-supply-per-tick` run log E6;
    // with each lane's substep share grant ÷ N, the fan spends that last grant whole and A reaches 0, so this rig no longer separates
    // the empty test from an exact-zero one, and rule 1's reach is asserted on A4's rig, where A keeps a residue), then the guard, control, boundary and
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
            BothGateTests.Link(DrainingBattery, DrainFan), BothGateTests.Link(DrainingBattery, DrainGate, GatePorts.First),
            BothGateTests.Link(GatedBattery, DrainGate), BothGateTests.Link(DrainGate, DriveGate), BothGateTests.Link(DirectBattery, DriveGate),
            BothGateTests.Link(AlwaysOnBattery, DriveGate, GatePorts.First), BothGateTests.Link(DriveGate, DrainMotor)));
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
        var (available, firstDebit, secondDebit, work) =
            (new bool[ParityTicks + 1], new float[ParityTicks + 1], new float[ParityTicks + 1], new float[ParityTicks + 1]);
        for (var tick = 1; tick <= ParityTicks; tick++)
        {
            var read = (await harness.Advance(1))[0];
            available[tick] = Source(read, DrainingBattery).Available;
            (firstDebit[tick], secondDebit[tick]) = (Source(read, GatedBattery).Debit.Value, Source(read, DirectBattery).Debit.Value);
            work[tick] = PhysicsGpuAbi.ReadRevoluteState(harness.Device.CommittedWorld.ToArray(), motorRevolute).Work;
        }
        AssertConditionDrainParity(available, firstDebit, secondDebit, work, output);
    }

    // Rule 1's reach (Multi-Domain §1, empty source: every consumer of a source's availability reads its one empty test), on a device
    // rig whose source (owner) goes empty while still holding a positive residue. At the first read where it reads empty, its
    // availability edge is one ElectricalPowered record at level 0 whose magnitude is that residue, and its supply light (its
    // CommittedSupply tracks) reads 0, each channel at its From end, where the read before it read 1, its To end. Failure: an edge or a
    // light keyed to an exact-zero balance never fires, or stays lit while the source holds its residue. A channel within 10⁻³ of an end
    // is at that end: the ends of each channel differ by at least 0.12. The edge's magnitude is compared exactly:
    // SimulationEventKind.ElectricalPowered defines it as the source's remaining energy (J), and the producer copies the committed
    // source read's Remaining into it, so both sides are the same f32 of the same commit.
    private void AssertEmptyReachesEveryView(WorkshopIntegrationHarness harness, IReadOnlyList<WorkshopRead> reads, ulong owner)
    {
        ElectricalSourceRead Source(WorkshopRead read) =>
            Enumerable.Range(0, read.Electrical.Count).Select(i => read.Electrical[i]).Single(row => row.Owner == new GpuBodyId(owner));
        var k = Enumerable.Range(0, reads.Count).First(i => !Source(reads[i]).Available);
        var residue = Source(reads[k]).Remaining.Value;
        output.WriteLine($"source {owner} reads empty at tick {reads[k].Tick.Value} holding {residue:E4} J");
        Assert.True(k > 0 && residue > 0f, $"guard: the source reads empty at read {k} holding {residue:E4} J (it must be available " +
            "first and keep a positive residue)");
        var edge = Assert.Single(harness.Of(SimulationEventKind.ElectricalPowered), record => record.Source.Value == owner);
        Assert.True(edge.Level == 0u && edge.Tick == reads[k].Tick.Value && edge.Magnitude == residue,
            $"the edge: level {edge.Level} at tick {edge.Tick} with magnitude {edge.Magnitude:E4} J; the source read empty at tick " +
            $"{reads[k].Tick.Value} holding {residue:E4} J");
        var scene = harness.Simulation.Scene;
        var lights = scene.Presentation.Where(track => track.Owner == new GpuBodyId(owner) &&
            track.Declaration.Driver == PresentationDriver.CommittedSupply).ToArray();
        Assert.NotEmpty(lights);
        float[] Light(WorkshopRead read)
        {
            var samples = new WorkshopDeclaredPresentation(new CuriousContraptions.Presentation.AnimationServices(), scene, Response(read))
                .Advance(AnimationTestTime.Seconds(read.Tick.Value / 120.0));
            return [.. lights.Select(track => samples.Single(sample => sample.Owner == track.Owner && sample.Binding == track.Binding).Value.Number)];
        }
        var (lit, dark) = (Light(reads[k - 1]), Light(reads[k]));
        for (var i = 0; i < lights.Length; i++)
            Assert.True(MathF.Abs(lit[i] - lights[i].Declaration.To) <= 1e-3f && MathF.Abs(dark[i] - lights[i].Declaration.From) <= 1e-3f,
                $"the supply light channel {i}: {lit[i]} at tick {reads[k - 1].Tick.Value} (To {lights[i].Declaration.To}), {dark[i]} at " +
                $"tick {reads[k].Tick.Value} (From {lights[i].Declaration.From})");
    }

    /// <summary>A committed Read response carrying <paramref name="read"/>, for a declared presentation evaluated on it.</summary>
    private static WorkshopResponse Response(WorkshopRead read) =>
        new(default, WorkshopResponseKind.Read, new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            WorkshopSimulationPhase.Running, read, new(101, 206), new(1), new(1), new(1), new(1), new(read.Tick.Value));

    /// <summary>The consequences A1 and A1d share, over ticks 1 to <see cref="ParityTicks"/> (index 0 unused): k, the first tick after
    /// which the condition source reads unavailable (empty, Multi-Domain §1), lies in [2, 60]; the gated source <paramref name="first"/> and the
    /// direct source <paramref name="second"/> are each debited on ticks 1 to k; after k the gated source is debited exactly nothing and
    /// the direct source is debited, the drive's tick work (the per-tick difference of <paramref name="work"/>) within 0.1 mJ + 10 %;
    /// and the tick work at k + 1 is at least <see cref="DiscriminatingWork"/>.</summary>
    private static void AssertConditionDrainParity(bool[] available, float[] first, float[] second, float[] work, ITestOutputHelper output)
    {
        var k = Array.FindIndex(available, 1, value => !value);
        Assert.True(k is >= 2 and <= 60, $"guard: the condition source reads unavailable after tick {k}; predicted within ticks 2 to 60");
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

    // ---- engine-drive-source-settlement: when a source is empty and who pays a lane's unmet share (Multi-Domain §1) --------------

    /// <summary>One source of a settlement rig: <see cref="Energy"/> J of capacity rated <see cref="Power"/> W, holding
    /// <see cref="Fraction"/> of its capacity at admission.</summary>
    private readonly record struct RigSource(float Energy, float Power, float Fraction = 1f);

    /// <summary>One drive of a settlement rig (`law-harness-supply-per-tick` run log E3): a revolute drive (6 rad/s, <see cref="Torque"/>
    /// N·m, rated at 20 rad/s, so a tick request of <see cref="Torque"/> × 20 rad/s ÷ 120 Hz) turning a 0.6 kg·m² rotor (a 10 kg box,
    /// half-extent 0.3 m, no gravity) against <see cref="Friction"/> N·m of hinge friction, fed through an Or gate whose condition is an
    /// always-on source and whose PowerIn takes the rig's sources at <see cref="Sources"/>. Below its target a tick grant G bounds the
    /// drive's torque at 120 Hz × G ÷ 6 rad/s = 20 G N·m (Multi-Domain §1, drive request).</summary>
    private readonly record struct RigDrive(float Friction, float Torque, int[] Sources);

    /// <summary>One source's committed tick: its availability, the balance it can pay (<see cref="FiniteEnergyBalance.Available"/>, the
    /// quantity its empty test reads) and its debit.</summary>
    private readonly record struct RigSourceTick(bool Available, float Balance, float Debit);

    /// <summary>One committed tick of a settlement rig: each source's tick, each drive's cumulative work and its rotor's angular speed.</summary>
    private readonly record struct RigTick(RigSourceTick[] Sources, float[] Work, float[] Spin);

    /// <summary>Steps a settlement rig supplied for <paramref name="ticks"/> ticks; index 0 is the admitted world. Its sources are
    /// declared in order, each gate's PowerIn in its listed order, or both reversed when <paramref name="reversed"/>.</summary>
    private static RigTick[] Settle(RigSource[] sources, RigDrive[] drives, int ticks, bool reversed = false)
    {
        const CuriousContraptions.Abstractions.Electrical.LogicGateOperation or = CuriousContraptions.Abstractions.Electrical.LogicGateOperation.Or;
        var scene = new LawScene(bench: false);
        var (frames, rotors, hinges) = (new GpuBodyId[drives.Length], new GpuBodyId[drives.Length], new RevoluteConstraintId[drives.Length]);
        for (var d = 0; d < drives.Length; d++)
        {
            frames[d] = scene.StaticBox(new(8f * d, 5f, 0f), new(.1f));
            rotors[d] = scene.Box(new(8f * d, 5f, -2f), new(.3f), 10f, LawMaterial.Domino, gravity: 0f);
            hinges[d] = scene.Revolute(frames[d], rotors[d], new(new(0f, 0f, -2f), Quaternion.Identity), ConstraintFrame.Identity,
                -MathF.PI, MathF.PI, drives[d].Friction, travel: RevoluteTravel.Continuous);
            scene.RevoluteDrive(hinges[d], 6f, drives[d].Torque, 20f);
        }
        var order = Enumerable.Range(0, sources.Length).ToArray();
        if (reversed) Array.Reverse(order);
        var declared = new ElectricalSourceDeclaration[sources.Length];
        foreach (var i in order)
            declared[i] = scene.LimitedSource(scene.StaticBox(new(3f * i, 11f, 0f), new(.1f)), sources[i].Energy, sources[i].Power,
                sources[i].Fraction);
        var alwaysOn = scene.Source(scene.StaticBox(new(-3f, 11f, 0f), new(.1f)));
        for (var d = 0; d < drives.Length; d++)
        {
            var powerIn = drives[d].Sources.Select(i => scene.NodeOf(declared[i])).ToArray();
            if (reversed) Array.Reverse(powerIn);
            var gate = scene.Gate(scene.StaticBox(new(8f * d + 3f, 5f, 0f), new(.1f)), or, scene.NodeOf(alwaysOn), powerIn);
            scene.ConsumerFedBy(frames[d], gate, SupplyConsumer.Revolute(hinges[d]));
        }
        var world = scene.Admit();
        var run = new RigTick[ticks + 1];
        run[0] = Observe(world.Admitted, rotor => LawState.Read(world.Scene, world.Admitted, rotor));
        world.Step(ticks, (tick, state) => run[tick] = Observe(state.World, rotor => state[rotor]), supplied: true);
        return run;

        RigTick Observe(byte[] bytes, Func<GpuBodyId, LawBody> body)
        {
            var read = PhysicsGpuAbi.ReadElectrical(bytes);
            var rows = Enumerable.Range(0, read.Count).Select(i => read[i]).ToArray();
            return new([.. declared.Select(source => rows.Single(row => row.Id == source.Id))
                    .Select(row => new RigSourceTick(row.Available, row.Balance.Available, row.Debit.Value))],
                [.. Enumerable.Range(0, drives.Length).Select(d => PhysicsGpuAbi.ReadRevoluteState(bytes, d).Work)],
                [.. rotors.Select(rotor => body(rotor).Angular.Length())]);
        }
    }

    /// <summary>One committed tick of the two-source settlement rig: each source's availability, payable balance and debit, the drive's
    /// cumulative work and its rotor's angular speed.</summary>
    private readonly record struct SettlementTick(bool FirstAvailable, float FirstBalance, float FirstDebit, bool SecondAvailable,
        float SecondBalance, float SecondDebit, float Work, float Spin);

    /// <summary>The two-source settlement rig: one drive (15 N·m of friction, 20 N·m: a 3.33 J tick request) whose gate takes the first
    /// source (<paramref name="firstEnergy"/> J, <paramref name="firstPower"/> W, holding <paramref name="firstFraction"/> of its
    /// capacity) and the second (1000 J, <paramref name="secondPower"/> W, holding <paramref name="secondFraction"/>), declared in that
    /// order or, when <paramref name="reversed"/>, the second first.</summary>
    private static SettlementTick[] SettlementRun(float firstEnergy, float firstPower, float firstFraction, float secondPower, int ticks,
        float secondFraction = 1f, bool reversed = false) =>
        [.. Settle([new(firstEnergy, firstPower, firstFraction), new(1000f, secondPower, secondFraction)], [new(15f, 20f, [0, 1])],
                ticks, reversed)
            .Select(tick => new SettlementTick(tick.Sources[0].Available, tick.Sources[0].Balance, tick.Sources[0].Debit,
                tick.Sources[1].Available, tick.Sources[1].Balance, tick.Sources[1].Debit, tick.Work[0], tick.Spin[0]))];

    // Rule 1 (Multi-Domain §1, empty source): a source below its minimum payable work, 2⁻¹⁸ of its capacity, closes no route, offers
    // nothing and reads unavailable. Source A (60 W, 2 J: minimum payable work 2 J × 2⁻¹⁸ = 7.63 µJ) beside B (120 W, 1000 J) on the
    // settlement rig: both lanes are short of their rated shares (A's 1.11 J against its 0.5 J budget, B's 2.22 J against 1 J), so A
    // pays the drive's work in proportion to its offer and drains geometrically while the rotor ramps at (20 − 15) N·m ÷ 0.6 kg·m² =
    // 8.3 rad/s² (2.24 mJ at tick 40, run log E3 of `law-harness-supply-per-tick`). Asserted on the committed reads over 120 ticks: A
    // reads unavailable after tick k, 2 ≤ k ≤ 100 (predicted 47), while still holding a positive balance below 7.63 µJ (the threshold,
    // not an exact 0, emptied it); every tick after k A reads unavailable and is debited exactly 0 (an empty source has no lane; zero is
    // the contract), and B is debited the drive's whole tick work within 1 mJ + 10 %, the work at k + 1 at least 20 mJ (the rotor near
    // 3 rad/s, about 0.5 J a tick predicted). Failure: an exact-zero emptiness never empties A (it decays to the 1.4 × 10⁻⁴⁵ J
    // subnormal and keeps its route, E3), so k is never found; a drive settled by rated fraction leaves B a third short of the work,
    // which 1 mJ + 10 % sits inside half of on every tick above 15 mJ (10⁻³ + 0.1·W ≤ W/6). Boundary: A seeded at exactly 2⁻¹⁸ of its
    // capacity is charged at admission and debited on tick 1; seeded at 2⁻¹⁹ it reads unavailable at admission, is never debited and
    // keeps its balance (failure: an exact-zero rule pays from the 2⁻¹⁹ seed).
    [Fact]
    public void ASourceThatDrainsBelowItsMinimumPayableWorkStopsPayingTheDriveFromTheNextTick()
    {
        const float capacity = 2f;
        var minimumPayable = MathF.ScaleB(capacity, -18); // 2 J × 2⁻¹⁸ = 7.63 µJ (Multi-Domain §1, empty source)
        var run = SettlementRun(capacity, 60f, 1f, 120f, 120);
        var k = Array.FindIndex(run, 1, tick => !tick.FirstAvailable);
        Assert.True(k is >= 2 and <= 100, $"guard: A reads unavailable after tick {k}; predicted within ticks 2 to 100");
        output.WriteLine($"k = {k}: A can pay {run[k].FirstBalance:E4} J; tick k + 1 work {run[k + 1].Work - run[k].Work:E4} J, " +
            $"B debited {run[k + 1].SecondDebit:E4} J");
        Assert.True(run[k].FirstBalance > 0f && run[k].FirstBalance < minimumPayable,
            $"A reads unavailable after tick {k} able to pay {run[k].FirstBalance:E4} J; empty means a positive balance below {minimumPayable} J");
        Assert.True(run[k + 1].Work - run[k].Work >= .02f,
            $"tick {k + 1}: the drive did {run[k + 1].Work - run[k].Work:E4} J, under the 20 mJ that keeps 1 mJ + 10 % inside half the gap");
        for (var tick = k + 1; tick < run.Length; tick++)
        {
            var work = run[tick].Work - run[tick - 1].Work;
            Assert.True(!run[tick].FirstAvailable && run[tick].FirstDebit == 0f,
                $"tick {tick}, after k = {k}: empty A reads available {run[tick].FirstAvailable} and was debited {run[tick].FirstDebit:E4} J");
            Assert.True(run[tick].SecondDebit > 0f && MathF.Abs(run[tick].SecondDebit - work) <= 1e-3f + .1f * work,
                $"tick {tick}, after k = {k}: B was debited {run[tick].SecondDebit:E5} J for {work:E5} J of drive work");
        }
        var atMinimum = SettlementRun(capacity, 60f, MathF.ScaleB(1f, -18), 120f, 1);
        Assert.True(atMinimum[0].FirstAvailable && atMinimum[1].FirstDebit > 0f,
            $"boundary: A seeded at 2⁻¹⁸ of its capacity reads available {atMinimum[0].FirstAvailable} and was debited {atMinimum[1].FirstDebit:E4} J on tick 1");
        var belowMinimum = SettlementRun(capacity, 60f, MathF.ScaleB(1f, -19), 120f, 1);
        Assert.True(!belowMinimum[0].FirstAvailable && belowMinimum[1].FirstDebit == 0f &&
            belowMinimum[1].FirstBalance == belowMinimum[0].FirstBalance,
            $"boundary: A seeded at 2⁻¹⁹ of its capacity reads available {belowMinimum[0].FirstAvailable}, was debited " +
            $"{belowMinimum[1].FirstDebit:E4} J and holds {belowMinimum[1].FirstBalance:E4} J of {belowMinimum[0].FirstBalance:E4} J");
    }

    // Rule 2 (Multi-Domain §1, unmet share): the part of a drive's request its sources cannot grant goes, when the tick's grants are
    // made, to its sources that still offer something, by rating and under the same reservation rule, round by round. Split-600
    // (`law-harness-supply-per-tick` run log E3): A (600 W, 1 J) beside B (120 W, 1000 J) on the settlement rig. B's rated share of the
    // 3.33 J request is a sixth, 0.556 J, a torque bound of 120 Hz × 0.556 J ÷ 6 rad/s = 11 N·m, under the 15 N·m friction; B's whole
    // offer, 1 J, bounds it at the 20 N·m cap. Without the re-split the rotor peaks near 1 rad/s at tick 15 and stops by tick 45, A
    // stranded at 10.7 mJ (E3); with it, B's whole offer reaches the drive while A cannot pay its share, and the rotor ramps at
    // 8.3 rad/s² to 6 rad/s by about tick 86. Asserted over 360 ticks (a 3 s stall guard), with A declared first and, for order
    // independence, with B declared first: from tick 120 (1 s) on, the rotor turns within 2 % of 6 rad/s (failure: the stall, 6 rad/s
    // off; ±0.12 rad/s reads as on target by eye and sits far inside half the gap). Rule 2's debit row, while A still pays (each tick
    // that opens with A able to pay at least 0.9 J and does at least 1 mJ of drive work, predicted ticks 1 to 6): A grants its balance
    // and B its whole 1 J offer, so B pays at least 0.44 of the tick's debits (predicted 0.50 to 0.53, its part of the grants;
    // failure: without the re-split B grants only its 0.556 J share, 0.36 to 0.38 of the debits; 0.44 sits inside half the gap).
    // Guard: at least 3 such ticks. Rule 1's row, once A is spent: over the last 60 ticks A reads empty and B is debited the drive's
    // whole tick work within 1 mJ + 10 % (about 0.75 J a tick, 15 N·m × 6 rad/s ÷ 120 Hz, predicted). Control, B at 60 W: its whole
    // offer, 0.5 J, bounds the drive at 10 N·m, under the friction, so once A is spent the rotor stops (predicted at rest by tick 200),
    // ending under 0.5 rad/s, and B is never debited above its 0.5 J tick budget (60 W ÷ 120 Hz) plus 1 µJ (failure: a re-split
    // granting B beyond its own offer turns the rotor at 6 rad/s, or debits B past its budget).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFullSourcePaysItsWholeOfferWhenANearlyEmptyHigherRatedSourceCannotPayItsShare(bool secondDeclaredFirst)
    {
        const int ticks = 360, settled = 120;
        var run = SettlementRun(1f, 600f, 1f, 120f, ticks, reversed: secondDeclaredFirst);
        output.WriteLine($"B 120 W: spin at ticks 15, 45, 86, 120, 360: {run[15].Spin:F3}, {run[45].Spin:F3}, {run[86].Spin:F3}, " +
            $"{run[settled].Spin:F3}, {run[ticks].Spin:F3} rad/s; A at tick 360 {run[ticks].FirstBalance:E4} J");
        for (var tick = settled; tick <= ticks; tick++)
            Assert.True(MathF.Abs(run[tick].Spin - 6f) <= .12f,
                $"tick {tick}: the rotor turns at {run[tick].Spin:F3} rad/s, its drive's target 6 rad/s");
        var paying = Enumerable.Range(1, ticks)
            .Where(tick => run[tick - 1].FirstBalance >= .9f && run[tick].Work - run[tick - 1].Work >= 1e-3f).ToArray();
        output.WriteLine($"rule 2 ticks: {string.Join(", ", paying.Select(tick => $"{tick}: B {run[tick].SecondDebit / (run[tick].FirstDebit + run[tick].SecondDebit):F3}"))}");
        Assert.True(paying.Length >= 3, $"guard: {paying.Length} ticks open with A able to pay 0.9 J and the drive working; predicted 6");
        foreach (var tick in paying)
        {
            var share = run[tick].SecondDebit / (run[tick].FirstDebit + run[tick].SecondDebit);
            Assert.True(share >= .44f, $"tick {tick}: A able to pay {run[tick - 1].FirstBalance:F3} J, B paid {share:F3} of the tick's debits");
        }
        for (var tick = ticks - 59; tick <= ticks; tick++)
        {
            var work = run[tick].Work - run[tick - 1].Work;
            Assert.True(!run[tick].FirstAvailable && MathF.Abs(run[tick].SecondDebit - work) <= 1e-3f + .1f * work,
                $"tick {tick}: A reads available {run[tick].FirstAvailable}; B was debited {run[tick].SecondDebit:E5} J for {work:E5} J of drive work");
        }
        var control = SettlementRun(1f, 600f, 1f, 60f, ticks, reversed: secondDeclaredFirst);
        output.WriteLine($"control, B 60 W: spin at ticks 15, 45, 120, 200, 360: {control[15].Spin:F3}, {control[45].Spin:F3}, " +
            $"{control[settled].Spin:F3}, {control[200].Spin:F3}, {control[ticks].Spin:F3} rad/s; A at tick 360 {control[ticks].FirstBalance:E4} J");
        Assert.True(control[ticks].Spin < .5f, $"control: with B at 60 W the rotor still turns at {control[ticks].Spin:F3} rad/s after 3 s");
        Assert.All(control.Skip(1), tick => Assert.True(tick.SecondDebit <= .5f + 1e-6f,
            $"control: B at 60 W was debited {tick.SecondDebit:E5} J, above its 0.5 J tick budget"));
    }

    // Rule 2 shares a source's leftover between drives (Multi-Domain §1, unmet share: each source reserves its leftover over every
    // lane split to it by the same proportional rule, so it never grants more than it offers). A1 and A2 (each 24 000 W, 1 J at 0.005:
    // 5 mJ, far under its 3.32 J rated share) feed drives D1 and D2 (20 N·m, 15 N·m of friction) with B (120 W, full: a 1 J offer). B
    // grants each drive its 16.6 mJ rated share and keeps 0.967 J; both drives' unmet 3.31 J goes to B, which reserves its leftover
    // over the two in proportion: 0.483 J each. Each drive's grant is 0.505 J, bounding its torque at 20 × 0.505 = 10.1 N·m, under the
    // friction, so neither turns: B's spare offer is shared, not paid twice. Alone, one drive takes B's whole leftover, 0.983 J, a
    // 1.005 J grant and the 20 N·m cap, and turns. Asserted over 240 ticks (2 s): shared, both rotors stay under 0.05 rad/s every tick
    // and A1 and A2 still read available (failure: an over-commit granting each drive B's whole leftover turns both at 8.3 rad/s²,
    // 6 rad/s by tick 86; a first-come re-split giving D1 the whole leftover turns D1); alone, the rotor turns within 2 % of 6 rad/s
    // from tick 120 (the positive control: a rig that never turns would pass the shared case vacuously). In both B is debited at most
    // its 1 J tick offer plus 1 µJ on every tick.
    [Fact]
    public void TwoDrivesOnOneSourcesLeftoverShareItInsteadOfEachTakingAllOfIt()
    {
        const int ticks = 240, settled = 120;
        RigSource nearlyEmpty = new(1f, 24000f, .005f), full = new(1000f, 120f);
        var shared = Settle([nearlyEmpty, nearlyEmpty, full], [new(15f, 20f, [0, 2]), new(15f, 20f, [1, 2])], ticks);
        var alone = Settle([nearlyEmpty, full], [new(15f, 20f, [0, 1])], ticks);
        output.WriteLine($"shared: spins at tick {ticks} {shared[ticks].Spin[0]:F4}, {shared[ticks].Spin[1]:F4} rad/s; " +
            $"alone: spin at ticks 86, 120, {ticks} {alone[86].Spin[0]:F3}, {alone[settled].Spin[0]:F3}, {alone[ticks].Spin[0]:F3} rad/s");
        for (var tick = 1; tick <= ticks; tick++)
        {
            Assert.True(shared[tick].Spin.All(spin => spin < .05f) && shared[tick].Sources[0].Available && shared[tick].Sources[1].Available,
                $"tick {tick}: sharing B's leftover, the rotors turn at {shared[tick].Spin[0]:F4} and {shared[tick].Spin[1]:F4} rad/s, " +
                $"A1 and A2 read available {shared[tick].Sources[0].Available} and {shared[tick].Sources[1].Available}");
            Assert.True(shared[tick].Sources[2].Debit <= 1f + 1e-6f && alone[tick].Sources[1].Debit <= 1f + 1e-6f,
                $"tick {tick}: B was debited {shared[tick].Sources[2].Debit:E5} J shared and {alone[tick].Sources[1].Debit:E5} J alone, above its 1 J offer");
        }
        for (var tick = settled; tick <= ticks; tick++)
            Assert.True(MathF.Abs(alone[tick].Spin[0] - 6f) <= .12f,
                $"control, tick {tick}: alone on B's leftover the rotor turns at {alone[tick].Spin[0]:F3} rad/s, its drive's target 6 rad/s");
    }

    // Rule 2 splits by rating: A (24 000 W, 1 J at 0.05: 50 mJ, under its 3.24 J rated share) beside B (480 W) and C (240 W), both
    // full, on one drive (20 N·m, 15 N·m of friction). A grants its 50 mJ, and B and C their rated shares (64.7 and 32.4 mJ), keeping
    // 3.94 and 1.97 J; A's unmet 3.19 J splits 2 : 1 by rating, 2.12 and 1.06 J, within both leftovers, so B's grant is twice C's, and
    // the ledger debits a drive's payers in proportion to their grants. Asserted over 120 ticks, on every tick that opens with A
    // available and debits B and C each at least 1 µJ: B is debited 2 ± 0.2 times C (failure: an equal split makes it about 1.02
    // times; a split to the first source about 100 times), and B and C together pay at least 90 % of the tick's debits (predicted
    // 98.5 %; failure: without the re-split they pay their 97 mJ of a 147 mJ grant, 66 %). Guard: at least 10 such ticks.
    [Fact]
    public void AnUnmetShareIsSplitOverTheDrivesOtherSourcesByTheirRatings()
    {
        const int ticks = 120;
        var run = Settle([new(1f, 24000f, .05f), new(1000f, 480f), new(1000f, 240f)], [new(15f, 20f, [0, 1, 2])], ticks);
        var window = Enumerable.Range(1, ticks).Where(tick => run[tick - 1].Sources[0].Available &&
            run[tick].Sources[1].Debit >= 1e-6f && run[tick].Sources[2].Debit >= 1e-6f).ToArray();
        output.WriteLine($"{window.Length} ticks with A paying; B ÷ C at ticks {string.Join(", ", window.Take(5).Select(tick => $"{tick}: {run[tick].Sources[1].Debit / run[tick].Sources[2].Debit:F4}"))}");
        Assert.True(window.Length >= 10, $"guard: {window.Length} ticks open with A available and debit B and C");
        foreach (var tick in window)
        {
            var (a, b, c) = (run[tick].Sources[0].Debit, run[tick].Sources[1].Debit, run[tick].Sources[2].Debit);
            Assert.True(MathF.Abs(b / c - 2f) <= .2f && (b + c) / (a + b + c) >= .9f,
                $"tick {tick}: A, B and C were debited {a:E4}, {b:E4} and {c:E4} J: B ÷ C {b / c:F4}, B and C {(b + c) / (a + b + c):F4} of the debits");
        }
    }

    // Rule 2 repeats until nothing is unmet or no source can add more (water-filling, Multi-Domain §1, unmet share). A (24 000 W, 1 J
    // at 0.005: 5 mJ) is far short of its 3.20 J share of drive D1 (20 N·m, 15 N·m of friction). B (900 W, full: a 7.5 J offer) also
    // feeds drive D2 alone (44 N·m: a 7.33 J request; a frictionless rotor), so after its 0.12 J share of D1 B keeps 47 mJ; C (100 W,
    // full: 0.833 J) keeps 0.82 J after its 13 mJ share. A's unmet 3.195 J splits 9 : 1 by rating: B adds only its 47 mJ of its
    // 2.876 J part, and C adds its whole 0.320 J part, keeping 0.50 J. One round stops there with a 0.504 J grant, bounding D1's torque
    // at 10.1 N·m under the friction, so D1 never turns and A never pays; the next round splits what is still unmet over the one source
    // still offering, C, which adds its 0.50 J: a 1.005 J grant and the 20 N·m cap. Asserted over 360 ticks (3 s): D1 turns within 2 %
    // of 6 rad/s from tick 120 (failure: the single-round stall, 6 rad/s off). Control, C removed: B's 46 mJ leftover alone gives D1 a
    // 0.17 J grant (3.4 N·m), and its rotor stays under 0.05 rad/s every tick (a rig D1 turns in without C would pass without the
    // repeated rounds).
    [Fact]
    public void AShareOneSourceCannotTakeGoesToTheDrivesOtherSourcesThatStillOffer()
    {
        const int ticks = 360, settled = 120;
        RigSource nearlyEmpty = new(1f, 24000f, .005f), committed = new(1000f, 900f), spare = new(1000f, 100f);
        var run = Settle([nearlyEmpty, committed, spare], [new(15f, 20f, [0, 1, 2]), new(0f, 44f, [1])], ticks);
        var control = Settle([nearlyEmpty, committed], [new(15f, 20f, [0, 1]), new(0f, 44f, [1])], ticks);
        output.WriteLine($"D1 spin at ticks 30, 86, 120, {ticks}: {run[30].Spin[0]:F3}, {run[86].Spin[0]:F3}, {run[settled].Spin[0]:F3}, " +
            $"{run[ticks].Spin[0]:F3} rad/s; control at tick {ticks}: {control[ticks].Spin[0]:F4} rad/s");
        for (var tick = settled; tick <= ticks; tick++)
            Assert.True(MathF.Abs(run[tick].Spin[0] - 6f) <= .12f,
                $"tick {tick}: D1 turns at {run[tick].Spin[0]:F3} rad/s, its drive's target 6 rad/s");
        for (var tick = 1; tick <= ticks; tick++)
            Assert.True(control[tick].Spin[0] < .05f, $"control, tick {tick}: without C, D1 turns at {control[tick].Spin[0]:F4} rad/s");
    }

    // Rule 2's limit: when every lane of a drive is short, no source has a leftover and nothing is re-split. A (600 W, 1 J at 0.005:
    // 5 mJ) and B (120 W, holding 0.3 J of 1000 J) on the settlement rig: A's offer, its 5 mJ balance, is under its 2.78 J share and
    // B's, its 0.3 J balance, under its 0.556 J share, so the drive's grant stays 0.305 J, bounding its torque at 6.1 N·m under the
    // 15 N·m friction. Asserted over 120 ticks (1 s): the rotor stays under 0.05 rad/s every tick, A and B read available, and B keeps
    // its balance within 1 mJ (failure: a leftover reckoned from B's 1 J rated offer instead of its 0.3 J balance re-splits 0.7 J more
    // to B, a 1.005 J grant and the 20 N·m cap: the rotor turns at 8.3 rad/s² and B pays its balance away within a second).
    [Fact]
    public void NothingIsReSplitWhenEveryLaneOfADriveIsShort()
    {
        const int ticks = 120;
        var run = SettlementRun(1f, 600f, .005f, 120f, ticks, secondFraction: .0003f);
        output.WriteLine($"spin at tick {ticks} {run[ticks].Spin:E3} rad/s; B can pay {run[0].SecondBalance:E5} J then {run[ticks].SecondBalance:E5} J");
        for (var tick = 1; tick <= ticks; tick++)
            Assert.True(run[tick].Spin < .05f && run[tick].FirstAvailable && run[tick].SecondAvailable &&
                run[0].SecondBalance - run[tick].SecondBalance <= 1e-3f,
                $"tick {tick}: the rotor turns at {run[tick].Spin:F4} rad/s, A and B read available {run[tick].FirstAvailable} and " +
                $"{run[tick].SecondAvailable}, B can pay {run[tick].SecondBalance:E5} J of {run[0].SecondBalance:E5} J");
    }

    // Rule 1 inside the grant step (Multi-Domain §1, empty source: an empty source offers nothing). A source's storage lane is held
    // open by the tick inputs, so no route resolution can withhold the source; seeded at 2⁻¹⁹ of its 2 J capacity, under its
    // 2⁻¹⁸ × 2 J = 7.63 µJ minimum payable work, it charges an empty 10 J store (charging at 1.2 W: a 10 mJ request) nothing: debited
    // exactly 0 in no transaction, its balance unchanged and the store still empty (zero is the contract). Control, seeded at 2⁻¹⁸:
    // it is charged, offers its whole 7.63 µJ balance, and the store is credited exactly what it is debited (failure: an offer that
    // skips the empty test pays the 3.8 µJ seed into the store).
    [Theory]
    [InlineData(-19, false)]
    [InlineData(-18, true)]
    public void AnEmptySourceOffersNothingToALaneTheTickInputsHoldOpen(int exponent, bool charged)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
        var source = scene.LimitedSource(frame, 2f, 120f, MathF.ScaleB(1f, exponent));
        scene.StoreConsumer(frame, source, scene.EnergyStore(frame, 10f, 0f, 1.2f));
        var world = scene.Admit();
        var inputs = new PhysicsTickInputs([ElectricalEnable.Enabled], []) { AirflowEnabled = [], StorageRoutes = [true] };
        var candidate = new byte[world.Admitted.Length];
        var interactions = new WorkshopPhysicsEngine().Advance(world.Admitted, candidate, inputs, PhysicsInteractionSnapshot.Empty);
        _ = PhysicsGpuAbi.ValidateCandidate(candidate, world.Admitted, new(1), interactions, PhysicsInteractionSnapshot.Empty);
        var before = PhysicsGpuAbi.ReadElectrical(world.Admitted)[0];
        var after = PhysicsGpuAbi.ReadElectrical(candidate)[0];
        var store = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(candidate));
        Assert.Equal(charged, before.Charged);
        if (charged)
            Assert.True(after.Debit.Value > 0f && store.Supplied.Value == after.Debit.Value,
                $"charged: debited {after.Debit.Value:E4} J, the store credited {store.Supplied.Value:E4} J");
        else
            Assert.True(after.Debit.Value == 0f && after.Transactions == 0 && after.Balance == before.Balance && store.Energy.Value == 0f,
                $"empty: debited {after.Debit.Value:E4} J in {after.Transactions} transactions, holding {after.Balance.Display:E4} J of " +
                $"{before.Balance.Display:E4} J; the store holds {store.Energy.Value:E4} J");
    }

    // Rule 2's drained source (Multi-Domain §1, unmet share: a source whose reservation is supply-limited has granted its whole offer
    // and is drained, whatever residue the proportional grant's rounding leaves). Two sources only, so the bound of one round per
    // source is tight: A (24 000 W, holding L ≈ 7 mJ, its whole capacity) and B (120 W, full: a 1 J offer) pay one drive (20 N·m, 15 N·m
    // of friction) whose paying list the tick inputs hold as both sources. L is the first f32 from 7 mJ that leaves A dust twice if
    // leftovers are read by subtraction: A's first reservation, against its 3.32 J rated share, grants under L (share × fl(L ÷ share)
    // rounds down; L's significand must be at least the share's), and the reservation of that dust against A's round-1 part (the
    // unmet amount, share less first grant, split 200 : 1) grants under the dust too. Both are found here with the engine's own split
    // and reservation. A seed that leaves dust only once is not enough: A's round-1 reservation then grants exactly its dust, A drops
    // out, and B takes its whole leftover in round 2, so the rotor turns either way. Drained by rule, A leaves the rounds after its
    // first reservation, and B, the one source still offering, takes the unmet part up to its 0.983 J leftover: about 1 J granted, the
    // 20 N·m cap, and the rotor near its 6 rad/s target by about tick 86. Asserted over 240 ticks (2 s): from tick 120 the rotor turns
    // within 2 % of 6 rad/s (failure: with A's dust keeping it in both rounds, each round splits the unmet part 200 : 1 and B adds only
    // about 16 mJ, about 0.056 J granted in all, 1.1 N·m against 15 N·m of friction: the rotor never turns, so A pays for almost no
    // work and the same split recurs every tick). Tick 1 is asserted on its own, since the spin-up leaves 34 ticks of margin before
    // tick 120 that a dusty first tick could hide in: the rotor (10 kg, 0.6 m cube, I = 10 × (0.6² + 0.6²) ÷ 12 = 0.6 kg·m² about its
    // centre, where the hinge is) at the 20 N·m cap less 15 N·m of friction reaches 5 ÷ 0.6 ÷ 120 = 0.069 rad/s after one tick; at
    // least half that needs at least 17.5 N·m, a grant of at least 17.5 × 6 ÷ 120 = 0.875 J, which only B covering the unmet part up to
    // its leftover gives (B's rated share is 17 mJ, two 200 : 1 rounds about 50 mJ); and B pays part of tick 1's work. The seed's
    // request is the drive's for one tick at the cadence the rig admits with (its substeps from the GPU profile), and every tick's
    // candidate is validated, which refuses a candidate whose substep count is not that profile's, so a cadence change cannot leave a
    // seed computed for another tick length. Control, B removed: A alone grants its 7 mJ and the rotor stays under 0.05 rad/s every tick.
    [Fact]
    public void ASourceWhoseWholeOfferIsGrantedLeavesTheUnmetPartToTheSourceStillOffering()
    {
        const float firstPower = 24000f, secondPower = 120f;
        const int ticks = 240, settled = 120;
        var (lanes, parts) = (new float[2], new float[2]);
        var tickSeconds = new WorkshopGpuProfile(HeldCadence, PhysicalStepProfile.Canonical480Hz, new(1)).Substeps * WorkshopConstraintSolver.SubstepSeconds;
        DriveRequest.Split(DriveRequest.Request(20f, float.PositiveInfinity, 20f, tickSeconds), [0, 1], [firstPower, secondPower], lanes);
        var (first, again) = (new float[1], new float[1]);
        var (dusty, steps) = (7e-3f, 0);
        float dust;
        for (; ; steps++, dusty = MathF.BitIncrement(dusty))
        {
            ElectricalSupply.Reserve(ElectricalEnable.Enabled, dusty, [lanes[0]], first);
            dust = dusty - first[0];
            DriveRequest.Split(MathF.Max(0f, lanes[0] - first[0]), [0, 1], [firstPower, secondPower], parts);
            ElectricalSupply.Reserve(ElectricalEnable.Enabled, MathF.Max(0f, dust), [parts[0]], again);
            if ((dust > 0f && again[0] < dust) || steps == 999) break;
        }
        output.WriteLine($"A's share {lanes[0]:E6} J; L = {(double)dusty:R} J ({steps} ULPs above 7 mJ) is granted {first[0]:E9} J, " +
            $"leaving {dust:E6} J; its round-1 part {parts[0]:E6} J is granted {again[0]:E6} J of that dust, leaving {dust - again[0]:E3} J");
        Assert.True(dust > 0f, "guard: the seed's first reservation leaves A a dust leftover");
        Assert.True(again[0] < dust, "guard: the seed's round-1 reservation leaves A dust again (no seed within 1000 ULPs of 7 mJ does)");
        var (shared, debits) = HeldRun([new(dusty, firstPower), new(1000f, secondPower)], ticks);
        var (alone, _) = HeldRun([new(dusty, firstPower)], ticks);
        const float tickOne = (20f - 15f) / .6f / 120f;
        output.WriteLine($"tick 1: spin {shared[1]:E4} rad/s (at the cap {tickOne:E4}), A debited {debits[0]:E4} J, B {debits[1]:E4} J; " +
            $"spin at ticks 86, 120, {ticks}: {shared[86]:F3}, {shared[settled]:F3}, {shared[ticks]:F3} rad/s; A alone {alone[ticks]:F4} rad/s");
        Assert.True(shared[1] >= tickOne / 2f && debits[1] > 0f,
            $"tick 1: the rotor turns at {shared[1]:E4} rad/s (B covering the unmet part gives about {tickOne:E4}) and B is debited {debits[1]:E4} J");
        for (var tick = settled; tick <= ticks; tick++)
            Assert.True(MathF.Abs(shared[tick] - 6f) <= .12f, $"tick {tick}: the rotor turns at {shared[tick]:F3} rad/s, its drive's target 6 rad/s");
        for (var tick = 1; tick <= ticks; tick++)
            Assert.True(alone[tick] < .05f, $"control, tick {tick}: A alone turns the rotor at {alone[tick]:F4} rad/s");
    }

    private const SimulationCadence HeldCadence = SimulationCadence.Hz120;

    /// <summary>The settlement rig's drive (20 N·m, 15 N·m of friction) paid by <paramref name="sources"/>, its paying list held by the
    /// tick inputs as every source in order with no supply graph, admitted at <see cref="HeldCadence"/> and each candidate validated;
    /// returns the rotor's angular speed at each tick (index 0 unused) and each source's tick-1 debit.</summary>
    private static (float[] Spin, float[] FirstDebits) HeldRun(RigSource[] sources, int ticks)
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var rotor = scene.Box(new(0f, 5f, -2f), new(.3f), 10f, LawMaterial.Domino, gravity: 0f);
        var hinge = scene.Revolute(frame, rotor, new(new(0f, 0f, -2f), Quaternion.Identity), ConstraintFrame.Identity, -MathF.PI,
            MathF.PI, 15f, travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(hinge, 6f, 20f, 20f);
        scene.Consumer(frame, null, SupplyConsumer.Revolute(hinge));
        for (var i = 0; i < sources.Length; i++)
            scene.LimitedSource(scene.StaticBox(new(3f * i, 11f, 0f), new(.1f)), sources[i].Energy, sources[i].Power, sources[i].Fraction);
        var world = scene.Admit(HeldCadence, consumeUnnamedDrives: false);
        var inputs = new PhysicsTickInputs([.. Enumerable.Repeat(ElectricalEnable.Enabled, sources.Length)], [[.. Enumerable.Range(0, sources.Length)]])
        { AirflowEnabled = [], StorageRoutes = [], DriveTarget = [6f], DriveStores = [-1] };
        var engine = new WorkshopPhysicsEngine();
        var (source, candidate, interactions) = ((byte[])world.Admitted.Clone(), new byte[world.Admitted.Length], world.InitialInteractions);
        var (spin, debits) = (new float[ticks + 1], new float[sources.Length]);
        for (var tick = 1; tick <= ticks; tick++)
        {
            var next = engine.Advance(source, candidate, inputs, interactions);
            _ = PhysicsGpuAbi.ValidateCandidate(candidate, source, new((ulong)tick), next, interactions);
            interactions = next;
            (source, candidate) = (candidate, source);
            spin[tick] = LawState.Read(world.Scene, source, rotor).Angular.Length();
            if (tick == 1) for (var s = 0; s < sources.Length; s++) debits[s] = PhysicsGpuAbi.ReadElectrical(source)[s].Debit.Value;
        }
        return (spin, debits);
    }

    private const ulong NearlyEmptyBattery = 1, FullBattery = 2, ConditionSupply = 3, SupplyGate = 4, WeakMotor = 5;

    // Rule 2 on the device: the weakest Motor (0.1 N·m, twice its 0.05 N·m bearing friction) set to 20 rad/s requests
    // 0.1 N·m × 20 rad/s ÷ 120 Hz = 16.7 mJ a tick, so a grant g caps its torque at 120 Hz × g ÷ 20 rad/s. It is fed through an Or gate
    // (an always-on Battery its condition) by Battery A, 480 W holding 0.6 mJ (60 J at 10⁻⁵ charge, above its 60 J × 2⁻¹⁸ = 229 µJ
    // minimum payable work but under its 13.3 mJ rated share), and Battery B, 120 W and full. B's rated fifth, 3.3 mJ, caps the torque at
    // 0.02 N·m and A's 0.6 mJ adds 0.004 N·m, under the friction: without the re-split the rotor never turns, so A, paid only for work,
    // keeps its charge and the stall persists (the split-600 stall on a device). With it, B's grant rises to the request less A's offer,
    // 16.1 mJ (0.097 N·m); the rotor turns, A pays and empties, and B alone pays the whole request (0.1 N·m), a net 0.05 N·m over the
    // rotor's 0.0225 kg·m² (0.5 kg, r 0.3 m): about 2.2 rad/s², 8.5 rad/s at 4 s predicted. Asserted at 4 s (480 ticks, a stall guard):
    // the rotor spins above 4 rad/s (failure: the stall, 0 rad/s; 4 rad/s sits inside half the gap). Control, B removed: A alone holds
    // the rotor under 0.5 rad/s (a rig in which A could start the rotor itself would pass without the re-split).
    [Fact]
    public async Task AWeakMotorBesideANearlyEmptyBatteryTurnsOnTheFullBatterysWholeOffer()
    {
        static WorkshopConstruction Construction(bool withFull)
        {
            var parts = new List<IWorkshopInstance>
            {
                PlacedParts.Battery(new(NearlyEmptyBattery), -16, 3, 0, capacity: 60f, powerLimit: 480f, initialCharge: 1e-5f),
                PlacedParts.Battery(new(ConditionSupply), -4, 3, 0),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, ElectricalOrTests.Kind, new(SupplyGate), 2, 3, 0, 0, 0, 0, 1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), new(WeakMotor), 10, 4, 0, 0, 0, 0, 1,
                    new([new(new("speed"), 20f), new(new("torque"), .1f)])),
            };
            var links = new List<WorkshopConnection>
            {
                BothGateTests.Link(NearlyEmptyBattery, SupplyGate), BothGateTests.Link(ConditionSupply, SupplyGate, GatePorts.First),
                BothGateTests.Link(SupplyGate, WeakMotor),
            };
            if (withFull)
            {
                parts.Add(PlacedParts.Battery(new(FullBattery), -10, 3, 0, powerLimit: 120f));
                links.Add(BothGateTests.Link(FullBattery, SupplyGate));
            }
            return new(new(2), WorkshopCadenceSettings.Default(), new([.. parts]), Connections: new([.. links]));
        }
        static async Task<(float Spin, ElectricalSourceRead NearlyEmpty)> SpinAfterFourSeconds(bool withFull,
            Action<WorkshopIntegrationHarness, IReadOnlyList<WorkshopRead>>? observe = null)
        {
            var construction = Construction(withFull);
            var rotor = construction.Instances.Identities[new GpuBodyId(WeakMotor)].Hinges[0].Body;
            await using var harness = await WorkshopIntegrationHarness.Running(construction);
            var reads = await harness.Advance(480);
            observe?.Invoke(harness, reads);
            Assert.True(reads[^1].Bodies.TryGet(rotor, out var body));
            var source = Enumerable.Range(0, reads[^1].Electrical.Count).Select(i => reads[^1].Electrical[i])
                .Single(row => row.Owner == new GpuBodyId(NearlyEmptyBattery));
            return (new Vector3(body.AngularVelocity.X, body.AngularVelocity.Y, body.AngularVelocity.Z).Length(), source);
        }
        // Beside the full Battery, A pays and drains below its 229 µJ minimum payable work, keeping a positive residue (paid in
        // proportion to its offer, it never reaches 0): the rig for rule 1's reach (A10).
        var shared = await SpinAfterFourSeconds(withFull: true, (harness, reads) => AssertEmptyReachesEveryView(harness, reads, NearlyEmptyBattery));
        var alone = await SpinAfterFourSeconds(withFull: false);
        output.WriteLine($"spin at 4 s: beside the full Battery {shared.Spin:F3} rad/s (A holds {shared.NearlyEmpty.Remaining.Value:E4} J, " +
            $"available {shared.NearlyEmpty.Available}); nearly empty Battery alone {alone.Spin:F3} rad/s (A holds {alone.NearlyEmpty.Remaining.Value:E4} J)");
        Assert.True(alone.Spin < .5f, $"control: the nearly empty Battery alone turns the weak Motor at {alone.Spin:F3} rad/s");
        Assert.True(shared.Spin > 4f, $"beside the full 120 W Battery the weak Motor turns at {shared.Spin:F3} rad/s after 4 s");
    }
}
