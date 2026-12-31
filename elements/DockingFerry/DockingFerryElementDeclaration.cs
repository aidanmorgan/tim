using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Elements.DockingFerry;

/// <summary>EL-062: a deck that a supplied slider takes between two rails from one dock to the other. Its floor slopes down to a gate that is hinged
/// to the deck. The gate's two arms lie on the rails and so hold it up. At the far dock the rails end, the gate folds down onto the dock, and the ball
/// rolls out over it. On the way back the rails lift the gate again. Nothing holds the load.</summary>
public sealed class DockingFerryElementDeclaration : ISliderElement, IHingeElement, ISupplyElement, ISignalElement, ISceneGeometryElement, IParameterizedGeometryElement
{
    private static readonly PortId PowerIn = new("PowerIn"), ForwardIn = new("ForwardIn"), ReturnIn = new("ReturnIn"),
        NearDockOut = new("NearDockOut"), FarDockOut = new("FarDockOut");
    private static readonly CoordinateReference Way = new(CoordinateKind.Prismatic, 0);
    private static readonly Quaternion Along = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);

    /// <summary>What the motor pushes with (N): twice the 200 N with which the rails, 10 cm below the gate's hinge, lift a Cannonball that lies on the
    /// tip of the lowered gate, 26 cm from the hinge.</summary>
    private const float Push = 400f;

    /// <summary>How fast the deck gathers speed and brakes (m/s²): less than the 1.35 m/s² with which the floor's slope of 8 degrees holds a ball at
    /// the gate, so that a ball does not roll about on the way.</summary>
    private const float Gentle = 1.2f;

    public ElementMetadata Metadata => new(Id: "docking_ferry", ElementCategory.Power, "Docking ferry",
        "It needs power at Power in; then Forward sends the deck out and Return brings it back. Its gate folds down at the far dock. " +
        "Turned back halfway or later, it may still unload there first. " +
        "Set the high dock a little lower than what feeds it. It takes one ball up to 70 cm across, or two small ones. Keep balls off the rails.",
        new(.87f, .44f, .345f, 1f), 313, "res://elements/DockingFerry/icon.svg", ScenePath: "res://elements/DockingFerry/docking_ferry.tscn",
        [new("travel", "Distance", ParameterUnit.Metre, ParameterKind.Real, 1.5f, 6f, 1.6f, []),
         new("speed", "Speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, .5f, 3f, 1.5f, [])]);
    public ElementFootprint Footprint => new(3, 2, 1, 1);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical | SimulationDomain.Signal;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events =>
        [new(SimulationEventKind.LevelChanged, new("near")), new(SimulationEventKind.LevelChanged, new("far"))];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
        [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Deck", new(0f, .4f, 0f, .1f)), new("Visual/Gate", new(0f, .1f, 0f, .1f))];

    /// <summary>The rails (colliders 1 and 2) end 108 mm before the hinge of the gate at the far dock, so that its arms can swing down past them. The far
    /// dock (3), whose top is 5 mm under the lowered gate, and its foot plate (4) follow the distance.</summary>
    public IReadOnlyList<ColliderParameterBinding> ColliderBindings =>
    [
        new(1, GeometryComponent.HalfExtentX, "travel", .5f, .485f), new(1, GeometryComponent.OffsetX, "travel", .5f, -.865f),
        new(2, GeometryComponent.HalfExtentX, "travel", .5f, .485f), new(2, GeometryComponent.OffsetX, "travel", .5f, -.865f),
        new(3, GeometryComponent.OffsetX, "travel", 1f, -.11f), new(4, GeometryComponent.OffsetX, "travel", 1f, -.21f)
    ];

    /// <summary>The deck weighs 1.5 kg, spread evenly over its floor, its two sides and its lip.</summary>
    public IReadOnlyList<PrismaticSliderDescriptor> Sliders =>
    [
        new(new(new(-.8f, .21f, 0), Along), new(Vector3.Zero, Along),
            MechanicalValue.Fixed(0f), MechanicalValue.FromParameter("travel"), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), false,
            new(MassFrameDeclaration.Constant(1.5f, new(-.04527f, .03539f, 0), new(.29518f, .15644f, .14856f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 78.483f * MathF.PI / 180f), 0f, new(0, -9.81f, 0))),
            new(MechanicalValue.FromParameter("travel"), MechanicalValue.FromParameter("speed"), MechanicalValue.Fixed(Gentle), MechanicalValue.Fixed(Push),
                MechanicalValue.Multiply(MechanicalOperand.Fixed(Push, ParameterUnit.Newton), MechanicalOperand.FromParameter("speed", ParameterUnit.MetrePerSecond)),
                PrismaticTargetSelection.Directional, PrismaticInactiveResponse.SelfLock, new("forward"), new("back")))
    ];

    /// <summary>The gate and its two arms: 0.35 kg on the deck's front edge. It stands upright at zero and folds down by a quarter turn. Its weight lies
    /// ahead of its hinge, so it falls as soon as the rails end. What stands in its way tips it back by 5 degrees until it leans on the deck's two
    /// sides; so the deck feels it and the lamp turns ochre. A load on the lowered gate presses on the gate alone; the lamp does not show that.</summary>
    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
    [
        new(new(1), new(new(.528f, -.035f, 0), Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity), -MathF.PI / 2f, .1f, RevoluteTravel.Limited,
            Stiffness: MechanicalValue.Fixed(0f), Damping: MechanicalValue.Fixed(0f), FrictionTorque: MechanicalValue.Fixed(0f),
            InitialAngle: MechanicalValue.Fixed(0f), BodiesCollide: true,
            new(MassFrameDeclaration.Constant(.35f, new(.03265f, .08765f, 0), new(.06183f, .05836f, .00421f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 14.69f * MathF.PI / 180f), 0f, new(0, -9.81f, 0))),
            Drive: null)
    ];

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new(-.7f, 0, .6f), Vector3.UnitZ),
        new(ForwardIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Forward"), null, new(-.35f, 0, .6f), Vector3.UnitZ),
        new(ReturnIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Return"), null, new(-1.05f, 0, .6f), Vector3.UnitZ),
        new(NearDockOut, SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Power when back"), null, new(-1.49f, 0, .6f), Vector3.UnitZ),
        new(FarDockOut, SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Power when out"), null, new(0, 0, .6f), Vector3.UnitZ)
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

    /// <summary>The lamp is slate while the deck stands, cyan while it is sent and ochre when something that presses on the deck itself stops it.</summary>
    public ElementPresentation Presentation => new(1.2f, PresentationAxes.None,
        [Lamp(PresentationProperty.AlbedoRed, .333f, .4f, 232f / 255f), Lamp(PresentationProperty.AlbedoGreen, .396f, .72f, 183f / 255f), Lamp(PresentationProperty.AlbedoBlue, .451f, .79f, 100f / 255f)],
        [new("Visual/Deck", new(1), Vector3.Zero), new("Visual/Gate", new(2), Vector3.Zero)], [],
        [new("Visual/RailFront", PresentationProperty.ScaleX, "travel", 1f, .97f), new("Visual/RailFront", PresentationProperty.LocalX, "travel", .5f, -.865f),
         new("Visual/RailBack", PresentationProperty.ScaleX, "travel", 1f, .97f), new("Visual/RailBack", PresentationProperty.LocalX, "travel", .5f, -.865f),
         new("Visual/FarDock", PresentationProperty.LocalX, "travel", 1f, -.11f), new("Visual/FarFoot", PresentationProperty.LocalX, "travel", 1f, -.21f)]);
    private static PresentationBinding Lamp(PresentationProperty property, float held, float moving, float blocked) =>
        new("Visual/Indicator", property, PresentationDriver.CommittedPrismaticPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f,
            PresentationOverlap.Replace, 0f, Actuator: Way, PrismaticValues: new(held, moving, moving, blocked, blocked, held));
}
