using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Elements.ReloadShuttle;

/// <summary>EL-217: a sliding pocket that takes one ball from a queue and drops it at an outlet, and waits while that outlet is occupied.</summary>
public sealed class ReloadShuttleElementDeclaration : ISliderElement, ISupplyElement, ISignalElement, ISceneGeometryElement
{
    private static readonly PortId PowerIn = new("PowerIn"), AdvanceIn = new("AdvanceIn"), ReturnedIn = new("ReturnedIn"), HomeOut = new("HomeOut"), DeliveredOut = new("DeliveredOut");
    private static readonly SignalNodeId Arrived = new("arrived"), Left = new("left"), Carrying = new("carrying"), Outlet = new("outlet"),
        AtHome = new("home"), AtOutlet = new("delivered");
    private static readonly LocalSupplyNodeId Power = new("power"), Motor = new("motor"), Positive = new("positive"), Negative = new("negative"),
        Holding = new("holding"), Occupied = new("occupied"), Clear = new("clear"), Go = new("go"), Back = new("back"), Lower = new("lower"), Upper = new("upper");
    private static readonly LocalSupplyInputId On = new("on"), Condition = new("condition"), Advance = new("advance"), Returned = new("returned"), Loaded = new("loaded"), Free = new("free");
    private static readonly CoordinateReference Pocket = new(CoordinateKind.Prismatic, 0);
    private static readonly Quaternion AxialFrame = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);

    public ElementMetadata Metadata => new(Id: "reload_shuttle", ElementCategory.Motion, "Reload shuttle",
        "Moves one waiting ball at a time to its outlet while Power in, Send and Launcher back all have power. It waits while a ball is still at the outlet. It works only upright. Balls from 0.62 m up to 0.78 m across fit, such as a Basketball, a Soccer ball or a Cannonball. Smaller ones, such as a Bowling ball, can jam it.",
        new(.494f, .737f, .831f, 1f), 135, "res://elements/ReloadShuttle/icon.svg", ScenePath: "res://elements/ReloadShuttle/reload_shuttle.tscn",
        [new("speed", "Speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, .5f, 2f, 1f, []),
         new("force", "Force", ParameterUnit.Newton, ParameterKind.Real, 40f, 120f, 60f, []),
         new("minimum_mass", "Lightest ball", ParameterUnit.Kilogram, ParameterKind.Real, .1f, 1f, .1f, [])]);
    public ElementFootprint Footprint => new(2, 1, 1, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical | SimulationDomain.Signal;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];

    /// <summary>The pocket is frictionless, so its shutter does not drag the ball that waits on it. The frame grips a little: enough to roll a
    /// ball down the chute and to bring one that a wall stops to rest on the pad.</summary>
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(0f, .08f, .035f, .1f)), new("Visual/Pocket", new(0f, 0f, 0f, .1f))];

    /// <summary>The pocket: two cross walls, two side rails and the shutter that closes the queue behind it, one uniform solid of 0.8 kg. The
    /// walls stand 0.43 m above the deck: over the middle of the largest ball (0.78 m across), and well under a second ball of the smallest
    /// size (0.62 m) that has sunk into the corner across from the first (0.56 m), so the pocket slides out from under the queue.</summary>
    public IReadOnlyList<PrismaticSliderDescriptor> Sliders =>
    [
        new(new(new(-.3f, 0, 0), AxialFrame), new(Vector3.Zero, AxialFrame),
            MechanicalValue.Fixed(0f), MechanicalValue.Fixed(1.2f), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), false,
            new(MassFrameDeclaration.Constant(.8f, new(-.36f, .276f, 0), new(.104143f, .417774f, .332729f), new(0, 0, -.0574055f, .998351f), 0f, new(0, -9.81f, 0))),
            new(MechanicalValue.Fixed(1.2f), MechanicalValue.FromParameter("speed"), MechanicalValue.Fixed(8f), MechanicalValue.FromParameter("force"),
                MechanicalValue.Multiply(MechanicalOperand.FromParameter("force", ParameterUnit.Newton), MechanicalOperand.FromParameter("speed", ParameterUnit.MetrePerSecond)),
                PrismaticTargetSelection.Directional, PrismaticInactiveResponse.SelfLock, Positive, Negative))
    ];

    /// <summary>The inputs in a row along the deck, the outputs where the pocket is: on the collar and on the outlet's rail. Each stands far enough
    /// from the others for its mark on the opening page to keep its own place.</summary>
    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new(-1.25f, -.06f, .6f), Vector3.UnitZ),
        new(AdvanceIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Send"), null, new(-.22f, -.06f, .6f), Vector3.UnitZ),
        new(ReturnedIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Launcher back"), null, new(.8f, -.06f, .6f), Vector3.UnitZ),
        new(HomeOut, SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Pocket home"), null, new(-.5f, 1.1f, .6f), Vector3.UnitZ),
        new(DeliveredOut, SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Pocket out"), null, new(2.3f, -1f, .55f), Vector3.UnitZ)
    ];

    public IReadOnlyList<EventDescriptor> Events => [new(SimulationEventKind.Passage, Arrived), new(SimulationEventKind.Passage, Left),
        new(SimulationEventKind.MemoryChanged, Carrying), new(SimulationEventKind.LevelChanged, Outlet),
        new(SimulationEventKind.LevelChanged, AtHome), new(SimulationEventKind.LevelChanged, AtOutlet)];

    /// <summary>A ball's centre falling past the pocket's upper part sets the memory, and falling below the deck through the drop hole clears
    /// it. So the pocket sets out only with a ball aboard and goes all the way home without one. The outlet pad weighs what rests on it, and
    /// counts as occupied for 0.6 s after a ball lifts off: a ball a wall sends back up the chute is still at the outlet.</summary>
    public IReadOnlyList<SignalNodeDescriptor> SignalNodes =>
        [new SignalPassageDescriptor(Arrived, new(0), new(-.3f, .5f, 0), AxialFrame, .45f, .02f, MechanicalValue.Fixed(0f)),
         new SignalPassageDescriptor(Left, new(0), new(.9f, -.5f, 0), AxialFrame, .5f, .02f, MechanicalValue.Fixed(0f)),
         new SignalMemoryDescriptor(Carrying),
         new SignalThresholdDescriptor(Outlet, new ContactLoadObservation(new(0), 0, Vector3.UnitY, 1f - 1e-6f, 1e-4f, 1e-6f, [0]),
             ThresholdSense.AtOrAbove, MechanicalValue.FromParameter("minimum_mass"), ThresholdLevel.OfOn(1f), ReleaseHold: MechanicalValue.Fixed(.6f)),
         AtStop(AtHome, CoordinateMeasure.FromLower), AtStop(AtOutlet, CoordinateMeasure.FromUpper)];
    private static SignalThresholdDescriptor AtStop(SignalNodeId id, CoordinateMeasure measure) =>
        new(id, new CoordinateObservation(Pocket, measure), ThresholdSense.AtOrBelow,
            MechanicalValue.Fixed(PhysicalTolerance.ActuatorStopSlopMetres), ThresholdLevel.OfOn(1f));
    public IReadOnlyList<SignalEdge> SignalEdges => [new(new(Arrived, SignalTerminal.Output), new(Carrying, SignalTerminal.Set)), new(new(Left, SignalTerminal.Output), new(Carrying, SignalTerminal.Reset))];
    public IReadOnlyList<SignalPortBinding> SignalPorts => [];

    /// <summary>go = advance and returned and a ball aboard and a clear outlet; back = not go. Exclusive-or with the always-on supply is "not".
    /// Without a supply neither holds and the pocket locks where it is.</summary>
    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyJunctionDescriptor(Power), new SupplyConsumerDescriptor(Motor, [new SupplyDriveTarget(Pocket)]),
         new SupplyConsumerDescriptor(Positive, []), new SupplyConsumerDescriptor(Negative, []),
         new SupplyContactDescriptor(Holding, new SignalStateContactControl(Carrying, SignalContactState.Latched)),
         new SupplyContactDescriptor(Occupied, new SignalStateContactControl(Outlet, SignalContactState.Asserted)),
         new SupplyLogicDescriptor(Clear, LogicGateOperation.Xor, [On, Condition]),
         new SupplyLogicDescriptor(Go, LogicGateOperation.And, [Advance, Returned, Loaded, Free]),
         new SupplyLogicDescriptor(Back, LogicGateOperation.Xor, [On, Condition]),
         new SupplyContactDescriptor(Lower, new SignalStateContactControl(AtHome, SignalContactState.Asserted)),
         new SupplyContactDescriptor(Upper, new SignalStateContactControl(AtOutlet, SignalContactState.Asserted))],
        [.. new[] { Motor, Holding, Occupied, Clear, Go, Back, Lower, Upper }.Select(node => new SupplyConnection(new(Power, SupplyTerminal.Output), new(node, SupplyTerminal.PowerIn))),
         new(new(Power, SupplyTerminal.Output), new(Clear, SupplyTerminal.Input, On)), new(new(Occupied, SupplyTerminal.Output), new(Clear, SupplyTerminal.Input, Condition)),
         new(new(Holding, SupplyTerminal.Output), new(Go, SupplyTerminal.Input, Loaded)), new(new(Clear, SupplyTerminal.Output), new(Go, SupplyTerminal.Input, Free)),
         new(new(Power, SupplyTerminal.Output), new(Back, SupplyTerminal.Input, On)), new(new(Go, SupplyTerminal.Output), new(Back, SupplyTerminal.Input, Condition)),
         new(new(Go, SupplyTerminal.Output), new(Positive, SupplyTerminal.PowerIn)), new(new(Back, SupplyTerminal.Output), new(Negative, SupplyTerminal.PowerIn))],
        [new(PowerIn, new(Power, SupplyTerminal.PowerIn)), new(AdvanceIn, new(Go, SupplyTerminal.Input, Advance)), new(ReturnedIn, new(Go, SupplyTerminal.Input, Returned)),
         new(HomeOut, new(Lower, SupplyTerminal.Output)), new(DeliveredOut, new(Upper, SupplyTerminal.Output))]);

    /// <summary>Three lamps on the deck's front edge: the pocket (slate held, cyan moving, gold blocked), a ball aboard (gold) and a ball at the outlet (coral).</summary>
    public ElementPresentation Presentation => new(1.6f, PresentationAxes.None,
        [Moving(PresentationProperty.AlbedoRed, .333f, .4f, .969f), Moving(PresentationProperty.AlbedoGreen, .396f, .72f, .796f), Moving(PresentationProperty.AlbedoBlue, .451f, .79f, .322f),
         Aboard(PresentationProperty.AlbedoRed, .333f, .969f), Aboard(PresentationProperty.AlbedoGreen, .396f, .796f), Aboard(PresentationProperty.AlbedoBlue, .451f, .322f),
         Waiting(PresentationProperty.AlbedoRed, .333f, .851f), Waiting(PresentationProperty.AlbedoGreen, .396f, .42f), Waiting(PresentationProperty.AlbedoBlue, .451f, .345f)],
        [new("Visual/Pocket", new(1), Vector3.Zero)], [], []);

    private static PresentationBinding Moving(PresentationProperty property, float held, float moving, float blocked) => new("Visual/MovingLamp", property,
        PresentationDriver.CommittedPrismaticPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f,
        Actuator: Pocket, PrismaticValues: new(held, moving, moving, blocked, blocked, held));
    private static PresentationBinding Aboard(PresentationProperty property, float off, float on) => new("Visual/AboardLamp", property,
        PresentationDriver.CommittedActivation, PresentationValueMapping.Identity, off, on, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: Carrying);
    private static PresentationBinding Waiting(PresentationProperty property, float off, float on) => new("Visual/OutletLamp", property,
        PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f,
        SignalNode: Outlet, StateValues: new(off, on, off));
}
