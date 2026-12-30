using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-SUPPLY-DEMAND G2 (spec-engine-supply-drive-demand.md): one store or source shared across consumer kinds and
/// cadences on law rigs: SD1 (a store-node drive at every cadence), SD2 (a drive and store charging on one source), SD3 (a drive and a
/// kick on one store), SD5 (a full store requests nothing) and SD12 (an electrically fed jet's debit).</summary>
public sealed partial class SupplyDemandTests
{
    // SD1, store-node form (the source-store form is DriveLedgerGrantTests' cadence theories). A rotor of 0.1 kg·m² (no gravity, no
    // friction) on a continuous revolute, driven toward 10 rad/s with a 20 N·m cap from a full 0.5 J store node, at 60, 120 and 240 Hz:
    // - at 1/60 s, the tick boundary all three share, the spins agree within 1 % (defect: a share released per tick, B/N, which
    //   differs by cadence);
    // - at 1/60 s the spin is at least 3τh/I = 1.25 rad/s, three substeps at the 20 N·m cap the store can pay (defect: B/N gives
    //   0.50 rad/s at 60 Hz and 0.98 rad/s at 120 Hz);
    // - on every tick the rotor's energy ½Iω² is at most the store's 0.5 J (defect: energy created beyond the store);
    // - by 0.1 s the store fails the payable test and the rotor's energy lies in [0.43, 0.50] J (defects: a store left unspent, below
    //   the band; overpayment, above it).
    [Fact]
    public void AStoreNodeDriveSpendsItsStoreAlikeAtEveryCadence()
    {
        var spins = new List<float>();
        foreach (var cadence in new[] { SimulationCadence.Hz60, SimulationCadence.Hz120, SimulationCadence.Hz240 })
        {
            var scene = new LawScene(bench: false);
            var anchor = scene.StaticSphere(new(0f, 2f, 0f), .05f, Quaternion.Identity, LawMaterial.Bench);
            var rotor = scene.Box(new(0f, 2f, 0f), new(.2f), 5f, LawMaterial.Bench, gravity: 0f);
            scene.DeclareMassFrame(rotor, new(Inertia));
            scene.Own(rotor, anchor);
            var joint = scene.Revolute(anchor, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
                travel: RevoluteTravel.Continuous);
            scene.RevoluteDrive(joint, Target, TorqueCap, Target);
            var holder = scene.StaticBox(new(3f, 2f, 0f), new(.1f));
            scene.ConsumerFedBy(anchor, scene.StoreNode(holder, scene.EnergyStore(holder, .5f, .5f)), SupplyConsumer.Revolute(joint));
            var world = scene.Admit(cadence);
            var tps = world.TicksPerSecond;
            float Energy(LawState state) => .5f * Inertia * state[rotor].Angular.Z * state[rotor].Angular.Z;
            var end = world.Step(tps / 10, (tick, state) =>
            {
                Assert.True(Energy(state) <= .5f, $"{cadence} tick {tick}: the rotor holds {Energy(state)} J from a 0.5 J store");
                if (tick == tps / 60) spins.Add(state[rotor].Angular.Z);
            }, supplied: true);
            Assert.False(StorePayable.Payable(PhysicsGpuAbi.ReadEnergyStores(end.World).Single().Balance.Available, .5f),
                $"{cadence}: the store still pays at 0.1 s");
            Assert.InRange(Energy(end), .43f, .5f);
        }
        Assert.All(spins, spin => Assert.True(spin >= 1.25f, $"spin {spin} rad/s at 1/60 s"));
        Assert.All(spins, spin => Assert.InRange(spin, .99f * spins[1], 1.01f * spins[1]));
    }

