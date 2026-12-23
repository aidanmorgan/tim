using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>CAT-015 Pinball Bumper (Story 9A.33) on the production compiler and the worker engine: the finite contact-work store
/// its strength declares, paid and unpaid contacts, the depth-plane miss and the electrical recharge. Every bench is built through
/// <see cref="PlacedParts"/>, so the same assertions ran on the record path before the conversion.</summary>
public sealed class ContactWorkInstanceTests
{
    // Many distinct targets share one conservative store (Multi-Domain §1, contact work and drive ledger). The release target is the
    // TargetSpeed floor, 2⁻⁶ m/s, the smallest target that adds a row (a 1 mm/s target is below it and acts as off). Each of 64 1 kg
    // spheres landing at 1 m/s on the shared static support (pair restitution 10⁻⁸, so no bounce to speak of) takes the full kick
    // λ = m·(v_t − v_b) and leaves at the target (within 1 %, the story's speed tolerance). The store, which also pays the airflow
    // source's few µJ, releases what the 64 kicks did: each kick's charge m·v_leave·(v_leave − e·v_approach), with e·v_approach =
    // 10⁻⁸ m/s, is m·v_leave² of its observed launch, and its debit is that less the allowance λ·ε_v (0.6 % of it), so the release is
    // Σ m·v_y² over the 64 launches, predicted 64 × 1 kg × (2⁻⁶ m/s)² = 0.0156 J (failure: kicks left undebited → 0 J, debited their
    // kinetic energy ½mv² → 0.0078 J, or debited twice → 0.031 J; correct 0.0156 J; 2 %, the story's charge tolerance, 0.0003 J). Its
    // balance falls by exactly what it released (published totals round, 0.5 µJ). Unpowered control: a zero target pays nothing.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SmallTargetLimitedContactsShareOneConservativeStore(bool powered)
    {
        const float target = .015625f; // 2⁻⁶ m/s, the TargetSpeed floor (Multi-Domain §1, contact work)
        var scene = new LawScene(false);
        var support = scene.StaticBox(new(4, 0, 0), new(4, .1f, .2f), material: new LawMaterial(.0001f, 0, 0, 0));
        var targets = new List<GpuBodyId>();
        for (var i = 0; i < 64; i++)
            targets.Add(scene.Sphere(new(1f + i * .1f, .15f, 0), .05f, 1f,
                new LawMaterial(.0001f, 0, 0, 0), new(0, -1f, 0), default, 0, 0));
        scene.ContactWork(support, new(BodyTargetKind.AllDynamic, default), powered ? target : 0f, 32, 0, ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var shared = scene.Admit().Scene.EnergyStores[0].Id;
        var nozzle = scene.StaticBox(new(0, 3, 0), new(.1f));
        var receiver = scene.Sphere(new(1, 3, 0), .1f, 1f, LawMaterial.Domino, default, default, 0, 0);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, shared, default, default, 0, true),
            powered ? .0001f : 0, 4);
        scene.AirflowTarget(receiver);
        var result = scene.Admit().Step(1);
        Assert.Equal(powered, result[receiver].Velocity.X > 0);
        var store = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(result.World));
        var paid = store.CommitReleased.Value;
        var depleted = 32d - store.Balance.Bulk - store.Balance.Remainder;
        if (powered)
        {
            Assert.Equal(64u, PhysicsGpuAbi.ReadContactWorks(result.World, result.Interactions)[0].OccurrenceCount);
            var launched = targets.Sum(body => 1f * result[body].Velocity.Y * result[body].Velocity.Y);
            Assert.Equal(launched, paid, .02f * launched);
            Assert.InRange(depleted - paid, -.0000005, .0000005);
            Assert.All(targets, body => Assert.Equal(target, result[body].Velocity.Y, .01f * target));
        }
        else
        {
            Assert.Equal(0, paid);
            Assert.Equal(0, depleted);
            Assert.Equal(0u, store.Transactions);
        }
    }

    private const int TicksPerSecond = 120;
    private static readonly GpuBodyId Ball = new(1), Owner = new(2), Source = new(3);

    private static WorkshopConstruction Free(params IWorkshopInstance[] instances) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(instances));

    private static WorkshopConstruction Drop(PartId payload, double height, float strength, double z = 0) => Free(
        WorkshopInput.Generic(RuntimeTestServices.Bundle, payload, Ball, 0, (float)(height), (float)(z), 0, 0, 0, 1), PlacedParts.Bumper(Owner, 0, 3, 0, (float)(strength)));

    /// <summary>Each new occurrence row of the device-private ledgers (Story 9A.23 D9), once.</summary>
    private static IEnumerable<ContactWorkOccurrence> Occurrences(IEnumerable<ContactWorkLedger> ledgers)
    {
        var seen = new HashSet<uint>();
        foreach (var ledger in ledgers)
            for (var i = 0; i < ledger.OccurrenceCount; i++)
            {
                var occurrence = ledger.Occurrence(i);
                if (occurrence.Sequence != 0 && seen.Add(occurrence.Sequence)) yield return occurrence;
            }
    }

    private static PhysicsBodyRead Body(WorkshopRead read, GpuBodyId id)
    {
        for (var i = 0; i < read.Bodies.Count; i++) if (read.Bodies[i].Body.Id == id) return read.Bodies[i];
        throw new ArgumentException($"Body {id.Value} is not read.");
    }

    private static float Speed(PhysicsBodyRead body) => MathF.Sqrt(body.Body.Velocity.X * body.Body.Velocity.X +
        body.Body.Velocity.Y * body.Body.Velocity.Y + body.Body.Velocity.Z * body.Body.Velocity.Z);

    // ---------- compiled store ----------

    // Preload = m·s·s in f32 with the declared 1 kg reference mass (CAT-015 §8's store resize: the launch balance one release row
    // capped at balance ÷ (v_t + ε_v) needs to bring 1 kg from rest to s, Multi-Domain §1 drive ledger), at both ends, the default
    // (64 J at 8 m/s) and a full-precision strength; threshold 0.05 m/s and the 72-step cooldown come with it.
    [Theory]
    [InlineData(0f)]
    [InlineData(8f)]
    [InlineData(20f)]
    [InlineData(3.3333333f)]
    public void TheCompiledStoreHoldsTheDeclaredPreload(float strength)
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Drop(new PartId("ball"), 4.5, strength), new(1, 2));
        var work = Assert.Single(scene.ContactWorks.ToArray());
        const float referenceMass = 1f;
        Assert.Equal(referenceMass * strength * strength,Assert.Single(scene.EnergyStores.ToArray()).InitialEnergy.Value);
        Assert.Equal(strength, work.TargetSpeed.Value);
        Assert.Equal((Drop(new PartId("ball"), 4.5, strength).Instances.Identities[Owner].Works[new("work")], Owner, new BodyTargetSet(BodyTargetKind.AllDynamic, default)),
            (work.Id, work.Owner, work.Targets));
        Assert.Equal((.05f, 72u), (work.Threshold.Value, work.CooldownPhysicalSteps));
    }

    // Every store value comes from the declared capability, not from the Bumper's numbers: a synthetic capability (2 kg reference mass,
    // 0.5 m/s threshold, 100-step cooldown, its own key) compiles exactly those values.
    [Fact]
    public void TheCompiledStoreTakesEveryValueFromTheDeclaredCapability()
    {
        var descriptor = new CuriousContraptions.Abstractions.Mechanical.ContactWorkDescriptor(new("work"), new(0), new(2),
            CuriousContraptions.Abstractions.Mechanical.MechanicalValue.FromParameter("speed"), .5f, 100);
        var targets = new BodyTargetSet(BodyTargetKind.NamedBody, new(9));
        var work = WorkshopPhysicsCompiler.ContactWorkFor(new(10), new(7), new(12), targets, descriptor, new([new(new("speed"), 3f)]));
        Assert.Equal((new GpuContactWorkId(10), new GpuBodyId(7), targets, 3f, new EnergyStoreId(12), .5f, 100u),
            (work.Id, work.Owner, work.Targets, work.TargetSpeed.Value, work.Store, work.Threshold.Value, work.CooldownPhysicalSteps));
        Assert.Throws<ArgumentException>(() => WorkshopPhysicsCompiler.ContactWorkFor(new(10), new(7), new(12), targets, descriptor,
            new([new(new("strength"), 3f)])));
    }

    // Only a part declaring the capability gets a store: a Wall, a Receiver and an Impact Switch on the same bench compile none.
    [Fact]
    public void OnlyTheDeclaringPartCompilesAStore()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Free(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), Ball, 0, 4.5f, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(3), 4, 1, 0, 0, 0, 0, 1, WallFixture.Default),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), new(4), -4, 1, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(5), 8, 1, 0, 0, 0, 0, 1),
            PlacedParts.Bumper(Owner, 0, 3, 0)), new(1, 2));
        Assert.Equal(Owner, Assert.Single(scene.ContactWorks.ToArray()).Owner);
    }

    // Exact Run/Reset and Save/Load: the store, every body and every occurrence restore their authored fields, and the reloaded Bumper replays.
    [Fact]
    public async Task RunResetAndSaveLoadAreExact()
    {
        var bench = Drop(new PartId("ball"), 4.5, 12.5f);
        var (built, run, reset, _) = await WorkshopIntegrationHarness.ObserveReset(bench, 2 * TicksPerSecond);
        // A paid hit during the run: the store counted it and spent energy (its occurrence row is device-private, Story 9A.23 D9).
        Assert.Contains(run, read => read.ContactWorks[0].OccurrenceCount > 0 &&
            read.EnergyStores[0].Energy.Value < built.EnergyStores[0].Energy.Value);
        NoFixedCapacityTests.AssertSameState(built, reset, "Reset");
        Assert.Equal(built.ContactWorks[0], reset.ContactWorks[0]);
        var saved = new WorkshopSavedConstruction(bench, new(3));
        var bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved);
        var reloaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, bytes);
        Assert.Equal(saved, reloaded);
        var (_, replay, _, _) = await WorkshopIntegrationHarness.ObserveReset(reloaded.Construction, 2 * TicksPerSecond);
        Assert.Contains(replay, read => read.ContactWorks[0].Owner == Owner && read.ContactWorks[0].OccurrenceCount > 0 &&
            read.EnergyStores[0].Energy.Value < built.EnergyStores[0].Energy.Value);
    }

    // ---------- real simulation ----------

    // Strength 8 (CAT-015 §8): the 1 kg Basketball, dropped from 4.5 m onto the Bumper at 3 m, arrives at the free fall from the
    // declared heights, √(2 g (4.5 − 3 − 0.65 − 0.34) m) = 3.16 m/s (failure: a kick taken from a speed the ball never had, such as its
    // bounce, 0.55 × 3.16 = 1.74 m/s; correct 3.16 m/s; 2 %, 0.063 m/s: one substep's g·h, 0.02 m/s, and the declared 0.04/s drag over the
    // 0.32 s fall, under 0.02 m/s). Its first contact is Paid and it leaves at the 8 m/s target (failure: the kick lost, or replacing
    // the bounce → 1.74 m/s or below; correct 8 m/s; 1 %, the story's speed tolerance, 0.08 m/s). Its debit is the full kick's charge
    // m·v_t·(v_t − e·v_approach) (Multi-Domain §1, contact work and drive ledger) with the pair restitution e = 0.55 × 1 (Physics Core §6,
    // materials: product restitution of the Basketball's and the Bumper's declared materials), predicted 1 kg × 8 × (8 − 1.74) = 50.1 J
    // (failure: a launch paid its kinetic energy gain ½m(v_t² − v_b²) → 30.5 J, or the whole store → 64 J; correct 50.1 J; 2 %, the
    // story's charge tolerance, 1.0 J). The ledger closes exactly against the 64 J store (failure: a remainder lost).
    [Fact]
    public async Task StrengthEightLaunchesTheBallPaidAtTheTargetSpeedAndTheLedgerCloses()
    {
        var (reads, ledgers) = await WorkshopIntegrationHarness.ObserveAccounting(Drop(new PartId("ball"), 4.5, 8f), 2 * TicksPerSecond);
        Assert.Equal(64f, reads[0].EnergyStores[0].Energy.Value);
        var index = ledgers.FindIndex(ledger => ledger.OccurrenceCount > 0 && ledger.Occurrence(0).Sequence == 1);
        Assert.True(index > 0, "the ball reaches the Bumper");
        var first = ledgers[index].Occurrence(0);
        Assert.Equal(ContactWorkEffect.Paid, first.Effect);
        var fall = MathF.Sqrt(2f * 9.81f * (4.5f - 3f - .65f - .34f));
        Assert.Equal(fall, first.ApproachSpeed.Value, .02f * fall);
        Assert.Equal(8f, BumperObservations.LeaveSpeed(reads, Ball, first), .08f);
        var charge = 1f * 8f * (8f - .55f * first.ApproachSpeed.Value);
        Assert.Equal(charge, first.Debit.Value, .02f * charge);
        Assert.Equal(64f, reads[index].EnergyStores[0].Energy.Value + first.Debit.Value);
    }

    // CAT-015 §8: the 4 kg Bowling ball (0.28 m), dropped from 6 m onto the default Bumper (64 J, 8 m/s), can afford only part of the
    // boost. The ledger walk (BumperObservations.AssertUnsuppliedLedger, with m = 4 kg, the pair restitution e = 0.14 × 1, the product
    // of the declared materials, Physics Core §6, and v_t = 8 m/s) holds on every occurrence of the 4 s Run: the store, which no source
    // charges, conserves its balance every tick; a contact is Paid exactly when a debit was taken, and Passive only on an unpayable
    // store or a contact needing no kick; and every paid kick relates to its own launch and balance, within 2 %, the story's charge
    // tolerance, by the impulse relation, debit × v_t ÷ v_leave = B for a partial kick, and, on an impact, the charge relation, debit =
    // m·v_leave·(v_leave − e·v_approach). Its first paid contact is the partial kick λ_cap = 64 J ÷ (8 m/s + ε_v) = 8 N·s (Multi-Domain
    // §1, contact work and drive ledger) on top of its bounce, and its later contacts are paid from the remainder by the same rule.
    // Predicted from the 2.07 m fall (approach 6.4 m/s, bounce 0.89 m/s): leave 0.89 + 8 ÷ 4 = 2.89 m/s, debit 8 × 2.89 = 23.1 J
    // (failure: a first kick debited the whole 64 J → its impulse relation 64 × 8 ÷ 2.89 = 177 J, or bought from half of it → 32 J; a
    // kick replacing the bounce → leaving at λ/m = 2 m/s, debited 16 J against a charge relation of 4 × 2 × (2 − 0.89) = 8.9 J). The
    // second, from the first's 2.89 m/s return (bounce 0.40 m/s, λ_cap 40.9 J ÷ 8 m/s = 5.1 N·s), leaves at about 1.68 m/s, debited
    // about 8.6 J (failure: bought from an undebited store → its impulse relation 64 J against 40.9 J). Later ones, each from the
    // balance its predecessor left, leave at about 1.24, 1.03, 0.89 and 0.79 m/s, debited about 5.0, 3.5, 2.6 and 2.1 J. Each of the first
    // two leaves below the target, under 7.92 m/s, the target less the story's 1 % (failure: a heavy payload launched at the full 8 m/s,
    // its store emptied), so the walk holds each to its partial kick's impulse relation. The ball still rises after its next contact.
    [Fact]
    public async Task APartiallyAffordableBoostKeepsTheRestOfTheBalanceForALaterContact()
    {
        var (reads, ledgers) = await WorkshopIntegrationHarness.ObserveAccounting(Drop(new PartId("bowling"), 6, 8f), 4 * TicksPerSecond);
        var paid = BumperObservations.AssertUnsuppliedLedger(reads, ledgers, Ball, 4f, .14f, 8f, 64f);
        Assert.True(paid.Count >= 2, "the ball returns to the Bumper and is paid from the remainder");
        foreach (var (kick, leave) in paid.Take(2))
            Assert.True(leave < 7.92f, $"paid kick {kick.Sequence} launched the heavy ball at {leave} m/s, the full target");
        var paidAt = ledgers.FindIndex(ledger => ledger.OccurrenceCount > 0 && ledger.Occurrence(0).Sequence == 1);
        Assert.True(Speed(Body(reads[paidAt], Ball)) < 7.99f, "the heavy ball cannot reach the target");
        var laterAt = ledgers.FindIndex(ledger => ledger.OccurrenceCount > 0 && ledger.Occurrence(0).Sequence == 2);
        Assert.Contains(reads.Skip(laterAt).Take(TicksPerSecond / 4), read => Body(read, Ball).Body.Velocity.Y > 0f);
    }

    // Another depth plane: the ball falls past the Bumper 2 m behind it and never qualifies; the store stays whole at its 64 J
    // preload (CAT-015 §8, 1 kg · 8² m²/s²).
    [Fact]
    public async Task ABallInAnotherDepthPlaneNeverPays()
    {
        var (reads, ledgers) = await WorkshopIntegrationHarness.ObserveAccounting(Drop(new PartId("ball"), 4.5, 8f, z: 2), 2 * TicksPerSecond);
        Assert.Empty(Occurrences(ledgers));
        Assert.All(reads, read => Assert.Equal(64f, read.EnergyStores[0].Energy.Value));
    }

    // A cap contact pays from the finite store, and only a paid one pulses. Strength 8, the 64 J store (1 kg reference mass · 8², CAT-015
    // §8): the ledger walk (BumperObservations.AssertUnsuppliedLedger, v_t = 8 m/s, the pair restitution e the product of the declared
    // materials, Physics Core §6: the Basketball's 0.55 × 1, the Bowling ball's 0.14 × 1) holds on every occurrence of the 4 s Run:
    // the store conserves its balance every tick, a contact is Paid exactly when a debit was taken and Passive only on an unpayable
    // store or a contact needing no kick, and every paid kick relates to its own launch and balance within 2 %, the story's charge
    // tolerance, by the impulse relation for a partial kick and the charge relation, debit = m·v_leave·(v_leave − e·v_approach), on
    // an impact (failure: a kick replacing the bounce → the light ball's first debited 1 × 8 × 8 = 64 J against a relation of 55.3 J,
    // the heavy one's 8 N·s × 2 m/s = 16 J against 4 × 2 × (2 − 0.28) = 13.8 J). The first contact, from the 0.2 m fall (approach
    // √(2 g × 0.2 m) = 1.98 m/s), is a Paid kick on top of its bounce. The light ball leaves it at the 8 m/s target (failure: the kick
    // lost → its 1.09 m/s bounce; correct 8 m/s; 1 %, 0.08 m/s), debited 8 × (8 − 1.09) = 55.3 J; its next contact, returning near
    // 8 m/s, is a partial kick from the 8.7 J left, leaving at about 4.4 + 8.7 ÷ 8 = 5.5 m/s. The heavy one can afford only part of the
    // boost: it leaves under 7.92 m/s (failure: launched at the full target, its store emptied), at 0.28 + 8 N·s ÷ 4 kg = 2.28 m/s,
    // debited 8 × 2.28 = 18.2 J, so the walk holds it to the partial kick's impulse relation, debit × v_t ÷ v_leave reading the whole
    // 64 J (failure: a kick debited the whole 64 J → 64 × 8 ÷ 2.28 = 225 J, or bought from half of it → 32 J). Strength 0 (the empty,
    // inert store) pays nothing, so it never pulses; the heavy payload changes nothing there, so the light row is its only row.
    [Theory]
    [InlineData(false, 8f)]
    [InlineData(true, 8f)]
    [InlineData(false, 0f)]
    public async Task ExposedCapContactsUseTheFiniteStoreAndOnlyPaidWorkEmitsAPulse(bool heavy, float strength)
    {
        var payload = heavy ? new PartId("bowling") : new PartId("ball");
        // The face at x=.2 is exposed above the sphere. Starting .2 m above the cap
        // gives a slow incoming bounce: a 4 kg payload needs more than the 64 J store (CAT-015 §8) buys to reach 8 m/s.
        var radius = heavy ? .28 : .34;
        var bench = Free(WorkshopInput.Generic(RuntimeTestServices.Bundle, payload, Ball, .2f, (float)(3 + .65 + radius + .2), 0, 0, 0, 0, 1),
            PlacedParts.Bumper(Owner, 0, 3, 0, (float)(strength)));
        await using var ring = await WorkshopIntegrationHarness.Running(bench);
        await ring.Advance(480);
        var hits = Occurrences(ring.Ledgers).ToArray();
        Assert.NotEmpty(hits);
        var paid = hits.Where(hit => hit.Effect == ContactWorkEffect.Paid).ToArray();
        var pulses = ring.Records.Where(record => record.Kind == CuriousContraptions.Abstractions.SimulationEventKind.Impact &&
            record.Source.Value == Owner.Value && record.Magnitude > 0).ToArray();
        Assert.Equal(paid.Length, pulses.Length);
        // Repeated cap contacts retain the owner's per-target cooldown.
        for (var i = 1; i < hits.Length; i++)
            Assert.True(hits[i].EventOrdinal >= hits[i - 1].EventOrdinal + 72,
                "contacts on one bumper share the 72-step target cooldown");
        Assert.All(ring.Reads, read => Assert.InRange(read.EnergyStores[0].Energy.Value, 0f, 1f * strength * strength));
        if (strength == 0)
        {
            Assert.Empty(paid);
            Assert.All(hits, hit => Assert.Equal(0f, hit.Debit.Value));
        }
        else
        {
            Assert.NotEmpty(paid);
            Assert.Equal(ContactWorkEffect.Paid, hits[0].Effect);
            var (mass, restitution) = heavy ? (4f, .14f) : (1f, .55f);
            var leave = BumperObservations.AssertUnsuppliedLedger(ring.Reads, ring.Ledgers, Ball, mass, restitution, strength,
                1f * strength * strength)[0].Leave;
            if (heavy)
                Assert.True(leave < .99f * strength, $"the heavy ball left its first paid contact at {leave} m/s, the full target");
            else
                Assert.Equal(strength, leave, .01f * strength);
        }
    }

    // Recharge: a battery wired to PowerIn credits the store the heavy ball's kick spent; the same battery unwired credits nothing and
    // the spent store never rises (failure excluded: a store refilled without a supply, or a wired supply that never charges).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADirectlyWiredBatteryRechargesTheStoreAndAnUnwiredOneDoesNot(bool wired)
    {
        var battery = PlacedParts.Battery(Source, 3, 1, 0, powerLimit: 10f);
        var bench = Drop(new PartId("bowling"), 6, 8f);
        bench = bench with { Instances = bench.Instances.With(battery) };
        if (wired) bench = bench with { Connections = new(new WorkshopConnection(Source, new PortId("Supply"), Owner, new PortId("PowerIn"),
            WorkshopConnectionDomain.Electrical)) };
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, bench, new(1, 2));
        Assert.Equal(wired ? 1 : 0, scene.Electrical.Bindings.Length);
        var reads = await WorkshopIntegrationHarness.Observe(bench, 4 * TicksPerSecond);
        var spent = reads.FindIndex(read => read.EnergyStores[0].Released.Value > 0f);
        Assert.True(spent > 0, "the heavy ball's kick spends the store");
        var later = reads[^1].EnergyStores[0];
        if (wired) Assert.True(later.Supplied.Value > 0f, $"recharged store {later.Energy.Value} J");
        else
        {
            Assert.Equal(0f, later.Supplied.Value);
            for (var i = spent + 1; i < reads.Count; i++)
                Assert.True(reads[i].EnergyStores[0].Energy.Value <= reads[i - 1].EnergyStores[0].Energy.Value, "an unwired store never rises");
        }
    }

    [Fact]
    public async Task SuppliedContactStoreRetainsSourceLimitedChargingAboveFiftyWatts()
    {
        var bench = Drop(new PartId("bowling"), 6f, 8f);
        bench = bench with
        {
            Instances = bench.Instances.With(PlacedParts.Battery(Source, 3, 1, 0, powerLimit: 120f)),
            Connections = new(new WorkshopConnection(Source, new PortId("Supply"), Owner, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical))
        };
        await using var harness = await WorkshopIntegrationHarness.Running(bench);
        for (var tick = 0; tick < 10 * TicksPerSecond && harness.Committed.ContactWorks[0].OccurrenceCount == 0; tick++)
            await harness.Advance(1);
        Assert.True(harness.Committed.ContactWorks[0].OccurrenceCount > 0, "The heavy load's kick must spend the reservoir.");
        var before = harness.Committed.EnergyStores[0];
        // The partial kick (CAT-015 §8) leaves room below the 64 J capacity for a whole tick's charge.
        Assert.True(before.Energy.Value <= 64f - 1.001f, $"store at {before.Energy.Value} J");
        await harness.Advance(1);
        var after = harness.Committed.EnergyStores[0];
        // 120 W over the intentional 1/120 s supply interval delivers 1 J. A 0.001 J arithmetic
        // allowance cannot hide the former metadata-only 50 W limit (which would deliver about 0.417 J).
        Assert.InRange(after.Supplied.Value - before.Supplied.Value, .999f, 1.001f);
        Assert.InRange(after.Energy.Value - before.Energy.Value + after.Released.Value - before.Released.Value, .999f, 1.001f);
    }

    // CAT-024 / Story 9A.46i: routing a store through a switch is admitted and binds storage to the upstream source through the switch.
    [Fact]
    public void SwitchedStoreRoutingIsAdmittedAndBindsStorage()
    {
        var battery = PlacedParts.Battery(Source, 3, 1, 0);
        var toggle = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(4), 5, 1, 0, 0, 0, 0, 1);
        var bench = Free(PlacedParts.Bumper(Owner, 0, 3, 0), battery, toggle) with { Connections = new(
            new WorkshopConnection(Source, new PortId("Supply"), toggle.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
            new WorkshopConnection(toggle.Id, new PortId("Supply"), Owner, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)) };
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, bench, new(1, 2));
        Assert.Equal(1, scene.Electrical.Bindings.Length);
        var binding = scene.Electrical.Bindings[0];
        var sourceId = bench.Instances.Identities[Source].Supply.Values.First().Source;
        var storeId = bench.Instances.Identities[Owner].EnergyStores[new(1)];
        Assert.Equal(sourceId, binding.Source);
        Assert.Equal(storeId, binding.Storage);
    }

    [Fact]
    public async Task ARealCapThenRingContactSharesTheCooldownEvenWithRechargedWorkAvailable()
    {
        const float degrees = 25, strength = 2, radius = .28f;
        var angle = degrees * MathF.PI / 180;
        var rotation = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitZ, angle);
        WorkshopConstruction Bench(double x) => Free(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bowling"), Ball, (float)(x), 5.5f, 0, 0, 0, 0, 1),
            PlacedParts.Bumper(Owner, 0, 3, 0, (float)(strength), qz: rotation.Z, qw: rotation.W),
            PlacedParts.Battery(Source, 3, 1, 0)) with
        {
            Connections = new(new WorkshopConnection(Source, new PortId("Supply"), Owner,
                new PortId("PowerIn"), WorkshopConnectionDomain.Electrical))
        };
        var bench = Bench(.1);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, bench, new(1, 2));
        ColliderShapeKind Shape(ContactWorkOccurrence hit) => scene.Colliders[(int)hit.Collider.Value].Shape;
        await using var ring = await WorkshopIntegrationHarness.Running(bench);
        await ring.Advance(120); // one second suffices for a drop and adjacent-child contact
        var first = Occurrences(ring.Ledgers).First();
        Assert.Equal((Ball, ColliderShapeKind.Cylinder, ContactWorkEffect.Paid), (first.Target, Shape(first), first.Effect));

        // Independent distances to the literal authored solids identify the second
        // contact. The 5 mm observation band is smaller than the exposed ring tube
        // radius 18 mm; require the head and cap to be outside that same band.
        // Upward velocity gain greater than one tick of gravity proves a physical
        // response, rather than merely passing near the ring.
        var ringContactsDuringCooldown = Enumerable.Range(1, ring.Reads.Count - 1).Where(i =>
        {
            var ordinal = ring.Reads[i].Tick.Value * 4;
            if (ordinal <= first.EventOrdinal + 4 || ordinal >= first.EventOrdinal + 72) return false;
            var body = Body(ring.Reads[i], Ball).Body;
            var p = new System.Numerics.Vector3((body.Cell.X + body.Local.X) / 16f,
                (body.Cell.Y + body.Local.Y) / 16f - 3, (body.Cell.Z + body.Local.Z) / 16f);
            var local = System.Numerics.Vector3.Transform(p, System.Numerics.Quaternion.Inverse(rotation));
            var radial = MathF.Sqrt(local.X * local.X + local.Z * local.Z);
            var capGap = MathF.Sqrt(MathF.Pow(MathF.Max(0, radial - .25f), 2) +
                MathF.Pow(MathF.Max(0, MathF.Abs(local.Y - .59f) - .06f), 2)) - radius;
            var headGap = p.Length() - .65f - radius;
            var ringGap = MathF.Sqrt(MathF.Pow(radial - .49f, 2) + MathF.Pow(local.Y - .43f, 2)) - .018f - radius;
            return MathF.Abs(ringGap) < .005f && headGap > .005f && capGap > .005f &&
                body.Velocity.Y - Body(ring.Reads[i - 1], Ball).Body.Velocity.Y > 9.81f / TicksPerSecond;
        }).ToArray();
        Assert.NotEmpty(ringContactsDuringCooldown);
        foreach (var i in ringContactsDuringCooldown)
        {
            // The battery has refilled the strength-2 store to its whole 1 kg · (2 m/s)² = 4 J preload (CAT-015 §8).
            Assert.Equal(1u, ring.Reads[i].ContactWorks[0].OccurrenceCount);
            Assert.Equal(1f * strength * strength, ring.Reads[i - 1].EnergyStores[0].Energy.Value);
            Assert.Equal(1f * strength * strength, ring.Reads[i].EnergyStores[0].Energy.Value);
            Assert.Equal(first, Assert.Single(Occurrences(ring.Ledgers.Take(i + 1))));
        }

        // Matched control: only the drop x changes, to directly above the ring's
        // centreline. It bypasses the cap, so this owner's first ring hit must pay.
        var ringX = .49f * MathF.Cos(angle) - .43f * MathF.Sin(angle);
        await using var direct = await WorkshopIntegrationHarness.Running(Bench(ringX));
        await direct.Advance(120);
        var directHit = Occurrences(direct.Ledgers).First();
        Assert.Equal((Ball, ColliderShapeKind.Torus, ContactWorkEffect.Paid),
            (directHit.Target, Shape(directHit), directHit.Effect));
        Assert.True(directHit.Debit.Value > 0, "an eligible ring contact spends available work");
    }
}

