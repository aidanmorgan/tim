using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL acceptance, the Run cases of rest and untouched motion on the real production step (LawWorld), each in
/// forward and reverse declaration order where two or more dynamic bodies share an island: Untouched Motion beside a wall (epics :4636),
/// the static ledge, the box and the stacks on a 15° ramp with the Creep stack at R_fric (epics :4636; Solver Annex, accurate load
/// ratios), the flush stack (epics :4636 as restated by the coordinator, 12 December 2026: its alternating-corner precondition cannot be
/// reached on this kernel), the five-link chain (epics :4645) and the 160:1 joint (Solver Annex, measured accuracy). The bounds are
/// §7's: Untouched Motion 10⁻³ m/s per tick (its angular part the same surface speed, 10⁻³ m/s ÷ r_b), Creep 2 mm in any 60 s and 10 mm
/// over 300 s, Joint Rest Error 0.5 mm; at rest is the §5.3 thresholds, 0.01 m/s and 0.02 rad/s, held 0.5 s. Each case writes its
/// measured values to the test output (run log E45).</summary>
public sealed class RowKernelRestRunTests(ITestOutputHelper output)
{
    private const float Untouched = 1e-3f, Creep60 = .002f, Creep300 = .01f, JointRestError = .0005f;
    private const float RestSpeed = .01f, RestSpin = .02f;
    private static readonly LawMaterial Material = new(0f, .1f, .5f, 0f);

    private static bool AtRest(LawBody body) => body.Speed < RestSpeed && body.Spin < RestSpin;

    // ---- Untouched Motion ----

