using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Elements.DiverterAlternating;

/// <summary>EL-164: a sloping tray that forks into two lanes, and a motor-driven blade that changes over each time a ball has gone past it, so balls
/// take the lanes in turn.</summary>
public sealed class DiverterAlternatingElementDeclaration : ISliderElement, IHingeElement, IMechanicalTransmissionElement, ISupplyElement, ISignalElement, ISceneGeometryElement
{
    private static readonly PortId PowerIn = new("PowerIn");
    private static readonly SignalNodeId GoldPassed = new("gold_passed"), BluePassed = new("blue_passed"), BlueNext = new("blue_next");
    private static readonly LocalSupplyNodeId Power = new("power"), Motor = new("motor"), Next = new("next"), Other = new("other"), Blue = new("blue"), Gold = new("gold");
    private static readonly LocalSupplyInputId On = new("on"), Condition = new("condition");
    private static readonly CoordinateReference Rack = new(CoordinateKind.Prismatic, 0), Blade = new(CoordinateKind.Revolute, 0);

    private const float Swing = 57f * MathF.PI / 180f, GearRadius = .08f, Slack = .005f;

    /// <summary>The tray falls 8 degrees towards its lanes. The blade turns about the tray's own upright from 28.5 degrees one way to 28.5 degrees the other,
    /// where its end stands behind the line of the inlet's walls and no ball can rest against it. The bar slides down the tray.</summary>
    private static readonly Quaternion Tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -8f * MathF.PI / 180f);
    private static readonly Quaternion Upright = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f);
    private static readonly Quaternion Along = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);
    private static readonly Quaternion Start = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -Swing / 2f);

    public ElementMetadata Metadata => new(Id: "diverter_alternating", ElementCategory.Motion, "Alternating diverter",
        "A sloping tray that sends balls down its two lanes in turn, the gold one first. Each ball that crosses a dotted line makes the motor swing the blade for the next ball. The swing takes about a second and a half: a ball that follows more closely may take the same lane. Without power every ball goes the same way.",
        new(.76f, .56f, .32f, 1f), 116, "res://elements/DiverterAlternating/icon.svg", ScenePath: "res://elements/DiverterAlternating/diverter_alternating.tscn", []);
    public ElementFootprint Footprint => new(3, 2, 1, 1);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical | SimulationDomain.Signal;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];

    /// <summary>The tray and the blade are polished: with no friction, a ball that the blade presses against a wall slides out past it.</summary>
    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
        [new(".", new(.1f, 0f, 0f, .1f)), new("Visual/Rack", new(0f, .3f, 0f, .1f)), new("Visual/Blade", new(.1f, 0f, 0f, .1f))];

    /// <summary>The bar pushes with 750 N at .06 m/s, which is 60 N·m on the blade and 45 W: less than one ordinary 120 W Battery gives, so the push
    /// is whole at full speed.</summary>
    public IReadOnlyList<PrismaticSliderDescriptor> Sliders =>
    [
        new(new(new(.6532f, .69586f, 0), Tilt * Along), new(Vector3.Zero, Along),
            MechanicalValue.Fixed(0f), MechanicalValue.Fixed(Swing * GearRadius), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), false,
            new(MassFrameDeclaration.Constant(.3f, Vector3.Zero, new(.00018f, .00634f, .00634f), Quaternion.Identity, 0f, new(0, -9.81f, 0))),
            new(MechanicalValue.Fixed(Swing * GearRadius), MechanicalValue.Fixed(.06f), MechanicalValue.Fixed(1f), MechanicalValue.Fixed(750f), MechanicalValue.Fixed(120f),
                PrismaticTargetSelection.Directional, PrismaticInactiveResponse.SelfLock, Blue, Gold))
    ];

    /// <summary>The bar's stops end the swing. The post's own stops stand a third of a degree outside them.</summary>
    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
    [
        new(new(0), new(Vector3.Zero, Tilt * Start * Upright), new(Vector3.Zero, Upright), -Slack, Swing + Slack, RevoluteTravel.Limited,
            Stiffness: MechanicalValue.Fixed(0f), Damping: MechanicalValue.Fixed(0f), FrictionTorque: MechanicalValue.Fixed(0f),
            InitialAngle: MechanicalValue.Fixed(0f), BodiesCollide: false,
            new(MassFrameDeclaration.Constant(1f, new(-.4779f, .22979f, 0), new(.11748f, .018564f, .135376f), new(0, 0, -.6722843f, .740293f), 0f, new(0, -9.81f, 0))),
            Drive: null)
    ];

    public IReadOnlyList<MechanicalTransmissionDescriptor> Transmissions =>
        [new(new(1), Blade, Rack, MechanicalValue.Fixed(GearRadius), TransmissionConstraintKind.Bilateral)];

    public IReadOnlyList<PortDescriptor> Ports =>
        [new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new(-1.35854f, .3929f, .61f), Vector3.UnitZ)];

    public IReadOnlyList<EventDescriptor> Events =>
        [new(SimulationEventKind.Passage, GoldPassed), new(SimulationEventKind.Passage, BluePassed), new(SimulationEventKind.MemoryChanged, BlueNext)];

    /// <summary>Two openings stand side by side over the dotted lines, beside the blade's post: by then a ball has left the blade behind. A ball counts
    /// once, going down, and again only after it has been clear of the line. The memory holds which lane is next.</summary>
    public IReadOnlyList<SignalNodeDescriptor> SignalNodes => [Line(GoldPassed, .52f), Line(BluePassed, -.52f), new SignalMemoryDescriptor(BlueNext)];
    private static SignalPassageDescriptor Line(SignalNodeId id, float z) => new(id, new(0), new(-.0008f, .35355f, z), Tilt, .5f, .02f, MechanicalValue.Fixed(0f));
    public IReadOnlyList<SignalEdge> SignalEdges => [new(new(GoldPassed, SignalTerminal.Output), new(BlueNext, SignalTerminal.Set)),
        new(new(BluePassed, SignalTerminal.Output), new(BlueNext, SignalTerminal.Reset))];
    public IReadOnlyList<SignalPortBinding> SignalPorts => [];

    /// <summary>The memory asks for the blue lane, and its absence for the gold one: exclusive-or with the always-on supply is "not". Without a supply neither is
    /// asked for and the blade stays where it is.</summary>
    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyJunctionDescriptor(Power), new SupplyConsumerDescriptor(Motor, [new SupplyDriveTarget(Rack)]),
         new SupplyConsumerDescriptor(Blue, []), new SupplyConsumerDescriptor(Gold, []),
         new SupplyContactDescriptor(Next, new SignalStateContactControl(BlueNext, SignalContactState.Latched)),
         new SupplyLogicDescriptor(Other, LogicGateOperation.Xor, [On, Condition])],
        [.. new[] { Motor, Next, Other }.Select(node => new SupplyConnection(new(Power, SupplyTerminal.Output), new(node, SupplyTerminal.PowerIn))),
         new(new(Power, SupplyTerminal.Output), new(Other, SupplyTerminal.Input, On)), new(new(Next, SupplyTerminal.Output), new(Other, SupplyTerminal.Input, Condition)),
         new(new(Next, SupplyTerminal.Output), new(Blue, SupplyTerminal.PowerIn)), new(new(Other, SupplyTerminal.Output), new(Gold, SupplyTerminal.PowerIn))],
        [new(PowerIn, new(Power, SupplyTerminal.PowerIn))]);

    /// <summary>The lamp on the gearbox: slate at rest, blue while the motor drives the blade, also against a ball.</summary>
    public ElementPresentation Presentation => new(1.5f, PresentationAxes.None,
        [Lamp(PresentationProperty.AlbedoRed, .333f, .4f, .969f), Lamp(PresentationProperty.AlbedoGreen, .396f, .72f, .796f), Lamp(PresentationProperty.AlbedoBlue, .451f, .79f, .322f)],
        [new("Visual/Rack", new(1), Vector3.Zero), new("Visual/Blade", new(2), Vector3.Zero)], [], []);

    private static PresentationBinding Lamp(PresentationProperty property, float held, float moving, float blocked) => new("Visual/Tray/Lamp", property,
        PresentationDriver.CommittedPrismaticPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f,
        Actuator: Rack, PrismaticValues: new(held, moving, moving, blocked, blocked, held));
}
