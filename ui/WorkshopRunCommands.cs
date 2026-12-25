using System;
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
    /// <summary>The words of the last refusal in the line, which stand until the line is empty.</summary>
    private string? _refusal;

    /// <summary>Whether the player can ask something of the machine: from the press on Run until Reset is asked, or until the Run has ended
    /// or the simulation has stopped. Neither a missing answer nor what is drawn so far matters.</summary>
    private bool MachineTakesCommands => _runWishes.IsOpen && !_runWishes.Has(WorkshopCommandKind.Reset) &&
        World.WorkshopPhase is not (WorkshopSimulationPhase.Completed or WorkshopSimulationPhase.Faulted);
    /// <summary>Whether Space and the Run button are the way back to building: with a machine, and after a stopped simulation.</summary>
    private bool IsMachineShown => _runWishes.IsOpen || World.WorkshopPhase == WorkshopSimulationPhase.Faulted;
    /// <summary>Whether Reset can be asked: always with a machine, and in Build unless an edit or a save is on its way.</summary>
    private bool TakesReset => CanResetAuthority && (_runWishes.IsOpen || !_gpuPending);
    private PartPanelForm PanelForm => CanEdit ? PartPanelForm.Building : MachineTakesCommands ? PartPanelForm.Machine : PartPanelForm.Neither;

    /// <summary>Puts the player's wish at the end of the line, shows at once that it is wanted, and sends it when its turn comes.</summary>
    private async Task WishAsync(RunWish wish)
    {
        var taken = wish.Kind switch
        {
            WorkshopCommandKind.Run => CanEdit,
            WorkshopCommandKind.Reset => TakesReset,
            _ => MachineTakesCommands
        };
        if (!taken || !_runWishes.Add(wish)) return;
        if (wish.Kind == WorkshopCommandKind.Reset) { _state.Text = "RESETTING"; Select(null); }
        if (_runWishes.Sending is not null) TellWish(wish.Kind);
        ShowMachineControls();
        while (_runWishes.TryTakeNext(out var next))
        {
            if (next.Kind == WorkshopCommandKind.Reset) _refusal = null;
            try
            {
                if (IsWorthSending(next))
                {
                    TellWish(next.Kind);
                    var answer = SendAsync(next);
                    ShowMachineControls();
                    await answer;
                }
                // Its own words still stand there when no answer has replaced them.
                else if (_status.Text == WishWords(next.Kind)) ReconcileCommittedUi();
            }
            finally { _runWishes.Answered(); }
            if (_workshopUiRemoved) return;
            ShowMachineControls();
        }
    }

    /// <summary>Every wish goes to the machine, which alone knows whether it runs: what the page last drew can be older. Only a rope that the
    /// page itself has cut is not cut again, and a simulation that has stopped takes nothing but Reset.</summary>
    private bool IsWorthSending(RunWish wish) => wish.Kind == WorkshopCommandKind.Reset ||
        (World.WorkshopPhase != WorkshopSimulationPhase.Faulted &&
            !(wish.Rope is { } rope && (_queuedCuts.Contains((World.WorkshopRead.Epoch, rope)) || IsCut(rope))));

    /// <summary>Tells the player that the machine refused a wish. The wrong phase means that it had nothing left to change, such as Pause on
    /// a paused machine, and needs no words. A stale revision means the same: only a machine that runs moves on by itself.</summary>
    private void TellRefusal(WorkshopRejection reason, string words)
    {
        if (reason is WorkshopRejection.WrongPhase or WorkshopRejection.StaleGeneration) ReconcileCommittedUi();
        else _refusal = _status.Text = words;
    }

    /// <summary>Puts the last refusal back over what was written since.</summary>
    private void KeepRefusalReadable()
    {
        if (_refusal is { } words && World.WorkshopPhase != WorkshopSimulationPhase.Faulted) _status.Text = words;
    }

    private Task SendAsync(RunWish wish) => wish switch
    {
        { Kind: WorkshopCommandKind.Run } => SendRunAsync(),
        { Kind: WorkshopCommandKind.Reset } => SendResetAsync(),
        { Kind: WorkshopCommandKind.Pause or WorkshopCommandKind.Resume or WorkshopCommandKind.Step } => SendPlaybackAsync(wish.Kind),
        { Control: { } control } => SendRunControlAsync(control, wish.Subject),
        { Rope: { } rope } => SendCutAsync(rope),
        _ => throw new System.Diagnostics.UnreachableException("This command is not one that the player gives to the machine.")
    };

    private static string? WishWords(WorkshopCommandKind kind) => kind switch
    {
        WorkshopCommandKind.Reset => "Going back to building.",
        WorkshopCommandKind.Pause => "Pausing.",
        WorkshopCommandKind.Resume => "Resuming.",
        WorkshopCommandKind.Step => "Taking one step.",
        WorkshopCommandKind.CutRope => "Cut queued. It takes effect on the next physical step.",
        _ => null
    };
    private void TellWish(WorkshopCommandKind kind) { if (WishWords(kind) is { } words) _status.Text = words; }

    /// <summary>Makes every control of the machine look as the line of wishes and the machine say. It is called when either changes and on
    /// every frame. A button whose wish has no answer yet looks pressed. The selected part's panel is drawn anew only when it changes
    /// between building and the machine, because that empties a field in which the player is typing.</summary>
    private void ShowMachineControls()
    {
        RefreshRecoveryControls();
        // From the press on Run this button is the way back, so it looks pressed for Reset only.
        _run.Wanted = _reset.Wanted = _runWishes.Has(WorkshopCommandKind.Reset);
        foreach (var (kind, button) in _playbackControls) button.Wanted = _runWishes.Has(kind);
        if ((_runWishes.IsOpen || !_gpuPending) && PanelForm != _drawnPanelForm) RefreshConnectionChoices();
        RefreshCuts();
        RefreshRunControlObservation();
        KeepRefusalReadable();
    }
}
