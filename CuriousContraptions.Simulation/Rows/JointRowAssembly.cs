using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>The L1 joint tables a joint row's source handle names: a joint's handle is its kind followed by its slot in that kind's
/// table, so a prismatic and a revolute joint of the same slot never share a source handle.</summary>
internal enum JointSourceKind : byte
{
    Prismatic,
    Revolute,
}

/// <summary>L4 for the joint families (Physics Core §5.5 table; joint layouts from the shared <see cref="PrismaticRows"/> and
/// <see cref="RevoluteRows"/> Jacobians): lock rows `Soft(60 Hz, ζ = 2)` equality, their Push bias capped by the push cap (an angular
/// row at the Joint Rest Error radius r, §7); joint stops `Speculative` while open (target −s/h, s the open gap) and
/// `Soft(60 Hz, ζ = 2)` once violated, unilateral; declared springs and dampers `Declared(k, c, 0)` in Push and Relax (no row when
/// k = c = 0); `Revolute` friction a fixed box ±τ_f·h; a held coordinate a bilateral hold row; and a supplied drive a `BudgetResolved`
/// box row toward its target speed with its effort limit F_max·h (or τ_max·h), which the drive ledger resolves to λ_cap.</summary>
internal sealed class JointRowAssembly
{
    /// <summary>The lock, hold and violated-stop rows' Soft class (Physics Core §5.5 values): 60 Hz, ζ = 2.</summary>
    public const float LockFrequency = 60f, LockDampingRatio = 2f;
    /// <summary>The Joint Rest Error radius's floor (Physics Core §7): 1/256 m.</summary>
    public const float MinimumArcRadius = 1f / 256f;
    /// <summary>A prismatic joint's bilateral coordinate hold, indexed after the joint's own rows.</summary>
    public const int HeldRowIndex = PrismaticRows.Count;

    private const RowPasses Exact = RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick;
    private const RowPasses Declared = RowPasses.Push | RowPasses.Relax;

    private readonly PrismaticRow[] _prismatic = new PrismaticRow[PrismaticRows.Count];
    private readonly RevoluteRow[] _revolute = new RevoluteRow[RevoluteRows.Count];
    private int[] _colliderStart = [], _colliderCount = [];
    private SimCollider[] _byBody = [];

    public static ulong Source(JointSourceKind kind, int slot) => ((ulong)kind << 32) | (uint)slot;

    /// <summary>Indexes <paramref name="colliders"/> by body slot, for the Joint Rest Error radius.</summary>
    public void IndexColliders(IReadOnlyList<SimCollider> colliders, int bodySlots)
    {
        Grow(ref _colliderStart, bodySlots + 1); Grow(ref _colliderCount, bodySlots); Grow(ref _byBody, colliders.Count);
        Array.Clear(_colliderCount, 0, bodySlots);
        for (var i = 0; i < colliders.Count; i++) _colliderCount[colliders[i].BodySlot]++;
        var at = 0;
        for (var b = 0; b < bodySlots; b++) { _colliderStart[b] = at; at += _colliderCount[b]; _colliderCount[b] = 0; }
        for (var i = 0; i < colliders.Count; i++)
        {
            var b = colliders[i].BodySlot;
            _byBody[_colliderStart[b] + _colliderCount[b]++] = colliders[i];
        }
    }

    /// <summary>The Joint Rest Error radius r (Physics Core §7): the distance from the joint to the farthest collider point of its
    /// dynamic body, the larger of the two when both are dynamic, at least <see cref="MinimumArcRadius"/>.</summary>
    public float ArcRadius(SimBody a, Vector3 pointA, SimBody b, Vector3 pointB) =>
        MathF.Max(MinimumArcRadius, MathF.Max(Reach(a, pointA), Reach(b, pointB)));

    private float Reach(SimBody body, Vector3 anchor)
    {
        if (!BodyEntries.IsDynamic(body)) return 0f;
        var reach = 0f;
        for (var i = _colliderStart[body.BodySlot]; i < _colliderStart[body.BodySlot] + _colliderCount[body.BodySlot]; i++)
        {
            var collider = _byBody[i];
            reach = MathF.Max(reach, Vector3.Distance(collider.Position, anchor) + WorkshopCollisionKernels.ColliderExtent(collider));
        }
        return reach;
    }

