using CuriousContraptions.E2eRunner;

namespace CuriousContraptions.TestRound;

/// <summary>Builds and runs the C# test projects. Exit code 0: every test ran once and passed. 1: the round failed. 2: it was refused.</summary>
internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        try
        {
            var deferral = new Deferral(BrowserDeferral.RunnerTestsProgram, BrowserDeferral.RunnerTestMethods);
            var result = await BuiltRound.RunAsync(RoundOptions.Parse(args), deferral, Limits.Usual, Console.Out).ConfigureAwait(false);
            return result.Passed ? 0 : 1;
        }
        catch (RoundRefusedException refusal)
        {
            await Console.Error.WriteLineAsync(refusal.Message).ConfigureAwait(false);
            return 2;
        }
    }
}