    // :4636. Zero gravity. A ball of radius 0.1 m spinning at 10 rad/s moves at 1 m/s parallel to a static wall, its surface 2 mm from
    // the wall's face, inside the speculative margin (0.004 m plus its approach speed × h), so a speculative row exists every substep; a
    // second ball moves at 1 m/s straight towards the wall from 10 mm, 2.08 mm a substep, so its gap at the starts of the first tick's
    // substeps is 10, 7.92, 5.83 and 3.75 mm: inside the margin (6.08 mm) in the third and fourth, each beyond the substep's travel,
    // so the wall's row is speculative there and the ball reaches the wall only in the next tick's first substep. Each ball is its own
    // island with the static wall (they are 2 m apart and never meet), so declaration order cannot reach the outcome and the case runs
    // in one order. A body no row acts on keeps its free-flight velocity within Untouched Motion's 10⁻³ m/s per tick and its spin within
    // 10⁻³ m/s ÷ r_b, observed on committed ticks: the parallel ball on every tick, the approaching ball over the first tick (failure
    // excluded: energy injected while nothing approaches, a speculative row acting on a body that never reaches it in its substep; a
    // row that held the approaching ball at its gap would change its speed by 1 m/s in the first tick). Neither bounces: the parallel
    // ball ends with no speed across the wall and the approaching one, inelastic, touching the face with none away from it.
    [Fact]
    public void ABallBesideOrApproachingAWallInsideItsSpeculativeMarginKeepsItsFreeFlight()
    {
        const float radius = .1f, face = radius + .002f;
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, 0f, .5f + face), new(3f, 3f, .5f), material: Material);
        var beside = scene.Sphere(new(-1f, 0f, 0f), radius, 1f, Material, new(1f, 0f, 0f), new(0f, 10f, 0f), 0f, 0f);
        var approaching = scene.Sphere(new(1f, 1f, face - radius - .01f), radius, 1f, Material, new(0f, 0f, 1f), Vector3.Zero, 0f, 0f);
        var world = scene.Admit();
        var previous = world.Initial(beside);
        var first = world.Initial(approaching);
        float worstLinear = 0f, worstAngular = 0f, firstLinear = 0f, firstAngular = 0f;
        var end = world.Step(world.TicksPerSecond / 4, (tick, state) =>
        {
            var b = state[beside];
            worstLinear = MathF.Max(worstLinear, (b.Velocity - previous.Velocity).Length());
            worstAngular = MathF.Max(worstAngular, (b.Angular - previous.Angular).Length());
            previous = b;
            if (tick != 1) return;
            firstLinear = (state[approaching].Velocity - first.Velocity).Length();
            firstAngular = (state[approaching].Angular - first.Angular).Length();
        });
        var gap = face - radius - end[approaching].Position.Z;
        output.WriteLine($"untouched beside a wall: worst per-tick velocity change {worstLinear:E3} m/s, spin change {worstAngular:E3} rad/s; " +
            $"approaching ball's first-tick change {firstLinear:E3} m/s, {firstAngular:E3} rad/s; its final gap {gap * 1000:F4} mm");
        Assert.True(worstLinear <= Untouched, $"the parallel ball's velocity changed {worstLinear:E3} m/s in a tick");
        Assert.True(worstAngular <= Untouched / radius, $"the parallel ball's spin changed {worstAngular:E3} rad/s in a tick");
        Assert.True(firstLinear <= Untouched && firstAngular <= Untouched / radius,
            $"the approaching ball's motion changed {firstLinear:E3} m/s and {firstAngular:E3} rad/s before it reached the wall");
        Assert.True(MathF.Abs(gap) <= .0015f, $"guard: the approaching ball did not reach the wall; its surface is {gap * 1000:F3} mm from it");
        Assert.True(MathF.Abs(end[beside].Velocity.Z) <= Untouched && end[approaching].Velocity.Z >= -Untouched,
            $"a ball bounced off the wall: {end[beside].Velocity}, {end[approaching].Velocity}");
    }

    // :4636 and §7 Untouched Motion's angular part, measured with the gyroscopic term (Physics Core §5.4): a free box of half-extents
    // 0.2, 0.1 and 0.05 m tumbling at (3, 10, 1) rad/s passes a static wall with its farthest point (r_b = 0.229 m) 4 mm from the wall's
    // face, its corners coming inside the speculative margin; at every tick its velocity and spin match the same box's in a scene without
    // the wall within 10⁻³ m/s and 10⁻³ m/s ÷ r_b (failure excluded: a speculative row turning a tumbling part it never touches).
    [Fact]
    public void ATumblingBoxPassingAWallItNeverTouchesKeepsItsFreeTumble()
    {
        var half = new Vector3(.2f, .1f, .05f);
        var reach = half.Length();
        (LawWorld World, GpuBodyId Box) Build(bool wall)
        {
            var scene = new LawScene(bench: false);
            if (wall) scene.StaticBox(new(0f, 5f, reach + .004f + .1f), new(2f, 1f, .1f), material: Material);
            var box = scene.Box(new(-1.5f, 5f, 0f), half, 1f, Material, velocity: new(1f, 0f, 0f), angular: new(3f, 10f, 1f), gravity: 0f);
            return (scene.Admit(), box);
        }
        var (walled, box) = Build(true);
        var (free, control) = Build(false);
        var ticks = 3 * walled.TicksPerSecond;
        var expected = new List<LawBody>(ticks);
        free.Step(ticks, (_, state) => expected.Add(state[control]));
        float worstLinear = 0f, worstAngular = 0f;
        walled.Step(ticks, (tick, state) =>
        {
            worstLinear = MathF.Max(worstLinear, (state[box].Velocity - expected[tick - 1].Velocity).Length());
            worstAngular = MathF.Max(worstAngular, (state[box].Angular - expected[tick - 1].Angular).Length());
        });
        output.WriteLine($"tumbling box past a wall: worst velocity difference {worstLinear:E3} m/s, spin difference {worstAngular:E3} rad/s " +
            $"(bound {Untouched / reach:E3} rad/s)");
        Assert.True(worstLinear <= Untouched, $"the box's velocity differed by {worstLinear:E3} m/s");
        Assert.True(worstAngular <= Untouched / reach, $"the box's spin differed by {worstAngular:E3} rad/s");
    }

    // ---- Creep ----

    /// <summary>The worst drift of a per-second trace over any window of at most 60 s, and over the whole trace.</summary>
    private static (float Window, float Total) Drift(List<float> trace)
    {
        var window = 0f;
        for (var i = 0; i < trace.Count; i++)
            for (var j = i + 1; j < trace.Count && j - i <= 60; j++) window = MathF.Max(window, MathF.Abs(trace[j] - trace[i]));
        return (window, MathF.Abs(trace[^1] - trace[0]));
    }

    // :4636, the ledge. A 1 kg cube of side 0.2 m resting on a static ledge with its centre 0.05 m inside the ledge's edge stays within
    // Creep over 60 s, read each second from 1 s (failure excluded: a resting part walking off a rigid ledge).
    [Fact]
    public void ACubeRestingNearALedgesEdgeStaysWithinCreep()
    {
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(-1f, -.5f, 0f), new(1f, .5f, 1f), material: Material);
        var cube = scene.Box(new(-.05f, .1f, 0f), new(.1f), 1f, Material);
        var world = scene.Admit();
        var trace = new List<Vector3>();
        world.Step(61 * world.TicksPerSecond, (tick, state) => { if (tick % world.TicksPerSecond == 0) trace.Add(state[cube].Position); });
        var drift = trace.Skip(1).Max(p => Vector3.Distance(p, trace[0]));
        output.WriteLine($"ledge: drift from 1 s to 61 s {drift * 1000:F4} mm");
        Assert.True(drift <= Creep60, $"the cube walked {drift * 1000:F3} mm on the ledge");
    }

    /// <summary>A static 15° ramp (μ 0.5 on every pair) with boxes of side 0.2 m stacked on it at rest, bottom first; each box's
    /// position along the slope sampled each second from 1 s over <paramref name="seconds"/>.</summary>
    private static List<float>[] Ramp(float[] masses, int seconds, bool reverse)
    {
        var theta = 15.0 * Math.PI / 180;
        var normal = new Vector3((float)-Math.Sin(theta), (float)Math.Cos(theta), 0);
        var uphill = new Vector3((float)Math.Cos(theta), (float)Math.Sin(theta), 0);
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)theta);
        var rampCentre = new Vector3(0, LawScene.BenchY + 2, 0);
        var scene = new LawScene();
        scene.StaticBox(rampCentre, new(2, .25f, 1), rotation, Material);
        var surface = rampCentre + .25f * normal;
        var boxes = new GpuBodyId[masses.Length];
        foreach (var i in reverse ? Enumerable.Range(0, masses.Length).Reverse() : Enumerable.Range(0, masses.Length))
            boxes[i] = scene.Box(surface + (.1f + .2f * i) * normal, new(.1f), masses[i], Material, rotation);
        var world = scene.Admit();
        var traces = masses.Select(_ => new List<float>()).ToArray();
        world.Step((seconds + 1) * world.TicksPerSecond, (tick, state) =>
        {
            if (tick % world.TicksPerSecond != 0) return;
            for (var i = 0; i < boxes.Length; i++) traces[i].Add(Vector3.Dot(state[boxes[i]].Position - surface, uphill));
        });
        return traces;
    }

    // :4636, planning input (2). A 1 kg box of side 0.2 m at rest on a static 15° ramp, μ 0.5 (friction angle 26.6°, so tan 15° is 54 %
    // of μ), drifts at most 2 mm in 60 s (failure excluded: a resting part creeping down a slope its friction holds).
    [Fact]
    public void ABoxAtRestOnARampWithinItsFrictionAngleStaysWithinCreep()
    {
        var (window, _) = Drift(Ramp([1f], 60, false)[0]);
        output.WriteLine($"box on the 15° ramp: worst 60 s drift {window * 1000:F4} mm");
        Assert.True(window <= Creep60, $"the box crept {window * 1000:F3} mm in 60 s");
    }

    // :4636 and the Solver Annex's accurate load ratio R_fric = 8. A 1 kg box under a heavier box on the 15° ramp (μ 0.5): under 7 kg
    // (the acceptance case, load ratio 7.7 by the friction rows' normal force) and under 8 kg (the annex's rig at R = 8: ratios 7.73 at
    // the boxes' contact and 8.69 at the ramp), each box drifts at most 2 mm in any 60 s and 10 mm over 300 s (Creep within R_fric;
    // failure excluded: a resting load creeping off a plate or out of a capture window within the longest Run).
    [Theory]
    [InlineData(7f, false)]
    [InlineData(7f, true)]
    [InlineData(8f, false)]
    public void ALightBoxUnderAHeavyBoxOnARampStaysWithinCreepUpToTheAccurateRatio(float upper, bool reverse)
    {
        var traces = Ramp([1f, upper], 300, reverse);
        for (var i = 0; i < 2; i++)
        {
            var (window, total) = Drift(traces[i]);
            output.WriteLine($"1 kg under {upper} kg (reverse {reverse}), box {i}: worst 60 s drift {window * 1000:F4} mm, 300 s {total * 1000:F4} mm");
            Assert.True(window <= Creep60, $"box {i} crept {window * 1000:F3} mm in 60 s");
            Assert.True(total <= Creep300, $"box {i} crept {total * 1000:F3} mm over 300 s");
        }
    }

    // :4636 as restated (coordinator ruling of 12 December 2026). A 1 kg cube of side 0.2 m resting flush on a 2 kg cube of side 0.2 m
    // on the static bench, faces coincident and edges aligned. The story's precondition, that the clipped polygon's corner features
    // alternate between substeps, is not reached on this kernel (measured: the cubes' touching features stay one set of four from their
    // first contact, one change in 960 substeps, from none to that set); the case asserts what holds: the stack stays flush (the cubes
    // turned apart by at most 0.5 mm of arc at a corner), its touching features constant once touching (read through the captured view),
    // and each cube drifts at most the Creep bound, 2 mm, from 1 s to 61 s (failure excluded: the lighter top box kicked sideways by a
    // broken friction warm start).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFlushLightCubeOnAHeavierCubeStaysFlushWithinCreep(bool topFirst)
    {
        var scene = new LawScene();
        var y = LawScene.BenchY;
        GpuBodyId bottom = default, top = default;
        void Bottom() => bottom = scene.Box(new(0f, y + .1f, 0f), new(.1f), 2f, Material);
        void Top() => top = scene.Box(new(0f, y + .3f, 0f), new(.1f), 1f, Material);
        if (topFirst) { Top(); Bottom(); } else { Bottom(); Top(); }
        var world = scene.Admit();
        string? features = null; var changes = 0;
        var tps = world.TicksPerSecond;
        Vector3 topStart = default, bottomStart = default; float drift = 0f, tilt = 0f;
        world.Step(61 * tps, (tick, state) =>
        {
            if (tick == tps) { topStart = state[top].Position; bottomStart = state[bottom].Position; }
            if (tick < tps) return;
            drift = MathF.Max(drift, MathF.Max(Vector3.Distance(state[top].Position, topStart), Vector3.Distance(state[bottom].Position, bottomStart)));
            var relative = Quaternion.Multiply(Quaternion.Conjugate(state[bottom].Rotation), state[top].Rotation);
            tilt = MathF.Max(tilt, 2f * MathF.Acos(Math.Clamp(MathF.Abs(relative.W), 0f, 1f)) * MathF.Sqrt(3f) * .1f);
        }, prepare: engine => engine.RowAssembled = (_, _, _) =>
        {
            var set = string.Join(",", engine.CapturedSources.Contacts
                .Where(p => p.A.Motion == RigidMotionKind.Dynamic && p.B.Motion == RigidMotionKind.Dynamic && p.Gap <= 0f)
                .Select(p => p.Feature).Order());
            if (set.Length == 0) return;
            if (features is not null && set != features) changes++;
            features = set;
        });
        output.WriteLine($"flush stack (top first {topFirst}): feature-set changes after first touch {changes}, drift {drift * 1000:F4} mm, " +
            $"relative tilt as arc at the corner {tilt * 1000:F4} mm");
        Assert.True(changes == 0, $"precondition (the restated case, coordinator ruling of 12 December 2026): the cubes' touching features " +
            $"changed {changes} times after their first touch, so the stack is not the constant-feature flush stack this case asserts");
        Assert.True(drift <= Creep60, $"a cube drifted {drift * 1000:F3} mm");
        Assert.True(tilt <= JointRestError, $"the cubes turned apart by {tilt * 1000:F3} mm at a corner");
    }

    // ---- joints at rest ----

    // :4645. Five non-catalogue 0.5 kg links, boxes of 0.3 × 0.05 × 0.05 m, joined end to end by revolutes with parallel horizontal
    // axes at the links' ends (spacing 0.3 m), the first hinged at its free end to a static anchor, each joint declaring a revolute
    // friction of 0.2 N·m, released horizontal at rest at default gravity. It comes to rest (0.5 s under the §5.3 thresholds) within the
    // 180 s stall guard, having released 0.5 kg × 9.81 m/s² × 3.75 m = 18.4 J of gravitational energy (within 1 %, the hanging chain's
    // own sag at rest being under Joint Rest Error), and from then on every joint meets Joint Rest Error: its two anchor points within
    // 0.5 mm and its axes parallel within 0.5 mm of arc at the link's farthest point from the joint, 0.302 m (failure excluded: a resting
    // chain sagging at its joints, or a chain that never settles). Its transient whip separation while moving is not asserted.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFiveLinkChainReleasedHorizontalComesToRestAndMeetsJointRestError(bool reverse)
    {
        var scene = new LawScene(bench: false);
        var anchor = scene.StaticBox(new(0f, 2f, 0f), new(.02f));
        var links = new GpuBodyId[5];
        foreach (var i in reverse ? Enumerable.Range(0, 5).Reverse() : Enumerable.Range(0, 5))
            links[i] = scene.Box(new(.15f + .3f * i, 2f, 0f), new(.15f, .025f, .025f), .5f, Material);
        var end = new ConstraintFrame(new(.15f, 0f, 0f), Quaternion.Identity);
        var start = new ConstraintFrame(new(-.15f, 0f, 0f), Quaternion.Identity);
        var joints = new List<Action> { () => scene.Revolute(anchor, links[0], ConstraintFrame.Identity, start, -MathF.PI, MathF.PI, .2f,
            travel: RevoluteTravel.Continuous) };
        for (var i = 1; i < 5; i++)
        {
            var (p, q) = (links[i - 1], links[i]);
            joints.Add(() => scene.Revolute(p, q, end, start, -MathF.PI, MathF.PI, .2f, travel: RevoluteTravel.Continuous));
        }
        foreach (var joint in reverse ? Enumerable.Reverse(joints) : joints) joint();
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var startPotential = links.Sum(l => .5 * 9.81 * world.Initial(l).Position.Y);
        int restSince = -1, settled = -1; double released = 0; float separation = 0f, arc = 0f;
        static Vector3 At(LawBody b, Vector3 local) => b.Position + Vector3.Transform(local, b.Rotation);
        world.Step(180 * tps, (tick, state) =>
        {
            if (!links.All(l => AtRest(state[l]))) { restSince = -1; return; }
            if (restSince < 0) restSince = tick;
            if (settled < 0 && tick - restSince >= tps / 2) { settled = tick; released = startPotential - links.Sum(l => .5 * 9.81 * state[l].Position.Y); }
            if (settled < 0) return;
            for (var i = 0; i < 5; i++)
            {
                var q = state[links[i]];
                var other = i == 0 ? new Vector3(0f, 2f, 0f) : At(state[links[i - 1]], end.Position);
                separation = MathF.Max(separation, Vector3.Distance(At(q, start.Position), other));
                var axis = Vector3.Transform(Vector3.UnitZ, q.Rotation);
                var otherAxis = i == 0 ? Vector3.UnitZ : Vector3.Transform(Vector3.UnitZ, state[links[i - 1]].Rotation);
                arc = MathF.Max(arc, Vector3.Cross(axis, otherAxis).Length() * .302f);
            }
        });
        output.WriteLine($"five-link chain (reverse {reverse}): at rest from {settled / (float)tps:F2} s, released {released:F3} J, joint " +
            $"separation {separation * 1000:F4} mm, axis arc {arc * 1000:F4} mm");
        Assert.True(settled > 0, "the chain did not come to rest within the 180 s stall guard");
        Assert.True(Math.Abs(released - 18.39) <= .01 * 18.39, $"the chain released {released:F3} J, not 18.4 J");
        Assert.True(separation <= JointRestError, $"a resting joint separated {separation * 1000:F3} mm");
        Assert.True(arc <= JointRestError, $"a resting joint's axes parted {arc * 1000:F3} mm of arc");
    }

    // The Solver Annex's 160:1 joint (the EL-155 knob holding an 8 kg Weight on a rope; Physics Core §7, Accurate Load Ratio: design
    // intent carries 160:1 through a joint). A 0.05 kg prismatic knob (a 5 cm cube) on its lower stop under a static frame, its travel
    // vertical, holds an 8 kg load (a 20 cm cube) hung 1 m below it on a rope, load ratio 161 at the stop, inside R_adm. From 2 s to
    // 60 s, the pair at rest throughout, the stop, the locks and the rope stay within Joint Rest Error (the knob at most 0.5 mm past its
    // stop, its centre within 0.5 mm of the travel axis, its tilt as arc at its corner within 0.5 mm, the rope at most 0.5 mm longer than
    // 1 m) and the load drifts at most 0.5 mm (failure excluded: a heavy load sagging on, or creeping down, a light joint).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AKnobOnItsStopHoldsAHundredSixtyTimesItsMassWithinJointRestErrorForAMinute(bool loadFirst)
    {
        const float knobMass = .05f, loadMass = 8f, knobHalf = .025f, loadHalf = .1f, rope = 1f;
        var scene = new LawScene(bench: false);
        var origin = new Vector3(0f, 3f, 0f);
        var frame = scene.StaticBox(origin + new Vector3(0f, .2f, 0f), new(.05f));
        GpuBodyId Knob() => scene.Box(origin, new(knobHalf), knobMass, Material);
        GpuBodyId Load() => scene.Box(origin - new Vector3(0f, rope, 0f), new(loadHalf), loadMass, Material);
        GpuBodyId knob, load;
        if (loadFirst) { load = Load(); knob = Knob(); } else { knob = Knob(); load = Load(); }
        scene.Prismatic(frame, knob, new(new(0f, -.2f, 0f), Quaternion.Identity), ConstraintFrame.Identity, 0f, .5f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Tensile(knob, load, rope);
        var world = scene.Admit();
        var reach = MathF.Sqrt(3f) * knobHalf;
        float past = 0f, off = 0f, tilt = 0f, stretch = 0f; Vector3 settledAt = default; float drift = 0f;
        world.Step(60 * world.TicksPerSecond, (tick, state) =>
        {
            if (tick < 2 * world.TicksPerSecond) return;
            var (k, l) = (state[knob], state[load]);
            Assert.True(AtRest(k) && AtRest(l), $"guard: tick {tick}, the knob and load are not at rest");
            if (tick == 2 * world.TicksPerSecond) settledAt = l.Position;
            drift = MathF.Max(drift, Vector3.Distance(l.Position, settledAt));
            past = MathF.Max(past, -(k.Position.Y - origin.Y));
            off = MathF.Max(off, new Vector2(k.Position.X - origin.X, k.Position.Z - origin.Z).Length());
            tilt = MathF.Max(tilt, 2f * MathF.Acos(Math.Clamp(MathF.Abs(k.Rotation.W), 0f, 1f)) * reach);
            stretch = MathF.Max(stretch, Vector3.Distance(k.Position, l.Position) - rope);
        });
        output.WriteLine($"160:1 joint (load first {loadFirst}), 2–60 s: stop {past * 1000:F4} mm, lock {off * 1000:F4} mm, tilt {tilt * 1000:F4} mm, " +
            $"rope {stretch * 1000:F4} mm, load drift {drift * 1000:F4} mm");
        Assert.True(past <= JointRestError && off <= JointRestError && tilt <= JointRestError && stretch <= JointRestError,
            $"Joint Rest Error: stop {past * 1000:F3}, lock {off * 1000:F3}, tilt {tilt * 1000:F3}, rope {stretch * 1000:F3} mm");
        Assert.True(drift <= JointRestError, $"the load drifted {drift * 1000:F3} mm");
    }
}
