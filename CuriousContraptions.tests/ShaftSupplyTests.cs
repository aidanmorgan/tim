using System.Buffers.Binary;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using Google.FlatBuffers;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-SUPPLY-SHAFT-SOURCE (spec-engine-supply-shaft-source.md): a supply source its shaft pays, on the engine stepping law
/// rigs (SS1–SS8), at admission and decode (SS9), on the wire (SS10), and as a declared package on the production device. Every law rig's
/// source delivers 0.8 of its shaft's work, brakes with at most 10 N·m, cuts in at 1 rad/s and is rated 60 W; its flywheel turns on a
/// frictionless hinge, so only the source can slow it. Each defect a bound excludes is worked in run log E1.</summary>
public sealed class ShaftSupplyTests(ITestOutputHelper output)
{
    private const float Efficiency = .8f, Torque = 10f, CutIn = 1f, Rating = 60f;
    /// <summary>The Joint Rest Error bound (Physics Core §7): a held load moving more has visibly slipped.</summary>
    private const float RestError = .0005f;

    /// <summary>A static anchor owning a flywheel of <paramref name="inertia"/> kg·m² turning at <paramref name="spin"/> rad/s about its
    /// frictionless hinge, and the source that flywheel pays. A finite <paramref name="stopAt"/> (rad) is the hinge's upper travel stop.</summary>
    private sealed class Rig
    {
        public LawScene Scene { get; } = new(bench: false);
        public GpuBodyId Rotor { get; }
        public ElectricalSourceDeclaration Source { get; }
        public GpuBodyId Load { get; }
        private readonly float _inertia, _spin;

        public Rig(float inertia, float spin, float? stopAt = null)
        {
            (_inertia, _spin) = (inertia, spin);
            var free = new LawMaterial(0f, .1f, 0f, 0f);
            var anchor = Scene.StaticBox(Vector3.Zero, new(.1f));
            Rotor = Scene.Sphere(Vector3.Zero, .04f, 1f, free, Vector3.Zero, new(0f, 0f, spin), 0f, 0f);
            Scene.DeclareMassFrame(Rotor, new(inertia));
            Scene.Own(Rotor, anchor);
            var shaft = Scene.Revolute(anchor, Rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, stopAt ?? MathF.PI, 0f,
                travel: stopAt is null ? RevoluteTravel.Continuous : RevoluteTravel.Limited);
            Source = Scene.ShaftSource(anchor, new(shaft, Torque, CutIn, Efficiency), Rating);
            Load = Scene.StaticBox(new(3f, 0f, 0f), new(.1f));
        }

        /// <summary>The kinetic energy (J) the flywheel has lost since the start.</summary>
        public double Loss(LawState state) =>
            .5 * _inertia * ((double)_spin * _spin - (double)state[Rotor].Angular.Z * state[Rotor].Angular.Z);

        /// <summary>An empty store of <paramref name="capacity"/> J that takes up to 100 W, more than the source's rating.</summary>
        public Rig Charging(float capacity)
        {
            Scene.StoreConsumer(Load, Source, Scene.EnergyStore(Load, capacity, 0f, 100f));
            return this;
        }

        public Rig Drawing(float watts)
        {
            Scene.StandingDraw(Load, Source, watts);
            return this;
        }
    }

    private static ElectricalSourceRead Read(LawState state) => PhysicsGpuAbi.ReadElectrical(state.World)[0];
    private static float Stored(LawState state) => Assert.Single(PhysicsGpuAbi.ReadEnergyStores(state.World)).Energy.Value;
    private static bool Turns(LawState state, Rig rig) => MathF.Abs(state[rig.Rotor].Angular.Z) >= CutIn;

