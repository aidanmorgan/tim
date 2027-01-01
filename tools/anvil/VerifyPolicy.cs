#:property TargetFramework=net10.0
#:property Nullable=enable
#:property TreatWarningsAsErrors=true
using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Text.Json.Nodes;

if (args.Length > 0)
{
    if (args[0] == "--bmad-check") return await CustomizationCheck.RunAsync(args[1..]);
    if (args[0] == "--maintainability") return await MaintainabilityGate.RunAsync(args[1..]);
    if (args[0] == "--write-complexity-list") return await MaintainabilityGate.WriteListAsync(args[1..]);
    if (args[0] == "--coupling") return await CouplingGate.RunAsync(args[1..]);
    await Console.Error.WriteLineAsync("Unknown operation; use no arguments, --bmad-check, --maintainability, --write-complexity-list or --coupling.");
    return 1;
}

var sourceRoot = Directory.GetCurrentDirectory();
var temporary = Directory.CreateTempSubdirectory("anvil-policy-verification-");
// The tool runs from outside the repository it checks, as the real hook runs it from its snapshot: inside, its own
// source would be a new unstaged C# file, which the staged-source rule refuses.
var toolDirectory = Directory.CreateTempSubdirectory("anvil-policy-tool-");
bool cleaned;
try
{
    var root = temporary.FullName;
    var tool = Path.Combine(toolDirectory.FullName, "CheckStagedTests.cs");
    File.Copy(Path.Combine(sourceRoot, "tools/anvil/CheckStagedTests.cs"), tool);
    Directory.CreateDirectory(Path.Combine(root, "tools/anvil"));
    File.Copy(Path.Combine(sourceRoot, "tools/anvil/no-skipped-tests.json"), Path.Combine(root, "tools/anvil/no-skipped-tests.json"));
    Directory.CreateDirectory(Path.Combine(root, ".git-hooks"));
    // This isolated hook proves staged-test policy and Git blocking, not the full production build hook.
    await File.WriteAllTextAsync(Path.Combine(root, ".git-hooks/pre-commit"),
        $"#!/bin/sh\nset -eu\nexec dotnet run --file {Harness.ShellQuote(tool)}\n");
    await Harness.ExecuteAsync(root, "chmod", ["+x", ".git-hooks/pre-commit"]);
    await Harness.ExecuteAsync(root, "git", ["init", "-q"]);
    // Local ignore rules for the staged-source cases: one ignored directory and one file ignored by name.
    Directory.CreateDirectory(Path.Combine(root, ".git/info"));
    await File.WriteAllTextAsync(Path.Combine(root, ".git/info/exclude"), "ignored-dir/\nIgnoredByName.cs\n*.log\nScratch*.cs\n");
    await Harness.ExecuteAsync(root, "git", ["config", "user.name", "Policy verification"]);
    await Harness.ExecuteAsync(root, "git", ["config", "user.email", "policy@example.invalid"]);
    await Harness.ExecuteAsync(root, "git", ["config", "core.hooksPath", ".git-hooks"]);
    // Git reads the user's default ignore and attributes files whatever GIT_CONFIG_GLOBAL names, so this repository
    // names none.
    await Harness.ExecuteAsync(root, "git", ["config", "core.excludesFile", "/dev/null"]);
    await Harness.ExecuteAsync(root, "git", ["config", "core.attributesFile", "/dev/null"]);
    await ChildIsolation.VerifyAsync(root);
    var cases = Fixtures.Load(sourceRoot);
    await Fixtures.VerifyAsync(root, cases);
    // The staged-source rule against real git, and the skip scan of an upper-case extension.
    await StagedSourceHarness.VerifyAsync(root,
        cases.First(test => test.Expected == Outcome.Block && test.Source == Source.CSharp).Content);
    await Harness.EmptyRepositoryAsync(root);
    await File.WriteAllTextAsync(Path.Combine(root, "SampleTests.cs"), cases.First(test => test.Expected == Outcome.Block).Content);
    await Harness.ExecuteAsync(root, "git", ["add", "SampleTests.cs"]);
    var commit = await Harness.ExecuteAsync(root, "git", ["commit", "-m", "Must be blocked"], requireSuccess: false);
    if (commit.ExitCode == 0 || !commit.Output.Contains("TEST-001", StringComparison.Ordinal))
        throw new InvalidOperationException("Git commit was not rejected by TEST-001.");
    Harness.Pass("real git commit rejected");
    await StagedSourceHarness.RealCommitRefusalAsync(root);
    await Harness.VerifyCleanupFailureAsync();
}
finally
{
    cleaned = Harness.RemoveAll(temporary, toolDirectory);
}
// The total counts the checks that printed a PASS line, and is printed only once every directory was removed.
if (!cleaned) return 1;
Console.WriteLine($"Policy fixtures: Passed: {Harness.Passed}, Failed: 0, Skipped: 0. Isolated staged-test hook only; full production hook unqualified.");
return 0;

internal enum Source { CSharp, TypeScript, JavaScript, JavaScriptModule, JavaScriptCommon, JavaScriptReact, TypeScriptReact }
internal enum Outcome { Allow, Block }
internal sealed record Case(string Label, Source Source, string Content, Outcome Expected);
internal sealed record Result(int ExitCode, string Output);

/// <summary>The skip rule's serialized fixtures (fixtures.json): unknown enum names and numbers are rejected, each
/// fixture is staged and checked through the isolated hook, and an empty index is checked last.</summary>
internal static class Fixtures
{
    public static Case[] Load(string sourceRoot)
    {
        var options = new System.Text.Json.JsonSerializerOptions
        {
            RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        };
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter<Source>(allowIntegerValues: false));
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter<Outcome>(allowIntegerValues: false));
        var fixtureContext = new FixtureContext(options);
        var cases = System.Text.Json.JsonSerializer.Deserialize<Case[]>(
            File.ReadAllText(Path.Combine(sourceRoot, "tools/anvil/fixtures.json")), fixtureContext.CaseArray)
            ?? throw new InvalidOperationException("Missing policy fixtures.");
        foreach (var invalid in new[]
        {
            """[{"Label":"invalid","Source":"Unsupported","Content":"","Expected":"Allow"}]""",
            """[{"Label":"invalid","Source":0,"Content":"","Expected":"Allow"}]""",
            """[{"Label":"invalid","Source":"CSharp","Content":"","Expected":"Unsupported"}]""",
            """[{"Label":"invalid","Source":"CSharp","Content":"","Expected":0}]"""
        })
        {
            try
            {
                System.Text.Json.JsonSerializer.Deserialize(invalid, fixtureContext.CaseArray);
                throw new InvalidOperationException("Unsupported fixture enum was accepted.");
            }
            catch (System.Text.Json.JsonException) { Harness.Pass("unsupported fixture enum rejected"); }
        }
        return cases;
    }

    public static async Task VerifyAsync(string root, Case[] cases)
    {
        foreach (var test in cases)
        {
            await Harness.EmptyRepositoryAsync(root);
            var path = PathOf(test.Source);
            await File.WriteAllTextAsync(Path.Combine(root, path), test.Content);
            await Harness.ExecuteAsync(root, "git", ["add", "--", path]);
            // Check staged bytes, even when the worktree looks clean.
            await File.WriteAllTextAsync(Path.Combine(root, path), "// unstaged clean control");
            var result = await Harness.ExecuteAsync(root, Harness.Shell, [Harness.Hook], requireSuccess: false);
            if (!Holds(test, path, result))
                throw new InvalidOperationException($"FAIL {test.Label}: {result.ExitCode}\n{result.Output}");
            Harness.Pass(test.Label);
        }
        // An empty index passes after the rule's self-check, with nothing scanned.
        await Harness.EmptyRepositoryAsync(root);
        var empty = await Harness.ExecuteAsync(root, Harness.Shell, [Harness.Hook]);
        if (!empty.Output.Contains("the staged-source rule held its", StringComparison.Ordinal) ||
            empty.Output.Contains("Anvil snapshot", StringComparison.Ordinal))
            throw new InvalidOperationException($"FAIL empty index:\n{empty.Output}");
        Harness.Pass("empty index");
    }

    // A block names the skip rule. A pass shows that the staged path was scanned: its snapshot line and the scanner's
    // JSON report.
    private static bool Holds(Case test, string path, Result result) => test.Expected == Outcome.Block
        ? result.ExitCode != 0 && result.Output.Contains("TEST-001", StringComparison.Ordinal)
        : result.ExitCode == 0 && result.Output.Contains($"Anvil snapshot 0.ts: {path}", StringComparison.Ordinal) &&
          result.Output.Contains("\"summary\"", StringComparison.Ordinal);

    private static string PathOf(Source source) => source switch
    {
        Source.CSharp => "SampleTests.cs",
        Source.TypeScript => "sample.spec.ts",
        Source.JavaScript => "sample.spec.js",
        Source.JavaScriptModule => "sample.spec.mjs",
        Source.JavaScriptCommon => "sample.spec.cjs",
        Source.JavaScriptReact => "sample.spec.jsx",
        Source.TypeScriptReact => "sample.spec.tsx",
        _ => throw new InvalidOperationException("Unsupported fixture source."),
    };
}

/// <summary>No harness child sees the caller's git variables or the user's, XDG or system git configuration. Each
/// seed is set in this process's own environment; a child's git still reads only the disposable repository's
/// configuration, ignores no file by the seeded rules and gives it no seeded attribute.</summary>
internal static class ChildIsolation
{
    private const string Label = "an inherited git variable or configuration does not reach a child";
    private const string Leaked = "Leaked.cs";

    private sealed record Seeds(string GlobalFile, string IgnoreFile, string AttributesFile, IReadOnlyDictionary<string, string> Variables);

    public static async Task VerifyAsync(string root)
    {
        await Harness.EmptyRepositoryAsync(root);
        await File.WriteAllTextAsync(Path.Combine(root, Leaked), "// untracked");
        var directory = Directory.CreateTempSubdirectory("anvil-policy-seeds-");
        // A failed cleanup is reported and fails the run without replacing the check's own failure.
        try
        {
            var seeds = await SeedAsync(directory.FullName);
            await ControlsAsync(root, seeds);
            await SystemConfigurationAsync(root, seeds);
            await WithInheritedAsync(seeds.Variables, () => IsolatedAsync(root));
        }
        catch
        {
            Harness.RemoveAll(directory);
            throw;
        }
        Require(Harness.RemoveAll(directory), $"its seed directory {directory.FullName} could not be removed");
        Harness.Pass(Label);
    }

    // Every seed sets core.hooksPath to /nonexistent; GIT_DIR names a decoy repository whose configuration does.
    private static async Task<Seeds> SeedAsync(string directory)
    {
        const string hooksPath = "[core]\n\thooksPath = /nonexistent\n";
        var decoy = Directory.CreateDirectory(Path.Combine(directory, "decoy")).FullName;
        await Harness.ExecuteAsync(decoy, "git", ["init", "-q"]);
        await Harness.ExecuteAsync(decoy, "git", ["config", "core.hooksPath", "/nonexistent"]);
        var global = Path.Combine(directory, "global.config");
        await File.WriteAllTextAsync(global, hooksPath);
        var xdg = Directory.CreateDirectory(Path.Combine(directory, "xdg", "git")).FullName;
        await File.WriteAllTextAsync(Path.Combine(xdg, "config"), hooksPath);
        await File.WriteAllTextAsync(Path.Combine(xdg, "ignore"), Leaked + "\n");
        await File.WriteAllTextAsync(Path.Combine(xdg, "attributes"), Leaked + " foo=bar\n");
        return new(global, Path.Combine(xdg, "ignore"), Path.Combine(xdg, "attributes"), new Dictionary<string, string>
        {
            ["GIT_DIR"] = Path.Combine(decoy, ".git"),
            ["GIT_CONFIG_PARAMETERS"] = "'core.hooksPath'='/nonexistent'",
            ["GIT_CONFIG_COUNT"] = "1",
            ["GIT_CONFIG_KEY_0"] = "core.hooksPath",
            ["GIT_CONFIG_VALUE_0"] = "/nonexistent",
            ["GIT_CONFIG_GLOBAL"] = global,
            ["XDG_CONFIG_HOME"] = Path.Combine(directory, "xdg"),
        });
    }

    // Each control passes one seed through the child's own environment, so the check can fail.
    private static async Task ControlsAsync(string root, Seeds seeds)
    {
        var global = await HooksPathAsync(root, new Dictionary<string, string> { ["GIT_CONFIG_GLOBAL"] = seeds.GlobalFile });
        Require(global.Contains("/nonexistent", StringComparison.Ordinal), $"control: a global file passed to the child gave [{global}]");
        var untracked = await UntrackedAsync(root, Override("core.excludesFile", seeds.IgnoreFile));
        Require(!Lines(untracked).Contains(Leaked, StringComparer.Ordinal), $"control: the seeded ignore file passed to the child gave [{untracked}]");
        var attributes = await AttributesAsync(root, Override("core.attributesFile", seeds.AttributesFile));
        Require(attributes == "Leaked.cs: foo: bar", $"control: the seeded attributes file passed to the child gave [{attributes}]");
    }

    // A system file passed to the child is not read, because every child runs with the system configuration off; the
    // seeded file (it sets core.hooksPath to /nonexistent) serves as that system file. Control: the same file with
    // GIT_CONFIG_NOSYSTEM=0 is read, so the check can fail.
    private static async Task SystemConfigurationAsync(string root, Seeds seeds)
    {
        var system = new Dictionary<string, string> { ["GIT_CONFIG_SYSTEM"] = seeds.GlobalFile };
        var isolated = await HooksPathAsync(root, system);
        Require(isolated == "file:.git/config\t.git-hooks", $"a system file passed to the child gave [{isolated}]");
        system["GIT_CONFIG_NOSYSTEM"] = "0";
        var control = await HooksPathAsync(root, system);
        Require(control.Contains("/nonexistent", StringComparison.Ordinal),
            $"control: a system file passed to the child with GIT_CONFIG_NOSYSTEM=0 gave [{control}]");
    }

    private static async Task IsolatedAsync(string root)
    {
        var hooksPath = await HooksPathAsync(root, null);
        Require(hooksPath == "file:.git/config\t.git-hooks", $"core.hooksPath is [{hooksPath}]");
        var untracked = await UntrackedAsync(root, null);
        Require(Lines(untracked).Contains(Leaked, StringComparer.Ordinal), $"the untracked files are [{untracked}]");
        var attributes = await AttributesAsync(root, null);
        Require(attributes.Length == 0, $"the attributes of {Leaked} are [{attributes}]");
    }

    private static Dictionary<string, string> Override(string key, string value) => new()
    {
        ["GIT_CONFIG_COUNT"] = "1", ["GIT_CONFIG_KEY_0"] = key, ["GIT_CONFIG_VALUE_0"] = value,
    };

    private static Task<string> HooksPathAsync(string root, IReadOnlyDictionary<string, string>? environment) =>
        GitAsync(root, environment, ["config", "--show-origin", "--get-all", "core.hooksPath"]);

    private static Task<string> UntrackedAsync(string root, IReadOnlyDictionary<string, string>? environment) =>
        GitAsync(root, environment, ["ls-files", "--others", "--exclude-standard"]);

    private static Task<string> AttributesAsync(string root, IReadOnlyDictionary<string, string>? environment) =>
        GitAsync(root, environment, ["check-attr", "-a", Leaked]);

    // Git's whole output, so that a leaked repository or configuration shows in the failure.
    private static async Task<string> GitAsync(string root, IReadOnlyDictionary<string, string>? environment, string[] arguments) =>
        (await Harness.ExecuteAsync(root, "git", arguments, requireSuccess: false, environment)).Output.TrimEnd('\n');

    private static string[] Lines(string output) => output.Split('\n');

    // Sets each variable in this process's own environment for the action, then restores the earlier values.
    private static async Task WithInheritedAsync(IReadOnlyDictionary<string, string> variables, Func<Task> action)
    {
        var earlier = variables.Keys.ToDictionary(name => name, name => Environment.GetEnvironmentVariable(name));
        try
        {
            foreach (var (name, value) in variables) Environment.SetEnvironmentVariable(name, value);
            await action();
        }
        finally
        {
            foreach (var (name, value) in earlier) Environment.SetEnvironmentVariable(name, value);
        }
    }

    private static void Require(bool holds, string detail)
    {
        if (!holds) throw new InvalidOperationException($"FAIL {Label}: {detail}");
    }
}

/// <summary>What the no-argument verification harness shares: its process runner, its per-case reset, its pass count
/// and its cleanup.</summary>
internal static class Harness
{
    /// <summary>Every hook invocation runs the hook with this shell, so no child needs a shell on its PATH.</summary>
    public const string Shell = "/bin/sh";
    public const string Hook = ".git-hooks/pre-commit";

    /// <summary>The number of checks that have printed their PASS line.</summary>
    public static int Passed { get; private set; }

    /// <summary>Prints one check's PASS line and counts it; a check passes once, together with its controls.</summary>
    public static void Pass(string label)
    {
        Console.WriteLine($"PASS {label}");
        Passed++;
    }

