using System.Diagnostics;

namespace CuriousContraptions.Tests;

/// <summary>The files of the repository under test. Linked into tools/CodeGate.Tests, which has no Godot project to ask for its folder.</summary>
internal static class RepositoryFiles
{
    public static readonly string Root = FindRoot();

    // Build outputs, never repository inputs.
    private static readonly string[] OutputDirectoryNames = ["bin", "obj", ".godot", "node_modules", "AppBundle", "TestResults"];

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "CuriousContraptions.slnx"))) return directory.FullName;
        throw new InvalidOperationException("The repository root (CuriousContraptions.slnx) is not above the test output.");
    }

    /// <summary>Every repository file: in a git checkout, tracked plus untracked-but-not-ignored files; in the hook's
    /// index snapshot (no .git), every file except build outputs and nested repositories.</summary>
    public static string[] All()
    {
        if (!File.Exists(Path.Combine(Root, ".git")) && !Directory.Exists(Path.Combine(Root, ".git"))) return Walk(Root).ToArray();
        return ListTracked().Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(path => File.Exists(Path.Combine(Root, path))).Distinct().ToArray();
    }

    private static IEnumerable<string> Walk(string directory)
    {
        foreach (var file in Directory.EnumerateFiles(directory))
            yield return Path.GetRelativePath(Root, file).Replace('\\', '/');
        foreach (var child in Directory.EnumerateDirectories(directory))
        {
            if (OutputDirectoryNames.Contains(Path.GetFileName(child), StringComparer.Ordinal) || Path.GetFileName(child) == ".git") continue;
            if (File.Exists(Path.Combine(child, ".git")) || Directory.Exists(Path.Combine(child, ".git"))) continue;
            foreach (var file in Walk(child)) yield return file;
        }
    }

    private static string ListTracked()
    {
        string[] arguments = ["-C", Root, "ls-files", "-z", "--cached", "--others", "--exclude-standard"];
        var start = new ProcessStartInfo("git", arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start git.");
        var output = process.StandardOutput.ReadToEnd();
        var errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {errors}");
        return output;
    }
}