    // SS1. A 200 J flywheel charges an empty 100 J store for 1 s: the store gains 0.8 of what the flywheel loses. The ratio's band is half
    // the gap from 0.80 to each defect: a source that ignores its efficiency gains all of the loss (1.0), one that applies it twice 0.64.
    // Nothing is delivered on credit: the gain exceeds 0.8 of the loss by at most the last substep's delivery, 60 W ÷ 480 Hz = 0.125 J,
    // whose brake falls in the next substep, and 0.025 J of solver rounding.
    [Fact]
    public void AFlywheelChargingAStorePaysForEachJouleWithItsShaftWork()
    {
        var rig = new Rig(1f, 20f).Charging(100f);
        var end = rig.Scene.Admit().Step(120, supplied: true);
        var (gain, loss) = (Stored(end), rig.Loss(end));
        output.WriteLine($"gain {gain:F3} J, loss {loss:F3} J, ratio {gain / loss:F4}");
        Assert.True(gain > 30f, $"precondition: the source delivered only {gain} J in 1 s of a 60 W rating");
        Assert.InRange(gain / loss, .72, .89);
        Assert.True(gain <= .8 * loss + .15, $"the store gained {gain} J from a {loss} J loss");
    }

    // SS2. Below its rating the source delivers what is drawn and no more: a 30 W lamp on a 6 rad/s shaft, which could give 48 W, takes
    // 30 J in 1 s, and the shaft gives up 30 ÷ 0.8 = 37.5 J. 2 % admits the start-up tick (0.8 %); the defects are far outside it: a brake
    // that ignores the efficiency takes 30 J, one that applies it twice 46.9 J, and one that brakes at the rating 75 J.
    [Fact]
    public void ABelowRatedDrawBrakesTheShaftByItsPowerOverEfficiency()
    {
        var rig = new Rig(100f, 6f).Drawing(30f);
        var delivered = 0f;
        var end = rig.Scene.Admit().Step(120, (_, state) => delivered += Read(state).Debit.Value, supplied: true);
        output.WriteLine($"delivered {delivered:F3} J, loss {rig.Loss(end):F3} J");
        Assert.InRange(delivered, 30f * .98f, 30f * 1.02f);
        Assert.InRange(rig.Loss(end), 37.5 * .98, 37.5 * 1.02);
    }

    // SS3. Cut-in is a threshold on speed: a heavy shaft at 0.95 rad/s supplies a 5 W lamp nothing and reads unavailable on every tick; at
    // 1.05 rad/s it reads available from the first committed tick and supplies 5 J in 1 s, 2 % admitting the unsupplied first tick
    // (failures: no cut-in, or a cut-in on the wrong side of the declared speed). Neither is available before its shaft has turned.
    [Theory]
    [InlineData(.95f, false)]
    [InlineData(1.05f, true)]
    public void AShaftBelowCutInSuppliesNothingAndAboveItSuppliesItsDraw(float spin, bool supplies)
    {
        var world = new Rig(1000f, spin).Drawing(5f).Scene.Admit();
        Assert.False(PhysicsGpuAbi.ReadElectrical(world.Admitted)[0].Available, "the source is available before any tick");
        var delivered = 0f;
        world.Step(120, (tick, state) =>
        {
            var source = Read(state);
            Assert.True(source.Available == supplies, $"tick {tick}: at {spin} rad/s the source reads available {source.Available}");
            delivered += source.Debit.Value;
        }, supplied: true);
        if (supplies) Assert.InRange(delivered, 5f * .98f, 5f * 1.02f);
        else Assert.Equal(0f, delivered);
    }

    // SS4. A generator is not a battery: a flywheel charges a store until it runs into its hinge's travel stop, and from the first tick that
    // commits the shaft below cut-in the store gains nothing on any later tick (failure: a source that pays from work banked earlier).
    [Fact]
    public void AShaftStoppedByATravelStopStopsCharging()
    {
        var rig = new Rig(1f, 20f, stopAt: 2f).Charging(100f);
        float? stopped = null;
        rig.Scene.Admit().Step(120, (tick, state) =>
        {
            var stored = Stored(state);
            if (stopped is { } held) Assert.True(stored == held, $"tick {tick}: the stopped shaft's store went from {held} to {stored} J");
            else if (!Turns(state, rig)) stopped = stored;
        }, supplied: true);
        Assert.True(stopped > 1f, $"precondition: the turning shaft charged the store before it stopped ({stopped} J)");
    }