    /// <summary>Runs a command in a directory. No child inherits a git variable (any GIT_* name) or the system, user
    /// or XDG git configuration, and git's messages are in the C locale; environment then adds or replaces
    /// variables.</summary>
    public static async Task<Result> ExecuteAsync(string root, string executable, string[] arguments, bool requireSuccess = true,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = root, RedirectStandardOutput = true,
            RedirectStandardError = true, UseShellExecute = false
        };
        foreach (var inherited in start.Environment.Keys.Where(name => name.StartsWith("GIT_", StringComparison.Ordinal)).ToList())
            start.Environment.Remove(inherited);
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_CONFIG_GLOBAL"] = "/dev/null";
        start.Environment["LC_ALL"] = "C";
        if (environment is not null)
            foreach (var (name, value) in environment) start.Environment[name] = value;
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start verification command.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var result = new Result(process.ExitCode, await output + await error);
        if (requireSuccess && result.ExitCode != 0) throw new InvalidOperationException(result.Output);
        return result;
    }

    /// <summary>Each case starts with an empty index and an empty working tree apart from the harness's own files, so
    /// the only sources on disk are the ones that case places.</summary>
    public static async Task EmptyRepositoryAsync(string root)
    {
        // A branch that is never created: no case inherits a commit from the one before it.
        await ExecuteAsync(root, "git", ["symbolic-ref", "HEAD", "refs/heads/unborn"]);
        // A case may have left an unreadable index behind.
        File.Delete(Path.Combine(root, ".git/index"));
        await ExecuteAsync(root, "git", ["read-tree", "--empty"]);
        string[] kept = [".git", ".git-hooks", "tools"];
        foreach (var entry in new DirectoryInfo(root).EnumerateFileSystemInfos().Where(entry => !kept.Contains(entry.Name, StringComparer.Ordinal)))
        {
            if (entry is DirectoryInfo directory) directory.Delete(true);
            else entry.Delete();
        }
    }

    /// <summary>A temporary path may contain a single quote; close the quoted string around each one.</summary>
    public static string ShellQuote(string value) => "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    /// <summary>Attempts to remove every directory and returns whether all were removed. A cleanup failure is reported
    /// and fails the run, but it neither replaces the failure that came first nor stops another directory being
    /// removed.</summary>
    public static bool RemoveAll(params DirectoryInfo[] directories) =>
        directories.Select(Remove).ToArray().All(removed => removed);

    /// <summary>A directory the harness cannot delete is reported and fails the cleanup, and the other directory is
    /// still removed. Both are fresh temporary directories outside the disposable repository.</summary>
    public static async Task VerifyCleanupFailureAsync()
    {
        const string label = "a directory the harness cannot delete is reported and fails the run";
        DirectoryInfo? undeletable = null, deletable = null;
        // Set when removal is first attempted. From then on a directory still present had a failed removal and is
        // never removed again; before it, each directory made so far is removed once in the finally.
        var attempted = false;
        try
        {
            undeletable = Directory.CreateTempSubdirectory("anvil-policy-undeletable-");
            deletable = Directory.CreateTempSubdirectory("anvil-policy-deletable-");
            var locked = Directory.CreateDirectory(Path.Combine(undeletable.FullName, "locked")).FullName;
            await File.WriteAllTextAsync(Path.Combine(locked, "kept.txt"), "kept");
            await using var report = new StringWriter();
            var standardError = Console.Error;
            bool removed;
            try
            {
                await ExecuteAsync(undeletable.FullName, "chmod", ["0500", locked]);
                Console.SetError(report);
                attempted = true;
                removed = RemoveAll(undeletable, deletable);
            }
            finally
            {
                Console.SetError(standardError);
                await RestoreModeAsync(locked);
            }
            if (removed || !Directory.Exists(undeletable.FullName) || Directory.Exists(deletable.FullName) ||
                !report.ToString().Contains($"Cleanup failed for {undeletable.FullName}", StringComparison.Ordinal))
                throw new InvalidOperationException($"FAIL {label}: removed {removed}\n{report}");
            // Control: with its mode restored, the same directory is removed.
            if (!RemoveAll(undeletable))
                throw new InvalidOperationException($"FAIL {label}: {undeletable.FullName} was not removed after its mode was restored.");
        }
        finally
        {
            if (!attempted) RemoveAll([.. new[] { undeletable, deletable }.OfType<DirectoryInfo>()]);
        }
        Pass(label);
    }

    // Never throws, so it cannot replace the check's own failure. Where the mode is not honoured (as root, or on a file
    // system that ignores it) the directory is already gone and there is nothing to restore. A failed restore is
    // reported; the control's removal then fails the check. Runs from the temporary directory, which always exists.
    private static async Task RestoreModeAsync(string locked)
    {
        if (!Directory.Exists(locked)) return;
        try
        {
            await ExecuteAsync(Path.GetTempPath(), "chmod", ["0700", locked]);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            await Console.Error.WriteLineAsync($"Mode restore failed for {locked}: {error.Message}");
        }
    }

    private static bool Remove(DirectoryInfo directory)
    {
        try
        {
            directory.Delete(true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Cleanup failed for {directory.FullName}: {error}");
            return false;
        }
    }
}

/// <summary>How a staged-source case puts one file into the disposable repository.</summary>
internal enum Placement { Staged, IntentToAdd, OnDisk, DeletedFromHead, RenamedFromHead, TypeChangedFromHead }

/// <summary>The staged-source rule of CheckStagedTests.cs against real git, through the isolated hook. The disposable
/// repository ignores the directory ignored-dir/, the file name IgnoredByName.cs and the patterns *.log and Scratch*.cs.</summary>
internal static class StagedSourceHarness
{
    /// <summary>From: the subdirectory of the disposable repository the hook runs from (its top level when omitted).</summary>
    private sealed record RealCase(string Label, (string Path, Placement Placement)[] Files, string[] Refused,
        string[]? FailureSays = null, string? From = null);

    private const string Kept = "Kept.cs";

    private static readonly RealCase[] Cases =
    [
        new("an untracked C# file beside a staged source is refused",
            [(Kept, Placement.Staged), ("NewTests.cs", Placement.OnDisk)], ["NewTests.cs"]),
        new("a git add -N C# file beside a staged source is refused",
            [(Kept, Placement.Staged), ("NewTests.cs", Placement.IntentToAdd)], ["NewTests.cs"]),
        new("a git add -N C# file is refused when nothing is staged",
            [("NewTests.cs", Placement.IntentToAdd)], ["NewTests.cs"]),
        new("a new C# file in a nested directory is refused",
            [(Kept, Placement.Staged), ("nested/deep/NewTests.cs", Placement.OnDisk)], ["nested/deep/NewTests.cs"]),
        new("a new C# file with an upper-case extension is refused",
            [(Kept, Placement.Staged), ("UPPERCASE.CS", Placement.OnDisk)], ["UPPERCASE.CS"]),
        new("a C# file ignored by name is refused",
            [(Kept, Placement.Staged), ("IgnoredByName.cs", Placement.OnDisk)], ["IgnoredByName.cs"]),
        new("a C# file under an ignored directory passes",
            [(Kept, Placement.Staged), ("ignored-dir/Build.cs", Placement.OnDisk)], []),
        new("a staged new C# file beside other staged source passes",
            [(Kept, Placement.Staged), ("NewTests.cs", Placement.Staged)], []),
        new("a staged C# file with a non-ASCII name passes",
            [("GrößeTests.cs", Placement.Staged)], []),
        new("an untracked C# file passes when only documents are staged",
            [("notes.md", Placement.Staged), ("settings.yaml", Placement.Staged), ("policy.toml", Placement.Staged),
                ("NewTests.cs", Placement.OnDisk)], []),
        new("an untracked C# file beside a staged deletion of a source is refused",
            [("Removed.cs", Placement.DeletedFromHead), ("NewTests.cs", Placement.OnDisk)], ["NewTests.cs"]),
        new("an untracked C# file beside a staged build input is refused",
            [("App.csproj", Placement.Staged), ("NewTests.cs", Placement.OnDisk)], ["NewTests.cs"]),
        new("an untracked C# file beside a staged APP.CSPROJ is refused",
            [("APP.CSPROJ", Placement.Staged), ("NewTests.cs", Placement.OnDisk)], ["NewTests.cs"]),
        new("a new C# file is refused when the hook runs from a subdirectory",
            [(Kept, Placement.Staged), ("NewTests.cs", Placement.OnDisk)], ["NewTests.cs"], From: "nested"),
        new("a C# file ignored by name, alone in an untracked directory, is refused",
            [(Kept, Placement.Staged), ("fresh-dir/IgnoredByName.cs", Placement.OnDisk)], ["fresh-dir/IgnoredByName.cs"]),
        new("a C# file ignored by name beside another ignored file in an untracked directory is refused",
            [(Kept, Placement.Staged), ("fresh-dir/IgnoredByName.cs", Placement.OnDisk), ("fresh-dir/build.log", Placement.OnDisk)],
            ["fresh-dir/IgnoredByName.cs"]),
        new("a C# file ignored by name two untracked directories down is refused",
            [(Kept, Placement.Staged), ("fresh-dir/deeper/IgnoredByName.cs", Placement.OnDisk)], ["fresh-dir/deeper/IgnoredByName.cs"]),
        new("a C# file ignored by a glob pattern is refused",
            [(Kept, Placement.Staged), ("ScratchNotes.cs", Placement.OnDisk)], ["ScratchNotes.cs"]),
        new("a staged deletion of a source with no new file passes",
            [("Removed.cs", Placement.DeletedFromHead)], []),
        new("an untracked C# file beside a source renamed to a non-source name is refused",
            [("Removed.cs", Placement.RenamedFromHead), ("NewTests.cs", Placement.OnDisk)], ["NewTests.cs"]),
        new("an untracked C# file beside a source whose type changed is refused",
            [("Linked.cs", Placement.TypeChangedFromHead), ("NewTests.cs", Placement.OnDisk)], ["NewTests.cs"]),
        new("an untracked C# file beside a staged .props file is refused",
            [("Directory.Build.props", Placement.Staged), ("NewTests.cs", Placement.OnDisk)], ["NewTests.cs"]),
        new("an untracked C# file beside a staged .slnx file is refused",
            [("App.slnx", Placement.Staged), ("NewTests.cs", Placement.OnDisk)], ["NewTests.cs"]),
        new("an untracked C# file beside a staged .json file is refused",
            [("content.json", Placement.Staged), ("NewTests.cs", Placement.OnDisk)], ["NewTests.cs"]),
        new("an untracked C# file beside a staged TypeScript file is refused",
            [("client.ts", Placement.Staged), ("NewTests.cs", Placement.OnDisk)], ["NewTests.cs"]),
        // Overwriting the index after staging makes git's index queries fail.
        new("a failing git query is a refusal that names the query",
            [(Kept, Placement.Staged), (".git/index", Placement.OnDisk)], [],
            ["a git query failed", "git diff-files -z --name-only --diff-filter=A", "index file smaller than expected"]),
    ];

    /// <summary>Runs every case.</summary>
    public static async Task VerifyAsync(string root, string skippedTest)
    {
        foreach (var test in Cases) await CheckAsync(root, test);
        await SourceCommitRowsAsync(root);
        await SkipScansAsync(root, skippedTest);
        await UnusableGitAsync(root);
    }

    /// <summary>The staged-source rule through a real git commit: the hook refuses it, listing the file, and no commit
    /// is made.</summary>
    public static async Task RealCommitRefusalAsync(string root)
    {
        const string label = "a real git commit with an unstaged new C# file is refused";
        await Harness.EmptyRepositoryAsync(root);
        await PlaceAsync(root, Kept, Placement.Staged, "// ordinary source");
        await PlaceAsync(root, "NewTests.cs", Placement.OnDisk, "// ordinary source");
        var commit = await Harness.ExecuteAsync(root, "git", ["commit", "-m", "Must be refused"], requireSuccess: false);
        var head = await Harness.ExecuteAsync(root, "git", ["rev-parse", "-q", "--verify", "HEAD"], requireSuccess: false);
        if (commit.ExitCode == 0 || head.ExitCode == 0 ||
            !Listed(commit.Output).SequenceEqual(["NewTests.cs"], StringComparer.Ordinal))
            throw new InvalidOperationException($"FAIL staged-source: {label}: {commit.ExitCode}\n{commit.Output}\nHEAD: {head.Output}");
        Harness.Pass($"staged-source: {label}");
    }

    private static async Task CheckAsync(string root, RealCase test)
    {
        await Harness.EmptyRepositoryAsync(root);
        foreach (var file in test.Files) await PlaceAsync(root, file.Path, file.Placement, "// ordinary source");
        // The hook runs from the case's directory, by a path relative to it.
        var directory = Directory.CreateDirectory(Path.Combine(root, test.From ?? "")).FullName;
        var hook = Path.GetRelativePath(directory, Path.Combine(root, Harness.Hook));
        var result = await Harness.ExecuteAsync(directory, Harness.Shell, [hook], requireSuccess: false);
        if (!Holds(test, result))
            throw new InvalidOperationException($"FAIL staged-source: {test.Label}: {result.ExitCode}\n{result.Output}");
        Harness.Pass($"staged-source: {test.Label}");
    }

    // The documented source-commit set, held here independently of the tool: a member dropped from the tool, or
    // added to it without a decision, fails the comparison below.
    private static readonly string[] DocumentedSourceCommitExtensions =
    [
        ".cjs", ".cs", ".csproj", ".editorconfig", ".js", ".json", ".jsx", ".mjs", ".props", ".rsp", ".sln", ".slnx",
        ".targets", ".ts", ".tscn", ".tsx",
    ];

