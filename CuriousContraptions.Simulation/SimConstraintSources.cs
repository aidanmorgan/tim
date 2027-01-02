using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

/// <summary>A two-body coordinate's Jacobian (each body's linear and angular parts) and its position error, for the observations that
/// read a coordinate's rate (L4's rows carry their own).</summary>
internal struct ConstraintRowData
{
    public Vector3 La;
    public Vector3 Lb;
    public Vector3 Aa;
    public Vector3 Ab;
    public float Error;
}

/// <summary>L1's prismatic joint as L4 reads it each substep: its bodies and frames, travel, declared spring, supplied drive and servo
/// state (<c>Rows.ServoCommands</c>), and its committed observations (impulses by row, motor impulse, work, phase).</summary>
internal sealed class SimJoint
{
    public int Offset;
    public SimBody A = null!;
    public SimBody B = null!;
    public Vector3 Pa;
    public Quaternion Qa;
    public Vector3 Pb;
    public Quaternion Qb;
    public float Lower;
    public float Upper;
    /// <summary>The joint's declared axial stiffness (N/m), which its supplied drive holds against.</summary>
    public float Stiffness;
    /// <summary>The joint's declared axial damping (N·s/m): with <see cref="Stiffness"/>, its <c>Declared(k, c, 0)</c> row (L4).</summary>
    public float Damping;
    public uint Collision;
    /// <summary>Refreshed each tick from the tick inputs: closed while at least one source's route to the drive is closed.</summary>
    public bool SupplyClosed;
    public PrismaticDriveKind DriveKind;
    public PrismaticDriveDeclaration Drive;
    public PrismaticCommand Command;
    public PrismaticDrivePhase Phase;
    public bool Holding, MotorActive;
    public float CommandSpeed, HoldCoordinate, MotorImpulse, StartCoordinate, Work, TickWork;
    /// <summary>The position drive's arrival and the target value it was last commanded to (Constraints §2, declaration data), carried
    /// in the world prismatic record.</summary>
    public DriveArrival Arrival;
    public float ArrivalTarget;
    /// <summary>Whether the moving body took a positive normal contact impulse from a body other than the base this tick.</summary>
    public bool MovingContact;
    /// <summary>The committed impulse of each of the joint's rows this substep, by row index (the world's impulse observation).</summary>
    public float[] Impulses = new float[8];
}

/// <summary>L1's revolute joint as L4 reads it each substep, with its committed observations.</summary>
internal sealed class SimRevoluteJoint
{
    public int Offset;
    public SimBody A = null!;
    public SimBody B = null!;
    public Vector3 Pa;
    public Quaternion Qa;
    public Vector3 Pb;
    public Quaternion Qb;
    public float Lower;
    public float Upper;
    /// <summary>The declared travel: Continuous sets both stop rows' bounds to zero.</summary>
    public RevoluteTravel Travel;
    public float Stiffness;
    public float Damping;
    /// <summary>The declared Coulomb friction torque (N·m) bounding the friction row.</summary>
    public float FrictionTorque;
    /// <summary>The drive row's velocity target ω_t (rad/s); 0 without a declared drive.</summary>
    public float DriveTargetSpeed;
    /// <summary>The drive's maximum torque τ_d (N·m); 0 without a declared drive.</summary>
    public float DriveMaxTorque;
    /// <summary>The drive's rated speed v_max (rad/s), which sizes its request (Multi-Domain §1, drive request); 0 without a declared drive.</summary>
    public float DriveMaxSpeed;
    /// <summary>Refreshed each tick from the tick inputs; false for an undriven hinge.</summary>
    public bool SupplyClosed;
    /// <summary>The committed signed travel (rad): the sum of relative axial ω·h over every substep since admission.</summary>
    public float TravelAngle;
    /// <summary>The committed positive drive work (J): the sum of the positive part of its drive row's L8 charge λ·J·v_after over every
    /// substep since admission.</summary>
    public float Work;
    public uint Collision;
    /// <summary>The committed impulse of each of the joint's rows this substep, by row index (the world's impulse observation).</summary>
    public float[] Impulses = new float[RevoluteRows.Count];
}

/// <summary>L1's mechanical transmission between two coordinates, with its accepted-work window and committed observations.</summary>
internal sealed class SimMechanicalTransmission
{
    public readonly SimConstraintCoordinate Driving = new();
    public readonly SimConstraintCoordinate Driven = new();
    public TransmissionConstraintKind ConstraintKind;
    public float Ratio;
    public bool Engaged;
    /// <summary>The ratio row's committed impulse this substep (the world's impulse observation).</summary>
    public float Impulse;
    /// <summary>The ratio rows' impulse in the open accepted-work window; credited once when the window closes.</summary>
    public float WindowImpulse;
    /// <summary>This substep's signed interface work and its per-window positive transfer, committed after the substep.</summary>
    public float StepWork, StepPositive, Work, PositiveWork;
    public SimPrismaticRetention? Retention;
    public readonly SimPrismaticRetention RetentionSlot = new();
    public int Offset;

    /// <summary>Closes the accepted-work window: the driven coordinate's part of the window's whole ratio-row impulse, in the row's
    /// normalization 1/max(1, |ratio|), at the window's start and end rates; positive transfer takes only the window's positive part.</summary>
    public void CloseWorkWindow()
    {
        if (WindowImpulse == 0f) return;
        // The window's own coordinate row at its fixed pose, also for a carried window whose relation has since disengaged.
        Driven.Prepare();
        var work = WindowImpulse / System.MathF.Max(1f, System.MathF.Abs(Ratio)) * (.5f * Driven.WindowStartRate + .5f * Driven.Rate);
        WindowImpulse = 0f;
        StepWork += work;
        StepPositive += System.MathF.Max(0f, work);
    }
}

internal readonly record struct SimTensileGuide(SimBody Body, float Radius, Vector3 Offset, GuideGroove Groove, float FrictionArm);

/// <summary>L1's span route: its end bodies and anchors, guides, the friction arm (m) of each place that holds it, length bound, integrity, committed impulse and travel.</summary>
internal sealed class SimTensileRoute
{
    public SimBody A = null!;
    public SimBody B = null!;
    public Vector3 LocalA, LocalB;
    public List<SimTensileGuide> Guides { get; } = new(4);
    /// <summary>How the rope lies on each guide, as the last substep left it.</summary>
    public List<RouteGuideState> States { get; } = new(4);
    public float FrictionArmA, FrictionArmB, Maximum, Impulse, Travel;
    public bool Complete, Cut;
    public List<int> Offsets { get; } = new(4);
    private readonly RopeRouteWorkspace _geometry = new();

    public Vector3 PointA => A.Position + Vector3.Transform(LocalA, A.Rotation);
    public Vector3 PointB => B.Position + Vector3.Transform(LocalB, B.Rotation);

    /// <summary>The route's path at its bodies' current poses.</summary>
    public EvaluatedRopeRoute Evaluate()
    {
        var guides = _geometry.PrepareGuides(Guides.Count);
        for (var i = 0; i < guides.Length; i++)
            guides[i] = new(Guides[i].Body.Position + Vector3.Transform(Guides[i].Offset, Guides[i].Body.Rotation), Guides[i].Radius,
                Guides[i].Groove.Turned(Guides[i].Body.Rotation));
        return RopeGeometry.EvaluateRoute(PointA, PointB, guides, CollectionsMarshal.AsSpan(States), _geometry);
    }

    /// <summary>Keeps how the rope lies on its guides in the path that was evaluated last.</summary>
    public void KeepStates() => _geometry.States.Span.CopyTo(CollectionsMarshal.AsSpan(States));
}
