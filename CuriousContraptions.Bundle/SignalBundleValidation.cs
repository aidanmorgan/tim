using System.Collections.Frozen;
using CuriousContraptions.Gpu;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Abstractions.Electrical;

namespace CuriousContraptions.Bundle;

/// <summary>Validates complete package-local signal declarations before consumers resolve any handles.</summary>
internal static class SignalBundleValidation
{
    /// <summary>Refuses one field of the signal declaration, with its typed reason when its rule has one.</summary>
    private delegate void Refusal(string field, AdmissionRefusal? reason = null);

    public static IReadOnlyList<BundleError> Validate(BundleEntry entry)
    {
        var errors = new List<BundleError>();
        void Refuse(string field, AdmissionRefusal? reason = null) =>
            errors.Add(new(reason is null ? BundleErrorCode.OutOfRange : BundleErrorCode.AdmissionRefused, $"{entry.Metadata.Id}.Signal.{field}{(reason is { } typed ? $": {typed}" : "")}") { Refusal = reason });
        var signal = entry.Signal;
        if (signal is null)
        {
            if (entry.Ports.Any(port => port.Domain == SimulationDomain.Signal) || SwitchedContacts(entry).Any()) Refuse("Missing");
            if (entry.Events.Any(occurrence => occurrence.SignalNode is not null || SimulationEvents.SignalSource(occurrence.Kind)))
                Refuse("Event.Source");
            return errors;
        }
        if (signal.Nodes is null || signal.Edges is null || signal.Ports is null)
        {
            Refuse("Collections");
            return errors;
        }
        var nodes = new Dictionary<SignalNodeId, SignalNodeDescriptor>();
        foreach (var node in signal.Nodes)
        {
            if (node is null || node.Id == default || !nodes.TryAdd(node.Id, node)) Refuse("Node.Identity");
            else ValidateNode(entry, node, Refuse);
        }
        ValidateEvents(entry, nodes, Refuse);
        ValidatePresentation(entry, nodes, Refuse);
        ValidateContact(entry, nodes, Refuse);
        ValidatePorts(entry, signal, nodes, Refuse);
        ValidateTopology(signal, nodes, Refuse);
        return errors;
    }

    private static void ValidatePorts(BundleEntry entry, SignalPayload signal, Dictionary<SignalNodeId, SignalNodeDescriptor> nodes, Refusal refuse)
    {
        var ports = new HashSet<PortId>();
        foreach (var binding in signal.Ports)
        {
            var declared = entry.Ports.Where(port => port.Id == binding.Port).ToArray();
            if (!ports.Add(binding.Port) || declared.Length != 1 || !nodes.TryGetValue(binding.Endpoint.Node, out var node))
            { refuse("Port.Reference"); continue; }
            var port = declared[0];
            if (port.Domain != SimulationDomain.Signal || port.Signal is null || port.Signal != SignalTerminals.Kind(node, binding.Endpoint) ||
                port.Direction != SignalTerminals.Direction(binding.Endpoint.Terminal))
                refuse("Port.Terminal");
        }
        if (entry.Ports.Any(port => port.Domain == SimulationDomain.Signal && !ports.Contains(port.Id))) refuse("Port.Missing");
    }

    private static void ValidateTopology(SignalPayload signal, Dictionary<SignalNodeId, SignalNodeDescriptor> nodes, Refusal refuse)
    {
        var graph = new List<SignalTopologyEdge>();
        var identities = nodes.Keys.Select((id, index) => (id, value: index)).ToDictionary(pair => pair.id, pair => pair.value);
        foreach (var edge in signal.Edges)
        {
            if (!nodes.TryGetValue(edge.Source.Node, out var source) || !nodes.TryGetValue(edge.Target.Node, out var target) ||
                !SignalTerminals.CanConnect(source, edge.Source, target, edge.Target) ||
                SignalTerminals.InputOrdinal(target, edge.Target) is not { } ordinal)
            { refuse("Edge.Terminal"); continue; }
            graph.Add(new(identities[source.Id], identities[target.Id], edge.Target.Terminal,
                SignalTerminals.Kind(source, edge.Source) == PortSignalKind.Level, ordinal));
        }
        try
        {
            _ = SignalTopology.Validate(nodes.Values.Select(node => new SignalTopologyNode(identities[node.Id],
                SignalDescriptorRoute.Delays(node))).ToArray(), graph);
        }
        catch (ArgumentException) { refuse("Topology"); }
    }

