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
    public static IReadOnlyList<BundleError> Validate(BundleEntry entry)
    {
        var errors = new List<BundleError>();
        void Refuse(string field) => errors.Add(new(BundleErrorCode.OutOfRange, $"{entry.Metadata.Id}.Signal.{field}"));
        var signal = entry.Signal;
        if (signal is null)
        {
            if (entry.Ports.Any(port => port.Domain == SimulationDomain.Signal) || entry.Electrical?.SupplyGraph?.Nodes.Any(node => node is SupplyContactDescriptor { Control: SignalStateContactControl }) == true) Refuse("Missing");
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

    private static void ValidatePorts(BundleEntry entry, SignalPayload signal, Dictionary<SignalNodeId, SignalNodeDescriptor> nodes, Action<string> Refuse)
    {
        var ports = new HashSet<PortId>();
        foreach (var binding in signal.Ports)
        {
            var declared = entry.Ports.Where(port => port.Id == binding.Port).ToArray();
            if (!ports.Add(binding.Port) || declared.Length != 1 || !nodes.TryGetValue(binding.Endpoint.Node, out var node))
            { Refuse("Port.Reference"); continue; }
            var port = declared[0];
            if (port.Domain != SimulationDomain.Signal || port.Signal != SignalTerminals.Kind(node, binding.Endpoint.Terminal) ||
                port.Direction != SignalTerminals.Direction(binding.Endpoint.Terminal))
                Refuse("Port.Terminal");
        }
        if (entry.Ports.Any(port => port.Domain == SimulationDomain.Signal && !ports.Contains(port.Id))) Refuse("Port.Missing");
    }

    private static void ValidateTopology(SignalPayload signal, Dictionary<SignalNodeId, SignalNodeDescriptor> nodes, Action<string> Refuse)
    {
        var graph = new List<SignalTopologyEdge>();
        var identities = nodes.Keys.Select((id, index) => (id, value: index)).ToDictionary(pair => pair.id, pair => pair.value);
        foreach (var edge in signal.Edges)
        {
            if (!nodes.TryGetValue(edge.Source.Node, out var source) || !nodes.TryGetValue(edge.Target.Node, out var target) ||
                !SignalTerminals.CanConnect(source, edge.Source, target, edge.Target))
            { Refuse("Edge.Terminal"); continue; }
            graph.Add(new(identities[source.Id], identities[target.Id], edge.Target.Terminal,
                SignalTerminals.Kind(source, edge.Source.Terminal) == PortSignalKind.Level));
        }
        try
        {
            SignalTopology.Validate(nodes.Values.Select(node => new SignalTopologyNode(identities[node.Id],
                SignalDescriptorRoute.Delays(node))).ToArray(), graph);
        }
        catch (ArgumentException) { Refuse("Topology"); }
    }

    private static void ValidateEvents(BundleEntry entry, Dictionary<SignalNodeId, SignalNodeDescriptor> nodes, Action<string> Refuse)
    {
        foreach (var occurrence in entry.Events)
            if (SimulationEvents.SignalSource(occurrence.Kind))
            {
                if (occurrence.SignalNode is not { } selected || !nodes.TryGetValue(selected, out var source) ||
                    !source.TryGetKind(out var kind) || !SignalObservationRules.Emits(kind, source.DeclaredElapsedSignal(), occurrence.Kind))
                    Refuse("Event.Source");
            }
            else if (occurrence.SignalNode is not null) Refuse("Event.UnexpectedSource");
    }

    private static void ValidatePresentation(BundleEntry entry, Dictionary<SignalNodeId, SignalNodeDescriptor> nodes, Action<string> Refuse)
    {
        foreach (var binding in entry.Presentation.Bindings)
            if (PresentationDriverRules.SignalSource(binding.Driver, binding.Event) &&
                (binding.SignalNode is not { } selected || !nodes.TryGetValue(selected, out var source) ||
                 !source.TryGetKind(out var kind) || !SignalObservationRules.Supports(kind, source.DeclaredElapsedSignal(), binding.Driver, binding.Event)))
                Refuse("Presentation.Source");
    }

    private static void ValidateContact(BundleEntry entry, Dictionary<SignalNodeId, SignalNodeDescriptor> nodes, Action<string> Refuse)
    {
        foreach (var contact in (entry.Electrical?.SupplyGraph?.Nodes ?? []).OfType<SupplyContactDescriptor>())
        {
            if (contact.Control is not SignalStateContactControl control) continue;
            if (!nodes.TryGetValue(control.Node, out var controlled) || !Enum.IsDefined(control.State) ||
                !AdmitsContact(controlled, control.State))
                Refuse("Contact.Control");
        }
    }

    private static bool AdmitsContact(SignalNodeDescriptor node, SignalContactState state)
    {
        // An unsupported descriptor already has an Operation diagnostic. Preserve the
        // contact diagnostic only at the counting boundary, which requires a Timer.
        if (!node.TryGetKind(out var kind)) return state == SignalContactState.Latched;
        return SignalDescriptorRoute.TryGet(kind, out var route) && route.Contact == state;
    }

    private delegate void ValidateSignal(BundleEntry entry, SignalNodeDescriptor node, Action<string> refuse);

    private static readonly FrozenDictionary<SignalNodeKind, ValidateSignal> Validators =
        new Dictionary<SignalNodeKind, ValidateSignal>
        {
            [SignalNodeKind.Timer] = For<SignalTimerDescriptor>(ValidateTimer),
            [SignalNodeKind.PulseCount] = For<SignalPulseCountDescriptor>(ValidateCount),
            [SignalNodeKind.Oscillator] = For<SignalOscillatorDescriptor>(ValidateOscillator),
            [SignalNodeKind.Contact] = For<SignalContactDescriptor>(ValidateContactNode),
            [SignalNodeKind.Orientation] = For<SignalOrientationDescriptor>(ValidateOrientation),
            [SignalNodeKind.Passage] = For<SignalPassageDescriptor>(ValidatePassage),
            [SignalNodeKind.ContactLoad] = For<SignalContactLoadDescriptor>(ValidateContactLoad),
            [SignalNodeKind.PhysicalRequest] = For<SignalPhysicalRequestDescriptor>(ValidateRequest),
            [SignalNodeKind.Integrity] = For<SignalIntegrityDescriptor>(ValidateIntegrity),
            [SignalNodeKind.Memory] = NoValidation,
            [SignalNodeKind.Indicator] = NoValidation,
        }.ToFrozenDictionary();

    private static ValidateSignal For<T>(Action<BundleEntry, T, Action<string>> validate) where T : SignalNodeDescriptor =>
        (entry, node, refuse) => validate(entry, (T)node, refuse);

    private static void NoValidation(BundleEntry entry, SignalNodeDescriptor node, Action<string> refuse) { }

    private static void ValidateNode(BundleEntry entry, SignalNodeDescriptor node, Action<string> refuse)
    {
        if (!node.TryGetKind(out var kind) || !Validators.TryGetValue(kind, out var validate)) refuse("Operation");
        else validate(entry, node, refuse);
    }

    private static void ValidateTimer(BundleEntry entry, SignalTimerDescriptor timer, Action<string> refuse)
    {
        if (!PositiveSeconds(entry, timer.DurationParameter) ||
            !TimerCompletionRoute.Admits(timer.Completion, timer.Boundary, timer.ElapsedSignal))
            refuse("Timer");
    }

    private static void ValidateCount(BundleEntry entry, SignalPulseCountDescriptor count, Action<string> refuse)
    {
        if (!Parameter(entry, count.TargetParameter, ParameterKind.WholeNumber, ParameterUnit.None, 1, 4294967296f))
            refuse("Count.Target");
    }

    private static void ValidateOrientation(BundleEntry entry, SignalOrientationDescriptor orientation, Action<string> refuse)
    {
        if (!Body(entry, orientation.Body, KinematicMode.Dynamic) || !float.IsFinite(orientation.ThresholdDegrees) ||
            orientation.ThresholdDegrees is < 4 or > 179) refuse("Orientation");
    }

    private static void ValidateContactLoad(BundleEntry entry, SignalContactLoadDescriptor load, Action<string> refuse)
    {
        ValidateLoad(entry, load, refuse);
        if (!Parameter(entry, load.MinimumMassParameter, ParameterKind.Real, ParameterUnit.Kilogram, float.Epsilon))
            refuse("Load.Parameter");
    }

    private static readonly FrozenDictionary<PhysicalRequestTargetKind, Func<MechanicalPayload, LocalPhysicalRequestTarget, bool>> RequestTargets =
        new Dictionary<PhysicalRequestTargetKind, Func<MechanicalPayload, LocalPhysicalRequestTarget, bool>>
        {
            [PhysicalRequestTargetKind.Retention] = static (mechanical, target) =>
                mechanical.Retentions?.Any(retention => retention.Id == target.Retention) == true,
            [PhysicalRequestTargetKind.FiniteWorkActuator] = static (mechanical, target) =>
                mechanical.FiniteWorkActuators?.Any(actuator => actuator.Id == target.Actuator) == true,
        }.ToFrozenDictionary();

    private static void ValidateRequest(BundleEntry entry, SignalPhysicalRequestDescriptor request, Action<string> refuse)
    {
        if (!Enum.IsDefined(request.Request) || !request.Target.IsValid ||
            !RequestTargets.TryGetValue(request.Target.Kind, out var owns) ||
            entry.Mechanical is not { } mechanical || !owns(mechanical, request.Target))
            refuse("PhysicalRequest");
    }

    /// <summary>An integrity node names an integrity observer of its own element (Sensors §3), with or without an outlet.</summary>
    private static void ValidateIntegrity(BundleEntry entry, SignalIntegrityDescriptor integrity, Action<string> refuse)
    {
        if (entry.Mechanical?.IntegrityObservers is not { } observers ||
            !observers.Any(observer => observer.Id == integrity.Observation))
            refuse("Integrity");
    }

    /// <summary>An oscillator needs a positive interval and an electrical PowerIn input port bound, in its supply graph, to a supply
    /// consumer node: that consumer's power is the oscillator's supply.</summary>
    private static void ValidateOscillator(BundleEntry entry, SignalOscillatorDescriptor oscillator, Action<string> refuse)
    {
        if (!PositiveSeconds(entry, oscillator.IntervalParameter) ||
            !entry.Ports.Any(port => port.Id == oscillator.SupplyInput && port.Domain == SimulationDomain.Electrical &&
                port.Direction == PortDirection.Input && port.Role == PortRole.PowerIn) ||
            !BindsConsumer(entry, oscillator.SupplyInput)) refuse("Oscillator");
    }

    private static bool BindsConsumer(BundleEntry entry, PortId port) =>
        entry.Electrical?.SupplyGraph is { } graph && graph.Ports.Any(binding => binding.Port == port &&
            graph.Nodes.Any(node => node.Id == binding.Endpoint.Node && node is SupplyConsumerDescriptor));

    private static void ValidateContactNode(BundleEntry entry, SignalContactDescriptor contact, Action<string> refuse)
    {
        if (!Body(entry, contact.Body, null) || !Parameter(entry, contact.ThresholdParameter, ParameterKind.Real, ParameterUnit.MetrePerSecond, 0, MathF.BitIncrement(64)) ||
            !TargetSelectors.TryGet(contact.Target.Kind, out _) ||
            (TargetSelectors.NamesTarget(contact.Target.Kind) ? string.IsNullOrWhiteSpace(contact.Target.NamedTarget) : contact.Target.NamedTarget is not null))
            refuse("Contact");
    }

    private static void ValidatePassage(BundleEntry entry, SignalPassageDescriptor passage, Action<string> refuse)
    {
        if (!Body(entry, passage.Frame, KinematicMode.Static) ||
            !Finite(passage.LocalPosition) || !float.IsFinite(passage.LocalRotation.LengthSquared()) ||
            MathF.Abs(passage.LocalRotation.LengthSquared() - 1) > 1e-6f ||
            !float.IsFinite(passage.ApertureRadius) || passage.ApertureRadius is < .01f or > 10 ||
            !float.IsFinite(passage.RearmClearance) || passage.RearmClearance is < .001f or > 10) refuse("Passage");
    }

    private static void ValidateLoad(BundleEntry entry, SignalContactLoadDescriptor load, Action<string> refuse)
    {
        var colliders = PackageBodyGeometry.Colliders(entry, load.Frame) ?? [];
        if (!Body(entry, load.Frame, null) || load.RegionCollider < 0 || load.RegionCollider >= colliders.Count ||
            colliders[load.RegionCollider].ShapeKind != CuriousContraptions.Abstractions.ColliderShapeKind.Box || colliders[load.RegionCollider].Rotation != Quaternion.Identity ||
            load.SupportingColliders is null || load.SupportingColliders.Count == 0 ||
            load.SupportingColliders.Distinct().Count() != load.SupportingColliders.Count ||
            load.SupportingColliders.Any(index => index < 0 || index >= colliders.Count) ||
            !Finite(load.LocalNormal) || MathF.Abs(load.LocalNormal.LengthSquared() - 1) > 1e-6f ||
            !float.IsFinite(load.MinimumAlignment) || load.MinimumAlignment is <= 0 or > 1 ||
            !float.IsFinite(load.ContactDistance) || load.ContactDistance is < 0 or > .01f ||
            !float.IsFinite(load.DepthMargin) || load.DepthMargin is < 0 or > .01f ||
            !float.IsFinite(load.ReleaseHoldSeconds) || load.ReleaseHoldSeconds is <= 0 or > 1)
            refuse("Load");
    }

    private static bool Parameter(BundleEntry entry, ParameterId id, ParameterKind kind, ParameterUnit unit, float minimum, float exclusiveMaximum = float.PositiveInfinity) =>
        entry.Metadata.Parameters.Any(parameter => parameter.Key == id.Value && parameter.Kind == kind &&
            parameter.Unit == unit && float.IsFinite(parameter.Minimum) && float.IsFinite(parameter.Maximum) &&
            parameter.Minimum >= minimum && parameter.Maximum < exclusiveMaximum);
    private static bool PositiveSeconds(BundleEntry entry, ParameterId id) => entry.Metadata.Parameters.Any(parameter => parameter.Key == id.Value &&
        parameter.Kind == ParameterKind.Real && parameter.Unit == ParameterUnit.Second &&
        float.IsFinite(parameter.Minimum) && parameter.Minimum > 0);

    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    private static bool Body(BundleEntry entry, PackageBodyIndex body, KinematicMode? mode)
    {
        var children = (entry.Mechanical?.Sliders.Count ?? 0) + (entry.Mechanical?.Hinges.Count ?? 0);
        if (body.Value < 0 || body.Value > children || entry.Footprint.Bodies == 0) return false;
        var motion = body.Value > 0 ? KinematicMode.Dynamic : entry.Mechanical?.KinematicMode ?? KinematicMode.Static;
        return mode is null || mode == motion;
    }
}
