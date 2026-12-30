using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>Moving, turning, setting and removing a part that strands hold, with the real machine behind the page.</summary>
public sealed partial class PalettePlacementTests
{
    public enum RopeBench { AnchorToWeight, AnchorToAnchor, AnchorToPulley, OverAPulley, OverAPulleyToAnchor, OverTwoPulleys, WeightAtBothEnds }
    public enum PartEdit { StepUp, StepDown, QuarterTurn, Tilt, Slide, Lift, MoveHandle, TurnHandle }
    public enum LengthlessStrand { Power, Belt, Signal }

    /// <summary>A length in metres that a player cannot read: the page shows two digits after the point.</summary>
    private const float ReadLength = .005f;

    public static TheoryData<RopeBench, PartEdit> RopeEdits()
    {
        var rows = new TheoryData<RopeBench, PartEdit>();
        foreach (var bench in Enum.GetValues<RopeBench>())
            foreach (var edit in Enum.GetValues<PartEdit>()) rows.Add(bench, edit);
        return rows;
    }

    /// <summary>Every part that a rope holds, at its end or in its middle, is edited in every way. The rope goes along and is as long as one
    /// that is laid there now, and one Undo takes back both. failure: the game stops because the rope kept the length of its old place, the
    /// rope hangs loose or is torn from its part, or Undo brings back the part alone.</summary>
    [Theory]
    [MemberData(nameof(RopeEdits))]
    public Task ARopeGoesAlongWithAnEditedPart(RopeBench bench, PartEdit edit) => OnTheRealMachine(scene =>
    {
        var parts = LayRope(scene, bench);
        for (ulong id = 1; id <= (ulong)parts; id++)
        {
            var before = scene.World.Construction;
            Edit(scene, PartOf(scene, id), edit);

            var after = scene.World.Construction;
            Assert.False(before.Instances.Equals(after.Instances), $"{edit} did not change part {id}: {Status(scene)}");
            Assert.Equal(before.Connections.Select(Ends), after.Connections.Select(Ends));
            Assert.Equal(LaidAgain(scene), Length(after), ReadLength);

            // Each leg was taken off and laid again; the last step takes back the edit.
            for (var step = 0; step < 2 * before.Connections.Count + 1; step++) Assert.Empty(Undo(scene));
            AssertBuiltAs(before, scene);
        }
    });

    /// <summary>failure: a machine whose pulley was moved is built but cannot run.</summary>
    [Fact]
    public Task AMachineRunsAfterItsPulleyWasMoved() => OnTheRealMachine(scene =>
    {
        LayRope(scene, RopeBench.OverAPulley);
        Edit(scene, PartOf(scene, 2), PartEdit.StepUp);
        var moved = scene.World.Construction;

        Phase(scene, WorkshopSimulationPhase.Running);
        Phase(scene, WorkshopSimulationPhase.Building);

        AssertBuiltAs(moved, scene);
    });

    /// <summary>failure: the way over a pulley that stands higher is taken for the old one, or the length is only ever made longer.</summary>
    [Fact]
    public Task ARopeGetsLongerAndShorterWithItsWay() => OnTheRealMachine(scene =>
    {
        LayRope(scene, RopeBench.OverAPulley);
        var laid = Length(scene.World.Construction);

        Edit(scene, PartOf(scene, 2), PartEdit.StepUp);
        Assert.True(Length(scene.World.Construction) > laid + ReadLength);

        Edit(scene, PartOf(scene, 2), PartEdit.StepDown);
        Assert.Equal(laid, Length(scene.World.Construction), ReadLength);
    });

    /// <summary>The second leg measures the first one again. failure: Undo names the leg that stays, or a leg cannot be laid twice or taken
    /// off because its length is another one now.</summary>
    [Fact]
    public Task TheLegsOfARopeAreToldApartByTheirEnds() => OnTheRealMachine(scene =>
    {
        LayRope(scene, RopeBench.OverAPulley);
        var legs = scene.World.Construction.Connections.ToArray();
        Assert.Empty(Undo(scene));
        Assert.Equal("Undone: Pulley connected to Weight.", Status(scene));
        var alone = Assert.Single(scene.World.Construction.Connections);
        Assert.NotEqual(legs[0], alone);

        Ended(scene.ChangeConnectionAsync(legs[0], true));
        Assert.Equal(alone, Assert.Single(scene.World.Construction.Connections));
        Ended(scene.ChangeConnectionAsync(legs[0], false));
        Assert.Empty(scene.World.Construction.Connections);
    });

