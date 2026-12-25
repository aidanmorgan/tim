using System;
using System.Collections.Generic;

namespace CuriousContraptions.Gpu;

/// <summary>The physical requests of one tick: those the last tick latched and those the tick's scheduled stage latched, one per target,
/// earliest first. The physical stage then clears them, so each is taken once.</summary>
public static class PhysicalRequestComposition
{
    public static PhysicalRequestInput[] Compose(IActivationProgram network, PhysicsActivationRead committed)
    {
        // A tick without a latched request allocates nothing.
        if (!AnyLatchedRequest(network, committed)) return [];
        var requests = new Dictionary<PhysicalRequestTarget, PhysicalRequestInput>();
        foreach (var node in network.Nodes)
        {
            if (node.Kind != ActivationNodeKind.PhysicalRequest) continue;
            for (var i = 0; i < committed.Count; i++)
            {
                var latch = committed[i];
                if (latch.Node != node.Id || latch.Phase != ActivationPhase.Latched) continue;
                var request = new PhysicalRequestInput(node.RequestTarget, node.RequestOperation!.Value, latch.Occurrence);
                if (!requests.TryGetValue(node.RequestTarget, out var prior) || Earlier(request.Occurrence, prior.Occurrence))
                    requests[node.RequestTarget] = request;
            }
        }
        var ordered = new PhysicalRequestInput[requests.Count];
        requests.Values.CopyTo(ordered, 0);
        Array.Sort(ordered, RequestOrder);
        return ordered;
    }

    /// <summary>Occurrence time, emitter, cause body and collider, then the target's kind and identity: a total order, since
    /// each target holds one request. A comparison, not a LINQ ordering: <c>ThenBy</c> dispatches a generic virtual method, whose
    /// runtime cache a full collection discards (ENGINE-SUPPLY-DEMAND run log E12).</summary>
    private static int RequestOrder(PhysicalRequestInput a, PhysicalRequestInput b)
    {
        var order = a.Occurrence.Time.CompareTo(b.Occurrence.Time);
        if (order == 0) order = a.Occurrence.Emitter.Value.CompareTo(b.Occurrence.Emitter.Value);
        if (order == 0) order = a.Occurrence.Cause.Body.Value.CompareTo(b.Occurrence.Cause.Body.Value);
        if (order == 0) order = a.Occurrence.Cause.Collider.Value.CompareTo(b.Occurrence.Cause.Collider.Value);
        if (order == 0) order = Comparer<PhysicalRequestTargetKind>.Default.Compare(a.Target.Kind, b.Target.Kind);
        if (order == 0) order = a.Target.Retention.Value.CompareTo(b.Target.Retention.Value);
        if (order == 0) order = a.Target.Actuator.Value.CompareTo(b.Target.Actuator.Value);
        return order != 0 ? order : a.Target.GasStore.Value.CompareTo(b.Target.GasStore.Value);
    }

    private static bool AnyLatchedRequest(IActivationProgram network, PhysicsActivationRead committed)
    {
        foreach (var node in network.Nodes)
        {
            if (node.Kind != ActivationNodeKind.PhysicalRequest) continue;
            for (var i = 0; i < committed.Count; i++)
                if (committed[i].Node == node.Id && committed[i].Phase == ActivationPhase.Latched) return true;
        }
        return false;
    }

    private static bool Earlier(ActivationOccurrence a, ActivationOccurrence b)
    {
        var time = a.Time.CompareTo(b.Time);
        if (time != 0) return time < 0;
        var emitter = a.Emitter.Value.CompareTo(b.Emitter.Value);
        if (emitter != 0) return emitter < 0;
        var body = a.Cause.Body.Value.CompareTo(b.Cause.Body.Value);
        return body != 0 ? body < 0 : a.Cause.Collider.Value < b.Cause.Collider.Value;
    }
}
