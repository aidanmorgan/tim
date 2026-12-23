using System;
using System.Collections.Generic;
using System.Numerics;
using ClosedSet = CuriousContraptions.Gpu.ClosedSet;

namespace CuriousContraptions.Abstractions.Mechanical;

/// <summary>How a declared body moves: a static body never moves; a dynamic body is integrated by the solver.</summary>
public enum KinematicMode : byte
{
    Static = 0,
    Dynamic = 1
}

public readonly record struct RigidBodyMassProperties(
    float Mass,
    Vector3 CentreOfMass,
    Vector3 PrincipalMoments,
    Quaternion PrincipalFrame,
    float LinearDrag,
    Vector3 Gravity)
{

    public void Validate(KinematicMode mode)
    {
        if (!ClosedSet.IsDefined(mode))
            throw new ArgumentException("Unsupported mass-frame motion.");
        ValidateFrame();
        if (mode == KinematicMode.Static)
        {
            if (Mass != 0f || CentreOfMass != Vector3.Zero || PrincipalMoments != Vector3.Zero ||
                PrincipalFrame != Quaternion.Identity || Gravity != Vector3.Zero || LinearDrag != 0f)
                throw new ArgumentException("Static mass frames must be canonical zero.");
            return;
        }
        ValidateDynamicProperties();
    }

    private void ValidateFrame()
    {
        if (!Finite(CentreOfMass) || !Finite(PrincipalMoments) || !Finite(Gravity) ||
            !float.IsFinite(Mass) || !float.IsFinite(LinearDrag) ||
            !float.IsFinite(PrincipalFrame.X) || !float.IsFinite(PrincipalFrame.Y) ||
            !float.IsFinite(PrincipalFrame.Z) || !float.IsFinite(PrincipalFrame.W) ||
            MathF.Abs(PrincipalFrame.LengthSquared() - 1f) > 1e-4f ||
            Vector3.Abs(CentreOfMass).X > 16f || Vector3.Abs(CentreOfMass).Y > 16f || Vector3.Abs(CentreOfMass).Z > 16f)
            throw new ArgumentException("Invalid mass frame.");
    }

    private void ValidateDynamicProperties()
    {
        if (Mass < 1f / 1024f || Mass > 1024f || LinearDrag < 0f || Gravity.LengthSquared() > 256f)
            throw new ArgumentException("Mass or forces outside the physical domain.");
        var p = PrincipalMoments;
        const float minimum = 1f / 4294967296f;
        if (p.X < minimum || p.Y < minimum || p.Z < minimum || p.X >= 524288f || p.Y >= 524288f || p.Z >= 524288f ||
            p.X > p.Y + p.Z || p.Y > p.X + p.Z || p.Z > p.X + p.Y)
            throw new ArgumentException("Principal moments must describe a physical mass distribution.");
    }

    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}

public readonly record struct AnchorPointDescriptor(
    string Name,
    Vector3 LocalPosition,
    Quaternion LocalRotation,
    Vector3 Axis);

/// <summary>A joint frame in one body's local space. Local Y is the slide axis.</summary>
public readonly record struct SliderFrame(
    Vector3 Position,
    Quaternion Rotation);

/// <summary>The moving body a slider carries, in its own local frame: its mass, gravity and linear drag. Its colliders are baked
/// from its scene root into the bundle payload's moving-body collider lists.</summary>
public readonly record struct SliderBodyDescriptor(
    MassFrameDeclaration MassFrame);

/// <summary>A bounded drive on one slider, enabled while the element's PowerIn supply route is closed. It moves the slider toward
/// <see cref="Target"/> (m, within the slider's limits) at the stopping-profile speed sign(d)·min(<see cref="MaxSpeed"/>,
/// √(2·<see cref="StoppingAcceleration"/>·|d|), |d|/h) for a substep h, changing speed by at most <see cref="StoppingAcceleration"/> (m/s²), holding
/// against the slider's own spring and the moving body's gravity, with its force bounded by <see cref="MaxEffort"/> (N) and its
/// power by <see cref="MaxPower"/> (W).</summary>
public enum PrismaticTargetSelection : byte { Fixed, Directional }
public enum PrismaticInactiveResponse : byte { Free, SelfLock }
public enum PrismaticCommand : byte { Hold, Positive, Negative, Conflict }
public enum PrismaticDrivePhase : byte { Holding, Positive, Negative, Blocked, Conflict, Unpowered }
/// <summary>A position drive's arrival (Constraints §2, declaration data): <c>Pending</c> until it first has a commanded target; then
/// arrived when within the Joint Rest Error bound of it, leaving only beyond twice the bound or on a new command (a changed target
/// value); its target speed is 0 while arrived.</summary>
public enum DriveArrival : uint { Pending = 1, Travelling = 2, Arrived = 3 }

