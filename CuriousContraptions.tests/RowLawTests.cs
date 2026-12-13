using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL element-free row laws (epics.md, story ENGINE-ROW-KERNEL, row-table laws; Physics Core §5.5
/// <c>Declared(k, c, vTarget)</c>): the declared spring and damper Runs (epics :4622–:4623) on the real production step (LawWorld), each
/// in forward and reverse declaration order of its static anchor and its body, with zero gravity so only the spring or damper acts, each
/// writing its measured values to the test output; and, through the solver kernel test interface, the conditions no Run reaches.</summary>
public sealed class RowLawTests(ITestOutputHelper output)
{
    private const float Step = 1f / 480f;
    private static readonly LawMaterial Material = new(0f, .1f, .5f, 0f);

    /// <summary>A non-catalogue 1 kg body (a box of side 0.1 m, zero gravity) joined to a small static box at the origin, both frames
    /// identity: on a <c>Prismatic</c> sliding along y (stops at ±1 m) its centre at <paramref name="start"/> m along the slide, moving
    /// at <paramref name="speed"/> m/s along it; or, <paramref name="revolute"/>, on a limited <c>Revolute</c> (stops at ±1 rad) as a rotor
    /// declaring 0.1 kg·m² about every axis, turned <paramref name="start"/> rad about the hinge axis z. The anchor is declared first
    /// unless <paramref name="reversed"/>. Returns the world and the body's displacement from rest (m or rad).</summary>
    private static (LawWorld World, Func<LawBody, float> Displacement) Joined(bool revolute, float stiffness, float damping, float start,
        float speed, bool reversed, out GpuBodyId body)
    {
        var scene = new LawScene(bench: false);
        GpuBodyId anchor = default, moving = default;
        void Anchor() => anchor = scene.StaticBox(Vector3.Zero, new(.02f), material: Material);
        void Body()
        {
            moving = revolute
                ? scene.Box(Vector3.Zero, new(.05f), 1f, Material, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, start), gravity: 0f)
                : scene.Box(new(0f, start, 0f), new(.05f), 1f, Material, velocity: new(0f, speed, 0f), gravity: 0f);
            if (revolute) scene.DeclareMassFrame(moving, new(.1f, .1f, .1f));
        }
        if (reversed) { Body(); Anchor(); } else { Anchor(); Body(); }
        if (revolute) scene.Revolute(anchor, moving, ConstraintFrame.Identity, ConstraintFrame.Identity, -1f, 1f, 0f, stiffness: stiffness,
            damping: damping);
        else scene.Prismatic(anchor, moving, ConstraintFrame.Identity, ConstraintFrame.Identity, -1f, 1f, stiffness, damping,
            ConnectedCollision.Disabled);
        body = moving;
        return (scene.Admit(), revolute ? b => 2f * MathF.Atan2(b.Rotation.Z, b.Rotation.W) : b => b.Position.Y);
    }

    // :4622, the declared spring. A 1 kg body on a Prismatic declaring k = 100 N/m and c = 0, displaced 0.1 m and released from rest,
    // oscillates with period 2π√(m/k) = 0.6283 s, measured from its first to its fourth crossing of rest in one direction (three periods,
    // each crossing interpolated between committed ticks), within 2 % (failure excluded: a declared spring visibly faster or slower than
    // its stiffness gives); the same for a Revolute.Axial spring, a rotor of 0.1 kg·m² declaring k = 10 N·m/rad displaced 0.1 rad,
    // 2π√(I/k) = 0.6283 s. Its displacement never exceeds the 0.1 m (rad) it was released from, within 1 mm (1 mrad): an explicit spring
    // grows its amplitude by a factor √(1 + (ωh)²) per substep, 37 % (to 0.137 m) over this 3 s Run at ωh = 0.021 (failure excluded: a spring
    // gaining energy and flinging its load). Control: k = c = 0 declares no spring, and the displaced body stays at rest at 0.1 m (within
    // 0.1 mm over 3 s; failure excluded: an undeclared spring or a stray row pulling it to rest, which would move it 0.1 m). Boundary:
    // k = 10⁴ N/m (ωh ≈ 0.21) stays bounded, its displacement never above 0.1 m within the same 1 mm (the implicit law's stability on a stiff
    // spring; an explicit step there grows about 2 % per substep).
    [Theory]
    [InlineData(false, 100f, false)]
    [InlineData(false, 100f, true)]
    [InlineData(true, 10f, false)]
    [InlineData(true, 10f, true)]
    [InlineData(false, 0f, false)]
    [InlineData(false, 0f, true)]
    [InlineData(false, 1e4f, false)]
    [InlineData(false, 1e4f, true)]
    public void ADeclaredSpringOscillatesAtThePeriodItsStiffnessGivesWithoutGainingAmplitude(bool revolute, float stiffness, bool reversed)
    {
        const float released = .1f, period = .6283f;
        var (world, displacement) = Joined(revolute, stiffness, 0f, released, 0f, reversed, out var body);
        var tps = world.TicksPerSecond;
        var start = displacement(world.Initial(body));
        var previous = start; float peak = MathF.Abs(start), drift = 0f;
        var crossings = new List<float>();
        world.Step(3 * tps, (tick, state) =>
        {
            var d = displacement(state[body]);
            peak = MathF.Max(peak, MathF.Abs(d));
            drift = MathF.Max(drift, MathF.Abs(d - start));
            if (previous > 0f && d <= 0f) crossings.Add((tick - 1 + previous / (previous - d)) / tps);
            previous = d;
        });
        var measured = crossings.Count >= 4 ? (crossings[3] - crossings[0]) / 3f : float.NaN;
        output.WriteLine($"{(revolute ? "revolute" : "prismatic")} spring k = {stiffness} (reversed {reversed}): start {start:F6}, peak {peak:F6}, " +
            $"largest move from start {drift:F6}, {crossings.Count} downward crossings, period {measured:F4} s");
        Assert.True(peak <= released + 1e-3f, $"the displacement reached {peak:F5}, beyond the 0.1 released");
        if (stiffness == 0f)
        {
            Assert.True(drift <= 1e-4f, $"the undeclared spring's body moved {drift:F5} m from 0.1 m");
            return;
        }
        if (stiffness > 1e3f) return;
        Assert.True(MathF.Abs(measured - period) <= .02f * period, $"the spring's period is {measured:F4} s, not 0.628 s");
    }

    // :4623, the declared damper. The same 1 kg body on the Prismatic declaring k = 0 and c = 2 N·s/m, started at 1 m/s along the slide
    // from rest position, slows as e^(−c·t/m): 0.368 m/s at 0.5 s, within 2 % (failure excluded: a damper visibly too strong or too weak;
    // one applying c twice would read e^(−2) = 0.135 m/s, one applying half of it e^(−0.5) = 0.607 m/s). Control: c = 0 keeps 1 m/s within
    // the Untouched Motion bound, 10⁻³ m/s, per tick (failure excluded: a damper acting when none is declared). Boundary: a stiff damper,
    // c = 10⁴ N·s/m (c·h/m = 20.8, where an explicit step's factor 1 − c·h/m = −19.8 would reverse the body), never reverses: its
    // velocity along the slide stays at or above 0 on every tick, and is below 10⁻³ m/s after the first tick (the implicit factor
    // 1 ÷ (1 + c·h/m) = 0.046 per substep, 0.046⁴ ≈ 4.4 × 10⁻⁶ m/s after one tick) (failure excluded: a stiff damper flinging its body
    // backwards).
    [Theory]
    [InlineData(2f, false)]
    [InlineData(2f, true)]
    [InlineData(0f, false)]
    [InlineData(0f, true)]
    [InlineData(1e4f, false)]
    [InlineData(1e4f, true)]
    public void ADeclaredDamperSlowsItsBodyExponentiallyAndNeverReversesIt(float damping, bool reversed)
    {
        const float untouched = 1e-3f, decayed = .3679f;
        var (world, _) = Joined(false, 0f, damping, 0f, 1f, reversed, out var body);
        var speeds = new List<float> { world.Initial(body).Velocity.Y };
        world.Step(world.TicksPerSecond / 2, (_, state) => speeds.Add(state[body].Velocity.Y));
        var largestChange = speeds.Zip(speeds.Skip(1), (a, b) => MathF.Abs(b - a)).Max();
        var slowest = speeds.Min();
        var afterFirst = speeds.Skip(1).Max(MathF.Abs);
        output.WriteLine($"damper c = {damping} (reversed {reversed}): speed at 0.5 s {speeds[^1]:F5} m/s, largest per-tick change {largestChange:E3} m/s, " +
            $"lowest {slowest:E3} m/s, largest after the first tick {afterFirst:E3} m/s");
        switch (damping)
        {
            case 0f:
                Assert.True(largestChange <= untouched, $"the undamped body's speed changed {largestChange:E3} m/s in a tick");
                break;
            case > 1e3f:
                Assert.True(slowest >= 0f, $"the stiff damper reversed its body to {slowest:E3} m/s");
                Assert.True(afterFirst < untouched, $"after the first tick the stiff damper's body still moves at {afterFirst:E3} m/s");
                break;
            default:
                Assert.True(MathF.Abs(speeds[^1] - decayed) <= .02f * decayed, $"at 0.5 s the damped body moves at {speeds[^1]:F4} m/s, not 0.368");
                break;
        }
    }

    private static (RowView View, int Row) DeclaredOnFreeBody(float mass, float stiffness, float damping, float target, float error = 0f)
    {
        var view = new RowView { Step = Step };
        view.Begin(1, 1);
        view.SetBody(0, 1, 1f / mass, Quaternion.Identity, Vector3.One, Vector3.Zero, Vector3.Zero);
        var row = view.AddRow(RowSoftness.Declared, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax, target);
        view.AddEntry(0, Vector3.UnitX, Vector3.Zero);
        view.Stiffness[row] = stiffness; view.Damping[row] = damping; view.Error[row] = error;
        return (view, row);
    }

    // A damper's non-zero target (a defined-interface invariant; failure: a damper ignoring its target or applied explicitly). One
    // Relax solve of a single Declared(0, c, v_T) row on a free 1 kg body at rest, c = 2 N·s/m and v_T = 1 m/s, returns the implicit
    // step v = c·h·v_T ÷ (m + c·h) = 4.149 mm/s within f32 rounding. Control: v_T = 0 leaves the body at rest.
    [Theory]
    [InlineData(1f)]
    [InlineData(0f)]
    public void ADeclaredDamperStepsImplicitlyTowardItsTarget(float target)
    {
        const float mass = 1f, damping = 2f;
        var (view, _) = DeclaredOnFreeBody(mass, 0f, damping, target);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        var expected = damping * Step * target / (mass + damping * Step);
        Assert.Equal(expected, result.DeltaVelocity[0].X, 1e-6f * MathF.Max(expected, 1e-3f));
    }

    // Zero stiffness and damping declare no law: hk + c = 0 adds no impulse (L4 emits no such row; a row built anyway is inert).
    [Fact]
    public void ADeclaredRowWithNoStiffnessOrDampingAppliesNoImpulse()
    {
        var (view, row) = DeclaredOnFreeBody(1f, 0f, 0f, 1f, error: -.1f);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        Assert.Equal(0f, result.Lambda[row]);
        Assert.Equal(Vector3.Zero, result.DeltaVelocity[0]);
    }

    // The implicit spring on a stiff row (the implicit law's stability; failure: a stiff spring flinging its load). A 1 kg body held
    // 0.1 m from rest by k = 10⁴ N/m (ωh ≈ 0.21) is pulled back by one implicit step, v = −k·h·C ÷ (m + k·h²), never past the
    // speed C/h that would cross the rest position in one substep.
    [Fact]
    public void AStiffDeclaredSpringTakesOneImplicitStepWithoutOvershoot()
    {
        const float mass = 1f, stiffness = 1e4f, error = .1f;
        var (view, _) = DeclaredOnFreeBody(mass, stiffness, 0f, 0f, error);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        var expected = -stiffness * Step * error / (mass + stiffness * Step * Step);
        Assert.Equal(expected, result.DeltaVelocity[0].X, MathF.Abs(expected) * 1e-5f);
        Assert.True(MathF.Abs(result.DeltaVelocity[0].X) * Step < error, "the step crosses the rest position");
    }
}
