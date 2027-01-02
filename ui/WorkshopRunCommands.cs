using System;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What the panel of the selected part offers: building, commands for a machine that takes them, or neither.</summary>
internal enum PartPanelForm { Neither, Building, Machine }

/// <summary>The one way from a press to a command of the machine: Run, Reset, Pause, Resume, Step, a changed control and a Cut.</summary>
public partial class Workshop
{
    private readonly RunWishes _runWishes = new();
    private PartPanelForm _drawnPanelForm;
    /// <summary>The words of the last refusal in the line, which stand until the line is empty or the player asks for something else.</summary>
    private string? _refusal;

    /// <summary>Whether the player can ask something of the machine: from the press on Run until Reset is asked, or until the Run has ended
    /// or the simulation has stopped. Neither a missing answer nor what is drawn so far matters.</summary>
    private bool MachineTakesCommands => _runWishes.IsOpen && !_runWishes.Has(WorkshopCommandKind.Reset) &&
        World.WorkshopPhase is not (WorkshopSimulationPhase.Completed or WorkshopSimulationPhase.Faulted);
    /// <summary>Whether Space and the Run button are the way back to building: from the press on Run, and after a stopped simulation.</summary>
    private bool IsMachineShown => _runWishes.IsOpen || World.WorkshopPhase == WorkshopSimulationPhase.Faulted;
    /// <summary>Whether Reset can be asked: always with a machine, and in Build unless an edit or a save is on its way.</summary>
    private bool TakesReset => CanResetAuthority && (_runWishes.IsOpen || !GpuPending);
    private PartPanelForm PanelForm => Builds ? PartPanelForm.Building : MachineTakesCommands ? PartPanelForm.Machine : PartPanelForm.Neither;

    /// <summary>Asks something of the machine behind the numbers that this press ends. After a refused number it is not asked for, because
    /// the machine is another one than the player has just seen.</summary>
    private Task<bool> AskMachine(RunWish wish)
    {
        EndNumbers();
        return _numberRefused ? Task.FromResult(false) : WishAsync(wish);
    }

    /// <summary>Puts the player's wish at the end of the line, shows at once that it is wanted, and sends it when its turn comes. True when
    /// the machine took it.</summary>
    private Task<bool> WishAsync(RunWish wish)
    {
        if (_workshopUiRemoved || !(wish.Kind == WorkshopCommandKind.Reset ? TakesReset : MachineTakesCommands) || !_runWishes.Add(wish))
            return Task.FromResult(false);
        _refusal = null; // The player asks for something else.
        _askedAt = _status.Said;
        if (wish.Kind == WorkshopCommandKind.Reset) { _state.Text = "RESETTING"; Select(null); }
        if (_runWishes.Sending is not null || _runWishes.IsHeld) TellWish(wish.Kind);
        ShowMachineControls();
        _ = ServeWishesAsync();
        return wish.Answer.Task;
    }

    /// <summary>Sends what waits, one after the other. The next one goes here and nowhere else.</summary>
    private async Task ServeWishesAsync()
    {
        while (_runWishes.TryTakeNext(out var next))
        {
            var taken = false;
            if (next.Kind == WorkshopCommandKind.Reset) _refusal = null;
            try
            {
                if (IsWorthSending(next))
                {
                    TellWish(next.Kind);
                    var answer = SendAsync(next);
                    ShowMachineControls();
                    taken = await answer;
                }
                // Its own words still stand there when no answer has replaced them.
                else if (_wishTold == (next.Kind, _status.Said)) ReconcileCommittedUi();
            }
            catch (Exception error) { HandlerFailed(nameof(ServeWishesAsync), error); }
            _runWishes.Answered(taken);
            if (_workshopUiRemoved) _runWishes.Close();
            else
            {
                if (next.Control is { } control) AnswerRunControl(control);
                ShowMachineControls();
            }
            next.Answer.SetResult(taken);
        }
    }

    /// <summary>Every wish goes to the machine, which alone knows whether it runs: what the page last drew can be older. Only a rope that the
    /// page itself has cut is not cut again, and a simulation that has stopped takes nothing but Reset.</summary>
    private bool IsWorthSending(RunWish wish) => wish.Kind == WorkshopCommandKind.Reset ||
        (World.WorkshopPhase != WorkshopSimulationPhase.Faulted &&
            !(wish.Rope is { } rope && (_queuedCuts.Contains((World.WorkshopRead.Epoch, rope)) || IsCut(rope))));

