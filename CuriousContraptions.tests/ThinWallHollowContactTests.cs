using System;
using System.Linq;
using System.Numerics;
using CuriousContraptions.Gpu;
using Xunit;

namespace CuriousContraptions.Tests;

/// <summary>Thin-walled moving hollow parts (owner decision 24am; Physics Core §7 Temporary Penetration, Launch and Island Energy, Hollow SDF Geometry
/// §3): the admitted drops of initial-overlap-refusal's attempt 4, a tube of radius 0.5 m, length 0.5 m and wall t = 3.9 mm (or a
/// frustum of the same wall) dropped onto a standing tube of the same size, each built through admission and stepped 1 s. The lower
/// tube is static, dynamic and floating, or dynamic and standing on the bench under gravity, where the pair's island also carries the
/// bench's rows. The failures excluded: a wall pushed past the other's mid-wall (depth past t/2, the walls crossing); a coaxial drop
/// nesting into the lower tube, rising more than §7 Launch's rise, drifting sideways off the lower tube's axis or failing to come to
/// rest seated on it; energy created in any drop;
/// and a part flung by recovery, which moves poses only (a part's displacement in a tick off the travel its entry and exit velocities
/// carry, and its rim's turn beyond what its spin carries), also where a wall's far face competes, 3 mm end on.</summary>
public sealed class ThinWallHollowContactTests(ITestOutputHelper output)
{
    private const float Wall = 1f / 256, Radius = .5f, HalfLength = .25f;
    /// <summary>The two tubes' centres when the upper stands coaxially on the lower's end.</summary>
    private const float Touching = 2 * HalfLength;
    /// <summary>§7 Temporary Penetration for this wall, min(5 mm, t/2) = t/2: how far an end-on landing may sink into the end it lands on.</summary>
    private const float Nesting = Wall / 2;
    /// <summary>The band left out at each rim of the crossing oracle: a mid-wall sample t/2 in from an end face lies inside the other
    /// part only once that face has sunk past the envelope, so a contact within it reads clear.</summary>
    private const float RimBand = Nesting;
    private const int Azimuths = 256, Heights = 32;
    /// <summary>The fixtures' tick (120 Hz).</summary>
    private const float Tick = 1f / 120;
    /// <summary>The fling bounds, each half the smallest reading of its own quantity in a scene its assertion is meant to catch,
    /// measured on ac57412d, before the thin-wall rules (run log E19): travel off the carried triangle 9.04 mm (the coaxial drop onto a
    /// floating tube; 9.0 to 39.4 mm across the four square coaxial drops) and rim turn beyond the carried spin 5.74 mm (the same drop;
    /// 5.7 to 19.9 mm).</summary>
    private const float TravelBound = .00452f, TurnBound = .00287f;
    /// <summary>§5.3's sleep thresholds, 0.01 m/s and 0.02 rad/s: an end-on landing moving or spinning faster than these relative to
    /// the lower tube in the at-rest window is not at rest on its end.</summary>
    private const float RestSpeed = .01f, RestSpin = .02f;
    /// <summary>The at-rest window, §5.3's 0.5 s: the last 60 of the fixtures' 120 ticks, those after this one.</summary>
    private const int RestWindowAfter = 60;
    /// <summary>§7 Launch's rise at the default 9.81 m/s² gravity every dropped tube declares, min(9.81 × 1.25·10⁻³ s², 1/64 m) = 12.3 mm:
    /// how far an end-on landing's upper tube may stand above the end at any time in the run.</summary>
    private const float LaunchRise = .0123f;
    /// <summary>1/128 m (7.8 mm): how far an end-on landing's upper tube may drift sideways off where it started relative to the lower
    /// tube's axis, at any time in the run. The design states this limit, so it is the contract (Physics Core, Solver Annex, "Limit of
    /// the Push face", docs/design/physics-core-and-soa.md): "On every end-on row, the 3 mm row included, the upper tube may never drift
    /// more than Island Energy's transient displacement (1/128 m) further off the lower tube's axis than it started". Defect: a radial
    /// push-out normal at the rim walks the tube sideways to the edge of its support, about 44 mm (<see cref="AssertNoDrift"/>);
    /// correct: no drift; the limit lies inside half of that gap, 22 mm.</summary>
    private const float DriftBound = 1f / 128;
    /// <summary>§7 Launch's bound on a passive body's unpaid upward speed on leaving its supports at its limit gravity (§3.1:
    /// max(g, 1 m/s²)), 0.49 m/s at the default 9.81 m/s² gravity, which the dropped tube and a standing lower tube declare.</summary>
    private const float LaunchSpeedAtDefaultGravity = .49f;
    /// <summary>The same bound at the 1 m/s² floor, 0.05 m/s (§7 Launch): the limit gravity of a floating lower tube, which declares
    /// no gravity.</summary>
    private const float LaunchSpeedAtFloor = .05f;
    /// <summary>A part's outer rim, the farthest point of a tube from its centre: a turn θ about the centre moves it by θ times this.</summary>
    private static readonly float Rim = MathF.Sqrt(Radius * Radius + HalfLength * HalfLength);

