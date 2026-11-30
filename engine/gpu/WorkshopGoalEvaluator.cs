using CuriousContraptions.Abstractions;
using System;

namespace CuriousContraptions.Gpu;

public enum WorkshopGoalPhase { NotApplicable, Waiting, Solved }

/// <summary>Goal truth and its occurrence derive only from the committed named-event read.</summary>
public static class WorkshopGoalEvaluator
{
    public static WorkshopGoalPhase Evaluate(WorkshopGoal goal, WorkshopRead read, SimulationEpoch epoch, CompiledIdentityMap identities, IPhysicsSceneDeclaration scene)
    {
        var route = goal.ValidateRoute();
        if (!route.Applicable) return WorkshopGoalPhase.NotApplicable;
        return Resolve(route, in goal, in read, epoch, identities, scene) is null ? WorkshopGoalPhase.Waiting : WorkshopGoalPhase.Solved;
    }

    public static ActivationTime? Occurrence(WorkshopGoal goal, WorkshopRead read, SimulationEpoch epoch, CompiledIdentityMap identities, IPhysicsSceneDeclaration scene) =>
        Resolve(goal.ValidateRoute(), in goal, in read, epoch, identities, scene);

    internal static ActivationTime? Occurrence(WorkshopGoal goal, WorkshopPresentationSample sample,
        CompiledIdentityMap identities, IPhysicsSceneDeclaration scene) =>
        goal.ValidateRoute().Evaluate(goal, sample.Captures, sample.Activations, sample.IntegrityObservers, identities, scene);

    private static ActivationTime? Resolve(GoalRoute route, in WorkshopGoal goal, in WorkshopRead read, SimulationEpoch epoch, CompiledIdentityMap identities, IPhysicsSceneDeclaration scene) =>
        epoch.Value == 0 || read.Epoch != epoch || (route.RequiresBody && !HasBody(in goal, in read, epoch))
            ? null : route.Evaluate(goal, read.Captures, read.Activations, read.IntegrityObservers, identities, scene);

    private static bool HasBody(in WorkshopGoal goal, in WorkshopRead read, SimulationEpoch epoch) =>
        read.Bodies.TryGet(goal.Body, out var body) && body.Body.Epoch == epoch.Value;

    internal static ActivationTime? Capture(WorkshopGoal goal, PhysicsCaptureRead captures, CompiledIdentityMap identities, IPhysicsSceneDeclaration scene)
    {
        return TryInstalledCapture(goal, identities, scene, out var pair) &&
            captures.TryGet(pair, out var latch) && latch.Phase == CaptureLatchPhase.Latched
                ? new(latch.EventOrdinal, (float)latch.EventPhase) : null;
    }

    internal static bool TryInstalledCapture(WorkshopGoal goal, CompiledIdentityMap identities, IPhysicsSceneDeclaration scene,
        out CapturePairKey pair)
    {
        pair = default;
        if (!identities.TryCaptureIdentity(goal.Target, out var capture)) return false;
        pair = new(capture.Sensor, goal.Body);
        return IPhysicsSceneDeclaration.CaptureFrame(scene, pair) == goal.Target;
    }

    internal static ActivationTime? Integrity(WorkshopGoal goal, PhysicsIntegrityRead integrity, CompiledIdentityMap identities) =>
        goal.Integrity is { } selector && identities.TryIntegrity(selector, out var selected) &&
        integrity.TryGet(selected, out var broken) && broken.Phase == IntegrityPhase.Broken
            ? new(broken.Ordinal, broken.EventPhase) : null;

    internal static ActivationTime? ActivatedAfter(WorkshopGoal goal, PhysicsActivationRead activations, CompiledIdentityMap identities)
    {
        ActivationLatch? source = null, target = null;
        for (var i = 0; i < activations.Count; i++)
        {
            var value = activations[i];
            if (value.Phase != ActivationPhase.Latched) continue;
            if (Matches(value, goal.Body, goal.SourceNode, identities)) source = value;
            if (Matches(value, goal.Target, goal.TargetNode, identities)) target = value;
            if (source.HasValue && target.HasValue) break;
        }
        return source is { } start && target is { } finish &&
            ElapsedAtLeast(start.Occurrence.Time, finish.Occurrence.Time, goal.MinimumDuration) ? finish.Occurrence.Time : null;
    }

    private static bool Matches(in ActivationLatch value, GpuBodyId owner, SignalNodeId local, CompiledIdentityMap identities) =>
        value.Owner == owner && identities.TrySignal(owner, local, out var node) && value.Node == node;

    public static bool ElapsedAtLeast(ActivationTime source, ActivationTime target, DurationSeconds minimum)
    {
        source.Validate(); target.Validate();
        GoalRoute.ValidateMinimumDuration(minimum);
        if (target.CompareTo(source) < 0) return false;
        // Keep the integer origin separate: adding a small f32 phase to a large ordinal would erase it.
        var ordinals = (long)target.Ordinal - source.Ordinal;
        var required = minimum.Value * WorkshopCadenceSettings.PhysicalFrequency;
        var whole = (long)MathF.Floor(required);
        var fraction = required - whole;
        var elapsedPhase = target.Phase - source.Phase;
        if (ordinals < whole) return false;
        if (ordinals == whole) return elapsedPhase >= fraction * 4096f;
        if (ordinals == whole + 1) return elapsedPhase >= (fraction - 1f) * 4096f;
        return true;
    }
}
