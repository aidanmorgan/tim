using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Bundle;

/// <summary>Admits explicit supply capabilities and references before compilation can resolve handles.</summary>
internal static class SupplyBundleValidation
{
    public static IReadOnlyList<BundleError> Validate(BundleEntry entry)
    {
        var errors = new List<BundleError>();
        void Refuse(string field) => errors.Add(new(BundleErrorCode.OutOfRange, $"{entry.Metadata.Id}.SupplyGraph.{field}"));
        var graph = entry.Electrical?.SupplyGraph;
        var nodes = new Dictionary<LocalSupplyNodeId, SupplyNodeDescriptor>();
        if (graph is null)
        {
            if (entry.Ports.Any(port => port.Domain == SimulationDomain.Electrical) || Driven(entry).Any() || TimedTransmissions(entry).Any()) Refuse("Missing");
            ValidatePresentation(entry, null, nodes, Refuse);
            return errors;
        }
        if (graph.Nodes is null || graph.Edges is null || graph.Ports is null)
        {
            Refuse("Collections");
            ValidatePresentation(entry, null, nodes, Refuse);
            return errors;
        }
        var targets = new HashSet<SupplyTarget>();
        foreach (var node in graph.Nodes)
        {
            if (node is null || node.Id == default || !nodes.TryAdd(node.Id, node)) { Refuse("Node.Identity"); continue; }
            ValidateNode(entry, node, targets, Refuse);
        }
        foreach (var drive in Driven(entry))
            if (!targets.Contains(new SupplyDriveTarget(drive))) Refuse("Drive.MissingConsumer");
        ValidateDriveCommands(entry, nodes, Refuse);
        foreach (var transmission in TimedTransmissions(entry))
            if (!targets.Contains(new SupplyTransmissionTarget(transmission))) Refuse("Transmission.MissingConsumer");
        ValidatePorts(entry, graph, nodes, Refuse);
        ValidateEdges(graph, nodes, Refuse);
        ValidatePresentation(entry, graph, nodes, Refuse);
        return errors;
    }

    private static void ValidateDriveCommands(BundleEntry entry, Dictionary<LocalSupplyNodeId, SupplyNodeDescriptor> nodes, Action<string> refuse)
    {
        foreach (var slider in entry.Mechanical?.Sliders ?? [])
        {
            if (slider.Drive is not { } drive) continue;
            if (!Enum.IsDefined(drive.Selection) || !Enum.IsDefined(drive.Inactive)) { refuse("Drive.Control"); continue; }
            if (drive.Selection == PrismaticTargetSelection.Fixed)
            {
                if (drive.Positive.HasValue || drive.Negative.HasValue) refuse("Drive.UnexpectedCommands");
            }
            else if (drive.Positive is not { } positive || drive.Negative is not { } negative ||
                positive == negative || !nodes.ContainsKey(positive) || !nodes.ContainsKey(negative))
                refuse("Drive.CommandReference");
        }
    }

    private delegate void ValidateSupplyNode(BundleEntry entry, SupplyNodeDescriptor node, HashSet<SupplyTarget> targets, Action<string> refuse);

