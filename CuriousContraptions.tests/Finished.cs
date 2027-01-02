namespace CuriousContraptions.Tests;

/// <summary>Work that must be over when the call that started it returns, because the stand-in for the browser or the worker answers at
/// once. Work that is still under way fails the test here and is not waited for; a failure of the work itself is thrown as it was.</summary>
internal static class Finished
{
    internal static void Work(Task work)
    {
        if (work.IsCompleted) work.GetAwaiter().GetResult();
        else throw StillUnderWay();
    }

    internal static T Value<T>(Task<T> work)
    {
        if (work.IsCompleted) return work.GetAwaiter().GetResult();
        throw StillUnderWay();
    }

    private static Xunit.Sdk.XunitException StillUnderWay() => new("The work is still under way; it had to end within the call that started it.");
}
