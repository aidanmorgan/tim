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
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>
/// ENGINE-SUPPLY-DEMAND G1 (spec-engine-supply-drive-demand.md): the source payment kind (D4), the store supply node and its route
/// refusals (D1, D2) and the undefined-payment refusals (U1), each through production code: the bundle decoder, the wire codec, the
/// world ABI read, the supply compiler's route check, the device's tick composition and the engine stepping a law rig.
/// </summary>
public sealed partial class SupplyDemandTests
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
        Assert.Throws<JsonException>(() => BundleSchema.Read(WithPayment(payment => payment["Payment"] = "Loan")));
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
            ElectricalSourceDeclaration.ValidateSource((ElectricalSourcePayment)3, new(0f), new(10f), 0f, ElectricalEnable.Enabled));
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
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadElectrical(WithWord(3)));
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
        storeBytes[at] = 3;
        Assert.Equal(WireFaultReason.OutOfRange,
            Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(storeBytes)).Reason);
    }

    /// <summary>A read response carrying one electrical source row, as the device publishes it.</summary>
    internal static WorkshopResponse ReadResponse(ElectricalSourceRead source)
    {
        var master = new ClockGeneration(5);
        var stamp = new WorkshopClockStamp(WorkshopClockDomain.SimulationMonotonic, master, new(100), new(0));
        var body = new CanonicalBody(new(41), 2, 0, default, new(.125f, .25f, 0f), default);
        var bodies = new PhysicsBodyReadSet([new(body, CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)]);
        var read = new WorkshopRead(new(2), default, default, bodies, Revision: new(4), Capture: stamp,
            Electrical: new PhysicsElectricalRead([source]));
        return new(default, WorkshopResponseKind.Read, new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            WorkshopSimulationPhase.Running, read, Session, Publication: new(17), Cadence: new(3), MasterGeneration: master, Projection: new(5));
    }

    // R1 (D2), through the one route check every path runs when it builds a supply topology (the editor's and the compiler's
    // WorkshopSupplyCompiler.Compile, and every admitted scene's CompiledSupplyGraph): a drive that can reach two store nodes is
    // refused, typed DriveStores (failure: two stores paying one drive, which D1 gives one store payer), and a store node that reaches
    // a storage or a continuous-work consumer is refused, typed StoreRouteTarget (failure: a store refilling a store, or funding
    // airflow, outside its one reservation order). Controls: one store node reaching the drive is admitted, and a source reaching the
    // storage is admitted as its one binding. D5 (G4): a store node reaching a standing draw is a store-route target too, and a
    // standing draw two sources can reach is refused (failure: a draw billed to whichever source a scan meets first, or a store paying
    // a drain outside its reservation order); control, a draw one source reaches binds once, to that source at the draw's declared
    // power.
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
        static SupplyTopologyRefusal Refused(SupplyNodeDeclaration[] nodes, params SupplyEdge[] edges) =>
            Assert.Throws<SupplyTopologyException>(() => RuntimeTestServices.Core.Supply.CreateTopology(nodes, edges)).Reason;
        static ElectricalStorageBinding[] Bindings(SupplyNodeDeclaration[] nodes, params SupplyEdge[] edges) =>
            WorkshopSupplyCompiler.StorageBindings(RuntimeTestServices.Core.Supply.CreateTopology(nodes, edges));
        static StandingDrawBinding[] Draws(SupplyNodeDeclaration[] nodes, params SupplyEdge[] edges) =>
            WorkshopSupplyCompiler.StandingDrawBindings(RuntimeTestServices.Core.Supply.CreateTopology(nodes, edges));

        Assert.Equal(SupplyTopologyRefusal.DriveStores, Refused(
            [StoreNode(10, 100), StoreNode(11, 101), Contact(12), Consumer(13, [drive])], PowerIn(10, 12), PowerIn(11, 12), PowerIn(12, 13)));
        Assert.Empty(Bindings([StoreNode(10, 100), Contact(12), Consumer(13, [drive])], PowerIn(10, 12), PowerIn(12, 13)));
        Assert.Equal(SupplyTopologyRefusal.StoreRouteTarget, Refused(
            [StoreNode(10, 100), Consumer(13, storages: [new(102)])], PowerIn(10, 13)));
        Assert.Equal(SupplyTopologyRefusal.StoreRouteTarget, Refused(
            [StoreNode(10, 100), Consumer(13, work: [new(60)])], PowerIn(10, 13)));
        var source = new SupplyNodeDeclaration(new(10), owner, SupplyNodeKind.Source, new(70));
        Assert.Equal(new ElectricalStorageBinding(new(70), new(102), new(13)),
            Assert.Single(Bindings([source, Consumer(13, storages: [new(102)])], PowerIn(10, 13))));

        var draw = new SupplyNodeDeclaration(new(13), owner, SupplyNodeKind.Consumer, StandingDraw: new(10f));
        Assert.Equal(SupplyTopologyRefusal.StoreRouteTarget, Refused([StoreNode(11, 100), draw], PowerIn(11, 13)));
        var second = new SupplyNodeDeclaration(new(11), owner, SupplyNodeKind.Source, new(71));
        Assert.Equal(SupplyTopologyRefusal.ConsumerSources, Refused(
            [source, second, Contact(12), draw], PowerIn(10, 12), PowerIn(11, 12), PowerIn(12, 13)));
        Assert.Equal(new StandingDrawBinding(new(70), new(13), new(10f)),
            Assert.Single(Draws([source, Contact(12), draw], PowerIn(10, 12), PowerIn(12, 13))));
    }

    // D2 and D5 at admission, through CompiledSupplyGraph, which every admitted scene builds whatever produced it (the compiler, the
    // wire decode, a law rig): a graph whose drive two store nodes reach is refused, typed DriveStores; a standing draw that two
    // sources reach through one contact is refused, typed ConsumerSources, whichever it is bound to; a standing draw bound to a source
    // with no PowerIn path to its consumer is refused, typed StandingDrawSource (failures: a decoded scene that skipped the editor admitting two store payers for one drive; a draw billed to
    // a source its route never reaches; a draw billed to one source while another powers its route). Control: the same draw bound to
    // the one source that feeds it is admitted.
    [Fact]
    public void AdmissionRefusesTwoStoresOnOneDriveAndADrawNotBoundToItsRoutesOneSource()
    {
        var owner = new GpuBodyId(1);
        static SupplyEdge PowerIn(ulong from, ulong to) => new(new(from), new(to), SupplyTerminal.PowerIn);
        SupplyNodeDeclaration[] stores =
        [
            new(new(10), owner, SupplyNodeKind.Store, Store: new(100)), new(new(11), owner, SupplyNodeKind.Store, Store: new(101)),
            new(new(12), owner, SupplyNodeKind.Contact),
            new(new(13), owner, SupplyNodeKind.Consumer, Consumers: [SupplyConsumer.Revolute(new(50))]),
        ];
        Assert.Equal(SupplyTopologyRefusal.DriveStores, Assert.Throws<SupplyTopologyException>(() => new CompiledSupplyGraph(stores,
            [PowerIn(10, 12), PowerIn(11, 12), PowerIn(12, 13)], [], [], [], [], [], [], [])).Reason);

        ElectricalSourceDeclaration Source(ulong id) =>
            new(new(id), owner, new(10f), new(100f), 1f, ElectricalEnable.Enabled, ElectricalSourcePayment.Store);
        SupplyNodeDeclaration[] nodes =
        [
            new(new(20), owner, SupplyNodeKind.Source, new(70)), new(new(21), owner, SupplyNodeKind.Source, new(71)),
            new(new(22), owner, SupplyNodeKind.Consumer, StandingDraw: new(10f)),
            new(new(23), owner, SupplyNodeKind.Contact),
        ];
        CompiledSupplyGraph Admitted(ulong source, params SupplyEdge[] edges) => new(nodes, edges, [Source(70), Source(71)], [], [], [], [], [], [],
            standingDraws: [new StandingDrawBinding(new(source), new(22), new(10f))]);
        SupplyEdge[] one = [PowerIn(21, 23), PowerIn(23, 22)];
        SupplyEdge[] both = [PowerIn(20, 23), PowerIn(21, 23), PowerIn(23, 22)];
        Assert.Equal(SupplyTopologyRefusal.StandingDrawSource, Assert.Throws<SupplyTopologyException>(() => Admitted(70, one)).Reason);
        Assert.Equal(SupplyTopologyRefusal.ConsumerSources, Assert.Throws<SupplyTopologyException>(() => Admitted(70, both)).Reason);
        Assert.Equal(SupplyTopologyRefusal.ConsumerSources, Assert.Throws<SupplyTopologyException>(() => Admitted(71, both)).Reason);
        _ = Admitted(71, one);
    }

    // D1, through the device's tick composition (SupplyRoutes.Compose): a drive whose closed route reaches a store node has that
    // store's world slot as its store payer while the store passes the payable test at tick start, and none at dust (2⁻²⁰ J of a 1 J
    // store, under its 2⁻¹⁸ empty fraction) or when inert (capacity 0), with no source lane either way, and its consumer reads powered
    // (SupplyRoutes.Powered) exactly while it has that payer; a route reaching a source and a store node pays with the source lane and
    // the one store together, and an open contact on that route leaves the drive with neither (failure: a store paying a drive at dust
    // or inert, a store node read as no payer, a consumer whose powered reading disagrees with its payer set, or a payer set that keeps
    // one kind and drops the other).
    [Fact]
    public void AStoreNodeJoinsItsDrivesPayerSetOnlyWhileItsStoreIsPayable()
    {
        static (LawWorld World, SupplyNodeId? Contact) Rig(float initial, bool withSource, float capacity = 1f)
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
            var storeNode = scene.StoreNode(holder, scene.EnergyStore(holder, capacity, initial));
            SupplyNodeId? contact = withSource ? scene.Contact(anchor, storeNode, scene.NodeOf(scene.Source(holder))) : null;
            scene.ConsumerFedBy(anchor, contact ?? storeNode, SupplyConsumer.Revolute(joint));
            return (scene.Admit(), contact);
        }
        static PhysicsTickInputs Composed((LawWorld World, SupplyNodeId? Contact) rig, bool closed = true) =>
            rig.World.Inputs(rig.World.Admitted, rig.Contact is { } contact
                ? HeldControls.None with { Contacts = new Dictionary<SupplyNodeId, bool> { [contact] = closed } }
                : HeldControls.None);
        static bool Powered(LawWorld world) => SupplyRoutes.Powered(world.Scene, world.Admitted,
            world.Scene.SupplyGraph.Nodes.ToArray().Single(node => node.Kind == SupplyNodeKind.Consumer).Id);

        var payableRig = Rig(1f, withSource: false);
        var payable = Composed(payableRig);
        Assert.Equal((0, 0), (payable.DriveSources[0].Length, payable.DriveStores[0]));
        Assert.True(Powered(payableRig.World));
        var dustRig = Rig(MathF.ScaleB(1f, -20), withSource: false);
        var dust = Composed(dustRig);
        Assert.Equal((0, -1), (dust.DriveSources[0].Length, dust.DriveStores[0]));
        Assert.False(Powered(dustRig.World));
        var inertRig = Rig(0f, withSource: false, capacity: 0f);
        var inert = Composed(inertRig);
        Assert.Equal((0, -1), (inert.DriveSources[0].Length, inert.DriveStores[0]));
        Assert.False(Powered(inertRig.World));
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
    // SD6's Reset clause, a spent source's authored balance restored, runs on the production device in
    // MotorTests.ResetRestoresTheAuthoredRotorAndZeroesTheDriveStateAndLamp (EL-199 B4).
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

    // D5, at the package boundary (SupplyBundleValidation): a standing-draw target names one Real watt parameter with a finite positive
    // domain, and a consumer declares at most one (failures: a draw whose power is read from a missing, joule-valued or zero-floored
    // parameter, so it drains nothing or an unbounded amount; or two draws on one node, whose sum no single power names). Control: the
    // Battery with a consumer drawing on a positive watt parameter is admitted with no error.
    [Fact]
    public void AStandingDrawNamesOnePositiveWattParameterAndAConsumerDeclaresAtMostOne()
    {
        var battery = TestBundle.Entry(new PartId("battery"));
        ParameterDescriptor Watt(string key, float minimum) => new(key, key, ParameterUnit.Watt, ParameterKind.Real, Minimum: minimum,
            Maximum: 50f, Default: 20f, Options: [], EditorPolicy: ParameterEditorPolicy.Clamp);
        IReadOnlyList<BundleError> Validate(params SupplyTarget[] targets) => SupplyBundleValidation.Validate(battery with
        {
            Metadata = battery.Metadata with { Parameters = [.. battery.Metadata.Parameters, Watt("draw", 1f), Watt("idle", 0f), Watt("spare", 2f)] },
            Electrical = battery.Electrical! with
            {
                SupplyGraph = battery.Electrical.SupplyGraph! with
                {
                    Nodes = [.. battery.Electrical.SupplyGraph.Nodes, new SupplyConsumerDescriptor(new("lamp"), targets)]
                }
            }
        });

        Assert.Empty(Validate(new SupplyStandingDrawTarget(new("draw"))));
        foreach (var refused in new[] { "missing", "capacity", "idle" })
            Assert.Contains(Validate(new SupplyStandingDrawTarget(new(refused))), error => error.Detail.EndsWith("Consumer.Target", StringComparison.Ordinal));
        Assert.Contains(Validate(new SupplyStandingDrawTarget(new("draw")), new SupplyStandingDrawTarget(new("spare"))),
            error => error.Detail.EndsWith("Consumer.StandingDraw", StringComparison.Ordinal));
    }

    /// <summary>A law rig: one store-paid source of <paramref name="capacity"/> J rated 120 W on a static owner, and one standing draw
    /// per entry of <paramref name="watts"/>, each on its own static consumer body, bound to that source.</summary>
    private static (LawWorld World, SupplyNodeId[] Draws) DrawRig(float capacity, params float[] watts)
    {
        var scene = new LawScene(bench: false);
        var source = scene.Source(scene.StaticBox(new(1f, 2f, 3f), new(.1f)), power: 120f, capacity: capacity);
        var draws = watts.Select((power, i) => scene.StandingDraw(scene.StaticBox(new(2f + i, 2f, 3f), new(.1f)), source, power)).ToArray();
        return (scene.Admit(), draws);
    }

    // SD8 (D5). A 10 W standing draw on a 1 J, 120 W source drains it at its own rate: 0.5 J is left after 0.05 s (6 ticks), within
    // 2 % (failures: a draw that is never paid leaves 1 J; one paid at the source's 120 W offer is empty on the first tick). On every
    // tick the draw's route is powered exactly while the source passes its empty test, so it reads unpowered on the tick the source
    // first reads empty; a tick whose route was powered debits the source for the draw alone, and once unpowered the source is debited
    // nothing and its balance stays where it emptied (failures: a draw left powered on an empty source, or one billed while off). The
    // source empties within 0.2 s, twice the 0.1 s its 10 W needs (guard). Control: a consumer with no targets on a 1 J source drains
    // nothing for 1 s while reading powered throughout.
    [Fact]
    public void AStandingDrawDrainsItsSourceAndAnUntargetedConsumerDrainsNothing()
    {
        const int hertz = 120;
        var (world, draws) = DrawRig(1f, 10f);
        var poweredBefore = world.Inputs(world.Admitted, HeldControls.None).StandingDrawRoutes.Single();
        Assert.True(poweredBefore, "guard: the draw's route is powered on the admitted world");
        var (empty, halfway, emptyBalance) = ((int?)null, 0f, default(FiniteEnergyBalance));
        world.Step(hertz, (tick, state) =>
        {
            var source = PhysicsGpuAbi.ReadElectrical(state.World)[0];
            var draw = Assert.Single(PhysicsGpuAbi.ReadStandingDraws(state.World));
            if (poweredBefore)
                Assert.True(draw.Debit.Value > 0f && source.Debit.Value == draw.Debit.Value,
                    $"tick {tick}: a powered draw debited {draw.Debit.Value} J and its source {source.Debit.Value} J");
            else
                Assert.True(draw.Debit.Value == 0f && source.Debit.Value == 0f && source.Balance == emptyBalance,
                    $"tick {tick}: an unpowered draw debited {draw.Debit.Value} J, balance {source.Balance} from {emptyBalance}");
            var powered = world.Inputs(state.World, HeldControls.None).StandingDrawRoutes.Single();
            Assert.True(powered == source.Charged, $"tick {tick}: the draw's route reads {powered} on a source that is charged {source.Charged}");
            Assert.Equal(powered, SupplyRoutes.Powered(world.Scene, state.World, draws[0]));
            if (!source.Charged && empty is null) (empty, emptyBalance) = (tick, source.Balance);
            if (tick == 6) halfway = source.Remaining.Value;
            poweredBefore = powered;
        }, supplied: true);
        Assert.InRange(halfway, .49f, .51f);
        Assert.True(empty is <= 24, $"the 1 J source drawn at 10 W never read empty within 24 ticks (first empty tick {empty})");

        var scene = new LawScene(bench: false);
        var idle = scene.Source(scene.StaticBox(new(1f, 2f, 3f), new(.1f)), power: 120f, capacity: 1f);
        scene.Consumer(scene.StaticBox(new(2f, 2f, 3f), new(.1f)), idle);
        var control = scene.Admit();
        var consumer = control.Scene.SupplyGraph.Nodes.ToArray().Single(node => node.Kind == SupplyNodeKind.Consumer).Id;
        var authored = PhysicsGpuAbi.ReadElectrical(control.Admitted)[0].Balance;
        control.Step(hertz, (tick, state) =>
        {
            var source = PhysicsGpuAbi.ReadElectrical(state.World)[0];
            Assert.True(source.Balance == authored && source.Debit.Value == 0f,
                $"tick {tick}: an untargeted consumer's source moved to {source.Balance} from {authored}, debit {source.Debit.Value} J");
            Assert.True(SupplyRoutes.Powered(control.Scene, state.World, consumer), $"tick {tick}: the untargeted consumer reads unpowered");
        }, supplied: true);
    }

    // SD10 (D5). Two differently rated draws drain at their own rates. Alone, each on its own 10 J, 120 W source, a 5 W draw and a
    // 20 W draw are debited 1 J and 4 J in 0.2 s (24 ticks); together on one 5 J source they are debited the same, each within 2 %,
    // and on every tick the source's debit is exactly the sum of its two draws' (the payments are its only debits; failures: a rate
    // left unread, both draws debited alike at 2.5 J; one draw billed for the other; a shared source charged more than it paid out).
    [Fact]
    public void TwoDifferentlyRatedStandingDrawsDrainAtTheirRates()
    {
        const int ticks = 24;
        const float seconds = ticks / 120f;
        static float Drained(float capacity, float watts, int ticks)
        {
            var (world, _) = DrawRig(capacity, watts);
            var debited = 0f;
            world.Step(ticks, (_, state) => debited += Assert.Single(PhysicsGpuAbi.ReadStandingDraws(state.World)).Debit.Value, supplied: true);
            return debited;
        }
        foreach (var watts in new[] { 5f, 20f })
            Assert.InRange(Drained(10f, watts, ticks), .98f * watts * seconds, 1.02f * watts * seconds);

        var (shared, _) = DrawRig(5f, 5f, 20f);
        var (small, large) = (0f, 0f);
        shared.Step(ticks, (tick, state) =>
        {
            var rows = PhysicsGpuAbi.ReadStandingDraws(state.World);
            var (five, twenty) = (rows.Single(row => row.Power.Value == 5f).Debit.Value, rows.Single(row => row.Power.Value == 20f).Debit.Value);
            var source = PhysicsGpuAbi.ReadElectrical(state.World)[0].Debit.Value;
            Assert.True(source == five + twenty, $"tick {tick}: the shared source was debited {source} J for draws of {five} J and {twenty} J");
            (small, large) = (small + five, large + twenty);
        }, supplied: true);
        Assert.InRange(small, .98f * 5f * seconds, 1.02f * 5f * seconds);
        Assert.InRange(large, .98f * 20f * seconds, 1.02f * 20f * seconds);
    }

    // Draws commit their grants, so together they may claim more than their source held only by the rounding of their sum. 400 mixes of 1
    // to 12 draws of 0.1 to 10 W each advance one tick on a source that holds what the mix needs in that tick, up to three rounding steps
    // less, or 1 % less. The claims pass what left the source's balance by at most 3e-7 of what it held: an f32 rounding step (1.2e-7)
    // each for the requests and the budget, and a rounding of the sum that compares them (0.6e-7); it covers these 1 to 12 draws on a battery,
    // not dozens of loads or a generator. The balance never falls below zero, and the candidate check admits the tick (failures: draws that light a lamp with work no source had; a rounding step that stops the
    // Run). When 1 % is missing every draw reads short of its request (failure: a shortage the grant hides).
    [Fact]
    public void DrawsClaimNoMoreThanTheirSourceHeldApartFromRounding()
    {
        var random = new Random(24);
        for (var mix = 0; mix < 400; mix++)
        {
            var watts = Enumerable.Range(0, 1 + mix % 12).Select(_ => random.Next(10, 1000) / 100f).ToArray();
            var shortage = mix % 5 == 4;
            var held = watts.Sum() / 120f * (shortage ? .99f : 1f);
            for (var step = 0; step < mix % 4; step++) held = MathF.BitDecrement(held);
            var (world, _) = DrawRig(held, watts);
            var source = (byte[])world.Admitted.Clone();
            var candidate = new byte[source.Length];
            var proposed = new WorkshopPhysicsEngine(world.Scene.DrivenSurfaces).Advance(source, candidate,
                world.Inputs(source, HeldControls.None), world.InitialInteractions);
            PhysicsGpuAbi.ValidateCandidate(candidate, source, new SimulationTick(1), proposed, world.InitialInteractions);

            var draws = PhysicsGpuAbi.ReadStandingDraws(candidate);
            var claimed = draws.Sum(draw => (double)draw.Debit.Value);
            var name = $"mix {mix}: {string.Join(" + ", watts)} W on {held} J";
            Assert.True(claimed > .98 * held, $"precondition, {name}: the draws were granted only {claimed} J");
            var left = PhysicsGpuAbi.ReadElectrical(candidate)[0].Balance;
            var remaining = (double)left.Bulk + left.Remainder;
            Assert.True(remaining >= 0, $"{name}: the source is left with {remaining} J");
            Assert.True(claimed <= held - remaining + 3e-7 * held, $"{name}: the draws claim {claimed} J, and the source gave {held - remaining} J");
            if (shortage)
                Assert.All(draws, draw => Assert.True(draw.Debit.Value < .995f * draw.Power.Value / 120f, $"{name}: a draw hides the shortage"));
        }
    }

    // D5 at the candidate check. A 10 W draw on a 10 J, 120 W source advances one tick: the candidate check admits it, the draw's
    // committed debit funded by its source's debit (control). The same candidate with the draw's debit doubled, so the draw claims
    // twice what its source paid, is refused as unfunded (failure: a standing-draw debit the check never ties to its source, letting a
    // candidate bill a draw for work no source paid).
    [Fact]
    public void TheCandidateCheckRefusesAStandingDrawDebitItsSourceDidNotPay()
    {
        var (world, _) = DrawRig(10f, 10f);
        var engine = new WorkshopPhysicsEngine(world.Scene.DrivenSurfaces);
        var source = (byte[])world.Admitted.Clone();
        var candidate = new byte[source.Length];
        var proposed = engine.Advance(source, candidate, world.Inputs(source, HeldControls.None), world.InitialInteractions);
        var paid = PhysicsGpuAbi.ReadElectrical(candidate)[0].Debit.Value;
        Assert.True(paid > 0f && Assert.Single(PhysicsGpuAbi.ReadStandingDraws(candidate)).Debit.Value == paid,
            "setup precondition: the tick paid the draw from its source");
        PhysicsGpuAbi.ValidateCandidate(candidate, source, new SimulationTick(1), proposed, world.InitialInteractions);

        BinaryPrimitives.WriteSingleLittleEndian(
            candidate.AsSpan(world.Scene.World.StandingDrawOffset(0) + PhysicsGpuAbi.StandingDrawDebitOffset), 2f * paid);
        var refusal = Assert.Throws<ArgumentException>(() =>
            PhysicsGpuAbi.ValidateCandidate(candidate, source, new SimulationTick(1), proposed, world.InitialInteractions));
        Assert.Equal("Electrical debit does not fund its connected storage credits.", refusal.Message);
    }
}
