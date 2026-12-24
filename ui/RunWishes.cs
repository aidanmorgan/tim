using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>One thing the player asked of the machine: its command, with the control it changes and that control's words, or the rope it
/// cuts.</summary>
internal readonly record struct RunWish(WorkshopCommandKind Kind, WorkshopRunControl? Control = null, string Subject = "", RopeSpanId? Rope = null);

/// <summary>What the player asked of the machine and has no answer yet. The worker takes one command at a time, so one wish is on its way
/// and the others wait, in the order of their presses. A newer wish takes the place of a waiting one that it contradicts, and Reset takes
/// the place of all.</summary>
internal sealed class RunWishes
{
    private readonly List<RunWish> _waiting = new(4);

    /// <summary>The wish whose answer is on its way.</summary>
    public RunWish? Sending { get; private set; }

    private IEnumerable<RunWish> Unanswered => Sending is { } sending ? _waiting.Prepend(sending) : _waiting;

    public bool Has(WorkshopCommandKind kind) => Unanswered.Any(wish => wish.Kind == kind);
    public bool HasCut(RopeSpanId rope) => Unanswered.Any(wish => wish.Rope == rope);

    /// <summary>The newest value asked for a run control, or null when none is unanswered.</summary>
    public RunControlValue? ValueOf(RunControlId control) =>
        Unanswered.LastOrDefault(wish => wish.Control?.Control == control).Control?.Value;

    public void Add(RunWish wish)
    {
        if (Has(WorkshopCommandKind.Reset)) return;
        switch (wish.Kind)
        {
            case WorkshopCommandKind.Reset:
                _waiting.Clear();
                break;
            // Resume and Pause take each other back while they wait. A Step that waits for that Pause goes with it.
            case WorkshopCommandKind.Resume when _waiting.Any(other => other.Kind == WorkshopCommandKind.Pause):
                _waiting.RemoveAll(other => other.Kind is WorkshopCommandKind.Pause or WorkshopCommandKind.Step);
                return;
            case WorkshopCommandKind.Pause when _waiting.RemoveAll(other => other.Kind == WorkshopCommandKind.Resume) != 0:
                return;
            case WorkshopCommandKind.Pause or WorkshopCommandKind.Resume or WorkshopCommandKind.CutRope when Unanswered.Contains(wish):
                return;
            case WorkshopCommandKind.ConfigureRunControl:
                _waiting.RemoveAll(other => other.Control?.Control == wish.Control?.Control);
                break;
        }
        _waiting.Add(wish);
    }

    public bool TryTakeNext(out RunWish wish)
    {
        wish = default;
        if (Sending is not null || _waiting.Count == 0) return false;
        wish = _waiting[0];
        _waiting.RemoveAt(0);
        Sending = wish;
        return true;
    }

    public void Answered() => Sending = null;

    /// <summary>The machine no longer runs, so nothing that waits can be done. A stopped machine can still be reset.</summary>
    public void DropWaiting(bool exceptReset) => _waiting.RemoveAll(wish => !exceptReset || wish.Kind != WorkshopCommandKind.Reset);
}