    /// <summary>A prismatic joint's rows: two transverse and three angular locks, its declared spring, its stops at the declared
    /// travel, its held coordinate's hold and its active drive.</summary>
    public void Prismatic(RowTable table, SimJoint joint, int slot, float step)
    {
        if (!BodyEntries.IsDynamic(joint.A) && !BodyEntries.IsDynamic(joint.B)) return;
        var source = Source(JointSourceKind.Prismatic, slot);
        PrismaticRows.Prepare(new(joint.A.Position, joint.A.Rotation, joint.A.CentreOfMass),
            new(joint.B.Position, joint.B.Rotation, joint.B.CentreOfMass), new(joint.Pa, joint.Qa), new(joint.Pb, joint.Qb),
            joint.Lower, joint.Upper, _prismatic);
        var radius = ArcRadius(joint.A, FramePoint(joint.A, joint.Pa), joint.B, FramePoint(joint.B, joint.Pb));
        for (var i = 0; i <= (int)PrismaticRowKind.AngularZ; i++)
            Lock(table, joint.A, joint.B, source, i, _prismatic[i], i >= (int)PrismaticRowKind.AngularX ? radius : 0f, step);
        var axial = _prismatic[(int)PrismaticRowKind.Spring];
        if (joint.Holding)
            Lock(table, joint.A, joint.B, source, HeldRowIndex, axial with { Error = axial.Error - joint.HoldCoordinate }, 0f, step);
        else if (joint.Stiffness > 0f || joint.Damping > 0f)
            DeclaredRow(table, joint.A, joint.B, source, (int)PrismaticRowKind.Spring, axial, joint.Stiffness, joint.Damping);
        if (float.IsFinite(joint.Lower))
            Stop(table, joint.A, joint.B, source, (int)PrismaticRowKind.LowerStop, _prismatic[(int)PrismaticRowKind.LowerStop], 0f, step);
        if (float.IsFinite(joint.Upper))
            Stop(table, joint.A, joint.B, source, (int)PrismaticRowKind.UpperStop, _prismatic[(int)PrismaticRowKind.UpperStop], 0f, step);
        if (joint.MotorActive)
            DriveRow(table, joint.A, joint.B, source, axial.LinearA, axial.LinearB, axial.AngularA, axial.AngularB,
                joint.CommandSpeed, joint.Drive.MaxEffort * step, joint.Drive.MaxPower,
                DriveRequest.RatedPower(joint.Drive.MaxEffort, joint.Drive.MaxPower, joint.Drive.MaxSpeed) * step);
    }

    /// <summary>A revolute joint's rows: three linear and two angular locks, its declared axial spring or damper, its stops when its
    /// travel is limited, its friction and its supplied drive.</summary>
    public void Revolute(RowTable table, SimRevoluteJoint joint, int slot, float step)
    {
        if (!BodyEntries.IsDynamic(joint.A) && !BodyEntries.IsDynamic(joint.B)) return;
        var source = Source(JointSourceKind.Revolute, slot);
        RevoluteRows.Prepare(new(joint.A.Position, joint.A.Rotation, joint.A.CentreOfMass),
            new(joint.B.Position, joint.B.Rotation, joint.B.CentreOfMass), new(joint.Pa, joint.Qa), new(joint.Pb, joint.Qb),
            joint.Lower, joint.Upper, _revolute);
        var radius = ArcRadius(joint.A, FramePoint(joint.A, joint.Pa), joint.B, FramePoint(joint.B, joint.Pb));
        for (var i = 0; i <= (int)RevoluteRowKind.AngularY; i++)
            Lock(table, joint.A, joint.B, source, i, Row(_revolute[i]), i >= (int)RevoluteRowKind.AngularX ? radius : 0f, step);
        if (joint.Stiffness > 0f || joint.Damping > 0f)
            DeclaredRow(table, joint.A, joint.B, source, (int)RevoluteRowKind.Axial, Row(_revolute[(int)RevoluteRowKind.Axial]),
                joint.Stiffness, joint.Damping);
        if (joint.Travel == RevoluteTravel.Limited)
        {
            Stop(table, joint.A, joint.B, source, (int)RevoluteRowKind.LowerStop, Row(_revolute[(int)RevoluteRowKind.LowerStop]), radius, step);
            Stop(table, joint.A, joint.B, source, (int)RevoluteRowKind.UpperStop, Row(_revolute[(int)RevoluteRowKind.UpperStop]), radius, step);
        }
        var axis = _revolute[(int)RevoluteRowKind.Friction];
        if (joint.FrictionTorque > 0f)
        {
            var limit = RevoluteRows.FrictionImpulseLimit(joint.FrictionTorque);
            var r = Open(table, RowFamily.RevoluteFriction, RowSourceTable.Joints, source, (int)RevoluteRowKind.Friction,
                RowSoftness.Rigid, RowBoundKind.Fixed, Exact, joint.A, joint.B, Row(axis));
            table.Lower[r] = -limit; table.Upper[r] = limit;
        }
        if (joint.DriveMaxTorque > 0f && joint.SupplyClosed)
            DriveRow(table, joint.A, joint.B, source, axis.LinearA, axis.LinearB, axis.AngularA, axis.AngularB, joint.DriveTargetSpeed,
                joint.DriveMaxTorque * step, float.PositiveInfinity,
                DriveRequest.RatedPower(joint.DriveMaxTorque, float.PositiveInfinity, joint.DriveMaxSpeed) * step);
    }