public readonly record struct PrismaticDriveDescriptor(
    MechanicalValue Target,
    MechanicalValue MaxSpeed,
    MechanicalValue StoppingAcceleration,
    MechanicalValue MaxEffort,
    MechanicalValue MaxPower,
    PrismaticTargetSelection Selection = PrismaticTargetSelection.Fixed,
    PrismaticInactiveResponse Inactive = PrismaticInactiveResponse.Free,
    Electrical.LocalSupplyNodeId? Positive = null,
    Electrical.LocalSupplyNodeId? Negative = null);

/// <summary>One prismatic slider joining the element's base body to a moving body. At rest the two frames coincide; the moving body
/// may travel from <see cref="LowerLimit"/> to <see cref="UpperLimit"/> along the base frame's local Y. The axial spring's stiffness
/// and damping, and the starting compression (how far below rest the moving body starts), are the element parameters these keys
/// name. <see cref="Drive"/> is the slider's supplied drive, or null for a passive slider.</summary>
public readonly record struct PrismaticSliderDescriptor(
    SliderFrame BaseFrame,
    SliderFrame MovingFrame,
    MechanicalValue LowerLimit,
    MechanicalValue UpperLimit,
    MechanicalValue Stiffness,
    MechanicalValue Damping,
    MechanicalValue Compression,
    bool BodiesCollide,
    SliderBodyDescriptor MovingBody,
    PrismaticDriveDescriptor? Drive);

/// <summary>A mechanical element whose base body carries moving bodies on prismatic sliders.</summary>
/// <summary>A hinge joint frame in one body's local space. Local Z is the hinge rotation axis.</summary>
public readonly record struct HingeFrame(
    Vector3 Position,
    Quaternion Rotation);

/// <summary>The moving body a hinge carries, in its own local frame: its mass, gravity and linear drag. Its colliders are baked
/// from its scene root into the bundle payload's moving-body collider lists.</summary>
public readonly record struct HingeBodyDescriptor(
    MassFrameDeclaration MassFrame);

/// <summary>How far a revolute hinge may turn. <see cref="Limited"/> stops it at its declared limits; <see cref="Continuous"/> lets it
/// turn without end, its stop rows inert through bounds set to zero (its limits are then exactly [−π, π] and it has no axial spring).</summary>
public enum RevoluteTravel : uint
{
    Limited = 0,
    Continuous = 1
}

/// <summary>A supplied velocity drive on one revolute hinge, enabled while the element's PowerIn supply route is closed. It drives the
/// moving body's spin about the hinge axis, relative to the base, toward <see cref="TargetSpeed"/> (rad/s, signed, within the angular
/// speed envelope) with a torque of at most <see cref="MaxTorque"/> (N·m, positive). <see cref="MaxSpeed"/> (rad/s, above 0, within the
/// angular speed envelope and at least the largest |target| the target admits) is its rated speed, which sizes its supply request.
/// Unsupplied, it applies no torque.</summary>
public readonly record struct RevoluteDriveDescriptor(
    MechanicalValue TargetSpeed,
    MechanicalValue MaxTorque,
    MechanicalValue MaxSpeed);

