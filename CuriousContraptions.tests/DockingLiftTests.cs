using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-220 Docking lift on the production Run, one test per row of docs/planning/elements/EL-220-docking-lift.md, section 5. A height is
/// read in metres above the place where the tray stands at the start.</summary>
public sealed class DockingLiftTests(ITestOutputHelper output)
{
    private const ulong Lift = 1, Main = 2, UpPower = 3, DownPower = 4, Load = 5, LowGate = 6, HighGate = 7;
    private const float Travel = 2f, LiftY = .1f, TrayRest = .2f;

    private static WorkshopConnection[] Wires => [Feed(Main, Lift), Feed(UpPower, Lift, input: "UpIn"), Feed(DownPower, Lift, input: "DownIn")];

    /// <summary>The lift and its three Batteries, which stand out of the way behind it.</summary>
    private static WorkshopGenericInstance[] Placed(params (string, float)[] set) =>
        [Part("docking_lift", Lift, new(0, Bench + LiftY, 0), null, set), Part("battery", Main, new(-4, 3, -4)), Part("battery", UpPower, new(-2, 3, -4)), Part("battery", DownPower, new(2, 3, -4))];

    /// <summary>A ball just above the middle of the resting tray.</summary>
    private static WorkshopGenericInstance Aboard(string ball, ulong id = Load, float x = 0f, float drop = .45f, params (string, float)[] set) => Part(ball, id, new(x, Bench + LiftY + TrayRest + drop, 0), null, set);

    private static float Height(Machine machine) => machine.At(Lift, 1).Y - (Bench + LiftY + TrayRest);

    /// <summary>Whether the ball is between the tray's sides and over its floor.</summary>
    private static bool IsAboard(Machine machine, ulong ball = Load)
    {
        var from = machine.At(ball) - machine.At(Lift, 1);
        return from.X is > -.65f and < .65f && MathF.Abs(from.Z) < .45f && from.Y is > .1f and < .6f;
    }

    private static async Task<Machine> Started(WorkshopGenericInstance[] parts, bool up, params WorkshopConnection[] more)
    {
        var machine = await Start([.. parts],[.. Wires, .. more]);
        await machine.Enable(UpPower, up);
        await machine.Enable(DownPower, false);
        return machine;
    }

    // L1. With power at Up the tray carries a ball to the top, and there the ball rolls out over the front plate by itself. Without power the tray
    // and the ball stay below (failure: a tray that stops short of the plate's top edge keeps its ball). The Tennis ball of 0.35 m radius is the
    // largest ball that the part's text promises.
    [Theory]
    [InlineData("ball", .5f, .34f)]
    [InlineData("ball", 2f, .34f)]
    [InlineData("ball", 6f, .34f)]
    [InlineData("bowling", 2f, .28f)]
    [InlineData("tennis", 2f, .25f)]
    [InlineData("tennis", 2f, .35f)]
    [InlineData("pool_ball", 2f, .2f)]
    public async Task ItCarriesABallUpAndLetsItRollOutAtTheTop(string ball, float travel, float radius)
    {
        var load = Aboard(ball, set: ball == "tennis" ? [("radius", radius)] : []);
        await using var machine = await Started([.. Placed(("travel", travel)), load], up: true);
        var last = float.MinValue;
        Assert.True(await machine.Until(20 * Hz, () =>
        {
            if (machine.At(Load).X < .6f) last = Height(machine);
            return machine.At(Load).X > .9f;
        }), $"the ball never rolled out; it is at {machine.At(Load)}, the tray at {Height(machine)}");
        output.WriteLine($"{ball}, {travel} m: rolled out with the tray at {last:F3} m, {machine.Run.Committed.Tick.Value / (float)Hz:F1} s after the start");
        Assert.InRange(last, travel - .05f, travel + .02f);

        await using var still = await Started([.. Placed(("travel", travel)), load], up: false);
        await still.Advance(5 * Hz);
        Assert.InRange(Height(still), -.02f, .02f);
        Assert.True(IsAboard(still));
    }

