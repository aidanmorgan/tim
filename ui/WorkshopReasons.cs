using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions;

/// <summary>What the line says of the goal during a Run (player-experience.md, rule 15): that it is reached, or what is still missing once the
/// machine has come to rest. The words come from the kind of goal and the declared titles of its parts, never from the lesson.</summary>
public partial class Workshop
{
    /// <summary>Why a goal of each kind is not reached. None asks for nothing, so it has no reason.</summary>
    private static readonly (WorkshopGoalKind Kind, Func<Workshop, WorkshopGoal, GoalReason?> Why)[] Reasons =
    [
        (WorkshopGoalKind.None, static (_, _) => null),
        (WorkshopGoalKind.Captured, static (page, goal) => page.WhyNotCaptured(goal)),
        (WorkshopGoalKind.ActivatedAfter, static (page, goal) => page.WhyNotActivated(goal)),
        (WorkshopGoalKind.IntegrityBroken, static (page, goal) => page.WhyNotBroken(goal))
    ];

    private static readonly GoalReason PartMissing = new("a part that the goal needs is not on the bench");

    /// <summary>The Run whose solved goal the line has told.</summary>
    private SimulationEpoch? _solvedTold;
    /// <summary>How much the line had said with the last reason. While that is the last thing said, the reason stands.</summary>
    private int _reasonSaid = -1;
    /// <summary>The Run and its tick since which the page has seen the machine at rest, or null while it is not.</summary>
    private (SimulationEpoch Run, ulong Tick)? _restsSince;
    /// <summary>The parts that the last reason calls marked, and those that the ring was last shown for.</summary>
    private GpuBodyId[] _marked = [], _ringed = [];

    /// <summary>Why a goal is not reached, with the parts of the goal that the words name by <see cref="NameOf"/>.</summary>
    internal sealed record GoalReason(string Words, params GpuBodyId[] Named);

    internal static Func<Workshop, WorkshopGoal, GoalReason?> ReasonOf(WorkshopGoalKind kind) =>
        Array.Find(Reasons, row => row.Kind == kind).Why ?? throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind of goal has no reason.");

    /// <summary>Asked in every frame, also while the machine is paused or the line shows a refusal.</summary>
    private void NoteRest()
    {
        var read = World.WorkshopRead;
        if (!IsAtRest()) _restsSince = null;
        else if (_restsSince?.Run != read.Epoch) _restsSince = (read.Epoch, read.Tick.Value);
    }

    /// <summary>Whether the machine has been at rest for a quarter of a second of its own time. A signal acts one tick after it was given, so a
    /// single tick in which nothing moves can lie in the middle of a working machine.</summary>
    private bool HasComeToRest() => _restsSince is { } since &&
        World.WorkshopRead.Tick.Value - since.Tick >= World.Construction.Settings.SimulationRate.Numerator / 4;

