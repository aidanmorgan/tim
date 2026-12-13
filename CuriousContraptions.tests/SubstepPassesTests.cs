using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>S's pass orchestration (<see cref="SubstepPasses"/>; Physics Core §4, §5.5 row laws, §5.6) through the solver kernel test
/// interface on built row and body tables, written each substep as L4 would write them: warm application before Push, Push moving
/// positions only, Relax from the substep-start velocity, bouncing rows and the PostBounce pass per restitution group, and the L6 calls
/// the diagnostics read counts. Zero gravity; a body's loads are written into its substep-start velocity as L2S leaves it.</summary>
public sealed class SubstepPassesTests
{
    private const float Step = 1f / 480f;
    /// <summary>The kernel residual ε_v (Solver Annex, Box rows).</summary>
    private const float KernelResidual = 1e-4f;
    /// <summary>A touching contact's gap: s = gap + s_slop = 0, the `Soft` row's threshold.</summary>
    private const float Touching = -ContactRowAssembly.SpeculativeSlop;
    private const ulong Floor = 0x0000_0000_0000_0001UL;

    // Push velocities are discarded (Physics Core §5.5 push cap; §7 Push-Out Speed; failure excluded: a recovering body launched at the
    // push-out speed). A 1 kg body 20 mm into a static floor at rest: Push drives it out at the 0.15 m/s cap (its positions move), but
    // the committed velocity is Relax's, solved from the substep-start velocity with target 0, so the body ends the substep at rest
    // within the kernel residual.
    [Fact]
    public void PushOutMovesPositionsButCommitsNoSpeed()
    {
        var (table, bodies) = Tables((1, Vector3.Zero));
        Normal(table, 1, Vector3.UnitY, -.02f, 7, approach: 0f, restitution: 0f, threshold: .5f);
        table.Sort();
        var passes = new SubstepPasses();
        var diagnostics = Open();
        passes.Push(table, bodies, Step, diagnostics);
        Assert.Equal(RowAssembly.PushSpeed, passes.PushVelocity[0].Y, 1e-6f);
        passes.Finish(table, bodies, Step, diagnostics, new LedgerPayers());
        Assert.True(bodies.Velocity[0].Length() <= KernelResidual, $"committed {bodies.Velocity[0]}");
    }

    // The friction warm key is the collider pair and a matching patch normal, not the clipped feature (Physics Core §5.6 item 3;
    // failure excluded: a resting body whose clipping features alternate kicked sideways in Push). A 1 kg body pressed onto a floor
    // (−g·h normal velocity each substep) with a tangential load of 1 m/s² (a·h along the tangent each substep) and μ = 0.5. Substep 1
    // starts cold: Push slides it a·h. Its Relax friction impulse is committed, so in substep 2 (its contact now clipped by another
    // feature) the warm impulse cancels the load before Push: Push leaves it within 10 % of a·h of rest. Control: the same substep 2
    // with the contact and its loads turned 10° (beyond cos ≥ 0.99, about 8°) matches no previous patch and starts cold, sliding at
    // least 90 % of a·h in Push.
    [Theory]
    [InlineData(0f, true)]
    [InlineData(10f, false)]
    public void WarmFrictionFollowsItsPatchNormalAcrossAChangeOfClippedFeature(float turnDegrees, bool warm)
    {
        const float gravity = 9.81f, load = 1f, friction = .5f;
        var passes = new SubstepPasses();
        for (var substep = 0; substep < 2; substep++)
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, substep == 0 ? 0f : turnDegrees * MathF.PI / 180f);
            var normal = Vector3.Transform(Vector3.UnitY, turn);
            var tangent = Vector3.Transform(Vector3.UnitX, turn);
            var (table, bodies) = Tables((1, Vector3.Transform(new Vector3(load * Step, -gravity * Step, 0f), turn)));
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

