using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>CAT-015 Pinball Bumper (Story 9A.33) on the production compiler and the worker engine: the finite contact-work store
/// its strength declares, paid and unpaid contacts, the depth-plane miss and the electrical recharge. Every bench is built through
/// <see cref="PlacedParts"/>, so the same assertions ran on the record path before the conversion.</summary>
public sealed class ContactWorkInstanceTests
{
    // Many distinct targets share one conservative store (Multi-Domain §1, contact work and drive ledger). The release target is the
    // TargetSpeed floor, 2⁻⁶ m/s, the smallest target that adds a row (a 1 mm/s target is below it and acts as off). Each of 64 1 kg
    // spheres landing at 1 m/s on the shared static support (pair restitution 10⁻⁸, so no bounce to speak of) takes the full kick
    // λ = m·(v_t − v_b) and leaves at the target (within 1 %, the story's speed tolerance); the store, which also pays the airflow
    // source's few µJ, releases the 64 kicks' debits (ContactKick, within 2 % of their summed charge, the story's charge tolerance) and
    // its balance falls by exactly what it released (published totals round, 0.5 µJ). Unpowered control: a zero target pays nothing.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SmallTargetLimitedContactsShareOneConservativeStore(bool powered)
    {
        const float target = FiniteWorkAdmission.TargetSpeedFloor;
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
            var kick = ContactKick.Of(1f, .0001f * .0001f, 1f, target, 32f);
            Assert.Equal(64f * kick.Debit, paid, .02f * 64f * kick.Charge);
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

    // The strength range's ends (CAT-015 §8, preload 1 kg · strength²): 0 m/s holds an empty, inert store; 20 m/s holds 400 J.
    [Fact]
    public void StrengthEndpointsHoldAnEmptyAndAFourHundredJouleStore()
    {
        Assert.Equal(0f, Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Drop(new PartId("ball"), 4.5, 0f), new(1, 2)).EnergyStores.ToArray()).InitialEnergy.Value);
        Assert.Equal(1f * 20f * 20f,Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Drop(new PartId("ball"), 4.5, 20f), new(1, 2)).EnergyStores.ToArray()).InitialEnergy.Value);
    }

    // ---------- real simulation ----------

    // Strength 8: the 1 kg ball leaves its first paid contact at the 8 m/s target; it is debited the full kick m·v_t·(v_t − v_bounce)
    // from its recorded approach (ContactKick, within 2 % of the charge; CAT-015 §8) and the ledger closes exactly against the 64 J
    // store (failure excluded: a launch paid more or less than its work, or a remainder lost).
    [Fact]
    public async Task StrengthEightLaunchesTheBallPaidAtTheTargetSpeedAndTheLedgerCloses()
    {
        var (reads, ledgers) = await WorkshopIntegrationHarness.ObserveAccounting(Drop(new PartId("ball"), 4.5, 8f), 2 * TicksPerSecond);
        Assert.Equal(64f, reads[0].EnergyStores[0].Energy.Value);
        var index = ledgers.FindIndex(ledger => ledger.OccurrenceCount > 0 && ledger.Occurrence(0).Sequence == 1);
        Assert.True(index > 0, "the ball reaches the Bumper");
        var first = ledgers[index].Occurrence(0);
        Assert.Equal(ContactWorkEffect.Paid, first.Effect);
        var expected = ContactKick.Of(ContactKick.BallMass, ContactKick.BallOnBumper, first.ApproachSpeed.Value, 8f, 64f);
        Assert.Equal(expected.Debit, first.Debit.Value, .02f * expected.Charge);
        Assert.Equal(64f, reads[index].EnergyStores[0].Energy.Value + first.Debit.Value);
        // The read closes the tick after the event: gravity acts for at most one tick (≤ 9.81/120 m/s) after the 8 m/s launch. The
        // zero-gravity > 7.99 m/s radial launch itself is CAT-015 fact 1 (WorkshopPhysicsLawSensorWorkTests).
        var launch = Speed(Body(reads[index], Ball));
        Assert.True(launch <= 8.0001f && launch + 9.81f / TicksPerSecond > 7.99f, $"paid launch speed {launch} m/s");
    }

    // CAT-015 §8: the 4 kg ball can afford only part of the boost: its first paid contact is the partial kick
    // λ = 64 J ÷ (8 m/s + ε_v) = 8 N·s, which leaves it below the target and keeps the rest of the balance; its later contacts are paid
    // from that remainder by the same rule (ContactKick on every occurrence; failure excluded: a part-paid launch higher or lower than
    // its balance buys, or a remainder lost), and the ball still rises after its next contact.
    [Fact]
    public async Task APartiallyAffordableBoostKeepsTheRestOfTheBalanceForALaterContact()
    {
        var (reads, ledgers) = await WorkshopIntegrationHarness.ObserveAccounting(Drop(new PartId("bowling"), 6, 8f), 4 * TicksPerSecond);
        var paid = ContactKick.AssertUnsuppliedLedger(reads, ledgers, 64f, ContactKick.BowlingMass, ContactKick.BowlingOnBumper, 8f,
            ContactKick.BumperThreshold);
        Assert.True(paid.Count >= 2, "the ball returns to the Bumper and is paid from the remainder");
        Assert.True(paid[0].Expected.Partial);
        var paidAt = ledgers.FindIndex(ledger => ledger.OccurrenceCount > 0 && ledger.Occurrence(0).Sequence == 1);
        Assert.True(Speed(Body(reads[paidAt], Ball)) < 7.99f, "the heavy ball cannot reach the target");
        var laterAt = ledgers.FindIndex(ledger => ledger.OccurrenceCount > 0 && ledger.Occurrence(0).Sequence == 2);
        Assert.Contains(reads.Skip(laterAt).Take(TicksPerSecond / 4), read => Body(read, Ball).Body.Velocity.Y > 0f);
    }

    [Fact]
    public async Task StrengthZeroIsAnEmptyStoreWhoseContactsAreUnpaid()
    {
        var (reads, ledgers) = await WorkshopIntegrationHarness.ObserveAccounting(Drop(new PartId("ball"), 4.5, 0f), 2 * TicksPerSecond);
        var occurrences = Occurrences(ledgers).ToArray();
        Assert.NotEmpty(occurrences);
        Assert.All(occurrences, occurrence => Assert.Equal((0f, ContactWorkEffect.Passive), (occurrence.Debit.Value, occurrence.Effect)));
        Assert.All(reads, read => Assert.Equal(0f, read.EnergyStores[0].Energy.Value));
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

    [Theory]
    [InlineData(false, 8f)]
    [InlineData(true, 8f)]
    [InlineData(false, 0f)]
    [InlineData(true, 0f)]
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
            // Every paid cap contact is the kick its balance buys (ContactKick; CAT-015 §8), the heavy ball's first a partial one.
            var kicks = ContactKick.AssertUnsuppliedLedger(ring.Reads, ring.Ledgers, 1f * strength * strength,
                heavy ? ContactKick.BowlingMass : ContactKick.BallMass, heavy ? ContactKick.BowlingOnBumper : ContactKick.BallOnBumper,
                strength, ContactKick.BumperThreshold);
            Assert.Equal(heavy, kicks[0].Expected.Partial);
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
        if (wired) bench = bench with { Connections = new(new WorkshopConnection(Source, PortId.Supply, Owner, PortId.PowerIn,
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
            Connections = new(new WorkshopConnection(Source, PortId.Supply, Owner, PortId.PowerIn, WorkshopConnectionDomain.Electrical))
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
            new WorkshopConnection(Source, PortId.Supply, toggle.Id, PortId.PowerIn, WorkshopConnectionDomain.Electrical),
            new WorkshopConnection(toggle.Id, PortId.Supply, Owner, PortId.PowerIn, WorkshopConnectionDomain.Electrical)) };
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
            Connections = new(new WorkshopConnection(Source, PortId.Supply, Owner,
                PortId.PowerIn, WorkshopConnectionDomain.Electrical))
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

/// <summary>The kick a <c>ContactWork</c> release gives a sphere struck through its centre (Multi-Domain §1, contact work and drive
/// ledger; Physics Core §5.6 item 5, Kick pass), derived from the declarations and the occurrence's recorded approach: the bounce alone
/// leaves at v_b = e·v_approach (e the pair restitution, the product of the two materials'), or 0 at or below the pair's bounce
/// threshold; the kick adds λ = min(m·(v_t − v_b), B ÷ (v_t + ε_v)), the impulse to the target or the partial one the balance B buys;
/// the sphere leaves at v_b + λ/m; the ledger's charge is λ·v_after and the store is debited the charge less its allowance
/// λ·ε_v.</summary>
internal static class ContactKick
{
    public readonly record struct Outcome(float Bounce, float Impulse, float Speed, float Charge, float Debit, bool Partial);

    /// <summary>The declared Basketball's (1 kg) and Bowling ball's (4 kg) pair restitution on the Bumper: the product of the two
    /// packages' declared materials (the pair rule of <c>WorkshopConstraintSolver.PairRestitution</c>), 0.55 × 1 and 0.14 × 1.</summary>
    public static float BallOnBumper => Pair(new CuriousContraptions.Elements.Ball.BallElementDeclaration().SceneBodies.Single().Material);
    public static float BowlingOnBumper =>
        Pair(new CuriousContraptions.Elements.BowlingBall.BowlingBallElementDeclaration().SceneBodies.Single().Material);
    public const float BallMass = 1f, BowlingMass = 4f;

    /// <summary>The declared balls' gravity (9.81 m/s²), the 480 Hz substep h and ε_v = 10⁻⁴ m/s (Physics Core, Solver Annex box rows).</summary>
    private const float Gravity = 9.81f, Substep = 1f / 480f, DriveResidual = 1e-4f;

    /// <summary>The pair bounce threshold of either ball on the Bumper, the larger of the two declared materials' (0.1 m/s each).</summary>
    public static float BumperThreshold => MathF.Max(
        new CuriousContraptions.Elements.Ball.BallElementDeclaration().SceneBodies.Single().Material.BounceThreshold,
        new CuriousContraptions.Elements.Bumper.BumperElementDeclaration().SceneBodies.Single().Material.BounceThreshold);

    private static float Pair(CuriousContraptions.Abstractions.MaterialProperties payload) =>
        payload.Restitution * new CuriousContraptions.Elements.Bumper.BumperElementDeclaration().SceneBodies.Single().Material.Restitution;

    public static Outcome Of(float mass, float restitution, float approach, float target, float balance, float threshold = 0f)
    {
        var bounce = approach > threshold ? restitution * approach : 0f;
        var full = mass * (target - bounce);
        var cap = balance / (target + DriveResidual);
        var impulse = MathF.Max(0f, MathF.Min(full, cap));
        var speed = bounce + impulse / mass;
        var charge = impulse * speed;
        return new(bounce, impulse, speed, charge, MathF.Max(0f, charge - impulse * DriveResidual), cap < full);
    }

    /// <summary>Walks every new occurrence of a store that no source charges, tick by tick, against the balance B the store held before
    /// it. An impact (approach above the pair's bounce threshold) is debited the kick B buys, within 2 % of its charge (the story's
    /// charge tolerance; failure excluded: a store paying more or less than its launch). A contact at or below the threshold does not
    /// bounce (v_b = 0), so the kick λ leaves the ball at most at λ/m (debit at most λ²/m less the allowance, within the same 2 %);
    /// and since a contact row only adds outward speed, the kicked ball moves inward no faster than free motion over the substep,
    /// v_approach + g·h, so it leaves at least at λ/m − v_approach − g·h (debit at least λ·that less the allowance; failure excluded: a
    /// store paying more than a launch buys, or a kick taking a store's balance for less than its impulse can do). Each passive
    /// occurrence is on a store that fails the payable test or a contact needing no kick, and each tick's balance is B less the tick's
    /// debits (within 2 % of the tick's charges, exact in a tick with none; failure excluded: a remainder lost or created). Returns each
    /// paid occurrence with its derived outcome, in order.</summary>
    public static List<(ContactWorkOccurrence Occurrence, Outcome Expected)> AssertUnsuppliedLedger(IReadOnlyList<WorkshopRead> reads,
        IReadOnlyList<ContactWorkLedger> ledgers, float preload, float mass, float restitution, float target, float threshold)
    {
        var paid = new List<(ContactWorkOccurrence, Outcome)>();
        var seen = new HashSet<uint>();
        var balance = preload;
        for (var tick = 0; tick < reads.Count; tick++)
        {
            var fresh = new List<ContactWorkOccurrence>();
            for (var i = 0; i < ledgers[tick].OccurrenceCount; i++)
            {
                var occurrence = ledgers[tick].Occurrence(i);
                if (occurrence.Sequence != 0 && seen.Add(occurrence.Sequence)) fresh.Add(occurrence);
            }
            var charges = 0f;
            foreach (var occurrence in fresh.OrderBy(value => value.Sequence))
            {
                var expected = Of(mass, restitution, occurrence.ApproachSpeed.Value, target, balance, threshold);
                if (occurrence.Effect == ContactWorkEffect.Passive)
                {
                    Assert.True(!StorePayable.Payable(balance, preload) || expected.Debit <= 0f,
                        $"a passive contact on a payable {balance} J store that buys {expected.Debit} J");
                    continue;
                }
                var impact = occurrence.ApproachSpeed.Value > threshold;
                var error = occurrence.Debit.Value - expected.Debit;
                var floor = expected.Impulse * (expected.Impulse / mass - occurrence.ApproachSpeed.Value - Gravity * Substep) -
                    expected.Impulse * DriveResidual;
                Assert.True(impact ? MathF.Abs(error) <= .02f * expected.Charge
                        : error <= .02f * expected.Charge && occurrence.Debit.Value >= floor,
                    $"paid contact {paid.Count} at tick {tick}: approach {occurrence.ApproachSpeed.Value} m/s on {balance} J, " +
                    $"debited {occurrence.Debit.Value} J where the kick buys {expected.Debit} J (resting floor {floor} J; {expected})");
                paid.Add((occurrence, expected));
                charges += expected.Charge;
                balance -= occurrence.Debit.Value;
            }
            var read = reads[tick].EnergyStores[0].Energy.Value;
            Assert.Equal(balance, read, .02f * charges);
            balance = read;
        }
        return paid;
    }
}
