using System.Buffers.Binary;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The airflow L2S step's loop on the row path (story ENGINE-ROW-KERNEL, the switch's airflow step; Multi-Domain §4, Airflow
/// source and rotary capture, one mechanism) over the delivered gather, through the solver kernel test interface on the production
/// step's substeps of one tick from worlds committed by compiled Runs of the shipped Fan (<see cref="RowCapture.Of"/>): its jet limit
/// from what its payer holds, the receiver rule's allocation, the reservation of its allocations to receivers on its payer and their
/// application by the receiver law, a rotary capture's record with its consumer set, and a shaft-paid Fan's allowance. The Fan's
/// ratings at its default 9 N: F = 9 N, u = 12 m/s, P = F·u = 108 W, P_shaft = 108 W.</summary>
public sealed class AirflowStepLoopTests
{
    private const float Step = 1f / 480f;
    private const float Force = 9f, Flow = 12f, Power = Force * Flow;
    /// <summary>Relative f32 rounding of a few products and quotients; every failure named below differs by a factor of 2 or more, or
    /// is a nonzero value where 0 is required.</summary>
    private const float Rounding = 1e-4f;

    private static async Task<(byte[] World, PhysicsTickInputs Inputs)> Committed(WorkshopConstruction scene, int ticks)
    {
        await using var h = await WorkshopIntegrationHarness.Running(scene);
        await h.Advance(ticks);
        return (h.Device.CommittedWorld.ToArray(), h.Device.CommittedInputs);
    }

    private static WorkshopGenericInstance Ball(bool exposed) => TennisBallTests.Ball(id: 2, x: exposed ? 2 : -2, y: 5, drag: 0);

    private static float CommittedVelocityX(byte[] world, int slot) =>
        BinaryPrimitives.ReadSingleLittleEndian(world.AsSpan(PhysicsGpuAbi.Layout(world).BodyOffset(slot) + PhysicsGpuAbi.BodyVelocityOffset));

    private static float Limit(float payable) => MathF.Min(MathF.Min(Force * Step, Power * Step / Flow), payable / Flow);

    /// <summary>Airflow source 0's row state at one substep's assembly: its jet limit, its payer and that payer's kind, amount and
    /// reservation, and the shaft allowance it holds for the substep.</summary>
    private readonly record struct AirflowRead(float Limit, int Payer, LedgerPayerKind Kind, float Amount, float Reserved, float Allowance);

    private static AirflowRead Read(WorkshopPhysicsEngine engine)
    {
        var payer = engine.RowAirflowPayers[0];
        var payers = engine.RowPayers;
        var allowance = engine.RowShaftAllowances.Allowance(0);
        return payer < 0
            ? new(engine.RowAirflowLimits[0], payer, default, 0f, 0f, allowance)
            : new(engine.RowAirflowLimits[0], payer, payers.Kind[payer], payers.Amount[payer], payers.Reserved[payer], allowance);
    }

    /// <summary>The first substep of the tick after <paramref name="world"/>, captured from the production step, and the airflow reads
    /// of each of the tick's substeps, by substep.</summary>
    private static (RowCapture Capture, Dictionary<int, AirflowRead> Reads) Capture(byte[] world, PhysicsTickInputs inputs)
    {
        var reads = new Dictionary<int, AirflowRead>();
        var capture = RowCapture.Of(world, inputs, inspect: (substep, engine) => reads[substep] = Read(engine));
        return (capture, reads);
    }

    // A self-contained Fan's jet is limited by what its store holds and spent on its receiver by the receiver rule (failure excluded:
    // a jet larger than its rating or its store allows, an allocation reserved on its store but not applied to the receiver or applied
    // but not reserved, or a jet from an unpowered Fan). The Fan blowing a 0.35 kg ball one tick into the Run: its limit is
    // min(F·h, P·h/u, E/u), E its store's balance, its payer the store, and the ball's momentum gain along the flow is the joules
    // reserved on the store over u, at most the limit. Control: an unpowered Fan has no limit and moves nothing. Boundary: a ball
    // behind the Fan, outside its cone, receives nothing and nothing is reserved, while the source still flows at its limit.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task AFansJetIsLimitedByItsStoreAndSpentOnItsReceiverByTheReceiverRule(bool powered, bool exposed)
    {
        var (world, inputs) = await Committed(TennisBallTests.Scene(FanIntegrationTests.Fan(powered: powered), Ball(exposed)), 1);
        var (capture, reads) = Capture(world, inputs);
        var read = reads[0];
        var ball = capture.Sources.DynamicBodies.Single(body => MathF.Abs(body.Mass - .35f) < 1e-4f);
        var velocity = capture.Bodies.Velocity[capture.Bodies.IndexOf((uint)ball.BodySlot)];
        var received = (velocity.X - CommittedVelocityX(world, ball.BodySlot)) * ball.Mass;
        var limit = read.Limit;
        if (!powered)
        {
            Assert.Equal((0f, 0f), (limit, received));
            return;
        }
        Assert.Equal(LedgerPayerKind.Store, read.Kind);
        Assert.Equal(Limit(read.Amount), limit, Force * Step * Rounding);
        var reserved = read.Reserved;
        if (!exposed)
        {
            Assert.Equal((0f, 0f), (reserved, received));
            return;
        }
        Assert.True(received > 0f, $"the ball received {received} N·s");
        Assert.True(received <= limit * (1f + Rounding), $"received {received} N·s above the limit {limit} N·s");
        Assert.Equal(reserved / Flow, received, limit * Rounding);
    }