    private static void ValidateEvents(BundleEntry entry, Dictionary<SignalNodeId, SignalNodeDescriptor> nodes, Refusal refuse)
    {
        foreach (var occurrence in entry.Events)
            if (SimulationEvents.SignalSource(occurrence.Kind))
            {
                if (occurrence.SignalNode is not { } selected || !nodes.TryGetValue(selected, out var source) ||
                    !source.TryGetKind(out var kind) || !SignalObservationRules.Emits(kind, source.DeclaredElapsedSignal(), occurrence.Kind))
                    refuse("Event.Source");
            }
            else if (occurrence.SignalNode is not null) refuse("Event.UnexpectedSource");
    }

    private static void ValidatePresentation(BundleEntry entry, Dictionary<SignalNodeId, SignalNodeDescriptor> nodes, Refusal refuse)
    {
        foreach (var binding in entry.Presentation.Bindings)
            if (PresentationDriverRules.SignalSource(binding.Driver, binding.Event) &&
                (binding.SignalNode is not { } selected || !nodes.TryGetValue(selected, out var source) ||
                 !source.TryGetKind(out var kind) || !SignalObservationRules.Supports(kind, source.DeclaredElapsedSignal(), binding.Driver, binding.Event) ||
                 binding.Driver == PresentationDriver.CommittedContactLoadPhase && source is not SignalThresholdDescriptor { Observation: ContactLoadObservation }))
                refuse("Presentation.Source");
    }

    /// <summary>Every signal state that switches a supply contact of this package, those a choice selects included.</summary>
    private static IEnumerable<SignalStateContactControl> SwitchedContacts(BundleEntry entry) =>
        (entry.Electrical?.SupplyGraph?.Nodes ?? []).OfType<SupplyContactDescriptor>().SelectMany(static contact => contact.Control switch
        {
            SignalStateContactControl control => [control],
            ChoiceContactControl { Options: { } options } => options.Select(static option => option.Control).OfType<SignalStateContactControl>(),
            _ => Enumerable.Empty<SignalStateContactControl>()
        });

    private static void ValidateContact(BundleEntry entry, Dictionary<SignalNodeId, SignalNodeDescriptor> nodes, Refusal refuse)
    {
        foreach (var control in SwitchedContacts(entry))
            if (!nodes.TryGetValue(control.Node, out var controlled) || !ClosedSet.IsDefined(control.State) || !AdmitsContact(controlled, control.State))
                refuse("Contact.Control");
    }

    private static bool AdmitsContact(SignalNodeDescriptor node, SignalContactState state)
    {
        // An unsupported descriptor already has an Operation diagnostic. Preserve the
        // contact diagnostic only at the counting boundary, which requires a Timer.
        if (!node.TryGetKind(out var kind)) return state == SignalContactState.Latched;
        return SignalDescriptorRoute.TryGet(kind, out var route) && route.Contact == state;
    }

    private delegate void ValidateSignal(BundleEntry entry, SignalNodeDescriptor node, Refusal refuse);
    private delegate void ValidateDescriptor<in T>(BundleEntry entry, T node, Refusal refuse) where T : SignalNodeDescriptor;

