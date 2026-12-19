using System;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>The lane rules every run-control consumer shares: the compiled table, the simulation, the tick controls and the committed
/// read. Each lane names its value kind and the committed slot it drives.</summary>
public static class RunControlLanes
{
    private delegate int SlotRule(IPhysicsSceneDeclaration physics, GpuBodyId owner, ElectricalSourceId source, RevoluteConstraintId joint);
    private delegate RunControlValue? OwnerRead(WorkshopRead read, IPhysicsSceneDeclaration physics, GpuBodyId owner,
        ElectricalSourceId source, RevoluteConstraintId joint);
    private delegate RunControlValue? RowRead(WorkshopRead read, IPhysicsSceneDeclaration physics, RunControlRow row);
    private delegate void IdentityRule(ElectricalSourceId source, int laneIndex);
    private delegate void WriteRule(ElectricalEnable[] enables, float[] targets, int index, RunControlValue value);

    /// <summary>One run-control lane: its value kind, whether a row's slot exists and belongs to its owner, its bounds rule, the slot
    /// an owner is driven through, the committed value of an owner's or a row's slot, the identity a row search requires, and where a
    /// held value is written in the tick controls.</summary>
    private sealed record LaneRoute(RunControlValueKind ValueKind, Func<RunControlRow, IPhysicsSceneDeclaration, bool> Resolves,
        Func<RunControlRow, bool> BoundsAdmitted, SlotRule Slot, OwnerRead CommittedOf, RowRead CommittedRow,
        IdentityRule RequireIdentity, bool KeyedBySource, bool TakesCoordinate, WriteRule Write);

    // Read every tick for each held control, so the rows are stored densely.
    private static readonly DenseRoutes<RunControlLane, LaneRoute> Routes = new(
        new Dictionary<RunControlLane, LaneRoute>
        {
            [RunControlLane.SourceEnable] = new(RunControlValueKind.Enable, SourceResolves,
                static row => row.Minimum == 0f && row.Maximum == 0f,
                static (physics, owner, source, _) => SourceSlot(physics, owner, source),
                static (read, _, owner, source, _) => SourceValue(read, owner, source),
                static (read, _, row) => SourceRowValue(read, row),
                static (source, _) => RequireSource(source),
                KeyedBySource: true, TakesCoordinate: false,
                static (enables, _, index, value) => enables[index] = value.Enable),
            [RunControlLane.RevoluteDriveTarget] = new(RunControlValueKind.Scalar, DriveResolves,
                static row => float.IsFinite(row.Minimum) && float.IsFinite(row.Maximum) && row.Minimum <= row.Maximum &&
                    row.Minimum >= -AngularVelocity.MaximumSpeed && row.Maximum <= AngularVelocity.MaximumSpeed,
                static (physics, owner, _, joint) => DriveSlot(physics, owner, joint),
                static (read, physics, owner, _, joint) => DriveValue(read, physics, owner, joint),
                DriveRowValue,
                static (_, laneIndex) => RequireSlotIndex(laneIndex),
                KeyedBySource: false, TakesCoordinate: true,
                static (_, targets, index, value) => targets[index] = value.Scalar),
        });

    /// <summary>The value kind <paramref name="lane"/> takes.</summary>
    public static RunControlValueKind ValueKind(RunControlLane lane) =>
        Routes.TryGet(lane, out var route) ? route.ValueKind
            : throw new ArgumentOutOfRangeException(nameof(lane), lane, "Undefined run-control lane.");

    /// <summary>Whether the row's lane slot exists in the installed physics and belongs to the row's owner.</summary>
    public static bool Resolves(RunControlRow row, IPhysicsSceneDeclaration physics)
    {
        ArgumentNullException.ThrowIfNull(physics);
        return Routes.TryGet(row.Lane, out var route) && route.Resolves(row, physics);
    }

    /// <summary>Whether a row's declared bounds are its lane's: zero on an Enable lane, finite and ordered within the angular speed
    /// envelope on a RevoluteDriveTarget lane.</summary>
    public static bool BoundsAdmitted(RunControlRow row) => Routes.TryGet(row.Lane, out var route) && route.BoundsAdmitted(row);

