using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using Xunit;

namespace CuriousContraptions.Tests;

/// <summary>EL-223 Passive impact scoop on the real Run, one test per row of
/// _bmad-output/implementation-artifacts/spec-el-223-passive-impact-scoop.md (A1–A10). The rig is card §6's probe rig: the scoop's pivot at
/// world (0, 3, 0); a level 1 m Ramp deck whose top is the lip top (pivot frame y −0.95, x −1.56 to −0.56), then Ramps rising away from the
/// scoop, 12° for 3 m and 25° for 3.8 m twice (the card's longest segment), each extended 0.05 m past its joints. Positions are read in the
/// pivot frame (world minus the pivot); "rise" is the ball centre's height above its entry height on the deck.</summary>
public sealed class ImpactScoopTests
{
    private static readonly Vector3 Pivot = new(0f, 3f, 0f);
    private const float DeckTop = -.95f, DeckReadX = -1.06f; // card §6 probe rig; the speed is read 0.5 m before the deck's end
    private const float PerchFloor = .40f;              // owner decision 24x: the lift floor above entry (C3's rails rest a 0.34 m ball 0.44 up)
    private const float RailStart = -.13f;              // card §2: the end plates' inner faces, where the rails begin
    private const float SwingClear = .34f;              // card §2: a perched ball is clear of the returning swing while x ≤ 0.34
    private const float Reach = 1.142f;                 // card §6: every swing point lies within 1.142 m of the hinge axis, in the hinge plane
    // Card §6's swing boxes: turned by θ, a swing point (x, y) lies at x cos θ − y sin θ. Every point has y ≤ 0 and x ≥ −0.45, so over the
    // hinge range its least x is at the −5° stop, and the least there is the floor's front-bottom corner (−0.45, −1.05); the lip's front
    // corner gives −0.535, and at 80° every point lies at x ≥ −0.005.
    private static readonly float SweepFront = -.45f * MathF.Cos(5f * MathF.PI / 180f) - 1.05f * MathF.Sin(5f * MathF.PI / 180f); // −0.540 m
    private const float AtRest = .1f;                   // card §6 probe: under 0.1 m/s over the last 1 s
    private const float NotLifted = .2f;                // half the floor: a carried ball rises 0.44 over the scoop, a refused one about 0.05
    private const float Teleport = .15f;                // card P6: a 5.5 m/s ball moves 0.046 m a tick, a jump between mouths far more
    private const float HangLow = -4.72f, HangHigh = -1.20f; // card §2: the empty swing's hang, −2.96° ± the friction band 1.76°
    private const int Hz = 120, Guard = 8 * Hz, Approach = 8 * Hz; // card §6: the 8 s guard from the deck read; a generous stall guard before it
    private const float BasketballDrop = 2.83f, TennisDrop = 2.49f; // run log, design probe: each gives a 5.5 m/s deck speed
    private const float BasketballRadius = .34f;

    private static readonly (float Degrees, float Length)[] RunUp = [(12f, 3f), (25f, 3.8f), (25f, 3.8f)];

    public enum Cargo { Basketball, TennisBall }

    private sealed record Ball(ulong Id, Cargo Kind, float Radius, float Drop, float Depth = 0f);

    private sealed class Trace(float entry)
    {
        public float Entry { get; } = entry;
        public int DeckTick { get; set; } = -1;
        public int TrailingDeckTick { get; set; } = -1;
        public float DeckSpeed { get; set; }
        public float DeckEnergy { get; set; }
        /// <summary>The farthest that a ball moved in one tick beyond what its speed explains (it may fall fast off the bench).</summary>
        public float MaxJump { get; set; }
        public bool Finite { get; set; } = true;
        public List<Vector3[]> Centres { get; } = [];
        public List<float[]> Speeds { get; } = [];
        public List<float[]> Spins { get; } = [];
        public List<float> SwingDegrees { get; } = [];
        public List<float> SwingSpins { get; } = [];

        private IEnumerable<int> AfterDeck => Enumerable.Range(DeckTick, Centres.Count - DeckTick);
        public Vector3 Final(int ball) => Centres[^1][ball];
        public float MaxRiseAfterDeck(int ball) => AfterDeck.Max(t => Centres[t][ball].Y) - Entry;
        public float LastSecondSpeed(int ball) => Speeds.TakeLast(Hz).Max(s => s[ball]);
        public float LastSecondSpin(int ball) => Spins.TakeLast(Hz).Max(s => s[ball]);
        public float LastSecondSwingSpin => SwingSpins.TakeLast(Hz).Max();