    // L1. One Battery's 120 W and the usual force take the heaviest loads that the text allows to the top at the greatest speed: 100 N are left at
    // 1.2 m/s, against 69 N for tray and Cannonball and 88 N for tray and two Bowling balls (failure: a setting of 2 m/s leaves 60 N and lifts neither).
    [Theory]
    [InlineData("cannonball", 1)]
    [InlineData("bowling", 2)]
    public async Task AtTheGreatestSpeedItStillLiftsTheHeaviestLoads(string ball, int count)
    {
        var loads = Enumerable.Range(0, count).Select(i => Aboard(ball, Load + 10 + (ulong)i, count == 1 ? 0 : .3f - .6f * i));
        await using var machine = await Started([.. Placed(("speed", 1.2f)), .. loads], up: true);
        Assert.True(await machine.Until(10 * Hz, () => Height(machine) > Travel - .01f), $"the tray rose only {Height(machine)} m");
        Assert.True(await machine.Until(10 * Hz, () => Enumerable.Range(0, count).All(i => machine.At(Load + 10 + (ulong)i).X > .9f)), "a ball stayed on the tray");
    }

    // L2. When its power is cut on the way, the tray stays where it is with its ball; power again takes it on.
    [Fact]
    public async Task WithoutPowerTheLoadedTrayStaysWhereItIs()
    {
        await using var machine = await Started([.. Placed(), Aboard("bowling")], up: true);
        Assert.True(await machine.Until(10 * Hz, () => Height(machine) > 1f));
        await machine.Enable(Main, false);
        await machine.Advance(Hz / 4);
        var held = Height(machine);
        Assert.InRange(held, .9f, 1.4f);
        await machine.Advance(5 * Hz, () =>
        {
            Assert.InRange(Height(machine), held - .02f, held + .02f);
            Assert.True(IsAboard(machine));
        });
        await machine.Enable(Main, true);
        Assert.True(await machine.Until(10 * Hz, () => Height(machine) > Travel - .01f));
    }

    // L2. A ball that something pushes off half-way falls to the bench, and the empty tray goes on to the top (failure: a tray that holds its load, or
    // that waits for it).
    [Fact]
    public async Task ABallPushedOffOnTheWayFallsAndTheTrayGoesOn()
    {
        const ulong Pusher = 20, Out = 21, Back = 22;
        // The pusher stands behind the lift, its head level with the ball on a tray that is one metre up.
        var pusher = Part("linear_pusher", Pusher, new(.3f, Bench + LiftY + TrayRest + 1.35f, -2f), Turn(Vector3.UnitY, -90));
        await using var machine = await Started([.. Placed(), Aboard("ball"), pusher, Part("battery", Out, new(4, 3, -4)), Part("battery", Back, new(6, 3, -4))], up: true,
            Feed(Main, Pusher), Feed(Out, Pusher, input: "ExtendIn"), Feed(Back, Pusher, input: "RetractIn"));
        await machine.Enable(Out, false);
        Assert.True(await machine.Until(10 * Hz, () => Height(machine) > .95f));
        await machine.Enable(UpPower, false);
        await machine.Advance(Hz);
        Assert.True(IsAboard(machine), $"the ball is at {machine.At(Load)}");
        await machine.Enable(Back, false);
        await machine.Enable(Out, true);
        Assert.True(await machine.Until(5 * Hz, () => machine.At(Load).Y < Bench + .5f), $"the ball is at {machine.At(Load)}, the pusher at {machine.At(Pusher, 1)}");
        await machine.Enable(Out, false);
        await machine.Enable(Back, true);
        await machine.Advance(3 * Hz);
        await machine.Enable(UpPower, true);
        Assert.True(await machine.Until(5 * Hz, () => Height(machine) > Travel - .01f), $"the tray is at {Height(machine)}");
        Assert.InRange(machine.At(Load).Y, Bench, Bench + .5f);
    }

    // L3. A Wall across the way stops the tray under it, and the lamp turns ochre. A Wall beside the way does not; then the lamp is cyan until the
    // tray stands at the top, and slate there and before the start.
    [Theory]
    [InlineData(0f, true)]
    [InlineData(-3f, false)]
    public async Task AWallInTheWayStopsTheTray(float x, bool blocked)
    {
        // The Wall is laid flat, its underside 1.2 m above the bench.
        var wall = Part("wall", Load, new(x, Bench + 1.325f, 0), null, ("width", 1.1f), ("height", .4f), ("thickness", .9f));
        await using var machine = await Started([.. Placed(), wall], up: false);
        LampColour Shown() => machine.Lamp(Lift, "Visual/Indicator");
        await machine.Advance(Hz);
        Assert.Equal(LampColour.Slate, Shown());
        await machine.Enable(UpPower, true);
        Assert.True(await machine.Until(5 * Hz, () => Height(machine) > .3f));
        Assert.Equal(LampColour.Cyan, Shown());
        await machine.Advance(5 * Hz);
        output.WriteLine($"wall at {x}: tray at {Height(machine):F3} m, lamp {Shown()}");
        Assert.Equal(blocked ? LampColour.Ochre : LampColour.Slate, Shown());
        if (blocked) Assert.InRange(Height(machine), .3f, 1.125f);
        else Assert.InRange(Height(machine), Travel - .01f, Travel + .01f);
    }

