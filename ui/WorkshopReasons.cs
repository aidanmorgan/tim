using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What the line says of the goal during a Run (player-experience.md, rule 15): that it is reached, or what is still missing once the
/// machine has come to rest. The words come from the kind of goal and the declared titles of its parts, never from the lesson.</summary>
public partial class Workshop
{
    /// <summary>Why a goal of each kind is not reached. None asks for nothing, so it has no reason.</summary>
    private static readonly (WorkshopGoalKind Kind, Func<Workshop, WorkshopGoal, string?> Why)[] Reasons =
    [
        (WorkshopGoalKind.None, static (_, _) => null),
        (WorkshopGoalKind.Captured, static (page, goal) => page.WhyNotCaptured(goal)),
        (WorkshopGoalKind.ActivatedAfter, static (page, goal) => page.WhyNotActivated(goal)),
        (WorkshopGoalKind.IntegrityBroken, static (page, goal) => page.WhyNotBroken(goal))
    ];

    private const string PartMissing = "a part that the goal needs is not on the bench";

    /// <summary>The Run whose solved goal the line has told.</summary>
    private SimulationEpoch? _solvedTold;
    /// <summary>How much the line had said with the last reason. The reason is worked out again only after something has moved.</summary>
    private int _reasonSaid = -1;
    private bool _reasonStands;

    internal static Func<Workshop, WorkshopGoal, string?> ReasonOf(WorkshopGoalKind kind) =>
        Array.Find(Reasons, row => row.Kind == kind).Why ?? throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind of goal has no reason.");

    /// <summary>Asked in every frame. Nothing is said while the machine is paused or still moves.</summary>
    private void TellGoal()
    {
        var phase = World.WorkshopPhase;
        if (phase is not (WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Completed)) return;
        var waitsForWords = _status.Text == RunWords(phase);
        if (World.GoalPhase == WorkshopGoalPhase.Solved)
        {
            if (!waitsForWords && _solvedTold == World.WorkshopRead.Epoch) return;
            _solvedTold = World.WorkshopRead.Epoch;
            _status.Text = NextLesson is null ? SolvedLast : SolvedWords;
            return;
        }
        if (phase == WorkshopSimulationPhase.Running && !IsAtRest()) { _reasonStands = false; return; }
        if (_reasonStands && _reasonSaid == _status.Said) return;
        var goal = World.Construction.Puzzle.Goal;
        // Words that the player asked for stay until he has read them. A fall that the line names is part of the reason, so that gives way.
        if (!waitsForWords && _reasonSaid != _status.Said && !HasFallenOff(goal.Body) && KeepingClock.GetElapsedTime(_stands.Since) < ReadingTime) return;
        if (ReasonOf(goal.Kind)(this, goal) is not { } reason) return;
        var words = $"Not solved yet: {reason}. Press Back to building to change the machine.";
        if (_status.Text != words) _status.Text = words;
        (_reasonSaid, _reasonStands) = (_status.Said, true);
    }

    /// <summary>Whether nothing moves on the bench and no timer counts. What has fallen off falls on and can change nothing.</summary>
    private bool IsAtRest()
    {
        var read = World.WorkshopRead;
        if (read.Tick.Value == 0) return false;
        for (var index = 0; index < read.Bodies.Count; index++)
            if (IsMoving(read.Bodies[index]) && !IsBelowBench(read.Bodies[index])) return false;
        for (var index = 0; index < read.Timers.Count; index++)
            if (read.Timers[index].Phase == ActivationTimerPhase.Counting) return false;
        return true;
    }

    private static bool IsMoving(PhysicsBodyRead body) =>
        body.Sleep == BodySleepPhase.Awake && (body.Body.Velocity != default || body.AngularVelocity != default);

    private bool HasFallenOff(GpuBodyId part) => World.WorkshopRead.Bodies.TryGet(part, out var body) && IsBelowBench(body);

    private string? TitleOfPart(GpuBodyId id) => World.Construction.Instances.FirstOrDefault(part => part.Id == id) is { } placed
        ? World.Registry.Definitions[placed.PartId].Title : null;

    private string WhyNotCaptured(WorkshopGoal goal)
    {
        if ((TitleOfPart(goal.Body), TitleOfPart(goal.Target)) is not ({ } body, { } target) || !World.WorkshopRead.Bodies.TryGet(goal.Body, out var read)) return PartMissing;
        if (HasFallenOff(goal.Body)) return $"{body} fell off the bench";
        if (IsMoving(read)) return $"{body} was still moving when the Run ended";
        var lying = Lying(goal.Body);
        var (position, turn) = SnapSockets.Pose(lying);
        var (below, raised) = World.Placement.Held(AsTheyLie(), MoverOf(lying), position, turn);
        if (raised > 0f) return $"{body} came to rest before it reached {target}";
        return below.Owner == goal.Target ? $"{body} lies on {target}, not in it"
            : $"{body} lies on {TitleOfPart(below.Owner) ?? "the bench"}, not in {target}";
    }

    /// <summary>The parts of the machine where the Run has brought them.</summary>
    private List<IWorkshopInstance> AsTheyLie() => [.. World.Construction.Instances.Select(part => (IWorkshopInstance)Lying(part.Id))];

    private WorkshopGenericInstance Lying(GpuBodyId id)
    {
        var placed = (WorkshopGenericInstance)World.Construction.Instances.Single(part => part.Id == id);
        return World.WorkshopRead.Bodies.TryGet(id, out var now) ? placed with { Cell = now.Body.Cell, Local = now.Body.Local, Rotation = now.Rotation } : placed;
    }

    private string WhyNotActivated(WorkshopGoal goal)
    {
        if ((TitleOfPart(goal.Body), TitleOfPart(goal.Target)) is not ({ } first, { } second)) return PartMissing;
        var (source, target) = WorkshopGoalEvaluator.SignalsOf(goal, World.WorkshopRead.Activations, World.Construction.Instances.Identities);
        if (target is not { } came) return source is null ? $"{first} was never set off" : $"{first} was set off, but {second} never came on";
        if (source is not { } began) return $"{second} came on, but {first} was never set off";
        var early = $"{second} came on too early, at {SecondsOf(came.Occurrence.Time)} s. {first} was set off at {SecondsOf(began.Occurrence.Time)} s";
        return goal.MinimumDuration.Value > 0f ? $"{early}, and {second} has to follow at least {goal.MinimumDuration.Value:0.##} s later" : $"{early} and has to be first";
    }

    private static string SecondsOf(ActivationTime time) => $"{(time.Ordinal + time.Phase / 4096f) / WorkshopCadenceSettings.PhysicalFrequency:0.00}";

    private string WhyNotBroken(WorkshopGoal goal) =>
        goal.Integrity is { } whole && TitleOfPart(whole.Owner) is { } title ? $"{title} is still whole" : PartMissing;
}