    /// <summary>The package rule of each supply node kind, read through the descriptor's declared kind.</summary>
    private static readonly System.Collections.Frozen.FrozenDictionary<SupplyNodeKind, ValidateSupplyNode> NodeValidators =
        System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new Dictionary<SupplyNodeKind, ValidateSupplyNode>
        {
            [SupplyNodeKind.Source] = static (entry, node, _, refuse) => ValidatePayment(entry, ((SupplySourceDescriptor)node).Payment, refuse),
            [SupplyNodeKind.Store] = static (entry, node, _, refuse) =>
            {
                var store = ((SupplyStoreDescriptor)node).Store;
                if (store == default || !(entry.Mechanical?.EnergyStores ?? []).Any(value => value.Id == store)) refuse("StoreNode.Reference");
            },
            [SupplyNodeKind.LogicGate] = static (_, node, _, refuse) =>
            {
                if (!Enum.IsDefined(((SupplyLogicDescriptor)node).Operation)) refuse("Logic.Operation");
            },
            [SupplyNodeKind.Contact] = static (entry, node, _, refuse) => ValidateContact(entry, ((SupplyContactDescriptor)node).Control, refuse),
            [SupplyNodeKind.Consumer] = static (entry, node, targets, refuse) => ValidateConsumer(entry, (SupplyConsumerDescriptor)node, targets, refuse),
        });

    private static void ValidateNode(BundleEntry entry, SupplyNodeDescriptor node, HashSet<SupplyTarget> targets, Action<string> refuse)
    {
        if (node is not null && node.TryGetKind(out var kind) && NodeValidators.TryGetValue(kind, out var validate))
            validate(entry, node, targets, refuse);
        else refuse("Node.Kind");
    }

    private static void ValidateConsumer(BundleEntry entry, SupplyConsumerDescriptor consumer, HashSet<SupplyTarget> targets, Action<string> refuse)
    {
        if (consumer.Targets is null) { refuse("Consumer.Targets"); return; }
        foreach (var target in consumer.Targets)
            if (target is null || !targets.Add(target) || !ValidTarget(entry, target)) refuse("Consumer.Target");
    }

    private static void ValidateContact(BundleEntry entry, SupplyContactControl control, Action<string> refuse)
    {
        if (control is SignalStateContactControl) return;
        if (control is not PrismaticContactControl endpoint || !Enum.IsDefined(endpoint.Endpoint) ||
            endpoint.Coordinate.Kind != CoordinateKind.Prismatic || endpoint.Coordinate.Index < 0 ||
            entry.Mechanical is not { } mechanical || endpoint.Coordinate.Index >= mechanical.Sliders.Count)
            refuse("Contact.Control");
    }

    private static bool ValidTarget(BundleEntry entry, SupplyTarget target) => target switch
    {
        SupplyEnergyStoreTarget store => store.Store != default && (entry.Mechanical?.EnergyStores ?? []).Any(value => value.Id == store.Store),
        SupplyDriveTarget drive => Driven(entry).Contains(drive.Coordinate),
        SupplyContinuousWorkTarget work => work.Source.Value != 0 &&
            (entry.Mechanical?.AirflowSources ?? []).Any(source => source.Id == work.Source),
        SupplyTransmissionTarget transmission => transmission.Transmission.Value != 0 &&
            TimedTransmissions(entry).Contains(transmission.Transmission),
        _ => false
    };

    private static IEnumerable<LocalMechanicalTransmissionId> TimedTransmissions(BundleEntry entry)
    {
        if (entry.Mechanical?.Transmissions is not { } transmissions) yield break;
        foreach (var transmission in transmissions)
            if (transmission.CloseSeconds is not null) yield return transmission.Id;
    }

    private static IEnumerable<CoordinateReference> Driven(BundleEntry entry)
    {
        if (entry.Mechanical is not { } mechanical) yield break;
        foreach (var (kind, coordinate) in PackageCoordinates.Ordered)
            for (var i = 0; i < coordinate.Count(mechanical); i++)
                if (coordinate.HasDrive(mechanical, i)) yield return new(kind, i);
    }

    /// <summary>A source's payment parameters by its kind (D4): a store-paid source names four distinct parameters (capacity J,
    /// power limit W, initial charge in [0, 1] and the enable Choice); an unlimited source names only its power limit and enable.</summary>
    private static void ValidatePayment(BundleEntry entry, SupplySourcePayment? payment, Action<string> refuse)
    {
        if (payment is null || !payment.TryGetKind(out _)) { refuse("Source.Payment"); return; }
        var store = payment as SupplySourceStoreDescriptor;
        ParameterId[] keys = store is null ? [payment.PowerLimit, payment.Enable] : [store.Capacity, store.PowerLimit, store.InitialCharge, store.Enable];
        if (keys.Any(key => key == default) || keys.Distinct().Count() != keys.Length) refuse("Store.Parameters");
        if (store is not null)
        {
            ValidateReal(entry, store.Capacity, ParameterUnit.Joule, true, refuse);
            ValidateReal(entry, store.InitialCharge, ParameterUnit.None, false, refuse);
        }
        ValidateReal(entry, payment.PowerLimit, ParameterUnit.Watt, true, refuse);
        var enable = entry.Metadata.Parameters.Where(parameter => parameter.Key == payment.Enable.Value).ToArray();
        if (enable.Length != 1 || enable[0].Kind != ParameterKind.Choice || enable[0].Unit != ParameterUnit.None ||
            !enable[0].Options.SequenceEqual(["Disabled", "Enabled"], StringComparer.Ordinal)) refuse("Store.Enable");
    }

    private static void ValidateReal(BundleEntry entry, ParameterId id, ParameterUnit unit, bool positive, Action<string> refuse)
    {
        var parameters = entry.Metadata.Parameters.Where(parameter => parameter.Key == id.Value).ToArray();
        if (parameters.Length != 1) { refuse("Store.Reference"); return; }
        var parameter = parameters[0];
        if (parameter.Kind != ParameterKind.Real || parameter.Unit != unit ||
            !float.IsFinite(parameter.Minimum) || !float.IsFinite(parameter.Maximum) ||
            (positive ? parameter.Minimum <= 0f : parameter.Minimum < 0f || parameter.Maximum > 1f))
            refuse("Store.Domain");
    }

    private static void ValidatePorts(BundleEntry entry, SupplyGraphDescriptor graph,
        Dictionary<LocalSupplyNodeId, SupplyNodeDescriptor> nodes, Action<string> refuse)
    {
        var bound = new HashSet<PortId>();
        foreach (var binding in graph.Ports)
        {
            var ports = entry.Ports.Where(port => port.Id == binding.Port).ToArray();
            if (!bound.Add(binding.Port) || ports.Length != 1 || !nodes.TryGetValue(binding.Endpoint.Node, out var node))
            { refuse("Port.Reference"); continue; }
            var port = ports[0];
            if (port.Domain != SimulationDomain.Electrical || !SupplyTerminals.Admits(node, binding.Endpoint.Terminal) ||
                port.Direction != (binding.Endpoint.Terminal == SupplyTerminal.Output ? PortDirection.Output : PortDirection.Input))
                refuse("Port.Terminal");
        }
        if (entry.Ports.Any(port => port.Domain == SimulationDomain.Electrical && !bound.Contains(port.Id))) refuse("Port.Missing");
    }

    private static void ValidateEdges(SupplyGraphDescriptor graph,
        Dictionary<LocalSupplyNodeId, SupplyNodeDescriptor> nodes, Action<string> refuse)
    {
        var seen = new HashSet<SupplyConnection>();
        var consumed = new HashSet<LocalSupplyNodeId>();
        var edges = new List<SupplyConnection>();
        foreach (var edge in graph.Edges)
        {
            if (!nodes.TryGetValue(edge.Source.Node, out var source) || !nodes.TryGetValue(edge.Target.Node, out var target) ||
                source.Id == target.Id || !SupplyTerminals.CanConnect(source, edge.Source, target, edge.Target) || !seen.Add(edge))
            { refuse("Edge.Terminal"); continue; }
            if (target is SupplyConsumerDescriptor && !consumed.Add(target.Id)) refuse("Consumer.FanIn");
            edges.Add(edge);
        }
        var slots = nodes.Keys.Select((id, slot) => (id, slot)).ToDictionary(pair => pair.id, pair => pair.slot);
        var predecessors = nodes.Keys.Select(id => edges.Where(edge => edge.Target.Node == id)
            .Select(edge => slots[edge.Source.Node]).ToArray()).ToArray();
        var ordered = nodes.Values.ToArray();
        foreach (var component in SupplyCycles.Components(predecessors))
            if (SupplyCycles.Cyclic(component, predecessors) && component.Any(slot =>
                ordered[slot] is SupplyLogicDescriptor logic && (!Enum.IsDefined(logic.Operation) || !SupplyCycles.IsMonotone(logic.Operation))))
                refuse("NonmonotoneCycle");
    }

    /// <summary>Each presentation binding's supply references. A source read names a Source node; a charge read (D12) names a source
    /// that holds a balance, since an unlimited source has no charge to show. A socket read names a port bound to a logic gate.</summary>
    private static void ValidatePresentation(BundleEntry entry, SupplyGraphDescriptor? graph,
        Dictionary<LocalSupplyNodeId, SupplyNodeDescriptor> nodes, Action<string> refuse)
    {
        foreach (var binding in entry.Presentation.Bindings)
        {
            var references = PresentationDriverRules.References(binding.Driver, binding.Event);
            var sourceRead = references.HasFlag(PresentationReference.Source);
            if (sourceRead != binding.SupplyNode.HasValue || (binding.SupplyNode is { } id &&
                (!nodes.TryGetValue(id, out var node) || node is not SupplySourceDescriptor))) refuse("Presentation.Source");
            else if (binding.Driver == PresentationDriver.CommittedCharge && binding.SupplyNode is { } charged &&
                nodes[charged] is SupplySourceDescriptor { Payment: var payment } && !HoldsBalance(payment))
                refuse("Presentation.Charge");
            if (graph is not null && references.HasFlag(PresentationReference.Socket) && !AdmitsSocket(graph, nodes, binding.Socket))
                refuse("Presentation.Socket");
        }
    }

    private static bool HoldsBalance(SupplySourcePayment? payment) =>
        payment is not null && payment.TryGetKind(out var kind) && ElectricalSourcePayments.TryGet(kind, out var route) && route.HoldsBalance;

    private static bool AdmitsSocket(SupplyGraphDescriptor graph, Dictionary<LocalSupplyNodeId, SupplyNodeDescriptor> nodes, PortId? socket)
    {
        if (socket is null) return false;
        var bound = graph.Ports.Where(port => port.Port == socket.Value).ToArray();
        return bound.Length == 1 && nodes.TryGetValue(bound[0].Endpoint.Node, out var node) && node is SupplyLogicDescriptor;
    }
}

