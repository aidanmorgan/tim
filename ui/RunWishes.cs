using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>One thing the player asked of the machine: its command, with the control it changes and that control's words, or the rope it
/// cuts. <paramref name="Afterwards"/> stands on the status line once a Reset is done.</summary>
internal sealed record RunWish(WorkshopCommandKind Kind, WorkshopRunControl? Control = null, string Subject = "", RopeSpanId? Rope = null, string? Afterwards = null)
{
    /// <summary>True when the machine took it; false when it was refused, replaced or dropped.</summary>
    public TaskCompletionSource<bool> Answer { get; } = new();
}

/// <summary>What the player asked of the machine and has no answer yet, in the order of a <see cref="WaitingLine{T}"/>. A Run is asked at
/// the press and goes when everything asked before it is settled. Only Reset goes past the others: it empties the line, and nothing follows
/// it. A new value for a control replaces the value before it when nothing was asked in between.</summary>
internal sealed class RunWishes
{
    private readonly WaitingLine<RunWish> _line = new();

    /// <summary>The wish whose answer is on its way.</summary>
    public RunWish? Sending => _line.UnderWay;
    public bool IsEmpty => _line.IsEmpty;
    /// <summary>Whether a machine belongs to the line: from the player's press on Run until a Reset is done or that Run was refused.</summary>
    public bool IsOpen { get; private set; }
    /// <summary>Whether the Run still waits for what the player asked while building.</summary>
    public bool IsHeld { get; private set; }
    /// <summary>Lets the Run go: everything that was asked before it is settled.</summary>
    public void Settle() => IsHeld = false;
    /// <summary>Ends the line. What still waits in it was for a machine that is not there, so it goes too.</summary>
    public void Close()
    {
        IsOpen = IsHeld = false;
        Drop(_ => true);
    }
    public bool Has(WorkshopCommandKind kind) => _line.Unanswered.Any(wish => wish.Kind == kind);
    /// <summary>The way back to building that is asked for and not answered; null when none is.</summary>
    public RunWish? Back => _line.Unanswered.FirstOrDefault(wish => wish.Kind == WorkshopCommandKind.Reset);
    public bool HasCut(RopeSpanId rope) => _line.Unanswered.Any(wish => wish.Rope == rope);

    /// <summary>The newest value asked for a run control, or null when none is unanswered.</summary>
    public RunControlValue? ValueOf(RunControlId control) =>
        _line.Unanswered.LastOrDefault(wish => wish.Control?.Control == control)?.Control?.Value;

    /// <summary>The phase in which the last answer left the machine; null after a refusal, when only the drawn phase is known.</summary>
    private WorkshopSimulationPhase? _left;

    /// <summary>The phase in which the line leaves the machine. The one that is <paramref name="drawn"/> can be older than the last
    /// answer.</summary>
    public WorkshopSimulationPhase PhaseAfter(WorkshopSimulationPhase drawn) =>
        _line.Unanswered.Select(wish => PhaseOf(wish.Kind)).LastOrDefault(phase => phase is not null) ?? _left ?? drawn;

    private static WorkshopSimulationPhase? PhaseOf(WorkshopCommandKind kind) => kind switch
    {
        WorkshopCommandKind.Run or WorkshopCommandKind.Resume => WorkshopSimulationPhase.Running,
        WorkshopCommandKind.Pause => WorkshopSimulationPhase.Paused,
        WorkshopCommandKind.Reset => WorkshopSimulationPhase.Building,
        WorkshopCommandKind.Step or WorkshopCommandKind.CutRope or WorkshopCommandKind.ConfigureRunControl => null,
        WorkshopCommandKind.Initialize or WorkshopCommandKind.Construct or WorkshopCommandKind.Dispose or WorkshopCommandKind.Cancel or
            WorkshopCommandKind.ConfigureCadence or WorkshopCommandKind.Save or WorkshopCommandKind.ObserveMemory or _ =>
            throw new System.ArgumentOutOfRangeException(nameof(kind), kind, "This command is not one that the player gives to the machine.")
    };

    /// <summary>Puts the wish in the line; false when a Reset is already asked.</summary>
    public bool Add(RunWish wish)
    {
        if (Has(WorkshopCommandKind.Reset)) return false;
        if (wish.Kind == WorkshopCommandKind.Reset) Drop(_ => true);
        else if (wish.Control is { } control && _line.Last is { } last && last.Control?.Control == control.Control)
            Drop(waiting => ReferenceEquals(waiting, last));
        _line.Add(wish);
        if (wish.Kind == WorkshopCommandKind.Run) IsOpen = IsHeld = true;
        return true;
    }

    public bool TryTakeNext([NotNullWhen(true)] out RunWish? wish)
    {
        wish = null;
        return !IsHeld && _line.TryTakeNext(out wish);
    }

    public void Answered(bool taken)
    {
        if (Sending is { } answered && PhaseOf(answered.Kind) is { } phase) _left = taken ? phase : null;
        _line.Over();
    }

    private void Drop(System.Predicate<RunWish> which)
    {
        foreach (var dropped in _line.Drop(which)) dropped.Answer.SetResult(false);
    }
}
