using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-234 Mouse motor on the production Run, one test per row of its spec (docs/planning/elements/EL-234-mouse-motor.md §5).</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class MouseMotorTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Mouse = 1, Knocker = 2, Conveyor = 5, Load = 6;
    private const float PadTop = 3.48f, PadX = 0f; // the strike pad's top and middle, with the part at height 3
    private const float Stopped = .1f;                // spec §5: a wheel that reads as standing still (rad/s)

    private static WorkshopGenericInstance Placed(params (string, float)[] set) => Part("mouse_motor", Mouse, new(0, 3, 0), null, set);
    /// <summary>A Bowling ball that falls onto the pad from <paramref name="height"/> metres above it.</summary>
    private static WorkshopGenericInstance Bowling(float height) => Part("bowling", Knocker, new(PadX, PadTop + .28f + height, 0));
    /// <summary>A small dead ball that sinks slowly onto the pad, so that several can knock seconds apart. It lands at
    /// <paramref name="after"/> seconds.</summary>
    private static WorkshopGenericInstance Slow(ulong id, float x, float after) => Part("tennis", id, new(x, PadTop + .1f + .5f * (9.81f - 7f) * after * after, 0), null,
        ("radius", .1f), ("bounce", 0f), ("buoyancy", 7f), ("drag", 0f));

    /// <summary>The length in ticks of each time the drive was fed, and the fastest the wheel turned meanwhile.</summary>
    private static async Task<(List<int> Runs, float Fastest)> Watch(Machine machine, int ticks)
    {
        var (runs, was, fastest) = (new List<int>(), false, 0f);
        await machine.Advance(ticks, () =>
        {
            var now = machine.Joint(Mouse).SupplyClosed;
            if (now && !was) runs.Add(0);
            if (now) runs[^1]++;
            was = now;
            fastest = MathF.Max(fastest, MathF.Abs(machine.Spin(Mouse, 1).Z));
        });
        return (runs, fastest);
    }

    // M1. A ball dropped on the pad sets the wheel turning at its speed for the set time, then the wheel runs down. Undisturbed it never
    // turns, and a knock just under the threshold does nothing where one just over it works (the drops reach 2.8 and 3.2 m/s against 3).
    // Upside down, the same drop lands on its foot instead of the pad and does nothing: only the pad feels a knock.
    [Theory]
    [InlineData(.5f, .8f, true, 0f)]
    [InlineData(.5f, .8f, false, 180f)]
    [InlineData(null, .8f, false, 0f)]
    [InlineData(.4f, 3f, false, 0f)]
    [InlineData(.522f, 3f, true, 0f)]
    public async Task AKnockRunsTheWheelForItsTime(float? drop, float threshold, bool runs, float turned)
    {
        var mouse = Part("mouse_motor", Mouse, new(0, 3, 0), Turn(Vector3.UnitX, turned), ("trigger_threshold", threshold));
        await using var machine = await Start(drop is { } height ? [mouse, Bowling(height)] : [mouse]);
        var (fed, fastest) = await Watch(machine, 8 * Hz);
        output.WriteLine($"drop {drop}, threshold {threshold}: fed {string.Join(", ", fed)} ticks, fastest {fastest:F3} rad/s, paid {machine.Paid(Mouse):F3} J");
        if (runs)
        {
            Assert.InRange(Assert.Single(fed), 3 * Hz - 1, 3 * Hz + 1);
            Assert.InRange(fastest, 5.4f, 6.6f);
        }
        else
        {
            Assert.Empty(fed);
            Assert.InRange(fastest, 0f, Stopped);
        }
        Assert.InRange(MathF.Abs(machine.Spin(Mouse, 1).Z), 0f, Stopped);
    }

    // M2. A knock while the mouse runs changes nothing; one after it has stopped sets it running again.
    [Theory]
    [InlineData(.5f)]
    [InlineData(1f)]
    public async Task KnocksDuringARunAreIgnored(float seconds)
    {
        await using var machine = await Start([Placed(("run_seconds", seconds)), Slow(2, -.37f, .8f), Slow(3, -.13f, .8f + seconds * .7f), Slow(4, .1f, .8f + seconds + .5f)]);
        var (fed, _) = await Watch(machine, 5 * Hz);
        output.WriteLine($"{seconds} s: fed {string.Join(", ", fed)} ticks");
        Assert.Equal(2, fed.Count);
        Assert.All(fed, ticks => Assert.InRange(ticks, seconds * Hz - 1, seconds * Hz + 1));
    }

    // M3. Linked to a Conveyor it carries a ball while it runs; unlinked, the ball stays where it is.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ItDrivesAConveyor(bool linked)
    {
        await using var machine = await Start([Placed(("speed", 3f)), Bowling(.5f), Part("conveyor", Conveyor, new(0, 3, 4)), Part("ball", Load, new(0, 3.46f, 4))],
            linked ? [Shaft(Mouse, Conveyor)] : []);
        var from = machine.At(Load);
        await machine.Advance(4 * Hz);
        output.WriteLine($"linked {linked}: ball moved {machine.At(Load) - from}, paid {machine.Paid(Mouse):F2} J");
        if (linked) Assert.True(MathF.Abs(machine.At(Load).X - from.X) > 1.5f, $"the ball moved only {machine.At(Load) - from}"); // off the 3 m belt
        else Assert.InRange(Vector3.Distance(machine.At(Load), from), 0f, .05f);
    }

    // M4. The mouse works only as long as its stamina lasts: dragging a held Weight on a belt, a 20 J mouse gives 20 J and no more, and a
    // later knock no longer turns the wheel. A 400 J mouse runs again.
    [Theory]
    [InlineData(20f, false)]
    [InlineData(400f, true)]
    public async Task StaminaIsFinite(float stamina, bool runsAgain)
    {
        await using var machine = await Start([Placed(("run_seconds", 1f), ("stamina", stamina)), Slow(2, -.37f, .5f), Slow(3, .1f, 3.5f), Part("conveyor", Conveyor, new(0, 3, 4)),
            Part("weight", Load, new(0, 3.6f, 4), null, ("mass", 3f)), Part("wall", 8, new(.75f, 4, 4), Turn(Vector3.UnitY, 90)), Part("wall", 9, new(-.75f, 4, 4), Turn(Vector3.UnitY, 90))],
            Shaft(Mouse, Conveyor));
        var (_, first) = await Watch(machine, 3 * Hz);
        var spent = machine.Paid(Mouse);
        var (fed, second) = await Watch(machine, 3 * Hz);
        output.WriteLine($"{stamina} J: first run {first:F3} rad/s and {spent:F2} J, second {second:F3} rad/s, {fed.Count} feeds, {machine.Paid(Mouse):F2} J");
        Assert.True(first > 1f, $"precondition: the first run turned the wheel at {first} rad/s");
        Assert.True(machine.Paid(Mouse) <= stamina, $"a {stamina} J mouse paid {machine.Paid(Mouse)} J");
        Assert.Equal(runsAgain, second > 1f);
    }

    // M8. The lamp is gold while the mouse drives the wheel, and only then: a knock on a tired mouse, or on one that is switched off,
    // lights nothing (failure: a gold lamp over a wheel that stands still).
    [Theory]
    [InlineData(1f, 1f, true)]
    [InlineData(0f, 1f, false)]
    [InlineData(1f, 0f, false)]
    public async Task TheLampIsGoldOnlyWhileItDrivesTheWheel(float charge, float enabled, bool runs)
    {
        await using var machine = await Start([Placed(("initial_charge", charge), ("enabled", enabled)), Bowling(.5f)]);
        var (lit, fastest) = (false, 0f);
        await machine.Advance(2 * Hz, () =>
        {
            lit |= machine.Lit(Mouse, "Visual/Lamp");
            fastest = MathF.Max(fastest, MathF.Abs(machine.Spin(Mouse, 1).Z));
        });
        output.WriteLine($"charge {charge}, enabled {enabled}: lamp lit {lit}, fastest {fastest:F3} rad/s");
        Assert.Equal((runs, runs), (lit, fastest > Stopped));
        await machine.Advance(6 * Hz);
        Assert.False(machine.Lit(Mouse, "Visual/Lamp"), "the lamp stayed gold after the run");
    }

    // M5. It is no electrical part: a Battery cannot be wired to it.
    [Fact]
    public void ItHasNoElectricalSocket()
    {
        IWorkshopInstance[] parts = [Placed(), Part("battery", 2, new(-3, 3, 0)), Part("motor", 3, new(3, 3, 0))];
        RefusesConnection(parts, Feed(2, Mouse));
        RefusesConnection(parts, Feed(2, Mouse, input: "Drive"));
        RefusesConnection(parts, new(new(3), new PortId("Drive"), new(Mouse), new PortId("Drive"), WorkshopConnectionDomain.Mechanical));
    }

    // M6. Reset in the middle of a run stands the wheel still with its stamina back and no run left over; the saved machine runs the same way.
    [Fact]
    public async Task ResetMidRunLeavesNoStaleRun()
    {
        var authored = Scene([Placed(("run_seconds", 2f), ("speed", 5f), ("trigger_threshold", 1f), ("stamina", 50f), ("power", 30f), ("initial_charge", .5f)), Bowling(.5f),
            Part("conveyor", Conveyor, new(0, 3, 4))], Shaft(Mouse, Conveyor));
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        var full = machine.Source(Mouse).Remaining;
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(2 * Hz, () => machine.Spin(Mouse, 1).Z > 4f), $"run {run}: the wheel did not turn");
            Assert.True(machine.Source(Mouse).Remaining.Value < full.Value, "the run cost no stamina");
            await machine.Run.Reset();
            Assert.Equal((0f, false, full), (machine.Spin(Mouse, 1).Z, machine.Joint(Mouse).SupplyClosed, machine.Source(Mouse).Remaining));
            await machine.Run.Run();
            await machine.Advance(Hz / 4); // the ball has not landed yet
            Assert.InRange(MathF.Abs(machine.Spin(Mouse, 1).Z), 0f, Stopped);
        }
    }

    // M7. Each setting just outside its range is refused.
    [Fact]
    public void ValuesOutsideTheirRangesAreRefused()
    {
        foreach (var (key, low, high) in new[] { ("run_seconds", .4f, 12.1f), ("speed", -.1f, 12.1f), ("trigger_threshold", -.1f, 64.1f), ("stamina", 19f, 2001f), ("power", 9f, 121f), ("initial_charge", -.1f, 1.1f) })
        {
            RefusesValue("mouse_motor", key, low);
            RefusesValue("mouse_motor", key, high);
        }
    }

    // The lamp and the stamina marks are printed on the foot's front, the stripe that shows the turning on the belt wheel's.
    [Fact]
    public void TheMarkingsArePrinted() => AssertPrinted(godot, "mouse_motor",
        [("Visual/Lamp", new(0, 0, .36f), Vector3.UnitZ), .. Enumerable.Range(0, 4).Select(i => ($"Visual/Mark{i}", new Vector3(0, 0, .36f), Vector3.UnitZ)),
         ("Visual/Wheel/BeltMark", new(0, 0, .49f), Vector3.UnitZ)]);
}
