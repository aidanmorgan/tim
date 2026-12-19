using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL L4 assembly through the solver kernel test interface's captured view: each scene is a real compiled Run
/// stepped by the production engine, and its next tick's first substep's row table is captured from the committed world by a
/// production tick of an engine of the capture's own (<see cref="RowCapture"/>). Assertions read row kinds and counts per family and per co-solve
/// key (the dynamic bodies a row joins), each row's softness, bound and passes, and the canonical order; expected counts are derived
/// from the scene's declarations and the Physics Core §5.5 and §5.6 tables.</summary>
public sealed class RowAssemblyTests
{
    private const float Step = 1f / 480f;
    private const RowPasses Every = RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick;
    private const RowPasses AfterPush = RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick;
    private static readonly LawMaterial Grippy = new(0f, .1f, .5f, .05f);

    private static int Count(RowTable table, RowFamily family, params uint[] bodies) =>
        Rows(table, family, bodies).Count();

    private static IEnumerable<int> Rows(RowTable table, RowFamily family, params uint[] bodies)
    {
        var key = bodies.Order().ToArray();
        for (var r = 0; r < table.Count; r++)
            if (table.Key[r].Family == family && table.CoSolveKey(r).SequenceEqual(key)) yield return r;
    }

    private static uint Slot(IPhysicsSceneDeclaration scene, GpuBodyId id) => (uint)scene.Layout.GetBodySlot(id);

    /// <summary>A box resting flat on a static box touches it at its face's four clipped corners, one collider pair: four normal rows
    /// (unilateral, every pass, `Soft` with a capped Push bias or `Speculative` with target −s/h) and one central friction patch of a
    /// face, its two tangents and its twist (the four corners give a non-zero RMS radius), bounded by μ = √(0.5 × 0.5) times exactly
    /// those four normal rows, after Push only. No rolling rows: a flat face rolls on neither side.</summary>
    [Fact]
    public async Task EveryRestingBoxOfTheGridGivesFourNormalRowsAndOneThreeRowFrictionPatch()
    {
        await using var run = await FixtureRun.Admit(RowKernelPerformanceFixtures.RestingGrid(8));
        for (var tick = 0; tick < 60; tick++) await run.Advance();
        var capture = run.Capture();
        var (table, bodies) = (capture.Table, capture.Bodies);

        Assert.Equal(64, bodies.Count);
        Assert.Equal(64 * 7, table.Count);
        foreach (var id in run.Fixture.Bodies)
        {
            var slot = Slot(run.Fixture.Physics, id);
            var normals = Rows(table, RowFamily.ContactNormal, slot).ToArray();
            var friction = Rows(table, RowFamily.FrictionPatch, slot).ToArray();
            Assert.Equal(4, normals.Length);
            Assert.Equal(3, friction.Length);
            Assert.Equal(0, Count(table, RowFamily.RollingRow, slot));
            foreach (var r in normals)
            {
                Assert.Equal((RowBoundKind.Fixed, 0f, float.PositiveInfinity, Every), (table.Bound[r], table.Lower[r], table.Upper[r], table.PassMask[r]));
                if (table.Softness[r] == RowSoftness.Speculative)
                    Assert.Equal(-(table.Error[r] + ContactRowAssembly.SpeculativeSlop) / Step, table.TargetRelax[r]);
                else
                {
                    Assert.Equal(RowSoftness.Soft, table.Softness[r]);
                    Assert.Equal(0f, table.TargetRelax[r]);
                    Assert.InRange(table.TargetPush[r], -RowAssembly.PushSpeed, RowAssembly.PushSpeed);
                }
            }
            foreach (var r in friction)
            {
                Assert.Equal((RowBoundKind.Coulomb, .5f, AfterPush), (table.Bound[r], table.Coefficient[r], table.PassMask[r]));
                Assert.Equal(table.CoulombBlock[friction[0]], table.CoulombBlock[r]);
                Assert.Equal(normals.Order(), table.NormalRows.AsSpan(table.NormalStart[r], table.NormalCount[r]).ToArray().Order());
            }
        }
    }

