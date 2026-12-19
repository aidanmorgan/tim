using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The drive ledger's per-substep payers (<see cref="LedgerProvision"/>; Multi-Domain §1, drive ledger): every store at its
/// store handle ahead of the lanes' grant payers, on a Run. The substep shares G_sub = grant/N a Run produces are proved by
/// <c>DriveRequestSplitTests</c> and <c>DriveLedgerGrantTests</c>.</summary>
public sealed class LedgerProvisionTests
{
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
}
