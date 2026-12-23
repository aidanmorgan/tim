using CuriousContraptions.Bundle;
using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

/// <summary>Main-owned compilation of one installation for simulation, animation and native execution.</summary>
public static class WorkshopSceneCompiler
{
    private static CompiledPresentationBinding CompileBinding(PresentationBinding binding, PartId partId) =>
        new(binding.Property, binding.Driver, binding.Mapping, binding.From, binding.To, binding.Curve, binding.Duration,
            binding.Overlap, binding.Threshold, binding.Response,
            binding.Socket.HasValue ? WorkshopSupplyCompiler.Socket(DeclaredPhysics.Of(partId), binding.Socket.Value) : null,
            binding.Event, binding.EventMagnitude, binding.StateValues, binding.FourStateValues, binding.PrismaticValues, binding.FiniteWorkValues, binding.ImpulsePeak, binding.ImpulseVisibility, binding.ImpulseTiming);

    private static SupplyConsumer ResolveActuator(CompiledPartIdentities ids, CoordinateReference coordinate) =>
        WorkshopPhysicsCompiler.CompiledCoordinates.TryGetValue(coordinate.Kind, out var route) &&
            coordinate.Index >= 0 && coordinate.Index < route.Count(ids) && WorkshopPhysicsCompiler.TryDriveConsumer(ids, coordinate, out var consumer)
            ? consumer
            : throw new ArgumentException("Unsupported or out-of-range actuator coordinate.");

    public static ICompiledScene Compile(ICoreServices core, IBundleServices bundle, WorkshopConstruction construction, PhysicsDocumentId document, CompiledSceneId identity)
    {
        foreach (var instance in construction.Instances)
            if (instance.PartId == default || !DeclaredPhysics.Entries.ContainsKey(instance.PartId))
                throw new WorkshopEditRejectedException(WorkshopEditRejection.UnsupportedPart,
                    instance.PartId == default ? "An element identity is required." : $"No declaration exists for '{instance.PartId}'.");
        construction.Validate(core.Supply, bundle);
        var physics = WorkshopPhysicsCompiler.Compile(core, bundle, construction, document);
        RefuseUninstallableCapture(construction, physics);
        var activation = WorkshopActivationCompiler.Compile(core, bundle, construction);
        var nodes = activation.Nodes.ToArray();
        var tracks = new List<CompiledPresentationTrack>(16);
        var runControls = new List<RunControlRow>(16);
        foreach (var instance in construction.Instances)
        {
            var bindings = DeclaredPhysics.Of(instance.PartId).Presentation.Bindings;
            var owner = (WorkshopGenericInstance)instance;
            CompileRunControls(core, bundle, construction, physics, owner, runControls);
            if (bindings.Count == 0) continue;
            var parameters = DeclaredPhysics.Parameters(owner);
            for (var i = 0; i < bindings.Count; i++)
            {
                if (!bindings[i].IsSelected(parameters)) continue;
                var identities = construction.Instances.Identities[owner.Id];
                var source = bindings[i].SupplyNode is { } sourceNode ? identities.Supply[sourceNode].Source : default;
                var capacity = source == default ? 0f : physics.Electrical.Sources[physics.Layout.GetElectricalSourceSlot(source)].Capacity.Value;
                var supplyNode = bindings[i].Socket is { } socket
                    ? identities.Supply[WorkshopSupplyCompiler.Endpoint(DeclaredPhysics.Of(owner.PartId), socket).Node].Node : default;
                var finiteWork = bindings[i].FiniteWork is { } selectedWork ? identities.FiniteWorkActuators[selectedWork] : default;
                var store = bindings[i].Store is { } selectedStore ? identities.EnergyStores[selectedStore] :
                    finiteWork == default ? default : physics.FiniteWorkActuators.ToArray().Single(value => value.Id == finiteWork).Store;
                tracks.Add(new(new AnimationTargetId(core.Presentation.TargetBase + (ulong)tracks.Count),
                    owner.Id, i, CompileBinding(bindings[i], owner.PartId),
                    bindings[i].SignalNode is { } selected ? nodes.Single(node => node.Id == construction.Instances.Identities[owner.Id].Signals[selected].Node) : default, capacity,
                    bindings[i].Actuator is { } actuator ? ResolveActuator(construction.Instances.Identities[owner.Id], actuator) : null,
                    bindings[i].GuidePort is { } guide ? construction.Instances.Identities[owner.Id].Guides[guide] : default, source, supplyNode,
                    bindings[i].Transmission is { } transId ? identities.Transmissions[transId] : default,
                    bindings[i].Retention is { } retainedId ? identities.Retentions[retainedId] : default, finiteWork, store,
                    bindings[i].GasShape is { } gasShape ? construction.Instances.Identities.Collider(owner.Id, gasShape.Body, gasShape.Collider) : default,
                    bindings[i].Integrity is { } integrity ? identities.IntegrityObservers[integrity] : default,
                    bindings[i].Airflow is { } airflow ? identities.AirflowSources[airflow] : default));
            }
        }
        return core.CreateScene(identity, construction.Revision, construction.Settings, physics, activation, tracks,
            construction.Instances.Select(instance => instance.Id), runControls, MechanicalLinkCompiler.Compile(construction, physics));
    }

