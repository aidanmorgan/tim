using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-062 Docking ferry on the production Run, one test per row of docs/planning/elements/EL-062-docking-ferry.md, section 5. The way is
/// read in metres from the place where the deck stands at the start, in the ferry's own direction.</summary>
public sealed class DockingFerryTests(ITestOutputHelper output)
{
    private const ulong Ferry = 1, Main = 2, OutPower = 3, BackPower = 4, Load = 5, NearGate = 6, FarGate = 7;
    private const float Travel = 1.6f, FerryY = .1f, DeckX = -.8f, DeckY = .21f, FloorTop = .07f;

    private static WorkshopConnection[] Wires => [Feed(Main, Ferry), Feed(OutPower, Ferry, input: "ForwardIn"), Feed(BackPower, Ferry, input: "ReturnIn")];

    /// <summary>The ferry and its three Batteries, which stand out of the way behind it.</summary>
    private static WorkshopGenericInstance[] Placed(params (string, float)[] set) =>
        [Part("docking_ferry", Ferry, new(0, Bench + FerryY, 0), null, set), Part("battery", Main, new(-4, 3, -4)), Part("battery", OutPower, new(-2, 3, -4)), Part("battery", BackPower, new(2, 3, -4))];

    /// <summary>A ball just above the floor of the deck at its first dock.</summary>
    private static WorkshopGenericInstance Aboard(string ball, float radius, ulong id = Load, float along = -.1f) =>
        Part(ball, id, new(DeckX + along, Bench + FerryY + DeckY + FloorTop + radius + .03f, 0), null, ball == "tennis" ? [("radius", radius)] : []);

    private static float Way(Machine machine) => machine.At(Ferry, 1).X - DeckX;
    private static PrismaticDrivePhase Phase(Machine machine) => machine.Joint(Ferry).Motor!.Value.Phase;

    /// <summary>Whether the ball is over the deck's floor and between its sides.</summary>
    private static bool IsAboard(Machine machine, ulong ball = Load)
    {
        var from = machine.At(ball) - machine.At(Ferry, 1);
        return from.X is > -.5f and < .5f && MathF.Abs(from.Z) < .45f && from.Y is > .1f and < .5f;
    }

    private static async Task<Machine> Started(WorkshopGenericInstance[] parts, bool go, params WorkshopConnection[] more)
    {
        var machine = await Start([.. parts], [.. Wires, .. more]);
        await machine.Enable(OutPower, go);
        await machine.Enable(BackPower, false);
        return machine;
    }

    // F1. With power at Forward the deck carries a ball to the far dock, and there the ball rolls out over the open front by itself, for each ball at
    // both ends of both settings, one of the largest size the text allows among them, set down at the lip or near the open front. Without power deck and
    // ball stay (failure: a ball that the start throws over the lip never arrives; one that the slope keeps aboard never rolls out).
    [Theory]
    [InlineData("ball", .34f, 1.5f, 2.5f, .2f)]
    [InlineData("ball", .34f, 1.6f, 3f, -.1f)]
    [InlineData("ball", .34f, 6f, 4f, .2f)]
    [InlineData("bowling", .28f, 1.5f, 2.5f, .2f)]
    [InlineData("bowling", .28f, 6f, 4f, .2f)]
    [InlineData("tennis", .25f, 1.5f, 2.5f, .2f)]
    [InlineData("tennis", .25f, 6f, 4f, .2f)]
    [InlineData("tennis", .35f, 1.5f, 2.5f, -.1f)]
    [InlineData("tennis", .35f, 6f, 4f, .1f)]
    [InlineData("pool_ball", .2f, 1.5f, 2.5f, -.1f)]
    [InlineData("pool_ball", .2f, 6f, 4f, .2f)]
    public async Task ItCarriesABallAcrossAndLetsItRollOut(string ball, float radius, float travel, float speed, float along)
    {
        await using var machine = await Started([.. Placed(("travel", travel), ("speed", speed)), Aboard(ball, radius, along: along)], go: true);
        var last = float.MinValue;
        Assert.True(await machine.Until(15 * Hz, () =>
        {
            if (IsAboard(machine)) last = Way(machine);
            return machine.At(Load).X > travel + .1f;
        }), $"the ball never rolled out; it is at {machine.At(Load)}, the deck at {Way(machine)}");
        output.WriteLine($"{ball}, {travel} m at {speed} m/s: left the deck at {last:F3} m, {machine.Run.Committed.Tick.Value / (float)Hz:F1} s after the start");
        // A fast ball may leave while the deck still brakes, but over a gap no wider than the smallest ball's radius, too narrow to fall into.
        Assert.InRange(last, travel - .2f, travel + .02f);

        await using var still = await Started([.. Placed(("travel", travel), ("speed", speed)), Aboard(ball, radius, along: along)], go: false);
        await still.Advance(5 * Hz);
        Assert.InRange(Way(still), -.01f, .01f);
        Assert.True(IsAboard(still), $"the ball is at {still.At(Load)}");
    }

