using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>EL-059 Weight tray on the real Run, one test per acceptance row of docs/planning/elements/EL-059-weight-tray.md section 5. The tray
/// (1) stands on the bench and switches a Powered gate (3) from a Battery (2), with a Signal lamp (4) on its level.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class WeightTrayTests(NativeSceneFixture godot)
{
    private static readonly Vector3 Tray = new(0, PlayRun.Bench + .22f, 0);
    private const float Face = .08f, Bowling = .28f, Basketball = .34f;
    private const float Shut = .2f, Open = 1.3f; // the gate's blade travel, as PressurePlateTests reads it

    // T1. A Bowling ball (4 kg) loads the default 2 kg tray and opens the gate; a Basketball (1 kg) is too light and does not.
    [Theory]
    [InlineData("bowling", Bowling, ContactLoadPhase.Loaded)]
    [InlineData("ball", Basketball, ContactLoadPhase.Underweight)]
    public async Task AHeavyBallLoadsTheTrayAndOpensItsGate(string part, float radius, ContactLoadPhase phase)
    {
        await using var run = await WorkshopIntegrationHarness.Running(Circuit(2f, InPan(part, 5, 0, radius, 0)));
        Assert.Equal(ContactLoadPhase.Empty, Load(run).Phase);
        await run.Advance(5 * PlayRun.Hz);
        Assert.Equal(phase, Load(run).Phase);
        if (phase == ContactLoadPhase.Loaded) Assert.True(Travel(run) > Open, $"gate travel {Travel(run)}");
        else Assert.InRange(Travel(run), 0f, Shut);
    }

    // T2. The named outcome: a ball resting against the outside of the rim weighs nothing, alone or beside a Basketball in the pan that its
    // 4 kg would carry over the threshold. Defect: a load found by nearness or by any touch of the tray.
    [Theory]
    [InlineData(false, ContactLoadPhase.Empty)]
    [InlineData(true, ContactLoadPhase.Underweight)]
    public async Task ABallBesideTheTrayContributesNothing(bool withOneInside, ContactLoadPhase phase)
    {
        IWorkshopInstance[] beside = [PlayRun.Part("bowling", 5, new(.78f + Bowling, PlayRun.Bench + Bowling, 0))];
        await using var run = await WorkshopIntegrationHarness.Running(Circuit(4.5f, withOneInside ? [.. beside, InPan("ball", 6, 0, Basketball, 0)] : beside));
        var ever = false;
        await run.Until(5 * PlayRun.Hz, () => { ever |= run.Switched(1); return false; });
        Assert.False(ever);
        Assert.Equal(phase, Load(run).Phase);
        Assert.InRange(run.Position(5).X, .78f + Bowling - .01f, .78f + Bowling + .01f); // still touching the rim
    }

    // T3 and T4. The masses on the pan add up, and a load equal to the minimum counts. One step of f32 above it does not: the threshold's own
    // definition. Two Bowling balls are 8 kg.
    [Fact]
    public async Task TheMassesAddUpAndTheThresholdIsInclusive()
    {
        Assert.Equal(ContactLoadPhase.Loaded, await Settled(4f, InPan("bowling", 5, 0, Bowling, 0)));
        Assert.Equal(ContactLoadPhase.Underweight, await Settled(MathF.BitIncrement(4f), InPan("bowling", 5, 0, Bowling, 0)));
        Assert.Equal(ContactLoadPhase.Underweight, await Settled(8f, InPan("bowling", 5, 0, Bowling, 0)));
        Assert.Equal(ContactLoadPhase.Loaded, await Settled(8f, InPan("bowling", 5, -.3f, Bowling, 0), InPan("bowling", 6, .3f, Bowling, 0)));
    }

    // T5. What the rim is for: a Bowling ball rolling in at about a metre a second is stopped, held and weighed throughout. On a Pressure
    // plate at the same height it rolls across and off, and the level drops. Defect: a rim with no collider.
    [Fact]
    public async Task ARollingBallIsHeldAndWeighed()
    {
        Assert.Equal((true, true), await RollsOnto("weight_tray"));
        Assert.Equal((true, false), await RollsOnto("pressure_plate"));
    }

    // T6. Only what touches the pan counts: two Dominoes (0.4 kg each) side by side are 0.8 kg, and stacked only the lower one is weighed. A
    // ball in the corner touches the pan and two rims and is still one 4 kg ball.
    [Fact]
    public async Task OnlyDirectFloorContactCounts()
    {
        var flat = PlayRun.Turn(Vector3.UnitZ, 90);
        IWorkshopInstance Tile(ulong id, float height, float z) => PlayRun.Part("domino", id, Tray + new Vector3(0, Face + height, z), flat);
        Assert.Equal(ContactLoadPhase.Loaded, await Settled(.5f, Tile(5, .125f, -.34f), Tile(6, .125f, .34f)));
        Assert.Equal(ContactLoadPhase.Underweight, await Settled(.5f, Tile(5, .125f, 0), Tile(6, .437f, 0))); // on its raised pips
        Assert.Equal(ContactLoadPhase.Loaded, await Settled(4f, InPan("bowling", 5, .42f, Bowling, .42f)));
        Assert.Equal(ContactLoadPhase.Underweight, await Settled(4.5f, InPan("bowling", 5, .42f, Bowling, .42f)));
    }

    // T13. A 4 kg Weight standing on the rim's top presses straight down on the tray without touching the pan, and is not weighed; standing in
    // the pan it is. Defect: a sensor that takes any upward contact with the tray as its load.
    [Theory]
    [InlineData(.74f, .18f, ContactLoadPhase.Empty)]
    [InlineData(0f, Face, ContactLoadPhase.Loaded)]
    public async Task ALoadStandingOnTheRimAloneIsNotWeighed(float x, float height, ContactLoadPhase phase)
    {
        var stands = Tray + new Vector3(x, height, 0);
        await using var run = await WorkshopIntegrationHarness.Running(Circuit(2f, PlayRun.Part("weight", 5, stands, null, ("mass", 4f))));
        var placed = run.Position(5);
        var ever = false;
        await run.Until(3 * PlayRun.Hz, () => { ever |= Load(run).Phase == ContactLoadPhase.Loaded; return false; });
        Assert.Equal((phase, phase == ContactLoadPhase.Loaded), (Load(run).Phase, ever));
        Assert.InRange(Vector3.Distance(run.Position(5), placed), 0f, .01f); // it still stands where it was put
    }

    // T14. A Pool ball dropped 3 m bounces clear of the pan for longer than the level is held, so the level comes on, goes off and comes on
    // again to stay. A Bowling ball barely bounces and keeps it on. A Pressure plate does the same with both. Defect: a level that latches at
    // the first touch, or one that never settles.
    [Theory]
    [InlineData("weight_tray", "pool_ball", .2f, true)]
    [InlineData("weight_tray", "bowling", Bowling, false)]
    [InlineData("pressure_plate", "pool_ball", .2f, true)]
    [InlineData("pressure_plate", "bowling", Bowling, false)]
    public async Task ALivelyDropSwitchesTheLevelOnOffAndOnAgain(string scale, string part, float radius, bool bounces)
    {
        await using var run = await PlayRun.Running(PlayRun.Part(scale, 1, Tray, null, ("minimum_mass", .3f)), InPan(part, 5, 0, radius + 3, 0));
        List<bool> levels = [run.Switched(1)];
        await run.Until(5 * PlayRun.Hz, () =>
        {
            if (run.Switched(1) != levels[^1]) levels.Add(!levels[^1]);
            return false;
        });
        bool[] expected = bounces ? [false, true, false, true] : [false, true];
        Assert.Equal(expected, levels);
    }

    // T7 and T8. The lamp is lit exactly while the tray's level is on, dark before the ball lands; without a battery the tray still weighs and
    // lights the lamp, but its gate stays shut.
    [Fact]
    public async Task TheLevelLightsALampAndPowersNothingWithoutABattery()
    {
        var ball = InPan("bowling", 5, 0, Bowling + .5f, 0);
        var wired = Circuit(2f, ball);
        await using var run = await WorkshopIntegrationHarness.Running(wired with { Connections = new(PlayRun.Supply(1, 3), PlayRun.Signal(1, 4)) });
        var (dark, lit) = (0, 0);
        await run.Until(3 * PlayRun.Hz, () =>
        {
            Assert.Equal(run.Switched(1), run.Switched(4));
            if (run.Switched(4)) lit++; else dark++;
            return false;
        });
        Assert.True(dark > 10 && lit > PlayRun.Hz, $"dark {dark}, lit {lit} ticks");
        Assert.InRange(Travel(run), 0f, Shut);
    }

    // T9. A socket takes its own kind of wire only.
    [Fact]
    public void ConnectionsAcceptTheirOwnKindOnly()
    {
        var parts = Circuit(2f).Instances;
        Wires([PlayRun.Supply(2, 1), PlayRun.Supply(1, 3), PlayRun.Signal(1, 4)]);
        foreach (var (kind, cause) in new[] { (WorkshopConnectionDomain.Activation, WorkshopEditRejection.SocketKindDiffers),
            (WorkshopConnectionDomain.Electrical, WorkshopEditRejection.MalformedConnection) })
            EditRefusal.Is(cause,
                () => Wires([new(new(1), new PortId("ActivationOut"), new(3), new PortId("PowerIn"), kind)]));

        void Wires(WorkshopConnection[] wires) => new WorkshopConnections(wires).Validate(RuntimeTestServices.Core.Supply, parts);
    }

    // T10. The minimum mass is admitted from 0.1 to 16 kg and refused one step outside, or when it is missing.
    [Fact]
    public void AnOutOfRangeMinimumMassIsRefused()
    {
        foreach (var admitted in new[] { .1f, 16f }) PlayRun.Part("weight_tray", 1, Tray, null, ("minimum_mass", admitted));
        foreach (var refused in new[] { MathF.BitDecrement(.1f), MathF.BitIncrement(16f) })
            PlayRun.RefusesParameters("weight_tray", WorkshopSaveRejection.OutOfRange, ("minimum_mass", refused));
        PlayRun.RefusesParameters("weight_tray", WorkshopSaveRejection.OutOfRange);
    }

    // T11. Reset empties the tray and shuts the gate, and the next Run weighs the ball again, saved and loaded or not.
    [Fact]
    public async Task ResetAndSaveLoadRestoreTheTray()
    {
        var authored = Circuit(3f, InPan("bowling", 5, 0, Bowling + .3f, 0));
        Assert.Equal(authored, PlayRun.Reloaded(authored));
        foreach (var construction in new[] { authored, PlayRun.Reloaded(authored) })
        {
            await using var run = await WorkshopIntegrationHarness.Running(construction);
            var placed = run.Position(5);
            await run.Advance(3 * PlayRun.Hz);
            Assert.True(run.Switched(1) && Travel(run) > Open);
            await run.Reset();
            Assert.Equal((placed, false, ContactLoadPhase.Empty, 0f), (run.Position(5), run.Switched(1), Load(run).Phase, Travel(run)));
            await run.Run();
            await run.Advance(3 * PlayRun.Hz);
            Assert.True(run.Switched(1) && Travel(run) > Open);
        }
    }

    [Fact]
    public void TheGaugeAndTheBalanceArePrintedFlat()
    {
        BallRuns.AssertPrintedFlat(godot, "weight_tray", new(0, 0, .78f), Godot.Vector3.Back, "Visual/Gauge");
        BallRuns.AssertPrintedFlat(godot, "weight_tray", new(0, Face, 0), Godot.Vector3.Up,
            "Visual/ScaleMark/Beam", "Visual/ScaleMark/Post", "Visual/ScaleMark/PanLeft", "Visual/ScaleMark/PanRight");
    }

    private static WorkshopGenericInstance InPan(string part, ulong id, float x, float height, float z) =>
        PlayRun.Part(part, id, Tray + new Vector3(x, Face + height, z));

    private static WorkshopConstruction Circuit(float minimumMass, params IWorkshopInstance[] loads) => PlayRun.Wired(
        [PlayRun.Part("weight_tray", 1, Tray, null, ("minimum_mass", minimumMass)), PlacedParts.Battery(new(2), -4, 1, -3), PlayRun.Part("powered_gate", 3, new(4, 2, -3)),
            PlacedParts.Lamp(new(4), 0, 2, -3, 0, 0, 0, 1), .. loads],
        PlayRun.Supply(2, 1), PlayRun.Supply(1, 3), PlayRun.Signal(1, 4));

    private static ContactLoadSensorRead Load(WorkshopIntegrationHarness run) => Assert.Single(run.Committed.Presentation.Loads.ToArray());

    private static float Travel(WorkshopIntegrationHarness run) => Assert.Single(run.Committed.Presentation.Actuators.ToArray()).Coordinate;

    private static async Task<ContactLoadPhase> Settled(float minimumMass, params IWorkshopInstance[] loads)
    {
        await using var run = await WorkshopIntegrationHarness.Running(Circuit(minimumMass, loads));
        await run.Advance(3 * PlayRun.Hz);
        return Load(run).Phase;
    }

    /// <summary>A Bowling ball rolls down an 8° Ramp whose end stands 0.2 m above the sensing face: whether the level came on as it arrived,
    /// and whether it was on for every tick from two seconds later to the end of ten more.</summary>
    private static async Task<(bool CameOn, bool StayedOn)> RollsOnto(string scale)
    {
        var slope = PlayRun.Turn(Vector3.UnitZ, -8);
        Vector3 Up(float along, float off) => Tray + new Vector3(-.78f, Face + .2f, 0) + Vector3.Transform(new(-along, off, 0), slope);
        await using var run = await PlayRun.Running(PlayRun.Part(scale, 1, Tray, null, ("minimum_mass", 2f)), PlayRun.Part("ramp", 2, Up(1.5f, -.09f), slope),
            PlayRun.Part("bowling", 3, Up(.55f, Bowling)));
        var cameOn = await run.Until(5 * PlayRun.Hz, () => run.Switched(1));
        await run.Advance(2 * PlayRun.Hz);
        var stayedOn = true;
        await run.Until(10 * PlayRun.Hz, () => { stayedOn &= run.Switched(1); return false; });
        return (cameOn, stayedOn);
    }
}
