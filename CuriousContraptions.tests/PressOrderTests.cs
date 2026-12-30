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

    /// <summary>A battery with a connection, selected, with its settings open, and a change of it on its way.</summary>
    private void WithSlowChange(GoesOn how, PlacementAnswer answer, Action<Workshop, PlacementClient, Action> play) => GoingOn(how, goOn =>
    {
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied, new MemoryStore());
        try
        {
            PlaceAt(scene, new("cannon"), new(0, 3, 0));
            PlaceAt(scene, new("battery"), new(-4, 3, 0));
            var (cannon, battery) = (scene.World.Construction.Instances[0].Id, scene.World.Construction.Instances[1].Id);
            Ended(scene.ChangeConnectionAsync(new(battery, new("Supply"), cannon, new("PowerIn"), WorkshopConnectionDomain.Electrical), true));
            Action(scene, "Save");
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
                if (DisconnectButton() is null) ChosenAgain();
                DisconnectButton()?.EmitSignal(Button.SignalName.Pressed);
                break;
            case Asked.Atmosphere: SelectVacuum(scene); break;
            case Asked.Undo: PressKey(scene, Key.Z, control: true); break;
            case Asked.Save: Action(scene, "Save"); break;
            case Asked.Load: Action(scene, "Load"); break;
            case Asked.Lesson:
                var picker = LevelPicker(scene);
                Pick(picker, Enumerable.Range(0, picker.ItemCount)
                    .Single(i => picker.GetItemText(i) == PuzzleCatalogue.Presentation(new("first_principles")).Title));
                break;
            case Asked.Run:
                if (scene.World.WorkshopPhase != WorkshopSimulationPhase.Running) RunButton(scene).EmitSignal(Button.SignalName.Pressed);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(asked));
        }

        Button? DisconnectButton() =>
            Descendants<Button>(Choices(scene)).FirstOrDefault(button => button.Text == "Remove power to Toy cannon");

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

    /// <summary>A saved Fan that reaches less far than a Fan can be set to is refused in words that a player can act on, and the bench stays.
    /// failure: the page shows the codec's own words, or takes a number that it does not let the player set.</summary>
    [Fact]
    public void ASaveWithANumberOutsideItsRangeSaysWhichOne() => InTurn(() =>
    {
        var store = new MemoryStore();
        var (scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied, store);
        try
        {
            var fan = FanIntegrationTests.Fan();
            store.Bytes = SaveFixture.Forged(new(new(2), WorkshopCadenceSettings.Default(),
                new(fan with { Parameters = new(new Dictionary<ParameterId, float>(fan.Parameters.ToDictionary()) { [new("reach")] = .05f }) })), 5000);
            Action(scene, "Load");
            Assert.Equal("This save cannot be loaded: \"Reach\" of the part \"Fan\" must be from 0.1 to 12 m. Your machine stays as it is.", Status(scene));
            Assert.Equal((0, 0), (client.EditCount, scene.World.Construction.Instances.Count));
        }
        finally { Release(scene); }
    });

    /// <summary>A number that is set or held while a saved machine is being loaded is not in the loaded one. failure: the loaded machine is
    /// changed by a panel of the machine before it.</summary>
    [Fact]
    public void ANumberSetDuringALoadStaysOutOfTheLoadedMachine() => InTurn(() =>
    {
        var store = new MemoryStore();
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied, store);
        try
        {
            Assert.Empty(ClickBench(scene));
            Action(scene, "Save");
            var saved = Battery(scene, "capacity");
            OpenSettings(scene);
            SetNumber(scene, "capacity", "900");
            var loading = new TaskCompletionSource();
            store.LoadReady = loading.Task;
            AskFor(scene, Asked.Load, false);
            SetNumber(scene, "capacity", "901");
            NextKey(scene);
            var held = StepOf(scene, "power_limit", 1);
            held.EmitSignal(BaseButton.SignalName.ButtonDown);
            held._Process(1);
            var sent = client.EditCount;
            loading.SetResult();
            Assert.Equal((saved, sent + 1), (Battery(scene, "capacity"), client.EditCount));
            Assert.Equal("Loaded. Undo brings your machine back.", Status(scene));
        }
        finally { Release(scene); }
    });

    /// <summary>A press on Settings that waits behind a Load belongs to the machine before it. failure: a good load ends in words that say the
    /// machine has changed and that the player shall try again.</summary>
    [Fact]
    public void AButtonOfTheOldMachineIsForgottenByALoad() => InTurn(() =>
    {
        var store = new MemoryStore();
        var (scene, _) = BenchScene(new("battery"), PlacementAnswer.Applied, store);
        try
        {
            Assert.Empty(ClickBench(scene));
            Action(scene, "Save");
            var button = Descendants<Button>(Choices(scene)).Single(button => button.Text == "Settings");
            var loading = new TaskCompletionSource();
            store.LoadReady = loading.Task;
            AskFor(scene, Asked.Load, false);
            NextKey(scene);
            button.EmitSignal(Button.SignalName.Pressed);
            loading.SetResult();
            Assert.Equal("Loaded.", Status(scene));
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
        var store = new MemoryStore();
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied, store);
        try
        {
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var (before, sent) = ((part.Transform, part.Dimensions), client.EditCount);
            var saving = new TaskCompletionSource();
            store.SaveReady = saving.Task;
            Drag(scene, part, gesture);
            Assert.NotEqual(before, (part.Transform, part.Dimensions));
            Action(scene, "Save");
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal((before, sent), ((part.Transform, part.Dimensions), client.EditCount));
            Assert.Equal(WorkshopRejectionWords.StillWorking, Status(scene));
            saving.SetResult();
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

    /// <summary>A double tap on Disconnect takes the connection away once and one on Remove removes once, and the words are those of what was done. failure: the
    /// page says that the machine has changed or that no part is selected, although everything went well.</summary>
    [Fact]
    public void ADoubleTapDoesItOnceAndSaysNothingWrong() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied);
        try
        {
            PlaceAt(scene, new("battery"), new(-4, 3, 0));
            PlaceAt(scene, new("cannon"), new(4, 3, 0));
            var (battery, cannon) = (scene.World.Parts[0], scene.World.Parts[1]);
            Ended(scene.ChangeConnectionAsync(new(battery.AuthoredId, new("Supply"), cannon.AuthoredId, new("PowerIn"), WorkshopConnectionDomain.Electrical), true));
            Assert.Empty(Select(scene, battery));
            var edits = client.EditCount;
            var disconnect = Assert.Single(Descendants<Button>(Choices(scene)), button => button.Text == "Remove power to Toy cannon");
            Twice(() => disconnect.EmitSignal(Button.SignalName.Pressed));
            Assert.Equal((0, edits + 1), (scene.World.Construction.Connections.Count, client.EditCount));
            Assert.StartsWith("Disconnected: ", Status(scene), StringComparison.Ordinal);

            Assert.Empty(Select(scene, scene.World.Parts.Single(part => part.PartId == new PartId("battery"))));
            Twice(() => Action(scene, "Remove"));
            Assert.Equal(new PartId("cannon"), Assert.Single(scene.World.Construction.Instances).PartId);
            Assert.NotEqual("Choose a part that can be moved first.", Status(scene));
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
        Assert.False(broken.GetAwaiter().GetResult());
        Assert.Equal(WorkshopRejectionWords.Defect, Status(scene));
        Assert.Contains("broken press", Assert.Single(godot.Errors.Drain()).ToString(), StringComparison.Ordinal);
        AskFor(scene, Asked.Run, false);
        Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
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