    /// <summary>One moving part's per-tick fling readings, each the largest over the ticks read. A Push displacement moves position and
    /// orientation without any committed velocity carrying it (the Push fling: run log E16 measured a converged Push face moving a tube
    /// 17.6 mm in one 1/480 s substep).
    /// <list type="bullet">
    /// <item><see cref="Travel"/>: how far the tick's displacement lies off the triangle {0, entry velocity × T, exit velocity × T}.
    /// The triangle approximates the committed travel, moving at the entry velocity and then the exit velocity, each for part of the
    /// tick, or stopping short. Free flight's semi-implicit substeps land on its far edge. It is not a bound: a contact acting mid-tick
    /// commits substep velocities that can leave the span of the two end velocities. To read <see cref="TravelBound"/>, 4.52 mm, such
    /// an excursion must move the part 4.52 mm within three of the tick's four substeps (6.25 ms) and be gone again by the tick's end,
    /// 0.72 m/s of velocity the same tick undoes, far beyond the drops' readings, all under 1.5 mm.
    /// Travel within the triangle, toward what the part approaches included, is not read here: too far that way is a crossing or, end
    /// on, a nesting, which the tests read.</item>
    /// <item><see cref="Turn"/>: the tick's rotation angle beyond max(|ω_entry|, |ω_exit|) × T, times <see cref="Rim"/>: how far a Push
    /// turn moves the rim beyond what the committed spin carries, an approximation with the same mid-tick margin.</item>
    /// </list></summary>
    private sealed class FlingMeter(LawBody start)
    {
        private LawBody _previous = start;
        public float Travel { get; private set; }
        public float Turn { get; private set; }

        public void Read(LawBody now)
        {
            Travel = MathF.Max(Travel, FromTriangle(now.Position - _previous.Position, _previous.Velocity * Tick, now.Velocity * Tick));
            var delta = now.Rotation * Quaternion.Conjugate(_previous.Rotation);
            var angle = 2 * MathF.Asin(MathF.Min(1f, new Vector3(delta.X, delta.Y, delta.Z).Length()));
            var carried = MathF.Max(_previous.Angular.Length(), now.Angular.Length()) * Tick;
            Turn = MathF.Max(Turn, (angle - carried) * Rim);
            _previous = now;
        }
    }

    /// <summary>What the dropped part lands on.</summary>
    public enum Lower
    {
        /// <summary>A static tube.</summary>
        Static,
        /// <summary>A dynamic tube with no gravity and nothing beneath it.</summary>
        Floating,
        /// <summary>A dynamic tube standing on the bench under gravity.</summary>
        Standing,
    }

    public enum Drop
    {
        CoaxialOntoStatic,
        CoaxialOntoDynamic,
        CoaxialOntoStanding,
        RimOffsetFastOntoStatic,
        RimOffsetSlowOntoStatic,
        TiltedSpinningOntoStatic,
        TiltedSpinningOntoDynamic,
        TiltedSpinningOntoStanding,
        SidewaysSpinningOntoEnd,
        FrustumCoaxialOntoStatic,
        FrustumTiltedSpinningOntoStatic,
        /// <summary>Two tubes closing end on at 50 m/s, each at 25 m/s: the fastest one energy source plus a fall through the bench
        /// volume gives a moving part with a hollow collider in Workshop content (a heavier part passing its speed on to a lighter one
        /// in a collision is not counted). The springboard stores at most ½ · 1200 N/m · (0.2 m)² = 24 J (its stiffness and initial compression
        /// maxima, `SpringboardElementDeclaration`); given wholly to the lightest such part, the 0.15 kg baseball, that is 17.9 m/s
        /// (the Toy cannon's target speed is 12 m/s). A fall through the bench volume's 9.46 m (`PlacementPose.Within`: y ≤ 9 m, the
        /// bench at −0.46 m) under the 16 m/s² combined field bound (Physics Core §6) adds √(17.9² + 2 · 16 · 9.46) = 25.0 m/s. Two
        /// such parts meeting head on close at 50 m/s; faster hollow pairs are ENGINE-TUNNEL-QUALIFICATION's.</summary>
        FastCoaxialHeadOn,
    }