    /// <summary>Tells the player that the machine refused a wish. The wrong phase means that it had nothing left to change, such as Pause on
    /// a paused machine, and needs no words. A stale revision means the same: only a machine that runs moves on by itself.</summary>
    private void TellRefusal(WorkshopCommandResult result)
    {
        if (result.Reason is WorkshopRejection.WrongPhase or WorkshopRejection.StaleGeneration) ReconcileCommittedUi();
        else SayNotDone(_refusal = WorkshopRejectionWords.Of(result));
    }

    /// <summary>Puts the last refusal back over what was written since.</summary>
    private void KeepRefusalReadable()
    {
        if (_refusal is { } words && World.WorkshopPhase != WorkshopSimulationPhase.Faulted) SayNotDone(words);
    }

    private Task<bool> SendAsync(RunWish wish) => wish switch
    {
        { Kind: WorkshopCommandKind.Run } => SendRunAsync(),
        { Kind: WorkshopCommandKind.Reset } => SendResetAsync(wish.Afterwards),
        { Kind: WorkshopCommandKind.Pause or WorkshopCommandKind.Resume or WorkshopCommandKind.Step } => SendPlaybackAsync(wish.Kind),
        { Control: { } control } => SendRunControlAsync(control, wish.Subject),
        { Rope: { } rope } => SendCutAsync(rope),
        _ => throw new System.Diagnostics.UnreachableException("This command is not one that the player gives to the machine.")
    };

    /// <summary>Whether the line leaves the machine paused with no step to come, so that a change waits until the player goes on.</summary>
    private bool StandsStill => _runWishes.PhaseAfter(World.WorkshopPhase) == WorkshopSimulationPhase.Paused && !_runWishes.Has(WorkshopCommandKind.Step);

    private string? WishWords(WorkshopCommandKind kind) => kind switch
    {
        WorkshopCommandKind.Reset => "Going back to building.",
        WorkshopCommandKind.Pause => "Pausing.",
        WorkshopCommandKind.Resume => "Resuming.",
        WorkshopCommandKind.Step => "Taking one step.",
        WorkshopCommandKind.CutRope => StandsStill ? "The rope is cut when the machine goes on." : "The rope is cut in a moment.",
        WorkshopCommandKind.Run or WorkshopCommandKind.ConfigureRunControl => null,
        WorkshopCommandKind.Initialize or WorkshopCommandKind.Construct or WorkshopCommandKind.Dispose or WorkshopCommandKind.Cancel or
            WorkshopCommandKind.ConfigureCadence or WorkshopCommandKind.Save or WorkshopCommandKind.ObserveMemory or _ =>
            throw new System.ArgumentOutOfRangeException(nameof(kind), kind, "This command is not one that the player gives to the machine.")
    };

    /// <summary>The wish that the status line told last, and the state of the line then.</summary>
    private (WorkshopCommandKind Kind, int Said)? _wishTold;
    private void TellWish(WorkshopCommandKind kind)
    {
        if (WishWords(kind) is not { } words) return;
        if (kind == WorkshopCommandKind.Reset) _status.Text = words;
        else if (!SayDone(words)) return;
        _wishTold = (kind, _status.Said);
    }

    /// <summary>The state of the status line when the player last asked something of the machine. For Run that is the press, not its turn.</summary>
    private int _askedAt;
    /// <summary>The sentence that the words about a long wait cover.</summary>
    private LineSentence? _covered;

    /// <summary>Whether the sentence answers something that the player did after that.</summary>
    private bool IsNewer(LineSentence sentence) => sentence.Kind switch
    {
        LineKind.ChosenStrand => _strand is not null && _strandChosenAt > _askedAt,
        LineKind.NotDone => sentence.Said > _askedAt,
        LineKind.Told or LineKind.Waiting => false,
        _ => throw new System.ArgumentOutOfRangeException(nameof(sentence), sentence.Kind, null)
    };

