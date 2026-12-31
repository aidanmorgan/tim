using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Elements.SoccerBall;

/// <summary>The Soccer ball (EL-077): a 0.32 m, 0.45 kg air-filled ball. It bounces higher than the Basketball and weighs less than the
/// Pressure plate's default 0.5 kg. Its navy pentagons are printed flush, with no collider.</summary>
public sealed class SoccerBallElementDeclaration : ITargetClassElement, ISceneGeometryElement, IAmbientLoadElement, IAirflowReceiverElement
{
    public ElementPresentation Presentation => new(.44f, PresentationAxes.None,
        [], [], [], []);

    public ElementMetadata Metadata => new(
        Id: "soccer",
        Category: ElementCategory.Motion,
        DisplayName: "Soccer ball",
        Description: "A light, lively ball. It bounces higher and pushes less than the heavy balls.",
        Color: new(1f, 0.9725f, 0.9137f, 1f),
        PaletteOrder: 102,
        IconPath: "res://elements/SoccerBall/icon.svg",
        ScenePath: "res://elements/SoccerBall/soccer.tscn",
        Parameters: []);

    public ElementFootprint Footprint => new(Bodies: 1, MovingBodies: 1, PrismaticConstraints: 0, RevoluteConstraints: 0);

    public IReadOnlyList<PortDescriptor> Ports => [];

    public IReadOnlyList<AirflowReceiverDescriptor> AirflowReceivers =>
        [new(new(1), new(new(0), new(0)), AirflowSampling.ColliderNormalized,
            [new(new(0, .5f, 0), .25f), new(new(0, -.5f, 0), .25f),
             new(new(0, 0, .5f), .25f), new(new(0, 0, -.5f), .25f)])];

    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0.65f, 0.3f, 0.03f, 0.1f))
    ];

    public IReadOnlyList<EventDescriptor> Events => [];

    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;

    public KinematicMode KinematicMode => KinematicMode.Dynamic;

    public IReadOnlyList<TargetClassId> TargetClasses => [new("capture-payload")];

    /// <summary>A solid sphere's inertia, 2/5 m r².</summary>
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(
        mass: 0.45f,
        centreOfMass: Vector3.Zero,
        principalMoments: new Vector3(0.018432f, 0.018432f, 0.018432f),
        principalFrame: Quaternion.Identity,
        linearDrag: 0f,
        gravity: new Vector3(0, -9.81f, 0));

    public IReadOnlyList<AmbientLoadDescriptor> AmbientLoads =>
        [new(new(0), WorldAccelerationDeclaration.Constant(Vector3.Zero), MassScalar.Constant(.04f), null)];

    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
}