    /// <summary>A rope that was made longer than its way hangs loose and keeps its length while the way fits. Where the way becomes longer
    /// than the rope, the rope is as long as the way and the player is told. failure: the slack is gone after a small move, the edit is
    /// refused or stops the game, or the rope changes without a word.</summary>
    [Fact]
    public Task ALooseRopeGrowsOnlyWhenItsWayIsLonger() => OnTheRealMachine(scene =>
    {
        LayRope(scene, RopeBench.OverAPulley);
        var tight = scene.World.Construction;
        var loose = Install(scene, tight with { Connections = new([.. tight.Connections.Select(leg => leg with { RopeLength = leg.RopeLength + .5f })]) });

        Edit(scene, PartOf(scene, 2), PartEdit.StepDown);
        Assert.Equal(loose.Connections, scene.World.Construction.Connections);
        Assert.DoesNotContain("longer", Status(scene), StringComparison.Ordinal);
        Assert.Empty(Undo(scene));

        var steps = 0;
        while (scene.World.Construction.Connections.Equals(loose.Connections) && steps++ < 20) Edit(scene, PartOf(scene, 2), PartEdit.StepUp);
        Assert.True(steps > 1, "precondition: the first step fits into the slack");
        Assert.Equal("The rope was too short for this and is longer now.", Status(scene));
        var grown = Length(scene.World.Construction);
        Assert.True(grown > Length(loose));

        Assert.Empty(Undo(scene));
        Assert.Equal(loose.Connections, scene.World.Construction.Connections);
    });

    public enum RopeChange { LegAdded, WeightRemoved, PulleyRopeJoined, WeightRopeJoined }

    /// <summary>A leg of 6 m hangs loose on its way of less than 4 m. It keeps that length when its rope gets another leg, loses one or is
    /// joined to another rope, and every other leg is as long as in a rope that is laid there now. The same change on a tight rope is the
    /// control: there every leg is. failure: the slack is gone without a word, a new leg takes a share of it, or a tight rope becomes
    /// loose.</summary>
    [Theory]
    [InlineData(RopeChange.LegAdded, true)]
    [InlineData(RopeChange.LegAdded, false)]
    [InlineData(RopeChange.WeightRemoved, true)]
    [InlineData(RopeChange.WeightRemoved, false)]
    [InlineData(RopeChange.PulleyRopeJoined, true)]
    [InlineData(RopeChange.PulleyRopeJoined, false)]
    [InlineData(RopeChange.WeightRopeJoined, true)]
    [InlineData(RopeChange.WeightRopeJoined, false)]
    public Task ALegThatHangsLooseStaysSoWhenItsRopeChanges(RopeChange change, bool loose) => OnTheRealMachine(scene =>
    {
        const float Slack = 6f;
        var joined = change is RopeChange.PulleyRopeJoined or RopeChange.WeightRopeJoined;
        LayRope(scene, joined ? RopeBench.OverTwoPulleys : RopeBench.OverAPulley);
        var legs = scene.World.Construction.Connections.ToArray();
        var kept = change == RopeChange.WeightRopeJoined ? legs[2] : legs[0];
        var changed = joined ? legs[1] : legs[^1];
        if (change != RopeChange.WeightRemoved) Ended(scene.ChangeConnectionAsync(changed, false));
        if (loose)
        {
            var tight = scene.World.Construction;
            Install(scene, tight with { Connections = new([.. tight.Connections.Select(leg => leg.Joins(kept) ? leg with { RopeLength = Slack } : leg)]) });
        }

        if (change == RopeChange.WeightRemoved)
        {
            Assert.Empty(Select(scene, PartOf(scene, 3)));
            Action(scene, "Remove");
        }
        else Ended(scene.ChangeConnectionAsync(changed, true));

        var after = scene.World.Construction.Connections.ToArray();
        Assert.Equal(change == RopeChange.WeightRemoved ? 1 : legs.Length, after.Length);
        Assert.DoesNotContain("longer", Status(scene), StringComparison.Ordinal);
        LaidAgain(scene);
        foreach (var laid in scene.World.Construction.Connections)
            Assert.Equal(loose && laid.Joins(kept) ? Slack : laid.RopeLength!.Value, after.Single(leg => leg.Joins(laid)).RopeLength!.Value, ReadLength);
    });