    // L3. A ball that has rolled under the raised tray stops it on its way down, as the part's text warns, and the lamp turns ochre. Up frees it.
    [Fact]
    public async Task ABallUnderTheRaisedTrayStopsItOnItsWayDown()
    {
        // The ball falls from high up, so that it comes down the slope when the tray has gone up. The lift's foot is 0.2 m high.
        var end = new Vector3(-.63f, Bench + .22f, 0);
        await using var machine = await Started([.. Placed(), Slope(9, end, 10, 2), Part("bowling", Load, new(-1.8f, Bench + 8f, 0))], up: true);
        Assert.True(await machine.Until(15 * Hz, () => Height(machine) > Travel - .01f && machine.At(Load).X > .2f && machine.Velocity(Load).Length() < .05f), $"the ball is at {machine.At(Load)}");
        await machine.Enable(UpPower, false);
        await machine.Enable(DownPower, true);
        await machine.Advance(5 * Hz);
        output.WriteLine($"tray stopped at {Height(machine):F3} m by the ball at {machine.At(Load)}");
        Assert.InRange(Height(machine), .3f, .7f); // the ball is .56 m high
        Assert.Equal(LampColour.Ochre, machine.Lamp(Lift, "Visual/Indicator"));
        await machine.Enable(DownPower, false);
        await machine.Enable(UpPower, true);
        Assert.True(await machine.Until(5 * Hz, () => Height(machine) > Travel - .01f), $"the tray is at {Height(machine)}");
    }

    // L4. The ball stays on the floor of a tray that goes down at the fastest setting (failure: a tray that falls away from its ball).
    [Fact]
    public async Task TheBallStaysOnATrayThatGoesDown()
    {
        await using var machine = await Started([.. Placed(("speed", 1.2f)), Aboard("bowling")], up: true);
        Assert.True(await machine.Until(10 * Hz, () => Height(machine) > 1.6f));
        await machine.Enable(UpPower, false);
        await machine.Advance(Hz);
        var gap = machine.At(Load).Y - machine.At(Lift, 1).Y;
        await machine.Enable(DownPower, true);
        var worst = 0f;
        Assert.True(await machine.Until(10 * Hz, () =>
        {
            worst = MathF.Max(worst, MathF.Abs(machine.At(Load).Y - machine.At(Lift, 1).Y - gap));
            return Height(machine) < .01f;
        }));
        output.WriteLine($"the ball leaves its place on the tray by at most {worst:F4} m");
        Assert.InRange(worst, 0f, .02f);
    }

    // L5. A tray that is set too weak for a Bowling ball does not take it up; with a greater force it does. The empty tray rises with both.
    [Fact]
    public async Task ItLiftsOnlyWhatItsForceCanCarry()
    {
        static async Task<float> Raised(float force, bool loaded)
        {
            await using var machine = await Started(loaded ? [.. Placed(("force", force)), Aboard("bowling")] : Placed(("force", force)), up: true);
            await machine.Advance(6 * Hz);
            return Height(machine);
        }
        var (weak, strong, empty) = (await Raised(20f, true), await Raised(100f, true), await Raised(20f, false));
        output.WriteLine($"20 N: {weak:F3} m, 100 N: {strong:F3} m, empty at 20 N: {empty:F3} m");
        Assert.InRange(weak, -.02f, .1f);
        Assert.InRange(strong, Travel - .01f, Travel + .01f);
        Assert.InRange(empty, Travel - .01f, Travel + .01f);
    }

    // L6. Nothing holds a ball to the tray: one that is set down on its open edge falls to the bench, one in the middle stays.
    [Fact]
    public async Task ABallOverTheOpenEdgeFalls()
    {
        await using var machine = await Started([.. Placed(), Aboard("ball", x: -.75f, drop: .55f), Aboard("tennis", 8)], up: false);
        await machine.Advance(3 * Hz);
        Assert.True(machine.At(Load).X < -.9f && machine.At(Load).Y < Bench + .4f, $"the ball is at {machine.At(Load)}");
        Assert.True(IsAboard(machine, 8));
    }

