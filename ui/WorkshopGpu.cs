using Godot;
using CuriousContraptions.Gpu;
using System;
using System.Linq;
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
        // A change on its way keeps the way out on, which answers. So does any overdue command: the worker is then asked to cancel it.
        _reset.Disabled = !TakesReset && !(CanResetAuthority && (Checks || World.TransportState == WorkshopTransportState.TimedOut));
        _run.Disabled = !CanResetAuthority || (!Builds && !(IsMachineShown && TakesReset));
        _picker.Disabled = !CanResetAuthority; // Another level is a way out too, as long as there is one.
        _undoButton.Disabled = !TakesUndo;
        _startAgain.Disabled = !BuildsUnasked || (_line.IsEmpty && StandsAsAtFirst);
        RefreshPlayback();
        RefreshWayOut();
    }
    /// <summary>Switches on what the machine takes once all that was asked before is done: Pause while it runs, Resume and Step while it is
    /// paused.</summary>
    private void RefreshPlayback()
    {
        var phase = _runWishes.PhaseAfter(World.WorkshopPhase);
        foreach (var (kind, button) in _playbackControls)
            button.Disabled = !MachineTakesCommands ||
                phase != (kind == WorkshopCommandKind.Pause ? WorkshopSimulationPhase.Running : WorkshopSimulationPhase.Paused);
    }
    /// <summary>The word in the Menu for the way out: of a Run, or, while building, of a change that has no answer yet.</summary>
    private string WayOut => _inRun ? "Back to building" : "Cancel";
    /// <summary>The Menu offers a way out only when there is something to leave.</summary>
    private void RefreshWayOut()
    {
        _reset.Visible = _inRun || World.TransportState == WorkshopTransportState.TimedOut;
        if (_reset.Text == WayOut) return;
        if (_inRun) WorkshopIcons.ApplyWithWord(_reset, "↶ Reset");
        else (_reset.Text, _reset.Words) = (WayOut, new(WayOut, "ask the machine to drop the last change"));
    }
    private void Playback(WorkshopCommandKind kind) => AskMachine(new(kind));
    /// <summary>True when the machine took it.</summary>
    private async Task<bool> SendPlaybackAsync(WorkshopCommandKind kind)
    {
        try
        {
            var result = await World.PlaybackWorkshop(kind);
            if (_workshopUiRemoved) return false;
            var taken = result.Result.Outcome == WorkshopCommandOutcome.Applied;
            if (!taken) TellRefusal(result.Result);
            // The words say what the answer has made of the Run. The page can have drawn that state long ago, or not yet.
            else if (result.Applicable && World.WorkshopPhase is WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused)
                _status.Text = RunWords(kind == WorkshopCommandKind.Resume ? WorkshopSimulationPhase.Running : WorkshopSimulationPhase.Paused);
            // A newer state came before this answer, and has its own words.
            else ReconcileCommittedUi();
            return taken;
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) SayNotDone(failure);
            return false;
        }
        finally
        {
            if (!_workshopUiRemoved && World.WorkshopPhase == WorkshopSimulationPhase.Faulted)
            {
                ReconcileCommittedUi(); RefreshPalette(); RefreshLayers(); RefreshLayerAppearance();
            }
        }
    }

    /// <summary>The boundary of every task that no caller awaits. Its failure would be lost, so it is logged with its handler and
    /// shown, never rethrown.</summary>
    private void HandlerFailed(string handler, Exception error)
    {
        EngineLog.Error($"Workshop handler '{handler}' failed: {error}");
        if (_workshopUiRemoved) return;
        try { SayNotDone(WorkshopRejectionWords.Defect); }
        catch (Exception statusError) { EngineLog.Error($"Workshop handler '{handler}' could not show its failure: {statusError}"); }
    }

    /// <summary>Says once in each transport state what the page waits for. An answer written in the meantime stays.</summary>
    private void ShowWaiting(WorkshopTransportState transport, string state, string words)
    {
        _state.Text = state;
        if (_waiting is { } shown && (shown == transport || _status.Kind != LineKind.Waiting)) return;
        _status.Say(words, LineKind.Waiting);
        _waiting = transport;
    }

    /// <summary>What became of a machine that was submitted.</summary>
    /// <param name="NotThisMachine">Why this machine cannot stand on the bench; null when it does, or when only the asking failed.</param>
    private readonly record struct Submission(bool Applied, string? NotThisMachine = null);

    /// <summary>Only what has its turn in the line (<see cref="Ask"/>) submits, so its own work after the answer comes before what waits.</summary>
    private async Task<bool> SubmitConstruction(WorkshopConstruction construction, RefusedRequest request = RefusedRequest.Edit) =>
        (await SubmitInTurn(construction, request)).Applied;

    private Task<Submission> SubmitInTurn(WorkshopConstruction construction, RefusedRequest request) => _line.UnderWay is null
        ? throw new InvalidOperationException("A change was submitted without its turn.")
        : CanEdit ? SubmitConstructionAsync(construction, request) : Task.FromResult(default(Submission));

    private async Task<Submission> SubmitConstructionAsync(WorkshopConstruction construction, RefusedRequest request)
    {
        try
        {
            CancelPosePreview();
            GpuPending = true;
            _state.Text = OneMoment;
            RefreshPalette(); RefreshLayers();
            var result = await World.ReplaceConstruction(construction);
            if (_workshopUiRemoved || !result.Applicable) return default;
            if (result.Result.Outcome != WorkshopCommandOutcome.Applied)
            {
                if (World.WorkshopPhase == WorkshopSimulationPhase.Faulted)
                {
                    ReconcileCommittedUi();
                    return default;
                }
                _state.Text = "BUILD MODE";
                var words = WorkshopRejectionWords.Of(result.Result, request);
                var machineRefused = WorkshopRejectionWords.RefusesTheMachine(result.Result);
                TellNotBuilt(words, request, machineRefused);
                return new(false, machineRefused ? words : null);
            }
            KeepMachine(request);
            if (_selected is not null && !GodotObject.IsInstanceValid(_selected)) Select(null);
            LetLostStrandGo(); // Before anything is said of it.
            _state.Text = "BUILD MODE";
            return new(true);
        }
        // Every construction edit ends here, including from handlers with no catch of their own (place,
        // delete, undo): a declared refusal is a rejection, anything else a logged fault with a fault status
        // (WorkshopUiFailure.Report). Selected pose edits capture their proposal and settle their preview before submission.
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics, request);
            if (_workshopUiRemoved) return default;
            if (World.WorkshopPhase == WorkshopSimulationPhase.Faulted) ReconcileCommittedUi();
            else
            {
                _state.Text = "BUILD MODE";
                var overlap = request == RefusedRequest.Edit ? WorkshopBenchPlacement.OverlapMessage(World, construction, error) : null;
                TellNotBuilt(overlap ?? failure, request, error is WorkshopEditRejectedException);
            }
            return new(false, error is WorkshopTransportException ? null : failure);
        }
        finally { if (!_workshopUiRemoved) { GpuPending = false; RefreshRecoveryControls(); RefreshPalette(); RefreshLayers(); RefreshSettingsList(); RefreshConnectionArtwork(World.ShownRopes); } }
    }

    /// <summary>Says why the machine that was asked for is not on the bench, whether an answer or an exception told it. An edit is refused where the
    /// player made it. Every other request has no place on the bench, and where the machine itself is refused, the player reads that his own
    /// stays.</summary>
    private void TellNotBuilt(string words, RefusedRequest request, bool machineRefused)
    {
        if (request == RefusedRequest.Edit) Refuse(words);
        else SayNotDone(machineRefused ? $"{words} {MachineStays}" : words);
    }

    /// <summary>After an accepted change the depth in use follows the one part that the change touched, so that the front view shows that part and a
    /// click takes it: after an Undo always, otherwise only when the part is new or its depth changed. A turn, a lift or a move aside leaves the
    /// depth that the player picked. A change that touches several parts or none leaves it too.</summary>
    private void FollowDepth(WorkshopConstruction before, bool undo)
    {
        var touched = World.Construction.Instances.Except(before.Instances).Take(2).ToArray();
        if (touched.Length != 1) return;
        var now = touched[0];
        var keepsDepth = before.Instances.FirstOrDefault(was => was.Id == now.Id) is { } earlier && earlier.Cell.Z == now.Cell.Z && earlier.Local.Z == now.Local.Z;
        if ((undo || !keepsDepth) && World.Parts.FirstOrDefault(shown => shown.AuthoredId == now.Id) is { } part) SetLayer(part.Position.Z);
    }

    /// <summary>Submits an edit with the ropes it touches as long as they must be now, all in one step of Undo. <paramref name="said"/> are the
    /// words for the edit; without any the line says what can be done now, so that no older words stand. A rope that had to grow is told
    /// instead, behind the <paramref name="news"/> of the edit if it has any.</summary>
    /// <param name="rowBegan">The machine before a row of edits that this one goes on with. While that is where Undo leads, no step is added.</param>
    private async Task<bool> SubmitUndoableConstruction(WorkshopConstruction previous, WorkshopConstruction proposed, string? said = null,
        string? news = null, ConstructionRevision? rowBegan = null)
    {
        if (proposed == previous) return false;
        var (followed, grew) = RopeLengths.Follow(_core.Geometry, previous, proposed);
        if (!await SubmitConstruction(followed) || _workshopUiRemoved) return false;
        if (rowBegan is null || _undo.Count == 0 || _undo[^1].Revision != rowBegan) PushUndo(previous);
        FollowDepth(previous, undo: false);
        _ropeGrew = grew;
        if ((WithTheRope(news) ?? said) is { } words) _status.Text = words;
        else SayWhatCanBeDone();
        return true;
    }
    private const string RopeGrew = "The rope was too short for this and is longer now.";

    /// <summary>The news of the edit that was just accepted, with that of a rope that it made longer.</summary>
    private string? WithTheRope(string? news) => !_ropeGrew ? news : news is null ? RopeGrew : $"{news} {RopeGrew}";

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
        if (_line.IsEmpty) Join(new(nameof(CommitSelected), _ => CommitSelectedAsync(restorePreview, dock)));
        else { restorePreview(); StopSearch(); Refuse(WorkshopRejectionWords.StillWorking, _pointer); }
    }

    private async Task<bool> CommitSelectedAsync(Action restorePreview, bool dock = false)
    {
        try
        {
            var previous = World.Construction;
            WorkshopConstruction proposed;
            string? limit, inside;
            try
            {
                if (!CanEdit || _selected is not { } part) return true;
                if (part.Locked)
                    throw new WorkshopEditRejectedException(WorkshopEditRejection.FixedPart, WorkshopRejectionWords.FixedPart);
                var snap = dock ? MoveSnap(part) : null;
                var placed = (WorkshopGenericInstance)previous.Instances.Single(instance => instance.Id == part.AuthoredId);
                (var changed, limit) = WithinTheBench(placed, World.CaptureInstance(part.PartId, part.AuthoredId,
                    snap?.Position ?? part.Position, snap?.Rotation ?? part.Quaternion, part.Dimensions));
                (proposed, inside) = (previous.WithInstance(_bundle, changed), InsideWords(placed, changed));
            }
            finally { restorePreview(); }

            if (proposed == previous) SayWhatCanBeDone();
            else if (!await SubmitUndoableConstruction(previous, proposed, news: inside)) return false;
            else inside = WithTheRope(inside);
            if (limit is not null) SayTheLimit(limit, inside, row: null);
            return true;
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics);
            if (!_workshopUiRemoved) Refuse(failure);
            return false;
        }
    }
}
