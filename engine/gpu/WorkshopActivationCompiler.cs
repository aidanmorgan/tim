using CuriousContraptions.Bundle;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Abstractions.Electrical;
using System;
using System.Collections.Generic;
using System.Collections.Frozen;
using System.Linq;

namespace CuriousContraptions.Gpu;

public static class WorkshopActivationCompiler
{
    public static IActivationProgram Compile(ICoreServices core, IBundleServices bundle, WorkshopConstruction construction) =>
        Compile(core, bundle, construction, null);

    internal static IActivationProgram Compile(ICoreServices core, IBundleServices bundle, WorkshopConstruction construction,
        PuzzleDefinition? definition)
    {
        construction.Validate(core.Supply, bundle, definition);
        var graph = new WorkshopSignalGraph(construction.Instances, construction.Connections);
        var nodes = graph.Nodes.Select(node => CompileNode(core, construction, graph, node)).ToArray();
        return core.CreateActivation(nodes, Edges(graph), new WorkshopGpuProfile(construction.Settings.Simulation,
            construction.Settings.Physical, new(1)).Substeps,
            construction.Instances.OfType<WorkshopGenericInstance>().SelectMany(instance =>
                (DeclaredPhysics.Of(instance.PartId).Electrical?.SupplyGraph?.Nodes ?? []).OfType<SupplyContactDescriptor>()
                    .Select(contact => CompileContact(construction.Instances.Identities[instance.Id], instance, contact))).ToArray());
    }

    public static ActivationEdge[] Edges(WorkshopSignalGraph graph) =>
        graph.Edges.Select(edge => new ActivationEdge(edge.Source, edge.Target,
            PortRoles.TryGetInputRole(edge.Input, out var role) ? role : throw new ArgumentException("Unsupported input terminal."),
            edge.InputOrdinal)).ToArray();

    /// <summary>What closes one declared supply contact: the control its descriptor names, or the control its choice parameter selects.</summary>
    private static CompiledSignalContact CompileContact(CompiledPartIdentities identities, WorkshopGenericInstance instance, SupplyContactDescriptor contact)
    {
        var control = contact.Control is ChoiceContactControl choice ? Chosen(instance, choice) : contact.Control;
        var node = identities.Supply[contact.Id].Node;
        return control switch
        {
            SignalStateContactControl signal => new(node, instance.Id, identities.Signals[signal.Node].Node, signal.State),
            FixedContactControl { Closed: true } => new(node, instance.Id, default, SignalContactState.Closed),
            FixedContactControl => new(node, instance.Id, default, SignalContactState.Open),
            _ => throw new ArgumentException("Unsupported supply contact control.")
        };
    }

    private static SupplyContactControl Chosen(WorkshopGenericInstance instance, ChoiceContactControl choice)
    {
        var parameter = DeclaredPhysics.Of(instance.PartId).Metadata.Parameters.Single(parameter => new ParameterId(parameter.Key) == choice.Parameter);
        var option = parameter.Options[(int)instance.Parameters[choice.Parameter]];
        return choice.Options.Single(entry => entry.Option == option).Control;
    }

    private readonly record struct CompileInput(ICoreServices Core, WorkshopConstruction Construction,
        WorkshopSignalGraph Graph, ResolvedSignalNode Node, WorkshopGenericInstance Owner,
        CompiledPartIdentities OwnerIdentities, CompiledSignalIdentities SignalIds)
    {
        public SimulationCadence Cadence => Construction.Settings.Simulation;
        public ActivationNodeDeclaration Declare(ActivationNodeKind kind) => new(Node.Id, Node.Owner, kind, default);
        public uint Duration(ParameterId parameter) => Core.TimerDuration(Owner.Parameters[parameter], Cadence);
    }

    private delegate ActivationNodeDeclaration CompileSignal(in CompileInput input, SignalNodeDescriptor descriptor);

