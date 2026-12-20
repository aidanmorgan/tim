using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>The servo law of a supplied prismatic drive (Constraints, servo law), L4's command for the drive row it assembles: at each
/// substep start, from the joint's coordinate, its supply, its directional command and its declared target, whether the drive holds its
/// coordinate (a self-locking drive unpowered, uncommanded or at its target), whether its drive row is active, its observed phase, and
/// its command speed, slewed by its stopping acceleration toward the speed that stops it at its target.</summary>
internal static class ServoCommands
{
    /// <summary>The joint's coordinate along its axis (m): the base frame's y axis, B's frame point less A's.</summary>
    public static float Coordinate(SimJoint joint)
    {
        var axis = Vector3.Transform(Vector3.UnitY, Quaternion.Multiply(joint.A.Rotation, joint.Qa));
        var difference = joint.B.Position - joint.A.Position + Vector3.Transform(joint.Pb, joint.B.Rotation) -
            Vector3.Transform(joint.Pa, joint.A.Rotation);
        return Vector3.Dot(difference, axis);
    }

    /// <summary>The joint's axial coordinate row at its current pose (the shared <see cref="PrismaticRows"/> Jacobian): its rate is the
    /// coordinate's rate, for the observations that read it.</summary>
    public static ConstraintRowData Axial(SimJoint joint)
    {
        Span<PrismaticRow> rows = stackalloc PrismaticRow[PrismaticRows.Count];
        PrismaticRows.Prepare(new(joint.A.Position, joint.A.Rotation, joint.A.CentreOfMass),
            new(joint.B.Position, joint.B.Rotation, joint.B.CentreOfMass), new(joint.Pa, joint.Qa), new(joint.Pb, joint.Qb),
            joint.Lower, joint.Upper, rows);
        var axial = rows[(int)PrismaticRowKind.Spring];
        return new() { La = axial.LinearA, Lb = axial.LinearB, Aa = axial.AngularA, Ab = axial.AngularB, Error = axial.Error };
    }

    /// <summary>L8's committed drive observation: an active drive commanded to move but at rest along its axis is <c>Blocked</c> when a
    /// contact carrying normal impulse pushes its axis against its command.</summary>
    public static void Observe(SimJoint joint, IReadOnlyList<ContactPoint> contacts)
    {
        if (!joint.MotorActive || MathF.Abs(joint.CommandSpeed) < ActuatorObservations.RestSpeed) return;
        var row = Axial(joint);
        var speed = ConstraintBodyImpulse.ConstraintVelocity(joint.A, row.La, row.Aa) +
            ConstraintBodyImpulse.ConstraintVelocity(joint.B, row.Lb, row.Ab);
        if (MathF.Abs(speed) >= ActuatorObservations.RestSpeed) return;
        var axial = new ImpulseJacobian(joint.A, row.La, row.Aa, joint.B, row.Lb, row.Ab);
        foreach (var contact in contacts)
        {
            if (!(contact.LambdaN > 0f)) continue;
            var effect = contact.LambdaN * ImpulseJacobian.Coupling(axial, WorkshopConstraintSolver.ContactRow(contact, contact.Normal));
            if (effect * joint.CommandSpeed >= 0f) continue;
            joint.Phase = PrismaticDrivePhase.Blocked;
            return;
        }
    }