    /// <summary>player-experience.md, "How long a strand is", rule 8: a rope that is stored shorter than its way keeps its length while a part
    /// that it does not touch is edited, and is as long as its way once its own pulley was moved. failure: a loaded machine changes by an
    /// edit elsewhere, or a rope that goes along with its part stays too short.</summary>
    [Fact]
    public Task AStoredRopeThatIsTooShortChangesOnlyWithItsOwnWay() => OnTheRealMachine(scene =>
    {
        LayRope(scene, RopeBench.OverTwoPulleys);
        Ended(scene.ChangeConnectionAsync(scene.World.Construction.Connections[^1], false)); // The Weight, part 4, is free now.
        var tight = scene.World.Construction;
        var stored = Install(scene, tight with { Connections = new([.. tight.Connections.Select(leg => leg with { RopeLength = leg.RopeLength - .3f })]) });

        Edit(scene, PartOf(scene, 4), PartEdit.StepUp);
        Assert.False(stored.Instances.Equals(scene.World.Construction.Instances), Status(scene));
        Assert.Equal(stored.Connections, scene.World.Construction.Connections);

        Edit(scene, PartOf(scene, 2), PartEdit.StepUp);
        var followed = Length(scene.World.Construction);
        Assert.Equal(LaidAgain(scene), followed, ReadLength);
    });

    public enum GrowingEdit { FinishedDrag, Setting, AddedLeg }

    /// <summary>A rope is 1 cm longer than its way, and the edit makes the way more than that longer: the Weight is dragged away from the
    /// anchor, it is made lighter and so smaller, or the rope is led on over the second Pulley and lies on its wheel. failure: the rope grows
    /// without a word, or the words for the edit stand in the place of it.</summary>
    [Theory]
    [InlineData(GrowingEdit.FinishedDrag)]
    [InlineData(GrowingEdit.Setting)]
    [InlineData(GrowingEdit.AddedLeg)]
    public Task ThePlayerIsToldThatARopeGrew(GrowingEdit edit) => OnTheRealMachine(scene =>
    {
        LayRope(scene, edit == GrowingEdit.AddedLeg ? RopeBench.OverTwoPulleys : RopeBench.AnchorToWeight);
        var next = scene.World.Construction.Connections[^1];
        if (edit == GrowingEdit.AddedLeg) // The leg between the two Pulleys stays.
        {
            Ended(scene.ChangeConnectionAsync(next, false));
            Ended(scene.ChangeConnectionAsync(scene.World.Construction.Connections[0], false));
        }
        var tight = scene.World.Construction;
        var leg = Assert.Single(tight.Connections);
        var loose = Install(scene, tight with { Connections = new(leg with { RopeLength = leg.RopeLength + .01f }) }).Connections[0];

        switch (edit)
        {
            case GrowingEdit.FinishedDrag: Edit(scene, PartOf(scene, 2), PartEdit.Slide); break;
            case GrowingEdit.AddedLeg: Ended(scene.ChangeConnectionAsync(next, true)); break;
            default:
                var weight = Assert.IsType<WorkshopGenericInstance>(tight.Instances.Single(part => part.Id == new GpuBodyId(2)));
                Ended(scene.Ask(_ => scene.ApplyDeclaredParametersAsync(weight.Id,
                    new(new Dictionary<ParameterId, float>(weight.Parameters.ToDictionary()) { [new("mass")] = 1f }))));
                break;
        }

        Assert.True(scene.World.Construction.Connections.Single(now => now.Joins(loose)).RopeLength > loose.RopeLength, Status(scene));
        Assert.Equal("The rope was too short for this and is longer now.", Status(scene));
    });

