using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL rest cases (epics.md, story ENGINE-ROW-KERNEL, the redundant ring; Physics Core §8, redundant rows).</summary>
public sealed class RowKernelRestTests(ITestOutputHelper output)
{
    /// <summary>Physics Core §7 Joint Rest Error: a joint at rest within 0.5 mm.</summary>
    private const float JointRestError = .0005f;
    private const float RestSpeed = .01f, RestSpin = .02f;
    private const float Side = .5f;

    // The redundant ring holds (failure excluded: a ring that sags at a joint because the rank rule dropped a row that holds it, or one
    // whose hold depends on declaration order). Three 1 kg bars (0.5 × 0.05 × 0.05 m) joined end to end into an equilateral triangle in
    // the xy plane by three revolutes with axes along z, its top vertex hung from a static anchor by a fourth revolute on the same axis:
    // the ring's out-of-plane rows are redundant. Released at rest in its hanging pose, it stays at rest (every bar under 0.01 m/s and
    // 0.02 rad/s) and every joint meets Joint Rest Error at every tick of 10 s: its two anchor points within 0.5 mm, and its two axes
    // parallel within 0.5 mm of arc at the bar's far end, 0.5 m. A dropped holding row leaves its joint free under gravity, which opens
    // it by 4.9 m/s² × t², over a millimetre within the first 15 ms. Bars and joints declared forward and in reverse.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHangingRedundantRingStaysAtRestWithinJointRestErrorInEitherDeclarationOrder(bool reversed)
    {
        var scene = new LawScene(bench: false);
        var top = new Vector3(0f, 2f, 0f);
        var left = top + new Vector3(-Side / 2f, -Side * MathF.Sqrt(3f) / 2f, 0f);
        var right = left + new Vector3(Side, 0f, 0f);
        (Vector3 From, Vector3 To)[] ends = [(top, left), (left, right), (right, top)];
        var anchor = scene.StaticBox(top, new(.01f));
        scene.DisableCollision(scene.ColliderOf(anchor));
        var bars = new GpuBodyId[3];
        void Bar(int i)
        {
            var (from, to) = ends[i];
            var along = to - from;
            bars[i] = scene.Box((from + to) / 2f, new(Side / 2f, .025f, .025f), 1f, new LawMaterial(0f, .1f, .5f, 0f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Atan2(along.Y, along.X)));
        }
        var start = new ConstraintFrame(new(-Side / 2f, 0f, 0f), Quaternion.Identity);
        var end = new ConstraintFrame(new(Side / 2f, 0f, 0f), Quaternion.Identity);
        void Hinge(GpuBodyId a, GpuBodyId b, ConstraintFrame frameA) =>
            scene.Revolute(a, b, frameA, start, -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        LawScene.InOrder(reversed, () => Bar(0), () => Bar(1), () => Bar(2));
        LawScene.InOrder(reversed, () => Hinge(anchor, bars[0], ConstraintFrame.Identity), () => Hinge(bars[0], bars[1], end),
            () => Hinge(bars[1], bars[2], end), () => Hinge(bars[2], bars[0], end));
        var world = scene.Admit();
        static Vector3 At(LawBody b, Vector3 local) => b.Position + Vector3.Transform(local, b.Rotation);
        static Vector3 Axis(LawBody b) => Vector3.Transform(Vector3.UnitZ, b.Rotation);
        float separation = 0f, arc = 0f, speed = 0f, spin = 0f;
        world.Step(10 * world.TicksPerSecond, (_, state) =>
        {
            var (a, b, c) = (state[bars[0]], state[bars[1]], state[bars[2]]);
            foreach (var (p, q) in new[] { (top, At(a, start.Position)), (At(a, end.Position), At(b, start.Position)),
                (At(b, end.Position), At(c, start.Position)), (At(c, end.Position), At(a, start.Position)) })
                separation = MathF.Max(separation, Vector3.Distance(p, q));
            foreach (var (p, q) in new[] { (Vector3.UnitZ, Axis(a)), (Axis(a), Axis(b)), (Axis(b), Axis(c)), (Axis(c), Axis(a)) })
                arc = MathF.Max(arc, Vector3.Cross(p, q).Length() * Side);
            foreach (var bar in new[] { a, b, c }) { speed = MathF.Max(speed, (float)bar.Speed); spin = MathF.Max(spin, (float)bar.Spin); }
        });
        output.WriteLine($"hanging ring (reversed {reversed}): joint separation {separation * 1000:F4} mm, axis arc {arc * 1000:F4} mm, " +
            $"fastest bar {speed:E3} m/s, {spin:E3} rad/s");
        Assert.True(speed < RestSpeed && spin < RestSpin, $"the ring moved: a bar reached {speed:E3} m/s, {spin:E3} rad/s");
        Assert.True(separation <= JointRestError, $"a joint of the ring separated {separation * 1000:F3} mm");
        Assert.True(arc <= JointRestError, $"a joint's axes parted {arc * 1000:F3} mm of arc");
    }
}
