using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-SUPPLY-DEMAND G2 (spec-engine-supply-drive-demand.md): the holding drive on a store node (SD4), a source's grant
/// counted only while its own store is payable (SD7), and a sleeping held load woken when its store stops paying (W1, W2), each on the
/// engine stepping a law rig at 120 Hz.</summary>
public sealed partial class SupplyDemandTests
{
    /// <summary>The Joint Rest Error bound (Physics Core §7): a held load moving more has visibly slipped.</summary>
    private const float RestError = .0005f;
    /// <summary>Free fall from rest for 0.5 s at 9.81 m/s²: ½ g t² = 1.226 m.</summary>
    private const float FreeFall = .5f * 9.81f * .25f;

    /// <summary>The story's holding rig (supply-demand-holding-drive): a 1 kg load (0.2 m box, gravity) on a vertical prismatic to a
    /// static frame at <paramref name="at"/> with 1.5 m of free travel below it, held at its start by a supplied position drive (target
    /// coordinate 0, so its target speed is 0; force cap 20 N; a 10⁶ W power term that never binds). The caller feeds its consumer.</summary>
    private static (LawScene Scene, GpuBodyId Frame, GpuBodyId Load, PrismaticConstraintId Joint) HoldingRig(Vector3 at)
    {
        var scene = new LawScene(bench: false);
        var (frame, load, joint) = Holding(scene, at);
        return (scene, frame, load, joint);
    }

    /// <summary><see cref="HoldingRig"/>'s frame, load, prismatic and drive added to <paramref name="scene"/>.</summary>
    private static (GpuBodyId Frame, GpuBodyId Load, PrismaticConstraintId Joint) Holding(LawScene scene, Vector3 at)
    {
        var frame = scene.StaticBox(at, new(.1f));
        var load = scene.Box(at, new(.1f), 1f, LawMaterial.Domino);
        var joint = scene.Prismatic(frame, load, ConstraintFrame.Identity, ConstraintFrame.Identity, -1.5f, .1f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, 0f, 1f, 10f, 20f, 1e6f);
        return (frame, load, joint);
    }

    /// <summary>The holding rig paid by a store node naming a store of <paramref name="capacity"/> J holding <paramref name="initial"/> J.</summary>
    private static (LawWorld World, GpuBodyId Load) StoreHeld(float capacity, float initial)
    {
        var (scene, frame, load, joint) = HoldingRig(new(0f, 5f, 0f));
        var holder = scene.StaticBox(new(3f, 5f, 0f), new(.1f));
        scene.ConsumerFedBy(frame, scene.StoreNode(holder, scene.EnergyStore(holder, capacity, initial)), SupplyConsumer.Prismatic(joint));
        return (scene.Admit(), load);
    }

    /// <summary>Steps <paramref name="world"/> <paramref name="ticks"/> ticks: how far (m) <paramref name="load"/> has fallen below its
    /// admitted height at the end, and the largest distance from its start on any tick.</summary>
    private static (float Fallen, float Drift) Held(LawWorld world, GpuBodyId load, int ticks)
    {
        var start = world.Initial(load).Position;
        var drift = 0f;
        var end = world.Step(ticks, (_, state) => drift = MathF.Max(drift, Vector3.Distance(start, state[load].Position)), supplied: true);
        return (start.Y - end[load].Position.Y, drift);
    }