/// <summary>One revolute hinge joining its declared package support body to its own moving body. At rest the two frames coincide; the moving body
/// may rotate from <see cref="LowerLimit"/> to <see cref="UpperLimit"/> (radians) around the base frame's local Z, or without end when
/// its <see cref="Travel"/> is <see cref="RevoluteTravel.Continuous"/>. The axial spring's stiffness
/// and damping, and the starting angle, are the element parameters these keys name. <see cref="FrictionTorque"/> is the hinge's
/// Coulomb friction torque (N·m, finite and at least 0): the pivot holds while the net torque about its axis is below it and turns,
/// resisted by it, once the net torque is above. <see cref="Drive"/> is the hinge's supplied velocity drive, or null for a passive
/// hinge.</summary>
public readonly record struct RevoluteHingeDescriptor(
    [property: System.Text.Json.Serialization.JsonRequired] PackageBodyIndex Support,
    HingeFrame BaseFrame,
    HingeFrame MovingFrame,
    float LowerLimit,
    float UpperLimit,
    RevoluteTravel Travel,
    MechanicalValue Stiffness,
    MechanicalValue Damping,
    MechanicalValue FrictionTorque,
    MechanicalValue InitialAngle,
    bool BodiesCollide,
    HingeBodyDescriptor MovingBody,
    RevoluteDriveDescriptor? Drive);

/// <summary>A mechanical element whose base body carries moving bodies on revolute hinges.</summary>
/// <summary>A mechanical value is either fixed authoring data or a declared real parameter.</summary>
public enum MechanicalValueSource : byte { Constant, Parameter, Product, NegatedParameter }

public readonly record struct MechanicalValue(MechanicalValueSource Source, float Constant, string? Parameter, MechanicalProduct? Product = null)
{
    public static MechanicalValue Fixed(float value) => new(MechanicalValueSource.Constant, value, null);
    public static MechanicalValue FromParameter(string key) => new(MechanicalValueSource.Parameter, 0f, key);
    public static MechanicalValue NegatedParameter(string key) => new(MechanicalValueSource.NegatedParameter, 0f, key);
    public static MechanicalValue Multiply(MechanicalOperand left, MechanicalOperand right) => new(MechanicalValueSource.Product, 0f, null, new(left, right));

    public float Evaluate(IReadOnlyDictionary<string, float> parameters) =>
        CuriousContraptions.Gpu.MechanicalValueSources.TryGet(Source, out var route) && route.Evaluate(this, parameters) is { } value
            ? value : throw new ArgumentException("Invalid or unresolved mechanical value.");
}

public readonly record struct LocalResidenceSensorId(uint Value);
public readonly record struct LocalPlanarGuideId(uint Value);

/// <summary>A package-owned residence sensor volume (D11), one of the package's list, with its local id and its declared frame body.
/// Position and Rotation are in the instance root's coordinates; the compiler expresses them in the frame body's, so the volume moves
/// with that body. UpperMargin (the capture margin) extends its local Y maximum; Occupancy is the declared closed rule that decides
/// whether a body occupies the volume; remaining values bind declared parameters.</summary>
public readonly record struct ResidenceSensorDescriptor(
    LocalResidenceSensorId Id,
    PackageBodyIndex Frame,
    Vector3 Minimum,
    Vector3 Maximum,
    MechanicalValue SpeedLimit,
    MechanicalValue Dwell,
    MechanicalValue UpperMargin,
    string ParticipationParameter,
    CuriousContraptions.Gpu.ResidenceOccupancy Occupancy,
    TargetSelector Target = default,
    Vector3 Position = default,
    Quaternion Rotation = default)
{
    public Quaternion Rotation { get; init; } = Rotation == default ? Quaternion.Identity : Rotation;
}

/// <summary>The one pair of capture floors (Sensors §3, capture admission): every source of a capture margin or speed limit (package
/// declarations, parameter minimums, authored assistance knots and the world declaration) is bounded by these values.</summary>
public static class CaptureAdmission
{
    /// <summary>The smallest admitted capture margin, 1/64 m: above the envelope's Launch rise (12.3 mm) and Creep (10 mm) bounds.</summary>
    public const float MarginFloor = 1f / 64f;

    /// <summary>The smallest admitted capture speed limit, 1.125 m/s: above Launch's largest unpaid speed of a resting body, 0.707 m/s.</summary>
    public const float SpeedLimitFloor = 1.125f;
}

/// <summary>A bounded lateral guide (D11), one of the package's list, with its local id and its declared frame body; Position and
/// Rotation are in the instance root's coordinates, expressed by the compiler in the frame body's.</summary>
public readonly record struct PlanarGuideDescriptor(
    LocalPlanarGuideId Id,
    PackageBodyIndex Frame,
    Vector3 Minimum,
    Vector3 Maximum,
    float SupportHeight,
    MechanicalValue SupportMargin,
    MechanicalValue MaximumAcceleration,
    TargetSelector Target = default,
    Vector3 Position = default,
    Quaternion Rotation = default)
{
    public Quaternion Rotation { get; init; } = Rotation == default ? Quaternion.Identity : Rotation;
}

