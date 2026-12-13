using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>Which sources pay a drive (Multi-Domain §1, drive request; ENGINE-ROW-KERNEL coordinator ruling R1), through the real
/// compiler's supply graph (<see cref="TickControlComposition.Compose"/>), the drive request's split (<see cref="DriveRequest.Split"/>),
/// each source's reservation (<see cref="ElectricalSupply.Reserve"/>) and the drive ledger's payers (<see cref="LedgerProvision"/>,
/// <see cref="BudgetResolver"/>) on a built drive row: only the PowerIn path pays, the request splits over the closed sources by rated
/// power, the row's payers are those sources' lanes, and L8 settles it in proportion to their shares. The Run is
/// <see cref="DriveRequestSplitTests.AnEitherGateFedByTwoBatteriesIsPaidByBothByTheirRatings"/>.</summary>
public sealed class DriveSourceSplitTests
{
    private const ulong FirstBattery = 1, SecondBattery = 2, ConditionBattery = 3, Switch = 4, Gate = 8, Motor = 9;
    private const float Step = 1f / 480f, Tick = 1f / 120f;
    private const int Substeps = 4;
    /// <summary>Relative f32 rounding of a few products and quotients; each case's failure differs by a factor of 1.5 or more.</summary>
    private const float Rounding = 1e-5f;

    private static WorkshopConnection Link(ulong source, ulong target, PortId input = default) => BothGateTests.Link(source, target, input);