    // SD4 (D1; supply-demand-holding-drive). A holding drive on a store node has a row only while its store delivers:
    // - the 1 J store full holds the 1 kg load within the 0.5 mm Joint Rest Error bound for 2 s, and the store keeps exactly 1 J on
    //   every tick (failure: a holding drive draining its store by its residual-level charges, about 2 µJ a substep, which moves the
    //   1 J balance by more than its 60 nJ ulp on the first debited substep);
    // - at 0 J and at 2⁻²⁰ J (under the 2⁻¹⁸ J minimum payable work of a 1 J store) the drive has no row and the load falls freely,
    //   1.226 m in 0.5 s within 2 % (failure: a load held on an empty or dust-only store, which moves under 0.5 mm);
    // - inert stores, capacity 0 and a full 2⁻¹³² J, give no row and the load falls the same; full stores of capacity 2⁻²⁰ J and
    //   2⁻¹³¹ J, not inert, give the row and hold it within 0.5 mm for 0.5 s (failures: a zero-capacity or rounding-inert store paying,
    //   or a small store refused service, which drops the load 1.2 m).
    [Fact]
    public void AHoldingDriveHasARowOnlyWhileItsStoreDelivers()
    {
        var (full, load) = StoreHeld(1f, 1f);
        var authored = PhysicsGpuAbi.ReadEnergyStores(full.Admitted).Single().Balance;
        var start = full.Initial(load).Position;
        full.Step(240, (tick, state) =>
        {
            var balance = PhysicsGpuAbi.ReadEnergyStores(state.World).Single().Balance;
            var drift = Vector3.Distance(start, state[load].Position);
            Assert.True(balance == authored && drift <= RestError, $"tick {tick}: store {balance} from {authored}, load moved {drift} m");
        }, supplied: true);

        foreach (var (capacity, initial) in new[] { (1f, 0f), (1f, MathF.ScaleB(1f, -20)), (0f, 0f), (MathF.ScaleB(1f, -132), MathF.ScaleB(1f, -132)) })
        {
            var (world, dropped) = StoreHeld(capacity, initial);
            var fallen = Held(world, dropped, 60).Fallen;
            Assert.True(MathF.Abs(fallen - FreeFall) <= .02f * FreeFall, $"store {initial} of {capacity} J: the load fell {fallen} m in 0.5 s");
        }
        foreach (var capacity in new[] { MathF.ScaleB(1f, -20), MathF.ScaleB(1f, -131) })
        {
            var (world, held) = StoreHeld(capacity, capacity);
            var drift = Held(world, held, 60).Drift;
            Assert.True(drift <= RestError, $"a full store of {capacity} J: the load moved {drift} m");
        }
    }

    // SD4, two stores (D1: a drive's store payer is its own route's store). Two holding rigs, each on its own store node: one store
    // full (1 J), one empty, declared in both orders so the full store is the world's first store or its second. The load on the full
    // store stays within the 0.5 mm Joint Rest Error bound for 0.5 s and the load on the empty store falls 1.226 m within 2 %
    // (failure: a drive paid from another drive's store, which holds the wrong load or drops both).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachHoldingDriveIsPaidByItsOwnStoreNodesStore(bool fullFirst)
    {
        var scene = new LawScene(bench: false);
        var holder = scene.StaticBox(new(0f, 8f, 0f), new(.1f));
        var stores = fullFirst
            ? new[] { scene.EnergyStore(holder, 1f, 1f), scene.EnergyStore(holder, 1f, 0f) }
            : new[] { scene.EnergyStore(holder, 1f, 0f), scene.EnergyStore(holder, 1f, 1f) };
        var (fullStore, emptyStore) = fullFirst ? (stores[0], stores[1]) : (stores[1], stores[0]);
        var (heldFrame, held, heldJoint) = Holding(scene, new(-2f, 5f, 0f));
        var (droppedFrame, dropped, droppedJoint) = Holding(scene, new(2f, 5f, 0f));
        scene.ConsumerFedBy(heldFrame, scene.StoreNode(holder, fullStore), SupplyConsumer.Prismatic(heldJoint));
        scene.ConsumerFedBy(droppedFrame, scene.StoreNode(holder, emptyStore), SupplyConsumer.Prismatic(droppedJoint));
        var world = scene.Admit();
        var start = (world.Initial(held).Position, world.Initial(dropped).Position);
        var drift = 0f;
        var end = world.Step(60, (_, state) => drift = MathF.Max(drift, Vector3.Distance(start.Item1, state[held].Position)), supplied: true);
        var fallen = start.Item2.Y - end[dropped].Position.Y;
        Assert.True(drift <= RestError, $"full store {(fullFirst ? "first" : "second")}: its load moved {drift} m");
        Assert.True(MathF.Abs(fallen - FreeFall) <= .02f * FreeFall, $"full store {(fullFirst ? "first" : "second")}: the empty store's load fell {fallen} m");
    }