    /// <summary>Asked in every frame. Nothing is said while the machine is paused or has not come to rest, and a reason goes when it moves on.</summary>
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
        var stands = _reasonSaid == _status.Said;
        if (phase == WorkshopSimulationPhase.Running && !HasComeToRest())
        {
            if (stands) _status.Text = RunWords(phase);
            return;
        }
        if (stands) return;
        var goal = World.Construction.Puzzle.Goal;
        // Other words stay until the player has read them. The fall of the goal's part is the reason itself, so that gives way.
        var givesWay = waitsForWords || _goalFallSaid == _status.Said;
        if (!givesWay && KeepingClock.GetElapsedTime(_stands.Since) < ReadingTime) return;
        if (ReasonOf(goal.Kind)(this, goal) is not { } reason) return;
        var words = $"Not solved yet: {reason.Words}. Press Back to building to change the machine.";
        if (_status.Text != words) _status.Text = words;
        (_reasonSaid, _marked) = (_status.Said, Array.FindAll(reason.Named, IsMarked));
    }

    /// <summary>The parts that the line calls marked now.</summary>
    private GpuBodyId[] Marked => _inRun && _reasonSaid == _status.Said ? _marked : [];

    /// <summary>Puts the ring on the marked parts, and while there are none on the chosen part.</summary>
    private void ShowRing()
    {
        _ringed = Marked;
        foreach (var part in World.Parts) part.SetSelected(_ringed.Length == 0 ? part == _selected : _ringed.Contains(part.AuthoredId));
    }

    /// <summary>What the name boxes of the marked parts were placed for.</summary>
    private sealed record MarkedNames(BenchView View, BenchPage Page, ImmutableArray<DrawnPart> Parts);

    private MarkedNames? _markedNames;
    /// <summary>In which direction from their parts the name boxes stand, so that they stay there while the view turns.</summary>
    private Dictionary<GpuBodyId, int> _markedDirections = [];

    /// <summary>Asked in every frame. Only another view, page or pose of a marked part gives the boxes another place.</summary>
    private void FollowMarkedParts()
    {
        if (Marked is not { Length: > 0 } marked)
        {
            (_markedNames, _markedDirections) = (null, []);
            return;
        }
        var (view, page) = (BenchView.Of(_camera), BenchPageNow());
        var parts = World.Parts.Where(part => marked.Contains(part.AuthoredId)).Select(part => new DrawnPart(part, part.GlobalTransform, part.ArtworkChanges)).ToImmutableArray();
        if (_markedNames is { } kept && kept.View == view && kept.Page.IsSameAs(page) && kept.Parts.SequenceEqual(parts)) return;
        _markedNames = new(view, page, parts);
    }

    /// <summary>Names each marked part that the page shows in a box beside it, with a line to it.</summary>
    private void PaintMarkedNames(BenchPicture picture, MarkedNames shown)
    {
        var (parts, covers, marks) = (new List<MachinePart>(), new List<Rect2>(shown.Page.Panels), ImmutableArray.CreateBuilder<SocketMark>());
        foreach (var (part, _, _) in shown.Parts)
        {
            var shape = BenchPoints.Shape(shown.Page, Outline(part, shown.View));
            if (shape.Middle is not { } middle) continue;
            covers.Add(shape.Outline.Aggregate(new Rect2(middle, Vector2.Zero), static (box, corner) => box.Expand(corner)));
            marks.Add(new([parts.Count], middle));
            parts.Add(part);
        }
        var wishes = parts.Select((part, mark) => new NameWish(mark, BenchDrawing.NameBox(part.Definition.Title, shown.Page.Size.X),
            _markedDirections.TryGetValue(part.AuthoredId, out var kept) ? kept : null)).ToArray();
        // No box covers a marked part: its outline counts as covered, as a panel does.
        var places = SocketMarks.Names(shown.Page with { Panels = [.. covers] }, marks.ToImmutable(), wishes);
        _markedDirections = parts.Zip(places).ToDictionary(row => row.First.AuthoredId, row => row.Second.Direction);
        for (var i = 0; i < parts.Count; i++)
        {
            var (place, at) = (places[i].Place, marks[i].At);
            picture.Lead(at.Clamp(place.Position, place.End), at);
            picture.Label(place, parts[i].Definition.Title, true);
        }
    }

    /// <summary>Whether in the tick that the page shows nothing moves on the bench, no timer counts and no signal source has its next signal or change
    /// due. What has fallen off is not looked at: if it pulls on something on the bench, that moves.</summary>
    private bool IsAtRest()
    {
        var read = World.WorkshopRead;
        if (read.Tick.Value == 0) return false;
        for (var index = 0; index < read.Bodies.Count; index++)
            if (IsMoving(read.Bodies[index]) && !IsBelowBench(read.Bodies[index])) return false;
        for (var index = 0; index < read.Timers.Count; index++)
            if (read.Timers[index].Phase == ActivationTimerPhase.Counting) return false;
        for (var index = 0; index < read.Memory.Count; index++)
            if (read.Memory[index].DueTick != 0) return false;
        return true;
    }

    private static bool IsMoving(PhysicsBodyRead body) =>
        body.Sleep == BodySleepPhase.Awake && (body.Body.Velocity != default || body.AngularVelocity != default);

    private bool HasFallenOff(GpuBodyId part) => World.WorkshopRead.Bodies.TryGet(part, out var body) && IsBelowBench(body);

    private string? TitleOfPart(GpuBodyId id) => World.Construction.Instances.FirstOrDefault(part => part.Id == id) is { } placed
        ? World.Registry.Definitions[placed.PartId].Title : null;

    /// <summary>What a reason calls a part of the goal: its title, or more where another part on the bench has the same title. A part that has
    /// fallen off cannot show its mark.</summary>
    private string? NameOf(GpuBodyId id) => TitleOfPart(id) is not { } title ? null
        : !SharesItsTitle(id) ? title
        : HasFallenOff(id) ? $"the {title} that the goal needs" : $"the marked {title}";

    private bool IsMarked(GpuBodyId id) => SharesItsTitle(id) && !HasFallenOff(id);

    private bool SharesItsTitle(GpuBodyId id) =>
        TitleOfPart(id) is { } title && World.Construction.Instances.Any(part => part.Id != id && TitleOfPart(part.Id) == title);

    private GoalReason WhyNotCaptured(WorkshopGoal goal)
    {
        if ((NameOf(goal.Body), NameOf(goal.Target)) is not ({ } body, { } target) || !World.WorkshopRead.Bodies.TryGet(goal.Body, out var read)) return PartMissing;
        if (HasFallenOff(goal.Body)) return new($"{body} fell off the bench");
        if (IsMoving(read)) return new($"{body} was still moving when the Run ended", goal.Body);
        var lying = Lying(goal.Body);
        var (position, turn) = SnapSockets.Pose(lying);
        var (below, raised) = World.Placement.Held(AsTheyLie(), MoverOf(lying), position, turn);
        var how = raised > 0f ? $"came to rest before it reached {target}"
            : below.Owner == goal.Target ? $"lies on {target}, not in it"
            : $"lies on {TitleOfPart(below.Owner) ?? "the bench"}, not in {target}";
        return new($"{body} {how}", goal.Body, goal.Target);
    }

    /// <summary>The parts of the machine where the Run has brought them.</summary>
    private List<IWorkshopInstance> AsTheyLie() => [.. World.Construction.Instances.Select(part => (IWorkshopInstance)Lying(part.Id))];

    private WorkshopGenericInstance Lying(GpuBodyId id)
    {
        var placed = (WorkshopGenericInstance)World.Construction.Instances.Single(part => part.Id == id);
        return World.WorkshopRead.Bodies.TryGet(id, out var now) ? placed with { Cell = now.Body.Cell, Local = now.Body.Local, Rotation = now.Rotation } : placed;
    }

    private GoalReason WhyNotActivated(WorkshopGoal goal)
    {
        if ((NameOf(goal.Body), NameOf(goal.Target)) is not ({ } first, { } second)) return PartMissing;
        var (source, target) = WorkshopGoalEvaluator.SignalsOf(goal, World.WorkshopRead.Activations, World.Construction.Instances.Identities);
        if (source is null && target is null) return new($"{first} was never set off", goal.Body);
        var how = (source, target) switch
        {
            (_, null) => $"{first} was set off, but {second} never came on",
            (null, _) => $"{second} came on, but {first} was never set off",
            ({ } began, { } came) => TooEarly(first, second, SecondsOf(began.Occurrence.Time), SecondsOf(came.Occurrence.Time), goal.MinimumDuration.Value)
        };
        return new(how, goal.Body, goal.Target);
    }

    /// <summary>Two times that read the same would tell the player nothing, so then the words say it.</summary>
    private static string TooEarly(string first, string second, string began, string came, float later)
    {
        if (began == came) return $"{second} came on at the same moment as {first}, and has to come later";
        var early = $"{second} came on too early, at {came} s. {char.ToUpperInvariant(first[0])}{first[1..]} was set off at {began} s";
        return later > 0f ? $"{early}, and {second} has to follow at least {later:0.##} s later" : $"{early} and has to be first";
    }

    private static string SecondsOf(ActivationTime time) => $"{(time.Ordinal + time.Phase / 4096f) / WorkshopCadenceSettings.PhysicalFrequency:0.00}";

    private GoalReason WhyNotBroken(WorkshopGoal goal) =>
        goal.Integrity is { } whole && NameOf(whole.Owner) is { } name ? new($"{name} is still whole", whole.Owner) : PartMissing;
}
