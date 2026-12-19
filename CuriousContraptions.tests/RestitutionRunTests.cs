using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL acceptance (epics :4639), the restitution pass's Run cases on the real production step (LawWorld), each in
/// forward and reverse declaration order: the tile drop, the wall support and the edge-landing box (Physics Core §5.6 item 4, §7 Contact
/// Event Energy, Temporary and Resting Penetration). Heights a bounce is measured by are committed heights read at every substep through
/// the captured view (coordinator ruling of 12 December 2026: "lowest committed height" is per substep, since a tick's committed pose can
/// miss a bounce's lowest pose by several millimetres). Each case writes its measured values to the test output (run log E45).</summary>
public sealed class RestitutionRunTests(ITestOutputHelper output)
{
    private const float TemporaryPenetration = .005f, RestDepth = 1f / 512f, RestSpeed = .01f, RestSpin = .02f;

    /// <summary>The heights of a box's four bottom corners (its local −y face) at a pose.</summary>
    private static float[] Bottom(Vector3 centre, Quaternion rotation, Vector3 half) =>
        Enumerable.Range(0, 4).Select(k => (centre + Vector3.Transform(new Vector3((k & 1) == 0 ? -half.X : half.X, -half.Y,
            (k & 2) == 0 ? -half.Z : half.Z), rotation)).Y).ToArray();

    // The tile drop. A flat box (0.4 × 0.1 × 0.4 m, 1 kg, pair restitution e = 0.5 with the tiles, the tiles' own 1 times the box's 0.5)
    // dropped flat from h₀ = 0.5 m onto a floor of 3 × 3 separate static tiles of 0.3 × 0.3 m, edge to edge, whose tops are y = 1 m; the
    // box overlaps all nine. Precondition: the bounce's touching contacts lie on at least two tiles, so the box lands across tile
    // joints. It rebounds level: at the rebound apex its two opposite bottom edges differ in height
    // by under 5 mm (failure excluded: a flat landing visibly tipped because its tiles were solved apart; 5 mm is the art-against-collider
    // offset §7 treats as invisible); its apex rise, the apex height of its bottom face above that face's lowest committed height in the
    // bounce, is at least 0.94·e²·h₀ = 0.1175 m (failure excluded: a bounce visibly lower than its restitution) and at most
    // e²·h₀ + d_low = 0.125 m + d_low, d_low the bottom face's deepest committed penetration into the tiles at that lowest height
    // (failure excluded: a bounce higher than its drop and restitution give). The L6 invocations per substep are architecture guard G1
    // (RowKernelDiagnosticsTests), not this behaviour test's.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFlatBoxDroppedOnNineTilesRebouncesLevelToItsRestitutionHeight(bool boxFirst)
    {
        var half = new Vector3(.2f, .05f, .2f);
        var scene = new LawScene(bench: false);
        GpuBodyId box = default;
        void Box() => box = scene.Box(new(0f, 1f + half.Y + .5f, 0f), half, 1f, new LawMaterial(.5f, .1f, .5f, 0f));
        void Tiles()
        {
            for (var i = -1; i <= 1; i++)
                for (var j = -1; j <= 1; j++)
                    scene.StaticBox(new(.3f * i, .9f, .3f * j), new(.15f, .1f, .15f), material: new LawMaterial(1f, .1f, .5f, 0f));
        }
        if (boxFirst) { Box(); Tiles(); } else { Tiles(); Box(); }
        var world = scene.Admit();
        var engine = new WorkshopPhysicsEngine();
        var samples = new List<(float Face, float Low, float Tilt, float Vy, int TouchedTiles)>();
        engine.RowAssembled = (_, _, _) =>
        {
            var body = Assert.Single(engine.CapturedSources.DynamicBodies);
            var corners = Bottom(body.CentreOfMass, body.Rotation, half);
            var touched = engine.CapturedSources.Contacts.Where(p => p.Gap <= 0f)
                .Select(p => p.A.Motion == RigidMotionKind.Static ? p.A.BodySlot : p.B.BodySlot).Distinct().Count();
            samples.Add((corners.Average(), corners.Min(), MathF.Max(MathF.Abs(corners[1] + corners[3] - corners[0] - corners[2]),
                MathF.Abs(corners[2] + corners[3] - corners[0] - corners[1])) / 2f, body.V0.Y, touched));
        };
        world.Step(2 * world.TicksPerSecond, engine: engine);
        var bounce = samples.FindIndex(s => s.Vy > 0f);
        var lowest = samples.Take(bounce + 1).Select((s, i) => (s.Face, i)).Min().i;
        var apex = bounce; while (apex + 1 < samples.Count && samples[apex + 1].Face >= samples[apex].Face) apex++;
        var touchedTiles = samples.Skip(Math.Max(0, bounce - 2)).Take(3).Max(s => s.TouchedTiles);
        var dLow = MathF.Max(0f, 1f - samples[lowest].Low);
        var rise = samples[apex].Face - samples[lowest].Face;
        output.WriteLine($"tile drop (box first {boxFirst}): {touchedTiles} tiles touched at the bounce; " +
            $"lowest face {samples[lowest].Face:F5} m (d_low {dLow * 1000:F3} mm), apex rise {rise:F5} m, apex tilt {samples[apex].Tilt * 1000:F3} mm");
        Assert.True(touchedTiles >= 2, $"precondition: {touchedTiles} tiles touched at the bounce");
        Assert.True(samples[apex].Tilt < .005f, $"the box rebounded tipped by {samples[apex].Tilt * 1000:F3} mm");
        Assert.True(rise >= .94f * .25f * .5f && rise <= .25f * .5f + dLow, $"the box rose {rise:F5} m");
    }

