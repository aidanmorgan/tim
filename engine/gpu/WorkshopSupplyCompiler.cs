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
        var (nodes, own) = Parts(instances, declaration);
        var edges = own.ToList();
        foreach (var link in connections.Where(link => link.Domain == WorkshopConnectionDomain.Electrical))
        {
            var source = instances.Single(instance => instance.Id == link.Source);
            var target = instances.Single(instance => instance.Id == link.Target);
            if (!TryEndpoint(declaration(source.PartId), link.Output, out var output) ||
                !TryEndpoint(declaration(target.PartId), link.Input, out var input))
                continue;
            edges.Add(Edge(instances.Identities, source.Id, output, target.Id, input, declaration(target.PartId)));
        }
        return Admitted(() => supply.CreateTopology(nodes, edges.ToArray()));
    }

    /// <summary>The supply nodes of these parts, in identity order, and the edges the parts declare between their own.</summary>
    internal static (SupplyNodeDeclaration[] Nodes, SupplyEdge[] Edges) Parts(WorkshopInstances instances, Func<PartId, BundleEntry> declaration)
    {
        var nodes = new List<SupplyNodeDeclaration>();
        var edges = new List<SupplyEdge>();
        foreach (var instance in instances)
        {
            var entry = declaration(instance.PartId);
            if (entry.Electrical?.SupplyGraph is not { } graph) continue;
            var identities = instances.Identities[instance.Id];
            var parameters = instance is WorkshopGenericInstance generic ? generic.Parameters : null;
            foreach (var node in graph.Nodes) nodes.Add(CompileNode(instance.Id, identities, parameters, node));
            foreach (var edge in graph.Edges)
                edges.Add(Edge(instances.Identities, instance.Id, edge.Source, instance.Id, edge.Target, entry));
        }
        return (nodes.OrderBy(node => node.Id.Value).ToArray(), edges.ToArray());
    }

    /// <summary>The supply edge from one part's endpoint to another's, whose declaration is <paramref name="entry"/>.</summary>
    internal static SupplyEdge Edge(CompiledIdentityMap identities, GpuBodyId source, SupplyEndpoint output, GpuBodyId target,
        SupplyEndpoint input, BundleEntry entry) => new(identities[source].Supply[output.Node].Node, identities[target].Supply[input.Node].Node,
            input.Terminal, InputOrdinal(entry.Electrical!.SupplyGraph, input));

    /// <summary>What <paramref name="admit"/> gives, with a supply topology refusal as the typed edit rejection.</summary>
    internal static TAdmitted Admitted<TAdmitted>(Func<TAdmitted> admit)
    {
        try { return admit(); }
        catch (SupplyTopologyException error) { throw new WorkshopEditRejectedException(Rejection(error.Reason), error.Message); }
    }

    /// <summary>The typed edit rejection a supply topology refusal reaches the editor as. Every defined refusal has one; an undefined
    /// value is a defect.</summary>
    public static WorkshopEditRejection Rejection(SupplyTopologyRefusal refusal) => refusal switch
    {
        SupplyTopologyRefusal.InputSupplied => WorkshopEditRejection.PowerInputSupplied,
        SupplyTopologyRefusal.NonmonotoneFeedback => WorkshopEditRejection.NonmonotoneFeedback,
        SupplyTopologyRefusal.InvalidConnection => WorkshopEditRejection.MalformedConnection,
        SupplyTopologyRefusal.DuplicateConnection => WorkshopEditRejection.AlreadyConnected,
        SupplyTopologyRefusal.DriveStores or SupplyTopologyRefusal.ConsumerSources => WorkshopEditRejection.SecondPowerSource,
        SupplyTopologyRefusal.StoreRouteTarget => WorkshopEditRejection.StoreRouteTarget,
        // No edit raises this: binding admission (CompiledSupplyGraph.AdmitStandingDraws) does, of a binding that names a source its
        // draw's route does not reach. The arm exists only so the switch is exhaustive.
        SupplyTopologyRefusal.StandingDrawSource => WorkshopEditRejection.MalformedConnection,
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
            throw new WorkshopEditRejectedException(WorkshopEditRejection.MalformedConnection, "Electrical socket has no unique declared endpoint.");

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
            SupplyContactDescriptor or SupplyJunctionDescriptor => new(ids.Node, owner, kind),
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

    /// <summary>The source-to-storage bindings of <paramref name="topology"/>, which admits at most one source for each such
    /// consumer (<see cref="SupplyTopologyRefusal.ConsumerSources"/>).</summary>
    public static ElectricalStorageBinding[] StorageBindings(ISupplyTopology topology)
    {
        var bindings = new List<ElectricalStorageBinding>();
        foreach (var node in topology.Nodes)
        {
            if (node.Storages.IsDefaultOrEmpty && node.ContinuousWork.IsDefaultOrEmpty) continue;
            var sources = topology.UpstreamSources(node.Id);
            if (sources.Length == 0) continue;
            foreach (var store in node.Storages.IsDefault ? [] : node.Storages)
                bindings.Add(new(sources[0], store, node.Id));
        }
        return bindings.OrderBy(binding => binding.Source.Value).ThenBy(binding => binding.Storage.Value).ToArray();
    }

    /// <summary>The standing draws of <paramref name="topology"/> (D5), each bound to its consumer's one potential source, ordered by
    /// source then consumer identity. The topology admits no second one (<see cref="SupplyTopologyRefusal.ConsumerSources"/>), and a draw
    /// with none is never powered and binds nothing.</summary>
    public static StandingDrawBinding[] StandingDrawBindings(ISupplyTopology topology)
    {
        var draws = new List<StandingDrawBinding>();
        foreach (var node in topology.Nodes.Where(node => node.StandingDraw.Value != 0f))
        {
            var sources = topology.UpstreamSources(node.Id);
            if (sources.Length == 1) draws.Add(new(sources[0], node.Id, node.StandingDraw));
        }
        return draws.OrderBy(draw => draw.Source.Value).ThenBy(draw => draw.Route.Value).ToArray();
    }
}
