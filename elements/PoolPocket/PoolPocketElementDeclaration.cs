using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Elements.PoolPocket;

/// <summary>The Pool pocket (EL-099): an eight-sided hole in a square block, level with the table around it. The sensed volume lies wholly
/// below the rim, so only a ball that has dropped through the hole and settled in the cup is captured. The origin is the centre of the
/// hole, in the plane of the table.</summary>
public sealed class PoolPocketElementDeclaration : IResidenceSensorElement, ISceneGeometryElement
{
    /// <summary>The volume's top is 0.20 m below the rim with its fixed margin, and the centre of a ball too wide for the hole stays above the rim.</summary>
    public IReadOnlyList<ResidenceSensorDescriptor> ResidenceSensors =>
    [
        new(new(1), new(0), new(-.23f, -.6f, -.23f), new(.23f, -.215625f, .23f),
            MechanicalValue.FromParameter("capture_speed_limit"),
            MechanicalValue.FromParameter("capture_dwell"),
            MechanicalValue.Fixed(CaptureAdmission.MarginFloor), "capture_participation",
            ResidenceOccupancy.CentreInVolume,
            Target: TargetSelector.OfClasses(new TargetClassId("capture-payload")))
    ];

    /// <summary>The rim is slate and turns gold when a ball is pocketed: the ball itself is then out of sight in the cup. It stays gold
    /// until Reset. A pale rim is already white in the workshop's light.</summary>
    public ElementPresentation Presentation => new(.6f, PresentationAxes.None,
        [
            new("Visual/Rim", PresentationProperty.AlbedoRed, PresentationDriver.Event, PresentationValueMapping.Identity, 85f / 255f, 247f / 255f, PresentationCurve.SmoothStep, .5f, PresentationOverlap.HoldFirst, 0f, Event: SimulationEventKind.Captured),
            new("Visual/Rim", PresentationProperty.AlbedoGreen, PresentationDriver.Event, PresentationValueMapping.Identity, 101f / 255f, 203f / 255f, PresentationCurve.SmoothStep, .5f, PresentationOverlap.HoldFirst, 0f, Event: SimulationEventKind.Captured),
            new("Visual/Rim", PresentationProperty.AlbedoBlue, PresentationDriver.Event, PresentationValueMapping.Identity, 115f / 255f, 82f / 255f, PresentationCurve.SmoothStep, .5f, PresentationOverlap.HoldFirst, 0f, Event: SimulationEventKind.Captured)
        ], [], [], []);

    public ElementMetadata Metadata => new(
        Id: "pool_pocket",
        Category: ElementCategory.Goals,
        DisplayName: "Pool pocket",
        Description: "A hole with a cup under it. A ball is pocketed only when it has dropped in and settled.",
        Color: new(0.29f, 0.67f, 0.58f, 1f),
        PaletteOrder: 201,
        IconPath: "res://elements/PoolPocket/icon.svg",
        ScenePath: "res://elements/PoolPocket/pool_pocket.tscn",
        Parameters:
        [
            new("capture_speed_limit", "Fastest catch", ParameterUnit.MetrePerSecond, ParameterKind.Real, Minimum: CaptureAdmission.SpeedLimitFloor, Maximum: 64f,
                Default: 1.5f, Options: []),
            new("capture_dwell", "Time to catch", ParameterUnit.Second, ParameterKind.Real, Minimum: 1f / 1024f, Maximum: 30f, Default: 0.2f, Options: []),
            new("capture_participation", "Catching", ParameterUnit.None, ParameterKind.Choice, Minimum: 0f, Maximum: 1f, Default: 1f, Options: ["Disabled", "Enabled"])
        ]);

    public ElementFootprint Footprint => new(Bodies: 1, MovingBodies: 0, PrismaticConstraints: 0, RevoluteConstraints: 0);

    public IReadOnlyList<PortDescriptor> Ports => [];

    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0.1f, 0.3f, 0f, 0.1f))
    ];

    public IReadOnlyList<EventDescriptor> Events => [new(SimulationEventKind.Captured)];

    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;

    public KinematicMode KinematicMode => KinematicMode.Static;

    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(
        mass: 0f,
        centreOfMass: Vector3.Zero,
        principalMoments: Vector3.Zero,
        principalFrame: Quaternion.Identity,
        linearDrag: 0f,
        gravity: Vector3.Zero);

    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
}
