namespace CuriousContraptions.Gpu;

public enum TickRingPreparation { Ready = 0, StorageUnavailable = 1 }

/// <summary>The size of the ring that carries every committed tick to the page and the Animation worker (tick-ring.ts).</summary>
public static class WorkshopTickRing
{
    /// <summary>The page may look this far back: a fifth of a second is longer than any display frame it has to bridge.</summary>
    private const uint HistoryFractionOfSecond = 5;
    /// <summary>Ticks that may be written while a reader copies the oldest one it still wants.</summary>
    private const uint Margin = 7;

    public static int Depth(PulseRate ticks)
    {
        var period = checked(ticks.Denominator * HistoryFractionOfSecond);
        return checked((int)((ticks.Numerator + period - 1) / period + Margin));
    }
}
