using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>The <c>FiniteWorkActuator</c>'s timed release on a Run (Physics Core §5.5, finite-work actuator; Multi-Domain §1, drive
/// ledger): a request admitted in a substep adds one release row along the region's declared axis through the payload's centre of mass,
/// its impulse capped at the full store over the target, λ_cap = B ÷ (v_t + ε_v) (CAT-016 §9's rule; LawScene's actuator: 45 J,
/// 12 m/s, so 3.75 N·s), so λ = min(m_eff·(v_t − v_rel), λ_cap) and the payload leaves at v_rel + λ/m_eff relative to its frame. The
/// store is charged λ·J·v_after and debited the charge less the allowance λ·ε_v, never below 0 (a negative charge refills nothing), and
/// keeps the rest. No gravity; one tick of four substeps from the request. Tolerances: 0.01 m/s excludes a 1 cm aim displacement over a
/// one-second flight; 0.005 J excludes free energy enough to raise a 0.5 kg load by 1 mm (the existing mechanical-work allowance).</summary>
public sealed class FiniteWorkResponseTests
{
    private const float Target = 12f, SpeedAllowance = .01f, EnergyAllowance = .005f;

    private static ActivationOccurrence Occurrence(GpuBodyId frame) => new(ActivationOccurrenceKind.Contact, new(1), new(0, 0f),
        new(new(1), frame, new(1), new(0, 0f), new(0f), ActivationCauseKind.Physical));

    /// <summary>Advances one tick of <paramref name="world"/> with a release request on each of <paramref name="actuators"/>.</summary>
    private static (byte[] World, PhysicsInteractionSnapshot Interactions, WorkshopPhysicsEngine Engine) Release(LawWorld world, GpuBodyId frame,
        params FiniteWorkActuatorId[] actuators)
    {
        var candidate = new byte[world.Admitted.Length];
        var inputs = new PhysicsTickInputs(SupplyRoutes.Enables(world.Scene), SupplyRoutes.Open(world.Scene))
        {
            DriveStores = SupplyRoutes.NoStores(world.Scene),
            PhysicalRequests = [.. actuators.Select(actuator =>
                new PhysicalRequestInput(PhysicalRequestTarget.ForActuator(actuator), PhysicalRequestOperation.Release, Occurrence(frame)))]
        };
        var engine = new WorkshopPhysicsEngine(world.Scene.DrivenSurfaces.ToArray());
        var interactions = engine.Advance(world.Admitted, candidate, inputs, PhysicsInteractionSnapshot.Empty);
        _ = PhysicsGpuAbi.ValidateCandidate(candidate, world.Admitted, new(1), interactions, PhysicsInteractionSnapshot.Empty);
        return (candidate, interactions, engine);
    }

    public enum ResponseCase { Free, Carrier, Coupled, Capped, Held, Approaching, Depleted }

