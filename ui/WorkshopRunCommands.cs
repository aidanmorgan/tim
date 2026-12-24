using System;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The one way from a press to a command of the machine: Run, Reset, Pause, Resume, Step, a changed control and a Cut.</summary>
public partial class Workshop
{
    private readonly RunWishes _runWishes = new();

    /// <summary>Keeps the player's wish, shows at once that it is wanted, and sends it when the answers before it are there. While an
    /// edit, a save or a Reset is on its way there is no machine to ask.</summary>
    private async Task WishAsync(RunWish wish)
    {
        if (!CanResetAuthority || (_gpuPending && _runWishes.Sending?.Kind != WorkshopCommandKind.Run)) return;
        _runWishes.Add(wish);
        if (_runWishes.Has(WorkshopCommandKind.Reset)) { _state.Text = "RESETTING"; Select(null); }
        ShowWish(wish.Kind);
        while (_runWishes.TryTakeNext(out var next))
        {
            ShowWish(next.Kind);
            try { await SendAsync(next); }
            finally { _runWishes.Answered(); }
            if (_workshopUiRemoved) return;
            var phase = World.WorkshopPhase;
            if (phase == WorkshopSimulationPhase.Faulted || !(IsRuntimePhase(phase) || phase == WorkshopSimulationPhase.Starting))
                _runWishes.DropWaiting(exceptReset: phase == WorkshopSimulationPhase.Faulted);
            ShowWantedControls(next.Kind);
        }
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

    private void ShowWish(WorkshopCommandKind kind)
    {
        var words = kind switch
        {
            WorkshopCommandKind.Reset => "Going back to building.",
            WorkshopCommandKind.Pause => "Pausing.",
            WorkshopCommandKind.Resume => "Resuming.",
            WorkshopCommandKind.Step => "Taking one step.",
            WorkshopCommandKind.CutRope => "Cut queued. It takes effect on the next physical step.",
            _ => null
        };
        if (words is not null && _runWishes.Has(kind)) _status.Text = words;
        ShowWantedControls(kind);
    }

    /// <summary>A button whose wish has no answer yet looks pressed; the selected part's own controls say "queued". Only a wish about such
    /// a control draws them anew, because that empties a field in which the player is typing.</summary>
    private void ShowWantedControls(WorkshopCommandKind changed)
    {
        _reset.Wanted = _runWishes.Has(WorkshopCommandKind.Reset);
        _run.Wanted = _reset.Wanted || _runWishes.Has(WorkshopCommandKind.Run);
        foreach (var (kind, button) in _playbackControls) button.Wanted = _runWishes.Has(kind);
        if (changed is WorkshopCommandKind.CutRope or WorkshopCommandKind.ConfigureRunControl) RefreshConnectionChoices();
    }
}
