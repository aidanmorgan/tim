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
            var id = _puzzleChoices[index];
            var count = id.IsAuthored ? (ulong)PuzzleCatalogue.Definition(id).Placements.Length : 0;
            if (_nextId.Value > ulong.MaxValue - count)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.IdentityExhausted, WorkshopRejectionWords.MachineFull);
            var nextId = new GpuBodyId(_nextId.Value + count);
            var candidate = id.IsAuthored
                ? PuzzleCatalogue.Create(_core.Supply, _bundle, id, World.Construction.Revision, World.Construction.Settings,
                    _nextId, new(PrecisionInput(_precision.Value) / 100f))
                : new WorkshopConstruction(World.Construction.Revision, World.Construction.Settings with { RunLength = RunLength.Default },
                    WorkshopInstances.Empty);
            if (!await SubmitConstruction(candidate)) return false;
            _nextId = nextId;
            PresentOtherMachine();
            return true;
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics);
            if (!_workshopUiRemoved && CanEdit) Refuse(failure);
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
        if (authored) _precision.SetValueNoSignal(World.Construction.Puzzle.Precision.Value * 100f);
        _precisionText.Text = PrecisionWord(PrecisionInput(_precision.Value));
        _openingTask = presentation?.Task;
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
        else _precisionText.Text = PrecisionWord(value);
    }

    private void ShowPrecision() => _precision.SetValueNoSignal(World.Construction.Puzzle.Precision.Value * 100f);

    private const string Forgiving = "Forgiving", Balanced = "Balanced", Precise = "Precise";
    private static string PrecisionWord(float value) => value < 33 ? Forgiving : value > 66 ? Precise : Balanced;
    /// <summary>What the new difficulty means, for every lesson alike.</summary>
    private static string PrecisionWords(string word) => word switch
    {
        Forgiving => word + ": easier to solve.",
        Precise => word + ": harder to solve.",
        _ => word + "."
    };

    private async Task<bool> ChangePrecisionAsync(float value)
    {
        var precision = new PuzzlePrecision(value / 100f);
        if (precision == World.Construction.Puzzle.Precision) return true;
        if (!CanEdit) { ShowPrecision(); ShowBuildActionRefusal(ReturnToBuilding); return true; }
        try
        {
            var candidate = PuzzleCatalogue.WithPrecision(_core.Supply, _bundle, World.Construction, precision);
            if (!await SubmitConstruction(candidate)) return false;
            _precisionText.Text = PrecisionWord(value);
            _status.Text = PrecisionWords(_precisionText.Text);
            return true;
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) SayNotDone(failure); return false; }
    }
}
