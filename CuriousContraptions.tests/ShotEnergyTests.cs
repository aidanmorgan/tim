using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>What a chamber's shot gives and what its store pays (Multi-Domain §1, release work; Physics Core §5.6 item 5). A shot gives
/// the difference between the tick with it and the same tick without it, gravity included, since every other motion is in both. The
/// payload is a 1 kg box of 0.25 m and the target 12 m/s, so a free payload takes 72 J from rest.</summary>
public sealed class ShotEnergyTests(ITestOutputHelper output)
{
    private const float Target = 12f, Mass = 1f, HalfSide = .125f, FullShot = .5f * Mass * Target * Target;

    /// <summary>The energy tolerance, 2 %: the motion it hides is under 1 % of a speed.</summary>
    private const float Share = .02f;

    private static readonly LawMaterial Smooth = new(0f, 0f, 0f, 0f);

    private sealed record Rig(LawScene Scene, GpuBodyId Frame, FiniteWorkActuatorId[] Shots, (GpuBodyId Id, float Mass)[] Bodies, float Gravity);

    private sealed record Outcome(float Gained, float[] Paid, LawState End, Rig Rig, bool Asleep);

    /// <summary>Runs <paramref name="build"/>'s scene for <paramref name="ticks"/> ticks, every launcher asked for its shot at tick
    /// <paramref name="at"/>, and again without the shots.</summary>
    private Outcome Shoot(Func<Rig> build, int at = 1, int ticks = 1)
    {
        var rig = build();
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0f),
            new(new(1), rig.Frame, new(1), new(0, 0f), new(0f), ActivationCauseKind.Physical));
        var asleep = false;
        var with = rig.Scene.Admit().Step(ticks, observe: (tick, state) => asleep |= tick == at - 1 && state.Asleep(rig.Bodies[0].Id),
            edit: (tick, _, inputs) => tick != at ? inputs : inputs with
            {
                PhysicalRequests = [.. rig.Shots.Select(shot => new PhysicalRequestInput(PhysicalRequestTarget.ForActuator(shot),
                    PhysicalRequestOperation.Release, occurrence))]
            });
        Assert.All(PhysicsGpuAbi.ReadFiniteWorkActuators(with.World), shot => Assert.Equal(FiniteWorkRequestResult.Fired, shot.LastResult));
        var gained = Energy(rig, with) - Energy(rig, build().Scene.Admit().Step(ticks));
        float[] paid = [.. PhysicsGpuAbi.ReadEnergyStores(with.World).Select(store => store.Released.Value)];
        output.WriteLine($"gained {gained} J, paid {string.Join(" + ", paid)} J, payload {with[rig.Bodies[0].Id].Velocity}, turning {with[rig.Bodies[0].Id].Angular}");
        return new(gained, paid, with, rig, asleep);
    }

    private static float Energy(Rig rig, LawState state) => rig.Bodies.Sum(body => body.Mass *
        (.5f * (float)(state[body.Id].Speed * state[body.Id].Speed) + rig.Gravity * state[body.Id].Position.Y));

    private static FiniteWorkActuatorId Launcher(LawScene scene, GpuBodyId frame, GpuBodyId payload, float store, float degrees = 0f) =>
        scene.FiniteWork(frame, payload, store, store, regionHalfExtents: new(.3f), minimumWidth: .2f, maximumWidth: .4f,
            maximumRelativeSpeed: 8f, targetSpeed: Target, regionRotation: Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -degrees * MathF.PI / 180f));

    // The payload hangs on a taut rope whose other end comes towards it (or rests), so the shot closes the rope. No gravity, no friction,
    // nothing is lost: the bodies gain what the store pays (2 %; failure: a shot too cheap by the rope's part, which paid 57 J for 85 J
    // with 20 kg at 4 m/s), and a store that cannot pay for the whole shot pays no more than it holds. The control, a rope with 50 mm of
    // slack, which stays slack through the tick, costs the store the free payload's 72 J.
    [Theory]
    [InlineData(200f, 1f, 0f, 0f)]
    [InlineData(200f, 20f, 0f, 0f)]
    [InlineData(200f, 1f, 4f, 0f)]
    [InlineData(200f, 20f, 1f, 0f)]
    [InlineData(200f, 20f, 4f, 0f)]
    [InlineData(114f, 1f, 1f, 0f)]
    [InlineData(114f, 20f, 4f, 0f)]
    [InlineData(5f, 20f, 4f, 0f)]
    [InlineData(200f, 20f, 4f, .05f)]
    [InlineData(114f, 4f, 1f, 0f)]
    [InlineData(114f, 4f, 4f, 0f)]
    [InlineData(114f, 20f, 4f, 0f, .5f)]
    [InlineData(114f, 20f, 4f, 0f, 4f)]
    public void AShotPaysForAllItGivesThroughARopeItPullsTaut(float store, float other, float coming, float slack, float mass = Mass)
    {
        var shot = Shoot(() =>
        {
            var scene = new LawScene(false);
            var frame = scene.StaticBox(new(0f, 3f, 0f), new(.1f), material: Smooth, colliderOffset: new(0f, -2f, 0f));
            var payload = scene.Box(new(0f, 3f, 0f), new(HalfSide), mass, Smooth, gravity: 0f);
            var launcher = Launcher(scene, frame, payload, store);
            var end = scene.Sphere(new(2f, -1f, 0f), .1f, other, Smooth, new(0f, coming, 0f), default, 0f, 0f);
            scene.Tensile(payload, end, new Vector3(2f, -4f, 0f).Length() + slack);
            return new(scene, frame, [launcher], [(payload, mass), (end, other)], 0f);
        });
        Assert.InRange(shot.Paid[0], 0f, store);
        Assert.Equal(shot.Paid[0], shot.Gained, Share * shot.Paid[0]);
        if (slack > 0f) Assert.Equal(FullShot, shot.Paid[0], Share * FullShot);
        Assert.True(shot.End[shot.Rig.Bodies[0].Id].Velocity.Y > 1f, "the payload is launched");
    }

    /// <summary>A payload that rests with its weight on its launcher's floor, shot <paramref name="degrees"/> away from straight up.</summary>
    private static Rig OnItsFloor(float friction, float degrees, float store, bool ball = false)
    {
        var scene = new LawScene(false);
        var material = new LawMaterial(0f, 0f, friction, 0f);
        // A 1 mm seated overlap selects the closed contact row.
        var frame = scene.StaticBox(new(0f, 3f, 0f), new(3f, .1f, 3f), material: material, colliderOffset: new(0f, -.224f, 0f));
        var payload = ball ? scene.Sphere(new(0f, 3f, 0f), HalfSide, Mass, material, default, default, 0f, LawScene.Gravity)
            : scene.Box(new(0f, 3f, 0f), new(HalfSide), Mass, material);
        return new(scene, frame, [Launcher(scene, frame, payload, store, degrees)], [(payload, Mass)], -LawScene.Gravity);
    }

    // The floor carries the payload's weight before the shot, and carries it in the tick without the shot too, so the store pays for
    // neither weight nor support: straight up 72 J. Shot down at 45° into a smooth floor the payload slides √2 times as fast as its row,
    // so the 12 m/s target needs 144 J and the store gives its whole 114 J (failure: a store charged for the floor's support, or a push
    // sized for a free payload, which spends 57 J and keeps the rest).
    [Theory]
    [InlineData(0f, FullShot)]
    [InlineData(90f, FullShot)]
    [InlineData(135f, 114f)]
    public void AShotFromARestingContactPaysForTheMotionItGivesAlone(float degrees, float expected)
    {
        var shot = Shoot(() => OnItsFloor(0f, degrees, 114f));
        Assert.Equal(expected, shot.Paid[0], Share * expected);
        Assert.Equal(shot.Paid[0], shot.Gained, Share * expected);
    }

    // Shot down into a rough floor the payload is gripped: slower than on the smooth floor; the store pays more than the payload keeps,
    // never less (failure: a shot that slides through the floor's grip, as fast as on the smooth floor; friction's loss paid back to the
    // store). Grip of .5 that sliding uses in full takes half of an equal push, and equal energy then gives √½ = .71 of the speed; .9 lies
    // between that and no grip. It is as wide as high and a grip of .5 is under 1, so it need not tip.
    [Fact]
    public void AShotPressedOnARoughFloorIsGrippedAndTheStoreStillPaysForThePush()
    {
        var smooth = Shoot(() => OnItsFloor(0f, 135f, 114f));
        var rough = Shoot(() => OnItsFloor(.5f, 135f, 114f));
        var payload = rough.Rig.Bodies[0].Id;
        Assert.True(rough.End[payload].Velocity.X < .9f * smooth.End[payload].Velocity.X);
        Assert.InRange(rough.Gained, 0f, rough.Paid[0]);
    }

    // A ball of the box's width in the same shot rolls away (failure: a shot that the floor slows without turning the ball, 0). To roll,
    // a ball needs a grip of 2/7 of an equal push; .5 is more, so its rim turns as fast as it moves, clockwise as it goes along +X. On
    // the smooth floor nothing turns it. .5 of its speed lies between the two.
    [Fact]
    public void ABallShotAlongARoughFloorRolls()
    {
        var smooth = Shoot(() => OnItsFloor(0f, 135f, 114f, ball: true));
        var rough = Shoot(() => OnItsFloor(.5f, 135f, 114f, ball: true));
        static float Rim(Outcome shot) => -shot.End[shot.Rig.Bodies[0].Id].Angular.Z * HalfSide;
        var speed = rough.End[rough.Rig.Bodies[0].Id].Velocity.X;
        Assert.True(speed > 1f, "the ball is launched along the floor");
        Assert.True(Rim(rough) - Rim(smooth) > .5f * speed);
    }

    // Two payloads on one taut rope, the left one shot away from the right one and the right one shot up in the same substep: at rest the
    // two stores together pay what the bodies gain and neither more than it holds (2 %; failure: one difference charged twice, or the
    // small store overdrawn). When both payloads first move against the left shot, braking them earns the store nothing: it pays more
    // than the bodies gain, never less.
    [Theory]
    [InlineData(114f, 114f, 0f)]
    [InlineData(114f, 20f, 0f)]
    [InlineData(114f, 2f, 0f)]
    [InlineData(114f, 114f, 4f)]
    [InlineData(114f, 20f, 4f)]
    public void TwoShotsInOneGroupPayTogetherForWhatTheyGive(float left, float right, float closing)
    {
        var shot = Shoot(() =>
        {
            var scene = new LawScene(false);
            (GpuBodyId Payload, GpuBodyId Frame, FiniteWorkActuatorId Shot) Side(float side, float store, float degrees)
            {
                var frame = scene.StaticBox(new(side, 3f, 0f), new(.1f), material: Smooth, colliderOffset: new(0f, -2f, 0f));
                var payload = scene.Box(new(side, 3f, 0f), new(HalfSide), Mass, Smooth, velocity: new(-side * closing, 0f, 0f), gravity: 0f);
                return (payload, frame, Launcher(scene, frame, payload, store, degrees));
            }
            var (a, frame, outward) = Side(-1f, left, -90f);
            var (b, _, up) = Side(1f, right, 0f);
            scene.Tensile(a, b, 2f);
            return new(scene, frame, [outward, up], [(a, Mass), (b, Mass)], 0f);
        });
        var paid = shot.Paid.Sum();
        Assert.InRange(shot.Paid[0], .1f * left, left);
        Assert.InRange(shot.Paid[1], .9f * MathF.Min(right, FullShot), right);
        if (closing == 0f) Assert.Equal(paid, shot.Gained, Share * paid);
        else Assert.InRange(shot.Gained, 0f, paid);
    }

    // Payloads in line on taut ropes, all shot the same way, the one with the strong store ahead. Whatever the others' stores hold, the
    // bodies gain what the stores pay (2 %; failure: 68 J gained for 63 J paid), no store pays more than it holds, and the payload in
    // front keeps at least 90 % of its speed with its own shot alone (failure: a weak helper that holds a strong push back as a kick
    // scaled whole to the weaker store's means is held, to about 73 %). Which of the two others holds more changes nothing (1 %).
    [Theory]
    [InlineData(.01f, 0f)]
    [InlineData(1f, 0f)]
    [InlineData(20f, 0f)]
    [InlineData(45f, 0f)]
    [InlineData(114f, 0f)]
    [InlineData(1f, 5f)]
    public void AStrongShotKeepsItsSpeedBesideAWeakOneOnItsRope(float second, float third)
    {
        var bodies = third > 0f ? 3 : 2;
        Outcome Line(params float[] stores) => Shoot(() =>
        {
            var scene = new LawScene(false);
            var (payloads, shots) = (new List<GpuBodyId>(), new List<FiniteWorkActuatorId>());
            GpuBodyId frame = default;
            for (var i = 0; i < bodies; i++)
            {
                var at = new Vector3(2f - 2f * i, 3f, 0f);
                frame = scene.StaticBox(at, new(.1f), material: Smooth, colliderOffset: new(0f, -2f, 0f));
                payloads.Add(scene.Box(at, new(HalfSide), Mass, Smooth, gravity: 0f));
                if (i < stores.Length) shots.Add(Launcher(scene, frame, payloads[i], stores[i], 90f));
                if (i > 0) scene.Tensile(payloads[i - 1], payloads[i], 2f);
            }
            return new(scene, frame, [.. shots], [.. payloads.Select(payload => (payload, Mass))], 0f);
        });
        float Front(Outcome shot) => shot.End[shot.Rig.Bodies[0].Id].Velocity.X;
        float[] held = third > 0f ? [114f, second, third] : [114f, second];
        var shot = Line(held);
        Assert.All(held.Zip(shot.Paid), store => Assert.InRange(store.Second, 0f, store.First));
        Assert.Equal(shot.Paid.Sum(), shot.Gained, Share * shot.Paid.Sum());
        Assert.True(Front(shot) >= .9f * Front(Line(114f)));
        if (third > 0f) Assert.Equal(Front(shot), Front(Line(114f, third, second)), .01f * Front(shot));
    }

    // A payload that fell asleep in its chamber is woken by its shot and leaves as fast as one shot at once (1 %; failure: a loaded
    // launcher that waited gives a dead shot, or pays for one).
    [Fact]
    public void AShotWakesASleepingPayload()
    {
        var atOnce = Shoot(() => OnItsFloor(.5f, 0f, 114f));
        var waited = Shoot(() => OnItsFloor(.5f, 0f, 114f), at: 240, ticks: 240);
        Assert.True(waited.Asleep, "the payload slept before the shot");
        var speed = atOnce.End[atOnce.Rig.Bodies[0].Id].Velocity.Y;
        Assert.Equal(speed, waited.End[waited.Rig.Bodies[0].Id].Velocity.Y, .01f * speed);
        Assert.Equal(FullShot, waited.Paid[0], Share * FullShot);
    }

    // A still 1 kg box stands 5 mm beyond the way the launcher must find clear. The payload strikes it a few ticks after the shot: the two
    // share the shot's momentum and part or go on together, and the blow gives no energy (failure: a shot that passes through or stops
    // dead at what stands at its muzzle).
    [Fact]
    public void AShotStrikesWhatStandsJustPastItsMuzzle()
    {
        var shot = Shoot(() =>
        {
            var scene = new LawScene(false);
            var frame = scene.StaticBox(new(0f, 3f, 0f), new(.1f), material: Smooth, colliderOffset: new(0f, -2f, 0f));
            var payload = scene.Box(new(0f, 3f, 0f), new(HalfSide), Mass, Smooth, gravity: 0f);
            // The payload's rear must clear the region's face by the 20 mm exit padding: its front then stands .3 + .02 + .25 m up.
            var target = scene.Box(new(0f, 3f + .575f + HalfSide, 0f), new(HalfSide), Mass, Smooth, gravity: 0f);
            return new(scene, frame, [Launcher(scene, frame, payload, 114f)], [(payload, Mass), (target, Mass)], 0f);
        }, ticks: 12);
        LawBody payload = shot.End[shot.Rig.Bodies[0].Id], struck = shot.End[shot.Rig.Bodies[1].Id];
        Assert.Equal(Target, payload.Velocity.Y + struck.Velocity.Y, Share * Target);
        Assert.True(struck.Velocity.Y > .4f * Target && struck.Position.Y > payload.Position.Y + 2f * HalfSide - .01f);
        Assert.InRange(shot.Gained, 0f, shot.Paid[0]);
    }
}
