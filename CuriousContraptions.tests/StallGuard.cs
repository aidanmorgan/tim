using System.Diagnostics;

namespace CuriousContraptions.Tests;

/// <summary>Ends a wait in which nothing gets on for 30 s; it measures nothing. While the Run's committed tick rises the time begins again,
/// so a slow Mac ends no healthy wait. The Run's tick limit keeps a wait that never comes true finite.</summary>
internal sealed class StallGuard(WorkshopActivationAnimationTests.NativeClient machine)
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    private readonly Stopwatch _still = Stopwatch.StartNew();
    private ulong _tick = machine.Committed.Tick.Value;

    /// <summary>Asked at each look at the page. True once nothing has moved for too long.</summary>
    public bool Stalls()
    {
        var tick = machine.Committed.Tick.Value;
        if (tick > _tick) _still.Restart();
        _tick = tick;
        return _still.Elapsed >= Limit;
    }
}
