using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-062 Docking ferry on the production Run, one test per row of docs/planning/elements/EL-062-docking-ferry.md, section 5. The way is
/// read in metres from the place where the deck stands at the start, in the ferry's own direction.</summary>
public sealed class DockingFerryTests(ITestOutputHelper output)
{
    private const ulong Ferry = 1, Main = 2, OutPower = 3, BackPower = 4, Load = 5, NearGate = 6, FarGate = 7;
    private const float Travel = 1.6f, FerryY = .1f, DeckX = -.8f, DeckY = .21f;

    /// <summary>What a player does to a ferry on its way out.</summary>
    public enum Halt { PowerCut, ForwardTakenAway, ReturnAdded, Reversed }

    private static WorkshopConnection[] Wires => [Feed(Main, Ferry), Feed(OutPower, Ferry, input: "ForwardIn"), Feed(BackPower, Ferry, input: "ReturnIn")];

    /// <summary>The ferry and its three Batteries, which stand out of the way behind it.</summary>
    private static WorkshopGenericInstance[] Placed(params (string, float)[] set) =>
        [Part("docking_ferry", Ferry, new(0, Bench + FerryY, 0), null, set), Part("battery", Main, new(-4, 3, -4)), Part("battery", OutPower, new(-2, 3, -4)), Part("battery", BackPower, new(2, 3, -4))];

    /// <summary>A ball just above the floor of the deck at its first dock. The floor falls by 14 cm a metre towards the gate.</summary>
    private static WorkshopGenericInstance Aboard(string ball, float radius, float along = 0) =>
        Part(ball, Load, new(DeckX + along, Bench + FerryY + DeckY + .05f - .14f * along + radius + .03f, 0), null, ball == "tennis" ? [("radius", radius)] : []);

    private static float Way(Machine machine) => machine.At(Ferry, 1).X - DeckX;

    /// <summary>Whether the ball is over the deck's floor, between its sides and behind its gate.</summary>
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

    // F1. With power at Forward the deck carries a ball to the far dock, and there the ball rolls out over the lowered gate by itself, for each ball at
    // both ends of both settings, one of the largest size the text allows among them, set down near the lip or near the gate. Without power deck and
    // ball stay (failure: a ball that the start throws over the lip never arrives; a gate that stays up, or opens too early, keeps or drops it).
    [Theory]
    [InlineData("ball", .34f, 1.5f, .5f, .1f)]
    [InlineData("ball", .34f, 1.6f, 1.5f, 0f)]
    [InlineData("ball", .34f, 6f, 3f, .1f)]
    [InlineData("cannonball", .32f, 1.5f, .5f, 0f)]
    [InlineData("cannonball", .32f, 6f, 3f, .1f)]
    [InlineData("tennis", .25f, 1.5f, .5f, .2f)]
    [InlineData("tennis", .25f, 6f, 3f, -.1f)]
    [InlineData("tennis", .35f, 1.5f, .5f, 0f)]
    [InlineData("tennis", .35f, 6f, 3f, .1f)]
    [InlineData("pool_ball", .2f, 1.5f, .5f, -.1f)]
    [InlineData("pool_ball", .2f, 6f, 3f, .2f)]
    public async Task ItCarriesABallAcrossAndLetsItRollOut(string ball, float radius, float travel, float speed, float along)
    {
        await using var machine = await Started([.. Placed(("travel", travel), ("speed", speed)), Aboard(ball, radius, along)], go: true);
        var last = float.MinValue;
        Assert.True(await machine.Until(20 * Hz, () =>
        {
            if (IsAboard(machine)) last = Way(machine);
            return machine.At(Load).X > travel + .1f;
        }), $"the ball never rolled out; it is at {machine.At(Load)}, the deck at {Way(machine)}");
        output.WriteLine($"{ball}, {travel} m at {speed} m/s: left the deck at {last:F3} m, {machine.Run.Committed.Tick.Value / (float)Hz:F1} s after the start");
        // The deck may still be .1 m short: over a gap of .5 of the smallest ball's radius no ball falls in.
        Assert.InRange(last, travel - .1f, travel + .02f);

        await using var still = await Started([.. Placed(("travel", travel), ("speed", speed)), Aboard(ball, radius, along)], go: false);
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
        // Set down from above once the deck has left or has not: it lands with its middle just past the lip.
        var ball = Part("ball", Load, new(-1.15f, Bench + FerryY + (waiting ? .9f : 8f), 0));
        await using var machine = await Started([.. Placed(), ball], go: !waiting);
        await machine.Advance(5 * Hz);
        output.WriteLine($"deck {(waiting ? "waiting" : "away")}: ball at {machine.At(Load)}, deck at {Way(machine)}");
        Assert.Equal(waiting, IsAboard(machine));
        if (!waiting) Assert.InRange(machine.At(Load).Y, Bench, Bench + FerryY + DeckY + .34f - .05f);
    }

