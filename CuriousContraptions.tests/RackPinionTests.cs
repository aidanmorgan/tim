using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-054 Rack drive on the production Run, one test per row of docs/planning/elements/EL-054-linear-to-rotary-converter.md, section 5.</summary>
public sealed class RackPinionTests(ITestOutputHelper output)
{
    private const ulong Rack = 1, Load = 2, Belt = 3, Rider = 4;
    private const float Stroke = .6f, PitchRadius = .2f, Pad = 1.71f;
    private static Vector3 At => new(0, Bench + .06f, 0);
    private static readonly WorkshopConnection Driven = Shaft(Rack, Belt);

    private static WorkshopGenericInstance Placed(Quaternion? turn = null) => Part("rack_pinion", Rack, turn is null ? At : At + new Vector3(0, 2, 0), turn);
    private static WorkshopGenericInstance OnThePad(string ball, float radius, float above = .02f) => Part(ball, Load, At + new Vector3(0, Pad + radius + above, 0));
    private static WorkshopGenericInstance Conveyor => Part("conveyor", Belt, new(4, 1, 0));

    /// <summary>How far the bar of an upright drive has sunk from its first place.</summary>
    private static float Sunk(Machine machine) => At.Y - machine.At(Rack, 1).Y;

    /// <summary>The angle of a hinged body from its first place, between minus and plus half a turn; the part itself was placed with <paramref name="turn"/>.</summary>
    private static float Angle(Machine machine, ulong part, int body, Quaternion? turn = null)
    {
        var q = Quaternion.Conjugate(turn ?? Quaternion.Identity) * machine.Facing(part, body);
        return MathF.IEEERemainder(2 * MathF.Atan2(q.Z, q.W), MathF.Tau);
    }

    // R1. A Bowling ball drives the bar down its whole stroke. Gear and belted Conveyor turn forwards by the bar's way over the gear's radius at every
    // moment. A gear without its belt leaves the Conveyor still (failure: a gear that slips or turns the other way than its teeth).
    [Fact]
    public async Task ABallOnThePadTurnsTheGearAndWhatItsBeltDrives()
    {
        await using var machine = await Start([Placed(), OnThePad("bowling", .28f, .1f), Conveyor], Driven);
        var worst = 0f;
        await machine.Advance(4 * Hz, () =>
        {
            var expected = Sunk(machine) / PitchRadius;
            worst = MathF.Max(worst, MathF.Max(MathF.Abs(Angle(machine, Rack, 2) - expected), MathF.Abs(Angle(machine, Belt, 1) - expected)));
        });
        output.WriteLine($"sunk {Sunk(machine):F3} m, gear {Angle(machine, Rack, 2):F3} rad, roller {Angle(machine, Belt, 1):F3} rad, at most {worst:F3} rad apart");
        Assert.InRange(Sunk(machine), Stroke - .01f, Stroke + .01f);
        Assert.InRange(worst, 0f, .1f); // a fifth of the angle between two teeth

        await using var loose = await Start([Placed(), OnThePad("bowling", .28f, .1f), Conveyor]);
        await loose.Advance(4 * Hz);
        Assert.InRange(Sunk(loose), Stroke - .01f, Stroke + .01f);
        Assert.InRange(MathF.Abs(Angle(loose, Belt, 1)), 0f, .01f);
    }

