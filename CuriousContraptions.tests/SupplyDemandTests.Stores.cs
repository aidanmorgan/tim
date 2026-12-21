using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-SUPPLY-DEMAND G2 (spec-engine-supply-drive-demand.md): moving drives paid by a store node on law rigs (SD11, SD13,
/// SD14, SD15), the Runs that replace the store branch's built cases (deferred-work.md#store-paid-drive-branch). Every box is
/// gravity-free on a frictionless vertical prismatic to a static frame, driven toward a far coordinate so its target speed is its
/// rated speed throughout.</summary>
public sealed partial class SupplyDemandTests
{
    /// <summary>A gravity-free box of <paramref name="mass"/> kg at (<paramref name="x"/>, 5, 0) on a prismatic to
    /// <paramref name="frame"/> (at the origin of x), driven toward coordinate 10 m at <paramref name="speed"/> m/s with force cap
    /// <paramref name="effort"/> N and a 10⁶ W power term that never binds (D11). Returns the box and its joint.</summary>
    private static (GpuBodyId Box, PrismaticConstraintId Joint) Slider(LawScene scene, GpuBodyId frame, float x, float mass, float effort,
        float speed)
    {
        var box = scene.Box(new(x, 5f, 0f), new(.1f), mass, LawMaterial.Domino, gravity: 0f);
        var joint = scene.Prismatic(frame, box, new(new(x, 0f, 0f), Quaternion.Identity), ConstraintFrame.Identity, -.2f, 10f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, 10f, speed, 1000f, effort, 1e6f);
        return (box, joint);
    }

    // SD15 (SD1's full payment; carried from RowDebitTests.AStorePaidDrivesDebitIsItsStoresAndEqualsItsCharge). A moving drive (20 N,
    // 1 m/s) on a 10 kg box paid by a 10 J store node: by 0.5 s the box has reached its 1 m/s, and the store has fallen by the drive's
    // committed work, ½ × 10 kg × (1 m/s)² = 5.0 J ± 0.1 J, and by the work the drive's motor read committed, within the same 0.1 J
    // (defects: no debit, a 0 J fall; a debit of the reserved shares, the want 20 N·h × 1 m/s each substep, about 10 J).
    [Fact]
    public void AMovingStoreDrivesStoreFallsByItsCommittedWork()
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var (_, joint) = Slider(scene, frame, 0f, 10f, 20f, 1f);
        var holder = scene.StaticBox(new(3f, 5f, 0f), new(.1f));
        scene.ConsumerFedBy(frame, scene.StoreNode(holder, scene.EnergyStore(holder, 10f, 10f)), SupplyConsumer.Prismatic(joint));
        var world = scene.Admit();
        var work = 0f;
        var end = world.Step(60, (_, state) => work += PhysicsGpuAbi.ReadPrismaticMotor(state.World, 0).TickWork, supplied: true);
        var fallen = 10f - PhysicsGpuAbi.ReadEnergyStores(end.World).Single().Energy.Value;
        Assert.InRange(fallen, 4.9f, 5.1f);
        Assert.InRange(fallen - work, -.1f, .1f);
    }

    // SD13 (carried from DriveLedgerResolutionTests.DrivesOnOneStoreSplitItsBalanceByDemand, scarce row). Two drives, 100 N and 50 N,
    // both toward 1 m/s on 1 kg boxes, share a full 0.03 J store node, short of either's want (100 N·h × 1 m/s = 0.21 J) from the first
    // substep, so the balance splits by demand, their rated powers 100.01 W and 50.005 W. When the store is spent (it fails the payable
    // test, within a 1 s guard) the boxes' speeds stand 2.0 : 1 ± 10 % (defect: an equal split, 1 : 1).
    [Fact]
    public void TwoStoreDrivesSplitAScarceStoreByDemand()
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var (strong, first) = Slider(scene, frame, -1f, 1f, 100f, 1f);
        var (weak, second) = Slider(scene, frame, 1f, 1f, 50f, 1f);
        var holder = scene.StaticBox(new(3f, 5f, 0f), new(.1f));
        scene.ConsumerFedBy(frame, scene.StoreNode(holder, scene.EnergyStore(holder, .03f, .03f)), SupplyConsumer.Prismatic(first),
            SupplyConsumer.Prismatic(second));
        var world = scene.Admit();
        float? ratio = null;
        world.Step(120, (_, state) =>
        {
            if (ratio is not null || StorePayable.Payable(PhysicsGpuAbi.ReadEnergyStores(state.World).Single().Balance.Available, .03f)) return;
            ratio = state[strong].Velocity.Y / state[weak].Velocity.Y;
        }, supplied: true);
        Assert.True(ratio is not null, "the 0.03 J store was never spent within 1 s");
        Assert.InRange(ratio.Value, 1.8f, 2.2f);
    }

    /// <summary>SD11's rig: a 10 kg box driven at 100 N toward 2 m/s, its consumer fed through a contact node (held closed) by a 48 W
    /// source (a 0.4 J tick grant, G_sub = 0.1 J) and by a store node holding <paramref name="store"/> J of 10 J; when
    /// <paramref name="sharer"/>, a second such box paid by the store node alone, declared before the first when
    /// <paramref name="sharerFirst"/>. Returns each box's speed after one tick, the mixed box first.</summary>
    private static float[] LaneAndStore(float store, bool lane, bool sharer, bool sharerFirst)
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var holder = scene.StaticBox(new(3f, 5f, 0f), new(.1f));
        var node = scene.StoreNode(holder, scene.EnergyStore(holder, 10f, store));
        GpuBodyId? shared = null;
        void Sharer()
        {
            var (box, joint) = Slider(scene, frame, 1f, 10f, 100f, 2f);
            scene.ConsumerFedBy(holder, node, SupplyConsumer.Prismatic(joint));
            shared = box;
        }
        if (sharer && sharerFirst) Sharer();
        var (mixed, drive) = Slider(scene, frame, -1f, 10f, 100f, 2f);
        if (sharer && !sharerFirst) Sharer();
        var suppliers = lane ? new[] { node, scene.NodeOf(scene.Source(scene.StaticBox(new(-3f, 5f, 0f), new(.1f)), power: 48f)) } : [node];
        var contact = scene.Contact(frame, suppliers);
        scene.ConsumerFedBy(frame, contact, SupplyConsumer.Prismatic(drive));
        var world = scene.Admit();
        var end = world.Step(1, hold: HeldControls.None with { Contacts = new Dictionary<SupplyNodeId, bool> { [contact] = true } });
        return shared is { } other ? [end[mixed].Velocity.Y, end[other].Velocity.Y] : [end[mixed].Velocity.Y];
    }

    // SD11 (carried from RowDebitTests.ARowsPayersAreOneSetOfGrantsAndStoresResolvedTogether). A drive's payers are one set, its lane
    // and its store together, through LawWorld.Step's first tick (four substeps):
    // - the lane alone (the store empty, so its node is unpowered): each substep's cap is G_sub ÷ (2 m/s + ε_v) = 0.05 N·s, so the
    //   10 kg box gains 0.0200 m/s (failure: the empty store paying, or the lane not counted);
    // - the store alone, ample: the effort cap binds, 100 N × h each substep, 0.0833 m/s (failure: no store payer, 0 m/s);
    // - lane and an 0.80 J store shared with a store-only drive: the wants on the store, 100 N·h × 2.0001 m/s less the lane's 0.1 J
    //   (0.317 J) and the whole 0.417 J, sum 0.733 J, stay covered through the tick, so both boxes gain the effort-capped 0.0833 m/s
    //   ± 1 % in both declaration orders (failures: a want ignoring the lane makes the sum 0.833 J, so the store is short and split by
    //   demand and the store-only box gains about 0.078 m/s; a split by declaration order starves one row).
    [Fact]
    public void ADriveOnALaneAndAStoreSpendsThemAsOnePayerSet()
    {
        const float laneOnly = .02f, capped = 100f / 480f * 4f / 10f;
        Assert.InRange(LaneAndStore(0f, lane: true, sharer: false, sharerFirst: false)[0], .99f * laneOnly, 1.01f * laneOnly);
        Assert.InRange(LaneAndStore(10f, lane: false, sharer: false, sharerFirst: false)[0], .99f * capped, 1.01f * capped);
        foreach (var sharerFirst in new[] { false, true })
            Assert.All(LaneAndStore(.8f, lane: true, sharer: true, sharerFirst), speed => Assert.InRange(speed, .99f * capped, 1.01f * capped));
    }

    // SD14 (D3; carried from DriveLedgerResolutionTests.AFiniteWorkReleaseReservesItsFullShotBeforeTheStoresDrives). A launcher (a
    // 0.5 kg, 0.25 m box seated in a region of radius and half-length 0.3 m, release target 6 m/s) and a store-node drive share a full
    // 1 J store; the drive, on a gravity-free 1 kg wheel (20 N·m cap, rated 10 rad/s), is held at 0 rad/s, which reserves nothing,
    // until the request tick, when it is commanded to 10 rad/s in the same tick inputs as the release request. The release is admitted
    // at the head of the tick's first substep and reserves its full shot, the whole balance, before the drive's row is resolved: the
    // request reads Fired and the box leaves at the full shot's speed, 1 J ÷ (6 m/s + ε_v) ÷ 0.5 kg = 0.333 m/s ± 1 % (defect: the
    // drive spending the charge first, so the store is no longer full and the request reads Uncharged, the box at rest). Control, the
    // request withheld: the commanded drive turns its wheel (above 1 rad/s by the end of the tick), so the drive was live.
    [Fact]
    public void ALaunchersFullShotPrecedesAMovingStoreDrive()
    {
        const int request = 121;
        (FiniteWorkActuatorRead Actuator, float Speed, float Spin) Run(bool requested)
        {
            var scene = new LawScene(bench: false);
            var carrier = scene.StaticBox(new(0f, 3f, 0f), new(.1f), colliderOffset: new(0f, -2f, 0f));
            var box = scene.Box(new(0f, 3f, 0f), new(.125f), .5f, new(0f, 0f, 0f, 0f), gravity: 0f);
            var store = scene.EnergyStore(carrier, 1f, 1f);
            var actuator = scene.FiniteWork(carrier, box, 1f, 1f, regionRadius: .3f, halfLength: .3f, minimumWidth: .2f, maximumWidth: .3f,
                containmentAllowance: .002f, maximumRelativeSpeed: 8f, sharedStore: store, targetSpeed: 6f);
            var anchor = scene.StaticBox(new(4f, 8f, 0f), new(.1f));
            var wheel = scene.Box(new(4f, 8f, 0f), new(.1f), 1f, LawMaterial.Domino, gravity: 0f);
            var hinge = scene.Revolute(anchor, wheel, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
                travel: RevoluteTravel.Continuous);
            scene.RevoluteDrive(hinge, 0f, 20f, 10f);
            scene.ConsumerFedBy(anchor, scene.StoreNode(carrier, store), SupplyConsumer.Revolute(hinge));
            var world = scene.Admit();
            var end = world.Step(request, supplied: true, edit: (tick, _, inputs) =>
            {
                if (tick < request) return inputs;
                var commanded = inputs with { DriveTarget = [10f] };
                return requested ? Requesting(commanded, actuator, carrier) : commanded;
            });
            return (PhysicsGpuAbi.ReadFiniteWorkActuators(end.World).Single(), end[box].Velocity.Y, end[wheel].Angular.Z);
        }
        var shot = Run(requested: true);
        Assert.Equal(FiniteWorkRequestResult.Fired, shot.Actuator.LastResult);
        const float full = 1f / 6f / .5f; // ε_v moves it by 2 × 10⁻⁵, far inside the 1 %
        Assert.InRange(shot.Speed, .99f * full, 1.01f * full);
        var control = Run(requested: false);
        Assert.True(control.Spin > 1f, $"control: the commanded wheel turned at {control.Spin} rad/s");
    }
}
