using System;
using System.Collections.Generic;

namespace CuriousContraptions.Simulation;

/// <summary>The ascending order of the numbers that the tick sorts.</summary>
internal readonly struct Ascending : IComparer<int>, IComparer<ulong>
{
    public int Compare(int x, int y) => x.CompareTo(y);
    public int Compare(ulong x, ulong y) => x.CompareTo(y);
}

/// <summary>The sort and the search of the tick's hot paths. The library's own reach their comparer through a delegate or an interface,
/// and in the compiled worker Mono runs those calls in its interpreter, which took a fifth of a tick of a large machine. Here the
/// comparer is a struct type parameter, so the worker's compiler builds each sort whole.</summary>
internal static class Ordering
{
    /// <summary>Sorts <paramref name="items"/>; equal ones keep their order. The caller owns <paramref name="spare"/>, which grows once
    /// to the largest count and is used again.</summary>
    public static void Sort<T, TOrder>(Span<T> items, ref T[] spare, TOrder order) where TOrder : struct, IComparer<T>
    {
        if (spare.Length < items.Length) spare = new T[Math.Max(items.Length, 2 * spare.Length)];
        // Sorted runs of 1, 2, 4, … items are merged pair by pair; a run without a right neighbour waits for the next width.
        for (var width = 1L; width < items.Length; width *= 2)
            for (var start = 0L; start + width < items.Length; start += 2 * width)
                Merge(items.Slice((int)start, (int)Math.Min(2 * width, items.Length - start)), (int)width, spare, order);
    }

    /// <summary>Merges the sorted runs before and from <paramref name="middle"/>.</summary>
    private static void Merge<T, TOrder>(Span<T> items, int middle, Span<T> spare, TOrder order) where TOrder : struct, IComparer<T>
    {
        // Most of what a tick sorts is still in the last tick's order.
        if (order.Compare(items[middle - 1], items[middle]) <= 0) return;
        items[..middle].CopyTo(spare);
        var (left, right) = (0, middle);
        for (var at = 0; left < middle; at++)
            items[at] = right < items.Length && order.Compare(items[right], spare[left]) < 0 ? items[right++] : spare[left++];
    }

    /// <summary>The index of <paramref name="value"/> in ascending <paramref name="items"/> without duplicates, or −1.</summary>
    public static int Search(ReadOnlySpan<uint> items, uint value)
    {
        var (low, high) = (0, items.Length - 1);
        while (low <= high)
        {
            var middle = (int)(((uint)low + (uint)high) / 2);
            if (items[middle] == value) return middle;
            if (items[middle] < value) low = middle + 1;
            else high = middle - 1;
        }
        return -1;
    }
}