    // F3, F5. Stopped on the way, by a power cut, without Forward, or with Return added, the deck stays where it is and keeps its ball behind the gate;
    // when that is undone it goes on and delivers the ball. Turned back on the way it brings the ball home, and delivers it the next time (failure: an
    // open front, from which every ball rolls down between the rails as soon as the deck stops, where it blocks the way until Reset).
    [Theory]
    [InlineData(Halt.PowerCut, "bowling", .28f, 1.6f, 1.5f)]
    [InlineData(Halt.PowerCut, "cannonball", .32f, 6f, 3f)]
    [InlineData(Halt.PowerCut, "tennis", .35f, 6f, 3f)]
    [InlineData(Halt.PowerCut, "pool_ball", .2f, 6f, 3f)]
    [InlineData(Halt.ForwardTakenAway, "bowling", .28f, 1.6f, 1.5f)]
    [InlineData(Halt.ForwardTakenAway, "ball", .34f, 6f, 3f)]
    [InlineData(Halt.ReturnAdded, "bowling", .28f, 1.6f, 1.5f)]
    [InlineData(Halt.ReturnAdded, "ball", .34f, 6f, 3f)]
    [InlineData(Halt.Reversed, "bowling", .28f, 1.6f, 1.5f)]
    [InlineData(Halt.Reversed, "cannonball", .32f, 6f, 3f)]
    [InlineData(Halt.Reversed, "tennis", .35f, 6f, 3f)]
    [InlineData(Halt.Reversed, "pool_ball", .2f, 6f, 3f)]
    public async Task StoppedOnTheWayItKeepsItsBallAndDeliversItLater(Halt stop, string ball, float radius, float travel, float speed)
    {
        await using var machine = await Started([.. Placed(("travel", travel), ("speed", speed)), Aboard(ball, radius)], go: true);
        async Task Change(bool undo)
        {
            if (stop == Halt.PowerCut) await machine.Enable(Main, undo);
            if (stop is Halt.ForwardTakenAway or Halt.Reversed) await machine.Enable(OutPower, undo);
            if (stop is Halt.ReturnAdded or Halt.Reversed) await machine.Enable(BackPower, !undo);
        }
        void Kept() => Assert.True(IsAboard(machine), $"the ball is at {machine.At(Load)}, the deck at {Way(machine)}");

        // The deck brakes as gently as it starts, so one that is turned back in the second half of its way may still touch the far dock first.
        var turning = stop == Halt.Reversed ? .3f * travel : .5f * travel;
        Assert.True(await machine.Until(10 * Hz, () => Way(machine) > turning), "the deck did not leave");
        await Change(undo: false);
        if (stop == Halt.Reversed)
        {
            Assert.True(await machine.Until(15 * Hz, () => { Kept(); return Way(machine) < .01f; }), $"the deck did not come home, it is at {Way(machine)}");
            await machine.Advance(2 * Hz, Kept);
        }
        else
        {
            await machine.Advance(3 * Hz, Kept);
            var held = Way(machine);
            output.WriteLine($"{stop}: {ball} at {machine.At(Load) - machine.At(Ferry, 1)} on the deck, which stopped at {held:F3} m");
            Assert.InRange(held, travel / 2, travel - .2f);
            await machine.Advance(5 * Hz, () => { Kept(); Assert.InRange(Way(machine), held - .01f, held + .01f); });
        }
        await Change(undo: true);
        Assert.True(await machine.Until(15 * Hz, () => machine.At(Load).X > travel + .1f), $"the ball was not delivered, it is at {machine.At(Load)}, the deck at {Way(machine)}");
    }