    // SS5. The shaft pays for work, not for being connected. With nothing drawn, a 20 rad/s flywheel keeps 99 % of its speed for 2 s and
    // the source debits nothing. A drive that holds a 1 kg load still does no work, so it costs the shaft nothing either (failure: braking
    // by the power granted, 60 W, which halves the speed in 2 s). The Run's first tick is unsupplied, so the drive catches the load after
    // it has fallen under 1 mm, a miss its arrival rule leaves (Constraints §2); from 0.25 s on the load stays within the rest error of
    // where it was caught, still under 1 mm down (failure: a drive the source does not hold up, which falls metres).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithNoDebitTheShaftKeepsItsSpeed(bool holding)
    {
        var rig = new Rig(1f, 20f);
        var load = default(GpuBodyId);
        if (holding)
        {
            var at = new Vector3(0f, 5f, 0f);
            var frame = rig.Scene.StaticBox(at, new(.1f));
            load = rig.Scene.Box(at, new(.1f), 1f, LawMaterial.Domino);
            var joint = rig.Scene.Prismatic(frame, load, ConstraintFrame.Identity, ConstraintFrame.Identity, -1.5f, .1f, 0f, 0f,
                ConnectedCollision.Disabled);
            rig.Scene.Drive(joint, 0f, 1f, 10f, 20f, 1e6f);
            rig.Scene.Consumer(frame, rig.Source, SupplyConsumer.Prismatic(joint));
        }
        var world = rig.Scene.Admit();
        var caught = default(Vector3);
        var end = world.Step(240, (tick, state) =>
        {
            if (!holding) { Assert.Equal(0f, Read(state).Debit.Value); return; }
            if (tick == 30) caught = state[load].Position;
            if (tick >= 30)
                Assert.True(Vector3.Distance(caught, state[load].Position) <= RestError &&
                    Vector3.Distance(world.Initial(load).Position, state[load].Position) <= 2f * RestError,
                    $"tick {tick}: the held load, caught at {caught}, is at {state[load].Position}");
        }, supplied: true);
        output.WriteLine($"flywheel at {end[rig.Rotor].Angular.Z:F4} rad/s");
        Assert.True(end[rig.Rotor].Angular.Z >= .99f * 20f, $"the flywheel slowed to {end[rig.Rotor].Angular.Z} rad/s");
    }

    // SS6. When the brake is at its torque limit, work it could not take in one substep is taken later, not forgiven. A 0.5 kg·m² shaft at
    // 7.5 rad/s, where 10 N·m just carries the 60 W rating, slows to cut-in while charging: the store's gain is at most 0.8 of the
    // shaft's loss. E1's recursion gives -0.03 J with the remainder carried and +0.34 J with it dropped; 0.06 J lies between.
    [Fact]
    public void ACappedBrakeCarriesItsRemainderUntilCutIn()
    {
        var rig = new Rig(.5f, 7.5f).Charging(100f);
        (float Gain, double Loss)? atCutIn = null;
        rig.Scene.Admit().Step(120, (_, state) =>
        {
            if (atCutIn is null && !Turns(state, rig)) atCutIn = (Stored(state), rig.Loss(state));
        }, supplied: true);
        Assert.True(atCutIn is { Gain: > 5f }, $"precondition: the shaft charged the store and slowed below cut-in ({atCutIn})");
        var (gain, loss) = atCutIn!.Value;
        output.WriteLine($"gain {gain:F3} J, loss {loss:F3} J, excess {gain - .8 * loss:F4} J");
        Assert.True(gain <= .8 * loss + .06, $"the store gained {gain} J from a {loss} J loss");
    }

