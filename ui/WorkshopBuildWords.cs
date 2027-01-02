namespace CuriousContraptions;

// What the status line says while building and nothing newer has happened. Every finished change that has no words of its own ends in it.
public partial class Workshop
{
    private const string OneMoment = "ONE MOMENT";

    /// <summary>What is said of a level from when it opens until the player chooses something: what the lesson asks for, or that his machine
    /// stands there again.</summary>
    private string? _openingWords;

    /// <summary>What the player can do next while building: with a part in hand, with a strand or a part chosen, with a tool, or with none.</summary>
    private string BuildStatus => _tool is not null ? "Choose a place on the bench."
        : _strand is { } strand ? ChosenWords(strand)
        : _tools.Taken is { } domain ? _tools.Held is { } held ? HeldWords(held, domain) : StartWords(domain)
        : _selected is { } part ? part.Locked ? WorkshopRejectionWords.FixedPart : "Drag the part to slide it, or choose Move or Turn."
        : _openingWords ?? RestingWords;

    /// <summary>Whether Run waits behind a change, and the line already answers something that the player did after Run.</summary>
    private bool HasWordsSinceRun => _runWishes.IsOpen && IsNewer(_status.Sentence);

    /// <summary>Says what the player can do next, but leaves the words that are newer than a press on Run.</summary>
    private void SayWhatCanBeDone()
    {
        if (!HasWordsSinceRun) SayBuildStatus();
    }

    /// <summary>Where a strand can start is said anew when more is known, until something else is said.</summary>
    private void SayBuildStatus()
    {
        _status.Say(BuildStatus, _strand is not null ? LineKind.ChosenStrand : LineKind.Told);
        _startSaid = _tools is { Taken: not null, Held: null } ? _status.Said : null;
    }

    /// <summary>Says what stands on the line when nothing newer has happened, while building or in a Run.</summary>
    private void SayWhereThingsStand()
    {
        if (_inRun) _status.Text = RunWords(World.WorkshopPhase);
        else SayBuildStatus();
    }
}
