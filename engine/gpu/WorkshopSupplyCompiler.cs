using System;
using System.Linq;
using System.Collections.Generic;
using System.Collections.Immutable;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Bundle;

namespace CuriousContraptions.Gpu;

public static class WorkshopSupplyCompiler
{
    public static ISupplyTopology Compile(ISupplyQueries supply, WorkshopConstruction construction,
        Func<PartId, BundleEntry> declaration) => Compile(supply, construction.Instances, construction.Connections, declaration);

    public static ISupplyTopology Compile(ISupplyQueries supply, WorkshopInstances instances, WorkshopConnections connections,
        Func<PartId, BundleEntry> declaration)
    {
        var nodes = new List<SupplyNodeDeclaration>();
        var edges = new List<SupplyEdge>();
        foreach (var instance in instances)
        {
            var graph = declaration(instance.PartId).Electrical?.SupplyGraph;
            if (graph is null) continue;
            var identities = instances.Identities[instance.Id];
            var parameters = instance is WorkshopGenericInstance generic ? generic.Parameters : null;
            foreach (var node in graph.Nodes) nodes.Add(CompileNode(instance.Id, identities, parameters, node));
            foreach (var edge in graph.Edges)
                edges.Add(new(identities.Supply[edge.Source.Node].Node, identities.Supply[edge.Target.Node].Node, edge.Target.Terminal,
                    InputOrdinal(graph, edge.Target)));
        }
        foreach (var link in connections.Where(link => link.Domain == WorkshopConnectionDomain.Electrical))
        {
            var source = instances.Single(instance => instance.Id == link.Source);
            var target = instances.Single(instance => instance.Id == link.Target);
            if (!TryEndpoint(declaration(source.PartId), link.Output, out var output) ||
                !TryEndpoint(declaration(target.PartId), link.Input, out var input))
                continue;
            edges.Add(new(instances.Identities[source.Id].Supply[output.Node].Node,
                instances.Identities[target.Id].Supply[input.Node].Node, input.Terminal,
                InputOrdinal(declaration(target.PartId).Electrical!.SupplyGraph, input)));
        }
        try { return supply.CreateTopology(nodes.OrderBy(node => node.Id.Value).ToArray(), edges.ToArray()); }
        catch (SupplyTopologyException error) { throw new WorkshopEditRejectedException(Rejection(error.Reason), error.Message); }
    }

    /// <summary>The typed edit rejection a supply topology refusal reaches the editor as. Every defined refusal has one; an undefined
    /// value is a defect.</summary>
    public static WorkshopEditRejection Rejection(SupplyTopologyRefusal refusal) => refusal switch
    {
        SupplyTopologyRefusal.InputSupplied => WorkshopEditRejection.PowerInputSupplied,
        SupplyTopologyRefusal.NonmonotoneFeedback => WorkshopEditRejection.NonmonotoneFeedback,
        SupplyTopologyRefusal.InvalidConnection => WorkshopEditRejection.InvalidConnection,
        SupplyTopologyRefusal.DriveStores => WorkshopEditRejection.PowerInputSupplied,
        SupplyTopologyRefusal.StoreRouteTarget => WorkshopEditRejection.StoreRouteTarget,
        // SupplyTopology never raises this: binding admission (CompiledSupplyGraph.AdmitStandingDraws) does. The arm exists only
        // so the switch is exhaustive, mapped as StandingDrawBindings refuses a draw two sources reach.
        SupplyTopologyRefusal.StandingDrawSource => WorkshopEditRejection.PowerInputSupplied,
        SupplyTopologyRefusal.LogicInputsExceeded => WorkshopEditRejection.LogicInputsExceeded,
        _ => throw new InvalidOperationException("Undefined supply refusal.")
    };

    public static bool TryEndpoint(BundleEntry entry, PortId port, out SupplyEndpoint endpoint)
    {
        var bindings = (entry.Electrical?.SupplyGraph.Ports ?? []).Where(binding => binding.Port == port).ToArray();
        if (bindings.Length == 1)
        {
            endpoint = bindings[0].Endpoint;
            return true;
        }
        endpoint = default;
        return false;
    }

    public static SupplyEndpoint Endpoint(BundleEntry entry, PortId port) =>
        TryEndpoint(entry, port, out var endpoint) ? endpoint :
            throw new WorkshopEditRejectedException(WorkshopEditRejection.InvalidConnection, "Electrical socket has no unique declared endpoint.");

    /// <summary>The compiled socket a presentation binding of <paramref name="entry"/> reads at <paramref name="port"/>: its terminal and,
    /// for an input, that input's declared position.</summary>
    public static CompiledSupplySocket Socket(BundleEntry entry, PortId port)
    {
        var endpoint = Endpoint(entry, port);
        return new(endpoint.Terminal, InputOrdinal(entry.Electrical!.SupplyGraph, endpoint));
    }

    /// <summary>The position of <paramref name="target"/>'s declared input among its logic node's inputs (D6), and 0 on every other
    /// terminal. Bundle admission has refused an input its node does not declare.</summary>
    public static int InputOrdinal(SupplyGraphDescriptor graph, SupplyEndpoint target)
    {
        if (target.Terminal != SupplyTerminal.Input) return 0;
        foreach (var node in graph.Nodes)
            if (node is SupplyLogicDescriptor logic && logic.Id == target.Node)
                for (var i = 0; i < logic.Inputs.Count; i++)
                    if (logic.Inputs[i] == target.Input) return i;
        throw new ArgumentException("A supply input names no declared input of its logic node.");
    }