    // F2. A ball that comes over the near dock's edge rolls onto a deck that waits there and stays aboard. While the deck is away the same ball falls
    // between the rails (failure: a dock that carries balls without its deck).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABallFromTheDockNeedsTheDeck(bool waiting)
    {
        // Set down from above once the deck has left or has not: it lands with its middle just past the dock's edge.
        var ball = Part("ball", Load, new(-1.3f, Bench + FerryY + (waiting ? .8f : 6f), 0));
        await using var machine = await Started([.. Placed(), ball], go: !waiting);
        await machine.Advance(5 * Hz);
        output.WriteLine($"deck {(waiting ? "waiting" : "away")}: ball at {machine.At(Load)}, deck at {Way(machine)}");
        Assert.Equal(waiting, IsAboard(machine));
        if (!waiting) Assert.InRange(machine.At(Load).Y, Bench, Bench + FerryY + DeckY + .34f - .05f);
    }

    // F3. When its power is cut on the way, the deck stays where it is; power again takes it on.
    [Fact]
    public async Task WithoutPowerTheDeckStaysWhereItIs()
    {
        await using var machine = await Started(Placed(("travel", 6f), ("speed", 2.5f)), go: true);
        Assert.True(await machine.Until(10 * Hz, () => Way(machine) > 2f));
        await machine.Enable(Main, false);
        await machine.Advance(Hz / 4);
        var held = Way(machine);
        Assert.InRange(held, 1.9f, 2.6f);
        await machine.Advance(5 * Hz, () => Assert.InRange(Way(machine), held - .01f, held + .01f));
        await machine.Enable(Main, true);
        Assert.True(await machine.Until(10 * Hz, () => Way(machine) > 6f - .01f));
    }

    // F4. A Wall across the rails stops the deck before it, and the lamp's phase says so. A Wall beside them does not.
    [Theory]
    [InlineData(0f, true)]
    [InlineData(-3f, false)]
    public async Task AWallAcrossTheRailsStopsTheDeck(float z, bool blocked)
    {
        var wall = Part("wall", Load, new(1.6f, Bench + 1f, z), Turn(Vector3.UnitY, 90), ("width", .9f), ("height", 1.4f), ("thickness", .2f));
        await using var machine = await Started([.. Placed(("travel", 4f)), wall], go: true);
        var stopped = false;
        await machine.Advance(6 * Hz, () => stopped |= Phase(machine) == PrismaticDrivePhase.Blocked);
        output.WriteLine($"wall at {z}: deck at {Way(machine):F3} m, {Phase(machine)}");
        Assert.Equal(blocked, stopped);
        if (blocked) Assert.InRange(Way(machine), 1f, 2f); // its front edge stands half a metre ahead of its middle
        else Assert.InRange(Way(machine), 4f - .01f, 4f + .01f);
    }

