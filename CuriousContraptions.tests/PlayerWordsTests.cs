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
        foreach (var words in new[] { WorkshopRejectionWords.Of(new(WorkshopCommandOutcome.Rejected, reason)), WorkshopRejectionWords.Stopped(reason) })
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
        var words = WorkshopRejectionWords.OfReset(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Capacity));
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
}