    /// <summary>Whether <paramref name="value"/> lies within the row's declared bounds; a value of an unbounded kind (an enable) has none.</summary>
    public static bool WithinBounds(RunControlRow row, RunControlValue value) =>
        !RunControlValue.IsBounded(value.Kind) || (value.Scalar >= row.Minimum && value.Scalar <= row.Maximum);

    /// <summary>Whether a control on <paramref name="lane"/> names a revolute coordinate (its drive's hinge); false for a lane with no row.</summary>
    public static bool TakesCoordinate(RunControlLane lane) => Routes.TryGet(lane, out var route) && route.TakesCoordinate;

    /// <summary>The owner of drive <paramref name="index"/> in the compiled drive table: the physical package root carrying the hinge it drives.</summary>
    private static GpuBodyId DriveOwner(IPhysicsSceneDeclaration physics, int index)
    {
        var joint = physics.RevoluteDrives[index].Joint;
        foreach (var revolute in physics.Revolutes)
            if (revolute.Id == joint) return new PackageBodyMembership(physics).Root(revolute.BodyB);
        throw new ArgumentException("A compiled drive names no admitted revolute.");
    }

    /// <summary>The lane slot through which <paramref name="owner"/> is driven on <paramref name="lane"/> in the installed physics.</summary>
    public static int Slot(IPhysicsSceneDeclaration physics, RunControlLane lane, GpuBodyId owner, ElectricalSourceId source = default, RevoluteConstraintId joint = default)
    {
        ArgumentNullException.ThrowIfNull(physics);
        if (Routes.TryGet(lane, out var route) && route.Slot(physics, owner, source, joint) is var slot && slot >= 0) return slot;
        throw new ArgumentException("The owner has no slot on this run-control lane.");
    }

    /// <summary>The committed value of <paramref name="owner"/>'s slot on <paramref name="lane"/>, found among the lane's committed
    /// slots. Every read of an installation carries each slot it compiled, locked owners included; a missing slot is refused.</summary>
    public static RunControlValue RunControl(this WorkshopRead read, IPhysicsSceneDeclaration physics, GpuBodyId owner, RunControlLane lane, ElectricalSourceId source = default, RevoluteConstraintId joint = default) =>
        Routes.TryGet(lane, out var route) && route.CommittedOf(read, physics, owner, source, joint) is { } value ? value
            : throw new ArgumentException("The committed read carries no slot for this owner on this run-control lane.");

    /// <summary>The committed value of the exact compiled run-control <paramref name="row"/>.</summary>
    public static RunControlValue RunControl(this WorkshopRead read, IPhysicsSceneDeclaration physics, RunControlRow row) =>
        Routes.TryGet(row.Lane, out var route)
            ? route.CommittedRow(read, physics, row) ?? throw new ArgumentException("The committed read carries no slot for this row.")
            : throw new ArgumentException("Undefined run-control lane.");

    /// <summary>Writes a held <paramref name="value"/> into its row's slot of the tick controls; false for a lane with no row.</summary>
    internal static bool TryApply(RunControlRow row, RunControlValue value, ElectricalEnable[] enables, float[] targets)
    {
        if (!Routes.TryGet(row.Lane, out var route)) return false;
        route.Write(enables, targets, row.LaneIndex, value);
        return true;
    }

