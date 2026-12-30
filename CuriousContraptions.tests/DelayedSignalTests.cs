using CuriousContraptions.Abstractions;
using System.Buffers.Binary;
using System.Text.Json;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed class DelayedSignalTests
{

    [Fact]
    public void AuthoredSourceIdentityRejectsMalformedUnknownMissingAndDuplicateFieldsAtomically()
    {
        var before = Lesson(.45f);
        var fixture = PuzzleCatalogue.Definition(new("delayed_signal")).Placements[1].Instance;
        Assert.Equal(new PartId("switch"), fixture.Part);
        Assert.True(fixture.Parameters.ContainsKey(new("trigger_threshold")));
        foreach (var json in new[] { "{}", "[]", "[{\"id\":\"x\",\"id\":\"x\"}]" })
            Assert.Throws<System.IO.InvalidDataException>(() => PuzzleContentReader.ReadIndex(json));
        Assert.ThrowsAny<JsonException>(() => PuzzleContentReader.ReadIndex("{"));
        Assert.Equal(before, Lesson(.45f));
        var reversed = before with { Instances = new(before.Instances.Reverse().ToArray()) };
        reversed.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle); // source lookup uses identity, not first generic-instance position.
    }

    [Fact]
    public void F32PhaseAtFarOriginKeepsTinyOffsetsAndOrdinalBorrow()
    {
        var start = new ActivationTime(uint.MaxValue - 480, 0f);
        var at = new ActivationTime(uint.MaxValue, 0f);
        Assert.False(WorkshopGoalEvaluator.ElapsedAtLeast(start, at with { Phase = -float.Epsilon }, new(1f)));
        Assert.True(WorkshopGoalEvaluator.ElapsedAtLeast(start, at, new(1f)));
        Assert.True(WorkshopGoalEvaluator.ElapsedAtLeast(start, at with { Phase = float.Epsilon }, new(1f)));
        var borrowed = new ActivationTime(uint.MaxValue - 481, 2047f);
        Assert.True(WorkshopGoalEvaluator.ElapsedAtLeast(borrowed, at with { Phase = -2047f }, new(1f)));
        Assert.False(WorkshopGoalEvaluator.ElapsedAtLeast(borrowed,
            new(uint.MaxValue - 1, -2047f), new(1f)));
    }

    private static WorkshopConstruction Lesson(float precision) =>
        PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("delayed_signal"), new(1), WorkshopCadenceSettings.Default(), new(1), new(precision));

    [Theory]
    [InlineData(0, .2)]
    [InlineData(.45, .47)]
    [InlineData(1, .8)]
    public void SourceFixturesInventoryThresholdAndCanonicalRoundtrip(double precision, double threshold)
    {
        var construction = Lesson((float)precision);
        Assert.Equal([new PuzzleInventoryRow(new PartId("delay"), 1)], construction.Puzzle.Inventory);
        Assert.All(construction.Instances, value => Assert.True(value.Locked));
        Assert.Equal(new CellOrigin(-48,64,0), Payloads.First(construction).Cell);
        var trigger = construction.Instances.OfType<WorkshopGenericInstance>().Single(instance => instance.PartId == new PartId("switch"));
        Assert.Equal(new CellOrigin(-48,16,0), trigger.Cell);
        Assert.Equal(new CellOrigin(48,16,0), construction.Instances.Single(instance => instance.PartId == new PartId("lamp")).Cell);
        Assert.Equal((float)threshold, trigger.Parameters[new ParameterId("trigger_threshold")]);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1,2));
        Assert.Equal(1,scene.Triggers.Length);
        Assert.Equal((float)threshold, scene.Triggers[0].Threshold.Value);
        var save = new WorkshopSavedConstruction(construction, new(4));
        Assert.Equal(save, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, save)));
        var changed = construction.WithInstance(RuntimeTestServices.Bundle, WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"), new(4), 0, 1, 0, 0, 0, 0, 1));
        changed = changed with { Connections = new(new(new(2),new PortId("ActivationOut"),new(4),new PortId("ActivationIn"),WorkshopConnectionDomain.Activation),
            new(new(4),new PortId("ActivationOut"),new(3),new PortId("ActivationIn"),WorkshopConnectionDomain.Activation)) };
        Assert.Equal(changed, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(changed,new(5)))).Construction);
        EditRefusal.Is(WorkshopEditRejection.InventoryUnsupported, () => changed.WithInstance(RuntimeTestServices.Bundle, WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), new(5),0,1,0,0,0,0,1)).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.FixedPart, () => construction.WithInstance(RuntimeTestServices.Bundle, Payloads.First(construction) with { Locked=false }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.PuzzleSettings, () => (construction with { Puzzle=construction.Puzzle with { Goal=construction.Puzzle.Goal with { MinimumDuration=new(.5f) } } }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
    }

    [Theory]
    [InlineData(-2048)]
    [InlineData(-.00006103515625)]
    [InlineData(0)]
    [InlineData(.00006103515625)]
    [InlineData(2047)]
    public void SignedPhaseJustBeforeAtAfterAndFarOrigin(double phase)
    {
        var start = new ActivationTime(1000,(float)phase);
        var at = new ActivationTime(1480,(float)phase);
        Assert.True(WorkshopGoalEvaluator.ElapsedAtLeast(start,at,new(1f)));
        var earlier = MathF.BitDecrement((float)phase);
        if (earlier >= -2048f)
            Assert.False(WorkshopGoalEvaluator.ElapsedAtLeast(start,at with { Phase=earlier },new(1f)));
        Assert.False(WorkshopGoalEvaluator.ElapsedAtLeast(at,start,new(0f)));
        Assert.True(WorkshopGoalEvaluator.ElapsedAtLeast(new(uint.MaxValue-480,(float)phase),new(uint.MaxValue,(float)phase),new(1f)));
        Assert.True(WorkshopGoalEvaluator.ElapsedAtLeast(new(1,0f),new(uint.MaxValue,0f),new(120f)));
    }

    [Fact]
    public void DyadicMinimumDoesNotRoundElapsedBeforeComparison()
    {
        Assert.False(WorkshopGoalEvaluator.ElapsedAtLeast(new(0,0f),new(4290,-1f),new(8.9375f)));
        Assert.True(WorkshopGoalEvaluator.ElapsedAtLeast(new(0,0f),new(4290,0f),new(8.9375f)));
        Assert.Throws<ArgumentException>(() => WorkshopGoalEvaluator.ElapsedAtLeast(default,default,new(float.NaN)));
    }

    [Fact]
    public void GoalUsesTargetOccurrenceNotRootCauseOrTimerAndRejectsEarlyLatch()
    {
        var goal = Lesson(1f).Puzzle.Goal;
        var source = new ActivationTime(100,12f);
        var cause = new ActivationCause(new(7),new(1),new(9),source,new(2f), ActivationCauseKind.Physical);
        var sourceNode = new ActivationNodeDeclaration(Lesson(1f).Instances.Identities[new(2)].Signals[new("signal")].Node,new(2),ActivationNodeKind.ContactSource,new(7));
        var targetNode = new ActivationNodeDeclaration(Lesson(1f).Instances.Identities[new(3)].Signals[new("signal")].Node,new(3),ActivationNodeKind.StickyFirstInput,default);
        var trigger = ActivationLatch.From(sourceNode,new(ActivationOccurrenceKind.Contact,sourceNode.Id,source,cause));
        var delayed = ActivationLatch.From(targetNode,new(ActivationOccurrenceKind.TimerElapsed,new(4),new(584,0f),cause));
        var bench = Lesson(1f);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, bench, new(1, 2));
        var read = new WorkshopRead(new(2),new(146), new(146),default,Activations:new([trigger,delayed]));
        Assert.Equal(WorkshopGoalPhase.Solved,WorkshopGoalEvaluator.Evaluate(goal,read,new(2), bench.Instances.Identities, scene));
        Assert.Equal(new ActivationTime(584,0f),WorkshopGoalEvaluator.Occurrence(goal,read,new(2), bench.Instances.Identities, scene));
        Assert.Equal(WorkshopGoalPhase.Waiting,WorkshopGoalEvaluator.Evaluate(goal,read,new(3), bench.Instances.Identities, scene));
        var early = ActivationLatch.From(targetNode,trigger.Occurrence);
        Assert.Equal(WorkshopGoalPhase.Waiting,WorkshopGoalEvaluator.Evaluate(goal,read with { Activations=new([trigger,early]) },new(2), bench.Instances.Identities, scene));
        Assert.Equal(WorkshopGoalPhase.Waiting,WorkshopGoalEvaluator.Evaluate(goal,read with { Activations=new([ActivationLatch.Clear(sourceNode),delayed]) },new(2), bench.Instances.Identities, scene));
        Assert.Equal(WorkshopGoalPhase.Waiting,WorkshopGoalEvaluator.Evaluate(goal,read with { Activations=new([trigger,delayed with { Owner=new(99) }]) },new(2), bench.Instances.Identities, scene));
        Assert.Equal(WorkshopGoalPhase.Waiting,WorkshopGoalEvaluator.Evaluate(goal,new(new(3),new(0),new(0),default),new(3), bench.Instances.Identities, scene));
    }

    [Fact]
    public void ExactAuthoredSourceAndEveryDifficultyFieldArePreserved()
    {
        using var source=JsonDocument.Parse(File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(),"content/puzzles.json")));
        var level=source.RootElement.EnumerateArray().Single(p=>p.GetProperty("id").GetString()=="delayed_signal");
        Assert.Equal("Wait for it", level.GetProperty("presentation").GetProperty("title").GetString());
        Assert.Equal(1,level.GetProperty("inventory").EnumerateArray().Single(row => row.GetProperty("part").GetString() == "delay").GetProperty("count").GetInt32());
        var goal=level.GetProperty("goal");
        Assert.Equal("ActivatedAfter",goal.GetProperty("kind").GetString());
        Assert.Equal("fixture_2",goal.GetProperty("source").GetString());
        Assert.Equal("fixture_3",goal.GetProperty("target").GetString());
        Assert.Equal(1,goal.GetProperty("minimum_seconds").GetInt32());
        foreach(var part in level.GetProperty("placements").EnumerateArray().Select(row => row.GetProperty("instance")))
        {
            Assert.True(part.GetProperty("locked").GetBoolean());
            AuthoredContentAssertions.Profile(part.GetProperty("assistance"),PuzzleCatalogue.Definition(new("delayed_signal")).Placements[1].Instance.Assistance);
        }
        AuthoredContentAssertions.Profile(level.GetProperty("solution")[0].GetProperty("instance").GetProperty("assistance"),PuzzleCatalogue.Definition(new("delayed_signal")).Inventory[0].Assistance);

    }

    [Fact]
    public void PreviousSchemaAndForeignGoalDataReject()
    {
        var bytes=WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(Lesson(1f),new(4)));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4),5);
        SaveFixture.Refused(WorkshopSaveRejection.VerifierRejected, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,bytes));
        var goal=Lesson(1f).Puzzle.Goal;
        Assert.Throws<ArgumentException>(() => (goal with { Body=default }).Validate());
        Assert.Throws<ArgumentException>(() => (goal with { Body=goal.Target, SourceNode=goal.TargetNode }).Validate());
        var command=WorkshopWireFlatBuffers.EncodeCommand(new WorkshopCommand(new(1),WorkshopCommandKind.Construct,new(1),new(1),CompiledSceneFixture.Compile(Lesson(1f)),Session:new(1,2),Cadence:new(1),Projection:new(1)));
        Assert.Equal(WireFaultReason.TrailingBytes, Assert.Throws<WireFaultException>(()=>WorkshopWireFlatBuffers.DecodeCommand([.. command, 12])).Reason);
    }
}
