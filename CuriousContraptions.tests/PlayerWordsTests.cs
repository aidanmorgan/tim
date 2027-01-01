using System.Text.RegularExpressions;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

// PLAY-CONNECT-1a A18 and A19, the parts that need no page: what a player reads is plain words, never an identifier.
public sealed class PlayerWordsTests
{
    public static TheoryData<WorkshopRejection> Refusals() => [.. Enum.GetValues<WorkshopRejection>().Where(reason => reason != WorkshopRejection.None)];

    // Failure excluded: a new reason without a sentence, which would stop the page instead of telling the player; or a sentence
    // that shows the name of an enum value or of the device.
    [Theory]
    [MemberData(nameof(Refusals))]
    public void EveryRefusalHasASentenceWithoutAnIdentifier(WorkshopRejection reason)
    {
        var refused = new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, reason);
        foreach (var words in new[] { WorkshopRejectionWords.Of(refused), WorkshopRejectionWords.Of(refused, RefusedRequest.Load), WorkshopRejectionWords.Stopped(reason) })
        {
            Assert.EndsWith(".", words, StringComparison.Ordinal);
            Assert.DoesNotContain("GPU", words, StringComparison.Ordinal);
            Assert.DoesNotContain(words.Split(' ', '.', ','), IsIdentifier);
        }
    }

    [Fact]
    public void NoRefusalHasNoWords() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => WorkshopRejectionWords.Of(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None)));

    // Failure excluded: a request that a newer one took over carries no reason, and the page stops instead of answering.
    [Fact]
    public void ARequestThatANewerOneTookOverSaysToTryAgain() =>
        Assert.Equal("The machine changed in the meantime. Try again.",
            WorkshopRejectionWords.Of(new(WorkshopCommandOutcome.Superseded, WorkshopRejection.None)));

    // Failure excluded: a player who is building is sent to Reset, which cannot make the machine smaller.
    [Fact]
    public void AMachineThatIsTooLargeNamesTheWayToMakeItSmaller()
    {
        var words = WorkshopRejectionWords.Of(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity));
        Assert.Contains("Take some parts away", words, StringComparison.Ordinal);
        Assert.DoesNotContain("Back to building", words, StringComparison.Ordinal);
    }

    // Failure excluded: a player whose Reset was refused is told to take parts away, which a run does not allow.
    [Fact]
    public void ARefusedResetNamesOnlyWhatARunAllows()
    {
        var words = WorkshopRejectionWords.OfReset(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity), null);
        Assert.DoesNotContain("parts", words, StringComparison.Ordinal);
        Assert.Contains("Try again, or reload the page.", words, StringComparison.Ordinal);
    }

    // Failure excluded: the page claims a record that the simulation does not make for an installation that a newer one replaced.
    [Fact]
    public void ARequestThatDidNotArriveDoesNotClaimToBeLogged() => Assert.DoesNotContain("logged",
        WorkshopRejectionWords.Of(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Transport)), StringComparison.Ordinal);

    // Reset ends every stop but one. Failure excluded: a player told to reload loses the machine that Reset would have kept, or is
    // told to press a button that is disabled.
    [Theory]
    [InlineData(WorkshopRejection.None, true)]
    [InlineData(WorkshopRejection.InvalidRead, true)]
    [InlineData(WorkshopRejection.Transport, true)]
    [InlineData(WorkshopRejection.Capacity, true)]
    [InlineData(WorkshopRejection.IdentityExhausted, false)]
    public void AStoppedSimulationNamesTheWayOutThatWorks(WorkshopRejection fault, bool reset)
    {
        var words = WorkshopRejectionWords.Stopped(fault);
        Assert.Equal(reset, words.Contains("Back to building", StringComparison.Ordinal));
        Assert.Equal(!reset, words.Contains("Reload", StringComparison.Ordinal));
        // Trying again and taking parts away are not possible until Reset.
        Assert.DoesNotContain("Try again", words, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("take some parts away", words, StringComparison.OrdinalIgnoreCase);
    }

    // Failure excluded: the answer to a late Cancel claims that the request was carried out, or asks for another try.
    [Theory]
    [InlineData(WorkshopCommandOutcome.Applied, WorkshopRejection.None, "Cancelled.")]
    [InlineData(WorkshopCommandOutcome.Rejected, WorkshopRejection.AlreadyCommitted, "Too late to cancel.")]
    [InlineData(WorkshopCommandOutcome.Rejected, WorkshopRejection.StaleGeneration, "Too late to cancel.")]
    [InlineData(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted, "This can no longer be cancelled. Wait for the answer, or reload the page.")]
    public void CancelSaysOnlyWhetherItCameInTime(WorkshopCommandOutcome outcome, WorkshopRejection reason, string words) =>
        Assert.Equal(words, WorkshopRejectionWords.OfCancel(new(outcome, reason)));

    public static TheoryData<PartId> Parts() => [.. TestBundle.Entries.Select(entry => new PartId(entry.Metadata.Id))];

    // Failure excluded: a delivered part whose button would read "PowerIn" or "interval_seconds", would not fit its row, or would
    // stand beside another button with the same name.
    [Theory]
    [MemberData(nameof(Parts))]
    public void EverySocketAndSettingOfADeliveredPartHasAPlainNameOfItsOwn(PartId part)
    {
        var entry = TestBundle.Entry(part);
        Assert.All(entry.Ports, port => Assert.NotEqual(port.Id.Value, port.Presentation.Label));
        Plain(entry.Ports.Select(port => port.Presentation.Label));
        Plain(entry.Metadata.Parameters.Select(parameter => parameter.Label));
    }

    private static void Plain(IEnumerable<string> names)
    {
        var all = names.ToArray();
        Assert.Equal(all.Length, all.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(all, name =>
        {
            Assert.InRange(name.Split(' ').Length, 1, 3);
            Assert.DoesNotContain(name.Split(' '), IsIdentifier);
        });
    }

    private static bool IsIdentifier(string word) => word.Contains('_', StringComparison.Ordinal) || word.Skip(1).Any(char.IsUpper);

    /// <summary>PLAY-WORDS, W2: everything that the page takes from data or says for the value of an enum. failure: a lesson speaks of nudging, a
    /// part is called "Receiver", or a refusal names a construction.</summary>
    [Fact]
    public void WhatIsWrittenInDataAndForEachReasonIsPlain()
    {
        PlainWords.AssertPlain(PuzzleCatalogue.Playable.Select(PuzzleCatalogue.Presentation).SelectMany(lesson => new[] { lesson.Title, lesson.Task, lesson.Hint }), "a lesson");
        PlainWords.AssertPlain(TestBundle.Entries.SelectMany(entry => entry.Ports.Select(port => port.Presentation.Label)
            .Concat(entry.Metadata.Parameters.Select(parameter => parameter.Label)).Append(entry.Metadata.DisplayName).Append(entry.Metadata.Description)), "a part");
        Assert.All(TestBundle.Entries, entry => Assert.EndsWith(".", entry.Metadata.Description, StringComparison.Ordinal));
        PlainWords.AssertPlain(Enum.GetValues<WorkshopRejection>().Where(reason => reason != WorkshopRejection.None).SelectMany(reason =>
        {
            var result = new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, reason);
            return new[] { WorkshopRejectionWords.Of(result), WorkshopRejectionWords.OfReset(result, WorkshopRejectionWords.NotKeptIn(default)), WorkshopRejectionWords.OfCancel(result), WorkshopRejectionWords.Stopped(reason) };
        }), "a refusal of the machine");
        PlainWords.AssertPlain(Enum.GetValues<PlacementRefusal>().Where(refusal => refusal != PlacementRefusal.None).Select(WorkshopBenchPlacement.RefusalMessage), "a refused place");
        PlainWords.AssertPlain(ConnectionAdmissionTests.Causes.Select(cause => ConnectionCauses.Text(cause.Data)), "a refused connection");
        PlainWords.AssertPlain(from there in ConnectionKinds.InToolOrder from tool in ConnectionKinds.InToolOrder where there != tool
            select ConnectionKinds.OtherKind(there, tool), "a connection of another kind");
    }

    /// <summary>P3. A name inside a sentence about a part is one that the player can find: a socket of this part, a part of the game, or Run.
    /// failure: a socket gets another name, and the words about its part still tell the player to give power to the old one.</summary>
    [Theory]
    [MemberData(nameof(Parts))]
    public void TheWordsAboutAPartUseNamesThatThePlayerFinds(PartId part)
    {
        var entry = TestBundle.Entry(part);
        Assert.Empty(StrangeNames(entry.Metadata.Description, entry.Ports.Select(port => port.Presentation.Label)));
    }

    /// <summary>Control: a socket that this part does not have, and a part that the game does not have.</summary>
    [Fact]
    public void AStrangeNameIsFoundInTheWordsAboutAPart() => Assert.Equal(["Trigger", "Anvil"],
        StrangeNames("Moves while Power in and Trigger have power. The next Battery lifts an Anvil. Send is a socket.", ["Power in", "Send"]));

    /// <summary>The words inside the sentences that begin with a capital letter and belong to none of these sockets, to no part and not to Run.</summary>
    private static string[] StrangeNames(string words, IEnumerable<string> sockets)
    {
        var known = sockets.Concat(TestBundle.Entries.Select(entry => entry.Metadata.DisplayName)).Append("Run").OrderByDescending(name => name.Length);
        var rest = known.Aggregate(words, (text, name) => Regex.Replace(text, $@"\b{Regex.Escape(name)}\b", "-"));
        return [.. Regex.Matches(rest, @"(?<!^|[.!?:] )\b\p{Lu}\w*").Select(match => match.Value)];
    }

    /// <summary>Control for W2: the sentences that the page had before. failure: the rule lets them come back.</summary>
    [Theory]
    [InlineData("Placement rejected: the part would reach outside the bench there.")]
    [InlineData("There is no room for this part here. Point at a free place, or move something out of the way.")]
    [InlineData("Fixed puzzle instances cannot be edited.")]
    [InlineData("This part has no editable parameters.")]
    [InlineData("Part identity is exhausted.")]
    [InlineData("Puzzle identities are exhausted.")]
    [InlineData("Select a movable part, choose a layer, then move it here.")]
    [InlineData("Select a movable part first.")]
    [InlineData("Choose a part to place, or select a movable part first.")]
    [InlineData("Paused. Step advances one tick; Resume continues from here.")]
    [InlineData("12.00 s elapsed. Press Back to building to change the machine.")]
    [InlineData("Cut queued. It takes effect on the next physical step.")]
    [InlineData("WAITING FOR WORKER")]
    [InlineData("Reliable response exceeded 50 ms; simulation stops if unresolved for 500 ms.")]
    [InlineData("CHECKING PLACEMENT")]
    [InlineData("OPERATION TIMED OUT")]
    [InlineData("SIMULATION STOPPED")]
    [InlineData("Construction saved in this browser.")]
    [InlineData("Load acknowledgement is incomplete; recover the session.")]
    [InlineData("The session cannot acknowledge another save.")]
    [InlineData("No construction has been saved in this browser.")]
    [InlineData("This save uses different simulation settings.")]
    [InlineData("Free Workshop keeps the capture region's settings unchanged.")]
    [InlineData("Receiver")]
    [InlineData("PowerIn")]
    [InlineData("interval_seconds")]
    public void AnOldSentenceIsFound(string words) => Assert.NotNull(PlainWords.Fault(words));

    /// <summary>The line at the foot of the page has room for so much. failure: the task of a lesson hangs below the window.</summary>
    [Fact]
    public void ATaskIsAtMostNinetyCharactersLong() =>
        Assert.All(PuzzleCatalogue.Playable.Select(PuzzleCatalogue.Presentation), lesson => Assert.InRange(lesson.Task.Length, 1, 90));
}
