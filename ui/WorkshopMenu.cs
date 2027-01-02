using Godot;
using System;
using System.Threading.Tasks;

namespace CuriousContraptions;

/// <summary>Parts of the Menu: the words at the two ends of the difficulty slider, and the exact controls that open under their button.</summary>
public partial class Workshop
{
    private VBoxContainer _fineControls = null!;
    private WorkshopButton _fineButton = null!;

    /// <summary>The scroll to the exact controls that the last press on their button began.</summary>
    internal Task FineScroll { get; private set; } = Task.CompletedTask;

    /// <summary>Each word stands at the end of the slider that it means.</summary>
    private static HBoxContainer DifficultyEnds()
    {
        var ends = new HBoxContainer { Name = "DifficultyEnds" };
        var (easy, hard) = (Text(Word(LessonDifficulty.Forgiving), 13, Muted), Text(Word(LessonDifficulty.Precise), 13, Muted));
        (easy.SizeFlagsHorizontal, hard.HorizontalAlignment) = (Control.SizeFlags.ExpandFill, HorizontalAlignment.Right);
        ends.AddChild(easy);
        ends.AddChild(hard);
        return ends;
    }

    private VBoxContainer MakeFineControls()
    {
        _fineControls = new VBoxContainer { Name = "FineControls", Visible = false };
        _fineButton = WordButton("Fine rotate", ToggleFineControls);
        _optionsContents.AddChild(_fineButton);
        _optionsContents.AddChild(_fineControls);
        return _fineControls;
    }

    /// <summary>The controls open below the last thing that the Menu has room for, so it scrolls until their button stands at the top.</summary>
    private void ToggleFineControls()
    {
        _fineControls.Visible = !_fineControls.Visible;
        if (_fineControls.Visible) FineScroll = UnwaitedAsync(ScrollToFineControlsAsync);
    }

    private async Task ScrollToFineControlsAsync()
    {
        // The list knows its new height once the next frame has laid it out.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!_workshopUiRemoved && _fineControls.IsVisibleInTree()) _menuScroll.ScrollVertical = Mathf.FloorToInt(_fineButton.Position.Y);
    }

    private NumberRow MakeDepth(Control row)
    {
        var (name, range) = (new NumberName("Depth", "m"), new NumberRange(-4, 4, .1f, Beyond: Abstractions.ParameterEditorPolicy.Clamp));
        var label = Text($"{name.Name} ({Limit(range.Minimum)} to {Limit(range.Maximum)} {name.Unit})", 14);
        row.AddChild(label);
        var depth = AddNumber("LayerDepth", 0, range, label, name);
        row.AddChild(depth);
        depth.Stepped += Take;
        depth.Ended += Take;
        depth.AtLimit += () => SayPastLimit(depth);
        return depth;

        void Take()
        {
            var typed = depth.Value;
            SetLayer(typed);
            depth.Show((float)_depth.Value);
            var limit = Math.Clamp(typed, range.Minimum, range.Maximum);
            if (typed == limit || depth.Value != limit) return; // In a Run the depth stays as it is.
            SayOfATypedNumber(new(name.Taken(typed > limit, limit), depth, UntilTyped: false));
        }
    }
}
