using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Elements.Cannonball;

/// <summary>The Cannonball (EL-091): a 0.32 m, 6 kg iron ball, the heaviest ball. It seats in the Toy cannon, and every launcher moves it by
/// the same contact and work rules as a light ball. Its casting seam is printed flush, with no collider.</summary>
public sealed class CannonballElementDeclaration : ITargetClassElement, ISceneGeometryElement, IAmbientLoadElement, IAirflowReceiverElement
{
    public ElementPresentation Presentation => new(.44f, PresentationAxes.None,
        [], [], [], []);

    public ElementMetadata Metadata => new(
        Id: "cannonball",
        Category: ElementCategory.Motion,
        DisplayName: "Cannonball",
        Description: "A heavy iron ball. The same launcher throws it much slower than a light ball.",
        Color: new(0.1451f, 0.2039f, 0.2941f, 1f),
        PaletteOrder: 134,
        IconPath: "res://elements/Cannonball/icon.svg",
        ScenePath: "res://elements/Cannonball/cannonball.tscn",
        Parameters: []);

    public ElementFootprint Footprint => new(Bodies: 1, MovingBodies: 1, PrismaticConstraints: 0, RevoluteConstraints: 0);

    public IReadOnlyList<PortDescriptor> Ports => [];

    public IReadOnlyList<AirflowReceiverDescriptor> AirflowReceivers =>
        [new(new(1), new(new(0), new(0)), AirflowSampling.ColliderNormalized,
            [new(new(0, .5f, 0), .25f), new(new(0, -.5f, 0), .25f),
             new(new(0, 0, .5f), .25f), new(new(0, 0, -.5f), .25f)])];

    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0.08f, 0.3f, 0.02f, 0.1f))
    ];

    public IReadOnlyList<EventDescriptor> Events => [];

    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;

    public KinematicMode KinematicMode => KinematicMode.Dynamic;

    public IReadOnlyList<TargetClassId> TargetClasses => [new("capture-payload")];

    /// <summary>A solid sphere's inertia, 2/5 m r².</summary>
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(
        mass: 6f,
        centreOfMass: Vector3.Zero,
        principalMoments: new Vector3(0.24576f, 0.24576f, 0.24576f),
        principalFrame: Quaternion.Identity,
        linearDrag: 0f,
        gravity: new Vector3(0, -9.81f, 0));

    public IReadOnlyList<AmbientLoadDescriptor> AmbientLoads =>
        [new(new(0), WorldAccelerationDeclaration.Constant(Vector3.Zero), MassScalar.Constant(.04f), null)];

    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
}