    /// <summary>Canonical pair order (Physics Core §5.3; kernel postcondition 4): L3's contact points of a pile, fed to L4 as L3 produced
    /// them, reversed and shuffled, give one row sequence, every key in it strictly increasing, so row order is independent of
    /// traversal order. The pile's rows include pairs of two dynamic bodies, so the order is exercised between bodies, not only
    /// against the bin.</summary>
    [Fact]
    public async Task ThePileAssemblesToOneRowSequenceWhateverOrderL3GivesItsPoints()
    {
        await using var run = await FixtureRun.Admit(RowKernelPerformanceFixtures.MixedPile());
        for (var tick = 0; tick < 90; tick++) await run.Advance();
        var captured = run.Capture().Sources;
        var points = captured.Contacts.ToList();
        var reversed = Enumerable.Reverse(points).ToList();
        var seeded = new Random(11);
        var shuffled = points.OrderBy(_ => seeded.Next()).ToList();

        var sequences = new[] { points, reversed, shuffled }.Select(order =>
        {
            var table = new RowTable();
            var sources = new RowSources
            {
                BodySlots = captured.BodySlots, DynamicBodies = captured.DynamicBodies, Colliders = captured.Colliders,
                Contacts = order, Surfaces = captured.Surfaces, Prismatics = captured.Prismatics, Revolutes = captured.Revolutes,
                Transmissions = captured.Transmissions, Spans = captured.Spans,
            };
            new RowAssembler().Assemble(table, new RowBodyTable(), sources, Step);
            for (var o = 1; o < table.Count; o++)
                Assert.True(CanonicalRowOrder.Compare(table, table.Order[o - 1], table.Order[o]) < 0, $"rows {o - 1} and {o} tie or descend");
            return Enumerable.Range(0, table.Count).Select(o => table.Order[o])
                .Select(r => (string.Join(",", table.CoSolveKey(r).ToArray()), table.Key[r])).ToArray();
        }).ToArray();

        Assert.True(sequences[0].Length > 200, $"{sequences[0].Length} rows");
        Assert.Contains(sequences[0], row => row.Item1.Contains(','));
        Assert.Equal(sequences[0], sequences[1]);
        Assert.Equal(sequences[0], sequences[2]);
    }

    /// <summary>Architecture guard G6 of the canonical row order (Physics Core §8, canonical row order; testing guidance, architecture
    /// guards; epics.md, ENGINE-ROW-KERNEL architecture guards): the order fixes the Bland index, the sweep, the elimination's ties and
    /// the commit, which no behaviour test can see except through a tie, so it is read as a structural rule on hand-built keys through
    /// <see cref="RowTable.Sort"/>, the order the assembly sorts by. Rows sort first by co-solve key, the sorted dynamic body handles
    /// compared element by element, a key that is a prefix of another first; then by family; then by table id in its declared order;
    /// then by source handle; then by collider pair; then by row index; then by a contact normal's feature; and the key is total, so no
    /// two rows tie. G4's pile holds contact-pair rows only, so it never meets the table step. Nine rows on dynamic bodies 1 and 2,
    /// added in reverse of the expected order: on key {1}, three contact normals keyed as the assembly keys them (source 0, the
    /// collider pair as the pair, <c>ContactRowAssembly.NormalRow</c>), two that differ only in pair (2, then 5) and two of pair 5 that
    /// differ only in feature (3, then 7; in the assembly two points of one pair differ in row index as well as feature, so this key
    /// pair is built to check the feature step as a structural rule, not a case the assembly produces), then four <c>Declared</c> rows, from <c>Joints</c> (source 9, row indices 0 and 3, differing
    /// only in row index) and from <c>Surfaces</c> (sources 1 and 4); then a contact normal on {1, 2}; then one on {2}. Failures
    /// excluded: a longer key sorting before its prefix ({1, 2} before {1}); keys compared by length before their elements ({2} before
    /// {1, 2}); the table compared before the family (a <c>Joints</c> row before the contact normals); the table step missing, so the
    /// <c>Joints</c> rows with source 9 sort after the <c>Surfaces</c> row with source 1; the source handles out of order; the pair step
    /// missing or reversed (the contact normals of pairs 2 and 5 tie or swap); the row-index step missing or reversed (the two
    /// <c>Joints</c> rows tie or swap); the feature step missing or reversed (the two contact normals of pair 5 tie or swap). Each
    /// adjacent pair of the sorted rows compares strictly less, so a missing step is a tie the assertion names, whatever order the sort
    /// leaves tied rows in.</summary>
    [Fact]
    public void GuardG6RowsSortByCoSolveKeyFamilyTableSourcePairRowAndFeature()
    {
        (uint[] Bodies, RowFamily Family, RowSourceTable Source, ulong Handle, ulong Pair, int Row, uint Feature)[] expected =
        [
            ([1], RowFamily.ContactNormal, RowSourceTable.ContactPairs, 0, 2, 0, 3),
            ([1], RowFamily.ContactNormal, RowSourceTable.ContactPairs, 0, 5, 0, 3),
            ([1], RowFamily.ContactNormal, RowSourceTable.ContactPairs, 0, 5, 0, 7),
            ([1], RowFamily.DeclaredRow, RowSourceTable.Joints, 9, 0, 0, 0),
            ([1], RowFamily.DeclaredRow, RowSourceTable.Joints, 9, 0, 3, 0),
            ([1], RowFamily.DeclaredRow, RowSourceTable.Surfaces, 1, 0, 0, 0),
            ([1], RowFamily.DeclaredRow, RowSourceTable.Surfaces, 4, 0, 0, 0),
            ([1, 2], RowFamily.ContactNormal, RowSourceTable.ContactPairs, 0, 0, 0, 0),
            ([2], RowFamily.ContactNormal, RowSourceTable.ContactPairs, 0, 0, 0, 0),
        ];
        var table = new RowTable();
        foreach (var (bodies, family, source, handle, pair, row, feature) in Enumerable.Reverse(expected))
        {
            table.Add(new(family, source, handle, pair, row, feature), new(source, handle, pair, row, feature), RowSoftness.Soft,
                RowBoundKind.Fixed, RowPasses.Relax);
            foreach (var body in bodies) table.AddEntry(body, Vector3.UnitY, Vector3.Zero);
        }
        table.Sort();
        for (var o = 1; o < expected.Length; o++)
            Assert.True(CanonicalRowOrder.Compare(table, table.Order[o - 1], table.Order[o]) < 0, $"sorted rows {o - 1} and {o} tie or descend");
        // Row r of the table holds expected[n − 1 − r], so the canonical order reads the rows from last added to first.
        Assert.Equal(Enumerable.Range(0, expected.Length).Reverse(), table.Order.Take(expected.Length));
    }