    // F5. With both commands or with neither the deck stays where it is.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BothCommandsOrNeitherHoldTheDeck(bool both)
    {
        await using var machine = await Started(Placed(("travel", 6f)), go: true);
        Assert.True(await machine.Until(5 * Hz, () => Way(machine) > 1f));
        await machine.Enable(both ? BackPower : OutPower, both);
        await machine.Advance(Hz);
        var held = Way(machine);
        Assert.InRange(held, 1f, 3f);
        await machine.Advance(3 * Hz, () => Assert.InRange(Way(machine), held - .01f, held + .01f));
    }

    // F6. The two outputs tell where the deck is, not what it was told: a gate on Power when back is open only while the deck stands at the near dock, one
    // on Power when out only at the far one. On the way, and without power, both are shut.
    [Fact]
    public async Task ItsOutputsOpenGatesOnlyAtTheirOwnDock()
    {
        await using var machine = await Started([.. Placed(("travel", 6f), ("speed", 2.5f)), Part("powered_gate", NearGate, new(-4, 4, 0)), Part("powered_gate", FarGate, new(4, 4, 0))], go: false,
            Feed(Ferry, NearGate, "NearDockOut"), Feed(Ferry, FarGate, "FarDockOut"));
        (bool, bool) Open() => (machine.Joint(NearGate).SupplyClosed, machine.Joint(FarGate).SupplyClosed);
        await machine.Advance(5);
        Assert.Equal((true, false), Open());
        await machine.Enable(OutPower, true);
        Assert.True(await machine.Until(5 * Hz, () => Way(machine) > .2f));
        var between = 0;
        Assert.True(await machine.Until(10 * Hz, () =>
        {
            if (Way(machine) > 6f - .02f) return true;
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
        await machine.Enable(OutPower, false);
        await machine.Enable(BackPower, true);
        Assert.True(await machine.Until(10 * Hz, () => Way(machine) < .01f));
        await machine.Advance(Hz);
        Assert.Equal((true, false), Open());
    }

    // F7. A ball that lies between the rails stops the deck on its way back, as the part's text tells.
    [Fact]
    public async Task ABallBetweenTheRailsStopsTheDeckOnItsWayBack()
    {
        await using var machine = await Started([.. Placed(("travel", 3f)), Part("bowling", Load, new(-.6f, Bench + 6f, 0))], go: true);
        await machine.Advance(4 * Hz);
        Assert.InRange(Way(machine), 3f - .01f, 3f + .01f);
        await machine.Enable(OutPower, false);
        await machine.Enable(BackPower, true);
        await machine.Advance(5 * Hz);
        output.WriteLine($"deck back at {Way(machine):F3} m, ball at {machine.At(Load)}");
        Assert.True(Way(machine) > .3f, $"the deck went home through the ball, to {Way(machine)} m");
    }

    // F8. Turned to face along another side of the bench, it carries that way.
    [Fact]
    public async Task ATurnedFerryCarriesItsOwnWay()
    {
        var turn = Turn(Vector3.UnitY, 90); // forward now points to -Z
        Vector3 Placing(Vector3 own) => new Vector3(0, Bench + FerryY, 0) + Vector3.Transform(own, turn);
        WorkshopGenericInstance[] parts = [Part("docking_ferry", Ferry, Placing(Vector3.Zero), turn), .. Placed()[1..], Part("ball", Load, Placing(new(-.9f, DeckY + .41f, 0)))];
        await using var machine = await Started(parts, go: true);
        Assert.True(await machine.Until(10 * Hz, () => machine.At(Load).Z < -Travel - .1f), $"the ball is at {machine.At(Load)}");
        Assert.InRange(machine.At(Load).X, -.3f, .3f);
        Assert.InRange(machine.At(Ferry, 1).Z, .8f - Travel - .01f, .8f - Travel + .01f);
    }

    // F9. A Docking lift lets two small balls roll out over the near dock onto the waiting deck, and the ferry takes both across. In the rest of a Run
    // of thirty seconds the empty ferry goes home and out once more (failure: a dock that a ball can't pass, a ball that comes home with the deck, or
    // a deck that sticks after its first trip). A player sets the dock a little lower than the lift's top edge by eye: by one centimetre or by seven.
    [Theory]
    [InlineData(.01f)]
    [InlineData(.07f)]
    public async Task ALiftLoadsItWithTwoBallsAndItTakesBothAcross(float dockBelowLift)
    {
        const ulong Lift = 20, Rise = 21, Big = 22, Small = 23;
        var foot = new Vector3(-2.4f, Bench + .1f, 0);
        WorkshopGenericInstance[] parts = [Part("docking_ferry", Ferry, foot + new Vector3(2.4f, .75f - dockBelowLift, 0)), .. Placed()[1..], Part("docking_lift", Lift, foot, null, ("travel", 1f)),
            Part("battery", Rise, new(4, 3, -4)), Part("tennis", Big, foot + new Vector3(.2f, .65f, 0)), Part("pool_ball", Small, foot + new Vector3(-.3f, .65f, 0))];
        await using var machine = await Started(parts, go: false, Feed(Main, Lift), Feed(Rise, Lift, input: "UpIn"));
        Assert.True(await machine.Until(10 * Hz, () => IsAboard(machine, Big) && IsAboard(machine, Small) && machine.Velocity(Big).Length() < .1f && machine.Velocity(Small).Length() < .1f),
            $"the balls are at {machine.At(Big)} and {machine.At(Small)}");
        await machine.Enable(OutPower, true);
        Assert.True(await machine.Until(6 * Hz, () => machine.At(Big).X > Travel + .1f && machine.At(Small).X > Travel + .1f), $"the balls are at {machine.At(Big)} and {machine.At(Small)}");
        await machine.Enable(OutPower, false);
        await machine.Enable(BackPower, true);
        Assert.True(await machine.Until(6 * Hz, () => Way(machine) < .01f), $"the deck is at {Way(machine)}");
        await machine.Enable(BackPower, false);
        await machine.Enable(OutPower, true);
        output.WriteLine($"both across and the deck home after {machine.Run.Committed.Tick.Value / (float)Hz:F1} s");
        await machine.Advance(30 * Hz - (int)machine.Run.Committed.Tick.Value);
        Assert.InRange(Way(machine), Travel - .01f, Travel + .01f);
        Assert.All(new[] { Big, Small }, ball => Assert.True(machine.At(ball).X > Travel));
    }

    // F10. Reset takes deck and ball home; a saved ferry keeps its settings and its cords, and carries again.
    [Fact]
    public async Task ResetAndASaveKeepTheMachine()
    {
        var authored = Scene([.. Placed(("travel", 2f), ("speed", 3f)), Aboard("ball", .34f)], Wires);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            await machine.Enable(BackPower, false);
            Assert.True(await machine.Until(10 * Hz, () => machine.At(Load).X > 2.1f), $"run {run}: the ball never rolled out");
            await machine.Run.Reset();
            Assert.InRange(Way(machine), -.001f, .001f);
            Assert.InRange(machine.At(Load).X, DeckX - .101f, DeckX - .099f);
            await machine.Run.Run();
        }
    }

    // F11. Settings outside their range and cords of the wrong kind are refused; the ends of the ranges are not.
    [Fact]
    public void ValuesAndCordsItCannotTakeAreRefused()
    {
        foreach (var travel in new[] { 1.5f, 6f }) _ = Placed(("travel", travel));
        foreach (var speed in new[] { 2.5f, 4f }) _ = Placed(("speed", speed));
        foreach (var travel in new[] { 1.4f, 6.1f }) RefusesValue("docking_ferry", "travel", travel);
        foreach (var speed in new[] { 2.4f, 4.1f }) RefusesValue("docking_ferry", "speed", speed);
        RefusesConnection([.. Placed(), Part("switch", 9, new(4, 3, 0))], Signal(9, Ferry, input: "ForwardIn"));
    }
}