    private static SupplyNodeDeclaration CompileNode(GpuBodyId owner, CompiledPartIdentities identities,
        InstanceParameterCollection? parameters, SupplyNodeDescriptor node)
    {
        var ids = identities.Supply[node.Id];
        // The descriptor declares its kind; the record switch below only maps each capability's own fields.
        if (!node.TryGetKind(out var kind)) throw new ArgumentException("Unknown supply capability.");
        return node switch
        {
            SupplySourceDescriptor => new(ids.Node, owner, kind, ids.Source),
            SupplyStoreDescriptor store => new(ids.Node, owner, kind, Store: identities.EnergyStores[store.Store]),
            SupplyContactDescriptor { Control: PrismaticContactControl endpoint } => new(ids.Node, owner, kind,
                CoordinateContact: new(identities.Sliders[endpoint.Coordinate.Index].Joint, endpoint.Endpoint)),
            SupplyContactDescriptor { Control: SignalStateContactControl } => new(ids.Node, owner, kind),
            SupplyJunctionDescriptor => new(ids.Node, owner, kind),
            SupplyLogicDescriptor logic => new(ids.Node, owner, kind, Operation: logic.Operation, InputCount: logic.Inputs.Count),
            SupplyConsumerDescriptor consumer => Consumer(owner, ids.Node, identities, parameters, consumer),
            _ => throw new ArgumentException("Unknown supply capability.")
        };
    }

    private static SupplyNodeDeclaration Consumer(GpuBodyId owner, SupplyNodeId id, CompiledPartIdentities identities,
        InstanceParameterCollection? parameters, SupplyConsumerDescriptor consumer)
    {
        var drives = ImmutableArray.CreateBuilder<SupplyConsumer>();
        var stores = ImmutableArray.CreateBuilder<EnergyStoreId>();
        var work = ImmutableArray.CreateBuilder<AirflowSourceId>();
        var draw = default(Watts);
        foreach (var target in consumer.Targets)
            switch (target)
            {
                case SupplyDriveTarget drive when WorkshopPhysicsCompiler.TryDriveConsumer(identities, drive.Coordinate, out var driven):
                    drives.Add(driven);
                    break;
                case SupplyContinuousWorkTarget continuous:
                    work.Add(identities.AirflowSources[continuous.Source]);
                    break;
                case SupplyEnergyStoreTarget store:
                    stores.Add(identities.EnergyStores[store.Store]);
                    break;
                case SupplyTransmissionTarget transmission:
                    drives.Add(SupplyConsumer.Transmission(identities.Transmissions[transmission.Transmission]));
                    break;
                case SupplyStandingDrawTarget standing:
                    // The bundle admits at most one standing-draw target per consumer, on a positive Real Watt parameter.
                    draw = new((parameters ?? throw new ArgumentException("A standing draw requires its part's parameters."))[standing.Power]);
                    break;
                default: throw new ArgumentException("Unknown supply consumer target.");
            }
        return new(id, owner, SupplyNodeKind.Consumer, Consumers: drives.ToImmutable(), Storages: stores.ToImmutable(),
            ContinuousWork: work.ToImmutable(), StandingDraw: draw);
    }

    /// <summary>The source-to-storage bindings of <paramref name="topology"/>: a finite-work consumer with more than one potential
    /// source is refused (<see cref="WorkshopEditRejection.PowerInputSupplied"/>). The store-route refusals (D2) run when the topology is
    /// built (<see cref="Compile(ISupplyQueries, WorkshopInstances, WorkshopConnections, Func{PartId, BundleEntry})"/>).</summary>
    public static ElectricalStorageBinding[] StorageBindings(ISupplyTopology topology)
    {
        var bindings = new List<ElectricalStorageBinding>();
        foreach (var node in topology.Nodes)
        {
            if (node.Storages.IsDefaultOrEmpty && node.ContinuousWork.IsDefaultOrEmpty) continue;
            var sources = topology.UpstreamSources(node.Id);
            if (sources.Length > 1)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.PowerInputSupplied,
                    "A finite-work consumer requires at most one potential power source.");
            if (sources.Length == 0) continue;
            foreach (var store in node.Storages.IsDefault ? [] : node.Storages)
                bindings.Add(new(sources[0], store, node.Id));
        }
        return bindings.OrderBy(binding => binding.Source.Value).ThenBy(binding => binding.Storage.Value).ToArray();
    }

    /// <summary>The standing draws of <paramref name="topology"/> (D5), each bound to its consumer's one potential source, ordered by
    /// source then consumer identity: a draw with more than one potential source is refused
    /// (<see cref="WorkshopEditRejection.PowerInputSupplied"/>), and a draw with none is never powered and binds nothing. The store-route
    /// refusals run when the topology is built.</summary>
    public static StandingDrawBinding[] StandingDrawBindings(ISupplyTopology topology)
    {
        var draws = new List<StandingDrawBinding>();
        foreach (var node in topology.Nodes.Where(node => node.StandingDraw.Value != 0f))
        {
            var sources = topology.UpstreamSources(node.Id);
            if (sources.Length > 1)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.PowerInputSupplied,
                    "A standing draw requires at most one potential power source.");
            if (sources.Length == 1) draws.Add(new(sources[0], node.Id, node.StandingDraw));
        }
        return draws.OrderBy(draw => draw.Source.Value).ThenBy(draw => draw.Route.Value).ToArray();
    }
}