    // Free: 1 kg on a static frame leaves at 3.75 m/s, charged 14.06 J. Carrier: on a free 2 kg carrier (m_eff = 2/3 kg) the relative
    // speed is 5.625 m/s, the payload +3.75 and the carrier −1.875 m/s, charged 21.09 J, momentum conserved. Coupled: a 1 kg companion
    // locked to it along the axis (m_eff = 2 kg): both at 1.875 m/s, charged 7.03 J. Capped: 0.25 kg needs only 3 N·s to reach 12 m/s
    // and is charged 3 × 12 = 36 J. Held: a prismatic free across the axis holds it along it; that is no weld (ENGINE-JOINT-KINDS owns
    // the weld cases' NoResponse), so the request reads Fired, the load does not move along the axis and the store keeps exactly 45 J
    // (failure excluded: a guided load refused as if fixed, or a launcher drained by a shot a joint blocked). Approaching: 10 kg arriving
    // at 1 m/s against a 1 J store is slowed by λ = 1 J ÷ 12 m/s to 0.9917 m/s inward; its charge is negative and nothing is debited
    // (no regeneration). Depleted: an empty store reads Uncharged and nothing moves.
    [Theory]
    [InlineData(ResponseCase.Free)]
    [InlineData(ResponseCase.Carrier)]
    [InlineData(ResponseCase.Coupled)]
    [InlineData(ResponseCase.Capped)]
    [InlineData(ResponseCase.Held)]
    [InlineData(ResponseCase.Approaching)]
    [InlineData(ResponseCase.Depleted)]
    public void PaidReleaseUsesActualResponseAndExactStore(ResponseCase kind)
    {
        var scene = new LawScene(false);
        var material = new LawMaterial(0f, 0f, 0f, 0f);
        var centre = new Vector3(0f, 3f, 0f);
        var carrier = kind == ResponseCase.Carrier;
        var frame = carrier
            ? scene.Sphere(centre, .1f, 2f, material, Vector3.Zero, Vector3.Zero, 0f, 0f, new(0f, -2f, 0f))
            : scene.StaticBox(centre, new(.1f), material: material, colliderOffset: new(0f, -2f, 0f));
        var mass = kind == ResponseCase.Approaching ? 10f : kind == ResponseCase.Capped ? .25f : 1f;
        var initial = kind == ResponseCase.Approaching ? -1f : 0f;
        var payload = scene.Sphere(centre, .35f, mass, material, new(0f, initial, 0f), Vector3.Zero, 0f, 0f);
        // The admitted prismatic permits world Z travel and locks the launch direction Y.
        var jointRotation = new Quaternion(.5f, .5f, .5f, .5f);
        var jointFrame = new ConstraintFrame(Vector3.Zero, jointRotation);
        if (kind == ResponseCase.Held)
            scene.Prismatic(frame, payload, jointFrame, jointFrame, -1f, 1f, 0f, 0f, ConnectedCollision.Disabled);
        var companion = default(GpuBodyId);
        if (kind == ResponseCase.Coupled)
        {
            companion = scene.Sphere(centre, .2f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, 0f, new(2f, 0f, 0f));
            // This control declares a centred mass frame independently of its offset collision material.
            scene.DeclareMassFrame(companion, new(.1f), Vector3.Zero);
            scene.Prismatic(payload, companion, jointFrame, jointFrame, -1f, 1f, 0f, 0f, ConnectedCollision.Disabled);
        }
        var capacity = kind == ResponseCase.Approaching ? 1f : 45f;
        var stored = kind == ResponseCase.Depleted ? 0f : capacity;
        var actuator = scene.FiniteWork(frame, payload, capacity, stored);
        var world = scene.Admit();
        var (candidate, interactions, engine) = Release(world, frame, actuator);
        var release = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate));
        var store = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(candidate));
        var body = LawState.Read(world.Scene, candidate, payload);
        if (kind == ResponseCase.Depleted)
        {
            Assert.Equal((FiniteWorkRequestResult.Uncharged, 0u, 0f), (release.LastResult, release.OccurrenceCount, release.LastDebit.Value));
            Assert.Equal(stored, store.Energy.Value);
            Assert.Equal(Vector3.Zero, body.Velocity);
            return;
        }
        Assert.Equal((FiniteWorkRequestResult.Fired, 1u, payload), (release.LastResult, release.OccurrenceCount, release.LastPayload));
        if (kind == ResponseCase.Held)
        {
            // failure: a launch the joint did not hold → 3.75 m/s along the axis; correct 0 ± 0.01 m/s.
            Assert.InRange(MathF.Abs(body.Velocity.Y), 0f, SpeedAllowance);
            Assert.Equal((0f, 45f, 0f), (release.LastDebit.Value, store.Energy.Value, store.Released.Value));
            return;
        }
        if (kind == ResponseCase.Approaching)
        {
            // The 1 J store caps λ at 1 J ÷ 12 m/s = 0.083 N·s, slowing the 10 kg load by 0.0083 m/s. failure: no response → −1 m/s;
            // correct −0.9917 m/s ± 0.004 m/s (half the gap). Its charge λ·v_after is negative, so the intended debit is exactly zero
            // and the store keeps exactly 1 J (failure: a launcher paying for the slowing, or a negative charge refilling the store).
            Assert.InRange(body.Velocity.Y - -.9917f, -.004f, .004f);
            Assert.Equal((0f, 1f, 0f), (release.LastDebit.Value, store.Energy.Value, store.Released.Value));
            return;
        }
        // Speeds from the cap, 45 J ÷ 12 m/s = 3.75 N·s (the full store over the declared target; the 10⁻⁴ m/s drive residual in its
        // divisor moves it 0.0008 %, dropped): Free 3.75 m/s on 1 kg; Carrier +3.75 m/s and the 2 kg carrier −1.875 m/s; Coupled
        // 3.75 N·s over 2 kg, 1.875 m/s both; Capped: 0.25 kg reaches the declared 12 m/s target with 3 N·s, under the cap.
        var expected = kind switch { ResponseCase.Coupled => 1.875f, ResponseCase.Capped => 12f, _ => 3.75f };
        Assert.InRange(body.Velocity.Y - expected, -SpeedAllowance, SpeedAllowance);
        var partner = kind == ResponseCase.Coupled ? LawState.Read(world.Scene, candidate, companion).Velocity.Y : 0f;
        var frameSpeed = carrier ? LawState.Read(world.Scene, candidate, frame).Velocity.Y : 0f;
        if (kind == ResponseCase.Coupled) Assert.InRange(partner - 1.875f, -SpeedAllowance, SpeedAllowance);
        if (carrier)
        {
            Assert.InRange(frameSpeed - -1.875f, -SpeedAllowance, SpeedAllowance);
            Assert.InRange(body.Velocity.Y + 2f * frameSpeed, -3f * SpeedAllowance, 3f * SpeedAllowance);
        }
        // The debit is the release's work relative to its frame: the observed impulse (the axial momentum the payload, and the 1 kg
        // coupled companion, gained from rest) times the payload's axial speed relative to the frame after it. failure: a kinetic-energy
        // charge → 7.03 J on Free (correct 14.06 J); absolute instead of relative work → 14.06 J on Carrier (correct 21.09 J); the whole
        // store on Capped → 45 J (correct 36 J); Coupled correct 7.03 J. Within 0.005 J, which also holds the λ·ε_v = 0.0004 J
        // allowance the debit leaves out. The store releases exactly the row's debit and keeps the rest.
        var impulse = mass * body.Velocity.Y + partner;
        Assert.InRange(release.LastDebit.Value - impulse * (body.Velocity.Y - frameSpeed), -EnergyAllowance, EnergyAllowance);
        Assert.Equal(release.LastDebit.Value, store.Released.Value);
        Assert.InRange(store.Energy.Value - (capacity - release.LastDebit.Value), -EnergyAllowance, EnergyAllowance);
        // No input latch is retained by the physical evaluator itself.
        var next = new byte[candidate.Length];
        _ = engine.Advance(candidate, next, new PhysicsTickInputs(SupplyRoutes.Enables(world.Scene), SupplyRoutes.Open(world.Scene))
            { DriveStores = SupplyRoutes.NoStores(world.Scene) }, interactions);
        Assert.Equal(1u, Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(next)).OccurrenceCount);
    }

    // A payload seated in two regions is one payload (Physics Core §5.5: Busy when its occupant is the payload of a request admitted
    // earlier in the substep): two actuators on the same seated payload, requested in one substep, the first in canonical order fires and
    // the second reads Busy, debits nothing and keeps its own 45 J (failure excluded: one load launched, or paid for, twice).
    [Fact]
    public void OverlappingRegionsShareOnePayloadAndTheLaterRequestReadsBusy()
    {
        var scene = new LawScene(false);
        var centre = new Vector3(0f, 3f, 0f);
        var frame = scene.StaticBox(centre, new(.1f), colliderOffset: new(0f, -2f, 0f));
        var payload = scene.Sphere(centre, .35f, 1f, new(0f, 0f, 0f, 0f), Vector3.Zero, Vector3.Zero, 0f, 0f);
        var first = scene.FiniteWork(frame, payload, 45f, 45f);
        var second = scene.FiniteWork(frame, payload, 45f, 45f);
        var (candidate, _, _) = Release(scene.Admit(), frame, first, second);
        var actuators = PhysicsGpuAbi.ReadFiniteWorkActuators(candidate);
        Assert.Equal((FiniteWorkRequestResult.Fired, 1u), (actuators[0].LastResult, actuators[0].OccurrenceCount));
        Assert.Equal((FiniteWorkRequestResult.Busy, 0u, 0f), (actuators[1].LastResult, actuators[1].OccurrenceCount, actuators[1].LastDebit.Value));
        var stores = PhysicsGpuAbi.ReadEnergyStores(candidate);
        Assert.Equal((45f, 0f), (stores[1].Energy.Value, stores[1].Released.Value));
    }

    // A moving, spinning carrier with the region offset 0.25 m from its centre (and a centred control): the payload carried at the
    // carrier's rigid velocity has no axial speed relative to it, so the row's impulse is the cap, 3.75 N·s (the 12 m/s target needs
    // 12 ÷ (1 + 1/2 + |r × n|²/I) N·s, more); the payload's velocity changes by λ along the axis, the 2 kg carrier's by −λ/2 and its spin
    // (I = 2 kg·m²) by −(r × n)·λ/2; the relative axial speed is λ·(1 + 1/2 + |r × n|²/2); momentum and angular momentum are conserved
    // (within the summed speed allowances); the kinetic energy rises by the work λ·v_rel/2 and the store is debited the charge
    // λ·v_rel less the allowance (failure excluded: a moving launcher paying the absolute rather than the relative work, or a launcher
    // with no reaction).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MovingRotatingOffsetCarrierPaysRelativeWorkAndReceivesTheFullReaction(bool offset)
    {
        var fixture = new LawScene(false);
        var centre = new Vector3(0f, 3f, 0f);
        var arm = offset ? new Vector3(.25f, 0f, 0f) : Vector3.Zero;
        var translation = new Vector3(.4f, 0f, .2f);
        var spin = offset ? new Vector3(0f, 0f, .4f) : Vector3.Zero;
        var frame = fixture.Sphere(centre, .1f, 2f, new(0, 0, 0, 0), translation, spin, 0f, 0f, new(0f, -2f, 0f));
        fixture.DeclareMassFrame(frame, new(2f), Vector3.Zero);
        var carried = translation + Vector3.Cross(spin, arm);
        var payload = fixture.Sphere(centre + arm, .35f, 1f, new(0, 0, 0, 0), carried, Vector3.Zero, 0f, 0f);
        var actuator = fixture.FiniteWork(frame, payload, 45f, 45f, regionCentre: arm);
        var world = fixture.Admit();
        var (candidate, _, _) = Release(world, frame, actuator);
        var ball = LawState.Read(world.Scene, candidate, payload);
        var carrier = LawState.Read(world.Scene, candidate, frame);
        var cross = Vector3.Cross(arm, Vector3.UnitY);
        // The cap sets the impulse, 45 J ÷ 12 m/s = 3.75 N·s (the full store over the declared target; ε_v dropped, 0.0008 %),
        // observed as the 1 kg payload's axial momentum gain. failure: an impulse sized to the target instead of capped →
        // 12 ÷ (1.5 + |r × n|²/2) ≥ 7.8 N·s; correct 3.75 ± 0.01 N·s.
        var impulse = Vector3.Dot(ball.Velocity - carried, Vector3.UnitY);
        Assert.InRange(impulse - 3.75f, -SpeedAllowance, SpeedAllowance);
        Assert.InRange((ball.Velocity - carried - impulse * Vector3.UnitY).Length(), 0f, SpeedAllowance);
        Assert.InRange((carrier.Velocity - translation + impulse / 2f * Vector3.UnitY).Length(), 0f, SpeedAllowance);
        // The .01 rad/s angular allowance contributes at most .0025 m/s at the .25 m arm: 2.5 mm over one second.
        Assert.InRange((carrier.Angular - (spin - cross * (impulse / 2f))).Length(), 0f, SpeedAllowance);
        Assert.Equal(Vector3.Zero, ball.Angular);
        // The payload's axial speed after the release relative to the carrier's material point under it.
        var relative = Vector3.Dot(ball.Velocity - carrier.Velocity - Vector3.Cross(carrier.Angular, arm), Vector3.UnitY);
        var beforeEnergy = .5f * carried.LengthSquared() + translation.LengthSquared() + spin.LengthSquared();
        var afterEnergy = .5f * ball.Velocity.LengthSquared() + carrier.Velocity.LengthSquared() + carrier.Angular.LengthSquared();
        Assert.InRange(afterEnergy - beforeEnergy - impulse * relative / 2f, -EnergyAllowance, EnergyAllowance);
        Assert.InRange((ball.Velocity - carried + 2f * (carrier.Velocity - translation)).Length(), 0f, 3f * SpeedAllowance);
        // Angular momentum about the carrier's centre: the lever- and inertia-weighted speed allowances.
        Assert.InRange((Vector3.Cross(arm, ball.Velocity - carried) + 2f * (carrier.Angular - spin)).Length(), 0f,
            .25f * SpeedAllowance + 2f * SpeedAllowance);
        var release = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate));
        // failure: absolute instead of relative work → λ × the payload's axial speed, 3.75 × 3.85 = 14.4 J offset (3.75 × 3.75 =
        // 14.06 J centred); correct λ·v_rel = 3.75 × 5.74 = 21.5 J offset (3.75 × 5.625 = 21.09 J centred), within 0.005 J.
        Assert.InRange(release.LastDebit.Value - impulse * relative, -EnergyAllowance, EnergyAllowance);
        Assert.Equal(1u, release.OccurrenceCount);
    }

    // The target bounds the work: an incoming payload at or above the 12 m/s target reads SpeedLimited, nothing moves and nothing is
    // paid; at 11 m/s the row pays only the gap, λ = 1 N·s, the payload leaves at 12 m/s and the store is charged 1 × 12 = 12 J,
    // keeping 33 J (failure excluded: a launcher paying for speed the payload already had).
    [Theory]
    [InlineData(11f)]
    [InlineData(12f)]
    [InlineData(13f)]
    public void EligibleIncomingCapRefusesWithoutWorkWhileBelowCapUsesOnlyTheGap(float incoming)
    {
        var fixture = new LawScene(false);
        var centre = new Vector3(0f, 3f, 0f);
        var frame = fixture.StaticBox(centre, new(.1f), colliderOffset: new(0f, -2f, 0f));
        var payload = fixture.Sphere(centre, .35f, 1f, new(0, 0, 0, 0), incoming * Vector3.UnitY, Vector3.Zero, 0f, 0f);
        var actuator = fixture.FiniteWork(frame, payload, 45f, 45f, maximumRelativeSpeed: 16f);
        var world = fixture.Admit();
        var (candidate, _, _) = Release(world, frame, actuator);
        var body = LawState.Read(world.Scene, candidate, payload);
        var work = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate));
        var store = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(candidate));
        if (incoming >= Target)
        {
            Assert.Equal((FiniteWorkRequestResult.SpeedLimited, 0u, 0f), (work.LastResult, work.OccurrenceCount, work.LastDebit.Value));
            Assert.Equal(incoming, body.Velocity.Y);
            Assert.Equal((45f, 0f), (store.Energy.Value, store.Released.Value));
            return;
        }
        Assert.Equal(FiniteWorkRequestResult.Fired, work.LastResult);
        Assert.InRange(body.Velocity.Y - Target, -SpeedAllowance, SpeedAllowance);
        // The debit is the observed impulse, 1 kg × (v_after − 11 m/s), times v_after: 1 N·s × 12 m/s = 12 J. failure: the old kinetic
        // energy gain ½m(v_after² − 11²) → 11.5 J; correct 12 J within 0.005 J; the store keeps 45 J less the debit, 33 J.
        Assert.InRange(work.LastDebit.Value - 1f * (body.Velocity.Y - incoming) * body.Velocity.Y, -EnergyAllowance, EnergyAllowance);
        Assert.InRange(store.Energy.Value - (45f - work.LastDebit.Value), -EnergyAllowance, EnergyAllowance);
    }

    // A rope tie only resists pulling (epics.md, the actuator's rope-tie case): a taut tie to a static anchor behind the region holds
    // the fired load, the request reads Fired with an occurrence count of 1 and the store keeps exactly 45 J (the row is debited only
    // above its allowance λ·ε_v); a slack tie lets it leave at 3.75 m/s, charged 14.06 J (failure excluded: a launcher left short of a
    // full charge by a shot that did no work, or a slack rope holding a load).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TautTetherHoldsAFiredPayloadWhileSlackTetherLetsItLeave(bool taut)
    {
        var fixture = new LawScene(false);
        var frame = fixture.StaticBox(new(0f, 3f, 0f), new(.1f), colliderOffset: new(0f, -2f, 0f));
        var payload = fixture.Sphere(new(0f, 3f, 0f), .35f, 1f, new(0, 0, 0, 0), Vector3.Zero, Vector3.Zero, 0f, 0f);
        var anchor = fixture.StaticBox(new(0f, 1f, 0f), new(.1f));
        fixture.Tensile(anchor, payload, taut ? 2f : 3f);
        var actuator = fixture.FiniteWork(frame, payload, 45f, 45f);
        var world = fixture.Admit();
        var (candidate, _, _) = Release(world, frame, actuator);
        var work = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate));
        var store = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(candidate));
        var body = LawState.Read(world.Scene, candidate, payload);
        Assert.Equal((FiniteWorkRequestResult.Fired, 1u), (work.LastResult, work.OccurrenceCount));
        if (taut)
        {
            // failure: a taut tie that lets the load go → 3.75 m/s; correct 0 ± 0.01 m/s.
            Assert.InRange(MathF.Abs(body.Velocity.Y), 0f, SpeedAllowance);
            Assert.Equal((45f, 0f), (store.Energy.Value, store.Released.Value));
            return;
        }
        // The cap, 45 J ÷ 12 m/s = 3.75 N·s on the 1 kg load from rest (ε_v dropped, 0.0008 %), and the store releases its work, the
        // observed impulse m·v times v. failure: a slack tie holding the load → 0 m/s and 0 J; a kinetic-energy charge → 7.03 J;
        // correct 3.75 ± 0.01 m/s and 14.06 J within 0.005 J.
        Assert.InRange(body.Velocity.Y - 3.75f, -SpeedAllowance, SpeedAllowance);
        Assert.InRange(store.Released.Value - 1f * body.Velocity.Y * body.Velocity.Y, -EnergyAllowance, EnergyAllowance);
    }

    // The release along a region turned 45° pushes the 1 kg sphere into a wall (its axis (−s, s, 0), s = √½) whose normal row holds x, so
    // the row's J·v is s·v_y and its 3.75 N·s cap binds. Frictionless, v_y = λ·s and J·v = λ/2. With μ = 1 the contact sticks: the
    // friction impulse F = λ·s·f, f = 1/(1 + L²/I + 0.2²/I_rotor) (L = 0.349 m the wall-to-centre lever, I = 0.4·m·0.35², the driven
    // surface's 0.2 m travel per radian onto a rotor of I_rotor = 1 kg·m²), within μ·N = λ·s, so v_y = λ·s·(1 − f), the sphere spins at
    // L·F/I and the rotor at 0.2·F. Constraints do no work, so the kinetic energy of sphere and rotor is half the row's charge
    // λ·J·v = λ²·(1 − f)/2, and the store is debited that charge less the allowance (failure excluded: a launcher not paying for the spin
    // and the driven rotor it causes, or paying for motion a wall prevents).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ContactPaysForPayloadSpinAndAnIndirectDrivenRotor(bool friction)
    {
        var fixture = new LawScene(false);
        var centre = new Vector3(0, 3, 0);
        var material = new LawMaterial(0f, 0f, friction ? 1f : 0f, 0f);
        // A 1 mm seated overlap selects the existing closed contact row.
        var frame = fixture.StaticBox(centre, new(.1f, 2f, 2f), material: material, colliderOffset: new(-.449f, 0, 0));
        var payload = fixture.Sphere(centre, .35f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var rotorCentre = centre - 3 * Vector3.UnitY;
        var rotor = fixture.Sphere(rotorCentre, .1f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, 0f);
        fixture.DeclareMassFrame(rotor, Vector3.One);
        var shaft = fixture.Revolute(frame, rotor, new(-3 * Vector3.UnitY, Quaternion.Identity),
            new(Vector3.Zero, Quaternion.Identity), -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        fixture.DrivenSurface(frame, shaft, Vector3.UnitY, .2f);
        var actuator = fixture.FiniteWork(frame, payload, 45f, 45f,
            regionRotation: Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4f));
        var world = fixture.Admit();
        var (candidate, _, _) = Release(world, frame, actuator);
        var release = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate));
        Assert.Equal(FiniteWorkRequestResult.Fired, release.LastResult);
        var ball = LawState.Read(world.Scene, candidate, payload);
        var shaftBody = LawState.Read(world.Scene, candidate, rotor);
        const float inertia = .4f * .35f * .35f, lever = .449f - .1f, s = .70710677f;
        var fraction = friction ? 1f / (1f + lever * lever / inertia + .2f * .2f) : 0f;
        var cap = 45f / Target; // the full store over the declared target; ε_v dropped, 0.0008 %
        var frictionImpulse = cap * s * fraction;
        var charge = cap * cap * (1f - fraction) / 2f;
        Assert.InRange(ball.Velocity.X, -SpeedAllowance, SpeedAllowance); // the wall holds x
        Assert.InRange(ball.Velocity.Y - cap * s * (1f - fraction), -SpeedAllowance, SpeedAllowance);
        Assert.InRange(MathF.Abs(ball.Angular.Z) - lever * frictionImpulse / inertia, -.02f, .02f); // under 1° over half a second
        Assert.InRange(MathF.Abs(shaftBody.Angular.Z) - .2f * frictionImpulse, -.02f, .02f);
        var kinetic = .5f * ball.Velocity.LengthSquared() + .5f * inertia * ball.Angular.LengthSquared() +
            .5f * shaftBody.Angular.LengthSquared();
        Assert.InRange(kinetic - charge / 2f, -EnergyAllowance, EnergyAllowance);
        // Constraints do no work, so the debit is twice the kinetic energy of sphere and rotor launched from rest. failure: a launcher
        // paying only for the sphere's translation → 3.61 J with friction (correct 5.04 J); paying for motion the wall prevents →
        // λ²/m = 14.06 J (correct 7.03 J frictionless); within 0.01 J, twice the energy allowance on the doubled kinetic energy.
        Assert.InRange(release.LastDebit.Value - 2f * kinetic, -2f * EnergyAllowance, 2f * EnergyAllowance);
        if (!friction) Assert.Equal(Vector3.Zero, shaftBody.Angular);
    }

    // A region whose occupancy is unresolved (phase GeometryUnresolved) reads Obstructed before Uncharged (its 45 J store at 44 J) and
    // before Ambiguous (a full store with a second occupant, a 0.5 kg 0.25 m box, also in the region): the occupancy is resolved first;
    // nothing moves and nothing is paid (Physics Core §5.5 precedence; failure excluded: a launcher reporting a cause other than the
    // first one the player must fix). The unresolved body is a 6 m sleeve round the 0.625 m region, 0.9 to 1.5 mm clear of its 4 m² of
    // wall, more than one question can prove clear; its hole narrows below the region to the region's own radius, so it is not cleared
    // as a body in a hole.
    [Theory]
    [InlineData(44f, false)]
    [InlineData(45f, true)]
    public void AnUnresolvedOccupancyReadsObstructedBeforeUnchargedOrAmbiguous(float stored, bool secondOccupant)
    {
        var fixture = new LawScene(false);
        var frame = fixture.StaticBox(new(0f, 3f, 0f), new(.1f), colliderOffset: new(0f, -2f, 0f));
        var payload = fixture.Cylinder(new(0f, 3f, 0f), .375f, .4f, 1f, new(0, 0, 0, 0), new(.5f, .5f, .5f, .5f), gravity: 0f);
        fixture.DynamicHollow(ColliderShapeKind.Frustum, new(0f, 3f, 0f), Quaternion.Identity, .725f, new(.1f, 3f, .7274f),
            new(0, 0, 0, 0), 1f, new(3f, 1f, 3f));
        // The second occupant overlaps the region beside the payload, 10 mm clear of the cylinder's side (it started inside it at y 3.2).
        if (secondOccupant) fixture.Box(new(0f, 3.51f, 0f), new(.125f), .5f, new(0, 0, 0, 0), gravity: 0f);
        var actuator = fixture.FiniteWork(frame, payload, 45f, stored, regionHalfExtents: new(.625f, .55f, .625f), maximumWidth: 1.1f, containmentAllowance: 0f,
            targets: new(BodyTargetKind.AllDynamic, default));
        var world = fixture.Admit();
        var (candidate, _, _) = Release(world, frame, actuator);
        var work = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate));
        Assert.Equal((FiniteWorkRequestResult.Obstructed, 0u, 0f), (work.LastResult, work.OccurrenceCount, work.LastDebit.Value));
        Assert.Equal(ChamberPhase.GeometryUnresolved, Assert.Single(PhysicsGpuAbi.ReadChamberRegions(candidate)).Phase);
        Assert.Equal((stored, 0f), (Assert.Single(PhysicsGpuAbi.ReadEnergyStores(candidate)).Energy.Value,
            Assert.Single(PhysicsGpuAbi.ReadEnergyStores(candidate)).Released.Value));
        Assert.Equal(Vector3.Zero, LawState.Read(world.Scene, candidate, payload).Velocity);
    }
}