    // The wall support. Zero gravity: a 1 kg cube of side 0.2 m moving at (−2, −2, 0) m/s, faces aligned, towards the corner of a static
    // floor and a static wall (pair e = 0.5 with each, bounce threshold 0.5 m/s, μ = 0), launched 29.2 mm from each (seven substeps'
    // travel, so both contacts close in one substep and bounce in one PostBounce pass), leaves at (+1.00, +1.00, 0) m/s, each component
    // e × 2 m/s within 3 % (the flat box's rebound tolerance; failure excluded: a wall contact left out of the restitution group, so the
    // cube leaves the wall dead or at a speed its restitution does not give).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACubeStrikingAFloorAndAWallTogetherLeavesBothAtItsRestitution(bool cubeFirst)
    {
        var scene = new LawScene(bench: false);
        var support = new LawMaterial(1f, .5f, 0f, 0f);
        GpuBodyId cube;
        void Cube() => cube = scene.Box(new(.1f + .0292f, .1f + .0292f, 0f), new(.1f), 1f, new LawMaterial(.5f, .5f, 0f, 0f),
            velocity: new(-2f, -2f, 0f), gravity: 0f);
        void Supports()
        {
            scene.StaticBox(new(1f, -.5f, 0f), new(2f, .5f, 1f), material: support);
            scene.StaticBox(new(-.5f, 1f, 0f), new(.5f, 2f, 1f), material: support);
        }
        if (cubeFirst) { Cube(); Supports(); } else { Supports(); Cube(); }
        var world = scene.Admit();
        var leaving = world.Step(world.TicksPerSecond / 10)[cube].Velocity;
        output.WriteLine($"wall support (cube first {cubeFirst}): leaves at {leaving} m/s");
        Assert.True(MathF.Abs(leaving.X - 1f) <= .03f && MathF.Abs(leaving.Y - 1f) <= .03f && MathF.Abs(leaving.Z) <= .03f,
            $"the cube left at {leaving} m/s, not (1, 1, 0)");
    }

