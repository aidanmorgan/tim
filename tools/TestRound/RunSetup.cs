using System.Collections;
using CuriousContraptions.E2eRunner;

namespace CuriousContraptions.TestRound;

/// <summary>What can change the built tests or their results without changing a tracked file. MSBuild reads every environment variable
/// as a property; these are the ones that the project files or the tests of this repository read.</summary>
internal enum OutsideSetting
{
    PlaytestDiagnostics = 1, CSharpStaticGate, DefineConstants, TwoDogAutoImport, WasmBuildOnlyAfterPublish,
    ArtifactsPath, BaseIntermediateOutputPath, IntermediateOutputPath, OutputPath, NuGetPackageRoot,
    NuGetPackages, CertificateBundle, ProcessorCount, CompilerLogs,
}

/// <summary>The programs and settings a run was made with. The configuration is not here, because the tool always builds Debug.</summary>
internal sealed record RunSetup(string DotNet, string Node, IReadOnlyDictionary<OutsideSetting, string> Settings)
{
    private static readonly Dictionary<string, OutsideSetting> Variables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PlaytestDiagnostics"] = OutsideSetting.PlaytestDiagnostics,
        ["CSharpStaticGate"] = OutsideSetting.CSharpStaticGate,
        ["DefineConstants"] = OutsideSetting.DefineConstants,
        ["TwoDogAutoImport"] = OutsideSetting.TwoDogAutoImport,
        ["WasmBuildOnlyAfterPublish"] = OutsideSetting.WasmBuildOnlyAfterPublish,
        ["ArtifactsPath"] = OutsideSetting.ArtifactsPath,
        ["BaseIntermediateOutputPath"] = OutsideSetting.BaseIntermediateOutputPath,
        ["IntermediateOutputPath"] = OutsideSetting.IntermediateOutputPath,
        ["OutputPath"] = OutsideSetting.OutputPath,
        ["NuGetPackageRoot"] = OutsideSetting.NuGetPackageRoot,
        ["NUGET_PACKAGES"] = OutsideSetting.NuGetPackages,
        ["CURIOUS_NATIVE_TEST_CA_BUNDLE"] = OutsideSetting.CertificateBundle,
        ["DOTNET_PROCESSOR_COUNT"] = OutsideSetting.ProcessorCount,
        ["CSHARP_STATIC_GATE_BINLOGS"] = OutsideSetting.CompilerLogs,
    };

    /// <summary>The setup of this process, for a project in this folder.</summary>
    public static async Task<RunSetup> ReadAsync(string folder) =>
        new(await VersionAsync(TestProcess.Dotnet, folder).ConfigureAwait(false), await VersionAsync("node", folder).ConfigureAwait(false),
            SettingsIn(Environment.GetEnvironmentVariables()));

    /// <summary>The settings among these environment variables. An empty variable is the same as none.</summary>
    public static IReadOnlyDictionary<OutsideSetting, string> SettingsIn(IDictionary variables)
    {
        var found = new Dictionary<OutsideSetting, string>();
        foreach (DictionaryEntry variable in variables)
            if (variable is { Key: string name, Value: string { Length: > 0 } value } && Variables.TryGetValue(name, out var setting)) found[setting] = value;
        return found;
    }

    /// <summary>What differs from the setup of an earlier run, by name.</summary>
    /// <param name="ownLogs">Either run is a full round. It makes its compiler logs itself from its own commit, in a new folder each time,
    /// so the commit already says what is in them.</param>
    public IEnumerable<string> Differences(RunSetup earlier, bool ownLogs)
    {
        if (DotNet != earlier.DotNet) yield return $".NET SDK ({earlier.DotNet})";
        if (Node != earlier.Node) yield return $"Node ({earlier.Node})";
        foreach (var (name, setting) in Variables)
            if (!(ownLogs && setting == OutsideSetting.CompilerLogs) && Settings.GetValueOrDefault(setting) != earlier.Settings.GetValueOrDefault(setting))
                yield return name;
    }

    private static async Task<string> VersionAsync(string program, string folder)
    {
        var result = await Processes.RunAsync(program, ["--version"], folder).ConfigureAwait(false);
        return result.ExitCode == 0 ? result.Output.Trim()
            : throw new RunnerException(RunnerError.ToolchainMissing, $"{program} --version ended with code {result.ExitCode}: {result.Error.Trim()}");
    }
}
