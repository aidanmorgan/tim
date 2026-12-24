using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>L4 for the rows that couple coordinates or span bodies (Physics Core §5.5 table): an engaged transmission's ratio row
/// (rigid, velocity-level, target 0, no position bias) over its driven coordinate less ratio × its driving coordinate, normalised by
/// max(1, |ratio|); its retention while retained (a stop on the retained bound, `Speculative` while open and `Soft(60 Hz, ζ = 2)` once
/// violated); a `TensileSpan` route taut (`Soft(60 Hz, ζ = 10)`) or slack within reach (`Speculative`, s at most
/// s_slop + 2h·max(0, ℓ̇)); and the shaft-paid row of a jet or a supply source its shaft pays (<see cref="ShaftPaidRow"/>).</summary>
internal sealed class CouplingRowAssembly
{
    /// <summary>A taut span's Soft class (Physics Core §5.5 values): 60 Hz, ζ = 10.</summary>
    public const float SpanFrequency = 60f, SpanDampingRatio = 10f;
    /// <summary>The retention row's index within its transmission (the ratio row is 0).</summary>
    public const int RetentionRowIndex = 1;

    private const RowPasses Exact = RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick;

    private readonly PrismaticRow[] _prismatic = new PrismaticRow[PrismaticRows.Count];
    private readonly SimBody[] _bodies = new SimBody[4];
    private readonly Vector3[] _linear = new Vector3[4], _angular = new Vector3[4];
    private int _count;

    /// <summary>An engaged transmission's ratio row and, while retained, its retention row.</summary>
    public void Transmission(RowTable table, SimMechanicalTransmission transmission, int slot, float step)
    {
        if (transmission.Retention is { Mode: RetentionMode.Retained } retained) Retention(table, retained, slot, step);
        if (!transmission.Engaged) return;
        _count = 0;
        var scale = MathF.Max(1f, MathF.Abs(transmission.Ratio));
        AddCoordinate(transmission.Driving, -transmission.Ratio / scale);
        AddCoordinate(transmission.Driven, 1f / scale);
        var dynamic = false;
        for (var i = 0; i < _count; i++) dynamic |= BodyEntries.IsDynamic(_bodies[i]);
        if (!dynamic) return;
        // A non-positive-velocity coupling keeps J·v ≤ 0 with λ ≤ 0: negated, it is the unilateral row J'·v ≥ 0, λ' ≥ 0.
        var sign = transmission.ConstraintKind == TransmissionConstraintKind.NonPositiveVelocity ? -1f : 1f;
        var r = table.Add(new(RowFamily.RatioRow, RowSourceTable.Couplings, (ulong)slot, 0, 0, 0),
            new(RowSourceTable.Couplings, (ulong)slot, 0, 0, 0), RowSoftness.Rigid, RowBoundKind.Fixed, Exact);
        for (var i = 0; i < _count; i++) BodyEntries.Add(table, _bodies[i], sign * _linear[i], sign * _angular[i]);
        if (sign < 0f) table.Lower[r] = 0f;
    }

    /// <summary>L8: adds each ratio row's committed impulse (<paramref name="impulses"/>) to its transmission's open work window
    /// (<see cref="SimMechanicalTransmission.WindowImpulse"/>), the transmission's L1 slot its row's source handle. The ratio row is the
    /// transmission's row in the window's own normalization, J = (−ratio·J_driving + J_driven)/max(1, |ratio|), negated for a
    /// non-positive-velocity coupling (<see cref="Transmission"/>), so its impulse is negated back: the window holds the impulse of the
    /// un-negated row, which the window's close credits at the driven coordinate's start and end rates.</summary>
    public static void AccumulateWindows(RowTable table, ReadOnlySpan<float> impulses, IReadOnlyList<SimMechanicalTransmission> transmissions)
    {
        for (var r = 0; r < table.Count; r++)
        {
            if (table.Key[r].Family != RowFamily.RatioRow) continue;
            var transmission = transmissions[(int)table.Key[r].Source];
            var sign = transmission.ConstraintKind == TransmissionConstraintKind.NonPositiveVelocity ? -1f : 1f;
            transmission.WindowImpulse += sign * impulses[r];
        }
    }