    /// <summary>Batteries 1 (120 W) and 2 (60 W) both on the Either gate's PowerIn; battery 3 through a switch is the gate's first
    /// condition; the gate supplies a Motor (torque 20 N·m, rated 20 rad/s). Without <paramref name="second"/> battery 2 is not wired;
    /// <paramref name="secondCharge"/> is battery 2's initial charge (0: empty).</summary>
    private static IPhysicsSceneDeclaration Machine(bool second = true, float secondCharge = 1f)
    {
        var parts = new IWorkshopInstance[]
        {
            PlacedParts.Battery(new(FirstBattery), -16, 3, 0, powerLimit: 120f),
            PlacedParts.Battery(new(SecondBattery), -10, 3, 0, powerLimit: 60f, initialCharge: secondCharge),
            PlacedParts.Battery(new(ConditionBattery), -4, 3, 0),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(Switch), 2, 1, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, ElectricalOrTests.Kind, new(Gate), 8, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), new(Motor), 14, 3, 0, 0, 0, 0, 1,
                new([new(new("speed"), 6f), new(new("torque"), 20f)])),
        };
        var links = new List<WorkshopConnection>
        {
            Link(FirstBattery, Gate), Link(ConditionBattery, Switch), Link(Switch, Gate, PortId.FirstIn), Link(Gate, Motor),
        };
        if (second) links.Add(Link(SecondBattery, Gate));
        return WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            new(new(2), WorkshopCadenceSettings.Default(), new(parts), Connections: new(links.ToArray())), new(1, 2));
    }

    private static int SourceOf(IPhysicsSceneDeclaration scene, ulong battery) =>
        Array.FindIndex(scene.Electrical.Sources.ToArray(), source => source.Owner == new GpuBodyId(battery));

    private static int MotorSlot(IPhysicsSceneDeclaration scene) =>
        scene.Prismatics.Length + Array.FindIndex(scene.Revolutes.ToArray(), joint => joint.Id == scene.RevoluteDrives[0].Joint);

    /// <summary>The Motor's paying sources this tick, every contact <paramref name="closed"/> or open.</summary>
    private static int[] Paying(IPhysicsSceneDeclaration scene, bool closed = true) =>
        TickControlComposition.Compose(scene.SupplyGraph, new(SupplyRoutes.Enables(scene)), _ => closed,
            PlacedParts.InitialElectrical(scene)).DriveSources[MotorSlot(scene)];

    /// <summary>The Motor's lanes for a 120 Hz tick: its request P_rated × dt split by its paying sources' ratings, each lane granted
    /// by its source's reservation of min(P_s × dt, balance), and given to a fresh provision.</summary>
    private static (LedgerProvision Provision, float[] Lanes, float[] Grants) Granted(IPhysicsSceneDeclaration scene, int[] paying)
    {
        var drive = scene.RevoluteDrives[0];
        var sources = scene.Electrical.Sources.ToArray();
        var ratings = sources.Select(source => source.MaximumPower.Value).ToArray();
        var lanes = new float[paying.Length];
        DriveRequest.Split(DriveRequest.Request(drive.MaxTorque, float.PositiveInfinity, drive.MaxSpeed, Tick), paying, ratings, lanes);
        var grants = new float[paying.Length];
        var provision = new LedgerProvision();
        provision.BeginTick();
        for (var k = 0; k < paying.Length; k++)
        {
            var source = sources[paying[k]];
            ElectricalSupply.Reserve(ElectricalEnable.Enabled, MathF.Min(source.MaximumPower.Value * Tick, source.InitialEnergy.Value),
                lanes.AsSpan(k, 1), grants.AsSpan(k, 1));
            provision.Grant(DriveSource(scene), paying[k], grants[k]);
        }
        return (provision, lanes, grants);
    }

    private static ulong DriveSource(IPhysicsSceneDeclaration scene) =>
        JointRowAssembly.Source(JointSourceKind.Revolute, MotorSlot(scene) - scene.Prismatics.Length);

    /// <summary>One substep of the Motor's drive row on a built table, a free 1 kg body driven toward 2 m/s with effort 100 N·h, its
    /// payers opened by <paramref name="provision"/>: the row, the payers and its committed impulse.</summary>
    private static (RowTable Table, int Row, LedgerPayers Payers, float Impulse, float Speed) Drive(IPhysicsSceneDeclaration scene,
        LedgerProvision provision)
    {
        var payers = new LedgerPayers();
        provision.Open(payers, [], [], Substeps);
        var table = new RowTable(); var bodies = new RowBodyTable();
        bodies.Add(1, 1f, Quaternion.Identity, Vector3.One, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        var source = DriveSource(scene);
        var r = table.Add(new(RowFamily.DriveRow, RowSourceTable.Drives, source, 0, 0, 0), new(RowSourceTable.Drives, source, 0, 0, 0),
            RowSoftness.Rigid, RowBoundKind.BudgetResolved, RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
        table.AddEntry(1, Vector3.UnitX, Vector3.Zero);
        table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = 2f;
        table.EffortLimit[r] = 100f * Step;
        table.Sort();
        provision.Assign(table, payers);
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        budgets.Charge(table, bodies, passes.Impulse, payers, diagnostics);
        provision.Settle(payers);
        return (table, r, payers, passes.Impulse[r], bodies.Velocity[0].X);
    }

    // Only the gate's PowerIn path pays its drive, and the request splits over the two closed batteries by rated power (failure
    // excluded: a drive paid by a condition battery, by one supply only, or split by order or equally). Batteries of 120 W and 60 W
    // both feed the Either gate's PowerIn; the condition battery feeds the switch on FirstIn. The Motor's paying sources are exactly
    // the two supplies; its 400 W × 1/120 s request splits 2 : 1 into lanes of 2.22 J and 1.11 J, each source grants its whole tick
    // allowance (1 J and 0.5 J), and one solved substep debits the two lanes 2 : 1, together the row's charge.
    [Fact]
    public void AnEitherGateFedByTwoBatteriesSplitsItsDriveByTheirRatings()
    {
        var scene = Machine();
        var (first, second) = (SourceOf(scene, FirstBattery), SourceOf(scene, SecondBattery));
        var paying = Paying(scene);
        Assert.Equal(new[] { first, second }.Order(), paying);
        Assert.DoesNotContain(SourceOf(scene, ConditionBattery), paying);
        var (provision, lanes, grants) = Granted(scene, paying);
        var request = DriveRequest.Request(20f, float.PositiveInfinity, 20f, Tick);
        Assert.Equal(request * 2f / 3f, lanes[Array.IndexOf(paying, first)], request * Rounding);
        Assert.Equal(request / 3f, lanes[Array.IndexOf(paying, second)], request * Rounding);
        Assert.Equal(1f, grants[Array.IndexOf(paying, first)], Rounding);
        Assert.Equal(.5f, grants[Array.IndexOf(paying, second)], Rounding);
        var (table, r, payers, impulse, speed) = Drive(scene, provision);
        Assert.Equal(2, table.ConsumerCount[r]);
        var charge = impulse * speed;
        var a = provision.Debited(DriveSource(scene), first); var b = provision.Debited(DriveSource(scene), second);
        Assert.True(charge > 0f);
        Assert.Equal(charge, a + b, charge * Rounding);
        Assert.Equal(2f * b, a, charge * Rounding);
        Assert.Equal((1f + .5f) / Substeps / (2f + DriveLedger.DriveResidual), table.ImpulseCap[r], Rounding * table.ImpulseCap[r]);
        Assert.Equal(0f, payers.Debited.Take(payers.Count).Sum() - (a + b), charge * Rounding);
    }

    // One empty battery and a single wired battery each leave the drive one paying source, which takes the whole request and pays the
    // whole charge (failure excluded: an empty battery still drawn on, or a lone source charged only its rated fraction). Battery 2
    // empty, or not wired: the Motor's paying source is battery 1 alone, its lane is the whole 3.33 J request, granted battery 1's
    // 1 J allowance, and its one payer is debited the row's whole charge.
    [Theory]
    [InlineData(true, 0f)]
    [InlineData(false, 1f)]
    public void ASingleClosedSourcePaysTheWholeDrive(bool second, float secondCharge)
    {
        var scene = Machine(second, secondCharge);
        var first = SourceOf(scene, FirstBattery);
        var paying = Paying(scene);
        Assert.Equal(new[] { first }, paying);
        var (provision, lanes, grants) = Granted(scene, paying);
        Assert.Equal(DriveRequest.Request(20f, float.PositiveInfinity, 20f, Tick), lanes[0]);
        Assert.Equal(1f, grants[0], Rounding);
        var (table, r, _, impulse, speed) = Drive(scene, provision);
        Assert.Equal(1, table.ConsumerCount[r]);
        Assert.Equal(1f / Substeps / (2f + DriveLedger.DriveResidual), table.ImpulseCap[r], Rounding * table.ImpulseCap[r]);
        Assert.Equal(impulse * speed, provision.Debited(DriveSource(scene), first), impulse * speed * Rounding);
    }

    // Boundary: a drive with no closed source has no row, as an unsupplied drive (failure excluded: a drive driving on an open route).
    // The machine compiled and admitted, its tick inputs composed from its supply graph and L4 assembled on its world: with the gate's
    // condition switch open, the Motor's paying list is empty and L4 adds no drive row; closed (control), two sources and one row.
    [Theory]
    [InlineData(false, 0, 0)]
    [InlineData(true, 2, 1)]
    public void ADriveWithNoClosedSourceHasNoRow(bool closed, int sources, int rows)
    {
        var scene = Machine();
        var admitted = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var inputs = TickControlComposition.Compose(scene.SupplyGraph,
            new(SupplyRoutes.Enables(scene)) { DriveTarget = PhysicsGpuAbi.ReadDriveTargets(admitted).TargetSpeeds() }, _ => closed,
            PlacedParts.InitialElectrical(scene));
        Assert.Equal(sources, inputs.DriveSources[MotorSlot(scene)].Length);
        var table = RowCapture.Of(admitted, inputs, scene.DrivenSurfaces).Table;
        Assert.Equal(rows, Enumerable.Range(0, table.Count).Count(r => table.Key[r].Family == RowFamily.DriveRow));
    }

    // A drive with closed sources whose every lane is spent keeps its row in the table, capped at 0 with no pass, exactly as an off
    // drive; one lane still holding a share keeps it active on that share alone (coordinator ruling R1 item 5; failure excluded: a spent
    // drive still pushing, or a drive whose other source still delivers switched off). Lanes on two sources: both spent; or one spent
    // and the other holding 0.5 J for the tick.
    [Theory]
    [InlineData(0f, false)]
    [InlineData(.5f, true)]
    public void ASpentDriveKeepsItsRowWithNoPassWhileAnyLaneDelivers(float secondGrant, bool active)
    {
        var scene = Machine();
        var (first, second) = (SourceOf(scene, FirstBattery), SourceOf(scene, SecondBattery));
        var provision = new LedgerProvision();
        provision.BeginTick();
        provision.Grant(DriveSource(scene), first, 0f);
        provision.Grant(DriveSource(scene), second, secondGrant);
        var (table, r, _, impulse, _) = Drive(scene, provision);
        Assert.Equal(2, table.ConsumerCount[r]);
        Assert.Equal(active, table.PassMask[r] != RowPasses.None);
        var cap = secondGrant / Substeps / (2f + DriveLedger.DriveResidual);
        Assert.Equal(cap, table.Upper[r], Rounding * MathF.Max(cap, 1f));
        Assert.Equal(active ? cap : 0f, impulse, Rounding * MathF.Max(cap, 1f));
    }

    // The tick inputs refuse a paying list no compiled route produces (failure excluded: a drive paid by a source that is not admitted,
    // not enabled, or named twice). One enabled and one disabled source, one driven slot: [0] is admitted; [2], [-1], [0, 0], [1, 0] and
    // [1] (the disabled source) are refused.
    [Fact]
    public void TickInputsRefuseAPayingListThatIsNotAdmittedEnabledAndAscending()
    {
        static PhysicsTickInputs Inputs(params int[] paying) => new([ElectricalEnable.Enabled, ElectricalEnable.Disabled], [paying]);
        Inputs(0).Validate(2, [true], 0, []);
        foreach (var invalid in new[] { new[] { 2 }, [-1], [0, 0], [1, 0], [1] })
            Assert.Equal("Physics tick inputs must name each paying source once, admitted and enabled, in ascending order.",
                Assert.Throws<ArgumentException>(() => Inputs(invalid).Validate(2, [true], 0, [])).Message);
    }
}
