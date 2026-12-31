using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-097 Pool cue on the production Run, one test per row of its spec (docs/planning/elements/EL-097-pool-cue.md §5).</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class PoolCueTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Cue = 1, Power = 2, Command = 3, Back = 4, Ball = 5, Stop = 6;
    private const float Tip = .8f, Stroke = .6f;
    private static readonly WorkshopConnection Supplied = Feed(Power, Cue), Struck = Feed(Command, Cue, input: "StrikeIn"), Drawn = Feed(Back, Cue, input: "ReturnIn");

    private static WorkshopGenericInstance Placed(float speed = 3) => Part("pool_cue", Cue, new(0, Bench, 0), null, ("speed", speed));
    private static WorkshopGenericInstance Supply(ulong id, bool on = true) => Part("battery", id, new(-5, id, 3), null, ("enabled", on ? 1f : 0f));
    /// <summary>A ball on the bench whose near side is a given distance ahead of the tip.</summary>
    private static WorkshopGenericInstance Ahead(string ball, float radius, float gap = .3f, float across = 0) => Part(ball, Ball, new(Tip + gap + radius, Bench + radius, across));
    private static float Travel(Machine machine) => machine.At(Cue, 1).X;

    /// <summary>How far a ball has gone and the fastest it went, three seconds after the cue is told to strike.</summary>
    private async Task<(float Gone, float Fastest)> Shot(float speed, string ball, float radius, float gap = .3f, float across = 0)
    {
        await using var machine = await Start([Placed(speed), Supply(Power), Supply(Command), Ahead(ball, radius, gap, across)], Supplied, Struck);
        var (start, fastest) = (machine.At(Ball), 0f);
        await machine.Advance(3 * Hz, () => fastest = MathF.Max(fastest, machine.Velocity(Ball).Length()));
        output.WriteLine($"{ball} at {speed}: {fastest:F2} m/s, now {machine.At(Ball)}, paid {machine.Paid(Power):F2} J");
        Assert.True(Travel(machine) > Stroke - .02f, $"the cue stopped at {Travel(machine)}");
        return (Vector3.Distance(machine.At(Ball), start), fastest);
    }

    // A1, A3. With Power in and Strike the cue drives a Pool ball away at well over a metre a second, and two metres on. With either one
    // missing, or with both commands given, neither the cue nor the ball moves.
    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    public async Task ItStrikesTheBallOnCommand(bool power, bool strike, bool back, bool shoots)
    {
        await using var machine = await Start([Placed(), Supply(Power, power), Supply(Command, strike), Supply(Back, back), Ahead("pool_ball", .2f)], Supplied, Struck, Drawn);
        var (start, fastest) = (machine.At(Ball), 0f);
        await machine.Advance(3 * Hz, () => fastest = MathF.Max(fastest, machine.Velocity(Ball).X));
        output.WriteLine($"{fastest:F2} m/s");
        if (shoots)
        {
            Assert.InRange(fastest, 1.5f, 1.7f * 3f); // no more than an elastic hit by a cue of any weight at 3 m/s would give, 1 + 0.7 times it
            Assert.True(machine.At(Ball).X > start.X + 2f, $"the ball reached {machine.At(Ball)}");
            Assert.InRange(MathF.Abs(machine.At(Ball).Z), 0f, .1f); // straight ahead
        }
        else
        {
            Assert.InRange(Travel(machine), -.005f, .005f);
            Assert.InRange(Vector3.Distance(machine.At(Ball), start), 0f, .01f);
        }
    }

    // A2. It hits only what stands before its tip: a ball 0.35 m to the side stays, one 0.15 m to the side is struck away sideways.
    [Fact]
    public async Task ABallBesideTheTipIsMissed()
    {
        Assert.InRange((await Shot(3, "pool_ball", .2f, across: .35f)).Gone, 0f, .01f);
        Assert.True((await Shot(3, "pool_ball", .2f, across: .15f)).Gone > .1f);
    }

    // A5. The speed setting changes the hit: the fastest sends a Pool ball off at least twice as fast as the slowest.
    [Fact]
    public async Task AFasterCueHitsHarder()
    {
        var (slow, fast) = ((await Shot(1, "pool_ball", .2f)).Fastest, (await Shot(4, "pool_ball", .2f)).Fastest);
        Assert.True(fast > 2 * slow, $"{fast} m/s against {slow} m/s");
    }

    // A6. Heavy balls go too, on one Battery, from the slowest setting to the fastest, also when they stand against the tip from the start
    // (failure: a cue whose push falls away against a ball that holds it).
    [Theory]
    [InlineData("bowling", .28f, 1f, .3f)]
    [InlineData("cannonball", .32f, 1f, .3f)]
    [InlineData("cannonball", .32f, 4f, .3f)]
    [InlineData("cannonball", .32f, 1f, .01f)]
    [InlineData("cannonball", .32f, 4f, .01f)]
    public async Task HeavyBallsGoToo(string ball, float radius, float speed, float gap) => Assert.True((await Shot(speed, ball, radius, gap)).Gone > .5f);

    // A7. A Wall in the way stops the cue at its face, with the lamp on; drawn back, it returns home.
    [Fact]
    public async Task AWallStopsTheCueAndItDrawsBack()
    {
        await using var machine = await Start([Placed(4), Supply(Power), Supply(Command), Supply(Back, false), Part("wall", Stop, new(Tip + .3f + .125f, Bench + 1, 0), Turn(Vector3.UnitY, 90))],
            Supplied, Struck, Drawn);
        await machine.Advance(2 * Hz, () => Assert.True(Travel(machine) < .32f, $"the tip is {Travel(machine) - .3f} m inside the wall"));
        Assert.InRange(Travel(machine), .28f, .32f);
        Assert.Equal(PrismaticDrivePhase.Blocked, machine.Phase(Cue));
        Assert.True(machine.Lit(Cue, "Visual/Lamp"));
        await machine.Enable(Command, false);
        await machine.Enable(Back, true);
        Assert.True(await machine.Until(2 * Hz, () => Travel(machine) < .01f), $"the cue stands at {Travel(machine)}");
    }

    // A4. The Battery pays for the shot and for nothing more: at most the motor's 120 W while it moves (18 J a stroke at 30 N over 0.6 m), and
    // nothing once the cue stands out.
    [Fact]
    public async Task AShotCostsOneStroke()
    {
        await using var machine = await Start([Placed(), Supply(Power), Supply(Command), Ahead("pool_ball", .2f)], Supplied, Struck);
        Assert.True(await machine.Until(2 * Hz, () => Travel(machine) > Stroke - .01f));
        await machine.Advance(Hz / 2);
        var paid = machine.Paid(Power);
        output.WriteLine($"{paid:F2} J");
        Assert.InRange(paid, 1f, 18f);
        await machine.Advance(2 * Hz);
        Assert.InRange(machine.Paid(Power), paid, paid + .5f);
    }

    // A8, A9. A strike speed outside its range is refused, and so is a signal at Strike.
    [Fact]
    public void WrongConnectionsAndSettingsAreRefused()
    {
        RefusesValue("pool_cue", "speed", .9f);
        RefusesValue("pool_cue", "speed", 4.1f);
        RefusesConnection([Placed(), Part("switch", Stop, new(-4, 3, 0))], Signal(Stop, Cue, input: "StrikeIn"));
    }

    // A10. Reset draws the cue back and puts the ball in front of it; the saved machine shoots again.
    [Fact]
    public async Task ResetAndASaveRepeatTheShot()
    {
        var authored = Scene([Placed(2), Supply(Power), Supply(Command), Ahead("pool_ball", .2f)], Supplied, Struck);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        var start = machine.At(Ball);
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(3 * Hz, () => machine.At(Ball).X > start.X + 1f), $"run {run}: the ball is at {machine.At(Ball)}");
            await machine.Run.Reset();
            Assert.InRange(Travel(machine), -.001f, .001f);
            Assert.InRange(Vector3.Distance(machine.At(Ball), start), 0f, .001f);
            await machine.Run.Run();
        }
    }

    [Fact]
    public void ItsSliderIsTheAuthoredOne() => AssertSlider("pool_cue", 0f, .6f, 0f, 0f, new(0, .2f, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f));

    [Fact]
    public void TheMarkingsArePrinted() => AssertPrinted(godot, "pool_cue", ("Visual/Lamp", new(0, 0, .19f), Vector3.UnitZ));
}
