using System.Reflection;
using System.Runtime;
using System.Runtime.CompilerServices;

namespace CuriousContraptions.Tests;

/// <summary>The allocation guards' one measurement window: the bytes the current thread allocates while fully optimised code runs
/// inside a no-GC region. Two runtime effects otherwise charge allocation-free code (ENGINE-SENSOR-VOLUMES run log E12):
/// <list type="bullet">
/// <item>a background gen-2 collection that overlaps a plain <see cref="GC.GetAllocatedBytesForCurrentThread"/> window charges the
/// unused remainder of the thread's allocation context to that count (several kilobytes in about 0.7 % of windows beside a thread
/// that churns large objects, none with a counted gen-0 collection; 0 of 8000 inside a no-GC region);</item>
/// <item>the assemblies build optimised, so a measured loop starts at tier 0 and its on-stack replacement, compiled on this thread
/// inside the window, allocates (24 B on the first window of an animation loop moved into a lambda; 0 with on-stack replacement or
/// tiering off).</item>
/// </list>
/// The region holds collections off for the window while other threads keep allocating within its budget, and the measured method
/// carries <see cref="MethodImplOptions.AggressiveOptimization"/> and is compiled before the window opens.</summary>
internal static class ThreadAllocations
{
    /// <summary>The region's allocation budget for every thread together (bytes): far beyond what the measured windows allocate.</summary>
    private const long Budget = 16L << 20;

    /// <summary>The bytes this thread allocates while <paramref name="measured"/> runs, with no collection inside the window.
    /// <paramref name="measured"/> must carry <see cref="MethodImplOptions.AggressiveOptimization"/>.</summary>
    public static long During(Action measured)
    {
        Assert.True(measured.Method.MethodImplementationFlags.HasFlag(MethodImplAttributes.AggressiveOptimization),
            "setup precondition: the measured method is compiled fully optimised, so no on-stack replacement runs in the window");
        RuntimeHelpers.PrepareMethod(measured.Method.MethodHandle);
        var allocated = 0L;
        WithoutCollection(() =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            measured();
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        });
        return allocated;
    }

    /// <summary>Runs <paramref name="action"/> inside a no-GC region, for a test that reads several windows itself. A collection
    /// inside the region (its budget exceeded) fails the test: its windows are not clean.</summary>
    public static void WithoutCollection(Action action)
    {
        Assert.True(GC.TryStartNoGCRegion(Budget), "setup precondition: the no-GC region started");
        try
        {
            action();
        }
        catch
        {
            if (GCSettings.LatencyMode == GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
            throw;
        }
        Assert.True(GCSettings.LatencyMode == GCLatencyMode.NoGCRegion,
            "a collection ran inside the no-GC region (its budget was exceeded), so the allocation windows are not clean");
        GC.EndNoGCRegion();
    }
}