    /// <summary>The row through which <paramref name="owner"/> drives <paramref name="lane"/>, or null when the table has none (a locked
    /// owner, or a part that declares no such run control).</summary>
    public static RunControlRow? Find(IEnumerable<RunControlRow> rows, GpuBodyId owner, RunControlLane lane, ElectricalSourceId source = default, int laneIndex = -1)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var keyedBySource = false;
        if (Routes.TryGet(lane, out var route))
        {
            route.RequireIdentity(source, laneIndex);
            keyedBySource = route.KeyedBySource;
        }
        foreach (var row in rows)
        {
            if (row.Owner != owner || row.Lane != lane) continue;
            if (keyedBySource && row.Source != source) continue;
            if (laneIndex >= 0)
            {
                if (row.LaneIndex == laneIndex) return row;
                continue;
            }
            return row;
        }
        return null;
    }

    private static void RequireSource(ElectricalSourceId source)
    {
        if (source == default) throw new ArgumentException("A source enable control requires an exact source identity.", nameof(source));
    }

    private static void RequireJoint(RevoluteConstraintId joint)
    {
        if (joint == default) throw new ArgumentException("A revolute drive target control requires an exact joint identity.", nameof(joint));
    }

    private static void RequireSlotIndex(int laneIndex)
    {
        if (laneIndex < 0) throw new ArgumentException("A revolute drive target control requires an exact slot index.", nameof(laneIndex));
    }

    private static bool SourceResolves(RunControlRow row, IPhysicsSceneDeclaration physics) =>
        row.LaneIndex >= 0 && row.LaneIndex < physics.Electrical.Sources.Length &&
        physics.Electrical.Sources[row.LaneIndex].Owner == row.Owner && physics.Electrical.Sources[row.LaneIndex].Id == row.Source;

    private static bool DriveResolves(RunControlRow row, IPhysicsSceneDeclaration physics) =>
        row.LaneIndex >= 0 && row.LaneIndex < physics.RevoluteDrives.Length &&
        DriveOwner(physics, row.LaneIndex) == row.Owner && row.Source == default;

    private static int SourceSlot(IPhysicsSceneDeclaration physics, GpuBodyId owner, ElectricalSourceId source)
    {
        RequireSource(source);
        for (var i = 0; i < physics.Electrical.Sources.Length; i++)
            if (physics.Electrical.Sources[i].Owner == owner && physics.Electrical.Sources[i].Id == source) return i;
        return -1;
    }

    private static int DriveSlot(IPhysicsSceneDeclaration physics, GpuBodyId owner, RevoluteConstraintId joint)
    {
        RequireJoint(joint);
        for (var i = 0; i < physics.RevoluteDrives.Length; i++)
            if (physics.RevoluteDrives[i].Joint == joint && DriveOwner(physics, i) == owner) return i;
        return -1;
    }

    private static RunControlValue? SourceValue(WorkshopRead read, GpuBodyId owner, ElectricalSourceId source)
    {
        RequireSource(source);
        for (var i = 0; i < read.Electrical.Count; i++)
            if (read.Electrical[i].Owner == owner && read.Electrical[i].Id == source) return RunControlValue.Of(read.Electrical[i].Enabled);
        return null;
    }

    private static RunControlValue? DriveValue(WorkshopRead read, IPhysicsSceneDeclaration physics, GpuBodyId owner, RevoluteConstraintId joint)
    {
        RequireJoint(joint);
        for (var i = 0; i < read.DriveTargets.Count; i++)
            if (read.DriveTargets[i].Joint == joint && Slot(physics, RunControlLane.RevoluteDriveTarget, owner, joint: joint) == i &&
                TargetOwnerMatches(physics, read.DriveTargets[i])) return RunControlValue.Of(read.DriveTargets[i].TargetSpeed);
        return null;
    }

    private static RunControlValue? SourceRowValue(WorkshopRead read, RunControlRow row) =>
        row.LaneIndex >= 0 && row.LaneIndex < read.Electrical.Count &&
        read.Electrical[row.LaneIndex].Owner == row.Owner && read.Electrical[row.LaneIndex].Id == row.Source
            ? RunControlValue.Of(read.Electrical[row.LaneIndex].Enabled)
            : null;

    private static RunControlValue? DriveRowValue(WorkshopRead read, IPhysicsSceneDeclaration physics, RunControlRow row) =>
        row.LaneIndex >= 0 && row.LaneIndex < read.DriveTargets.Count &&
        Resolves(row, physics) && physics.RevoluteDrives[row.LaneIndex].Joint == read.DriveTargets[row.LaneIndex].Joint &&
        TargetOwnerMatches(physics, read.DriveTargets[row.LaneIndex])
            ? RunControlValue.Of(read.DriveTargets[row.LaneIndex].TargetSpeed)
            : null;

    private static bool TargetOwnerMatches(IPhysicsSceneDeclaration physics, RevoluteDriveTargetRead read)
    {
        foreach (var joint in physics.Revolutes)
            if (joint.Id == read.Joint) return joint.BodyA == read.Owner;
        return false;
    }
}