    // The set the tool prints on each run must equal the documented set; then one refusal row per member. The bare
    // extension is the whole file name, as .editorconfig is in practice.
    private static async Task SourceCommitRowsAsync(string root)
    {
        const string marker = "stages a path ending in one of: ";
        await Harness.EmptyRepositoryAsync(root);
        var line = (await Harness.ExecuteAsync(root, Harness.Shell, [Harness.Hook])).Output.Split('\n')
            .Single(line => line.Contains(marker, StringComparison.Ordinal));
        var printed = line[(line.IndexOf(marker, StringComparison.Ordinal) + marker.Length)..]
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (!printed.Order(StringComparer.Ordinal).SequenceEqual(DocumentedSourceCommitExtensions.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidOperationException("FAIL staged-source: the tool's source-commit set is " +
                $"[{string.Join(' ', printed)}], the documented set is [{string.Join(' ', DocumentedSourceCommitExtensions)}].");
        Harness.Pass("staged-source: the tool's source-commit set equals the documented set");
        foreach (var extension in DocumentedSourceCommitExtensions)
            await CheckAsync(root, new($"an untracked C# file beside a staged file named {extension} is refused",
                [(extension, Placement.Staged), ("NewTests.cs", Placement.OnDisk)], ["NewTests.cs"]));
    }

    // Staged content with a skip marker is blocked by the skip rule whatever the extension's case, and when the path
    // was a symbolic link in the base commit and is now a regular file (a staged type change).
    private static async Task SkipScansAsync(string root, string skippedTest)
    {
        await Harness.EmptyRepositoryAsync(root);
        await PlaceAsync(root, "SKIPPED.CS", Placement.Staged, skippedTest);
        await RequireOutputAsync(root, "a staged skip in a .CS file is rejected", null, ["TEST-001"]);
        await Harness.EmptyRepositoryAsync(root);
        File.CreateSymbolicLink(Path.Combine(root, "Linked.cs"), "elsewhere");
        await CommitToHeadAsync(root, "Linked.cs");
        File.Delete(Path.Combine(root, "Linked.cs"));
        await PlaceAsync(root, "Linked.cs", Placement.Staged, skippedTest);
        await RequireOutputAsync(root, "a staged skip in a file that replaced a symbolic link is rejected", null, ["TEST-001"]);
        await StageNamedPathAsync(root, skippedTest);
        await GitlinkRefusalAsync(root);
    }

    // A staged path named like a stage of another path is read as itself, not as stage 0 of Foo.cs. Control, with no
    // PASS line of its own: the same pair without the skip passes and both paths are scanned, so the block comes from
    // the skip in 0:Foo.cs and not from a read that failed. The control also holds a committed file literally named
    // :0:Foo.cs, which would make the read ambiguous without its closing "--", and runs with GIT_TRACE=1, so the trace
    // line of a successful read shows that git's standard error reaches the output.
    private static async Task StageNamedPathAsync(string root, string skippedTest)
    {
        const string label = "a staged skip in a file named 0:Foo.cs beside a clean Foo.cs is rejected";
        await Harness.EmptyRepositoryAsync(root);
        await File.WriteAllTextAsync(Path.Combine(root, ":0:Foo.cs"), "// ordinary source");
        // A leading colon is pathspec magic, so the literal name is staged as :(literal):0:Foo.cs.
        await CommitToHeadAsync(root, ":(literal):0:Foo.cs");
        await PlaceAsync(root, "Foo.cs", Placement.Staged, "// ordinary source");
        await PlaceAsync(root, "0:Foo.cs", Placement.Staged, "// ordinary source");
        var clean = await Harness.ExecuteAsync(root, Harness.Shell, [Harness.Hook], requireSuccess: false,
            new Dictionary<string, string> { ["GIT_TRACE"] = "1" });
        if (clean.ExitCode != 0 || !clean.Output.Contains("Anvil snapshot 0.ts: 0:Foo.cs\n", StringComparison.Ordinal) ||
            !clean.Output.Contains("Anvil snapshot 1.ts: Foo.cs\n", StringComparison.Ordinal) ||
            !clean.Output.Contains("\"summary\"", StringComparison.Ordinal) ||
            !clean.Output.Contains("trace: built-in: git show :0:Foo.cs --", StringComparison.Ordinal))
            throw new InvalidOperationException($"FAIL staged-source: {label}: control: {clean.ExitCode}\n{clean.Output}");
        await Harness.EmptyRepositoryAsync(root);
        await PlaceAsync(root, "Foo.cs", Placement.Staged, "// ordinary source");
        await PlaceAsync(root, "0:Foo.cs", Placement.Staged, skippedTest);
        await RequireOutputAsync(root, label, null, ["TEST-001"]);
    }

    // A gitlink at a scanned path has no content git can show: one refusal line names the path and carries git's own
    // error, taken from real git in the same repository. The error occurs once in the output, so the tool captured it
    // rather than passing git's message through.
    private static async Task GitlinkRefusalAsync(string root)
    {
        const string label = "a staged gitlink at a scanned path is a refusal naming the path and git's error";
        const string refusal = "CheckStagedTests: the staged content of Module.cs could not be read";
        await Harness.EmptyRepositoryAsync(root);
        await Harness.ExecuteAsync(root, "git", ["update-index", "--add", "--cacheinfo", "160000,1234567890123456789012345678901234567890,Module.cs"]);
        var shown = await Harness.ExecuteAsync(root, "git", ["show", ":0:Module.cs", "--"], requireSuccess: false);
        var gitLine = shown.Output.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) ?? "";
        var result = await Harness.ExecuteAsync(root, Harness.Shell, [Harness.Hook], requireSuccess: false);
        var refusalLine = result.Output.Split('\n').FirstOrDefault(line => line.StartsWith(refusal, StringComparison.Ordinal)) ?? "";
        if (shown.ExitCode == 0 || gitLine.Length == 0 || result.ExitCode == 0 ||
            !refusalLine.Contains(gitLine, StringComparison.Ordinal) || Occurrences(result.Output, gitLine) != 1 ||
            result.Output.Contains("Unhandled exception", StringComparison.Ordinal))
            throw new InvalidOperationException($"FAIL staged-source: {label}: {result.ExitCode}\ngit show: {shown.Output}\n{result.Output}");
        await TracedGitlinkRefusalAsync(root, label, refusal, gitLine);
        Harness.Pass($"staged-source: {label}");
    }

    // With GIT_TRACE=1 the failing read writes a trace line before git's error. The refusal is still one line, carrying
    // both joined by "; ", and no other line holds either.
    private static async Task TracedGitlinkRefusalAsync(string root, string label, string refusal, string gitLine)
    {
        const string carries = "so the commit is refused: ";
        var result = await Harness.ExecuteAsync(root, Harness.Shell, [Harness.Hook], requireSuccess: false,
            new Dictionary<string, string> { ["GIT_TRACE"] = "1" });
        var lines = result.Output.Split('\n');
        var refusals = lines.Where(line => line.StartsWith(refusal, StringComparison.Ordinal)).ToArray();
        var start = refusals.Length == 1 ? refusals[0].IndexOf(carries, StringComparison.Ordinal) : -1;
        string[] carried = start < 0 ? [] : refusals[0][(start + carries.Length)..].Split("; ");
        if (result.ExitCode == 0 || carried.Length != 2 || carried[1] != gitLine ||
            !carried[0].Contains("trace: built-in: git show :0:Module.cs --", StringComparison.Ordinal) ||
            lines.Count(line => line.Contains(carried[0], StringComparison.Ordinal) ||
                line.Contains(gitLine, StringComparison.Ordinal)) != 1)
            throw new InvalidOperationException($"FAIL staged-source: {label}: with GIT_TRACE=1: {result.ExitCode}\n{result.Output}");
    }

    private static int Occurrences(string text, string fragment) =>
        (text.Length - text.Replace(fragment, "", StringComparison.Ordinal).Length) / fragment.Length;

    // Outside any repository, and with no git on the child's PATH, the tool refuses with the query and the error. Both
    // cases build their own conditions, so neither depends on where this harness or the toolchain is installed.
    private static async Task UnusableGitAsync(string root)
    {
        await Harness.EmptyRepositoryAsync(root);
        var outside = Directory.CreateTempSubdirectory("anvil-policy-outside-");
        var withoutGit = Directory.CreateTempSubdirectory("anvil-policy-no-git-");
        // Both are attempted; a failed cleanup is reported and fails the run without replacing the case's own failure.
        try
        {
            await RequireOutputAsync(outside.FullName, "outside any repository the tool refuses, naming the query",
                new Dictionary<string, string> { ["GIT_CEILING_DIRECTORIES"] = outside.Parent!.FullName },
                ["a git query failed", "git rev-parse --show-toplevel", "not a git repository"], Path.Combine(root, Harness.Hook));
            await RequireOutputAsync(root, "a git that cannot be started is a refusal, naming the query",
                new Dictionary<string, string> { ["PATH"] = PathWithoutGit(withoutGit.FullName) },
                ["a git query failed", "git rev-parse --show-toplevel", "git could not be started"]);
        }
        catch
        {
            Harness.RemoveAll(outside, withoutGit);
            throw;
        }
        if (!Harness.RemoveAll(outside, withoutGit))
            throw new InvalidOperationException("FAIL staged-source: a temporary directory of the unusable-git cases could not be removed.");
    }

    // The child's whole PATH: the given directory, holding only a link to the dotnet at the root of the runtime this
    // harness runs on (<root>/shared/Microsoft.NETCore.App/<version>/). The hook runs under /bin/sh by its full path,
    // so the child needs nothing else. If git were to start all the same, the case fails for want of the refusal text.
    private static string PathWithoutGit(string directory)
    {
        var runtime = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        var host = Path.Combine(Path.GetFullPath(Path.Combine(runtime, "..", "..", "..")), "dotnet");
        if (!File.Exists(host))
            throw new InvalidOperationException($"FAIL staged-source: the no-git case cannot be built: {host} does not exist.");
        File.CreateSymbolicLink(Path.Combine(directory, "dotnet"), host);
        return directory;
    }

    // Runs the hook and requires a non-zero exit with every fragment in its output.
    private static async Task RequireOutputAsync(string directory, string label, IReadOnlyDictionary<string, string>? environment, string[] fragments,
        string hook = Harness.Hook)
    {
        var result = await Harness.ExecuteAsync(directory, Harness.Shell, [hook], requireSuccess: false, environment);
        if (result.ExitCode == 0 || !fragments.All(fragment => result.Output.Contains(fragment, StringComparison.Ordinal)))
            throw new InvalidOperationException($"FAIL staged-source: {label}: {result.ExitCode}\n{result.Output}");
        Harness.Pass($"staged-source: {label}");
    }

    private static async Task PlaceAsync(string root, string path, Placement placement, string content)
    {
        var full = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllTextAsync(full, content);
        switch (placement)
        {
            case Placement.OnDisk:
                break;
            case Placement.Staged:
                await Harness.ExecuteAsync(root, "git", ["add", "--", path]);
                break;
            case Placement.IntentToAdd:
                await Harness.ExecuteAsync(root, "git", ["add", "-N", "--", path]);
                break;
            case Placement.DeletedFromHead:
                await CommitToHeadAsync(root, path);
                await Harness.ExecuteAsync(root, "git", ["rm", "-q", "--", path]);
                break;
            case Placement.RenamedFromHead:
                await CommitToHeadAsync(root, path);
                await Harness.ExecuteAsync(root, "git", ["mv", "--", path, path + ".txt"]);
                break;
            case Placement.TypeChangedFromHead:
                await CommitToHeadAsync(root, path);
                File.Delete(full);
                File.CreateSymbolicLink(full, "elsewhere");
                await Harness.ExecuteAsync(root, "git", ["add", "--", path]);
                break;
            default:
                throw new InvalidOperationException("Unsupported placement.");
        }
    }

    // The file becomes the content of a base commit, made with plumbing so that no hook runs.
    private static async Task CommitToHeadAsync(string root, string path)
    {
        await Harness.ExecuteAsync(root, "git", ["add", "--", path]);
        var tree = (await Harness.ExecuteAsync(root, "git", ["write-tree"])).Output.Trim();
        var commit = (await Harness.ExecuteAsync(root, "git", ["commit-tree", tree, "-m", "base"])).Output.Trim();
        await Harness.ExecuteAsync(root, "git", ["update-ref", "refs/heads/with-base", commit]);
        await Harness.ExecuteAsync(root, "git", ["symbolic-ref", "HEAD", "refs/heads/with-base"]);
    }

    // A failed query exits non-zero and its output carries every expected fragment: the header, the query and git's own
    // error. A refusal lists exactly the expected files under the rule's message, with no skip-rule finding. A pass
    // exits zero and its output carries the rule's self-check line.
    private static bool Holds(RealCase test, Result result)
    {
        bool Says(string text) => result.Output.Contains(text, StringComparison.Ordinal);
        if (test.FailureSays is { } fragments) return result.ExitCode != 0 && fragments.All(Says);
        if (test.Refused.Length == 0) return result.ExitCode == 0 && Says("the staged-source rule held its");
        return result.ExitCode != 0 && Says("new C# files are not staged") && !Says("TEST-001") &&
            Listed(result.Output).SequenceEqual(test.Refused.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    // The names the tool refused: the lines it prints between "Not staged:" and "End of the list.", each indented by two.
    private static IEnumerable<string> Listed(string output) => output.Split('\n')
        .SkipWhile(line => line != "Not staged:").Skip(1).TakeWhile(line => line != "End of the list.")
        .Select(line => line.Length > 2 ? line[2..] : line).Order(StringComparer.Ordinal);
}

[System.Text.Json.Serialization.JsonSerializable(typeof(Case[]))]
internal sealed partial class FixtureContext : System.Text.Json.Serialization.JsonSerializerContext;

internal enum Route { Auto, BuildReview, BuildOneshot, CodeReviewNoSpec, CodeReviewFull, ReviewEngineering, ReviewPartial }
internal enum Problem { UnsupportedField, InvalidShape, MissingLayer, EmptyInstruction, DuplicateId, MissingPolicy, MissingHook, PolicyNeedsManualCheck, UntrackedPolicy }
internal sealed record Finding(Problem Kind, string Detail);
internal sealed record BmadResult(List<Finding> Findings, List<string> Conditions);

internal static class CustomizationCheck
{
    private static readonly string[] Policies = ["bmad-loop-protocol.md", "project-engineering-contract.md",
        "element-free-engine-design.md", "element-free-engine-review.md"];
    // The role cards the prompts cite and the spec template the spec customization names: a worktree without them cannot run the loop.
    private static readonly string[] Companions = ["role-cards.md", "bmad-spec-template.md"];
    private static readonly string[] CommonLayers = ["blind-hunter", "edge-case-hunter", "verification-gap", "element-free-engine"];
    private const string MaintainabilityHook = "--maintainability --project-root";
    // The same run's coupling check is mandatory on every approving route and must be stated as such.
    private const string CouplingHook = "Balanced coupling is mandatory";
    /// <summary>Each route by its exact name. A number names no route.</summary>
    private static readonly Dictionary<string, Route> Routes =
        Enum.GetValues<Route>().ToDictionary(route => route.ToString(), StringComparer.Ordinal);

    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            var root = Directory.GetCurrentDirectory();
            Route? route = null;
            string[] selected = [];
            var selfTest = false;
            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--project-root": root = Path.GetFullPath(args[++i]); break;
                    case "--route":
                        if (!Routes.TryGetValue(args[++i], out var parsed))
                            throw new ArgumentException("Unknown route.");
                        route = parsed; break;
                    case "--lenses": selected = args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries); break;
                    case "--self-test": selfTest = true; break;
                    default: throw new ArgumentException("Unknown argument: " + args[i]);
                }
            }
            if (route == Route.ReviewPartial && selected.Length == 0)
                throw new ArgumentException("ReviewPartial requires --lenses with the exact selected IDs.");
            if (selected.Length != 0 && route != Route.ReviewPartial)
                throw new ArgumentException("--lenses is only valid for ReviewPartial.");
            if (selfTest) return await SelfTest(root);
            var routes = route is { } one ? new[] { one } : Enum.GetValues<Route>().Where(r => r != Route.ReviewPartial);
            var untracked = await UntrackedPoliciesAsync(path => IndexStatusAsync(root, path));
            foreach (var finding in untracked) await Console.Error.WriteLineAsync($"Policy: {finding.Kind}: {finding.Detail}");
            var failures = untracked.Length;
            foreach (var current in routes)
            {
                var skill = Skill(current);
                var (schema, effective) = await LoadAsync(root, skill);
                var result = Validate(schema, effective, current, selected, PolicyResolver(root, skill));
                foreach (var finding in result.Findings) await Console.Error.WriteLineAsync($"{current}: {finding.Kind}: {finding.Detail}");
                foreach (var condition in result.Conditions) Console.WriteLine($"{current}: semantic condition review required: {condition}");
                Console.WriteLine($"{current}: structural findings={result.Findings.Count}");
                failures += result.Findings.Count;
            }
            Console.WriteLine("File globs: literal, *, ?, bracket classes/ranges/!negation per segment, whole-segment **; at least one file and all matches readable, no recursive symlinks. Unresolved pattern syntax requires manual preflight verification. Structural checks only: fields, required IDs/instructions, policy references and hook presence. Prose conditions, routing, repair/completion order and agent adherence require independent semantic review; partial review grants no engineering approval.");
            return failures == 0 ? 0 : 1;
        }
        catch (Exception error) when (error is ArgumentException or IndexOutOfRangeException or InvalidOperationException
            or JsonException or IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync("Customization check refused: " + error.Message);
            return 1;
        }
    }

    private static string Skill(Route route) => route switch
    {
        Route.Auto => "bmad-build-auto",
        Route.BuildReview or Route.BuildOneshot => "bmad-build",
        Route.CodeReviewNoSpec or Route.CodeReviewFull => "bmad-code-review",
        Route.ReviewEngineering or Route.ReviewPartial => "bmad-review",
        _ => throw new ArgumentOutOfRangeException(nameof(route))
    };

    private static async Task<(JsonObject Schema, JsonObject Effective)> LoadAsync(string root, string skill)
    {
        var skillRoot = Path.Combine(root, ".agents", "skills", skill);
        foreach (var suffix in new[] { ".toml", ".user.toml" })
            if (File.Exists(Path.Combine(skillRoot, "_bmad", "custom", skill + suffix)))
                throw new InvalidOperationException("Base-schema root contains an override: " + skillRoot);
        // Explicit project root prevents the resolver's cwd-based override discovery.
        return (await ResolveAsync(root, skillRoot, skillRoot), await ResolveAsync(root, skillRoot, root));
    }

    private static async Task<JsonObject> ResolveAsync(string root, string skillRoot, string projectRoot) =>
        ParseResult(await CommandAsync("uv", ["run", Path.Combine(root, "_bmad/scripts/resolve_customization.py"),
            "--skill", skillRoot, "--project-root", projectRoot]));

    private static async Task<(int ExitCode, string Output, string Error)> CommandAsync(string executable, string[] arguments)
    {
        var info = new ProcessStartInfo(executable) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Cannot start resolver.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output, await error);
    }

    private static JsonObject ParseResult((int ExitCode, string Output, string Error) process)
    {
        if (process.ExitCode != 0) throw new InvalidOperationException($"Resolver exit {process.ExitCode}: {process.Error}");
        return JsonNode.Parse(process.Output) as JsonObject ?? throw new JsonException("Resolver output must be an object.");
    }

    private static bool Readable(string path)
    {
        try { using var input = File.OpenRead(path); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    // A policy file read from another checkout is not this candidate's policy: worktrees once ran rules that existed only,
    // uncommitted, in the primary checkout. Every referenced policy path must resolve inside the checked project root.
    internal static bool InCheckout(string root, string path)
    {
        var relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(path));
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static bool PolicyReadable(string path, Func<string, bool> readable)
    {
        var absolute = Path.GetFullPath(path);
        var prefix = Path.GetPathRoot(absolute)!;
        var parts = absolute[prefix.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        var matches = MatchFiles(prefix, parts, 0).Distinct(StringComparer.Ordinal).ToArray();
        return matches.Length > 0 && matches.All(readable);
    }

    private static bool MatchSegment(string pattern, string name)
    {
        var expression = new System.Text.StringBuilder("\\A");
        for (var index = 0; index < pattern.Length; index++)
        {
            var character = pattern[index];
            if (character == '*') expression.Append(".*");
            else if (character == '?') expression.Append('.');
            else if (character == '[')
            {
                var start = index + 1;
                var negative = start < pattern.Length && pattern[start] == '!';
                if (negative) start++;
                var end = start;
                if (end < pattern.Length && pattern[end] == ']') end++;
                while (end < pattern.Length && pattern[end] != ']') end++;
                if (end == pattern.Length) expression.Append("\\[");
                else
                {
                    expression.Append(negative ? "[^" : "[");
                    foreach (var item in pattern[start..end])
                    {
                        if (item is '\\' or '^' or ']' or '[') expression.Append('\\');
                        expression.Append(item);
                    }
                    expression.Append(']');
                    index = end;
                }
            }
            else expression.Append(System.Text.RegularExpressions.Regex.Escape(character.ToString()));
        }
        expression.Append("\\z");
        var options = System.Text.RegularExpressions.RegexOptions.CultureInvariant |
            System.Text.RegularExpressions.RegexOptions.NonBacktracking;
        if (OperatingSystem.IsWindows()) options |= System.Text.RegularExpressions.RegexOptions.IgnoreCase;
        return System.Text.RegularExpressions.Regex.IsMatch(name, expression.ToString(), options);
    }

    private static IEnumerable<string> MatchFiles(string directory, string[] parts, int index)
    {
        if (index == parts.Length)
        {
            if (File.Exists(directory)) yield return directory;
            yield break;
        }
        if (!Directory.Exists(directory)) yield break;
        var part = parts[index];
        if (part == "**")
        {
            if (index == parts.Length - 1)
                foreach (var file in Directory.EnumerateFiles(directory)) yield return file;
            foreach (var file in MatchFiles(directory, parts, index + 1)) yield return file;
            foreach (var child in Directory.EnumerateDirectories(directory))
                if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
                    foreach (var file in MatchFiles(child, parts, index)) yield return file;
        }
        else
        {
            var entries = part.IndexOfAny(['*', '?', '[']) < 0
                ? new[] { Path.Combine(directory, part) }
                : Directory.EnumerateFileSystemEntries(directory).Where(entry =>
                    MatchSegment(part, Path.GetFileName(entry)));
            foreach (var entry in entries)
                foreach (var file in MatchFiles(entry, parts, index + 1)) yield return file;
        }
    }

    private static string Expand(string path, string root, string skill)
    {
        var expanded = path.Replace("{project-root}", root, StringComparison.Ordinal)
            .Replace("{skill-root}", Path.Combine(root, ".agents", "skills", skill), StringComparison.Ordinal);
        return Path.IsPathRooted(expanded) ? expanded : Path.Combine(root, expanded);
    }

    private static string Text(JsonNode? value) => value is JsonValue scalar && scalar.TryGetValue<string>(out var text) ? text : "";

    private static BmadResult Validate(JsonObject schema, JsonObject effective, Route route, string[] selected, Func<string, bool> readable)
    {
        var errors = new List<Finding>();
        var conditions = new List<string>();
        void Add(Problem kind, string detail) => errors.Add(new(kind, detail));
        CheckShape(schema, effective, "", errors);
        if (effective["workflow"] is not JsonObject workflow)
        {
            Add(Problem.InvalidShape, "workflow must be an object");
            return new(errors, conditions);
        }
        var isLens = route is Route.ReviewEngineering or Route.ReviewPartial;
        var field = isLens ? "lenses" : route == Route.BuildOneshot ? "oneshot_review_layers" : "review_layers";
        var idKey = isLens ? "code" : "id";
        var required = route switch
        {
            Route.Auto => CommonLayers.Concat(["intent-alignment", "forward-only"]).ToArray(),
            Route.BuildOneshot => ["blind-hunter", "element-free-engine"],
            Route.CodeReviewFull => CommonLayers.Concat(["acceptance-auditor"]).ToArray(),
            Route.ReviewEngineering => ["element-free-engine"],
            Route.ReviewPartial => selected,
            Route.BuildReview or Route.CodeReviewNoSpec => CommonLayers,
            _ => throw new ArgumentOutOfRangeException(nameof(route), route, null)
        };
        var entries = workflow[field] as JsonArray;
        var byId = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var node in entries ?? [])
        {
            if (node is not JsonObject entry || string.IsNullOrWhiteSpace(Text(entry[idKey])))
            { Add(Problem.InvalidShape, field + " entry needs " + idKey); continue; }
            var id = Text(entry[idKey]);
            if (!byId.TryAdd(id, entry)) Add(Problem.DuplicateId, id);
        }
        foreach (var id in required)
        {
            if (!byId.TryGetValue(id, out var entry)) { Add(Problem.MissingLayer, id); continue; }
            if (string.IsNullOrWhiteSpace(Text(entry["instruction"]))) Add(Problem.EmptyInstruction, id);
            if (!string.IsNullOrWhiteSpace(Text(entry["when"]))) conditions.Add(id + ": " + Text(entry["when"]));
        }
        CheckPolicies(workflow, readable, errors);
        CheckHooks(workflow, route, errors);
        return new(errors, conditions);
    }

    private static void CheckPolicies(JsonObject workflow, Func<string, bool> readable, List<Finding> errors)
    {
        void Add(Problem kind, string detail) => errors.Add(new(kind, detail));
        var facts = (workflow["persistent_facts"] as JsonArray ?? []).Select(Text).ToArray();
        foreach (var file in Policies)
        {
            var expected = "file:{project-root}/_bmad/custom/" + file;
            if (!facts.Contains(expected, StringComparer.Ordinal)) Add(Problem.MissingPolicy, expected);
        }
        foreach (var reference in facts.Where(f => f.StartsWith("file:", StringComparison.Ordinal)))
            try
            {
                if (!readable(reference[5..])) Add(Problem.MissingPolicy, reference);
            }
            catch (ArgumentException) { Add(Problem.PolicyNeedsManualCheck, reference); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { Add(Problem.MissingPolicy, reference); }
    }

    private static void CheckHooks(JsonObject workflow, Route route, List<Finding> errors)
    {
        void Add(Problem kind, string detail) => errors.Add(new(kind, detail));
        var hooks = string.Join("\n", (workflow["activation_steps_prepend"] as JsonArray ?? []).Select(Text));
        foreach (var marker in RequiredMarkers(route))
            if (!hooks.Contains(marker, StringComparison.Ordinal)) Add(Problem.MissingHook, marker);
        if (route == Route.Auto && !hooks.Contains("Bounded story entry", StringComparison.Ordinal))
            Add(Problem.MissingHook, "Bounded story entry");
        if (route is Route.CodeReviewNoSpec or Route.CodeReviewFull && !hooks.Contains("Owned review staging", StringComparison.Ordinal))
            Add(Problem.MissingHook, "Owned review staging");
        if (route is Route.Auto or Route.BuildReview or Route.BuildOneshot &&
            !Text(workflow["implementation_handoff"]).Contains("verification ownership", StringComparison.Ordinal))
            Add(Problem.MissingHook, "implementation_handoff verification ownership");
    }

    // Every route loads the protocol and runs VerifyPolicy. Every approving route also runs the maintainability gate (E9);
    // an exact partial lens review grants no approval, so it needs no gate.
    private static string[] RequiredMarkers(Route route) => route == Route.ReviewPartial
        ? ["bmad-loop-protocol.md", "VerifyPolicy.cs"]
        : ["bmad-loop-protocol.md", "VerifyPolicy.cs", MaintainabilityHook, CouplingHook];

    // The maintainability gate and its mandatory coupling check are required on approving routes, not on an exact partial
    // lens review.
    private static async Task<int> GateHookFixturesAsync(string root, JsonObject schema, Func<JsonObject> fixture)
    {
        MissingGateRefused(schema, fixture());
        MissingCouplingRefused(schema, fixture());
        await PartialNeedsNoGateAsync(root);
        return 3;
    }

    private static void MissingGateRefused(JsonObject schema, JsonObject input)
    {
        var prepend = (JsonArray)input["workflow"]!["activation_steps_prepend"]!;
        foreach (var step in prepend.Where(step => Text(step).Contains(MaintainabilityHook, StringComparison.Ordinal)).ToArray())
            prepend.Remove(step);
        if (Validate(schema, input, Route.Auto, [], _ => true).Findings is not
            [{ Kind: Problem.MissingHook, Detail: MaintainabilityHook }, { Kind: Problem.MissingHook, Detail: CouplingHook }])
            throw new InvalidOperationException("Fixture failed: missing maintainability gate hook refused");
        Console.WriteLine("PASS missing maintainability gate hook refused");
    }

    // The gate command alone is not enough: a hook that no longer states coupling is mandatory is refused.
    private static void MissingCouplingRefused(JsonObject schema, JsonObject input)
    {
        var prepend = (JsonArray)input["workflow"]!["activation_steps_prepend"]!;
        for (var i = 0; i < prepend.Count; i++)
            prepend[i] = JsonValue.Create(Text(prepend[i]).Replace(CouplingHook, "Balanced coupling", StringComparison.Ordinal));
        if (Validate(schema, input, Route.Auto, [], _ => true).Findings is not [{ Kind: Problem.MissingHook, Detail: CouplingHook }])
            throw new InvalidOperationException("Fixture failed: missing mandatory coupling hook refused");
        Console.WriteLine("PASS missing mandatory coupling hook refused");
    }

    private static async Task PartialNeedsNoGateAsync(string root)
    {
        var (partialSchema, partial) = await LoadAsync(root, Skill(Route.ReviewPartial));
        ((JsonObject)partial["workflow"]!)["activation_steps_prepend"] = new JsonArray(
            ((JsonArray)partial["workflow"]!["activation_steps_prepend"]!).Select(Text)
                .Where(step => !step.Contains(MaintainabilityHook, StringComparison.Ordinal))
                .Select(step => (JsonNode?)JsonValue.Create(step)).ToArray());
        if (Validate(partialSchema, partial, Route.ReviewPartial, ["prose"], _ => true).Findings.Count != 0)
            throw new InvalidOperationException("Exact partial review must not require the maintainability gate.");
        Console.WriteLine("PASS partial review control needs no maintainability gate");
    }

    private static void CheckShape(JsonObject schema, JsonObject value, string prefix, List<Finding> errors)
    {
        foreach (var (key, node) in value)
        {
            var path = prefix + key;
            if (!schema.TryGetPropertyValue(key, out var expected))
            { errors.Add(new(Problem.UnsupportedField, path)); continue; }
            if (expected is JsonObject objectSchema && node is JsonObject child)
                CheckShape(objectSchema, child, path + ".", errors);
            else if (expected is JsonArray arraySchema && node is JsonArray array)
            {
                var records = arraySchema.OfType<JsonObject>().ToArray();
                if (records.Length == 0)
                {
                    if (array.Any(item => item is not JsonValue scalar || !scalar.TryGetValue<string>(out _)))
                        errors.Add(new(Problem.InvalidShape, path + " requires string entries"));
                    continue;
                }
                var allowed = records.SelectMany(record => record.Select(p => p.Key)).ToHashSet(StringComparer.Ordinal);
                // Documented optional layer/lens keys, not guaranteed to occur in base values.
                allowed.Add("when");
                if (key == "lenses") allowed.Add("after");
                foreach (var entry in array)
                {
                    if (entry is not JsonObject record) { errors.Add(new(Problem.InvalidShape, path)); continue; }
                    foreach (var property in record)
                        if (!allowed.Contains(property.Key)) errors.Add(new(Problem.UnsupportedField, path + "." + property.Key));
                        else if (property.Value is not JsonValue scalar || !scalar.TryGetValue<string>(out _))
                            errors.Add(new(Problem.InvalidShape, path + "." + property.Key));
                }
            }
            else if (expected is JsonValue scalar && scalar.TryGetValue<string>(out _) &&
                node is JsonValue actual && actual.TryGetValue<string>(out _)) { }
            else errors.Add(new(Problem.InvalidShape, path));
        }
    }

    // The resolver Run uses: a referenced policy must be inside this checkout and readable.
    private static Func<string, bool> PolicyResolver(string root, string skill) =>
        path => InCheckout(root, Expand(path, root, skill)) && PolicyReadable(Expand(path, root, skill), Readable);

    private static async Task<int> IndexStatusAsync(string root, string path) =>
        (await CommandAsync("git", ["-C", root, "ls-files", "--error-unmatch", "--", path])).ExitCode;

    // Every required policy file must be in git's index for this checkout: an untracked file is absent from every other
    // worktree. Exit 0 is tracked and exit 1 is not; any other answer cannot be judged and refuses the check.
    private static async Task<Finding[]> UntrackedPoliciesAsync(Func<string, Task<int>> status)
    {
        var findings = new List<Finding>();
        foreach (var path in Policies.Concat(Companions).Select(file => "_bmad/custom/" + file))
            switch (await status(path))
            {
                case 0: break;
                case 1: findings.Add(new(Problem.UntrackedPolicy, path)); break;
                case var code: throw new InvalidOperationException($"Cannot determine whether {path} is tracked (git exit {code}).");
            }
        return [.. findings];
    }

    private static async Task<int> CheckoutFixturesAsync(string root, JsonObject schema, Func<JsonObject> fixture)
    {
        var resolver = PolicyResolver(root, Skill(Route.Auto));
        // A readable file that exists outside the checkout, so only the checkout rule can refuse it.
        var elsewhere = Path.GetTempFileName();
        try
        {
            var outside = "file:" + elsewhere;
            var input = fixture();
            ((JsonArray)input["workflow"]!["persistent_facts"]!).Add((JsonNode?)JsonValue.Create(outside));
            if (InCheckout(root, elsewhere) || !PolicyReadable(elsewhere, Readable) ||
                Validate(schema, fixture(), Route.Auto, [], resolver).Findings.Count != 0 ||
                Validate(schema, input, Route.Auto, [], resolver).Findings is not [{ Kind: Problem.MissingPolicy } only] || only.Detail != outside)
                throw new InvalidOperationException("Fixture failed: policy reference outside the checkout refused");
        }
        finally { File.Delete(elsewhere); }
        Console.WriteLine("PASS policy reference outside the checkout refused; inside control accepted");
        if (await UntrackedPoliciesAsync(path => Task.FromResult(path.EndsWith("/role-cards.md", StringComparison.Ordinal) ? 1 : 0)) is not
            [{ Kind: Problem.UntrackedPolicy, Detail: "_bmad/custom/role-cards.md" }])
            throw new InvalidOperationException("Fixture failed: untracked policy reported");
        Console.WriteLine("PASS untracked policy reported; tracked controls accepted");
        var refused = false;
        try { await UntrackedPoliciesAsync(_ => Task.FromResult(128)); }
        catch (InvalidOperationException) { refused = true; }
        if (!refused) throw new InvalidOperationException("Fixture failed: undetermined tracking state refused");
        Console.WriteLine("PASS undetermined tracking state refused");
        return OutsideCheckoutFixture(root) + 3;
    }

    private static int OutsideCheckoutFixture(string root)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(root))!;
        var inside = InCheckout(root, Path.Combine(root, "_bmad/custom/bmad-loop-protocol.md"));
        var outside = new[] { Path.Combine(parent, "elsewhere/policy.md"), Path.Combine(root, "../elsewhere/policy.md"), parent };
        if (!inside || outside.Any(path => InCheckout(root, path)))
            throw new InvalidOperationException("Policy path outside the checkout accepted, or an inside path refused.");
        Console.WriteLine("PASS policy path outside the checkout refused; inside control accepted");
        return 1;
    }

    private static async Task<int> SelfTest(string root)
    {
        var (schema, effective) = await LoadAsync(root, Skill(Route.Auto));
        var count = 0;
        void Expect(string name, JsonObject input, Problem? problem, Func<string, bool>? readable = null)
        {
            var findings = Validate(schema, input, Route.Auto, [], readable ?? (_ => true)).Findings;
            if (problem is null ? findings.Count != 0 : !findings.Any(f => f.Kind == problem))
                throw new InvalidOperationException("Fixture failed: " + name);
            Console.WriteLine("PASS " + name); count++;
        }
        JsonObject Fixture() => (JsonObject)effective.DeepClone();
        JsonObject First(JsonObject fixture) => (JsonObject)fixture["workflow"]!["review_layers"]![0]!;
        Expect("effective Auto accepted structurally", Fixture(), null);
        var input = Fixture(); First(input)["instruction"] = " "; Expect("empty instruction refused", input, Problem.EmptyInstruction);
        input = Fixture(); ((JsonArray)input["workflow"]!["review_layers"]!).RemoveAt(0); Expect("missing required layer refused", input, Problem.MissingLayer);
        input = Fixture(); ((JsonArray)input["workflow"]!["review_layers"]!).Add(First(input).DeepClone()); Expect("duplicate ID refused", input, Problem.DuplicateId);
        input = Fixture(); input["workflow"]!["invented_field"] = ""; Expect("unsupported field refused", input, Problem.UnsupportedField);
        input = Fixture(); First(input)["invented_field"] = ""; Expect("unsupported layer field refused", input, Problem.UnsupportedField);
        input = Fixture(); First(input)["instruction"] = 1; Expect("non-string instruction refused", input, Problem.InvalidShape);
        input = Fixture(); input["workflow"]!["activation_steps_prepend"] = new JsonArray(); Expect("missing hook refused", input, Problem.MissingHook);
        count += await GateHookFixturesAsync(root, schema, Fixture);
        Expect("unreadable policy refused", Fixture(), Problem.MissingPolicy, _ => false);
        input = Fixture(); input["workflow"]!["persistent_facts"] = new JsonArray(); Expect("missing policy reference refused", input, Problem.MissingPolicy);
        input = Fixture(); First(input)["when"] = "Unresolved external condition";
        var conditional = Validate(schema, input, Route.Auto, [], _ => true);
        if (conditional.Findings.Count != 0 || !conditional.Conditions.Any(c => c.Contains("Unresolved external condition", StringComparison.Ordinal)))
            throw new InvalidOperationException("Condition must be exposed for semantic review.");
        Console.WriteLine("PASS condition exposed, never evaluated"); count++;
        var (lensSchema, lenses) = await LoadAsync(root, Skill(Route.ReviewPartial));
        foreach (var item in (JsonArray)lenses["workflow"]!["lenses"]!)
            if (Text(item!["code"]) == "element-free-engine") item!["instruction"] = "";
        if (Validate(lensSchema, lenses, Route.ReviewPartial, ["prose"], _ => true).Findings.Count != 0 ||
            !Validate(lensSchema, lenses, Route.ReviewEngineering, [], _ => true).Findings.Any(f => f.Kind == Problem.EmptyInstruction))
            throw new InvalidOperationException("Partial review incorrectly grants or requires engineering approval.");
        Console.WriteLine("PASS partial lens set preserved; engineering approval checks its auditor"); count++;
        try { ParseResult((0, "{invalid", "")); throw new InvalidOperationException("Malformed JSON accepted."); }
        catch (JsonException) { Console.WriteLine("PASS malformed JSON refused"); count++; }
        var failed = await CommandAsync("uv", ["run", Path.Combine(root, "_bmad/scripts/resolve_customization.py"), "--invalid-fixture-option"]);
        if (failed.ExitCode == 0) throw new InvalidOperationException("Resolver failure fixture unexpectedly succeeded.");
        var refused = false;
        try { ParseResult(failed); }
        catch (InvalidOperationException) { refused = true; }
        if (!refused) throw new InvalidOperationException("Failed resolver output accepted.");
        Console.WriteLine("PASS actual resolver failure refused"); count++;
        foreach (var pattern in new[] { "_bmad/custom/bmad-loop-protocol.md", "_bmad/custom/*.md",
            "_bmad/custom/bmad-loop-protoco?.md", "_bmad/custom/[bp]*.md",
            "_bmad/custom/[a-z]*.md", "_bmad/custom/[!z]*.md", "_bmad/custom/**/bmad-loop-protocol.md", "_bmad/**/bmad-loop-protocol.md", "_bmad/custom/**" })
        {
            if (!PolicyReadable(Path.Combine(root, pattern), Readable))
                throw new InvalidOperationException("Readable glob refused: " + pattern);
            Console.WriteLine("PASS readable glob " + pattern); count++;
        }
        foreach (var (pattern, expected) in new[]
        {
            ("_bmad/custom/no-policy-matches-*.md", Problem.MissingPolicy),
            ("_bmad/custom/[xyz]*.md", Problem.MissingPolicy)
        })
        {
            input = Fixture();
            ((JsonArray)input["workflow"]!["persistent_facts"]!).Add((JsonNode?)JsonValue.Create("file:" + Path.Combine(root, pattern)));
            Expect("glob refusal " + pattern, input, expected, path => PolicyReadable(Expand(path, root, Skill(Route.Auto)), Readable));
        }
        var readableCalls = 0;
        if (PolicyReadable(Path.Combine(root, "_bmad/custom/*.md"), _ => ++readableCalls != 2) || readableCalls != 2)
            throw new InvalidOperationException("Glob with an unreadable matched file accepted.");
        Console.WriteLine("PASS unreadable match refuses whole glob"); count++;
        count += await CheckoutFixturesAsync(root, schema, Fixture);

        async Task RouteFixtureAsync(Route requiredRoute, Route controlRoute, string collection, string id)
        {
            var (routeSchema, original) = await LoadAsync(root, Skill(requiredRoute));
            foreach (var empty in new[] { false, true })
            {
                var fixture = (JsonObject)original.DeepClone();
                var layers = (JsonArray)fixture["workflow"]![collection]!;
                var layer = layers.OfType<JsonObject>().Single(item => Text(item["id"]) == id);
                if (empty) layer["instruction"] = " "; else layers.Remove(layer);
                var expected = empty ? Problem.EmptyInstruction : Problem.MissingLayer;
                var rejected = Validate(routeSchema, fixture, requiredRoute, [], _ => true);
                var control = Validate(routeSchema, fixture, controlRoute, [], _ => true);
                if (rejected.Findings.Count != 1 || rejected.Findings[0] != new Finding(expected, id) || control.Findings.Count != 0)
                    throw new InvalidOperationException("Route-specific required ID was not discriminated: " + id);
                Console.WriteLine($"PASS {requiredRoute} {expected} {id}; {controlRoute} control"); count++;
            }
        }
        await RouteFixtureAsync(Route.CodeReviewFull, Route.CodeReviewNoSpec, "review_layers", "acceptance-auditor");
        await RouteFixtureAsync(Route.BuildOneshot, Route.BuildReview, "oneshot_review_layers", "element-free-engine");
        Console.WriteLine($"Fixtures: Passed: {count}, Failed: 0, Skipped: 0. Configuration inputs only; no agent execution.");
        return 0;
    }
}

