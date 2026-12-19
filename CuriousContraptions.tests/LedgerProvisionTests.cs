using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The drive ledger's per-substep payers (<see cref="LedgerProvision"/>; Multi-Domain §1, drive ledger): every store at its
/// store handle ahead of the lanes' grant payers, on a Run, and the substep share G_sub = min(grant/N, G_rem) through the provision's
/// own interface. The shares a Run produces are proved by <c>DriveRequestSplitTests</c> and <c>DriveLedgerGrantTests</c>.</summary>
public sealed class LedgerProvisionTests
{
    private const ulong DriveA = 1UL << 32;

    // Each substep's payer table holds every store at its store handle before any lane's grant payer (Multi-Domain §1, drive ledger: a
    // store-fed jet, a release or a consumer set names its store by the store's handle). One tick at 120 Hz (four substeps) of a
    // store-fed jet beside a battery drive's lane: a static nozzle (9 N at 12 m/s, 108 W) paid from store A (the first store, 10 J)
    // blows a free 1 kg ball 1 m away; store B (the second, 0.05 J of 1 J) pays nothing; a 10 kg box on a frictionless guide is driven
    // (200 N, 2 m/s, 300 W) from a 60 W battery, whose lane holds 0.5 J for the tick, 0.125 J a substep. The jet does its rated
    // 9 N × 12 m/s × 1/120 s = 0.90 J (a rated power × tick; the ball's slip lowers it by under 1 %); store A is debited the jet's
    // observed work and the battery the drive's own committed work of the tick (relations; the battery's within 1 mJ plus 10 %).
    // Failure: the lane's grant opened ahead of the stores, so the jet's store handle names the lane: the jet is held to the lane's
    // 0.125 J a substep, 0.50 J for the tick, store A is debited none of it, and the battery is debited the jet's 0.50 J on top of
    // the drive's work (the drive starved of the lane it shares); or the stores permuted, so the jet draws on store B's 0.05 J a
    // substep, at most 0.20 J, and store A again pays none of it. ±0.1 J on the rated 0.90 J sits inside half the nearest 0.40 J gap;
    // store A's debit then misses the observed work by all of it. The drive's positive work (about 4 mJ) guards its lane's grant.
    [Fact]
    public void TheSubstepsPayersHoldEveryStoreAtItsHandleBeforeTheLanesGrants()
    {
        const float joules = .1f, jetWork = 9f * 12f / 120f;
        var scene = new LawScene(bench: false);
        var nozzle = scene.StaticBox(new(0f, 9f, 0f), new(.1f));
        var ball = scene.Sphere(new(1f, 9f, 0f), .1f, 1f, LawMaterial.Domino, default, default, 0f, 0f);
        scene.AirflowTarget(ball);
        var storeA = scene.EnergyStore(nozzle, 10f, 10f);
        scene.EnergyStore(scene.StaticBox(new(0f, 9f, 4f), new(.1f)), 1f, .05f);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, storeA, default, default, 0, true));
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var box = scene.Box(new(-2f, 5f, 0f), new(.1f), 10f, LawMaterial.Domino, gravity: 0f);
        var joint = scene.Prismatic(frame, box, new(new(-2f, 0f, 0f), Quaternion.Identity), ConstraintFrame.Identity, -.2f, 1.5f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, 1f, 2f, 1000f, 200f, 300f);
        scene.Consumer(frame, scene.Source(scene.StaticBox(new(0f, 5f, -4f), new(.1f)), power: 60f), SupplyConsumer.Prismatic(joint));
        var world = scene.Admit().Step(1, supplied: true).World;

        var work = Assert.Single(PhysicsGpuAbi.ReadAirflow(world)).Work.Value;
        Assert.InRange(work, jetWork - joules, jetWork + joules);
        var spentA = 10f - PhysicsGpuAbi.ReadEnergyStores(world).ToArray().Single(read => read.Id == storeA).Balance.Available;
        Assert.True(MathF.Abs(spentA - work) <= joules,
            $"store A was debited {spentA:E4} J for {work:E4} J of jet work");
        var driveWork = PhysicsGpuAbi.ReadPrismaticMotor(world, 0).TickWork;
        Assert.True(driveWork > 0f, $"guard: the drive did {driveWork:E3} J, so its lane was not granted beside the jet");
        var battery = PhysicsGpuAbi.ReadElectrical(world)[0].Debit.Value;
        Assert.True(MathF.Abs(battery - driveWork) <= 1e-3f + .1f * driveWork,
            $"the battery was debited {battery:E4} J for {driveWork:E4} J of drive work");
    }

    // The substep share folds the tick's debits through G_rem, min(grant/N, grant − debited this tick) (Multi-Domain §1, drive ledger).
    // A 1 J grant at N = 4 opens a 0.25 J share; once its first substep's payer records 0.9 J debited, the next substep's share is
    // 0.1 J (failure: a share that ignores what the tick has already debited stays at 0.25 J; ±0.05 J sits inside half the 0.15 J gap).
    // Owner exception (owner ruling, 18 December 2026, "Keep tests; C decides code"): kept on the provision because no Run reaches the
    // G_rem clause (LedgerPayers.SubstepGrant). It binds only on a lane debited more than its substep share (0.9 J against 0.25 J), and
    // L8 debits a payer at most its reserved share plus its take of the unreserved amount (DriveLedger.Charge, Pay), while
    // WorkshopPhysicsEngine.DebitAirflowReceivers adds only energy the airflow step reserved, so the grant less the debits stays at
    // least grant/N. Sub-slice C decides whether the G_rem clause is deleted; if it is, this test goes with it
    // (deferred-work.md#substep-grant-remainder).
    [Fact]
    public void TheNextSubstepsShareIsTheGrantLeftWhenItIsBelowGrantOverN()
    {
        var provision = new LedgerProvision();
        provision.BeginTick();
        provision.Grant(DriveA, 0, 1f);
        var payers = new LedgerPayers();
        provision.Open(payers, [], [], 4);
        Assert.Equal(.25f, payers.Amount[0], .05f);
        payers.Debited[0] = .9f;
        provision.Settle(payers);
        provision.Open(payers, [], [], 4);
        Assert.Equal(.1f, payers.Amount[0], .05f);
    }
}
