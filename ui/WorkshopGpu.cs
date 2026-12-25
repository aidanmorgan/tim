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
        var stopped = !CanResetAuthority;
        _run.Disabled = _reset.Disabled = stopped;
        RefreshPlayback();
        RefreshWayOut();
    }
    /// <summary>Switches on what the machine takes now: Pause while it runs, Resume and Step while it is paused.</summary>
    private void RefreshPlayback()
    {
        foreach (var (kind, button) in _playbackControls)
            button.Disabled = World.WorkshopPhase != (kind == WorkshopCommandKind.Pause ? WorkshopSimulationPhase.Running : WorkshopSimulationPhase.Paused);
    }
    /// <summary>The word in the Menu for the way out: of a Run, or, while building, of a change that has no answer yet.</summary>
    private string WayOut => _inRun ? "Back to building" : "Cancel";
    /// <summary>The Menu offers a way out only when there is something to leave.</summary>
    private void RefreshWayOut() =>
        (_reset.Visible, _reset.Text) = (_inRun || World.TransportState == WorkshopTransportState.TimedOut, WayOut);
    private void Playback(WorkshopCommandKind kind) =>
        Ask(_ => !_gpuPending && CanResetAuthority ? SendPlayback(kind) : Task.FromResult(true));
    /// <summary>True when the machine took it.</summary>
    private async Task<bool> SendPlayback(WorkshopCommandKind kind)
    {
        _gpuPending = true;
        try
        {
            var result = await World.PlaybackWorkshop(kind);
            if (_workshopUiRemoved || !result.Applicable) return false;
            var taken = result.Result.Outcome == WorkshopCommandOutcome.Applied;
            _status.Text = taken ? "Playback updated." : WorkshopRejectionWords.Of(result.Result);
            return taken;
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) _status.Text = failure;
            return false;
        }
        finally
        {
            if (!_workshopUiRemoved)
            {
                _gpuPending = false;
                if (World.WorkshopPhase == WorkshopSimulationPhase.Faulted)
                {
                    ReconcileCommittedUi(); RefreshPalette(); RefreshLayers(); RefreshLayerAppearance();
                }
            }
        }
    }

    /// <summary>The boundary of every async void Workshop handler. In the browser an exception escaping one is posted to the thread
    /// pool, where it terminates the .NET runtime (Story 9R.0c F1), so it is logged with its handler and shown, never rethrown.</summary>
    private void HandlerFailed(string handler, Exception error)
    {
        GD.PushError($"Workshop handler '{handler}' failed: {error}");
        if (_workshopUiRemoved) return;
        try { _status.Text = WorkshopRejectionWords.Defect; }
        catch (Exception statusError) { GD.PushError($"Workshop handler '{handler}' could not show its failure: {statusError}"); }
    }

    /// <summary>Says once in each transport state what the page waits for. An answer written in the meantime stays.</summary>
    private void ShowWaiting(WorkshopTransportState transport, string state, string words)
    {
        _state.Text = state;
        if (_waiting is { } said && (said.Transport == transport || said.Words != _status.Text)) return;
        _waiting = (transport, words);
        _status.Text = words;
    }

    /// <summary>Only what has its turn in the line (<see cref="Ask"/>) submits, so its own work after the answer comes before what waits.</summary>
    private Task<bool> SubmitConstruction(WorkshopConstruction construction) => _line.UnderWay is null
        ? throw new InvalidOperationException("A change was submitted without its turn.")
        : CanEdit ? SubmitConstructionAsync(construction) : Task.FromResult(false);

    private async Task<bool> SubmitConstructionAsync(WorkshopConstruction construction)
    {
        try
        {
            CancelPosePreview();
            _gpuPending = _changing = true;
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
                    _status.Text = WorkshopRejectionWords.Of(result.Result);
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
                _status.Text = failure;
            }
            return false;
        }
        finally { if (!_workshopUiRemoved) { _gpuPending = _changing = false; RefreshPalette(); RefreshLayers(); RefreshConnectionChoices(); RefreshConnectionArtwork(World.WorkshopRead.Presentation.Ropes); } }
    }

    private async Task<bool> SubmitUndoableConstruction(WorkshopConstruction previous, WorkshopConstruction proposed)
    {
        if (proposed == previous || !await SubmitConstruction(proposed) || _workshopUiRemoved) return false;
        PushUndo(previous);
        return true;
    }

    private Task<bool> CommitSelectedPosition(MachinePart part, Vector3 position)
    {
        var start = part.Position;
        if (position == start) return Task.FromResult(true);
        part.Position = position;
        return CommitSelectedAsync(() => part.Position = start);
    }

    /// <summary>Commits what the pointer has done with the selected part. A drag begins only when nothing waits; when something was asked
    /// since, the part goes back and the page says why.</summary>
    private void CommitSelected(Action restorePreview, bool dock = false)
    {
        if (_line.IsEmpty) Join(new(nameof(CommitSelected), () => CommitSelectedAsync(restorePreview, dock)));
        else { restorePreview(); _status.Text = WorkshopRejectionWords.StillWorking; }
    }

    private async Task<bool> CommitSelectedAsync(Action restorePreview, bool dock = false)
    {
        try
        {
            var previous = World.Construction;
            WorkshopConstruction proposed;
            try
            {
                if (!CanEdit || _selected is not { } part) return true;
                if (part.Locked)
                    throw new WorkshopEditRejectedException(WorkshopEditRejection.FixedPart, "Fixed puzzle instances cannot be edited.");
                var snap = dock ? MoveSnap(part) : null;
                proposed = previous.WithInstance(_bundle, World.CaptureInstance(part.PartId, part.AuthoredId,
                    snap?.Position ?? part.Position, snap?.Rotation ?? part.Quaternion, part.Dimensions));
            }
            finally { restorePreview(); }

            return proposed == previous || await SubmitUndoableConstruction(previous, proposed);
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics);
            if (!_workshopUiRemoved) _status.Text = failure;
            return false;
        }
    }
}
