using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL rest cases (epics.md, story ENGINE-ROW-KERNEL, the redundant ring; Physics Core §8, redundant rows).</summary>
public sealed class RowKernelRestTests
{
    private const float Step = 1f / 480f;
    private const float Gravity = 9.81f;
    private const float BarMass = 1f;
    private const float Side = .5f;

    /// <summary>The ring: three 1 kg bars (0.5 × 0.05 × 0.05 m) joined end to end into an equilateral triangle in the xy plane by three
    /// revolute joints with axes along z, its top vertex hung from a static anchor by a fourth revolute on the same axis. Each joint is
    /// its five lock rows (three linear, two angular about the axes normal to z), rigid in Relax with target 0; the ring's out-of-plane
    /// rows are redundant. <paramref name="handles"/> gives bars a, b and c their body handles; <paramref name="reverseRows"/> declares
    /// the joints in reverse.</summary>
    private static (RowView View, int[] BarOfBody) Ring(uint[] handles, bool reverseRows)
    {
        var top = Vector3.Zero;
        var left = new Vector3(-Side / 2f, -Side * MathF.Sqrt(3f) / 2f, 0f);
        var right = new Vector3(Side / 2f, left.Y, 0f);
        (Vector3 From, Vector3 To)[] bars = [(top, left), (left, right), (right, top)];
        var bodyOrder = Enumerable.Range(0, 3).OrderBy(bar => handles[bar]).ToArray();
        var bodyOf = new int[3];
        for (var b = 0; b < 3; b++) bodyOf[bodyOrder[b]] = b;
        var view = new RowView { Step = Step };
        view.Begin(3, 20);
        var longMoment = BarMass * (.05f * .05f + .05f * .05f) / 12f;
        var crossMoment = BarMass * (Side * Side + .05f * .05f) / 12f;
        var centres = new Vector3[3];
        for (var bar = 0; bar < 3; bar++)
        {
            var (from, to) = bars[bar];
            centres[bar] = (from + to) / 2f;
            var direction = to - from;
            var frame = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Atan2(direction.Y, direction.X));
            // Each bar starts the substep at rest with gravity's impulse applied: v = −g·h ŷ.
            view.SetBody(bodyOf[bar], handles[bar], 1f / BarMass, frame, new(1f / longMoment, 1f / crossMoment, 1f / crossMoment),
                new(0f, -Gravity * Step, 0f), Vector3.Zero);
        }
        (int P, int Q, Vector3 At)[] joints = [(-1, 0, top), (2, 0, top), (0, 1, left), (1, 2, right)];
        foreach (var (p, q, at) in reverseRows ? joints.Reverse() : joints)
        {
            foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
            {
                view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, 0f);
                view.AddEntry(bodyOf[q], axis, Vector3.Cross(at - centres[q], axis));
                if (p >= 0) view.AddEntry(bodyOf[p], -axis, -Vector3.Cross(at - centres[p], axis));
            }
            foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY })
            {
                view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, 0f);
                view.AddEntry(bodyOf[q], Vector3.Zero, axis);
                if (p >= 0) view.AddEntry(bodyOf[p], Vector3.Zero, -axis);
            }
        }
        return (view, bodyOf);
    }

    // The redundant ring holds (failure: a ring that sags, or a reaction that depends on placement order). Hanging at rest, each bar's
    // summed reaction Jᵀλ on it balances its weight impulse m·g·h within 1 % of it, whatever the bodies' handle order and the joints'
    // declaration order; the per-row split over the redundant rows is not asserted.
    [Theory]
    [InlineData(new uint[] { 1, 2, 3 }, false)]
    [InlineData(new uint[] { 3, 2, 1 }, false)]
    [InlineData(new uint[] { 2, 3, 1 }, true)]
    [InlineData(new uint[] { 1, 2, 3 }, true)]
    public void ARedundantRingsSummedReactionsBalanceEachBodysLoadInEveryDeclarationOrder(uint[] handles, bool reverseRows)
    {
        var (view, bodyOf) = Ring(handles, reverseRows);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        Assert.False(result.Discarded);
        var weight = BarMass * Gravity * Step;
        for (var bar = 0; bar < 3; bar++)
        {
            var body = bodyOf[bar];
            var reaction = Vector3.Zero;
            for (var r = 0; r < view.RowCount; r++)
                for (var e = view.EntryStart[r]; e < view.EntryStart[r] + view.EntryCount[r]; e++)
                    if (view.EntryBody[e] == body) reaction += view.EntryTranslation[e] * result.Lambda[r];
            Assert.True(Vector3.Distance(reaction, new Vector3(0f, weight, 0f)) <= .01f * weight,
                $"bar {bar}: summed reaction {reaction} against its weight impulse {weight}");
        }
    }

    /// <summary>Joint Rest Error (Physics Core §7): a joint at rest within 0.5 mm. Read at the kernel as a rate over an observation window:
    /// a row moving at |J·v| for 10 s of rest drifts |J·v| × 10 s, so 0.5 mm over 10 s bounds a linear row at 5·10⁻⁵ m/s and an angular
    /// row at 5·10⁻⁵ m/s over its radius (the bar's length, 0.5 m, the farthest collider point from a joint at its end).</summary>
    private const float JointRestRate = .5e-3f / 10f;

    // The rank rule finds the ring's redundant rows without dropping one that holds it (failure: a ring whose only closure error is
    // f32 rounding sags at a joint once rank is decided at 2⁻¹⁴). Every row of the hanging ring, the dependent ones included, ends the
    // Relax solve within the Joint Rest Error rate, in every handle and declaration order.
    [Theory]
    [InlineData(new uint[] { 1, 2, 3 }, false)]
    [InlineData(new uint[] { 3, 2, 1 }, false)]
    [InlineData(new uint[] { 2, 3, 1 }, true)]
    [InlineData(new uint[] { 1, 2, 3 }, true)]
    public void EveryRowOfARedundantRingRestsWithinJointRestError(uint[] handles, bool reverseRows)
    {
        var (view, _) = Ring(handles, reverseRows);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        Assert.False(result.Discarded);
        var velocity = new Vector3[3]; var spin = new Vector3[3];
        for (var b = 0; b < 3; b++) { velocity[b] = view.Velocity[b] + result.DeltaVelocity[b]; spin[b] = view.Spin[b] + result.DeltaSpin[b]; }
        for (var r = 0; r < view.RowCount; r++)
        {
            var angular = true;
            for (var e = view.EntryStart[r]; e < view.EntryStart[r] + view.EntryCount[r]; e++) angular &= view.EntryTranslation[e] == Vector3.Zero;
            var bound = angular ? JointRestRate / Side : JointRestRate;
            Assert.True(MathF.Abs(view.RowVelocity(r, velocity, spin)) <= bound, $"row {r} moves at {view.RowVelocity(r, velocity, spin)}");
        }
    }

    // The accurate load ratio through a joint (Solver Annex, accurate load ratios; failure: a heavy load sagging from a light joint).
    // A 0.05 kg cube (0.05 m) welded to static geometry at its top carries a 51.15 kg cube (0.2 m) on a ball joint at its bottom, a load
    // ratio of 1023, the largest the envelope guarantees (R_adm = 1024 counts the knob's own weight). Both start at rest with gravity's
    // impulse applied; after one Relax solve every weld and ball row is within the Joint Rest Error rate (the knob's radius 0.05 m, the
    // farthest collider point from its weld, for its angular rows), and both bodies are at rest within the kernel residual 10⁻⁴ m/s,
    // in both handle orders.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALoadAtTheAccurateRatioHangsFromALightWeldWithinJointRestError(bool knobFirst)
    {
        const float knobMass = .05f, loadMass = 51.15f, knobSide = .05f, loadSide = .2f;
        var view = new RowView { Step = Step };
        view.Begin(2, 9);
        int knob = knobFirst ? 0 : 1, load = 1 - knob;
        var knobCentre = Vector3.Zero;
        var loadCentre = new Vector3(0f, -(knobSide + loadSide) / 2f, 0f);
        foreach (var (body, mass, side) in new[] { (knob, knobMass, knobSide), (load, loadMass, loadSide) })
            view.SetBody(body, (uint)(body + 1), 1f / mass, Quaternion.Identity, new(6f / (mass * side * side)),
                new(0f, -Gravity * Step, 0f), Vector3.Zero);
        var weld = new Vector3(0f, knobSide / 2f, 0f);
        var ball = new Vector3(0f, -knobSide / 2f, 0f);
        foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
        {
            view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, 0f);
            view.AddEntry(knob, axis, Vector3.Cross(weld - knobCentre, axis));
            view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, 0f);
            view.AddEntry(knob, Vector3.Zero, axis);
            view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, 0f);
            view.AddEntry(load, axis, Vector3.Cross(ball - loadCentre, axis));
            view.AddEntry(knob, -axis, -Vector3.Cross(ball - knobCentre, axis));
        }
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        Assert.False(result.Discarded);
        var velocity = new Vector3[2]; var spin = new Vector3[2];
        for (var b = 0; b < 2; b++) { velocity[b] = view.Velocity[b] + result.DeltaVelocity[b]; spin[b] = view.Spin[b] + result.DeltaSpin[b]; }
        for (var r = 0; r < view.RowCount; r++)
        {
            var angular = view.EntryTranslation[view.EntryStart[r]] == Vector3.Zero;
            var bound = angular ? JointRestRate / knobSide : JointRestRate;
            Assert.True(MathF.Abs(view.RowVelocity(r, velocity, spin)) <= bound, $"row {r} moves at {view.RowVelocity(r, velocity, spin)}");
        }
        Assert.True(velocity[load].Length() <= 1e-4f, $"the load moves at {velocity[load]}");
        Assert.True(velocity[knob].Length() <= 1e-4f, $"the knob moves at {velocity[knob]}");
    }

    /// <summary>A 0.2 m cube of <paramref name="lightMass"/> resting on static geometry under a 0.2 m cube of
    /// <paramref name="heavyMass"/>: four corner contact rows at each face (unilateral, touching, Relax target 0; each face's four rows
    /// are rank 3, so one is dependent), both cubes at rest with gravity's impulse applied. <paramref name="lightFirst"/> gives the
    /// light cube the lower handle, so both elimination tie outcomes occur.</summary>
    private static (RowView View, int Light, int Heavy) Column(float lightMass, float heavyMass, bool lightFirst)
    {
        var view = new RowView { Step = Step };
        view.Begin(2, 8);
        int light = lightFirst ? 0 : 1, heavy = 1 - light;
        foreach (var (body, mass) in new[] { (light, lightMass), (heavy, heavyMass) })
        {
            var moment = mass * (.2f * .2f + .2f * .2f) / 12f;
            view.SetBody(body, (uint)(body + 1), 1f / mass, Quaternion.Identity, new(1f / moment), new(0f, -Gravity * Step, 0f),
                Vector3.Zero);
        }
        foreach (var x in new[] { -.1f, .1f })
            foreach (var z in new[] { -.1f, .1f })
            {
                var floor = view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, 0f);
                view.AddEntry(light, Vector3.UnitY, Vector3.Cross(new(x, -.1f, z), Vector3.UnitY));
                view.Lower[floor] = 0f;
                var stack = view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, 0f);
                view.AddEntry(heavy, Vector3.UnitY, Vector3.Cross(new(x, -.1f, z), Vector3.UnitY));
                view.AddEntry(light, -Vector3.UnitY, -Vector3.Cross(new(x, .1f, z), Vector3.UnitY));
                view.Lower[stack] = 0f;
            }
        return (view, light, heavy);
    }

    // The accurate load ratio on the kernel itself (Solver Annex, accurate load ratios; failure: a light part under a heavy one
    // squeezed through its support, the depth depending on the load). A 1023 kg cube resting on a 1 kg cube on static geometry (load
    // ratio 1024 at the floor, R_adm) is held by one Relax solve: every contact row ends with J·v ≥ −ε_v and both cubes at rest
    // within the kernel residual ε_v = 10⁻⁴ m/s, in both handle orders (the elimination's two tie outcomes).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHeavyCubeOnALightCubeIsHeldAtTheAccurateLoadRatioInBothHandleOrders(bool lightFirst)
    {
        const float residual = 1e-4f;
        var (view, light, heavy) = Column(1f, 1023f, lightFirst);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        Assert.False(result.Discarded);
        var velocity = new Vector3[2]; var spin = new Vector3[2];
        for (var b = 0; b < 2; b++) { velocity[b] = view.Velocity[b] + result.DeltaVelocity[b]; spin[b] = view.Spin[b] + result.DeltaSpin[b]; }
        for (var r = 0; r < view.RowCount; r++)
            Assert.True(view.RowVelocity(r, velocity, spin) >= -residual, $"contact row {r} closes at {view.RowVelocity(r, velocity, spin)} m/s");
        Assert.True(velocity[light].Length() <= residual, $"the light cube moves at {velocity[light]}");
        Assert.True(velocity[heavy].Length() <= residual, $"the heavy cube moves at {velocity[heavy]}");
    }
}
