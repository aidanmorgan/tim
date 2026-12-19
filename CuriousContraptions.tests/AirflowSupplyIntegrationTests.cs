using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

public sealed partial class AirflowRuntimeTests
{


    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void MixedChargingAndDirectPaymentsValidateTheirConnectedSummaries(bool enabled, bool reverse)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
        var cargo = scene.Sphere(new(1, 5, 0), .1f, 1000, LawMaterial.Domino, default, default, 0, 0);
        scene.AirflowTarget(cargo);
        var source = scene.LimitedSource(frame, 14400, 12000);
        for (var i = 0; i < 8; i++)
            scene.StoreConsumer(frame, source, scene.EnergyStore(frame, 10, 0, 1.2f));
        for (var i = 0; i < 32; i++) scene.ElectricalAirflow(frame, source, 4, 12);
        if (reverse) scene.ReverseResourceDeclarations();
        var world = scene.Admit();
        var input = new PhysicsTickInputs([enabled ? ElectricalEnable.Enabled : ElectricalEnable.Disabled], [])
        { AirflowEnabled = Enumerable.Repeat(true, 32).ToArray(), StorageRoutes = Enumerable.Repeat(true, 8).ToArray() };
        var candidate = new byte[world.Admitted.Length];
        var interactions = new WorkshopPhysicsEngine().Advance(world.Admitted, candidate, input, PhysicsInteractionSnapshot.Empty);
        PhysicsGpuAbi.ValidateCandidate(candidate, world.Admitted, new(1), interactions, PhysicsInteractionSnapshot.Empty);
        var payment = PhysicsGpuAbi.ReadElectrical(candidate)[0];
        var stores = PhysicsGpuAbi.ReadEnergyStores(candidate);
        var flows = PhysicsGpuAbi.ReadAirflow(candidate);
        // The source records payments exactly when it pays; how many a tick makes is the ledger's bookkeeping, so only their presence
        // is asserted.
        Assert.Equal(enabled, payment.Transactions > 0);
        Assert.Equal(enabled, LawState.Read(world.Scene, candidate, cargo).Velocity.X > 0);
        Assert.All(stores, store => Assert.Equal(enabled, store.CommitSupplied.Value > 0));
        Assert.All(flows, flow => Assert.Equal(enabled, flow.CommitWork.Value > 0));
        if (enabled)
        {
            // 32 sources at 4 N × 12 m/s = 48 W for 1/120 s (12.8 J) plus eight 1.2 W × 1/120 s = 0.01 J charges: 12.88 J. failure: a
            // grant of one 1/480 s substep's share → 3.22 J; [12.7, 12.9] J is far inside the 4.8 J half-gap.
            Assert.InRange(payment.Debit.Value, 12.7f, 12.9f);
            var delivered = stores.Sum(s => (double)s.CommitSupplied.Value) + flows.Sum(s => (double)s.CommitWork.Value);
            // failure: one 0.01 J store charge credited without its debit → 0.01 J; correct 0; ±0.001 J inside the 0.005 J half-gap.
            Assert.InRange(payment.Debit.Value - delivered, -.001, .001);
        }
        else Assert.Equal(0, payment.Debit.Value);
    }

    // The tick's supply step credits storage once, at tick start, before any substep (Multi-Domain §1, dt-scaled grants: grants are
    // made once at L2T; the four-substep phase and its same-phase credit are deleted). A 0.1 J store holding 0.08 J, charged at
    // 2.4 W from a source holding 0.02 J, is credited min(2.4 W × 1/120 s, 0.02 J headroom, 0.02 J balance) = 0.02 J at tick start,
    // so the release requested this tick sees a full charge and fires (failure excluded: a release refused as Uncharged by a store
    // its own tick's grant fills, or fired on a store it does not). The kick sets the 1 kg payload to its 0.2 m/s target within the
    // kernel residual ε_v = 10⁻⁴ m/s, charged λ·J·v_after = 0.2 N·s × 0.2 m/s and debited above its release allowance |λ|·ε_v
    // (Multi-Domain §1), 0.04 − 0.00002 = 0.03998 J, leaving 0.06002 J; the store-fed nozzle reaches no receiver and pays nothing.
    [Fact]
    public void TheTicksChargeCreditPrecedesItsReleaseAdmission()
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 3, 0), new(.1f), colliderOffset: new(0, -2, 0));
        var payload = scene.Sphere(new(0, 3, 0), .35f, 1, new(0, 0, 0, 0), default, default, 0, 0);
        var store = scene.EnergyStore(frame, .1f, .08f, 2.4f);
        var release = scene.FiniteWork(frame, payload, .1f, .08f, sharedStore: store, targetSpeed: .2f);
        var provider = scene.StaticBox(new(0, 8, 0), new(.1f));
        var supply = scene.LimitedSource(provider, .02f, 2.4f);
        scene.StoreConsumer(frame, supply, store);
        var nozzle = scene.StaticBox(new(0, 10, 0), new(.1f));
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true));
        var world = scene.Admit();
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0),
            new(new(1), frame, new(1), new(0, 0), new(0), ActivationCauseKind.Physical));
        var inputs = new PhysicsTickInputs([ElectricalEnable.Enabled], [])
        {
            AirflowEnabled = [true], StorageRoutes = [true],
            PhysicalRequests = [new(PhysicalRequestTarget.ForActuator(release), PhysicalRequestOperation.Release, occurrence)]
        };
        var candidate = new byte[world.Admitted.Length];
        var interactions = new WorkshopPhysicsEngine().Advance(world.Admitted, candidate, inputs, PhysicsInteractionSnapshot.Empty);
        _ = PhysicsGpuAbi.ValidateCandidate(candidate, world.Admitted, new(1), interactions, PhysicsInteractionSnapshot.Empty);
        var request = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate));
        Assert.Equal(FiniteWorkRequestResult.Fired, request.LastResult);
        // failure: a ½mv² charge → 0.02 J; correct λ·J·v_after = 0.2 N·s × 0.2 m/s = 0.04 J (less the 2e-5 J release allowance);
        // ±0.01 J at the half-gap.
        Assert.InRange(request.LastDebit.Value, .03f, .05f);
        // The kick reaches its 0.2 m/s target within the kernel residual ε_v = 10⁻⁴ m/s (Solver Annex); a missed kick leaves 0.
        Assert.InRange(LawState.Read(world.Scene, candidate, payload).Velocity.Y, .2f - .0001f, .2f + .0001f);
        var balance = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(candidate));
        // failure: no tick-start credit, so the release reads Uncharged and the store keeps 0.08 J → 0.08 J; correct
        // 0.08 + 0.02 − 0.04 = 0.06 J; ±0.01 J at the half-gap.
        Assert.InRange(balance.Energy.Value, .05f, .07f);
        // The store's credit and the battery's debit: failure: no tick-start credit → 0; correct min(2.4 W × 1/120 s, 0.02 J headroom,
        // 0.02 J balance) = 0.02 J; ±0.01 J at the half-gap.
        Assert.InRange(balance.Supplied.Value, .01f, .03f);
        Assert.InRange(PhysicsGpuAbi.ReadElectrical(candidate)[0].Debit.Value, .01f, .03f);
        Assert.Equal(0f, Assert.Single(PhysicsGpuAbi.ReadAirflow(candidate)).Work.Value);
    }



    [Theory]
    [InlineData(0u, true)]
    [InlineData(1u, true)]
    [InlineData(256u, false)]
    [InlineData(257u, false)]
    [InlineData(uint.MaxValue, false)]
    public void AvailabilityAdmissionValidatesTheFullRawDiscriminant(uint raw, bool valid)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
        var store = scene.EnergyStore(frame, 10, 10);
        scene.Airflow(frame, new(ContinuousWorkInputKind.Store, store, default, default, 0, true));
        var world = scene.Admit();
        var engine = new WorkshopPhysicsEngine();
        var candidate = new byte[world.Admitted.Length];
        var interactions = engine.Advance(world.Admitted, candidate,
            new PhysicsTickInputs([], []) { AirflowEnabled = [true] }, PhysicsInteractionSnapshot.Empty);
        var offset = world.Scene.World.AirflowSourceOffset(0);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(
            candidate.AsSpan(offset + PhysicsGpuAbi.AirflowAvailabilityOffset), raw);
        // No exposed receiver: either legal availability carries zero power; controls isolate the discriminant.
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(candidate.AsSpan(offset + PhysicsGpuAbi.AirflowObservedSpeedOffset), 0);
        if (valid)
            PhysicsGpuAbi.ValidateCandidate(candidate, world.Admitted, new(1), interactions, PhysicsInteractionSnapshot.Empty);
        else
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(candidate, world.Admitted,
                new(1), interactions, PhysicsInteractionSnapshot.Empty));
        Assert.Equal(10, PhysicsGpuAbi.ReadEnergyStores(world.Admitted)[0].Balance.Bulk);
        Assert.Equal(0f, PhysicsGpuAbi.ReadAirflow(world.Admitted)[0].CommitWork.Value);
    }

    public enum ObservationDamage { WorkDecreased, LossDecreased, WorkBeyondPower, ExcessPower, WrongFlowSpeed, UnavailablePower }

    [Theory]
    [InlineData(ObservationDamage.WorkDecreased)]
    [InlineData(ObservationDamage.LossDecreased)]
    [InlineData(ObservationDamage.WorkBeyondPower)]
    [InlineData(ObservationDamage.ExcessPower)]
    [InlineData(ObservationDamage.WrongFlowSpeed)]
    [InlineData(ObservationDamage.UnavailablePower)]
    public void WorkerBoundaryRejectsImpossibleContinuousWorkObservations(ObservationDamage damage)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
        var cargo = scene.Sphere(new(1, 5, 0), .1f, 1, LawMaterial.Domino, default, default, 0, 0);
        var store = scene.EnergyStore(frame, 10, 10);
        scene.Airflow(frame, new(ContinuousWorkInputKind.Store, store, default, default, 0, true));
        scene.AirflowTarget(cargo);
        var world = scene.Admit();
        var engine = new WorkshopPhysicsEngine();
        var inputs = new PhysicsTickInputs([], []) { AirflowEnabled = [true] };
        var first = new byte[world.Admitted.Length];
        var firstInteractions = engine.Advance(world.Admitted, first, inputs, PhysicsInteractionSnapshot.Empty);
        _ = PhysicsGpuAbi.ValidateCandidate(first, world.Admitted, new(1), firstInteractions, PhysicsInteractionSnapshot.Empty);
        var second = new byte[first.Length];
        var secondInteractions = engine.Advance(first, second, inputs, firstInteractions);
        _ = PhysicsGpuAbi.ValidateCandidate(second, first, new(2), secondInteractions, firstInteractions);
        var offset = world.Scene.World.AirflowSourceOffset(0);
        var field = damage switch
        {
            ObservationDamage.WorkDecreased or ObservationDamage.WorkBeyondPower => PhysicsGpuAbi.AirflowWorkOffset,
            ObservationDamage.LossDecreased => PhysicsGpuAbi.AirflowLossOffset,
            ObservationDamage.WrongFlowSpeed or ObservationDamage.UnavailablePower => PhysicsGpuAbi.AirflowObservedSpeedOffset,
            _ => PhysicsGpuAbi.AirflowObservedPowerOffset
        };
        // The source is rated at 108 W and 12 m/s; 100 J in a 1/120 s commit cannot be paid.
        var value = damage switch
        {
            ObservationDamage.WorkBeyondPower => 100f,
            ObservationDamage.ExcessPower => 216f,
            ObservationDamage.WrongFlowSpeed => 24f,
            _ => 0f
        };
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(second.AsSpan(offset + field), value);
        Assert.Throws<ArgumentException>(() =>
            PhysicsGpuAbi.ValidateCandidate(second, first, new(2), secondInteractions, firstInteractions));
        var preserved = Assert.Single(PhysicsGpuAbi.ReadAirflow(first));
        Assert.True(preserved.Work.Value > 0 && preserved.JetLoss.Value > 0);
        Assert.Equal(12f, preserved.FlowSpeed);
    }


    // A store's reservation order (Multi-Domain §1, drive ledger): an admitted FiniteWorkActuator release reserves its full shot at
    // the head of L2S, before the airflow step's sources share what is left in proportion to their requests (failure excluded: a jet
    // spending the charge a release needs, so the release reads Uncharged, a second release fired on the same full charge, or a split
    // that follows declaration order). Two releases toward 0.2 m/s and two jets, 4.8 N at 4 m/s and at 8 m/s, share one full 0.1 J
    // store. The first release fires and reserves the whole 0.1 J for the tick's first substep, so the second reads Uncharged and the
    // jets get nothing in that substep; the 1 kg payload leaves at 0.2 m/s, charged λ·J·v_after = 0.2 N·s × 0.2 m/s and debited above
    // its release allowance |λ|·ε_v, 0.04 − 0.00002 = 0.03998 J. In the second substep the jets request 4.8·4/480 = 0.04 J and
    // 4.8·8/480 = 0.08 J against the 0.06002 J left, so they share it 1 : 2 and empty the store; each jet's accepted impulse is its work
    // over its flow speed, a/12 N·s for both, on cargo of 1 kg and 2 kg. Declaration order reversed gives the same split. The former
    // phaseSupply cases charged the store mid-tick through the deleted four-substep supply phase; with grants made at tick start the full
    // store requests no charge, so that parameter named no behaviour left (the tick-start credit is
    // TheTicksChargeCreditPrecedesItsReleaseAdmission's, an electrically fed jet beside storage lanes MixedChargingAndDirectPayments…').
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DiscreteReleasePrecedesSharedContinuousJouleAllocation(bool reverseDeclarations)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 3, 0), new(.1f), colliderOffset: new(0, -2, 0));
        var otherFrame = scene.StaticBox(new(0, 3, 4), new(.1f), colliderOffset: new(0, -2, 0));
        var payload = scene.Sphere(new(0, 3, 0), .35f, 1, new(0, 0, 0, 0), default, default, 0, 0);
        var otherPayload = scene.Sphere(new(0, 3, 4), .35f, 1, new(0, 0, 0, 0), default, default, 0, 0);
        var store = scene.EnergyStore(frame, .1f, .1f, 2.4f);
        var firstRequest = scene.FiniteWork(frame, payload, .1f, .1f, sharedStore: store, targetSpeed: .2f);
        var secondRequest = scene.FiniteWork(otherFrame, otherPayload, .1f, .1f, sharedStore: store, targetSpeed: .2f);
        var firstNozzle = scene.StaticBox(new(0, 7, 0), new(.1f));
        var secondNozzle = scene.StaticBox(new(0, 7, 4), new(.1f));
        var firstCargo = scene.Sphere(new(1, 7, 0), .1f, 1, LawMaterial.Domino, default, default, 0, 0);
        var secondCargo = scene.Sphere(new(1, 7, 4), .1f, 2, LawMaterial.Domino, default, default, 0, 0);
        var input = new ContinuousWorkInput(ContinuousWorkInputKind.Store, store, default, default, 0, true);
        var firstFlow = scene.Airflow(firstNozzle, input, 4.8f, 4);
        var secondFlow = scene.Airflow(secondNozzle, input, 4.8f, 8);
        scene.AirflowTarget(firstCargo); scene.AirflowTarget(secondCargo);
        if (reverseDeclarations) scene.ReverseResourceDeclarations();
        var world = scene.Admit();
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0),
            new(new(1), frame, new(1), new(0, 0), new(0), ActivationCauseKind.Physical));
        var inputs = new PhysicsTickInputs([], [])
        {
            AirflowEnabled = Enumerable.Repeat(true, world.Scene.AirflowSources.Length).ToArray(),
            StorageRoutes = [],
            PhysicalRequests = [
                new(PhysicalRequestTarget.ForActuator(firstRequest), PhysicalRequestOperation.Release, occurrence),
                new(PhysicalRequestTarget.ForActuator(secondRequest), PhysicalRequestOperation.Release, occurrence)]
        };
        var candidate = new byte[world.Admitted.Length];
        var interactions = new WorkshopPhysicsEngine().Advance(world.Admitted, candidate, inputs, PhysicsInteractionSnapshot.Empty);
        _ = PhysicsGpuAbi.ValidateCandidate(candidate, world.Admitted, new(1), interactions, PhysicsInteractionSnapshot.Empty);
        var requests = PhysicsGpuAbi.ReadFiniteWorkActuators(candidate).ToDictionary(row => row.Id);
        Assert.Equal(FiniteWorkRequestResult.Fired, requests[firstRequest].LastResult);
        Assert.Equal(FiniteWorkRequestResult.Uncharged, requests[secondRequest].LastResult);
        Assert.Equal(0f, requests[secondRequest].LastDebit.Value);
        // failure: a ½mv² charge → 0.02 J; correct λ·J·v_after = 0.2 N·s × 0.2 m/s = 0.04 J (less the 2e-5 J release allowance);
        // ±0.01 J at the half-gap.
        var shot = requests[firstRequest].LastDebit.Value;
        Assert.InRange(shot, .03f, .05f);
        // The kick reaches its 0.2 m/s target within the kernel residual ε_v = 10⁻⁴ m/s (Solver Annex); a missed kick leaves 0.
        Assert.InRange(LawState.Read(world.Scene, candidate, payload).Velocity.Y, .2f - .0001f, .2f + .0001f);
        Assert.Equal(Vector3.Zero, LawState.Read(world.Scene, candidate, otherPayload).Velocity);
        var flows = PhysicsGpuAbi.ReadAirflow(candidate).ToDictionary(row => row.Id);
        var (firstWork, secondWork) = (flows[firstFlow].Work.Value, flows[secondFlow].Work.Value);
        // The jets share what the release left in proportion to their 0.04 J and 0.08 J requests. failure: declaration-order service →
        // a second-to-first ratio of 0.5 (declared order) or unbounded (reversed, the first jet left unpaid); an equal split → 1;
        // correct 2, the request ratio; [1.5, 2.5] sits inside the 0.5 half-gap. Written as a product so an unpaid first jet fails.
        Assert.InRange(secondWork, 1.5f * firstWork, 2.5f * firstWork);
        // Together they empty the store of what the release left. failure: each jet charged against its own copy of the 0.06 J left →
        // 0.04 + 0.06 = 0.1 J; correct 0.1 J less the release's debit ≈ 0.06 J; ±0.005 J.
        Assert.InRange(firstWork + secondWork, .1f - shot - .005f, .1f - shot + .005f);
        // Each cargo's momentum is its jet's work over the flow speed, m·v·u = W (1 kg at 4 m/s, 2 kg at 8 m/s). failure: work paid
        // with no impulse delivered → a gap of the whole work, 0.02 J or 0.04 J; correct 0; ±1e-3 J.
        Assert.InRange(1f * LawState.Read(world.Scene, candidate, firstCargo).Velocity.X * 4f - firstWork, -1e-3f, 1e-3f);
        Assert.InRange(2f * LawState.Read(world.Scene, candidate, secondCargo).Velocity.X * 8f - secondWork, -1e-3f, 1e-3f);
        // failure: the jets unpaid after the release's substep → the 0.06 J left stays in the store; correct 0; [0, 0.01] J.
        var balance = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(candidate));
        Assert.InRange(balance.Energy.Value, 0, .01f);
    }
}
