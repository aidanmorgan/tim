using System;
using System.Collections.Generic;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

/// <summary>Declared UI bindings on the shared worker path: player controls queue behind the single lease; the goal follows its committed occurrence.</summary>
public sealed partial class BrowserWorkshopClient
{
    private readonly record struct UiRequest(WorkshopUiTarget Target, AnimationControlKind Kind, bool Visible);
    /// <summary>Bounded by construction: at most one Reveal/Hide and one Visibility per Control-fed target.</summary>
    private readonly List<UiRequest> _uiQueue = new(16);
    private ulong _hintGeneration;
    /// <summary>True while the last sent control hid the target; a hidden target applies no further samples.</summary>
    private bool _uiControlHidden;
    private ActivationTime? _goalRequested;
    private bool _goalRetry;

    public void ControlUi(WorkshopUiTarget target, AnimationControlKind kind, bool visible)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var declaration = _core.UiCurves.CurveFor(target); declaration.Validate();
        if (declaration.Feedback != WorkshopUiFeedback.Control) throw new ArgumentException("UI target follows committed feedback, not a control.");
        if (kind is not (AnimationControlKind.Reveal or AnimationControlKind.Hide or AnimationControlKind.Visibility))
            throw new ArgumentException("UI control requires its autonomous kind.");
        // A Reveal/Hide opens a new generation and supersedes everything queued for the target; a Visibility change replaces the queued one.
        _uiQueue.RemoveAll(request => request.Target == target && (kind != AnimationControlKind.Visibility || request.Kind == AnimationControlKind.Visibility));
        _uiQueue.Add(new(target, kind, visible));
        PumpUiControls();
    }
    private void PumpUi() { PumpGoal(); PumpUiControls(); }
    private void PumpUiControls()
    {
        while (_uiQueue.Count != 0)
        {
            // Queued until a schedule is installed and the lease is free; the queue stays bounded by its supersede rule.
            if (_schedule is not { } schedule || _animationPending is not null || _preparation is not null) return;
            var request = _uiQueue[0];
            var declaration = _core.UiCurves.CurveFor(request.Target);
            var generation = request.Kind is AnimationControlKind.Reveal or AnimationControlKind.Hide ? checked(_hintGeneration + 1) : _hintGeneration;
            _uiQueue.RemoveAt(0);
            if (generation == 0) continue; // Visibility before the first Reveal has no registered target.
            var control = new WorkshopAnimationControl(declaration.AnimationTarget, default, checked(_animationSequence + 1), generation,
                request.Kind, request.Visible, request.Kind == AnimationControlKind.Hide ? 1 : 0, 1, declaration.Duration, declaration.Curve);
            // The generation is owned with the lease; a faulted send faults the transport rather than reviving an older clip.
            _hintGeneration = generation;
            _uiControlHidden = request.Kind == AnimationControlKind.Hide || !request.Visible;
            SendAnimation(control, schedule);
        }
    }

    /// <summary>Story 9A.23 D8: the main thread's own event ring read (the shared reader), for the installed world's epoch.</summary>
    private WorkshopGoalWake? _goalWake;
    private void RetireGoalFeedback() { _goalRequested = null; _goalRetry = false; _goalWake = null; }
    private void RetryRejectedGoal(WorkshopAnimationControl command)
    {
        if (command.Target == _core.UiCurves.Goal.AnimationTarget && command.World == Epoch && _goalRequested is { } occurrence &&
            command.EventOrdinal == occurrence.Ordinal && F32Bits.Equal(command.EventPhase, (float)occurrence.Phase))
            _goalRetry = true;
    }
    /// <summary>Drains the main-thread cursor every pump (so it never laps while the lease is busy) into the goal wake; the goal is
    /// evaluated only when the wake is due, or again when a rejected goal cue is retried.</summary>
    private void PumpGoal()
    {
        if (_preparation is not null || _schedule is not { } schedule || _compiledScene is not { } scene ||
            _shown.Reached is not { } latest || latest.Read.Epoch != schedule.World.WorldGeneration) return;
        _goalWake ??= new WorkshopGoalWake(_construction.Puzzle.Goal, scene.Physics, _construction.Instances.Identities, Epoch);
        _goalWake.Observe(Abstractions.EventRingDelivery.Read(_transport.ReadEvents(_id.Value, schedule.World.WorldGeneration.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))), latest.Read.Tick);
        if (_animationPending is not null || (_goalRequested is not null && !_goalRetry) ||
            (!_goalRetry && !_goalWake.Due(latest.Read.Tick))) return;
        var solved = WorkshopGoalEvaluator.Occurrence(_construction.Puzzle.Goal, latest.Read, Epoch, _construction.Instances.Identities, scene.Physics);
        _goalWake.Evaluated(latest.Read.Tick, solved is not null);
        if (solved is not { } occurrence) return;
        var declaration = _core.UiCurves.Goal;
        // The world's epoch is the goal's generation: a channel that a finished world left behind is never taken for this one's.
        SendAnimation(new(declaration.AnimationTarget, Epoch, checked(_animationSequence + 1), Epoch.Value,
            AnimationControlKind.Endpoint, true, 1, 1, declaration.Duration,
            declaration.Curve, occurrence.Ordinal, (float)occurrence.Phase), schedule);
        _goalRequested = occurrence; _goalRetry = false;
    }

    public bool TryUiFrame(WorkshopPresentationSample physical, WorkshopUiTarget target, out AnimationOpacity opacity)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); ThrowIfTransportFailed(); PumpDeclaredVisibility(); PumpUi();
        var declaration = _core.UiCurves.CurveFor(target); declaration.Validate();
        var (due, generation) = declaration.Feedback switch
        {
            WorkshopUiFeedback.Control => (target == WorkshopUiTarget.Hint && !_uiControlHidden, _hintGeneration),
            WorkshopUiFeedback.Goal => (ShowsTheGoal(physical), Epoch.Value),
            WorkshopUiFeedback.None or _ => throw new ArgumentException($"Unknown UI feedback {declaration.Feedback}.")
        };
        opacity = default;
        if (!due) return false;
        foreach (var channel in _interfaceChannels)
            if (channel.Target == declaration.AnimationTarget && channel.Generation == generation)
            { opacity = new(channel.Value); return true; }
        return false;
    }

    /// <summary>The feedback waits until the drawn moment itself shows the committed occurrence that asked for it.</summary>
    private bool ShowsTheGoal(WorkshopPresentationSample physical) =>
        physical.World == Epoch && _goalRequested is { } occurrence &&
        WorkshopGoalEvaluator.Occurrence(_construction.Puzzle.Goal, physical, _construction.Instances.Identities, InstalledPhysics) == occurrence;
}
