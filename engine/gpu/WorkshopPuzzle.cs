using CuriousContraptions.Bundle;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;

namespace CuriousContraptions.Gpu;

public enum WorkshopPlacementMode : uint { Manual }
public enum WorkshopGoalKind : uint { None, Captured, ActivatedAfter, IntegrityBroken }
public readonly record struct IntegrityGoalSelector(GpuBodyId Owner, LocalIntegrityObservationId Observation);
public readonly record struct PuzzlePrecision(float Value);
public readonly record struct WorkshopGoal(WorkshopGoalKind Kind, GpuBodyId Body, GpuBodyId Target,
    SignalNodeId SourceNode = default, SignalNodeId TargetNode = default, DurationSeconds MinimumDuration = default, IntegrityGoalSelector? Integrity = null)
{
    public void Validate() => _ = ValidateRoute();

    internal GoalRoute ValidateRoute()
    {
        if (!GoalRoute.TryGet(Kind, out var route) || !route.Admits(in this))
            throw new ArgumentException("Unsupported named goal.");
        if (route.AllowsDelay) GoalRoute.ValidateMinimumDuration(MinimumDuration);
        return route;
    }
}

[Flags]
internal enum GoalField : byte { None = 0, Body = 1, Target = 2, SourceNode = 4, TargetNode = 8, Integrity = 32 }

internal readonly record struct GoalFields(GoalField Present, bool DistinctOwners, bool DistinctNodes, bool ValidReferences)
{
    public static GoalFields From(in WorkshopGoal goal)
    {
        var present = GoalField.None;
        if (goal.Body != default) present |= GoalField.Body;
        if (goal.Target != default) present |= GoalField.Target;
        if (goal.SourceNode.IsSpecified()) present |= GoalField.SourceNode;
        if (goal.TargetNode.IsSpecified()) present |= GoalField.TargetNode;
        if (goal.Integrity.HasValue) present |= GoalField.Integrity;
        var distinctOwners = goal.Body != goal.Target;
        return new(present, distinctOwners, !distinctOwners && goal.SourceNode != goal.TargetNode,
            goal.Integrity is not { } selector || (selector.Owner != default && selector.Observation != default));
    }
}

