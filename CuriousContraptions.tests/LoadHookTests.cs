using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-065 Hook on the production Run, one test per row of its spec (docs/planning/elements/EL-065-load-hook.md §5). The hook hangs
/// over two pulleys, 2 m apart, against a Weight, and reaches under the ring or handle of what stands on the bench below it.</summary>
public sealed class LoadHookTests(ITestOutputHelper output)
{
    private const ulong Hook = 1, Left = 2, Right = 3, Counter = 4, Load = 5;
    /// <summary>From where its rope is tied down to 1.5 cm above the lowest point inside its bowl (0.34 m), so that the hook starts clear
    /// of the bar it goes under.</summary>
    private const float Reach = .325f;

    /// <summary>What stands on the bench under the hook, and the height of the underside of the bar that the hook goes under.</summary>
    private static (WorkshopGenericInstance Part, float Bar) Standing(string part, float mass, float aside)
    {
        var at = new Vector3(WheelRopes.Wheel.X - WheelRopes.Radius, Bench, WheelRopes.Wheel.Z + aside);
        var size = .136734f * mass + .45307f; // the Weight's drawing grows with its mass
        return part switch
        {
            "weight" => (WeightTests.Placed(Load, at.X, at.Y, at.Z, mass), (.5771f + .14f - .0175f) * size),
            "hanging_bucket" => (Part(part, Load, at), 1.554f),
            _ => (Part(part, Load, at), 1.26f)
        };
    }

    private static WorkshopConstruction Lifting(string part, float mass, float counterweight, float aside = 0)
    {
        var (load, bar) = Standing(part, mass, aside);
        var hook = Part("hook", Hook, new(WheelRopes.Wheel.X - WheelRopes.Radius, Bench + bar + Reach, WheelRopes.Wheel.Z), Turn(Vector3.UnitY, 90));
        var roped = WheelRopes.Roped(hook, WheelRopes.Pulley(Left, Vector3.Zero), WheelRopes.Pulley(Right, new(2, 0, 0)),
            WheelRopes.Weight(Counter, new(2 + WheelRopes.Radius, -1.5f, 0), counterweight));
        return roped with { Instances = new([.. roped.Instances, load]) };
    }

    // H1, H7, H8, K10, C10. What the hook reaches under rises with it and stays in its bowl. Twice over a Reset and after a load.
    [Theory]
    [InlineData("weight", .25f)]
    [InlineData("weight", 1f)]
    [InlineData("weight", 4f)]
    [InlineData("hanging_bucket", 0f)]
    [InlineData("cage", 0f)]
    public async Task WhatItReachesUnderRisesWithIt(string part, float mass)
    {
        await using var machine = await Start(Reloaded(Lifting(part, mass, 8)));
        for (var run = 0; run < 2; run++)
        {
            Vector3 hook = machine.At(Hook), load = machine.At(Load);
            Assert.True(await machine.Until(6 * Hz, () => machine.At(Load).Y > load.Y + 1), $"run {run}: the load is at {machine.At(Load)}, the hook at {machine.At(Hook)}");
            var slip = Vector3.Distance(machine.At(Hook) - machine.At(Load), hook - load);
            output.WriteLine($"{part} {mass}: hook {machine.At(Hook)}, load {machine.At(Load)}, slip {slip}");
            Assert.InRange(slip, 0f, .25f); // its bowl is .1 m deep; the rest is the load's swing
            await machine.Run.Reset();
            await machine.Run.Run();
        }
    }

    // H10. The load stays on the hook when the Weight on the other side lands on the bench and the lift stops short. The Weight is up to twice
    // as heavy as the load: a much heavier one flings the load up, and it can come off, as the part's description says.
    [Theory]
    [InlineData("weight", 1f, 1.5f)]
    [InlineData("weight", 1f, 2f)]
    [InlineData("hanging_bucket", 0f, 2.5f)]
    [InlineData("cage", 0f, 4f)]
    public async Task ALiftThatStopsShortKeepsItsLoad(string part, float mass, float counterweight)
    {
        await using var machine = await Start(Lifting(part, mass, counterweight));
        Vector3 hook = machine.At(Hook), load = machine.At(Load);
        var (highest, slack) = (0f, 0f);
        await machine.Advance(15 * Hz, () =>
        {
            highest = MathF.Max(highest, machine.At(Load).Y - load.Y);
            slack = MathF.Max(slack, Vector3.Distance(machine.At(Hook) - machine.At(Load), hook - load));
        });
        output.WriteLine($"{part} {mass} against {counterweight}: rose {highest} m, now {machine.At(Load).Y - load.Y} m, hook {machine.At(Hook).Y - hook.Y} m, slip up to {slack}");
        Assert.True(machine.At(Load).Y > load.Y + 1, $"the load rose {highest} m and is at {machine.At(Load)}, the hook at {machine.At(Hook)}");
    }

