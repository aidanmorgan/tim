using CuriousContraptions.E2eRunner;

namespace CuriousContraptions.TestRound;

/// <summary>Builds and runs the C# test projects. Exit code 0: every test ran once and passed, or has a usable earlier pass. 1: the round
/// failed. 2: it was refused. With --passed 0 is yes, 3 is no, and 1 means that there is no answer; a failed build of this tool ends
/// with 1 too.</summary>
internal static class Program
{
    private const int NotPassed = 3;

    public static async Task<int> Main(string[] args)
    {
        try
        {
            var deferral = new Deferral(BrowserDeferral.RunnerTestsProgram, BrowserDeferral.RunnerTestMethods);
            var options = RoundOptions.Parse(args);
            if (options.AsksOnly)
                return await PassRecord.OpenAsync(options, RunSetup.ReadAsync, Console.Out).ConfigureAwait(false) is not { } passes ? 1
                    : await passes.AlreadyPassedAsync().ConfigureAwait(false) ? 0 : NotPassed;
            var result = await BuiltRound.RunAsync(options, RunSetup.ReadAsync, deferral, Limits.Usual, Console.Out).ConfigureAwait(false);
            return result.Passed ? 0 : 1;
        }
        catch (RoundRefusedException refusal)
        {
            await Console.Error.WriteLineAsync(refusal.Message).ConfigureAwait(false);
            return 2;
        }
    }
}