/// <summary>A contact-triggered discharge on an exact physical body, referencing an independently declared reservoir when it pays one.
/// Without a store it is the repeating qualified hit: its <see cref="TargetSpeed"/> must be 0 (Multi-Domain §1).</summary>
public readonly record struct ContactWorkDescriptor(
    CuriousContraptions.Abstractions.Electrical.LocalContactWorkId Id, PackageBodyIndex Owner,
    CuriousContraptions.Gpu.LocalEnergyStoreId? Store, MechanicalValue TargetSpeed, float Threshold, uint CooldownPhysicalSteps,
    TargetSelector Target = default);

/// <summary>A rectangular compliant membrane on the element's static frame body. <see cref="HalfExtents"/> (m) are the footprint's half
/// extents in the frame's local plane: X along the frame's right (X) axis, the second component along its forward (Z) axis; the rest
/// plane's normal is the frame's Y axis. <see cref="ArrivalDepth"/> (m) is the deepest a
/// support sample may cross into the footprint below the rest plane and still bear the bed (deeper it is never pushed until it rises
/// to the plane); it is finite, positive and under half the stroke, and a package sizes it from its own frame (its side opening must be
/// at least twice it).</summary>
public readonly record struct CompliantSurfaceDescriptor(
    Vector2 HalfExtents,
    float RestHeight,
    float MaxStroke,
    float ArrivalDepth,
    MechanicalValue Tension,
    MechanicalValue DampingRatio);

public readonly record struct LocalDrivenSurfaceId(uint Value);
public readonly record struct BodyColliderIndex(int Value);
public enum BoxFace : byte { PositiveX, NegativeX, PositiveY, NegativeY, PositiveZ, NegativeZ }

/// <summary>Uniform tangential travel on one explicit box face, coupled to an explicit revolute coordinate.</summary>
public readonly record struct DrivenSurfaceDescriptor(
    LocalDrivenSurfaceId Id, PackageBodyIndex Carrier, BodyColliderIndex Collider,
    BoxFace Face, CoordinateReference Source, Vector3 LocalDirection, MechanicalValue TravelPerRadian);

public readonly record struct LocalMechanicalTransmissionId(uint Value);

public enum TransmissionEngagementPhase : uint
{
    Open = 0,
    Closing = 1,
    Engaged = 2,
    Opening = 3
}

public enum TransmissionConstraintKind : byte { Bilateral, NonPositiveVelocity }

/// <summary>A generalized-coordinate coupling with a declared impulse domain.</summary>
public readonly record struct MechanicalTransmissionDescriptor(
    LocalMechanicalTransmissionId Id,
    CoordinateReference Driving,
    CoordinateReference Driven,
    MechanicalValue Ratio,
    [property: System.Text.Json.Serialization.JsonRequired] TransmissionConstraintKind ConstraintKind,
    MechanicalValue? CloseSeconds = null);


/// <summary>Dependency order for the package's declared carrying hinges. Identity order stays authored.</summary>
public static class HingeSupportOrder
{
    private enum VisitState { Unvisited, Visiting, Complete }
    public static int[] Resolve(int sliders, IReadOnlyList<RevoluteHingeDescriptor> hinges)
    {
        var order = new List<int>(hinges.Count);
        var states = new VisitState[hinges.Count];
        for (var i = 0; i < hinges.Count; i++) Visit(i);
        return order.ToArray();

        void Visit(int index)
        {
            if (states[index] == VisitState.Complete) return;
            if (states[index] == VisitState.Visiting) throw new ArgumentException("Cyclic hinge support.");
            states[index] = VisitState.Visiting;
            var support = hinges[index].Support.Value;
            if (support < 0 || support > sliders + hinges.Count)
                throw new ArgumentException("Absent hinge support.");
            if (support > sliders) Visit(support - sliders - 1);
            states[index] = VisitState.Complete;
            order.Add(index);
        }
    }
}
