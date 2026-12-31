namespace CuriousContraptions.TestRound;

/// <summary>The methods (`Namespace.Class.Method`) of one test program that a round leaves out.</summary>
internal sealed record Deferral(string Program, IReadOnlyList<string> Methods)
{
    public bool Covers(TestCase test) => test.Key.Program == Program && Methods.Contains(test.FullMethod, StringComparer.Ordinal);

    /// <summary>Each deferred name must be one listed test. A name that is not listed would leave out nothing, or hide a renamed test; the
    /// name of two tests would leave out one that nobody deferred.</summary>
    public IEnumerable<RoundFault> Check(IReadOnlyList<TestCase> discovered) =>
        from method in Methods
        let listed = discovered.Count(test => test.Key.Program == Program && test.FullMethod == method)
        where listed != 1
        select listed == 0
            ? new RoundFault(FaultKind.DeferredNotFound, method, $"it is on the deferral list, but {Program} does not list it")
            : new RoundFault(FaultKind.DeferredTwice, method, $"it is one name on the deferral list, but {Program} lists {listed} tests of that name");
}

/// <summary>The cases a round must run, and the deferred ones it leaves out of the same classes.</summary>
internal sealed record CaseSelection(IReadOnlyList<TestCase> Asked, IReadOnlyList<TestCase> LeftOut)
{
    public static CaseSelection Of(IReadOnlyList<TestCase> discovered, IReadOnlyList<string> classes, Deferral deferral)
    {
        var chosen = Choose(discovered, classes).ToLookup(deferral.Covers);
        return new([.. chosen[false]], [.. chosen[true]]);
    }

    private static IEnumerable<TestCase> Choose(IReadOnlyList<TestCase> discovered, IReadOnlyList<string> classes)
    {
        if (classes.Count == 0) return discovered;
        // A nested class belongs to its outer class: naming only the outer one must not lose its tests without a word.
        var groups = discovered.ToLookup(test => (test.Key.Program, Class: test.Class.Split('+')[0]));
        var chosen = new HashSet<(string Program, string Class)>();
        foreach (var name in classes)
        {
            var matches = groups.Select(group => group.Key).Where(key => key.Class == name || key.Class.EndsWith($".{name}", StringComparison.Ordinal)).ToArray();
            if (matches.Length == 0) throw new RoundRefusedException(RefusalReason.UnknownClass, $"no given program has a test class {name}.");
            if (matches.Length > 1)
                throw new RoundRefusedException(RefusalReason.AmbiguousClass, $"{name} is {string.Join(" and ", matches.Select(match => $"{match.Class} in {match.Program}"))}.");
            if (!chosen.Add(matches[0])) throw new RoundRefusedException(RefusalReason.ClassNamedTwice, $"{matches[0].Class} is named twice.");
        }
        return chosen.SelectMany(key => groups[key]);
    }
}