    // R2. Without a load nothing moves and nothing turns, in whatever direction the part is turned: an unmoving bar supplies no turning.
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(90f, 0f)]
    [InlineData(180f, 0f)]
    [InlineData(0f, 90f)]
    public async Task WithoutALoadNothingTurns(float aboutZ, float aboutX)
    {
        var turn = Turn(Vector3.UnitZ, aboutZ) * Turn(Vector3.UnitX, aboutX);
        await using var machine = await Start([Placed(turn), Conveyor], Driven);
        var home = machine.At(Rack, 1);
        await machine.Advance(5 * Hz, () =>
        {
            Assert.InRange(Vector3.Distance(machine.At(Rack, 1), home), 0f, .01f);
            Assert.InRange(MathF.Abs(Angle(machine, Rack, 2, turn)), 0f, .05f);
            Assert.InRange(MathF.Abs(Angle(machine, Belt, 1)), 0f, .05f);
        });
    }

    // R3. Light balls lie on the pad without moving it; a Basketball and a Bowling ball take it down to its stop, and lie on it there.
    [Theory]
    [InlineData("tennis", .25f, false)]
    [InlineData("pool_ball", .2f, false)]
    [InlineData("ball", .34f, true)]
    [InlineData("bowling", .28f, true)]
    [InlineData("ball", .5f, true)] // the largest ball that the part's text allows, one metre across, stood in for by a Tennis ball of that size and a Basketball's mass
    public async Task OnlyAHeavyEnoughBallMovesIt(string ball, float radius, bool moves)
    {
        var load = radius < .5f ? OnThePad(ball, radius) : Part("tennis", Load, At + new Vector3(0, Pad + radius + .05f, 0), null, ("radius", radius), ("mass", 1f));
        await using var machine = await Start([Placed(), load]);
        await machine.Advance(6 * Hz);
        output.WriteLine($"{ball}: sunk {Sunk(machine):F3} m, ball {machine.At(Load) - At}");
        if (moves) Assert.InRange(Sunk(machine), Stroke - .01f, Stroke + .01f);
        else Assert.InRange(Sunk(machine), -.01f, .03f);
        Assert.InRange(MathF.Abs(machine.At(Load).X), 0f, .2f);
        Assert.InRange(MathF.Abs(machine.At(Load).Z), 0f, .2f);
        Assert.True(machine.At(Load).Y > At.Y + Pad - Sunk(machine) + .9f * radius, "the ball fell off the pad");
        Assert.InRange(machine.Spin(Rack, 2).Length(), 0f, .05f);
    }

    // R4. The gear's load holds the bar back. Belted to a cam that has a Bowling ball on its table, a Basketball is too light to turn the lobe under it
    // and stays near the top; without the belt it sinks. A second Bowling ball turns the lobe and lifts the first (failure: a gear that is only drawn
    // turning, or one that hands on more than the load gives).
    [Theory]
    [InlineData("ball", .34f, true, false)]
    [InlineData("ball", .34f, false, true)]
    [InlineData("bowling", .28f, true, true)]
    public async Task WhatHoldsTheGearHoldsTheBar(string ball, float radius, bool belted, bool sinks)
    {
        var foot = new Vector3(4, Bench + .08f, 0);
        await using var machine = await Start([Placed(), OnThePad(ball, radius), Part("eccentric_cam", Belt, foot), Part("bowling", Rider, foot + new Vector3(0, .725f + .52f + .285f, 0))],
            belted ? [Driven] : []);
        var before = machine.At(Rider).Y;
        await machine.Advance(5 * Hz);
        var raised = machine.At(Rider).Y - before;
        output.WriteLine($"{ball}, belted {belted}: sunk {Sunk(machine):F3} m, the other ball raised {raised:F3} m");
        if (sinks) Assert.InRange(Sunk(machine), Stroke - .01f, Stroke + .01f);
        else Assert.InRange(Sunk(machine), -.01f, .2f);
        // The disc lifts by up to 15 cm.
        Assert.InRange(raised, belted && sinks ? .1f : -.03f, belted && sinks ? .16f : .03f);
    }

    // R5. The load pays for the turning: the bar sinks its whole stroke, and the ball on it is clearly slower than in free fall over the same way. The
    // gear's friction, 1.8 N m at 0.2 m, takes 9 N of the ball's 39 N, so the ball gains at most 30 J for each metre. A bar without resistance gives it
    // 38 J, free fall 39 J; the limit of 34.7 J lies half of the friction above the right value.
    [Fact]
    public async Task TheLoadPaysForTheTurning()
    {
        await using var machine = await Start([Placed(), OnThePad("bowling", .28f, .005f), Conveyor], Driven);
        var (from, most) = (machine.At(Load).Y, 0f);
        await machine.Advance(4 * Hz, () =>
        {
            var fallen = from - machine.At(Load).Y;
            var movement = 4f / 2f * machine.Velocity(Load).LengthSquared();
            if (fallen > .3f) most = MathF.Max(most, movement / fallen);
            Assert.True(movement <= 34.7f * MathF.Max(fallen, 0) + .2f, $"{movement} J of movement after {fallen} m");
        });
        output.WriteLine($"sunk {Sunk(machine):F3} m, the ball gained at most {most:F1} J for each metre of its way");
        Assert.InRange(Sunk(machine), Stroke - .01f, Stroke + .01f);
    }

    // R6. A Conveyor on the gear's belt carries a Weight to its right, the way a Motor's belt would, and after its one stroke the drive stays down for the
    // rest of a Run of thirty seconds.
    [Fact]
    public async Task ItsConveyorCarriesAWeightAndTheDriveStaysDown()
    {
        await using var machine = await Start([Placed(), OnThePad("bowling", .28f, .1f), Conveyor, Part("weight", Rider, new(3, 1.02f, 0), null, ("mass", 1f))], Driven);
        await machine.Advance(30 * Hz);
        output.WriteLine($"the Weight stands {machine.At(Rider) - new Vector3(3, 1, 0)} from where it was set, along the belt");
        Assert.InRange(machine.At(Rider).X, 3.13f, 5.5f);
        Assert.InRange(Sunk(machine), Stroke - .01f, Stroke + .01f);
        Assert.InRange(Angle(machine, Rack, 2), 2.9f, 3.1f);
    }

    // R7. Reset brings bar, gear and ball home; a saved drive keeps its belt and works again.
    [Fact]
    public async Task ResetAndASaveKeepTheMachine()
    {
        var authored = Scene([Placed(), OnThePad("bowling", .28f), Conveyor], Driven);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(6 * Hz, () => Sunk(machine) > .59f && Angle(machine, Belt, 1) > 2.8f), $"run {run}: sunk {Sunk(machine)} m");
            await machine.Run.Reset();
            Assert.InRange(Sunk(machine), -.001f, .001f);
            Assert.InRange(MathF.Abs(Angle(machine, Rack, 2)), 0f, .001f);
            await machine.Run.Run();
        }
    }

    // R8. The gear gives turning and takes none by a belt from a Motor; a cord does not fit it.
    [Fact]
    public void CordsAndBeltsItCannotTakeAreRefused()
    {
        RefusesConnection([Placed(), Part("motor", Belt, new(-4, 2, 0))], Shaft(Belt, Rack));
        RefusesConnection([Placed(), Part("battery", Belt, new(-4, 2, 0))], Feed(Belt, Rack, input: "Drive"));
    }
}
