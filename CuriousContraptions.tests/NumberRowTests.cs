using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CuriousContraptions.Tests;

/// <summary>The one control for a number, in the settings of a part, while the machine runs and in the menu.</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>One hold on − takes the depth to its limit and one on + brings it back; taps set the last bit. failure: a hold turns
    /// round, runs past the bench or floods the Undo list with depths.</summary>
    [Fact]
    public void ADepthIsHeldToItsLimitAndBack() => InWindow(new(915, 412), new("ball"), (scene, client) =>
    {
        scene.CancelTool();
        var list = OpenMenuWithFineControls(scene);
        var (depth, less, more) = (DepthRow(scene), StepOf(scene, "LayerDepth", -1), StepOf(scene, "LayerDepth", 1));
        SwipeUntilShown(scene, list, less, -1);
        var values = new List<float> { depth.Value };
        depth.Stepped += () => values.Add(depth.Value);
        var commands = client.Commands.Count;
        Hold(less, 7);
        Assert.Equal((0f, -4f), (values[0], values[^1]));
        var down = values.Distinct().ToArray();
        Assert.Equal(down.OrderDescending(), down);

        values.Clear();
        SwipeUntilShown(scene, list, more, -1);
        Touch(Middle(more), true);
        for (var frame = 0; frame < 2000 && depth.Value < .2f; frame++) godot.Engine.Iteration();
        Touch(Middle(more), false);
        Frame(scene);
        Assert.Equal(values.Order(), values);
        for (var tap = 0; tap < 20 && depth.Value < .5f; tap++) Tap(scene, Middle(more));
        Assert.Equal(.5f, depth.Value, .001f);
        Assert.Empty(Undo(scene));
        Assert.Equal("There is nothing to undo.", Status(scene));
        Assert.Equal(.5f, depth.Value, .001f);
        Assert.Equal(commands, client.Commands.Count);

        void Hold(Control button, double seconds)
        {
            Touch(Middle(button), true);
            Rest(scene, seconds);
            Touch(Middle(button), false);
            Frame(scene);
        }
    });

    /// <summary>The depth can be set while a change of the machine is on its way, and it stays when the answer comes. failure: − and + go
    /// off under the finger, or the answer puts the depth back.</summary>
    [Fact]
    public void ADepthCanBeSetWhileAnAnswerIsOnItsWay()
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var (depth, more) = (DepthRow(scene), StepOf(scene, "LayerDepth", 1));
            var before = depth.Value;
            client.HoldNextCompletion = true;
            SelectVacuum(scene);
            Assert.True(depth.Editable && !more.Disabled);
            more.EmitSignal(BaseButton.SignalName.Pressed);
            more.EmitSignal(BaseButton.SignalName.Pressed);
            var set = depth.Value;
            Assert.True(set > before);
            client.Complete();
            Assert.Equal((set, AtmospherePreset.Vacuum), (depth.Value, scene.World.Construction.Atmosphere));
        }
        finally { Release(scene); }
    }

    /// <summary>A mouse that holds + steps on, and a click steps once. failure: only a finger can hold, or a hold counts one step
    /// more when the mouse lets go.</summary>
    [Fact]
    public void AMouseHoldsAStepButtonToo() => InWindow(new(915, 412), scene =>
    {
        scene.CancelTool();
        var list = OpenMenuWithFineControls(scene);
        var (depth, more) = (DepthRow(scene), StepOf(scene, "LayerDepth", 1));
        SwipeUntilShown(scene, list, more, -1);
        Godot.Input.EmulateTouchFromMouse = false;
        var steps = 0;
        depth.Stepped += () => steps++;
        Mouse(Middle(more), true);
        Rest(scene, .1);
        Mouse(Middle(more), false);
        Assert.Equal(1, steps);
        Mouse(Middle(more), true);
        Rest(scene, 1);
        var held = steps;
        Assert.InRange(held, 4, 9);
        Mouse(Middle(more), false);
        Rest(scene, .5);
        Assert.Equal(held, steps);
    });

    /// <summary>A hold on a setting changes the machine once, when it ends, and one Undo takes it back. A hold that ends where it began
    /// changes nothing. failure: every step is a change, so Undo walks back through all of them.</summary>
    [Theory]
    [InlineData("battery", "capacity")]
    [InlineData("counter", "target_count")]
    public void AHoldOnASettingIsOneChangeAndOneUndo(string part, string setting) => InTurn(() =>
    {
        var (scene, client) = BenchScene(new(part), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            OpenSettings(scene);
            var (row, before, edits) = (RowOf(scene, setting), Setting(scene, setting), client.EditCount);
            var more = StepOf(scene, setting, 1);
            Press(more);
            for (var frame = 0; frame < 8; frame++) more._Process(.1);
            Assert.Equal(edits, client.EditCount);
            LetGo(more);
            Assert.Equal(edits + 1, client.EditCount);
            Assert.True(Setting(scene, setting) > before);
            Assert.Equal(row.Value, Setting(scene, setting));
            Assert.Same(row, RowOf(scene, setting));

            Assert.Empty(Undo(scene));
            Assert.Equal(before, Setting(scene, setting));
            Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
            OpenSettings(scene);
            (row, edits) = (RowOf(scene, setting), client.EditCount);
            row.Typed = (before + 1).ToString("R", CultureInfo.InvariantCulture);
            row.Typed = before.ToString("R", CultureInfo.InvariantCulture);
            row.End();
            Assert.Equal(edits, client.EditCount);
        }
        finally { Release(scene); }
    });

    /// <summary>A second tap while the first is on its way meets the same button and counts, whatever the first answer is, and only the
    /// last answer decides about the Run that waits. failure: the list is rebuilt under the finger, a tap is lost, or an old refusal
    /// stops a machine that has the number the player sees.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASecondTapWhileTheFirstIsOnItsWayCounts(bool firstRefused) => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            OpenSettings(scene);
            var (row, more, edits) = (RowOf(scene, "capacity"), StepOf(scene, "capacity", 1), client.EditCount);
            client.HoldNextCompletion = true;
            if (firstRefused) client.Answer = PlacementAnswer.Rejected;
            NextKey(scene);
            Click();
            client.Answer = PlacementAnswer.Applied;
            Click();
            Click();
            Assert.True(GodotObject.IsInstanceValid(more) && !more.Disabled && more.IsVisibleInTree(), "the button went away under the finger");
            var wanted = row.Value;
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Assert.Equal(edits + 1, client.Commands.Count);
            client.Complete();
            Assert.Equal(wanted, Setting(scene, "capacity"));
            Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
            Assert.Equal(edits + 3, client.Commands.Count);

            void Click() { Press(more); LetGo(more); more.EmitSignal(Button.SignalName.Pressed); }
        }
        finally { Release(scene); }
    });

    /// <summary>Numbers of two rows that wait for one answer go one after the other, and each is a step of Undo. failure: the second change
    /// is built on the old part and takes the first one back.</summary>
    [Fact]
    public void NumbersThatWaitInTwoRowsGoOneAfterTheOther() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            OpenSettings(scene);
            var (capacity, power, edits) = (Setting(scene, "capacity"), Setting(scene, "power_limit"), client.EditCount);
            client.HoldNextCompletion = true;
            SelectVacuum(scene);
            SetTo100("capacity");
            SetTo100("power_limit");
            Assert.Equal(edits + 1, client.EditCount);
            client.Complete();
            Assert.Equal((100f, 100f), (Setting(scene, "capacity"), Setting(scene, "power_limit")));
            Assert.Equal(edits + 3, client.EditCount);
            Assert.Empty(Undo(scene));
            Assert.Equal((100f, power), (Setting(scene, "capacity"), Setting(scene, "power_limit")));
            Assert.Empty(Undo(scene));
            Assert.Equal((capacity, power), (Setting(scene, "capacity"), Setting(scene, "power_limit")));
            Assert.Equal(AtmospherePreset.Vacuum, scene.World.Construction.Atmosphere);

            void SetTo100(string setting)
            {
                RowOf(scene, setting).Typed = "100";
                RowOf(scene, setting).End();
            }
        }
        finally { Release(scene); }
    });

    /// <summary>The settings of a fan stay open while the choice of its supply gives it a socket, the socket is connected and the choice is
    /// made back. The connection buttons are always those of the machine. failure: the rows are built anew under the finger, the player is
    /// offered a connection that is gone, or a refused choice stays on the page.</summary>
    [Fact]
    public void AChoiceKeepsTheRowsAndRenewsTheConnectionButtons() => InTurn(() =>
    {
        var (scene, _) = BenchScene(new("fan"), PlacementAnswer.Applied);
        try
        {
            PlaceAt(scene, new("battery"), new(-4, 3, 0));
            PlaceAt(scene, new("fan"), new(0, 3, 0));
            var (battery, fan) = (scene.World.Construction.Instances[0].Id, scene.World.Construction.Instances[1].Id);
            var power = scene.World.Registry.Ports.Of(new("fan")).ToArray().Single(port => port.Domain == WorkshopConnectionDomain.Electrical);
            var supplied = power.Availability!.Value.Option;
            OpenSettings(scene);
            var options = Assert.Single(Descendants<OptionButton>(Choices(scene)), options => options.Name == power.Availability!.Value.Parameter.Value);
            Choice(supplied == 0 ? 1 : 0);
            Shows(connected: false);
            Choice(supplied);
            Assert.Equal(supplied, Fan().Parameters[power.Availability!.Value.Parameter]);
            Shows(connected: false);
            Ended(scene.ChangeConnectionAsync(new(battery, new("Supply"), fan, power.Id, WorkshopConnectionDomain.Electrical), true));
            Shows(connected: true);
            Choice(supplied == 0 ? 1 : 0);
            Shows(connected: scene.World.Construction.Connections.Count == 1);

            WorkshopGenericInstance Fan() => (WorkshopGenericInstance)scene.World.Construction.Instances.Single(part => part.Id == fan);
            void Choice(int option)
            {
                NextKey(scene);
                Pick(options, option);
            }
            void Shows(bool connected)
            {
                Assert.True(GodotObject.IsInstanceValid(options) && options.IsVisibleInTree(), "the rows were built anew");
                Assert.Equal(Fan().Parameters[power.Availability!.Value.Parameter], options.Selected);
                Assert.Equal(connected ? 1 : 0, Descendants<Button>(Choices(scene)).Count(button => button.Text == "Remove power from Battery"));
            }
        }
        finally { Release(scene); }
    });

    /// <summary>A part that the lesson has fixed shows its numbers and none can be set. failure: the player cannot see how strong the
    /// lesson's spring is, or sets a number that is then refused.</summary>
    [Fact]
    public void ALockedPartShowsItsNumbersAndNoneCanBeSet()
    {
        var (scene, _) = BenchScene(new("fan"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var construction = scene.World.Construction;
            Install(scene, construction with { Instances = new(Assert.IsType<WorkshopGenericInstance>(Assert.Single(construction.Instances)) with { Locked = true }) });
            Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
            OpenSettings(scene);
            ShowsTheMachine(scene);
            Assert.All(Descendants<NumberRow>(Choices(scene)), row => Assert.False(row.Editable));
            Assert.All(Descendants<StepButton>(Choices(scene)), button => Assert.True(button.Disabled));
            Assert.All(Descendants<OptionButton>(Choices(scene)), options => Assert.True(options.Disabled));
        }
        finally { Release(scene); }
    }

    /// <summary>A hold on a motor's speed sends one number to the running machine, which is no Undo step, and Reset brings the built
    /// speed back. Reset also forgets a number that is half typed. failure: each step is sent, or Reset sends or keeps a number.</summary>
    [Fact]
    public void AHoldDuringRunSendsOneNumberAndResetBringsTheBuiltOneBack() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("motor"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var authored = scene.World.Construction;
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Refresh(scene);
            var more = StepOf(scene, "speed", 1);
            Press(more);
            for (var frame = 0; frame < 8; frame++) more._Process(.1);
            LetGo(more);
            var speed = RowOf(scene, "speed").Value;
            Assert.True(speed > Setting(scene, "speed"));
            Assert.Equal(speed, Assert.Single(client.Controls).Value.Scalar);
            Assert.Equal(authored, scene.World.Construction);

            RowOf(scene, "speed").Typed = "9";
            Action(scene, "↶ Reset");
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.Single(client.Controls);
            Assert.Equal(authored.Instances, scene.World.Construction.Instances);
            Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
            OpenSettings(scene);
            ShowsTheMachine(scene);
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Construction.Instances);
        }
        finally { Release(scene); }
    });

    /// <summary>When the page loses the keyboard, a hold and typing end with the number that stands there. failure: after another app the
    /// number runs on by itself, or what was typed is lost.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHiddenPageEndsAHoldAndTyping(bool typing) => InWindow(new(915, 412), scene =>
    {
        scene.CancelTool();
        var list = OpenMenuWithFineControls(scene);
        var (depth, more) = (DepthRow(scene), StepOf(scene, "LayerDepth", 1));
        SwipeUntilShown(scene, list, more, -1);
        if (typing)
        {
            Tap(scene, Middle(Named(scene, "LayerDepth")));
            Type(scene, "2");
        }
        else
        {
            Touch(Middle(more), true);
            Rest(scene, 1);
        }
        scene.PropagateNotification((int)Node.NotificationWMWindowFocusOut);
        Frame(scene);
        var value = depth.Value;
        if (typing) Assert.Equal(2, value); else Assert.True(value > .1f);
        Assert.False(Digits(scene).Visible);
        Rest(scene, 1);
        Assert.Equal(value, depth.Value);
        if (!typing) Touch(Middle(more), false);
        Rest(scene, .5);
        Assert.Equal(value, depth.Value);
    });

    /// <summary>The same for a setting: the hold ends as one change. failure: the machine never gets the number that the row shows.</summary>
    [Fact]
    public void AHiddenPageKeepsTheSettingThatIsHeld()
    {
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            OpenSettings(scene);
            var (row, more, before, edits) = (RowOf(scene, "capacity"), StepOf(scene, "capacity", 1), Setting(scene, "capacity"), client.EditCount);
            Press(more);
            for (var frame = 0; frame < 8; frame++) more._Process(.1);
            scene.PropagateNotification((int)Node.NotificationWMWindowFocusOut);
            Frame(scene);
            for (var frame = 0; frame < 8; frame++) more._Process(.1);
            Assert.True(row.Value > before);
            Assert.Equal((row.Value, edits + 1), (Setting(scene, "capacity"), client.EditCount));
        }
        finally { Release(scene); }
    }

    /// <summary>A list that is built anew under a hold changes nothing. failure: choosing another part sends a number that the player was
    /// still setting.</summary>
    [Fact]
    public void AListThatIsRebuiltDuringAHoldChangesNothing()
    {
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            OpenSettings(scene);
            var (more, authored, edits) = (StepOf(scene, "capacity", 1), scene.World.Construction, client.EditCount);
            Press(more);
            for (var frame = 0; frame < 8; frame++) more._Process(.1);
            Install(scene, authored with { Instances = new(Assert.IsType<WorkshopGenericInstance>(Assert.Single(authored.Instances)) with { Locked = true }) });
            Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
            Assert.Equal(edits + 1, client.EditCount); // The lesson that was installed.
            Assert.Equal(Assert.IsType<WorkshopGenericInstance>(Assert.Single(authored.Instances)).Parameters[new("capacity")], Setting(scene, "capacity"));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A finger types −1.5 on the page's own keys, and a tap on another button ends the typing and presses that button. failure:
    /// the depth cannot be negative on a phone, or the tap only closes the keys.</summary>
    [Fact]
    public void AFingerTypesANumberAndItsNextTapCounts() => InWindow(new(915, 412), scene =>
    {
        scene.CancelTool();
        var list = OpenMenuWithFineControls(scene);
        var (depth, field) = (DepthRow(scene), Named(scene, "LayerDepth"));
        SwipeUntilShown(scene, list, field, -1);
        Tap(scene, Middle(field));
        Type(scene, "1", ".", "5", "7", "Delete", "−");
        Assert.Equal("-1.5", depth.Typed);
        Type(scene, "Done");
        Assert.Equal((-1.5f, false), (depth.Value, Digits(scene).Visible));

        Tap(scene, Middle(field));
        Type(scene, "−", "Done");
        Assert.Equal((-1.5f, "-1.5"), (depth.Value, depth.Typed));
        Assert.Equal("This number is outside the range shown.", Status(scene));

        Tap(scene, Middle(field));
        Type(scene, "2");
        Tap(scene, Middle(StepOf(scene, "LayerDepth", 1)));
        Assert.Equal((2.2f, false), (depth.Value, Digits(scene).Visible));

        Tap(scene, Middle(field));
        Type(scene, "3");
        // The keys may cover anything but their number, and only a finger opens them. At this height they cover what the menu shows beside
        // the number, so the tap goes to a name in the parts list.
        var (pad, other) = (Digits(scene), MiddleButton(Named(scene, "PartsScroll")));
        Assert.False(pad.GetGlobalRect().HasPoint(Middle(other)), "precondition: the name is free");
        var pressed = 0;
        other.Pressed += () => pressed++;
        Tap(scene, Middle(other));
        Assert.Equal((3f, false, 1), (depth.Value, pad.Visible, pressed));
    });

    /// <summary>A setting is typed on the same keys. Minus and point can be pressed only where the number may have them. failure: the
    /// player types a number that can only be refused.</summary>
    [Fact]
    public void TheKeysOfferOnlyWhatANumberMayHave() => InWindow(new(915, 412), new("counter"), (scene, _) =>
    {
        Tap(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(BenchMiddle));
        OpenSettings(scene);
        var pad = Digits(scene);
        pad.Open(RowOf(scene, "target_count"));
        Assert.Equal((false, false), (KeyOf(pad, "−").Visible, KeyOf(pad, ".").Visible));
        KeyOf(pad, "5").EmitSignal(Button.SignalName.Pressed);
        KeyOf(pad, "Done").EmitSignal(Button.SignalName.Pressed);
        Assert.Equal(5, Setting(scene, "target_count"));
        pad.Open(DepthRow(scene));
        Assert.Equal((true, true), (KeyOf(pad, "−").Visible, KeyOf(pad, ".").Visible));
        pad.Close();
    });

    /// <summary>A mouse gets no keys on the page and types into the number; a comma and a point mean the same. After Enter a click elsewhere
    /// takes the keyboard from the field. failure: the keys cover the page of a player who has a keyboard, "1,5" is refused, or a field that
    /// takes no more keys keeps the dark outline of the one in use.</summary>
    [Theory]
    [InlineData("1,5")]
    [InlineData("1.5")]
    public void AMouseTypesIntoTheNumber(string typed) => InWindow(new(915, 412), scene =>
    {
        scene.CancelTool();
        var list = OpenMenuWithFineControls(scene);
        var (depth, field) = (DepthRow(scene), Assert.IsType<LineEdit>(Named(scene, "LayerDepth")));
        SwipeUntilShown(scene, list, field, -1);
        TypeByMouse(scene, field, typed);
        Assert.False(Digits(scene).Visible);
        using (var enter = new InputEventKey { Keycode = Key.Enter, Pressed = true }) Send(enter);
        Assert.Equal(1.5f, depth.Value);
        Mouse(EmptyBench(scene), true);
        Mouse(EmptyBench(scene), false);
        Assert.False(field.HasFocus());
    });

    /// <summary>A click on Run right after a number was typed runs the machine only when the number can be read; otherwise the page says why
    /// it does not. failure: the machine runs with another number than the player typed, and nothing says so.</summary>
    [Theory]
    [InlineData("-", false)]
    [InlineData("1", true)]
    public void RunIsNotPressedAfterANumberThatCannotBeRead(string typed, bool runs) => InWindow(new(1440, 900), scene =>
    {
        scene.CancelTool();
        var list = OpenMenuWithFineControls(scene);
        var field = Assert.IsType<LineEdit>(Named(scene, "LayerDepth"));
        SwipeUntilShown(scene, list, field, -1);
        TypeByMouse(scene, field, typed);
        Click(scene, RunButton(scene));
        Assert.Equal(runs ? WorkshopSimulationPhase.Running : WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
        Assert.Equal(!runs, Status(scene) == "This number is outside the range shown.");
        Assert.False(field.HasFocus());
    });

    /// <summary>A click on another button of the part right after a number was typed: the number goes to the machine only after the lift, and
    /// the click counts only when the number can be read. failure: the number changes the page under the pressed button, or the connection
    /// goes although the number was refused.</summary>
    [Theory]
    [InlineData("-", false)]
    [InlineData("900", true)]
    public void AClickInThePanelWaitsForTheNumberThatItEnds(string typed, bool counts) => InWindow(new(1440, 900), new("battery"), (scene, client) =>
    {
        PlaceAt(scene, new("battery"), new(-4, 3, 0));
        PlaceAt(scene, new("cannon"), new(0, 3, 0));
        var (battery, cannon) = (scene.World.Parts[0], scene.World.Parts[1]);
        Ended(scene.ChangeConnectionAsync(new(battery.AuthoredId, new("Supply"), cannon.AuthoredId, new("PowerIn"), WorkshopConnectionDomain.Electrical), true));
        Assert.Empty(Select(scene, battery));
        OpenSettings(scene);
        Frame(scene);
        var before = Capacity();
        TypeByMouse(scene, Assert.Single(Descendants<LineEdit>(Choices(scene)), field => field.Name == "capacity"), typed);
        var disconnect = Middle(Assert.Single(Descendants<Button>(Choices(scene)), button => button.Text == "Remove power to Toy cannon"));
        var commands = client.Commands.Count;
        Mouse(disconnect, true);
        Assert.Equal(commands, client.Commands.Count);
        Mouse(disconnect, false);
        Frame(scene);
        Assert.Equal((counts ? 900f : before, counts ? 0 : 1), (Capacity(), scene.World.Construction.Connections.Count));
        Assert.Equal(!counts, Status(scene) == "This number is outside the range shown.");

        float Capacity() => Assert.IsType<WorkshopGenericInstance>(
            scene.World.Construction.Instances.Single(part => part.Id == battery.AuthoredId)).Parameters[new("capacity")];
    });

    /// <summary>Clicks the number and types another over it, without Enter.</summary>
    private void TypeByMouse(Workshop scene, LineEdit field, string typed)
    {
        Godot.Input.EmulateTouchFromMouse = false;
        Mouse(Middle(field), true);
        Mouse(Middle(field), false);
        Frame(scene);
        Assert.True(field.HasFocus());
        field.SelectAll();
        foreach (var letter in typed)
        {
            var code = letter switch { ',' => Key.Comma, '.' => Key.Period, '-' => Key.Minus, _ => (Key)letter };
            using var key = new InputEventKey { Keycode = code, Unicode = letter, Pressed = true };
            Send(key);
        }
        Assert.Equal(typed, field.Text);
    }

    /// <summary>Only a mouse gives the field the keyboard, until − or + is pressed. failure: a tap on a number opens the phone's own
    /// keyboard over the page, and a page that is hidden under a hold afterwards goes on stepping, because the browser's typing element
    /// has the focus and not the game.</summary>
    [Fact]
    public void AFingerNeverGivesANumberTheKeyboard() => InWindow(new(1440, 900), new("battery"), (scene, _) =>
    {
        Assert.Empty(ClickBench(scene));
        OpenSettings(scene);
        Frame(scene);
        var field = Assert.Single(Descendants<LineEdit>(Choices(scene)), field => field.Name == "capacity");
        Tap(scene, Middle(field));
        Assert.True(Digits(scene).Visible);
        Assert.Equal((false, true), (field.HasFocus(), field.CaretForceDisplayed));
        Type(scene, "9", "0", "0", "Done");
        Assert.Equal((900f, false, false), (Setting(scene, "capacity"), field.HasFocus(), field.CaretForceDisplayed));

        Godot.Input.EmulateTouchFromMouse = false;
        Mouse(Middle(field), true);
        Mouse(Middle(field), false);
        Assert.Equal((true, false), (field.HasFocus(), Digits(scene).Visible));
        var more = Middle(StepOf(scene, "capacity", 1));
        Mouse(more, true);
        Assert.False(field.HasFocus());
        Mouse(more, false);
    });

    /// <summary>A number can be read on its ground while it stands, while a finger or a mouse types it, and where the lesson has fixed it;
    /// and the one that is typed has another outline. failure: the player types a number that can hardly be seen.</summary>
    [Fact]
    public void ANumberCanBeReadWhileItIsTyped() => InWindow(new(1440, 900), new("battery"), (scene, _) =>
    {
        Assert.Empty(ClickBench(scene));
        OpenSettings(scene);
        Frame(scene);
        var field = Assert.Single(Descendants<LineEdit>(Choices(scene)), field => field.Name == "capacity");
        var quiet = Edge("normal");
        foreach (var (words, ground) in new[] { ("font_color", "normal"), ("font_uneditable_color", "read_only"), ("font_color", "focus") })
            Assert.True(Contrast(field.GetThemeColor(words), Ground(ground)) >= 4.5f, $"{words} on {ground}");
        Assert.NotEqual(quiet, Edge("focus"));
        Tap(scene, Middle(field));
        Assert.NotEqual(quiet, Edge("normal"));
        Assert.True(Contrast(field.GetThemeColor("font_color"), Ground("normal")) >= 4.5f);
        Type(scene, "Done");
        Assert.Equal(quiet, Edge("normal"));

        Color Ground(string state) => Assert.IsType<StyleBoxFlat>(field.GetThemeStylebox(state)).BgColor;
        Color Edge(string state) => Assert.IsType<StyleBoxFlat>(field.GetThemeStylebox(state)).BorderColor;
        static float Contrast(Color one, Color other)
        {
            var (a, b) = (Light(one), Light(other));
            return (MathF.Max(a, b) + .05f) / (MathF.Min(a, b) + .05f);
        }
        // The relative luminance of the web's contrast rules (WCAG 2).
        static float Light(Color colour) { var linear = colour.SrgbToLinear(); return .2126f * linear.R + .7152f * linear.G + .0722f * linear.B; }
    });

    /// <summary>On every size of page the keys lie inside it and off the number, and every key, − and + is big enough for a finger.
    /// failure: the player types blind, or cannot reach a key.</summary>
    [Theory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    [InlineData(320, 568)]
    [InlineData(360, 740)]
    [InlineData(1440, 900)]
    public void TheKeysLieInsideThePageAndOffTheNumber(int width, int height)
    {
        var most = default(PartId);
        InWindow(new(width, height), scene =>
        {
            most = scene.World.Registry.Definitions.MaxBy(part => part.Value.Parameters.Count(setting => setting.Kind != ParameterKind.Choice)).Key;
            OpenMenuWithFineControls(scene);
            Fits(scene, DepthRow(scene));
        });
        InWindow(new(width, height), most, (scene, _) =>
        {
            Assert.Empty(ClickBench(scene));
            OpenSettings(scene);
            var rows = Descendants<NumberRow>(Choices(scene)).ToArray();
            Fits(scene, rows[0]);
            Fits(scene, rows[^1]);
        });
        InWindow(new(width, height), new("motor"), (scene, client) =>
        {
            Assert.Empty(ClickBench(scene));
            client.Phase = WorkshopSimulationPhase.Running;
            Phase(scene, WorkshopSimulationPhase.Running);
            Refresh(scene);
            Fits(scene, RowOf(scene, "speed"));
        });

        void Fits(Workshop scene, NumberRow row)
        {
            for (Node? at = row; at is not null; at = at.GetParent())
                if (at is ScrollContainer list) list.EnsureControlVisible(row);
            Frame(scene);
            var pad = Digits(scene);
            pad.Open(row);
            Frame(scene);
            Assert.True(pad.Visible);
            var page = scene.GetViewport().GetVisibleRect();
            var number = OnPage(row.GetChild<Control>(1));
            Assert.True(page.Encloses(OnPage(pad)), $"the keys {OnPage(pad)} leave the page {page}");
            Assert.False(OnPage(pad).Intersects(number), $"the keys {OnPage(pad)} cover the number {number}");
            Assert.True(!OnPage(pad).Intersects(OnPage(row.Caption.Label)) ||
                Descendants<Label>(pad).Any(label => label.IsVisibleInTree() && label.Text == row.Caption.Words), $"the keys cover the name {row.Caption.Words}");
            Assert.All(Descendants<Button>(pad).Concat(Descendants<StepButton>(row)), key =>
                Assert.True(key.Size.X >= 44 && key.Size.Y >= 44, $"{key.Text} is {key.Size}"));
            pad.Close();
        }
        static Rect2 OnPage(Control control) => control.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, control.Size);
    }

    /// <summary>On a phone's page, where a unit is 1.2 CSS pixels, there is a place for the keys beside a number wherever the number
    /// stands, and they leave its name free or say it. failure: on a small phone the keys cover the number, so the player types without
    /// seeing it, or forgets which setting it is.</summary>
    [Theory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    [InlineData(320, 568)]
    [InlineData(568, 320)]
    [InlineData(360, 740)]
    public void TheKeysFindAPlaceBesideANumberAnywhereOnAPhone(int width, int height)
    {
        using var pad = new NumberPad();
        godot.Tree.Root.AddChild(pad);
        var named = pad.GetCombinedMinimumSize();
        Assert.Single(Descendants<Label>(pad)).Visible = false;
        var plain = pad.GetCombinedMinimumSize();
        godot.Tree.Root.RemoveChild(pad);
        var page = new Vector2(width, height) / 1.2f;
        for (var x = 0f; x <= page.X - 72; x++)
            for (var y = 0f; y <= page.Y - 44; y++)
            {
                var (number, name) = (new Rect2(x, y, 72, 44), new Rect2(x - 48, y - 24, 184, 20));
                var (at, saysName) = NumberPad.Place(plain, named, number, name, page);
                var keys = new Rect2(at, saysName ? named : plain);
                Assert.True(saysName || !keys.Intersects(name), $"the keys {keys} on the page {page} cover the name {name}");
                Assert.True(new Rect2(Vector2.Zero, page).Encloses(keys) && !keys.Intersects(number), $"the keys {keys} on the page {page} for the number {number}");
            }
    }

    /// <summary>− and + take every number of every part from its usual value to both ends of its range, always in their own direction
    /// and in a bearable number of presses. failure: a step that rounds back to the same value, or one fit only for a narrow range.</summary>
    [Fact]
    public void StepsReachBothEndsOfEveryPartsNumbers() => InWindow(new(412, 915), scene =>
    {
        var numbers = scene.World.Registry.Definitions.SelectMany(part => part.Value.Parameters
            .Where(number => number.Kind != ParameterKind.Choice).Select(number => (Part: part.Key, Number: number))).ToArray();
        Assert.NotEmpty(numbers);
        foreach (var (part, number) in numbers)
            foreach (var direction in new[] { -1, 1 })
            {
                var (value, presses) = (number.Default, 0);
                var end = direction < 0 ? number.Minimum : number.Maximum;
                for (; value != end && presses < 200; presses++)
                {
                    var next = NumberStep.Next(value, direction, number.Minimum, number.Maximum, number.Kind == ParameterKind.WholeNumber ? 1 : 0);
                    Assert.True((next - value) * direction > 0, $"{part} {number.Key}: {value} steps to {next}");
                    value = next;
                }
                Assert.True(value == end, $"{part} {number.Key} is at {value} after {presses} presses");
            }
    });

    /// <summary>No setting, run control, socket or prompt of any part shows a name from the code, and every button that connects says
    /// what it connects. failure: the player reads "power_limit" or "MechanicalInput", or sees a picture without a word, and has to
    /// guess.</summary>
    [Fact]
    public void NoPartShowsANameFromTheCode()
    {
        var (scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied);
        try
        {
            scene.CancelTool();
            var named = new List<string>();
            foreach (var (id, definition) in scene.World.Registry.Definitions)
            {
                Choose(scene, id);
                Assert.Empty(ClickBench(scene));
                Assert.Equal(id, Assert.Single(scene.World.Construction.Instances).PartId);
                Read(id);
                if (definition.Parameters.Count > 0)
                {
                    OpenSettings(scene);
                    // Four keys of 44 units and three gaps of 4: a longer name is cut in the panel of keys.
                    Assert.All(Descendants<NumberRow>(Choices(scene)), row => Assert.True(
                        ThemeDB.Singleton.FallbackFont.GetStringSize(row.Caption.Words, fontSize: 12).X <= 188, $"{row.Caption.Words} is cut"));
                    Read(id);
                    var texts = Descendants<Label>(Choices(scene)).Select(label => label.Text).ToArray();
                    Assert.All(definition.Parameters, setting => Assert.Contains(texts, text => text.StartsWith(setting.Label, StringComparison.Ordinal)));
                }
                client.Phase = WorkshopSimulationPhase.Running;
                Phase(scene, WorkshopSimulationPhase.Running);
                Refresh(scene);
                Read(id);
                client.Phase = WorkshopSimulationPhase.Building;
                Phase(scene, WorkshopSimulationPhase.Building);
                Refresh(scene);
                Action(scene, "Remove");
                Assert.Empty(scene.World.Construction.Instances);
            }
            named.AddRange(ConnectionKinds.InToolOrder.Select(kind => ConnectionKinds.RemoveLabel(kind, false, "Battery")).Where(FromTheCode));
            Assert.Empty(named);

            void Read(PartId id) => named.AddRange(Descendants<Control>(Choices(scene)).SelectMany(Words).Where(FromTheCode).Select(text => $"{id}: {text}"));
        }
        finally { Release(scene); }

        static IEnumerable<string> Words(Control control) => control switch
        {
            OptionButton options => Enumerable.Range(0, options.ItemCount).Select(options.GetItemText),
            Button button => [button.Text, button.TooltipText, button.AccessibilityName],
            Label label => [label.Text],
            _ => []
        };
        static bool FromTheCode(string text) => Regex.IsMatch(text, "[a-z][A-Z]|_");
    }

    /// <summary>The player's next key. A refused number holds back only what was asked for before it.</summary>
    private static void NextKey(Workshop scene)
    {
        using var key = new InputEventKey { Keycode = Key.Shift, Pressed = true };
        scene._Input(key);
    }

    /// <summary>The open settings of the selected part, which stay open while its numbers change.</summary>
    private static void OpenSettings(Workshop scene)
    {
        NextKey(scene);
        if (Descendants<Button>(Choices(scene)).SingleOrDefault(button => button.Text == "Settings") is { } settings)
            settings.EmitSignal(Button.SignalName.Pressed);
        Assert.NotEmpty(Descendants<VBoxContainer>(Choices(scene)));
    }

    /// <summary>Enter in every field of the part.</summary>
    private static void EndTyping(Workshop scene)
    {
        NextKey(scene);
        foreach (var field in Descendants<LineEdit>(Choices(scene)).ToArray())
            field.EmitSignal(LineEdit.SignalName.TextSubmitted, field.Text);
        NextKey(scene);
    }

    /// <summary>Every field shows what the part has.</summary>
    private static void ShowsTheMachine(Workshop scene)
    {
        var part = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
        Assert.All(Descendants<LineEdit>(Choices(scene)), field =>
            Assert.Equal(part.Parameters[new(field.Name.ToString())].ToString("R", CultureInfo.InvariantCulture), field.Text));
    }

    private static float Setting(Workshop scene, string key) =>
        Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances)).Parameters[new(key)];
    private static NumberRow RowOf(Workshop scene, string key) => Assert.IsType<NumberRow>(
        Assert.Single(Descendants<LineEdit>(Choices(scene)), field => field.Name == key).GetParent());

    private static void Press(StepButton button) => button.EmitSignal(BaseButton.SignalName.ButtonDown);
    private static void LetGo(StepButton button) => button.EmitSignal(BaseButton.SignalName.ButtonUp);

    private static Button KeyOf(NumberPad pad, string key) => Assert.Single(Descendants<Button>(pad), button => button.Text == key);
    /// <summary>Taps on the page's own keys.</summary>
    private void Type(Workshop scene, params string[] keys)
    {
        foreach (var key in keys) Tap(scene, Middle(KeyOf(Digits(scene), key)));
    }
    private void Mouse(Vector2 at, bool pressed)
    {
        var place = godot.Tree.Root.GetFinalTransform() * at;
        using var mouse = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = place, GlobalPosition = place };
        Send(mouse);
    }

    private static void Pick(OptionButton options, int index)
    {
        options.Select(index);
        options.EmitSignal(OptionButton.SignalName.ItemSelected, index);
    }

    private static void TypeDepth(Workshop scene, string text)
    {
        var field = Assert.IsType<LineEdit>(Named(scene, "LayerDepth"));
        field.Text = text;
        field.EmitSignal(LineEdit.SignalName.TextSubmitted, text);
    }
}
