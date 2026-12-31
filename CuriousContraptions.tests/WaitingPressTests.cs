using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What the player presses in Build while the answer to a change, a save or an open number is still on its way.</summary>
public sealed partial class PalettePlacementTests
{
    public enum Awaited { Edit, RefusedEdit, Save, FailedSave, TypedNumber, UnreadableNumber }
    public enum BenchPress
    {
        Run, Space, Place, PartsList, Undo, DeleteKey, Remove, Turn, LiftStep, LayerStep, MoveToLayer, Disconnect, Configure,
        Lesson, Atmosphere, Save, Load
    }

    public static TheoryData<Awaited, BenchPress> EveryPress()
    {
        var cases = new TheoryData<Awaited, BenchPress>();
        foreach (var awaited in Enum.GetValues<Awaited>())
            foreach (var press in Enum.GetValues<BenchPress>())
                // With a part in hand or the settings shut there is no open number.
                if (awaited is not (Awaited.TypedNumber or Awaited.UnreadableNumber) || press is not (BenchPress.Place or BenchPress.Configure))
                    cases.Add(awaited, press);
        return cases;
    }

    /// <summary>A press waits for the answer and is then done, with the change in the machine first. After a refusal it is not done and the
    /// reason stays to be read. failure: the press is lost without a word, or the machine starts, is saved or is undone without the number
    /// that the player has just set.</summary>
    [Theory]
    [MemberData(nameof(EveryPress))]
    public void APressWaitsForTheAnswerAndIsThenDone(Awaited awaited, BenchPress press) => InTurn(() => Await(awaited, press));

