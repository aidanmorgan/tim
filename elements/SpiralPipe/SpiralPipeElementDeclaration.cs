using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.SpiralPipe;

/// <summary>EL-107: a clear tube coiled down two full turns. Its walls are true hollow shapes: four half turns of a torus (centreline 1.1 m, bore
/// 0.65 m), each tilted so that it falls 0.8 m and meets the next one level, with a short stub and a collar at each mouth. Nothing in it times a
/// ball: the ball is late because its way down is long.</summary>
public sealed class SpiralPipeElementDeclaration : IMechanicalElement, ISceneGeometryElement, ISnapSocketElement
{
    private const float JoinRange = .45f, JoinAngle = MathF.PI / 9f;

    public ElementMetadata Metadata => new(Id: "spiral_pipe", ElementCategory.Motion, "Spiral tube",
        "A clear tube that winds down two full turns. A ball rolls in at the top and comes out at the bottom, directly below, much later than if it had dropped. Pipes join both ends. Every ball up to 1.2 m across fits. End a ramp a little above the lower rim: a slow ball cannot climb over it.",
        new(.4f, .72f, .79f, 1f), 118, "res://elements/SpiralPipe/icon.svg", ScenePath: "res://elements/SpiralPipe/spiral_pipe.tscn", []);
    public ElementFootprint Footprint => new(1, 0, 0, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<PortDescriptor> Ports => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(.15f, .3f, 0f, .1f))];
    public ElementPresentation Presentation => new(1.9f,PresentationAxes.None, [], [], [], []);

    /// <summary>Both mouths join a tube mouth within the reach and angle of the straight pipe's.</summary>
    public IReadOnlyList<SnapSocketDescriptor> SnapSockets =>
        [new(new("start"), SnapSocketKind.Joinable, JoinRange, JoinAngle), new(new("end"), SnapSocketKind.Joinable, JoinRange, JoinAngle)];
    public IReadOnlyList<SocketParameterBinding> SocketBindings => [];
}