    // H2. A Weight whose ring the hook passes by stays where it stands.
    [Fact]
    public async Task AHookThatMissesLiftsNothing()
    {
        await using var machine = await Start(Lifting("weight", 1, 4, aside: .3f));
        var load = machine.At(Load);
        var hook = machine.At(Hook).Y;
        Assert.True(await machine.Until(5 * Hz, () => machine.At(Hook).Y > hook + 1), $"the hook is at {machine.At(Hook)}");
        Assert.InRange(Vector3.Distance(machine.At(Load), load), 0f, .01f);
    }

    // H3, H6. A load heavier than the Weight on the other side stays down, and so does one under a slack hook.
    [Theory]
    [InlineData(8f, 4f)]
    [InlineData(1f, .25f)]
    public async Task ALoadThatIsTooHeavyStaysDown(float mass, float counterweight)
    {
        await using var machine = await Start(Lifting("weight", mass, counterweight));
        var load = machine.At(Load);
        await machine.Advance(4 * Hz);
        Assert.InRange(Vector3.Distance(machine.At(Load), load), 0f, .02f);
    }

    // H11. The hook sets a load down on a Conveyor. The load stands there by itself, and the hook stays in its ring: when the belt starts, the
    // load takes the hook along. A hook that slipped out would stay under its pulley, more than a metre behind.
    [Fact]
    public async Task ALoadThatIsSetDownStaysOnTheHook()
    {
        const ulong belt = 6, motor = 7, battery = 8;
        const float mass = 1f, top = 1.32f;
        var plumb = new Vector3(WheelRopes.Wheel.X - WheelRopes.Radius, Bench, WheelRopes.Wheel.Z);
        var bar = Standing("weight", mass, 0).Bar;
        var start = plumb + new Vector3(0, top + .3f, 0);
        var roped = WheelRopes.Roped(Part("hook", Hook, start + new Vector3(0, bar + Reach, 0)), WheelRopes.Pulley(Left, Vector3.Zero),
            WheelRopes.Pulley(Right, new(2, 0, 0)), WheelRopes.Weight(Counter, new(2 + WheelRopes.Radius, -2.5f, 0), .25f)); // lighter than the hook alone
        await using var machine = await Start(roped with
        {
            Instances = new([.. roped.Instances, Part("weight", Load, start, Turn(Vector3.UnitY, 90), ("mass", mass)),
                Part("conveyor", belt, plumb + new Vector3(.9f, top - .12f, 0)), Part("motor", motor, plumb + new Vector3(-4, 1.5f, 0)),
                Part("battery", battery, plumb + new Vector3(-4, 4, 0))]),
            Connections = new([.. roped.Connections, Feed(battery, motor), Shaft(motor, belt)])
        });
        await machine.Enable(battery, false);
        await machine.Advance(3 * Hz);
        Assert.InRange(Vector3.Distance(machine.At(Load), plumb + new Vector3(0, top, 0)), 0f, .05f);
        await machine.Enable(battery, true);
        Assert.True(await machine.Until(5 * Hz, () => machine.At(Load).X > plumb.X + 1.2f), $"the load is at {machine.At(Load)}, the hook at {machine.At(Hook)}");
        output.WriteLine($"hook {machine.At(Hook) - plumb}, load {machine.At(Load) - plumb}");
        Assert.InRange(machine.At(Load).X - machine.At(Hook).X, -.5f, .5f);
    }

    // H9. Its socket takes a rope and nothing else.
    [Fact]
    public void ItsSocketTakesOnlyARope() =>
        RefusesConnection([Part("hook", Hook, new(0, 2, 0)), Part("battery", Load, new(3, 2, 0))], Feed(Load, Hook, input: "Tie"));
}
