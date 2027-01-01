using System.Numerics;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>S's pass orchestration (<see cref="SubstepPasses"/>; Physics Core §4, §5.5 row laws, §5.6) through the solver kernel test
/// interface on built row and body tables, written each substep as L4 would write them: warm application before Push, Push moving
/// positions only, Relax from the substep-start velocity, bouncing rows and the PostBounce pass per restitution group, and the L6 calls
/// the diagnostics read counts. Zero gravity; a body's loads are written into its substep-start velocity as L2S leaves it.</summary>
public sealed class SubstepPassesTests
{
    private const float Step = 1f / 480f;
    /// <summary>A touching contact's gap: s = gap + s_slop = 0, the `Soft` row's threshold.</summary>
    private const float Touching = -ContactRowAssembly.SpeculativeSlop;
    private const ulong Floor = 0x0000_0000_0000_0001UL;

    // A box whose clipped features alternate stays held by its warm friction (Physics Core §5.6 item 3: the friction warm key is the
    // collider pair and a matching patch normal, not the clipped feature; failure excluded: a resting body whose clipping features
    // alternate kicked sideways in Push). A 1 kg, 0.2 m box held by static friction (μ 0.5 against tan 15° = 0.27) on a 15° incline,
    // resting on a static box of the same footprint and aligned with it, so its clipped corners tie and their features alternate.
    // The box falls asleep once still (§5.3), after which its pose is frozen and its features stop changing, so both reads are taken
    // over the substeps it is awake (ENGINE-ISLANDS-SLEEP run log E3). Precondition (a setup read of the assembled rows): the feature
    // set changes in more than half the awake substeps. Friction acts in Relax, not Push, so Push starts from its warm impulse: a patch
    // restarted cold at each change lets Push slide the box a·h² = g·sin 15°·h² ≈ 1.1·10⁻⁵ m down the incline. From its first tick to
    // the tick it falls asleep it slides down the incline less than half that slide over the changes counted (the cold-restart defect
    // slides at least the whole of it), and it ends asleep on the incline: held, not slid off.
    [Fact]
    public void ABoxWhoseClippedFeaturesAlternateStaysHeldOnItsInclineByItsWarmFriction()
    {
        var incline = 15f * MathF.PI / 180f;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, incline);
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, 1f, 0f), new(.1f), turn, material);
        var box = scene.Box(new Vector3(0f, 1f, 0f) + .2001f * Vector3.Transform(Vector3.UnitY, turn), new(.1f), 1f, material, turn);
        var world = scene.Admit();
        var previous = "";
        int changes = 0, substeps = 0;
        var asleep = false;
        void Hook(WorkshopPhysicsEngine engine) => engine.RowAssembled = (_, table, _) =>
        {
            if (asleep) return;
            var features = string.Join(",", table.Rows.ToArray().Where(r => table.Key[r].Family == RowFamily.ContactNormal)
                .Select(r => $"{table.Key[r].Pair}:{table.Key[r].Feature}").Order());
            if (substeps++ > 0 && features != previous) changes++;
            previous = features;
        };
        Vector3? first = null, slept = null;
        var end = world.Step(3 * world.TicksPerSecond, (_, state) =>
        {
            first ??= state[box].Position;
            if (!asleep && state.Asleep(box)) (asleep, slept) = (true, state[box].Position);
        }, prepare: Hook);
        Assert.True(changes > substeps / 2, $"precondition: the clipped features changed in only {changes} of {substeps} awake substeps");
        Assert.True(end.Asleep(box), "the box is still awake after 3 s");
        var normal = Vector3.Transform(Vector3.UnitY, turn);
        var down = Vector3.Normalize(-Vector3.UnitY + Vector3.Dot(Vector3.UnitY, normal) * normal);
        var slide = Vector3.Dot(slept!.Value - first!.Value, down);
        var coldSlide = changes * -LawScene.Gravity * MathF.Sin(incline) * Step * Step;
        Assert.True(slide < coldSlide / 2f, $"the box slid {slide * 1000:F3} mm down the incline over {changes} changes (cold " +
            $"restarts slide {coldSlide * 1000:F3} mm)");
    }

    // A friction patch whose normal turned starts cold (Physics Core §5.6 item 3; failure excluded: friction warm-started from a patch
    // whose normal has turned away). A 1 kg body pressed onto a floor (−g·h normal velocity each substep) with a tangential load of
    // 1 m/s² (a·h along the tangent each substep) and μ = 0.5. Substep 1 starts cold: Push slides it a·h. Substep 2, its contact and
    // loads turned 10° (beyond cos ≥ 0.99, about 8°), matches no previous patch and starts cold, sliding at least 90 % of a·h in Push.
    // The warm case is read in a Run, the box held on its incline above. Owner-delegated exception (coordinator, 19 December 2026): a
    // Run reached a 9.2° turn of one pair's patch normal in a substep (a ball rolling over a box edge at 8 m/s), but the stale warm
    // impulse there changes the ball's motion by under 0.1 %, which no observation separates (run log E6).
    [Theory]
    [InlineData(10f, false)]
    public void WarmFrictionFollowsItsPatchNormalAcrossAChangeOfClippedFeature(float turnDegrees, bool warm)
    {
        const float gravity = 9.81f, load = 1f, friction = .5f;
        var passes = new SubstepPasses();
        var table = new RowTable();
        for (var substep = 0; substep < 2; substep++)
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, substep == 0 ? 0f : turnDegrees * MathF.PI / 180f);
            var normal = Vector3.Transform(Vector3.UnitY, turn);
            var tangent = Vector3.Transform(Vector3.UnitX, turn);
            var bodies = Body(1, Vector3.Transform(new Vector3(load * Step, -gravity * Step, 0f), turn));
            table.Clear();
            var row = Normal(table, 1, normal, Touching, substep == 0 ? 7u : 8u, approach: 0f, restitution: 0f, threshold: .5f);
            Patch(table, 1, normal, row, friction);
            table.Sort();
            var diagnostics = Open();
            passes.Push(table, bodies, Step, diagnostics);
            var slide = MathF.Abs(Vector3.Dot(passes.PushVelocity[0], tangent));
            if (substep == 1 && warm) Assert.True(slide <= .1f * load * Step, $"warm slide {slide}");
            else Assert.True(slide >= .9f * load * Step, $"cold slide {slide} in substep {substep}");
            passes.Finish(table, bodies, Step, diagnostics, new LedgerPayers());
        }
    }

    // A ball held by its rolling resistance on a gentle ramp stays put and does not turn (Physics Core §5.6 items 2 and 3; failure
    // excluded: a rolling row whose warm state restarts cold each substep, or warms from its pair's friction patch). Friction and
    // rolling rows act in Relax, not Push, so Push starts from their warm impulses: with the friction patch warm and the rolling row
    // cold, Push turns the ball by the friction torque unopposed, m·g·sin θ·r ÷ I = 8.6 rad/s² on a 2° ramp, about 3.7·10⁻⁵ rad a substep,
    // a full radian over 60 s; a rolling row warmed from the patch's ten-times-larger impulse turns it backward faster still. A 1 kg ball
    // of radius 0.1 m on a static ramp, μ 0.5 and rolling coefficient 0.05 on both (rolling holds below atan 0.05 = 2.9°): on 2° it stays
    // within Creep, 2 mm in its position and 2 mm of arc at its surface (0.02 rad) in its turn, from 1 s to 61 s. Control: on 4°, past
    // what rolling holds, it rolls away, more than 2 cm within the next second.
    [Theory]
    [InlineData(2f)]
    [InlineData(4f)]
    public void ABallHeldByItsRollingResistanceOnARampNeitherCreepsNorTurns(float degrees)
    {
        const float radius = .1f, creep = .002f;
        var theta = degrees * MathF.PI / 180f;
        var normal = new Vector3(-MathF.Sin(theta), MathF.Cos(theta), 0f);
        var material = new LawMaterial(0f, .1f, .5f, .05f);
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, 1f, 0f), new(3f, .25f, 1f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, theta), material);
        var ball = scene.Sphere(new Vector3(0f, 1f, 0f) + (.25f + radius) * normal, radius, 1f, material, Vector3.Zero, Vector3.Zero, 0f,
            LawScene.Gravity);
        var world = scene.Admit();
        var held = degrees < 3f;
        var samples = new List<(Vector3 Position, Quaternion Rotation)>();
        world.Step((held ? 61 : 2) * world.TicksPerSecond, (tick, state) =>
        {
            if (tick % world.TicksPerSecond == 0) samples.Add((state[ball].Position, state[ball].Rotation));
        });
        var (position, rotation) = samples[0];
        var drift = samples.Skip(1).Max(s => Vector3.Distance(s.Position, position));
        var turn = samples.Skip(1).Max(s => 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(s.Rotation, rotation)))));
        if (!held)
        {
            Assert.True(drift > .02f, $"on {degrees}° the ball moved only {drift * 1000:F2} mm in a second");
            return;
        }
        Assert.True(drift <= creep, $"on {degrees}° the ball crept {drift * 1000:F3} mm in 60 s");
        Assert.True(turn * radius <= creep, $"on {degrees}° the ball turned {turn:F4} rad in 60 s");
    }

    // A ball held by its rolling resistance on a loose plate, on a 2° ramp that faces a corner of the room, gets no speed across the ramp:
    // nothing pushes it there (Physics Core §5.6 item 3). The plate trembles by less than a degree, which chooses another pair of rolling
    // axes. Failure excluded: rolling resistance remembered as two numbers along those axes, so that what held the ball uphill comes back
    // across the ramp. It turns the ball by g × sin 2° ÷ (0.4 × 0.1 m) = 8.6 rad/s², in one substep of 1/480 s to 1.8 mm/s at its surface,
    // against 0.
    [Fact]
    public void ABallHeldByItsRollingResistanceOnALoosePlateIsNotTurnedAcrossTheRamp()
    {
        var across = Vector3.Normalize(new Vector3(1f, 0f, -1f));
        var turn = Quaternion.CreateFromAxisAngle(across, 2f * MathF.PI / 180f);
        var up = Vector3.Transform(Vector3.UnitY, turn);
        var material = new LawMaterial(0f, .1f, .5f, .05f);
        var scene = new LawScene(bench: false);
        scene.StaticBox(Vector3.Zero, new(3f, .25f, 3f), turn, material);
        scene.Box(.3f * up, new(.1f, .05f, .1f), .5f, material, turn);
        var ball = scene.Sphere(.45f * up, .1f, 2f, material, Vector3.Zero, Vector3.Zero, 0f, LawScene.Gravity);
        var world = scene.Admit();
        world.Step(2 * world.TicksPerSecond, (tick, state) =>
        {
            var speed = Vector3.Dot(state[ball].Velocity, across);
            Assert.True(MathF.Abs(speed) < .0005f, $"tick {tick}: {1000f * speed:F2} mm/s across the ramp");
        });
    }

    // A rolling row's warm key needs a matching patch normal (Physics Core §5.6 item 3; failure excluded: a rolling row warm-started
    // from a block whose normal has turned away, so Push spins the body by an impulse no current contact gives). A 1 kg body (inverse
    // inertia 6 kg⁻¹·m⁻²) pressed onto a floor (−g·h normal velocity each substep) with an angular load of 1 rad/s² about the floor's
    // z axis (β·h of spin each substep) and a rolling row about z of coefficient 0.05 m, whose bound holds the load. Substep 1 starts
    // cold: Push spins it β·h. Substep 2, its contact and loads turned 10° about z (beyond cos ≥ 0.99, about 8°), matches no previous
    // block and starts cold too: Push spins it at least 90 % of β·h. The warm rows of this rule are read in a Run, the ball held on its
    // ramp above. Owner-delegated exception (coordinator, 19 December 2026): a Run reached a 9.2° turn of one pair's rolling-row patch
    // normal in a substep (a ball rolling over a box edge at 8 m/s; at 3 m/s, 3.4°), but a stale warm rolling impulse there, about
    // C_rr·r·m·g·h, changes the ball's 80 rad/s spin by about 0.03 rad/s, which no observation separates (run log E6).
    [Fact]
    public void ARollingRowWhosePatchNormalTurnedStartsCold()
    {
        const float gravity = 9.81f, spinLoad = 1f, rolling = .05f;
        var passes = new SubstepPasses();
        var table = new RowTable();
        for (var substep = 0; substep < 2; substep++)
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, substep == 0 ? 0f : 10f * MathF.PI / 180f);
            var normal = Vector3.Transform(Vector3.UnitY, turn);
            var bodies = new RowBodyTable();
            table.Clear();
            bodies.Add(1, 1f, Quaternion.Identity, new(6f), Vector3.Transform(new Vector3(0f, -gravity * Step, 0f), turn),
                new(0f, 0f, spinLoad * Step), Vector3.Zero, Vector3.Zero);
            var row = Normal(table, 1, normal, Touching, 7, approach: 0f, restitution: 0f, threshold: .5f);
            Rolling(table, 1, normal, Vector3.UnitZ, row, rolling, 0);
            table.Sort();
            var diagnostics = Open();
            passes.Push(table, bodies, Step, diagnostics);
            var spin = MathF.Abs(passes.PushSpin[0].Z);
            Assert.True(spin >= .9f * spinLoad * Step, $"cold spin {spin} in substep {substep}");
            passes.Finish(table, bodies, Step, diagnostics, new LedgerPayers());
        }
    }

    // A discarded island commits nothing for its rows (kernel postcondition 2), so its bodies keep their velocities from before the warm
    // impulses were applied (failure excluded: a body pushed by friction warm-started from the previous substep that no row records,
    // an unpaid change of momentum). The sliding body of the warm-friction case: substep 1 commits its friction; in substep 2 a row
    // with a non-finite target joins its island, so Push and Relax discard it, and the body commits exactly its substep-start velocity
    // after the loads, (a·h, −g·h, 0). With the warm friction kept it would end with its tangential load cancelled, near 0 along x.
    // Owner-delegated exception (coordinator, 19 December 2026): admission refuses non-finite input (PhysicsDeclarationValues.cs:159-161,
    // :389-391), so this numerical-recovery guard fires only on a mid-Run numerical failure, the numerical recovery inside one
    // algorithm that AGENTS.md allows.
    [Fact]
    public void ADiscardedIslandCommitsItsBodiesVelocitiesFromBeforeTheWarmImpulses()
    {
        const float gravity = 9.81f, load = 1f, friction = .5f;
        var passes = new SubstepPasses();
        var table = new RowTable();
        var start = new Vector3(load * Step, -gravity * Step, 0f);
        for (var substep = 0; substep < 2; substep++)
        {
            var bodies = Body(1, start);
            table.Clear();
            var row = Normal(table, 1, Vector3.UnitY, Touching, 7, approach: 0f, restitution: 0f, threshold: .5f);
            Patch(table, 1, Vector3.UnitY, row, friction);
            if (substep == 1)
            {
                var broken = Normal(table, 1, Vector3.UnitY, Touching, 9, approach: 0f, restitution: 0f, threshold: .5f);
                table.TargetPush[broken] = table.TargetRelax[broken] = float.NaN;
            }
            table.Sort();
            var diagnostics = Open();
            passes.Push(table, bodies, Step, diagnostics);
            if (substep == 1) Assert.Equal(start, passes.PushVelocity[0]);
            passes.Finish(table, bodies, Step, diagnostics, new LedgerPayers());
            if (substep == 1)
            {
                Assert.Contains(RowStatus.Discarded, table.Rows.ToArray().Select(r => passes.Status[r]));
                Assert.Equal(start, bodies.Velocity[0]);
            }
        }
    }

    // Clamp 2 assigns zero to a non-finite velocity or spin (Physics Core §7 Max Speeds; failure excluded: NaN surviving the clamp,
    // since NaN times the clamp's zero factor stays NaN, and reaching the committed pose). A body with no rows whose substep-start
    // velocity and spin are NaN commits zero for both. Owner-delegated exception (coordinator, 19 December 2026): admission refuses
    // non-finite input (PhysicsDeclarationValues.cs:159-161, :389-391), so this numerical-recovery guard fires only on a mid-Run
    // numerical failure, the numerical recovery inside one algorithm that AGENTS.md allows.
    [Fact]
    public void ClampTwoAssignsZeroToANonFiniteVelocityAndSpin()
    {
        var table = new RowTable(); var bodies = new RowBodyTable();
        var nan = new Vector3(float.NaN, 0f, 0f);
        bodies.Add(1, 1f, Quaternion.Identity, new(6f), nan, nan, nan, nan);
        table.Sort();
        var passes = new SubstepPasses();
        var diagnostics = Open();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, new LedgerPayers());
        Assert.Equal((Vector3.Zero, Vector3.Zero), (bodies.Velocity[0], bodies.Spin[0]));
    }

    // A row's committed impulse lies within the row's own limit, whatever its passes add up to (Physics Core §5.5 row laws; failure
    // excluded: a hinge whose friction reads a last digit above its limit, which the read refuses, so the Run ends). A 1 kg body
    // bounces at 3 m/s on a contact 0.1 m beside its centre, and a friction row about the same axis resists its spin. The spin at the
    // start leaves Relax an impulse one way; the bounce then turns the body the other way, so the two passes' impulses have opposite
    // signs and their sum rounds. With a limit of 0.053 N·m·s, whose last digits round outward here (those of 0.05 round inward), the
    // friction slips in the bounce and is written at its limit (within 0.1 %), never above it. Control: with a limit of 1 N·m·s it
    // holds the body, and the whole sum is written, the impulse that stopped the spin the start and the contact gave (within 0.1 % of
    // the largest term).
    [Theory]
    [InlineData(.053f, true)]
    [InlineData(1f, false)]
    public void ARowsCommittedImpulseLiesWithinItsLimit(float limit, bool slips)
    {
        const float inertia = 1f / 6f, arm = .1f, fall = 3f;
        for (var k = 1; k < 100; k++)
        {
            var spin = -(arm * fall + k * .0004937f) / inertia;
            var table = new RowTable(); var bodies = new RowBodyTable();
            Vector3 velocity = new(0f, -fall, 0f), turning = new(0f, 0f, spin);
            bodies.Add(1, 1f, Quaternion.Identity, new(1f / inertia), velocity, turning, velocity, turning);
            var contact = Normal(table, 1, Vector3.UnitY, Touching, 7, approach: fall - arm * spin, restitution: .5f, threshold: .5f);
            table.AddEntry(1, Vector3.Zero, new(0f, 0f, arm));
            var friction = table.Add(new(RowFamily.RevoluteFriction, RowSourceTable.Joints, 1, 0, 0, 0),
                new(RowSourceTable.Joints, 1, 0, 0, 0), RowSoftness.Rigid, RowBoundKind.Fixed,
                RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
            table.AddEntry(1, Vector3.Zero, Vector3.UnitZ);
            table.Lower[friction] = -limit; table.Upper[friction] = limit;
            table.Sort();
            var passes = new SubstepPasses();
            var diagnostics = Open();
            passes.Push(table, bodies, Step, diagnostics);
            passes.Finish(table, bodies, Step, diagnostics, new LedgerPayers());
            var impulse = passes.Impulse[friction];
            if (slips) Assert.InRange(impulse, -limit, -.999f * limit);
            else Assert.InRange(impulse + arm * passes.Impulse[contact] + inertia * spin, -.0005f, .0005f);
        }
    }

    private static RowBodyTable Body(uint handle, Vector3 velocity)
    {
        var body = new RowBodyTable();
        body.Add(handle, 1f, Quaternion.Identity, new(6f), velocity, Vector3.Zero, velocity, Vector3.Zero);
        return body;
    }

    private static SolverDiagnostics Open()
    {
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick();
        diagnostics.BeginSubstep();
        return diagnostics;
    }

    /// <summary>A contact normal row between body <paramref name="body"/> and the static floor, as L4 writes a touching one
    /// (s = gap + s_slop ≤ 0): `Soft(60, 10)` with its capped Push bias, unilateral, in every pass, with its pair restitution, bounce
    /// threshold and approach speed.</summary>
    private static int Normal(RowTable table, uint body, Vector3 normal, float gap, uint feature, float approach, float restitution,
        float threshold)
    {
        var pair = Floor << 32 | (10 + body);
        var r = table.Add(new(RowFamily.ContactNormal, RowSourceTable.ContactPairs, 0, pair, 0, feature),
            new(RowSourceTable.ContactPairs, 0, pair, 0, feature), RowSoftness.Soft, RowBoundKind.Fixed,
            RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
        table.AddEntry(body, normal, Vector3.Zero);
        table.Error[r] = gap; table.Lower[r] = 0f;
        table.Stiffness[r] = ContactRowAssembly.NormalFrequency; table.Damping[r] = ContactRowAssembly.NormalDampingRatio;
        table.PushCap[r] = RowAssembly.PushSpeed;
        table.TargetPush[r] = RowAssembly.PushTarget(gap + ContactRowAssembly.SpeculativeSlop, ContactRowAssembly.NormalFrequency,
            ContactRowAssembly.NormalDampingRatio, Step, 0f);
        table.Restitution[r] = restitution; table.BounceThreshold[r] = threshold; table.Approach[r] = approach;
        return r;
    }

    /// <summary>A two-tangent friction patch (radius 0, no twist) on the normal row <paramref name="normalRow"/>, as L4 writes it: a
    /// `Coulomb` block of coefficient μ in Relax, PostBounce and Kick, its warm key the pair alone, its patch normal the contact's.</summary>
    private static void Patch(RowTable table, uint body, Vector3 normal, int normalRow, float friction)
    {
        var pair = Floor << 32 | (10 + body);
        var t1 = Vector3.Normalize(Vector3.Cross(normal, Vector3.UnitZ));
        var t2 = Vector3.Cross(normal, t1);
        for (var k = 0; k < 2; k++)
        {
            var r = table.Add(new(RowFamily.FrictionPatch, RowSourceTable.ContactPairs, 0, pair, k, 0),
                new(RowSourceTable.ContactPairs, 0, pair, k, 0), RowSoftness.Rigid, RowBoundKind.Coulomb,
                RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
            table.AddEntry(body, k == 0 ? t1 : t2, Vector3.Zero);
            table.Direction[r] = k == 0 ? t1 : t2;
            table.Coefficient[r] = friction; table.CoulombBlock[r] = 0; table.PatchNormal[r] = normal;
            table.AddNormalRow(normalRow, 1f);
        }
    }

    /// <summary>A one-row rolling block about <paramref name="axis"/> on the normal row <paramref name="normalRow"/>, as L4 writes a
    /// line-support rolling row: a `Coulomb` row of coefficient <paramref name="coefficient"/> (m) in Relax, PostBounce and Kick, block
    /// <paramref name="block"/>, its warm key the pair alone, its patch normal the contact's.</summary>
    private static void Rolling(RowTable table, uint body, Vector3 normal, Vector3 axis, int normalRow, float coefficient, int block)
    {
        var pair = Floor << 32 | (10 + body);
        var r = table.Add(new(RowFamily.RollingRow, RowSourceTable.ContactPairs, 0, pair, 0, 0),
            new(RowSourceTable.ContactPairs, 0, pair, 3, 0), RowSoftness.Rigid, RowBoundKind.Coulomb,
            RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
        table.AddEntry(body, Vector3.Zero, axis);
        table.Direction[r] = axis;
        table.Coefficient[r] = coefficient; table.CoulombBlock[r] = block; table.PatchNormal[r] = normal;
        table.AddNormalRow(normalRow, 1f);
    }
}
