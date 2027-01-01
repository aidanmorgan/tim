using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.PipeLarge;

/// <summary>EL-102: a clear pipe 2 m wide inside, for balls that the Clear pipe is too narrow for. It is built as the Clear pipe is, with every
/// radius 1.0 / 0.65 times as large; its mouths join only mouths of the same bore.</summary>
public sealed class PipeLargeElementDeclaration : IMechanicalElement, ISceneGeometryElement, IParameterizedGeometryElement, ISnapSocketElement
{
    private const string Length = "length";
    private const float DefaultLength = 3.6f;
    /// <summary>Each mouth lies this far beyond its collar: the shell reaches it.</summary>
    private const float MouthReach = .14f;
    /// <summary>The drawn shell's length at the default setting: the length plus both mouth reaches.</summary>
    private const float ShellLength = DefaultLength + 2 * MouthReach;
    private const float JoinRange = .45f, JoinAngle = MathF.PI / 9f;

    public ElementMetadata Metadata => new(Id: "pipe_large", ElementCategory.Motion, "Large clear pipe",
        "A hollow pipe for big balls, up to 2 m across. Balls roll through it downhill, so tilt it. It only joins other large pipes.",
        new(.4f, .72f, .79f, 1f), 112, "res://elements/PipeLarge/icon.svg", ScenePath: "res://elements/PipeLarge/pipe_large.tscn",
        [new(Length, "Length", ParameterUnit.Metre, ParameterKind.Real, 2f, 8f, DefaultLength, [])]);
    public ElementFootprint Footprint => new(1, 0, 0, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<PortDescriptor> Ports => [];
    /// <summary>The Clear pipe's material.</summary>
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(.15f, .3f, 0f, .1f))];

    /// <summary>The shell's half-length reaches both mouths; the collars follow the length's ends.</summary>
    public IReadOnlyList<GeometryParameterBinding> GeometryBindings =>
    [
        new(GeometryTarget.ForCollider(0), GeometryComponent.HalfExtentY, new(Length), .5f, MouthReach),
        new(GeometryTarget.ForCollider(1), GeometryComponent.OffsetX, new(Length), -.5f, 0f),
        new(GeometryTarget.ForCollider(2), GeometryComponent.OffsetX, new(Length), .5f, 0f),
        new(GeometryTarget.ForSocket(new("start")), GeometryComponent.OffsetX, new(Length), -.5f, -MouthReach),
        new(GeometryTarget.ForSocket(new("end")), GeometryComponent.OffsetX, new(Length), .5f, MouthReach)
    ];
    public IReadOnlyList<SnapSocketDescriptor> SnapSockets =>
        [new(new("start"), SnapSocketKind.Joinable, JoinRange, JoinAngle), new(new("end"), SnapSocketKind.Joinable, JoinRange, JoinAngle)];

    public ElementPresentation Presentation => new(2.4f, PresentationAxes.X, [], [], [],
        [new("Visual/Shell", PresentationProperty.ScaleY, Length, 1f / ShellLength, 2 * MouthReach / ShellLength),
         new("Visual/CollarStart", PresentationProperty.LocalX, Length, -.5f, 0f), new("Visual/CollarEnd", PresentationProperty.LocalX, Length, .5f, 0f)],
        new(new(DefaultLength, 2.4f, 2.4f), new(.5f, 0, 0), new(MouthReach, 1.2f, 0), [new(Length, PresentationAxes.X)]));
}
