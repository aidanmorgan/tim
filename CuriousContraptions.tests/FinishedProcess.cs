using System.Diagnostics;

namespace CuriousContraptions.Tests;

/// <summary>A child process that a test starts, feeds and reads to its end: its exit code and both of its streams.</summary>
internal sealed record FinishedProcess(int ExitCode, string Output, string Errors)
{
    /// <summary>A program that does not end within the limit, where there is one, is stopped and fails the test.</summary>
    internal static async Task<FinishedProcess> RunAsync(ProcessStartInfo start, string? input = null, TimeSpan? limit = null)
    {
        using var process = Start(start, takesInput: input is not null);
        return await FinishAsync(process, input, limit, TestContext.Current.CancellationToken);
    }

    internal static Process Start(ProcessStartInfo start, bool takesInput)
    {
        start.RedirectStandardInput = takesInput;
        start.RedirectStandardOutput = start.RedirectStandardError = true;
        start.UseShellExecute = false;
        return Process.Start(start) ?? throw new InvalidOperationException($"{start.FileName} could not be started; the test needs it.");
    }

    /// <summary>Feeds and reads a program that <see cref="Start"/> started. The limit covers the input, the run and the output. Whatever
    /// ends the wait early, the program and its children are stopped before this returns. A child whose parent has already ended cannot be
    /// found any more: it runs on, but does not hold the wait.</summary>
    internal static async Task<FinishedProcess> FinishAsync(Process process, string? input, TimeSpan? limit, CancellationToken cancellation)
    {
        // Read from the start: a program whose output nobody takes stops reading its input.
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        var exchange = ExchangeAsync(process, input, output, errors);
        try { return await exchange.WaitAsync(limit ?? Timeout.InfiniteTimeSpan, cancellation); }
        catch (Exception early)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            // The stop breaks the pipes, which ends these; their errors only follow from it. A child that outlived the program is no longer in
            // its tree and can hold the pipes open, so this wait has the same two ends as the first.
            await Task.WhenAll(exchange, output, errors).WaitAsync(limit ?? Timeout.InfiniteTimeSpan, cancellation)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            if (early is TimeoutException) Assert.Fail($"{process.StartInfo.FileName} {string.Join(' ', process.StartInfo.ArgumentList)} did not finish within {limit}.");
            throw;
        }
    }

    private static async Task<FinishedProcess> ExchangeAsync(Process process, string? input, Task<string> output, Task<string> errors)
    {
        if (input is not null)
        {
            await process.StandardInput.WriteAsync(input.AsMemory(), CancellationToken.None);
            process.StandardInput.Close();
        }
        await process.WaitForExitAsync(CancellationToken.None);
        return new(process.ExitCode, await output, await errors);
    }
}
