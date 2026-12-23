using System;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

internal delegate bool GoalWakePredicate(in GoalWakeSelection selection, in SimulationEventRecord record);

internal readonly record struct GoalWakeSelection(GpuBodyId CaptureOwner, IntegrityObservationId Integrity, bool AnyRecord = false)
{
    public bool IsRegistered => AnyRecord || CaptureOwner.Value != 0 || Integrity.Value != 0;
}

/// <summary>Story 9A.23 D8: the main-thread event ring cursor's one production consumer, the goal-cue wake. The goal is a committed
/// level (<see cref="WorkshopGoalEvaluator"/> stays its only authority), so it is not polled on every pump: a record that can change it
/// marks a pending wake at that record's tick, and the goal is evaluated once a committed read of that tick or later is installed. The
/// record usually arrives before its read (the worker publishes a tick's records first), so the wake is held until then.
/// <list type="bullet">
/// <item>A Captured goal registers its exact installed sensor, then wakes for non-signal records from that sensor's frame body.</item>
/// <item>An ActivatedAfter goal is woken by every record: its target node may be an indicator that publishes nothing, latched in the tick
/// of an upstream source's record (the switch → delay → lamp chain of delayed_signal), and every network transition is published by some
/// source in its own tick.</item>
/// </list>
/// A reported lap may have lost a waking record: the goal is evaluated at once and again when a read past every delivered record is
/// installed. A goal whose capture sensor is not in the installed scene has nothing to wake it (and nothing can capture it).</summary>
public sealed class WorkshopGoalWake
{
    private readonly GoalWakeSelection _selection;
    private readonly GoalWakePredicate? _wakes;
    private readonly SimulationEpoch _epoch;
    private ulong? _wakeTick;
    private bool _now;

    public WorkshopGoalWake(WorkshopGoal goal, IPhysicsSceneDeclaration scene, CompiledIdentityMap identities, SimulationEpoch epoch)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var route = goal.ValidateRoute();
        if (epoch.Value == 0) throw new ArgumentException("Goal wake requires an installed epoch.");
        _epoch = epoch;
        _selection = route.RegisterWake(goal, scene, identities);
        _wakes = route.Wakes;
    }

    internal static GoalWakeSelection RegisterCapture(WorkshopGoal goal, IPhysicsSceneDeclaration scene,
        CompiledIdentityMap identities) =>
        WorkshopGoalEvaluator.Installation(goal, identities, scene, out _) == CaptureInstallation.Installed
            ? new(goal.Target, default) : default;

    internal static GoalWakeSelection RegisterIntegrity(WorkshopGoal goal, IPhysicsSceneDeclaration scene, CompiledIdentityMap identities)
    {
        if (goal.Integrity is { } selector && identities.TryIntegrity(selector, out var selected))
            foreach (var observation in scene.IntegrityObservers)
                if (observation.Id == selected) return new(default, selected);
        return default;
    }

    internal static bool WakesForCapture(in GoalWakeSelection selection, in SimulationEventRecord record) =>
        selection.CaptureOwner.Value != 0 && record.Source.Value == selection.CaptureOwner.Value && !SimulationEvents.SignalSource(record.Kind);

    internal static bool WakesForIntegrity(in GoalWakeSelection selection, in SimulationEventRecord record) =>
        record.Kind == SimulationEventKind.IntegrityBroken && selection.Integrity.Value != 0 && record.Source.Value == selection.Integrity.Value;

    /// <summary>Records the cursor skipped in this world, cumulative.</summary>
    public ulong Lapped { get; private set; }
    /// <summary>The committed tick a pending wake waits for, if any.</summary>
    public ulong? WakeTick => _wakeTick;

    /// <summary>Takes one delivery of the main-thread cursor while <paramref name="installed"/> is the latest committed read's tick.</summary>
    public void Observe(EventRingDelivery delivery, SimulationTick installed)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        if (delivery.Epoch != _epoch.Value) return;
        ulong? newest = null;
        foreach (var record in delivery.Records)
        {
            newest = Math.Max(newest ?? 0, record.Tick);
            if (_selection.AnyRecord || _wakes?.Invoke(in _selection, in record) == true) Wake(record.Tick);
        }
        if (delivery.Skipped == 0 || !_selection.IsRegistered) return;
        Lapped = checked(Lapped + delivery.Skipped);
        _now = true;
        Wake(newest ?? checked(installed.Value + 1));
    }

    /// <summary>Whether the goal should be evaluated against the installed committed read.</summary>
    public bool Due(SimulationTick installed) => _now || (_wakeTick is { } tick && installed.Value >= tick);

    /// <summary>The goal was evaluated against the installed read: a solve ends the wake; otherwise only a wake the read covered.</summary>
    public void Evaluated(SimulationTick installed, bool solved)
    {
        _now = false;
        if (solved || (_wakeTick is { } tick && installed.Value >= tick)) _wakeTick = null;
    }

    private void Wake(ulong tick) => _wakeTick = Math.Max(_wakeTick ?? 0, tick);
}