/// <summary>
/// Maintainability gate (owner rule, 5 November 2026; rule family E9 of _bmad/custom/project-engineering-contract.md).
/// The .NET SDK's code-metrics analyzer scores every analysed type and member, and SonarAnalyzer scores the cognitive
/// complexity (S3776) of every member. The limits are in <see cref="ComplexityList"/>, with the shrinking list of the
/// members that were over them when they were lowered (owner, 31 December 2026). Every production project must also pass
/// <see cref="CouplingGate"/>, read from the same builds. Scope is every C# compile the pre-commit static gate builds:
/// the solution, its PLAYTEST variant, the web host and every file-based app. The exclusions are all listed here: test
/// projects (IsTestProject=true; owner rule, 6 November 2026), the vendored FlatBuffers runtime (CSharpStaticGate=false
/// turns analyzers off) and FlatBuffers-compiler output marked &lt;auto-generated&gt;. The rules and thresholds are
/// injected for this run only, so normal builds keep the root .editorconfig as their only analyzer configuration.
/// Every gate build writes its outputs under the gate's temporary folder (--artifacts-path), never into the checkout's
/// bin and obj folders, so a normal verification build made before the gate is still current after it. A
/// canary method that breaks every limit must be reported for every rule, and the same method in a test project for
/// none, so a run whose injection or test exclusion silently failed cannot pass.
/// </summary>
internal static partial class MaintainabilityGate
{
    private const string AnalyzerPackage = "SonarAnalyzer.CSharp";
    private const string AnalyzerVersion = "10.38.0.16364";
    private const string AnalyzerSha256 = "EB341842F0F2B76D4BD51888FEABD63B30137640577B394C787E0B4A494FF68A";
    private const string CognitiveRule = "S3776";

