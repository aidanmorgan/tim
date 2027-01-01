using System.Diagnostics;

namespace CuriousContraptions.Tests;

/// <summary>A child process that a test starts, feeds and reads to its end: its exit code and both of its streams.</summary>
internal sealed record FinishedProcess(int ExitCode, string Output, string Errors)
{
    /// <summary>A program that does not end within the limit, where there is one, is stopped and fails the test.</summary>
    internal static async Task<FinishedProcess> RunAsync(ProcessStartInfo start, string? input = null, TimeSpan? limit = null)
    {
        var cancellation = TestContext.Current.CancellationToken;
        start.RedirectStandardInput = input is not null;
        start.RedirectStandardOutput = start.RedirectStandardError = true;
        start.UseShellExecute = false;
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{start.FileName} could not be started; the test needs it.");
        if (input is not null)
        {
            await process.StandardInput.WriteAsync(input.AsMemory(), cancellation);
            process.StandardInput.Close();
        }
        var output = process.StandardOutput.ReadToEndAsync(cancellation);
        var errors = process.StandardError.ReadToEndAsync(cancellation);
        try { await process.WaitForExitAsync(cancellation).WaitAsync(limit ?? Timeout.InfiniteTimeSpan, cancellation); }
        catch (TimeoutException)
        {
            process.Kill();
            Assert.Fail($"{start.FileName} {string.Join(' ', start.ArgumentList)} did not finish within {limit}.");
        }
        return new(process.ExitCode, await output, await errors);
    }
}
