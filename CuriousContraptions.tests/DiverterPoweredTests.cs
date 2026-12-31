using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-163 Powered diverter on the production Run, one test per row of its spec (docs/planning/elements/EL-163-powered-ball-diverter.md §5).</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class DiverterPoweredTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Tray = 1, Power = 2, Blue = 3, Gold = 4, First = 5, Second = 6, Third = 7, Near = 8, Fourth = 9, Gate = 10, Opener = 11;
    private const float End = 28.5f, Same = 1f; // the blade's two end angles, and angles that read as the same (degrees)
    private static readonly Quaternion Tilt = Turn(Vector3.UnitZ, -8);
    private static readonly WorkshopConnection Supplied = Feed(Power, Tray), ToBlue = Feed(Blue, Tray, input: "SelectBlueIn"), ToGold = Feed(Gold, Tray, input: "SelectGoldIn");

    private static WorkshopGenericInstance Placed => Part("diverter_powered", Tray, new(0, 2, 0));
    private static WorkshopGenericInstance Supply(ulong id, bool on) => Part("battery", id, new(-6, 1 + id, 6), null, ("enabled", on ? 1f : 0f));
    private static WorkshopGenericInstance[] Supplies(bool power, bool blue, bool gold) => [Supply(Power, power), Supply(Blue, blue), Supply(Gold, gold)];

    /// <summary>A place on the tray: along it, above its floor, and across it towards the gold lane.</summary>
    private static Vector3 On(float along, float above, float across) => new Vector3(0, 2, 0) + Vector3.Transform(new(along, above, across), Tilt);

    /// <summary>The blade's angle from the middle (degrees): -28.5 while it closes the blue lane, 28.5 while it closes the gold one.</summary>
    private static float Angle(Machine machine)
    {
        var tip = Vector3.Transform(-Vector3.UnitX, Quaternion.Inverse(Tilt) * machine.Facing(Tray, 2));
        return MathF.Atan2(tip.Z, -tip.X) * 180f / MathF.PI;
    }

    /// <summary>Follows a ball down the tray; positive when it leaves by the gold lane and negative by the blue one.</summary>
    private static async Task<int> Lane(Machine machine, ulong ball)
    {
        Assert.True(await machine.Until(12 * Hz, () => machine.At(ball).X > 1.1f), $"ball {ball} is still at {machine.At(ball)}, the blade at {Angle(machine)}");
        return MathF.Sign(machine.At(ball).Z);
    }

    // A1, A2. Power at Blue lane, together with Power in, turns the next ball into the blue lane; the smallest and the largest ball obey it
    // too. With either one missing, or with both lanes asked for, the blade stays and the ball takes the gold lane.
    [Theory]
    [InlineData("ball", .34f, true, true, false, -1)]
    [InlineData("tennis", .4f, true, true, false, -1)] // the largest that the part's description promises
    [InlineData("pool_ball", .2f, true, true, false, -1)]
    [InlineData("ball", .34f, true, false, true, 1)]
    [InlineData("ball", .34f, true, false, false, 1)]
    [InlineData("ball", .34f, false, true, false, 1)]
    [InlineData("ball", .34f, true, true, true, 1)]
    public async Task PowerAtALaneSendsTheNextBallThere(string ball, float radius, bool power, bool blue, bool gold, int lane)
    {
        var end = On(-2.05f, .08f, 0);
        (string, float)[] set = ball == "tennis" ? [("radius", radius), ("mass", 6f)] : [];
        await using var machine = await Start([Placed, .. Supplies(power, blue, gold), Slope(Near, end, 5, 3), Part(ball, First, OnSlope(end, 5, 1.5f, radius), null, set)],
            Supplied, ToBlue, ToGold);
        Assert.Equal(lane, await Lane(machine, First));
        Assert.InRange(Angle(machine), -End * lane - Same, -End * lane + Same);
    }

    // A3. The swing takes time: a quarter of a second after the command the blade has not reached the middle. A ball already past the blade
    // keeps its lane.
    [Fact]
    public async Task ABallPastTheBladeKeepsItsLane()
    {
        await using var machine = await Start([Placed, .. Supplies(true, false, false), Part("ball", First, On(-1.4f, .35f, 0))], Supplied, ToBlue);
        Assert.True(await machine.Until(4 * Hz, () => machine.At(First).X > .2f), $"the first ball stayed at {machine.At(First)}");
        await machine.Enable(Blue, true);
        await machine.Advance(Hz / 4);
        Assert.InRange(Angle(machine), -End, -1f);
        Assert.Equal(1, await Lane(machine, First));
        Assert.True(await machine.Until(2 * Hz, () => Angle(machine) > End - Same), $"the blade stopped at {Angle(machine)}");
    }

    // A4. Four Cannonballs dammed in the gold lane stand in the blade's way. It stops against them and does
    // not go through them. When the lane opens it finishes its swing. Sent back instead, it returns.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFullLaneStopsTheBladeUntilItClears(bool opened)
    {
        await using var machine = await Start([Placed, .. Supplies(true, false, false), Part("powered_gate", Gate, On(1.75f, .32f, .6f)), Supply(Opener, false),
            Part("cannonball", First, On(.9f, .33f, .56f)), Part("cannonball", Second, On(.2f, .33f, .6f)), Part("cannonball", Third, On(-.46f, .33f, .4f)), Part("cannonball", Fourth, On(-1.12f, .33f, .1f))],
            Supplied, ToBlue, ToGold, Feed(Opener, Gate));
        await machine.Advance(2 * Hz);
        await machine.Enable(Blue, true);
        await machine.Advance(4 * Hz);
        var stopped = Angle(machine);
        output.WriteLine($"stopped at {stopped:F1}, balls {machine.At(First)} {machine.At(Second)} {machine.At(Third)}");
        Assert.InRange(stopped, -End + Same, End - Same);
        Assert.All(new[] { First, Second, Third }, ball => Assert.True(machine.At(ball).Z > 0, $"ball {ball} went through to {machine.At(ball)}"));
        if (opened) await machine.Enable(Opener, true);
        else { await machine.Enable(Blue, false); await machine.Enable(Gold, true); }
        var end = opened ? End : -End;
        Assert.True(await machine.Until(5 * Hz, () => MathF.Abs(Angle(machine) - end) < Same), $"the blade stands at {Angle(machine)}");
    }

    // A5. When Power in goes part way the blade stops where it is and holds; when the power is back it finishes.
    [Fact]
    public async Task ACutPartWayHoldsTheBlade()
    {
        await using var machine = await Start([Placed, .. Supplies(true, true, false)], Supplied, ToBlue);
        Assert.True(await machine.Until(2 * Hz, () => Angle(machine) > -10));
        await machine.Enable(Power, false);
        await machine.Advance(Hz / 4);
        var held = Angle(machine);
        await machine.Advance(3 * Hz);
        Assert.InRange(Angle(machine), held - Same, held + Same);
        Assert.InRange(held, -10f, 10f);
        await machine.Enable(Power, true);
        Assert.True(await machine.Until(2 * Hz, () => Angle(machine) > End - Same), $"the blade stands at {Angle(machine)}");
    }

    // A5c. The blade is cut part way, and four balls of three sizes come down and settle against it, side by side across the inlet. When the power
    // is back it finishes its swing and they all roll out (failure: a blade whose end stops 4 cm inside the inlet wall's line holds the first Pool
    // ball in that corner, and the Cannonball beside it keeps it there for good).
    [Fact]
    public async Task AQueueSettledOnAStoppedBladeRunsOut()
    {
        await using var machine = await Start([Placed, .. Supplies(true, true, false), Part("powered_gate", Gate, On(-1.55f, .32f, 0)), Supply(Opener, false),
            Part("ramp", Near, On(-3.5f, -.09f, 0), Tilt, ("length", 4f)), Part("pool_ball", First, On(-2f, .22f, .1f)), Part("cannonball", Second, On(-2.53f, .34f, -.1f)),
            Part("pool_ball", Third, On(-3.06f, .22f, .1f)), Part("bowling", Fourth, On(-3.55f, .3f, -.1f))], Supplied, ToBlue, Feed(Opener, Gate));
        Assert.True(await machine.Until(2 * Hz, () => Angle(machine) > 8));
        await machine.Enable(Power, false);
        await machine.Enable(Opener, true);
        await machine.Advance(6 * Hz);
        Assert.True(machine.At(First).X < 0, $"the first ball did not wait, it is at {machine.At(First)}");
        await machine.Enable(Power, true);
        foreach (var ball in new[] { First, Second, Third, Fourth }) Assert.Equal(-1, await Lane(machine, ball));
    }

    // A5b. After sixteen swings, a whole Run, the blade still ends where it did: the gear between the bar and the blade does not slip
    // (failure: an error of a third of a degree a swing, which would be five degrees by then).
    [Fact]
    public async Task SixteenSwingsDoNotWearTheGear()
    {
        await using var machine = await Start([Placed, .. Supplies(true, true, false)], Supplied, ToBlue, ToGold);
        for (var swing = 0; swing < 16; swing++)
        {
            await machine.Advance(Hz * 9 / 5);
            var end = swing % 2 == 0 ? End : -End;
            Assert.InRange(Angle(machine), end - Same, end + Same);
            await machine.Enable(Blue, swing % 2 != 0);
            await machine.Enable(Gold, swing % 2 == 0);
        }
    }

    // A6. A ball that meets the blade while it swings, at any point of the swing, stays on its own side of it and still leaves by a lane or
    // by the inlet (failure: a ball that passes through the blade or lies stuck).
    [Theory]
    [InlineData("ball", .34f)]
    [InlineData("cannonball", .32f)]
    [InlineData("pool_ball", .2f)]
    public async Task TheMovingBladeIsSolid(string ball, float radius)
    {
        for (var wait = 0; wait <= 160; wait += 32)
        {
            await using var machine = await Start([Placed, .. Supplies(true, false, false), Part(ball, First, On(-1.4f, radius + .01f, 0))], Supplied, ToBlue);
            var (tick, closest) = (0, float.MaxValue);
            await machine.Advance(wait);
            await machine.Enable(Blue, true);
            Assert.True(await machine.Until(10 * Hz, () =>
            {
                tick++;
                // The ball's centre in the blade's own space, while it is beside the panel: the panel is 1.04 m long and 0.06 m thick.
                var at = Vector3.Transform(machine.At(First) - new Vector3(0, 2, 0), Quaternion.Inverse(machine.Facing(Tray, 2)));
                if (at.X is > -1.08f and < -.04f && at.Y is > 0 and < .41f) closest = MathF.Min(closest, MathF.Abs(at.Z));
                return MathF.Abs(machine.At(First).X) > 1.1f && machine.At(First).Y < 1.9f || machine.At(First).X > 1.1f;
            }), $"commanded at {wait}: the ball is still at {machine.At(First)}");
            output.WriteLine($"{ball} {wait}: {tick} ticks, closest {closest:F3}, out at {machine.At(First)}");
            Assert.True(closest > radius + .03f - .02f, $"commanded at {wait}: the ball's centre came {closest} m from the blade's middle");
        }
    }

    // A7. A signal cannot choose a lane.
    [Fact]
    public void ASignalIsRefusedAtALaneSocket() =>
        RefusesConnection([Placed, Part("switch", Near, new(-4, 3, 0))], Signal(Near, Tray, input: "SelectBlueIn"));

    // A8. Reset brings the blade back to the gold side; the saved machine swings it again.
    [Fact]
    public async Task ResetAndASaveKeepTheMachine()
    {
        var authored = Scene([Placed, .. Supplies(true, true, false)], Supplied, ToBlue);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(3 * Hz, () => Angle(machine) > End - Same), $"run {run}: the blade stands at {Angle(machine)}");
            await machine.Run.Reset();
            Assert.InRange(Angle(machine), -End - .1f, -End + .1f);
            await machine.Run.Run();
        }
    }

    // The bar slides down the tray through 57 degrees of its 0.08 m gear.
    [Fact]
    public void ItsSliderIsTheAuthoredOne()
    {
        var along = Turn(Vector3.UnitZ, -90);
        AssertSlider("diverter_powered", 0f, 57f * MathF.PI / 180f * .08f, 0f, 0f, new(.6532f, .69586f, 0), Tilt * along, along);
    }

    // The lamp is printed on the gearbox, the lane colours on the floor and beside their sockets.
    [Fact]
    public void TheMarkingsArePrinted()
    {
        var up = Vector3.Transform(Vector3.UnitY, Tilt);
        AssertPrinted(godot, "diverter_powered", ("Visual/Tray/Lamp", new(0, 0, .12f), Vector3.UnitZ), ("Visual/Tray/GoldStripe", Vector3.Zero, up),
            ("Visual/Tray/BlueStripe", Vector3.Zero, up), ("Visual/Tray/GoldLabel", new(0, 0, 1.06f), Vector3.UnitZ), ("Visual/Tray/BlueLabel", new(0, 0, 1.06f), Vector3.UnitZ));
    }
}
