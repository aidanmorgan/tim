using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Elements.DockingFerry;

/// <summary>EL-062: a deck that a supplied slider takes along two rails from one dock to the other. Its floor slopes back toward a lip, which keeps a
/// ball aboard while the deck stands or sets off; when the deck stops, the ball rolls on over the open front. Nothing holds the load.</summary>
public sealed class DockingFerryElementDeclaration : ISliderElement, ISupplyElement, ISignalElement, ISceneGeometryElement, IParameterizedGeometryElement
{
    private static readonly PortId PowerIn = new("PowerIn"), ForwardIn = new("ForwardIn"), ReturnIn = new("ReturnIn"),
        NearDockOut = new("NearDockOut"), FarDockOut = new("FarDockOut");
    private static readonly CoordinateReference Way = new(CoordinateKind.Prismatic, 0);
    private static readonly Quaternion Along = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);

    /// <summary>What the motor pushes with: enough for a Bowling ball, and too little to throw a light ball back over the lip at the start.</summary>
    private const float Push = 25f;

    public ElementMetadata Metadata => new(Id: "docking_ferry", ElementCategory.Power, "Docking ferry",
        "Its deck carries balls along two rails to the far dock. It needs power at Power in; then power at Forward sends the deck out and power at Return brings it back. " +
        "With both or neither, it stays where it is. Balls roll in slowly over the high dock, so set it a little lower than what feeds it, and roll out when the deck stops at the low one, 1.5 to 6 m away. It travels at 2.5 to 4 m/s. The deck takes one ball up to 70 cm across, or two small ones." +
        " A ball that arrives while the deck is away falls between the rails and can stop it on its way back.",
        new(.87f, .44f, .345f, 1f), 313, "res://elements/DockingFerry/icon.svg", ScenePath: "res://elements/DockingFerry/docking_ferry.tscn",
        [new("travel", "Distance", ParameterUnit.Metre, ParameterKind.Real, 1.5f, 6f, 1.6f, []),
         new("speed", "Speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, 2.5f, 4f, 3f, [])]);
    public ElementFootprint Footprint => new(2, 1, 1, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical | SimulationDomain.Signal;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events =>
        [new(SimulationEventKind.LevelChanged, new("near")), new(SimulationEventKind.LevelChanged, new("far"))];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Deck", new(0f, .4f, 0f, .1f))];

    /// <summary>The rails (colliders 1 and 2) reach from the near dock to the far one (3), whose top is 13 mm under the floor's front edge.</summary>
    public IReadOnlyList<ColliderParameterBinding> ColliderBindings =>
    [
        new(1, GeometryComponent.HalfExtentX, "travel", .5f, .815f), new(1, GeometryComponent.OffsetX, "travel", .5f, -.785f),
        new(2, GeometryComponent.HalfExtentX, "travel", .5f, .815f), new(2, GeometryComponent.OffsetX, "travel", .5f, -.785f),
        new(3, GeometryComponent.OffsetX, "travel", 1f, -.12f)
    ];

    /// <summary>The deck weighs 1.5 kg, spread evenly over its floor, its two sides and its lip.</summary>
    public IReadOnlyList<PrismaticSliderDescriptor> Sliders =>
    [
        new(new(new(-.8f, .21f, 0), Along), new(Vector3.Zero, Along),
            MechanicalValue.Fixed(0f), MechanicalValue.FromParameter("travel"), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), false,
            new(MassFrameDeclaration.Constant(1.5f, new(-.05814f, .02337f, 0), new(.15669f, .29641f, .15066f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 3.900f * MathF.PI / 180f), 0f, new(0, -9.81f, 0))),
            new(MechanicalValue.FromParameter("travel"), MechanicalValue.FromParameter("speed"), MechanicalValue.Fixed(6f), MechanicalValue.Fixed(Push),
                MechanicalValue.Multiply(MechanicalOperand.Fixed(Push, ParameterUnit.Newton), MechanicalOperand.FromParameter("speed", ParameterUnit.MetrePerSecond)),
                PrismaticTargetSelection.Directional, PrismaticInactiveResponse.SelfLock, new("forward"), new("back")))
    ];

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new(-.7f, 0, .46f), Vector3.UnitZ),
        new(ForwardIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Forward"), null, new(-.35f, 0, .46f), Vector3.UnitZ),
        new(ReturnIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Return"), null, new(-1.05f, 0, .46f), Vector3.UnitZ),
        new(NearDockOut, SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Power when back"), null, new(-1.49f, 0, .5f), Vector3.UnitZ),
        new(FarDockOut, SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Power when out"), null, new(0, 0, .46f), Vector3.UnitZ)
    ];

    /// <summary>Each dock's contact is closed while the deck stands at that dock.</summary>
    public IReadOnlyList<SignalNodeDescriptor> SignalNodes => [AtDock(new("near"), CoordinateMeasure.FromLower), AtDock(new("far"), CoordinateMeasure.FromUpper)];
    public IReadOnlyList<SignalEdge> SignalEdges => [];
    public IReadOnlyList<SignalPortBinding> SignalPorts => [];
    private static SignalThresholdDescriptor AtDock(SignalNodeId id, CoordinateMeasure measure) =>
        new(id, new CoordinateObservation(Way, measure), ThresholdSense.AtOrBelow, MechanicalValue.Fixed(PhysicalTolerance.ActuatorStopSlopMetres), ThresholdLevel.OfOn(1f));

    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyJunctionDescriptor(new("power")), new SupplyConsumerDescriptor(new("motor"), [new SupplyDriveTarget(Way)]),
         new SupplyConsumerDescriptor(new("forward"), []), new SupplyConsumerDescriptor(new("back"), []),
         new SupplyContactDescriptor(new("near"), new SignalStateContactControl(new("near"), SignalContactState.Asserted)),
         new SupplyContactDescriptor(new("far"), new SignalStateContactControl(new("far"), SignalContactState.Asserted))],
        [new(new(new("power"), SupplyTerminal.Output), new(new("motor"), SupplyTerminal.PowerIn)),
         new(new(new("power"), SupplyTerminal.Output), new(new("near"), SupplyTerminal.PowerIn)),
         new(new(new("power"), SupplyTerminal.Output), new(new("far"), SupplyTerminal.PowerIn))],
        [new(PowerIn, new(new("power"), SupplyTerminal.PowerIn)), new(ForwardIn, new(new("forward"), SupplyTerminal.PowerIn)), new(ReturnIn, new(new("back"), SupplyTerminal.PowerIn)),
         new(NearDockOut, new(new("near"), SupplyTerminal.Output)), new(FarDockOut, new(new("far"), SupplyTerminal.Output))]);

    /// <summary>The lamp is slate while the deck stands, cyan while it moves and ochre when something stops it.</summary>
    public ElementPresentation Presentation => new(1.2f, PresentationAxes.None,
        [Lamp(PresentationProperty.AlbedoRed, .333f, .4f, 232f / 255f), Lamp(PresentationProperty.AlbedoGreen, .396f, .72f, 183f / 255f), Lamp(PresentationProperty.AlbedoBlue, .451f, .79f, 100f / 255f)],
        [new("Visual/Deck", new(1), Vector3.Zero)], [],
        [new("Visual/RailFront", PresentationProperty.ScaleX, "travel", 1f, 1.63f), new("Visual/RailFront", PresentationProperty.LocalX, "travel", .5f, -.785f),
         new("Visual/RailBack", PresentationProperty.ScaleX, "travel", 1f, 1.63f), new("Visual/RailBack", PresentationProperty.LocalX, "travel", .5f, -.785f),
         new("Visual/FarDock", PresentationProperty.LocalX, "travel", 1f, -.12f)]);
    private static PresentationBinding Lamp(PresentationProperty property, float held, float moving, float blocked) =>
        new("Visual/Indicator", property, PresentationDriver.CommittedPrismaticPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f,
            PresentationOverlap.Replace, 0f, Actuator: Way, PrismaticValues: new(held, moving, moving, blocked, blocked, held));
}
