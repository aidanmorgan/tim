using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Elements.Receiver;

/// <summary>The Receiver (CAT-004): a static open box of five walls. Its capture settings and its guiding force region are typed
/// parameters with the runtime's defaults and admitted ranges. Both act on bodies of the <c>capture-payload</c> target class.</summary>
public sealed class ReceiverElementDeclaration : IResidenceSensorElement, IPlanarGuideElement, ISceneGeometryElement
{
    private static readonly TargetSelector CapturePayloads = TargetSelector.OfClasses(new TargetClassId("capture-payload"));

    public IReadOnlyList<ResidenceSensorDescriptor> ResidenceSensors =>
    [
        new(new(1), new(0), new(-.66f, -.4f, -.66f), new(.66f, .45f, .66f),
            MechanicalValue.FromParameter("capture_speed_limit"),
            MechanicalValue.FromParameter("capture_dwell"),
            MechanicalValue.FromParameter("capture_margin"), "capture_participation",
            ResidenceOccupancy.CentreInVolume,
            Target: CapturePayloads)
    ];

    public IReadOnlyList<PlanarGuideDescriptor> PlanarGuides =>
    [
        new(new(1), new(0), new(-1.1f, .5f, -1.1f), new(1.1f, 1.5f, 1.1f), .5f,
            MechanicalValue.FromParameter("force_support_margin"),
            MechanicalValue.FromParameter("force_maximum_acceleration"),
            Target: CapturePayloads)
    ];

    public ElementPresentation Presentation => new(.85f, PresentationAxes.None,
        [
            new("Visual/Visual_Halo", PresentationProperty.UniformScale, PresentationDriver.Event, PresentationValueMapping.Identity, 1.02f, 1.02f, PresentationCurve.SmoothStep, .5f, PresentationOverlap.HoldFirst, 0f, Event: SimulationEventKind.Captured),
            new("Visual/Visual_Halo", PresentationProperty.AlbedoRed, PresentationDriver.Event, PresentationValueMapping.Identity, 85f / 255f, 1f, PresentationCurve.SmoothStep, .5f, PresentationOverlap.HoldFirst, 0f, Event: SimulationEventKind.Captured),
            new("Visual/Visual_Halo", PresentationProperty.AlbedoGreen, PresentationDriver.Event, PresentationValueMapping.Identity, 101f / 255f, 1f, PresentationCurve.SmoothStep, .5f, PresentationOverlap.HoldFirst, 0f, Event: SimulationEventKind.Captured),
            new("Visual/Visual_Halo", PresentationProperty.AlbedoBlue, PresentationDriver.Event, PresentationValueMapping.Identity, 115f / 255f, 1f, PresentationCurve.SmoothStep, .5f, PresentationOverlap.HoldFirst, 0f, Event: SimulationEventKind.Captured)
        ], [], [], []);

    public ElementMetadata Metadata => new(
        Id: "basket",
        Category: ElementCategory.Goals,
        DisplayName: "Basket",
        Description: "Catches a ball that comes in slowly enough, and holds it. Its rim turns white when the ball is caught.",
        Color: new(0.29f, 0.67f, 0.58f, 1f),
        PaletteOrder: 2,
        IconPath: "res://elements/Receiver/icon.svg",
        ScenePath: "res://elements/Receiver/basket.tscn",
        Parameters:
        [
            new("capture_margin", "Catch reach", ParameterUnit.Metre, ParameterKind.Real, Minimum: CaptureAdmission.MarginFloor, Maximum: 1f, Default: 0.02f,
                Options: []),
            new("capture_speed_limit", "Fastest catch", ParameterUnit.MetrePerSecond, ParameterKind.Real, Minimum: CaptureAdmission.SpeedLimitFloor, Maximum: 64f,
                Default: 1.5f, Options: []),
            new("capture_dwell", "Time to catch", ParameterUnit.Second, ParameterKind.Real, Minimum: 1f / 1024f, Maximum: 30f, Default: 0.35f, Options: []),
            new("capture_participation", "Catching", ParameterUnit.None, ParameterKind.Choice, Minimum: 0f, Maximum: 1f, Default: 1f, Options: ["Disabled", "Enabled"]),
            new("force_support_margin", "Pull reach", ParameterUnit.Metre, ParameterKind.Real, Minimum: 0f, Maximum: 1f, Default: 0f, Options: []),
            new("force_maximum_acceleration", "Strongest pull", ParameterUnit.MetrePerSecondSquared, ParameterKind.Real, Minimum: 0f, Maximum: 12f, Default: 0f, Options: [])
        ]);

    public ElementFootprint Footprint => new(Bodies: 1, MovingBodies: 0, PrismaticConstraints: 0, RevoluteConstraints: 0);

    public IReadOnlyList<PortDescriptor> Ports => [];

    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0.12f, 0.3f, 0f, 0.1f))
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
