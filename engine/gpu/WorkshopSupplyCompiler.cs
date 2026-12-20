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
            foreach (var node in graph.Nodes) nodes.Add(CompileNode(instance.Id, identities, node));
            foreach (var edge in graph.Edges)
                edges.Add(new(identities.Supply[edge.Source.Node].Node, identities.Supply[edge.Target.Node].Node, edge.Target.Terminal));
        }
        foreach (var link in connections.Where(link => link.Domain == WorkshopConnectionDomain.Electrical))
        {
            var source = instances.Single(instance => instance.Id == link.Source);
            var target = instances.Single(instance => instance.Id == link.Target);
            if (!TryEndpoint(declaration(source.PartId), link.Output, out var output) ||
                !TryEndpoint(declaration(target.PartId), link.Input, out var input))
                continue;
            edges.Add(new(instances.Identities[source.Id].Supply[output.Node].Node,
                instances.Identities[target.Id].Supply[input.Node].Node, input.Terminal));
        }
        try { return supply.CreateTopology(nodes.OrderBy(node => node.Id.Value).ToArray(), edges.ToArray()); }
        catch (SupplyTopologyException error)
        {
            var reason = error.Reason switch
            {
                SupplyTopologyRefusal.InputSupplied => WorkshopEditRejection.PowerInputSupplied,
                SupplyTopologyRefusal.NonmonotoneFeedback => WorkshopEditRejection.NonmonotoneFeedback,
                SupplyTopologyRefusal.InvalidConnection => WorkshopEditRejection.InvalidConnection,
                _ => throw new InvalidOperationException("Undefined supply refusal.")
            };
            throw new WorkshopEditRejectedException(reason, error.Message);
        }
    }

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

    private static SupplyNodeDeclaration CompileNode(GpuBodyId owner, CompiledPartIdentities identities, SupplyNodeDescriptor node)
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
            SupplyLogicDescriptor logic => new(ids.Node, owner, kind, Operation: logic.Operation),
            SupplyConsumerDescriptor consumer => Consumer(owner, ids.Node, identities, consumer),
            _ => throw new ArgumentException("Unknown supply capability.")
        };
    }

    private static SupplyNodeDeclaration Consumer(GpuBodyId owner, SupplyNodeId id, CompiledPartIdentities identities,
        SupplyConsumerDescriptor consumer)
    {
        var drives = ImmutableArray.CreateBuilder<SupplyConsumer>();
        var stores = ImmutableArray.CreateBuilder<EnergyStoreId>();
        var work = ImmutableArray.CreateBuilder<AirflowSourceId>();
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
                default: throw new ArgumentException("Unknown supply consumer target.");
            }
        return new(id, owner, SupplyNodeKind.Consumer, Consumers: drives.ToImmutable(), Storages: stores.ToImmutable(),
            ContinuousWork: work.ToImmutable());
    }

    /// <summary>The source-to-storage bindings of <paramref name="topology"/>, after its store routes are checked (D2): a drive consumer
    /// that can reach more than one store node is refused (<see cref="WorkshopEditRejection.PowerInputSupplied"/>), and so is a storage or
    /// continuous-work consumer that a store node can reach (<see cref="WorkshopEditRejection.StoreRouteTarget"/>); a finite-work
    /// consumer with more than one potential source is refused as before.</summary>
    public static ElectricalStorageBinding[] StorageBindings(ISupplyTopology topology)
    {
        var bindings = new List<ElectricalStorageBinding>();
        foreach (var node in topology.Nodes)
        {
            ValidateStoreRoutes(topology, node);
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

    /// <summary>D2's two store-route refusals for <paramref name="node"/>.</summary>
    private static void ValidateStoreRoutes(ISupplyTopology topology, SupplyNodeDeclaration node)
    {
        var stores = topology.UpstreamStores(node.Id);
        if (stores.Length > 1 && !node.Consumers.IsDefaultOrEmpty)
            throw new WorkshopEditRejectedException(WorkshopEditRejection.PowerInputSupplied,
                "A drive can be paid by at most one energy store.");
        if (stores.Length > 0 && (!node.Storages.IsDefaultOrEmpty || !node.ContinuousWork.IsDefaultOrEmpty))
            throw new WorkshopEditRejectedException(WorkshopEditRejection.StoreRouteTarget,
                "An energy store on a route feeds drives and reading consumers only, not storage or continuous work.");
    }
}