    /// <summary>A Weight's size follows its mass, and with it the place of its hook. failure: a rope keeps its old length after a setting,
    /// or the words for the setting are lost.</summary>
    [Fact]
    public Task ARopeFollowsTheHookOfAWeightWhoseMassIsSet() => OnTheRealMachine(scene =>
    {
        LayRope(scene, RopeBench.AnchorToWeight);
        var before = scene.World.Construction;
        var weight = Assert.IsType<WorkshopGenericInstance>(before.Instances.Single(part => part.Id == new GpuBodyId(2)));

        Ended(scene.Ask(_ => scene.ApplyDeclaredParametersAsync(weight.Id,
            new(new Dictionary<ParameterId, float>(weight.Parameters.ToDictionary()) { [new("mass")] = 8f }))));

        Assert.Equal("Settings changed.", Status(scene));
        var set = Length(scene.World.Construction);
        Assert.NotEqual(Length(before), set, ReadLength);
        Assert.Equal(LaidAgain(scene), set, ReadLength);
        for (var step = 0; step < 3; step++) Assert.Empty(Undo(scene));
        AssertBuiltAs(before, scene);
    });

    /// <summary>Taking a part away takes its strands along, and one Undo brings back all of it. failure: a rope is left hanging on nothing,
    /// the rest stops the game, or Undo brings back the part without its rope.</summary>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    public Task RemovingAPartOfARopeIsOneStep(ulong part, int left) => OnTheRealMachine(scene =>
    {
        LayRope(scene, RopeBench.OverAPulley);
        var before = scene.World.Construction;

        Assert.Empty(Select(scene, PartOf(scene, part)));
        Action(scene, "Remove");

        Assert.Equal(2, scene.World.Construction.Instances.Count);
        Assert.Equal(left, scene.World.Construction.Connections.Count);
        Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
        Assert.Empty(Undo(scene));
        AssertBuiltAs(before, scene);
    });

    /// <summary>The Weight is raised until it would stand in the anchor. failure: the game stops, or the rope is measured for a place that
    /// the Weight never took.</summary>
    [Fact]
    public Task AStepThatDoesNotFitLeavesThePartAndItsRope() => OnTheRealMachine(scene =>
    {
        Lay(scene, ("rope_anchor", 0, 6), ("weight", 0, 3));
        Ended(scene.ChangeConnectionAsync(new(new(1), new("Tie"), new(2), new("Tie"), WorkshopConnectionDomain.Rope), true));
        Assert.Empty(Select(scene, PartOf(scene, 2)));
        var before = scene.World.Construction;
        var raised = before;
        for (var step = 0; step < 12 && (step == 0 || raised != before); step++)
        {
            before = raised;
            Action(scene, "↑");
            raised = scene.World.Construction;
        }

        Assert.StartsWith("That does not fit:", Status(scene), StringComparison.Ordinal);
        Assert.Equal((WorkshopSimulationPhase.Building, before), (scene.World.WorkshopPhase, scene.World.Construction));
        Assert.InRange(Length(before), .05f, 3f);
    });

    public static TheoryData<LengthlessStrand, bool, PartEdit> StrandEdits()
    {
        var rows = new TheoryData<LengthlessStrand, bool, PartEdit>();
        foreach (var kind in Enum.GetValues<LengthlessStrand>())
            foreach (var first in EitherWay)
                foreach (var edit in Enum.GetValues<PartEdit>()) rows.Add(kind, first, edit);
        return rows;
    }

    /// <summary>A wire and a belt have no length: they stay on a part that is edited. failure: the game stops, or the strand is lost.</summary>
    [Theory]
    [MemberData(nameof(StrandEdits))]
    public Task AStrandStaysOnAnEditedPart(LengthlessStrand kind, bool first, PartEdit edit) => OnTheRealMachine(scene =>
    {
        var (source, output, target, input, domain) = kind switch
        {
            LengthlessStrand.Power => ("battery", "Supply", "motor", "PowerIn", WorkshopConnectionDomain.Electrical),
            LengthlessStrand.Belt => ("motor", "Drive", "conveyor", "DriveIn", WorkshopConnectionDomain.Mechanical),
            _ => ("switch", "ActivationOut", "lamp", "ActivationIn", WorkshopConnectionDomain.Activation)
        };
        Lay(scene, (source, -3, 4), (target, 3, 4));
        Ended(scene.ChangeConnectionAsync(new(new(1), new(output), new(2), new(input), domain), true));
        var before = scene.World.Construction;
        Assert.Single(before.Connections);

        Edit(scene, PartOf(scene, first ? 1ul : 2ul), edit);

        Assert.False(before.Instances.Equals(scene.World.Construction.Instances), $"{edit}: {Status(scene)}");
        Assert.Equal(before.Connections, scene.World.Construction.Connections);
        Assert.Empty(Undo(scene));
        AssertBuiltAs(before, scene);
    });

    private async Task OnTheRealMachine(Action<Workshop> play)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        OnPageOf(() => BenchSceneWithClient(new("ball"), () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness))), 1366, 650, 1, play);
    }

    /// <summary>Stands the parts of a bench and lays the rope from the first to the last by presses. Returns how many parts there are.</summary>
    private int LayRope(Workshop scene, RopeBench bench)
    {
        (string, float, float)[] parts = bench switch
        {
            RopeBench.AnchorToWeight => [("rope_anchor", -2, 5), ("weight", 2, 3)],
            RopeBench.AnchorToAnchor => [("rope_anchor", -2, 5), ("rope_anchor", 2, 3)],
            RopeBench.AnchorToPulley => [("rope_anchor", -2, 3), ("pulley", 2, 5)],
            RopeBench.OverAPulley => [("rope_anchor", -3, 3), ("pulley", 0, 5), ("weight", 3, 3)],
            RopeBench.OverAPulleyToAnchor => [("rope_anchor", -3, 3), ("pulley", 0, 5), ("rope_anchor", 3, 3)],
            RopeBench.OverTwoPulleys => [("rope_anchor", -4, 3), ("pulley", -1.5f, 5), ("pulley", 1.5f, 5), ("weight", 4, 3)],
            _ => [("weight", -3, 3), ("pulley", 0, 5), ("weight", 3, 3)]
        };
        Lay(scene, parts);
        TakeTool(scene, "Rope");
        for (ulong end = 2; end <= (ulong)parts.Length; end++)
        {
            Press(scene, SocketAt(scene, end - 1, "Tie"));
            Press(scene, SocketAt(scene, end, "Tie"));
        }
        Assert.Equal(parts.Length - 1, scene.World.Construction.Connections.Count);
        Strike(scene, Key.Escape, Key.Escape);
        Strike(scene, Key.Escape, Key.Escape);
        return parts.Length;
    }

    private void Edit(Workshop scene, MachinePart part, PartEdit edit)
    {
        Assert.Empty(Select(scene, part));
        switch (edit)
        {
            case PartEdit.StepUp: Action(scene, "↑"); break;
            case PartEdit.StepDown: Action(scene, "↓"); break;
            case PartEdit.QuarterTurn: Action(scene, "Turn 90°"); break;
            case PartEdit.Tilt: Action(scene, "Tilt ↷"); break;
            default:
                DragSelectedPreview(scene, part, edit switch
                {
                    PartEdit.Slide => ActiveSelectedPreview.Slide,
                    PartEdit.Lift => ActiveSelectedPreview.Lift,
                    PartEdit.MoveHandle => ActiveSelectedPreview.GizmoMove,
                    _ => ActiveSelectedPreview.GizmoRotate
                });
                Assert.Empty(EndGesture(scene, false));
                break;
        }
        Frame(scene);
        Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
    }

    private static (GpuBodyId, PortId, GpuBodyId, PortId) Ends(WorkshopConnection link) => (link.Source, link.Output, link.Target, link.Input);
    private static float Length(WorkshopConstruction construction) => construction.Connections.Sum(leg => leg.RopeLength ?? 0);

    /// <summary>The same parts and strands; each change of a machine has its own number.</summary>
    private static void AssertBuiltAs(WorkshopConstruction expected, Workshop scene) => Assert.Equal((expected.Instances, expected.Connections),
        (scene.World.Construction.Instances, scene.World.Construction.Connections));

    /// <summary>How long the rope becomes when the player takes it off and lays it again between the same parts.</summary>
    private static float LaidAgain(Workshop scene)
    {
        var legs = scene.World.Construction.Connections.ToArray();
        // What is left of a rope is measured again, so each leg is asked for as it is now.
        while (scene.World.Construction.Connections.Count > 0)
            Ended(scene.ChangeConnectionAsync(scene.World.Construction.Connections[0], false));
        foreach (var leg in legs) Ended(scene.ChangeConnectionAsync(leg, true));
        Assert.Equal(legs.Length, scene.World.Construction.Connections.Count);
        return Length(scene.World.Construction);
    }
}