    /// <summary>Sets <paramref name="joint"/>'s substep command over a substep of <paramref name="h"/> s. Its arrival (Constraints §2,
    /// declaration data) is kept across substeps: a new command (its first commanded target, or a changed target value) sets it
    /// arrived when within the Joint Rest Error bound of the target and travelling otherwise; with the same target a travelling drive
    /// arrives within the bound and an arrived one leaves only beyond twice it. An arrived drive counts as at its target, so its
    /// target speed is 0. A new command, a change of supply, or a change of whether the drive holds or drives its row requests that
    /// the joint's bodies wake (<see cref="WakeCause.DriveCommand"/>, into <paramref name="wakes"/>); the same command sent again does not.</summary>
    public static void Begin(SimJoint joint, float h, WakeRequests wakes)
    {
        joint.StartCoordinate = Coordinate(joint);
        var (wasActive, wasHolding, wasUnpowered) = (joint.MotorActive, joint.Holding, joint.Phase == PrismaticDrivePhase.Unpowered);
        joint.MotorActive = false;
        if (joint.DriveKind == PrismaticDriveKind.None) return;
        var drive = joint.Drive;
        var commanded = drive.Selection == PrismaticTargetSelection.Fixed ||
            joint.Command is PrismaticCommand.Positive or PrismaticCommand.Negative;
        var target = drive.Selection == PrismaticTargetSelection.Fixed ? drive.Target :
            joint.Command == PrismaticCommand.Negative ? joint.Lower : joint.Upper;
        var distance = target - joint.StartCoordinate;
        var newCommand = commanded && (joint.Arrival == DriveArrival.Pending || target != joint.ArrivalTarget);
        if (commanded) Arrive(joint, target, newCommand);
        var atTarget = commanded && joint.Arrival == DriveArrival.Arrived;
        var lockNow = drive.Inactive == PrismaticInactiveResponse.SelfLock && (!joint.SupplyClosed || !commanded || atTarget);
        if (lockNow && !joint.Holding) joint.HoldCoordinate = joint.StartCoordinate;
        joint.Holding = lockNow;
        joint.MotorActive = joint.SupplyClosed && commanded && !lockNow;
        joint.Phase = Phase(joint, atTarget);
        if (newCommand || wasActive != joint.MotorActive || wasHolding != joint.Holding || wasUnpowered != !joint.SupplyClosed)
        {
            wakes.Add(joint.A, WakeCause.DriveCommand);
            wakes.Add(joint.B, WakeCause.DriveCommand);
        }
        if (!joint.MotorActive || atTarget) { joint.CommandSpeed = 0f; return; }
        var requested = MathF.Sign(distance) * MathF.Min(drive.MaxSpeed,
            MathF.Min(MathF.Sqrt(2f * drive.StoppingAcceleration * MathF.Abs(distance)), MathF.Abs(distance) / h));
        var slew = drive.StoppingAcceleration * h;
        joint.CommandSpeed += Math.Clamp(requested - joint.CommandSpeed, -slew, slew);
    }

    /// <summary>The arrival step: a new command records <paramref name="target"/> and sets the arrival from the bound; otherwise a
    /// travelling drive arrives within the bound and an arrived one leaves beyond twice it.</summary>
    private static void Arrive(SimJoint joint, float target, bool newCommand)
    {
        var bound = PhysicalTolerance.ActuatorStopSlopMetres;
        if (newCommand)
        {
            joint.ArrivalTarget = target;
            joint.Arrival = Within(joint, target, bound) ? DriveArrival.Arrived : DriveArrival.Travelling;
        }
        else if (joint.Arrival == DriveArrival.Travelling && Within(joint, target, bound)) joint.Arrival = DriveArrival.Arrived;
        else if (joint.Arrival == DriveArrival.Arrived && !Within(joint, target, 2f * bound)) joint.Arrival = DriveArrival.Travelling;
    }

    /// <summary>Whether the joint is within <paramref name="bound"/> of <paramref name="target"/>: a fixed target on either side; a
    /// directional drive's travel limit on its own side only, since the limit stop keeps it from passing.</summary>
    private static bool Within(SimJoint joint, float target, float bound) => joint.Drive.Selection == PrismaticTargetSelection.Fixed
        ? MathF.Abs(target - joint.StartCoordinate) <= bound
        : joint.Command == PrismaticCommand.Negative ? joint.StartCoordinate <= target + bound : joint.StartCoordinate >= target - bound;

    private static PrismaticDrivePhase Phase(SimJoint joint, bool atTarget)
    {
        if (!joint.SupplyClosed) return PrismaticDrivePhase.Unpowered;
        if (joint.Drive.Selection == PrismaticTargetSelection.Directional)
        {
            if (joint.Command == PrismaticCommand.Conflict) return PrismaticDrivePhase.Conflict;
            if (joint.Command == PrismaticCommand.Hold || atTarget) return PrismaticDrivePhase.Holding;
            return joint.Command == PrismaticCommand.Positive ? PrismaticDrivePhase.Positive : PrismaticDrivePhase.Negative;
        }
        if (atTarget) return PrismaticDrivePhase.Holding;
        return joint.Drive.Target > joint.StartCoordinate ? PrismaticDrivePhase.Positive : PrismaticDrivePhase.Negative;
    }
}