    // L7. The two outputs tell where the tray is, not what it was told: a gate on Power when down is open only while the tray is at the bottom, and a
    // gate on Power when up only while it is at the top. On the way, and without power, both are shut.
    [Fact]
    public async Task ItsOutputsOpenGatesOnlyAtTheirOwnDock()
    {
        await using var machine = await Started([.. Placed(), Part("powered_gate", LowGate, new(-4, 4, 0)), Part("powered_gate", HighGate, new(4, 4, 0))], up: false,
            Feed(Lift, LowGate, "LowerDockOut"), Feed(Lift, HighGate, "UpperDockOut"));
        (bool, bool) Open() => (machine.Joint(LowGate).SupplyClosed, machine.Joint(HighGate).SupplyClosed);
        await machine.Advance(5);
        Assert.Equal((true, false), Open());
        await machine.Enable(UpPower, true);
        Assert.True(await machine.Until(5 * Hz, () => Height(machine) > .2f));
        var between = 0;
        Assert.True(await machine.Until(5 * Hz, () =>
        {
            if (Height(machine) > Travel - .01f) return true;
            Assert.Equal((false, false), Open());
            between++;
            return false;
        }));
        Assert.True(between > Hz / 2);
        await machine.Advance(Hz);
        Assert.Equal((false, true), Open());
        await machine.Enable(Main, false);
        await machine.Advance(5);
        Assert.Equal((false, false), Open());
        await machine.Enable(Main, true);
        await machine.Enable(UpPower, false);
        await machine.Enable(DownPower, true);
        Assert.True(await machine.Until(5 * Hz, () => Height(machine) < .01f));
        await machine.Advance(Hz);
        Assert.Equal((true, false), Open());
    }

    // L7. A ball goes through both gates in turn. It waits at the shut inlet gate while the tray is up, comes aboard when the tray is down, and leaves
    // through the outlet gate when the tray is up again (failure: outputs that are swapped, or that follow the command, let it through too early).
    [Fact]
    public async Task ABallPassesAGateAtEachDockOnlyWhenTheTrayIsThere()
    {
        var tilt = Turn(Vector3.UnitZ, -3);
        // The bore of a gate has a radius of 0.65 m: its lowest line ends before the tray's open edge, so far that the tilted gate's top is clear of the
        // rising tray, and begins just past the plate's top.
        var inlet = new Vector3(-.8f, Bench + .45f, 0) - Vector3.Transform(new(.4f, -.65f, 0), tilt);
        var outlet = new Vector3(.88f, Bench + 2.25f, 0) - Vector3.Transform(new(-.4f, -.65f, 0), tilt);
        var slope = inlet + Vector3.Transform(new(-.52f, -.63f, 0), tilt);
        await using var machine = await Started([.. Placed(), Part("powered_gate", LowGate, inlet, tilt), Part("powered_gate", HighGate, outlet, tilt), Slope(9, slope, 5, 3),
            Part("bowling", Load, slope + new Vector3(-1.2f, 8f, 0))], up: true, Feed(Lift, LowGate, "LowerDockOut"), Feed(Lift, HighGate, "UpperDockOut"));
        await machine.Advance(8 * Hz);
        Assert.InRange(Height(machine), Travel - .01f, Travel + .01f);
        Assert.InRange(machine.At(Load).X, slope.X - 1.5f, inlet.X); // on the slope or at the blade
        await machine.Enable(UpPower, false);
        await machine.Enable(DownPower, true);
        Assert.True(await machine.Until(15 * Hz, () =>
        {
            if (machine.At(Load).X < inlet.X) return false;
            Assert.InRange(Height(machine), -.02f, .02f);
            return IsAboard(machine) && machine.Velocity(Load).Length() < .05f;
        }), $"the ball is at {machine.At(Load)}");
        await machine.Enable(DownPower, false);
        await machine.Enable(UpPower, true);
        Assert.True(await machine.Until(15 * Hz, () =>
        {
            if (machine.At(Load).X < outlet.X) return false;
            Assert.InRange(Height(machine), Travel - .02f, Travel + .02f);
            return machine.At(Load).X > outlet.X + .6f;
        }), $"the ball is at {machine.At(Load)}, the tray at {Height(machine)}");
    }

    // L7. With both commands or with neither the tray stays where it is.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BothCommandsOrNeitherHoldTheTray(bool both)
    {
        await using var machine = await Started(Placed(), up: true);
        Assert.True(await machine.Until(5 * Hz, () => Height(machine) > .8f));
        await machine.Enable(both ? DownPower : UpPower, both);
        await machine.Advance(Hz / 2);
        var held = Height(machine);
        await machine.Advance(3 * Hz, () => Assert.InRange(Height(machine), held - .01f, held + .01f));
    }

