using System;
using System.Linq;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

/// <summary>Player controls the discrete owner hands to one physics step: the enable state of every admitted source, in source order,
/// and the target speed of every compiled revolute drive, in drive-table order. This is where a held run control reaches the engine.</summary>
public sealed record WorkshopTickControls(ElectricalEnable[] SourceEnable)
{
    public RopeSpanId[] Cuts { get; init; } = [];
    public RopeGuideDeclaration[] Guides { get; init; } = [];
    /// <summary>Every compiled drive's target speed (rad/s) for this step, in drive-table order: exactly one per drive.</summary>
    public float[] DriveTarget { get; init; } = [];
    /// <summary>The committed enables and drive targets, with each held run control applied to the lane slot its row drives.</summary>

    public void Validate(int sources, int drives)
    {
        if (SourceEnable is null || SourceEnable.Length != sources || SourceEnable.Any(value => !ClosedSet.IsDefined(value)))
            throw new ArgumentException("Tick controls must name one defined enable state per admitted source.");
        PhysicsTickInputs.ValidateDriveTargets(DriveTarget, drives);
    }
}

public readonly record struct PrismaticCommandInput(PrismaticConstraintId Joint, PrismaticCommand Command);

public readonly record struct PhysicalRequestInput(PhysicalRequestTarget Target, PhysicalRequestOperation Operation, ActivationOccurrence Occurrence);

/// <summary>Everything one physics step reads besides the committed world: per-source enables; per drive slot (every prismatic
/// record, then every revolute record) the admitted sources, by ascending source index, whose compiled supply route to that drive is
/// closed this tick (Multi-Domain §1, drive request: the sources that pay it; none for a slot whose route is open), and the world slot
/// of the energy store whose powered store node that route reaches (D1), or −1; and per compiled revolute drive (in drive-table order)
/// its target speed, which the step commits before its substeps. Data flows one way: committed discrete state → next physics step.</summary>
public sealed record PhysicsTickInputs(ElectricalEnable[] SourceEnable, int[][] DriveSources, ElectricalLogicRead[]? Logic = null)
{
    public PhysicalRequestInput[] PhysicalRequests { get; init; } = [];
    public PrismaticCommandInput[] PrismaticCommands { get; init; } = [];
    /// <summary>Per drive slot, in <see cref="DriveSources"/> order, the world slot of the energy store on its closed route, or −1:
    /// exactly one entry per slot.</summary>
    public int[] DriveStores { get; init; } = [];
    public bool[] StorageRoutes { get; init; } = [];
    /// <summary>Per standing-draw binding (D5), in binding order, whether its consumer's route is powered this tick.</summary>
    public bool[] StandingDrawRoutes { get; init; } = [];
    public bool[] AirflowEnabled { get; init; } = [];
    public RopeSpanId[] Cuts { get; init; } = [];
    public RopeGuideDeclaration[] Guides { get; init; } = [];
    /// <summary>Every revolute drive's target speed (rad/s) for this step, in drive-table order: exactly one per driven revolute.</summary>
    public float[] DriveTarget { get; init; } = [];
    public DrivenSurfaceDeclaration[] AdmissionDrivenSurfaces { get; init; } = [];
    /// <summary>Per mechanical transmission row whether its compiled supply route is closed this tick (always false for untimed rows).</summary>
    public bool[] TransmissionClosed { get; init; } = [];
    public static PhysicsTickInputs Admission { get; } = new([], []);

    /// <summary>Whether drive slot <paramref name="slot"/> is supplied this tick: at least one source's route to it is closed, or its
    /// route reaches a store node whose store passes the payable test at tick start (D1).</summary>
    public bool Supplied(int slot) => DriveSources[slot].Length > 0 || DriveStores[slot] >= 0;

    public void ValidateOperation(WorkshopGpuOperation operation)
    {
        if (!ClosedSet.IsDefined(operation))
            throw new ArgumentException("Physical inputs do not match their transaction operation.");
        if (operation != WorkshopGpuOperation.Admit && AdmissionDrivenSurfaces.Length != 0)
            throw new ArgumentException("Transmission topology is installed only during admission.");
    }

    /// <summary>Refuses inputs that differ from the admitted tables: one defined enable per source; one source list per drive slot
    /// (<paramref name="driven"/>: whether each slot declares a drive), non-empty only on a slot that declares one, each list naming
    /// admitted, enabled sources in strictly ascending index order; one store entry per drive slot, −1 or an admitted store slot
    /// (<paramref name="stores"/>: the world's store count) and −1 on a slot that declares no drive; one admitted target per revolute
    /// drive (<paramref name="drives"/>); and one supply flag per mechanical transmission slot (<paramref name="timedTransmissions"/>:
    /// whether each slot is timed).</summary>
    public void Validate(int sources, ReadOnlySpan<bool> driven, int stores, int drives, ReadOnlySpan<bool> timedTransmissions)
    {
        if (SourceEnable is null || DriveSources is null || SourceEnable.Length != sources ||
            DriveSources.Length != driven.Length || DriveStores is null || DriveStores.Length != driven.Length ||
            SourceEnable.Any(value => !ClosedSet.IsDefined(value)) ||
            TransmissionClosed is null || TransmissionClosed.Length != timedTransmissions.Length)
            throw new ArgumentException("Physics tick inputs differ from the admitted source, drive-slot, and transmission tables.");
        for (var slot = 0; slot < driven.Length; slot++) ValidateSlot(slot, driven[slot], sources, stores);
        for (var slot = 0; slot < timedTransmissions.Length; slot++)
            if (TransmissionClosed[slot] && !timedTransmissions[slot])
                throw new ArgumentException("Physics tick inputs close the supply of an untimed transmission.");
        ValidateDriveTargets(DriveTarget, drives);
    }

    /// <summary>Drive slot <paramref name="slot"/>'s payers: its source list and its store entry.</summary>
    private void ValidateSlot(int slot, bool driven, int sources, int stores)
    {
        var paying = DriveSources[slot] ?? throw new ArgumentException("Physics tick inputs name no source list for a drive slot.");
        if ((paying.Length > 0 || DriveStores[slot] >= 0) && !driven)
            throw new ArgumentException("Physics tick inputs close the supply of a slot that declares no drive.");
        for (var k = 0; k < paying.Length; k++)
            if (paying[k] < 0 || paying[k] >= sources || (k > 0 && paying[k] <= paying[k - 1]) ||
                SourceEnable[paying[k]] != ElectricalEnable.Enabled)
                throw new ArgumentException("Physics tick inputs must name each paying source once, admitted and enabled, in ascending order.");
        if (DriveStores[slot] < -1 || DriveStores[slot] >= stores)
            throw new ArgumentException("Physics tick inputs must name an admitted store, or none, for each drive slot.");
    }
    /// <summary>Exactly one finite target per drive, each within the angular speed envelope.</summary>
    public static void ValidateDriveTargets(float[]? targets, int drives)
    {
        if (targets is null || targets.Length != drives)
            throw new ArgumentException("Tick inputs must name one admitted target speed per revolute drive.");
        foreach (var target in targets)
            if (!float.IsFinite(target) || MathF.Abs(target) > AngularVelocity.MaximumSpeed)
                throw new ArgumentException("Tick inputs must name one admitted target speed per revolute drive.");
    }
}
