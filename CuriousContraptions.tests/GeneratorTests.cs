using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-233 Generator on the production Run, one test per row of its spec (docs/planning/elements/EL-233-generator.md §5). A
/// crank is a Battery and a Motor whose shaft turns the generator; its load is a Powered gate, which a supply opens and its spring closes,
/// or a second Motor. Shaft speeds are read at the generator's rotor.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class GeneratorTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Battery = 1, Crank = 2, Generator = 3, Load = 4, Reverser = 5, Conveyor = 6, Ball = 7;
    private const float Stopped = .1f;  // spec §5: a shaft that reads as standing still
    private const float Open = 1.2f, Shut = .1f; // of the gate's 1.55 m travel: a ball passes under it, or cannot

    private static WorkshopGenericInstance Placed(float x = 0, params (string, float)[] set) => Part("dynamo", Generator, new(x, 3, 0), null, set);
    private static WorkshopGenericInstance Gate() => Part("powered_gate", Load, new(3, 3, 0));
    private static IWorkshopInstance[] Cranked(params (string, float)[] set) =>
        [Part("battery", Battery, new(-6, 3, 0)), Part("motor", Crank, new(-3, 3, 0)), Placed(0, set), Gate()];
    private static readonly WorkshopConnection[] Chain = [Feed(Battery, Crank), Shaft(Crank, Generator), Feed(Generator, Load)];

    // Q1, Q6. A turned shaft opens the gate whichever way it turns, and the generator reads as supplying; with the shaft link removed the
    // same generator supplies nothing and the gate stays shut.
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task ATurnedShaftOpensAGateWhicheverWayItTurns(bool linked, bool reversed)
    {
        IWorkshopInstance[] parts = reversed ? [.. Cranked(), Part("reverse_transmission", Reverser, new(-1.5f, 5, 0))] : Cranked();
        WorkshopConnection[] wires = !linked ? [Chain[0], Chain[2]]
            : reversed ? [Chain[0], Shaft(Crank, Reverser), Shaft(Reverser, Generator), Chain[2]] : Chain;
        await using var machine = await Start(parts, wires);
        await machine.Advance(4 * Hz);
        output.WriteLine($"shaft {machine.Spin(Generator, 1).Z:F3} rad/s, gate {machine.Joint(Load).Coordinate:F3} m, paid {machine.Paid(Generator):F2} J");
        if (linked) Assert.True(reversed ? machine.Spin(Generator, 1).Z < -1f : machine.Spin(Generator, 1).Z > 1f, "the shaft does not turn as linked");
        Assert.Equal(linked, machine.Source(Generator).Available);
        if (linked) Assert.True(machine.Joint(Load).Coordinate > Open, $"the gate is open only {machine.Joint(Load).Coordinate} m");
        else Assert.InRange(machine.Joint(Load).Coordinate, -Shut, Shut);
    }

    // Q2. When what turns the shaft stops, so does the supply: the shaft runs down, the generator reads unavailable and the gate shuts
    // (failure: a generator that keeps a charge and holds the gate up after its shaft has stopped).
    [Fact]
    public async Task LosingTheShaftsDriveStopsWhatItSupplied()
    {
        await using var machine = await Start(Cranked(), Chain);
        Assert.True(await machine.Until(5 * Hz, () => machine.Joint(Load).Coordinate > Open), "precondition: the gate opened");
        await machine.Enable(Battery, false);
        Assert.True(await machine.Until(15 * Hz, () => MathF.Abs(machine.Spin(Generator, 1).Z) < Stopped && machine.Joint(Load).Coordinate < Shut),
            $"15 s after the drive stopped the shaft turns at {machine.Spin(Generator, 1).Z} rad/s and the gate is open {machine.Joint(Load).Coordinate} m");
        Assert.False(machine.Source(Generator).Available, "the stopped generator reads as supplying");
        var paid = machine.Paid(Generator);
        await machine.Advance(Hz);
        Assert.Equal(paid, machine.Paid(Generator));
    }

    /// <summary>The generator supplies a Motor whose Conveyor runs under a heavy Weight that a Wall holds back, so the belt drags for as long
    /// as it is supplied and the load goes on drawing.</summary>
    private static IWorkshopInstance[] DraggingLoad(float mass = 8f) => [Part("motor", Load, new(9, 5, 0)), Part("conveyor", Conveyor, new(0, 4, 4)),
        Part("weight", Ball, new(0, 4.6f, 4), null, ("mass", mass)), Part("wall", 8, new(.75f, 5, 4), Turn(Vector3.UnitY, 90)),
        Part("wall", 9, new(-.75f, 5, 4), Turn(Vector3.UnitY, 90))];

    // Q3. Electricity costs more shaft work than it returns, at both ends of the rating. The shaft's work is what the crank's Battery paid,
    // which also pays the bearings, so 0.8 of it bounds the output from above (failure: a generator that returns all it takes, or more).
    [Theory]
    [InlineData(10f, .5f)]
    [InlineData(240f, 8f)]
    public async Task TheOutputIsPaidForByTheShaft(float rating, float weight)
    {
        await using var machine = await Start([Part("battery", Battery, new(-6, 5, 0), null, ("power_limit", 480f)), Part("motor", Crank, new(-3, 5, 0)),
            Part("dynamo", Generator, new(6, 5, 0), null, ("power_limit", rating)), .. DraggingLoad(weight)], [.. Chain, Shaft(Load, Conveyor)]);
        await machine.Advance(10 * Hz);
        output.WriteLine($"{rating} W: battery paid {machine.Paid(Battery):F2} J, generator paid {machine.Paid(Generator):F2} J, " +
            $"shaft {machine.Spin(Generator, 1).Z:F2}, load {machine.Joint(Load).Speed:F2} rad/s, weight at {machine.At(Ball)}");
        Assert.True(machine.Paid(Generator) > 10f, $"precondition: the load drew only {machine.Paid(Generator)} J");
        Assert.True(machine.Paid(Generator) <= .8f * machine.Paid(Battery), $"{machine.Paid(Generator)} J came out for {machine.Paid(Battery)} J");
        Assert.True(machine.Paid(Generator) <= rating * 10f, $"a {rating} W generator paid {machine.Paid(Generator)} J in 10 s");
    }

    // Q4. A Motor and the generator it turns cannot keep each other going. At rest the pair never starts. A Tennis ball that falls past the
    // rotor's edge kicks it round fast enough to generate, and the pair still runs down and stops, also at the highest efficiency a player
    // can set (failure: a loop that pays itself, which runs up to the Motor's 6 rad/s and stays there).
    [Theory]
    [InlineData(.8f, true)]
    [InlineData(.95f, true)]
    [InlineData(.95f, false)]
    public async Task AMotorAndTheGeneratorItTurnsCannotKeepEachOtherGoing(float efficiency, bool kicked)
    {
        IWorkshopInstance[] pair = [Part("motor", Crank, new(-3, 3, 0)), Placed(0, ("efficiency", efficiency))];
        if (kicked) pair = [.. pair, Part("tennis", Ball, new(-.35f, 6, .7f), null, ("mass", 5f))];
        await using var machine = await Start(pair, Shaft(Crank, Generator), Feed(Generator, Crank));
        float Shafted() => MathF.Abs(machine.Spin(Generator, 1).Z);
        if (kicked) Assert.True(await machine.Until(5 * Hz, () => machine.Source(Generator).Available), $"precondition: the kick turned the shaft at {Shafted()} rad/s");
        var kick = Shafted();
        await machine.Advance(Hz / 4);
        var after = Shafted();
        await machine.Advance(15 * Hz);
        output.WriteLine($"kick {kick:F3}, after 0.25 s {after:F3}, end {Shafted():F4} rad/s, paid {machine.Paid(Generator):F3} J");
        Assert.True(Shafted() < Stopped, $"the pair still turns at {Shafted()} rad/s after 15 s");
        Assert.False(machine.Source(Generator).Available, "the stopped pair still generates");
        Assert.True(kicked == machine.Paid(Generator) > 0f, $"the generator paid {machine.Paid(Generator)} J");
    }

    /// <summary>A Fan blows on a Windmill, which turns the generator; a slow Motor that the generator supplies turns a Conveyor carrying a
    /// ball. The Fan and Windmill stand as the Windmill's own tests place them.</summary>
    private static WorkshopConstruction WindPower(bool wired) => Scene(
        [FanIntegrationTests.Fan(), WindmillIntegrationTests.Windmill(), Part("dynamo", Generator, new(6, 5, 0)),
            Part("motor", Load, new(9, 5, 0), null, ("speed", 3f), ("torque", 1f)), Part("conveyor", Conveyor, new(0, 4, 4)),
            Part("ball", Ball, new(0, 4.46f, 4))],
        wired ? [Shaft(2, Generator), Feed(Generator, Load), Shaft(Load, Conveyor)] : [Shaft(2, Generator), Shaft(Load, Conveyor)]);

    // Q7. Wind carries a ball through two conversions: with the wire to the Motor the ball rides off the Conveyor; without it the ball stays.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WindCarriesABallThroughTwoConversions(bool wired)
    {
        await using var machine = await Start(WindPower(wired));
        var from = machine.At(Ball);
        await machine.Advance(10 * Hz);
        var carried = MathF.Abs(machine.At(Ball).X - from.X);
        output.WriteLine($"wired {wired}: ball carried {carried:F3} m, shaft {machine.Spin(Generator, 1).Z:F3} rad/s, generator paid {machine.Paid(Generator):F3} J");
        if (wired) Assert.True(carried > 1.5f, $"the ball moved only {carried} m"); // past the end of the 3 m belt from its middle
        else Assert.InRange(carried, 0f, .05f);
    }

    // Q5. The shaft feels the load: a Windmill turns the generator less than two thirds as fast while the generator drags a held Weight as
    // with the wire removed (failure: electricity that costs the shaft nothing, which leaves the two speeds equal).
    [Fact]
    public async Task AnElectricalLoadBrakesTheShaft()
    {
        async Task<float> Shafted(bool wired)
        {
            WorkshopConnection[] shafts = [Shaft(2, Generator), Shaft(Load, Conveyor)];
            await using var machine = await Start([FanIntegrationTests.Fan(), WindmillIntegrationTests.Windmill(), Part("dynamo", Generator, new(6, 5, 0)), .. DraggingLoad()],
                wired ? [.. shafts, Feed(Generator, Load)] : shafts);
            await machine.Advance(8 * Hz);
            var turned = 0f;
            await machine.Advance(4 * Hz, () => turned += MathF.Abs(machine.Spin(Generator, 1).Z) / (4 * Hz));
            output.WriteLine($"wired {wired}: shaft {turned:F3} rad/s, load {machine.Joint(Load).Speed:F3} rad/s, paid {machine.Paid(Generator):F2} J");
            return turned;
        }
        var (loaded, free) = (await Shafted(true), await Shafted(false));
        Assert.True(loaded < free * 2 / 3, $"the loaded shaft turns at {loaded} rad/s, the free one at {free}");
    }

    // Q8. Reset stands the rotor still and the machine runs again as before; the saved machine, with its settings, does the same.
    [Fact]
    public async Task ResetAndASaveKeepTheMachine()
    {
        var authored = Scene(Cranked(("power_limit", 90f), ("max_torque", 14f), ("cut_in", 2f), ("efficiency", .7f)), Chain);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(5 * Hz, () => machine.Joint(Load).Coordinate > Open), $"run {run}: the gate did not open");
            await machine.Run.Reset();
            Assert.Equal((0f, 0f, false), (machine.Spin(Generator, 1).Z, machine.Source(Generator).ShaftCollected.Value, machine.Source(Generator).Available));
            await machine.Run.Run();
        }
    }

    // Q9. A wire of the wrong kind to either socket, and each setting just outside its range, is refused.
    [Fact]
    public void WrongConnectionsAndSettingsAreRefused()
    {
        IWorkshopInstance[] parts = [Placed(), Part("switch", 1, new(-3, 3, 0)), Part("motor", 2, new(3, 3, 0)), Part("battery", 5, new(6, 3, 0))];
        RefusesConnection(parts, Signal(1, Generator, input: "DriveIn"));
        RefusesConnection(parts, Feed(5, Generator, input: "DriveIn"));
        RefusesConnection(parts, new(new(2), new PortId("Drive"), new(Generator), new PortId("Supply"), WorkshopConnectionDomain.Mechanical));
        foreach (var (key, low, high) in new[] { ("power_limit", 9f, 241f), ("max_torque", .9f, 21f), ("cut_in", .4f, 5.1f), ("efficiency", .05f, 1f) })
        {
            RefusesValue("dynamo", key, low);
            RefusesValue("dynamo", key, high);
        }
    }

    // The lamp and the rotor's stripe are printed on their faces.
    [Fact]
    public void TheMarkingsArePrinted() => AssertPrinted(godot, "dynamo",
        ("Visual/Lamp", new(0, 0, .43f), Vector3.UnitZ), ("Visual/Rotor/Stripe", new(0, 0, .605f), Vector3.UnitZ));
}
