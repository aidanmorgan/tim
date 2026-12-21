using System;

namespace CuriousContraptions.Gpu;

/// <summary>The source reservation (Multi-Domain §1): once per tick, one proportional rule shares a source's tick budget,
/// min(P × the tick's duration, its balance), among its request lanes (storage charging, electrically fed airflow and each drive).
/// Reservations are entitlements only; the simulation's balance owner commits accepted payments.</summary>
public static class ElectricalSupply
{
    public static void Reserve(ElectricalEnable enabled, float available,
        ReadOnlySpan<float> requests, Span<float> grants)
    {
        if (!ClosedSet.IsDefined(enabled) || !float.IsFinite(available) || available < 0 ||
            requests.Length != grants.Length || requests.Overlaps(grants))
            throw new ArgumentException("Invalid finite electrical reservation.");
        // Admit the entire input before output mutation, including disabled-source controls.
        foreach (var request in requests)
            if (!float.IsFinite(request) || request < 0)
                throw new ArgumentException("Invalid electrical request.");
        ProportionalAllocation.Grant(requests, enabled == ElectricalEnable.Enabled ? available : 0f, grants);
    }
}
