using Godot;
using System;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

public partial class Workshop
{
    private Label _success = null!;
    private PuzzleId[] _puzzleChoices = [];
    private int CurrentPuzzleIndex => Array.IndexOf(_puzzleChoices, World.Construction.Puzzle.Id);

    private void SelectModeFromPicker(int index) => AskToBuild(() => SelectModeAsync(index), () => _picker.Select(CurrentPuzzleIndex));

    private async Task<bool> SelectModeAsync(int index)
    {
        try
        {
            if ((uint)index >= (uint)_puzzleChoices.Length) throw new ArgumentOutOfRangeException(nameof(index));
            var level = _puzzleChoices[index];
            return await OpenLevelAsync(level, await Fetched(_keeper.ReadAsync(level)));
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics, RefusedRequest.Lesson);
            if (!_workshopUiRemoved && CanEdit) SayNotDone($"{failure} {MachineStays}");
            return false;
        }
    }

    private void PresentMode()
    {
        var id = World.Construction.Puzzle.Id;
        var authored = id.IsAuthored;
        var presentation = authored ? PuzzleCatalogue.Presentation(id) : null;
        _picker.Select(CurrentPuzzleIndex);
        _inventory = authored ? WorkshopInventoryPolicy.Authored(World.Construction.Puzzle) : World.Registry.Free;
        _title.Text = presentation?.Title ?? FreeWorkshopTitle;
        _task.Text = presentation?.Task ?? "Place parts and connect them. Run tries the machine; Back to building restores its starting arrangement.";
        _hint.Visible = false; _task.Visible = _hintButton.Visible = authored;
        _optionsPanel.Visible = _objectivePanel.Visible = false;
        OfferTools();
        ShowPrecision();
        _openingWords = presentation?.Task;
        SetBuildUi(); RefreshPalette(); RefreshLayers();
        SetLayer(0f); SetBuildView(false);
    }

    private static float PrecisionInput(double value)
    {
        if (!double.IsFinite(value) || value < 0 || value > 100)
            throw new ArgumentOutOfRangeException(nameof(value));
        return (float)value;
    }

    private void ShowHint()
    {
        _hint.Text = World.Construction.Puzzle.Id.IsAuthored
            ? PuzzleCatalogue.Presentation(World.Construction.Puzzle.Id).Hint
            : "Place a ball at two different heights and compare its fall.";
        if (_hint.Visible) HideHint();
        else { _hint.Visible = true; RevealHint(); }
    }

    private bool _sliding;
    private static readonly SetNumber Difficulty = new(null, new("difficulty"));

    /// <summary>The slider makes one change, when it is let go or something else is asked for.</summary>
    private void HearPrecision()
    {
        _precision.DragStarted += () => _sliding = true;
        _precision.DragEnded += changed => { _sliding = false; if (changed) AskPrecision(); };
        _precision.ValueChanged += _ => { if (!_sliding) AskPrecision(); };
    }

    private void AskPrecision()
    {
        var value = PrecisionInput(_precision.Value);
        if (World.Construction.Puzzle.Id.IsAuthored) AskNumber(Difficulty, () => ChangePrecisionAsync(value), ShowPrecision);
        else _precisionText.Text = Word(DifficultyOf(value));
    }

    /// <summary>Shows the difficulty of the machine on the bench. In the free workshop, and in the player's hand, the slider stands as he has
    /// it.</summary>
    private void ShowPrecision()
    {
        if (World.Construction.Puzzle.Id.IsAuthored && !_sliding) _precision.SetValueNoSignal(World.Construction.Puzzle.Precision.Value * 100f);
        _precisionText.Text = Word(DifficultyOf(PrecisionInput(_precision.Value)));
    }

    private enum LessonDifficulty { Forgiving, Balanced, Precise }

    private static LessonDifficulty DifficultyOf(float value) =>
        value < 33 ? LessonDifficulty.Forgiving : value > 66 ? LessonDifficulty.Precise : LessonDifficulty.Balanced;

    private static string Word(LessonDifficulty difficulty) => difficulty switch
    {
        LessonDifficulty.Forgiving => "Forgiving",
        LessonDifficulty.Balanced => "Balanced",
        LessonDifficulty.Precise => "Precise",
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty, "Not a difficulty.")
    };

    /// <summary>What the new difficulty means, for every lesson alike.</summary>
    private static string Meaning(LessonDifficulty difficulty) => difficulty switch
    {
        LessonDifficulty.Forgiving => "Forgiving: easier to solve.",
        LessonDifficulty.Balanced => "Balanced.",
        LessonDifficulty.Precise => "Precise: harder to solve.",
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty, "Not a difficulty.")
    };

    private async Task<bool> ChangePrecisionAsync(float value)
    {
        var precision = new PuzzlePrecision(value / 100f);
        if (precision == World.Construction.Puzzle.Precision) return true;
        if (!CanEdit) { ShowPrecision(); ShowBuildActionRefusal(ReturnToBuilding); return true; }
        try
        {
            var candidate = PuzzleCatalogue.WithPrecision(_core.Supply, _bundle, World.Construction, precision);
            if (!await SubmitConstruction(candidate, RefusedRequest.Difficulty)) return false;
            // An Undo that was answered before this change has put the slider back.
            ShowPrecision();
            _status.Text = Meaning(DifficultyOf(value));
            return true;
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) SayNotDone(failure); return false; }
    }
}
