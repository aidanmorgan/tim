using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What the player has asked for is done, whatever comes after it, and a press takes only what the page shows as free
/// (player-experience.md, rules 1, 2 and 10).</summary>
public sealed partial class PalettePlacementTests
{
    public enum Afterwards { Nothing, Undo, Delete, EmptyBench, AnotherStrand, AnotherTool, Escape }

    private static float CapacityOf(Workshop scene) =>
        ((WorkshopGenericInstance)scene.World.Construction.Instances[0]).Parameters[new("capacity")];

    /// <summary>Asks for a slow change of the battery, whose identity is 1.</summary>
    private static Task<bool> AskForCapacity(Workshop scene, PlacementClient client)
    {
        var battery = (WorkshopGenericInstance)scene.World.Construction.Instances[0];
        client.HoldNextCompletion = true;
        return scene.Ask(_ => scene.ApplyDeclaredParametersAsync(battery.Id,
            new(new Dictionary<ParameterId, float>(battery.Parameters.ToDictionary()) { [new("capacity")] = 900f })));
    }

    /// <summary>The second point completes a connection. It is made in its turn behind a slow change, and only Escape gives it up, with
    /// words. failure: the wire is lost without a word, and Undo takes back the change before it.</summary>
    [Theory]
    [InlineData(Afterwards.Nothing), InlineData(Afterwards.Undo), InlineData(Afterwards.Delete), InlineData(Afterwards.EmptyBench)]
    [InlineData(Afterwards.AnotherStrand), InlineData(Afterwards.AnotherTool), InlineData(Afterwards.Escape)]
    public void AConnectionThatWasAskedForIsMade(Afterwards afterwards) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        Lay(scene, ("battery", -2, 3), ("motor", 2, 3));
        TakeTool(scene, "Power");
        var (from, to) = (SocketAt(scene, 1, "Supply"), SocketAt(scene, 2, "PowerIn"));
        Press(scene, from);
        var edit = AskForCapacity(scene, client);
        Press(scene, to);
        switch (afterwards)
        {
            case Afterwards.Undo: Strike(scene, Key.Z, Key.Z, control: true); break;
            case Afterwards.Delete: Strike(scene, Key.Delete, Key.Delete); break;
            case Afterwards.EmptyBench: Press(scene, EmptyBench(scene)); break;
            case Afterwards.AnotherStrand: Press(scene, from); break;
            case Afterwards.AnotherTool: Strike(scene, Key.Key4, Key.Key4); break;
            case Afterwards.Escape:
                Strike(scene, Key.Escape, Key.Escape);
                Assert.Equal("What was still waiting is not done.", Status(scene));
                break;
        }
        client.Complete();
        Ended(edit);
        Frame(scene);
        Assert.Equal((2, 900f, afterwards is Afterwards.Undo or Afterwards.Escape ? 0 : 1),
            (scene.World.Construction.Instances.Count, CapacityOf(scene), scene.World.Construction.Connections.Count));
        if (afterwards == Afterwards.AnotherTool) Assert.Equal("Belt", ToolTaken(scene));
    }));

    /// <summary>A connection that waits behind a refusal or a failed save is not made, and the reason can be read; the next try is made.
    /// failure: it is made in a machine that the player has not seen, or connecting stays blocked.</summary>
    [Theory]
    [InlineData(Awaited.RefusedEdit)]
    [InlineData(Awaited.FailedSave)]
    public void AConnectionBehindARefusalIsNotMade(Awaited awaited) => InTurn(() =>
    {
        var store = new MemoryStore();
        PlacementClient? client = null;
        OnPageOf(() => { (var made, client) = BenchScene(new("ball"), PlacementAnswer.Applied, store); return made; }, 1366, 650, 1, scene =>
        {
            PlaceAt(scene, new("battery"), new(-2, 3, 0));
            PlaceAt(scene, new("motor"), new(2, 3, 0));
            Frame(scene);
            TakeTool(scene, "Power");
            var saved = new TaskCompletionSource();
            Task edit = Task.CompletedTask;
            if (awaited == Awaited.RefusedEdit)
            {
                client!.Answer = PlacementAnswer.Rejected;
                edit = AskForCapacity(scene, client);
                client.Answer = PlacementAnswer.Applied;
            }
            else
            {
                store.SaveReady = saved.Task;
                Action(scene, "Save");
                store.SaveReady = null;
            }
            Connect();
            Assert.Empty(scene.World.Construction.Connections);
            if (awaited == Awaited.RefusedEdit) client!.Complete();
            else saved.SetException(new IOException("The storage is full."));
            Ended(edit);
            Frame(scene);
            Assert.Empty(scene.World.Construction.Connections);
            Assert.StartsWith(awaited == Awaited.RefusedEdit ? Refused : "Save failed; the previous save is unchanged.", Status(scene), StringComparison.Ordinal);
            Connect();
            Assert.Single(scene.World.Construction.Connections);

            void Connect()
            {
                Press(scene, SocketAt(scene, 1, "Supply"));
                Press(scene, SocketAt(scene, 2, "PowerIn"));
            }
        });
    });

    /// <summary>A number that is still being typed counts before the connection is made. failure: the press on the point only ends the
    /// typing, or the number is lost.</summary>
    [Fact]
    public void AConnectionEndsATypedNumber() => InTurn(() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", -3, 3), ("motor", 0, 3));
        Action(scene, "Menu");
        Action(scene, "Fine rotate");
        TakeTool(scene, "Power");
        Press(scene, SocketAt(scene, 1, "Supply"));
        var field = Assert.IsType<LineEdit>(Named(scene, "LayerDepth"));
        field.GrabFocus();
        field.Text = "1";
        Press(scene, SocketAt(scene, 2, "PowerIn"));
        Assert.Single(scene.World.Construction.Connections);
        Assert.Equal(1, DepthRow(scene).Value);
    }));

    /// <summary>A connection to a part that an earlier Undo takes away is refused with words. failure: nothing happens and nothing is said, or
    /// the page reports a defect.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AConnectionToAPartThatHasGoneSaysWhy(bool onItsPoint) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        PlaceAt(scene, new("battery"), new(-2, 3, 0));
        PlaceAt(scene, new("motor"), new(2, 3, 0));
        Frame(scene);
        TakeTool(scene, "Power");
        var (from, to) = (SocketAt(scene, 1, "Supply"), onItsPoint ? SocketAt(scene, 2, "PowerIn") : BetweenMarks(scene, "Power", 2));
        client.HoldNextCompletion = true;
        Strike(scene, Key.Z, Key.Z, control: true);
        Press(scene, from);
        Press(scene, to);
        client.Complete();
        Frame(scene);
        Assert.Equal((1, 0), (scene.World.Construction.Instances.Count, scene.World.Construction.Connections.Count));
        Assert.Equal("This part is no longer there, so nothing was connected.", Status(scene));
    }));

    /// <summary>In the front view only the parts of the chosen layer take a press, with a tool and without. failure: the player deletes or
    /// connects a pale part in front of the one that was meant.</summary>
    [Fact]
    public void AFrontViewPressTakesThePartOfTheChosenLayer() => OnPage(1366, 650, 1, (scene, _) =>
    {
        PlaceAt(scene, new("battery"), new(0, 3, 2));
        PlaceAt(scene, new("battery"), new(0, 3, 0));
        PlaceAt(scene, new("motor"), new(3, 3, 0));
        Action(scene, "Front view");
        Frame(scene);
        TakeTool(scene, "Power");
        Press(scene, BodyAt(scene, 2));
        Press(scene, BodyAt(scene, 3));
        Assert.Equal(2ul, Assert.Single(scene.World.Construction.Connections).Source.Value);
        Strike(scene, Key.Escape, Key.Escape);
        Press(scene, BodyAt(scene, 2));
        Strike(scene, Key.Delete, Key.Delete);
        Frame(scene);
        Assert.Equal([1ul, 3ul], scene.World.Construction.Instances.Select(part => part.Id.Value));
    });

    /// <summary>A mark never stands under the status line. failure: a press on the words takes a point that the player cannot see.</summary>
    [Fact]
    public void NoMarkStandsUnderTheStatusLine() => OnPage(1366, 650, 1, (scene, _) =>
    {
        for (var turn = 0; turn < 12; turn++) Wheel(scene, EmptyBench(scene), MouseButton.WheelUp);
        TakeTool(scene, "Power");
        var camera = Assert.Single(Descendants<Camera3D>(scene));
        var supply = DeclaredPorts.Current.LocalPosition(ConnectionBench.Part("battery", 1), new("Supply"));
        var words = Named(scene, "WorkshopStatus").GetParent<Control>();
        var wanted = On(words).GetCenter() - camera.UnprojectPosition(new(supply.X, supply.Y, supply.Z)) + camera.UnprojectPosition(Vector3.Zero);
        var place = new Plane(Vector3.Back, 0).IntersectsRay(camera.ProjectRayOrigin(wanted), camera.ProjectRayNormal(wanted));
        Assert.NotNull(place);
        Lay(scene, ("battery", place.Value.X, place.Value.Y));
        var socket = SocketAt(scene, 1, "Supply");
        Assert.True(On(words).HasPoint(socket), $"precondition: the socket at {socket} lies under the words at {On(words)}");
        Assert.All(Marks(scene, "Power"), mark => Assert.False(On(words).HasPoint(mark.At), $"a mark stands at {mark.At} under the words at {On(words)}"));
    });

    /// <summary>The Menu offers the way out of a Run only when there is one. failure: a player who is building reads "Back to building" and
    /// presses a button that does nothing.</summary>
    [Fact]
    public void TheMenuOffersTheWayOutOnlyDuringARun() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Action(scene, "Menu");
        Frame(scene);
        Assert.False(ActionButton(scene, "↶ Reset").IsVisibleInTree());
        Action(scene, "Menu");
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        Frame(scene);
        Action(scene, "Menu");
        Frame(scene);
        Assert.Equal((true, "Back to building"), (ActionButton(scene, "↶ Reset").IsVisibleInTree(), ActionButton(scene, "↶ Reset").Text));
    });

    /// <summary>What is switched off can still be read: 4.5 to 1 with its ground on the panel. failure: pale words on a dark block during
    /// a Run.</summary>
    [Fact]
    public void WhatIsSwitchedOffCanBeRead() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", -2, 3), ("motor", 2, 3));
        Action(scene, "Fine rotate");
        Action(scene, "Menu");
        Frame(scene);
        SwitchedOffAndReadable(scene);
        Action(scene, "Menu");
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        Frame(scene);
        Action(scene, "Menu");
        Frame(scene);
        var during = SwitchedOffAndReadable(scene);
        Assert.Contains("Atmosphere", during);
        Assert.Contains("LayerPicker", during);
    });

    /// <summary>The choices of a fixed part are switched off and can be read. failure: the player cannot see how a fixed part is set.</summary>
    [Fact]
    public void AChoiceOfAFixedPartCanBeRead() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Ended(scene.World.ReplaceConstruction(new(new(2), WorkshopCadenceSettings.Default(), new([ConnectionBench.Part("fan", 1, 0, 3) with { Locked = true }]))));
        Frame(scene);
        Press(scene, BodyAt(scene, 1));
        OpenSettings(scene);
        Frame(scene);
        var choices = Descendants<OptionButton>(Choices(scene)).Select(choice => choice.Name.ToString()).ToArray();
        Assert.NotEmpty(choices);
        Assert.Superset(choices.ToHashSet(), SwitchedOffAndReadable(scene).ToHashSet());
    });

    /// <summary>The names of the buttons and lists on the page that are switched off, each with words that can be read.</summary>
    private static string[] SwitchedOffAndReadable(Workshop scene)
    {
        var off = Descendants<Button>(scene).Where(button => button.Disabled && button.IsVisibleInTree() && button.Text.Length > 0).ToArray();
        var page = Assert.Single(Descendants<WorldEnvironment>(scene)).Environment.BackgroundColor;
        Assert.All(off, button =>
        {
            var box = Assert.IsType<StyleBoxFlat>(button.GetThemeStylebox("disabled"));
            var ground = GroundUnder(button, page).Blend(box.BgColor);
            var ink = ground.Blend(button.GetThemeColor("font_disabled_color"));
            var (one, other) = (ground.SrgbToLinear().Luminance + .05f, ink.SrgbToLinear().Luminance + .05f);
            Assert.True(Mathf.Max(one, other) / Mathf.Min(one, other) >= 4.5f, $"{button.Name} '{button.Text}': {ink} on {ground}");
        });
        return [.. off.Select(button => button.Name.ToString())];
    }

    /// <summary>What the player sees behind a control: the panels it lies in, over the open page.</summary>
    private static Color GroundUnder(Node control, Color page)
    {
        if (control.GetParent() is not { } parent) return page;
        var under = GroundUnder(parent, page);
        return parent is PanelContainer panel && panel.GetThemeStylebox("panel") is StyleBoxFlat box ? under.Blend(box.BgColor) : under;
    }

    /// <summary>When only a reload helps, Run is switched off and stands on the open page. failure: its words are too pale on the blue.</summary>
    [Fact]
    public void ASwitchedOffRunCanBeReadOnTheOpenPage() => OnPage(1366, 650, 1, (scene, client) =>
    {
        PlaceAt(scene, new("battery"), new(-2, 3, 0));
        Frame(scene);
        Press(scene, BodyAt(scene, 1));
        client.Answer = PlacementAnswer.Faulted;
        Action(scene, "Turn 90°");
        client.Answer = PlacementAnswer.Exhausted;
        Action(scene, "↶ Reset");
        Frame(scene);
        Assert.Contains(RunButton(scene).Name.ToString(), SwitchedOffAndReadable(scene));
    });

    /// <summary>While building, the Menu offers "Cancel" for a change that has no answer in time, and only until the answer. failure: the
    /// status line names a button that is not there, or the button stays and does nothing.</summary>
    [Fact]
    public void AnOverdueChangeCanBeCancelledFromTheMenu() => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        Lay(scene, ("battery", -2, 3));
        var edit = AskForCapacity(scene, client);
        client.TransportState = WorkshopTransportState.TimedOut;
        scene._PhysicsProcess(0);
        Action(scene, "Menu");
        Frame(scene);
        var cancel = ActionButton(scene, "↶ Reset");
        Assert.Equal((true, false, "Cancel"), (cancel.IsVisibleInTree(), cancel.Disabled, cancel.Text));
        Assert.Contains("Cancel in the Menu", Status(scene), StringComparison.Ordinal);
        client.TransportState = WorkshopTransportState.Ready;
        client.Complete();
        Ended(edit);
        Frame(scene);
        Assert.False(cancel.IsVisibleInTree());
    }));

    /// <summary>A press that fails says so and names what it drops. failure: the words of the failure replace those about the Run that the
    /// player still waits for.</summary>
    [Fact]
    public void AFailureSaysAlsoWhatIsNotDone() => InTurn(() => OnPage(1366, 650, 1, (scene, _) =>
    {
        var slow = new TaskCompletionSource<bool>();
        var failing = scene.Ask(_ => slow.Task);
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        slow.SetException(new InvalidOperationException("this press fails"));
        Ended(failing);
        Frame(scene);
        Assert.Equal((WorkshopSimulationPhase.Building, "Something went wrong, and it was logged. Try again. What was still waiting is not done."),
            (scene.World.WorkshopPhase, Status(scene)));
        Assert.Contains("this press fails", Assert.Single(godot.Errors.Drain()).ToString(), StringComparison.Ordinal);
    }));

    /// <summary>"Back to building" says so when it drops something that still waited. failure: a press is forgotten without a word.</summary>
    [Fact]
    public void TheWayOutOfARunSaysWhatIsNotDone() => InTurn(() => OnPage(1366, 650, 1, (scene, _) =>
    {
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        Frame(scene);
        var slow = new TaskCompletionSource<bool>();
        var first = scene.Ask(_ => slow.Task);
        Press(scene, EmptyBench(scene));
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        Assert.Equal((WorkshopSimulationPhase.Building, "What was still waiting is not done."), (scene.World.WorkshopPhase, Status(scene)));
        slow.SetResult(true);
        Ended(first);
    }));
}
