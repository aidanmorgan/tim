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

    private async void SelectModeFromPicker(int index)
    {
        try { await SelectModeFromPickerAsync(index); }
        catch (Exception error) { HandlerFailed(nameof(SelectModeFromPicker), error); }
    }

    private async Task SelectModeFromPickerAsync(int index)
    {
        if (!await ReadyToBuild()) { if (!_workshopUiRemoved) _picker.Select(CurrentPuzzleIndex); return; }
        using var turn = TakeTurn();
        try
        {
            if ((uint)index >= (uint)_puzzleChoices.Length) throw new ArgumentOutOfRangeException(nameof(index));
            var id = _puzzleChoices[index];
            var count = id.IsAuthored ? (ulong)PuzzleCatalogue.Definition(id).Placements.Length : 0;
            if (_nextId.Value > ulong.MaxValue - count)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.IdentityExhausted, "Puzzle identities are exhausted.");
            var nextId = new GpuBodyId(_nextId.Value + count);
            var candidate = id.IsAuthored
                ? PuzzleCatalogue.Create(_core.Supply, _bundle, id, World.Construction.Revision, World.Construction.Settings,
                    _nextId, new(PrecisionInput(_precision.Value) / 100f))
                : new WorkshopConstruction(World.Construction.Revision, World.Construction.Settings with { RunLength = RunLength.Default },
                    WorkshopInstances.Empty);
            if (!await SubmitConstruction(candidate))
            {
                if (!_workshopUiRemoved) _picker.Select(CurrentPuzzleIndex);
                return;
            }
            _nextId = nextId;
            Select(null); _tool = null; ClearPreview(); _undo.Clear();
            ResetUiAnimations(); PresentMode();
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics);
            if (_workshopUiRemoved) return;
            _picker.Select(CurrentPuzzleIndex);
            if (CanEdit) _status.Text = failure;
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
        _task.Text = presentation?.Task ?? "Place parts and connect activation sockets. Run tries the machine; Reset restores its starting arrangement.";
        _hint.Visible = false; _task.Visible = _hintButton.Visible = authored;
        _optionsPanel.Visible = false; _objectivePanel.Visible = authored;
        if (authored) _precision.SetValueNoSignal(World.Construction.Puzzle.Precision.Value * 100f);
        var precision = PrecisionInput(_precision.Value);
        _precisionText.Text = precision < 33 ? "Forgiving" : precision > 66 ? "Precise" : "Balanced";
        SetBuildUi(); RefreshPalette(); RefreshLayers();
        _placementHeight = new(3f); SetBuildView(authored);
        if (presentation is not null) _status.Text = presentation.Status;
    }

    private static float PrecisionInput(double value)
    {
        if (!double.IsFinite(value) || value < 0 || value > 100)
            throw new ArgumentOutOfRangeException(nameof(value));
        return (float)value;
    }

    private async void ChangePrecision(double value)
    {
        try { await ChangePrecisionAsync(PrecisionInput(value)); }
        catch (Exception error) { HandlerFailed(nameof(ChangePrecision), error); }
    }

    private void ShowHint()
    {
        _hint.Text = World.Construction.Puzzle.Id.IsAuthored
            ? PuzzleCatalogue.Presentation(World.Construction.Puzzle.Id).Hint
            : "Place a ball at two different heights and compare its fall.";
        if (_hint.Visible) HideHint();
        else { _hint.Visible = true; RevealHint(); }
        _objectivePanel.Size = new(266, 0);
    }

    private bool _sliding;

    /// <summary>The slider makes one change, when it is let go.</summary>
    private void HearPrecision()
    {
        _precision.DragStarted += () => _sliding = true;
        _precision.DragEnded += changed => { _sliding = false; if (changed) ChangePrecision(_precision.Value); };
        _precision.ValueChanged += ChangePrecision;
    }

    private async Task ChangePrecisionAsync(float value)
    {
        if (_sliding) return;
        if (!World.Construction.Puzzle.Id.IsAuthored)
        {
            _precisionText.Text = value < 33 ? "Forgiving" : value > 66 ? "Precise" : "Balanced";
            _status.Text = "Free Workshop keeps the capture region's settings unchanged."; return;
        }
        var ready = await ReadyToBuild();
        // While a change was on its way the slider may have gone on; its last place counts.
        if (_workshopUiRemoved || value != PrecisionInput(_precision.Value)) return;
        if (!ready) { _precision.SetValueNoSignal(World.Construction.Puzzle.Precision.Value * 100f); return; }
        using var turn = TakeTurn();
        try
        {
            var precision = new PuzzlePrecision(value / 100f);
            var candidate = PuzzleCatalogue.WithPrecision(_core.Supply, _bundle, World.Construction, precision);
            if (!await SubmitConstruction(candidate)) { _precision.SetValueNoSignal(World.Construction.Puzzle.Precision.Value * 100f); return; }
            _precisionText.Text = value < 33 ? "Forgiving" : value > 66 ? "Precise" : "Balanced";
            _status.Text = PuzzleCatalogue.Presentation(World.Construction.Puzzle.Id).PrecisionStatus;
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); _precision.SetValueNoSignal(World.Construction.Puzzle.Precision.Value * 100f); _status.Text = failure; }
    }
}