    private void AddCoordinate(SimConstraintCoordinate coordinate, float factor)
    {
        var row = Coordinate(coordinate);
        Add(coordinate.A, row.LinearA * factor, row.AngularA * factor);
        Add(coordinate.B, row.LinearB * factor, row.AngularB * factor);
    }

    private void Add(SimBody body, Vector3 linear, Vector3 angular)
    {
        for (var i = 0; i < _count; i++)
        {
            if (!ReferenceEquals(_bodies[i], body)) continue;
            _linear[i] += linear; _angular[i] += angular;
            return;
        }
        _bodies[_count] = body; _linear[_count] = linear; _angular[_count] = angular;
        _count++;
    }

    /// <summary>A coordinate's row: a prismatic joint's axial translation row, or a revolute joint's rotation about its axis.</summary>
    private PrismaticRow Coordinate(SimConstraintCoordinate coordinate)
    {
        if (coordinate.Prismatic is { } joint) return Translation(joint, joint.Lower, joint.Upper)[(int)PrismaticRowKind.Spring];
        var hinge = coordinate.Revolute!;
        var axis = Vector3.Transform(Vector3.UnitZ, Quaternion.Multiply(hinge.A.Rotation, hinge.Qa));
        return new(Vector3.Zero, Vector3.Zero, -axis, axis, 0f);
    }

    private PrismaticRow[] Translation(SimJoint joint, float lower, float upper)
    {
        PrismaticRows.Prepare(new(joint.A.Position, joint.A.Rotation, joint.A.CentreOfMass),
            new(joint.B.Position, joint.B.Rotation, joint.B.CentreOfMass), new(joint.Pa, joint.Qa), new(joint.Pb, joint.Qb),
            lower, upper, _prismatic);
        return _prismatic;
    }

    /// <summary>A retained coordinate's extension stops at its retained bound (Physics Core §5.5, Retention): the joint's upper stop
    /// row placed at the bound.</summary>
    private void Retention(RowTable table, SimPrismaticRetention retained, int slot, float step)
    {
        var joint = retained.Joint;
        if (!BodyEntries.IsDynamic(joint.A) && !BodyEntries.IsDynamic(joint.B)) return;
        var row = Translation(joint, joint.Lower, retained.Bound)[(int)PrismaticRowKind.UpperStop];
        var open = row.Error > 0f;
        var r = JointRowAssembly.Open(table, RowFamily.Retention, RowSourceTable.Couplings, (ulong)slot, RetentionRowIndex,
            open ? RowSoftness.Speculative : RowSoftness.Soft, RowBoundKind.Fixed, Exact, joint.A, joint.B, row);
        table.Lower[r] = 0f;
        if (open)
        {
            var target = -row.Error / step;
            table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = target;
            return;
        }
        table.Stiffness[r] = JointRowAssembly.LockFrequency; table.Damping[r] = JointRowAssembly.LockDampingRatio;
        table.PushCap[r] = RowAssembly.PushSpeed;
        table.TargetPush[r] = RowAssembly.PushTarget(row.Error, JointRowAssembly.LockFrequency, JointRowAssembly.LockDampingRatio,
            step, 0f);
    }

