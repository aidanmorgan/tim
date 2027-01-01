using CuriousContraptions.Abstractions;
using System;

namespace CuriousContraptions.Gpu;

public enum WorkshopGoalPhase { NotApplicable, Waiting, Solved }

/// <summary>Whether a Captured goal is installed on its compiled scene (Sensors §3, Capture Target Selection), from the one capture
/// installation rule (<see cref="WorkshopGoalEvaluator.Installation"/>).</summary>
public enum CaptureInstallation
{
    /// <summary>The goal owner's one sensor rides the goal's target and admits the goal's body: the goal can be satisfied.</summary>
    Installed,
    /// <summary>The goal owner declares no capture sensor, or is absent (a receiver not placed yet).</summary>
    NoSensor,
    /// <summary>The goal owner declares more than one sensor; a goal names no sensor (D11).</summary>
    AmbiguousSensor,
    /// <summary>The owner's one sensor rides another of its bodies, so its frame is not the goal's target.</summary>
    FrameIsNotTarget,
    /// <summary>The owner's one sensor does not admit the goal's body.</summary>
    BodyNotAdmitted,
}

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
        return Installation(goal, identities, scene, out var pair) == CaptureInstallation.Installed &&
            captures.TryGet(pair, out var latch) && latch.Phase == CaptureLatchPhase.Latched
                ? new(latch.EventOrdinal, (float)latch.EventPhase) : null;
    }

    /// <summary>The one capture installation rule (Sensors §3, Capture Target Selection), which content admission, scene installation,
    /// goal evaluation and goal wake all apply: the goal's owner declares exactly one residence sensor, that sensor's frame body is the
    /// goal's target, and the sensor admits the goal's body (<see cref="IPhysicsSceneDeclaration.CaptureFrame"/>). <paramref name="pair"/>
    /// is the pair the goal observes once the owner has its one sensor.</summary>
    public static CaptureInstallation Installation(WorkshopGoal goal, CompiledIdentityMap identities, IPhysicsSceneDeclaration scene,
        out CapturePairKey pair)
    {
        ArgumentNullException.ThrowIfNull(identities);
        ArgumentNullException.ThrowIfNull(scene);
        pair = default;
        var sensors = identities.ResidenceSensors(goal.Target);
        if (sensors.Count == 0) return CaptureInstallation.NoSensor;
        if (sensors.Count > 1) return CaptureInstallation.AmbiguousSensor;
        foreach (var only in sensors.Values) pair = new(only, goal.Body);
        // A scene compiled from another construction may lack the row.
        if (!scene.Layout.SensorSlots.TryGetValue(pair.Policy, out var slot)) return CaptureInstallation.NoSensor;
        if (scene.Sensors[slot].Frame != goal.Target) return CaptureInstallation.FrameIsNotTarget;
        return IPhysicsSceneDeclaration.CaptureFrame(scene, pair).HasValue
            ? CaptureInstallation.Installed : CaptureInstallation.BodyNotAdmitted;
    }

    /// <summary>The typed admission refusal of an installation whose owner's declared sensors could never satisfy the goal (several,
    /// or one riding another body); none when the goal is installed, or when no sensor or no admitted body is present yet.</summary>
    public static AdmissionRefusal? Refusal(CaptureInstallation installation) => installation switch
    {
        CaptureInstallation.AmbiguousSensor => AdmissionRefusal.AmbiguousCaptureSensor,
        CaptureInstallation.FrameIsNotTarget => AdmissionRefusal.CaptureFrameIsNotGoalTarget,
        CaptureInstallation.Installed or CaptureInstallation.NoSensor or CaptureInstallation.BodyNotAdmitted => null,
        _ => throw new ArgumentOutOfRangeException(nameof(installation), "Undefined capture installation."),
    };

    internal static ActivationTime? Integrity(WorkshopGoal goal, PhysicsIntegrityRead integrity, CompiledIdentityMap identities) =>
        goal.Integrity is { } selector && identities.TryIntegrity(selector, out var selected) &&
        integrity.TryGet(selected, out var broken) && broken.Phase == IntegrityPhase.Broken
            ? new(broken.Ordinal, broken.EventPhase) : null;

    internal static ActivationTime? ActivatedAfter(WorkshopGoal goal, PhysicsActivationRead activations, CompiledIdentityMap identities) =>
        SignalsOf(goal, activations, identities) is ({ } start, { } finish) &&
            ElapsedAtLeast(start.Occurrence.Time, finish.Occurrence.Time, goal.MinimumDuration) ? finish.Occurrence.Time : null;

    /// <summary>The two signals that an ActivatedAfter goal compares, as far as each has come.</summary>
    internal static (ActivationLatch? Source, ActivationLatch? Target) SignalsOf(WorkshopGoal goal, PhysicsActivationRead activations, CompiledIdentityMap identities)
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
        return (source, target);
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
