using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>One thing the player asked of the machine: its command, with the control it changes and that control's words, or the rope it
/// cuts.</summary>
internal readonly record struct RunWish(WorkshopCommandKind Kind, WorkshopRunControl? Control = null, string Subject = "", RopeSpanId? Rope = null);

/// <summary>What the player asked of the machine and has no answer yet: one line, first in, first out. The worker takes one command at a
/// time, so the first is on its way and the others wait. Only Reset goes past the others: it empties the line, and nothing follows it.
/// A new value for a control replaces the value before it when nothing was asked in between.</summary>
internal sealed class RunWishes
{
    private readonly List<RunWish> _waiting = new(4);

    /// <summary>The wish whose answer is on its way.</summary>
    public RunWish? Sending { get; private set; }

    private IEnumerable<RunWish> Unanswered => Sending is { } sending ? _waiting.Prepend(sending) : _waiting;

    public bool IsEmpty => Sending is null && _waiting.Count == 0;
    /// <summary>Whether a machine belongs to the line: from the player's press on Run until a Reset is done or that Run was refused.</summary>
    public bool IsOpen { get; private set; }
    /// <summary>Ends the line. What still waits in it was for a machine that is not there, so it goes too.</summary>
    public void Close()
    {
        IsOpen = false;
        _waiting.Clear();
    }
    public bool Has(WorkshopCommandKind kind) => Unanswered.Any(wish => wish.Kind == kind);
    public bool HasCut(RopeSpanId rope) => Unanswered.Any(wish => wish.Rope == rope);

    /// <summary>The newest value asked for a run control, or null when none is unanswered.</summary>
    public RunControlValue? ValueOf(RunControlId control) =>
        Unanswered.LastOrDefault(wish => wish.Control?.Control == control).Control?.Value;

    /// <summary>Puts the wish in the line; false when a Reset is already asked.</summary>
    public bool Add(RunWish wish)
    {
        if (Has(WorkshopCommandKind.Reset)) return false;
        if (wish.Kind == WorkshopCommandKind.Reset) _waiting.Clear();
        else if (wish.Control is { } control && _waiting.Count != 0 && _waiting[^1].Control?.Control == control.Control)
            _waiting.RemoveAt(_waiting.Count - 1);
        _waiting.Add(wish);
        if (wish.Kind == WorkshopCommandKind.Run) IsOpen = true;
        return true;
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
}
