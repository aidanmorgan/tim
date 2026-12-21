using System;
using CuriousContraptions.Abstractions.Electrical;
using System.Collections.Generic;

namespace CuriousContraptions.Gpu;

public interface ISupplyTopology
{
    IReadOnlyList<SupplyNodeDeclaration> Nodes { get; }
    IReadOnlyList<SupplyEdge> Edges { get; }
    ElectricalSourceId[] UpstreamSources(SupplyNodeId target);
}

public interface ISupplyQueries
{
    ISupplyTopology CreateTopology(SupplyNodeDeclaration[] nodes, SupplyEdge[] edges);
}

/// <summary>Why a supply graph is refused. <see cref="DriveStores"/>: a drive two store nodes can reach (D2).
/// <see cref="StoreRouteTarget"/>: a storage, continuous-work or standing-draw consumer a store node can reach (D2).
/// <see cref="UnreachableSource"/>: a standing-draw binding naming a source with no PowerIn path to its consumer (D5).</summary>
public enum SupplyTopologyRefusal : byte
{
    InvalidConnection, InputSupplied, NonmonotoneFeedback, DriveStores, StoreRouteTarget, UnreachableSource
}
public sealed class SupplyTopologyException : ArgumentException
{
    public SupplyTopologyRefusal Reason { get; }
    public SupplyTopologyException(SupplyTopologyRefusal reason, string message) : base(message) => Reason = reason;
}
