using System.Text.Json.Nodes;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed class GoalSignalSelectorTests
{
    /// <summary>The page draws two ticks of many, so a goal that asks for two signals must name signals that stay until Reset. Defect
    /// excluded: a lesson whose signal is gone again after a tick is solved, and SOLVED! appears only when a frame happens to meet it.</summary>
    [Fact]
    public void AGoalOfTwoSignalsNamesOnlySignalsThatStayUntilReset()
    {
        _ = SaveFixture.Elements;
        var checkedGoals = 0;
        foreach (var id in PuzzleCatalogue.Playable)
        {
            var bench = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, id, new(1),
                WorkshopCadenceSettings.Default(), new(1), new(1f));
            var goal = bench.Puzzle.Goal;
            if (goal.Kind != WorkshopGoalKind.ActivatedAfter) continue;
            var scene = CompiledSceneFixture.Compile(bench);
            foreach (var (owner, signal) in new[] { (goal.Body, goal.SourceNode), (goal.Target, goal.TargetNode) })
            {
                Assert.True(bench.Instances.Identities.TrySignal(owner, signal, out var node), id.Value);
                Assert.True(ActivationNodeRoute.TryGet(Assert.Single(scene.Activation.Nodes.ToArray(), item => item.Id == node).Kind, out var route));
                Assert.False(route.Mutable, $"{id.Value}: {signal.Value} of part {owner.Value} can clear during a run");
            }
            checkedGoals++;
        }
        Assert.True(checkedGoals >= 2, "precondition: domino_effect and delayed_signal have such goals");
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, null)]
    [InlineData(true, "missing")]
    [InlineData(false, "missing")]
    public void AuthoredGoalsRequireBothExactDeclaredLocalSelectors(bool source, string? selector)
    {
        _ = SaveFixture.Elements;
        var id = new PuzzleId("delayed_signal");
        var before = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, id, new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var text = File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json"));
        var content = JsonNode.Parse(text)!.AsArray();
        var goal = content.Single(row => row!["id"]!.GetValue<string>() == id.Value)!["goal"]!.AsObject();
        var field = source ? "source_node" : "target_node";
        if (selector is null) goal.Remove(field);
        else goal[field] = selector;
        Assert.Throws<InvalidDataException>(() => PuzzleCatalogue.ReadDefinitions(RuntimeTestServices.Core, RuntimeTestServices.Bundle, content.ToJsonString()));
        Assert.Equal(before, PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, id, new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SaveRefusesMissingSelectorAndPreservesTheAuthoredGoal(bool source)
    {
        var elements = SaveFixture.Elements;
        var bench = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("delayed_signal"), new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var goal = bench.Puzzle.Goal;
        Assert.Equal(new SignalNodeId("signal"), goal.SourceNode);
        Assert.Equal(new SignalNodeId("signal"), goal.TargetNode);
        var invalid = source ? goal with { SourceNode = default } : goal with { TargetNode = default };
        var forged = SaveFixture.Forged(bench with { Puzzle = bench.Puzzle with { Goal = invalid } }, 100);
        SaveFixture.Refused(WorkshopSaveRejection.OutOfRange, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, elements, forged));
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(bench, new(100))));
        Assert.Equal(goal, loaded.Construction.Puzzle.Goal);
        Assert.Equal(bench, loaded.Construction);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SaveRefusesAnUndeclaredLocalSelectorAsChangedAuthoredSettings(bool source)
    {
        var elements = SaveFixture.Elements;
        var bench = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("delayed_signal"), new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var goal = source ? bench.Puzzle.Goal with { SourceNode = new("missing") } :
            bench.Puzzle.Goal with { TargetNode = new("missing") };
        var forged = SaveFixture.Forged(bench with { Puzzle = bench.Puzzle with { Goal = goal } }, 100);
        Assert.Equal(WorkshopEditRejection.PuzzleSettings,
            Assert.Throws<WorkshopEditRejectedException>(() => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, elements, forged)).Reason);
        Assert.Equal(new SignalNodeId("signal"), bench.Puzzle.Goal.SourceNode);
        Assert.Equal(new SignalNodeId("signal"), bench.Puzzle.Goal.TargetNode);
    }

    [Fact]
    public void AuthoredIntegrityGoalBindsTheDeclaredObservationAndCurrentSaveField()
    {
        _ = SaveFixture.Elements;
        var content = JsonNode.Parse(File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json")))!.AsArray();
        var row = content.Single(item => item!["id"]!.GetValue<string>() == "first_principles")!;
        var instance = row["placements"]![0]!["instance"]!;
        instance["part"] = "balloon";
        instance["parameters"] = JsonNode.Parse("""{"mass":0.5,"radius":0.36,"bounce":0.2,"buoyancy":11.5,"drag":0.4}""");
        row["goal"] = JsonNode.Parse("""{"kind":"IntegrityBroken","owner":"fixture_1","observation":1}""");
        var definition = PuzzleCatalogue.ReadDefinitions(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            content.ToJsonString())[new("first_principles")];
        var construction = definition.CreateSolution(RuntimeTestServices.Bundle, new(1), WorkshopCadenceSettings.Default(), new(20), new(.45f));
        var goal = construction.Puzzle.Goal;
        Assert.Equal(new IntegrityGoalSelector(new(20), new(1)), goal.Integrity);
        Assert.True(construction.Instances.Identities.TryIntegrity(goal.Integrity!.Value, out _));
        // Decode the actual canonical save frame separately from the installed catalogue's unchanged lesson settings.
        var bytes = SaveFixture.Forged(construction, 100);
        var record = WorkshopSaveCodec.Open(RuntimeTestServices.Core.Codecs.Commands, bytes).Construction!.Value;
        Assert.Equal(goal, WorkshopAuthoringFlatBuffers.MapConstructionRecord(record).Puzzle.Goal);
        foreach (var invalid in new[] { 0, 999 })
        {
            row["goal"]!["observation"] = invalid;
            Assert.Throws<InvalidDataException>(() => PuzzleCatalogue.ReadDefinitions(RuntimeTestServices.Core,
                RuntimeTestServices.Bundle, content.ToJsonString()));
        }
    }
}
