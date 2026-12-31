using System.Text.Json;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>The list of similar code for a review (npm run similar) with the real jscpd and Git, in a small repository.</summary>
public sealed class SimilarCodeTests : IDisposable
{
    private const string TypeScript = """
        export function settle(rows: readonly { weight: number; height: number }[], limit: number) {
            let total = 0;
            const kept: number[] = [];
            for (const row of rows) {
                const size = row.weight * row.height;
                if (size > limit) continue;
                total += size;
                kept.push(size / 2);
            }
            if (kept.length === 0) throw new Error('empty');
            const middle = kept[Math.floor(kept.length / 2)];
            return { total, middle, share: total / kept.length };
        }

        """;

    private const string CSharp = """
        internal static class Settle
        {
            public static double Share(IReadOnlyList<(double Weight, double Height)> rows, double limit)
            {
                var total = 0.0;
                var kept = new List<double>();
                foreach (var row in rows)
                {
                    var size = row.Weight * row.Height;
                    if (size > limit) continue;
                    total += size;
                    kept.Add(size / 2);
                }
                if (kept.Count == 0) throw new InvalidOperationException("empty");
                return total / kept.Count;
            }
        }

        """;

    private readonly CheckScene scene = new();

    [Theory]
    [InlineData("ts", TypeScript)]
    [InlineData("cs", CSharp)]
    public async Task ACopyWithOtherNamesIsListedAndOldSimilarCodeIsNot(string kind, string code)
    {
        await CreateRepositoryAsync(($"one.{kind}", code), ($"two.{kind}", code));
        // One changed line in old similar code does not make it new.
        Write($"two.{kind}", code.Replace("size / 2", "size / 3", StringComparison.Ordinal));
        var before = await ListAsync();
        Assert.Equal((0, true, false), (before.ExitCode, before.Report.GetProperty("ok").GetBoolean(), before.Report.TryGetProperty("findings", out _)));
        Assert.Empty(Directory.GetFileSystemEntries(scene.Temporary));

        Write($"new copy.{kind}", code.Replace("total", "sum", StringComparison.Ordinal).Replace("kept", "left", StringComparison.Ordinal).Replace("size", "area", StringComparison.Ordinal));
        AssertCopyIsListed(await ListAsync(), kind);
        // It stays listed after its commit, because main does not have it.
        await GitAsync("add", "-A");
        await GitAsync("commit", "-q", "-m", "copy");
        AssertCopyIsListed(await ListAsync(), kind);
    }

    /// <summary>Neither may read as "nothing similar".</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithoutCodeToCompareOrWithoutMainItIsAFault(bool hasMain)
    {
        await CreateRepositoryAsync(hasMain ? ("notes.txt", "none\n") : ("one.ts", TypeScript));
        if (!hasMain) await GitAsync("update-ref", "-d", "refs/remotes/origin/main");
        var (exitCode, report) = await ListAsync();
        Assert.Equal(2, exitCode);
        Assert.False(report.GetProperty("ok").GetBoolean());
        Assert.NotEqual("", Assert.Single(report.GetProperty("faults").EnumerateArray()).GetProperty("reason").GetString());
    }

    public void Dispose() => scene.Dispose();

    private static void AssertCopyIsListed((int ExitCode, JsonElement Report) result, string kind)
    {
        Assert.Equal(0, result.ExitCode);
        // It resembles both old files, which resemble each other too: that pair is not listed. A match may start at a part of the file.
        var findings = result.Report.GetProperty("findings").EnumerateArray().ToArray();
        Assert.All(findings, finding => Assert.StartsWith($"new copy.{kind}:", finding.GetProperty("at").GetString(), StringComparison.Ordinal));
        Assert.Contains(findings, finding => finding.GetProperty("message").GetString()!.StartsWith($"Similar to one.{kind}:1-", StringComparison.Ordinal));
        Assert.Contains($"new copy.{kind}", File.ReadAllText(result.Report.GetProperty("raw").GetString()!), StringComparison.Ordinal);
    }

    private async Task CreateRepositoryAsync(params (string Name, string Content)[] files)
    {
        Directory.CreateSymbolicLink(Path.Combine(scene.Repository, "node_modules"), Path.Combine(TestRepository.Root, "node_modules"));
        Directory.CreateDirectory(Path.Combine(scene.Repository, "tools", "lint"));
        File.Copy(Path.Combine(TestRepository.Root, "tools", "lint", "jscpd.json"), Path.Combine(scene.Repository, "tools", "lint", "jscpd.json"));
        Write(".gitignore", "node_modules\n");
        foreach (var (name, content) in files) Write(name, content);
        await GitAsync("init", "-q", "-b", "main");
        await GitAsync("add", "-A");
        await GitAsync("commit", "-q", "-m", "start");
        await GitAsync("update-ref", "refs/remotes/origin/main", "HEAD");
    }

    private void Write(string name, string content) => File.WriteAllText(Path.Combine(scene.Repository, name), content);

    private async Task<(int ExitCode, JsonElement Report)> ListAsync()
    {
        var (exitCode, output, error) = await scene.RunAsync(scene.Repository, "node", Path.Combine(TestRepository.Root, "tools", "lint", "similar.ts"));
        Assert.True(output.TrimEnd().Split('\n').Length == 1 && output.StartsWith('{'), output + error);
        using var report = JsonDocument.Parse(output);
        return (exitCode, report.RootElement.Clone());
    }

    private async Task GitAsync(params string[] arguments)
    {
        var result = await scene.RunAsync(scene.Repository, "git", arguments);
        Assert.True(result.ExitCode == 0, $"git {string.Join(' ', arguments)}: {result.Output}{result.Error}");
    }
}