/// <summary>What a Bumper's contact work shows over a harness Run (<see cref="WorkshopIntegrationHarness"/>), shared by the Bumper's
/// tests: the payload's speed right after a kick, and the ledger walk of a store no source charges, which relates every occurrence's
/// effect and debit to its own balance and launch. Neither predicts a kick from the declarations (Multi-Domain §1, contact work and
/// drive ledger): both relate observations to the debits.</summary>
internal static class BumperObservations
{
    /// <summary>The payload's upward speed right after the kick of <paramref name="hit"/>, the pattern of ContactWorkKickTests'
    /// KickSpeed on harness reads: an event ordinal lies among its commit tick's four 480 Hz substeps, ordinals 4·(tick − 1) + 1 to
    /// 4·tick (the Impact records' containment, EventRingConsumerTests), so the kick's substep is s = ordinal − 4·(tick − 1) − 1, and
    /// that tick's read, taken 3 − s substeps later, is short of the leave speed by the declared gravity, 9.81 m/s², over them. The
    /// declared linear drag, 0.04/s, takes under 0.002 m/s over those substeps at 8 m/s and is dropped.</summary>
    public static float LeaveSpeed(IReadOnlyList<WorkshopRead> reads, GpuBodyId payload, ContactWorkOccurrence hit)
    {
        var tick = (hit.EventOrdinal + 3) / 4;
        var substep = hit.EventOrdinal - 4 * (tick - 1) - 1;
        var read = Assert.Single(reads, read => read.Tick.Value == tick);
        for (var i = 0; i < read.Bodies.Count; i++)
            if (read.Bodies[i].Body.Id == payload) return read.Bodies[i].Body.Velocity.Y + 9.81f * (3 - substep) / 480f;
        throw new ArgumentException($"Body {payload.Value} is not read at tick {tick}.", nameof(payload));
    }

