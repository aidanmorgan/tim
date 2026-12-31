using System.Reflection;
using System.Runtime.Loader;

namespace CuriousContraptions.TestRound;

/// <summary>The public test methods written in a built test assembly, read from their attributes without constructing one. xunit leaves a test out
/// of its listing and of its run, without a word, when the constructor of its attribute throws; so its listing alone cannot prove that
/// no test is missing.</summary>
internal static class WrittenTests
{
    private const string TestAttribute = "Xunit.v3.IFactAttribute";

    /// <summary>Finds the libraries of a test assembly beside it.</summary>
    private sealed class Beside(string folder) : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var path = Path.Combine(folder, $"{assemblyName.Name}.dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
    }

    /// <param name="program">The test program; its assembly lies beside it.</param>
    /// <param name="listed">The tests that the program itself lists.</param>
    public static IReadOnlyList<RoundFault> NotIn(IReadOnlyList<TestCase> listed, string program, string path)
    {
        var context = new Beside(Path.GetDirectoryName(path)!);
        try
        {
            var known = listed.Select(test => test.FullMethod).ToHashSet(StringComparer.Ordinal);
            return [.. context.LoadFromAssemblyPath($"{path}.dll").GetTypes().Where(type => !type.IsAbstract || type.IsSealed)
                .SelectMany(Methods).CountBy(method => method, StringComparer.Ordinal).Where(method => method.Value > 1 || !known.Contains(method.Key))
                .Select(method => method.Value > 1
                    ? new RoundFault(FaultKind.NamedTwice, method.Key, $"{method.Value} test methods in {program} have this name, so the listing cannot show that one is missing")
                    : new RoundFault(FaultKind.NotListed, method.Key, $"it is written as a test in {program}, but the program does not list it"))];
        }
        catch (Exception error) when (error is IOException or BadImageFormatException or TypeLoadException or ReflectionTypeLoadException)
        {
            return [new(FaultKind.ListingFailed, program, $"its assembly cannot be read: {error.Message}")];
        }
        finally { context.Unload(); }
    }

    private static IEnumerable<string> Methods(Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .Where(method => method.GetCustomAttributesData().Any(data => data.AttributeType.GetInterfaces().Any(contract => contract.FullName == TestAttribute)))
            .Select(method => $"{type.FullName}.{method.Name}");
}
