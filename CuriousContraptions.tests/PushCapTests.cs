using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The push cap (Physics Core §5.5 row laws; §7 Push-Out Speed, v_push = 0.15 m/s) on L4's Push target: a <c>Soft(f, ζ)</c>
/// row's bias −βC/h, β = hω/(2ζ + hω), clamped to ±v_push, an angular row's to ±v_push/r. The Run cases of ENGINE-ROW-KERNEL acceptance
/// (epics :4638) step the real production simulation (LawWorld), each in forward and reverse declaration order: a joint authored 20 mm
/// and 0.1 rad off closing at the cap, and the push-out of a box authored into a floor keeping Launch's bound at the gravity floor and at
/// default gravity. Each Run case writes its measured values to the test output.</summary>
public sealed class PushCapTests(ITestOutputHelper output)
{
    private const float Step = 1f / 480f;
    private static readonly LawMaterial Material = new(0f, .1f, .5f, 0f);

    private static float Bias(float error, float hertz, float zeta)
    {
        var omega = 2f * MathF.PI * hertz;
        var beta = Step * omega / (2f * zeta + Step * omega);
        return -beta * error / Step;
    }

    // Failure: a joint visibly snapping back. A lock row 20 mm open (Soft(60 Hz, ζ = 2)) asks for 1.57 m/s and is held at 0.15 m/s; an
    // angular row 0.1 rad open whose arc is measured at r = 2 m is held at 0.075 rad/s.
    [Theory]
    [InlineData(-.02f, 0f, .15f)]
    [InlineData(.02f, 0f, -.15f)]
    [InlineData(-.1f, 2f, .075f)]
    public void ALargeErrorIsRecoveredAtThePushCap(float error, float radius, float expected)
    {
        Assert.True(MathF.Abs(Bias(error, 60f, 2f)) > MathF.Abs(expected), "the case's bias does not exceed its cap");
        Assert.Equal(expected, RowAssembly.PushTarget(error, 60f, 2f, Step, radius), 1e-6f);
    }

    // Control: a 0.1 mm error is below the cap and recovered at its whole bias (a contact row, Soft(60 Hz, ζ = 10)), so the cap only
    // clamps; the boundary error whose bias equals the cap is returned unchanged.
    [Fact]
    public void ASmallErrorKeepsItsWholeBias()
    {
        Assert.Equal(Bias(-1e-4f, 60f, 10f), RowAssembly.PushTarget(-1e-4f, 60f, 10f, Step, 0f), 1e-7f);
        var boundary = -RowAssembly.PushSpeed / Bias(-1f, 60f, 2f);
        Assert.Equal(RowAssembly.PushSpeed, RowAssembly.PushTarget(boundary, 60f, 2f, Step, 0f), 1e-6f);
    }