    internal sealed record Build(string Label, string[] Arguments, bool Coupling);

    public static Task<int> RunAsync(string[] args) => GuardAsync("Maintainability gate", "--maintainability", args, GateAsync);

    /// <summary>Writes the list from a gate run. It can remove entries and lower scores, never the reverse.</summary>
    public static Task<int> WriteListAsync(string[] args) => GuardAsync("Complexity list", "--write-complexity-list", args, async (root, work) =>
    {
        var scores = await ScoreAsync(root, work, []);
        var list = ComplexityList.Shrink(scores, await ComplexityList.PublishedAsync(root));
        ComplexityList.Save(root, list);
        Console.WriteLine($"{ComplexityList.FilePath}: {list.Length} entries");
        return 0;
    });

    // Shared entry for both gates: resolve the root, give the gate a temporary folder and refuse on tool failure.
    internal static async Task<int> GuardAsync(string name, string operation, string[] args, Func<string, string, Task<int>> gate)
    {
        try
        {
            var root = args switch
            {
                [] => Directory.GetCurrentDirectory(),
                ["--project-root", var path] => Path.GetFullPath(path),
                _ => throw new ArgumentException($"Usage: {operation} [--project-root <path>]")
            };
            var work = Directory.CreateTempSubdirectory("maintainability-gate-");
            // The compiler reports real paths, so the root and the work folder are compared as real paths too.
            try { return await gate(CouplingGate.RealPath(root), CouplingGate.RealPath(work.FullName)); }
            finally { work.Delete(true); }
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or IOException
            or System.ComponentModel.Win32Exception or UnauthorizedAccessException or BadImageFormatException)
        {
            await Console.Error.WriteLineAsync(name +" refused: " + error.Message);
            return 1;
        }
    }

    private static async Task<int> GateAsync(string root, string work)
    {
        ComplexityListSelfCheck.Verify();
        var list = ComplexityList.Load(root);
        var published = await ComplexityList.PublishedAsync(root);
        var coupling = new List<CouplingGate.Report>();
        var scores = await ScoreAsync(root, work, coupling);
        var faults = ComplexityList.Judge(scores, list, published);
        foreach (var fault in faults) Console.WriteLine(ComplexityList.Describe(fault));
        var couplingViolations = CouplingGate.Print(coupling);
        var total = faults.Length + couplingViolations;
        var verdict = total == 0 ? "PASS" : "FAIL";
        Console.WriteLine($"Maintainability gate ({ComplexityList.Limits}, balanced coupling; test projects excluded; " +
            $"{list.Length} listed): violations={total} (metrics={faults.Length}, coupling={couplingViolations}). {verdict}");
        return total == 0 ? 0 : 1;
    }

    // Every member over a limit, once, with its worst score: conditional code can score differently in each build.
    private static async Task<MemberScore[]> ScoreAsync(string root, string work, List<CouplingGate.Report> coupling)
    {
        var inventory = Path.Combine(work, "inventory");
        var targets = WriteInjection(work, inventory, await AnalyzerAsync(work));
        await CanaryAsync(work, targets, inventory);
        await CouplingGate.CanaryAsync(work);
        var scores = new List<MemberScore>();
        await foreach (var build in BuildsAsync(root, work))
        {
            scores.AddRange(await AnalyseAsync(root, build, targets, inventory));
            // The inventory folder is emptied for each build, so each build's IL is read before the next build runs.
            if (build.Coupling) coupling.Add(CouplingGate.Analyse(root, inventory, CouplingGate.Classify));
        }
        return [.. scores.GroupBy(score => (score.Metric, score.File, score.Line, score.Member))
            .Select(group => group.OrderByDescending(ComplexityList.Excess).First())
            .OrderBy(score => score.Metric).ThenByDescending(ComplexityList.Excess)
            .ThenBy(score => score.File, StringComparer.Ordinal).ThenBy(score => score.Line)];
    }

    // The analyzer's diagnostic ID is the boundary string; anything else is refused.
    private static Metric ParseRule(string rule) => rule switch
    {
        "CA1505" => Metric.MaintainabilityIndex,
        "CA1502" => Metric.CyclomaticComplexity,
        CognitiveRule => Metric.CognitiveComplexity,
        _ => throw new InvalidOperationException("Unexpected complexity rule: " + rule)
    };

    // The pinned analyzer, through NuGet's own cache; no project of the repository references it.
    private static async Task<string> AnalyzerAsync(string work)
    {
        var directory = Directory.CreateDirectory(Path.Combine(work, "analyzer")).FullName;
        var project = Path.Combine(directory, "analyzer.csproj");
        await File.WriteAllTextAsync(project, $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
              <ItemGroup><PackageDownload Include="{AnalyzerPackage}" Version="[{AnalyzerVersion}]" /></ItemGroup>
            </Project>
            """);
        var (restored, log) = await ExecuteAsync(directory, "dotnet", ["restore", project, "-nologo", "-v", "q"]);
        if (restored != 0) throw new InvalidOperationException($"Cannot restore {AnalyzerPackage} {AnalyzerVersion}: {log}");
        var (read, packages) = await ExecuteAsync(directory, "dotnet", ["msbuild", project, "-getProperty:NuGetPackageRoot"]);
        if (read != 0) throw new InvalidOperationException("Cannot read the NuGet package folder: " + packages);
        var path = Path.Combine(packages.Trim(), AnalyzerPackage.ToLowerInvariant(), AnalyzerVersion, "analyzers", AnalyzerPackage + ".dll");
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(path)));
        return hash == AnalyzerSha256 ? path
            : throw new InvalidOperationException($"{path} is not the pinned {AnalyzerPackage} {AnalyzerVersion}.");
    }

    // The package turns on its other rules by default, and a category setting does not turn them off, so each is named.
    // Its assembly holds every rule ID as a string; an ID missed here fails the build, because warnings are errors.
    private static SortedSet<string> OtherRules(string analyzer)
    {
        using var image = new PEReader(File.OpenRead(analyzer));
        var reader = image.GetMetadataReader();
        var rules = new SortedSet<string>(StringComparer.Ordinal);
        for (var handle = System.Reflection.Metadata.Ecma335.MetadataTokens.UserStringHandle(1); !handle.IsNil;
            handle = System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetNextHandle(reader, handle))
            if (reader.GetUserString(handle) is var text && text != CognitiveRule && SonarRule().IsMatch(text)) rules.Add(text);
        return rules;
    }

    private static string WriteInjection(string work, string inventory, string analyzer)
    {
        var config = Path.Combine(work, "maintainability.globalconfig");
        var thresholds = Path.Combine(work, "CodeMetricsConfig.txt");
        var cognitive = Path.Combine(work, "SonarLint.xml");
        string[] severities = [.. new[] { "CA1505", "CA1502", CognitiveRule }.Select(rule => $"dotnet_diagnostic.{rule}.severity = warning"),
            .. OtherRules(analyzer).Select(rule => $"dotnet_diagnostic.{rule}.severity = none")];
        File.WriteAllText(config, "is_global = true\n" + string.Join('\n', severities) + "\n");
        // CA1505 reports an index below its value; CA1502 and S3776 report a complexity above theirs.
        File.WriteAllText(thresholds, $"CA1505: {ComplexityList.Limit(Metric.MaintainabilityIndex)}\n" +
            $"CA1502: {ComplexityList.Limit(Metric.CyclomaticComplexity)}\n");
        var limit = ComplexityList.Limit(Metric.CognitiveComplexity);
        File.WriteAllText(cognitive, $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <AnalysisInput><Rules><Rule><Key>{CognitiveRule}</Key><Parameters>
              <Parameter><Key>threshold</Key><Value>{limit}</Value></Parameter>
              <Parameter><Key>propertyThreshold</Key><Value>{limit}</Value></Parameter>
            </Parameters></Rule></Rules></AnalysisInput>
            """);
        var targets = Path.Combine(work, "maintainability.targets");
        // The three rules stay warnings so every project still builds and reports; all other warnings remain errors.
        // Test projects (IsTestProject=true) receive no configuration and no analyzer, so no rule runs on them.
        File.WriteAllText(targets, $"""
            <Project>
              <PropertyGroup><WarningsNotAsErrors>$(WarningsNotAsErrors);CA1505;CA1502;{CognitiveRule}</WarningsNotAsErrors></PropertyGroup>
              <ItemGroup Condition="'$(IsTestProject)' != 'true'">
                <EditorConfigFiles Include="{System.Security.SecurityElement.Escape(config)}" />
                <AdditionalFiles Include="{System.Security.SecurityElement.Escape(thresholds)}" />
                <AdditionalFiles Include="{System.Security.SecurityElement.Escape(cognitive)}" />
                <Analyzer Include="{System.Security.SecurityElement.Escape(analyzer)}" />
              </ItemGroup>
            {CouplingGate.InventoryTarget(inventory)}
            </Project>
            """);
        return targets;
    }

    private static async Task CanaryAsync(string work, string targets, string inventory)
    {
        var reported = await AnalyseAsync(work, CanaryBuild(work, "Canary", ""), targets, inventory);
        foreach (var metric in Enum.GetValues<Metric>())
            foreach (var member in new[] { TopLevel, "Canary.Inner.Score" })
                if (!reported.Any(score => score.Metric == metric && score.Member == member && score.File == Path.Combine("Canary", "Canary.cs")))
                    throw new InvalidOperationException($"The canary's {member} was not reported for {metric}, so its rule did not run or its name was misread.");
        // The same member in a test project is the control: any report means the test exclusion failed.
        if ((await AnalyseAsync(work, CanaryBuild(work, "TestCanary", "#:property IsTestProject=true\n"), targets, inventory)).Length != 0)
            throw new InvalidOperationException("The test-project canary was reported, so test projects are not excluded.");
        Console.WriteLine("PASS canary reported for every metric; test-project canary not reported");
    }

    private static Build CanaryBuild(string work, string name, string header)
    {
        var directory = Directory.CreateDirectory(Path.Combine(work, name)).FullName;
        var branches = string.Concat(Enumerable.Range(1, 120).Select(i => $"            if (x == {i}) y += {i} * x % 7;\n"));
        var file = Path.Combine(directory, name + ".cs");
        // The top-level statements and a member of a nested type break every limit. The first line is no statement.
        File.WriteAllText(file, $$"""
            {{header}}// The canary of the maintainability gate.
            var x = args.Length;
            var y = Canary.Inner.Score(x);
            {{branches}}System.Console.WriteLine(y);
            static class Canary
            {
                public static class Inner
                {
                    public static int Score(int x)
                    {
                        var y = 0;
            {{branches}}            return y;
                    }
                }
            }
            """);
        return new(name, ["build", file, "--artifacts-path", Path.Combine(work, name + "-artifacts")], Coupling: false);
    }

    internal static async IAsyncEnumerable<Build> BuildsAsync(string root, string work)
    {
        // Each project build writes to its own folder under the gate's temporary directory, so the checkout's bin and obj
        // folders, and the normal verification builds and compiler logs made from them, are left as they were. The one
        // exception is the root game project: the Godot SDK fixes its output under .godot/mono/temp. The PLAYTEST build
        // therefore runs first here, so that this project is left in its usual variant. It compiles the whole solution a
        // second time on purpose: in a folder of its own it finds no output of another build to refer to.
        // Godot runs in none of them: the gate reads compiled assemblies and compiler output, never an imported or exported file.
        yield return new("playtest", ["build", "CuriousContraptions.slnx", "-noAutoResponse", "-p:TwoDogAutoImport=false", "-p:PlaytestDiagnostics=true",
            .. Isolated(work, "playtest")], Coupling: true);
        yield return new("solution", ["build", "CuriousContraptions.slnx", "-noAutoResponse", "-p:TwoDogAutoImport=false", .. Isolated(work, "solution")], Coupling: true);
        yield return new("web", ["build", "CuriousContraptions.web/CuriousContraptions.web.csproj", "-noAutoResponse",
            "-p:WasmBuildOnlyAfterPublish=true", "-p:TwoDogAutoImport=false", "-p:TwoDogExportPack=false", .. Isolated(work, "web")], Coupling: true);
        // File-based apps reject MSBuild-only switches; a separate artifacts path never overwrites a running app.
        // They have no project references, so coupling reads only the three project builds above.
        foreach (var app in await FileBasedAppsAsync(root))
            yield return new(app, ["build", app, "--artifacts-path", Path.Combine(work, "apps", app)], Coupling: false);
    }