internal sealed record GoalRoute(
    GoalField Required,
    Func<WorkshopGoal, PhysicsCaptureRead, PhysicsActivationRead, PhysicsIntegrityRead, CompiledIdentityMap, IPhysicsSceneDeclaration, ActivationTime?> Evaluate,
    bool RequiresBody,
    Func<WorkshopGoal, IPhysicsSceneDeclaration, CompiledIdentityMap, GoalWakeSelection> RegisterWake,
    GoalWakePredicate? Wakes,
    string[] AuthoredFields,
    GoalRoute.ReadAuthoredGoal Read,
    Func<AuthoredGoal, GpuBodyId, GpuBodyId, WorkshopGoal>? Create,
    Action<ICoreServices, IBundleServices, WorkshopConstruction, PuzzleDefinition, string> ValidateCompiled,
    Func<WorkshopGoal, GpuBodyId, AuthoredGoal, WorkshopGoal> Retarget,
    Func<WorkshopConstruction, ulong> Anchor,
    Func<WorkshopGoal, GpuBodyId> Target)
{
    internal static bool AdmitsMinimumDuration(DurationSeconds duration) => duration.Value is >= 0f and <= 120f;

    internal static void ValidateMinimumDuration(DurationSeconds duration)
    {
        if (!AdmitsMinimumDuration(duration)) throw new ArgumentException("Physical declaration exceeds its admitted domain.");
    }

    private const GoalField Owners = GoalField.Body | GoalField.Target;
    private const GoalField Signals = GoalField.SourceNode | GoalField.TargetNode;

    internal delegate AuthoredGoalRead ReadAuthoredGoal(WorkshopGoalKind kind, GoalRoute route,
        Dictionary<string, JsonElement> fields, HashSet<AuthoredSlot> slots, IReadOnlyList<AuthoredPlacement> placements,
        IReadOnlyList<AuthoredInventory> inventory, string where);

    private static readonly string[] OwnerFields = ["kind", "source", "target", "minimum_seconds"];
    private static readonly string[] SignalFields = ["kind", "source", "target", "minimum_seconds", "source_node", "target_node"];
    private static readonly string[] IntegrityFields = ["kind", "owner", "observation"];

    private static readonly (WorkshopGoalKind Kind, GoalRoute Route)[] Routes =
    [
        (WorkshopGoalKind.None, new(GoalField.None, static (_, _, _, _, _, _) => null, false,
            static (_, _, _) => default, null, OwnerFields, PuzzleDefinitionReader.ParseOwnerGoal,
            null, static (_, _, _, _, _) => { }, RetargetOwner, BodyAnchor, OwnerTarget)),
        (WorkshopGoalKind.Captured, new(Owners, static (goal, captures, _, _, ids, scene) => WorkshopGoalEvaluator.Capture(goal, captures, ids, scene),
            true, WorkshopGoalWake.RegisterCapture, WorkshopGoalWake.WakesForCapture, OwnerFields, PuzzleDefinitionReader.ParseOwnerGoal,
            static (goal, source, target) => new(goal.Kind, source, target),
            static (core, bundle, construction, definition, where) => PuzzleDefinitionReader.CheckCapture(construction,
                WorkshopPhysicsCompiler.Compile(core, bundle, construction, new(1, 1), definition), where), RetargetOwner, BodyAnchor, OwnerTarget)),
        (WorkshopGoalKind.ActivatedAfter, new(Owners | Signals,
            static (goal, _, activations, _, ids, _) => WorkshopGoalEvaluator.ActivatedAfter(goal, activations, ids), false,
            static (_, _, _) => new(default, default, AnyRecord: true), null, SignalFields, PuzzleDefinitionReader.ParseOwnerGoal,
            static (goal, source, target) => new(goal.Kind, source, target, goal.SourceNode, goal.TargetNode, new(goal.MinimumSeconds)),
            PuzzleDefinitionReader.CheckActivation, RetargetOwner, BodyAnchor, OwnerTarget)),
        (WorkshopGoalKind.IntegrityBroken, new(GoalField.Integrity,
            static (goal, _, _, integrity, ids, _) => WorkshopGoalEvaluator.Integrity(goal, integrity, ids), false,
            WorkshopGoalWake.RegisterIntegrity, WorkshopGoalWake.WakesForIntegrity, IntegrityFields,
            static (kind, _, fields, slots, placements, inventory, where) => PuzzleDefinitionReader.ParseIntegrityGoal(kind, fields, slots, placements, inventory, where),
            static (goal, _, target) => new(goal.Kind, default, default, Integrity: new(target, goal.Integrity)),
            static (_, _, construction, _, where) => PuzzleDefinitionReader.CheckIntegrity(construction, where), static (goal, owner, declaration) => goal with { Integrity = new(owner, declaration.Integrity) },
            static construction => construction.Instances.Where(instance => instance.Locked).Select(instance => instance.Id.Value).DefaultIfEmpty(0UL).Min(),
            static goal => goal.Integrity!.Value.Owner)),
    ];

    public static bool TryGet(WorkshopGoalKind kind, out GoalRoute route)
    {
        var slot = (uint)kind;
        if (slot < (uint)Routes.Length)
        {
            ref readonly var row = ref Routes[slot];
            route = row.Route;
            return row.Kind == kind;
        }
        route = null!;
        return false;
    }

    public static GoalRoute Get(WorkshopGoalKind kind) =>
        TryGet(kind, out var route) ? route : throw new ArgumentException("Unsupported named goal.");

    public bool HasSignals => (Required & Signals) == Signals;
    public bool AllowsDelay => HasSignals;
    public bool Applicable => Required != GoalField.None;
    public bool Admits(in WorkshopGoal goal) => AdmitsDelay(goal.MinimumDuration) && AdmitsFields(GoalFields.From(in goal));

    internal bool AdmitsDelay(DurationSeconds duration) => AllowsDelay || duration == default;

    internal bool AdmitsOwnerPair(bool distinctOwners, bool distinctNodes) => distinctOwners || (HasSignals && distinctNodes);

    private bool AdmitsFields(GoalFields fields) =>
        fields.ValidReferences && Required == fields.Present &&
        ((Required & Owners) != Owners || AdmitsOwnerPair(fields.DistinctOwners, fields.DistinctNodes));

    private static WorkshopGoal RetargetOwner(WorkshopGoal goal, GpuBodyId owner, AuthoredGoal declaration) => goal with { Target = owner };
    private static ulong BodyAnchor(WorkshopConstruction construction) => construction.Puzzle.Goal.Body.Value;
    private static GpuBodyId OwnerTarget(WorkshopGoal goal) => goal.Target;
}

/// <summary>Canonical authored assistance, including physical nudging data retained for a later supported mode.</summary>
public readonly record struct AssistanceKnot(float Precision, Metres PositionWindow, float RotationWindowDegrees,
    Metres MaximumPositionCorrection, float MaximumRotationCorrectionDegrees, DurationSeconds Blend,
    Metres CaptureMargin, LinearSpeed CaptureSpeed, DurationSeconds CaptureDwell, Acceleration GuideAcceleration,
    float TriggerThreshold);