        public bool Perched(int ball)
        {
            var end = Final(ball);
            return end.Y - Entry >= PerchFloor && end.X >= RailStart && end.X <= SwingClear && LastSecondSpeed(ball) < AtRest;
        }

        /// <summary>The ball's centre ends farther from the hinge axis than the swing's reach plus its own radius, so no swing box can touch
        /// it at any angle. The distance is taken in the hinge plane (x, y), where the reach is defined; in 3D some swing corners lie up to
        /// about 1.185 m from the pivot, for example (0.45, −1.0, 0.45).</summary>
        public bool Clear(int ball, float radius) => new Vector2(Final(ball).X, Final(ball).Y).Length() > Reach + radius;

        /// <summary>The ball ends wholly in front of the swing's sweep: its nearest point towards the scoop, centre x + radius, is below the
        /// sweep's least x, so the plane x = <see cref="SweepFront"/> separates it from every swing box at every hinge angle.</summary>
        public bool InFrontOfSweep(int ball, float radius) => Final(ball).X + radius < SweepFront;

        /// <summary>The ball was lifted to the perch height and afterwards fell back below its entry height: the perch did not hold it.</summary>
        public bool LiftedThenFell(int ball)
        {
            var lifted = AfterDeck.FirstOrDefault(t => Centres[t][ball].Y - Entry >= PerchFloor, -1);
            return lifted >= 0 && Enumerable.Range(lifted, Centres.Count - lifted).Any(t => Centres[t][ball].Y < Entry);
        }

        public string Describe(int ball) =>
            $"deck {DeckSpeed:F3} m/s; end {Final(ball)} (rise {Final(ball).Y - Entry:F3}); last-second speed {LastSecondSpeed(ball):F3}, " +
            $"spin {LastSecondSpin(ball):F3}; swing peak {SwingDegrees.Max():F2}°, least {SwingDegrees.Min():F2}°, end {SwingDegrees[^1]:F2}°, " +
            $"last-second spin {LastSecondSwingSpin:F4}";
    }

    private static float Rad(float degrees) => degrees * MathF.PI / 180f;
    private static Vector3 Up(float degrees) => new(-MathF.Cos(Rad(degrees)), MathF.Sin(Rad(degrees)), 0f);
    private static Vector3 Normal(float degrees) => new(MathF.Sin(Rad(degrees)), MathF.Cos(Rad(degrees)), 0f);