    // SS7. A shaft that can carry the rating supplies the rating whatever the simulation rate: a 20 kJ flywheel delivers 60 J in 1 s, less
    // only the unsupplied first tick, at 60, 120 and 240 Hz alike (failure: an offer reduced by the brake work still in flight, which
    // delivers 0.89, 0.80 and 0.67 of the rating). 1 % is solver rounding; the three agree within 2 %, the 60 Hz first tick's own share.
    [Fact]
    public void SaturatedDeliveryIsThePowerLimitAtEveryCadence()
    {
        var delivered = new[] { SimulationCadence.Hz60, SimulationCadence.Hz120, SimulationCadence.Hz240 }.Select(cadence =>
        {
            var world = new Rig(100f, 20f).Charging(1000f).Scene.Admit(cadence);
            var joules = Stored(world.Step(world.TicksPerSecond, supplied: true));
            output.WriteLine($"{cadence}: {joules:F3} J");
            Assert.InRange(joules, Rating * (1f - 1f / world.TicksPerSecond) * .99f, Rating * 1.0001f);
            return joules;
        }).ToArray();
        Assert.True(delivered.Max() - delivered.Min() <= .02f * Rating, $"delivery depends on the cadence: {string.Join(", ", delivered)} J");
    }

    // SS8. A drive that moves is paid by the shaft: a 2 rad/s drive working against 1 N·m of hinge friction for 1 s debits the source, and
    // the flywheel loses that debit ÷ 0.8 (failures: a drive's work never reaching the brake, no loss at all; the efficiency ignored, a
    // loss equal to the debit, 20 % under). 5 % is a quarter of the nearer gap.
    [Fact]
    public void AMovingDrivesDebitsBrakeTheShaft()
    {
        var rig = new Rig(10f, 20f);
        var frame = rig.Scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var driven = rig.Scene.Sphere(new(0f, 5f, 0f), .04f, 1f, new(0f, .1f, 0f, 0f), Vector3.Zero, Vector3.Zero, 0f, 0f);
        rig.Scene.DeclareMassFrame(driven, new(.05f));
        var joint = rig.Scene.Revolute(frame, driven, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 1f,
            travel: RevoluteTravel.Continuous);
        rig.Scene.RevoluteDrive(joint, 2f, 5f, 4f);
        rig.Scene.Consumer(frame, rig.Source, SupplyConsumer.Revolute(joint));
        var debited = 0f;
        var end = rig.Scene.Admit().Step(120, (_, state) => debited += Read(state).Debit.Value, supplied: true);
        output.WriteLine($"debited {debited:F4} J, loss {rig.Loss(end):F4} J, driven at {end[driven].Angular.Z:F3} rad/s");
        Assert.True(debited > 1f, $"precondition: the drive did only {debited} J of paid work");
        Assert.InRange(rig.Loss(end), debited / .8 * .95, debited / .8 * 1.05);
    }

