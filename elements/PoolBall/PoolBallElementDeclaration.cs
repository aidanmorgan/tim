using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Elements.PoolBall;

/// <summary>The Pool ball (EL-098): a 0.20 m, 0.4 kg polished resin ball. It is the smallest and liveliest ball, passes on most of its speed
/// in a head-on hit and rolls the furthest. It is an 8-ball: its two number discs are printed flush, with no collider.</summary>
public sealed class PoolBallElementDeclaration : ITargetClassElement, ISceneGeometryElement, IAmbientLoadElement, IAirflowReceiverElement
{
    public ElementPresentation Presentation => new(.3f, PresentationAxes.None,
        [], [], [], []);

    public ElementMetadata Metadata => new(
        Id: "pool_ball",
        Category: ElementCategory.Motion,
        DisplayName: "Pool ball",
        Description: "A small, hard, lively ball. It passes on nearly all its speed and rolls a long way.",
        Color: new(0.1608f, 0.2235f, 0.3294f, 1f),
        PaletteOrder: 103,
        IconPath: "res://elements/PoolBall/icon.svg",
        ScenePath: "res://elements/PoolBall/pool_ball.tscn",
        Parameters: []);

    public ElementFootprint Footprint => new(Bodies: 1, MovingBodies: 1, PrismaticConstraints: 0, RevoluteConstraints: 0);

    public IReadOnlyList<PortDescriptor> Ports => [];

    public IReadOnlyList<AirflowReceiverDescriptor> AirflowReceivers =>
        [new(new(1), new(new(0), new(0)), AirflowSampling.ColliderNormalized,
            [new(new(0, .5f, 0), .25f), new(new(0, -.5f, 0), .25f),
             new(new(0, 0, .5f), .25f), new(new(0, 0, -.5f), .25f)])];

    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0.9f, 0.2f, 0.01f, 0.1f))
    ];

    public IReadOnlyList<EventDescriptor> Events => [];

    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;

    public KinematicMode KinematicMode => KinematicMode.Dynamic;

    public IReadOnlyList<TargetClassId> TargetClasses => [new("capture-payload")];

    /// <summary>A solid sphere's inertia, 2/5 m r².</summary>
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(
        mass: 0.4f,
        centreOfMass: Vector3.Zero,
        principalMoments: new Vector3(0.0064f, 0.0064f, 0.0064f),
        principalFrame: Quaternion.Identity,
        linearDrag: 0f,
        gravity: new Vector3(0, -9.81f, 0));

    public IReadOnlyList<AmbientLoadDescriptor> AmbientLoads =>
        [new(new(0), WorldAccelerationDeclaration.Constant(Vector3.Zero), MassScalar.Constant(.04f), null)];

    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
}
