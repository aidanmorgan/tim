using CuriousContraptions.E2eRunner;

namespace CuriousContraptions.TestRound;

/// <summary>The code a run tests: the commit of its worktree, and whether the files are that commit.</summary>
/// <param name="Top">The top folder of the worktree.</param>
/// <param name="Shared">The Git folder that all worktrees of the repository share.</param>
/// <param name="Clean">The files are exactly the commit. Passes need this.</param>
/// <param name="CodeClean">Nothing but slice records differs from the commit, so a failure or a repeat says something about the commit.</param>
internal sealed record CodeState(string Top, string Shared, string Commit, bool Clean, bool CodeClean)
{
    /// <summary>The state now. An untracked file counts as a change: a build or a test may read it. A rename counts as both of its paths.</summary>
    public static async Task<CodeState> ReadAsync(string folder)
    {
        var lines = (await Processes.GitAsync(folder, "rev-parse", "--path-format=absolute", "--show-toplevel", "--git-common-dir", "HEAD").ConfigureAwait(false)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length != 3) throw new RunnerException(RunnerError.GitFailed, $"git rev-parse gave {lines.Length} answers, not 3");
        // Each entry is two letters, a space and a path from the top folder.
        var changes = (await Processes.GitAsync(folder, "status", "--porcelain", "-z", "--no-renames", "--untracked-files=all").ConfigureAwait(false)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        return new(lines[0], lines[1], lines[2], changes.Length == 0, changes.All(change => CodeComparison.IsUnread(change[3..])));
    }
}

/// <summary>How the code of an earlier commit relates to the code under test, as far as a test result can tell.</summary>
internal enum CodeRelation { Same = 1, Other, Unknown }

/// <summary>Compares earlier commits with the code under test.</summary>
internal sealed class CodeComparison(CodeState state, TextWriter output)
{
    /// <summary>The folders of the slice records. Only the Markdown files directly in them are never read by a build, a test or a harness;
    /// docs/delivery-workflow.md#reused-passes says what a new test that lists the whole tree must do.</summary>
    private static readonly string[] RecordFolders = ["_bmad-output/implementation-artifacts", "_bmad-output/implementation-artifacts/run-logs"];

    private readonly Dictionary<string, IReadOnlyList<string>?> changed = new(StringComparer.Ordinal);

    public async Task<CodeRelation> WithAsync(string commit) =>
        await ChangedAsync(commit).ConfigureAwait(false) is not { } paths ? CodeRelation.Unknown
            : paths.All(IsUnread) ? CodeRelation.Same : CodeRelation.Other;

    /// <summary>The paths that differ, or null when Git cannot say; that is printed once.</summary>
    public async Task<IReadOnlyList<string>?> ChangedAsync(string commit)
    {
        if (changed.TryGetValue(commit, out var known)) return known;
        return changed[commit] = await CompareAsync(commit).ConfigureAwait(false);
    }

    private async Task<string[]?> CompareAsync(string commit)
    {
        try
        {
            return (await Processes.GitAsync(state.Top, "diff", "--no-renames", "--no-ext-diff", "--no-relative", "--name-only", "-z", "--end-of-options", commit, state.Commit, "--")
                .ConfigureAwait(false)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }
        catch (RunnerException error)
        {
            await output.WriteLineAsync($"commit {commit} cannot be compared, so no pass of it is used: {error.Message}").ConfigureAwait(false);
            return null;
        }
    }

    /// <summary>Whether no build, test or harness reads the file.</summary>
    public static bool IsUnread(string path) =>
        path.EndsWith(".md", StringComparison.Ordinal) && RecordFolders.Contains(Path.GetDirectoryName(path), StringComparer.Ordinal);
}
