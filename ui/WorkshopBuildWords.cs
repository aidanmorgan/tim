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
        : _tools.Taken is { } domain ? _tools.Hand is { } hand ? HeldWords(hand, domain) : StartWords(domain)
        : _selected is { } part ? part.Locked ? WorkshopRejectionWords.FixedPart : "Drag the part to slide it, or choose Move or Turn."
        : _openingWords ?? RestingWords;

    /// <summary>What <see cref="BuildStatus"/> is. Its words come from the same state in the same order.</summary>
    private LineKind BuildKind => _tool is not null ? LineKind.Told : _strand is not null ? LineKind.ChosenStrand
        : _tools is { Taken: not null, Held: null } ? LineKind.StrandStart : LineKind.Told;

    /// <summary>Says what the player can do next, but leaves the words that are newer than a press on Run.</summary>
    private void SayWhatCanBeDone() => _status.Tell(BuildStatus, BuildKind);

    /// <summary>Says what stands on the line when nothing newer has happened, while building or in a Run. The words that it replaces hold no
    /// more, however new they are.</summary>
    private void SayWhereThingsStand()
    {
        if (_inRun) _status.Say(RunWords(World.WorkshopPhase));
        else _status.Say(BuildStatus, BuildKind);
    }
}
