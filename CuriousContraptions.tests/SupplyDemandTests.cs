using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>
/// ENGINE-SUPPLY-DEMAND G1 (spec-engine-supply-drive-demand.md): the source payment kind (D4), the store supply node and its route
/// refusals (D1, D2) and the undefined-payment refusals (U1), each through production code: the bundle decoder, the wire codec, the
/// world ABI read, the supply compiler's route check, the device's tick composition and the engine stepping a law rig.
/// </summary>
public sealed class SupplyDemandTests
{
    private static readonly RuntimeSessionId Session = new(0x5150_0001UL, 0x5150_0002UL);

    // U1. A payment kind outside the closed set, and an Unlimited source carrying a store, are refused at every boundary that admits
    // one (failure: an unknown kind read as some default payment, or an Unlimited source given a balance it then never spends):
    // - the bundle decoder refuses an unknown payment discriminator and an Unlimited payment naming store parameters; control, the
    //   Battery's payment rewritten as Unlimited without its store parameters decodes as Unlimited over the same power and enable;
    // - the source rule refuses an Unlimited source with a capacity or an initial fraction, and an undefined kind; control, an
    //   Unlimited source with neither, and a Store source with both;
    // - the world ABI read refuses an undefined payment word and an Unlimited word on a row that holds a 1000 J store; control, an
    //   admitted Unlimited source reads back Unlimited, capacity 0, always charged;
    // - the wire codec refuses an undefined payment byte; control, the Unlimited read decodes as Unlimited.
    [Fact]
    public void AnUndefinedPaymentKindOrAnUnlimitedSourceWithAStoreIsRefused()
    {
        var json = BundleSchema.WriteEntries([TestBundle.Entry(new PartId("battery"))]);
        string WithPayment(Action<JsonObject> change)
        {
            var root = JsonNode.Parse(json)!;
            var nodes = root["Elements"]![0]!["Electrical"]!["SupplyGraph"]!["Nodes"]!.AsArray();
            change(nodes.Single(node => (string?)node!["Capability"] == "Source")!["Payment"]!.AsObject());
            return root.ToJsonString();
        }
        Assert.Throws<JsonException>(() => BundleSchema.Read(WithPayment(payment => payment["Payment"] = "Shaft")));
        Assert.Throws<JsonException>(() => BundleSchema.Read(WithPayment(payment => payment["Payment"] = "Unlimited")));
        var unlimited = BundleSchema.Read(WithPayment(payment =>
        {
            payment["Payment"] = "Unlimited";
            payment.Remove("Capacity");
            payment.Remove("InitialCharge");
        })).Elements[0].Electrical!.SupplyGraph.Nodes.OfType<SupplySourceDescriptor>().Single().Payment;
        var authored = TestBundle.Entry(new PartId("battery")).Electrical!.SupplyGraph.Nodes.OfType<SupplySourceDescriptor>().Single().Payment;
        Assert.Equal(new SupplySourceUnlimitedDescriptor(authored.PowerLimit, authored.Enable), unlimited);

        Assert.Throws<ArgumentException>(() =>
            ElectricalSourceDeclaration.ValidateSource(ElectricalSourcePayment.Unlimited, new(1f), new(10f), 0f, ElectricalEnable.Enabled));
        Assert.Throws<ArgumentException>(() =>
            ElectricalSourceDeclaration.ValidateSource(ElectricalSourcePayment.Unlimited, new(0f), new(10f), .5f, ElectricalEnable.Enabled));
        Assert.Throws<ArgumentException>(() =>
            ElectricalSourceDeclaration.ValidateSource((ElectricalSourcePayment)2, new(0f), new(10f), 0f, ElectricalEnable.Enabled));
        ElectricalSourceDeclaration.ValidateSource(ElectricalSourcePayment.Unlimited, new(0f), new(10f), 0f, ElectricalEnable.Enabled);
        ElectricalSourceDeclaration.ValidateSource(ElectricalSourcePayment.Store, new(1f), new(10f), .5f, ElectricalEnable.Enabled);

        var stored = new LawScene(bench: false);
        var source = stored.Source(stored.StaticBox(Vector3.Zero, new(.1f)), capacity: 1000f);
        var world = stored.Admit();
        byte[] WithWord(uint word)
        {
            var bytes = (byte[])world.Admitted.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(world.Scene.Layout.GetElectricalSourceOffset(source.Id) +
                PhysicsGpuAbi.ElectricalSourcePaymentOffset), word);
            return bytes;
        }
        Assert.Equal(ElectricalSourcePayment.Store, PhysicsGpuAbi.ReadElectrical(WithWord((uint)ElectricalSourcePayment.Store))[0].Payment);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadElectrical(WithWord(2)));
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadElectrical(WithWord((uint)ElectricalSourcePayment.Unlimited)));
        var endless = new LawScene(bench: false);
        endless.UnlimitedSource(endless.StaticBox(Vector3.Zero, new(.1f)), 50f);
        var read = PhysicsGpuAbi.ReadElectrical(endless.Admit().Admitted)[0];
        Assert.Equal((ElectricalSourcePayment.Unlimited, 0f, true), (read.Payment, read.Capacity.Value, read.Charged));

        // Both rows disabled, so neither is available and the two encodings differ in the payment byte alone.
        byte[] Encoded(ElectricalSourcePayment payment) => WorkshopWireFlatBuffers.EncodeResponse(ReadResponse(
            new(new(1), new(41), new(0f, 0f), new(0f), ElectricalEnable.Disabled, 0, new(0f), payment)));
        var storeBytes = Encoded(ElectricalSourcePayment.Store);
        var endlessBytes = Encoded(ElectricalSourcePayment.Unlimited);
        Assert.Equal(ElectricalSourcePayment.Unlimited, WorkshopWireFlatBuffers.DecodeResponse(endlessBytes).Read.Electrical[0].Payment);
        var at = Assert.Single(Enumerable.Range(0, storeBytes.Length), index => storeBytes[index] != endlessBytes[index]);
        storeBytes[at] = 2;
        Assert.Equal(WireFaultReason.OutOfRange,
            Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(storeBytes)).Reason);
    }

    /// <summary>A read response carrying one electrical source row, as the device publishes it.</summary>
    private static WorkshopResponse ReadResponse(ElectricalSourceRead source)
    {
        var master = new ClockGeneration(5);
        var stamp = new WorkshopClockStamp(WorkshopClockDomain.SimulationMonotonic, master, new(100), new(0));
        var body = new CanonicalBody(new(41), 2, 0, default, new(.125f, .25f, 0f), default);
        var bodies = new PhysicsBodyReadSet([new(body, CanonicalRotation.Identity, default, default)]);
        var read = new WorkshopRead(new(2), default, default, bodies, Revision: new(4), Capture: stamp,
            Electrical: new PhysicsElectricalRead([source]));
        return new(default, WorkshopResponseKind.Read, new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            WorkshopSimulationPhase.Running, read, Session, Publication: new(17), Cadence: new(3), MasterGeneration: master, Projection: new(5));
    }

    // R1 (D2), through the one route check the editor and the compiler both run (WorkshopSupplyCompiler.StorageBindings): a drive
    // that can reach two store nodes is refused as doubly supplied (failure: two stores paying one drive, which D1 gives one store
    // payer), and a store node that reaches a storage or a continuous-work consumer is refused as a store-route target (failure: a
    // store refilling a store, or funding airflow, outside its one reservation order). Controls: one store node reaching the drive is
    // admitted, and a source reaching the storage is admitted as its one binding. The standing-draw target is D5's (G4).
    [Fact]
    public void AmbiguousStoresAndStoreRouteTargetsAreRefused()
    {
        var owner = new GpuBodyId(1);
        var drive = SupplyConsumer.Revolute(new(50));
        SupplyNodeDeclaration StoreNode(ulong id, ulong store) => new(new(id), owner, SupplyNodeKind.Store, Store: new(store));
        SupplyNodeDeclaration Contact(ulong id) => new(new(id), owner, SupplyNodeKind.Contact);
        SupplyNodeDeclaration Consumer(ulong id, ImmutableArray<SupplyConsumer> drives = default,
            ImmutableArray<EnergyStoreId> storages = default, ImmutableArray<AirflowSourceId> work = default) =>
            new(new(id), owner, SupplyNodeKind.Consumer, Consumers: drives, Storages: storages, ContinuousWork: work);
        static SupplyEdge PowerIn(ulong from, ulong to) => new(new(from), new(to), SupplyTerminal.PowerIn);
        static ElectricalStorageBinding[] Bindings(SupplyNodeDeclaration[] nodes, params SupplyEdge[] edges) =>
            WorkshopSupplyCompiler.StorageBindings(RuntimeTestServices.Core.Supply.CreateTopology(nodes, edges));

        EditRefusal.Is(WorkshopEditRejection.PowerInputSupplied, () => Bindings(
            [StoreNode(10, 100), StoreNode(11, 101), Contact(12), Consumer(13, [drive])], PowerIn(10, 12), PowerIn(11, 12), PowerIn(12, 13)));
        Assert.Empty(Bindings([StoreNode(10, 100), Contact(12), Consumer(13, [drive])], PowerIn(10, 12), PowerIn(12, 13)));
        EditRefusal.Is(WorkshopEditRejection.StoreRouteTarget, () => Bindings(
            [StoreNode(10, 100), Consumer(13, storages: [new(102)])], PowerIn(10, 13)));
        EditRefusal.Is(WorkshopEditRejection.StoreRouteTarget, () => Bindings(
            [StoreNode(10, 100), Consumer(13, work: [new(60)])], PowerIn(10, 13)));
        var source = new SupplyNodeDeclaration(new(10), owner, SupplyNodeKind.Source, new(70));
        Assert.Equal(new ElectricalStorageBinding(new(70), new(102), new(13)),
            Assert.Single(Bindings([source, Consumer(13, storages: [new(102)])], PowerIn(10, 13))));
    }

    // D1, through the device's tick composition (SupplyRoutes.Compose): a drive whose closed route reaches a store node has that
    // store's world slot as its store payer while the store passes the payable test at tick start, and none at dust (2⁻²⁰ J of a 1 J
    // store, under its 2⁻¹⁸ empty fraction), with no source lane either way; a route reaching a source and a store node pays with the
    // source lane and the one store together, and an open contact on that route leaves the drive with neither (failure: a store paying
    // a drive at dust, a store node read as no payer, or a payer set that keeps one kind and drops the other).
    [Fact]
    public void AStoreNodeJoinsItsDrivesPayerSetOnlyWhileItsStoreIsPayable()
    {
        static (LawWorld World, SupplyNodeId? Contact) Rig(float initial, bool withSource)
        {
            var scene = new LawScene(bench: false);
            var anchor = scene.StaticSphere(new(0f, 2f, 0f), .05f, Quaternion.Identity, LawMaterial.Bench);
            var rotor = scene.Box(new(0f, 2f, 0f), new(.2f), 5f, LawMaterial.Bench, gravity: 0f);
            scene.DeclareMassFrame(rotor, new(.1f));
            scene.Own(rotor, anchor);
            var joint = scene.Revolute(anchor, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
                travel: RevoluteTravel.Continuous);
            scene.RevoluteDrive(joint, 10f, 20f, 10f);
            var holder = scene.StaticBox(new(3f, 2f, 0f), new(.1f));
            var storeNode = scene.StoreNode(holder, scene.EnergyStore(holder, 1f, initial));
            SupplyNodeId? contact = withSource ? scene.Contact(anchor, storeNode, scene.NodeOf(scene.Source(holder))) : null;
            scene.ConsumerFedBy(anchor, contact ?? storeNode, SupplyConsumer.Revolute(joint));
            return (scene.Admit(), contact);
        }
        static PhysicsTickInputs Composed((LawWorld World, SupplyNodeId? Contact) rig, bool closed = true) =>
            rig.World.Inputs(rig.World.Admitted, rig.Contact is { } contact
                ? HeldControls.None with { Contacts = new Dictionary<SupplyNodeId, bool> { [contact] = closed } }
                : HeldControls.None);

        var payable = Composed(Rig(1f, withSource: false));
        Assert.Equal((0, 0), (payable.DriveSources[0].Length, payable.DriveStores[0]));
        var dust = Composed(Rig(MathF.ScaleB(1f, -20), withSource: false));
        Assert.Equal((0, -1), (dust.DriveSources[0].Length, dust.DriveStores[0]));
        var both = Rig(1f, withSource: true);
        var joined = Composed(both);
        Assert.Equal([0], joined.DriveSources[0]);
        Assert.Equal(0, joined.DriveStores[0]);
        var open = Composed(both, closed: false);
        Assert.Equal((0, -1), (open.DriveSources[0].Length, open.DriveStores[0]));
    }

    private const float Inertia = .1f;
    private const float TorqueCap = 20f;
    private const float Target = 10f;
    /// <summary>The bearing friction that spins an unpowered rotor down: 0.2 N·m on 0.1 kg·m², 2 rad/s².</summary>
    private const float Friction = .2f;

    private sealed record Pair(LawWorld World, GpuBodyId[] Rotors, RevoluteConstraintId[] Joints, GpuBodyId Supply)
    {
        public float Spin(byte[] world, int rotor) => LawState.Read(World.Scene, world, Rotors[rotor]).Angular.Z;
        public float Work(byte[] world) => Joints.Sum(joint =>
            PhysicsGpuAbi.ReadRevoluteState(world, Array.FindIndex(World.Scene.Revolutes.ToArray(), declared => declared.Id == joint)).Work);
        public ElectricalSourceRead Source(byte[] world)
        {
            var sources = PhysicsGpuAbi.ReadElectrical(world);
            return Enumerable.Range(0, sources.Count).Select(i => sources[i]).Single(read => read.Owner == Supply);
        }
        public bool Supplied(byte[] world, int slot) => World.Inputs(world, HeldControls.None).Supplied(slot);
    }

    /// <summary>Two rotors of 0.1 kg·m² with zero gravity, each on a continuous revolute to its own static anchor with
    /// <see cref="Friction"/>, each turned by a revolute drive (20 N·m cap, 10 rad/s target and maximum speed), each through its own
    /// consumer fed by the one source <paramref name="source"/> declares.</summary>
    private static Pair TwoRotors(Func<LawScene, GpuBodyId, ElectricalSourceDeclaration> source)
    {
        var scene = new LawScene(bench: false);
        var supply = scene.StaticBox(new(1f, 2f, 3f), new(.1f));
        var declared = source(scene, supply);
        var rotors = new GpuBodyId[2];
        var joints = new RevoluteConstraintId[2];
        for (var i = 0; i < 2; i++)
        {
            var hinge = new Vector3(2f * i, 2f, 0f);
            var anchor = scene.StaticSphere(hinge, .05f, Quaternion.Identity, LawMaterial.Bench);
            rotors[i] = scene.Box(hinge, new(.2f), 5f, LawMaterial.Bench, gravity: 0f);
            scene.DeclareMassFrame(rotors[i], new(Inertia));
            scene.Own(rotors[i], anchor);
            joints[i] = scene.Revolute(anchor, rotors[i], ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, Friction,
                travel: RevoluteTravel.Continuous);
            scene.RevoluteDrive(joints[i], Target, TorqueCap, Target);
            scene.Consumer(anchor, declared, SupplyConsumer.Revolute(joints[i]));
        }
        return new(scene.Admit(), rotors, joints, supply);
    }

    // SD6 (D4), the engine stepping both rigs at 120 Hz.
    // A 1 J, 120 W Store source shared by the two drives: both drive slots lose supply on the same tick, within a 2 s guard, and stay
    // unsupplied; from the next tick the source is debited exactly 0 and its balance does not move, and the rotors, spun up first
    // (guard: above 1 rad/s), spin down under their bearing friction to under 0.1 rad/s by 2 s after the loss (failures: one drive kept
    // on a grant its source cannot pay, a drained source still debited, or a drive still pushing an unpaid rotor, which keeps or
    // gains speed against the 2 rad/s² friction deceleration; 0.1 rad/s is under a twentieth of the rotors' ≈3 rad/s at the loss).
    // A 500 W Unlimited source in its place keeps both drives supplied and both rotors at speed, at least 9.8 rad/s from 1 s through
    // 10 s (failure: an unlimited source that drains or stops paying, after which friction takes 0.1 s to slow a rotor by 0.2 rad/s);
    // its balance never moves from the admitted read, its debit is positive on every tick at speed (the friction work, about 33 mJ
    // a tick), and its summed debit is the drives' summed committed work within 2 % (failures: an unlimited debit that records
    // nothing, or the 4.17 J offer P·dt each tick instead of the work paid, 5000 J against about 50 J).
    // The Reset clause of SD6 runs with G2's store-paid device harness (run log, G1 deviations).
    [Fact]
    public void AnEmptySourceStopsBothDrivesTogetherAndAnUnlimitedOneNeverDrains()
    {
        const int hertz = 120, guard = 2 * hertz;
        var store = TwoRotors((scene, owner) => scene.Source(owner, power: 120f, capacity: 1f));
        var lost = new int?[2];
        var (peak, lossBalance, afterLoss) = (0f, default(FiniteEnergyBalance), 0);
        var settled = new float[2];
        store.World.Step(guard + 2 * hertz, (tick, state) =>
        {
            for (var slot = 0; slot < 2; slot++)
            {
                if (!store.Supplied(state.World, slot)) lost[slot] ??= tick;
                else Assert.True(lost[slot] is null, $"tick {tick}: drive slot {slot} is supplied again after losing supply on tick {lost[slot]}");
            }
            var read = store.Source(state.World);
            if (lost[0] is not { } loss) peak = MathF.Max(peak, MathF.Min(store.Spin(state.World, 0), store.Spin(state.World, 1)));
            else if (tick == loss) lossBalance = read.Balance;
            else
            {
                afterLoss++;
                Assert.True(read.Debit.Value == 0f && read.Balance == lossBalance,
                    $"tick {tick}: the drained source was debited {read.Debit.Value} J, balance {read.Balance} from {lossBalance}");
                if (tick == loss + 2 * hertz) settled = [store.Spin(state.World, 0), store.Spin(state.World, 1)];
            }
        }, supplied: true);
        Assert.True(lost[0] is not null && lost[0] <= guard, $"the 1 J source never lost supply within {guard} ticks");
        Assert.Equal(lost[0], lost[1]);
        Assert.True(peak > 1f, $"guard: the rotors spun up to {peak:F3} rad/s before the loss");
        Assert.True(afterLoss >= 2 * hertz, $"guard: {afterLoss} ticks observed after the loss");
        Assert.All(settled, spin => Assert.InRange(MathF.Abs(spin), 0f, .1f));

        var endless = TwoRotors((scene, owner) => scene.UnlimitedSource(owner, 500f));
        var authored = endless.Source(endless.World.Admitted).Balance;
        var debited = 0d;
        var final = endless.World.Step(10 * hertz, (tick, state) =>
        {
            var read = endless.Source(state.World);
            debited += read.Debit.Value;
            Assert.True(read.Balance == authored, $"tick {tick}: the unlimited source's balance moved to {read.Balance} from {authored}");
            Assert.True(endless.Supplied(state.World, 0) && endless.Supplied(state.World, 1), $"tick {tick}: a drive lost its unlimited supply");
            if (tick < hertz) return;
            var (first, second) = (endless.Spin(state.World, 0), endless.Spin(state.World, 1));
            Assert.True(first >= .98f * Target && second >= .98f * Target && read.Debit.Value > 0f,
                $"tick {tick}: rotors at {first:F3} and {second:F3} rad/s, debit {read.Debit.Value:E3} J");
        }, supplied: true).World;
        var work = endless.Work(final);
        Assert.InRange(debited - work, -.02 * work, .02 * work);
    }
}
