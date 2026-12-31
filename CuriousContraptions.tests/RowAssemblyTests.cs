using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL L4 assembly. The canonical row order (Physics Core §5.3 and §8; epics.md, ENGINE-ROW-KERNEL
/// architecture guards G4 and G6) fixes the ascent's equal choices, the sweep, the elimination's ties and the commit, which no behaviour test can
/// see except through a tie, so it is read as a structural rule, on the rows L4 assembles from a Run's captured contact points and on
/// hand-built keys through <see cref="RowTable.Sort"/>. A coupling's summed entry on a shared body, a stop's and a span's softness by
/// their gap, and the drive demand a shared source splits are read in Runs, by what the bodies do; the row table's merge of a second
/// entry for one body is read on a hand-built table, an owner-delegated exception no Run reaches.</summary>
public sealed class RowAssemblyTests
{
    private const float Step = 1f / 480f;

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
            for (var o = 1; o < table.RowCount; o++)
                Assert.True(CanonicalRowOrder.Compare(table, table.Order[o - 1], table.Order[o]) < 0, $"rows {o - 1} and {o} tie or descend");
            return table.Order.Take(table.RowCount)
                .Select(r => (string.Join(",", table.CoSolveKey(r).ToArray()), table.Key[r])).ToArray();
        }).ToArray();

        Assert.Contains(sequences[0], row => row.Item1.Contains(','));
        Assert.Equal(sequences[0], sequences[1]);
        Assert.Equal(sequences[0], sequences[2]);
    }

    /// <summary>Architecture guard G6 of the canonical row order (Physics Core §8, canonical row order; testing guidance, architecture
    /// guards; epics.md, ENGINE-ROW-KERNEL architecture guards): the order fixes the ascent's equal choices, the sweep, the elimination's ties and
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
            ([1, 2], RowFamily.ContactNormal, RowSourceTable.ContactPairs, 0, 1, 0, 0),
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

    // A ratio row whose two coordinates move one body holds that body's two Jacobian terms as one summed entry (the coupling's row
    // layout; failure excluded: the second term replacing the first, so the coupling holds the wrong ratio). Zero gravity: a 1 kg arm, a
    // 0.5 × 0.04 × 0.04 m box, hinged at its end to a static anchor about z; a 1 kg wheel, a 0.1 m cube, hinged about z to the arm's
    // far end; a ratio row of −0.5 from the anchor–arm hinge to the arm–wheel hinge, whose coordinate is the wheel's turn relative to the
    // arm, so the row moves the arm through both hinges. The arm starts turning at 2 rad/s and the wheel with it. From the second tick
    // to 1 s the wheel's spin relative to the arm stays −0.5 of the arm's within 1 % (the gear train's visible-step band); a replaced
    // entry holds the arm's coefficient at one hinge's term alone, which gives a ratio of 0 or −1.5.
    [Fact]
    public void ARatioRowOnTwoHingesThatShareABodyHoldsItsRatio()
    {
        var scene = new LawScene(bench: false);
        var anchor = scene.StaticSphere(new(0f, 1f, 0f), .05f, Quaternion.Identity, LawMaterial.Domino);
        var arm = scene.Box(new(.25f, 1f, 0f), new(.25f, .02f, .02f), 1f, LawMaterial.Domino, velocity: new(0f, .5f, 0f),
            angular: new(0f, 0f, 2f), gravity: 0f);
        var wheel = scene.Box(new(.5f, 1f, 0f), new(.05f), 1f, LawMaterial.Domino, velocity: new(0f, 1f, 0f), angular: new(0f, 0f, 2f),
            gravity: 0f);
        scene.Own(arm, anchor);
        var shoulder = scene.Revolute(anchor, arm, ConstraintFrame.Identity, new(new(-.25f, 0f, 0f), Quaternion.Identity), -MathF.PI,
            MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        var elbow = scene.Revolute(arm, wheel, new(new(.25f, 0f, 0f), Quaternion.Identity), ConstraintFrame.Identity, -MathF.PI,
            MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        scene.Transmission(new(shoulder), new(elbow), -.5f);
        var world = scene.Admit();
        float worst = 0f, slowest = float.PositiveInfinity;
        world.Step(world.TicksPerSecond, (tick, state) =>
        {
            if (tick < 2) return;
            var armSpin = state[arm].Angular.Z;
            slowest = MathF.Min(slowest, MathF.Abs(armSpin));
            worst = MathF.Max(worst, MathF.Abs((state[wheel].Angular.Z - armSpin) / armSpin + .5f));
        });
        Assert.True(slowest > 1f, $"precondition: the arm slowed to {slowest:F4} rad/s");
        Assert.True(worst <= .01f * .5f, $"the wheel's spin relative to the arm left the −0.5 ratio by {worst:E3}");
    }

    // A slider admitted past its stop returns to it at the push-out speed (Physics Core §5.5, a stop's softness chosen by its own gap;
    // §7 Push-Out Speed; failure excluded: a stop read as open while its body is beyond it, so the body stays out or is flung back at
    // the gap over a substep, 0.05 m × 480 Hz = 24 m/s, or an uncapped correction snapping it 5 cm in one tick). With no gravity, a 1 kg,
    // 0.2 m box on a prismatic slider whose travel is [−0.25, 0.2] m, admitted at rest at +0.25 m, 5 cm past its upper stop: at every
    // tick it moves at most v_push over the tick, 0.15 m/s × 1/120 s = 1.25 mm, within 1.5 times that (the nearest defect, the stop's
    // correction uncapped at its Soft bias, β × 50 mm ÷ h ≈ 3.9 m/s, moves it about 26 mm in its first tick, 20 times the bound), and
    // commits no speed (under 0.01 m/s, the at-rest speed); after 2 s, far past the 40 ticks the push-out takes, it holds at its stop
    // within Joint Rest Error, 0.5 mm.
    [Fact]
    public void ASliderAdmittedPastItsStopReturnsToItAtThePushOutSpeed()
    {
        const float upper = .2f, pushOut = .15f, restSpeed = .01f, jointRestError = .0005f;
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var head = scene.Box(new(0f, 5.25f, 0f), new(.1f), 1f, LawMaterial.Domino, gravity: 0f);
        scene.Prismatic(frame, head, ConstraintFrame.Identity, ConstraintFrame.Identity, -.25f, upper, 0f, 0f, ConnectedCollision.Disabled);
        var world = scene.Admit();
        var last = world.Initial(head).Position.Y;
        float largestStep = 0f, fastest = 0f;
        var end = world.Step(2 * world.TicksPerSecond, (_, state) =>
        {
            var y = state[head].Position.Y;
            largestStep = MathF.Max(largestStep, MathF.Abs(y - last));
            last = y;
            fastest = MathF.Max(fastest, (float)state[head].Speed);
        })[head];
        Assert.True(largestStep <= 1.5f * pushOut / world.TicksPerSecond, $"the slider moved {largestStep * 1000:F3} mm in a tick");
        Assert.True(fastest < restSpeed, $"the slider was committed {fastest:E3} m/s");
        Assert.True(MathF.Abs(end.Position.Y - 5f - upper) <= jointRestError, $"the slider ends at {end.Position.Y - 5f:F5} m, not its stop");
    }

    // An open stop is speculative: a body closing on it arrives without passing it (Physics Core §5.5, a stop's softness chosen by its
    // gap: open, `Speculative` with target −s/h; failure excluded: an open stop with no row, so the body passes it within the substep and
    // is pushed back only afterwards). A 1 kg, 0.2 m box on a vertical prismatic slider whose travel is [−0.25, 0.2] m, falling at 1 m/s
    // at default gravity from 7 mm above its lower stop, so it reaches the stop in a tick's fourth substep (1 m/s × 1/480 s = 2.08 mm a
    // substep). At no tick does it stand past the stop by more than 0.5 mm, inside half the 1.3 mm an open stop with no row leaves it
    // past at that tick's end (the push-out, at most 0.31 mm a substep, has not yet begun); and after 0.5 s it rests at its stop within
    // Joint Rest Error, 0.5 mm (failure: a stop that holds the body short). Probed: never past.
    [Fact]
    public void ASliderFallingOntoItsOpenStopArrivesWithoutPassingIt()
    {
        const float lower = -.25f, gap = .007f, bound = .0005f;
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var head = scene.Box(new(0f, 5f + lower + gap, 0f), new(.1f), 1f, LawMaterial.Domino, velocity: new(0f, -1f, 0f));
        scene.Prismatic(frame, head, ConstraintFrame.Identity, ConstraintFrame.Identity, lower, .2f, 0f, 0f, ConnectedCollision.Disabled);
        var world = scene.Admit();
        var past = float.NegativeInfinity;
        var end = world.Step(world.TicksPerSecond / 2, (_, state) => past = MathF.Max(past, lower - (state[head].Position.Y - 5f)))[head];
        Assert.True(past <= bound, $"the slider stood {past * 1000:F3} mm past its stop");
        Assert.True(MathF.Abs(end.Position.Y - 5f - lower) <= bound, $"the slider ends at {end.Position.Y - 5f:F5} m, not at its stop");
    }

    // A slack span within reach is speculative: a load falling onto its rope's length arrives without passing it (Physics Core §5.5, a
    // span's softness chosen by its slack: slack within reach, `Speculative` with target −s/h; failure excluded: a slack rope with no row
    // until taut, so the load falls past the rope's length within the substep and is pulled back only afterwards). A 1 kg, 0.1 m box
    // falling at 1 m/s at default gravity on a 1 m tensile span from a static anchor, 7 mm short of taut, so it reaches taut in a tick's
    // fourth substep. At no tick does the span stand stretched past its length by more than 0.5 mm, inside half the 1.3 mm a slack span
    // with no row leaves at that tick's end; and after 0.5 s the load hangs at the span's length within the same 0.5 mm (failure: a span
    // that holds the load short). Probed: never past.
    [Fact]
    public void ALoadFallingOntoItsSlackRopeArrivesWithoutPassingItsLength()
    {
        const float length = 1f, slack = .007f, bound = .0005f;
        var scene = new LawScene(bench: false);
        var anchor = scene.StaticBox(new(0f, 5f, 0f), new(.01f));
        scene.DisableCollision(scene.ColliderOf(anchor));
        var load = scene.Box(new(0f, 5f - length + slack, 0f), new(.05f), 1f, LawMaterial.Domino, velocity: new(0f, -1f, 0f));
        scene.Tensile(anchor, load, length);
        var world = scene.Admit();
        var past = float.NegativeInfinity;
        var end = world.Step(world.TicksPerSecond / 2,
            (_, state) => past = MathF.Max(past, Vector3.Distance(state[load].Position, new(0f, 5f, 0f)) - length))[load];
        Assert.True(past <= bound, $"the span stood {past * 1000:F3} mm past its length");
        var hang = Vector3.Distance(end.Position, new(0f, 5f, 0f));
        Assert.True(MathF.Abs(hang - length) <= bound, $"the load hangs {hang:F5} m from the anchor, not at the span's length");
    }

    // Two motors on one battery share its tick budget by their rated power at their declared maximum speed, not by their targets
    // (Multi-Domain §1, drive request: P_rated = min(τ_max, P_max ÷ ω_max)·(ω_max + ε_v); failure excluded: a revolute drive requesting
    // from its target speed, so two motors on one battery split by what they are asked, or one requesting nothing). With zero gravity, two
    // 10 kg, 0.5 m cubes (I = 10 × 0.5² ÷ 6 = 0.417 kg·m²) on continuous hinges to a static frame, each driven from rest: A toward
    // 3 rad/s with 2 N·m, rated at 6 rad/s (12 W), B toward 4 rad/s with 1 N·m, rated at 20 rad/s (20 W), both consumers of one source
    // rated 4 W against requests of 32 W. The grant splits 12 : 20, and each drive's bound is its grant spent at its target speed (neither
    // torque cap binds), so after 0.1 s each wheel's I·ω·ω_target is its grant (predicted 0.12 and 0.15 rad/s, 0.15 and 0.25 J).
    // Asserted: the A : B ratio of I·ω·ω_target is the ratio of the ratings, 0.6, within 10 % (a split by target power, τ·ω_target, 6 : 4,
    // gives 1.5, an equal split 1.0; the nearest is 0.4 away, and ±0.06 sits inside half of it); and their sum over 0.1 s is the source's
    // 4 W within 10 % (a grant spent twice or half gives 8 or 2 W).
    [Fact]
    public void TwoMotorsOnOneBatterySplitItByTheirRatedPowerNotTheirTargets()
    {
        const float inertia = 10f * .5f * .5f / 6f, seconds = .1f, sourcePower = 4f;
        float[] targets = [3f, 4f], torques = [2f, 1f], maxima = [6f, 20f];
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var battery = scene.StaticBox(new(0f, 5f, -4f), new(.1f));
        var wheels = new GpuBodyId[2];
        var hinges = new RevoluteConstraintId[2];
        for (var i = 0; i < 2; i++)
        {
            var x = i == 0 ? -2f : 2f;
            wheels[i] = scene.Box(new(x, 5f, 0f), new(.25f), 10f, LawMaterial.Domino, gravity: 0f);
            hinges[i] = scene.Revolute(frame, wheels[i], new(new(x, 0f, 0f), Quaternion.Identity), ConstraintFrame.Identity, -MathF.PI,
                MathF.PI, 0f, travel: RevoluteTravel.Continuous);
            scene.RevoluteDrive(hinges[i], targets[i], torques[i], maxima[i]);
        }
        scene.Consumer(frame, scene.Source(battery, power: sourcePower), SupplyConsumer.Revolute(hinges[0]), SupplyConsumer.Revolute(hinges[1]));
        var world = scene.Admit();
        var end = world.Step((int)(seconds * world.TicksPerSecond), supplied: true);
        float Spent(int i) => inertia * end[wheels[i]].Angular.Z * targets[i];
        float Rated(int i) => torques[i] * maxima[i];
        var ratio = Spent(0) / Spent(1);
        Assert.True(MathF.Abs(ratio - Rated(0) / Rated(1)) <= .1f * Rated(0) / Rated(1),
            $"A spins at {end[wheels[0]].Angular.Z:F4} rad/s and B at {end[wheels[1]].Angular.Z:F4} rad/s: their I·ω·ω_target ratio is {ratio:F3}, the ratings' {Rated(0) / Rated(1):F3}");
        var power = (Spent(0) + Spent(1)) / seconds;
        Assert.True(MathF.Abs(power - sourcePower) <= .1f * sourcePower, $"the two wheels' I·ω·ω_target over {seconds} s is {power:F3} W against the source's {sourcePower} W");
    }

    // A row holds one entry per body (the row table layout): a second Jacobian for a body the row already holds is added to its one
    // entry, so its co-solve key and its entries name the body once (failure excluded: the second Jacobian replacing the first, or a
    // second entry for the body). Owner-delegated exception (coordinator, 19 December 2026), on a hand-built table: no Run gives one row
    // two terms for one body through RowTable.AddEntry. A revolute from a body to itself is refused at admission ("Invalid revolute
    // declaration."); a contact between two colliders of one body is dropped (WorkshopPhysicsEngine.Extrusions.cs:34); a coupling sums
    // its terms per body before it adds them (CouplingRowAssembly.cs:42); a rotary capture's record joins its admitted hinge's rotor and
    // base (WorkshopPhysicsEngine.RowAirflow.cs:229-230); a finite-work release joins its chamber's occupant and frame, and the occupant
    // is never the frame (WorkshopPhysicsEngine.Chambers.cs:91) (deferred-work.md#kernel-branch-reachability).
    [Fact]
    public void ASecondEntryForABodyIsAddedToItsOneEntry()
    {
        var table = new RowTable();
        table.Add(new(RowFamily.FrictionPatch, RowSourceTable.ContactPairs, 0, 1, 0, 0), new(RowSourceTable.ContactPairs, 0, 1, 0, 0),
            RowSoftness.Rigid, RowBoundKind.Coulomb, RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
        table.AddEntry(7, Vector3.UnitX, Vector3.UnitZ);
        table.AddEntry(3, Vector3.UnitY, Vector3.Zero);
        table.AddEntry(7, Vector3.UnitY, 2f * Vector3.UnitZ);
        table.Sort();
        Assert.Equal(2, table.EntryCount[0]);
        Assert.Equal([3u, 7u], table.CoSolveKey(0).ToArray());
        Assert.Equal((new Vector3(1f, 1f, 0f), new Vector3(0f, 0f, 3f)), (table.EntryTranslation[0], table.EntryAngular[0]));
    }
}