    private static readonly FrozenDictionary<SignalNodeKind, ValidateSignal> Validators =
        new Dictionary<SignalNodeKind, ValidateSignal>
        {
            [SignalNodeKind.Timer] = For<SignalTimerDescriptor>(ValidateTimer),
            [SignalNodeKind.PulseCount] = For<SignalPulseCountDescriptor>(ValidateCount),
            [SignalNodeKind.Oscillator] = For<SignalOscillatorDescriptor>(ValidateOscillator),
            [SignalNodeKind.Contact] = For<SignalContactDescriptor>(ValidateContactNode),
            [SignalNodeKind.Orientation] = For<SignalOrientationDescriptor>(ValidateOrientation),
            [SignalNodeKind.Passage] = For<SignalPassageDescriptor>(ValidatePassage),
            [SignalNodeKind.Threshold] = For<SignalThresholdDescriptor>(static (entry, threshold, refuse) =>
            {
                if (ThresholdBundleValidation.Refusal(entry, threshold) is { } reason) refuse("Threshold", reason);
            }),
            [SignalNodeKind.PhysicalRequest] = For<SignalPhysicalRequestDescriptor>(ValidateRequest),
            [SignalNodeKind.Integrity] = For<SignalIntegrityDescriptor>(ValidateIntegrity),
            [SignalNodeKind.Edge] = For<SignalSupplyEdgeDescriptor>(static (entry, edge, refuse) =>
            {
                if (!ClosedSet.IsDefined(edge.Polarity) || !OwnsSupply(entry, edge.Supply)) refuse("Edge");
            }),
            [SignalNodeKind.Boolean] = For<SignalBooleanDescriptor>(static (_, boolean, refuse) =>
            {
                // As a supply gate (D6): two or more inputs, at most the engine maximum, each named once.
                if (!ClosedSet.IsDefined(boolean.Combination) || boolean.Inputs is not { Count: >= 2 and <= LogicGateRoutes.MaximumInputs } inputs ||
                    inputs.Contains(default) || inputs.Distinct().Count() != inputs.Count) refuse("Boolean");
            }),
            [SignalNodeKind.Memory] = static (_, _, _) => { },
            [SignalNodeKind.Indicator] = static (_, _, _) => { },
        }.ToFrozenDictionary();

    private static ValidateSignal For<T>(ValidateDescriptor<T> validate) where T : SignalNodeDescriptor =>
        (entry, node, refuse) => validate(entry, (T)node, refuse);

    private static void ValidateNode(BundleEntry entry, SignalNodeDescriptor node, Refusal refuse)
    {
        if (!node.TryGetKind(out var kind) || !Validators.TryGetValue(kind, out var validate)) refuse("Operation");
        else validate(entry, node, refuse);
    }

    private static void ValidateTimer(BundleEntry entry, SignalTimerDescriptor timer, Refusal refuse)
    {
        if (!Parameter(entry, timer.DurationParameter, ParameterKind.Real, ParameterUnit.Second, 0, MathF.BitIncrement(RunLength.Maximum.Seconds)) ||
            !TimerCompletionRoute.Admits(timer.Completion, timer.Boundary, timer.ElapsedSignal))
            refuse("Timer");
    }

    private static void ValidateCount(BundleEntry entry, SignalPulseCountDescriptor count, Refusal refuse)
    {
        if (!Parameter(entry, count.TargetParameter, ParameterKind.WholeNumber, ParameterUnit.None, 1, 4294967296f))
            refuse("Count.Target");
    }

    private static void ValidateOrientation(BundleEntry entry, SignalOrientationDescriptor orientation, Refusal refuse)
    {
        if (!Body(entry, orientation.Body, KinematicMode.Dynamic) || !float.IsFinite(orientation.ThresholdDegrees) ||
            orientation.ThresholdDegrees is < 4 or > 179) refuse("Orientation");
    }

    private static readonly FrozenDictionary<PhysicalRequestTargetKind, Func<MechanicalPayload, LocalPhysicalRequestTarget, bool>> RequestTargets =
        new Dictionary<PhysicalRequestTargetKind, Func<MechanicalPayload, LocalPhysicalRequestTarget, bool>>
        {
            [PhysicalRequestTargetKind.Retention] = static (mechanical, target) =>
                mechanical.Retentions?.Any(retention => retention.Id == target.Retention) == true,
            [PhysicalRequestTargetKind.FiniteWorkActuator] = static (mechanical, target) =>
                mechanical.FiniteWorkActuators?.Any(actuator => actuator.Id == target.Actuator) == true,
            [PhysicalRequestTargetKind.GasOutlet] = static (mechanical, target) =>
                mechanical.GasStores?.Any(store => store.Id == target.GasStore) == true,
        }.ToFrozenDictionary();

