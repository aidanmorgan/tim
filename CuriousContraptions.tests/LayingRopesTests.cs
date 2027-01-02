using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>A rope is laid over pulleys as one change, and ropes laid one after the other are one step of Undo (player-experience.md,
/// "What a rope is" and "Connections").</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>0.5 s of a Run. A part that nothing holds falls 1.2 m in it.</summary>
    private const int HalfASecond = 60;

    /// <summary>Runs the machine for half a second and tells how far each part has risen.</summary>
    private static Dictionary<ulong, float> RisenInARun(Workshop scene, WorkshopIntegrationHarness harness)
    {
        Phase(scene, WorkshopSimulationPhase.Running);
        var start = Heights();
        Ended(harness.Advance(HalfASecond));
        return Heights().ToDictionary(row => row.Key, row => row.Value - start[row.Key]);

        Dictionary<ulong, float> Heights()
        {
            var bodies = harness.Committed.Bodies;
            return scene.World.Construction.Instances.Where(part => bodies.TryGet(part.Id, out _)).ToDictionary(part => part.Id.Value, part =>
            {
                Assert.True(bodies.TryGet(part.Id, out var body));
                return (body.Body.Cell.Y + body.Body.Local.Y) / 16f;
            });
        }
    }

    /// <summary>S1. failure: the player needs more than a click on each part, the machine hears of each leg and has an Undo for each, or the
    /// sections over the pulleys are ropes of their own and hold both weights.</summary>
    [Fact]
    public Task FourClicksLayOneRopeOverTwoPulleys() => OnTheRealMachine((scene, harness) =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("weight", -2, 2), ("pulley", -1.5f, 5), ("pulley", 1.5f, 5), ("weight", 2, 2));
        var parts = Install(scene, scene.World.Construction.WithInstance(RuntimeTestServices.Bundle, WeightTests.Placed(1, -2, 2, 0, 2f))
            .WithInstance(RuntimeTestServices.Bundle, WeightTests.Placed(4, 2, 2, 0, 8f)));
        TakeTool(scene, "Rope");
        foreach (var part in new ulong[] { 1, 2, 3 }) Press(scene, SocketAt(scene, part, "Tie"));
        Assert.Empty(scene.World.Construction.Connections);
        Press(scene, SocketAt(scene, 4, "Tie"));

        Assert.Equal([(1ul, 2ul), (2ul, 3ul), (3ul, 4ul)], Legs(scene));
        Assert.Equal("Connected: Weight to Weight.", Status(scene));
        var laid = scene.World.Construction;
        Assert.Empty(Undo(scene));
        Assert.Equal("Undone: Weight connected to Weight.", Status(scene));
        AssertBuiltAs(parts, scene);

        Install(scene, laid);
        var risen = RisenInARun(scene, harness);
        Assert.True(risen[4] < -.3f, $"The heavier weight has risen {risen[4]} m.");
        Assert.True(risen[1] > .3f, $"The lighter weight has risen {risen[1]} m.");
    });

    /// <summary>S2. The second click on the weight goes on from its knot. failure: the chain needs a walk back to the tool, one Undo leaves half
    /// of it, or the lower weight hangs on nothing. Control: after a press elsewhere the next rope is a step for itself.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AWeightIsHungUnderAWeightWithoutABreak(bool pressedElsewhere) => OnTheRealMachine((scene, harness) =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("rope_anchor", 0, 6), ("weight", 0, 4), ("weight", 0, 2));
        TakeTool(scene, "Rope");
        Press(scene, SocketAt(scene, 1, "Tie"));
        Press(scene, SocketAt(scene, 2, "Tie"));
        if (pressedElsewhere) Press(scene, EmptyBench(scene));
        Press(scene, SocketAt(scene, 2, "Tie"));
        Press(scene, SocketAt(scene, 3, "Tie"));
        Assert.Equal([(1ul, 2ul), (2ul, 3ul)], Legs(scene));
        var laid = scene.World.Construction;

        Assert.Empty(Undo(scene));
        Assert.Equal(pressedElsewhere ? [(1ul, 2ul)] : [], Legs(scene));
        Assert.Equal(pressedElsewhere ? "Undone: Weight connected to Weight." : "Undone: 2 ropes connected.", Status(scene));

        Install(scene, laid);
        var risen = RisenInARun(scene, harness);
        Assert.InRange(risen[2], -.05f, .05f);
        Assert.InRange(risen[3], -.05f, .05f);
    });

    /// <summary>S2 by a double click while the machine still answers the first rope. failure: the row breaks at the speed of a quick
    /// player, and Undo leaves the first rope.</summary>
    [Fact]
    public void AQuickDoubleClickGoesOnFromTheKnot() => InTurn(() =>
    {
        using var machine = new WorkshopActivationAnimationTests.NativeClient();
        OnPageOf(() => BenchSceneWithClient(new("ball"), () => Task.FromResult<IWorkshopClient>(machine.Client)), 1366, 650, 1, scene =>
        {
            scene.JudgingTime = TimeSpan.FromMinutes(1);
            Lay(scene, ("rope_anchor", 0, 6), ("weight", 0, 4), ("weight", 0, 2));
            TakeTool(scene, "Rope");
            Press(scene, SocketAt(scene, 1, "Tie"));
            machine.HoldNextAcknowledgement = true;
            Press(scene, SocketAt(scene, 2, "Tie"));
            Press(scene, SocketAt(scene, 2, "Tie"));
            Assert.Empty(scene.World.Construction.Connections);
            machine.ReleaseAcknowledgement();
            Frame(scene);
            Press(scene, SocketAt(scene, 3, "Tie"));
            Assert.Equal([(1ul, 2ul), (2ul, 3ul)], Legs(scene));
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Construction.Connections);
        });
    });

    /// <summary>S5. failure: what is laid is lost with the hand, a rope that ends at a pulley holds a weight, or nothing goes on from there.</summary>
    [Fact]
    public Task ARopePutAwayAtAPulleyHoldsNothingUntilItGoesOn() => OnTheRealMachine((scene, harness) =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("weight", -2, 2), ("pulley", 0, 5), ("rope_anchor", 2, 2));
        TakeTool(scene, "Rope");
        Press(scene, SocketAt(scene, 1, "Tie"));
        Press(scene, SocketAt(scene, 2, "Tie"));
        Strike(scene, Key.Escape, Key.Escape);
        Assert.Equal("Connected: Weight to Pulley. The rope ends loose at Pulley. Click Pulley to go on.", Status(scene));
        var open = scene.World.Construction;
        Assert.False(Assert.Single(RopeTopology.Compile(open.Connections, end =>
            DeclaredPorts.Current.Attachment(open.Instances.Single(part => part.Id == end.Body).PartId, end.Socket))).Complete);

        Press(scene, SocketAt(scene, 2, "Tie"));
        Press(scene, SocketAt(scene, 3, "Tie"));
        Assert.Equal([(1ul, 2ul), (2ul, 3ul)], Legs(scene));
        var whole = scene.World.Construction;
        Assert.Empty(Undo(scene));
        AssertBuiltAs(open, scene);

        // Free, the weight falls 1.2 m. On a rope that holds it swings towards the pulley and comes down much less.
        Assert.True(RisenInARun(scene, harness)[1] < -.6f);
        Phase(scene, WorkshopSimulationPhase.Building);
        Install(scene, whole);
        Assert.True(RisenInARun(scene, harness)[1] > -.6f);
    });
}
