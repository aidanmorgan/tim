using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-238 Trap door on the production Run, one test per row of its spec (docs/planning/elements/EL-238-selective-trap-door.md §5).</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class TrapDoorTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Door = 1, First = 2, Second = 3, Plate = 5, Battery = 6, Motor = 7;
    private const float Same = .05f; // spec §5: an angle that reads as the same (rad)

    // The door stands on a 3° fall toward its exit, so a ball let go on the entry sill rolls onto it slowly.
    private static readonly Quaternion Slope = Turn(Vector3.UnitZ, -3);
    private static Vector3 On(float along, float above) => new Vector3(0, 3, 0) + Vector3.Transform(new(along, above, 0), Slope);
    private static WorkshopGenericInstance Placed(float counterweight = 6f) => Part("trap_door", Door, new(0, 3, 0), Slope, ("counterweight", counterweight));
    private static WorkshopGenericInstance Tennis(ulong id, float mass, float along = -.95f, float above = .29f) => Part("tennis", id, On(along, above), null, ("mass", mass));

    /// <summary>How far the door has opened (rad): the turn of its body from the frame's.</summary>
    private static float Open(Machine machine)
    {
        var along = Vector3.Transform(Vector3.UnitX, Quaternion.Inverse(Slope) * machine.Facing(Door, 1));
        return MathF.Atan2(-along.Y, along.X);
    }

    /// <summary>Whether a ball crossed the door: it passed the end of the exit sill, 0.905 m along, before it was a metre below the door.</summary>
    private static async Task<bool> Crosses(Machine machine, ulong ball)
    {
        var crossed = false;
        Assert.True(await machine.Until(10 * Hz, () =>
        {
            var at = Vector3.Transform(machine.At(ball) - new Vector3(0, 3, 0), Quaternion.Inverse(Slope));
            crossed = at.X > .95f && at.Y > -.3f;
            return crossed || at.Y < -1f;
        }), $"ball {ball} is still on the door at {machine.At(ball)}");
        return crossed;
    }

    // D1. In a small machine a Ball rolls across and nothing happens; a Bowling ball drops through onto the Pressure plate below, which
    // starts the Motor.
    [Theory]
    [InlineData("ball", .34f, true)]
    [InlineData("bowling", .28f, false)]
    public async Task LightCrossesAndHeavyDrops(string ball, float radius, bool crosses)
    {
        await using var machine = await Start([Placed(), Part(ball, First, On(-.95f, .04f + radius)), Part("pressure_plate", Plate, new(-.1f, 1, 0)),
            Part("battery", Battery, new(-4, 3, 0)), Part("motor", Motor, new(-4, 5, 0))], Feed(Battery, Plate), Feed(Plate, Motor));
        Assert.Equal(crosses, await Crosses(machine, First));
        var spin = 0f; // the ball may roll off the plate again, so the motor's fastest turn counts
        await machine.Advance(2 * Hz, () => spin = MathF.Max(spin, MathF.Abs(machine.Spin(Motor, 1).Z)));
        output.WriteLine($"{ball}: crossed {crosses}, motor {spin:F2} rad/s, door {Open(machine):F3} rad");
        Assert.Equal(!crosses, spin > 1f);
    }

    // D2, D6. Balls of one size: which of them drops follows the weight set on the door, on both sides of its threshold.
    [Theory]
    [InlineData(6f, 1.2f, true)]
    [InlineData(6f, 3f, false)]
    [InlineData(1f, .2f, true)]
    [InlineData(1f, .6f, false)]
    [InlineData(12f, 2.4f, true)]
    [InlineData(12f, 6f, false)]
    public async Task TheThresholdFollowsTheCounterweight(float counterweight, float mass, bool crosses)
    {
        await using var machine = await Start([Placed(counterweight), Tennis(First, mass)]);
        Assert.Equal(crosses, await Crosses(machine, First));
    }

    // D9. A ball that comes in from the far end meets the door's free edge first. A clearly light one still crosses and a clearly heavy one still
    // drops (failure: a ball that stops for good against the edge or on the far sill).
    [Theory]
    [InlineData(.5f, true)]
    [InlineData(4f, false)]
    public async Task FromTheFarEndLightAlsoCrossesAndHeavyDrops(float mass, bool crosses)
    {
        var slope = Turn(Vector3.UnitZ, 3); // now falls toward the weights
        await using var machine = await Start([Part("trap_door", Door, new(0, 3, 0), slope),
            Part("tennis", First, new Vector3(0, 3, 0) + Vector3.Transform(new(.78f, .29f, 0), slope), null, ("mass", mass))]);
        var crossed = false;
        Assert.True(await machine.Until(10 * Hz, () =>
        {
            var at = Vector3.Transform(machine.At(First) - new Vector3(0, 3, 0), Quaternion.Inverse(slope));
            crossed = at.X < -.7f && at.Y > -.3f; // past the hinge, on the entry sill
            return crossed || at.Y < -1f;
        }), $"the ball is still on the door at {machine.At(First)}");
        Assert.Equal(crosses, crossed);
    }

    // D3. With nothing on it the door stays shut on its slope, at its lightest and its heaviest, and comes to rest.
    [Theory]
    [InlineData(1f)]
    [InlineData(12f)]
    public async Task TheCounterweightHoldsTheDoorShut(float counterweight)
    {
        await using var machine = await Start([Placed(counterweight)]);
        await machine.Advance(10 * Hz, () => Assert.InRange(Open(machine), -Same, Same));
        Assert.InRange(machine.Spin(Door, 1).Length(), 0f, Same);
    }

    // D4. The door swings wide for a heavy ball, shuts again behind it, and carries a light ball that comes later.
    [Theory]
    [InlineData(1f, .6f, .1f)]
    [InlineData(6f, 4f, .35f)]
    public async Task ItClosesAgainAfterAHeavyBall(float counterweight, float heavy, float light)
    {
        // The light ball sinks slowly from above the entry sill and lands there about 3 s after the start.
        await using var machine = await Start([Placed(counterweight), Tennis(First, heavy), Part("tennis", Second, On(-.95f, .3f) + new Vector3(0, 8.4f, 0), null,
            ("mass", light), ("bounce", 0f), ("buoyancy", 8f), ("drag", 0f))]);
        var widest = 0f;
        Assert.True(await machine.Until(5 * Hz, () => { widest = MathF.Max(widest, Open(machine)); return machine.At(First).Y < 1f; }), "the heavy ball did not drop");
        await machine.Advance(Hz);
        output.WriteLine($"{counterweight} kg: opened {widest:F3} rad, a second later {Open(machine):F3} rad");
        Assert.True(widest > .5f, $"the door opened only {widest} rad");
        Assert.InRange(Open(machine), -Same, Same);
        Assert.True(await Crosses(machine, Second), "the light ball fell through a shut door");
    }

    // D5. The moving door is solid: a ball that lands on the open door from a height, while it swings down for another ball or while it swings
    // back, never passes through the plate.
    [Theory]
    [InlineData(1.5f, false)]
    [InlineData(8f, true)]
    public async Task TheMovingDoorStaysSolid(float height, bool swingingBack)
    {
        await using var machine = await Start([Placed(), Tennis(First, 4f, .3f, .35f), Tennis(Second, .35f, 0, height)]);
        var (deepest, landed, over) = (float.MaxValue, false, true);
        await machine.Advance(3 * Hz, () =>
        {
            // The ball's centre in the door's own space, from when it comes near: over the plate it stays a radius above the plate's top until
            // it leaves over an end.
            var at = Vector3.Transform(machine.At(Second) - On(-.6f, 0), Quaternion.Inverse(machine.Facing(Door, 1)));
            if (at.Y > .6f) return;
            over &= at.X is > .05f and < 1.15f;
            if (!over) return;
            deepest = MathF.Min(deepest, at.Y);
            var turning = machine.Spin(Door, 1).Z; // positive while the door shuts
            landed |= at.Y < .30f && Open(machine) > .2f && (swingingBack ? turning > .3f : turning < -.3f);
        });
        output.WriteLine($"closest over the plate {deepest:F3} m");
        Assert.True(landed, "precondition: the ball met the open door while it turned");
        Assert.True(deepest > .25f, $"the ball's centre came {deepest} m from the middle of the plate; 0.28 m is touching"); // 0.03 m: half the plate
    }

    // D7. Reset stands an open door shut with its weight kept; the saved machine drops the ball again.
    [Fact]
    public async Task ResetAndASaveKeepTheDoor()
    {
        var authored = Scene([Placed(3f), Tennis(First, 2f)]);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(5 * Hz, () => Open(machine) > .5f), $"run {run}: the door did not open");
            await machine.Run.Reset();
            Assert.InRange(Open(machine), -.001f, .001f);
            await machine.Run.Run();
        }
    }

    // D8. A weight outside its range is refused.
    [Fact]
    public void ValuesOutsideTheirRangeAreRefused()
    {
        RefusesValue("trap_door", "counterweight", .9f);
        RefusesValue("trap_door", "counterweight", 12.1f);
    }

    // The hazard stripes are printed on the door, the weight bar on the front weight.
    [Fact]
    public void TheMarkingsArePrinted() => AssertPrinted(godot, "trap_door", ("Visual/Door/Stripe0", new(0, .03f, 0), Vector3.UnitY),
        ("Visual/Door/Stripe1", new(0, .03f, 0), Vector3.UnitY), ("Visual/Door/Mark", new(0, 0, .72f), Vector3.UnitZ));
}
