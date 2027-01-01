using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-095 Ball blaster on the production Run, one test per row of its spec (docs/planning/elements/EL-095-toy-revolver.md §5).</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class ToyRevolverTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Blaster = 1, Ball = 2, Trigger = 3, Striker = 4, Power = 5, Barrier = 6, Second = 7;
    private static readonly Vector3 Stand = new(0, Bench + 1.03f, 0);
    private static readonly Quaternion Up = Turn(Vector3.UnitZ, 90);

    private static FiniteWorkActuatorRead Work(Machine machine) => machine.Run.Committed.FiniteWorkActuators[0];
    private static float Ready(Machine machine) => machine.Run.Committed.EnergyStores[0].Energy.Value;

    /// <summary>How many of the six dots on its grip are lit.</summary>
    private static int DotsLit(Machine machine) => Enumerable.Range(0, 6).Count(dot => machine.Lit(Blaster, $"Visual/Dot{dot}"));

    /// <summary>A ball that lies at the back of the barrel.</summary>
    private static WorkshopGenericInstance Loaded(string ball, float radius, Quaternion turn) =>
        Part(ball, Ball, Stand + Vector3.Transform(new(-.499f + radius, turn == Up ? 0 : -.279f + radius, 0), turn));

    /// <summary>The blaster and an Impact switch that a ball strikes after it has fallen so far.</summary>
    private static WorkshopConstruction Struck(float fall, Quaternion turn, WorkshopGenericInstance[] others, params (string Key, float Value)[] set)
    {
        var at = new Vector3(-6, Bench + 1, 0);
        return Scene([Part("toy_revolver", Blaster, Stand, turn, set), Part("switch", Trigger, at), Part("ball", Striker, at + new Vector3(0, fall, 0)), .. others],
            Signal(Trigger, Blaster));
    }

    // A1, A10. One signal shoots the loaded ball along the barrel; the lighter Baseball leaves faster. Twice over a Reset and after a load.
    [Theory]
    [InlineData("tennis", .25f, 5.8f, 7.2f)] // 8 J in .35 kg: 6.8 m/s
    [InlineData("baseball", .26f, 9f, 10.8f)] // 8 J in .15 kg: 10.3 m/s
    public async Task ASignalShootsTheLoadedBall(string ball, float radius, float least, float most)
    {
        await using var machine = await Start(Reloaded(Struck(5, Quaternion.Identity, [Loaded(ball, radius, Quaternion.Identity)])));
        for (var run = 0; run < 2; run++)
        {
            var fastest = Vector3.Zero;
            Assert.True(await machine.Until(4 * Hz, () =>
            {
                if (machine.Velocity(Ball).X > fastest.X) fastest = machine.Velocity(Ball);
                return machine.At(Ball).X > 1.5f;
            }), $"run {run}: {Work(machine).LastResult}, the ball is at {machine.At(Ball)}");
            output.WriteLine($"{ball}: {fastest}");
            Assert.InRange(fastest.X, least, most);
            Assert.InRange(new Vector2(fastest.Y, fastest.Z).Length(), 0f, .5f);
            Assert.Equal(1u, Work(machine).OccurrenceCount);
            await machine.Run.Reset();
            await machine.Run.Run();
        }
    }

    // A2, A3, A6, A7, A8. A signal shoots nothing, and none comes later, when the barrel is empty, when the ball is too wide for it, when it is
    // not charged or not yet, when something stands before its mouth, and when a second ball lies in the barrel. That one jams it: nothing the
    // blaster does moves either ball.
    [Theory]
    [InlineData("nothing", 5f, 16f, 1f, 1f, FiniteWorkRequestResult.Empty)]
    [InlineData("ball", 5f, 16f, 1f, 1f, FiniteWorkRequestResult.Empty)]
    [InlineData("tennis", 5f, 16f, 0f, 1f, FiniteWorkRequestResult.Uncharged)]
    [InlineData("tennis", 5f, 16f, 1f, 0f, FiniteWorkRequestResult.Uncharged)]
    [InlineData("tennis", 2f, 4f, 1f, 1f, FiniteWorkRequestResult.Uncharged)] // charging at 4 W it is ready only after two seconds
    [InlineData("wall", 5f, 16f, 1f, 1f, FiniteWorkRequestResult.Obstructed)]
    [InlineData("two", 5f, 16f, 1f, 1f, FiniteWorkRequestResult.Ambiguous)] // a second ball lies on the first
    [InlineData("second", 15f, 16f, 1f, 1f, FiniteWorkRequestResult.Ambiguous)] // a second ball comes in at the mouth and has come to rest on the first
    public async Task ItShootsOnlyAReadyBall(string what, float fall, float power, float charge, float enabled, FiniteWorkRequestResult answer)
    {
        WorkshopGenericInstance[] others = what switch
        {
            "nothing" => [],
            "ball" => [Part("ball", Ball, Stand + new Vector3(0, .85f, 0))], // on the mouth of the raised barrel
            "wall" => [Loaded("tennis", .25f, Up), Part("wall", Barrier, Stand + new Vector3(0, .61f, 0), Turn(Vector3.UnitX, 90), ("width", 1), ("height", 1), ("thickness", .12f))],
            "two" => [Loaded("tennis", .25f, Up), Part("tennis", Second, Stand + new Vector3(0, .252f, 0))],
            "second" => [Loaded("tennis", .25f, Up), Part("tennis", Second, Stand + new Vector3(0, .85f, 0))],
            _ => [Loaded(what, .25f, Up)]
        };
        await using var machine = await Start(Struck(fall, Up, others, ("initial_charge", charge), ("enabled", enabled), ("charge_power", power)));
        Assert.True(await machine.Until(3 * Hz, () => Work(machine).LastResult.HasValue), "no signal came");
        Assert.Equal(answer, Work(machine).LastResult);
        await machine.Advance(3 * Hz);
        Assert.Equal(0u, Work(machine).OccurrenceCount);
        Assert.Equal(charge > 0 && enabled > 0 ? 8f : 0f, Ready(machine), .1f);
    }

    // A4, A4b. Pointing up, it catches the ball again and shoots it six times, which takes what it holds; with 98 J it shoots twelve times, with 8 J once.
    [Theory]
    [InlineData(8f, 1u)]
    [InlineData(50f, 6u)]
    [InlineData(98f, 12u)]
    public async Task ItHoldsEnoughForSoManyShots(float magazine, uint shots)
    {
        await using var machine = await Start([Part("toy_revolver", Blaster, Stand, Up, ("magazine", magazine)), Loaded("tennis", .25f, Up),
            Part("clock", Trigger, Stand + new Vector3(-4, 0, 0), null, ("interval_seconds", .5f)), Part("battery", Power, Stand + new Vector3(-7, 0, 0))],
            Feed(Power, Trigger), Signal(Trigger, Blaster));
        var (ready, most) = (false, 0);
        Assert.True(await machine.Until(60 * Hz, () =>
        {
            ready |= machine.Lit(Blaster, "Visual/Lamp");
            most = Math.Max(most, DotsLit(machine));
            return Work(machine).OccurrenceCount == shots;
        }), $"{Work(machine).OccurrenceCount} shots, {Work(machine).LastResult}, ball {machine.At(Ball)}");
        output.WriteLine($"{shots} shots after {machine.Run.Committed.Tick}, {most} dots at most");
        Assert.True(ready, "the lamp never showed that it was ready");
        Assert.True(most >= 5, $"{most} dots were lit"); // the charge of the first shot may already have put one out
        await machine.Advance(5 * Hz);
        Assert.Equal(0, DotsLit(machine));
        Assert.False(machine.Lit(Blaster, "Visual/Lamp"));
        Assert.Equal((shots, FiniteWorkRequestResult.Uncharged), (Work(machine).OccurrenceCount, Work(machine).LastResult));
        Assert.InRange(machine.Source(Blaster).Remaining.Value, 0f, .1f); // the last two joules go into the store of the shot that never comes
    }

    // A9. Values outside their ranges are refused, and so is a power wire where the signal goes.
    [Fact]
    public void WrongSettingsAndConnectionsAreRefused()
    {
        RefusesValue("toy_revolver", "magazine", 7.9f);
        RefusesValue("toy_revolver", "magazine", 98.1f);
        RefusesValue("toy_revolver", "charge_power", 3.9f);
        RefusesValue("toy_revolver", "charge_power", 32.1f);
        RefusesValue("toy_revolver", "initial_charge", 1.1f);
        RefusesValue("toy_revolver", "enabled", 2f);
        RefusesConnection([Part("toy_revolver", Blaster, Stand), Part("battery", Power, Stand + new Vector3(3, 0, 0))], Feed(Power, Blaster, input: "ActivationIn"));
    }

    // A13. The six dots are printed on the front of the grip.
    [Fact]
    public void TheDotsArePrinted() => AssertPrinted(godot, "toy_revolver",
        [.. Enumerable.Range(0, 6).Select(dot => ($"Visual/Dot{dot}", new Vector3(0, 0, .125f), Vector3.UnitZ))]);
}
