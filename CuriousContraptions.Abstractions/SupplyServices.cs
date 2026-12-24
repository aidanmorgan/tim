using System;
using CuriousContraptions.Abstractions.Electrical;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions.Gpu;

public interface ISupplyTopology
{
    IReadOnlyList<SupplyNodeDeclaration> Nodes { get; }
    IReadOnlyList<SupplyEdge> Edges { get; }
    ElectricalSourceId[] UpstreamSources(SupplyNodeId target);
}

/// <summary>Why one more edge does not fit a supply graph, and the nodes that make it so: the present supplier for
/// <see cref="SupplyTopologyRefusal.InputSupplied"/> and <see cref="SupplyTopologyRefusal.DuplicateConnection"/>, the loop for
/// <see cref="SupplyTopologyRefusal.NonmonotoneFeedback"/>, the consumer that would be reached for
/// <see cref="SupplyTopologyRefusal.DriveStores"/>, <see cref="SupplyTopologyRefusal.ConsumerSources"/> and
/// <see cref="SupplyTopologyRefusal.StoreRouteTarget"/>, and none for an edge no graph admits.</summary>
public readonly record struct SupplyEdgeRefusal(SupplyTopologyRefusal Reason, ImmutableArray<SupplyNodeId> Nodes);

/// <summary>A supply graph that grows edge by edge under the one set of supply laws. An edge that does not fit one graph fits no larger
/// one, so a whole graph is admitted exactly when each of its edges fits the graph of those before it.</summary>
public interface ISupplyAdmission
{
    /// <summary>Why <paramref name="edge"/> does not fit the present graph; null when it fits. The graph does not change.</summary>
    SupplyEdgeRefusal? Refusal(SupplyEdge edge);
    /// <summary>Adds an edge that <see cref="Refusal"/> admits.</summary>
    void Add(SupplyEdge edge);
}

public interface ISupplyQueries
{
    ISupplyTopology CreateTopology(SupplyNodeDeclaration[] nodes, SupplyEdge[] edges);
    /// <summary>A graph of these nodes without an edge, to be grown.</summary>
    ISupplyAdmission CreateAdmission(IReadOnlyList<SupplyNodeDeclaration> nodes);
}

/// <summary>Why a supply graph is refused. <see cref="DriveStores"/>: a drive two store nodes can reach (D2).
/// <see cref="StoreRouteTarget"/>: a storage, continuous-work or standing-draw consumer a store node can reach (D2).
/// <see cref="ConsumerSources"/>: a storage, continuous-work or standing-draw consumer two sources can reach (D5).
/// <see cref="StandingDrawSource"/>: a standing-draw binding whose source is not the source its consumer's route reaches (D5).
/// <see cref="LogicInputsExceeded"/>: a logic node declaring more than <see cref="LogicGateRoutes.MaximumInputs"/> inputs.
/// <see cref="DuplicateConnection"/>: an edge the graph already has.</summary>
public enum SupplyTopologyRefusal : byte
{
    InvalidConnection, InputSupplied, NonmonotoneFeedback, DriveStores, StoreRouteTarget, StandingDrawSource, LogicInputsExceeded,
    ConsumerSources, DuplicateConnection
}
public sealed class SupplyTopologyException : ArgumentException
{
    public SupplyTopologyRefusal Reason { get; }
    public SupplyTopologyException(SupplyTopologyRefusal reason, string message) : base(message) => Reason = reason;

    /// <summary>How many part ids a feedback refusal names before it counts the remainder.</summary>
    private const int LoopPartsNamed = 4;

    /// <summary>The words for a loop that cannot settle, naming its parts in identity order.</summary>
    public static string LoopMessage(IReadOnlyList<GpuBodyId> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var named = string.Join(", ", parts.Take(LoopPartsNamed).Select(owner => owner.Value));
        var rest = parts.Count > LoopPartsNamed ? $" and {parts.Count - LoopPartsNamed} more." : ".";
        return $"Break the wire loop through parts {named}{rest} This gate's output cannot feed its own inputs.";
    }
}
