using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace CuriousContraptions.Tests;

/// <summary>Runs source generators and analyzers on a compile that a build recorded, with the inputs that its compiler received.</summary>
internal static class ReplayedAnalysis
{
    private static readonly AnalyzerLoader Loader = new();

    public static AnalyzerFileReference Analyzer(string path) => new(path, Loader);

    /// <summary>The replayed compile with its source generators run, as the compiler ran them: the generators from the
    /// command line's analyzer references, its parse options, analyzer configuration files and additional files.</summary>
    public static CSharpCompilation WithGenerators(CSharpStaticGateTests.MatchingCompile compile)
    {
        var generators = compile.Arguments.AnalyzerReferences.Select(reference => Analyzer(compile.Resolve(reference.FilePath)))
            .SelectMany(reference => reference.GetGenerators(LanguageNames.CSharp)).ToArray();
        var additional = compile.Arguments.AdditionalFiles.Select(file => compile.Resolve(file.Path))
            .Select(path => (AdditionalText)new AdditionalFile(path, File.ReadAllText(path))).ToImmutableArray();
        var driver = CSharpGeneratorDriver.Create(generators, additional, compile.Arguments.ParseOptions, Options(compile));
        driver.RunGeneratorsAndUpdateCompilation(compile.Compilation, out var output, out _);
        return (CSharpCompilation)output;
    }

    /// <summary>The analyzer configuration files of the compile.</summary>
    public static AnalyzerConfigOptionsProvider Options(CSharpStaticGateTests.MatchingCompile compile) =>
        new ConfigOptionsProvider(AnalyzerConfigSet.Create(compile.Arguments.AnalyzerConfigPaths.Select(compile.Resolve)
            .Select(path => AnalyzerConfig.Parse(SourceText.From(File.ReadAllText(path)), path)).ToList()));

    internal sealed class AdditionalFile(string path, string text) : AdditionalText
    {
        public override string Path { get; } = path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    private sealed class ConfigOptionsProvider(AnalyzerConfigSet set) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new ConfigOptions(set.GlobalConfigOptions.AnalyzerOptions);
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => For(tree.FilePath);
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => For(textFile.Path);

        private ConfigOptions For(string path) =>
            new(set.GlobalConfigOptions.AnalyzerOptions.SetItems(set.GetOptionsForSourcePath(path).AnalyzerOptions));
    }

    private sealed class ConfigOptions(ImmutableDictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
        public override IEnumerable<string> Keys => values.Keys;
    }

    /// <summary>Loads each analyzer assembly once from its path into one context of its own; Roslyn and the framework resolve to the
    /// ones this test already runs. The compiles that are scored at the same time share it.</summary>
    private sealed class AnalyzerLoader() : AssemblyLoadContext("analyzers of the replayed compiles"), IAnalyzerAssemblyLoader
    {
        private readonly Dictionary<string, string> _dependencies = new(StringComparer.Ordinal);
        private readonly Lock _gate = new();

        public void AddDependencyLocation(string fullPath)
        {
            lock (_gate) _dependencies[Path.GetFileNameWithoutExtension(fullPath)] = fullPath;
        }

        public Assembly LoadFromPath(string fullPath)
        {
            lock (_gate) return Assemblies.FirstOrDefault(assembly => assembly.Location == fullPath) ?? LoadFromAssemblyPath(fullPath);
        }

        protected override Assembly? Load(AssemblyName assemblyName) => DependencyPath(assemblyName.Name) is { } path ? LoadFromPath(path) : null;

        private string? DependencyPath(string? name)
        {
            if (name is null || name.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal)) return null;
            lock (_gate) return _dependencies.GetValueOrDefault(name);
        }
    }
}
