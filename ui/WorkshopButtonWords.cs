using Godot;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What a button is called and what a press on it does, in a few words that begin small and have no full stop.</summary>
/// <param name="About">Whole sentences about what the button stands for, as the declared words of a part.</param>
public readonly record struct ButtonWords(string Name, string Does, string About = "")
{
    /// <summary>What the page says at the button: what a press does, or why it does nothing, and then what the button stands for.</summary>
    public string Say(string? whyOff)
    {
        var first = whyOff ?? Does;
        return $"{Name}: {(first.Length > 0 ? first + ". " : "")}{About}".TrimEnd();
    }
}

/// <summary>While the mouse rests on a button, or the keyboard has it, the hint line says what the button does; a switched-off one says why.
/// Nothing floats over the page (visual-and-ux-design.md, "Text and states").</summary>
public partial class Workshop
{
    /// <summary>Stands in the place of the status line, whose own words stay as they are.</summary>
    private Label _buttonWords = null!;
    private WorkshopButton? _spokenOf;
    /// <summary>How much the status line had said when the player came to the button.</summary>
    private int _saidBefore;

    /// <summary>Words that the page says while the player rests on the button are newer than the button's, so they are shown.</summary>
    private void ShowButtonWords()
    {
        var button = ButtonAtHand();
        if (button != _spokenOf) (_spokenOf, _saidBefore) = (button, _status.Said);
        var words = button?.Words is { } known && _status.Said == _saidBefore && !StatusIsNeeded
            ? known.Say(button.Disabled ? WhyOff(button) : null) : null;
        if (words is not null) _buttonWords.Text = words;
        (_buttonWords.Visible, _status.Visible) = (words is not null, words is null);
    }

    /// <summary>The button under the mouse, or else the one that the player has reached with the keyboard. A click gives a button the keyboard
    /// too, and that one is not meant.</summary>
    private WorkshopButton? ButtonAtHand() => GetViewport().GuiGetHoveredControl() as WorkshopButton ??
        (GetViewport().GuiGetFocusOwner() is WorkshopButton reached && reached.HasFocus(ignoreHiddenFocus: true) ? reached : null);

    /// <summary>Whether the status line gives the reason of a refusal, waits for an answer or says that the machine has stopped.</summary>
    private bool StatusIsNeeded => Checks || !_line.IsEmpty || !_runWishes.IsEmpty || _refusal is not null || ShowsRefusal ||
        World.TransportState != WorkshopTransportState.Ready || World.WorkshopPhase == WorkshopSimulationPhase.Faulted;

    private string WhyOff(WorkshopButton button)
    {
        foreach (var (kind, playback) in _playbackControls)
            if (playback == button) return WhyPlaybackIsOff(kind);
        if (!Builds) return "press Back to building first";
        if (button == _undoButton) return "there is nothing to take back";
        if (button == _startAgain) return "nothing has been changed yet";
        if (_paletteRows.Exists(row => row.Button == button)) return "all of these are on the bench";
        return button is StepButton ? "this part is fixed" : "this cannot be used now";
    }

    private string WhyPlaybackIsOff(WorkshopCommandKind kind)
    {
        if (!IsMachineShown) return "run the machine first";
        if (!MachineTakesCommands) return "the Run is over";
        return kind == WorkshopCommandKind.Pause ? "the machine is paused already" : "pause the machine first";
    }
}
