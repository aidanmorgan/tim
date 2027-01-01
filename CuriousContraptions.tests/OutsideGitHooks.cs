using System.Runtime.CompilerServices;

namespace CuriousContraptions.Tests;

/// <summary>Git tells the programs of its hooks which repository they serve: GIT_DIR, GIT_INDEX_FILE and others. The check of a commit runs
/// tests in such a hook. A test that makes a repository of its own would then change the real one, whatever folder it names.</summary>
internal static class OutsideGitHooks
{
    /// <summary>Runs before any test and for every program that a test starts. All of Git's variables go: `git rev-parse --local-env-vars`
    /// names those of the repository, and the others bring in the settings of a person. Linked into each test program that starts Git.</summary>
    [ModuleInitializer]
    internal static void ForgetTheRepositoryOfTheHook()
    {
        foreach (var name in Inherited()) Environment.SetEnvironmentVariable(name, null);
    }

    internal static string[] Inherited() =>
        [.. Environment.GetEnvironmentVariables().Keys.Cast<string>().Where(name => name.StartsWith("GIT_", StringComparison.Ordinal))];
}