    /// <summary>Plays on one thread, as the page does. Several presses that wait for one answer then go on in turn.</summary>
    private static void InTurn(Action play)
    {
        var turns = new EscapeRecorder();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(turns);
        try { play(); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Assert.Empty(turns.Escaped);
    }
    private static void Ended(Task work) => Assert.Equal(TaskStatus.RanToCompletion, work.Status);
    private static void PlaceAt(Workshop scene, PartId part, Vector3 at) => Ended(scene.Ask(_ => scene.PlaceAsync(part,
        RuntimeTestServices.Placement.Compose(scene.World.Registry.Definitions, scene.World.Construction.Instances, new(part, default, false),
            at, Quaternion.Identity))));

    private void Await(Awaited awaited, BenchPress press)
    {
        var store = new MemoryStore();
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied, store);
        try
        {
            PlaceAt(scene, new("cannon"), new(0, 3, 0));
            PlaceAt(scene, new("battery"), new(-4, 3, 0));
            var (cannon, battery) = (scene.World.Construction.Instances[0].Id, scene.World.Construction.Instances[1].Id);
            Ended(scene.ChangeConnectionAsync(new(battery, new("Supply"), cannon, new("PowerIn"), WorkshopConnectionDomain.Electrical), true));
            Action(scene, "Save");
            Assert.Equal(SavedWords, Status(scene));
            // The same machine is not saved twice.
            if (awaited is Awaited.Save or Awaited.FailedSave || press == BenchPress.Save) store.Bytes = [];
            if (press == BenchPress.Place) Choose(scene, new("ball"));
            if (press == BenchPress.MoveToLayer) TypeDepth(scene, "1");
            if (awaited is Awaited.TypedNumber or Awaited.UnreadableNumber) OpenSettings(scene);
            var (start, stood, commands) = (Battery(), Part().Transform, client.Commands.Count);
            var saved = new TaskCompletionSource();
            Task edit = Task.CompletedTask;
            switch (awaited)
            {
                case Awaited.Edit:
                case Awaited.RefusedEdit:
                    client.HoldNextCompletion = true;
                    if (awaited == Awaited.RefusedEdit) client.Answer = PlacementAnswer.Rejected;
                    edit = scene.Ask(_ => scene.ApplyDeclaredParametersAsync(battery, new(new Dictionary<ParameterId, float>(start.Parameters.ToDictionary())
                        { [new("capacity")] = 900f })));
                    client.Answer = PlacementAnswer.Applied;
                    break;
                case Awaited.Save:
                case Awaited.FailedSave:
                    store.SaveReady = saved.Task;
                    Action(scene, "Save");
                    store.SaveReady = null;
                    break;
                default:
                    client.HoldNextCompletion = awaited == Awaited.TypedNumber;
                    Assert.Single(Descendants<LineEdit>(Choices(scene)), field => field.Name == "capacity").Text =
                        awaited == Awaited.TypedNumber ? "900" : "many";
                    break;
            }
            NextKey(scene);
            scene._Process(0);

            Perform();
            Assert.False(Done(), "the press did not wait");
            Assert.Equal(commands + (awaited is Awaited.Edit or Awaited.RefusedEdit or Awaited.TypedNumber ? 1 : 0), client.Commands.Count);
            if (client.HasHeldCompletion) client.Complete();
            if (awaited == Awaited.Save) saved.SetResult();
            if (awaited == Awaited.FailedSave) saved.SetException(new IOException("The storage is full."));
            Ended(edit);
            scene._Process(0);

            if (awaited is Awaited.Edit or Awaited.Save or Awaited.TypedNumber)
            {
                Assert.True(Done(), "the press was lost: " + Status(scene));
                if (awaited != Awaited.Save) Assert.Equal(900f, Assert.IsType<WorkshopGenericInstance>(
                    client.Commands[commands].Construction!.Value.Instances.Single(part => part.Id == battery)).Parameters[new("capacity")]);
            }
            else
            {
                Assert.False(Done(), "the press was done after a refusal");
                Assert.Equal(commands + (awaited == Awaited.RefusedEdit ? 1 : 0), client.Commands.Count);
                Assert.Equal((WorkshopSimulationPhase.Building, start), (scene.World.WorkshopPhase, Battery()));
                if (awaited == Awaited.FailedSave) Assert.StartsWith("This browser did not save your machine.", Status(scene), StringComparison.Ordinal);
                else Assert.Equal(awaited == Awaited.RefusedEdit ? RefusedAndDropped : "This number is outside the range shown.", Status(scene));
                // The next press is a new one.
                NextKey(scene);
                Perform();
                scene._Process(0);
                Assert.True(Done(), "the refusal holds back the next press too: " + Status(scene));
            }
            if (awaited == Awaited.FailedSave) godot.Errors.Expect("The storage is full.");
            Assert.Empty(godot.Errors.Drain());

            WorkshopGenericInstance? Find() => scene.World.Construction.Instances.SingleOrDefault(part => part.Id == battery) as WorkshopGenericInstance?;
            WorkshopGenericInstance Battery() => Find() ?? throw new InvalidOperationException("The battery is gone.");
            MachinePart Part() => scene.World.Parts.Single(part => part.AuthoredId == battery);
            void Perform()
            {
                switch (press)
                {
                    case BenchPress.Run: RunButton(scene).EmitSignal(Button.SignalName.Pressed); break;
                    case BenchPress.Space: PressKey(scene, Key.Space); break;
                    case BenchPress.Place: Assert.Empty(Click(scene, OnBench(BenchMiddle with { X = 3 }))); break;
                    case BenchPress.PartsList: Choose(scene, new("ball")); break;
                    case BenchPress.Undo: Assert.Empty(Undo(scene)); break;
                    case BenchPress.DeleteKey: PressKey(scene, Key.Delete); break;
                    case BenchPress.Remove: Action(scene, "Remove"); break;
                    case BenchPress.Turn: Action(scene, "Turn 90°"); break;
                    case BenchPress.LiftStep: Action(scene, "↑"); break;
                    case BenchPress.LayerStep: PressKey(scene, Key.Pageup); break;
                    case BenchPress.MoveToLayer: Action(scene, "Move selected here"); break;
                    case BenchPress.Disconnect: Of("Remove power to Toy cannon").EmitSignal(Button.SignalName.Pressed); break;
                    case BenchPress.Configure: Of("Settings").EmitSignal(Button.SignalName.Pressed); break;
                    case BenchPress.Lesson:
                        var lesson = PuzzleCatalogue.Presentation(new("first_principles")).Title;
                        var picker = LevelPicker(scene);
                        Assert.False(picker.Disabled);
                        Pick(picker, Enumerable.Range(0, picker.ItemCount).Single(i => picker.GetItemText(i) == lesson));
                        break;
                    case BenchPress.Atmosphere:
                        Assert.False(Assert.Single(Descendants<OptionButton>(scene), node => node.Name == "Atmosphere").Disabled);
                        SelectVacuum(scene);
                        break;
                    case BenchPress.Save: Action(scene, "Save"); break;
                    case BenchPress.Load: Action(scene, "Load"); break;
                    default: throw new ArgumentOutOfRangeException(nameof(press));
                }
            }
            bool Done() => press switch
            {
                BenchPress.Run or BenchPress.Space => scene.World.WorkshopPhase == WorkshopSimulationPhase.Running,
                BenchPress.Place => scene.World.Construction.Instances.Count == 3,
                BenchPress.PartsList => HasChosen(scene),
                // One Undo takes back the change that was awaited, or else the connection made before it.
                BenchPress.Undo => awaited is Awaited.Edit or Awaited.TypedNumber
                    ? client.Commands.Count == commands + 2 && Battery() == start && scene.World.Construction.Connections.Count == 1
                    : scene.World.Construction.Connections.Count == 0,
                BenchPress.DeleteKey or BenchPress.Remove => Find() is null,
                BenchPress.Turn => !Part().Transform.Basis.IsEqualApprox(stood.Basis),
                BenchPress.LiftStep => Part().Position.Y > stood.Origin.Y + .4f,
                BenchPress.LayerStep => Part().Position.Z > stood.Origin.Z + .4f,
                BenchPress.MoveToLayer => Mathf.IsEqualApprox(Part().Position.Z, 1),
                BenchPress.Disconnect => scene.World.Construction.Connections.Count == 0,
                BenchPress.Configure => Descendants<LineEdit>(Choices(scene)).Any(),
                BenchPress.Lesson => scene.World.Construction.Puzzle.Id == new PuzzleId("first_principles"),
                BenchPress.Atmosphere => scene.World.Construction.Atmosphere == AtmospherePreset.Vacuum,
                BenchPress.Save => client.Commands.Count(command => command.Kind == WorkshopCommandKind.Save) == 2 &&
                    Status(scene) == (awaited == Awaited.Save ? "This machine is saved already." : SavedWords),
                BenchPress.Load => Named(scene, "SavesPanel").Visible,
                _ => throw new ArgumentOutOfRangeException(nameof(press))
            };
        }
        finally { Release(scene); }

        Button Of(string start) => Descendants<Button>(Choices(scene)).First(button => button.Text.StartsWith(start, StringComparison.Ordinal));
        Vector2 OnBench(Vector3 at) => Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(at);
    }