    /// <summary>A Captured goal installs with its scene. An owner not placed yet (no sensor) or a goal body that is absent is a state
    /// a saved lesson may be in, and the goal simply waits; an owner whose sensors could never satisfy the goal is refused here, with
    /// its typed admission reason as the cause (the one capture installation rule, <see cref="WorkshopGoalEvaluator.Installation"/>).</summary>
    private static void RefuseUninstallableCapture(WorkshopConstruction construction, IPhysicsSceneDeclaration physics)
    {
        var goal = construction.Puzzle.Goal;
        if (goal.Kind != WorkshopGoalKind.Captured) return;
        AdmissionRefusal? reason = WorkshopGoalEvaluator.Installation(goal, construction.Instances.Identities, physics, out _) switch
        {
            CaptureInstallation.AmbiguousSensor => AdmissionRefusal.AmbiguousCaptureSensor,
            CaptureInstallation.FrameIsNotTarget => AdmissionRefusal.CaptureFrameIsNotGoalTarget,
            CaptureInstallation.Installed or CaptureInstallation.NoSensor or CaptureInstallation.BodyNotAdmitted => null,
            _ => throw new ArgumentOutOfRangeException(nameof(construction), "Undefined capture installation."),
        };
        if (reason is { } refused)
            throw new WorkshopEditRejectedException(WorkshopEditRejection.PuzzleSettings,
                "The goal's receiver could never capture: it has several capture volumes, or its volume rides another of its parts.",
                new AdmissionRefusedException(refused));
    }

    private static void CompileRunControls(ICoreServices core, IBundleServices bundle, WorkshopConstruction construction,
        IPhysicsSceneDeclaration physics, WorkshopGenericInstance owner, List<RunControlRow> runControls)
    {
        // Each declared run-time control of an unlocked part compiles one row; a locked part offers none. A scalar lane's row carries
        // its declared parameter's bounds; an enable lane's carries none.
        if (!owner.Locked)
            foreach (var control in DeclaredPhysics.RunControls(bundle, owner.PartId))
            {
                var declared = DeclaredPhysics.Of(owner.PartId).Metadata.Parameters.Single(parameter => parameter.Key == control.Parameter.Value);
                var scalar = RunControlValue.IsBounded(core.RunControls.ValueKind(control.Lane));
                var source = control.SourceNode is { } selectedSource
                    ? construction.Instances.Identities[owner.Id].Supply[selectedSource].Source : default;
                var joint = default(RevoluteConstraintId);
                if (core.RunControls.TakesCoordinate(control.Lane))
                {
                    if (control.Coordinate is not { Kind: CoordinateKind.Revolute } coord)
                        throw new ArgumentException("A revolute drive target run control requires a revolute coordinate reference.");
                    if (coord.Index < 0 || coord.Index >= construction.Instances.Identities[owner.Id].Hinges.Length)
                        throw new ArgumentException("Out-of-range revolute drive target coordinate.");
                    joint = construction.Instances.Identities[owner.Id].Hinges[coord.Index].Joint;
                }
                runControls.Add(new(new RunControlId(checked((ulong)runControls.Count + 1)), owner.Id, control.Lane,
                    core.RunControls.Slot(physics, control.Lane, owner.Id, source, joint), scalar ? declared.Minimum : 0f, scalar ? declared.Maximum : 0f, source));
            }
    }

}