    // F5. Turned back late, at 70 % of its way, the deck glides on to the far dock, unloads there and comes home empty, as the part's text tells.
    [Fact]
    public async Task TurnedBackLateItUnloadsFirstAndComesHomeEmpty()
    {
        await using var machine = await Started([.. Placed(), Aboard("bowling", .28f)], go: true);
        Assert.True(await machine.Until(10 * Hz, () => Way(machine) > .7f * Travel), "the deck did not leave");
        await Return(machine);
        Assert.True(await machine.Until(10 * Hz, () => machine.At(Load).X > Travel + .1f), $"the ball is at {machine.At(Load)}");
        Assert.True(await machine.Until(10 * Hz, () => Way(machine) < .01f), $"the deck is at {Way(machine)}");
        Assert.True(machine.At(Load).X > Travel, $"the ball came back to {machine.At(Load)}");
    }

    private static async Task Return(Machine machine)
    {
        await machine.Enable(OutPower, false);
        await machine.Enable(BackPower, true);
    }

    // F12. A ball that a Wall keeps on the far dock lies on the lowered gate. Told to return, the deck comes home from under it, or with it, and its gate
    // stands up again (failure: rails that push too weakly or too near the hinge leave the deck standing 8 mm from the far dock for ever). The Wall's
    // middle stands "beyond" metres past the middle of the deck at the far dock; with two balls, one waits before it when the second comes.
    public static TheoryData<string, float, float, float, bool> Waiting
    {
        get
        {
            var rows = new TheoryData<string, float, float, float, bool>();
            foreach (var (ball, radius) in new[] { ("bowling", .28f), ("cannonball", .32f), ("ball", .34f) })
            {
                foreach (var beyond in new[] { 1.5f, 1.7f, 1.9f })
                    foreach (var speed in new[] { .5f, 1.5f, 3f }) rows.Add(ball, radius, beyond, speed, true);
                // Such a ball lies on the bench behind the far dock and keeps the second one on the gate. The far dock ends .84 m past the deck's middle: the Wall's near face stands .1 to .6 m past that end.
                foreach (var gap in new[] { .1f, .2f, .3f, .4f, .5f, .6f }) rows.Add(ball, radius, .84f + gap + .1f, 1.5f, false);
            }
            return rows;
        }
    }

    [Theory]
    [MemberData(nameof(Waiting))]
    public async Task ABallThatWaitsOnTheFarDockDoesNotHoldTheDeck(string ball, float radius, float beyond, float speed, bool another)
    {
        const ulong Wall = 30, First = 31;
        var wall = DeckX + Travel + beyond;
        List<WorkshopGenericInstance> parts = [.. Placed(("speed", speed)), Aboard(ball, radius), Part("wall", Wall, new(wall, Bench + 1f, 0), Turn(Vector3.UnitY, 90), ("width", 1.4f), ("height", 1.8f), ("thickness", .2f))];
        if (another) parts.Add(Part(ball, First, new(wall - .1f - radius - .02f, Bench + FerryY + .14f + radius + .02f, 0)));
        await using var machine = await Started([.. parts], go: true);
        await machine.Advance(7 * Hz);
        output.WriteLine($"before: deck {Way(machine):F3} m, gate {GateTop(machine):F2} m high, ball {machine.At(Load)}");
        Assert.InRange(GateTop(machine), -.02f, .02f); // the case in question: the gate lies on the dock
        await Return(machine);
        var home = await machine.Until(10 * Hz, () => Way(machine) < .01f);
        await machine.Advance(Hz);
        output.WriteLine($"after: deck {Way(machine):F3} m, gate {GateTop(machine):F2} m high, ball {machine.At(Load)}");
        Assert.True(home, $"the deck stands at {Way(machine)}");
        Assert.InRange(GateTop(machine), .24f, .28f);
    }

    /// <summary>How high the gate's upper edge, .26 m from its hinge, stands above the hinge: .26 m upright, 0 folded down.</summary>
    private static float GateTop(Machine machine) => Vector3.Transform(new(0, .26f, 0), machine.Facing(Ferry, 2)).Y;