    // SD2 (the drive request: one proportional reservation). A 100 N servo (maximum speed 1 m/s, the 10⁶ W power term of D11, so its
    // rated request is 100.01 W) moving a 10 kg box from rest toward a travel of 1 m (stopping acceleration 480 m/s², so its command,
    // which slews by a·h a substep (Constraints §2, declaration data), reaches its 1 m/s maximum in the first substep and stays there
    // over the 0.03 m the box moves; the story's 10 m/s² predates that slew and would ramp the command over the whole 0.1 s, run log
    // E12), and an empty 10 J store charging at 100 W, share one 120 W source: 1 J a tick against
    // requests of 0.8334 J and 0.8333 J, granted 0.500 J each. The drive's G_sub = 0.125 J buys 0.125 N·s a substep (60 N), so at 0.1 s
    // the box moves at 0.60 m/s within 1 % and the store holds 6.0 J within 2 % (failures: the drive served first, box 1.0 m/s and store
    // 2.0 J; charging served first, box 0.20 m/s and store 10.0 J).
    [Fact]
    public void ADriveAndStoreChargingShareOneSourceByTheirRequests()
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var box = scene.Box(new(0f, 5f, 0f), new(.1f), 10f, LawMaterial.Domino, gravity: 0f);
        var joint = scene.Prismatic(frame, box, ConstraintFrame.Identity, ConstraintFrame.Identity, -.2f, 1.5f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, 1f, 1f, 480f, 100f, 1e6f);
        var source = scene.Source(scene.StaticBox(new(3f, 5f, 0f), new(.1f)), power: 120f);
        scene.Consumer(frame, source, SupplyConsumer.Prismatic(joint));
        var holder = scene.StaticBox(new(-3f, 5f, 0f), new(.1f));
        scene.StoreConsumer(holder, source, scene.EnergyStore(holder, 10f, 0f, 100f));
        var end = scene.Admit().Step(12, supplied: true);
        Assert.InRange(end[box].Velocity.Y, .594f, .606f);
        Assert.InRange(PhysicsGpuAbi.ReadEnergyStores(end.World).Single().Energy.Value, 5.88f, 6.12f);
    }

    /// <summary>SD3's rig: ENGINE-ROW-KERNEL's ContactWork case (a), a 1 kg sphere of radius 0.1 m (e = 0.5) dropped 0.5 m onto a static
    /// release (target 6 m/s) whose store, 10 J capacity holding <paramref name="stored"/> J, also pays, through a store node, a revolute
    /// velocity drive (target and rating 1 rad/s, 960 N·m cap, so 2 N·m·s a substep and a want of 2.0002 J) on a gravity-free rotor
    /// held stalled at its joint stop. Steps 100 ticks (0.83 s), past the first flight's apex and before a kicked ball's second landing.
    /// Returns the ball's leave speed from its highest point after the landing, the occurrences seen, and the store on the landing
    /// tick.</summary>
    private static (float Leave, List<ContactWorkOccurrence> Hits, float StoreAtLanding) DriveAndKick(float stored)
    {
        var scene = new LawScene(false);
        var owner = scene.StaticBox(new(0f, -.1f, 0f), new(.2f, .1f, .2f), material: new LawMaterial(1f, .5f, 0f, 0f));
        var ball = scene.Sphere(new(0f, .6f, 0f), .1f, 1f, new LawMaterial(.5f, .5f, 0f, 0f), Vector3.Zero, Vector3.Zero, 0f, -9.81f);
        var store = scene.EnergyStore(owner, 10f, stored);
        scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), 6f, 10f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps,
            sharedStore: store);
        var anchor = scene.StaticBox(new(4f, 3f, 0f), new(.1f));
        var rotor = scene.Box(new(4f, 3f, 0f), new(.1f), 1f, LawMaterial.Domino, gravity: 0f);
        scene.DeclareMassFrame(rotor, new(Inertia));
        var hinge = scene.Revolute(anchor, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -.5f, 0f, 0f);
        scene.RevoluteDrive(hinge, 1f, 960f, 1f);
        scene.ConsumerFedBy(anchor, scene.StoreNode(anchor, store), SupplyConsumer.Revolute(hinge));
        var hits = new List<ContactWorkOccurrence>();
        var seen = new HashSet<uint>();
        var (landed, apex, storeAtLanding) = ((int?)null, float.NegativeInfinity, float.NaN);
        scene.Admit().Step(100, (tick, state) =>
        {
            foreach (var (_, occurrence) in state.Interactions.Works)
                if (occurrence.Sequence != 0 && seen.Add(occurrence.Sequence)) hits.Add(occurrence);
            if (landed is null && state[ball].Velocity.Y > 0f)
                (landed, storeAtLanding) = (tick, PhysicsGpuAbi.ReadEnergyStores(state.World).Single().Energy.Value);
            if (landed is not null) apex = MathF.Max(apex, state[ball].Position.Y);
        }, supplied: true);
        // The semi-implicit step tops out lower than v²/2g: its apex reads v − g·h/2 (h = 1/480 s), so g·h/2 is added back.
        return (MathF.Sqrt(2f * 9.81f * (apex - .1f)) + 9.81f / 480f / 2f, hits, storeAtLanding);
    }

    // SD3 (D3: one store across consumer kinds, in the ledger's reservation order). The stalled drive reserves its share, 2 N·m·s ×
    // (1 rad/s + ε_v) = 2.0002 J, before the kick split, so the ball (approach about 3.13 m/s, bounce half its recorded approach) is
    // kicked by the 7.9998 J left, under the 16.8 J a full launch takes, and leaves at √(bounce² + 2 · 7.9998 J ÷ 1 kg), about 4.3 m/s,
    // within 1 %, one occurrence charged that whole rest within 2 %, the store holding the drive's 2.0 J at
    // the landing tick's commit within that charge tolerance plus the stalled drive's 0.2 mJ a substep (failures: a kick spending the
    // whole 10 J, 0.44 m/s faster; or a demand split with the drive, 0.2 m/s faster). Boundary: the store holding 2.0002 J + 10 × 2⁻²⁰ J,
    // the drive's reservation leaves the kick 9.5 µJ, under the store's minimum payable work (2⁻¹⁸ × 10 J ≈ 38 µJ), so no kick is
    // admitted: every landing's occurrence reads Passive (failure: dust paying a kick, a Paid occurrence), and the ball leaves at its
    // bounce, half its recorded approach, within 1 % (failure: any kick admitted with a payable share).
    [Fact]
    public void ADriveAndAKickOnOneStoreReserveTheDrivesShareFirst()
    {
        var kicked = DriveAndKick(10f);
        var hit = Assert.Single(kicked.Hits);
        const float left = 7.9998f;
        var bounced = .5f * hit.ApproachSpeed.Value;
        var leave = MathF.Sqrt(bounced * bounced + 2f * left);
        Assert.InRange(kicked.Leave, .99f * leave, 1.01f * leave);
        Assert.InRange(hit.Debit.Value, .98f * left, 1.02f * left);
        Assert.InRange(kicked.StoreAtLanding, 2f - .16f, 2f + .16f);

        var dust = DriveAndKick(2.0002f + 10f * MathF.ScaleB(1f, -20));
        Assert.All(dust.Hits, landing => Assert.Equal(ContactWorkEffect.Passive, landing.Effect));
        var bounce = .5f * dust.Hits[0].ApproachSpeed.Value;
        Assert.InRange(dust.Leave, .99f * bounce, 1.01f * bounce);
    }

    // SD5 (D7: a consumer that can accept nothing requests nothing). A 120 W source of 10 J charges a full 1 J launcher store (charging
    // power 200 W): over 1 s it is debited exactly 0 on every tick (failure: 1 J a tick, empty by 0.09 s); then the launcher (ENGINE-ROW-
    // KERNEL's 0.5 kg box, target 6 m/s) fires, spending part of it, and the next tick's debit is positive (failure: a store that never
    // resumes its request).
    [Fact]
    public void AFullStoreRequestsNothingAndResumesWhenItsLauncherDrainsIt()
    {
        var scene = new LawScene(bench: false);
        var carrier = scene.StaticBox(new(0f, 3f, 0f), new(.1f), colliderOffset: new(0f, -2f, 0f));
        var box = scene.Box(new(0f, 3f, 0f), new(.125f), .5f, new(0f, 0f, 0f, 0f), gravity: 0f);
        var store = scene.EnergyStore(carrier, 1f, 1f, 200f);
        var actuator = scene.FiniteWork(carrier, box, 1f, 1f, regionHalfExtents: new(.3f), minimumWidth: .2f, maximumWidth: .3f,
            containmentAllowance: .002f, maximumRelativeSpeed: 8f, sharedStore: store, targetSpeed: 6f);
        scene.StoreConsumer(carrier, scene.LimitedSource(scene.StaticBox(new(3f, 3f, 0f), new(.1f)), 10f, 120f), store);
        const int fire = 121;
        var debits = new float[fire + 2];
        var end = scene.Admit().Step(fire + 1, (tick, state) => debits[tick] = PhysicsGpuAbi.ReadElectrical(state.World)[0].Debit.Value,
            supplied: true, edit: (tick, _, inputs) => tick == fire ? Requesting(inputs, actuator, carrier) : inputs);
        Assert.All(debits[1..fire], debit => Assert.Equal(0f, debit));
        Assert.Equal(FiniteWorkRequestResult.Fired, PhysicsGpuAbi.ReadFiniteWorkActuators(end.World).Single().LastResult);
        Assert.True(debits[fire + 1] > 0f, $"the tick after the shot debited {debits[fire + 1]} J");
    }

    // SD12 (D8: a work target is debited the energy it took, never above its grant). An electrically fed jet (9 N at 12 m/s, rated
    // 108 W, so a 0.9 J grant a tick at 120 Hz) on a 1000 J, 500 W source blows a 0.1 m sphere 1 m along its axis, which takes only
    // part of the jet's rated force: on every tick of 1 s the source's debit equals the energy the jet's read committed within 1 % of
    // it, and never exceeds the 0.9 J grant; and at least one tick the jet took under nine tenths of its grant, so the test can tell
    // the two apart (failures: a debit of the grant, P·dt, for work not taken; or a debit of nothing).
    [Fact]
    public void AnElectricallyFedJetIsDebitedWhatItTookWithinItsGrant()
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var target = scene.Sphere(new(1f, 5f, 0f), .1f, 1f, LawMaterial.Domino, default, default, 0f, 0f);
        scene.ElectricalAirflow(frame, scene.Source(scene.StaticBox(new(0f, 8f, 0f), new(.1f)), power: 500f), 9f, 12f);
        scene.AirflowTarget(target);
        const float grant = 108f / 120f;
        var under = false;
        scene.Admit().Step(120, (tick, state) =>
        {
            var debit = PhysicsGpuAbi.ReadElectrical(state.World)[0].Debit.Value;
            var took = PhysicsGpuAbi.ReadAirflow(state.World).Single().CommitWork.Value;
            Assert.True(took > 0f && MathF.Abs(debit - took) <= .01f * took && debit <= grant,
                $"tick {tick}: the source was debited {debit} J for a jet that took {took} J of its {grant} J grant");
            under |= took < .9f * grant;
        }, supplied: true);
        Assert.True(under, "the jet took its whole grant on every tick, so a grant-sized debit would pass");
    }
}
