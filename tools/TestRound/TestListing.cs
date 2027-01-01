using System.Text.Json;
using System.Text.Json.Serialization;

namespace CuriousContraptions.TestRound;

/// <summary>A test case as its program lists it. An ID is unique only inside its program.</summary>
internal readonly record struct CaseKey(string Program, string Id);

/// <summary>One discovered test case. A theory may be one case with many rows.</summary>
internal sealed record TestCase(CaseKey Key, string Class, string Method, string Name)
{
    public string FullMethod => $"{Class}.{Method}";
}

/// <summary>A test case in the JSON that a test program writes.</summary>
internal sealed record ListedTest(string ID, string Class, string Method, string DisplayName);

/// <summary>The reader of that JSON, written by the compiler. A missing or null field is refused.</summary>
[JsonSourceGenerationOptions(RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ListedTest[]))]
internal sealed partial class ListedTests : JsonSerializerContext;

/// <summary>What one test program says it holds.</summary>
internal sealed record TestListing(IReadOnlyList<TestCase> Cases, IReadOnlyList<RoundFault> Faults)
{
    /// <summary>Asks for the plain listing. Listing every theory row would run static fields before the test fixture exists.</summary>
    public static readonly IReadOnlyList<string> Arguments = ["-list", "full/json", "-noColor"];

    public static TestListing Read(string program, string text)
    {
        ListedTest[] listed;
        try { listed = JsonSerializer.Deserialize(text, ListedTests.Default.ListedTestArray) ?? []; }
        catch (JsonException error) { return new([], [new(FaultKind.ListingFailed, program, $"its list of tests cannot be read: {error.Message}")]); }
        if (listed.Length == 0) return new([], [new(FaultKind.NothingToRun, program, "it lists no tests")]);
        return new([.. listed.Select(test => new TestCase(new(program, test.ID), test.Class, test.Method, test.DisplayName))],
            [.. listed.GroupBy(test => test.ID, StringComparer.Ordinal).Where(group => group.Count() > 1)
                .Select(group => new RoundFault(FaultKind.ListedTwice, group.First().DisplayName, $"{group.Count()} listed tests share one ID"))]);
    }
}