    // F4. A Wall across the rails stops the deck before it, and the lamp turns ochre. A Wall beside them does not; then the lamp is never ochre.
    [Theory]
    [InlineData(0f, true)]
    [InlineData(-3f, false)]
    public async Task AWallAcrossTheRailsStopsTheDeck(float z, bool blocked)
    {
        var wall = Part("wall", Load, new(1.6f, Bench + 1f, z), Turn(Vector3.UnitY, 90), ("width", .9f), ("height", 1.4f), ("thickness", .2f));
        await using var machine = await Started([.. Placed(("travel", 4f)), wall], go: true);
        var stopped = false;
        await machine.Advance(8 * Hz, () => stopped |= machine.Lamp(Ferry, "Visual/Indicator") == LampColour.Ochre);
        output.WriteLine($"wall at {z}: deck at {Way(machine):F3} m");
        Assert.Equal(blocked, stopped);
        if (blocked) Assert.InRange(Way(machine), 1f, 2f); // its gate stands half a metre ahead of its middle
        else Assert.InRange(Way(machine), 4f - .01f, 4f + .01f);
    }

    // F4. The lamp is slate while the deck waits, cyan on the way, and slate again at the far dock.
    [Fact]
    public async Task ItsLampTellsWaitingFromMoving()
    {
        await using var machine = await Started(Placed(), go: false);
        await machine.Advance(Hz);
        Assert.Equal(LampColour.Slate, machine.Lamp(Ferry, "Visual/Indicator"));
        await machine.Enable(OutPower, true);
        Assert.True(await machine.Until(10 * Hz, () => Way(machine) > Travel / 2));
        Assert.Equal(LampColour.Cyan, machine.Lamp(Ferry, "Visual/Indicator"));
        Assert.True(await machine.Until(10 * Hz, () => Way(machine) > Travel - .01f));
        await machine.Advance(Hz);
        Assert.Equal(LampColour.Slate, machine.Lamp(Ferry, "Visual/Indicator"));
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
        await using var machine = await Started([.. Placed(("travel", 3f)), Part("bowling", Load, new(-.9f, Bench + 8f, 0))], go: true);
        await machine.Advance(6 * Hz);
        Assert.InRange(Way(machine), 3f - .01f, 3f + .01f);
        await machine.Enable(OutPower, false);
        await machine.Enable(BackPower, true);
        await machine.Advance(6 * Hz);
        output.WriteLine($"deck back at {Way(machine):F3} m, ball at {machine.At(Load)}");
        Assert.True(Way(machine) > .3f, $"the deck went home through the ball, to {Way(machine)} m");
    }

    // F8. Turned to face along another side of the bench, it carries that way.
    [Fact]
    public async Task ATurnedFerryCarriesItsOwnWay()
    {
        var turn = Turn(Vector3.UnitY, 90); // forward now points to -Z
        Vector3 Placing(Vector3 own) => new Vector3(0, Bench + FerryY, 0) + Vector3.Transform(own, turn);
        WorkshopGenericInstance[] parts = [Part("docking_ferry", Ferry, Placing(Vector3.Zero), turn), .. Placed()[1..], Part("ball", Load, Placing(new(-.8f, DeckY + .41f, 0)))];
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
        WorkshopGenericInstance[] parts = [Part("docking_ferry", Ferry, foot + new Vector3(2.4f, .64f - dockBelowLift, 0)), .. Placed()[1..], Part("docking_lift", Lift, foot, null, ("travel", 1f)),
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
            Assert.InRange(machine.At(Load).X, DeckX - .001f, DeckX + .001f);
            await machine.Run.Run();
        }
    }

    // F11. Settings outside their range and cords of the wrong kind are refused; the ends of the ranges are not.
    [Fact]
    public void ValuesAndCordsItCannotTakeAreRefused()
    {
        foreach (var travel in new[] { 1.5f, 6f }) _ = Placed(("travel", travel));
        foreach (var speed in new[] { .5f, 3f }) _ = Placed(("speed", speed));
        foreach (var travel in new[] { 1.4f, 6.1f }) RefusesValue("docking_ferry", "travel", travel);
        foreach (var speed in new[] { .4f, 3.1f }) RefusesValue("docking_ferry", "speed", speed);
        RefusesConnection([.. Placed(), Part("switch", 9, new(4, 3, 0))], Signal(9, Ferry, input: "ForwardIn"));
    }
}