    /// <summary>The release input a run control composes for one request of <paramref name="actuator"/>.</summary>
    private static PhysicsTickInputs Requesting(PhysicsTickInputs inputs, FiniteWorkActuatorId actuator, GpuBodyId frame) => inputs with
    {
        PhysicalRequests = [new(PhysicalRequestTarget.ForActuator(actuator), PhysicalRequestOperation.Release,
            new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0f),
                new(new(1), frame, new(1), new(0, 0f), new(0f), ActivationCauseKind.Physical)))],
    };

    // SD4, shared store (D3). The holding drive and ENGINE-ROW-KERNEL's launcher (a 0.5 kg, 0.25 m box seated in a region of radius
    // and half-length 0.3 m, release target 6 m/s) share one full 1 J store. After 10 s of holding (4800 substeps) the store still holds
    // exactly 1 J on every tick and the load has stayed within 0.5 mm, and a request then reads Fired (failure: residual-level charges
    // debited, about 2 µJ a substep while the load's island is awake, which moves the 1 J balance on the first debited substep and, kept
    // up, empties the launcher's full-charge margin, 2⁻¹⁸ J ≈ 3.8 µJ, within a few substeps, so the launcher reads Uncharged).
    [Fact]
    public void AHoldingDriveNeverDrainsALauncherStoreItShares()
    {
        var (scene, frame, load, joint) = HoldingRig(new(-3f, 5f, 0f));
        var carrier = scene.StaticBox(new(0f, 3f, 0f), new(.1f), colliderOffset: new(0f, -2f, 0f));
        var box = scene.Box(new(0f, 3f, 0f), new(.125f), .5f, new(0f, 0f, 0f, 0f), gravity: 0f);
        var store = scene.EnergyStore(carrier, 1f, 1f);
        var actuator = scene.FiniteWork(carrier, box, 1f, 1f, regionRadius: .3f, halfLength: .3f, minimumWidth: .2f, maximumWidth: .3f,
            containmentAllowance: .002f, maximumRelativeSpeed: 8f, sharedStore: store, targetSpeed: 6f);
        scene.ConsumerFedBy(frame, scene.StoreNode(carrier, store), SupplyConsumer.Prismatic(joint));
        var world = scene.Admit();
        const int holding = 1200;
        var start = world.Initial(load).Position;
        var drift = 0f;
        var end = world.Step(holding + 1, (tick, state) =>
        {
            if (tick > holding) return;
            drift = MathF.Max(drift, Vector3.Distance(start, state[load].Position));
            var energy = PhysicsGpuAbi.ReadEnergyStores(state.World).Single().Energy.Value;
            Assert.True(energy == 1f, $"tick {tick}: the shared store holds {energy} J");
        }, supplied: true, edit: (tick, _, inputs) => tick == holding + 1 ? Requesting(inputs, actuator, carrier) : inputs);
        Assert.True(drift <= RestError, $"the load moved {drift} m while held");
        Assert.Equal(FiniteWorkRequestResult.Fired, PhysicsGpuAbi.ReadFiniteWorkActuators(end.World).Single().LastResult);
    }

    // SD7 (D4: a Store source's grant counts only while its own store is payable). The holding rig fed instead by a 120 W source (a
    // 1 J tick grant) drawing on its own 1 J store: holding 2⁻²⁰ J, under its minimum payable work, the drive has no row and the load
    // falls 1.226 m in 0.5 s within 2 % (failure: a source's rating outliving its empty store, so the load hangs on dust); holding 1 J
    // the load stays within the 0.5 mm Joint Rest Error bound for 2 s (failure: the source refused while payable, which drops it).
    [Fact]
    public void ASourcesGrantCountsOnlyWhileItsOwnStoreIsPayable()
    {
        static (LawWorld, GpuBodyId) Rig(float fraction)
        {
            var (scene, frame, load, joint) = HoldingRig(new(0f, 5f, 0f));
            var source = scene.LimitedSource(scene.StaticBox(new(3f, 5f, 0f), new(.1f)), 1f, 120f, fraction);
            scene.Consumer(frame, source, SupplyConsumer.Prismatic(joint));
            return (scene.Admit(), load);
        }
        var (dust, dropped) = Rig(MathF.ScaleB(1f, -20));
        var fallen = Held(dust, dropped, 60).Fallen;
        Assert.True(MathF.Abs(fallen - FreeFall) <= .02f * FreeFall, $"on a dust source the load fell {fallen} m in 0.5 s");
        var (full, held) = Rig(1f);
        var drift = Held(full, held, 240).Drift;
        Assert.True(drift <= RestError, $"on a 1 J source the load moved {drift} m in 2 s");
    }

    /// <summary>What <see cref="SpentUnderASleepingLoad"/> saw: whether the load was asleep on the tick before the spender started,
    /// the first tick it ran, the first committed tick its store failed the payable test, how far (m) the load had fallen 0.25 s after
    /// that, and at the end of the Run whether the load was asleep and how far it had fallen.</summary>
    private sealed record SleepingSpend(bool AsleepAtStart, int? Started, int? Empty, float Fallen, bool EndAsleep, float EndFallen);

    /// <summary>A held load asleep on a store node shared with another consumer that spends the store once switched on (W1, W2): the
    /// holding rig paid by a full 1 J store node, <paramref name="spender"/> adding the other consumer to the scene and returning the
    /// edit that switches it on. Steps until the load has slept, switches the spender on from the next tick when <paramref name="on"/>
    /// (otherwise never: the control), and steps to 3 s.</summary>
    private static SleepingSpend SpentUnderASleepingLoad(
        Func<LawScene, GpuBodyId, EnergyStoreId, SupplyNodeId, Func<PhysicsTickInputs, PhysicsTickInputs>> spender, bool on)
    {
        var (scene, frame, load, joint) = HoldingRig(new(-4f, 5f, 0f));
        var holder = scene.StaticBox(new(0f, 8f, 0f), new(.1f));
        var store = scene.EnergyStore(holder, 1f, 1f);
        var node = scene.StoreNode(holder, store);
        scene.ConsumerFedBy(frame, node, SupplyConsumer.Prismatic(joint));
        var switchOn = spender(scene, holder, store, node);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        int? started = null, empty = null;
        var (asleepAtStart, rest, fallen) = (false, 0f, float.NaN);
        var end = world.Step(3 * tps, (tick, state) =>
        {
            if (started is null && state.Asleep(load)) (started, asleepAtStart, rest) = (tick + 1, true, state[load].Position.Y);
            var read = PhysicsGpuAbi.ReadEnergyStores(state.World).Single();
            if (empty is null && !StorePayable.Payable(read.Balance.Available, 1f)) empty = tick;
            if (empty is { } at && tick == at + tps / 4) fallen = rest - state[load].Position.Y;
        }, supplied: true, edit: (tick, _, inputs) => on && started is { } from && tick >= from ? switchOn(inputs) : inputs);
        return new(asleepAtStart, started, empty, fallen, end.Asleep(load), rest - end[load].Position.Y);
    }

    // W1 (D10; the row rule's payable count, ENGINE-ISLANDS-SLEEP D8). The held load sleeps on its store node; a second island on the
    // same store, a gravity-free 1 kg wheel on a continuous revolute whose drive (20 N·m cap, rated 40 rad/s) is held at 0 rad/s until
    // then, is commanded to 40 rad/s once the load is asleep and spends the 1 J store at L4. No jet, kick or launcher draws on the store,
    // so nothing reserves it before L4: the holding row changes only when its store payer fails the payable test, at the next substep's
    // start (the row watch's payable count) and from the next tick (its node unpowered, so the drive has no row). The load, asleep when
    // the wheel starts, wakes and has fallen more than 0.2 m 0.25 s after the store first reads unpayable (free fall gives 0.31 m;
    // failure: a load frozen in the air on a sleeping drive whose store another island emptied, which falls 0). Control: the wheel never
    // commanded, the store stays full and the load stays asleep and unmoved to 3 s.
    [Fact]
    public void ASleepingHeldLoadWakesWhenItsStoreNodeFailsThePayableTest()
    {
        static Func<PhysicsTickInputs, PhysicsTickInputs> Wheel(LawScene scene, GpuBodyId holder, EnergyStoreId store, SupplyNodeId node)
        {
            var wheel = scene.Box(new(4f, 8f, 0f), new(.1f), 1f, LawMaterial.Domino, gravity: 0f);
            var hinge = scene.Revolute(holder, wheel, new(new(4f, 0f, 0f), Quaternion.Identity), ConstraintFrame.Identity, -MathF.PI,
                MathF.PI, 0f, travel: RevoluteTravel.Continuous);
            scene.RevoluteDrive(hinge, 0f, 20f, 40f);
            scene.ConsumerFedBy(holder, node, SupplyConsumer.Revolute(hinge));
            return inputs => inputs with { DriveTarget = [40f] };
        }
        var run = SpentUnderASleepingLoad(Wheel, on: true);
        Assert.True(run.AsleepAtStart, $"precondition: the load slept before the wheel started (started {run.Started})");
        Assert.True(run.Empty is not null && run.Empty >= run.Started, $"the wheel never emptied the store (empty {run.Empty}, started {run.Started})");
        Assert.True(run.Fallen > .2f, $"the load fell {run.Fallen} m in the 0.25 s after its store emptied on tick {run.Empty}");

        var control = SpentUnderASleepingLoad(Wheel, on: false);
        Assert.True(control.AsleepAtStart && control.Empty is null && control.EndAsleep && control.EndFallen == 0f,
            $"control: asleep {control.AsleepAtStart}/{control.EndAsleep}, store empty on {control.Empty}, fell {control.EndFallen} m");
    }

    // W2 (D10). The held load sleeps on its store node; a store-fed jet on the same store (9 N at 12 m/s, rated 108 W, so 0.225 J a
    // substep), switched on during Run once the load is asleep, blows a gravity-free 1 kg sphere 1 m along its axis on another island.
    // The jet's allocation is reserved on the store before L4, ahead of the holding row, and is exactly the energy L8 debits for it
    // (its receiver work, run log E12), so a reservation that leaves the store under its payable test is spent in the same substep and
    // the next substep's row watch sees the payer fail (its payable count), the one wake for every spender: the load, asleep when the
    // jet starts, wakes and has fallen more than 0.2 m 0.25 s after the store first reads unpayable (failure: a sleeping load left
    // hanging by a drive whose store the reservations before L4 took, which falls 0). Control: the jet left off, the store stays full
    // and the load stays asleep and unmoved to 3 s.
    [Fact]
    public void ASleepingHeldLoadWakesWhenAJetReservesItsStoresBalance()
    {
        static Func<PhysicsTickInputs, PhysicsTickInputs> Jet(LawScene scene, GpuBodyId holder, EnergyStoreId store, SupplyNodeId node)
        {
            var target = scene.Sphere(new(1f, 8f, 0f), .1f, 1f, LawMaterial.Domino, default, default, 0f, 0f);
            scene.Airflow(holder, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), 9f, 12f, enabled: false);
            scene.AirflowTarget(target);
            return inputs => inputs with { AirflowEnabled = [true] };
        }
        var run = SpentUnderASleepingLoad(Jet, on: true);
        Assert.True(run.AsleepAtStart, $"precondition: the load slept before the jet started (started {run.Started})");
        Assert.True(run.Empty is not null && run.Empty >= run.Started, $"the jet never emptied the store (empty {run.Empty}, started {run.Started})");
        Assert.True(run.Fallen > .2f, $"the load fell {run.Fallen} m in the 0.25 s after its store emptied on tick {run.Empty}");

        var control = SpentUnderASleepingLoad(Jet, on: false);
        Assert.True(control.AsleepAtStart && control.Empty is null && control.EndAsleep && control.EndFallen == 0f,
            $"control: asleep {control.AsleepAtStart}/{control.EndAsleep}, store empty on {control.Empty}, fell {control.EndFallen} m");
    }
}