    private static PrismaticRow Row(RevoluteRow row) => new(row.LinearA, row.LinearB, row.AngularA, row.AngularB, row.Error);

    private static Vector3 FramePoint(SimBody body, Vector3 local) => body.Position + Vector3.Transform(local, body.Rotation);

    private static void Lock(RowTable table, SimBody a, SimBody b, ulong source, int index, PrismaticRow row, float radius, float step)
    {
        var r = Open(table, RowFamily.JointLock, RowSourceTable.Joints, source, index, RowSoftness.Soft, RowBoundKind.Fixed, Exact, a,
            b, row);
        table.Stiffness[r] = LockFrequency; table.Damping[r] = LockDampingRatio;
        Measure(table, r, radius);
        table.TargetPush[r] = RowAssembly.PushTarget(row.Error, LockFrequency, LockDampingRatio, step, radius);
    }

    /// <summary>An angular row (measured at its Joint Rest Error radius) measures radians and is capped at v_push/r; a linear row
    /// (radius 0) measures metres and is capped at v_push.</summary>
    private static void Measure(RowTable table, int r, float radius)
    {
        table.Measure[r] = radius > 0f ? RowMeasure.Angular : RowMeasure.Linear;
        table.PushCap[r] = RowAssembly.PushCap(radius);
    }

    /// <summary>A stop row: open (error s &gt; 0) it is `Speculative` with target −s/h in every pass; violated it is
    /// `Soft(60 Hz, ζ = 2)` with its capped Push bias and target 0 after Push.</summary>
    public static int Stop(RowTable table, SimBody a, SimBody b, ulong source, int index, PrismaticRow row, float radius, float step)
    {
        var open = row.Error > 0f;
        var r = Open(table, RowFamily.JointStop, RowSourceTable.Joints, source, index,
            open ? RowSoftness.Speculative : RowSoftness.Soft, RowBoundKind.Fixed, Exact, a, b, row);
        table.Lower[r] = 0f;
        Measure(table, r, radius);
        if (open)
        {
            var target = -row.Error / step;
            table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = target;
            return r;
        }
        table.Stiffness[r] = LockFrequency; table.Damping[r] = LockDampingRatio;
        table.TargetPush[r] = RowAssembly.PushTarget(row.Error, LockFrequency, LockDampingRatio, step, radius);
        return r;
    }

    private static void DeclaredRow(RowTable table, SimBody a, SimBody b, ulong source, int index, PrismaticRow row, float stiffness,
        float damping)
    {
        var r = Open(table, RowFamily.DeclaredRow, RowSourceTable.Joints, source, index, RowSoftness.Declared, RowBoundKind.Fixed,
            Declared, a, b, row);
        table.Stiffness[r] = stiffness; table.Damping[r] = damping;
    }

    /// <summary>A drive row: `BudgetResolved` with its effort limit F_max·h as provisional bounds, its power limit P_max (+∞ without a
    /// rating) and its demand on a shared store's balance, its rated power × h (Multi-Domain §1, drive request and drive ledger), its
    /// target the drive speed in every pass.</summary>
    private static void DriveRow(RowTable table, SimBody a, SimBody b, ulong source, Vector3 translationA, Vector3 translationB,
        Vector3 angularA, Vector3 angularB, float targetSpeed, float effortLimit, float powerLimit, float demand)
    {
        var r = Open(table, RowFamily.DriveRow, RowSourceTable.Drives, source, 0, RowSoftness.Rigid, RowBoundKind.BudgetResolved, Exact,
            a, b, new(translationA, translationB, angularA, angularB, 0f));
        table.EffortLimit[r] = effortLimit;
        table.Lower[r] = -effortLimit; table.Upper[r] = effortLimit;
        table.PowerLimit[r] = powerLimit; table.Demand[r] = demand;
        table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = targetSpeed;
    }

    /// <summary>Opens a two-body joint-layout row with its entries; its error is the row's position error C.</summary>
    public static int Open(RowTable table, RowFamily family, RowSourceTable sourceTable, ulong source, int index, RowSoftness softness,
        RowBoundKind bound, RowPasses passes, SimBody a, SimBody b, PrismaticRow row)
    {
        var r = table.Add(new(family, sourceTable, source, 0, index, 0), new(sourceTable, source, 0, index, 0), softness, bound, passes);
        BodyEntries.Add(table, a, row.LinearA, row.AngularA);
        BodyEntries.Add(table, b, row.LinearB, row.AngularB);
        table.Error[r] = row.Error;
        return r;
    }

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) a = new T[Math.Max(n, 2 * a.Length)]; }
}
