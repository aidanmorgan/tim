using System.Numerics;

namespace CuriousContraptions.Abstractions;

public enum PortDirection : byte
{
    Input = 0,
    Output = 1,
    Bidirectional = 2
}

/// <summary>What a signal port carries: an output declares what it emits, an input the strongest signal it admits. A Pulse is one
/// occurrence; a Level is a held value.</summary>
public enum PortSignalKind : byte
{
    Pulse = 1,
    Level = 2
}

public enum PortRole : uint
{
    ActivationOut = 1,
    SetIn = 2,
    ResetIn = 3,
    ActivationIn = 4,
    Supply = 7,
    PowerIn = 8,
    Tie = 9,
    Drive = 12,
    DriveIn = 13
}

/// <summary>Package-owned label, independent of routing roles and port identities.</summary>
public readonly record struct SocketPresentation(string Label);

public enum CoordinateKind : byte
{
    Revolute = 1,
    Prismatic = 2
}

public readonly record struct CoordinateReference(CoordinateKind Kind, int Index);

/// <summary>One declared socket, and the only source of its domain, direction, signal kind and anchor position.
/// <see cref="Signal"/> is declared on every signal port and null on every other port; <see cref="LocalPosition"/> is the anchor in
/// the frame of the owning <see cref="Body"/> (metres): the element's local frame for body 0, otherwise that moving body's frame. An
/// anchor a parameter moves is declared at the parameter's default, and is a <see cref="GeometryTargetKind.Port"/> target of the part's
/// <see cref="IParameterizedGeometryElement.GeometryBindings"/>. Its scene locator is a direct child of that body's scene root.</summary>
public readonly record struct PortDescriptor(
    PortId Id,
    SimulationDomain Domain,
    PortDirection Direction,
    PortRole Role,
    SocketPresentation Presentation,
    PortSignalKind? Signal,
    Vector3 LocalPosition,
    Vector3 Normal,
    RopeAttachmentRole AttachmentRole = RopeAttachmentRole.None,
    PackageBodyIndex Body = default,
    CoordinateReference? Coordinate = null,
    float CoordinatePerRadian = 0f,
    float GuideRadius = 0f,
    Vector3 GuideOffset = default,
    GuideGroove GuideGroove = default,
    MechanicalRimDescriptor? MechanicalRim = null,
    [property: System.Text.Json.Serialization.JsonRequired] CuriousContraptions.Gpu.ChoicePredicate? Availability = null);

public enum RopeAttachmentRole : byte { None = 0, Anchor = 1, Load = 2, Guide = 3 }

/// <summary>The groove of a wheel that a rope runs over: the unit axis of the wheel, half the groove's width, and how high its flanks rise
/// above its floor, in metres. A wheel without a groove has the default value, all zero.</summary>
public readonly record struct GuideGroove(Vector3 Axle, float HalfWidth, float Height)
{
    /// <summary>Whether this is a whole groove for a wheel of this radius, or none: a part of one is refused, and one that is wider than its
    /// wheel, out of which no rope could come.</summary>
    public bool IsValid(float radius) => this == default ||
        // A direction: unit length within f32 rounding.
        (MathF.Abs(Axle.LengthSquared() - 1f) <= 1e-5f && HalfWidth > 0f && HalfWidth <= radius && float.IsFinite(Height) && Height > 0f);

    /// <summary>The groove as it stands once its body is turned. The axle stays a direction, whatever the rounding of the rotation.</summary>
    public GuideGroove Turned(Quaternion rotation) =>
        this == default ? this : this with { Axle = Vector3.Normalize(Vector3.Transform(Axle, rotation)) };
}