    // The PostBounce pass (Physics Core §5.6 item 4) and the L6 calls per substep (story ENGINE-ROW-KERNEL, L6 invocations: two per
    // awake island, Push and Relax, plus one per restitution group; failure excluded: a trial, round or replay re-solving a substep, or a
    // bounce stronger or weaker than its restitution). Two 1 kg bodies on a static floor, each its own island: body 1 closes on it at
    // the given approach speed with pair e = 0.5 and bounce threshold 0.5 m/s, body 2 rests. Above the threshold body 1 bounces to
    // e·v_approach = 1 m/s, its row seeds one group and one PostBounce call; below it (control, 0.3 m/s) Relax stops it and there is no
    // PostBounce call. Body 2 rests in both.
    [Theory]
    [InlineData(2f, 1f, 1)]
    [InlineData(.3f, 0f, 0)]
    public void ABouncingContactReboundsAtItsRestitutionInOnePostBounceCall(float approach, float rebound, int postBounceCalls)
    {
        var (table, bodies) = Tables((1, new(0f, -approach, 0f)), (2, Vector3.Zero));
        Normal(table, 1, Vector3.UnitY, Touching, 1, approach, restitution: .5f, threshold: .5f);
        Normal(table, 2, Vector3.UnitY, Touching, 1, approach: 0f, restitution: .5f, threshold: .5f);
        table.Sort();
        var passes = new SubstepPasses();
        var diagnostics = Open();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, new LedgerPayers());
        Assert.Equal(rebound, bodies.Velocity[0].Y, KernelResidual);
        Assert.True(bodies.Velocity[1].Length() <= KernelResidual, $"resting body {bodies.Velocity[1]}");
        Assert.Equal((2, 2, postBounceCalls, 0), (diagnostics.Calls(0, SolverPass.Push), diagnostics.Calls(0, SolverPass.Relax),
            diagnostics.Calls(0, SolverPass.PostBounce), diagnostics.Calls(0, SolverPass.Kick)));
    }

    // The rolling row warm-starts through the friction warm key under its own family (Physics Core §5.6 items 2 and 3; failure
    // excluded: a rolling body whose resistance restarts cold each substep, so Push spins it by its load, or a rolling row warm-started
    // from its pair's friction patch). A 1 kg body (inverse inertia 6 kg⁻¹·m⁻²) pressed onto a floor (−g·h normal velocity each
    // substep) with an angular load of 1 rad/s² about the floor's z axis (β·h of spin each substep) and a rolling row about z of
    // coefficient 0.05 m, whose bound 0.05 m × the normal total (about 1.0 mN·m·s) holds the β·h/6 (0.35 mN·m·s) the load needs.
    // Substep 1 starts cold: Push spins it β·h. Its Relax rolling impulse is committed, so in substep 2 the warm impulse cancels the
    // load before Push: Push leaves it within 10 % of β·h of rest. Control: substep 2 turned 10° about z (beyond cos ≥ 0.99) matches no
    // previous block and starts cold, at least 90 % of β·h. Family separation: in substep 1 the pair also holds a friction patch under
    // a 1 m/s² tangential load, whose committed impulse (a·h, six times the rolling one, the earlier block of the same pair and normal)
    // would spin the body backward at almost twice β·h; substep 2 holds only the rolling row, which still warms from its own block.
    [Theory]
    [InlineData(0f, false, true)]
    [InlineData(10f, false, false)]
    [InlineData(0f, true, true)]
    public void WarmRollingFollowsItsOwnBlockAcrossSubsteps(float turnDegrees, bool frictionInFirstSubstep, bool warm)
    {
        const float gravity = 9.81f, spinLoad = 1f, slideLoad = 1f, rolling = .05f;
        var passes = new SubstepPasses();
        for (var substep = 0; substep < 2; substep++)
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, substep == 0 ? 0f : turnDegrees * MathF.PI / 180f);
            var normal = Vector3.Transform(Vector3.UnitY, turn);
            var friction = frictionInFirstSubstep && substep == 0;
            var table = new RowTable(); var bodies = new RowBodyTable();
            bodies.Add(1, 1f, Quaternion.Identity, new(6f),
                Vector3.Transform(new Vector3(friction ? slideLoad * Step : 0f, -gravity * Step, 0f), turn), new(0f, 0f, spinLoad * Step),
                Vector3.Zero, Vector3.Zero);
            var row = Normal(table, 1, normal, Touching, 7, approach: 0f, restitution: 0f, threshold: .5f);
            if (friction) Patch(table, 1, normal, row, .5f);
            Rolling(table, 1, normal, Vector3.UnitZ, row, rolling, friction ? 1 : 0);
            table.Sort();
            var diagnostics = Open();
            passes.Push(table, bodies, Step, diagnostics);
            var spin = MathF.Abs(passes.PushSpin[0].Z);
            if (substep == 1 && warm) Assert.True(spin <= .1f * spinLoad * Step, $"warm spin {spin}");
            else Assert.True(spin >= .9f * spinLoad * Step, $"cold spin {spin} in substep {substep}");
            passes.Finish(table, bodies, Step, diagnostics, new LedgerPayers());
        }
    }

    // A discarded island commits nothing for its rows (kernel postcondition 2), so its bodies keep their velocities from before the warm
    // impulses were applied (failure excluded: a body pushed by friction warm-started from the previous substep that no row records,
    // an unpaid change of momentum). The sliding body of the warm-friction case: substep 1 commits its friction; in substep 2 a row
    // with a non-finite target joins its island, so Push and Relax discard it, and the body commits exactly its substep-start velocity
    // after the loads, (a·h, −g·h, 0). With the warm friction kept it would end with its tangential load cancelled, near 0 along x.
    [Fact]
    public void ADiscardedIslandCommitsItsBodiesVelocitiesFromBeforeTheWarmImpulses()
    {
        const float gravity = 9.81f, load = 1f, friction = .5f;
        var passes = new SubstepPasses();
        var start = new Vector3(load * Step, -gravity * Step, 0f);
        for (var substep = 0; substep < 2; substep++)
        {
            var (table, bodies) = Tables((1, start));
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
                Assert.Contains(RowStatus.Discarded, passes.Status.AsSpan(0, table.Count).ToArray());
                Assert.Equal(start, bodies.Velocity[0]);
            }
        }
    }

    // Clamp 2 assigns zero to a non-finite velocity or spin (Physics Core §7 Max Speeds; failure excluded: NaN surviving the clamp,
    // since NaN times the clamp's zero factor stays NaN, and reaching the committed pose). A body with no rows whose substep-start
    // velocity and spin are NaN commits zero for both.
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

    private static (RowTable Table, RowBodyTable Bodies) Tables(params (uint Handle, Vector3 Velocity)[] bodies)
    {
        var table = new RowTable(); var body = new RowBodyTable();
        foreach (var (handle, velocity) in bodies) body.Add(handle, 1f, Quaternion.Identity, new(6f), velocity, Vector3.Zero, velocity, Vector3.Zero);
        return (table, body);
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
        table.Coefficient[r] = coefficient; table.CoulombBlock[r] = block; table.PatchNormal[r] = normal;
        table.AddNormalRow(normalRow, 1f);
    }
}
