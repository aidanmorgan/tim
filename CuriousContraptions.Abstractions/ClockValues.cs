using System;

namespace CuriousContraptions.Gpu;

public readonly record struct RuntimeSessionId(ulong Low, ulong High)
{
    public const int ByteLength = 16;
    public void Validate() { if ((Low | High) == 0) throw new ArgumentException("A runtime session must be nonzero."); }

}
public enum WorkshopRuntimeRole : uint { Browser = 1, Simulation = 2, Animation = 3 }
public readonly record struct PublicationSequence(ulong Value);
/// <summary>A length of time on one clock.</summary>
public readonly record struct ElapsedNanoseconds(long Value)
{
    public void Validate() { if (Value < 0) throw new ArgumentOutOfRangeException(nameof(Value)); }
}
/// <summary>A moment on a thread's own clock. It says nothing to another thread, so no message carries one.</summary>
public readonly record struct MonotonicNanoseconds(long Value)
{
    /// <summary>A reading of the browser's performance.now, which is a number of milliseconds.</summary>
    public static MonotonicNanoseconds FromMilliseconds(double milliseconds)
    {
        const double nanosecondsPerMillisecond = 1_000_000;
        return milliseconds >= 0 && milliseconds < long.MaxValue / nanosecondsPerMillisecond
            ? new((long)Math.Round(milliseconds * nanosecondsPerMillisecond))
            : throw new ArgumentOutOfRangeException(nameof(milliseconds));
    }

    public ElapsedNanoseconds Since(MonotonicNanoseconds earlier) => Value >= earlier.Value
        ? new(checked(Value - earlier.Value))
        : throw new ArgumentException("A clock ran backwards.");
}
