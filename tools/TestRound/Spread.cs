namespace CuriousContraptions.TestRound;

/// <summary>One start of one test program: the method filters it is given and the cases they must run.</summary>
internal sealed record Invocation(string Program, IReadOnlyList<string> Filters, IReadOnlyList<TestCase> Cases);

/// <summary>Divides the cases over a number of slots. A slot runs its invocations one after another, so no more test programs run at
/// once than there are slots.</summary>
internal static class Spread
{
    private sealed record Piece(string Program, string Filter, double Seconds, IReadOnlyList<TestCase> Cases);

    private sealed class Slot
    {
        public double Seconds { get; private set; }
        public List<Piece> Pieces { get; } = [];

        public void Add(Piece piece)
        {
            Pieces.Add(piece);
            Seconds += piece.Seconds;
        }
    }

    /// <summary>Heaviest piece first, each to the slot with the least work so far.</summary>
    public static IReadOnlyList<IReadOnlyList<Invocation>> Over(int processes, CaseSelection selection, IReadOnlyDictionary<string, double> times)
    {
        var slots = Enumerable.Range(0, processes).Select(_ => new Slot()).ToArray();
        foreach (var piece in Pieces(processes, selection, times).OrderByDescending(piece => piece.Seconds).ThenBy(piece => piece.Filter, StringComparer.Ordinal))
            slots.MinBy(slot => slot.Seconds)!.Add(piece);
        return [.. slots.Where(slot => slot.Pieces.Count > 0).Select(Invocations)];
    }

    private static IReadOnlyList<Invocation> Invocations(Slot slot) =>
        [.. slot.Pieces.GroupBy(piece => piece.Program, StringComparer.Ordinal).Select(group =>
            new Invocation(group.Key, [.. group.Select(piece => piece.Filter)], [.. group.SelectMany(piece => piece.Cases)]))];

    /// <summary>One piece per class. A class is split into its methods when it is heavier than half of one slot's share, or when it holds
    /// a test that is left out: such a test is never asked for by name.</summary>
    private static IEnumerable<Piece> Pieces(int processes, CaseSelection selection, IReadOnlyDictionary<string, double> times)
    {
        var known = selection.Asked.Where(test => times.ContainsKey(test.FullMethod)).ToArray();
        var usual = known.Length == 0 ? 1 : known.Select(test => test.FullMethod).Distinct().Sum(method => times[method]) / known.Length;
        var methods = selection.Asked.GroupBy(test => (test.Key.Program, test.Class, test.FullMethod)).Select(group => (group.Key.Class,
            Piece: new Piece(group.Key.Program, group.Key.FullMethod, times.TryGetValue(group.Key.FullMethod, out var seconds) ? seconds : usual * group.Count(), [.. group]))).ToArray();
        var half = methods.Sum(method => method.Piece.Seconds) / processes / 2;
        var incomplete = selection.LeftOut.Select(test => (test.Key.Program, test.Class)).ToHashSet();
        foreach (var group in methods.GroupBy(method => (method.Piece.Program, method.Class), method => method.Piece))
        {
            var total = group.Sum(piece => piece.Seconds);
            if (total <= half && !incomplete.Contains(group.Key))
                yield return new Piece(group.Key.Program, $"{group.Key.Class}.*", total, [.. group.SelectMany(piece => piece.Cases)]);
            else
                foreach (var piece in group) yield return piece;
        }
    }
}