    private static string[] Isolated(string work, string label) => ["--artifacts-path", Path.Combine(work, "builds", label)];

    // A file-based app is a C# file whose first line is a #: directive; tracked or new, never ignored.
    private static async Task<string[]> FileBasedAppsAsync(string root)
    {
        var (exitCode, output) = await ExecuteAsync(root, "git", ["ls-files", "--cached", "--others", "--exclude-standard", "--", "*.cs"]);
        if (exitCode != 0) throw new InvalidOperationException("Cannot list repository C# files: " + output);
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(path => File.Exists(Path.Combine(root, path)) &&
                File.ReadLines(Path.Combine(root, path)).FirstOrDefault()?.StartsWith("#:", StringComparison.Ordinal) == true)
            .Order(StringComparer.Ordinal).ToArray();
    }

    private static async Task<MemberScore[]> AnalyseAsync(string root, Build build, string targets, string inventory)
    {
        var output = await CompileAsync(root, build, targets, inventory);
        MemberScore[] scores = [.. DiagnosticLine().Matches(output).Select(match => ReadScore(root, match))];
        // A changed message would otherwise go unread, and its member unscored.
        var reported = RuleMention().Count(output);
        return scores.Length == reported ? scores
            : throw new InvalidOperationException($"{build.Label}: read {scores.Length} of {reported} complexity reports.");
    }

    private static MemberScore ReadScore(string root, System.Text.RegularExpressions.Match match)
    {
        int Number(string group) => int.Parse(match.Groups[group].Value, System.Globalization.CultureInfo.InvariantCulture);
        var file = match.Groups["file"].Value;
        return new(ParseRule(match.Groups["rule"].Value), Path.GetRelativePath(root, file), Number("line"),
            match.Groups["name"].Value is "<Main>$" or "top-level file" ? TopLevel : MemberAt(File.ReadAllLines(file), Number("line"), Number("column")),
            Number("score"));
    }

    private const string TopLevel = "top-level statements";

    // S3776 reports a position and no name, so every member is named by the source text at its reported position, after
    // the types that hold it. A type is found by its indentation, which the formatting rules fix; a closing brace shows
    // that a type at its own indentation has ended.
    internal static string MemberAt(string[] lines, int line, int column)
    {
        var text = lines[line - 1];
        var name = Identifier().Match(text[(column - 1)..]);
        var member = name.Success ? name.Value : text[(column - 1)..].Trim();
        var indent = text.Length - text.TrimStart().Length;
        foreach (var candidate in lines[..(line - 1)].Reverse())
            if (candidate.TrimStart() is ['}', ..] closing) indent = Math.Min(indent, candidate.Length - closing.Length);
            else if (TypeDeclaration().Match(candidate) is { Success: true } type && type.Groups["indent"].Length < indent)
            {
                member = type.Groups["name"].Value + "." + member;
                indent = type.Groups["indent"].Length;
            }
        return member;
    }

    // Rebuilds from scratch with the injected targets, into the build's own output folder; the emptied inventory folder
    // then lists only this build's projects.
    internal static async Task<string> CompileAsync(string root, Build build, string targets, string inventory)
    {
        if (Directory.Exists(inventory)) Directory.Delete(inventory, true);
        Directory.CreateDirectory(inventory);
        string[] arguments = [.. build.Arguments, "-nologo", "-v", "q", "--no-incremental",
            "-p:CustomAfterMicrosoftCommonTargets=" + targets];
        var (exitCode, output) = await ExecuteAsync(root, "dotnet", arguments);
        return exitCode == 0 ? output : throw new InvalidOperationException(
            $"{build.Label} build failed (exit {exitCode}); the gate scores only a compiling candidate.\n{output}");
    }

    internal static async Task<(int ExitCode, string Output)> ExecuteAsync(string directory, string executable, string[] arguments)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = directory, RedirectStandardOutput = true,
            RedirectStandardError = true, UseShellExecute = false
        };
        // Diagnostics are parsed from their English text.
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start " + executable + ".");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        // The output is data when the command succeeds, so a warning on the error stream is only part of a failure.
        return (process.ExitCode, await output + (process.ExitCode == 0 ? "" : await error));
    }

    [System.Text.RegularExpressions.GeneratedRegex(
        @"^\s*(?<file>.+?)\((?<line>\d+),(?<column>\d+)\): warning (?<rule>CA1505|CA1502|S3776): (?:'(?<name>[^']+)' has a (?:maintainability index|cyclomatic complexity) of '|Refactor this (?<name>.+?) to reduce its Cognitive Complexity from )(?<score>\d+)",
        System.Text.RegularExpressions.RegexOptions.Multiline)]
    private static partial System.Text.RegularExpressions.Regex DiagnosticLine();

    [System.Text.RegularExpressions.GeneratedRegex("warning (?:CA1505|CA1502|S3776):")]
    private static partial System.Text.RegularExpressions.Regex RuleMention();

    [System.Text.RegularExpressions.GeneratedRegex(@"^S\d{3,5}$")]
    private static partial System.Text.RegularExpressions.Regex SonarRule();

    [System.Text.RegularExpressions.GeneratedRegex(@"^@?\w+")]
    private static partial System.Text.RegularExpressions.Regex Identifier();

    [System.Text.RegularExpressions.GeneratedRegex(
        @"^(?<indent>\s*)(?:(?:public|internal|private|protected|file|static|sealed|abstract|partial|readonly|ref|unsafe|new) )*(?:class|struct|interface|record(?: class| struct)?) (?<name>\w+)")]
    private static partial System.Text.RegularExpressions.Regex TypeDeclaration();
}

internal enum Metric { MaintainabilityIndex, CyclomaticComplexity, CognitiveComplexity }
/// <summary>One member over a limit, as a gate build reported it.</summary>
internal sealed record MemberScore(Metric Metric, string File, int Line, string Member, int Score);
/// <summary>One entry of the list: the member, and the score it may not exceed.</summary>
internal sealed record ListedMember(string File, string Member, Metric Metric, int Score)
{
    public (string, string, Metric) Key => (File, Member, Metric);
}
internal enum ListFault { OverLimit, OverCeiling, Worse, Improved, NotNeeded, Added, Raised, Repeated }
/// <summary>One reason to refuse. Listed is the score on the list, or on main's list for Raised.</summary>
internal sealed record ComplexityFault(ListFault Kind, Metric Metric, string File, int Line, string Member, int Score, int? Listed);

/// <summary>
/// The complexity limits, and the shrinking list of the members that were over them when the owner lowered them
/// (31 December 2026). An entry holds one member's score for one metric. A member that is not listed must meet the limit;
/// a listed one may not get worse, and its entry follows every improvement until it is removed. Nothing is ever added:
/// the list is compared with the one in the commit this checkout shares with origin/main. No entry lifts a member over
/// the ceilings, which are the limits of 5 November 2026. When the list is empty, delete it and this class's list rules.
/// </summary>
internal static class ComplexityList
{
    public const string FilePath = "tools/anvil/complexity-list.json";

