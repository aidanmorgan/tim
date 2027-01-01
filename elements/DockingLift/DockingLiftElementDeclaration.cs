using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Elements.DockingLift;

/// <summary>EL-220: a tray that a supplied slider takes up and down a frame. Its floor slopes toward a fixed plate, which keeps a ball on the tray
/// until the tray stands at the top, where the plate ends and the ball rolls out over it. Nothing holds the load: it is carried by contact alone.</summary>
public sealed class DockingLiftElementDeclaration : ISliderElement, ISupplyElement, ISignalElement, ISceneGeometryElement, IParameterizedGeometryElement
{
    private static readonly PortId PowerIn = new("PowerIn"), UpIn = new("UpIn"), DownIn = new("DownIn"),
        LowerDockOut = new("LowerDockOut"), UpperDockOut = new("UpperDockOut");
    private static readonly CoordinateReference Rise = new(CoordinateKind.Prismatic, 0);

    /// <summary>The greatest speed is what one Battery's 120 W allow with the heaviest load: 100 N at 1.2 m/s, against the 88 N of tray and two Bowling balls.</summary>
    public ElementMetadata Metadata => new(Id: "docking_lift", ElementCategory.Motion, "Docking lift",
        "It needs power at Power in; then Up raises the tray and Down lowers it. Balls roll on while it is down and off over the plate at the top. " +
        "It takes one ball up to 70 cm across, or two small ones. Keep balls out from under the tray. " +
        "Give a heavy load a Battery of its own.",
        new(.4f, .72f, .79f, 1f), 138, "res://elements/DockingLift/icon.svg", ScenePath: "res://elements/DockingLift/docking_lift.tscn",
        [new("travel", "Height", ParameterUnit.Metre, ParameterKind.Real, .5f, 6f, 2f, []),
         new("speed", "Speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, .25f, 1.2f, 1f, []),
         new("force", "Force", ParameterUnit.Newton, ParameterKind.Real, 20f, 200f, 120f, [])]);
    public ElementFootprint Footprint => new(2, 1, 1, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical | SimulationDomain.Signal;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events =>
        [new(SimulationEventKind.LevelChanged, new("down")), new(SimulationEventKind.LevelChanged, new("up"))];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Tray", new(0f, .4f, 0f, .1f))];

    /// <summary>The base (collider 0) ends with the tray on the open side, so that a second lift or a shelf can stand right against it. The plate (collider 1) ends 15 mm under the floor's edge when the tray is at the top. The two posts (2 and 3) and the crossbar (4) stand
    /// 0.83 m above it, room for the largest ball.</summary>
    public IReadOnlyList<GeometryParameterBinding> GeometryBindings =>
    [
        new(GeometryTarget.ForCollider(1), GeometryComponent.HalfExtentY, new("travel"), .5f, .03625f),
        new(GeometryTarget.ForCollider(1), GeometryComponent.OffsetY, new("travel"), .5f, .13625f),
        new(GeometryTarget.ForCollider(2), GeometryComponent.HalfExtentY, new("travel"), .5f, .45f),
        new(GeometryTarget.ForCollider(2), GeometryComponent.OffsetY, new("travel"), .5f, .55f),
        new(GeometryTarget.ForCollider(3), GeometryComponent.HalfExtentY, new("travel"), .5f, .45f),
        new(GeometryTarget.ForCollider(3), GeometryComponent.OffsetY, new("travel"), .5f, .55f),
        new(GeometryTarget.ForCollider(4), GeometryComponent.OffsetY, new("travel"), 1f, 1.05f)
    ];

    /// <summary>The tray weighs 1 kg, spread evenly over its floor, its two sides and the two sleeves on the posts. The sleeves end level
    /// with the plate, so that a tray passes what stands right behind it.</summary>
    public IReadOnlyList<PrismaticSliderDescriptor> Sliders =>
    [
        new(new(new(0, .2f, 0), Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity),
            MechanicalValue.Fixed(0f), MechanicalValue.FromParameter("travel"), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), false,
            new(MassFrameDeclaration.Constant(1f, new(.03754f, .01416f, 0), new(.12128f, .25659f, .13944f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -4.341f * MathF.PI / 180f), 0f, new(0, -9.81f, 0))),
            new(MechanicalValue.FromParameter("travel"), MechanicalValue.FromParameter("speed"), MechanicalValue.Fixed(4f), MechanicalValue.FromParameter("force"),
                MechanicalValue.Multiply(MechanicalOperand.FromParameter("force", ParameterUnit.Newton), MechanicalOperand.FromParameter("speed", ParameterUnit.MetrePerSecond)),
                PrismaticTargetSelection.Directional, PrismaticInactiveResponse.SelfLock, new("raise"), new("lower")))
    ];

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new(0, 0, .65f), Vector3.UnitZ),
        new(UpIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Up"), null, new(.32f, 0, .65f), Vector3.UnitZ),
        new(DownIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Down"), null, new(-.32f, 0, .65f), Vector3.UnitZ),
        new(LowerDockOut, SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Power when down"), null, new(-.52f, 0, .65f), Vector3.UnitZ),
        new(UpperDockOut, SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Power when up"), null, new(.7f, 0, .65f), Vector3.UnitZ)
    ];

    /// <summary>Each dock's contact is closed while the tray stands at that dock.</summary>
    public IReadOnlyList<SignalNodeDescriptor> SignalNodes => [AtDock(new("down"), CoordinateMeasure.FromLower), AtDock(new("up"), CoordinateMeasure.FromUpper)];
    public IReadOnlyList<SignalEdge> SignalEdges => [];
    public IReadOnlyList<SignalPortBinding> SignalPorts => [];
    private static SignalThresholdDescriptor AtDock(SignalNodeId id, CoordinateMeasure measure) =>
        new(id, new CoordinateObservation(Rise, measure), ThresholdSense.AtOrBelow, MechanicalValue.Fixed(PhysicalTolerance.ActuatorStopSlopMetres), ThresholdLevel.OfOn(1f));

    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyJunctionDescriptor(new("power")), new SupplyConsumerDescriptor(new("motor"), [new SupplyDriveTarget(Rise)]),
         new SupplyConsumerDescriptor(new("raise"), []), new SupplyConsumerDescriptor(new("lower"), []),
         new SupplyContactDescriptor(new("down"), new SignalStateContactControl(new("down"), SignalContactState.Asserted)),
         new SupplyContactDescriptor(new("up"), new SignalStateContactControl(new("up"), SignalContactState.Asserted))],
        [new(new(new("power"), SupplyTerminal.Output), new(new("motor"), SupplyTerminal.PowerIn)),
         new(new(new("power"), SupplyTerminal.Output), new(new("down"), SupplyTerminal.PowerIn)),
         new(new(new("power"), SupplyTerminal.Output), new(new("up"), SupplyTerminal.PowerIn))],
        [new(PowerIn, new(new("power"), SupplyTerminal.PowerIn)), new(UpIn, new(new("raise"), SupplyTerminal.PowerIn)), new(DownIn, new(new("lower"), SupplyTerminal.PowerIn)),
         new(LowerDockOut, new(new("down"), SupplyTerminal.Output)), new(UpperDockOut, new(new("up"), SupplyTerminal.Output))]);

    /// <summary>The lamp is slate while the tray stands, cyan while it moves and ochre when something stops it.</summary>
    public ElementPresentation Presentation => new(1.3f, PresentationAxes.None,
        [Lamp(PresentationProperty.AlbedoRed, .333f, .4f, 232f / 255f), Lamp(PresentationProperty.AlbedoGreen, .396f, .72f, 183f / 255f), Lamp(PresentationProperty.AlbedoBlue, .451f, .79f, 100f / 255f)],
        [new("Visual/Tray", new(1), Vector3.Zero)], [],
        [new("Visual/Plate", PresentationProperty.ScaleY, "travel", 1f, .0725f), new("Visual/Plate", PresentationProperty.LocalY, "travel", .5f, .13625f),
         new("Visual/PostFront", PresentationProperty.ScaleY, "travel", 1f, .9f), new("Visual/PostFront", PresentationProperty.LocalY, "travel", .5f, .55f),
         new("Visual/PostBack", PresentationProperty.ScaleY, "travel", 1f, .9f), new("Visual/PostBack", PresentationProperty.LocalY, "travel", .5f, .55f),
         new("Visual/Crossbar", PresentationProperty.LocalY, "travel", 1f, 1.05f)]);
    private static PresentationBinding Lamp(PresentationProperty property, float held, float moving, float blocked) =>
        new("Visual/Indicator", property, PresentationDriver.CommittedPrismaticPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f,
            PresentationOverlap.Replace, 0f, Actuator: Rise, PrismaticValues: new(held, moving, moving, blocked, blocked, held));
}