    // L8. A second lift stands where the first one lets its balls out. Two balls ride up both of them, and in a Run of thirty seconds both lifts then
    // go down and up once more (failure: a ball that is caught between the lifts, or a tray that sticks after its first trip).
    [Fact]
    public async Task TwoLiftsInARowTakeTwoBallsUpForAWholeRun()
    {
        const ulong Second = 20, SecondUp = 21, SecondDown = 22, Big = 23, Small = 24;
        var secondAt = new Vector3(1.4f, Bench + 1.85f, 0);
        WorkshopGenericInstance[] parts = [.. Placed(), Part("docking_lift", Second, secondAt), Part("battery", SecondUp, new(4, 3, -4)), Part("battery", SecondDown, new(6, 3, -4)),
            Aboard("tennis", Big, .2f), Aboard("pool_ball", Small, -.3f)];
        await using var machine = await Started(parts, up: true, Feed(Main, Second), Feed(SecondUp, Second, input: "UpIn"), Feed(SecondDown, Second, input: "DownIn"));
        await machine.Enable(SecondUp, false);
        await machine.Enable(SecondDown, false);
        float SecondHeight() => machine.At(Second, 1).Y - (secondAt.Y + TrayRest);
        bool OnTheSecond(ulong ball) => machine.At(ball) is var at && at.X is > .85f and < 2.05f && at.Y > secondAt.Y + .3f;
        Assert.True(await machine.Until(10 * Hz, () => OnTheSecond(Big) && OnTheSecond(Small)), $"the balls are at {machine.At(Big)} and {machine.At(Small)}");
        await machine.Enable(SecondUp, true);
        await machine.Enable(UpPower, false);
        await machine.Enable(DownPower, true);
        Assert.True(await machine.Until(10 * Hz, () => machine.At(Big).X > 2.5f && machine.At(Small).X > 2.5f), $"the balls are at {machine.At(Big)} and {machine.At(Small)}");
        Assert.InRange(Height(machine), -.02f, .02f);
        Assert.InRange(SecondHeight(), Travel - .01f, Travel + .01f);
        await machine.Enable(DownPower, false);
        await machine.Enable(UpPower, true);
        await machine.Enable(SecondUp, false);
        await machine.Enable(SecondDown, true);
        await machine.Advance(30 * Hz - (int)machine.Run.Committed.Tick.Value);
        Assert.InRange(Height(machine), Travel - .01f, Travel + .01f);
        Assert.InRange(SecondHeight(), -.02f, .02f);
        Assert.All(new[] { Big, Small }, ball => Assert.True(machine.At(ball).Y < Bench + .5f, $"a ball is still on a lift, at {machine.At(ball)}"));
    }

    // L9. Reset takes tray and ball home; a saved lift keeps its settings and its cords, and carries again.
    [Fact]
    public async Task ResetAndASaveKeepTheMachine()
    {
        var authored = Scene([.. Placed(("travel", 1.5f), ("speed", .8f), ("force", 150f)), Aboard("ball")], Wires);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            await machine.Enable(DownPower, false);
            Assert.True(await machine.Until(15 * Hz, () => machine.At(Load).X > .9f), $"run {run}: the ball never rolled out");
            await machine.Run.Reset();
            Assert.InRange(Height(machine), -.001f, .001f);
            Assert.InRange(machine.At(Load).X, -.001f, .001f);
            await machine.Run.Run();
        }
    }

    // L10. Settings outside their range and cords of the wrong kind are refused; the ends of the ranges are not.
    [Fact]
    public void ValuesAndCordsItCannotTakeAreRefused()
    {
        foreach (var travel in new[] { .5f, 6f }) _ = Placed(("travel", travel));
        foreach (var travel in new[] { .4f, 6.1f }) RefusesValue("docking_lift", "travel", travel);
        foreach (var speed in new[] { .25f, 1.2f }) _ = Placed(("speed", speed));
        foreach (var speed in new[] { .2f, 1.3f }) RefusesValue("docking_lift", "speed", speed);
        RefusesValue("docking_lift", "force", 19f);
        RefusesConnection([.. Placed(), Part("switch", 9, new(4, 3, 0))], Signal(9, Lift, input: "UpIn"));
    }
}