    /// <summary>A span route's row: taut (length at or beyond its maximum) a `Soft(60 Hz, ζ = 10)` unilateral row with error
    /// C = maximum − length; slack within reach a `Speculative` row with target −s/h; slack beyond reach, cut or incomplete, none.</summary>
    public static void Span(RowTable table, SimTensileRoute route, int slot, float step)
    {
        if (!route.Complete || route.Cut) return;
        if (!BodyEntries.IsDynamic(route.A) && !BodyEntries.IsDynamic(route.B)) return;
        var a = route.A.Position + Vector3.Transform(route.LocalA, route.A.Rotation);
        var b = route.B.Position + Vector3.Transform(route.LocalB, route.B.Rotation);
        var guides = route.Geometry.PrepareGuides(route.Guides.Count);
        for (var i = 0; i < route.Guides.Count; i++)
            guides[i] = new(route.Guides[i].Body.Position, route.Guides[i].Body.Rotation, route.Guides[i].Radius, route.Guides[i].Offset);
        var evaluated = RopeGeometry.EvaluateRoute(a, b, guides, route.Geometry);
        var length = evaluated.TotalLength;
        if (!(length > 1e-6f) || !float.IsFinite(length)) return;
        var row = new PrismaticRow(evaluated.UnitA, evaluated.UnitB, Vector3.Cross(a - route.A.CentreOfMass, evaluated.UnitA),
            Vector3.Cross(b - route.B.CentreOfMass, evaluated.UnitB), route.Maximum - length);
        var slack = row.Error;
        if (slack > 0f)
        {
            var lengthening = -(BodyEntries.Velocity(route.A, row.LinearA, row.AngularA) +
                BodyEntries.Velocity(route.B, row.LinearB, row.AngularB));
            if (slack > ContactRowAssembly.SpeculativeSlop + 2f * step * MathF.Max(0f, lengthening)) return;
        }
        var open = slack > 0f;
        var r = JointRowAssembly.Open(table, RowFamily.TensileSpan, RowSourceTable.Spans, (ulong)slot, 0,
            open ? RowSoftness.Speculative : RowSoftness.Soft, RowBoundKind.Fixed, Exact, route.A, route.B, row);
        table.Lower[r] = 0f;
        if (open)
        {
            var target = -slack / step;
            table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = target;
            return;
        }
        table.Stiffness[r] = SpanFrequency; table.Damping[r] = SpanDampingRatio;
        table.PushCap[r] = RowAssembly.PushSpeed;
        table.TargetPush[r] = RowAssembly.PushTarget(slack, SpanFrequency, SpanDampingRatio, step, 0f);
    }

    /// <summary>The shaft-paid row (Physics Core §5.5; Multi-Domain §4, Airflow source; ENGINE-SUPPLY-SHAFT-SOURCE S4): a resisting
    /// box row on the paying revolute coordinate that slows the shaft no further than the input's floor speed ω_f in its direction of
    /// spin, in every pass (a jet's 0, a supply source's cut-in speed). Its impulse is at most min(τ_max·h, E/max(|ω|, ω_f)) in N·m·s, E
    /// the energy the shaft may give up this substep and ω its speed at substep start (τ_max·h when both speeds are 0). It never drives:
    /// above a floor of 0 it acts only against the spin, and a shaft slower than its floor by more than the drive residual ε_v, within
    /// which the kernel holds a row at its target, gets no row. Its key names the input's source table and slot.</summary>
    public static void ShaftPaidRow(RowTable table, ShaftInput input, float step)
    {
        var shaft = input.Shaft;
        if (!BodyEntries.IsDynamic(shaft.A) && !BodyEntries.IsDynamic(shaft.B)) return;
        var spin = Spin(shaft, out var row);
        if (!Reaches(spin, input.FloorSpeed)) return;
        var speed = MathF.Max(MathF.Abs(spin), input.FloorSpeed);
        var bound = speed > 0f ? MathF.Min(input.MaximumTorque * step, input.Energy / speed) : input.MaximumTorque * step;
        var r = JointRowAssembly.Open(table, RowFamily.ShaftPaidRow, input.Table, (ulong)input.Source, 0,
            RowSoftness.Rigid, RowBoundKind.Fixed, Exact, shaft.A, shaft.B, row);
        table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = MathF.CopySign(input.FloorSpeed, spin);
        table.Lower[r] = input.FloorSpeed > 0f && spin < 0f ? 0f : -bound;
        table.Upper[r] = input.FloorSpeed > 0f && spin >= 0f ? 0f : bound;
    }

    /// <summary>The shaft's signed speed about its axis, rad/s, from its bodies' current velocities, and the row that measures it.</summary>
    public static float Spin(SimRevoluteJoint shaft, out PrismaticRow row)
    {
        var axis = Vector3.Transform(Vector3.UnitZ, Quaternion.Multiply(shaft.A.Rotation, shaft.Qa));
        row = new PrismaticRow(Vector3.Zero, Vector3.Zero, -axis, axis, 0f);
        return BodyEntries.Velocity(shaft.A, row.LinearA, row.AngularA) + BodyEntries.Velocity(shaft.B, row.LinearB, row.AngularB);
    }

    /// <summary>Whether a shaft turning at <paramref name="spin"/> reaches <paramref name="floor"/>, either way it turns, within the
    /// drive residual ε_v the kernel holds a row's target to.</summary>
    public static bool Reaches(float spin, float floor) => MathF.Abs(spin) >= floor - DriveLedger.DriveResidual;
}