    private static readonly FrozenDictionary<SignalNodeKind, CompileSignal> NodeRoutes =
        new Dictionary<SignalNodeKind, CompileSignal>
        {
            [SignalNodeKind.Contact] = static (in CompileInput input, SignalNodeDescriptor _) =>
                input.Declare(ActivationNodeKind.ContactSource) with { Trigger = input.SignalIds.Trigger },
            [SignalNodeKind.Orientation] = static (in CompileInput input, SignalNodeDescriptor _) =>
                input.Declare(ActivationNodeKind.OrientationSource) with { Sensor = input.SignalIds.Orientation },
            [SignalNodeKind.Passage] = static (in CompileInput input, SignalNodeDescriptor _) =>
                input.Declare(ActivationNodeKind.PassageSource) with { Passage = input.SignalIds.Passage },
            [SignalNodeKind.Threshold] = CompileThreshold,
            [SignalNodeKind.Timer] = CompileTimer,
            [SignalNodeKind.PulseCount] = static (in CompileInput input, SignalNodeDescriptor descriptor) =>
                input.Declare(ActivationNodeKind.PulseCount) with
                {
                    TargetCount = PulseCountTarget(input.Owner.Parameters[((SignalPulseCountDescriptor)descriptor).TargetParameter])
                },
            [SignalNodeKind.PhysicalRequest] = CompileRequest,
            [SignalNodeKind.Memory] = static (in CompileInput input, SignalNodeDescriptor _) => input.Declare(ActivationNodeKind.Memory),
            [SignalNodeKind.Indicator] = static (in CompileInput input, SignalNodeDescriptor _) =>
                input.Declare(IndicatorKind(input.Node.Id, input.Graph)),
            [SignalNodeKind.Oscillator] = static (in CompileInput input, SignalNodeDescriptor descriptor) =>
                input.Declare(ActivationNodeKind.Oscillator) with
                {
                    IntervalTicks = input.Duration(((SignalOscillatorDescriptor)descriptor).IntervalParameter),
                    Supply = input.OwnerIdentities.Supply[((SignalOscillatorDescriptor)descriptor).Supply].Node
                },
            [SignalNodeKind.Integrity] = static (in CompileInput input, SignalNodeDescriptor descriptor) =>
                input.Declare(ActivationNodeKind.IntegritySource) with
                {
                    Integrity = input.OwnerIdentities.IntegrityObservers[((SignalIntegrityDescriptor)descriptor).Observation]
                },
            [SignalNodeKind.Edge] = static (in CompileInput input, SignalNodeDescriptor descriptor) =>
                input.Declare(ActivationNodeKind.Edge) with
                {
                    Supply = input.OwnerIdentities.Supply[((SignalSupplyEdgeDescriptor)descriptor).Supply].Node,
                    Edge = ((SignalSupplyEdgeDescriptor)descriptor).Polarity
                },
            [SignalNodeKind.Boolean] = static (in CompileInput input, SignalNodeDescriptor descriptor) =>
                input.Declare(ActivationNodeKind.Boolean) with
                {
                    Operation = ((SignalBooleanDescriptor)descriptor).Combination, InputCount = ((SignalBooleanDescriptor)descriptor).Inputs.Count
                },
        }.ToFrozenDictionary();

    private static ActivationNodeDeclaration CompileNode(ICoreServices core, WorkshopConstruction construction, WorkshopSignalGraph graph,
        ResolvedSignalNode node)
    {
        var owner = (WorkshopGenericInstance)construction.Instances.Single(instance => instance.Id == node.Owner);
        var identities = construction.Instances.Identities[node.Owner];
        var input = new CompileInput(core, construction, graph, node, owner, identities, identities.Signals[node.Declaration.Id]);
        if (!node.Declaration.TryGetKind(out var kind) || !NodeRoutes.TryGetValue(kind, out var compile))
            throw new ArgumentException("Unsupported signal operation.");
        return compile(in input, node.Declaration);
    }

    /// <summary>A threshold's observation, levels and holds from its owner's parameters. Its levels are declared in the observation's unit;
    /// a hinge's are in degrees, and its committed angle is in radians.</summary>
    private static ActivationNodeDeclaration CompileThreshold(in CompileInput input, SignalNodeDescriptor descriptor)
    {
        var threshold = (SignalThresholdDescriptor)descriptor;
        var parameters = input.Owner.Parameters.ToBundleValues();
        var observation = Observe(input.OwnerIdentities, input.SignalIds, threshold.Observation);
        var scale = observation.Kind == ScalarObservationKind.RevoluteAngle ? MathF.PI / 180f : 1f;
        var on = threshold.On.Evaluate(parameters);
        return input.Declare(ActivationNodeKind.Threshold) with
        {
            Threshold = new(observation, threshold.Sense, on * scale, threshold.Off.Resolve(on, parameters) * scale,
                threshold.Rearm is { } rearm ? rearm.Resolve(on, parameters) * scale : null,
                input.Core.TimerDuration(threshold.AssertHold.Evaluate(parameters), input.Cadence),
                input.Core.TimerDuration(threshold.ReleaseHold.Evaluate(parameters), input.Cadence), threshold.Crossing)
        };
    }

