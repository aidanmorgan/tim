using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Story 9A.39 (CAT-005, EL-196): the Battery is a generic instance of its package. Its finite store, its enable state and
/// its run-time control come only from the declaration; the shared compiler builds the store and the production WorkshopSimulation
/// (the worker engine) runs it, tick by tick.</summary>
public sealed class SourceStoreInstanceTests
{
    private static readonly GpuBodyId Gate = new(1), Source = new(3), Ball = new(5), Bumper = new(6);
    private static readonly WorkshopCadenceSettings Settings = WorkshopCadenceSettings.Default();

    private static WorkshopConnection Power(GpuBodyId source, GpuBodyId target) =>
        new(source, new PortId("Supply"), target, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);

    /// <summary>A Powered Gate at the origin and a source beside it, wired Supply → PowerIn unless <paramref name="wired"/> is false.</summary>
    private static WorkshopConstruction GateBench(WorkshopGenericInstance source, bool wired = true) =>
        new(new(2), Settings, new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), Gate, 0, 3, 0, 0, 0, 0, 1), source),
            Connections: wired ? new(Power(source.Id, Gate)) : WorkshopConnections.Empty);

    /// <summary>A heavy ball that empties a Bumper's contact-work store, the store recharged by the source wired to its PowerIn.</summary>
    private static WorkshopConstruction RechargeBench(WorkshopGenericInstance source, float strength = 8f) =>
        new(new(2), Settings, new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bowling"), Ball, 0, 6, 0, 0, 0, 0, 1), PlacedParts.Bumper(Bumper, 0, 3, 0, (float)(strength)), source),
            Connections: new(Power(source.Id, Bumper)));



    private static ElectricalSourceRead SourceRead(WorkshopRead read) =>
        Enumerable.Range(0, read.Electrical.Count).Select(i => read.Electrical[i]).Single(row => row.Owner == Source);
    private static ActuatorDriveRead Blade(WorkshopRead read) => read.Presentation.Actuators.ToArray().Single(row => row.Owner == Gate);

    /// <summary>The gate drive's force cap F_max (N; CAT-051's declared drive, 60 N), which bounds its drive row's impulse at F_max·h.</summary>
    private const float GateEffort = 60f;

    /// <summary>The drive ledger's debit of the gate's source (Multi-Domain §1, drive ledger; epics :4653): each tick the source pays
    /// the gate drive's committed positive work, its <c>TickWork</c>, and never more; a holding row's charge within its ledger allowance
    /// |λ|·ε_v goes undebited, at most F_max·h·ε_v = 60 N × 1/480 s × 10⁻⁴ m/s = 1.25 × 10⁻⁵ J in each of the tick's four substeps,
    /// 5 × 10⁻⁵ J a tick, the one allowance on both sides (failure: the deleted on-or-off supplied drive, which debits nothing while the
    /// gate moves, short by the whole tick work, up to 1 J at the 120 W rating; or a source drained by motion its drive row did not do,
    /// over by the stolen work). The balance falls by exactly what is debited: the represented balance is the authored energy less the
    /// summed debits, to 0.001 J over the run, the accounting bound the store test above uses.</summary>
    private static void AssertDebitsTheGatesWork(IReadOnlyList<WorkshopRead> reads, float initial)
    {
        double accepted = 0;
        foreach (var read in reads)
        {
            var source = SourceRead(read);
            var work = Blade(read).Motor!.Value.TickWork;
            const float allowance = 4f * GateEffort * (1f / 480f) * 1e-4f;
            Assert.True(source.Debit.Value <= work + allowance && source.Debit.Value >= work - allowance,
                $"tick {read.Tick.Value}: the source was debited {source.Debit.Value:E5} J for {work:E5} J of the gate drive's work");
            accepted += source.Debit.Value;
            Assert.InRange(initial - (source.Balance.Bulk + (double)source.Balance.Remainder) - accepted, -.001, .001);
        }
    }

    // ---------- supply ----------

    // CAT-005 §5: an enabled source wired to the gate supplies it from the first committed tick after Run and the blade opens; a
    // disabled one never does and its charge never moves. The gate's drive now pays its source through its request lane (Multi-Domain
    // §1, drive request and drive ledger; the story's Deletes remove the on-or-off supplied drive that debited nothing): enabled, the
    // source is debited the drive's committed positive work each tick, which opening the 1 kg blade against its weight, spring and
    // damper makes positive; disabled, it is debited nothing and keeps its whole 3600 J.
    [Theory]
    [InlineData(ElectricalEnable.Enabled)]
    [InlineData(ElectricalEnable.Disabled)]
    public async Task AnEnabledStoreSuppliesTheGateFromTheFirstCommittedTickAndADisabledOneNeverDoes(ElectricalEnable enabled)
    {
        await using var harness = await WorkshopIntegrationHarness.Building(GateBench(PlacedParts.Battery(Source, 3, 3, 0, enabled: enabled)));
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Run)).Result).Outcome);
        var reads = await harness.Advance(240);
        Assert.All(reads, read => Assert.Equal(enabled, SourceRead(read).Enabled));
        if (enabled == ElectricalEnable.Enabled)
        {
            Assert.All(reads, read => Assert.True(Blade(read).SupplyClosed));
            Assert.True(Blade(reads[^1]).Coordinate > 1.5f, $"open blade at {Blade(reads[^1]).Coordinate} m");
            AssertDebitsTheGatesWork(reads, 3600f);
            Assert.True(SourceRead(reads[0]).Debit.Value > 0f, "the opening gate is paid from the first committed tick");
        }
        else
        {
            Assert.All(reads, read => Assert.Equal((3600f, 0f), (SourceRead(read).Remaining.Value, SourceRead(read).Debit.Value)));
            Assert.All(reads, read => Assert.False(Blade(read).SupplyClosed));
            Assert.All(reads, read => Assert.InRange(Blade(read).Coordinate, -1e-3f, 1e-3f));
        }
    }

    // B6 and the CAT-005 negative controls: an unwired source supplies nothing; a consumer cannot feed a source; an activation link
    // cannot stand in for the electrical wire into the source or the gate.
    [Fact]
    public async Task NoWireAReversedWireOrAnActivationLinkGivesNoSupply()
    {
        await using (var harness = await WorkshopIntegrationHarness.Building(GateBench(PlacedParts.Battery(Source, 3, 3, 0), wired: false)))
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Run)).Result).Outcome);
            var reads = await harness.Advance(120);
            Assert.All(reads, read => Assert.False(Blade(read).SupplyClosed));
            Assert.All(reads, read => Assert.InRange(Blade(read).Coordinate, -1e-3f, 1e-3f));
        }
        var unwired = GateBench(PlacedParts.Battery(Source, 3, 3, 0), wired: false);
        EditRefusal.Is(WorkshopEditRejection.MalformedConnection, () => (unwired with { Connections = new(Power(Gate, Source)) }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.MalformedConnection, () => (unwired with { Connections = new(
            new WorkshopConnection(Source, new PortId("Supply"), Gate, new PortId("PowerIn"), WorkshopConnectionDomain.Activation)) }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        var withSwitch = unwired with { Instances = unwired.Instances.With(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(7), -3, 1, 0, 0, 0, 0, 1)) };
        EditRefusal.Is(WorkshopEditRejection.MalformedConnection, () => (withSwitch with { Connections = new(
            new WorkshopConnection(new(7), new PortId("ActivationOut"), Source, new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)) }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
    }

    // ---------- the finite store ----------

    // EL-196: each committed tick pays at most the declared power over its 1/120 s phase and never overdraws the previous balance.
    // Debit is accepted per-commit work; the represented B/R balance retains small payments that display rounding hides.
    // Check bounded material loss over eight seconds, rather than subtracting rounded display values. An empty store
    // delivers nothing; the heavy ball empties the Bumper's store so the source has demand to meet.
    [Theory]
    [InlineData(3600f, 10f, 1f, 8f)]
    [InlineData(60f, 480f, 1f, 20f)]
    [InlineData(120f, 30f, .5f, 8f)]
    [InlineData(14400f, 480f, 1f, 20f)]
    [InlineData(600f, 10f, 0f, 8f)]
    public async Task TheStorePaysWithinItsPowerLimitAndNeverOverdrawsItsCommittedBalance(float capacity, float power, float charge, float strength)
    {
        await using var harness = await WorkshopIntegrationHarness.Building(RechargeBench(PlacedParts.Battery(Source, 3, 1, 0, capacity, power, charge), strength));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, harness.Construction, new(1, 2));
        var declared = Assert.Single(scene.Electrical.Sources.ToArray());
        Assert.Equal((capacity, power, charge, ElectricalEnable.Enabled), (declared.Capacity.Value, declared.MaximumPower.Value, declared.InitialFraction, declared.Enabled));
        var initial = capacity * charge;
        Assert.Equal(initial, SourceRead(harness.Committed).Remaining.Value);
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Run)).Result).Outcome);
        var reads = await harness.Advance(960);
        // Independently stated 120 Hz accounting contract; a millionth of it admits the f32 rounding of a tick's summed payments.
        var limit = power * (1f / 120f) * 1.000001f;
        double previousBalance = initial;
        double accepted = 0;
        foreach (var read in reads)
        {
            var source = SourceRead(read);
            Assert.InRange(source.Debit.Value, 0f, limit);
            Assert.True(source.Debit.Value <= previousBalance);
            var represented = source.Balance.Bulk + (double)source.Balance.Remainder;
            Assert.InRange(represented, 0, previousBalance);
            accepted += source.Debit.Value;
            // 0.001 J over eight seconds is at most 0.00125% of the smallest 80 J power budget.
            // This detects repeated scalar-rounding waste without requiring exact display-counter subtraction.
            Assert.InRange(initial - represented - accepted, -.001, .001);
            previousBalance = represented;
        }
        if (charge == 0f) Assert.All(reads, read => Assert.Equal((0f, 0f), (SourceRead(read).Debit.Value, read.EnergyStores[0].Supplied.Value)));
        else Assert.Contains(reads, read => SourceRead(read).Debit.Value > 0f);
        // The 60 J store at 480 W runs dry while the Bumper still wants work: it is empty once it holds less than its minimum payable
        // work, 60 J × 2⁻¹⁸ = 229 µJ (Multi-Domain §1, empty source), paying on the tick it empties, and from then on it reads unavailable,
        // pays nothing and keeps its residue; each preceding debit is accounted for by its committed balance transition.
        if (capacity == 60f)
        {
            var empty = reads.FindIndex(read => !SourceRead(read).Available);
            Assert.True(empty > 0, "the small store depletes");
            Assert.True(SourceRead(reads[empty]).Debit.Value > 0f);
            Assert.True(SourceRead(reads[empty]).Balance.Available < MathF.ScaleB(60f, -18),
                $"the emptied store can pay {SourceRead(reads[empty]).Balance.Available:E4} J, not below its 229 µJ minimum payable work");
            Assert.All(reads.Skip(empty + 1), read => Assert.Equal((false, 0f, SourceRead(reads[empty]).Remaining.Value),
                (SourceRead(read).Available, SourceRead(read).Debit.Value, SourceRead(read).Remaining.Value)));
        }
    }

    // One compile law for every declared Source: a synthetic store names its own keys, and its values compile as given (f32, the
    // initial energy capacity × charge in f32); the enable state is exactly the two Choice indices.
    [Fact]
    public void ASyntheticStoreCompilesItsOwnKeysAndValues()
    {
        var store = new SupplySourceStoreDescriptor(new("q"), new("p"), new("f"), new("on"));
        static InstanceParameterCollection Values(float on) => new([new(new("q"), 777.5f), new(new("p"), 33.25f), new(new("f"), .375f), new(new("on"), on)]);
        var off = WorkshopPhysicsCompiler.ElectricalSourceFor(new(10), new(9), store, Values(0f), []);
        Assert.Equal((new GpuBodyId(9), 777.5f, 33.25f, .375f, ElectricalEnable.Disabled),
            (off.Owner, off.Capacity.Value, off.MaximumPower.Value, off.InitialFraction, off.Enabled));
        Assert.Equal(BitConverter.SingleToInt32Bits(777.5f * .375f), BitConverter.SingleToInt32Bits(off.InitialEnergy.Value));
        Assert.Equal(ElectricalEnable.Enabled, WorkshopPhysicsCompiler.ElectricalSourceFor(new(10), new(9), store, Values(1f), []).Enabled);
        foreach (var undefined in new[] { .5f, 2f, -1f, float.NaN })
            Assert.Throws<ArgumentException>(() => WorkshopPhysicsCompiler.ElectricalSourceFor(new(10), new(9), store, Values(undefined), []));
        // The Battery's compiled store is exactly its package's store over its own parameters.
        var battery = PlacedParts.Battery(Source, 3, 1, 0, 1234.5f, 77.25f, .625f, ElectricalEnable.Disabled);
        var compiled = Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, GateBench(battery), new(1, 2)).Electrical.Sources.ToArray());
        var batteryStore = (DeclaredPhysics.Of(new PartId("battery")).Electrical?.SupplyGraph.Nodes ?? []).OfType<SupplySourceDescriptor>().Single().Payment;
        var identities = GateBench(battery).Instances.Identities[Source];
        Assert.Equal(WorkshopPhysicsCompiler.ElectricalSourceFor(identities.Supply.Values.First().Source, Source, batteryStore, battery.Parameters, identities.Hinges), compiled);
        // A synthetic source its shaft pays keeps its own keys and values too, names the hinge it declares, and stores nothing.
        var hinge = new CompiledHingeIdentities(new(11), new(1), [], new(12));
        var shaft = WorkshopPhysicsCompiler.ElectricalSourceFor(new(10), new(9),
            new SupplySourceShaftDescriptor(new(CoordinateKind.Revolute, 0), new("p"), new("t"), new("w"), new("e"), new("on")),
            new([new(new("p"), 33.25f), new(new("t"), 7.5f), new(new("w"), 2.25f), new(new("e"), .625f), new(new("on"), 0f)]), [hinge]);
        Assert.Equal((new GpuBodyId(9), 33.25f, 0f, ElectricalEnable.Disabled),
            (shaft.Owner, shaft.MaximumPower.Value, shaft.InitialEnergy.Value, shaft.Enabled));
        Assert.Equal(new ElectricalShaftPayment(hinge.Joint, 7.5f, 2.25f, .625f), shaft.Shaft);
        // Only a declared Source compiles one: every part compiles as many as it declares, and most declare none.
        Assert.All(TestBundle.Entries, entry =>
        {
            var part = PackageRuntimeParityTests.Placed(new PartId(entry.Metadata.Id));
            var sources = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new(new(2), Settings, new(part)), new(1, 2)).Electrical.Sources.ToArray();
            Assert.Equal((entry.Electrical?.SupplyGraph.Nodes ?? []).OfType<SupplySourceDescriptor>().Count(), sources.Count(source => source.Owner == part.Id));
        });
    }

    // The run-time control is the declaration's: a Source store whose enable state is RunControl has one, and so does the Motor, whose
    // RunControl speed is its one driven hinge's target (engine-revolute-drive-target). The same store declared BuildOnly, a store-less
    // supply part and a part without a supply have none.
    [Fact]
    public void ARunTimeControlExistsOnlyWhereThePackageDeclaresABoundParameterRunEditable()
    {
        Assert.Equal(new[] { new DeclaredRunControl(new("speed"), RunControlLane.RevoluteDriveTarget, Coordinate: new CoordinateReference(CoordinateKind.Revolute, 0)) }, DeclaredPhysics.RunControls(RuntimeTestServices.Bundle, new PartId("motor")));
        var entry = DeclaredPhysics.Of(new PartId("battery"));
        Assert.Equal(new[] { new DeclaredRunControl(new("enabled"), RunControlLane.SourceEnable, new("source")) }, DeclaredPhysics.RunControls(RuntimeTestServices.Bundle, entry));
        Assert.Equal(DeclaredPhysics.RunControls(RuntimeTestServices.Bundle, entry), DeclaredPhysics.RunControls(RuntimeTestServices.Bundle, new PartId("battery")));
        var buildOnly = entry with { Metadata = entry.Metadata with { Parameters = entry.Metadata.Parameters
            .Select(parameter => parameter with { RunEdit = ParameterRunEdit.BuildOnly }).ToArray() } };
        Assert.Empty(DeclaredPhysics.RunControls(RuntimeTestServices.Bundle, buildOnly));
        Assert.Empty(DeclaredPhysics.RunControls(RuntimeTestServices.Bundle, new PartId("powered_gate")));
        Assert.Empty(DeclaredPhysics.RunControls(RuntimeTestServices.Bundle, new PartId("switch")));
        Assert.Empty(DeclaredPhysics.RunControls(RuntimeTestServices.Bundle, new PartId("ball")));
    }

    // ---------- the run-time control (ConfigureRunControl) ----------

    // A Running control is applied for the next physics tick: the committed source reports it, the gate's supply opens or closes with
    // it, and the authored construction, its revision and its value are untouched.
    [Fact]
    public async Task ARunningControlIsAppliedOnTheNextTickAndLeavesTheAuthoredConstructionAlone()
    {
        await using var harness = await WorkshopIntegrationHarness.Building(GateBench(PlacedParts.Battery(Source, 3, 3, 0)));
        var authored = harness.Construction;
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Run)).Result).Outcome);
        var open = await harness.Advance(120);
        Assert.True(Blade(open[^1]).SupplyClosed);
        var receipt = (await harness.Execute(WorkshopCommandKind.ConfigureRunControl, runControl: harness.RunControl(Source, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Disabled)))).Result;
        Assert.Equal((WorkshopCommandOutcome.Applied, WorkshopRejection.None), (receipt.Outcome, receipt.Reason));
        Assert.Equal(authored, harness.Construction);
        var next = await harness.Advance(1);
        Assert.Equal(ElectricalEnable.Disabled, SourceRead(next[0]).Enabled);
        Assert.False(Blade(next[0]).SupplyClosed);
        var closing = await harness.Advance(360);
        Assert.All(closing, read => Assert.False(Blade(read).SupplyClosed));
        Assert.InRange(Blade(closing[^1]).Coordinate, -1e-2f, 1e-2f);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Execute(WorkshopCommandKind.ConfigureRunControl, runControl: harness.RunControl(Source, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Enabled)))).Result.Outcome);
        var again = await harness.Advance(1);
        Assert.Equal(ElectricalEnable.Enabled, SourceRead(again[0]).Enabled);
        Assert.True(Blade(again[0]).SupplyClosed);
        Assert.Equal(authored, harness.Construction);
        Assert.Equal(authored.Revision, harness.Construction.Revision);
    }

    // A Paused control is held until Resume; a second control while paused reverses it (the source continues to supply and the gate opens); a held control is applied on the first tick after Resume.
    [Fact]
    public async Task APausedControlIsHeldReversedByASecondAndAppliedOnResume()
    {
        var bench = GateBench(PlacedParts.Battery(Source, 3, 3, 0));
        List<WorkshopRead> plain;
        await using (var control = await WorkshopIntegrationHarness.Building(bench))
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, ((await control.Execute(WorkshopCommandKind.Run)).Result).Outcome);
            plain = await control.Advance(120);
        }
        await using var harness = await WorkshopIntegrationHarness.Building(bench);
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Run)).Result).Outcome);
        var first = await harness.Advance(30);
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Pause)).Result).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Execute(WorkshopCommandKind.ConfigureRunControl, runControl: harness.RunControl(Source, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Disabled)))).Result.Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Execute(WorkshopCommandKind.ConfigureRunControl, runControl: harness.RunControl(Source, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Enabled)))).Result.Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Resume)).Result).Outcome);
        var reversed = first.Concat(await harness.Advance(90)).ToList();
        foreach (var run in new[] { plain, reversed })
        {
            Assert.All(run, read => Assert.Equal(ElectricalEnable.Enabled, SourceRead(read).Enabled));
            Assert.All(run, read => Assert.True(Blade(read).SupplyClosed));
            Assert.True(Blade(run[^1]).Coordinate > .2f);
        }
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Pause)).Result).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Execute(WorkshopCommandKind.ConfigureRunControl, runControl: harness.RunControl(Source, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Disabled)))).Result.Outcome);
        Assert.Equal(ElectricalEnable.Enabled, SourceRead(harness.Committed).Enabled);
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Resume)).Result).Outcome);
        var resumed = await harness.Advance(1);
        Assert.Equal(ElectricalEnable.Disabled, SourceRead(resumed[0]).Enabled);
        Assert.False(Blade(resumed[0]).SupplyClosed);
    }

    // A control held while Paused is applied by a Step, as by Resume: the stepped committed read carries the held value.
    [Fact]
    public async Task APausedControlIsAppliedByTheNextStep()
    {
        await using var harness = await WorkshopIntegrationHarness.Building(GateBench(PlacedParts.Battery(Source, 3, 3, 0)));
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Run)).Result).Outcome);
        await harness.Advance(30);
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Pause)).Result).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Execute(WorkshopCommandKind.ConfigureRunControl,
            runControl: harness.RunControl(Source, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Disabled)))).Result.Outcome);
        Assert.Equal(ElectricalEnable.Enabled, SourceRead(harness.Committed).Enabled);
        var tick = harness.Committed.Tick.Value;
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Step)).Result).Outcome);
        Assert.Equal(tick + 1, harness.Committed.Tick.Value);
        Assert.Equal(ElectricalEnable.Disabled, SourceRead(harness.Committed).Enabled);
        Assert.False(Blade(harness.Committed).SupplyClosed);
    }

    // The control is refused outside a run, and for any owner but the unlocked part whose compiled row it names: a locked source
    // (which compiles no row), the gate, a ball and an unknown identity are each refused as foreign to the battery's row
    // (engine-run-control-table: the typed ForeignRunControl replaces the former catch-all InvalidConstruction).
    [Fact]
    public async Task TheControlIsRefusedOutsideARunAndForAnyOwnerWithoutARunControlledStore()
    {
        var bench = GateBench(PlacedParts.Battery(Source, 3, 3, 0));
        bench = bench with { Instances = bench.Instances.With(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), Ball, -3, 3, 0, 0, 0, 0, 1))
            .With(PlacedParts.Battery(new(8), 6, 3, 0) with { Locked = true }) };
        await using var harness = await WorkshopIntegrationHarness.Building(bench);
        var build = (await harness.Execute(WorkshopCommandKind.ConfigureRunControl, runControl: harness.RunControl(Source, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Disabled)))).Result;
        Assert.Equal((WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), (build.Outcome, build.Reason));
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Run)).Result).Outcome);
        var control = harness.RunControl(Source, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Disabled));
        foreach (var owner in new GpuBodyId[] { new(8), Gate, Ball, new(99) })
        {
            var refused = (await harness.Execute(WorkshopCommandKind.ConfigureRunControl, runControl: control with { Owner = owner })).Result;
            Assert.Equal((WorkshopCommandOutcome.Rejected, WorkshopRejection.ForeignRunControl), (refused.Outcome, refused.Reason));
        }
        var reads = await harness.Advance(2);
        Assert.All(reads, read => Assert.Equal(ElectricalEnable.Enabled, SourceRead(read).Enabled));
    }

    // ---------- lifecycle ----------

    // Reset restores the built state exactly and retires the control; a save made during the run holds the authored value, never the
    // control; that save loads to the same construction, and a run of it replays the never-controlled run bit for bit.
    [Fact]
    public async Task ResetIsExactAndClearsTheControlAndASaveDuringRunKeepsTheAuthoredValue()
    {
        var bench = GateBench(PlacedParts.Battery(Source, 3, 3, 0, 1800f, 60f, .75f));
        List<WorkshopRead> plain;
        await using (var control = await WorkshopIntegrationHarness.Building(bench))
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, ((await control.Execute(WorkshopCommandKind.Run)).Result).Outcome);
            plain = await control.Advance(180);
        }
        await using var harness = await WorkshopIntegrationHarness.Building(bench);
        var built = harness.Committed;
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Run)).Result).Outcome);
        await harness.Advance(60);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Execute(WorkshopCommandKind.ConfigureRunControl, runControl: harness.RunControl(Source, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Disabled)))).Result.Outcome);
        var disabled = await harness.Advance(60);
        Assert.All(disabled, read => Assert.Equal(ElectricalEnable.Disabled, SourceRead(read).Enabled));
        var saved = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(harness.Construction, new(9)));
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, saved).Construction;
        Assert.Equal(bench, loaded);
        Assert.Equal(1f, Assert.IsType<WorkshopGenericInstance>(loaded.Instances[1]).Parameters[new("enabled")]);
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Reset)).Result).Outcome);
        NoFixedCapacityTests.AssertSameState(built, harness.Committed, "Reset");
        Assert.Null(harness.Simulation.HeldRunControl(harness.RunControl(Source, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Enabled)).Control));
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await harness.Execute(WorkshopCommandKind.Run)).Result).Outcome);
        var replay = await harness.Advance(180);

        await using var reloaded = await WorkshopIntegrationHarness.Building(loaded);
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await reloaded.Execute(WorkshopCommandKind.Run)).Result).Outcome);
        var fromSave = await reloaded.Advance(180);
        // Each run starts from the authored 1800 J × 0.75 = 1350 J and pays its gate drive's committed work (the drive ledger); the run
        // after Reset and the run of the save replay the never-controlled run: the same committed balance at every tick.
        foreach (var run in new[] { plain, replay, fromSave })
        {
            Assert.All(run, read => Assert.Equal(ElectricalEnable.Enabled, SourceRead(read).Enabled));
            AssertDebitsTheGatesWork(run, 1350f);
            Assert.All(run, read => Assert.True(Blade(read).SupplyClosed));
            Assert.True(Blade(run[^1]).Coordinate > .2f, "the authored enabled source opens its gate after Reset or load");
            Assert.Equal(plain.Select(read => SourceRead(read).Remaining.Value), run.Select(read => SourceRead(read).Remaining.Value));
        }
    }
}