    // :4638, the closing side. Zero gravity, a Revolute joining a small static box to a non-catalogue 1 kg body, its frames at the
    // static box's centre and at the body's centre of mass. Linear: a box of side 0.1 m authored with the anchors 20 mm apart along the
    // joint frame's locked x axis; the error is the anchors' distance and the cap per committed tick v_push·dt = 0.15 m/s × 1/120 s =
    // 1.25 mm. Angular: a thin bar (half-extents 1.9998 × 0.02 × 0.02 m, so its farthest collider point is r = 2 m from the joint at its
    // centre) authored 0.1 rad about the joint frame's locked y axis; the error is the angle between the two frames' hinge axes and the cap
    // per tick (v_push/r)·dt = 0.625 mrad. In every tick it closes the error by at most the cap (allowance 0.05 mm, or 0.025 mrad, the same
    // arc at r: an uncapped Soft(60 Hz, ζ = 2) bias would close β·C ≈ 0.164 × 20 mm = 3.3 mm in the first substep alone), and in every tick
    // that starts with its Push bias beyond the cap (|βC/h| > v_push, or v_push/r; C above about 1.9 mm or 0.95 mrad) by at least 0.9 × the
    // cap (1.125 mm, 0.5625 mrad; failure excluded: a joint error lingering visibly longer than the cap requires, such as a joint recovering
    // at a fraction of its cap). After 2 s it is within Joint Rest Error, 0.5 mm (0.25 mrad of arc at r) (failure excluded: a joint that
    // never closes). Failure excluded by the upper bound: a joint visibly snapping back.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AJointAuthoredOffItsLockedAxisClosesAtThePushCapEachTick(bool angular, bool reversed)
    {
        const float pushSpeed = .15f, radius = 2f, jointRestError = .0005f;
        var anchor = new Vector3(0f, 2f, 0f);
        var scene = new LawScene(bench: false);
        GpuBodyId frame = default, body = default;
        void Frame() => frame = scene.StaticBox(anchor, new(.02f), material: Material);
        void Body() => body = angular
            ? scene.Box(anchor, new(MathF.Sqrt(radius * radius - 2f * .02f * .02f), .02f, .02f), 1f, Material,
                Quaternion.CreateFromAxisAngle(Vector3.UnitY, .1f), gravity: 0f)
            : scene.Box(anchor + new Vector3(.02f, 0f, 0f), new(.05f), 1f, Material, gravity: 0f);
        if (reversed) { Body(); Frame(); } else { Frame(); Body(); }
        scene.Revolute(frame, body, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        var world = scene.Admit();
        float Error(LawBody b)
        {
            if (!angular) return Vector3.Distance(b.Position, anchor);
            var axis = Vector3.Transform(Vector3.UnitZ, b.Rotation);
            return MathF.Atan2(Vector3.Cross(Vector3.UnitZ, axis).Length(), Vector3.Dot(Vector3.UnitZ, axis));
        }
        var cap = (angular ? pushSpeed / radius : pushSpeed) / world.TicksPerSecond;
        var errors = new List<float> { Error(world.Initial(body)) };
        world.Step(2 * world.TicksPerSecond, (_, state) => errors.Add(Error(state[body])));
        float largest = float.NegativeInfinity, smallestCapped = float.PositiveInfinity; var capped = 0;
        for (var t = 1; t < errors.Count; t++)
        {
            var closed = errors[t - 1] - errors[t];
            largest = MathF.Max(largest, closed);
            if (MathF.Abs(Bias(errors[t - 1], 60f, 2f)) <= cap * world.TicksPerSecond) continue;
            capped++;
            smallestCapped = MathF.Min(smallestCapped, closed);
        }
        var unit = angular ? "mrad" : "mm";
        output.WriteLine($"{(angular ? "angular" : "linear")} (reversed {reversed}): start {errors[0] * 1000:F4} {unit}, cap {cap * 1000:F4} {unit}/tick; " +
            $"largest closing {largest * 1000:F4} {unit}/tick; {capped} ticks beyond the cap, smallest closing {smallestCapped * 1000:F4} {unit}/tick; " +
            $"after 2 s {errors[^1] * 1000:F4} {unit}");
        Assert.True(capped > 0, "guard: no tick started with its bias beyond the cap");
        Assert.True(largest <= cap + (angular ? .05e-3f / radius : .05e-3f), $"a tick closed {largest * 1000:F4} {unit}, over the cap");
        Assert.True(smallestCapped >= .9f * cap, $"a tick beyond the cap closed only {smallestCapped * 1000:F4} {unit}");
        Assert.True(errors[^1] <= (angular ? jointRestError / radius : jointRestError), $"after 2 s the joint is {errors[^1] * 1000:F4} {unit} open");
    }

    // :4638, push-out at the gravity floor (planning input (18); Push velocities are discarded). A non-catalogue 1 kg box of side 0.2 m
    // authored 4 mm into a static floor (under Temporary Penetration's 5 mm), μ 0.5, restitution 0, released at rest, declaring body gravity
    // 1 m/s² (the limit-gravity floor) or the default 9.81 m/s²: at every tick its upward committed speed is below Launch's bound, 0.05 m/s at
    // the floor and 0.49 m/s at default gravity (failure excluded: a low-gravity part hopping off its support at the push cap's 0.15 m/s,
    // which would rise v_push² ÷ 2g_lim = 11.25 mm and stay airborne 0.3 s; correct: push-out commits no speed), and it comes to rest
    // (0.5 s under the §5.3 thresholds, 0.01 m/s and 0.02 rad/s, within a 3 s stall guard) with its deepest corner under δ_rest = 1/512 m
    // (failure excluded: a box left sunk into its support).
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void ABoxAuthoredIntoAFloorIsPushedOutWithoutLeavingItAboveLaunchsBound(bool gravityFloor, bool reversed)
    {
        const float half = .1f, restDepth = 1f / 512f, restSpeed = .01f, restSpin = .02f;
        var gravity = gravityFloor ? -1f : LawScene.Gravity;
        var launch = gravityFloor ? .05f : .49f;
        var scene = new LawScene(bench: false);
        GpuBodyId box = default;
        void Floor() => scene.StaticBox(new(0f, -.5f, 0f), new(2f, .5f, 2f), material: Material);
        void Box() => box = scene.Box(new(0f, half - .004f, 0f), new(half), 1f, Material, gravity: gravity);
        if (reversed) { Box(); Floor(); } else { Floor(); Box(); }
        var world = scene.Admit();
        float Depth(LawBody b)
        {
            var lowest = float.PositiveInfinity;
            for (var i = 0; i < 8; i++)
                lowest = MathF.Min(lowest, (b.Position + Vector3.Transform(new Vector3((i & 1) == 0 ? -half : half, (i & 2) == 0 ? -half : half,
                    (i & 4) == 0 ? -half : half), b.Rotation)).Y);
            return MathF.Max(0f, -lowest);
        }
        float upward = float.NegativeInfinity, restDeepest = 0f; int restSince = -1, restTicks = 0;
        world.Step(3 * world.TicksPerSecond, (tick, state) =>
        {
            var b = state[box];
            upward = MathF.Max(upward, b.Velocity.Y);
            if (!(b.Speed < restSpeed && b.Spin < restSpin)) { restSince = -1; return; }
            if (restSince < 0) restSince = tick;
            if (tick - restSince < world.TicksPerSecond / 2) return;
            restTicks++;
            restDeepest = MathF.Max(restDeepest, Depth(b));
        });
        output.WriteLine($"push-out at {-gravity} m/s² (reversed {reversed}): largest upward committed speed {upward:E3} m/s (bound {launch} m/s); " +
            $"at rest over {restTicks} ticks, deepest {restDeepest * 1000:F4} mm");
        Assert.True(upward < launch, $"the box left at {upward:F4} m/s upward");
        Assert.True(restTicks > 0, "guard: the box did not come to rest within the 3 s stall guard");
        Assert.True(restDeepest < restDepth, $"at rest the box is {restDeepest * 1000:F4} mm deep");
    }
}