    private static WorkshopGenericInstance Ramp(ulong id, Vector3 topMiddle, float degrees, float length)
    {
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -Rad(degrees));
        var centre = Pivot + topMiddle - .09f * Normal(degrees); // the Ramp's slab is 0.18 m thick
        return WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ramp"), new(id), centre.X, centre.Y, centre.Z,
            rotation.X, rotation.Y, rotation.Z, rotation.W,
            new(new Dictionary<ParameterId, float> { [new("length")] = length, [new("width")] = 1.3f }));
    }

    private static IEnumerable<IWorkshopInstance> Rig(float depth)
    {
        yield return Ramp(2, new(-1.06f, DeckTop, depth), 0f, 1f);
        var joint = new Vector3(-1.56f, DeckTop, depth);
        var id = 3ul;
        foreach (var (degrees, length) in RunUp)
        {
            yield return Ramp(id++, joint + length / 2f * Up(degrees), degrees, length + .1f);
            joint += length * Up(degrees);
        }
    }

    /// <summary>The ball rests on the run-up with its contact point <see cref="Ball.Drop"/> above the deck top.</summary>
    private static Vector3 Start(Ball ball)
    {
        var point = new Vector3(-1.56f, DeckTop, ball.Depth);
        var remaining = ball.Drop;
        foreach (var (degrees, length) in RunUp)
        {
            var rise = length * MathF.Sin(Rad(degrees));
            if (remaining <= rise) return Pivot + point + remaining / MathF.Sin(Rad(degrees)) * Up(degrees) + ball.Radius * Normal(degrees);
            point += length * Up(degrees);
            remaining -= rise;
        }
        throw new ArgumentOutOfRangeException(nameof(ball), ball.Drop, "The drop is above the run-up.");
    }

    private static WorkshopGenericInstance Placed(Ball ball)
    {
        var at = Start(ball);
        if (ball.Kind == Cargo.Basketball)
            return WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(ball.Id), at.X, at.Y, at.Z, 0, 0, 0, 1);
        // The Tennis ball at 1 kg, a solid sphere like the Basketball (card §6); its bounce, buoyancy and drag keep their defaults.
        return WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("tennis"), new(ball.Id), at.X, at.Y, at.Z, 0, 0, 0, 1,
            new(new Dictionary<ParameterId, float>
            {
                [new("mass")] = 1f, [new("bounce")] = .85f, [new("radius")] = ball.Radius, [new("buoyancy")] = 0f, [new("drag")] = .04f
            }));
    }

    private static Quaternion Yaw(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, Rad(degrees));

    private static WorkshopGenericInstance Scoop(Vector3 offset, float yawDegrees)
    {
        var at = Pivot + offset;
        var q = Yaw(yawDegrees);
        return WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("passive_impact_scoop"), new(1), at.X, at.Y, at.Z, q.X, q.Y, q.Z, q.W);
    }

    private static WorkshopConstruction Construction(Vector3 offset, float yawDegrees, float depth, params Ball[] balls)
    {
        List<IWorkshopInstance> parts = [Scoop(offset, yawDegrees), .. Rig(depth), .. balls.Select(Placed)];
        return new(new(2), WorkshopCadenceSettings.Default(), new([.. parts]));
    }

    private static Vector3 Centre(PhysicsBodyRead read) => new((read.Body.Cell.X + read.Body.Local.X) / 16f,
        (read.Body.Cell.Y + read.Body.Local.Y) / 16f, (read.Body.Cell.Z + read.Body.Local.Z) / 16f);

    private static float Spin(PhysicsBodyRead read) =>
        new Vector3(read.AngularVelocity.X, read.AngularVelocity.Y, read.AngularVelocity.Z).Length();

    /// <summary>The swing's turn about the scoop's own hinge axis, with the scoop's placement yaw removed.</summary>
    private static float SwingDegrees(PhysicsBodyRead read, float yawDegrees)
    {
        var body = new Quaternion(read.Rotation.X, read.Rotation.Y, read.Rotation.Z, read.Rotation.W);
        var local = Quaternion.Conjugate(Yaw(yawDegrees)) * body;
        return 2f * MathF.Atan2(local.Z, local.W) * 180f / MathF.PI;
    }

    /// <summary>Advances the running world until the first ball's deck read, then for the guard, reading every ball at every tick.</summary>
    private static async Task<Trace> Observe(WorkshopIntegrationHarness world, WorkshopConstruction construction, float yawDegrees, Ball[] balls)
    {
        var swing = construction.Instances.Identities[new(1)].Hinges[0].Body;
        var trace = new Trace(DeckTop + balls[0].Radius);
        var previous = balls.Select(ball => Start(ball) - Pivot).ToArray();
        for (var tick = 0; trace.DeckTick < 0 ? tick < Approach : tick <= trace.DeckTick + Guard; tick++)
        {
            await world.Advance(1);
            var read = world.Committed;
            var centres = new Vector3[balls.Length];
            var speeds = new float[balls.Length];
            var spins = new float[balls.Length];
            for (var i = 0; i < balls.Length; i++)
            {
                // Same body throughout: every tick's read carries the ball under its own identity.
                Assert.True(read.Bodies.TryGet(new GpuBodyId(balls[i].Id), out var body), $"ball {balls[i].Id} absent at tick {tick}");
                centres[i] = Centre(body) - Pivot;
                var velocity = new Vector3(body.Body.Velocity.X, body.Body.Velocity.Y, body.Body.Velocity.Z);
                speeds[i] = velocity.Length();
                spins[i] = Spin(body);
                trace.Finite &= float.IsFinite(centres[i].X) && float.IsFinite(centres[i].Y) && float.IsFinite(centres[i].Z) && float.IsFinite(speeds[i]);
                var faster = MathF.Max(speeds[i], tick > 0 ? trace.Speeds[^1][i] : 0f);
                trace.MaxJump = MathF.Max(trace.MaxJump, (centres[i] - previous[i]).Length() - faster / Hz);
                previous[i] = centres[i];
                if (i == 0 && trace.DeckTick < 0 && centres[i].X >= DeckReadX)
                {
                    trace.DeckTick = tick;
                    trace.DeckSpeed = speeds[i];
                    // Translational plus rotational energy of a 1 kg solid sphere (I = 0.4 m r²), from the read's own spin.
                    trace.DeckEnergy = .5f * velocity.LengthSquared() + .5f * .4f * balls[i].Radius * balls[i].Radius * spins[i] * spins[i];
                }
                if (i == 1 && trace.TrailingDeckTick < 0 && centres[i].X >= DeckReadX) trace.TrailingDeckTick = tick;
            }
            Assert.True(read.Bodies.TryGet(swing, out var swingRead));
            trace.Centres.Add(centres);
            trace.Speeds.Add(speeds);
            trace.Spins.Add(spins);
            trace.SwingDegrees.Add(SwingDegrees(swingRead, yawDegrees));
            trace.SwingSpins.Add(Spin(swingRead));
        }
        Assert.True(trace.DeckTick >= 0, $"The ball never reached the deck read within {Approach / Hz} s.");
        return trace;
    }

    private static async Task<Trace> Run(Vector3 offset, float yawDegrees, float depth, params Ball[] balls)
    {
        var construction = Construction(offset, yawDegrees, depth, balls);
        await using var world = await WorkshopIntegrationHarness.Running(construction);
        return await Observe(world, construction, yawDegrees, balls);
    }

    private static Task<Trace> Front(params Ball[] balls) => Run(Vector3.Zero, 0f, 0f, balls);

    /// <summary>Fixture guard: the run-up gave the arrival the row names (a run outside it would test another speed).</summary>
    private static void Arrived(Trace trace, float speed, float band) =>
        Assert.True(MathF.Abs(trace.DeckSpeed - speed) <= band, $"fixture: deck speed {trace.DeckSpeed:F3} m/s outside {speed} ± {band}");

    /// <summary>The empty swing is back in its hang band and at rest. Its at-rest bound, 0.02 rad/s over the last second, is the §5.3
    /// sleep threshold (<see cref="IslandEnergyEnvelope.StillSpin"/>). A swing still rocking by 1° about its hang (period 1.97 s) peaks at
    /// 0.056 rad/s, so the bound sits inside half that gap.</summary>
    private static void SwingSettled(Trace trace, string label)
    {
        Assert.InRange(trace.SwingDegrees[^1], HangLow, HangHigh);
        Assert.True(trace.LastSecondSwingSpin < IslandEnergyEnvelope.StillSpin, $"{label}: swing still turning; {trace.Describe(0)}");
    }

    // A1 (P1): a ball arriving at 5.5 m/s is carried up, turned off the cup by the guide and left at rest on the perch.
    [Theory]
    [InlineData(Cargo.Basketball)]
    [InlineData(Cargo.TennisBall)]
    public async Task AFastBallIsCarriedUpOntoThePerch(Cargo cargo)
    {
        var drop = cargo == Cargo.Basketball ? BasketballDrop : TennisDrop;
        var fast = await Front(new Ball(9, cargo, BasketballRadius, drop));
        Arrived(fast, 5.5f, .2f);
        // Defect: the ball rides back down with the cup (C1: on the base) or still rolls → perched at rise 0.44, at rest.
        Assert.True(fast.Perched(0), fast.Describe(0));
        // Defect: the ball keeps the spin it lands with (several rad/s) and grinds against the end plates → its spin comes to rest. The
        // 0.1 rad/s bound is a surface speed of 0.034 m/s, a third of the at-rest speed bound.
        Assert.True(fast.LastSecondSpin(0) < .1f, $"perched ball still spinning; {fast.Describe(0)}");
        // Card §6: the empty swing is back below 10° (a cup jammed on a fallen ball rested at 36.6° in C1).
        Assert.True(MathF.Abs(fast.SwingDegrees[^1]) < 10f, fast.Describe(0));

        // Control: about 0.8 m/s (a 0.09 m drop) gains no free lift. Its rise stays within its arrival kinetic energy (translational plus
        // rotational, from the read's spin) ÷ (m g) + 0.05 m (card P6's margin), 0.097 m at 0.808 m/s. Defect: a lift not paid by the
        // arrival, to the perch at 0.44.
        var slow = await Front(new Ball(9, cargo, BasketballRadius, .09f));
        Arrived(slow, .8f, .3f);
        var bound = slow.DeckEnergy / 9.81f + .05f; // 1 kg
        Assert.True(bound < PerchFloor, $"fixture: bound {bound:F3} m must sit below the perch to discriminate a free lift");
        Assert.True(slow.MaxRiseAfterDeck(0) <= bound, $"rose {slow.MaxRiseAfterDeck(0):F3} against bound {bound:F3}; {slow.Describe(0)}");
    }

    // A2 (P2): at about 3 m/s the ball is not carried. A1's 5.5 m/s is the pair's other bracket.
    [Fact]
    public async Task BelowTheMinimumEnergyTheBallIsNotCarried()
    {
        var run = await Front(new Ball(9, Cargo.Basketball, BasketballRadius, .82f));
        Arrived(run, 3f, .3f);
        // Defect: carried as at 5.5 m/s, over the guide top 0.52 above entry → a stalled ball stops at the guide's lower wall (about
        // 0.15). The bound sits inside half that gap: 0.15 + (0.52 − 0.15) / 2 = 0.33.
        Assert.True(run.MaxRiseAfterDeck(0) < .30f, $"rose {run.MaxRiseAfterDeck(0):F3}; {run.Describe(0)}");
    }

    public enum Entry { Back, Side, OffCentre }

    // A3 (P3): an arrival into the back, into the side or 0.5 m off centre in depth is not carried; A1's centred front arrival is the
    // control.
    [Theory]
    [InlineData(Entry.Back)]
    [InlineData(Entry.Side)]
    [InlineData(Entry.OffCentre)]
    public async Task WrongSideAndOffCentreEntriesAreNotCarried(Entry entry)
    {
        // The back arrival turns the scoop 180° about y and moves it 0.5 m along x, so its guide stands 0.1 m clear of the deck's end and the
        // speed is read before the ball meets it. The side arrival turns it 90° and moves it 0.3 m, so its post is not placed inside the deck.
        var (offset, yaw, depth) = entry switch
        {
            Entry.Back => (new Vector3(.5f, 0f, 0f), 180f, 0f),
            Entry.Side => (new Vector3(.3f, 0f, 0f), 90f, 0f),
            _ => (Vector3.Zero, 0f, .5f)
        };
        var run = await Run(offset, yaw, depth, new Ball(9, Cargo.Basketball, BasketballRadius, BasketballDrop, depth));
        Arrived(run, 5.5f, .2f);
        // Defect: carried as from the front (rise 0.44 over the scoop) → about 0.05; threshold half the floor.
        Assert.True(run.MaxRiseAfterDeck(0) < NotLifted, $"{entry}: rose {run.MaxRiseAfterDeck(0):F3}; {run.Describe(0)}");
    }

    // A3b (P3b): a front arrival within the scoop's alignment tolerance, ±0.03 m of the centre line in depth (card §2), is still perched.
    [Theory]
    [InlineData(-.03f)]
    [InlineData(.03f)]
    public async Task ASlightlyOffCentreArrivalIsStillPerched(float depth)
    {
        var run = await Run(Vector3.Zero, 0f, depth, new Ball(9, Cargo.Basketball, BasketballRadius, BasketballDrop, depth));
        Arrived(run, 5.5f, .2f);
        // Defect: the perch holds only a perfectly centred ball (an offset ball rides off a rail edge or wedges) → perched at rest.
        Assert.True(run.Perched(0), $"depth {depth}: {run.Describe(0)}");
    }

    // A3c (P3c): a front arrival 0.05 m off centre, beyond the ±0.03 m tolerance, is refused cleanly (card §2): it fails to crest the guide's
    // top and falls back out of the cup's front onto the deck, in front of the sweep, and the empty swing returns to its hang.
    [Theory]
    [InlineData(-.05f)]
    [InlineData(.05f)]
    public async Task BeyondTheAlignmentToleranceTheBallIsRefusedClearOfTheSweep(float depth)
    {
        var run = await Run(Vector3.Zero, 0f, depth, new Ball(9, Cargo.Basketball, BasketballRadius, BasketballDrop, depth));
        Arrived(run, 5.5f, .2f);
        var label = $"depth {depth}: {run.Describe(0)}";
        // The card's stated limit: a ball beyond the tolerance is not perched (a change that widens it updates the card and this row).
        Assert.False(run.Perched(0), label);
        // Defect: the refused ball left in the cup, against the lip or under the swing, blocking its return or the next entry → wholly in
        // front of the sweep's least x (expected 0.054 m in front, run log).
        Assert.True(run.InFrontOfSweep(0, BasketballRadius), label);
        // Defect: a jam that keeps the ball or the swing moving → the ball at rest, and the swing back in its hang band at rest.
        Assert.True(run.LastSecondSpeed(0) < AtRest, label);
        SwingSettled(run, $"depth {depth}");
        // Defect: a solver blow-up or a pass through a box → finite positions and no move between ticks of teleport size.
        Assert.True(run.Finite, label);
        Assert.True(run.MaxJump < Teleport, $"depth {depth}: largest jump between ticks {run.MaxJump:F3} m");
    }

    // A4 (P4, OD9): only the supported 0.34 m ball (A1, the boundary) is perched. A ball wider than the arms (0.79 m apart) is not carried; an
    // undersize ball is lifted and falls between the rails (0.58 m apart).
    [Fact]
    public async Task OnlyTheSupportedBallSizeIsPerched()
    {
        // Defect: an oversize ball carried like a fitting one (0.44 or more over the scoop) → it strikes the arms and is not lifted; threshold
        // half the floor.
        var oversize = await Front(new Ball(9, Cargo.TennisBall, .425f, TennisDrop));
        Arrived(oversize, 5.5f, .2f);
        Assert.True(oversize.MaxRiseAfterDeck(0) < NotLifted, $"oversize rose {oversize.MaxRiseAfterDeck(0):F3}; {oversize.Describe(0)}");
        // Defect: an undersize ball held on the rails like the supported one, or never lifted → lifted to the perch height, then falling
        // back below its entry through the perch's open middle, and ending clear of the swing.
        var undersize = await Front(new Ball(9, Cargo.TennisBall, .27f, TennisDrop));
        Arrived(undersize, 5.5f, .2f);
        Assert.True(undersize.LiftedThenFell(0), $"undersize: rose {undersize.MaxRiseAfterDeck(0):F3}; {undersize.Describe(0)}");
        Assert.True(undersize.Clear(0, .27f), $"undersize: {undersize.Describe(0)}");
    }

    // A5 (P5): two balls in quick succession stay physical: present under their identities at every tick (Observe), never jumping, finite;
    // the first is perched and the second, arriving while the scoop is busy, ends clear of the swing.
    [Fact]
    public async Task TwoBallsInQuickSuccessionStayPhysical()
    {
        // The trailing ball starts 1.5 m further up the 25° Ramp (1.5 sin 25° = 0.634 m higher). Both start from rest on one slope, so the
        // gap closes where the first reaches the gentler Ramps; at 0.75 m the trailing ball caught and pushed the first (run log).
        var run = await Front(new Ball(9, Cargo.Basketball, BasketballRadius, BasketballDrop),
            new Ball(10, Cargo.Basketball, BasketballRadius, BasketballDrop + .634f));
        Arrived(run, 5.5f, .2f);
        // Fixture: both reach the deck while the scoop is still busy with the first (its carry takes about 0.9 s), as card P5 intends.
        Assert.InRange((run.TrailingDeckTick - run.DeckTick) / (float)Hz, .1f, .6f);
        Assert.True(run.Finite);
        Assert.True(run.MaxJump < Teleport, $"largest jump between ticks {run.MaxJump:F3} m");
        Assert.True(run.Perched(0), run.Describe(0));
        // Defect: the trailing ball left in the sweep (jamming the cup) → beyond the swing's reach.
        Assert.True(run.Clear(1, BasketballRadius), $"trailing ball ends at {run.Final(1)}");
    }

    // A6 (P6, Physics Core §7 Island Energy): the ball and the swing are one set that no store, source or drive pays. The Basketball is
    // launched in free flight at the cup at 5.5 m/s with its rolling spin, so until it strikes the cup the swing on its hinge is the set's
    // only body in contact. Over the carry onto the perch the set never holds net energy above that pre-contact state, and no transient
    // excess could lift a body further than the envelope's bound. Defect excluded: net energy created above the pre-contact state; a gain at
    // the strike is caught directly, a later gain at the guide or perch only once it exceeds the about 10 J the carry has already lost (run
    // log). Whether a lift was paid is A1's slow control.
    [Fact]
    public void TheCarryCreatesNoEnergy()
    {
        var ballId = new GpuBodyId(9);
        var launch = Pivot + new Vector3(-.8f, DeckTop + BasketballRadius + .02f, 0f); // 0.02 m above deck height, clear of the lip
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(Scoop(Vector3.Zero, 0f),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(ballId.Value), launch.X, launch.Y, launch.Z, 0, 0, 0, 1)));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var world = new LawWorld(scene, PhysicsGpuAbi.Admission(scene, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1))), SimulationCadence.Hz120);
        world.SetVelocity(ballId, new(5.5f, 0f, 0f), new(0f, 0f, -5.5f / BasketballRadius));
        var swing = construction.Instances.Identities[new(1)].Hinges[0].Body;
        var declared = scene.Bodies.ToArray();
        var (ballBody, swingBody) = (declared.Single(b => b.Id == ballId), declared.Single(b => b.Id == swing));
        LawBody last = default;
        var samples = IslandEnergyEnvelope.Run(world, 8 * world.TicksPerSecond, get =>
        {
            var (b, s) = (get(ballId), get(swing));
            last = b;
            return (Energy(b, ballBody) + Energy(s, swingBody), 0, IslandEnergyEnvelope.Still(b, s));
        });
        // Fixture: the launch was carried onto the perch (a launch that missed it would test another path).
        Assert.True(last.Position.Y - Pivot.Y - (DeckTop + BasketballRadius) >= PerchFloor, $"launch ended at {last.Position - Pivot}");
        var total = ballBody.Mass.Value + swingBody.Mass.Value;
        IslandEnergyEnvelope.Assert(IslandEnergyEnvelope.Read(samples, RestingBodies, swingBody.Mass.Value, 1.0 / world.TicksPerSecond), total,
            "ball and swing over the 5.5 m/s carry");
    }

    /// <summary>The set's bodies in contact before the ball strikes: the swing, held by its hinge rows (run log, probe 2).</summary>
    private const int RestingBodies = 1;

    /// <summary>A body's mechanical energy (J): translational and rotational kinetic energy about its centre of mass, and its potential in
    /// its own gravity, from the committed lanes and the compiled mass, centre of mass and principal moments.</summary>
    private static double Energy(LawBody body, RigidBodyDeclaration declared)
    {
        double mass = declared.Mass.Value;
        var properties = declared.MassProperties;
        var frame = new Quaternion(properties.PrincipalFrame.X, properties.PrincipalFrame.Y, properties.PrincipalFrame.Z, properties.PrincipalFrame.W);
        var axes = body.Rotation * frame;
        var centre = body.Position + Vector3.Transform(
            new Vector3(properties.LocalCentreOfMass.X, properties.LocalCentreOfMass.Y, properties.LocalCentreOfMass.Z), body.Rotation);
        double energy = .5 * mass * ((double)body.Velocity.X * body.Velocity.X + (double)body.Velocity.Y * body.Velocity.Y +
            (double)body.Velocity.Z * body.Velocity.Z);
        (Vector3 Axis, double Moment)[] principal =
            [(Vector3.UnitX, properties.X.Moment), (Vector3.UnitY, properties.Y.Moment), (Vector3.UnitZ, properties.Z.Moment)];
        foreach (var (axis, moment) in principal)
        {
            double turn = Vector3.Dot(body.Angular, Vector3.Transform(axis, axes));
            energy += .5 * moment * turn * turn;
        }
        var gravity = declared.Gravity;
        return energy - mass * ((double)gravity.X * centre.X + (double)gravity.Y * centre.Y + (double)gravity.Z * centre.Z);
    }

    // A7 (P8): Reset restores the authored poses and a second Run perches the ball again; save and load keep the scoop; a save that gives
    // the parameterless scoop a parameter is refused.
    [Fact]
    public async Task ResetAndReloadRestoreTheScoop()
    {
        var ball = new Ball(9, Cargo.Basketball, BasketballRadius, BasketballDrop);
        var construction = Construction(Vector3.Zero, 0f, 0f, ball);
        var swing = construction.Instances.Identities[new(1)].Hinges[0].Body;
        await using var world = await WorkshopIntegrationHarness.Running(construction);
        Assert.True((await Observe(world, construction, 0f, [ball])).Perched(0));

        await world.Reset();
        Assert.True(world.Committed.Bodies.TryGet(new GpuBodyId(ball.Id), out var resetBall));
        Assert.True(world.Committed.Bodies.TryGet(swing, out var resetSwing));
        // Defect: Reset keeps the run's end (the ball on the perch, metres from its start) → the authored start; 1 mm is far below that gap.
        Assert.True((Centre(resetBall) - Start(ball)).Length() < .001f, $"ball at {Centre(resetBall)} after Reset, authored {Start(ball)}");
        // Authored hinge angle 0; defect: the settled hang (about −3°) kept → 0.
        Assert.True(MathF.Abs(SwingDegrees(resetSwing, 0f)) < .1f, $"swing at {SwingDegrees(resetSwing, 0f):F3}° after Reset");

        await world.Run();
        Assert.True((await Observe(world, construction, 0f, [ball])).Perched(0));

        var saved = new WorkshopSavedConstruction(construction, new(16));
        var bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved);
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
            SaveFixture.Elements, bytes);
        Assert.Equal(construction.Instances, loaded.Construction.Instances);

        var forged = new WorkshopGenericInstance(new("passive_impact_scoop"), new(1), default, default, CanonicalRotation.Identity)
        {
            Parameters = new(new Dictionary<ParameterId, float> { [new("length")] = 1f })
        };
        var malformed = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(forged));
        SaveFixture.Refused(WorkshopSaveRejection.OutOfRange, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands,
            RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, SaveFixture.Forged(malformed, 10)));
    }

    // A8: the empty swing hangs with its centre of mass (card §2: 0.0428, −0.8281 m from the pivot) under the pivot, at −2.96°, held at
    // rest anywhere within the friction band ±asin(0.05 N·m ÷ (0.2 kg × 9.81 × 0.829 m)) = ±1.76°, the hinge friction torque and swing
    // mass of card §2. Defect: a centre of mass at the pivot or on its axis stays at the authored 0°.
    [Fact]
    public async Task AnEmptySwingHangsWithItsCentreOfMassUnderThePivot()
    {
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(Scoop(Vector3.Zero, 0f)));
        var swing = construction.Instances.Identities[new(1)].Hinges[0].Body;
        await using var world = await WorkshopIntegrationHarness.Running(construction);
        var spins = new List<float>();
        PhysicsBodyRead read = default;
        for (var tick = 0; tick < 2 * Hz; tick++)
        {
            await world.Advance(1);
            Assert.True(world.Committed.Bodies.TryGet(swing, out read));
            spins.Add(Spin(read));
        }
        Assert.InRange(SwingDegrees(read, 0f), HangLow, HangHigh);
        // At rest at the sample (the §5.3 sleep threshold; a swing still rocking by 1° peaks at 0.056 rad/s).
        Assert.True(spins.TakeLast(Hz / 2).Max() < IslandEnergyEnvelope.StillSpin, $"swing still turning at {spins.TakeLast(Hz / 2).Max():F4} rad/s");
    }

    // A9 (ruling 1): a ball arriving too slowly to be carried leaves the swing's sweep, and the empty swing returns to its hang at rest.
    [Theory]
    [InlineData(.09f, .8f)]
    [InlineData(.37f, 2f)]
    [InlineData(.82f, 3f)]
    public async Task AStalledBallLeavesTheSweepAndTheSwingReturnsToItsHang(float drop, float speed)
    {
        var run = await Front(new Ball(9, Cargo.Basketball, BasketballRadius, drop));
        Arrived(run, speed, .3f);
        // Defect: the stalled ball left under the swing, which then rests on it, held open (C2, over its base slab) → the ball beyond the
        // swing's reach plus its radius, and the swing in its hang band, at rest.
        Assert.True(run.Clear(0, BasketballRadius), $"{speed} m/s: {run.Describe(0)}");
        SwingSettled(run, $"{speed} m/s");
    }

    // A10: the hinge's stops bound the swing. A 5.5 m/s carry drives it to its 80° stop, and the empty swing falling back meets its −5° stop.
    [Fact]
    public async Task TheHingeStopsBoundTheSwing()
    {
        var run = await Front(new Ball(9, Cargo.Basketball, BasketballRadius, BasketballDrop));
        Arrived(run, 5.5f, .2f);
        // Defect: a stop removed (the swing runs on past it) or moved by a degree or more. 0.5° allows the soft stop's overshoot.
        Assert.InRange(run.SwingDegrees.Max(), 79.5f, 80.5f);
        Assert.InRange(run.SwingDegrees.Min(), -5.5f, -4.5f);
    }
}