    /// <summary>Rolling rows (Physics Core §5.6 item 2): a sphere rolls on a point, so its patch takes two rolling rows about the
    /// tangents; a cylinder lying on its side rolls on a line, so one row about its axis; a box face rolls on neither side (control).
    /// Each block is bounded by C_rr·r (the larger rolling coefficient, 0.05, times the rolling side's radius, 0.1 m) times the same
    /// normal rows as its friction patch. The sphere's single contact point gives a patch of radius 0, so its friction patch has its
    /// two tangents and no twist.</summary>
    [Fact]
    public void ASphereRollsAboutTwoTangentsALyingCylinderAboutItsAxisAndABoxNotAtAll()
    {
        var scene = new LawScene();
        var sphere = scene.Sphere(new(0f, LawScene.BenchY + .1f, 0f), .1f, 1f, Grippy, Vector3.Zero, Vector3.Zero, 0f, LawScene.Gravity);
        var cylinder = scene.Cylinder(new(1f, LawScene.BenchY + .1f, 0f), .1f, .1f, 1f, Grippy,
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f));
        var box = scene.Box(new(-1f, LawScene.BenchY + .1f, 0f), new(.1f), 1f, Grippy);
        var world = scene.Admit();
        var state = world.Step(30);
        var table = RowCapture.Of(state.World, world.Inputs(state.World, world.Held(false))).Table;