    public static int Limit(Metric metric) => metric switch
    {
        Metric.MaintainabilityIndex => 25,
        Metric.CyclomaticComplexity => 20,
        Metric.CognitiveComplexity => 25,
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    // Cognitive complexity had no limit before, so it has no ceiling.
    private static int? Ceiling(Metric metric) => metric switch
    {
        Metric.MaintainabilityIndex => 20,
        Metric.CyclomaticComplexity => 25,
        Metric.CognitiveComplexity => null,
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    public static string Limits => $"CA1505 index >= {Limit(Metric.MaintainabilityIndex)}, CA1502 cyclomatic complexity <= " +
        $"{Limit(Metric.CyclomaticComplexity)}, S3776 cognitive complexity <= {Limit(Metric.CognitiveComplexity)}";

    // How far a score is past a value; a maintainability index gets worse as it falls.
    private static int Past(Metric metric, int score, int value) => metric == Metric.MaintainabilityIndex ? value - score : score - value;

    public static int Excess(MemberScore score) => Past(score.Metric, score.Score, Limit(score.Metric));

    private static bool OverCeiling(MemberScore score) =>
        Ceiling(score.Metric) is { } ceiling && Past(score.Metric, score.Score, ceiling) > 0;

    public static ComplexityFault[] Judge(MemberScore[] scores, ListedMember[] list, ListedMember[] published)
    {
        var listed = list.DistinctBy(entry => entry.Key).ToDictionary(entry => entry.Key, entry => entry.Score);
        var members = Members(scores);
        return [.. members.SelectMany(member => JudgeMember([.. member], listed)),
            .. list.GroupBy(entry => entry.Key).Where(entries => entries.Count() > 1).Select(entries => Refuse(ListFault.Repeated, entries.First())),
            .. list.Where(entry => !members.Contains(entry.Key)).Select(entry => Refuse(ListFault.NotNeeded, entry)),
            .. list.SelectMany(entry => JudgeEntry(entry, published))];
    }

    // Overloads share a name, so an entry covers only the worst of them; the others must meet the limit.
    private static ILookup<(string, string, Metric), MemberScore> Members(MemberScore[] scores) =>
        scores.OrderByDescending(Excess).ToLookup(score => (score.File, score.Member, score.Metric));

    private static IEnumerable<ComplexityFault> JudgeMember(MemberScore[] scores, Dictionary<(string, string, Metric), int> listed)
    {
        var worst = scores[0];
        int? entry = listed.TryGetValue((worst.File, worst.Member, worst.Metric), out var score) ? score : null;
        if (JudgeScore(worst, entry) is { } kind) yield return Refuse(kind, worst, entry);
        foreach (var other in scores.Skip(1)) yield return Refuse(ListFault.OverLimit, other, null);
    }

    private static ListFault? JudgeScore(MemberScore score, int? listed)
    {
        if (OverCeiling(score)) return ListFault.OverCeiling;
        if (listed is not { } value) return ListFault.OverLimit;
        return Past(score.Metric, score.Score, value) switch
        {
            > 0 => ListFault.Worse,
            < 0 => ListFault.Improved,
            _ => null
        };
    }

    private static IEnumerable<ComplexityFault> JudgeEntry(ListedMember entry, ListedMember[] published)
    {
        var before = published.FirstOrDefault(other => other.Key == entry.Key);
        if (before is null) yield return Refuse(ListFault.Added, entry);
        else if (Past(entry.Metric, entry.Score, before.Score) > 0)
            yield return Refuse(ListFault.Raised, entry) with { Listed = before.Score };
    }

    private static ComplexityFault Refuse(ListFault kind, MemberScore score, int? listed) =>
        new(kind, score.Metric, score.File, score.Line, score.Member, score.Score, listed);

    private static ComplexityFault Refuse(ListFault kind, ListedMember entry) =>
        new(kind, entry.Metric, entry.File, 0, entry.Member, entry.Score, entry.Score);

    /// <summary>The list these scores allow: only main's entries, removed or lowered.
    /// A member that got worse keeps main's score, so the gate still refuses it.</summary>
    public static ListedMember[] Shrink(MemberScore[] scores, ListedMember[] published)
    {
        var worst = Members(scores).Select(member => member.First()).ToArray();
        var before = published.ToDictionary(entry => entry.Key);
        return [.. worst.Select(List).Where(entry => before.ContainsKey(entry.Key))
            .Select(entry => Past(entry.Metric, entry.Score, before[entry.Key].Score) > 0 ? before[entry.Key] : entry)];

        static ListedMember List(MemberScore score) => new(score.File, score.Member, score.Metric, score.Score);
    }

    public static string Describe(ComplexityFault fault)
    {
        var place = fault.Line > 0 ? $"{fault.File}:{fault.Line}" : fault.File;
        return $"FAIL {Label(fault.Metric)} {place} {fault.Member}: {Reason(fault)}";
    }

    private static string Reason(ComplexityFault fault) => fault.Kind switch
    {
        ListFault.OverLimit => $"{fault.Score}, limit {Limit(fault.Metric)}, not listed. Simplify it; the list takes no new entries.",
        ListFault.OverCeiling => $"{fault.Score}, over the ceiling {Ceiling(fault.Metric)}, which no entry lifts. Simplify it.",
        ListFault.Worse => $"{fault.Score}, limit {Limit(fault.Metric)}, listed {fault.Listed}. This checkout made it worse; bring it back to {fault.Listed} or better.",
        ListFault.Improved => $"{fault.Score}, limit {Limit(fault.Metric)}, listed {fault.Listed}. It improved: set its entry in {FilePath} to {fault.Score}.",
        ListFault.NotNeeded => $"listed {fault.Listed}, but it now meets the limit {Limit(fault.Metric)} or is gone. Remove its entry from {FilePath}.",
        ListFault.Added => $"listed {fault.Listed}, but main does not list it. Remove the entry and simplify the member to the limit {Limit(fault.Metric)}.",
        ListFault.Raised => $"listed {fault.Score}, but main lists {fault.Listed}. Restore main's entry.",
        ListFault.Repeated => $"listed more than once in {FilePath}. Keep one entry.",
        _ => throw new ArgumentOutOfRangeException(nameof(fault))
    };

    private static string Label(Metric metric) => metric switch
    {
        Metric.MaintainabilityIndex => "MI",
        Metric.CyclomaticComplexity => "CC",
        Metric.CognitiveComplexity => "COG",
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    private static Metric ParseMetric(string label) => Enum.GetValues<Metric>().Where(metric => Label(metric) == label).ToArray() is [var metric]
        ? metric : throw new InvalidOperationException($"{FilePath} names an unknown metric: {label}");

    public static ListedMember[] Load(string root) => Parse(File.ReadAllText(Path.Combine(root, FilePath)));

    /// <summary>The list in the commit this checkout shares with origin/main. A commit without one is refused.</summary>
    public static async Task<ListedMember[]> PublishedAsync(string root)
    {
        var shared = (await GitAsync(root, "merge-base", "HEAD", "origin/main")).Trim();
        return Parse(await GitAsync(root, "show", $"{shared}:{FilePath}"));
    }

    private static async Task<string> GitAsync(string root, params string[] arguments)
    {
        var (exitCode, output) = await MaintainabilityGate.ExecuteAsync(root, "git", arguments);
        return exitCode == 0 ? output : throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {output}");
    }

    public static ListedMember[] Parse(string json)
    {
        try { return [.. JsonNode.Parse(json)!.AsArray().Select(ReadEntry)]; }
        catch (Exception error) when (error is JsonException or FormatException or NullReferenceException)
        {
            throw new InvalidOperationException($"{FilePath} is not a list of file, member, metric and score: {error.Message}", error);
        }
    }

    private static ListedMember ReadEntry(JsonNode? node) => node is JsonObject { Count: 4 } entry
        ? new(entry["file"]!.GetValue<string>(), entry["member"]!.GetValue<string>(),
            ParseMetric(entry["metric"]!.GetValue<string>()), entry["score"]!.GetValue<int>())
        : throw new InvalidOperationException($"{FilePath}: every entry needs exactly file, member, metric and score.");

    // One entry a line, in a fixed order, so that lanes that remove distant entries merge cleanly. Neighbouring removals
    // conflict in git; the answer to such a conflict is to remove both.
    public static void Save(string root, ListedMember[] list)
    {
        var lines = list.OrderBy(entry => entry.File, StringComparer.Ordinal).ThenBy(entry => entry.Member, StringComparer.Ordinal)
            .ThenBy(entry => entry.Metric).Select(entry => "  " + new JsonObject
            {
                ["file"] = entry.File, ["member"] = entry.Member, ["metric"] = Label(entry.Metric), ["score"] = entry.Score
            }.ToJsonString());
        File.WriteAllText(Path.Combine(root, FilePath), "[\n" + string.Join(",\n", lines) + "\n]\n");
    }
}

/// <summary>The list rules' own decision, checked before every gate run, as the gate checks its canaries.</summary>
internal static class ComplexityListSelfCheck
{
    private sealed record Case(string Name, MemberScore[] Scores, ListedMember[] List, ListedMember[] Published, ListFault[] Expected);

    private static MemberScore Scored(int score, Metric metric = Metric.CognitiveComplexity, int line = 1) => new(metric, "A.cs", line, "Run", score);
    private static ListedMember Listed(int score, Metric metric = Metric.CognitiveComplexity, string member = "Run") => new("A.cs", member, metric, score);

    private static readonly Case[] Cases =
    [
        new("nothing over a limit", [], [], [], []),
        new("a listed member at its score", [Scored(30)], [Listed(30)], [Listed(30)], []),
        new("an unlisted member", [Scored(30)], [], [], [ListFault.OverLimit]),
        new("another metric of a listed member", [Scored(22, Metric.CyclomaticComplexity)], [Listed(30)], [Listed(30)],
            [ListFault.OverLimit, ListFault.NotNeeded]),
        new("a member of the same name in another file", [Scored(30) with { File = "B.cs" }], [Listed(30)], [Listed(30)],
            [ListFault.OverLimit, ListFault.NotNeeded]),
        new("a worse complexity", [Scored(31)], [Listed(30)], [Listed(30)], [ListFault.Worse]),
        new("a worse index", [Scored(22, Metric.MaintainabilityIndex)], [Listed(23, Metric.MaintainabilityIndex)],
            [Listed(23, Metric.MaintainabilityIndex)], [ListFault.Worse]),
        new("an improvement not recorded", [Scored(28)], [Listed(30)], [Listed(30)], [ListFault.Improved]),
        new("an improvement recorded", [Scored(28)], [Listed(28)], [Listed(30)], []),
        new("a better index recorded", [Scored(24, Metric.MaintainabilityIndex)], [Listed(24, Metric.MaintainabilityIndex)],
            [Listed(23, Metric.MaintainabilityIndex)], []),
        new("an entry no longer needed", [], [Listed(30)], [Listed(30)], [ListFault.NotNeeded]),
        new("a renamed member", [Scored(30)], [Listed(30, member: "Old")], [Listed(30, member: "Old")], [ListFault.OverLimit, ListFault.NotNeeded]),
        new("an added entry", [Scored(30)], [Listed(30)], [], [ListFault.Added]),
        new("a raised entry", [Scored(31)], [Listed(31)], [Listed(30)], [ListFault.Raised]),
        new("a repeated entry", [Scored(30)], [Listed(30), Listed(30)], [Listed(30)], [ListFault.Repeated]),
        new("a second overload", [Scored(30), Scored(27, line: 9)], [Listed(30)], [Listed(30)], [ListFault.OverLimit]),
        new("a listed member over the ceiling", [Scored(26, Metric.CyclomaticComplexity)], [Listed(26, Metric.CyclomaticComplexity)],
            [Listed(26, Metric.CyclomaticComplexity)], [ListFault.OverCeiling]),
        new("a listed member at the ceiling", [Scored(25, Metric.CyclomaticComplexity)], [Listed(25, Metric.CyclomaticComplexity)],
            [Listed(25, Metric.CyclomaticComplexity)], []),
    ];

    public static void Verify()
    {
        foreach (var test in Cases)
        {
            ListFault[] found = [.. ComplexityList.Judge(test.Scores, test.List, test.Published).Select(fault => fault.Kind)];
            Require(found.SequenceEqual(test.Expected), $"{test.Name}: expected [{string.Join(", ", test.Expected)}], found [{string.Join(", ", found)}]");
        }
        Require(ComplexityList.Shrink([Scored(30)], []).Length == 0, "the list takes no new entry");
        Require(ComplexityList.Shrink([Scored(28)], [Listed(30)]) is [{ Score: 28 }], "an improvement lowers its entry");
        Require(ComplexityList.Shrink([Scored(31)], [Listed(30)]) is [{ Score: 30 }], "a worse score does not raise its entry");
        Require(ComplexityList.Shrink([Scored(26, Metric.CyclomaticComplexity)], [Listed(25, Metric.CyclomaticComplexity)]) is [{ Score: 25 }],
            "a member that rose over a ceiling keeps its entry");
        Require(ComplexityList.Parse(Entry("COG", "30")) is [{ Metric: Metric.CognitiveComplexity, Score: 30 }], "an entry is read");
        foreach (var malformed in Malformed) RequireRefused(malformed);
        foreach (var (name, expected) in Names) RequireNamed(name, expected);
        Console.WriteLine($"PASS complexity list rules: {Cases.Length + Malformed.Length + Names.Length + 5} cases");
    }

    // Each member's name appears once in the source below, so it gives the position that the analyzer would report.
    private static readonly (string Name, string Expected)[] Names =
        [("Inside", "Outer.Edge.Inside"), ("Beside", "Outer.Beside"), ("Local", "Outer.Local"), ("After", "Outer.After"), ("Other", "Second.Other")];

    private static readonly string[] NamedSource = """
        sealed class Outer<T> where T : struct
        {
            readonly record struct Edge(int A)
            {
                public int Inside() => A;
            }
            int Beside()
            {
                static int Local() => 1;
            }
            int After => 2;
        }
        static class Second
        {
            static int Other;
        }
        """.Split('\n');

    private static void RequireNamed(string name, string expected)
    {
        var line = Array.FindIndex(NamedSource, text => text.Contains(name, StringComparison.Ordinal));
        var found = MaintainabilityGate.MemberAt(NamedSource, line + 1, NamedSource[line].IndexOf(name, StringComparison.Ordinal) + 1);
        Require(found == expected, $"{name} is {expected}, not {found}");
    }

    private static string Entry(string metric, string score) => $$"""[{"file":"A.cs","member":"Run","metric":"{{metric}}","score":{{score}}}]""";

    private static readonly string[] Malformed =
    [
        Entry("LOC", "30"),
        Entry("COG", "\"30\""),
        Entry("COG", "30,\"reason\":\"later\""),
        """[{"file":"A.cs","name":"Run","metric":"COG","score":30}]""",
        "{}",
        "",
    ];

    private static void RequireRefused(string json)
    {
        try { ComplexityList.Parse(json); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Complexity list self-check failed: this list was not refused: " + json);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Complexity list self-check failed: " + message);
    }
}

/// <summary>
/// Coupling gate (owner rule, 6 November 2026; rule family E9 and docs/design/architecture-and-isolation.md §4, Vlad
/// Khononov's Balanced Coupling). Every dependency between two production projects is read from their compiled IL.
/// <b>Distance:</b> each measured dependency crosses a project boundary, so it is high distance; coupling inside one project
/// is left to the code metrics and review. <b>Strength:</b> a public type or member of a declared contract project (the
/// Abstractions family or the FlatBuffers wire contract) is Contract; a public type or member of any other project is Model;
/// a non-public type or member reached through InternalsVisibleTo, an UnsafeAccessor method, non-public reflection (the
/// BindingFlags NonPublic flag in a production source) or one source file compiled into two production assemblies is
/// Intrusive. Functional coupling (shared knowledge without a reference) is invisible to metadata and stays with review.
/// <b>Volatility</b> is declared: engine and element projects are volatile core; contracts and tools are stable.
/// A dependency fails when an element reaches another element or anything outside the Abstractions, when it is intrusive,
/// or when it is model coupling to a volatile project. Kinds are declared in <see cref="Declared"/>, with elements/* and
/// tools/* classified by path; an undeclared project is refused. Test projects (IsTestProject=true) are excluded and listed
/// in every run, and a production project that references one is refused. File-based apps have no project references and
/// are out of scope. Before the codebase is read, a fixture solution holding one case of every strength and rule, with
/// clean controls, must produce exactly its expected findings.
/// </summary>
internal static class CouplingGate
{
    internal enum Kind { Abstraction, WireContract, Element, Engine, Tool, Test }
    internal enum Strength { Contract, Model, Intrusive }
    internal enum Rule { SiblingElement, Intrusive, ElementBoundary, UnbalancedModel }
    internal sealed record Project(string Path, string Assembly, string Output, Kind Kind, string[] Sources);
    internal sealed record Dependency(string Consumer, Kind ConsumerKind, string Target, Kind? TargetKind, Strength Strength, string Symbol);
    internal sealed record Violation(Rule Rule, Dependency Dependency);
    internal sealed record Report(string[] Excluded, Dependency[] Dependencies, Violation[] Violations);
    private sealed record Target(Project Project, Image Image);

    private const string SharedSource = "shared-source";
    private const string Reflection = "reflection";
    private const string UnsafeAccessor = "unsafe-accessor";
    private const string NonPublicReflection = "BindingFlags.NonPublic";
    private const string UnsafeAccessorAttribute = "System.Runtime.CompilerServices.UnsafeAccessorAttribute";

    // Declared kinds, and with them volatility. Changing a kind to make a dependency pass weakens the gate (E9: Fail).
    private static readonly Dictionary<string, Kind> Declared = new(StringComparer.Ordinal)
    {
        ["CuriousContraptions.Abstractions/CuriousContraptions.Abstractions.csproj"] = Kind.Abstraction,
        ["CuriousContraptions.Abstractions.Electrical/CuriousContraptions.Abstractions.Electrical.csproj"] = Kind.Abstraction,
        ["CuriousContraptions.Abstractions.Fluid/CuriousContraptions.Abstractions.Fluid.csproj"] = Kind.Abstraction,
        ["CuriousContraptions.Abstractions.Mechanical/CuriousContraptions.Abstractions.Mechanical.csproj"] = Kind.Abstraction,
        ["CuriousContraptions.Abstractions.Signal/CuriousContraptions.Abstractions.Signal.csproj"] = Kind.Abstraction,
        ["CuriousContraptions.FlatBuffers/CuriousContraptions.FlatBuffers.csproj"] = Kind.WireContract,
        ["CuriousContraptions.csproj"] = Kind.Engine,
        ["CuriousContraptions.2dog/CuriousContraptions.2dog.csproj"] = Kind.Engine,
        ["CuriousContraptions.web/CuriousContraptions.web.csproj"] = Kind.Engine,
        ["CuriousContraptions.Core/CuriousContraptions.Core.csproj"] = Kind.Engine,
        ["CuriousContraptions.Simulation/CuriousContraptions.Simulation.csproj"] = Kind.Engine,
        ["CuriousContraptions.Animation/CuriousContraptions.Animation.csproj"] = Kind.Engine,
        ["CuriousContraptions.Animation.Worker/CuriousContraptions.Animation.Worker.csproj"] = Kind.Engine,
        ["CuriousContraptions.Bundle/CuriousContraptions.Bundle.csproj"] = Kind.Engine,
    };

    public static Task<int> RunAsync(string[] args) => MaintainabilityGate.GuardAsync("Coupling gate", "--coupling", args, GateAsync);

    private static async Task<int> GateAsync(string root, string work)
    {
        var inventory = Path.Combine(work, "inventory");
        var targets = Path.Combine(work, "coupling.targets");
        await File.WriteAllTextAsync(targets, "<Project>\n" + InventoryTarget(inventory) + "\n</Project>\n");
        await CanaryAsync(work);
        var reports = new List<Report>();
        await foreach (var build in MaintainabilityGate.BuildsAsync(root, work).Where(build => build.Coupling))
        {
            await MaintainabilityGate.CompileAsync(root, build, targets, inventory);
            reports.Add(Analyse(root, inventory, Classify));
        }
        var violations = Print(reports);
        var verdict = violations == 0 ? "PASS" : "FAIL";
        Console.WriteLine($"Coupling gate (balanced coupling; test projects excluded): violations={violations}. {verdict}");
        return violations == 0 ? 0 : 1;
    }

    internal static Kind Classify(string path)
    {
        if (Declared.TryGetValue(path, out var kind)) return kind;
        return path.Split('/') switch
        {
            ["elements", _, _] => Kind.Element,
            ["tools", _, _] => Kind.Tool,
            _ => throw new InvalidOperationException($"Undeclared project {path}: its kind needs an owner decision in CouplingGate.Declared.")
        };
    }

    private static bool Volatile(Kind? kind) => kind is Kind.Engine or Kind.Element;

    // Each built project records its path, output assembly, test marker and compiled sources; a unique name per
    // project instance keeps parallel builds of one project from writing the same file.
    internal static string InventoryTarget(string directory)
    {
        var file = System.Security.SecurityElement.Escape(
            Path.Combine(directory, "$(MSBuildProjectName).$([System.Guid]::NewGuid()).inventory"));
        return $"""
              <Target Name="CouplingInventory" AfterTargets="Build" Condition="'$(TargetPath)' != ''">
                <ItemGroup>
                  <CouplingInventoryLine Include="project=$(MSBuildProjectFullPath);assembly=$(TargetPath);test=$(IsTestProject)" />
                  <CouplingInventoryLine Include="@(Compile->'source=%(FullPath)')" />
                </ItemGroup>
                <WriteLinesToFile File="{file}" Lines="@(CouplingInventoryLine)" Overwrite="true" />
              </Target>
            """;
    }

    internal static Report Analyse(string root, string inventory, Func<string, Kind> classify)
    {
        var real = RealPath(root);
        var projects = Inventory(real, inventory, classify);
        var images = new Dictionary<string, Image>(StringComparer.Ordinal);
        try
        {
            foreach (var project in projects) images.Add(project.Path, new Image(project.Output));
            var targets = Targets(projects, images);
            var production = projects.Where(project => project.Kind != Kind.Test).ToArray();
            Dependency[] dependencies = [.. production.SelectMany(project => References(project, images[project.Path].Reader, targets))
                .Concat(SharedSources(real, production)).Concat(ReflectionSites(real, production)).Distinct()];
            Violation[] violations = [.. dependencies.Select(dependency => Judge(dependency) is { } rule ? new Violation(rule, dependency) : null)
                .OfType<Violation>()];
            return new([.. projects.Where(project => project.Kind == Kind.Test).Select(project => project.Path)], dependencies, violations);
        }
        finally
        {
            foreach (var image in images.Values) image.Dispose();
        }
    }

    private static Rule? Judge(Dependency dependency) => (dependency.ConsumerKind, dependency.TargetKind, dependency.Strength) switch
    {
        (Kind.Element, Kind.Element, _) => Rule.SiblingElement,
        (_, _, Strength.Intrusive) => Rule.Intrusive,
        (Kind.Element, not Kind.Abstraction, _) => Rule.ElementBoundary,
        (_, _, Strength.Model) when Volatile(dependency.TargetKind) => Rule.UnbalancedModel,
        _ => null
    };

    internal static int Print(IReadOnlyCollection<Report> reports)
    {
        foreach (var path in reports.SelectMany(report => report.Excluded).Distinct().Order(StringComparer.Ordinal))
            Console.WriteLine("EXCLUDED test project " + path);
        Violation[] violations = [.. reports.SelectMany(report => report.Violations).Distinct()
            .OrderBy(violation => violation.Rule).ThenBy(violation => violation.Dependency.Consumer, StringComparer.Ordinal)
            .ThenBy(violation => violation.Dependency.Target, StringComparer.Ordinal)
            .ThenBy(violation => violation.Dependency.Symbol, StringComparer.Ordinal)];
        foreach (var violation in violations) Console.WriteLine("FAIL COUPLING " + Describe(violation));
        foreach (var edge in violations.GroupBy(violation => (violation.Rule, violation.Dependency.Consumer, violation.Dependency.Target)))
            Console.WriteLine($"EDGE {edge.Key.Rule} {edge.Key.Consumer} -> {edge.Key.Target}: {edge.Count()} symbol(s)");
        var dependencies = reports.SelectMany(report => report.Dependencies).Distinct().ToArray();
        Console.WriteLine($"Coupling dependencies: contract={Count(dependencies, Strength.Contract)}, " +
            $"model={Count(dependencies, Strength.Model)}, intrusive={Count(dependencies, Strength.Intrusive)}; violations={violations.Length}");
        return violations.Length;
    }

    private static int Count(Dependency[] dependencies, Strength strength) => dependencies.Count(dependency => dependency.Strength == strength);

    private static string Describe(Violation violation) =>
        $"{violation.Rule} {violation.Dependency.Strength} {violation.Dependency.Consumer} -> {violation.Dependency.Target} {violation.Dependency.Symbol}";

    private static Project[] Inventory(string root, string directory, Func<string, Kind> classify)
    {
        Project[] projects = [.. Directory.GetFiles(directory, "*.inventory").Order(StringComparer.Ordinal)
            .Select(file => ReadProject(root, File.ReadAllLines(file), classify)).DistinctBy(project => project.Path)];
        return projects.Length > 0 ? projects
            : throw new InvalidOperationException("The build recorded no projects, so the coupling inventory target did not run.");
    }

    private static Project ReadProject(string root, string[] lines, Func<string, Kind> classify)
    {
        string Value(string key) => lines.Single(line => line.StartsWith(key + "=", StringComparison.Ordinal))[(key.Length + 1)..];
        var path = Relative(root, Value("project"));
        var output = Value("assembly");
        var test = string.Equals(Value("test"), "true", StringComparison.OrdinalIgnoreCase);
        string[] sources = [.. lines.Where(line => line.StartsWith("source=", StringComparison.Ordinal)).Select(line => line["source=".Length..])];
        return new(path, Path.GetFileNameWithoutExtension(output), output, test ? Kind.Test : classify(path), sources);
    }

    private static Dictionary<string, Target> Targets(Project[] projects, Dictionary<string, Image> images)
    {
        var targets = new Dictionary<string, Target>(StringComparer.Ordinal);
        foreach (var project in projects)
        {
            var image = images[project.Path];
            if (image.Name != project.Assembly)
                throw new InvalidOperationException($"{project.Output} defines assembly {image.Name}, not {project.Assembly}.");
            if (!targets.TryAdd(project.Assembly, new(project, image)))
                throw new InvalidOperationException($"Two projects build assembly {project.Assembly}.");
        }
        return targets;
    }

    private static IEnumerable<Dependency> References(Project consumer, MetadataReader reader, Dictionary<string, Target> targets)
    {
        foreach (var handle in reader.TypeReferences)
            if (Locate(reader, handle, consumer, targets) is { } target)
            {
                var name = ReferenceName(reader, handle);
                var exposed = TypeExposed(target.Image.Reader, target.Image.Find(name));
                yield return Edge(consumer, target, exposed ? ExposedStrength(target.Project.Kind) : Strength.Intrusive, name);
            }
        foreach (var handle in reader.MemberReferences)
            if (HiddenMember(reader, handle, consumer, targets) is { } dependency) yield return dependency;
        foreach (var method in UnsafeAccessors(reader))
            yield return new(consumer.Assembly, consumer.Kind, UnsafeAccessor, null, Strength.Intrusive, method);
    }

    private static Strength ExposedStrength(Kind kind) => kind is Kind.Abstraction or Kind.WireContract ? Strength.Contract : Strength.Model;

    private static Dependency Edge(Project consumer, Target target, Strength strength, string symbol) =>
        new(consumer.Assembly, consumer.Kind, target.Project.Assembly, target.Project.Kind, strength, symbol);

    // The inventoried project that defines a referenced type, or null for the consumer itself and outside assemblies.
    private static Target? Locate(MetadataReader reader, TypeReferenceHandle handle, Project consumer, Dictionary<string, Target> targets)
    {
        if (ReferenceAssembly(reader, handle) is not { } assembly || assembly == consumer.Assembly
            || !targets.TryGetValue(assembly, out var target)) return null;
        return target.Project.Kind != Kind.Test ? target
            : throw new InvalidOperationException($"Production project {consumer.Path} references test project {target.Project.Path}.");
    }

    // A member reached through InternalsVisibleTo on an otherwise public type is intrusive.
    private static Dependency? HiddenMember(MetadataReader reader, MemberReferenceHandle handle, Project consumer, Dictionary<string, Target> targets)
    {
        var member = reader.GetMemberReference(handle);
        if (ParentType(reader, member.Parent) is not { } parent || Locate(reader, parent, consumer, targets) is not { } target) return null;
        var type = ReferenceName(reader, parent);
        var name = reader.GetString(member.Name);
        var field = member.GetKind() == MemberReferenceKind.Field;
        var signature = field ? member.DecodeFieldSignature(SignatureText.Instance, null)
            : SignatureText.Render(member.DecodeMethodSignature(SignatureText.Instance, null));
        return target.Image.MemberExposed(type, name, field, signature) ? null : Edge(consumer, target, Strength.Intrusive, type + "::" + name);
    }

    private static TypeReferenceHandle? ParentType(MetadataReader reader, EntityHandle parent)
    {
        if (parent.Kind == HandleKind.TypeReference) return (TypeReferenceHandle)parent;
        return parent.Kind == HandleKind.TypeSpecification ? GenericDefinition(reader, (TypeSpecificationHandle)parent) : null;
    }

    // A member of a generic instantiation names its type through a specification: GENERICINST (CLASS|VALUETYPE) type.
    private static TypeReferenceHandle? GenericDefinition(MetadataReader reader, TypeSpecificationHandle handle)
    {
        var blob = reader.GetBlobReader(reader.GetTypeSpecification(handle).Signature);
        if (blob.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance) return null;
        blob.ReadSignatureTypeCode();
        var type = blob.ReadTypeHandle();
        return type.Kind == HandleKind.TypeReference ? (TypeReferenceHandle)type : null;
    }

    private static IEnumerable<string> UnsafeAccessors(MetadataReader reader)
    {
        foreach (var handle in reader.CustomAttributes)
        {
            var attribute = reader.GetCustomAttribute(handle);
            if (attribute.Parent.Kind != HandleKind.MethodDefinition || AttributeType(reader, attribute.Constructor) != UnsafeAccessorAttribute)
                continue;
            var method = reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Parent);
            yield return DefinitionName(reader, method.GetDeclaringType()) + "::" + reader.GetString(method.Name);
        }
    }

    private static string? AttributeType(MetadataReader reader, EntityHandle constructor) =>
        constructor.Kind == HandleKind.MemberReference
        && reader.GetMemberReference((MemberReferenceHandle)constructor).Parent is { Kind: HandleKind.TypeReference } parent
            ? ReferenceName(reader, (TypeReferenceHandle)parent) : null;

    // One source file compiled into two production assemblies couples them through shared implementation.
    private static IEnumerable<Dependency> SharedSources(string root, Project[] production)
    {
        var compiled = production.SelectMany(project => project.Sources.Where(source => InRoot(root, source))
            .Select(source => (Source: source, Project: project))).GroupBy(pair => pair.Source, StringComparer.Ordinal);
        foreach (var group in compiled)
        {
            Project[] owners = [.. group.Select(pair => pair.Project).DistinctBy(project => project.Assembly)
                .OrderBy(project => project.Assembly, StringComparer.Ordinal)];
            if (owners.Length > 1)
                yield return new(owners[0].Assembly, owners[0].Kind, string.Join(" + ", owners.Skip(1).Select(project => project.Assembly)),
                    null, Strength.Intrusive, SharedSource + " " + Relative(root, group.Key));
        }
    }

    // Reflection over non-public members bypasses every declared surface; the reflected type is not visible to this scan.
    private static IEnumerable<Dependency> ReflectionSites(string root, Project[] production) =>
        production.SelectMany(project => project.Sources.Where(source => InRoot(root, source) && File.Exists(source))
            .SelectMany(source => File.ReadLines(source).Select((line, index) => (Line: line, Number: index + 1))
                .Where(entry => entry.Line.Contains(NonPublicReflection, StringComparison.Ordinal))
                .Select(entry => new Dependency(project.Assembly, project.Kind, Reflection, null, Strength.Intrusive,
                    $"{Relative(root, source)}:{entry.Number}"))));

    private static bool InRoot(string root, string path) => !Relative(root, path).StartsWith("../", StringComparison.Ordinal);

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    // MSBuild reports physical paths, so symbolic links in the root (such as macOS /var and /tmp) are resolved first.
    internal static string RealPath(string path)
    {
        var full = Path.GetFullPath(path);
        var current = Path.GetPathRoot(full) ?? throw new InvalidOperationException("No filesystem root for " + full);
        foreach (var part in full[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (new DirectoryInfo(current).ResolveLinkTarget(returnFinalTarget: true) is { } target) current = target.FullName;
        }
        return current;
    }

    private static string ReferenceName(MetadataReader reader, TypeReferenceHandle handle)
    {
        var type = reader.GetTypeReference(handle);
        var name = reader.GetString(type.Name);
        if (type.ResolutionScope.Kind == HandleKind.TypeReference)
            return ReferenceName(reader, (TypeReferenceHandle)type.ResolutionScope) + "/" + name;
        var space = reader.GetString(type.Namespace);
        return space.Length == 0 ? name : space + "." + name;
    }

    private static string? ReferenceAssembly(MetadataReader reader, TypeReferenceHandle handle)
    {
        var scope = reader.GetTypeReference(handle).ResolutionScope;
        if (scope.Kind == HandleKind.TypeReference) return ReferenceAssembly(reader, (TypeReferenceHandle)scope);
        return scope.Kind == HandleKind.AssemblyReference
            ? reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name) : null;
    }

    private static string DefinitionName(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var type = reader.GetTypeDefinition(handle);
        var name = reader.GetString(type.Name);
        var outer = type.GetDeclaringType();
        if (!outer.IsNil) return DefinitionName(reader, outer) + "/" + name;
        var space = reader.GetString(type.Namespace);
        return space.Length == 0 ? name : space + "." + name;
    }

    // Public and protected surface is exposed; internal and private surface is reachable only intrusively.
    private static bool TypeExposed(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var type = reader.GetTypeDefinition(handle);
        var outer = type.GetDeclaringType();
        return (type.Attributes & TypeAttributes.VisibilityMask) is TypeAttributes.Public or TypeAttributes.NestedPublic
                or TypeAttributes.NestedFamily or TypeAttributes.NestedFamORAssem
            && (outer.IsNil || TypeExposed(reader, outer));
    }

    private static bool Exposed(MethodAttributes access) => access is MethodAttributes.Public or MethodAttributes.Family or MethodAttributes.FamORAssem;

    private static bool Exposed(FieldAttributes access) => access is FieldAttributes.Public or FieldAttributes.Family or FieldAttributes.FamORAssem;

    private sealed class Image : IDisposable
    {
        private readonly PEReader file;
        private readonly Dictionary<string, TypeDefinitionHandle> types = new(StringComparer.Ordinal);

        public Image(string path)
        {
            file = new PEReader(ImmutableArray.Create(File.ReadAllBytes(path)));
            Reader = file.GetMetadataReader();
            Name = Reader.GetString(Reader.GetAssemblyDefinition().Name);
            foreach (var handle in Reader.TypeDefinitions) types[DefinitionName(Reader, handle)] = handle;
        }

        public MetadataReader Reader { get; }
        public string Name { get; }

        public TypeDefinitionHandle Find(string name) =>
            types.TryGetValue(name, out var handle) ? handle : throw new InvalidOperationException($"{Name} does not define {name}.");

        // Searches the referenced type, then its base types in the same assembly, for the exact member signature.
        public bool MemberExposed(string type, string name, bool field, string signature)
        {
            for (var handle = Find(type); !handle.IsNil; handle = BaseDefinition(handle))
                if ((field ? FieldExposed(handle, name, signature) : MethodExposed(handle, name, signature)) is { } exposed) return exposed;
            throw new InvalidOperationException($"{Name} does not define {type}::{name} {signature}.");
        }

        private bool? FieldExposed(TypeDefinitionHandle handle, string name, string signature) => Reader.GetTypeDefinition(handle).GetFields()
            .Select(Reader.GetFieldDefinition)
            .Where(field => Reader.StringComparer.Equals(field.Name, name) && field.DecodeSignature(SignatureText.Instance, null) == signature)
            .Select(field => (bool?)Exposed(field.Attributes & FieldAttributes.FieldAccessMask)).FirstOrDefault();

        private bool? MethodExposed(TypeDefinitionHandle handle, string name, string signature) => Reader.GetTypeDefinition(handle).GetMethods()
            .Select(Reader.GetMethodDefinition)
            .Where(method => Reader.StringComparer.Equals(method.Name, name)
                && SignatureText.Render(method.DecodeSignature(SignatureText.Instance, null)) == signature)
            .Select(method => (bool?)Exposed(method.Attributes & MethodAttributes.MemberAccessMask)).FirstOrDefault();

        private TypeDefinitionHandle BaseDefinition(TypeDefinitionHandle handle)
        {
            var baseType = Reader.GetTypeDefinition(handle).BaseType;
            return !baseType.IsNil && baseType.Kind == HandleKind.TypeDefinition ? (TypeDefinitionHandle)baseType : default;
        }

        public void Dispose() => file.Dispose();
    }

    // Renders signatures to text so a reference's signature compares equal to its definition's across assemblies.
    private sealed class SignatureText : ISignatureTypeProvider<string, object?>
    {
        public static readonly SignatureText Instance = new();

        public static string Render(MethodSignature<string> signature) =>
            $"{signature.GenericParameterCount}:{signature.ReturnType}({string.Join(",", signature.ParameterTypes)})";

        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', shape.Rank - 1) + "]";
        public string GetByReferenceType(string elementType) => elementType + "&";
        public string GetFunctionPointerType(MethodSignature<string> signature) => "method " + Render(signature);
        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) =>
            genericType + "<" + string.Join(",", typeArguments) + ">";
        public string GetGenericMethodParameter(object? genericContext, int index) =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"!!{index}");
        public string GetGenericTypeParameter(object? genericContext, int index) =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"!{index}");
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) =>
            $"{unmodifiedType} {(isRequired ? "modreq" : "modopt")}({modifier})";
        public string GetPinnedType(string elementType) => elementType;
        public string GetPointerType(string elementType) => elementType + "*";
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetSZArrayType(string elementType) => elementType + "[]";
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => DefinitionName(reader, handle);
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => ReferenceName(reader, handle);
        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
    }

    // The fixture: one case of every strength and rule, plus a contract control, a stable-model control and a test project.
    private const string MachineSource = """
        public static class Machine
        {
            public static int Run(Port port, Frame frame) =>
                new Solver().Step() + new Solver().Poke() + new Secret().Value() + Helper.One() + SharedRule.Apply() + (port is null || frame is null ? 0 : 1);

            public static int Hidden() => typeof(Solver).GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Length;

            [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = "Poke")]
            public static extern int Poke(Solver solver);
        }
        """;

    internal static async Task CanaryAsync(string work)
    {
        var root = Directory.CreateDirectory(Path.Combine(work, "coupling-canary")).FullName;
        var inventory = Path.Combine(work, "coupling-canary-inventory");
        var targets = Path.Combine(work, "coupling-canary.targets");
        await File.WriteAllTextAsync(targets, "<Project>\n" + InventoryTarget(inventory) + "\n</Project>\n");
        WriteFixture(root);
        await MaintainabilityGate.CompileAsync(root, new("coupling canary", ["build", "Fixture.slnx"], Coupling: true), targets, inventory);
        var report = Analyse(root, inventory, FixtureKind);
        string[] actual = [.. report.Violations.Select(Describe).Order(StringComparer.Ordinal)];
        var controls = report.Dependencies.Any(dependency => dependency is { Strength: Strength.Contract, Symbol: "Fixture.Port" })
            && report.Dependencies.Any(dependency => dependency is { Strength: Strength.Model, Symbol: "Fixture.Helper" });
        if (!actual.SequenceEqual(ExpectedFixture().Order(StringComparer.Ordinal)) || !controls
            || report.Excluded is not ["Fixture.Tests/Fixture.Tests.csproj"])
            throw new InvalidOperationException("The coupling canary did not produce exactly its expected findings:\n" + string.Join('\n', actual));
        Console.WriteLine("PASS coupling canary reported every strength and rule; controls clean; test project excluded");
    }

    private static IEnumerable<string> ExpectedFixture()
    {
        var reflectionLine = Array.FindIndex(("namespace Fixture;\n" + MachineSource).Split('\n'),
            line => line.Contains(NonPublicReflection, StringComparison.Ordinal)) + 1;
        yield return "SiblingElement Model Fixture.ElementA -> Fixture.ElementB Fixture.B";
        yield return "Intrusive Intrusive Fixture.Host -> Fixture.Engine Fixture.Secret";
        yield return "Intrusive Intrusive Fixture.Host -> Fixture.Engine Fixture.Solver::Poke";
        yield return "Intrusive Intrusive Fixture.Engine -> Fixture.Host " + SharedSource + " Fixture.Engine/Shared.cs";
        yield return "Intrusive Intrusive Fixture.Host -> " + Reflection + " Fixture.Host/Host.cs:" +
            reflectionLine.ToString(System.Globalization.CultureInfo.InvariantCulture);
        yield return "Intrusive Intrusive Fixture.Host -> " + UnsafeAccessor + " Fixture.Machine::Poke";
        yield return "ElementBoundary Contract Fixture.ElementA -> Fixture.Wire Fixture.Frame";
        yield return "UnbalancedModel Model Fixture.Host -> Fixture.Engine Fixture.Solver";
    }

    private static Kind FixtureKind(string path) => Path.GetFileNameWithoutExtension(path) switch
    {
        "Fixture.Abstractions" => Kind.Abstraction,
        "Fixture.Wire" => Kind.WireContract,
        "Fixture.Library" => Kind.Tool,
        "Fixture.Engine" or "Fixture.Host" => Kind.Engine,
        "Fixture.ElementA" or "Fixture.ElementB" => Kind.Element,
        _ => throw new InvalidOperationException("Undeclared fixture project " + path)
    };

    private static void WriteFixture(string root)
    {
        FixtureProject(root, "Fixture.Abstractions", [], "", "public sealed class Port { }");
        FixtureProject(root, "Fixture.Wire", [], "", "public sealed class Frame { }");
        FixtureProject(root, "Fixture.Library", [], "", "public static class Helper { public static int One() => 1; }");
        FixtureProject(root, "Fixture.Engine", [],
            """<ItemGroup><InternalsVisibleTo Include="Fixture.Host" /><InternalsVisibleTo Include="Fixture.Tests" /></ItemGroup>""",
            "public sealed class Solver { public int Step() => 1; internal int Poke() => 2; }\ninternal sealed class Secret { public int Value() => 3; }");
        File.WriteAllText(Path.Combine(root, "Fixture.Engine", "Shared.cs"),
            "namespace Fixture;\ninternal static class SharedRule { public static int Apply() => 4; }\n");
        FixtureProject(root, "Fixture.Host", ["Fixture.Abstractions", "Fixture.Wire", "Fixture.Library", "Fixture.Engine"],
            """<ItemGroup><Compile Include="../Fixture.Engine/Shared.cs" /></ItemGroup>""", MachineSource);
        FixtureProject(root, "Fixture.ElementB", ["Fixture.Abstractions"], "",
            "public static class B { public static int Value() => 1; public static Port? Make() => null; }");
        FixtureProject(root, "Fixture.ElementA", ["Fixture.Abstractions", "Fixture.Wire", "Fixture.ElementB"], "",
            "public static class A { public static int Use(Port port, Frame frame) => B.Value() + (port is null || frame is null ? 0 : 1); }");
        FixtureProject(root, "Fixture.Tests", ["Fixture.Engine"], "<PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>",
            "public static class Probe { public static int Run() => new Secret().Value() + new Solver().Poke(); }");
        var projects = Directory.GetDirectories(root).Select(Path.GetFileName).Order(StringComparer.Ordinal)
            .Select(name => $"  <Project Path=\"{name}/{name}.csproj\" />\n");
        File.WriteAllText(Path.Combine(root, "Fixture.slnx"), "<Solution>\n" + string.Concat(projects) + "</Solution>\n");
    }

    private static void FixtureProject(string root, string name, string[] references, string extra, string source)
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        var items = string.Concat(references.Select(reference => $"<ProjectReference Include=\"../{reference}/{reference}.csproj\" />"));
        File.WriteAllText(Path.Combine(directory, name + ".csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable></PropertyGroup>
              <ItemGroup>{items}</ItemGroup>
              {extra}
            </Project>
            """);
        File.WriteAllText(Path.Combine(directory, name.Split('.')[1] + ".cs"), "namespace Fixture;\n" + source + "\n");
    }
}
