using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What stopped a player without a word (player-experience.md, rules 1, 10 and 12): numbers, sizes, Undo, keys in a Run, the camera and
/// the Menu.</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>A number beyond a limit takes the limit and says so. failure: "Settings changed." for 1000000, which became 14400 without a
    /// word.</summary>
    [Fact]
    public void ANumberBeyondALimitSaysWhichLimitItTook()
    {
        var (scene, _) = BenchScene(new("battery"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            foreach (var (typed, taken, words) in new[]
            {
                ("1000000", 14400f, "Capacity can be at most 14400 J, so it is set to that."),
                ("2000000", 14400f, "Capacity can be at most 14400 J, so it is set to that."), // It had the limit already.
                ("-50", 60f, "Capacity can be no less than 60 J, so it is set to that."),
                ("900", 900f, "Settings changed.") // control
            })
            {
                OpenSettings(scene);
                RowOf(scene, "capacity").Typed = typed;
                EndTyping(scene);
                Assert.Equal((taken, words), (Setting(scene, "capacity"), Status(scene)));
            }
            OpenSettings(scene);
            Enter(scene, "capacity", "1000000");
            Enter(scene, "capacity", "14400"); // It is still set to that.
            Assert.Equal("Capacity can be at most 14400 J, so it is set to that.", Status(scene));
            Action(scene, "↺ Undo");
            Assert.DoesNotContain("set to that", Status(scene), StringComparison.Ordinal);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A refused number is forgotten once one is typed in its row that can be read, also the one that it had: in every setting, and in a
    /// Run. failure: the Wall keeps its height of 2, 2 is typed again, and the line still says that the height must be between its limits.</summary>
    [Theory]
    [InlineData("wall", "height", "50", false)]
    [InlineData("wall", "height", "abc", false)]
    [InlineData("cage","door_opening", "9", false)]
    [InlineData("motor", "speed", "99", true)]
    [InlineData("motor", "speed", "abc", true)]
    public void ARefusedNumberIsForgottenOnceOneIsTyped(string part, string key, string refused, bool runs)
    {
        var scene = SettingsOf(part, runs);
        try
        {
            var row = RowOf(scene, key);
            var had = (row.Value, row.Typed);
            Enter(scene, key, refused);
            Assert.Equal(had, (row.Value, row.Typed));
            Assert.Contains("must be between", Status(scene), StringComparison.Ordinal);
            Enter(scene, key, had.Typed);
            Assert.Equal(had, (row.Value, row.Typed));
            Assert.Equal(runs ? "Back to building restores the starting arrangement." : PartSelected, Status(scene));
        }
        finally { Release(scene); }
    }

    /// <summary>The page's own keys end the typing as Enter does. failure: 2 is tapped after a refused 50, and the line still names the
    /// limits.</summary>
    [Fact]
    public void TheKeysOnThePageTakeTheNumberThatItHad() => InWindow(new(1440, 900), new("wall"), (scene, _) =>
    {
        PlaceAt(scene, new("wall"), new(0, 3, 0));
        Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
        OpenSettings(scene);
        Frame(scene);
        foreach (var (typed, refused) in new[] { ("50", true), ("2", false) })
        {
            Tap(scene, Middle(Assert.Single(Descendants<LineEdit>(Choices(scene)), field => field.Name == "height")));
            Type(scene, [.. typed.Select(key => key.ToString()), "Done"]);
            Assert.Equal((2f, refused), (Setting(scene, "height"), Status(scene) == "Height must be between 0.4 and 6 m."));
        }
    });

    public enum RowGoes { Undone, Removed, ClickedBeside, ClickedBesideInARun }

    /// <summary>What the line says about a number goes when its row goes. failure: no part is chosen, and the line still says what the
    /// speed must be.</summary>
    [Theory]
    [InlineData(RowGoes.Undone)] // control
    [InlineData(RowGoes.Removed)] // control
    [InlineData(RowGoes.ClickedBeside)] // control
    [InlineData(RowGoes.ClickedBesideInARun)]
    public void TheWordsAboutANumberGoWithItsRow(RowGoes way)
    {
        var scene = SettingsOf("motor", way == RowGoes.ClickedBesideInARun);
        try
        {
            Enter(scene, "speed", "abc");
            Assert.Equal("Speed must be between 0 and 20 rad/s.", Status(scene));
            switch (way)
            {
                case RowGoes.Undone: Action(scene, "↺ Undo"); break;
                case RowGoes.Removed: PressKey(scene, Key.Delete); break;
                case RowGoes.ClickedBeside or RowGoes.ClickedBesideInARun:
                    Assert.Empty(Click(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(new(-4, 4, 0))));
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(way), way, null);
            }
            Assert.DoesNotContain(Descendants<LineEdit>(Choices(scene)), field => field.Name == "speed");
            Assert.DoesNotContain("Speed must be", Status(scene), StringComparison.Ordinal);
        }
        finally { Release(scene); }
    }

    /// <summary>What a part offers in a Run is there while the machine still starts, and the words about its number go with it then too.
    /// failure: the page has no words for that phase, so the click beside the part ends in an error.</summary>
    [Fact]
    public void TheWordsAboutANumberGoWhileTheMachineStarts() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("motor"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            client.HoldNextCompletion = true;
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Refresh(scene);
            Enter(scene, "speed", "abc");
            Assert.Equal("Speed must be between 0 and 20 rad/s.", Status(scene));
            Assert.Equal((true, WorkshopSimulationPhase.Starting), (client.HasHeldCompletion, scene.World.WorkshopPhase));
            Assert.Empty(Click(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(new(-4, 4, 0))));
            Assert.Equal("Back to building restores the starting arrangement.", Status(scene));
        }
        finally
        {
            if (client.HasHeldCompletion) client.Complete();
            Release(scene);
        }
    });

    /// <summary>"abc" typed while another setting is on its way: once that is done, the limits are named again only if no number was typed
    /// since, and newer words of another setting stay. failure: the line refuses a number that was taken, or the words for the other
    /// setting go.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)] // control
    public void ARefusedSettingIsNamedAgainOnlyUntilANumberIsTyped(bool typed) => InTurn(() =>
    {
        const string limits = "Capacity must be between 60 and 14400 J.";
        var (scene, client) = BenchScene(new("battery"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            OpenSettings(scene);
            var had = RowOf(scene, "capacity").Typed;
            client.HoldNextCompletion = true;
            Enter(scene, "power_limit", "40");
            Assert.True(client.HasHeldCompletion);
            Enter(scene, "capacity", "abc");
            Assert.Equal(limits, Status(scene));
            if (typed) Enter(scene, "capacity", had);
            Assert.Equal(!typed, Status(scene) == limits);
            client.Complete();
            Frame(scene);
            Assert.Equal(40f, Setting(scene, "power_limit"));
            Assert.Equal(typed ? "Settings changed." : limits, Status(scene));

            Enter(scene, "capacity", "abc");
            Enter(scene, "power_limit", "50");
            Enter(scene, "capacity", had);
            Assert.Equal("Settings changed.", Status(scene));
        }
        finally { Release(scene); }
    });

    /// <summary>A height that is refused in its turn stops what waits behind it, and the line says both of the number. failure: the height that
    /// the Wall has is typed, and the line still says what it must be.</summary>
    [Fact]
    public void ARefusedNumberIsForgottenWithWhatWaitedBehindIt() => InTurn(() =>
    {
        const string both = "Height must be between 0.4 and 6 m. What was still waiting is not done.";
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            OpenSettings(scene);
            var had = RowOf(scene, "height").Typed;
            client.HoldNextCompletion = true;
            Action(scene, "Turn 90°");
            Assert.True(client.HasHeldCompletion);
            Enter(scene, "height", "50");
            PressKey(scene, Key.Delete);
            client.Complete();
            Frame(scene);
            Assert.Equal(both, Status(scene));
            Assert.Single(scene.World.Parts);
            Enter(scene, "height", had);
            Assert.DoesNotContain("must be between", Status(scene), StringComparison.Ordinal);
        }
        finally { Release(scene); }
    });

    /// <summary>When the answer to the change before comes: with the refusal of 50 before the clicks on the field or between them and the first
    /// digit, or there without any refusal.</summary>
    public enum AnswerComes { RefusedBeforeTheClicks, RefusedBeforeTheDigits, TakenBeforeTheDigits }

    /// <summary>A double click marks the whole number, and an answer that comes then leaves it marked, so what is typed takes its place.
    /// failure: a double click on 2.5 marks the 5, or the refusal of 50 puts 2.5 back with nothing marked. 3.5 makes 2.3.5 or 3.52.5 of it,
    /// which is no number, and the line names the limits for the right number. Control: until it is typed the line names them for 50.</summary>
    /// <param name="clicks">d is the second click of a double one for the browser, which counts quick clicks across numbers; s is any other.</param>
    [Theory]
    [InlineData("sd", AnswerComes.RefusedBeforeTheClicks, "3.5")]
    [InlineData("sd", AnswerComes.RefusedBeforeTheClicks, "2.5")]
    [InlineData("dsd", AnswerComes.RefusedBeforeTheClicks, "2.5")]
    [InlineData("sds", AnswerComes.RefusedBeforeTheClicks, "2.5")] // control
    [InlineData("sd", AnswerComes.RefusedBeforeTheDigits, "3.5")]
    [InlineData("sds", AnswerComes.RefusedBeforeTheDigits, "3.5")]
    [InlineData("sds", AnswerComes.RefusedBeforeTheDigits, "2.5")]
    [InlineData("sds", AnswerComes.TakenBeforeTheDigits, "3.5")]
    public void ANumberThatIsTypedOverAMarkedOneTakesItsPlace(string clicks, AnswerComes comes, string typed) =>
        InTurn(() => InWindow(new(1440, 900), new("wall"), (scene, client) =>
    {
        Godot.Input.EmulateTouchFromMouse = false;
        Assert.Empty(ClickBench(scene));
        OpenSettings(scene);
        Enter(scene, "height", "2.5");
        Frame(scene);
        var field = Assert.Single(Descendants<LineEdit>(Choices(scene)), field => field.Name == "height");
        client.HoldNextCompletion = true;
        Click(Middle(StepOf(scene, "width", 1)), false);
        Assert.True(client.HasHeldCompletion);
        if (comes != AnswerComes.TakenBeforeTheDigits)
        {
            Mark("sd");
            Type("50\n");
        }

        if (comes == AnswerComes.RefusedBeforeTheClicks) Answer();
        Mark(clicks);
        if (comes != AnswerComes.RefusedBeforeTheClicks) Answer();
        Assert.Equal(comes != AnswerComes.TakenBeforeTheDigits, Status(scene) == "Height must be between 0.4 and 6 m."); // control
        Type(typed + "\n");
        Assert.Equal((typed, typed), (field.Text, Limit(Setting(scene, "height"))));
        Assert.DoesNotContain("must be between", Status(scene), StringComparison.Ordinal);

        void Answer() { client.Complete(); Frame(scene); }
        void Mark(string with) { foreach (var click in with) Click(Middle(field), click == 'd'); }
        void Click(Vector2 at, bool twice) => ClickOnce(scene, at, twice);
        void Type(string letters) => TypeLetters(scene, letters);
        static string Limit(float value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }));

    /// <summary>What the player clicks while the number of a Run is still being typed.</summary>
    public enum ClickedInARun { OtherPart, Wire, FreeBench }

    /// <summary>A click on the bench in a Run first gives the machine the number that is being typed; one that the machine cannot take keeps
    /// its part chosen, and the next click counts again. failure: the speed is still 6, or the line says nothing and the number is gone.</summary>
    [Theory]
    [InlineData(ClickedInARun.OtherPart, "9")]
    [InlineData(ClickedInARun.Wire, "9")]
    [InlineData(ClickedInARun.FreeBench, "9")]
    [InlineData(ClickedInARun.OtherPart, "-")]
    [InlineData(ClickedInARun.Wire, "99")]
    [InlineData(ClickedInARun.FreeBench, "99")]
    public Task ANumberOfARunCountsBeforeTheClickThatLeavesIt(ClickedInARun clicked, string typed) => OnTheRealMachine(scene =>
    {
        LayTwo(scene, "Power");
        var wire = OnPage(scene, StrandPlaces(scene, above: 3.75f).MinBy(at => Math.Abs(at.X)));
        Phase(scene, WorkshopSimulationPhase.Running);
        Phase(scene, WorkshopSimulationPhase.Paused);
        ChooseMotor();
        var motor = PanelWords(scene);
        Assert.Equal("Speed: 6 rad/s", Speed());

        var field = Assert.Single(Descendants<LineEdit>(RowOf(scene, "speed")));
        ClickOnce(scene, Middle(field), false);
        ClickOnce(scene, Middle(field), true);
        TypeLetters(scene, typed);
        Assert.Equal(typed, field.Text);
        Leave();
        var taken = typed == "9";
        Assert.Equal((!taken, !taken), (PanelWords(scene) == motor, Status(scene) == "Speed must be between 0 and 20 rad/s."));
        if (!taken)
        {
            Leave();
            Assert.NotEqual(motor, PanelWords(scene));
        }
        if (clicked == ClickedInARun.Wire) Assert.StartsWith("Power wire: ", Status(scene), StringComparison.Ordinal);

        Ended(scene.World.PlaybackWorkshop(WorkshopCommandKind.Step));
        Frame(scene);
        ChooseMotor();
        Assert.Equal(taken ? "Speed: 9 rad/s" : "Speed: 6 rad/s", Speed());

        void ChooseMotor() => Press(scene, PlaceOf(2));
        void Leave() => Press(scene, clicked switch
        {
            ClickedInARun.OtherPart => PlaceOf(1),
            ClickedInARun.Wire => wire,
            ClickedInARun.FreeBench => EmptyBench(scene),
            _ => throw new ArgumentOutOfRangeException(nameof(clicked), clicked, null)
        });
        Vector2 PlaceOf(ulong part) => OnPage(scene, scene.World.Parts.Single(standing => standing.AuthoredId == new GpuBodyId(part)).Position);
        string Speed() => Assert.Single(Descendants<Label>(Choices(scene)), label => label.Text.StartsWith("Speed:", StringComparison.Ordinal)).Text;
    });

    private void TypeLetters(Workshop scene, string letters)
    {
        foreach (var letter in letters)
        {
            var code = letter switch
            {
                '.' => Key.Period, '-' => Key.Minus, '\n' => Key.Enter, '\t' => Key.Tab, '\b' => Key.Backspace, '\u007f' => Key.Delete, '\u001b' => Key.Escape,
                _ => (Key)letter
            };
            using var key = new InputEventKey { Keycode = code, PhysicalKeycode = code, Unicode = char.IsControl(letter) ? 0 : letter, Pressed = true };
            Send(key);
            Frame(scene);
        }
    }

    private void ClickOnce(Workshop scene, Vector2 at, bool twice)
    {
        Mouse(at, MouseButton.Left, true, twice);
        Mouse(at, MouseButton.Left, false);
        Frame(scene);
    }

    /// <summary>A number that is only marked stays as it is when the player leaves it with Escape or for another number. failure: the double
    /// click alone empties the number or sends a change.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANumberThatIsOnlyMarkedStays(bool escape) => InWindow(new(1440, 900), new("wall"), (scene, client) =>
    {
        Godot.Input.EmulateTouchFromMouse = false;
        Assert.Empty(ClickBench(scene));
        OpenSettings(scene);
        Enter(scene, "height", "2.5");
        Frame(scene);
        var (row, width) = (RowOf(scene, "height"), RowOf(scene, "width"));
        var (field, edits) = (Assert.Single(Descendants<LineEdit>(row)), client.EditCount);
        ClickOnce(scene, Middle(field), false);
        ClickOnce(scene, Middle(field), true);
        Assert.Equal("2.5", field.GetSelectedText());
        if (escape)
        {
            using var key = new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true };
            Send(key);
        }
        else ClickOnce(scene, width.NumberRect.GetCenter(), false);
        godot.Engine.Iteration();
        Assert.Equal((2.5f, "2.5", edits), (Setting(scene, "height"), field.Text, client.EditCount));
        Assert.False(field.IsEditing());
    });

    /// <summary>The open settings of a Battery beside a Motor: its Capacity (3600 J) and its Most power.</summary>
    private void WithABattery(Action<Workshop, PlacementClient, LineEdit, LineEdit> play) => InTurn(() => OnPage(1440, 900, 1, (scene, client) =>
    {
        Lay(scene, ("battery", -2, 3), ("motor", 2, 3));
        Press(scene, BodyAt(scene, 1));
        OpenSettings(scene);
        Frame(scene);
        var fields = Descendants<LineEdit>(Choices(scene)).ToArray();
        play(scene, client, fields[0], fields[1]);
    }));

    /// <summary>As long as a number field shows the ring, the keys that write belong to it, also after Enter. failure: Backspace removes the
    /// Battery, and the 2 of 250 takes the Power tool. Control: without the ring a 2 takes that tool.</summary>
    [Theory]
    [InlineData("1250\n", "1250", '\b')]
    [InlineData("1250\n", "1250", '\u007f')]
    [InlineData("abc\n", "3600", '\b')]
    public void TheWritingKeysBelongToTheFieldWithTheRing(string first, string holds, char empties) => WithABattery((scene, _, field, _) =>
    {
        ClickOnce(scene, Middle(field), true);
        TypeLetters(scene, first);
        Assert.Equal((holds, holds), (field.Text, field.GetSelectedText()));
        TypeLetters(scene, $"{empties}{empties}");
        Assert.Equal(("", 2), (field.Text, scene.World.Construction.Instances.Count));
        TypeLetters(scene, "250\n");
        Assert.Equal(250, CapacityOf(scene));
        TypeLetters(scene, "300\n");
        Assert.Equal((300f, null), (CapacityOf(scene), ToolTaken(scene)));
        TypeLetters(scene, "\u001b2");
        Assert.NotNull(ToolTaken(scene));
    });

    /// <summary>Space is Run in a number field too, behind the number that is typed there. failure: a space stands in the number, or the
    /// machine runs with 3600. Control: with a number that is refused it does not run.</summary>
    [Theory]
    [InlineData("1250", 1250f, WorkshopSimulationPhase.Running)]
    [InlineData("abc", 3600f, WorkshopSimulationPhase.Building)]
    public void SpaceInANumberRunsTheMachine(string typed, float capacity, WorkshopSimulationPhase then) => WithABattery((scene, _, field, _) =>
    {
        ClickOnce(scene, Middle(field), true);
        TypeLetters(scene, typed + " ");
        Assert.Equal((capacity, then), (CapacityOf(scene), scene.World.WorkshopPhase));
    });

    /// <summary>Tab and Shift+Tab mark the number that they lead to. failure: 77 typed after Tab makes 77120 of 120. Control: a single click
    /// marks nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TabMarksTheNumberThatItLeadsTo(bool back) => WithABattery((scene, _, capacity, power) =>
    {
        var (from, to) = back ? (power, capacity) : (capacity, power);
        ClickOnce(scene, Middle(from), false);
        Assert.False(from.HasSelection());
        using (var tab = new InputEventKey { Keycode = Key.Tab, PhysicalKeycode = Key.Tab, ShiftPressed = back, Pressed = true }) Send(tab);
        Frame(scene);
        Assert.Equal(to.Text, to.GetSelectedText());
        TypeLetters(scene, "77\n");
        Assert.Equal("77", to.Text);
    });

    /// <summary>The first Escape in a field drops what was typed there and says so, and leaves the field; the next one goes a step back.
    /// failure: 1280 stays in the field and counts when the panel closes. Control: where nothing was typed the line says nothing new.</summary>
    [Theory]
    [InlineData("1280", true)]
    [InlineData("\b", true)]
    [InlineData("", false)]
    public void EscapeDropsWhatWasTypedInANumber(string typed, bool dropped) => WithABattery((scene, client, field, _) =>
    {
        var (line, edits) = (Status(scene), client.EditCount);
        ClickOnce(scene, Middle(field), true);
        TypeLetters(scene, typed + "\u001b");
        Assert.Equal(("3600", false, true), (field.Text, field.HasFocus(), field.IsVisibleInTree()));
        Assert.Equal(dropped ? "The typed number is not taken." : line, Status(scene));
        TypeLetters(scene, "\u001b");
        Assert.Empty(Descendants<LineEdit>(Choices(scene)));
        Assert.Equal((3600f, edits), (CapacityOf(scene), client.EditCount));
    });

    /// <summary>In a Run Escape drops a typed number as while building. failure: the speed becomes 9 when the motor is left.</summary>
    [Fact]
    public Task EscapeDropsWhatWasTypedInARun() => OnTheRealMachine(scene =>
    {
        LayTwo(scene, "Power");
        Phase(scene, WorkshopSimulationPhase.Running);
        Phase(scene, WorkshopSimulationPhase.Paused);
        ChooseMotor();
        var field = Assert.Single(Descendants<LineEdit>(RowOf(scene, "speed")));
        ClickOnce(scene, Middle(field), true);
        TypeLetters(scene, "9\u001b");
        Assert.Equal(("6", false, "The typed number is not taken."), (field.Text, field.HasFocus(), Status(scene)));
        Press(scene, EmptyBench(scene));
        Ended(scene.World.PlaybackWorkshop(WorkshopCommandKind.Step));
        Frame(scene);
        ChooseMotor();
        Assert.Contains(Descendants<Label>(Choices(scene)), label => label.Text == "Speed: 6 rad/s");

        void ChooseMotor() => Press(scene, OnPage(scene, scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(2)).Position));
    });

    /// <summary>A key as the browser sends it, with its letter also where Ctrl or Command is held, to whatever has the keyboard.</summary>
    private void StrikeKey(Workshop scene, Key code, bool control = false, bool command = false, bool held = false)
    {
        foreach (var pressed in new[] { true, false })
        {
            using var key = new InputEventKey
            {
                Keycode = code, PhysicalKeycode = code, Unicode = code is >= Key.A and <= Key.Z ? (long)code + 32 : 0, Pressed = pressed,
                CtrlPressed = control, MetaPressed = command
            };
            Send(key);
            for (var frame = 0; held && pressed && frame < 30; frame++) scene._Process(.016);
        }
        Frame(scene);
    }

    /// <summary>After Enter Undo takes the number back, with Ctrl and with Command. failure: the field swallows the key, the Battery keeps 1250
    /// and nothing says so.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UndoAfterEnterTakesTheNumberBack(bool control) => WithABattery((scene, _, field, _) =>
    {
        ClickOnce(scene, Middle(field), true);
        TypeLetters(scene, "1250\n");
        Assert.Equal((1250f, true), (CapacityOf(scene), field.HasFocus()));
        StrikeKey(scene, Key.Z, control, !control);
        Assert.Equal(3600f, CapacityOf(scene));
    });

    /// <summary>Undo drops a number that is typed and not given, and the field waits for another. failure: 1280 stays, or the page takes back
    /// the change before it. Control: the next Undo is the page's.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UndoDropsWhatIsTypedInANumber(bool control) => WithABattery((scene, client, field, _) =>
    {
        ClickOnce(scene, Middle(field), true);
        TypeLetters(scene, "1280");
        var edits = client.EditCount;
        StrikeKey(scene, Key.Z, control, !control);
        Assert.Equal(("3600", "3600", true), (field.Text, field.GetSelectedText(), field.HasFocus()));
        Assert.Equal("The typed number is not taken.", Status(scene));
        Assert.Equal((3600f, edits), (CapacityOf(scene), client.EditCount));
        StrikeKey(scene, Key.Z, control, !control);
        Assert.Equal("There is nothing to undo.", Status(scene));
    });

    /// <summary>Page Up and Page Down change the depth also while its field has the keyboard, and give what is typed first. failure: they only
    /// move the caret.</summary>
    [Theory]
    [InlineData("1\n", Key.Pageup, "1.5")]
    [InlineData("1\n", Key.Pagedown, "0.5")]
    [InlineData("1", Key.Pageup, "1.5")]
    [InlineData("1", Key.Pagedown, "0.5")]
    public void TheDepthKeysWorkInANumber(string typed, Key key, string depth) => InWindow(new(1440, 900), scene =>
    {
        scene.CancelTool();
        var field = DepthFieldByMouse(scene);
        TypeLetters(scene, typed);
        StrikeKey(scene, key);
        Assert.Equal((depth, depth, true), (field.Text, field.GetSelectedText(), field.HasFocus()));
    });

    /// <summary>Opens the menu and double-clicks the number of the depth.</summary>
    private LineEdit DepthFieldByMouse(Workshop scene)
    {
        var list = OpenMenuWithFineControls(scene);
        var field = Assert.IsType<LineEdit>(Named(scene, "LayerDepth"));
        SwipeUntilShown(scene, list, field, -1);
        Godot.Input.EmulateTouchFromMouse = false;
        ClickOnce(scene, Middle(field), true);
        return field;
    }

    /// <summary>A depth key after a number that is refused does nothing more, so the line goes on saying why. failure: the Battery moves, and the
    /// limits are gone before they are read.</summary>
    [Fact]
    public void ADepthKeyLeavesTheLimitsOfARefusedNumber() => WithABattery((scene, _, field, _) =>
    {
        ClickOnce(scene, Middle(field), true);
        TypeLetters(scene, "abc\n");
        var (limits, built) = (Status(scene), scene.World.Construction);
        TypeLetters(scene, "abc");
        StrikeKey(scene, Key.Pageup);
        Assert.Equal((limits, built), (Status(scene), scene.World.Construction));
        Assert.Equal(("3600", "3600", true), (field.Text, field.GetSelectedText(), field.HasFocus()));
    });

    /// <summary>In a Run the keys that build give a typed speed and then say why they rest. failure: nothing is said, or the speed is
    /// lost.</summary>
    [Theory]
    [InlineData("9\n", Key.Z)]
    [InlineData("9\n", Key.Pageup)]
    [InlineData("9", Key.Pagedown)]
    public Task TheKeysThatBuildSayWhyTheyRestInANumber(string typed, Key key) => OnTheRealMachine(scene =>
    {
        LayTwo(scene, "Power");
        Phase(scene, WorkshopSimulationPhase.Running);
        Phase(scene, WorkshopSimulationPhase.Paused);
        Press(scene, OnPage(scene, scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(2)).Position));
        var field = Assert.Single(Descendants<LineEdit>(RowOf(scene, "speed")));
        ClickOnce(scene, Middle(field), true);
        TypeLetters(scene, typed);
        StrikeKey(scene, key, control: key == Key.Z);
        Assert.Equal(("9", "9", "Press Back to building first."), (field.Text, field.GetSelectedText(), Status(scene)));
    });

    /// <summary>A number that cannot be set leaves the page its keys: in a Run that Space began in its field, and for a part that the lesson has
    /// fixed. failure: W does not move the view and a digit takes no tool, because a field that takes nothing still has the keyboard.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANumberThatIsOffLeavesThePageItsKeys(bool runs) => InTurn(() => InWindow(new(1440, 900), scene =>
    {
        scene.CancelTool();
        Lay(scene, ("battery", -2, 3), ("motor", 2, 3));
        LineEdit field;
        if (runs)
        {
            field = DepthFieldByMouse(scene);
            TypeLetters(scene, "1 ");
            Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
        }
        else
        {
            Godot.Input.EmulateTouchFromMouse = false;
            var built = scene.World.Construction;
            Install(scene, built with { Instances = new([.. built.Instances.OfType<WorkshopGenericInstance>().Select(part => part with { Locked = true })]) });
            Frame(scene);
            Press(scene, BodyAt(scene, 1));
            OpenSettings(scene);
            Frame(scene);
            field = Descendants<LineEdit>(Choices(scene)).First();
            ClickOnce(scene, Middle(field), false);
        }
        Assert.Equal((false, false), (field.Editable, field.HasFocus()));
        var camera = Assert.Single(Descendants<Camera3D>(scene));
        var stood = camera.UnprojectPosition(BenchMiddle);
        StrikeKey(scene, Key.W, held: true);
        Assert.True(camera.UnprojectPosition(BenchMiddle).DistanceTo(stood) > 5, "W does not move the view");
        Strike(scene, Key.Key2, Key.Key2);
        if (runs) Assert.Equal("Press Back to building first.", Status(scene));
        else Assert.Equal("Power", ToolTaken(scene));
    }));

    /// <summary>A click on another part gives the typed number and chooses that part, and the line doesn't say to choose again, also when the
    /// button is still down as the machine answers. failure: "Choose again in a moment." under the chosen Motor. Control: a drag that could not
    /// begin says so and moves nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClickThatLeavesANumberDoesNotAskForAnother(bool drags) => WithABattery((scene, client, field, _) =>
    {
        ClickOnce(scene, Middle(field), true);
        TypeLetters(scene, "1700");
        client.HoldNextCompletion = true;
        var (battery, at, place) = (PanelWords(scene), BodyAt(scene, 2), PartOf(scene, 2).Position);
        Mouse(at, MouseButton.Left, true);
        Assert.True(client.HasHeldCompletion);
        client.Complete();
        Frame(scene);
        Move(at + new Vector2(1, 0));
        if (drags) Move(at + new Vector2(60, 0));
        var said = Status(scene);
        Mouse(at, MouseButton.Left, false);
        Frame(scene);
        Assert.Equal((1700f, place, drags), (CapacityOf(scene), PartOf(scene, 2).Position, said == WorkshopRejectionWords.StillWorking));
        Assert.NotEqual(battery, PanelWords(scene));

        void Move(Vector2 to)
        {
            var screen = godot.Tree.Root.GetFinalTransform() * to;
            using var motion = new InputEventMouseMotion { Position = screen, GlobalPosition = screen, ButtonMask = MouseButtonMask.Left };
            Send(motion);
        }
    });

    /// <summary>What a number must be stands on the line alone, also while a press on the bench is under way. failure: the limits of the
    /// depth appear on the part where the connection was made.</summary>
    [Fact]
    public void TheLimitsOfANumberTakeNoPlaceOnTheBench() => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        PlaceAt(scene, new("battery"), new(-2, 3, 0));
        PlaceAt(scene, new("motor"), new(2, 3, 0));
        Frame(scene);
        TakeTool(scene, "Power");
        Press(scene, SocketAt(scene, 1, "Supply"));
        client.HoldNextCompletion = true;
        Press(scene, SocketAt(scene, 2, "PowerIn"));
        Assert.True(client.HasHeldCompletion);
        TypeDepth(scene, "abc");
        Frame(scene);
        Assert.Equal(DepthLimits, Status(scene));
        Assert.DoesNotContain(DepthLimits, Names(scene));
        client.Complete();
        Frame(scene);
        Assert.Equal(DepthLimits, Status(scene));
        Assert.DoesNotContain(DepthLimits, Names(scene));
    }));

    /// <summary>A bench with one part whose numbers are open: its settings, or what can be set in a Run.</summary>
    private Workshop SettingsOf(string part, bool runs)
    {
        var (scene, client) = BenchScene(new(part), PlacementAnswer.Applied);
        Assert.Empty(ClickBench(scene));
        if (runs)
        {
            client.Phase = WorkshopSimulationPhase.Running;
            Phase(scene, WorkshopSimulationPhase.Running);
            Refresh(scene);
        }
        else OpenSettings(scene);
        return scene;
    }

    /// <summary>Types into one number and ends it, as Enter does.</summary>
    private static void Enter(Workshop scene, string key, string typed)
    {
        NextKey(scene);
        var row = RowOf(scene, key);
        row.Typed = typed;
        row.End();
        NextKey(scene);
    }

    private const string DepthAtItsLeast = "Depth can be no less than -4 m, so it is set to that.", DepthLimits = "Depth must be between -4 and 4 m.";

    /// <summary>The depth says its range before the player types, and when a number is beyond it. failure: 9 becomes 4 and nothing says
    /// so.</summary>
    [Fact]
    public void TheDepthSaysHowFarItGoes() => OnPage(1440, 900, 1, (scene, _) =>
    {
        Assert.Contains(Descendants<Label>(Named(scene, "WorkshopMenu")), label => label.Text == "Depth (-4 to 4 m)");
        var depth = DepthRow(scene);
        depth.Typed = "2";
        depth.End();
        Assert.Equal(2f, depth.Value);
        Assert.DoesNotContain("set to that", Status(scene), StringComparison.Ordinal); // control
        foreach (var (typed, taken, words) in new[] { ("9", 4f, "Depth can be at most 4 m, so it is set to that."), ("-9", -4f, DepthAtItsLeast) })
        {
            depth.Typed = typed;
            depth.End();
            Assert.Equal((taken, words), (depth.Value, Status(scene)));
        }
    });

    public enum DepthChange { Typed, LayerList, PageUpKey }

    /// <summary>The words about the limit go as soon as the depth is another one, and no other words do. failure: after -9 the depth is 0 and
    /// the line still says that it is set to -4.</summary>
    [Theory]
    [InlineData(DepthChange.Typed)]
    [InlineData(DepthChange.LayerList)]
    [InlineData(DepthChange.PageUpKey)]
    public void TheWordsAboutTheDepthsLimitGoWithTheLimit(DepthChange way) => OnPage(1440, 900, 1, (scene, _) =>
    {
        scene.CancelTool();
        var before = Status(scene);
        foreach (var (typed, words) in new[] { ("-9", DepthAtItsLeast), ("abc", DepthLimits) })
        {
            TypeDepth(scene, "-4");
            TypeDepth(scene, typed);
            Assert.Equal((-4f, words), (DepthRow(scene).Value, Status(scene)));
            Change();
            Assert.NotEqual(-4f, DepthRow(scene).Value);
            Assert.Equal(before, Status(scene));
        }

        NextKey(scene);
        TypeDepth(scene, "-9"); // control: newer words stay
        Action(scene, "↺ Undo");
        Change();
        Assert.NotEqual(-4f, DepthRow(scene).Value);
        Assert.Equal("There is nothing to undo.", Status(scene));

        void Change()
        {
            switch (way)
            {
                case DepthChange.Typed: TypeDepth(scene, "0"); break;
                case DepthChange.LayerList:
                    var layers = Assert.IsAssignableFrom<OptionButton>(Named(scene, "LayerPicker"));
                    var middle = Enumerable.Range(0, layers.ItemCount).Single(index => layers.GetItemMetadata(index).AsSingle() == 0);
                    layers.EmitSignal(OptionButton.SignalName.ItemSelected, middle);
                    break;
                case DepthChange.PageUpKey: Strike(scene, Key.Pageup, Key.Pageup); break;
                default: throw new ArgumentOutOfRangeException(nameof(way), way, null);
            }
        }
    });

    /// <summary>"abc" is refused until a depth is typed that can be read, the one that the row has too. failure: 2 is taken and the line still
    /// names the limits as if 2 had been refused.</summary>
    [Theory]
    [InlineData("2", 2f)]
    [InlineData("0", 0f)]
    public void ARefusedDepthIsForgottenOnceOneIsTaken(string typed, float taken) => OnPage(1440, 900, 1, (scene, _) =>
    {
        scene.CancelTool();
        var before = Status(scene);
        TypeDepth(scene, "abc");
        Assert.Equal((0f, DepthLimits), (DepthRow(scene).Value, Status(scene)));
        TypeDepth(scene, typed);
        Assert.Equal((taken, before), (DepthRow(scene).Value, Status(scene)));
    });

    /// <summary>A click elsewhere ends the typing as Enter does. failure: 0 is typed after a refusal, the depth was 0 already, and the line
    /// still names the limits.</summary>
    [Fact]
    public void AClickElsewhereTakesTheDepthThatItHad() => InWindow(new(1440, 900), scene =>
    {
        scene.CancelTool();
        var list = OpenMenuWithFineControls(scene);
        var field = Assert.IsType<LineEdit>(Named(scene, "LayerDepth"));
        SwipeUntilShown(scene, list, field, -1);
        var label = Assert.Single(Descendants<Label>(Named(scene, "WorkshopMenu")), label => label.Text == "Depth (-4 to 4 m)");
        TypeAndLeave("-");
        Assert.Equal(DepthLimits, Status(scene));
        TypeAndLeave("0");
        Assert.DoesNotContain("must be between", Status(scene), StringComparison.Ordinal);

        void TypeAndLeave(string typed)
        {
            TypeByMouse(scene, field, typed);
            Mouse(Middle(label), true);
            Mouse(Middle(label), false);
            Frame(scene);
            Assert.False(field.HasFocus());
        }
    });

    /// <summary>"abc" typed while a change is on its way: once the change is over, the limits are named again only if no depth was taken
    /// since. failure: the line refuses a depth after it was taken.</summary>
    [Theory]
    [InlineData("2")]
    [InlineData("0")]
    [InlineData(null)] // control: the answer shows the same depth again, and that takes no words away
    public void ARefusedDepthIsNamedAgainOnlyUntilOneIsTaken(string? typed) => InTurn(() => OnPage(1440, 900, 1, (scene, client) =>
    {
        PlaceAt(scene, new("ball"), new(0, 3, 0));
        Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
        client.HoldNextCompletion = true;
        PressKey(scene, Key.Delete);
        Assert.True(client.HasHeldCompletion);
        TypeDepth(scene, "abc");
        Assert.Equal((0f, DepthLimits), (DepthRow(scene).Value, Status(scene)));
        if (typed is not null) TypeDepth(scene, typed);
        Assert.Equal(typed is null, Status(scene) == DepthLimits);
        client.Complete();
        Frame(scene);
        Assert.Empty(scene.World.Parts);
        Assert.Equal(typed is null, Status(scene) == DepthLimits);
    }));

    public enum HeldChange { MovesTheDepth, IsRefused, LeavesTheDepth }

    /// <summary>-9 typed while a change is on its way: once the change is over, the words about the limit are said again only if the depth is
    /// still that limit. failure: the line says that the depth is set to -4 while it is .5, or after a refusal that something is not done, although the
    /// depth was set.</summary>
    [Theory]
    [InlineData(HeldChange.MovesTheDepth)]
    [InlineData(HeldChange.IsRefused)]
    [InlineData(HeldChange.LeavesTheDepth)] // control
    public void TheDepthsLimitIsSaidAgainOnlyWhileItHolds(HeldChange change) => InTurn(() => OnPage(1440, 900, 1, (scene, client) =>
    {
        PlaceAt(scene, new("ball"), new(0, 3, 0));
        Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
        client.HoldNextCompletion = true;
        if (change == HeldChange.IsRefused) client.Answer = PlacementAnswer.Rejected;
        PressKey(scene, change == HeldChange.LeavesTheDepth ? Key.Delete : Key.Pageup);
        client.Answer = PlacementAnswer.Applied;
        Assert.True(client.HasHeldCompletion);
        TypeDepth(scene, "-9");
        Assert.Equal((-4f, DepthAtItsLeast), (DepthRow(scene).Value, Status(scene)));
        client.Complete();
        Frame(scene);
        Assert.Equal(change == HeldChange.MovesTheDepth ? .5f : -4f, DepthRow(scene).Value, .01f);
        switch (change)
        {
            case HeldChange.MovesTheDepth: Assert.Equal(PartSelected, Status(scene)); break;
            case HeldChange.IsRefused: Assert.Equal(Refused, Status(scene)); break;
            case HeldChange.LeavesTheDepth: Assert.Equal(DepthAtItsLeast, Status(scene)); break;
            default: throw new ArgumentOutOfRangeException(nameof(change), change, null);
        }
    }));

    /// <summary>Fine rotate shows what it opens, and closes it again. failure: at 1440 × 900 the controls open below the menu's lower edge and
    /// the press seems to do nothing.</summary>
    [Theory]
    [InlineData(1440, 900)]
    [InlineData(1280, 720)]
    public void FineRotateOpensInSight(int width, int height) => OnPage(width, height, 1, (scene, _) =>
    {
        Press(scene, Middle(ActionButton(scene, "Menu")));
        var list = Assert.Single(Descendants<ScrollContainer>(Named(scene, "WorkshopMenu")));
        var fine = MenuButton(list, "Fine rotate");
        for (var turn = 0; turn < 60 && !Shows(list, fine); turn++) Wheel(scene, Middle(list), MouseButton.WheelDown);
        Press(scene, Middle(fine));
        for (var frame = 0; frame < 3; frame++) Frame(scene);
        Assert.True(Shows(list, fine), "the button went out of sight");
        Assert.Contains(Descendants<NumberRow>(Named(scene, "FineControls")), row => Shows(list, row));
        Assert.True(Shows(list, DepthRow(scene)), $"the depth stands at {On(DepthRow(scene))} in {On(list)}");
        Press(scene, Middle(fine));
        Assert.False(DepthRow(scene).IsVisibleInTree());
    });

    /// <summary>Undo that has given back all it keeps says so. failure: after 40 steps it says that there is nothing to undo, although the
    /// player has made more changes. Control: a machine with few changes.</summary>
    [Theory]
    [InlineData(43, true)]
    [InlineData(3, false)]
    public void UndoSaysWhenItGoesBackNoFurther(int changes, bool gone) => OnPage(1440, 900, 1, (scene, _) =>
    {
        PlaceAt(scene, new("battery"), new(0, 3, 0));
        for (var change = 0; change < changes; change++)
            Set(scene, "capacity", 1000 + change);
        for (var step = 0; step < Math.Min(changes + 1, 40); step++) Assert.Empty(Undo(scene));
        Assert.Equal(gone, scene.World.Construction.Instances.Count == 1);
        var left = scene.World.Construction.Instances;

        Assert.Empty(Undo(scene));
        Assert.Equal(left, scene.World.Construction.Instances);
        Assert.Equal(gone ? "Undo goes back no further: it keeps the last 40 changes." : "There is nothing to undo.", Status(scene));
        Point(scene, EmptyBench(scene));
        Point(scene, Middle(ActionButton(scene, "↺ Undo")));
        Assert.Equal(gone ? "Undo: it keeps only the last 40 changes, and they are all taken back." : "Undo: there is nothing to take back.", Shown(scene).Text);
    });

    /// <summary>A key that builds says during a Run what to press first, and changes nothing. failure: Delete, a tool's key and Page Up do
    /// nothing and say nothing. Control: a key that builds nothing leaves the line alone.</summary>
    [Fact]
    public void AKeyThatBuildsSaysWhyItRestsInARun() => OnPage(1440, 900, 1, (scene, _) =>
    {
        Lay(scene, ("battery", -2, 3));
        Press(scene, BodyAt(scene, 1));
        var built = scene.World.Construction.Instances;
        Press(scene, Middle(RunButton(scene)));
        foreach (var (key, control) in new[] { (Key.Delete, false), (Key.Backspace, false), (Key.Pageup, false), (Key.Pagedown, false), (Key.Key2, false), (Key.Z, true) })
        {
            StatusLabel(scene).Text = "";
            Strike(scene, key, key, control);
            Assert.True(Status(scene) == "Press Back to building first.", $"{key}: '{Status(scene)}'");
        }
        StatusLabel(scene).Text = "";
        Strike(scene, Key.B, Key.B);
        Assert.NotEqual("Press Back to building first.", Status(scene));
        Assert.Equal((WorkshopSimulationPhase.Running, built), (scene.World.WorkshopPhase, scene.World.Construction.Instances));
    });

    /// <summary>The camera stays over the bench. failure: a player who holds W and then A looks at an empty page and has lost the bench.
    /// Control: W moves the view at all.</summary>
    [Fact]
    public void HeldCameraKeysKeepTheBenchOnThePage() => OnPage(1440, 900, 1, (scene, _) =>
    {
        var (camera, free) = (Assert.Single(Descendants<Camera3D>(scene)), new Rect2(On(Named(scene, "PartsPanel")).End.X, 60, 0, 0).Expand(EmptyBench(scene)).Expand(new(1430, 700)));
        foreach (var (first, second) in new[] { (Key.W, Key.A), (Key.W, Key.D), (Key.S, Key.A), (Key.S, Key.D) })
        {
            var start = camera.UnprojectPosition(BenchMiddle);
            foreach (var held in new[] { first, second })
            {
                CameraKey(scene, held, true);
                for (var frame = 0; frame < 600; frame++) scene._Process(.016);
                CameraKey(scene, held, false);
            }
            Assert.True(camera.UnprojectPosition(BenchMiddle).DistanceTo(start) > 50, $"{first} and {second} move the view");
            // A place on the bench for each half metre, of which the page shows enough to go on building.
            var places = Enumerable.Range(-24, 49).SelectMany(x => Enumerable.Range(-24, 49).Select(z => new Vector3(x * .5f, BenchMiddle.Y, z * .5f))).Where(Workbench.Over).ToArray();
            Assert.True(places.Count(place => free.HasPoint(camera.UnprojectPosition(place))) > places.Length / 20, $"{first}, then {second}: the bench is off the page");
        }
    });

    /// <summary>The words of the difficulty stand at the ends of its slider. failure: "Precise" stands near the middle, so the player does not
    /// know which way is harder.</summary>
    [Fact]
    public void ForgivingAndPreciseStandAtTheEndsOfTheSlider() => OnPage(1440, 900, 1, (scene, _) =>
    {
        Press(scene, Middle(ActionButton(scene, "Menu")));
        var (slider, ends) = (On(Assert.Single(Descendants<HSlider>(Named(scene, "WorkshopMenu")))), Named(scene, "DifficultyEnds"));
        Label Word(string word) => Assert.Single(Descendants<Label>(ends), label => label.Text == word);
        Assert.True(MathF.Abs(On(Word("Forgiving")).Position.X - slider.Position.X) < 8, "Forgiving stands at the left end");
        Assert.True(MathF.Abs(On(Word("Precise")).End.X - slider.End.X) < 8, "Precise stands at the right end");
        Press(scene, new Vector2(slider.End.X - 2, slider.GetCenter().Y));
        Assert.Contains(Descendants<Label>(Named(scene, "WorkshopMenu")), label => label.Text == "Precise" && label.GetParent() != ends);
    });

    /// <summary>Settings opens below the buttons of the part. failure: Move, Turn, Resize and Remove jump away from the pointer.</summary>
    [Fact]
    public void SettingsLeavesTheButtonsOfThePartWhereTheyAre() => OnPage(1440, 900, 1, (scene, _) =>
    {
        Lay(scene, ("ramp", -2, 3));
        Press(scene, BodyAt(scene, 1));
        string[] buttons = ["Move mode", "Rotate mode", "Resize mode", "Remove"];
        Rect2[] Places() => [.. buttons.Select(button => On(ActionButton(scene, button)))];
        Assert.All(buttons, button => Assert.True(ActionButton(scene, button).IsVisibleInTree(), button));
        var before = Places();
        OpenSettings(scene);
        Frame(scene);
        Assert.NotEmpty(Descendants<NumberRow>(Choices(scene)));
        Assert.Equal(before, Places());
        Assert.All(Descendants<NumberRow>(Choices(scene)), row => Assert.All(before, button => Assert.True(On(row).Position.Y >= button.End.Y)));
    });

    /// <summary>N3. The list says which lesson comes first and which is open, and the free workshop stands apart from them. failure: a new player
    /// does not know where to begin.</summary>
    [Fact]
    public void TheLessonsAreNumberedAndTheFreeWorkshopStandsApart() => OnPage(1440, 900, 1, (scene, _) =>
    {
        var picker = LevelPicker(scene);
        for (var number = 1; number <= PuzzleCatalogue.Playable.Count; number++)
        {
            var lesson = PuzzleCatalogue.Playable[number - 1];
            Assert.Equal($"{number}. {PuzzleCatalogue.Presentation(lesson).Title}", picker.GetItemText(LevelList.Item(picker, lesson)));
            Assert.Null(picker.GetItemIcon(LevelList.Item(picker, lesson))); // None is solved yet.
        }
        var free = LevelList.Item(picker, default);
        Assert.Equal((picker.ItemCount - 1, true), (free, picker.IsItemSeparator(free - 1)));
        Assert.Equal(Workshop.FreeWorkshopTitle, picker.Text);
        Open(scene, PuzzleCatalogue.Playable[1]);
        Assert.Equal($"2. {PuzzleCatalogue.Presentation(PuzzleCatalogue.Playable[1]).Title}", picker.Text);
    });

    /// <summary>N3. A level that is chosen during a Run opens: the Run ends first, also one that still waits for what was asked before it. failure: the list is dead while a machine runs. Control: when the machine refuses to stop, it runs on and the list shows its level.</summary>
    [Fact]
    public void ALevelChosenDuringARunEndsItFirst() => InTurn(() => OnPage(1440, 900, 1, (scene, client) =>
    {
        var (picker, lesson) = (LevelPicker(scene), PuzzleCatalogue.Playable[0]);
        foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
        {
            Open(scene, default);
            Phase(scene, WorkshopSimulationPhase.Running);
            if (phase == WorkshopSimulationPhase.Paused) Phase(scene, phase);
            Assert.False(picker.Disabled);
            Open(scene, lesson);
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
        }

        client.HoldNextCompletion = true;
        PlaceAtOnceAnswered(new("ramp"));
        RunButton(scene).EmitSignal(BaseButton.SignalName.Pressed);
        picker.EmitSignal(OptionButton.SignalName.ItemSelected, LevelList.Item(picker, default));
        client.Complete();
        Frame(scene);
        Assert.Equal((default(PuzzleId), WorkshopSimulationPhase.Building), (scene.World.Construction.Puzzle.Id, scene.World.WorkshopPhase));

        Phase(scene, WorkshopSimulationPhase.Running);
        client.RefusesNextFor = WorkshopRejection.Transport;
        picker.EmitSignal(OptionButton.SignalName.ItemSelected, LevelList.Item(picker, lesson));
        Frame(scene);
        Assert.Equal((default(PuzzleId), LevelList.Item(picker, default)), (scene.World.Construction.Puzzle.Id, picker.Selected));
        Assert.Equal("That did not get through, so nothing changed. Try again.", Status(scene));

        // A machine that a fault has stopped is left in the same way.
        Phase(scene, WorkshopSimulationPhase.Building);
        client.Answer = PlacementAnswer.Faulted;
        picker.EmitSignal(OptionButton.SignalName.ItemSelected, LevelList.Item(picker, lesson));
        Assert.Equal(WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
        client.Answer = PlacementAnswer.Applied;
        Open(scene, lesson);
        Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
        godot.Errors.Drain();

        void PlaceAtOnceAnswered(PartId part)
        {
            Choose(scene, part);
            Click(scene, BenchPlace(scene));
        }
    }));

    /// <summary>N9. failure: the line has gone on to other words, the Menu is shut, and nothing says why the machine stands still.</summary>
    [Theory]
    [InlineData(1440, 900)]
    [InlineData(720, 450)]
    public void PausedStandsBesideTheClock(int width, int height) => OnPage(width, height, 1, (scene, _) =>
    {
        var paused = Assert.Single(Descendants<Label>(scene), label => label.Text == "Paused");
        Assert.False(paused.IsVisibleInTree());
        Phase(scene, WorkshopSimulationPhase.Running);
        Assert.False(paused.IsVisibleInTree());
        Phase(scene, WorkshopSimulationPhase.Paused);
        StatusLabel(scene).Text = "Other words.";
        Frame(scene);
        Assert.False(Named(scene, "WorkshopMenu").IsVisibleInTree());
        Assert.True(paused.IsVisibleInTree());
        Assert.True(scene.GetViewport().GetVisibleRect().Encloses(On(paused)), $"Paused at {On(paused)}");
        Action(scene, "Resume");
        Frame(scene);
        Assert.False(paused.IsVisibleInTree());
    });

    /// <summary>A browser on a Mac sends the letter along with Ctrl or Command. failure: a shortcut writes its letter into the number.
    /// Control: a digit that is typed afterwards arrives.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AShortcutWritesNoLetterIntoANumber(bool control) => InWindow(new(1440, 900), scene =>
    {
        scene.CancelTool();
        var list = OpenMenuWithFineControls(scene);
        var field = Assert.IsType<LineEdit>(Named(scene, "LayerDepth"));
        SwipeUntilShown(scene, list, field, -1);
        TypeByMouse(scene, field, "1");
        foreach (var letter in "gqj") Strike(letter, true); // The field itself has no use for these.
        Assert.Equal("1", field.Text);
        Strike('2', false);
        Assert.Equal("12", field.Text);

        void Strike(char letter, bool held)
        {
            using var key = new InputEventKey
            {
                Keycode = (Key)char.ToUpperInvariant(letter), Unicode = letter, Pressed = true, CtrlPressed = held && control, MetaPressed = held && !control
            };
            Send(key);
        }
    });

    /// <summary>Gives the one part on the bench another value of one setting.</summary>
    private static WorkshopGenericInstance Set(Workshop scene, string setting, float value)
    {
        var part = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
        var parameters = part.Parameters.ToDictionary();
        parameters[new(setting)] = value;
        Assert.Empty(Apply(scene, part.Id, new(parameters)));
        return Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
    }

    /// <summary>A part that stands on the bench stands on it at every size, larger or smaller, and Undo gives it its place back. failure: the
    /// part grows around its middle into the bench, which pushes it up in a Run, or it hangs in the air.</summary>
    [Fact]
    public void APartStandsOnTheBenchAtEverySize() => InTurn(() =>
    {
        var (sizes, registry) = (0, new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle));
        registry.Load();
        foreach (var part in registry.Definitions.Values.Where(part => part.Parameters.Any(row => row.Unit == ParameterUnit.Metre)))
        {
            var (scene, _) = BenchScene(new(part.Id), PlacementAnswer.Applied);
            try
            {
                Assert.Empty(ClickBench(scene));
                var placed = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
                foreach (var size in part.Parameters.Where(row => row.Unit == ParameterUnit.Metre))
                    foreach (var value in new[] { size.Minimum, MathF.Min(size.Maximum, 2 * size.Default) })
                    {
                        var now = Set(scene, size.Key, value);
                        var (at, turn) = SnapSockets.Pose(now);
                        var foot = scene.World.Placement.Footing(new(now.PartId, now.Id, false, now.Parameters), turn);
                        // The smallest change of a radius here moves the foot by 4 cm. A player does not see a gap of 1 cm.
                        Assert.True(MathF.Abs(at.Y - foot) < .01f, $"{part.Id} with {size.Key} {value} stands at {at.Y}, not at {foot}");
                        if (now != placed)
                        {
                            Assert.Empty(Undo(scene));
                            Assert.EndsWith(" changed.", Status(scene), StringComparison.Ordinal); // The player set a size and moved nothing.
                        }
                        Assert.Equal(placed, Assert.Single(scene.World.Construction.Instances));
                        sizes++;
                    }
            }
            finally { Release(scene); }
        }
        Assert.True(sizes > 0);
    });

    /// <summary>A ball that hangs in the air keeps its middle, and one that grows down into the bench is lifted onto it. failure: a part that the
    /// player put at a height falls to the bench when its size changes.</summary>
    [Fact]
    public void APartInTheAirKeepsItsHeightWhenItsSizeChanges() => OnPage(1440, 900, 1, (scene, _) =>
    {
        PlaceAt(scene, new("tennis"), new(0, 3, 0));
        float Resized(float radius) => SnapSockets.Pose(Set(scene, "radius", radius)).Position.Y;
        Assert.Equal(3f, Resized(.5f), .01f);
        Assert.Equal(3f, Resized(.1f), .01f);
        // The bench is 8 m deep, so a ball of 3.9 m still has room on it. The top is at -0.46 m, so its middle must rise from 3 m to 3.44 m.
        Assert.True(Resized(3.9f) > 3.25f, "a ball of 3.9 m does not reach into the bench");
    });

    /// <summary>The handle does the same as the number. failure: a wall that is pulled higher goes down through the bench.</summary>
    [Fact]
    public void AWallPulledHigherStaysOnTheBench()
    {
        var (scene, _) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var (part, camera, gizmo) = (Assert.Single(scene.World.Parts), Assert.Single(Descendants<Camera3D>(scene)), Assert.Single(Descendants<RotationGizmo>(scene)));
            var (foot, height) = (part.GlobalPosition.Y - part.Dimensions.Y / 2, part.Dimensions.Y);
            gizmo.Show(PartHandles.Resize);
            gizmo.Follow(part, true, camera);
            var handle = camera.UnprojectPosition(gizmo.HandlePosition(1));
            Assert.Empty(Click(scene, handle));
            Assert.True(gizmo.Drag(camera, handle + camera.UnprojectPosition(part.GlobalPosition + part.GlobalBasis.Y) - camera.UnprojectPosition(part.GlobalPosition), true));
            Assert.Empty(EndGesture(scene, false));
            part = Assert.Single(scene.World.Parts);
            Assert.True(part.Dimensions.Y > height);
            Assert.Equal(foot, part.GlobalPosition.Y - part.Dimensions.Y / 2, .01f);
        }
        finally { Release(scene); }
    }
}
