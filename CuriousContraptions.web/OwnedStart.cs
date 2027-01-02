namespace CuriousContraptions.Web;

/// <summary>A start whose caller owns something that has to end if the start fails.</summary>
internal static class OwnedStart
{
    /// <summary>Starts, and ends what is owned if that fails. The start's failure is thrown as it was. If the end fails too, both are
    /// thrown together, the start's first, so that neither hides the other.</summary>
    public static async Task RunAsync(Func<Task> start, Func<ValueTask> end)
    {
        try { await start(); }
        catch (Exception failure)
        {
            try { await end(); }
            catch (Exception second)
            {
                throw new AggregateException("The start failed, and so did the end that followed it.", failure, second);
            }
            throw;
        }
    }
}