    // A Fan blowing on a Windmill: the capture's branches are receivers of the Fan's allocation, exert no force of their own, and its
    // record carries the Fan's store as its one consumer with the energy its allocation carries (failure excluded: a capture turning its
    // rotor with no payer, paid by another source, or its allocation reserved as if another receiver took it, which would leave the
    // capture's draw nothing to draw on). The Windmill turning half a second into the Run: its record is the budgeted damper toward a
    // nonzero Ω, its consumer the Fan's store with energy A_c·u in (0, limit·u], and nothing is reserved on the store before L4. Control:
    // an unpowered Fan leaves the capture below cut-in, the passive damper with no consumer.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AWindmillsRecordCarriesTheFansStoreAsItsConsumer(bool powered)
    {
        var (world, inputs) = await Committed(
            TennisBallTests.Scene(FanIntegrationTests.Fan(powered: powered), WindmillIntegrationTests.Windmill()), 60);
        var (capture, reads) = Capture(world, inputs);
        var table = capture.Table;
        var record = Assert.Single(capture.Sources.RowSourceRecords);
        var row = Enumerable.Range(0, table.Count).Single(r => table.Key[r].Table == RowSourceTable.RowSources);
        if (!powered)
        {
            Assert.Equal((RowBoundKind.Fixed, 0f, 0), (record.Bound, record.TargetSpeed, record.ConsumerCount));
            Assert.Equal(0, table.ConsumerCount[row]);
            return;
        }
        Assert.Equal(RowBoundKind.BudgetResolved, record.Bound);
        Assert.NotEqual(0f, record.TargetSpeed);
        var read = reads[0];
        var consumer = Assert.Single(capture.Sources.RowSourceConsumers.Skip(record.ConsumerStart).Take(record.ConsumerCount));
        Assert.Equal(read.Payer, consumer.Payer);
        Assert.True(consumer.Energy > 0f && consumer.Energy <= read.Limit * Flow * (1f + Rounding),
            $"consumer energy {consumer.Energy} J against the limit's {read.Limit * Flow} J");
        Assert.Equal(0f, read.Reserved);
        Assert.Equal((RowBoundKind.BudgetResolved, 1), (table.Bound[row], table.ConsumerCount[row]));
    }

    // A shaft-paid Fan spends in each substep only what its shaft row absorbed in the previous one (Multi-Domain §4, coordinator ruling
    // of 8 December 2026; failure excluded: a jet in a substep with no previous record, an allowance above what the shaft can deliver in
    // a substep, P_shaft·h, or a jet limit not set by the allowance). A Motor paid by its battery turning the Fan's shaft for 0.1 s of
    // the Run, then the production step's first two substeps of the next tick on an engine whose carried allowances are cold (its 20 N·m
    // outruns the shaft row's 18 N·m, so the shaft keeps turning): in the first the limit is 0 and the shaft row absorbs E_shaft in
    // (0, P_shaft·h]; in the second the Fan's payer is a grant holding E_shaft and its limit is min(F·h, P·h/u, E_shaft/u). Boundary: an
    // unconnected shaft absorbs nothing, so the Fan never blows.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AShaftPaidFanSpendsOnlyWhatItsShaftAbsorbedInThePreviousSubstep(bool connected)
    {
        var motor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("motor"), new(3), -3, 5, 0, 0, 0, 0, 1,
            new([new(new("speed"), 6f), new(new("torque"), 20)]));
        var battery = PlacedParts.Battery(new(4), -6, 5, 0);
        var links = new List<WorkshopConnection> { new(battery.Id, PortId.Supply, motor.Id, PortId.PowerIn, WorkshopConnectionDomain.Electrical) };
        if (connected) links.Add(new(motor.Id, PortId.Drive, new(1), PortId.DriveIn, WorkshopConnectionDomain.Mechanical));
        var (world, inputs) = await Committed(TennisBallTests.Scene(FanIntegrationTests.Fan(FanIntegrationTests.Supply.Shaft), Ball(true),
            motor, battery) with { Connections = new(links.ToArray()) }, 12);
        var (_, reads) = Capture(world, inputs);
        Assert.Equal(0f, reads[0].Limit);
        var second = reads[1];
        var allowance = second.Allowance;
        if (!connected)
        {
            Assert.Equal((0f, 0f), (allowance, second.Limit));
            return;
        }
        Assert.True(allowance > 0f && allowance <= Power * Step * (1f + Rounding), $"allowance {allowance} J");
        Assert.Equal(LedgerPayerKind.Grant, second.Kind);
        Assert.Equal(allowance, second.Amount);
        Assert.Equal(Limit(allowance), second.Limit, Force * Step * Rounding);
    }
}
