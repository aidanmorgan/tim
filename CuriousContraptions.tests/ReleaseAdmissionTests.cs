using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>Release admission (story ENGINE-ROW-KERNEL, the admission refusals; Multi-Domain §1, the TargetSpeed rule, conservative
/// settlement and inert store; Multi-Domain §4, rotary capture): each value outside its rule is refused with its typed
/// <see cref="AdmissionRefusal"/>, never clamped, and the nearest admitted value beside it is admitted (failure excluded: a value
/// outside an open bound clamped into it and run, a release paid for speed the clamp removes, or a sub-floor setting or an empty store
/// refused instead of acting as off). A <c>TargetSpeed</c> below the floor adds no release row, and a store of capacity 0 is inert.</summary>
public sealed class ReleaseAdmissionTests
{
    private static ContactWorkDeclaration Work(float target) => new(new(1), new(2), new(BodyTargetKind.AllDynamic, default), new(target),
        new(3), new(.05f), ContactWorkDeclaration.MinimumCooldownPhysicalSteps);

    private static FiniteWorkActuatorDeclaration Actuator(float target) => new(new(1), new(2), new(3), new(target), .02f);

    private static void Refused(AdmissionRefusal reason, Action admit) =>
        Assert.Equal(reason, Assert.Throws<AdmissionRefusedException>(admit).Reason);

    // The TargetSpeed rule, on both release kinds: below 0 (the negative f32 nearest 0), above the 64 m/s linear speed clamp (the f32
    // one step above 64 m/s, 64.0000076) and non-finite are refused with their reasons; 0 and 64 m/s, the nearest admitted values, are
    // admitted.
    [Theory]
    [InlineData(-1.4e-45f, AdmissionRefusal.NegativeTargetSpeed)]
    [InlineData(64.0000076f, AdmissionRefusal.TargetSpeedAboveClamp)]
    [InlineData(float.PositiveInfinity, AdmissionRefusal.NonFiniteTargetSpeed)]
    [InlineData(float.NegativeInfinity, AdmissionRefusal.NonFiniteTargetSpeed)]
    [InlineData(float.NaN, AdmissionRefusal.NonFiniteTargetSpeed)]
    public void AReleaseTargetOutsideItsRuleIsRefusedWithItsReason(float target, AdmissionRefusal reason)
    {
        Refused(reason, () => Work(target).Validate());
        Refused(reason, () => Actuator(target).Validate());
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1f / 128f)]
    [InlineData(64f)]
    public void TheNearestAdmittedTargetsAreAdmitted(float target)
    {
        Work(target).Validate();
        Actuator(target).Validate();
    }

    // Through scene admission: a world declaring a release with a refused target is refused with the same reason, before any state
    // exists (one rule, not a second check at the scene).
    [Fact]
    public void SceneAdmissionRefusesARefusedTargetWithItsReason()
    {
        var scene = new LawScene(false);
        var owner = scene.StaticBox(Vector3.Zero, new(1f, .1f, 1f));
        // Any material: the scene is refused before any state exists.
        scene.Sphere(new(0f, .3f, 0f), .1f, 1f, new LawMaterial(.05f, .1f, .6f, 0f), default, default, 0, 0);
        scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), 65f, 10f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        Refused(AdmissionRefusal.TargetSpeedAboveClamp, () => scene.Admit());
    }

    // The rotary capture response g is an open bound: 0 (and so below), and non-finite, are refused; the smallest positive f32 passes
    // the rule.
    [Theory]
    [InlineData(0f, AdmissionRefusal.NonPositiveCaptureResponse)]
    [InlineData(float.NaN, AdmissionRefusal.NonFiniteCaptureResponse)]
    [InlineData(float.PositiveInfinity, AdmissionRefusal.NonFiniteCaptureResponse)]
    public void ACaptureResponseOutsideItsOpenBoundIsRefused(float response, AdmissionRefusal reason)
    {
        Refused(reason, () => RotaryAirflowLaw.ValidateResponse(response));
        Refused(reason, () => RotaryAirflowLaw.Prepare([], .1f, response, 1f, 10f));
    }

    // The smallest positive g is admitted and runs (acceptance :4650): its capture's damping, p_max/g below cut-in or p·R(p, 0)/Ω at or
    // above it, exceeds f32 and is held at the largest f32, so a rotor turning at 1 rad/s under a jet (5 m/s, from a full 100 J store)
    // is held to its target rate Ω = g·R₀ ≈ 0: by the passive damper with a 2 N jet below a 10 N cut-in, by the active row with a 2 N
    // jet above a 1 N cut-in, and by the active row with a 0.4 N jet above a 0.25 N cut-in, where g·R₀ rounds to 0 in f32 and Ω is the
    // smallest positive f32 (failure excluded: an admitted value refused or faulting at its first substep, or a non-finite damping
    // reaching the solve). Over 0.25 s the rotor's spin stays finite and below the 0.02 rad/s rest threshold of Physics Core §7.
    [Theory]
    [InlineData(2f, 1f)]
    [InlineData(2f, 10f)]
    [InlineData(.4f, .25f)]
    public void TheSmallestPositiveCaptureResponseIsAdmittedAndRuns(float force, float cutIn)
    {
        RotaryAirflowLaw.ValidateResponse(float.Epsilon);
        var scene = new LawScene(false);
        var nozzle = scene.StaticBox(new(0, 5, 0), new(.05f));
        var support = scene.StaticBox(new(2, 5, 0), new(.05f));
        // A literal material (restitution 0.05, bounce threshold 0.1 m/s, μ 0.6), the Domino tile's.
        var rotor = scene.Sphere(new(2, 5, 0), .05f, 10, new LawMaterial(.05f, .1f, .6f, 0f), default, new(1, 0, 0), 0, 0);
        scene.DeclareMassFrame(rotor, new(.1f));
        scene.Own(rotor, support);
        var alongX = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        var hinge = scene.Revolute(support, rotor, new(Vector3.Zero, alongX), new(Vector3.Zero, alongX), -MathF.PI, MathF.PI, 0,
            travel: RevoluteTravel.Continuous);
        scene.RotaryCapture(support, support, hinge, float.Epsilon, .5f, cutIn, 10f,
            exclusions: [scene.ColliderOf(support), scene.ColliderOf(rotor)]);
        var store = scene.EnergyStore(nozzle, 100, 100);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), force, 5, power: force * 5);
        var spin = scene.Admit().Step(30)[rotor].Angular.X;
        Assert.True(float.IsFinite(spin), $"spin {spin}");
        Assert.InRange(spin, -.02f, .02f);
    }

    // The energy store capacity rule, for an energy store and an electrical source's store: below 0 (the negative f32 nearest 0) and
    // non-finite are refused. A capacity of 0 is admitted (inert): the capacity-0 energy store of ContactWorkKickTests' inert-store
    // Theory and the capacity-0 source of AChargeBindingOnAnInertSourceReadsZero each pass scene admission and run.
    [Theory]
    [InlineData(-1.4e-45f, AdmissionRefusal.NegativeStoreCapacity)]
    [InlineData(float.NaN, AdmissionRefusal.NonFiniteStoreCapacity)]
    [InlineData(float.PositiveInfinity, AdmissionRefusal.NonFiniteStoreCapacity)]
    public void AStoreCapacityOutsideItsRuleIsRefused(float capacity, AdmissionRefusal reason)
    {
        Refused(reason, () => new EnergyStoreDeclaration(new(1), new(2), new(capacity), new(0f), new(1f)).Validate());
        Refused(reason, () => ElectricalSourceDeclaration.ValidateSource(ElectricalSourcePayment.Store, new(capacity), new(10f), 0f, ElectricalEnable.Enabled));
    }

    // The energy store initial energy rule, through scene admission (ruling F5: the bundle no longer checks a store's amounts, so the
    // admission refusal is the one rule and it is typed): an initial energy one f32 step above the 10 J capacity (10.000001 J), below 0
    // and non-finite are refused with their reasons before any state exists, never clamped into the capacity (failure excluded: a store
    // starting with more energy than it holds, or a declaration refused with an untyped reason a caller cannot tell apart).
    [Theory]
    [InlineData(10.000001f, AdmissionRefusal.StoreInitialEnergyAboveCapacity)]
    [InlineData(-1.4e-45f, AdmissionRefusal.NegativeStoreInitialEnergy)]
    [InlineData(float.NaN, AdmissionRefusal.NonFiniteStoreInitialEnergy)]
    [InlineData(float.PositiveInfinity, AdmissionRefusal.NonFiniteStoreInitialEnergy)]
    public void SceneAdmissionRefusesAStoreInitialEnergyOutsideItsRule(float initial, AdmissionRefusal reason)
    {
        var scene = new LawScene(false);
        scene.EnergyStore(scene.StaticBox(Vector3.Zero, new(.1f)), 10f, initial);
        Refused(reason, () => scene.Admit());
    }

    // Boundaries: an initial energy of exactly the capacity and of 0 is admitted, and the store starts holding it.
    [Theory]
    [InlineData(10f)]
    [InlineData(0f)]
    public void AStoreStartingFullOrEmptyIsAdmittedWithItsInitialEnergy(float initial)
    {
        var scene = new LawScene(false);
        scene.EnergyStore(scene.StaticBox(Vector3.Zero, new(.1f)), 10f, initial);
        Assert.Equal(initial, Assert.Single(PhysicsGpuAbi.ReadEnergyStores(scene.Admit().Step(1).World)).Balance.Display);
    }

    // An expression only computes a store's capacity; the capacity rule alone refuses it (one rule): a Direct −1 J and the launch
    // balance of a −1 kg mass at 8 m/s evaluate to −1 J and −64 J, and the declaration refuses each NegativeStoreCapacity.
    [Fact]
    public void AnExpressionsCapacityIsRefusedOnlyByTheCapacityRule()
    {
        var parameters = new Dictionary<string, float>();
        foreach (var expression in new[] { EnergyExpression.Direct(MechanicalValue.Fixed(-1f)),
            EnergyExpression.Launch(MechanicalValue.Fixed(-1f), MechanicalValue.Fixed(8f)) })
            Refused(AdmissionRefusal.NegativeStoreCapacity, () =>
                new EnergyStoreDeclaration(new(1), new(2), new(expression.Evaluate(parameters)), new(0f), new(1f)).Validate());
    }

    // A charge binding on an electrical source of capacity 0, an inert store, reads 0 (epics.md, the cue; Multi-Domain §1, inert store);
    // the same binding on a full 1000 J source reads 1 (its remaining charge at or above the binding's half threshold) (failure excluded:
    // a charge cue lit for a store that can never pay, or a presentation fault on an admitted inert store).
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(1000f, 1f)]
    public async Task AChargeBindingOnAnInertSourceReadsZero(float capacity, float expected)
    {
        var scene = new LawScene(false);
        var owner = scene.StaticBox(Vector3.Zero, new(.1f));
        var source = scene.Source(owner, capacity: capacity);
        var world = scene.Admit();
        var charge = new CompiledPresentationBinding(PresentationProperty.LocalX, PresentationDriver.CommittedCharge,
            PresentationValueMapping.Identity, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace,
            .5f, 0f, null, SimulationEventKind.None, PresentationEventMagnitude.Any);
        CompiledPresentationTrack[] tracks = [new(new(CuriousContraptions.Presentation.AnimationTargets.DeclaredBase), owner, 0, charge, default, capacity, Source: source.Id)];
        var settings = WorkshopCadenceSettings.Default();
        var compiled = RuntimeTestServices.Core.CreateScene(new(1), new(1), settings, world.Scene,
            RuntimeTestServices.Core.CreateActivation([], []), tracks, world.Scene.Bodies.ToArray().Select(body => body.Id), []);
        await using var device = new WorkshopGpuDevice(new BrowserGpuTransport(new EventRingPublication()), world.Scene.Document);
        var admitted = await device.Admit(compiled, new(1), new WorkshopGpuProfile(settings.Simulation, settings.Physical, new(1)), new(1));
        device.Commit(new(1));
        var endpoint = new WorkshopResponse(default, WorkshopResponseKind.Read,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Running,
            admitted.Read with { Revision = new(1), Capture = new(WorkshopClockDomain.SimulationMonotonic, new(1), new(0), new(0)) },
            new(101, 206), new(1), new(1), new(1), new(1));
        var sample = Assert.Single(new WorkshopDeclaredPresentation(RuntimeTestServices.Animation, compiled, endpoint)
            .Advance(AnimationTestTime.Seconds(0)));
        Assert.Equal(expected, BitConverter.UInt32BitsToSingle(sample.Value.CanonicalBits));
    }

    // A ContactWork target below the 2⁻⁶ m/s floor, 0 and 2⁻⁷ m/s included, adds no release row: the 1 kg sphere landing at 1 m/s on its
    // e = 0 owner is a recorded Passive contact and stays at rest on it; at the floor, 2⁻⁶ m/s, the row is added and the sphere is
    // kicked off at the target (within 1 %, the story's speed tolerance) and the contact is Paid (Multi-Domain §1, TargetSpeed floor).
    // Failures excluded: a sub-floor target still kicking, the 2⁻⁷ m/s row Paid and leaving at 7.8 mm/s against rest within 1 mm/s; a
    // floor refusing its own value, the 2⁻⁶ m/s row Passive and at rest against 15.6 ± 0.16 mm/s.
    [Theory]
    [InlineData(0f, false)]
    [InlineData(1f / 128f, false)]
    [InlineData(1f / 64f, true)]
    public void AContactWorkTargetBelowTheFloorAddsNoRow(float target, bool kicked)
    {
        var scene = new LawScene(false);
        var owner = scene.StaticBox(Vector3.Zero, new(1f, .1f, 1f), material: new LawMaterial(0f, .5f, 0f, 0f));
        var ball = scene.Sphere(new(0f, .2f + .002f, 0f), .1f, 1f, new LawMaterial(0f, .5f, 0f, 0f), new(0f, -1f, 0f), default, 0f, 0f);
        scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, 10f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var state = scene.Admit().Step(2);
        var occurrence = Assert.Single(state.Interactions.Works.Values);
        Assert.Equal(kicked ? ContactWorkEffect.Paid : ContactWorkEffect.Passive, occurrence.Effect);
        if (kicked) Assert.Equal(target, state[ball].Velocity.Y, .01f * target);
        else Assert.InRange(state[ball].Velocity.Y, -1e-3f, 1e-3f);
    }

    // A FiniteWorkActuator on a store of capacity 0 is inert: a request on its seated load reads Uncharged and nothing moves (Multi-Domain
    // §1, inert store; the ContactWork side, kicks on capacity 0, 2⁻¹³², 2⁻¹³¹ and 2⁻²⁰ J, is ContactWorkKickTests').
    [Fact]
    public void AnActuatorOnAZeroCapacityStoreReadsUncharged()
    {
        var scene = new LawScene(false);
        var centre = new Vector3(0f, 3f, 0f);
        var frame = scene.StaticBox(centre, new(.1f), colliderOffset: new(0f, -2f, 0f));
        var payload = scene.Sphere(centre, .35f, 1f, new(0f, 0f, 0f, 0f), Vector3.Zero, Vector3.Zero, 0f, 0f);
        var actuator = scene.FiniteWork(frame, payload, 0f, 0f);
        var world = scene.Admit();
        var candidate = new byte[world.Admitted.Length];
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0f),
            new(new(1), frame, new(1), new(0, 0f), new(0f), ActivationCauseKind.Physical));
        var inputs = new PhysicsTickInputs([], [])
            { PhysicalRequests = [new(PhysicalRequestTarget.ForActuator(actuator), PhysicalRequestOperation.Release, occurrence)] };
        _ = new WorkshopPhysicsEngine().Advance(world.Admitted, candidate, inputs, PhysicsInteractionSnapshot.Empty);
        var release = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate));
        Assert.Equal((FiniteWorkRequestResult.Uncharged, 0u), (release.LastResult, release.OccurrenceCount));
        Assert.Equal(Vector3.Zero, LawState.Read(world.Scene, candidate, payload).Velocity);
    }
}