        var s = Slot(world.Scene, sphere); var c = Slot(world.Scene, cylinder); var b = Slot(world.Scene, box);
        Assert.Equal(2, Count(table, RowFamily.RollingRow, s));
        Assert.Equal(1, Count(table, RowFamily.RollingRow, c));
        Assert.Equal(0, Count(table, RowFamily.RollingRow, b));
        Assert.Equal(2, Count(table, RowFamily.FrictionPatch, s));
        foreach (var r in Rows(table, RowFamily.RollingRow, s).Concat(Rows(table, RowFamily.RollingRow, c)))
        {
            Assert.Equal(RowBoundKind.Coulomb, table.Bound[r]);
            Assert.Equal(.05f * .1f, table.Coefficient[r]);
            var body = table.CoSolveKey(r)[0];
            Assert.Equal(Rows(table, RowFamily.ContactNormal, body).Order(),
                table.NormalRows.AsSpan(table.NormalStart[r], table.NormalCount[r]).ToArray().Order());
        }
        // The lying cylinder's rolling axis is its own axis (world Z), within the 0.99 alignment a line support keeps.
        var axis = table.EntryAngular[table.EntryStart[Rows(table, RowFamily.RollingRow, c).Single()]];
        Assert.True(MathF.Abs(axis.Z) >= .99f, $"rolling axis {axis}");
    }

    /// <summary>Revolute rows (Physics Core §5.5 table) on R5's two hinges. The rotor's continuous hinge: five lock rows (`Soft`, equality,
    /// every pass), its axial damper `Declared(0, 0.2, 0)` in Push and Relax, no stops (continuous travel) and its supplied velocity drive,
    /// a `BudgetResolved` row toward 10 rad/s whose effort limit is its 2 N·m torque times h. The plate's limited hinge: five locks and
    /// two stops (unilateral), no declared row and no drive. Every row of each joint has the one moving body as its co-solve key.</summary>
    [Fact]
    public async Task R5sRotorHingeGivesLocksItsDamperAndItsDriveAndItsPlateHingeLocksAndTwoStops()
    {
        await using var run = await FixtureRun.Admit(RowKernelPerformanceFixtures.DriveAndAirflow());
        for (var tick = 0; tick < 30; tick++) await run.Advance();
        var capture = run.Capture();
        var table = capture.Table;
        var rotor = Slot(run.Fixture.Physics, run.Fixture.Bodies[0]);
        var plate = Slot(run.Fixture.Physics, run.Fixture.Bodies[1]);

        Assert.Equal((5, 1, 0, 0, 1), (Count(table, RowFamily.JointLock, rotor), Count(table, RowFamily.DeclaredRow, rotor),
            Count(table, RowFamily.JointStop, rotor), Count(table, RowFamily.RevoluteFriction, rotor), Count(table, RowFamily.DriveRow, rotor)));
        Assert.Equal((5, 0, 2, 0), (Count(table, RowFamily.JointLock, plate), Count(table, RowFamily.DeclaredRow, plate),
            Count(table, RowFamily.JointStop, plate), Count(table, RowFamily.DriveRow, plate)));
        Assert.Equal(5 + 1 + 1 + 5 + 2, table.Count);

        var damper = Rows(table, RowFamily.DeclaredRow, rotor).Single();
        Assert.Equal((RowSoftness.Declared, 0f, .2f, RowPasses.Push | RowPasses.Relax),
            (table.Softness[damper], table.Stiffness[damper], table.Damping[damper], table.PassMask[damper]));
        var drive = Rows(table, RowFamily.DriveRow, rotor).Single();
        Assert.Equal((RowBoundKind.BudgetResolved, RowSourceTable.Drives, 10f, 10f, Every),
            (table.Bound[drive], table.Key[drive].Table, table.TargetPush[drive], table.TargetRelax[drive], table.PassMask[drive]));
        Assert.Equal(2f * Step, table.EffortLimit[drive]);
        foreach (var r in Rows(table, RowFamily.JointStop, plate)) Assert.Equal((0f, Every), (table.Lower[r], table.PassMask[r]));
        foreach (var r in Rows(table, RowFamily.JointLock, rotor).Concat(Rows(table, RowFamily.JointLock, plate)))
        {
            Assert.Equal((RowSoftness.Soft, RowBoundKind.Fixed, Every), (table.Softness[r], table.Bound[r], table.PassMask[r]));
            Assert.True(float.IsNegativeInfinity(table.Lower[r]) && float.IsPositiveInfinity(table.Upper[r]));
        }
    }

    /// <summary>Prismatic, friction, ratio and span rows, declared in forward and reverse order. A slider with a declared spring
    /// (k = 40 N/m, c = 2 N·s/m) and a supplied servo moving toward its target gives five locks, its `Declared(40, 2, 0)` row, two
    /// stops and a `BudgetResolved` drive row with effort limit 30 N × h; a limited hinge with 0.3 N·m friction gives a fixed box
    /// ±0.3·h; two continuous wheels coupled at ratio −0.5 give one ratio row joining both (driven ω₂ + 0.5 ω₁, so ω₂ = −0.5 ω₁) and no
    /// stops; a box hung at its rope's full length gives one taut `Soft` span row, unilateral.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASliderAHingeTwoGearedWheelsAndARopeGiveTheirFamiliesRows(bool reverse)
    {
        var scene = new LawScene();
        var high = LawScene.BenchY + 2f;
        var slider = SliderRig(scene, high);
        var hinge = scene.StaticSphere(new(-2f, high, 0f), .05f, Quaternion.Identity, Grippy);
        var flap = scene.Box(new(-2f, high, 0f), new(.2f, .05f, .05f), 1f, Grippy);
        scene.Revolute(hinge, flap, ConstraintFrame.Identity, ConstraintFrame.Identity, -1f, 1f, .3f);
        var (first, second) = reverse ? (Wheel(scene, high, 3f), Wheel(scene, high, 2f)) : (Wheel(scene, high, 2f), Wheel(scene, high, 3f));
        var (driving, driven) = reverse ? (second, first) : (first, second);
        scene.Transmission(new(driving.Joint), new(driven.Joint), -.5f);
        var anchor = scene.StaticSphere(new(4f, high, 0f), .05f, Quaternion.Identity, Grippy);
        var load = scene.Box(new(4f, high - .5f, 0f), new(.05f), 1f, Grippy);
        scene.Tensile(anchor, load, .5f);
        var world = scene.Admit();
        var state = world.Step(20, supplied: true);
        var table = RowCapture.Of(state.World, world.Inputs(state.World, world.Held(true))).Table;

        var s = Slot(world.Scene, slider);
        Assert.Equal((5, 1, 2, 1), (Count(table, RowFamily.JointLock, s), Count(table, RowFamily.DeclaredRow, s),
            Count(table, RowFamily.JointStop, s), Count(table, RowFamily.DriveRow, s)));
        var spring = Rows(table, RowFamily.DeclaredRow, s).Single();
        Assert.Equal((40f, 2f), (table.Stiffness[spring], table.Damping[spring]));
        Assert.Equal(30f * Step, table.EffortLimit[Rows(table, RowFamily.DriveRow, s).Single()]);

        var f = Slot(world.Scene, flap);
        var friction = Rows(table, RowFamily.RevoluteFriction, f).Single();
        Assert.Equal((RowBoundKind.Fixed, -.3f * Step, .3f * Step), (table.Bound[friction], table.Lower[friction], table.Upper[friction]));
        Assert.Equal(2, Count(table, RowFamily.JointStop, f));

        var w1 = Slot(world.Scene, driving.Body); var w2 = Slot(world.Scene, driven.Body);
        Assert.Equal(0, Count(table, RowFamily.JointStop, w1) + Count(table, RowFamily.JointStop, w2));
        var ratio = Rows(table, RowFamily.RatioRow, w1, w2).Single();
        Assert.Equal((RowSoftness.Rigid, RowBoundKind.Fixed, 0f), (table.Softness[ratio], table.Bound[ratio], table.TargetRelax[ratio]));
        Assert.True(float.IsNegativeInfinity(table.Lower[ratio]));
        var entries = Enumerable.Range(table.EntryStart[ratio], table.EntryCount[ratio]).ToDictionary(e => table.EntryBody[e], e => table.EntryAngular[e]);
        // The coordinates' axes are rotated unit vectors: 10⁻⁵ is their f32 rounding, and it excludes a wrong coupling factor (a ratio
        // of 1, −0.5 or 2 instead of 0.5 on the driving wheel) by four orders of magnitude.
        Assert.Equal(.5f, entries[w1].Z, 1e-5f);
        Assert.Equal(1f, entries[w2].Z, 1e-5f);

        var span = Rows(table, RowFamily.TensileSpan, Slot(world.Scene, load)).Single();
        Assert.Equal((RowSoftness.Soft, 0f, RowSourceTable.Spans), (table.Softness[span], table.Lower[span], table.Key[span].Table));
    }

    /// <summary>The shaft-paid airflow row's law (Physics Core §5.5; Multi-Domain §4) on R5's rotor shaft. Its purpose is the bound's
    /// power term, so its ratings, a shaft torque of 2 N·m and a shaft power of 5 W (a rated speed ω_r = P_shaft/τ_max = 2.5 rad/s), are
    /// chosen so that the torque term binds at rest and the power term binds once the rotor turns above ω_r: a fixed box ±min(τ_max, P_shaft/|ω|)·h about the
    /// shaft, target 0, in every pass. One tick from rest (the first capture, taken on the first tick's committed world and inputs, since
    /// the admitted world carries no tick's airflow enable table; ω is below 0.1 rad/s, so 5 W ÷ ω exceeds 50 N·m) the bound is τ_max·h
    /// exactly. The rotor's drive (target 10 rad/s, 2 N·m) is paid by its 10 W battery's grant, so the drive ledger caps it at
    /// G_sub/(|v_t| + ε_v) = 10 W·h ÷ 10 rad/s, 1 N·m (Multi-Domain §1), against its 0.2 N·m·s damper on 0.1 kg·m²: after 2 s,
    /// ω = 5·(1 − e^(−2 s × 0.2/0.1)) = 4.908 rad/s, above ω_r, so the power term binds, 5 W ÷ |ω| ≈ 1.02 N·m, below 2 N·m. The
    /// relative tolerance 10⁻³ is the f32 rounding of the rotated axis that reads ω, and excludes the torque bound, twice as large, by
    /// three orders.</summary>
    [Fact]
    public async Task TheShaftPaidRowIsBoundedByShaftTorqueAtRestAndByShaftPowerWhenTurning()
    {
        await using var run = await FixtureRun.Admit(RowKernelPerformanceFixtures.DriveAndAirflow());
        var rotor = Slot(run.Fixture.Physics, run.Fixture.Bodies[0]);
        (float Bound, RowTable Table, int Row, RowSources Sources) Capture()
        {
            var sources = run.Capture().Sources;
            var table = new RowTable();
            CouplingRowAssembly.ShaftPaidRow(table, sources.Revolutes[0], 0, 2f, 5f, Step);
            return (table.Upper[0], table, 0, sources);
        }
        await run.Advance();
        var (rest, table, row, _) = Capture();
        Assert.Equal(2f * Step, rest);
        Assert.Equal((RowFamily.ShaftPaidAirflowRow, RowSourceTable.AirflowSources, RowBoundKind.Fixed, -rest, Every),
            (table.Key[row].Family, table.Key[row].Table, table.Bound[row], table.Lower[row], table.PassMask[row]));
        Assert.Equal(rotor, Assert.Single(table.CoSolveKey(row).ToArray()));

        for (var tick = 1; tick < 240; tick++) await run.Advance();
        var (turning, _, _, turningSources) = Capture();
        var speed = MathF.Abs(turningSources.DynamicBodies.Single(body => (uint)body.BodySlot == rotor).AngularVelocity.Y);
        // 0.05 rad/s excludes a drive paid at its actual speed rather than its target (7.07 rad/s) and an unpaid one.
        Assert.InRange(speed, 4.908f - .05f, 4.908f + .05f);
        Assert.Equal(5f / speed * Step, turning, 1e-3f * turning);
        Assert.True(turning < 2f * Step);
    }

    /// <summary>A retained slider and a driven surface, declared in forward and reverse order. The retention rig (PrismaticRetentionTests'
    /// winding head) gives one `Retention` row in table `Couplings` on the head, unilateral, `Speculative` while its gap is open and
    /// `Soft` once closed; and its `NonPositiveVelocity` coupling (lead 0.1) negated to a unilateral ratio row: J = −(head's axial
    /// translation − 0.1 × the shaft's turn), so the head's linear entry is −1 along the axis and the shaft's angular entry +0.1 about it
    /// (a sign error flips both). The surface rig turns a static box's +X face upward under a resting box and drives it from a hinge
    /// turning a free rotor (0.2 m of travel per radian, direction the face's local Y): the patch's tangent rows join the rotor, its
    /// entry about the hinge axis 0.2 × (t·d) on each tangent t, so over the two tangents, which span the face, the squares sum to
    /// 0.2² × |d|² = 0.04; the twist row does not join it. 10⁻⁵ and 10⁻⁴ are the f32 rounding of rotated unit axes and of their squares,
    /// and exclude a missing (0) or doubled (0.16) surface term by three orders.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARetainedSliderAndADrivenSurfaceGiveTheirCouplingRows(bool reverse)
    {
        var scene = new LawScene(false);
        (GpuBodyId Head, GpuBodyId Shaft) retained = default;
        (GpuBodyId Payload, GpuBodyId Rotor) surface = default;
        if (reverse) { surface = SurfaceRig(scene); retained = RetentionRig(scene); }
        else { retained = RetentionRig(scene); surface = SurfaceRig(scene); }
        var world = scene.Admit();
        var state = world.Step(30, supplied: true);
        var table = RowCapture.Of(state.World, world.Inputs(state.World, world.Held(true)), world.Scene.DrivenSurfaces).Table;

        var head = Slot(world.Scene, retained.Head); var shaft = Slot(world.Scene, retained.Shaft);
        var retention = Rows(table, RowFamily.Retention, head).Single();
        Assert.Equal((RowSourceTable.Couplings, 0f, float.PositiveInfinity),
            (table.Key[retention].Table, table.Lower[retention], table.Upper[retention]));
        Assert.Equal(table.Error[retention] > 0f ? RowSoftness.Speculative : RowSoftness.Soft, table.Softness[retention]);
        var ratio = Rows(table, RowFamily.RatioRow, head, shaft).Single();
        Assert.Equal((0f, float.PositiveInfinity), (table.Lower[ratio], table.Upper[ratio]));
        var entries = Enumerable.Range(table.EntryStart[ratio], table.EntryCount[ratio])
            .ToDictionary(e => table.EntryBody[e], e => (table.EntryTranslation[e], table.EntryAngular[e]));
        Assert.Equal(-1f, entries[head].Item1.Y, 1e-5f);
        Assert.Equal(.1f, entries[shaft].Item2.Z, 1e-5f);

        var payload = Slot(world.Scene, surface.Payload); var rotor = Slot(world.Scene, surface.Rotor);
        var coupled = Rows(table, RowFamily.FrictionPatch, payload, rotor).ToArray();
        Assert.Equal(2, coupled.Length);
        Assert.Single(Rows(table, RowFamily.FrictionPatch, payload));
        var squares = 0f;
        foreach (var r in coupled)
        {
            var angular = Enumerable.Range(table.EntryStart[r], table.EntryCount[r]).Where(e => table.EntryBody[e] == rotor)
                .Select(e => table.EntryAngular[e]).Single();
            Assert.Equal(0f, new Vector2(angular.X, angular.Y).Length(), 1e-5f);
            squares += angular.Z * angular.Z;
        }
        Assert.Equal(.04f, squares, 1e-4f);
    }

    /// <summary>A slider whose self-locking servo is not supplied holds its coordinate: a bilateral hold row (`Soft`, index 8, after the
    /// joint's own rows) replaces its declared spring, and it has no drive row. Supplied and short of its target (control), the servo
    /// drives instead: its `BudgetResolved` row and its `Declared(40, 2, 0)` spring, and no hold row.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUnsuppliedSelfLockingServoHoldsItsCoordinateInPlaceOfItsSpring(bool supplied)
    {
        var scene = new LawScene(false);
        var anchor = scene.StaticBox(new(0f, 2f, 0f), new(.05f));
        var slider = scene.Box(new(0f, 2f, 0f), new(.05f), 1f, Grippy, gravity: 0f);
        var joint = scene.Prismatic(anchor, slider, ConstraintFrame.Identity, ConstraintFrame.Identity, -.2f, .2f, 40f, 2f,
            ConnectedCollision.Disabled);
        scene.SelfLockingDrive(joint, .1f, .5f, 5f, 30f, 60f);
        var world = scene.Admit();
        var state = world.Step(10, supplied: supplied);
        var table = RowCapture.Of(state.World, world.Inputs(state.World, world.Held(supplied))).Table;

        var s = Slot(world.Scene, slider);
        var held = Rows(table, RowFamily.JointLock, s).Where(r => table.Key[r].RowIndex == JointRowAssembly.HeldRowIndex).ToArray();
        Assert.Equal(supplied ? (0, 1, 1) : (1, 0, 0),
            (held.Length, Count(table, RowFamily.DeclaredRow, s), Count(table, RowFamily.DriveRow, s)));
        Assert.Equal(supplied ? 5 : 6, Count(table, RowFamily.JointLock, s));
    }

    /// <summary>Each branch boundary picks its softness by its own gap, read at admission (the first substep's capture). A slider
    /// admitted 0.05 m past its upper stop (+0.2 m) is `Soft` there, its Push target the capped bias pushing it back (positive, at most
    /// v_push), while its lower stop, 0.45 m open, is `Speculative` with target −s/h. A rope 1 mm slack whose load falls at 1 m/s is
    /// within reach (1 mm ≤ 0.2 mm + 2h × 1.02 m/s = 4.45 mm), a `Speculative` row with target −s/h; the same rope over a load at rest
    /// (control: 0.2 mm + 2h × 0.02 m/s = 0.28 mm, its gravity substep only) has no row.</summary>
    [Fact]
    public void StopsAndSpansChooseTheirSoftnessByTheirGap()
    {
        var scene = new LawScene(false);
        var anchor = scene.StaticBox(new(0f, 2f, 0f), new(.05f));
        var slider = scene.Box(new(0f, 2.25f, 0f), new(.05f), 1f, Grippy, gravity: 0f);
        scene.Prismatic(anchor, slider, ConstraintFrame.Identity, ConstraintFrame.Identity, -.2f, .2f, 0f, 0f, ConnectedCollision.Disabled);
        var hookA = scene.StaticSphere(new(2f, 2f, 0f), .05f, Quaternion.Identity, Grippy);
        var falling = scene.Box(new(2f, 2f - .499f, 0f), new(.05f), 1f, Grippy, velocity: new(0f, -1f, 0f));
        scene.Tensile(hookA, falling, .5f);
        var hookB = scene.StaticSphere(new(4f, 2f, 0f), .05f, Quaternion.Identity, Grippy);
        var resting = scene.Box(new(4f, 2f - .499f, 0f), new(.05f), 1f, Grippy);
        scene.Tensile(hookB, resting, .5f);
        var world = scene.Admit();
        var table = RowCapture.Of(world.Admitted, world.Inputs(world.Admitted, world.Held(false))).Table;

        var s = Slot(world.Scene, slider);
        var stops = Rows(table, RowFamily.JointStop, s).ToDictionary(r => table.Key[r].RowIndex);
        var upper = stops[(int)PrismaticRowKind.UpperStop]; var lower = stops[(int)PrismaticRowKind.LowerStop];
        Assert.Equal(RowSoftness.Soft, table.Softness[upper]);
        Assert.InRange(table.TargetPush[upper], float.Epsilon, RowAssembly.PushSpeed);
        Assert.Equal(0f, table.TargetRelax[upper]);
        Assert.Equal(RowSoftness.Speculative, table.Softness[lower]);
        Assert.Equal(.45f, table.Error[lower], 1e-5f);
        Assert.Equal(-table.Error[lower] / Step, table.TargetRelax[lower]);

        var span = Rows(table, RowFamily.TensileSpan, Slot(world.Scene, falling)).Single();
        Assert.Equal(RowSoftness.Speculative, table.Softness[span]);
        Assert.Equal(-table.Error[span] / Step, table.TargetPush[span]);
        Assert.Equal(0, Count(table, RowFamily.TensileSpan, Slot(world.Scene, resting)));
    }

    /// <summary>A row holds one entry per body (the row table layout): a second Jacobian for a body the row already holds is added to its
    /// one entry, so its co-solve key and its entries name the body once.</summary>
    [Fact]
    public void ASecondEntryForABodyIsAddedToItsOneEntry()
    {
        var table = new RowTable();
        table.Add(new(RowFamily.FrictionPatch, RowSourceTable.ContactPairs, 0, 1, 0, 0), new(RowSourceTable.ContactPairs, 0, 1, 0, 0),
            RowSoftness.Rigid, RowBoundKind.Coulomb, AfterPush);
        table.AddEntry(7, Vector3.UnitX, Vector3.UnitZ);
        table.AddEntry(3, Vector3.UnitY, Vector3.Zero);
        table.AddEntry(7, Vector3.UnitY, 2f * Vector3.UnitZ);
        Assert.Equal(2, table.EntryCount[0]);
        Assert.Equal([3u, 7u], table.CoSolveKey(0).ToArray());
        Assert.Equal((new Vector3(1f, 1f, 0f), new Vector3(0f, 0f, 3f)), (table.EntryTranslation[0], table.EntryAngular[0]));
    }

    // A drive row's demand on a shared store is its rated power × h, P_rated = min(F_max, P_max/v_max)·(v_max + ε_v), from its declared
    // maximum speed, never its target, and its power limit is its declared rating (Multi-Domain §1, drive request and drive ledger;
    // failure excluded: two drives on one store split by their targets instead of their ratings, or a revolute drive with no maximum
    // speed requesting nothing). Two supplied revolute drives, (2 N·m toward 3 rad/s, rated 6 rad/s) and (1 N·m toward −4 rad/s, rated
    // 20 rad/s), demand 2 × 6.0001 × h and 1 × 20.0001 × h with no power limit, in either declaration order; the servo of SliderRig
    // (30 N, 60 W, 0.5 m/s) demands min(30, 60/0.5) × 0.5001 × h and is limited to 60 W.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DriveRowsDemandTheirRatedPowerFromTheirDeclaredMaximumSpeed(bool reverse)
    {
        var scene = new LawScene();
        var high = LawScene.BenchY + 2f;
        var slider = SliderRig(scene, high);
        var (first, second) = reverse ? (Wheel(scene, high, 3f), Wheel(scene, high, 2f)) : (Wheel(scene, high, 2f), Wheel(scene, high, 3f));
        var (strong, weak) = reverse ? (second, first) : (first, second);
        scene.RevoluteDrive(strong.Joint, 3f, 2f, 6f);
        scene.RevoluteDrive(weak.Joint, -4f, 1f, 20f);
        var world = scene.Admit();
        var state = world.Step(1, supplied: true);
        var table = RowCapture.Of(state.World, world.Inputs(state.World, world.Held(true))).Table;
        const float epsilon = DriveLedger.DriveResidual;
        var rows = new[] { (strong.Body, 2f * (6f + epsilon)), (weak.Body, 1f * (20f + epsilon)) };
        foreach (var (body, rated) in rows)
        {
            var drive = Rows(table, RowFamily.DriveRow, Slot(world.Scene, body)).Single();
            Assert.Equal(rated * Step, table.Demand[drive], rated * Step * 1e-6f);
            Assert.Equal(float.PositiveInfinity, table.PowerLimit[drive]);
        }
        var servo = Rows(table, RowFamily.DriveRow, Slot(world.Scene, slider)).Single();
        Assert.Equal(30f * (.5f + epsilon) * Step, table.Demand[servo], 30f * Step * 1e-6f);
        Assert.Equal(60f, table.PowerLimit[servo]);
    }

    private static (GpuBodyId Head, GpuBodyId Shaft) RetentionRig(LawScene scene)
    {
        var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
        var head = scene.Box(new(0, 5, 0), new(.1f), .5f, LawMaterial.Domino, gravity: 0);
        var shaftBody = scene.Box(new(2, 5, 0), new(.1f), .25f, LawMaterial.Domino, gravity: 0);
        var identity = new ConstraintFrame(Vector3.Zero, Quaternion.Identity);
        var slider = scene.Prismatic(frame, head, identity, identity, -.8f, 0f, 160f, 0f, ConnectedCollision.Disabled);
        var shaft = scene.Revolute(frame, shaftBody, new(new(2, 0, 0), Quaternion.Identity), identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(shaft, 2f, 20f, 2f);
        scene.Retain(frame, shaft, slider, .1f);
        return (head, shaftBody);
    }

    private static (GpuBodyId Payload, GpuBodyId Rotor) SurfaceRig(LawScene scene)
    {
        var upward = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        var carrier = scene.StaticBox(new(10f, 3f, 0f), new(.1f, 1f, 1f), upward, Grippy);
        var payload = scene.Box(new(10f, 3.2f, 0f), new(.1f), 1f, Grippy);
        var rotor = scene.Sphere(new(10f, 0f, 0f), .1f, 1f, Grippy, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var shaft = scene.Revolute(carrier, rotor, new(new(-3f, 0f, 0f), Quaternion.Identity), new(Vector3.Zero, upward), -MathF.PI,
            MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        scene.DrivenSurface(carrier, shaft, Vector3.UnitY, .2f);
        return (payload, rotor);
    }

    private static GpuBodyId SliderRig(LawScene scene, float high)
    {
        var anchor = scene.StaticBox(new(0f, high, 0f), new(.05f));
        var slider = scene.Box(new(0f, high, 0f), new(.05f), 1f, Grippy);
        var joint = scene.Prismatic(anchor, slider, ConstraintFrame.Identity, ConstraintFrame.Identity, -.2f, .2f, 40f, 2f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, .1f, .5f, 5f, 30f, 60f);
        return slider;
    }

    private static (GpuBodyId Body, RevoluteConstraintId Joint) Wheel(LawScene scene, float high, float x)
    {
        var axle = scene.StaticSphere(new(x, high, 0f), .05f, Quaternion.Identity, Grippy);
        var wheel = scene.Cylinder(new(x, high, 0f), .2f, .05f, 1f, Grippy, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f));
        return (wheel, scene.Revolute(axle, wheel, ConstraintFrame.Identity,
            new(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f)), -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous));
    }
}

internal sealed partial class LawScene
{
    /// <summary>Declares a supplied fixed-target servo on <paramref name="joint"/> that self-locks its coordinate while unsupplied,
    /// uncommanded or at its target.</summary>
    public void SelfLockingDrive(PrismaticConstraintId joint, float target, float maxSpeed, float stoppingAcceleration, float maxEffort,
        float maxPower) =>
        _drives.Add(new(joint, target, maxSpeed, stoppingAcceleration, maxEffort, maxPower, PrismaticTargetSelection.Fixed,
            PrismaticInactiveResponse.SelfLock));
}
