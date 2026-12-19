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
}
