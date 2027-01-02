using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>The strand in hand while the machine still checks a change, and after a refusal (spec-play-strands.md, "The strand in hand, state by
/// state").</summary>
public sealed partial class PalettePlacementTests
{
    private const string RopeWaits = "The rope goes on as soon as the last change is done.";

    /// <summary>The page with the real machine, whose next answer can be held back.</summary>
    private void OnTheSlowMachine(Action<Workshop, WorkshopActivationAnimationTests.NativeClient> play) => InTurn(() =>
    {
        using var machine = new WorkshopActivationAnimationTests.NativeClient();
        OnPageOf(() => BenchSceneWithClient(new("ball"), () => Task.FromResult<IWorkshopClient>(machine.Client)), 1366, 650, 1, scene => play(scene, machine));
    });

    /// <summary>As <see cref="LayPulleys"/>, put down by the player: only such parts can be saved, and each is a step of Undo.</summary>
    private void PutPulleysDown(Workshop scene)
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        PlaceAt(scene, new("weight"), new(-4, 3, 0));
        PlaceAt(scene, new("pulley"), new(-1.5f, 5, 0));
        PlaceAt(scene, new("pulley"), new(1.5f, 5, 0));
        PlaceAt(scene, new("weight"), new(4, 3, 0));
        Frame(scene);
        TakeTool(scene, "Rope");
    }

    private void ClickTies(Workshop scene, params ulong[] parts)
    {
        foreach (var part in parts) Press(scene, SocketAt(scene, part, "Tie"));
    }

    /// <summary>Asks for a change that touches no part and no connection, and holds back its answer.</summary>
    private static Task<bool> AskForVacuum(Workshop scene, WorkshopActivationAnimationTests.NativeClient machine)
    {
        machine.HoldNextAcknowledgement = true;
        return scene.ApplyAtmosphereAsync(AtmospherePreset.Vacuum);
    }

    private bool IsRopeInHand(Workshop scene)
    {
        MoveTo(scene, EmptyBench(scene));
        return StrandEnd(scene, "Rope") is not null;
    }

    /// <summary>F1. The list of saves is opened and closed again. failure: the rope and its legs are gone, and nothing says so.</summary>
    [Fact]
    public Task TheListOfSavesLeavesTheRopeInHand() => OnTheRealMachine(scene =>
    {
        LayPulleys(scene);
        ClickTies(scene, 1, 2, 3);
        Action(scene, "Load");
        Frame(scene);
        Assert.True(Named(scene, "SavesPanel").Visible);
        Strike(scene, Key.Escape, Key.Escape);
        Assert.False(Named(scene, "SavesPanel").Visible);
        ClickTies(scene, 4);
        Assert.Equal([(1ul, 2ul), (2ul, 3ul), (3ul, 4ul)], Legs(scene));
        Assert.Empty(Undo(scene));
        Assert.Empty(Legs(scene));
    });

    /// <summary>F2. Each click waits for the change before it. failure: a leg is missing, or one rope is two steps of Undo, because a click was
    /// judged before the clicks in front of it were done. Control: the same clicks with nothing under way.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void QuickClicksLayTheSameRopeAsSlowOnes(bool behindAChange) => OnTheSlowMachine((scene, machine) =>
    {
        LayPulleys(scene);
        var change = behindAChange ? AskForVacuum(scene, machine) : Task.CompletedTask;
        ClickTies(scene, 1, 2, 3, 4);
        Assert.Equal(behindAChange ? 0 : 3, scene.World.Construction.Connections.Count);
        if (behindAChange) machine.ReleaseAcknowledgement();
        Ended(change);
        Frame(scene);
        Assert.Equal([(1ul, 2ul), (2ul, 3ul), (3ul, 4ul)], Legs(scene));
        Strike(scene, Key.Escape, Key.Escape);
        Assert.Empty(Undo(scene));
        Assert.Empty(Legs(scene));
        Assert.Equal(behindAChange ? AtmospherePreset.Vacuum : AtmospherePreset.Standard, scene.World.Construction.Atmosphere);
    });

    /// <summary>F2. The change under way takes the room on the second Pulley. failure: the leg to the first Pulley goes with the one that does not
    /// fit, or a rope jumps over the Pulley that has no room.</summary>
    [Fact]
    public void ALegThatDoesNotFitLeavesTheOnesBeforeInHand() => OnTheSlowMachine((scene, machine) =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("weight", -4, 3), ("pulley", -2, 5), ("pulley", 1.5f, 5), ("weight", 4, 3), ("weight", 0, 3), ("weight", 2.5f, 3));
        TakeTool(scene, "Rope");
        ClickTies(scene, 5, 3);
        machine.HoldNextAcknowledgement = true;
        ClickTies(scene, 6, 1, 2, 3);
        machine.ReleaseAcknowledgement();
        Frame(scene);
        Assert.Equal([(3ul, 5ul), (3ul, 6ul)], Legs(scene));
        Assert.Equal("Pulley already has a rope running over it.", Status(scene));
        ClickTies(scene, 4);
        Assert.Equal([(1ul, 2ul), (2ul, 4ul), (3ul, 5ul), (3ul, 6ul)], Legs(scene));
    });

    /// <summary>F3. Escape three times while a change is checked. failure: a later Escape drops the step of an earlier one, and the rope is back in
    /// hand, or the tool stays.</summary>
    [Fact]
    public void EachEscapeGoesOneStepBack() => OnTheSlowMachine((scene, machine) =>
    {
        LayPulleys(scene);
        ClickTies(scene, 1, 2, 3);
        var change = AskForVacuum(scene, machine);
        for (var press = 0; press < 3; press++) Strike(scene, Key.Escape, Key.Escape);
        machine.ReleaseAcknowledgement();
        Ended(change);
        Frame(scene);
        Assert.Equal([(1ul, 2ul), (2ul, 3ul)], Legs(scene));
        Assert.Null(ToolTaken(scene));
        Assert.False(IsRopeInHand(scene));
        Assert.Empty(Undo(scene));
        Assert.Empty(Legs(scene));
    });

    public enum PressedNext { Nothing, Run, Undo, Save }

    /// <summary>F4. The machine refuses a rope of three legs. failure: a part of it is lost or laid, or what was asked for behind it is done to a
    /// machine without the rope. The next click lays it as it was.</summary>
    [Theory]
    [InlineData(PressedNext.Nothing), InlineData(PressedNext.Run), InlineData(PressedNext.Undo), InlineData(PressedNext.Save)]
    public void ARopeOfManyLegsThatTheMachineRefusesStaysInHand(PressedNext behind) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        var store = Assert.IsType<MemoryStore>(scene.SaveStore);
        PutPulleysDown(scene);
        var parts = scene.World.Construction;
        ClickTies(scene, 1, 2, 3);
        client.RefusesNextFor = WorkshopRejection.InvalidConstruction;
        client.HoldNextCompletion = true;
        ClickTies(scene, 4);
        switch (behind)
        {
            case PressedNext.Nothing: break;
            case PressedNext.Run: RunButton(scene).EmitSignal(BaseButton.SignalName.Pressed); break;
            case PressedNext.Undo: Assert.Empty(Undo(scene)); break;
            case PressedNext.Save: Action(scene, "Save"); break;
            default: throw new ArgumentOutOfRangeException(nameof(behind));
        }
        client.Complete();
        Frame(scene);
        AssertBuiltAs(parts, scene);
        Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
        Assert.Empty(store.Bytes);
        Assert.Equal(behind == PressedNext.Nothing ? Refused : Refused + " What was still waiting is not done.", Status(scene));
        Assert.True(IsRopeInHand(scene));
        client.RefusesNextFor = WorkshopRejection.InvalidConstruction; // This machine shows no rope that it has taken, so what it is asked for is read.
        ClickTies(scene, 4);
        Assert.Equal([(1ul, 2ul), (2ul, 3ul), (3ul, 4ul)], LegsOf(client.Commands[^1].Construction!.Value));
    }));

    /// <summary>The way out of a rope that the machine refuses. failure: each Escape sends the same rope again and is refused again, so that the
    /// player never gets rid of it.</summary>
    [Fact]
    public void EscapeDropsARopeThatTheMachineHasRefused() => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        LayPulleys(scene);
        ClickTies(scene, 1, 2, 3);
        client.Answer = PlacementAnswer.Rejected;
        Strike(scene, Key.Escape, Key.Escape);
        Assert.Equal(Refused, Status(scene));
        Assert.True(IsRopeInHand(scene));
        Strike(scene, Key.Escape, Key.Escape);
        Assert.Equal("The rope is put away and nothing of it is laid. Choose where a new one starts.", Status(scene));
        Assert.Equal("Rope", ToolTaken(scene));
        Assert.False(IsRopeInHand(scene));
        Assert.Empty(scene.World.Construction.Connections);
    }));

    /// <summary>The second press on Run, before the machine has the rope, is the way back. failure: the rope is laid twice or lost, or the machine
    /// runs all the same.</summary>
    [Fact]
    public void RunPressedTwiceWithARopeInHand() => OnTheSlowMachine((scene, machine) =>
    {
        LayPulleys(scene);
        ClickTies(scene, 1, 2, 3);
        machine.HoldNextAcknowledgement = true;
        for (var press = 0; press < 2; press++) RunButton(scene).EmitSignal(BaseButton.SignalName.Pressed);
        machine.ReleaseAcknowledgement();
        Frame(scene);
        Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
        Assert.Equal([(1ul, 2ul), (2ul, 3ul)], Legs(scene));
        Assert.Empty(Undo(scene));
        Assert.Empty(Legs(scene));
    });

    /// <summary>A click that has to wait shows at once what it was for. failure: nothing happens at the click, and the player who clicks again gets
    /// a second leg, a second rope, or a refusal that stops the rest.</summary>
    [Fact]
    public void ASecondClickOnAPartThatWaitsChangesNothing() => OnTheSlowMachine((scene, machine) =>
    {
        LayPulleys(scene);
        var change = AskForVacuum(scene, machine);
        ClickTies(scene, 1, 2, 2);
        MoveTo(scene, EmptyBench(scene));
        Assert.True(MarkAt(scene, "Rope", SocketAt(scene, 2, "Tie")).Lit);
        Assert.False(MarkAt(scene, "Rope", SocketAt(scene, 3, "Tie")).Lit);
        Assert.Equal(RopeWaits, Status(scene));
        ClickTies(scene, 4, 4);
        machine.ReleaseAcknowledgement();
        Ended(change);
        Frame(scene);
        Assert.Equal([(1ul, 2ul), (2ul, 4ul)], Legs(scene));
        Assert.Empty(Undo(scene));
        Assert.Empty(Legs(scene));
    });

    /// <summary>An Undo in the line moves or turns the part that the player has clicked. failure: the wire goes to a place where the player did not
    /// see the part. Control: the Battery, clicked behind the same Undo, has not moved and begins the wire. That a part which has gone is refused is
    /// shown by <see cref="AConnectionToAPartThatHasGoneSaysWhy"/>.</summary>
    [Theory]
    [InlineData(Change.Moved, true), InlineData(Change.Moved, false), InlineData(Change.Turned, false)]
    public void AClickThatWaitedIsRefusedWhenItsPartIsNotWhereItWas(Change change, bool onItsPoint) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        PlaceAt(scene, new("battery"), new(-3, 3, 0));
        PlaceAt(scene, new("motor"), new(2, 3, 0));
        Frame(scene);
        Press(scene, BodyAt(scene, 2));
        var stood = PartOf(scene, 2).GlobalTransform;
        if (change == Change.Moved) Drag(scene, BodyAt(scene, 2), BodyAt(scene, 2) + new Vector2(90, 0));
        else Action(scene, "Turn 90°");
        Assert.NotEqual(stood, PartOf(scene, 2).GlobalTransform);
        TakeTool(scene, "Power");
        var (from, to) = (SocketAt(scene, 1, "Supply"), onItsPoint ? SocketAt(scene, 2, "PowerIn") : BetweenMarks(scene, "Power", 2));
        client.HoldNextCompletion = true;
        Strike(scene, Key.Z, Key.Z, control: true);
        Press(scene, from);
        Press(scene, to);
        client.Complete();
        Frame(scene);
        Assert.Equal(stood, PartOf(scene, 2).GlobalTransform);
        Assert.Empty(scene.World.Construction.Connections);
        Assert.Equal("Electric motor is not where it was at the click, so nothing was connected.", Status(scene));
        Press(scene, SocketAt(scene, 2, "PowerIn"));
        Assert.Equal(1ul, Assert.Single(scene.World.Construction.Connections).Source.Value);
    }));

    /// <summary>A command pressed twice while the finished rope is checked. failure: the putting down that goes before each command lays the rope a
    /// second time, or is refused because it lies there already, and the command is not done.</summary>
    [Theory]
    [InlineData(PressedNext.Run), InlineData(PressedNext.Undo), InlineData(PressedNext.Save)]
    public void ARopeIsLaidOnceWhateverIsPressedWhileItIsChecked(PressedNext pressed) => OnTheSlowMachine((scene, machine) =>
    {
        var store = Assert.IsType<MemoryStore>(scene.SaveStore);
        PutPulleysDown(scene);
        ClickTies(scene, 1, 2, 3);
        machine.HoldNextAcknowledgement = true;
        ClickTies(scene, 4);
        for (var press = 0; press < 2; press++)
            switch (pressed)
            {
                case PressedNext.Run: RunButton(scene).EmitSignal(BaseButton.SignalName.Pressed); break;
                case PressedNext.Undo: Assert.Empty(Undo(scene)); break;
                case PressedNext.Save: Action(scene, "Save"); break;
                case PressedNext.Nothing:
                default: throw new ArgumentOutOfRangeException(nameof(pressed));
            }
        machine.ReleaseAcknowledgement();
        Frame(scene);
        (ulong, ulong)[] laid = pressed == PressedNext.Undo ? [] : [(1, 2), (2, 3), (3, 4)];
        Assert.Equal(laid, Legs(scene));
        Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
        Assert.Equal(pressed switch
        {
            PressedNext.Run => "Connected: Weight to Weight.", // The second press takes the Run back, and then the machine answers for the rope.
            PressedNext.Undo => "Undone: Weight placed.", // The second Undo finds nothing of the rope any more.
            PressedNext.Save => "This machine is saved already.", // The second Save.
            PressedNext.Nothing or _ => throw new ArgumentOutOfRangeException(nameof(pressed))
        }, Status(scene));
        Assert.Equal(pressed == PressedNext.Save, store.Bytes.Length > 0);
        Assert.False(IsRopeInHand(scene));
    });

    /// <summary>A rope that ended loose at a Pulley goes on over another one. failure: Undo names only the first of the new legs, "Pulley connected to
    /// Pulley", and the player does not know which rope has changed.</summary>
    [Fact]
    public Task UndoNamesARopeThatWentOnByItsTwoEnds() => OnTheRealMachine(scene =>
    {
        LayPulleys(scene);
        ClickTies(scene, 1, 2);
        Strike(scene, Key.Escape, Key.Escape);
        ClickTies(scene, 2, 3, 4);
        Assert.Equal("Connected: Weight to Weight.", Status(scene));
        Assert.Empty(Undo(scene));
        Assert.Equal([(1ul, 2ul)], Legs(scene));
        Assert.Equal("Undone: Weight connected to Weight.", Status(scene));
    });
}
