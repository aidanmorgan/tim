using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-222 Flipper on the production Run, one test per row of its spec (docs/planning/elements/EL-222-pinball-flipper.md §5). One
/// Battery pays; a second one is the strike command, so each can be switched on its own.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class FlipperTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Battery = 1, Command = 2, Bat = 3, Ball = 4, Extra = 5;
    private const float Raised = .873f;     // the upper stop, 50°
    private const float Same = .05f;        // spec §5: an angle that reads as unchanged (rad)

    private static WorkshopGenericInstance Placed(params (string, float)[] set) => Part("flipper", Bat, new(0, 3, 0), null, set);
    private static IWorkshopInstance[] Supplies() => [Part("battery", Battery, new(-3, 3, 0)), Part("battery", Command, new(-6, 3, 0))];
    private static readonly WorkshopConnection Supplied = Feed(Battery, Bat), Commanded = Feed(Command, Bat, input: "StrikeIn");
    private const float Top = 3.18f;        // the bat's level upper edge
    /// <summary>A ball resting on the level bat, <paramref name="along"/> metres from the pivot.</summary>
    private static WorkshopGenericInstance Resting(float along, string ball = "ball", float radius = .34f) => Part(ball, Ball, new(along, Top + radius, 0));

    private async Task<(float Angle, float Ball)> Strike(float along, bool paid = true, bool struck = true, params (string, float)[] set)
    {
        WorkshopConnection[] wires = [.. paid ? [Supplied] : Array.Empty<WorkshopConnection>(), .. struck ? [Commanded] : Array.Empty<WorkshopConnection>()];
        await using var machine = await Start([.. Supplies(), Placed(set), Resting(along)], wires);
        var (angle, fastest) = (0f, 0f);
        await machine.Advance(Hz * 3 / 4, () =>
        {
            angle = MathF.Max(angle, machine.Joint(Bat).Coordinate);
            if (machine.Velocity(Ball).Y > 0) fastest = MathF.Max(fastest, machine.Velocity(Ball).Length()); // thrown, not falling
        });
        output.WriteLine($"ball at {along} m, paid {paid}, struck {struck}: bat {angle:F3} rad, ball {fastest:F3} m/s, battery {machine.Paid(Battery):F2} J, command {machine.Paid(Command):F2} J");
        Assert.True(.5f * fastest * fastest <= machine.Paid(Battery) + .5f, $"the 1 kg ball took {.5f * fastest * fastest} J of the {machine.Paid(Battery)} J paid");
        Assert.Equal(0f, machine.Paid(Command));
        return (angle, fastest);
    }

    // F1. A command with supply throws the ball resting on the bat; a command alone or a supply alone moves nothing.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ACommandWithSupplyStrikes(bool paid, bool struck)
    {
        var (angle, ball) = await Strike(.8f, paid, struck);
        if (paid && struck)
        {
            Assert.InRange(angle, Raised - Same, Raised + Same);
            Assert.True(ball > 2f, $"the ball left at only {ball} m/s");
        }
        else Assert.InRange(angle, -Same, Same);
    }

    // F10. What a player sees on the default settings and a default Battery: one strike throws a ball lying near the tip into the air. The
    // two light ones rise clearly higher than the .65 m that the bat itself carries that spot (failure: a push and no hit, which ends at
    // .65 m; the floor stands midway to a real throw); the Bowling ball visibly rises (failure: a bat that it holds down, as at 5 rad/s on
    // this Battery).
    [Theory]
    [InlineData("tennis", .25f, .75f)]
    [InlineData("ball", .34f, .75f)]
    [InlineData("bowling", .28f, .2f)]
    public async Task OneStrikeThrowsARestingBall(string ball, float radius, float least)
    {
        await using var machine = await Start([.. Supplies(), Placed(), Resting(.85f, ball, radius)], Supplied, Commanded);
        var (from, highest) = (machine.At(Ball).Y, float.MinValue);
        await machine.Advance(Hz, () => highest = MathF.Max(highest, machine.At(Ball).Y));
        output.WriteLine($"{ball}: rose {highest - from:F3} m");
        Assert.True(highest - from > least, $"the {ball} rose only {highest - from} m");
    }

    // F11. Upside down the bat hangs a little open under its own weight, too little to read as a strike, and a strike still throws it to the
    // stop (failure: a spring too weak to bring the bat home, which left it 25° open).
    [Fact]
    public async Task UpsideDownItStaysNearHomeAndStillStrikes()
    {
        await using var machine = await Start([.. Supplies(), Part("flipper", Bat, new(0, 3, 0), Turn(Vector3.UnitZ, 180))], Supplied, Commanded);
        await machine.Enable(Command, false);
        await machine.Advance(3 * Hz);
        output.WriteLine($"hangs {machine.Joint(Bat).Coordinate:F3} rad open");
        Assert.InRange(machine.Joint(Bat).Coordinate, 0f, Raised / 3);
        await machine.Enable(Command, true);
        await machine.Advance(Hz);
        Assert.InRange(machine.Joint(Bat).Coordinate, Raised - Same, Raised + Same);
    }

    // F1, settings. On a default Battery both ends of the speed range still lift the ball to the stop, and the strongest Battery makes the
    // fastest setting throw it at least half as high again, both against the default Battery and against the default setting (failure: a
    // setting that does nothing, that leaves the bat stuck, or that never makes a strike stronger).
    [Fact]
    public async Task EverySpeedLiftsTheBallAndAStrongerBatteryThrowsItHigher()
    {
        async Task<float> Risen(float speed, float watts)
        {
            await using var machine = await Start([Part("battery", Battery, new(-3, 3, 0), null, ("power_limit", watts)), Supplies()[1],
                Placed(("strike_speed", speed)), Resting(.8f)], Supplied, Commanded);
            var (from, highest, angle) = (machine.At(Ball).Y, float.MinValue, 0f);
            await machine.Advance(Hz, () => (highest, angle) = (MathF.Max(highest, machine.At(Ball).Y), MathF.Max(angle, machine.Joint(Bat).Coordinate)));
            output.WriteLine($"{speed} rad/s on {watts} W: bat {angle:F3} rad, ball rose {highest - from:F3} m, paid {machine.Paid(Battery):F2} J");
            Assert.InRange(angle, Raised - Same, Raised + Same);
            return highest - from;
        }
        await Risen(2f, 120f);
        var (weak, usual, strong) = (await Risen(8f, 120f), await Risen(3f, 480f), await Risen(8f, 480f));
        Assert.True(strong > 1.5f * weak, $"the ball rose {weak} m on the default Battery and {strong} m on the strongest");
        Assert.True(strong > 1.5f * usual, $"on the strongest Battery the ball rose {usual} m at 3 rad/s and {strong} m at 8 rad/s");
    }

    // F5. Aim: where the ball lies decides how high it goes. A light ball near the tip rises at least half as high again as one near the hinge.
    [Fact]
    public async Task TipHitsOutpaceHingeHits()
    {
        async Task<float> Thrown(float along)
        {
            await using var machine = await Start([.. Supplies(), Placed(), Resting(along, "tennis", .25f)], Supplied, Commanded);
            var (from, highest) = (machine.At(Ball).Y, float.MinValue);
            await machine.Advance(Hz, () => highest = MathF.Max(highest, machine.At(Ball).Y));
            output.WriteLine($"{along} m from the pivot: ball rose {highest - from:F3} m");
            return highest - from;
        }
        var (hinge, tip) = (await Thrown(.3f), await Thrown(.95f));
        Assert.True(tip > 1.5f * hinge, $"the tip threw the ball {tip} m up, the hinge {hinge} m");
    }

    // F3. While the command is held the bat stays up; when the supply goes, or the command, it comes back to rest.
    [Theory]
    [InlineData(Battery)]
    [InlineData(Command)]
    public async Task ItHoldsUntilThePowerOrTheCommandGoes(ulong cut)
    {
        await using var machine = await Start([.. Supplies(), Placed()], Supplied, Commanded);
        await machine.Advance(Hz);
        await machine.Advance(2 * Hz, () => Assert.InRange(machine.Joint(Bat).Coordinate, Raised - Same, Raised + Same));
        await machine.Enable(cut, false);
        await machine.Advance(2 * Hz);
        Assert.InRange(machine.Joint(Bat).Coordinate, -Same, Same);
        Assert.InRange(machine.Joint(Bat).Speed, -Same, Same);
    }

    // F4. A slab over the sweep stops the bat at it, and the blocked drive draws next to nothing: under 1.2 J in a second, against the
    // 120 J the same drive draws when it turns (failure: a blocked flipper that drains its Battery as if it swung).
    [Fact]
    public async Task ABlockedBatStopsAndIsNotChargedAsIfItSwung()
    {
        await using var machine = await Start([.. Supplies(), Placed(), Part("wall", Extra, new(1.1f, 3.6f, 0), Turn(Vector3.UnitX, 90), ("width", 1f), ("height", 1f))], Supplied, Commanded);
        await machine.Advance(Hz);
        var (angle, paid) = (machine.Joint(Bat).Coordinate, machine.Paid(Battery));
        Assert.InRange(angle, .1f, Raised / 2);
        await machine.Advance(Hz, () => Assert.InRange(machine.Joint(Bat).Coordinate, angle - Same, angle + Same));
        output.WriteLine($"blocked at {angle:F3} rad, drew {machine.Paid(Battery) - paid:F3} J in 1 s");
        Assert.True(machine.Paid(Battery) - paid < 1.2f, $"the blocked bat drew {machine.Paid(Battery) - paid} J in a second");
    }

    // A table that falls 15° toward +Z, with the flipper standing on it so that the raised bat lies across the slope and the lowered one
    // points down it. A ball starts up the slope from the bat.
    private static readonly Quaternion Slope = Turn(Vector3.UnitX, 15);
    private static Vector3 OnTable(float across, float above, float down) => new Vector3(0, 3, 0) + Vector3.Transform(new(across, above, down), Slope);
    private static IWorkshopInstance[] Table() => [.. Supplies(),
        Part("wall", Extra, OnTable(0, -.125f, 0), Slope * Turn(Vector3.UnitX, 90), ("width", 8f), ("height", 6f)),
        Part("flipper", Bat, OnTable(0, .41f, 0), Slope * Turn(Vector3.UnitY, -45) * Turn(Vector3.UnitX, -90)), Part("ball", Ball, OnTable(.55f, .34f, -1.5f))];
    private static float Down(Machine machine) => Vector3.Dot(machine.At(Ball) - OnTable(0, 0, 0), Vector3.Transform(Vector3.UnitZ, Slope));

    // F2. The raised bat stops a rolling ball and holds it for as long as the command is held; released, it lets the ball by.
    [Fact]
    public async Task AHeldCommandHoldsTheBall()
    {
        await using var machine = await Start(Table(), Supplied, Commanded);
        await machine.Advance(3 * Hz);
        output.WriteLine($"held at {Down(machine):F3} m down the table, bat {machine.Joint(Bat).Coordinate:F3} rad");
        Assert.InRange(Down(machine), -1f, 0f);
        await machine.Enable(Command, false);
        await machine.Advance(3 * Hz);
        output.WriteLine($"released: {Down(machine):F3} m down the table");
        Assert.True(Down(machine) > 1f, $"the released ball is {Down(machine)} m down the table");
    }

    // F6, F7. A dropped ball starts a Delay, which starts a Hold timer, which strikes for a quarter of a second. Only the well-timed strike
    // sends the ball back up the table; an early one, a late one and one whose Delay is unwired let it by.
    [Theory]
    [InlineData(.1f, true, false)]
    [InlineData(.75f, true, true)]
    [InlineData(1.6f, true, false)]
    [InlineData(.75f, false, false)]
    public async Task TimingDecidesTheShot(float delay, bool wired, bool returned)
    {
        IWorkshopInstance[] parts = [.. Table()[..1], .. Table()[2..], .. Struck(20, 21, new(-6, 1, -4)), Part("delay", 22, new(-9, 1, -4), null, ("delay_seconds", delay)),
            Part("hold_timer", 23, new(-9, 3, -4), null, ("hold_seconds", .25f))];
        WorkshopConnection[] wires = [Supplied, Feed(Battery, 23), Feed(23, Bat, input: "StrikeIn"), Signal(22, 23), .. wired ? [Signal(21, 22)] : Array.Empty<WorkshopConnection>()];
        await using var machine = await Start(parts, wires);
        var fastest = 0f;
        var before = Down(machine);
        await machine.Advance(5 * Hz / 2, () =>
        {
            fastest = MathF.Max(fastest, before - Down(machine));
            before = Down(machine);
        });
        output.WriteLine($"delay {delay}, wired {wired}: up the table at {fastest * Hz:F3} m/s, ends {Down(machine):F3} m down it");
        if (returned) Assert.True(fastest * Hz > 1f, $"the ball went up the table at only {fastest * Hz} m/s");
        else Assert.True(Down(machine) > 1f, $"the ball ended {Down(machine)} m down the table");
    }

    // F8. Reset lowers the bat with nothing left over, and the saved machine strikes the same way.
    [Fact]
    public async Task ResetAndASaveKeepTheMachine()
    {
        var authored = Scene([.. Supplies(), Placed(("strike_speed", 4f)), Resting(.8f)], Supplied, Commanded);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(Hz, () => machine.Joint(Bat).Coordinate > Raised - Same), $"run {run}: the bat did not strike");
            await machine.Run.Reset();
            Assert.Equal((0f, 0f, false), (machine.Joint(Bat).Coordinate, machine.Joint(Bat).Speed, machine.Joint(Bat).SupplyClosed));
            await machine.Run.Run();
        }
    }

    // F9. A wire of the wrong kind and a setting just outside its range are refused.
    [Fact]
    public void WrongConnectionsAndSettingsAreRefused()
    {
        IWorkshopInstance[] parts = [Placed(), Part("switch", Battery, new(-3, 3, 0)), Part("motor", Command, new(-6, 3, 0))];
        RefusesConnection(parts, Signal(Battery, Bat, input: "StrikeIn"));
        RefusesConnection(parts, new(new(Command), new PortId("Drive"), new(Bat), new PortId("PowerIn"), WorkshopConnectionDomain.Mechanical));
        RefusesValue("flipper", "strike_speed", 1.9f);
        RefusesValue("flipper", "strike_speed", 8.1f);
    }

    // The lamp is printed on the front post.
    [Fact]
    public void TheMarkingsArePrinted() => AssertPrinted(godot, "flipper", ("Visual/Lamp", new(0, 0, .37f), Vector3.UnitZ));
}