public readonly record struct AssistanceProfile(AssistanceKnot Forgiving, AssistanceKnot Balanced, AssistanceKnot Precise)
{
    /// <summary>The authored knot rule (content, wire decode and saves alike): no profile, or every lane finite and non-negative, its
    /// capture margin at least 1/64 m and capture speed at least 1.125 m/s (the <see cref="CaptureAdmission"/> floors, Sensors §3), with
    /// its knots at precisions exactly 0, 0.45 and 1. A blend between admitted knots stays at or above the floors.</summary>
    internal bool HasAuthoredShape()
    {
        if (this == default) return true;
        static bool Admitted(AssistanceKnot k) => new[]
        {
            k.Precision, k.PositionWindow.Value, k.RotationWindowDegrees, k.MaximumPositionCorrection.Value, k.MaximumRotationCorrectionDegrees,
            k.Blend.Value, k.CaptureMargin.Value, k.CaptureSpeed.Value, k.CaptureDwell.Value, k.GuideAcceleration.Value, k.TriggerThreshold
        }.All(lane => float.IsFinite(lane) && lane >= 0f) &&
            k.CaptureMargin.Value >= CaptureAdmission.MarginFloor && k.CaptureSpeed.Value >= CaptureAdmission.SpeedLimitFloor;
        return Admitted(Forgiving) && Admitted(Balanced) && Admitted(Precise) &&
            Forgiving.Precision == 0f && Balanced.Precision == .45f && Precise.Precision == 1f;
    }

    public AssistanceKnot Evaluate(PuzzlePrecision precision)
    {
        PhysicsDeclarationBounds.Range(precision.Value, 0f, 1f);
        if (precision.Value == Forgiving.Precision) return Forgiving;
        if (precision.Value == Balanced.Precision) return Balanced;
        if (precision.Value == Precise.Precision) return Precise;
        var a = precision.Value < Balanced.Precision ? Forgiving : Balanced;
        var b = precision.Value < Balanced.Precision ? Balanced : Precise;
        // f32 linear blend between the bracketing knots: each operation rounds once to the nearest f32.
        var t = (precision.Value - a.Precision) / (b.Precision - a.Precision);
        float Mix(float x, float y) => x + (y - x) * t;
        return new(precision.Value, new(Mix(a.PositionWindow.Value, b.PositionWindow.Value)),
            Mix(a.RotationWindowDegrees, b.RotationWindowDegrees), new(Mix(a.MaximumPositionCorrection.Value, b.MaximumPositionCorrection.Value)),
            Mix(a.MaximumRotationCorrectionDegrees, b.MaximumRotationCorrectionDegrees), new(Mix(a.Blend.Value, b.Blend.Value)),
            new(Mix(a.CaptureMargin.Value, b.CaptureMargin.Value)), new(Mix(a.CaptureSpeed.Value, b.CaptureSpeed.Value)),
            new(Mix(a.CaptureDwell.Value, b.CaptureDwell.Value)), new(Mix(a.GuideAcceleration.Value, b.GuideAcceleration.Value)),
            Mix(a.TriggerThreshold, b.TriggerThreshold));
    }
}

public readonly record struct WorkshopPuzzle(PuzzleId Id, WorkshopPlacementMode Placement,
    PuzzlePrecision Precision, PuzzleInventory Inventory, WorkshopGoal Goal,
    AssistanceProfile PrimaryAssistance, AssistanceProfile TargetAssistance, AssistanceProfile PlacementAssistance,
    GpuBodyId InteractionTarget = default)
{
    public AssistanceProfile SecondaryAssistance => Id.IsAuthored ? PuzzleCatalogue.Definition(Id).Secondary : default;

    internal void Validate(IBundleServices bundle, WorkshopConstruction construction, PuzzleDefinition? definition)
    {
        if (!Id.IsAuthored)
        {
            if (this != default)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.PuzzleSettings,
                    "Free Workshop has no authored settings.");
            if (definition is not null)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.PuzzleSettings, "Authored puzzle settings changed.");
            return;
        }
        PuzzleCatalogue.Validate(bundle, this, construction, definition ?? PuzzleCatalogue.Definition(Id));
    }
}

/// <summary>One authored inventory row a puzzle carries: a bundle element and how many of it the player may place.</summary>
public readonly record struct PuzzleInventoryRow(PartId Part, uint Count);

/// <summary>The inventory a puzzle carries, its catalogue's rows in declared order. Value-equal by its rows; the default value is
/// the empty inventory, which is Free Workshop's.</summary>
public readonly struct PuzzleInventory : IReadOnlyList<PuzzleInventoryRow>, IEquatable<PuzzleInventory>
{
    private readonly PuzzleInventoryRow[]? _rows;
    public PuzzleInventory(IEnumerable<PuzzleInventoryRow> rows) => _rows = [.. rows];
    private PuzzleInventoryRow[] Rows => _rows ?? [];
    public int Count => Rows.Length;
    public PuzzleInventoryRow this[int index] => Rows[index];
    public IEnumerator<PuzzleInventoryRow> GetEnumerator() => ((IEnumerable<PuzzleInventoryRow>)Rows).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public bool Equals(PuzzleInventory other) => Rows.AsSpan().SequenceEqual(other.Rows);
    public override bool Equals(object? obj) => obj is PuzzleInventory other && Equals(other);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var row in Rows) hash.Add(row);
        return hash.ToHashCode();
    }
    public static bool operator ==(PuzzleInventory left, PuzzleInventory right) => left.Equals(right);
    public static bool operator !=(PuzzleInventory left, PuzzleInventory right) => !left.Equals(right);
}