    // Each row is one admitted drop. The end-on rows come to rest on the lower tube's end; the spinning rows bounce or roll off it. The
    // attempt's nine probe scenes are joined by two standing rows, which put the pair on the bench, and by the fastest closing speed.
    [Theory]
    [InlineData(Drop.CoaxialOntoStatic)]
    [InlineData(Drop.CoaxialOntoDynamic)]
    [InlineData(Drop.CoaxialOntoStanding)]
    [InlineData(Drop.RimOffsetFastOntoStatic)]
    [InlineData(Drop.RimOffsetSlowOntoStatic)]
    [InlineData(Drop.TiltedSpinningOntoStatic)]
    [InlineData(Drop.TiltedSpinningOntoDynamic)]
    [InlineData(Drop.TiltedSpinningOntoStanding)]
    [InlineData(Drop.SidewaysSpinningOntoEnd)]
    [InlineData(Drop.FrustumCoaxialOntoStatic)]
    [InlineData(Drop.FrustumTiltedSpinningOntoStatic)]
    [InlineData(Drop.FastCoaxialHeadOn)]
    public void AThinWalledHollowDropNeitherCrossesNorNestsNorFlingsThePartItLandsOn(Drop drop)
    {
        var material = new LawMaterial(0f, .1f, .3f, 0f);
        var tubeLanes = new Vector3(Radius - Wall, HalfLength, 0);
        var frustumLanes = new Vector3(Wall, HalfLength, .4f);
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1, 0, .3f)), .2f);
        var sideways = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        var (under, kind, lanes, offset, rotation, lift, speed, spin) = drop switch
        {
            Drop.CoaxialOntoStatic => (Lower.Static, ColliderShapeKind.Tube, tubeLanes, Vector3.Zero, Quaternion.Identity, .505f, 4.4f, Vector3.Zero),
            Drop.CoaxialOntoDynamic => (Lower.Floating, ColliderShapeKind.Tube, tubeLanes, Vector3.Zero, Quaternion.Identity, .505f, 4.4f, Vector3.Zero),
            Drop.CoaxialOntoStanding => (Lower.Standing, ColliderShapeKind.Tube, tubeLanes, Vector3.Zero, Quaternion.Identity, .505f, 4.4f, Vector3.Zero),
            Drop.RimOffsetFastOntoStatic => (Lower.Static, ColliderShapeKind.Tube, tubeLanes, new Vector3(.002f, 0, 0), Quaternion.Identity, .505f, 4.4f, Vector3.Zero),
            Drop.RimOffsetSlowOntoStatic => (Lower.Static, ColliderShapeKind.Tube, tubeLanes, new Vector3(.002f, 0, 0), Quaternion.Identity, .505f, 1f, Vector3.Zero),
            Drop.TiltedSpinningOntoStatic => (Lower.Static, ColliderShapeKind.Tube, tubeLanes, Vector3.Zero, tilt, .56f, 2f, new Vector3(10, 0, 3)),
            Drop.TiltedSpinningOntoDynamic => (Lower.Floating, ColliderShapeKind.Tube, tubeLanes, Vector3.Zero, tilt, .56f, 2f, new Vector3(10, 0, 3)),
            Drop.TiltedSpinningOntoStanding => (Lower.Standing, ColliderShapeKind.Tube, tubeLanes, Vector3.Zero, tilt, .56f, 2f, new Vector3(10, 0, 3)),
            Drop.SidewaysSpinningOntoEnd => (Lower.Static, ColliderShapeKind.Tube, tubeLanes, Vector3.Zero, sideways, .76f, 3f, new Vector3(0, 0, 5)),
            Drop.FrustumCoaxialOntoStatic => (Lower.Static, ColliderShapeKind.Frustum, frustumLanes, Vector3.Zero, Quaternion.Identity, .505f, 4.4f, Vector3.Zero),
            Drop.FastCoaxialHeadOn => (Lower.Floating, ColliderShapeKind.Tube, tubeLanes, Vector3.Zero, Quaternion.Identity, .505f, 25f, Vector3.Zero),
            _ => (Lower.Static, ColliderShapeKind.Frustum, frustumLanes, Vector3.Zero, tilt, .56f, 2f, new Vector3(10, 0, 3)),
        };
        // The end-on rows: the coaxial, rim-offset and frustum coaxial drops land square on the lower tube's end.
        var coaxial = rotation == Quaternion.Identity;
        var scene = new LawScene(under == Lower.Standing);
        var floor = under == Lower.Standing ? LawScene.BenchY + HalfLength : 4f;
        var lowerGravity = under == Lower.Standing ? LawScene.Gravity : 0f;
        var lower = under == Lower.Static
            ? scene.StaticHollow(ColliderShapeKind.Tube, new(0, floor, 0), Quaternion.Identity, Radius, tubeLanes, material)
            : scene.DynamicHollow(ColliderShapeKind.Tube, new(0, floor, 0), Quaternion.Identity, Radius, tubeLanes, material, 1, Vector3.One,
                drop == Drop.FastCoaxialHeadOn ? new(0, speed, 0) : default, lowerGravity);
        var upper = scene.DynamicHollow(kind, new Vector3(0, floor + lift, 0) + offset, rotation, Radius, lanes, material, 1, Vector3.One,
            new(0, -speed, 0), LawScene.Gravity, spin);

        var world = scene.Admit();
        GpuBodyId[] moving = under == Lower.Static ? [upper] : [upper, lower];
        float[] gravities = [LawScene.Gravity, lowerGravity];
        float[] launchSpeeds = [LaunchSpeedAtDefaultGravity, under == Lower.Standing ? LaunchSpeedAtDefaultGravity : LaunchSpeedAtFloor];
        var meters = moving.Select(id => new FlingMeter(world.Initial(id))).ToArray();
        // §7 Launch bounds a passive body's unpaid upward speed on leaving its supports. The parts' energy gain over the lowest energy so
        // far is held, the whole run, under the kinetic energy of each moving part leaving its supports at Launch's speed at its limit
        // gravity (unit masses).
        var (lowestEnergy, energyBound) = (0f, 0f);
        for (var i = 0; i < moving.Length; i++)
        {
            lowestEnergy += Energy(world.Initial(moving[i]), gravities[i]);
            energyBound += .5f * launchSpeeds[i] * launchSpeeds[i];
        }
        var startLateral = Seat.OffAxis(world.Initial(upper), world.Initial(lower));
        var (lowest, highest, widest, gain) = (float.PositiveInfinity, float.NegativeInfinity, startLateral, 0f);
        var crossed = -1;
        var rest = Seat.None;
        world.Step(120, (tick, state) =>
        {
            var (pl, ql) = (state[lower].Position, state[lower].Rotation);
            var (pu, qu) = (state[upper].Position, state[upper].Rotation);
            var seat = Seat.Read(state[upper], state[lower]);
            if (tick > RestWindowAfter) rest = rest.Max(seat);
            lowest = MathF.Min(lowest, seat.Height);
            highest = MathF.Max(highest, seat.Height);
            widest = MathF.Max(widest, Seat.OffAxis(state[upper], state[lower]));
            var top = Posed(kind, pu, qu, lanes);
            var bottom = Posed(ColliderShapeKind.Tube, pl, ql, tubeLanes);
            if (crossed < 0 && (MidWallInside(top, bottom) || MidWallInside(bottom, top))) crossed = tick;
            var energy = 0f;
            for (var i = 0; i < moving.Length; i++)
            {
                meters[i].Read(state[moving[i]]);
                energy += Energy(state[moving[i]], gravities[i]);
            }
            lowestEnergy = MathF.Min(lowestEnergy, energy);
            gain = MathF.Max(gain, energy - lowestEnergy);
        });
        var (travel, turn) = (meters.Max(meter => meter.Travel), meters.Max(meter => meter.Turn));
        var drift = widest - startLateral;
        output.WriteLine($"{drop}: first crossing tick {crossed}, lowest centre {lowest:R} m, highest centre {highest:R} m, displacement " +
            $"off the travel its velocities carry {travel * 1000:F3} mm, rim turn beyond its spin {turn * 1000:F3} mm, energy gain over " +
            $"the lowest so far {gain:R} J (bound {energyBound:R} J), sideways drift {drift * 1000:F3} mm, over the last 0.5 s at most " +
            $"centre {rest.Height:R} m, relative speed {rest.Speed:R} m/s, relative spin {rest.Spin:R} rad/s");

        Assert.True(crossed < 0, $"{drop}: a wall's mid-surface lies inside the other part's wall at tick {crossed}, the walls crossed " +
            "(defect, before the thin-wall rules: the coaxial drops onto a static and a standing tube crossed at ticks 1 and 19, the tilted " +
            "drops at 4 to 6, the sideways drop at 10)");
        // Unpaid energy, read at tick ends: an elastic rebound within one tick, from the lowest energy back to the arrival energy, is not
        // seen here, nor a rebound at or below the arrival speed.
        Assert.True(gain < energyBound, $"{drop}: the parts gained {gain:R} J over their lowest energy so far (bound {energyBound:R} J, " +
            "each moving part's kinetic energy at §7 Launch's speed at its limit gravity, 0.12 J at 9.81 m/s² and 1.25·10⁻³ J at the " +
            "1 m/s² floor; defect: a part kicked from rest at the slowest drop's 1 m/s, 0.5 J per kg over its lowest, the bound inside " +
            "half of that, 0.24 J on the standing rows just inside 0.25 J; a recovery restoring a t/2 sink gains about 0.019 J)");
        // Every fling recorded before the thin-wall rules (ac57412d, run log E22) is caught by the checks here: the drop onto a static
        // tube by the crossing (tick 1), travel 21.5 mm and turn 16.3 mm; onto a standing tube by travel 39.4 mm, turn 19.9 mm and the
        // rise (37.8 mm); onto a floating tube by travel 9.04 mm and turn 5.74 mm; head on by travel 9.10 mm and turn 5.75 mm. A hop,
        // a committed rebound or a ratchet of pushes gone again by the rest window (the last 0.5 s, ticks 61 to 120) passes the rest
        // check, so the end-on rows also bound the whole run's rise, which a rebound fails (about 51 mm against 12.3 mm), and every row
        // bounds unpaid energy (review passes 12 to 14). The five tilted and sideways rows have no rebound check. Restitution 0 gives a
        // zero post-bounce target whatever the normal, on the one restitution path shared by every pair (SubstepPasses.cs:145,
        // TargetPostBounce = Restitution · Approach; the pair's restitution, WorkshopConstraintSolver.cs:66), which this slice does not
        // change. WorkshopPhysicsLawHollowTests.ZeroRestitutionPackageControlDoesNotReturnImpactEnergy covers restitution 0 against
        // hollow surfaces, and TwoMovingHollowPartnersExchangeMomentumWithoutCreatingEnergy covers hollow–hollow pairs. An upward-speed
        // check on the spinning rows would fail falsely, because friction turning spin into travel is paid energy.
        // The fling checks are set from the square coaxial drops. On ac57412d the tilted, sideways, rim-offset and frustum rows read
        // at most 2.3 mm travel and 0.1 mm turn, so these checks do not tell those rows apart; the crossing check carries the tilted
        // and sideways rows (crossed at ticks 4 to 10 before the thin-wall rules), and the rim-offset and frustum rows are kept as
        // regression rows.
        AssertNotFlung(drop.ToString(), travel, turn);
        if (!coaxial) return;
        // Every end-on row starts 5 mm above Touching and closes at 1 m/s or faster, 8.3 mm in the first tick, so the readings, taken
        // from the first tick on, start in contact.
        Assert.True(lowest >= Touching - Nesting, $"{drop}: the upper part's centre came within {lowest:R} m of the lower's, " +
            $"{(Touching - lowest) * 1000:F1} mm inside its end (defect: 218 mm onto a static tube, 75 mm onto a standing one)");
        Assert.True(highest <= Touching + LaunchRise, $"{drop}: the upper part's centre rose {(highest - Touching) * 1000:F2} mm above " +
            "the lower's end (bound 12.3 mm, §7 Launch's rise at default gravity; defect: 37.8 mm onto a standing tube on ac57412d, about " +
            "51 mm for a committed 1 m/s rebound off the restitution-0 end; the floating and head-on rows' 23.5 and 23.6 mm are carried by " +
            "travel and turn, so there this bound is an envelope check)");
        AssertNoDrift(drop.ToString(), drift);
        AssertAtRestOnTheEnd(drop.ToString(), rest, "the drop onto a floating tube held 14.5 mm above its end by recovery");
    }

    // The far-face rule at the depth where a wall's far face competes (from about 2.5 mm end on, run log E17): the coaxial thin-tube
    // pair, both dynamic and gravity-free, admitted clear and then written 3 mm end on into each other (LawWorld.Place), stepped 1 s.
    // Past half a wall end on the pair has no contact, the limit Hollow SDF Geometry §3 records and ENGINE-TUNNEL-QUALIFICATION owns,
    // so depth and crossing are not asserted here; only that recovery flings neither tube. Defect: the far face taken as a push-out
    // direction, two nearly antiparallel rows whose Push face moves a tube by the 17.6 mm fling.
    [Fact]
    public void ACoaxialThinTubeWrittenThreeMillimetresIntoAnotherIsNotFlung()
    {
        const float depth = .003f;
        var material = new LawMaterial(0f, .1f, .3f, 0f);
        var lanes = new Vector3(Radius - Wall, HalfLength, 0);
        var scene = new LawScene(false);
        var lower = scene.DynamicHollow(ColliderShapeKind.Tube, new(0, 4, 0), Quaternion.Identity, Radius, lanes, material, 1, Vector3.One);
        var upper = scene.DynamicHollow(ColliderShapeKind.Tube, new(0, 4 + Touching + .005f, 0), Quaternion.Identity, Radius, lanes,
            material, 1, Vector3.One);
        var world = scene.Admit();
        world.Place(upper, new(0, 4 + Touching - depth, 0));
        GpuBodyId[] moving = [upper, lower];
        var meters = moving.Select(id => new FlingMeter(world.Initial(id))).ToArray();
        var startLateral = Seat.OffAxis(world.Initial(upper), world.Initial(lower));
        var (rest, widest) = (Seat.None, startLateral);
        world.Step(120, (tick, state) =>
        {
            for (var i = 0; i < moving.Length; i++) meters[i].Read(state[moving[i]]);
            widest = MathF.Max(widest, Seat.OffAxis(state[upper], state[lower]));
            if (tick > RestWindowAfter) rest = rest.Max(Seat.Read(state[upper], state[lower]));
        });
        var (travel, turn) = (meters.Max(meter => meter.Travel), meters.Max(meter => meter.Turn));
        output.WriteLine($"3 mm end on: displacement off the travel its velocities carry {travel * 1000:F3} mm, rim turn beyond its spin " +
            $"{turn * 1000:F3} mm, sideways drift {(widest - startLateral) * 1000:F3} mm, over the last 0.5 s at most centre " +
            $"{rest.Height:R} m, relative speed {rest.Speed:R} m/s, relative spin {rest.Spin:R} rad/s");
        // Travel does not tell this row apart: without the thin-wall rules it read 3.7 mm, under the travel bound; the turn (18.2 mm
        // then) carries it.
        AssertNotFlung("3 mm end on", travel, turn);
        AssertNoDrift("3 mm end on", widest - startLateral);
        // Over the last 0.5 s the upper tube is no higher than t/2 above the end and at rest. It rose 24.3 mm above the end without
        // the thin-wall rules, and a ratchet of pushes, each short of the per-tick checks, would lift it over several ticks; either
        // ends above t/2. No lower bound: past half a wall end on the pair has no contact, the limit ENGINE-TUNNEL-QUALIFICATION owns.
        AssertAtRestOnTheEnd("3 mm end on", rest, "without the thin-wall rules this row rose 24.3 mm above its end");
    }

    private static void AssertNotFlung(string row, float travel, float turn)
    {
        Assert.True(travel <= TravelBound, $"{row}: a part moved {travel * 1000:F2} mm in a tick off the travel its entry and exit " +
            "velocities carry (defect, before the thin-wall rules: 9.0 to 39.4 mm in the square coaxial drops)");
        Assert.True(turn <= TurnBound, $"{row}: a part's rim turned {turn * 1000:F2} mm in a tick beyond what its spin carries " +
            "(defect, before the thin-wall rules: 5.7 to 19.9 mm in the square coaxial drops, 18.2 mm 3 mm end on)");
    }

    /// <summary>An end-on landing's upper tube drifting sideways off where it started, relative to the lower tube's axis, by more
    /// than <see cref="DriftBound"/> at any time in the run. Two equal annuli of radius R and wall t offset by d overlap only where
    /// |d cos φ| &lt; t, so their contact patches reach at most R t ÷ d off the lower tube's axis towards the offset, and the upper
    /// tube's centre stays over them out to d = √(R t) = √(0.5 m × 3.9 mm) ≈ 44 mm: a drift short of that does not drop the tube past
    /// the end, and the height checks do not see it.</summary>
    private static void AssertNoDrift(string row, float drift) =>
        Assert.True(drift <= DriftBound, $"{row}: the upper part's centre drifted {drift * 1000:F2} mm further off the lower " +
            "tube's axis than it started (bound 7.8 mm, the design's limit, Island Energy's transient displacement 1/128 m; defect: a " +
            "radial push-out normal at the rim " +
            "walking the tube sideways in steps under the 4.52 mm travel bound to the edge of its support, about 44 mm; correct: no " +
            "drift; the bound lies inside half of that)");

    /// <summary>At rest on its end over the at-rest window (§5.3, the last 0.5 s), relative to the lower tube: the upper tube's
    /// centre never more than t/2, §7 Temporary Penetration's allowance, above Touching, and the pair's relative speed and relative
    /// spin always under §5.3's sleep thresholds. Sideways drift is <see cref="AssertNoDrift"/>'s.</summary>
    private static void AssertAtRestOnTheEnd(string row, Seat rest, string heightDefect)
    {
        Assert.True(rest.Height <= Touching + Nesting, $"{row}: in the last 0.5 s the upper part's centre stood {rest.Height:R} m above " +
            $"the lower's, more than t/2 above its end (defect: {heightDefect})");
        Assert.True(rest.Speed < RestSpeed, $"{row}: in the last 0.5 s the upper part moved at {rest.Speed:R} m/s relative to the lower, " +
            "not at rest (defect: the kept 0.15 m/s recovery push)");
        Assert.True(rest.Spin < RestSpin, $"{row}: in the last 0.5 s the upper part spun at {rest.Spin:R} rad/s relative to the lower, " +
            "not at rest (defect: a tube spinning in place while seated, the kept 0.15 m/s push at its 0.56 m rim being 0.27 rad/s)");
    }

    /// <summary>The upper tube against the lower, relative to the lower tube: its centre's height along the lower's axis, the
    /// relative speed and the relative spin; or, through <see cref="Max"/>, the largest of each over several ticks. Its centre's offset
    /// off that axis is <see cref="OffAxis"/>, read every tick by the drift check.</summary>
    private readonly record struct Seat(float Height, float Speed, float Spin)
    {
        public static readonly Seat None = new(float.NegativeInfinity, 0, 0);

        public static Seat Read(LawBody upper, LawBody lower) =>
            new(Local(upper, lower).Y, (upper.Velocity - lower.Velocity).Length(), (upper.Angular - lower.Angular).Length());

        /// <summary>The upper tube's centre's distance off the lower tube's axis.</summary>
        public static float OffAxis(LawBody upper, LawBody lower)
        {
            var local = Local(upper, lower);
            return MathF.Sqrt(local.X * local.X + local.Z * local.Z);
        }

        private static Vector3 Local(LawBody upper, LawBody lower) =>
            Vector3.Transform(upper.Position - lower.Position, Quaternion.Conjugate(lower.Rotation));

        public Seat Max(Seat other) => new(MathF.Max(Height, other.Height), MathF.Max(Speed, other.Speed), MathF.Max(Spin, other.Spin));
    }

    /// <summary>One moving part's mechanical energy at unit mass and unit moments: linear and spin kinetic energy plus the potential
    /// of its own declared gravity.</summary>
    private static float Energy(LawBody part, float gravity) =>
        .5f * (part.Velocity.LengthSquared() + part.Angular.LengthSquared()) - gravity * part.Position.Y;

    // A solid box or cylinder (radius 1/16 m) lying across a static thin tube's bore (wall t = 3.9 mm, bore radius 0.49609 m, the
    // tube 10 m long and standing), its ends' outermost points 0.1 mm inside the bore, driven at 4.4 m/s into one inner wall, observed
    // for 1 s while the part lies wholly inside the tube. It shows the inner-wall narrowphase holds a solid against a thin bore wall;
    // it does not tell the four-point reduction apart, which always keeps the deepest point and then the farthest, one at each end.
    // Defect: an end passing through the wall, 9.2 mm per substep at 4.4 m/s, more than the wall; the bound is t/2 past the bore, the
    // mid-wall (Temporary Penetration), read from the solid's own corners or cap rims.
    // No inline control (testing guidance rule 5): the defect is an end through the wall, which the positive row reads itself, and a
    // part not driven into the wall, the one-cause control, would catch no defect the positive row misses. The two rows differ in the
    // solid's narrowphase against the hollow wall (box or cylinder), and the observed-tick count keeps either from passing with the
    // part outside the tube.
    [Theory]
    [InlineData(ColliderShapeKind.Box)]
    [InlineData(ColliderShapeKind.Cylinder)]
    public void ASolidPartDrivenIntoAThinTubesInnerWallStaysInsideIt(ColliderShapeKind kind)
    {
        const float bore = Radius - Wall, r = 1f / 16;
        var half = MathF.Sqrt((bore - .0001f) * (bore - .0001f) - r * r);
        var scene = new LawScene(false);
        var material = new LawMaterial(0f, .1f, .3f, 0f);
        scene.StaticHollow(ColliderShapeKind.Tube, new(0, 4, 0), Quaternion.Identity, Radius, new(bore, 5f, 0), material);
        var velocity = new Vector3(4.4f, 0, 0);
        var part = kind == ColliderShapeKind.Box
            ? scene.Box(new(0, 8, 0), new(half, r, r), 1f, material, velocity: velocity)
            : scene.Cylinder(new(0, 8, 0), r, half, 1f, material, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2), velocity);
        var deepest = float.NegativeInfinity;
        var observed = 0;
        scene.Admit().Step(120, (tick, state) =>
        {
            var body = state[part];
            if (body.Position.Y < -1f + Radius || body.Position.Y > 9f - Radius) return;
            observed++;
            foreach (var point in Outermost(kind, body.Position, body.Rotation, half, r))
                deepest = MathF.Max(deepest, new Vector2(point.X, point.Z).Length() - bore);
        });
        output.WriteLine($"{kind}: deepest point {deepest * 1000:F3} mm past the bore over {observed} observed ticks");
        // Falling from 8 m under gravity, the part stays inside the tube's window for the whole second; fewer than half the ticks
        // observed would leave the reading to chance.
        Assert.True(observed > 60, $"{kind}: only {observed} of 120 ticks found the part inside the tube");
        Assert.True(deepest <= Nesting, $"{kind}: a point of the part reached {deepest * 1000:F2} mm past the bore, beyond the mid-wall " +
            "(defect: an end passing through the wall, 9.2 mm per substep at 4.4 m/s)");
    }

    /// <summary>The points of a box's corners, or of a cylinder's two cap rims, that reach furthest from its centre.</summary>
    private static Vector3[] Outermost(ColliderShapeKind kind, Vector3 position, Quaternion rotation, float half, float r)
    {
        if (kind == ColliderShapeKind.Box)
            return [.. from x in new[] { -1, 1 } from y in new[] { -1, 1 } from z in new[] { -1, 1 }
                select position + Vector3.Transform(new Vector3(x * half, y * r, z * r), rotation)];
        var (axis, u, w) = (Vector3.Transform(Vector3.UnitY, rotation), Vector3.Transform(Vector3.UnitX, rotation),
            Vector3.Transform(Vector3.UnitZ, rotation));
        return [.. from end in new[] { -1f, 1f } from i in Enumerable.Range(0, 64)
            select position + end * half * axis + r * (MathF.Cos(MathF.Tau * i / 64) * u + MathF.Sin(MathF.Tau * i / 64) * w)];
    }

    /// <summary>The distance from <paramref name="p"/> to the triangle whose corners are the origin, <paramref name="a"/> and
    /// <paramref name="b"/>.</summary>
    private static float FromTriangle(Vector3 p, Vector3 a, Vector3 b)
    {
        var edges = MathF.Min(FromSegment(p, Vector3.Zero, a), MathF.Min(FromSegment(p, Vector3.Zero, b), FromSegment(p, a, b)));
        var normal = Vector3.Cross(a, b);
        var area = normal.LengthSquared();
        if (area == 0f) return edges;
        // The weights of p's projection onto the triangle's plane on a and b: inside when both are non-negative and sum to at most 1.
        var u = Vector3.Dot(Vector3.Cross(p, b), normal) / area;
        var v = Vector3.Dot(Vector3.Cross(a, p), normal) / area;
        return u >= 0f && v >= 0f && u + v <= 1f ? MathF.Abs(Vector3.Dot(p, normal)) / MathF.Sqrt(area) : edges;
    }

    /// <summary>The distance from <paramref name="p"/> to the segment from <paramref name="start"/> to <paramref name="end"/>.</summary>
    private static float FromSegment(Vector3 p, Vector3 start, Vector3 end)
    {
        var span = end - start;
        var length = span.LengthSquared();
        var along = length > 0f ? Math.Clamp(Vector3.Dot(p - start, span) / length, 0f, 1f) : 0f;
        return Vector3.Distance(p, start + along * span);
    }

    private static HollowSolid Posed(ColliderShapeKind kind, Vector3 position, Quaternion rotation, Vector3 lanes) =>
        new(kind, position, Vector3.Transform(Vector3.UnitX, rotation), Vector3.Transform(Vector3.UnitY, rotation),
            Vector3.Transform(Vector3.UnitZ, rotation), Radius, lanes.X, lanes.Y, lanes.Z);

    /// <summary>Whether any point of <paramref name="part"/>'s mid-wall surface, sampled away from its rims by the envelope, lies inside
    /// <paramref name="other"/>: read from the other part's exact signed distance, not from the contact query. A wall within
    /// Temporary Penetration's t/2 keeps the other's surface short of its mid-wall.</summary>
    private static bool MidWallInside(HollowSolid part, HollowSolid other)
    {
        var top = part.Kind == ColliderShapeKind.Frustum ? part.LaneZ : part.Radius;
        var thickness = part.Kind == ColliderShapeKind.Frustum ? part.LaneX : part.Radius - part.LaneX;
        var half = part.LaneY;
        for (var j = 0; j < Heights; j++)
        {
            var y = -half + RimBand + (2 * (half - RimBand)) * j / (Heights - 1);
            var rho = part.Radius + (top - part.Radius) * (y + half) / (2 * half) - thickness / 2;
            for (var i = 0; i < Azimuths; i++)
            {
                var angle = MathF.Tau * i / Azimuths;
                var point = part.Position + rho * (MathF.Cos(angle) * part.X + MathF.Sin(angle) * part.Z) + y * part.Y;
                if (other.Distance(point) < 0f) return true;
            }
        }
        return false;
    }
}