    /// <summary>Walks a Bumper's store, which no source charges, over a harness Run of one payload, its reads and ledgers recorded
    /// together, index by index, the Run's own read first. The store starts full, its preload being its capacity (CAT-015 §8: 1 kg ·
    /// strength²). Returns each new Paid occurrence, in order, with the payload's leave speed after it (<see cref="LeaveSpeed"/>). The
    /// payload's mass m, the pair restitution e and the target v_t are the caller's declared literals. Every new occurrence is judged
    /// against the balance B the store held before it, the previous read less the debits of the tick's earlier occurrences:
    /// - Paid exactly when a debit was taken (Multi-Domain §1, drive ledger: the store is debited a release's positive charge above its
    ///   allowance), and only on a payable store, B at least 2⁻¹⁸ of the capacity (Multi-Domain §1, contact work: the payable test)
    ///   (failure: f32 dust paying a kick).
    /// - Passive only when the store fails that test or the contact needs no kick, its bounce e·v_approach already at v_t (Multi-Domain
    ///   §1, drive ledger: such a release's demand is 0) (failure: a payable store skipping a kick its payload needs → a Passive
    ///   occurrence on B at or above the minimum with e·v_approach under v_t).
    /// - Each Paid kick relates to its own launch v_leave and its own B (Multi-Domain §1, drive ledger: the cap λ_cap = B ÷ (v_t + ε_v),
    ///   the charge λ·v_leave, debited less its allowance λ·ε_v, ε_v = 10⁻⁴ m/s, under 0.1 % of it at leave speeds above 0.1 m/s), each
    ///   relation within 2 %, the story's charge tolerance:
    ///   - it launches the payload outward, no faster than v_t within the story's 1 % speed tolerance (failure: a kick added on top of a
    ///     full kick's bounce → v_t + e·v_approach, 9.7 m/s for the Basketball's 8 m/s kick from 3.16 m/s; correct 8 m/s; 0.08 m/s);
    ///   - its impulse λ = debit ÷ v_leave buys at most B, λ·v_t ≤ B (failure: a full kick on a balance that cannot afford it, such as
    ///     the 4 kg Bowling ball launched to 8 m/s on 64 J → 4 × (8 − 0.89) × 8 = 227 J against 64 J);
    ///   - a kick short of the target (v_leave under 0.99 v_t) is partial and buys exactly B (failure: one bought from half of B → B/2;
    ///     from the balance before the previous kick, left undebited → B plus that debit, 64 J against 40.9 J at the 6 m Bowling drop's
    ///     second kick; one debited the whole of B → B·v_t ÷ v_leave, 2.8 B at that drop's first, 2.89 m/s, kick);
    ///   - an impact, its approach above the pair's 0.1 m/s bounce threshold (each declared material's, Physics Core §6), meets the
    ///     charge relation, debit = m·v_leave·(v_leave − e·v_approach), λ being m·(v_leave − v_bounce) (failure: a kick replacing the
    ///     bounce rather than adding to it → debit m·v_leave², over the relation by e·v_approach ÷ (v_leave − e·v_approach), 45 % at
    ///     that first kick, 0.89 ÷ 2.0). A contact at or below the threshold does not bounce and is charged also for the approach its
    ///     kick reverses (Multi-Domain §1, contact work: a release on a speculative row), which its leave speed does not show, so it is
    ///     held to the relations above only.
    /// Asserted every tick: the balance never rises, and it falls by the debits of the tick's new occurrences (failure: a remainder lost
    /// or created, or a debit the store did not pay → the balance off by that part, a kick's debit being joules; correct: the tick's
    /// debits; 1 mJ, under 0.1 mm of lift for the 1 kg payload).</summary>
    public static List<(ContactWorkOccurrence Occurrence, float Leave)> AssertUnsuppliedLedger(IReadOnlyList<WorkshopRead> reads,
        IReadOnlyList<ContactWorkLedger> ledgers, GpuBodyId payload, float mass, float restitution, float target, float capacity)
    {
        Assert.Equal(capacity, reads[0].EnergyStores[0].Energy.Value);
        var minimumPayable = capacity / 262144f; // 2⁻¹⁸ of the capacity (Multi-Domain §1, contact work: the payable test)
        var paid = new List<(ContactWorkOccurrence Occurrence, float Leave)>();
        var seen = new HashSet<uint>();
        for (var tick = 0; tick < reads.Count; tick++)
        {
            var fresh = new List<ContactWorkOccurrence>();
            for (var i = 0; i < ledgers[tick].OccurrenceCount; i++)
            {
                var occurrence = ledgers[tick].Occurrence(i);
                if (occurrence.Sequence != 0 && seen.Add(occurrence.Sequence)) fresh.Add(occurrence);
            }
            var balance = reads[Math.Max(0, tick - 1)].EnergyStores[0].Energy.Value;
            var debits = 0f;
            foreach (var occurrence in fresh.OrderBy(value => value.Sequence))
            {
                var debit = occurrence.Debit.Value;
                var approach = occurrence.ApproachSpeed.Value;
                var at = $"occurrence {occurrence.Sequence} at read {tick} ({occurrence.Effect}, approach {approach} m/s, debit {debit} J " +
                    $"on {balance} J)";
                Assert.True((debit > 0f) == (occurrence.Effect == ContactWorkEffect.Paid), $"{at}: Paid exactly when a debit was taken");
                if (occurrence.Effect == ContactWorkEffect.Passive)
                    Assert.True(balance < minimumPayable || restitution * approach >= target,
                        $"{at}: a payable store skipped a kick its payload needed");
                else
                {
                    Assert.True(balance >= minimumPayable, $"{at}: dust below {minimumPayable} J paid a kick");
                    var leave = LeaveSpeed(reads, payload, occurrence);
                    Assert.True(leave > 0f && leave <= 1.01f * target, $"{at}: launched at {leave} m/s against the {target} m/s target");
                    var bought = debit * target / leave;
                    Assert.True(bought <= 1.02f * balance, $"{at}: its impulse, leaving at {leave} m/s, buys {bought} J");
                    if (leave < .99f * target)
                        Assert.True(MathF.Abs(bought - balance) <= .02f * balance,
                            $"{at}: its partial kick, leaving at {leave} m/s, buys {bought} J, not the balance");
                    if (approach > .1f)
                    {
                        var charge = mass * leave * (leave - restitution * approach);
                        Assert.True(MathF.Abs(debit - charge) <= .02f * MathF.Abs(charge),
                            $"{at}: leaving at {leave} m/s, its charge relation reads {charge} J");
                    }
                    paid.Add((occurrence, leave));
                }
                balance -= debit;
                debits += debit;
            }
            if (tick == 0) continue;
            var before = reads[tick - 1].EnergyStores[0].Energy.Value;
            var after = reads[tick].EnergyStores[0].Energy.Value;
            Assert.True(after <= before, $"the unsupplied store rose from {before} J to {after} J at tick {tick}");
            Assert.Equal(before - debits, after, .001f);
        }
        return paid;
    }
}
