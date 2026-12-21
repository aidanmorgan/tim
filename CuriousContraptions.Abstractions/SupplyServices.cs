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
/// <see cref="StandingDrawSource"/>: a standing-draw binding whose source is not the one source its consumer's route reaches: no
/// PowerIn path from it, or a second source on the route (D5).
/// <see cref="LogicInputsExceeded"/>: a logic node declaring more than <see cref="LogicGateRoutes.MaximumInputs"/> inputs.</summary>
public enum SupplyTopologyRefusal : byte
{
    InvalidConnection, InputSupplied, NonmonotoneFeedback, DriveStores, StoreRouteTarget, StandingDrawSource, LogicInputsExceeded
}
public sealed class SupplyTopologyException : ArgumentException
{
    public SupplyTopologyRefusal Reason { get; }
    public SupplyTopologyException(SupplyTopologyRefusal reason, string message) : base(message) => Reason = reason;
}