    /// <summary>A machine that is saved already lies safe, so a press that waits for that answer is done. failure: the player's Run is lost.</summary>
    [Fact]
    public void APressBehindASaveOfAMachineThatIsSavedAlreadyIsDone() => InTurn(() =>
    {
        var store = new MemoryStore();
        var (scene, _) = BenchScene(new("ball"), PlacementAnswer.Applied, store);
        try
        {
            PlaceAt(scene, new("ball"), new(0, 3, 0));
            Action(scene, "Save");
            var answer = new TaskCompletionSource();
            store.LoadReady = answer.Task;
            Action(scene, "Save");
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            answer.SetResult();
            Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    });

    /// <summary>A second press on Run while a change is still on its way takes the Run back: the button already says "Back to building".
    /// failure: the machine starts although the player has gone back.</summary>
    [Fact]
    public void ASecondPressOnRunDuringASlowChangeLeadsBack() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            client.HoldNextCompletion = true;
            Assert.Empty(ClickBench(scene));
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            client.Complete();
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.Equal([WorkshopCommandKind.Construct], client.Commands.Select(command => command.Kind));
        }
        finally { Release(scene); }
    });

    /// <summary>A press on the bench that waited behind a Run places nothing, and the page says why. failure: the player taps, no part
    /// comes and nothing tells what to do.</summary>
    [Fact]
    public void ABenchPressBehindARunSaysWhyNothingIsPlaced() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            client.HoldNextCompletion = true;
            Assert.Empty(ClickBench(scene));
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Assert.Empty(ClickBench(scene));
            client.HoldNextCompletion = true;
            client.Complete();
            client.Complete();
            Assert.Equal((WorkshopSimulationPhase.Running, "Press Back to building first."), (scene.World.WorkshopPhase, Status(scene)));
            Assert.Single(scene.World.Construction.Instances);
        }
        finally { Release(scene); }
    });

    /// <summary>A finger that is on a part's connection button while an answer comes keeps its tap, with the settings closed or open.
    /// failure: the button is built anew under the finger and the tap does nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFingerOnAConnectionButtonKeepsItsTapWhenAnAnswerComes(bool settingsOpen) => InTurn(() =>
        InWindow(new(1440, 900), new("battery"), (scene, client) =>
        {
            PlaceAt(scene, new("battery"), new(-4, 3, 0));
            PlaceAt(scene, new("cannon"), new(4, 3, 0));
            var battery = Assert.IsType<WorkshopGenericInstance>(scene.World.Construction.Instances[0]);
            Ended(scene.ChangeConnectionAsync(new(battery.Id, new("Supply"), scene.World.Construction.Instances[1].Id, new("PowerIn"),
                WorkshopConnectionDomain.Electrical), true));
            Assert.Empty(Select(scene, scene.World.Parts.Single(part => part.AuthoredId == battery.Id)));
            if (settingsOpen) OpenSettings(scene);
            Frame(scene);
            var disconnect = Assert.Single(Descendants<Button>(Choices(scene)), button => button.Text == "Remove power to Toy cannon");
            for (Node? at = disconnect; at is not null; at = at.GetParent())
                if (at is ScrollContainer list) list.EnsureControlVisible(disconnect);
            Frame(scene);
            var finger = Middle(disconnect);
            client.HoldNextCompletion = true;
            var edit = scene.Ask(_ => scene.ApplyDeclaredParametersAsync(battery.Id, new(new Dictionary<ParameterId, float>(battery.Parameters.ToDictionary())
                { [new("capacity")] = 900f })));
            Touch(finger, true);
            Frame(scene);
            client.Complete();
            Ended(edit);
            Frame(scene);
            Touch(finger, false);
            Frame(scene);
            Assert.Empty(scene.World.Construction.Connections);
        }));

    /// <summary>An Undo pressed while a part is being placed takes that part back. failure: it takes back the change before it, or
    /// nothing.</summary>
    [Fact]
    public void AnUndoDuringASlowPlacementTakesThePartBack() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            SelectVacuum(scene);
            client.HoldNextCompletion = true;
            Assert.Empty(ClickBench(scene));
            Assert.Empty(Undo(scene));
            Assert.Equal(2, client.EditCount);
            client.Complete();
            Assert.Equal(3, client.EditCount);
            Assert.Empty(scene.World.Construction.Instances);
            Assert.Equal(AtmospherePreset.Vacuum, scene.World.Construction.Atmosphere);
        }
        finally { Release(scene); }
    });

    /// <summary>A drag that begins before the answer moves no part and the page says so; the next drag moves it. failure: the part jumps
    /// when the answer comes, or the player pulls at it and never learns why it stands.</summary>
    [Fact]
    public void ADragThatBeginsBeforeTheAnswerMovesNothingAndSaysWhy() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var stood = part.Position;
            client.HoldNextCompletion = true;
            SelectVacuum(scene);
            Assert.Empty(Click(scene, camera.UnprojectPosition(stood)));
            Pull();
            client.Complete();
            Assert.Equal("The last change is still being worked on. Choose again in a moment.", Status(scene));
            Pull();
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(stood, part.Position);
            Assert.Equal(2, client.EditCount);

            Assert.Empty(Click(scene, camera.UnprojectPosition(stood)));
            Pull();
            Assert.Empty(EndGesture(scene, false));
            Assert.True(part.Position.X > stood.X + .5f, "control: the next drag moves the part");

            void Pull()
            {
                using var motion = new InputEventMouseMotion { Position = camera.UnprojectPosition(stood + Vector3.Right) };
                Assert.Empty(Input(scene, motion));
            }
        }
        finally { Release(scene); }
    });

    /// <summary>The difficulty is changed once, when its slider is let go, and the newest place counts while an answer is on its way.
    /// failure: a drag sends a change for every point it passes, or the last place is put back without a word.</summary>
    [Fact]
    public void TheDifficultySliderMakesOneChangeWhenItIsLetGo() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            var picker = LevelPicker(scene);
            Pick(picker, Enumerable.Range(0, picker.ItemCount)
                .Single(i => picker.GetItemText(i) == PuzzleCatalogue.Presentation(new("first_principles")).Title));
            var slider = Assert.Single(Descendants<HSlider>(scene));
            var edits = client.EditCount;
            client.HoldNextCompletion = true;
            Slide(20, 70, 80);
            Assert.Equal(edits + 1, client.EditCount);
            Assert.True(slider.Editable);
            Slide(40);
            Slide(30, 10);
            client.Complete();
            Assert.Equal(edits + 2, client.EditCount);
            Assert.Equal(.1f, scene.World.Construction.Puzzle.Precision.Value, .001f);
            Assert.Equal(10, slider.Value);

            void Slide(params int[] places)
            {
                slider.EmitSignal(Slider.SignalName.DragStarted);
                foreach (var place in places) slider.Value = place;
                slider.EmitSignal(Slider.SignalName.DragEnded, true);
            }
        }
        finally { Release(scene); }
    });
}
