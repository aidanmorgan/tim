using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-237 Boxing glove on the production Run, one test per row of its spec (docs/planning/elements/EL-237-boxing-glove.md §5). The
/// glove stands on the bench and punches along +X; a ball dropped on an Impact switch behind it is the trigger.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class BoxingGloveTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Battery = 1, Glove = 2, Target = 3, Trigger = 4, Dropped = 5, Extra = 6;
    private const float Front = 1.24f;      // the glove's face at home, from the part's origin
    private const float BallRadius = .34f;  // the catalogue Ball
    private const float Still = .01f;       // a ball nobody touched

    private static WorkshopGenericInstance Placed(params (string, float)[] set) => Part("boxing_glove", Glove, new(0, Bench + .38f, 0), null, set);
    private static IWorkshopInstance[] Powered(params (string, float)[] set) =>
        [Part("battery", Battery, new(-3, Bench + 1, 0)), Placed(set), .. Struck(Dropped, Trigger, new(-6, 1, 0))];
    private static WorkshopGenericInstance Ball(float gap, float aside = 0) => Part("ball", Target, new(Front + gap + BallRadius, Bench + BallRadius, aside));
    private static readonly WorkshopConnection[] Wired = [Feed(Battery, Glove), Signal(Trigger, Glove)];

    // G1, G3. One activation throws the glove into the ball in front of it, which leaves along the punch at walking pace or faster. With no
    // activation, no supply, or the ball standing beside the glove's path, the ball is not touched. The lamp lights with the punch and not with
    // a signal to a glove that has no power.
    [Theory]
    [InlineData(true, true, 0f, true)]
    [InlineData(false, true, 0f, false)]
    [InlineData(true, false, 0f, false)]
    [InlineData(true, true, .67f, false)] // both radii and 0.05 m aside
    public async Task OnePulseGivesOnePunch(bool triggered, bool supplied, float aside, bool struck)
    {
        WorkshopConnection[] wires = [.. supplied ? Wired[..1] : [], .. triggered ? Wired[1..] : []];
        await using var machine = await Start([.. Powered(), Ball(.4f, aside)], wires);
        var from = machine.At(Target);
        var fastest = Vector3.Zero;
        var (reached, lit) = (0f, false);
        await machine.Advance(2 * Hz, () =>
        {
            reached = MathF.Max(reached, machine.Joint(Glove).Coordinate);
            lit |= machine.Lit(Glove, "Visual/Indicator");
            if (machine.Velocity(Target).X > fastest.X) fastest = machine.Velocity(Target);
        });
        output.WriteLine($"glove reached {reached:F3} m, ball {fastest}, moved {Vector3.Distance(from, machine.At(Target)):F4} m, paid {machine.Paid(Battery):F2} J");
        if (triggered && supplied) Assert.True(reached > .75f, $"the glove reached only {reached} m of its 0.8 m");
        else Assert.InRange(reached, -Still, Still);
        Assert.Equal(triggered && supplied, lit);
        if (struck)
        {
            Assert.True(fastest.X > 2f, $"the ball left at {fastest}");
            Assert.True(MathF.Abs(fastest.Z) < .1f * fastest.X, $"the ball was thrown aside at {fastest}");
        }
        else Assert.InRange(Vector3.Distance(from, machine.At(Target)), 0f, Still);
        Assert.InRange(machine.Joint(Glove).Coordinate, -Still, .05f); // home again
    }

    // G1, a strike and not a shove. One punch on a default Battery sends each resting ball off across the bench: in the two seconds after it the
    // light balls are flung far more than the punch's own reach, and the heavy Bowling ball still rolls well clear of the glove (failure: a
    // glove that only pushes a ball to the end of its arm, 0.4 m on, and leaves it there).
    [Theory]
    [InlineData("tennis", .25f, 3f)]
    [InlineData("ball", .34f, 3f)]
    [InlineData("bowling", .28f, 1f)]
    public async Task APunchSendsARestingBallOff(string ball, float radius, float clear)
    {
        await using var machine = await Start([.. Powered(), Part(ball, Target, new(Front + .4f + radius, Bench + radius, 0))], Wired);
        var from = machine.At(Target);
        Assert.True(await machine.Until(2 * Hz, () => machine.Velocity(Target).X > .2f), "the ball was not struck");
        await machine.Advance(2 * Hz);
        output.WriteLine($"{ball}: {machine.At(Target).X - from.X:F2} m off two seconds later");
        Assert.True(machine.At(Target).X - from.X > clear, $"the {ball} moved only {machine.At(Target).X - from.X} m");
    }

    // Whichever way it points, the glove waits at home and comes back there: its counterweight carries it (failure: a glove that dangles
    // out of its housing when it points down).
    [Theory]
    [InlineData(90f)]
    [InlineData(-90f)]
    [InlineData(180f)]
    public async Task ItStaysHomeWhicheverWayItPoints(float turned)
    {
        await using var machine = await Start([.. Powered()[..1], Part("boxing_glove", Glove, new(0, 4, 0), Turn(Vector3.UnitZ, turned)), .. Struck(Dropped, Trigger, new(-6, 1, 0))], Wired);
        var furthest = 0f;
        Assert.True(await machine.Until(2 * Hz, () =>
        {
            if (!machine.Joint(Glove).SupplyClosed) furthest = MathF.Max(furthest, machine.Joint(Glove).Coordinate);
            return machine.Joint(Glove).Coordinate > .75f;
        }), "the glove did not punch");
        Assert.InRange(furthest, 0f, Still);
        await machine.Advance(2 * Hz);
        Assert.InRange(machine.Joint(Glove).Coordinate, -Still, Still);
    }

    // G2. A pulse while the glove is out changes nothing; a pulse after it has come home throws it again.
    [Fact]
    public async Task ItIgnoresAPulseUntilTheCooldownEnds()
    {
        await using var machine = await Start([.. Powered(), Part("delay", Extra, new(-9, 1, 0), null, ("delay_seconds", .3f)),
            Part("delay", Extra + 1, new(-12, 1, 0), null, ("delay_seconds", 1.5f))],
            [.. Wired, Signal(Trigger, Extra), Signal(Extra, Glove), Signal(Trigger, Extra + 1), Signal(Extra + 1, Glove)]);
        var supplied = new List<int>(); // the length of each time the drive was fed, in ticks
        var was = false;
        await machine.Advance(4 * Hz, () =>
        {
            var now = machine.Joint(Glove).SupplyClosed;
            if (now && !was) supplied.Add(0);
            if (now) supplied[^1]++;
            was = now;
        });
        output.WriteLine($"windows {string.Join(", ", supplied)} ticks");
        Assert.Equal(2, supplied.Count);
        Assert.All(supplied, ticks => Assert.InRange(ticks, .6f * Hz - 1, .6f * Hz + 1));
    }

    // G2, boundary. The shortest cooldown still lands the punch, and the longest holds the glove out until it ends.
    [Theory]
    [InlineData(.3f)]
    [InlineData(5f)]
    public async Task TheCooldownIsAsLongAsItIsSet(float seconds)
    {
        await using var machine = await Start(Powered(("cooldown_seconds", seconds)), Wired);
        Assert.True(await machine.Until(2 * Hz, () => machine.Joint(Glove).SupplyClosed), "precondition: the punch started");
        var ticks = 1;
        while (ticks < 8 * Hz && await machine.Until(1, () => machine.Joint(Glove).SupplyClosed)) ticks++;
        Assert.InRange(ticks, seconds * Hz - 1, seconds * Hz + 1);
        Assert.True(machine.Joint(Glove).Coordinate > .5f, $"the glove was only {machine.Joint(Glove).Coordinate} m out");
        await machine.Advance(Hz);
        Assert.InRange(machine.Joint(Glove).Coordinate, -Still, .05f);
    }

    // G4. A Wall 0.2 m in front stops the glove at its face for the whole window, and the glove still comes home.
    [Fact]
    public async Task ABlockedGloveStallsAndReturns()
    {
        await using var machine = await Start([.. Powered(), Part("wall", Target, new(Front + .2f + .125f, Bench + 1, 0), Turn(Vector3.UnitY, 90))], Wired);
        Assert.True(await machine.Until(2 * Hz, () => machine.Joint(Glove).SupplyClosed), "precondition: the punch started");
        await machine.Advance(Hz / 2);
        var stopped = machine.Joint(Glove);
        output.WriteLine($"stopped at {stopped.Coordinate:F4} m, {stopped.Motor?.Phase}");
        Assert.InRange(stopped.Coordinate, .18f, .21f); // at the wall's face, to a centimetre inside it
        Assert.Equal(PrismaticDrivePhase.Blocked, stopped.Motor?.Phase);
        await machine.Advance(2 * Hz);
        Assert.InRange(machine.Joint(Glove).Coordinate, -Still, .05f);
    }

    // G5. The ball never carries off more energy than the Battery paid. With the strongest Battery a faster setting throws it faster, over the
    // whole range and from the default up; a default Battery cannot pay for that, as the description says (failure: a Punch speed that never
    // makes a punch stronger).
    [Fact]
    public async Task ThePunchIsPaidForAndFollowsItsSpeedSetting()
    {
        async Task<float> Thrown(float speed, float watts)
        {
            await using var machine = await Start([.. Powered(("punch_speed", speed))[1..], Part("battery", Battery, new(-3, Bench + 1, 0), null, ("power_limit", watts)), Ball(.4f)], Wired);
            var fastest = 0f;
            await machine.Advance(2 * Hz, () =>
            {
                var v = machine.Velocity(Target).Length();
                fastest = MathF.Max(fastest, v);
                Assert.True(.5f * 1f * v * v <= machine.Paid(Battery) + .5f, $"a {.5f * v * v} J ball for {machine.Paid(Battery)} J"); // the Ball is 1 kg
            });
            output.WriteLine($"{speed} m/s on {watts} W: ball {fastest:F3} m/s, paid {machine.Paid(Battery):F2} J");
            return fastest;
        }
        var (slow, usual, fast) = (await Thrown(2f, 480f), await Thrown(4f, 480f), await Thrown(8f, 480f));
        Assert.True(fast > 1.5f * slow, $"a 2 m/s punch threw the ball at {slow} m/s, an 8 m/s punch at {fast}");
        Assert.True(fast > 1.2f * usual, $"a 4 m/s punch threw the ball at {usual} m/s, an 8 m/s punch at {fast}");
    }

    // The housing's slider at the default settings, as authored: out to 0.8 m on a spring of 10 N/m with 1 N·s/m, from 0.96 m in front of the
    // part's middle, along its +X.
    [Fact]
    public void ItsSliderIsTheAuthoredOne() => AssertSlider("boxing_glove", 0f, .8f, 10f, 1f, new(.96f, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f));

    // G6. A Clock times the glove beside a moving Conveyor: it punches again and again, and the ball that rides past is knocked off the lane
    // sideways. With the Clock unpowered the ball rides on.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AClockTimesPunchesAcrossALane(bool timed)
    {
        const float lane = 4f;
        IWorkshopInstance[] parts = [Part("battery", Battery, new(-6, 3, 0)), Part("battery", 8, new(-9, 3, 0)), Part("motor", 9, new(-3, 3, 5), null, ("speed", 1.5f)),
            Part("conveyor", 10, new(0, 3, lane), null, ("length", 8f)), Part("clock", 11, new(-6, 5, 0), null, ("interval_seconds", .5f)),
            Part("boxing_glove", Glove, new(1, 3.5f, lane - 1.86f), Turn(Vector3.UnitY, -90), ("cooldown_seconds", .3f)), Part("ball", Target, new(-1, 3.5f, lane))];
        WorkshopConnection[] wires = [Feed(Battery, Glove), Feed(8, 9), Shaft(9, 10), Signal(11, Glove)];
        await using var machine = await Start(parts, timed ? [.. wires, Feed(Battery, 11)] : wires);
        var (punches, was) = (0, false);
        await machine.Advance(6 * Hz, () =>
        {
            var now = machine.Joint(Glove).SupplyClosed;
            if (now && !was) punches++;
            was = now;
        });
        output.WriteLine($"timed {timed}: {punches} punches, ball at {machine.At(Target)}");
        Assert.Equal(timed, punches > 5);
        if (timed) Assert.True(machine.At(Target).Z > lane + .6f, $"the ball stayed on the lane at {machine.At(Target)}"); // past the 1.2 m belt's edge
        else Assert.True(MathF.Abs(machine.At(Target).Z - lane) < .1f && machine.At(Target).X > 2f, $"the ball did not ride on: {machine.At(Target)}");
    }

    // G7. Reset in the middle of a punch brings the glove home with no punch left over; the saved machine punches the same way.
    [Fact]
    public async Task ResetMidPunchLeavesNoStalePunch()
    {
        var authored = Scene([.. Powered(("reach", 1.1f), ("punch_speed", 2.5f), ("cooldown_seconds", 1f)), Ball(.4f)], Wired);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(2 * Hz, () => machine.Joint(Glove).Coordinate > .5f), $"run {run}: the glove did not punch");
            await machine.Run.Reset();
            Assert.Equal((0f, 0f, false), (machine.Joint(Glove).Coordinate, machine.Joint(Glove).Speed, machine.Joint(Glove).SupplyClosed));
            await machine.Run.Run();
            await machine.Advance(Hz / 4); // the dropped ball has not reached the switch yet
            Assert.InRange(machine.Joint(Glove).Coordinate, -Still, Still);
        }
    }

    // G8. A wire of the wrong kind, a held level and each setting just outside its range are refused.
    [Fact]
    public void WrongConnectionsAndSettingsAreRefused()
    {
        IWorkshopInstance[] parts = [Placed(), Part("battery", Battery, new(-3, 3, 0)), Part("pressure_plate", Trigger, new(-6, 3, 0))];
        RefusesConnection(parts, Feed(Battery, Glove, input: "ActivationIn"));
        RefusesConnection(parts, Signal(Trigger, Glove));
        foreach (var (key, low, high) in new[] { ("reach", .2f, 1.3f), ("punch_speed", 1.9f, 8.1f), ("cooldown_seconds", .2f, 5.1f) })
        {
            RefusesValue("boxing_glove", key, low);
            RefusesValue("boxing_glove", key, high);
        }
    }

    // The lamp and the cooldown bar's track are printed on the housing's front.
    [Fact]
    public void TheMarkingsArePrinted() => AssertPrinted(godot, "boxing_glove",
        ("Visual/Indicator", new(0, 0, .3f), Vector3.UnitZ), ("Visual/Track", new(0, 0, .3f), Vector3.UnitZ));
}
