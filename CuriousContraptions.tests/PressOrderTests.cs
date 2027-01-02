using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>Several things that the player asks for behind one slow change: each is done in its turn, whoever hears the answer first.</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>How the page's work goes on after an answer: at once, later in the order in which it was posted, or without a context, as in
    /// the browser's worker.</summary>
    public enum GoesOn { AtOnce, Posted, WithoutContext }
    public enum Asked { Turn, Remove, Number, Disconnect, Atmosphere, Undo, Save, Load, Lesson, Run }

    private sealed class PostedCalls : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Call, object? State)> _calls = new();
        public override void Post(SendOrPostCallback d, object? state) => _calls.Enqueue((d, state));
        public void Run() { while (_calls.TryDequeue(out var next)) next.Call(next.State); }
    }

    private static void GoingOn(GoesOn how, Action<Action> play)
    {
        var before = SynchronizationContext.Current;
        var posted = new PostedCalls();
        SynchronizationContext.SetSynchronizationContext(how switch
        {
            GoesOn.AtOnce => new EscapeRecorder(), GoesOn.Posted => posted, GoesOn.WithoutContext => null,
            _ => throw new ArgumentOutOfRangeException(nameof(how))
        });
        try { play(posted.Run); }
        finally { SynchronizationContext.SetSynchronizationContext(before); }
    }

    public static TheoryData<GoesOn, Asked> FirstAsked()
    {
        var cases = new TheoryData<GoesOn, Asked>();
        foreach (var how in Enum.GetValues<GoesOn>())
            foreach (var first in Enum.GetValues<Asked>()) cases.Add(how, first);
        return cases;
    }

    /// <summary>The press that comes behind this one. All kinds wait in one line that does not ask what a press is, so in each way of going
    /// on every kind stands once in front and once behind, and the three ways take different neighbours. Five places on, a number comes
    /// behind a Load and a connection behind a lesson, which forget it.</summary>
    private static Asked Behind(GoesOn how, Asked first)
    {
        var kinds = Enum.GetValues<Asked>();
        var further = how switch
        {
            GoesOn.AtOnce => 1, GoesOn.Posted => 5, GoesOn.WithoutContext => 9,
            _ => throw new ArgumentOutOfRangeException(nameof(how))
        };
        return kinds[(Array.IndexOf(kinds, first) + further) % kinds.Length];
    }

    private readonly record struct MachineAfter(WorkshopSimulationPhase Phase, WorkshopConstruction Construction);

    /// <summary>Two presses behind a slow change do the same, in the same order, as for a player who waits for each answer. failure: Run
    /// starts the machine without the turn before it, Save stores a part that was removed, or one of the two is lost.</summary>
    [Theory]
    [MemberData(nameof(FirstAsked))]
    public void PressesBehindASlowChangeAreDoneInTheirOrder(GoesOn how, Asked first)
    {
        var second = Behind(how, first);
        // A number and a connection are of the machine in which they were chosen, so another one that comes to the bench forgets them.
        var forgotten = second is Asked.Number or Asked.Disconnect && first is Asked.Load or Asked.Lesson;
        var (waited, afterWaiting) = Play(how, forgotten ? [first] : [first, second], waits: true);
        var (quick, afterQuick) = Play(how, [first, second], waits: false);
        Assert.True(waited.SequenceEqual(quick),
            $"{first}, {second}: [{string.Join(' ', quick.Select(command => command.Kind))}] and not [{string.Join(' ', waited.Select(command => command.Kind))}]");
        Assert.True(afterWaiting == afterQuick, $"{first}, {second}: another machine stands on the bench");
    }

    private ((WorkshopCommandKind Kind, WorkshopConstruction? Construction)[] Commands, MachineAfter After) Play(GoesOn how, Asked[] presses, bool waits)
    {
        (WorkshopCommandKind, WorkshopConstruction?)[] commands = [];
        MachineAfter after = default;
        WithSlowChange(how, PlacementAnswer.Applied, (scene, client, goOn) =>
        {
            foreach (var asked in presses)
            {
                if (waits) Answer();
                AskFor(scene, asked, waits);
                goOn();
            }
            Answer();
            commands = [.. client.Commands];
            after = new(scene.World.WorkshopPhase, scene.World.Construction);

            void Answer()
            {
                if (client.HasHeldCompletion) client.Complete();
                goOn();
            }
        });
        return (commands, after);
    }

    /// <summary>After a refusal nothing is done that was asked for before the answer, and the reason stays to be read. failure: the machine
    /// starts or is saved without the change that the player believes is in it, or the reason is written over.</summary>
    [Theory]
    [MemberData(nameof(FirstRefused))]
    public void ARefusalDropsWhatWaitsBehindIt(GoesOn how, Asked first) => WithSlowChange(how, PlacementAnswer.Applied, (scene, client, goOn) =>
    {
        var sent = client.Commands.Count;
        AskFor(scene, first, false);
        AskFor(scene, Behind(how, first), false);
        client.Answer = PlacementAnswer.Rejected;
        client.Complete();
        goOn();
        var why = first switch
        {
            Asked.Load => "The machine in this save cannot be built. Your machine stays as it is.",
            Asked.Lesson => LevelRefused,
            _ => Refused
        };
        Assert.Equal((sent + 1, WorkshopSimulationPhase.Building, why + Dropped), (client.Commands.Count, scene.World.WorkshopPhase, Status(scene)));
    });

    /// <summary>All but a save: one that is stored is done, also when the machine does not hear of it.</summary>
    public static TheoryData<GoesOn, Asked> FirstRefused()
    {
        var cases = new TheoryData<GoesOn, Asked>();
        foreach (var how in Enum.GetValues<GoesOn>())
            foreach (var first in Enum.GetValues<Asked>().Where(asked => asked != Asked.Save)) cases.Add(how, first);
        return cases;
    }

    private const string Dropped = " What was still waiting is not done.", RefusedAndDropped = Refused + Dropped;

    /// <summary>Every kind of press waits behind one change that is refused, and none is done. failure: one kind goes past the refusal.</summary>
    [Theory]
    [InlineData(GoesOn.AtOnce), InlineData(GoesOn.Posted), InlineData(GoesOn.WithoutContext)]
    public void NothingAskedForBeforeARefusalIsDone(GoesOn how) => WithSlowChange(how, PlacementAnswer.Rejected, (scene, client, goOn) =>
    {
        var (sent, stood) = (client.Commands.Count, scene.World.Construction);
        foreach (var asked in Enum.GetValues<Asked>()) AskFor(scene, asked, false);
        client.Complete();
        goOn();
        Assert.Equal((sent, WorkshopSimulationPhase.Building, stood, RefusedAndDropped),
            (client.Commands.Count, scene.World.WorkshopPhase, scene.World.Construction, Status(scene)));
    });

    /// <summary>A battery with a connection, selected, with its settings and the list of saves open, and a change of it on its way.</summary>
    private void WithSlowChange(GoesOn how, PlacementAnswer answer, Action<Workshop, PlacementClient, Action> play) => GoingOn(how, goOn =>
    {
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied, new MemoryStore());
        try
        {
            PlaceAt(scene, new("cannon"), new(0, 3, 0));
            PlaceAt(scene, new("battery"), new(-4, 3, 0));
            var (cannon, battery) = (scene.World.Construction.Instances[0].Id, scene.World.Construction.Instances[1].Id);
            Ended(scene.LayStrand(new(battery, new("Supply"), cannon, new("PowerIn"), WorkshopConnectionDomain.Electrical)));
            Action(scene, "Save");
            goOn();
            Action(scene, "Load");
            goOn();
            OpenSettings(scene);
            goOn();
            (client.HoldNextCompletion, client.Answer) = (true, answer);
            SetNumber(scene, "power_limit", "70");
            goOn();
            client.Answer = PlacementAnswer.Applied;
            Assert.True(client.HasHeldCompletion);
            play(scene, client, goOn);
        }
        finally { Release(scene); }
    });

    private static void SetNumber(Workshop scene, string key, string value)
    {
        NextKey(scene);
        var row = RowOf(scene, key);
        row.Typed = value;
        row.End();
    }

    /// <summary>What the player can do then: a button that is gone is not pressed. One who has waited chooses the battery again first.</summary>
    private static void AskFor(Workshop scene, Asked asked, bool waited)
    {
        NextKey(scene);
        switch (asked)
        {
            case Asked.Turn: Action(scene, "Turn 90°"); break;
            case Asked.Remove: Action(scene, "Remove"); break;
            case Asked.Number:
                if (Descendants<LineEdit>(Choices(scene)).All(field => field.Name != "capacity"))
                {
                    if (!ChosenAgain()) break;
                    OpenSettings(scene);
                }
                SetNumber(scene, "capacity", "900");
                break;
            case Asked.Disconnect:
                if (!ChooseWire(scene)) break;
                Action(scene, "Remove");
                // What is chosen after the press is not what it takes away.
                if (scene.World.Parts.SingleOrDefault(part => part.PartId == new PartId("battery")) is { } other) Assert.Empty(Click(scene, OnPage(scene, other.GlobalPosition)));
                break;
            case Asked.Atmosphere: SelectVacuum(scene); break;
            case Asked.Undo: PressKey(scene, Key.Z, control: true); break;
            case Asked.Save: Action(scene, "Save"); break;
            case Asked.Load: LoadRow(scene, RowsShown(scene, kept: false)[0]); break;
            case Asked.Lesson:
                var picker = LevelPicker(scene);
                Pick(picker, LevelList.Item(picker, new("first_principles")));
                break;
            case Asked.Run:
                if (scene.World.WorkshopPhase != WorkshopSimulationPhase.Running) RunButton(scene).EmitSignal(Button.SignalName.Pressed);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(asked));
        }

        bool ChosenAgain()
        {
            if (!waited || scene.World.WorkshopPhase != WorkshopSimulationPhase.Building ||
                scene.World.Parts.SingleOrDefault(part => part.PartId == new PartId("battery")) is not { } battery) return false;
            Assert.Empty(Select(scene, battery));
            return true;
        }
    }

    private static float Battery(Workshop scene, string key) => Assert.IsType<WorkshopGenericInstance>(
        scene.World.Construction.Instances.Single(part => part.PartId == new PartId("battery"))).Parameters[new(key)];

    /// <summary>A number that is set after an Undo stays. failure: the Undo takes the number back and the change that the player wanted to
    /// undo is still there.</summary>
    [Fact]
    public void AnUndoTakesBackTheChangeBeforeItAndNotTheNumberAfterIt() => WithSlowChange(GoesOn.WithoutContext, PlacementAnswer.Applied, (scene, client, _) =>
    {
        AskFor(scene, Asked.Undo, false);
        SetNumber(scene, "capacity", "900");
        client.Complete();
        Assert.NotEqual(70f,Battery(scene, "power_limit"));
        Assert.Equal(900f, Battery(scene, "capacity"));
    });

    /// <summary>When a number is refused, the number and the Run behind it are dropped, both rows show what the machine has and the reason can
    /// be read. failure: "Settings changed." stands there, the machine does not start and nothing says why.</summary>
    [Fact]
    public void ARefusedNumberDropsTheNumberBehindItAndKeepsItsReason() => WithSlowChange(GoesOn.WithoutContext, PlacementAnswer.Rejected, (scene, client, _) =>
    {
        var (capacity, limit, sent) = (Battery(scene, "capacity"), Battery(scene, "power_limit"), client.Commands.Count);
        SetNumber(scene, "capacity", "900");
        AskFor(scene, Asked.Run, false);
        client.Complete();
        Assert.Equal((sent, WorkshopSimulationPhase.Building, RefusedAndDropped), (client.Commands.Count, scene.World.WorkshopPhase, Status(scene)));
        Assert.Equal((capacity, limit), (RowOf(scene, "capacity").Value, RowOf(scene, "power_limit").Value));
    });

    /// <summary>The number under way is refused, and the player has set it again and pressed Run meanwhile. The newer value is sent, and Run
    /// hangs on its answer. failure: a number that the machine would take is lost with the refused one, or the machine starts without
    /// the number that the page shows.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANewerValueOfARefusedNumberTakesItsPlace(bool taken) => WithSlowChange(GoesOn.WithoutContext, PlacementAnswer.Rejected, (scene, client, _) =>
    {
        var (limit, sent) = (Battery(scene, "power_limit"), client.Commands.Count);
        SetNumber(scene, "power_limit", "40");
        AskFor(scene, Asked.Run, false);
        client.Answer = taken ? PlacementAnswer.Applied : PlacementAnswer.Rejected;
        client.Complete();
        Assert.Equal(taken ? [WorkshopCommandKind.Construct, WorkshopCommandKind.Run] : [WorkshopCommandKind.Construct],
            client.Commands.Skip(sent).Select(command => command.Kind));
        Assert.Equal(taken ? 40f : limit, Battery(scene, "power_limit"));
        if (!taken) Assert.Equal((RefusedAndDropped, limit), (Status(scene), RowOf(scene, "power_limit").Value));
    });

    /// <summary>A saved Fan that reaches less far than a Fan can be set to is only counted. failure: the list offers it, and the page takes a
    /// number that it does not let the player set.</summary>
    [Fact]
    public void ASaveWithANumberOutsideItsRangeIsOnlyCounted() => InTurn(() =>
    {
        var store = new MemoryStore();
        var (scene, _) = BenchScene(new("ball"), PlacementAnswer.Applied, store);
        try
        {
            var fan = FanIntegrationTests.Fan();
            store.Bytes = SaveFixture.Forged(new(new(2), WorkshopCadenceSettings.Default(),
                new(fan with { Parameters = new(new Dictionary<ParameterId, float>(fan.Parameters.ToDictionary()) { [new("reach")] = .05f }) })), 5000);
            Assert.Empty(SaveRows(scene));
            Assert.Equal("1 save cannot be opened in this version of the game.", ListWords(scene));
        }
        finally { Release(scene); }
    });

    /// <summary>A number that is set or held while a saved machine is being loaded is not in the loaded one. failure: the loaded machine is
    /// changed by a panel of the machine before it.</summary>
    [Fact]
    public void ANumberSetDuringALoadStaysOutOfTheLoadedMachine() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied, new MemoryStore());
        try
        {
            Assert.Empty(ClickBench(scene));
            Action(scene, "Save");
            var saved = Battery(scene, "capacity");
            OpenSettings(scene);
            SetNumber(scene, "capacity", "900");
            client.HoldNextCompletion = true;
            LoadFirst(scene);
            SetNumber(scene, "capacity", "901");
            NextKey(scene);
            var held = StepOf(scene, "power_limit", 1);
            held.EmitSignal(BaseButton.SignalName.ButtonDown);
            held._Process(1);
            var sent = client.EditCount;
            client.Complete();
            Assert.Equal((saved, sent), (Battery(scene, "capacity"), client.EditCount));
            Assert.Equal("Loaded. Undo brings your machine back.", Status(scene));
        }
        finally { Release(scene); }
    });

    /// <summary>A press on Settings that waits behind a Load belongs to the machine before it. failure: a good load ends in words that say the
    /// machine has changed and that the player shall try again.</summary>
    [Fact]
    public void AButtonOfTheOldMachineIsForgottenByALoad() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied, new MemoryStore());
        try
        {
            Assert.Empty(ClickBench(scene));
            Action(scene, "Save");
            var button = Descendants<Button>(Choices(scene)).Single(button => button.Text == "Settings");
            client.HoldNextCompletion = true;
            LoadFirst(scene);
            NextKey(scene);
            button.EmitSignal(Button.SignalName.Pressed);
            client.Complete();
            Assert.StartsWith("Loaded.", Status(scene), StringComparison.Ordinal);
        }
        finally { Release(scene); }
    });

    /// <summary>A part that is let go while a save is under way goes back, and the page says why. The next drag counts. failure: the part jumps
    /// back without a word, so the player thinks that it cannot stand there.</summary>
    [Theory]
    [InlineData(RunPreviewGesture.Slide)]
    [InlineData(RunPreviewGesture.Lift)]
    [InlineData(RunPreviewGesture.Gizmo)]
    public void ADragThatEndsDuringASaveSaysWhyItIsNotDone(RunPreviewGesture gesture) => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var (before, sent) = ((part.Transform, part.Dimensions), client.EditCount);
            client.HoldNextCompletion = true; // The machine has not taken note of the save.
            Drag(scene, part, gesture);
            Assert.NotEqual(before, (part.Transform, part.Dimensions));
            Action(scene, "Save");
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal((before, sent), ((part.Transform, part.Dimensions), client.EditCount));
            Assert.Equal(WorkshopRejectionWords.StillWorking, Status(scene));
            client.Complete();
            Drag(scene, part, gesture);
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(sent + 1, client.EditCount);
        }
        finally { Release(scene); }
    });

    /// <summary>Ctrl+Z during a drag ends the drag at once, as Run does, and takes back the change before it. failure: the part stays in the
    /// hand until it is let go and is lost then, or the drag is kept beside the undo.</summary>
    [Fact]
    public void UndoEndsADragAtOnce() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var placed = Assert.Single(scene.World.Parts).Transform;
            Drag(scene, Assert.Single(scene.World.Parts), RunPreviewGesture.Slide);
            Assert.Empty(EndGesture(scene, false));
            var moved = Assert.Single(scene.World.Parts).Transform;
            Assert.NotEqual(placed, moved);
            Drag(scene, Assert.Single(scene.World.Parts), RunPreviewGesture.Slide);
            var sent = client.EditCount;
            client.HoldNextCompletion = true;
            PressKey(scene, Key.Z, control: true);
            Assert.Equal(moved, Assert.Single(scene.World.Parts).Transform);
            Assert.Empty(EndGesture(scene, false));
            client.Complete();
            Assert.Equal((placed, sent + 1), (Assert.Single(scene.World.Parts).Transform, client.EditCount));
        }
        finally { Release(scene); }
    });

    /// <summary>A double tap on Remove takes a wire or a part away once, and the words are those of what was done. failure: the page says that the
    /// machine has changed or that nothing is chosen, although everything went well.</summary>
    [Fact]
    public void ADoubleTapDoesItOnceAndSaysNothingWrong() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied);
        try
        {
            PlaceAt(scene, new("battery"), new(-4, 3, 0));
            PlaceAt(scene, new("cannon"), new(4, 3, 0));
            var (battery, cannon) = (scene.World.Parts[0], scene.World.Parts[1]);
            Ended(scene.LayStrand(new(battery.AuthoredId, new("Supply"), cannon.AuthoredId, new("PowerIn"), WorkshopConnectionDomain.Electrical)));
            Assert.True(ChooseWire(scene));
            var edits = client.EditCount;
            Twice(() => Action(scene, "Remove"));
            Assert.Equal((0, edits + 1), (scene.World.Construction.Connections.Count, client.EditCount));
            Assert.StartsWith("Disconnected: ", Status(scene), StringComparison.Ordinal);

            Assert.Empty(Select(scene, scene.World.Parts.Single(part => part.PartId == new PartId("battery"))));
            Twice(() => Action(scene, "Remove"));
            Assert.Equal(new PartId("cannon"), Assert.Single(scene.World.Construction.Instances).PartId);
            Assert.NotEqual("Choose a part or a connection first.", Status(scene));
        }
        finally { Release(scene); }

        void Twice(Action tap)
        {
            var sent = client.EditCount;
            client.HoldNextCompletion = true;
            NextKey(scene);
            tap();
            NextKey(scene);
            tap();
            client.Complete();
            Assert.Equal(sent + 1, client.EditCount);
        }
    });

    /// <summary>Run during a drag of the difficulty slider starts the machine with the difficulty that the slider shows, and the end of the
    /// drag changes nothing more. failure: the machine runs with another difficulty than the page shows.</summary>
    [Fact]
    public void RunDuringADragOfTheDifficultyTakesTheDifficultyFirst() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            AskFor(scene, Asked.Lesson, false);
            var slider = Assert.Single(Descendants<HSlider>(scene));
            var sent = client.Commands.Count;
            slider.EmitSignal(Slider.SignalName.DragStarted);
            slider.Value = 80;
            PressKey(scene, Key.Space);
            slider.EmitSignal(Slider.SignalName.DragEnded, true);
            Assert.Equal([WorkshopCommandKind.Construct, WorkshopCommandKind.Run], client.Commands.Skip(sent).Select(command => command.Kind));
            Assert.Equal((.8f, 80d), (scene.World.Construction.Puzzle.Precision.Value, slider.Value));
        }
        finally { Release(scene); }
    });

    /// <summary>A defect in one press is shown and logged, and the next press works. failure: the page takes no press any more.</summary>
    [Fact]
    public void ADefectInOnePressLeavesTheNextOneWorking() => WithSlowChange(GoesOn.WithoutContext, PlacementAnswer.Applied, (scene, client, _) =>
    {
        var broken = scene.Ask(_ => throw new InvalidOperationException("broken press"));
        client.Complete();
        Assert.False(Finished.Value(broken));
        Assert.Equal(WorkshopRejectionWords.Defect, Status(scene));
        Assert.Contains("broken press", Assert.Single(godot.Errors.Drain()).ToString(), StringComparison.Ordinal);
        AskFor(scene, Asked.Run, false);
        Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
    });

    /// <summary>A failure that has no words, so the page fails once more when it wants to log it. No Run produces that: the page already catches
    /// a failure to show one, so the log is the only step after a press that can still fail.</summary>
    /// <param name="next">What the attempt to read it fails with; a failure that has words when null.</param>
    private sealed class FailureWithoutWords(Exception? next = null) : Exception
    {
        public override string Message => throw next ?? new InvalidOperationException("this failure has no words");
    }

    /// <summary>A press fails, and the page fails again while it reports that. This is logged and shown, and the next press is done. failure:
    /// the line stays occupied for ever, so every later press waits without a word.</summary>
    [Fact]
    public void APressIsDoneAlthoughThePageFailedAfterTheOneBeforeIt() => InTurn(() =>
    {
        var (scene, _) = BenchScene(new("ball"), PlacementAnswer.Applied);
        try
        {
            var broken = scene.Ask(_ => throw new FailureWithoutWords());
            Assert.False(Finished.Value(broken));
            Assert.Contains("this failure has no words", Assert.Single(godot.Errors.Drain()).ToString(), StringComparison.Ordinal);
            Assert.Equal(WorkshopRejectionWords.Defect, Status(scene));

            Assert.True(Finished.Value(scene.Ask(_ => Task.FromResult(true))));
            Ended(scene.Unfinished);
        }
        finally { Release(scene); }
    });

    /// <summary>A Run fails, and the page fails again each time it reports that, so the failure leaves the Run's turn too. It is logged and shown,
    /// and the next press is done. failure: the Run never gets its answer, so the press on Run stays under way and every later press waits.</summary>
    [Fact]
    public void APressIsDoneAlthoughTheFailureOfARunCouldNotBeReported() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied);
        try
        {
            client.NextFailure = new FailureWithoutWords(new FailureWithoutWords());
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Assert.Contains("this failure has no words", Assert.Single(godot.Errors.Drain()).ToString(), StringComparison.Ordinal);
            Assert.Equal(WorkshopRejectionWords.Defect, Status(scene));

            Assert.True(Finished.Value(scene.Ask(_ => Task.FromResult(true))));
            Ended(scene.Unfinished);
        }
        finally { Release(scene); }
    });

    /// <summary>The machine answers Pause, and the page cannot draw its controls after it because one of them is gone. That is logged and shown,
    /// and Resume, which waited behind it, is still sent. failure: the machine takes no command any more, not even the way back.</summary>
    [Fact]
    public void AMachineCommandIsSentAlthoughThePageFailedAfterTheOneBeforeIt() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied);
        try
        {
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Frame(scene);
            var sent = client.Commands.Count;
            client.HoldNextCompletion = true;
            ActionButton(scene, "Pause").EmitSignal(Button.SignalName.Pressed);
            ActionButton(scene, "Resume").EmitSignal(Button.SignalName.Pressed);
            Assert.Equal([WorkshopCommandKind.Pause], client.Commands.Skip(sent).Select(command => command.Kind));
            ActionButton(scene, "Step").Free();
            client.Complete();
            Assert.Equal([WorkshopCommandKind.Pause, WorkshopCommandKind.Resume], client.Commands.Skip(sent).Select(command => command.Kind));
            Assert.Contains(nameof(ObjectDisposedException), string.Join('\n', godot.Errors.Drain()), StringComparison.Ordinal);
            Assert.Equal(WorkshopRejectionWords.Defect, Status(scene));
            Ended(scene.Unfinished);
        }
        finally { Release(scene); }
    });

    /// <summary>The smallest and the largest number that the page names for a setting may be set. failure: the page says "0 to 12" and refuses
    /// 0.</summary>
    [Fact]
    public void TheLimitsThatThePageNamesMayBeSet()
    {
        var (scene, _) = BenchScene(new("ball"), PlacementAnswer.Applied);
        try
        {
            Assert.All(scene.World.Registry.Definitions.SelectMany(part => part.Value.Parameters), setting =>
            {
                foreach (var limit in new[] { setting.Minimum, setting.Maximum })
                    Assert.InRange(float.Parse(Workshop.Limit(limit), System.Globalization.CultureInfo.InvariantCulture), setting.Minimum, setting.Maximum);
            });
        }
        finally { Release(scene); }
    }
}
