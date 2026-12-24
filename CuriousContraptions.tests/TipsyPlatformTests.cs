using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>EL-096 Tipsy platform on the production solver, one test per acceptance row of docs/planning/elements/EL-096-tipsy-platform.md
/// section 5. Angles are the plank's turn about its pivot in radians, positive when the loaded +X end is down.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class TipsyPlatformTests(NativeSceneFixture godot)
{
    private static readonly Vector3 Foot = new(0, PlayRun.Bench, 0);
    private const float Deck = .7825f, Stop = .349f, Basketball = .34f, Bowling = .28f, Tennis = .25f;
    private const float Held = .01f, AtStop = .05f; // the Impact lever's tolerances: 1.2 cm and 6 cm at the plank's end
    private const int WholeRun = 30 * PlayRun.Hz - 1;

    // A1 and A7. A Basketball resting 0.30 m out tips the plank to its stop and rolls off, and the plank then stays tipped. Defects: a pivot
    // so stiff that nothing tips it; one so free, or sprung, that it swings back when the ball has gone.
    [Fact]
    public void AnOffsetRestingLoadTipsTheDeckToItsStopAndItStaysTipped()
    {
        var turns = Run(5 * PlayRun.Hz, out var ball, Rest("ball", .3f, Basketball));
        Assert.InRange(turns[^1], Stop - AtStop, Stop + AtStop);
        Assert.True(ball.X > 1.2f && ball.Y < Deck, $"the ball is at {ball}");
        Assert.All(Run(12 * PlayRun.Hz, out _, Rest("ball", .3f, Basketball)).Skip(5 * PlayRun.Hz),
            turn => Assert.InRange(turn, Stop - AtStop, Stop + AtStop));
    }

    // A2 and A5. Mass times offset decides, and nothing else: each ball holds the plank level for the whole Run at one offset and tips it at a
    // greater one. The named outcome is that it never tips on a timer. Defects: a friction that creeps → a held row turns late; a threshold
    // by mass or by offset alone → one of the pairs fails.
    [Theory]
    [InlineData("ball", Basketball, .2f, false)]
    [InlineData("ball", Basketball, .3f, true)]
    [InlineData("tennis", Tennis, .6f, false)]
    [InlineData("tennis", Tennis, .9f, true)]
    [InlineData("bowling", Bowling, .05f, false)]
    [InlineData("bowling", Bowling, .1f, true)]
    public void MassTimesOffsetDecidesTipping(string part, float radius, float offset, bool tips)
    {
        var most = Run(WholeRun, out _, Rest(part, offset, radius)).Max(MathF.Abs);
        if (tips) Assert.InRange(most, Stop - AtStop, Stop + AtStop);
        else Assert.InRange(most, 0f, Held);
    }

    // A3. A ball dropped on the middle leaves the plank level and comes to rest there; the same drop 0.6 m out tips it. Defect: a pivot that
    // any blow frees.
    [Fact]
    public void ACentredDroppedLoadLeavesTheDeckLevel()
    {
        Assert.InRange(Run(WholeRun, out var ball, Rest("ball", 0, Basketball + 1)).Max(MathF.Abs), 0f, 2 * Held);
        Assert.InRange(Vector3.Distance(ball, new(0, Deck + Basketball, 0)), 0f, .02f);
        Assert.InRange(Run(5 * PlayRun.Hz, out _, Rest("ball", .6f, Basketball + 1))[^1], Stop - AtStop, Stop + AtStop);
    }

    // A4. A Wall standing under the loaded end holds the plank up. Defect: a plank with no collider, which would turn through the prop. The
    // prop's 7 mm of clearance is 0.01 rad at its near edge.
    [Fact]
    public void APropUnderTheLoadedEndPreventsTipping()
    {
        var prop = PlayRun.Part("wall", 3, Foot + new Vector3(1, .655f / 2, 0), null, ("width", .4f), ("height", .655f), ("thickness", .8f));
        Assert.InRange(Run(10 * PlayRun.Hz, out _, Rest("ball", .3f, Basketball), prop).Max(MathF.Abs), 0f, 2 * Held);
        Assert.InRange(Run(10 * PlayRun.Hz, out _, Rest("ball", .3f, Basketball)).Max(), Stop - AtStop, Stop + AtStop); // control
    }

    // A6. A Bowling ball dropped 2 m onto the end turns the plank to its stop and no further. Defect: a stop the blow drives through.
    [Fact]
    public void TheStopsArrestAHardImpact()
    {
        var turns = Run(5 * PlayRun.Hz, out _, Rest("bowling", 1.1f, Bowling + 2));
        Assert.InRange(turns.Max(), Stop - AtStop, Stop + AtStop);
        Assert.InRange(turns.Min(), -Held, Stop + AtStop);
    }

    // A8. Reset levels the plank and puts the ball back on it, and the next Run tips it again, saved and loaded or not, also when it is turned.
    [Fact]
    public async Task ResetAndSaveLoadRestoreTheLevelDeck()
    {
        var yaw = PlayRun.Turn(Vector3.UnitY, 35);
        var authored = PlayRun.Scene(PlayRun.Part("tipsy_platform", 1, Foot, yaw),
            PlayRun.Part("ball", 2, Foot + Vector3.Transform(new(.3f, Deck + Basketball, 0), yaw)));
        Assert.Equal(authored, PlayRun.Reloaded(authored));
        var deck = DeckOf(authored);
        foreach (var construction in new[] { authored, PlayRun.Reloaded(authored) })
        {
            await using var run = await WorkshopIntegrationHarness.Running(construction);
            var (level, ball) = (run.Rotation(deck), run.Position(2));
            await run.Advance(5 * PlayRun.Hz);
            Assert.InRange(Turned(yaw, run.Rotation(deck)), Stop - AtStop, Stop + AtStop);
            await run.Reset();
            Assert.Equal((level, ball), (run.Rotation(deck), run.Position(2)));
            Assert.InRange(Turned(yaw, level), -.0001f, .0001f);
            await run.Run();
            await run.Advance(5 * PlayRun.Hz);
            Assert.InRange(Turned(yaw, run.Rotation(deck)), Stop - AtStop, Stop + AtStop);
        }
    }

    // A9. A light ball dropped off centre has only its fall's energy: it pushes the plank part of the way, rolls off, and the plank stays there
    // for the rest of the Run. Reset levels it. Defect: a plank that runs on to its stop once started, creeps, or springs back.
    [Fact]
    public async Task APassingLoadLeavesThePlankPartWayUntilReset()
    {
        var authored = PlayRun.Scene(PlayRun.Part("tipsy_platform", 1, Foot), Rest("tennis", .3f, Tennis + 1));
        var deck = DeckOf(authored);
        await using var run = await WorkshopIntegrationHarness.Running(authored);
        var level = run.Rotation(deck);
        await run.Advance(5 * PlayRun.Hz);
        var tilt = Turned(Quaternion.Identity, run.Rotation(deck));
        Assert.InRange(tilt, 2 * Held, Stop - AtStop);
        Assert.True((run.Position(2) - Foot).Y < Deck, $"the ball is still on the plank at {run.Position(2) - Foot}");
        await run.Until(WholeRun - 5 * PlayRun.Hz, () =>
        {
            Assert.InRange(Turned(Quaternion.Identity, run.Rotation(deck)), tilt - Held, tilt + Held);
            return false;
        });
        await run.Reset();
        Assert.Equal(level, run.Rotation(deck));
    }

    // A10. A Bowling ball that lands on the part-tilted plank later finishes the tip. Defect: a plank that locks where it first stopped. The
    // Bowling ball starts high enough to arrive after the plank has come to rest.
    [Fact]
    public void ALaterLoadFinishesAPartWayTip()
    {
        const float second = 20;
        var bowling = PlayRun.Part("bowling", 3, Foot + new Vector3(.8f, Deck + Bowling + second, 0));
        var turns = Run(8 * PlayRun.Hz, out _, Rest("tennis", .3f, Tennis + 1), bowling);
        var before = turns.Skip(3 * PlayRun.Hz / 2).Take(PlayRun.Hz / 4).ToArray(); // 1.5 to 1.75 s: the Bowling ball lands after 2 s
        Assert.All(before, turn => Assert.InRange(turn, 2 * Held, Stop - AtStop));
        Assert.InRange(before.Max() - before.Min(), 0f, Held);
        Assert.InRange(turns[^1], Stop - AtStop, Stop + AtStop);
    }

    [Fact]
    public void TheCentreMarkIsPrintedOnThePlank() =>
        BallRuns.AssertPrintedFlat(godot, "tipsy_platform", new(0, Deck, 0), Godot.Vector3.Up, "Visual/Deck/CentreMark");

    private static WorkshopGenericInstance Rest(string part, float offset, float height) =>
        PlayRun.Part(part, 2, Foot + new Vector3(offset, Deck + height, 0));

    private static ulong DeckOf(WorkshopConstruction scene) => scene.Instances.Identities[new(1)].Hinges[0].Body.Value;

    private static float Turned(Quaternion placed, Quaternion rotation)
    {
        var turn = Quaternion.Inverse(placed) * rotation;
        return -2 * MathF.Atan2(turn.Z, turn.W);
    }

    /// <summary>The plank's angle after each tick, and where the ball (2) ends, from the platform's foot.</summary>
    private static List<float> Run(int ticks, out Vector3 ball, params IWorkshopInstance[] others)
    {
        var scene = PlayRun.Scene([PlayRun.Part("tipsy_platform", 1, Foot), .. others]);
        var deck = new GpuBodyId(DeckOf(scene));
        var turns = new List<float>(ticks);
        ball = PlayRun.Thrown(scene).Step(ticks, (_, world) => turns.Add(Turned(Quaternion.Identity, world[deck].Rotation)))[new(2)].Position - Foot;
        return turns;
    }
}
