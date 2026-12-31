using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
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
    private static PrismaticDrivePhase Phase(Machine machine) => machine.Joint(Lift).Motor!.Value.Phase;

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

    // L3. A Wall across the way stops the tray under it, and the lamp's phase says so. A Wall beside the way does not.
    [Theory]
    [InlineData(0f, true)]
    [InlineData(-3f, false)]
    public async Task AWallInTheWayStopsTheTray(float x, bool blocked)
    {
        // The Wall is laid flat, its underside 1.2 m above the bench.
        var wall = Part("wall", Load, new(x, Bench + 1.325f, 0), null, ("width", 1.1f), ("height", .4f), ("thickness", .9f));
        await using var machine = await Started([.. Placed(), wall], up: true);
        var stopped = false;
        await machine.Advance(6 * Hz, () => stopped |= Phase(machine) == PrismaticDrivePhase.Blocked);
        output.WriteLine($"wall at {x}: tray at {Height(machine):F3} m, {Phase(machine)}");
        Assert.Equal(blocked, stopped);
        if (blocked) Assert.InRange(Height(machine), .3f, 1.125f);
        else Assert.InRange(Height(machine), Travel - .01f, Travel + .01f);
    }

    // L4. The ball stays on the floor of a tray that goes down at the fastest setting (failure: a tray that falls away from its ball).
    [Fact]
    public async Task TheBallStaysOnATrayThatGoesDown()
    {
        await using var machine = await Started([.. Placed(("speed", 2f)), Aboard("bowling")], up: true);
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
        async Task<float> Raised(float force, bool loaded)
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
        var authored = Scene([.. Placed(("travel", 1.5f), ("speed", 1.5f), ("force", 150f)), Aboard("ball")], Wires);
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
        RefusesValue("docking_lift", "speed", 2.1f);
        RefusesValue("docking_lift", "force", 19f);
        RefusesConnection([.. Placed(), Part("switch", 9, new(4, 3, 0))], Signal(9, Lift, input: "UpIn"));
    }
}
