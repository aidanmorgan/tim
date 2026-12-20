using CuriousContraptions.Bundle;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Abstractions.Electrical;
using System;
using System.Collections.Generic;
using System.Collections.Frozen;
using System.Linq;
using System.Numerics;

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
        var passages = new List<PassageSensorDeclaration>();
        foreach (var resolved in graph.Nodes)
            if (resolved.Declaration is SignalPassageDescriptor passage)
                passages.Add(PassageSensorFor(construction.Instances.Single(owner => owner.Id == resolved.Owner),
                    passage, construction.Instances.Identities));
        return core.CreateActivation(nodes, Edges(graph), new WorkshopGpuProfile(construction.Settings.Simulation,
            construction.Settings.Physical, new(1)).Substeps, passages.ToArray(),
            construction.Instances.SelectMany(instance =>
                (DeclaredPhysics.Of(instance.PartId).Electrical?.SupplyGraph?.Nodes ?? []).OfType<SupplyContactDescriptor>()
                    .Where(contact => contact.Control is SignalStateContactControl)
                    .Select(contact => new CompiledSignalContact(
                        construction.Instances.Identities[instance.Id].Supply[contact.Id].Node, instance.Id,
                        construction.Instances.Identities[instance.Id].Signals[((SignalStateContactControl)contact.Control).Node].Node,
                        ((SignalStateContactControl)contact.Control).State))).ToArray());
    }

    public static ActivationEdge[] Edges(WorkshopSignalGraph graph) =>
        graph.Edges.Select(edge => new ActivationEdge(edge.Source, edge.Target,
            PortRoles.TryGetInputRole(edge.Input, out var role) ? role : throw new ArgumentException("Unsupported input terminal."))).ToArray();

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
            [SignalNodeKind.ContactLoad] = CompileLoad,
            [SignalNodeKind.Timer] = CompileTimer,
            [SignalNodeKind.PulseCount] = static (in CompileInput input, SignalNodeDescriptor descriptor) =>
                input.Declare(ActivationNodeKind.Counter) with
                {
                    TargetCount = CounterTarget(input.Owner.Parameters[((SignalPulseCountDescriptor)descriptor).TargetParameter])
                },
            [SignalNodeKind.PhysicalRequest] = CompileRequest,
            [SignalNodeKind.Memory] = static (in CompileInput input, SignalNodeDescriptor _) => input.Declare(ActivationNodeKind.StateLatch),
            [SignalNodeKind.Indicator] = static (in CompileInput input, SignalNodeDescriptor _) =>
                input.Declare(IndicatorKind(input.Node.Id, input.Graph)),
            [SignalNodeKind.Oscillator] = CompileOscillator,
            [SignalNodeKind.Integrity] = static (in CompileInput input, SignalNodeDescriptor descriptor) =>
                input.Declare(ActivationNodeKind.IntegritySource) with
                {
                    Integrity = input.OwnerIdentities.IntegrityObservers[((SignalIntegrityDescriptor)descriptor).Observation]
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

    private static ActivationNodeDeclaration CompileLoad(in CompileInput input, SignalNodeDescriptor descriptor) =>
        input.Declare(ActivationNodeKind.ContactLoadSource) with
        {
            ContactLoad = input.SignalIds.ContactLoad,
            ReleaseHoldTicks = input.Core.TimerDuration(((SignalContactLoadDescriptor)descriptor).ReleaseHoldSeconds, input.Cadence)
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

    private static ActivationNodeDeclaration CompileOscillator(in CompileInput input, SignalNodeDescriptor descriptor)
    {
        var oscillator = (SignalOscillatorDescriptor)descriptor;
        return input.Declare(ActivationNodeKind.Oscillator) with
        {
            IntervalTicks = input.Duration(oscillator.IntervalParameter),
            PowerProvider = Provider(input.Construction, input.Node.Owner, oscillator.SupplyInput)
        };
    }

    private static readonly FrozenDictionary<PhysicalRequestTargetKind, Func<CompiledPartIdentities, LocalPhysicalRequestTarget, PhysicalRequestTarget>> RequestTargets =
        new Dictionary<PhysicalRequestTargetKind, Func<CompiledPartIdentities, LocalPhysicalRequestTarget, PhysicalRequestTarget>>
        {
            [PhysicalRequestTargetKind.Retention] = static (identities, target) =>
                PhysicalRequestTarget.ForRetention(identities.Retentions[target.Retention]),
            [PhysicalRequestTargetKind.FiniteWorkActuator] = static (identities, target) =>
                PhysicalRequestTarget.ForActuator(identities.FiniteWorkActuators[target.Actuator]),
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

    private static SupplyNodeId Provider(WorkshopConstruction construction, GpuBodyId owner, PortId input)
    {
        var instance = construction.Instances.Single(instance => instance.Id == owner);
        var endpoint = WorkshopSupplyCompiler.Endpoint(DeclaredPhysics.Of(instance.PartId), input);
        if (endpoint.Terminal != SupplyTerminal.PowerIn)
            throw new WorkshopEditRejectedException(WorkshopEditRejection.InvalidConnection,
                "An oscillator selects a declared power input.");
        var incoming = construction.Connections.FirstOrDefault(link =>
            link.Domain == WorkshopConnectionDomain.Electrical && link.Target == owner && link.Input == input);
        if (incoming.Source.Value == 0) return default;
        var supplier = construction.Instances.Single(i => i.Id == incoming.Source);
        var sourceEndpoint = WorkshopSupplyCompiler.Endpoint(DeclaredPhysics.Of(supplier.PartId), incoming.Output);
        return construction.Instances.Identities[supplier.Id].Supply[sourceEndpoint.Node].Node;
    }

    public static uint CounterTarget(float value)
    {
        if (!float.IsFinite(value) || value < 1 || value >= 4294967296f || value != MathF.Truncate(value))
            throw new ArgumentOutOfRangeException(nameof(value));
        return checked((uint)value);
    }

    public static ActivationNodeKind IndicatorKind(ActivationNodeId id, WorkshopSignalGraph graph) =>
        graph.Edges.Any(edge => edge.Target == id && graph.Nodes.Any(node => node.Id == edge.Source &&
            SignalTerminals.Kind(node.Declaration, SignalTerminal.Output) == PortSignalKind.Level))
            ? ActivationNodeKind.LevelIndicator : ActivationNodeKind.StickyFirstInput;

    public static PassageSensorDeclaration PassageSensorFor(IWorkshopInstance owner, SignalPassageDescriptor passage,
        CompiledIdentityMap identities)
    {
        var rotation = new Quaternion(owner.Rotation.X, owner.Rotation.Y, owner.Rotation.Z, owner.Rotation.W);
        var offset = Vector3.Transform(passage.LocalPosition, rotation) * 16f;
        var turn = Quaternion.Normalize(rotation * passage.LocalRotation);
        return new(identities[owner.Id].Signals[passage.Id].Passage, identities.Body(owner.Id, passage.Frame), owner.Cell,
            new(owner.Local.X + offset.X, owner.Local.Y + offset.Y, owner.Local.Z + offset.Z),
            new(turn.X, turn.Y, turn.Z, turn.W), new(passage.ApertureRadius), new(passage.RearmClearance));
    }
}