    private static void ValidateRequest(BundleEntry entry, SignalPhysicalRequestDescriptor request, Refusal refuse)
    {
        if (!ClosedSet.IsDefined(request.Request) || !request.Target.IsValid ||
            !RequestTargets.TryGetValue(request.Target.Kind, out var owns) ||
            entry.Mechanical is not { } mechanical || !owns(mechanical, request.Target))
            refuse("PhysicalRequest");
    }

    /// <summary>An integrity node names an integrity observer of its own element (Sensors §3).</summary>
    private static void ValidateIntegrity(BundleEntry entry, SignalIntegrityDescriptor integrity, Refusal refuse)
    {
        if (entry.Mechanical?.IntegrityObservers is not { } observers ||
            !observers.Any(observer => observer.Id == integrity.Observation))
            refuse("Integrity");
    }

    /// <summary>An oscillator needs a positive interval and a supply node of its own package: that node's power is the oscillator's
    /// supply.</summary>
    private static void ValidateOscillator(BundleEntry entry, SignalOscillatorDescriptor oscillator, Refusal refuse)
    {
        if (!Parameter(entry, oscillator.IntervalParameter, ParameterKind.Real, ParameterUnit.Second, float.Epsilon) ||
            !OwnsSupply(entry, oscillator.Supply)) refuse("Oscillator");
    }

    private static bool OwnsSupply(BundleEntry entry, LocalSupplyNodeId supply) =>
        entry.Electrical?.SupplyGraph?.Nodes?.Any(node => node is not null && node.Id == supply) == true;

    private static void ValidateContactNode(BundleEntry entry, SignalContactDescriptor contact, Refusal refuse)
    {
        if (!Body(entry, contact.Body, null) || !Parameter(entry, contact.ThresholdParameter, ParameterKind.Real, ParameterUnit.MetrePerSecond, 0, MathF.BitIncrement(64)) ||
            !TargetSelectors.IsWellFormed(contact.Target))
            refuse("Contact");
    }

    private static void ValidatePassage(BundleEntry entry, SignalPassageDescriptor passage, Refusal refuse)
    {
        if (!Body(entry, passage.Frame, null) ||
            !Finite(passage.LocalPosition) || !float.IsFinite(passage.LocalRotation.LengthSquared()) ||
            MathF.Abs(passage.LocalRotation.LengthSquared() - 1) > 1e-6f ||
            !float.IsFinite(passage.ApertureRadius) || passage.ApertureRadius is < .01f or > 10 ||
            !float.IsFinite(passage.RearmClearance) || passage.RearmClearance is < .001f or > 10) refuse("Passage");
    }

    private static bool Parameter(BundleEntry entry, ParameterId id, ParameterKind kind, ParameterUnit unit, float minimum, float exclusiveMaximum = float.PositiveInfinity) =>
        entry.Metadata.Parameters.Any(parameter => parameter.Key == id.Value && parameter.Kind == kind &&
            parameter.Unit == unit && float.IsFinite(parameter.Minimum) && float.IsFinite(parameter.Maximum) &&
            parameter.Minimum >= minimum && parameter.Maximum < exclusiveMaximum);

    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    /// <summary>Whether a package body exists and, when <paramref name="mode"/> is given, moves that way.</summary>
    internal static bool Body(BundleEntry entry, PackageBodyIndex body, KinematicMode? mode)
    {
        var children = (entry.Mechanical?.Sliders.Count ?? 0) + (entry.Mechanical?.Hinges.Count ?? 0);
        if (body.Value < 0 || body.Value > children || entry.Footprint.Bodies == 0) return false;
        var motion = body.Value > 0 ? KinematicMode.Dynamic : entry.Mechanical?.KinematicMode ?? KinematicMode.Static;
        return mode is null || mode == motion;
    }
}
