using Godot;
using CuriousContraptions.Gpu;
using System;
using System.Threading.Tasks;

namespace CuriousContraptions;

public partial class Workshop
{
    private static WorkshopButton PlaybackButton(string label, Action action)
    {
        var button = Button(label, action);
        button.Text = label;
        button.Icon = null;
        return button;
    }
    private (WorkshopCommandKind Kind, WorkshopButton Button)[] _playbackControls = [];

    private void AddPlaybackControls(VBoxContainer parent)
    {
        parent.AddChild(Text("Playback", 14));
        var playback = new HBoxContainer();
        _playbackControls =
        [
            (WorkshopCommandKind.Pause, PlaybackButton("Pause", () => Playback(WorkshopCommandKind.Pause))),
            (WorkshopCommandKind.Resume, PlaybackButton("Resume", () => Playback(WorkshopCommandKind.Resume))),
            (WorkshopCommandKind.Step, PlaybackButton("Step", () => Playback(WorkshopCommandKind.Step)))
        ];
        foreach (var (_, button) in _playbackControls) playback.AddChild(button);
        parent.AddChild(playback);
    }

    private void RefreshRecoveryControls()
    {
        // A change on its way keeps Reset on, which answers. So does any overdue command: Reset then asks the worker to cancel it.
        _reset.Disabled = !TakesReset && !(CanResetAuthority && (Checks || World.TransportState == WorkshopTransportState.TimedOut));
        _run.Disabled = !Builds && !(IsMachineShown && TakesReset);
        foreach (var (_, button) in _playbackControls) button.Disabled = !MachineTakesCommands;
    }
    private async void Playback(WorkshopCommandKind kind)
    {
        try { await PlaybackAsync(kind); }
        catch (Exception error) { HandlerFailed(nameof(Playback), error); }
    }
    private Task PlaybackAsync(WorkshopCommandKind kind) => WishAsync(new(kind));
    private async Task SendPlaybackAsync(WorkshopCommandKind kind)
    {
        try
        {
            var result = await World.PlaybackWorkshop(kind);
            if (_workshopUiRemoved) return;
            if (result.Result.Outcome != WorkshopCommandOutcome.Applied) TellRefusal(result.Result.Reason, $"Playback rejected: {result.Result.Reason}");
            // A newer state came before this answer, and has its own words.
            else if (!result.Applicable) ReconcileCommittedUi();
            else _status.Text = "Playback updated.";
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) _status.Text = failure; }
        finally
        {
            if (!_workshopUiRemoved && World.WorkshopPhase == WorkshopSimulationPhase.Faulted)
            {
                ReconcileCommittedUi(); RefreshPalette(); RefreshLayers(); RefreshLayerAppearance();
            }
        }
    }

    /// <summary>The boundary of every async void Workshop handler. In the browser an exception escaping one is posted to the thread
    /// pool, where it terminates the .NET runtime (Story 9R.0c F1), so it is logged with its handler and shown, never rethrown.</summary>
    private void HandlerFailed(string handler, Exception error)
    {
        GD.PushError($"Workshop handler '{handler}' failed: {error}");
        if (_workshopUiRemoved) return;
        try { _status.Text = $"That action failed and was logged: {error.Message}"; }
        catch (Exception statusError) { GD.PushError($"Workshop handler '{handler}' could not show its failure: {statusError}"); }
    }

    private async Task<bool> SubmitConstruction(WorkshopConstruction construction)
    {
        if (!CanEdit) return false;
        try
        {
            CancelPosePreview();
            _gpuPending = true;
            _state.Text = "CHECKING PLACEMENT";
            RefreshPalette(); RefreshLayers();
            var result = await World.ReplaceConstruction(construction);
            if (_workshopUiRemoved) return false;
            if (!result.Applicable) return false;
            if (result.Result.Outcome != WorkshopCommandOutcome.Applied)
            {
                if (World.WorkshopPhase == WorkshopSimulationPhase.Faulted)
                    ReconcileCommittedUi();
                else
                {
                    _state.Text = "BUILD MODE";
                    Refuse($"Placement rejected: {result.Result.Reason}");
                }
                return false;
            }
            if (_selected is not null && !GodotObject.IsInstanceValid(_selected)) Select(null);
            _state.Text = "BUILD MODE";
            return true;
        }
        // Every construction edit ends here, including from async void handlers with no catch of their own (place,
        // delete, undo): a declared refusal is a rejection, anything else a logged fault with a fault status
        // (WorkshopUiFailure.Report). Selected pose edits capture their proposal and settle their preview before submission.
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics);
            if (_workshopUiRemoved) return false;
            if (World.WorkshopPhase == WorkshopSimulationPhase.Faulted) ReconcileCommittedUi();
            else
            {
                _state.Text = "BUILD MODE";
                Refuse(WorkshopBenchPlacement.OverlapMessage(World, construction, error) ?? failure);
            }
            return false;
        }
        finally { if (!_workshopUiRemoved) { _gpuPending = false; RefreshRecoveryControls(); RefreshPalette(); RefreshLayers(); RefreshConnectionChoices(); RefreshConnectionArtwork(World.ShownRopes); } }
    }

    private async Task<bool> SubmitUndoableConstruction(WorkshopConstruction previous, WorkshopConstruction proposed)
    {
        if (proposed == previous || !await SubmitConstruction(proposed) || _workshopUiRemoved) return false;
        PushUndo(previous);
        return true;
    }

    private void CommitSelectedPosition(MachinePart part, Vector3 position)
    {
        var start = part.Position;
        if (position == start) return;
        part.Position = position;
        CommitSelected(() => part.Position = start);
    }

    private async void CommitSelected(Action restorePreview, bool dock = false)
    {
        try { await CommitSelectedAsync(restorePreview, dock); }
        catch (Exception error) { HandlerFailed(nameof(CommitSelected), error); }
    }

    private async Task CommitSelectedAsync(Action restorePreview, bool dock)
    {
        try
        {
            var previous = World.Construction;
            WorkshopConstruction proposed;
            try
            {
                if (!CanEdit || _selected is not { } part) return;
                if (part.Locked)
                    throw new WorkshopEditRejectedException(WorkshopEditRejection.FixedPart, "Fixed puzzle instances cannot be edited.");
                var snap = dock ? MoveSnap(part) : null;
                proposed = previous.WithInstance(_bundle, World.CaptureInstance(part.PartId, part.AuthoredId,
                    snap?.Position ?? part.Position, snap?.Rotation ?? part.Quaternion, part.Dimensions));
            }
            finally { restorePreview(); }

            await SubmitUndoableConstruction(previous, proposed);
            // Moved or refused, the depth in use is the part's, so that the front view shows it and a click takes it.
            if (!_workshopUiRemoved && _selected is { } settled) SetLayer(settled.Position.Z);
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics);
            if (!_workshopUiRemoved) Refuse(failure);
        }
    }
}