    // The edge-landing box. A 1 kg cube of side 0.2 m turned 45° about a horizontal axis parallel to one edge, so that edge lands
    // first, dropped with that edge 0.5 m above a static plane (pair e = 0.5, bounce threshold 0.5 m/s, μ = 0.5), its manifold holding
    // bouncing and support rows: at every tick its mechanical energy stays within its start plus the sink term m·g·d of its deepest
    // corner's depth d (§7 Island Energy, with its energy read's own rounding; Contact Event Energy: no bounce higher than its drop), every
    // contact is under Temporary Penetration's 5 mm, and once at rest (0.5 s under the §5.3 thresholds) under δ_rest = 1/512 m (failure
    // excluded: a box sinking into the floor, or bouncing higher than its drop, when it lands on an edge). Coming to rest is not a timer:
    // the box comes down balanced on its edge, an unstable rest from which rounding tips it onto a face about 3.6 s after the drop, so the
    // case runs within an 8 s stall guard and checks the rest it reaches.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABoxLandingOnAnEdgeBouncesWithinItsEnergyAndStaysWithinThePenetrationBounds(bool boxFirst)
    {
        const float half = .1f, mass = 1f, g = 9.81f;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4f);
        var reach = half * MathF.Sqrt(2f);
        var scene = new LawScene(bench: false);
        GpuBodyId box = default;
        void Box() => box = scene.Box(new(0f, .5f + reach, 0f), new(half), mass, new LawMaterial(.5f, .5f, .5f, 0f), turn);
        void Plane() => scene.StaticBox(new(0f, -.5f, 0f), new(2f, .5f, 2f), material: new LawMaterial(1f, .5f, .5f, 0f));
        if (boxFirst) { Box(); Plane(); } else { Plane(); Box(); }
        var world = scene.Admit();
        var moment = mass * (2f * half) * (2f * half) / 6f;
        double Energy(LawBody b) => .5 * mass * b.Speed * b.Speed + .5 * moment * b.Spin * b.Spin + mass * g * b.Position.Y;
        float Depth(LawBody b)
        {
            var lowest = float.PositiveInfinity;
            for (var i = 0; i < 8; i++)
                lowest = MathF.Min(lowest, (b.Position + Vector3.Transform(new Vector3((i & 1) == 0 ? -half : half, (i & 2) == 0 ? -half : half,
                    (i & 4) == 0 ? -half : half), b.Rotation)).Y);
            return MathF.Max(0f, -lowest);
        }
        var start = Energy(world.Initial(box));
        var ticks = 8 * world.TicksPerSecond;
        double excess = double.NegativeInfinity; float deepest = 0f, restDeepest = 0f;
        int restSince = -1, restTicks = 0;
        world.Step(ticks, (tick, state) =>
        {
            var b = state[box];
            var depth = Depth(b);
            excess = Math.Max(excess, Energy(b) - start - mass * g * depth);
            deepest = MathF.Max(deepest, depth);
            if (!(b.Speed < RestSpeed && b.Spin < RestSpin)) { restSince = -1; return; }
            if (restSince < 0) restSince = tick;
            if (tick - restSince < world.TicksPerSecond / 2) return;
            restTicks++;
            restDeepest = MathF.Max(restDeepest, depth);
        });
        output.WriteLine($"edge-landing box (box first {boxFirst}): worst energy excess {excess:E3} J, deepest {deepest * 1000:F3} mm, " +
            $"at rest {restDeepest * 1000:F3} mm over {restTicks} ticks");
        Assert.True(restTicks > 0, "guard: the box did not come to rest within the 8 s stall guard");
        Assert.True(excess <= IslandEnergyEnvelope.RoundingPerKilogram * mass, $"the box gained {excess:E3} J over its drop");
        Assert.True(deepest < TemporaryPenetration, $"a contact reached {deepest * 1000:F3} mm deep");
        Assert.True(restDeepest < RestDepth, $"at rest a contact is {restDeepest * 1000:F3} mm deep");
    }
}