    private static ScalarObservation Observe(CompiledPartIdentities identities, CompiledSignalIdentities signal, ScalarObservationDescriptor observation) =>
        observation switch
        {
            ContactLoadObservation => ScalarObservation.ContactLoad(signal.ContactLoad),
            CoordinateObservation { Coordinate.Kind: CoordinateKind.Prismatic } slider =>
                ScalarObservation.Prismatic(identities.Sliders[slider.Coordinate.Index].Joint, slider.Measure),
            CoordinateObservation { Coordinate.Kind: CoordinateKind.Revolute } hinge =>
                ScalarObservation.RevoluteAngle(identities.Hinges[hinge.Coordinate.Index].Joint),
            GasPressureObservation gas => ScalarObservation.GasPressure(identities.GasStores[gas.Store]),
            StoreFractionObservation store => ScalarObservation.StoreFraction(identities.EnergyStores[store.Store]),
            SourceFractionObservation source => ScalarObservation.SourceFraction(identities.Supply[source.Source].Source),
            ConsumerGrantObservation consumer => ScalarObservation.ConsumerGrant(identities.Supply[consumer.Consumer].Node),
            _ => throw new ArgumentException("Unsupported threshold observation.")
        };

    private static ActivationNodeDeclaration CompileTimer(in CompileInput input, SignalNodeDescriptor descriptor)
    {
        var timer = (SignalTimerDescriptor)descriptor;
        return input.Declare(ActivationNodeKind.Timer) with
        {
            DurationTicks = input.Duration(timer.DurationParameter),
            Completion = timer.Completion, Boundary = timer.Boundary, ElapsedSignal = timer.ElapsedSignal
        };
    }

    private static readonly FrozenDictionary<PhysicalRequestTargetKind, Func<CompiledPartIdentities, LocalPhysicalRequestTarget, PhysicalRequestTarget>> RequestTargets =
        new Dictionary<PhysicalRequestTargetKind, Func<CompiledPartIdentities, LocalPhysicalRequestTarget, PhysicalRequestTarget>>
        {
            [PhysicalRequestTargetKind.Retention] = static (identities, target) =>
                PhysicalRequestTarget.ForRetention(identities.Retentions[target.Retention]),
            [PhysicalRequestTargetKind.FiniteWorkActuator] = static (identities, target) =>
                PhysicalRequestTarget.ForActuator(identities.FiniteWorkActuators[target.Actuator]),
            [PhysicalRequestTargetKind.GasOutlet] = static (identities, target) =>
                PhysicalRequestTarget.ForGasOutlet(identities.GasStores[target.GasStore]),
        }.ToFrozenDictionary();

    private static ActivationNodeDeclaration CompileRequest(in CompileInput input, SignalNodeDescriptor descriptor)
    {
        var request = (SignalPhysicalRequestDescriptor)descriptor;
        if (!RequestTargets.TryGetValue(request.Target.Kind, out var resolve))
            throw new ArgumentException("Unsupported physical request target.");
        return input.Declare(ActivationNodeKind.PhysicalRequest) with
        {
            RequestTarget = resolve(input.OwnerIdentities, request.Target), RequestOperation = request.Request
        };
    }

    public static uint PulseCountTarget(float value)
    {
        if (!float.IsFinite(value) || value < 1 || value >= 4294967296f || value != MathF.Truncate(value))
            throw new ArgumentOutOfRangeException(nameof(value));
        return checked((uint)value);
    }

    public static ActivationNodeKind IndicatorKind(ActivationNodeId id, WorkshopSignalGraph graph) =>
        graph.Edges.Any(edge => edge.Target == id && edge.Kind == PortSignalKind.Level)
            ? ActivationNodeKind.Level : ActivationNodeKind.StickyFirstInput;
}