    // SS11. A shaft-paid jet and a shaft-paid source use one row law on two shafts, and each shaft pays only its own: with both running for
    // 0.5 s, each shaft loses within 2 % of what it loses with the other idle (failure: the jet's 20 W of braking credited to the source,
    // which then brakes its own shaft about 20 W short of the 37.5 W it owes for a 30 W draw).
    [Fact]
    public void AShaftPaidJetAndAShaftSourceEachBrakeTheirOwnShaft()
    {
        static (double Source, double Jet) Losses(bool draws, bool blows)
        {
            const float inertia = .5f, spin = 15f;
            var rig = new Rig(1f, 20f);
            if (draws) rig.Drawing(30f);
            var nozzle = rig.Scene.StaticBox(new(0f, 8f, 0f), new(.05f));
            var rotor = rig.Scene.Sphere(new(0f, 8f, 0f), .04f, 1f, new(0f, .1f, 0f, 0f), Vector3.Zero, new(0f, 0f, spin), 0f, 0f);
            rig.Scene.DeclareMassFrame(rotor, new(inertia));
            rig.Scene.Own(rotor, nozzle);
            var shaft = rig.Scene.Revolute(nozzle, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
                travel: RevoluteTravel.Continuous);
            if (blows)
                rig.Scene.ShapedShaftAirflow(nozzle, shaft, 4f, 20f, Vector3.UnitX, reach: 1f, terminalRadius: .25f, flowSpeed: 5f,
                    maximumForce: 5f, maximumPower: 20f, rig.Scene.ColliderOf(rotor));
            var end = rig.Scene.Admit().Step(60, supplied: true);
            var left = (double)end[rotor].Angular.Z;
            return (rig.Loss(end), .5 * inertia * ((double)spin * spin - left * left));
        }
        var (source, jet, both) = (Losses(true, false).Source, Losses(false, true).Jet, Losses(true, true));
        Assert.True(source > 5 && jet > 5, $"precondition: each shaft pays alone ({source} J, {jet} J)");
        Assert.InRange(both.Source, source * .98, source * 1.02);
        Assert.InRange(both.Jet, jet * .98, jet * 1.02);
    }

    // The owed work and the offer are part of the committed world, so a tick the device discards and advances again is paid once: with every
    // tenth tick discarded, the flywheel loses what it loses without (failure: a discarded tick's 0.5 J billed again, 7.5 J more).
    [Fact]
    public void ADiscardedTickIsPaidOnce()
    {
        double Lost(Func<int, bool>? discard)
        {
            var rig = new Rig(1f, 20f).Charging(100f);
            return rig.Loss(rig.Scene.Admit().Step(120, supplied: true, discard: discard));
        }
        var (plain, retried) = (Lost(null), Lost(tick => tick % 10 == 0));
        Assert.True(Math.Abs(plain - retried) < .05, $"the flywheel lost {plain} J, but {retried} J when ticks were discarded");
    }

    // SS9 at admission. A shaft that could create energy, never brake or never cut in is refused with its reason; the edges of each domain
    // are admitted. A source never brakes a shaft another part owns, and only a shaft-paid source carries a shaft.
    [Fact]
    public void OutOfDomainShaftSourcesAreRefusedAtAdmission()
    {
        static void Admit(float torque = Torque, float cutIn = CutIn, float efficiency = Efficiency, bool owned = true)
        {
            var scene = new LawScene(bench: false);
            var anchor = scene.StaticBox(Vector3.Zero, new(.1f));
            var rotor = scene.Sphere(Vector3.Zero, .04f, 1f, new(0f, .1f, 0f, 0f), Vector3.Zero, Vector3.Zero, 0f, 0f);
            if (owned) scene.Own(rotor, anchor);
            var shaft = scene.Revolute(anchor, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
                travel: RevoluteTravel.Continuous);
            scene.ShaftSource(anchor, new(shaft, torque, cutIn, efficiency), Rating);
            scene.Admit();
        }
        static void Refused(AdmissionRefusal reason, Action admit) =>
            Assert.Equal(reason, Assert.Throws<AdmissionRefusedException>(admit).Reason);

        Admit();
        Admit(cutIn: 128f, efficiency: 1f);
        foreach (var efficiency in new[] { 0f, 1.5f, float.NaN })
            Refused(AdmissionRefusal.ShaftSourceEfficiencyOutsideRange, () => Admit(efficiency: efficiency));
        foreach (var torque in new[] { 0f, float.PositiveInfinity })
            Refused(AdmissionRefusal.ShaftSourceTorqueOutsideRange, () => Admit(torque: torque));
        foreach (var cutIn in new[] { 0f, 129f })
            Refused(AdmissionRefusal.ShaftSourceCutInOutsideRange, () => Admit(cutIn: cutIn));
        Assert.Throws<ArgumentException>(() => Admit(owned: false));

        static void Validate(ElectricalSourcePayment payment, float capacity, ElectricalShaftPayment? shaft) =>
            ElectricalSourceDeclaration.ValidateSource(payment, new(capacity), new(Rating), 0f, ElectricalEnable.Enabled, shaft);
        var ratings = new ElectricalShaftPayment(new(1), Torque, CutIn, Efficiency);
        Validate(ElectricalSourcePayment.Shaft, 0f, ratings);
        Assert.Throws<ArgumentException>(() => Validate(ElectricalSourcePayment.Shaft, 0f, null));
        Assert.Throws<ArgumentException>(() => Validate(ElectricalSourcePayment.Shaft, 100f, ratings));
        Assert.Throws<ArgumentException>(() => Validate(ElectricalSourcePayment.Store, 100f, ratings));
        Assert.Throws<ArgumentException>(() => Validate(ElectricalSourcePayment.Unlimited, 0f, ratings));
    }

