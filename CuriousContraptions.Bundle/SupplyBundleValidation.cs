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
            if (!ClosedSet.IsDefined(drive.Selection) || !ClosedSet.IsDefined(drive.Inactive)) { refuse("Drive.Control"); continue; }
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
                var logic = (SupplyLogicDescriptor)node;
                if (!ClosedSet.IsDefined(logic.Operation)) refuse("Logic.Operation");
                // D6: two or more inputs, at most the engine maximum, each named once.
                if (logic.Inputs is null || logic.Inputs.Count < 2 || logic.Inputs.Count > LogicGateRoutes.MaximumInputs ||
                    logic.Inputs.Distinct().Count() != logic.Inputs.Count) refuse("Logic.Inputs");
            },
            [SupplyNodeKind.Contact] = static (entry, node, _, refuse) => ValidateContact(entry, ((SupplyContactDescriptor)node).Control, refuse),
            [SupplyNodeKind.Consumer] = static (entry, node, targets, refuse) => ValidateConsumer(entry, (SupplyConsumerDescriptor)node, targets, refuse),
            // A junction declares only its identity; its terminals are checked with every node's.
            [SupplyNodeKind.Junction] = static (_, _, _, _) => { },
        });

    private static void ValidateNode(BundleEntry entry, SupplyNodeDescriptor node, HashSet<SupplyTarget> targets, Action<string> refuse)
    {
        if (node is not null && node.TryGetKind(out var kind) && NodeValidators.TryGetValue(kind, out var validate))
            validate(entry, node, targets, refuse);
        else refuse("Node.Kind");
    }

    /// <summary>A consumer names each target once, every target is valid for its package, and it declares at most one standing draw
    /// (D5), whose power parameter is one Real watt parameter with a finite positive domain.</summary>
    private static void ValidateConsumer(BundleEntry entry, SupplyConsumerDescriptor consumer, HashSet<SupplyTarget> targets, Action<string> refuse)
    {
        if (consumer.Targets is null) { refuse("Consumer.Targets"); return; }
        foreach (var target in consumer.Targets)
            if (target is null || !targets.Add(target) || !ValidTarget(entry, target)) refuse("Consumer.Target");
        if (consumer.Targets.OfType<SupplyStandingDrawTarget>().Count() > 1) refuse("Consumer.StandingDraw");
    }

    /// <summary>A contact names a signal state, whose node the signal rules admit, a fixed state, or a choice of those.</summary>
    private static void ValidateContact(BundleEntry entry, SupplyContactControl control, Action<string> refuse)
    {
        if (!Switches(control) && !(control is ChoiceContactControl choice && CoversOptions(entry, choice))) refuse("Contact.Control");
    }

    private static bool Switches(SupplyContactControl control) => control is SignalStateContactControl or FixedContactControl;

    /// <summary>A choice reads one build-only Choice parameter and gives every option of it exactly one control.</summary>
    private static bool CoversOptions(BundleEntry entry, ChoiceContactControl choice) =>
        choice.Options is not null && choice.Options.All(option => Switches(option.Control)) &&
        entry.Metadata.Parameters.Where(parameter => parameter.Key == choice.Parameter.Value).ToArray() is
            [{ Kind: ParameterKind.Choice, RunEdit: ParameterRunEdit.BuildOnly } parameter] &&
        choice.Options.Count == parameter.Options.Count && parameter.Options.Distinct().Count() == parameter.Options.Count &&
        parameter.Options.All(name => choice.Options.Any(option => option.Option == name));

    private static bool ValidTarget(BundleEntry entry, SupplyTarget target) => target switch
    {
        SupplyEnergyStoreTarget store => store.Store != default && (entry.Mechanical?.EnergyStores ?? []).Any(value => value.Id == store.Store),
        SupplyDriveTarget drive => Driven(entry).Contains(drive.Coordinate),
        SupplyContinuousWorkTarget work => work.Source.Value != 0 &&
            (entry.Mechanical?.AirflowSources ?? []).Any(source => source.Id == work.Source),
        SupplyTransmissionTarget transmission => transmission.Transmission.Value != 0 &&
            TimedTransmissions(entry).Contains(transmission.Transmission),
        SupplyStandingDrawTarget draw => entry.Metadata.Parameters.Where(parameter => parameter.Key == draw.Power.Value).ToArray() is [var power] &&
            InDomain(power.Kind, power.Unit, power.Minimum, power.Maximum, ParameterUnit.Watt, positive: true),
        _ => false
    };

    /// <summary>Whether a parameter is Real in <paramref name="unit"/> with a finite domain: a positive minimum when
    /// <paramref name="positive"/>, otherwise within [0, 1].</summary>
    private static bool InDomain(ParameterKind kind, ParameterUnit actual, float minimum, float maximum, ParameterUnit unit, bool positive) =>
        kind == ParameterKind.Real && actual == unit && float.IsFinite(minimum) && float.IsFinite(maximum) &&
        (positive ? minimum > 0f : minimum >= 0f && maximum <= 1f);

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
    /// power limit W, initial charge in [0, 1] and the enable Choice); an unlimited source names only its power limit and enable; a
    /// shaft-paid source names five (power limit W, maximum torque N·m and cut-in speed rad/s, each positive and the cut-in at most
    /// <see cref="AngularVelocity.MaximumSpeed"/>, efficiency in (0, 1] and the enable Choice) and one of its package's revolute
    /// coordinates (ENGINE-SUPPLY-SHAFT-SOURCE S5).</summary>
    private static void ValidatePayment(BundleEntry entry, SupplySourcePayment? payment, Action<string> refuse)
    {
        if (payment is null || !payment.TryGetKind(out _)) { refuse("Source.Payment"); return; }
        ParameterId[] keys = payment switch
        {
            SupplySourceStoreDescriptor store => [store.Capacity, store.PowerLimit, store.InitialCharge, store.Enable],
            SupplySourceShaftDescriptor shaft => [shaft.PowerLimit, shaft.MaxTorque, shaft.CutInSpeed, shaft.Efficiency, shaft.Enable],
            _ => [payment.PowerLimit, payment.Enable],
        };
        if (keys.Any(key => key == default) || keys.Distinct().Count() != keys.Length) refuse("Store.Parameters");
        if (payment is SupplySourceStoreDescriptor stored)
        {
            ValidateReal(entry, stored.Capacity, ParameterUnit.Joule, true, refuse);
            ValidateReal(entry, stored.InitialCharge, ParameterUnit.None, false, refuse);
        }
        if (payment is SupplySourceShaftDescriptor paid)
        {
            ValidateReal(entry, paid.MaxTorque, ParameterUnit.NewtonMetre, true, refuse);
            ValidateReal(entry, paid.CutInSpeed, ParameterUnit.RadianPerSecond, true, refuse);
            ValidateReal(entry, paid.Efficiency, ParameterUnit.None, false, refuse);
            var efficiency = entry.Metadata.Parameters.Where(parameter => parameter.Key == paid.Efficiency.Value).ToArray();
            if (efficiency.Length == 1 && !(efficiency[0].Minimum > 0f)) refuse("Shaft.Efficiency");
            var cutIn = entry.Metadata.Parameters.Where(parameter => parameter.Key == paid.CutInSpeed.Value).ToArray();
            if (cutIn.Length == 1 && !(cutIn[0].Maximum <= AngularVelocity.MaximumSpeed)) refuse("Shaft.CutInSpeed");
            if (paid.Coordinate.Kind != CoordinateKind.Revolute || paid.Coordinate.Index < 0 ||
                paid.Coordinate.Index >= (entry.Mechanical?.Hinges.Count ?? 0)) refuse("Shaft.Coordinate");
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
        if (!InDomain(parameter.Kind, parameter.Unit, parameter.Minimum, parameter.Maximum, unit, positive))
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
                !NamesDeclaredInput(node, binding.Endpoint) ||
                port.Direction != (binding.Endpoint.Terminal == SupplyTerminal.Output ? PortDirection.Output : PortDirection.Input))
                refuse("Port.Terminal");
        }
        if (entry.Ports.Any(port => port.Domain == SimulationDomain.Electrical && !bound.Contains(port.Id))) refuse("Port.Missing");
        // Each declared input of a logic node is fed: by one port, or by an internal edge of the package. Two ports never
        // bind one input. Whether an input is a socket is the package's composition, not an engine rule.
        foreach (var logic in graph.Nodes.OfType<SupplyLogicDescriptor>())
            foreach (var input in logic.Inputs ?? [])
            {
                var ports = graph.Ports.Count(binding => binding.Endpoint.Node == logic.Id && binding.Endpoint.Input == input);
                if (ports > 1 || ports == 0 && !graph.Edges.Any(edge => edge.Target.Node == logic.Id && edge.Target.Input == input))
                    refuse("Logic.InputBinding");
            }
    }

    /// <summary>Whether an endpoint names a declared input of its logic node on an Input terminal, and no input on every other terminal.</summary>
    private static bool NamesDeclaredInput(SupplyNodeDescriptor node, SupplyEndpoint endpoint) =>
        endpoint.Terminal == SupplyTerminal.Input
            ? node is SupplyLogicDescriptor { Inputs: { } inputs } && endpoint.Input is { } input && inputs.Contains(input)
            : endpoint.Input is null;

    private static void ValidateEdges(SupplyGraphDescriptor graph,
        Dictionary<LocalSupplyNodeId, SupplyNodeDescriptor> nodes, Action<string> refuse)
    {
        var seen = new HashSet<SupplyConnection>();
        var consumed = new HashSet<LocalSupplyNodeId>();
        var edges = new List<SupplyConnection>();
        foreach (var edge in graph.Edges)
        {
            if (!nodes.TryGetValue(edge.Source.Node, out var source) || !nodes.TryGetValue(edge.Target.Node, out var target) ||
                !SupplyTerminals.CanConnect(source, edge.Source, target, edge.Target) ||
                !NamesDeclaredInput(source, edge.Source) || !NamesDeclaredInput(target, edge.Target) || !seen.Add(edge))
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
                ordered[slot] is SupplyLogicDescriptor logic && (!ClosedSet.IsDefined(logic.Operation) || !SupplyCycles.IsMonotone(logic.Operation))))
                refuse("NonmonotoneCycle");
    }

    /// <summary>Each presentation binding's supply references. A source read names a Source node; a charge read (D12) names a source
    /// that holds a balance, since an unlimited source has no charge to show. A contact read names a Contact node. A socket read names a
    /// port bound to a logic gate.</summary>
    private static void ValidatePresentation(BundleEntry entry, SupplyGraphDescriptor? graph,
        Dictionary<LocalSupplyNodeId, SupplyNodeDescriptor> nodes, Action<string> refuse)
    {
        foreach (var binding in entry.Presentation.Bindings)
        {
            var references = PresentationDriverRules.References(binding.Driver, binding.Event);
            var sourceRead = references.HasFlag(PresentationReference.Source);
            var contactRead = references.HasFlag(PresentationReference.Contact);
            var node = binding.SupplyNode is { } id ? nodes.GetValueOrDefault(id) : null;
            if ((sourceRead || contactRead) != binding.SupplyNode.HasValue || sourceRead && node is not SupplySourceDescriptor)
                refuse("Presentation.Source");
            else if (contactRead && node is not SupplyContactDescriptor) refuse("Presentation.Contact");
            else if (binding.Driver == PresentationDriver.CommittedCharge && node is SupplySourceDescriptor { Payment: var payment } && !HoldsBalance(payment))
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

