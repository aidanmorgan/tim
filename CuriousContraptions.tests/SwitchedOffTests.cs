using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What is switched off never looks more like a button than what can be used, and the page shows what can be done now
/// (visual-and-ux-design.md, "Text and states").</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>A row of the parts list has no box, neither when it can be used nor when it is switched off. Switched off, its words and
    /// picture are clearly paler and can still be read.</summary>
    [Fact]
    public void ASwitchedOffRowIsPalerAndHasNoBox() => OnPage(1280, 720, 1, (scene, _) =>
    {
        Frame(scene);
        var on = Rows(scene, switchedOff: false);
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        Frame(scene);
        var off = Rows(scene, switchedOff: true);
        Assert.Equal(on.Length, off.Length);
        Assert.All(on.Zip(off), pair =>
        {
            Assert.True(pair.First.Words >= 1.5f * pair.Second.Words, $"words {pair.First.Words} to 1 when usable, {pair.Second.Words} when switched off");
            Assert.True(pair.First.Picture >= 1.5f * pair.Second.Picture, $"picture {pair.First.Picture} to 1 when usable, {pair.Second.Picture} when switched off");
        });
    });

    /// <summary>A switched-off button has a box only where it also has one when it can be used. failure: a frame appears when a button is
    /// switched off, so that it looks more like a button than before.</summary>
    [Fact]
    public void OnlyAButtonWithABoxKeepsOne() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Action(scene, "Menu");
        Action(scene, "Fine rotate");
        Frame(scene);
        var buttons = Descendants<Button>(scene).ToArray();
        Assert.Contains(buttons, button => HasBox(button, "normal"));
        Assert.All(buttons, button => Assert.True(HasBox(button, "normal") == HasBox(button, "disabled"), $"{button.Name} '{button.Text}'"));
    });

    /// <summary>Pause, Resume and Step are on only when the machine takes them. failure: the player presses Pause while building, or Resume in
    /// a machine that runs, and nothing happens.</summary>
    [Fact]
    public void PlaybackShowsWhatCanBeDoneNow() => InTurn(() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Action(scene, "Menu");
        Frame(scene);
        Assert.Equal([], PlaybackOn(scene));
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        Frame(scene);
        Assert.Equal(["Pause"], PlaybackOn(scene));
        Press(scene, On(ActionButton(scene, "Pause")).GetCenter());
        Frame(scene);
        Assert.Equal((WorkshopSimulationPhase.Paused, "Resume, Step"), (scene.World.WorkshopPhase, string.Join(", ", PlaybackOn(scene))));
        Press(scene, On(ActionButton(scene, "Step")).GetCenter());
        Frame(scene);
        Assert.Equal(["Resume", "Step"], PlaybackOn(scene));
        Press(scene, On(ActionButton(scene, "Resume")).GetCenter());
        Frame(scene);
        Assert.Equal((WorkshopSimulationPhase.Running, "Pause"), (scene.World.WorkshopPhase, string.Join(", ", PlaybackOn(scene))));
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        Frame(scene);
        Assert.Equal([], PlaybackOn(scene));
    }));

    /// <summary>Step stays on while the machine still makes a step, and each press counts. failure: of two quick presses one is lost.</summary>
    [Fact]
    public void EachPressOnStepCounts() => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        Action(scene, "Menu");
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        Action(scene, "Pause");
        Frame(scene);
        Assert.Contains("Step", PlaybackOn(scene));
        var step = On(ActionButton(scene, "Step")).GetCenter();
        client.HoldNextCompletion = true;
        Press(scene, step);
        Assert.Contains("Step", PlaybackOn(scene));
        Press(scene, step);
        client.Complete();
        Frame(scene);
        Assert.Equal(2, client.Commands.Count(command => command.Kind == WorkshopCommandKind.Step));
    }));

    /// <summary>While the machine goes back to building, nothing of the playback can be pressed. failure: a press then does nothing.</summary>
    [Fact]
    public void PlaybackIsOffOnTheWayBackToBuilding() => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        Action(scene, "Menu");
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        Frame(scene);
        client.HoldNextCompletion = true;
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        Frame(scene);
        Assert.Equal([], PlaybackOn(scene));
        client.Complete();
    }));

    private static readonly string[] PlaybackLabels = ["Pause", "Resume", "Step"];
    /// <summary>The buttons of the playback that are on after the page's next tick.</summary>
    private static string[] PlaybackOn(Workshop scene)
    {
        scene._PhysicsProcess(0);
        var buttons = PlaybackLabels.Select(label => (Label: label, Button: ActionButton(scene, label))).ToArray();
        Assert.All(buttons, shown => Assert.True(shown.Button.IsVisibleInTree()));
        return [.. buttons.Where(shown => !shown.Button.Disabled).Select(shown => shown.Label)];
    }

    private static bool HasBox(Button button, string state) => button.GetThemeStylebox(state) is StyleBoxFlat box &&
        (box.BgColor.A > 0 || box.BorderColor.A > 0 && box.GetBorderWidthMin() > 0);

    /// <summary>For each row of the parts list, how its name and its picture stand out from the panel. All can be read and none has a box.
    /// The lines of every picture have the icon ink of the design's colour table.</summary>
    private static (float Words, float Picture)[] Rows(Workshop scene, bool switchedOff)
    {
        var page = PageColour(scene);
        var rows = Descendants<Button>(scene).Where(button => button.HasMeta("part_kind")).ToArray();
        Assert.NotEmpty(rows);
        return [.. rows.Select(row =>
        {
            var what = $"{row.GetMeta("part_kind")}, switched off: {switchedOff}";
            Assert.Equal(switchedOff, row.Disabled);
            Assert.False(HasBox(row, switchedOff ? "disabled" : "normal"), $"{what}: has a box");
            var ground = GroundUnder(row, page);
            var labels = Descendants<Label>(row).ToArray();
            Assert.Equal(2, labels.Length);
            Assert.All(labels, label => Readable($"{what}, '{label.Text}'", ground, label.GetThemeColor("font_color")));
            var picture = new Color("#293954") * row.GetThemeColor(switchedOff ? "icon_disabled_color" : "icon_normal_color");
            Readable($"{what}, picture", ground, picture);
            return (Contrast(ground.Blend(labels[0].GetThemeColor("font_color")), ground), Contrast(ground.Blend(picture), ground));
        })];
    }
}
