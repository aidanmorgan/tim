using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Elements.Ball;

public sealed class BallElementDeclaration : ITargetClassElement, ISceneGeometryElement, IAmbientLoadElement, IAirflowReceiverElement
{
    public ElementPresentation Presentation => new(.46f, PresentationAxes.None,
        [], [], [], []);

    public ElementMetadata Metadata => new(
        Id: "ball",
        Category: ElementCategory.Motion,
        DisplayName: "Basketball",
        Description: "A lively ball of medium weight. It rolls, falls, bounces and pushes what it hits.",
        Color: new(0.96f, 0.49f, 0.22f, 1f),
        PaletteOrder: 1,
        IconPath: "res://elements/Ball/icon.svg",
        ScenePath: "res://elements/Ball/ball.tscn",
        Parameters: []);

    public ElementFootprint Footprint => new(Bodies: 1, MovingBodies: 1, PrismaticConstraints: 0, RevoluteConstraints: 0);

    public IReadOnlyList<PortDescriptor> Ports => [];

    /// <summary>The Basketball: a 0.34 m sphere with the catalogue ball material.</summary>
    public IReadOnlyList<AirflowReceiverDescriptor> AirflowReceivers =>
        [new(new(1), new(new(0), new(0)), AirflowSampling.ColliderNormalized,
            [new(new(0, .5f, 0), .25f), new(new(0, -.5f, 0), .25f),
             new(new(0, 0, .5f), .25f), new(new(0, 0, -.5f), .25f)])];

    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0.55f, 0.3f, 0.035f, 0.1f))
    ];

    /// <summary>A ball owns no event row: the impacts it takes are its strikers' records (Story 9A.22).</summary>
    public IReadOnlyList<EventDescriptor> Events => [];

    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;

    public KinematicMode KinematicMode => KinematicMode.Dynamic;

    /// <summary>A Receiver catches it: it carries the capture-payload class its sensor and guide select.</summary>
    public IReadOnlyList<TargetClassId> TargetClasses => [new("capture-payload")];

    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(
        mass: 1f,
        centreOfMass: Vector3.Zero,
        principalMoments: new Vector3(0.04624f, 0.04624f, 0.04624f),
        principalFrame: Quaternion.Identity,
        linearDrag: 0f,
        gravity: new Vector3(0, -9.81f, 0));

    public IReadOnlyList<AmbientLoadDescriptor> AmbientLoads =>
        [new(new(0), WorldAccelerationDeclaration.Constant(Vector3.Zero), MassScalar.Constant(.04f), null)];

    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
}
