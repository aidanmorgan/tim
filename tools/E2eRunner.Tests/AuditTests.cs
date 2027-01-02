using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>GitHub's audit of the packages (tools/lint/audit.ts), with stand-ins that answer as npm 11.20 and the .NET SDK 10.0.403 do. It only
/// reports, so it ends with 0 whatever it finds.</summary>
public sealed class AuditTests : IDisposable
{
    private const string NpmClean = """echo '{ "vulnerabilities": {}, "metadata": { "vulnerabilities": { "info": 0, "moderate": 0, "critical": 0, "total": 0 } } }'""";
    private const string NpmFound = """echo '{ "metadata": { "vulnerabilities": { "info": 0, "moderate": 2, "critical": 1, "total": 3 } } }'; exit 1""";
    private const string NpmUnreachable = """
        echo '{ "message": "request failed, reason: connect ECONNREFUSED 100%", "error": { "summary": "", "detail": "" } }'
        echo 'npm error audit endpoint returned an error' >&2
        exit 1
        """;
    private const string NuGetClean = """echo '{ "version": 1, "projects": [{ "path": "game.csproj" }] }'""";

    // Two projects use the same package, one of them through another package.
    private const string NuGetFound = """
        cat <<'END'
        { "version": 1, "projects": [
          { "path": "game.csproj", "frameworks": [{ "framework": "net10.0", "topLevelPackages": [
            { "id": "Weak", "resolvedVersion": "1.0.0", "vulnerabilities": [{ "severity": "High", "advisoryurl": "https://example.invalid/1" }] }] }] },
          { "path": "tests.csproj", "frameworks": [{ "framework": "net10.0", "transitivePackages": [
            { "id": "Weak", "resolvedVersion": "1.0.0", "vulnerabilities": [{ "severity": "High", "advisoryurl": "https://example.invalid/1" }] },
            { "id": "Frail", "resolvedVersion": "2.0.0", "vulnerabilities": [{ "severity": "Low", "advisoryurl": "https://example.invalid/2" }] }] }] }] }
        END
        """;
    private const string NuGetUnreachable = "echo 'error: Unable to load the service index.'\necho 'error:   Connection refused'\nexit 1";
    private const string NuGetNotRestored = """echo '{ "version": 1, "problems": [{ "level": "error", "text": "No assets file was found." }], "projects": [{ "path": "game.csproj" }] }'""";

    private readonly CheckScene scene = new();

    private string Report => Path.Combine(scene.Temporary, "report.txt");

    [Fact]
    public async Task WithoutAFaultTheLineIsNoWarning() =>
        Assert.Equal("Known faults in packages. npm: no known fault. NuGet: no known fault. Complete report: the artifact", await LineAsync(NpmClean, NuGetClean));

    [Theory]
    [InlineData(NpmFound, NuGetClean, "npm: 2 moderate, 1 critical. NuGet: no known fault.")]
    [InlineData(NpmClean, NuGetFound, "npm: no known fault. NuGet: 1 high, 1 low.")]
    public async Task AKnownFaultIsAWarningWithTheCountOfEachSeverity(string npm, string nuGet, string expected) =>
        AssertWarns(expected, await LineAsync(npm, nuGet));

    /// <summary>A silent audit would look like one that found nothing. The % is escaped as GitHub asks.</summary>
    [Theory]
    [InlineData(NpmUnreachable, NuGetClean, "npm: the audit did not run (request failed, reason: connect ECONNREFUSED 100%25). NuGet: no known fault.")]
    [InlineData("echo 'npm error broken' >&2; exit 1", NuGetClean, "npm: the audit did not run (npm error broken).")]
    [InlineData("exit 0", NuGetClean, "npm: the audit did not run (npm said nothing.).")]
    [InlineData(NpmFound, NuGetUnreachable, "1 critical. NuGet: the audit did not run (error: Unable to load the service index.).")]
    [InlineData(NpmClean, NuGetNotRestored, "NuGet: the audit did not run (No assets file was found.).")]
    [InlineData(NpmClean, "echo '{ }'", "NuGet: the audit did not run (dotnet named no project.).")]
    public async Task AnAuditThatCouldNotRunIsAWarningWithItsReason(string npm, string nuGet, string expected) =>
        AssertWarns(expected, await LineAsync(npm, nuGet));

    [Fact]
    public async Task TheReportHoldsBothAnswersInFull()
    {
        await LineAsync(NpmUnreachable, NuGetFound);
        var report = await File.ReadAllTextAsync(Report, TestContext.Current.CancellationToken);
        Assert.All(["ECONNREFUSED 100%", "npm error audit endpoint returned an error", "https://example.invalid/2"],
            part => Assert.Contains(part, report, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AReportThatCannotBeWrittenIsAWarning()
    {
        Directory.CreateDirectory(Report);
        AssertWarns("The complete report could not be written (", await LineAsync(NpmClean, NuGetClean));
    }

    /// <summary>A registry that takes the call and then says nothing would otherwise hold GitHub's build until its own limit ends it.</summary>
    [Fact]
    public async Task AnAuditThatNeverAnswersIsEndedAndSaidNotToHaveRun() =>
        AssertWarns("npm: the audit did not run (spawnSync npm ETIMEDOUT).", await LineAsync("exec sleep 30", NuGetClean, "500"));

    public void Dispose() => scene.Dispose();

    private static void AssertWarns(string expected, string line)
    {
        Assert.StartsWith("::warning title=Package audit::", line, StringComparison.Ordinal);
        Assert.Contains(expected, line, StringComparison.Ordinal);
    }

    private async Task<string> LineAsync(string npm, string nuGet, params string[] limit)
    {
        scene.Answer("npm", npm);
        scene.Answer("dotnet", nuGet);
        var (exitCode, output, error) = await scene.RunAsync(scene.Tree, "node",
            [Path.Combine(TestRepository.Root, "tools", "lint", "audit.ts"), Report, "the artifact", .. limit]);
        Assert.True(exitCode == 0, $"{exitCode}: {error}");
        return Assert.Single(output.TrimEnd().Split('\n'));
    }
}