    // SS9 at decode. An admitted shaft source's row reads back; the same row naming no revolute, delivering more than its shaft gives up, or
    // relabelled Unlimited while it still names a shaft is refused (failure: a corrupted row that brakes nothing or creates energy).
    [Fact]
    public void AnInconsistentShaftRowIsRefusedAtDecode()
    {
        var rig = new Rig(1f, 20f);
        var world = rig.Scene.Admit();
        byte[] With(int field, uint word)
        {
            var bytes = (byte[])world.Admitted.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(world.Scene.Layout.GetElectricalSourceOffset(rig.Source.Id) + field), word);
            return bytes;
        }
        Assert.Equal(ElectricalSourcePayment.Shaft, PhysicsGpuAbi.ReadElectrical(world.Admitted)[0].Payment);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadElectrical(With(PhysicsGpuAbi.ElectricalSourceShaftCoordinateOffset, 1)));
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadElectrical(
            With(PhysicsGpuAbi.ElectricalSourcePaymentOffset, (uint)ElectricalSourcePayment.Unlimited)));
        Assert.Throws<AdmissionRefusedException>(() => PhysicsGpuAbi.ReadElectrical(
            With(PhysicsGpuAbi.ElectricalSourceShaftEfficiencyOffset, BitConverter.SingleToUInt32Bits(1.5f))));
    }

    // SS10. The declared shaft (its hinge and four distinct ratings) reaches the worker unchanged in the compiled scene, and the committed
    // offer and owed work reach the page unchanged in the read (failure: a field dropped or two fields crossed, which would run another
    // generator than the one placed).
    [Fact]
    public async Task AShaftSourceRoundTripsThroughTheWire()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        using var declared = DeclaredPhysics.Scoped([GeneratorPackage()]);
        using var ports = DeclaredPorts.Scoped(ElementPortCatalogue.FromBundle(DeclaredPhysics.Entries.Values));
        var construction = Machine();
        var scene = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(101, 206), new(7));
        var builder = new FlatBufferBuilder(1024);
        builder.Finish(WorkshopWireFlatBuffers.EncodeCompiledScene(builder, scene).Value);
        var decoded = WorkshopWireFlatBuffers.DecodeCompiledScene(
            CuriousContraptions.Wire.CompiledSceneRecord.GetRootAsCompiledSceneRecord(new ByteBuffer(builder.SizedByteArray())));
        var source = Assert.Single(decoded.Physics.Electrical.Sources.ToArray(), value => value.Owner == Generator);
        Assert.Equal((ElectricalSourcePayment.Shaft, new Watts(20f)), (source.Payment, source.MaximumPower));
        Assert.Equal(new ElectricalShaftPayment(construction.Instances.Identities[Generator].Hinges[0].Joint, 10f, 1f, .8f), source.Shaft);
        Assert.Null(Assert.Single(decoded.Physics.Electrical.Sources.ToArray(), value => value.Owner == Battery).Shaft);

        var read = new ElectricalSourceRead(new(1), new(41), new(0f, 0f), new(.25f), ElectricalEnable.Enabled, 3, new(0f),
            ElectricalSourcePayment.Shaft) { ShaftOffer = new(.5f), ShaftOwed = new(.125f) };
        Assert.Equal(read, WorkshopWireFlatBuffers.DecodeResponse(
            WorkshopWireFlatBuffers.EncodeResponse(SupplyDemandTests.ReadResponse(read))).Read.Electrical[0]);
    }

    private static readonly GpuBodyId Battery = new(1), Turning = new(2), Generator = new(3), Lit = new(4);

    /// <summary>A generator as a package declares it: the Motor's housing, rotor and bearing without its drive, turned through a DriveIn rim
    /// and supplying a 20 W, 10 N·m, 1 rad/s, 0.8 shaft source. It passes bundle validation and the bundle's own JSON.</summary>
    private static BundleEntry GeneratorPackage()
    {
        var motor = TestBundle.Entry(new PartId("motor"));
        var rim = motor.Ports.Single(port => port.Domain == SimulationDomain.Mechanical);
        var entry = motor with
        {
            Metadata = motor.Metadata with
            {
                Id = "unfamiliar_shaft_source",
                Parameters =
                [
                    new("rating", ParameterUnit.Watt, ParameterKind.Real, 1f, 200f, 20f, []),
                    new("brake", ParameterUnit.NewtonMetre, ParameterKind.Real, .1f, 100f, 10f, []),
                    new("cut_in", ParameterUnit.RadianPerSecond, ParameterKind.Real, .1f, 20f, 1f, []),
                    new("efficiency", ParameterUnit.None, ParameterKind.Real, .1f, 1f, .8f, []),
                    new("enabled", ParameterUnit.None, ParameterKind.Choice, 0f, 1f, 1f, ["Disabled", "Enabled"], RunEdit: ParameterRunEdit.RunControl),
                ],
            },
            Mechanical = motor.Mechanical! with { Hinges = [motor.Mechanical.Hinges[0] with { Drive = null }] },
            Electrical = new(new SupplyGraphDescriptor(
                [new SupplySourceDescriptor(new("source"), new SupplySourceShaftDescriptor(new(CoordinateKind.Revolute, 0), new("rating"),
                    new("brake"), new("cut_in"), new("efficiency"), new("enabled")))], [],
                [new(new PortId("Supply"), new(new("source"), SupplyTerminal.Output))])),
            Ports =
            [
                new(new PortId("Supply"), SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Supply"), null, new(.55f, 0f, 0f), Vector3.UnitX),
                rim with { Id = new("DriveIn"), Direction = PortDirection.Input, Role = PortRole.DriveIn, Presentation = new("DriveIn") },
            ],
            Presentation = motor.Presentation with { Bindings = [] },
        };
        Assert.Empty(BundleValidator.Validate([new("Generator", entry)]));
        return Assert.Single(BundleSchema.Read(BundleSchema.WriteEntries([entry])).Elements);
    }

    /// <summary>A Battery drives a Motor whose shaft turns the generator, and the generator alone supplies a second Motor.</summary>
    private static WorkshopConstruction Machine()
    {
        WorkshopGenericInstance Motor(GpuBodyId id, float x) => WorkshopInput.Generic(RuntimeTestServices.Bundle, new("motor"), id, x, 5, 0, 0, 0, 0, 1,
            new([new(new("speed"), 6f), new(new("torque"), 20f)]));
        return new(new(2), WorkshopCadenceSettings.Default(), new([PlacedParts.Battery(Battery, -6, 5, 0), Motor(Turning, -3),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new("unfamiliar_shaft_source"), Generator, 0, 5, 0, 0, 0, 0, 1,
                new([new(new("rating"), 20f), new(new("brake"), 10f), new(new("cut_in"), 1f), new(new("efficiency"), .8f), new(new("enabled"), 1f)])),
            Motor(Lit, 3)]))
        {
            Connections = new(
                new(Battery, new PortId("Supply"), Turning, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
                new(Turning, new PortId("Drive"), Generator, new PortId("DriveIn"), WorkshopConnectionDomain.Mechanical),
                new(Generator, new PortId("Supply"), Lit, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical))
        };
    }

    // A declared generator on the production device, whose candidate and read checks run on every tick. While the first Motor turns it, it
    // supplies the second Motor, which reaches its 6 rad/s (2 %, not visibly off), and it holds no balance. Switch the Battery off and the
    // shafts coast below cut-in within seconds: the generator reads unavailable and the second Motor is unsupplied and unpaid for the last
    // second (failure: a generator that goes on supplying with nothing turning it). Reset returns it to no offer and no owed work, and the
    // machine then runs as before.
    [Fact]
    public async Task ADeclaredGeneratorSuppliesAMotorOnlyWhileItsShaftIsTurned()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        using var declared = DeclaredPhysics.Scoped([GeneratorPackage()]);
        using var ports = DeclaredPorts.Scoped(ElementPortCatalogue.FromBundle(DeclaredPhysics.Entries.Values));
        var construction = Machine();
        await harness.Require(WorkshopCommandKind.Construct, construction);
        await harness.Run();
        var lit = construction.Instances.Identities[Lit].Hinges[0];
        ElectricalSourceRead Source()
        {
            var sources = harness.Committed.Electrical;
            return Enumerable.Range(0, sources.Count).Select(slot => sources[slot]).Single(source => source.Owner == Generator);
        }
        bool Supplied() => harness.Committed.Presentation.Actuators.ToArray().Single(row => row.Drive == SupplyConsumer.Revolute(lit.Joint)).SupplyClosed;
        float Spin()
        {
            Assert.True(harness.Committed.Bodies.TryGet(lit.Body, out var body));
            return body.AngularVelocity.Z;
        }
        async Task<float> Paid(int ticks)
        {
            var paid = 0f;
            for (var tick = 0; tick < ticks; tick++)
            {
                Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.AdvanceOne()).Outcome);
                paid += Source().Debit.Value;
            }
            return paid;
        }

        Assert.True(await Paid(240) > 0f, "the turned generator paid nothing");
        Assert.True(Source().Available && Supplied(), "the turned generator does not supply the second Motor");
        Assert.InRange(Spin(), 6f * .98f, 6f * 1.02f);
        Assert.Equal(new FiniteEnergyBalance(0f, 0f), Source().Balance);

        await harness.Require(WorkshopCommandKind.ConfigureRunControl,
            runControl: harness.RunControl(Battery, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Disabled)));
        await Paid(600);
        Assert.False(Source().Available || Supplied(), "the stopped generator still supplies the second Motor");
        Assert.Equal(0f, await Paid(120));

        await harness.Reset();
        Assert.Equal((0f, 0f, 0f), (Source().ShaftOffer.Value, Source().ShaftOwed.Value, Source().Debit.Value));
        await harness.Run();
        Assert.True(await Paid(240) > 0f && Supplied(), "after Reset the turned generator does not supply the second Motor");
        Assert.InRange(Spin(), 6f * .98f, 6f * 1.02f);
    }
}

internal sealed partial class LawScene
{
    /// <summary>An electrical source owned by <paramref name="owner"/> that <paramref name="shaft"/> pays (ENGINE-SUPPLY-SHAFT-SOURCE S1),
    /// rated <paramref name="power"/> W, and its supply graph source node.</summary>
    public ElectricalSourceDeclaration ShaftSource(GpuBodyId owner, ElectricalShaftPayment shaft, float power)
    {
        var source = new ElectricalSourceDeclaration(new(_next++), owner, new(0f), new(power), 0f, ElectricalEnable.Enabled,
            ElectricalSourcePayment.Shaft) { Shaft = shaft };
        _sources.Add(source);
        _supplyNodes.Add(new(new(_next++), owner, SupplyNodeKind.Source, source.Id));
        return source;
    }
}
