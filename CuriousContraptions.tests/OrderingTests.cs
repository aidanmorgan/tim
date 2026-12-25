using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>The tick's own sort and search answer as the library's do (ENGINE-SPEED-1), so the simulation's order of pairs, rows and
/// fronts is the one it had.</summary>
public sealed class OrderingTests
{
    private readonly record struct Card(int Rank, int Dealt);
    private readonly struct ByRank : IComparer<Card>
    {
        public int Compare(Card x, Card y) => x.Rank.CompareTo(y.Rank);
    }

    /// <summary>None, one, two, all equal, sorted, reversed, and random with few and with many different values, at lengths around the
    /// powers of two where the merged runs change.</summary>
    private static IEnumerable<int[]> Inputs()
    {
        yield return [];
        yield return [7];
        yield return [2, 1];
        yield return [int.MaxValue, int.MinValue, 0, -1];
        var random = new Random(1);
        foreach (var length in new[] { 3, 4, 5, 15, 16, 17, 31, 33, 100, 1000 })
        {
            yield return [.. Enumerable.Repeat(3, length)];
            yield return [.. Enumerable.Range(0, length)];
            yield return [.. Enumerable.Range(0, length).Reverse()];
            foreach (var values in new[] { 2, 10, int.MaxValue })
                yield return [.. Enumerable.Range(0, length).Select(_ => random.Next(values))];
        }
    }

    [Fact]
    public void TheSortOrdersAsTheLibraryDoesAndKeepsEqualItemsInTheirOrder()
    {
        // One spare for every length, as the tick keeps it: longer than some inputs and too short for others.
        int[] spare = [];
        Card[] cardSpare = [];
        foreach (var input in Inputs())
        {
            var numbers = input.ToArray();
            Ordering.Sort(numbers, ref spare, default(Ascending));
            Assert.Equal(input.Order(), numbers);

            var cards = input.Select((rank, dealt) => new Card(rank, dealt)).ToArray();
            var expected = cards.OrderBy(card => card.Rank).ToArray(); // the library's stable sort
            Ordering.Sort(cards, ref cardSpare, default(ByRank));
            Assert.Equal(expected, cards);
        }
    }

    [Fact]
    public void ASortOfPartOfAListLeavesTheRest()
    {
        int[] items = [9, 3, 2, 1, 0], spare = [];
        Ordering.Sort(items.AsSpan(1, 3), ref spare, default(Ascending));
        Assert.Equal([9, 1, 2, 3, 0], items);
    }

    [Fact]
    public void TheSearchFindsWhatTheLibraryFinds()
    {
        var random = new Random(2);
        foreach (var length in new[] { 0, 1, 2, 3, 16, 17, 200 })
        {
            var present = Enumerable.Range(0, length).Select(_ => (uint)random.Next(0, 4 * length)).Distinct().Order().ToArray();
            foreach (var value in Enumerable.Range(0, 4 * length + 2).Select(value => (uint)value).Append(uint.MaxValue))
                Assert.Equal(Array.IndexOf(present, value), Ordering.Search(present, value));
        }
        Assert.Equal(1, Ordering.Search([0, uint.MaxValue], uint.MaxValue));
    }
}