    /// <summary>Says what the machine does or has done of what it was asked. The answer can come late, so it leaves newer words, and brings back
    /// those that the words about a long wait cover. A refusal is not said here: it is always said. True when it is said.</summary>
    private bool SayDone(string words)
    {
        if (IsNewer(_status.Sentence)) return false;
        if (_covered is { } covered && IsNewer(covered))
        {
            _covered = null;
            if (covered.Kind == LineKind.ChosenStrand) TellOfStrandInRun(_strand!); // Its cut can have gone on since.
            else _status.PutBack(covered);
            return false;
        }
        _status.Text = words;
        return true;
    }

    /// <summary>Makes every control of the machine look as the line of wishes and the machine say. It is called when either changes and on
    /// every frame. A button whose wish has no answer yet looks pressed. The selected part's panel is drawn anew only when it changes
    /// between building and the machine, because that empties a field in which the player is typing.</summary>
    private void ShowMachineControls()
    {
        RefreshRecoveryControls();
        ShowRunButton();
        // From the press on Run this button is the way back, so it looks pressed for Reset only.
        _run.Wanted = _reset.Wanted = _runWishes.Has(WorkshopCommandKind.Reset);
        foreach (var (kind, button) in _playbackControls) button.Wanted = _runWishes.Has(kind);
        if ((_runWishes.IsOpen || !GpuPending) && PanelForm != _drawnPanelForm) RefreshSettingsList();
        RefreshCut();
        RefreshRunControlObservation();
        KeepRefusalReadable();
    }

    private bool _runSaysBack;
    /// <summary>The button says what a press on it does.</summary>
    private void ShowRunButton()
    {
        if (_runSaysBack == IsMachineShown) return;
        _runSaysBack = IsMachineShown;
        WorkshopIcons.ApplyWithWord(_run, _runSaysBack ? "■  Back to building" : "▶  Run machine");
    }

    /// <summary>Run, or the way back once a Run is asked for. The Run waits behind everything the player asked before it.</summary>
    private void ToggleRun()
    {
        if (_runWishes.IsHeld) { GiveUpRun(); return; }
        if (IsMachineShown) { ResetRun(); return; }
        EndNumbers();
        var run = new RunWish(WorkshopCommandKind.Run);
        if (_workshopUiRemoved || _numberRefused || !_runWishes.Add(run)) return;
        _askedAt = _status.Said;
        Join(new(nameof(ToggleRun), () => RunAsync(run), _runWishes.Close, OfRun: true));
        ShowMachineControls();
    }

    private async Task<bool> RunAsync(RunWish run)
    {
        if (!CanEdit) { _runWishes.Close(); return true; }
        CancelTool();
        _runWishes.Settle();
        _ = ServeWishesAsync();
        return await run.Answer.Task;
    }

    /// <summary>The way back before the Run has begun: it is not sent, and what waits behind it goes with it. A part that still looks for its
    /// place is given up, and then nothing that waits is done.</summary>
    private void GiveUpRun()
    {
        if (_finishing is not null) GiveUpWaiting();
        else
        {
            var behind = _line.Unanswered.SkipWhile(press => !press.OfRun).ToHashSet();
            DropWaiting(behind.Contains);
        }
        SayNotDone(WaitingDropped);
        ShowMachineControls();
    }

    /// <summary>Drops what waits, and gives up at once a part that still looks for its place. True when something is now not done.</summary>
    private bool GiveUpWaiting()
    {
        var dropped = DropWaiting(_ => true);
        if (_finishing is not null) CancelTool();
        return dropped;
    }

    /// <summary>Asks for a Reset, and asks the worker to cancel the command before it when that is overdue. The worker cancels only an edit
    /// or a Reset that it still prepares; any other command, a Run too, is finished. While building nothing follows the Cancel, because the
    /// player builds already. A Reset that is overdue itself is not cancelled by the press that asks for it again.</summary>
    private void ResetRun()
    {
        if (!CanResetAuthority || _runWishes.Has(WorkshopCommandKind.Reset)) return;
        var overdue = (GpuPending || _runWishes.Sending is not null) && World.TransportState == WorkshopTransportState.TimedOut;
        if (!overdue || (IsMachineShown && !_runWishes.IsHeld))
        {
            var dropped = GiveUpWaiting();
            _ = WishAsync(new(WorkshopCommandKind.Reset, Afterwards: dropped ? WaitingDropped : null));
        }
        if (overdue) _ = CancelOverdueAsync();
    }
}
