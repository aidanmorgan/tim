using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.DiverterPowered;

/// <summary>EL-163: a sloping tray that forks into two lanes, and a blade that a motor swings across the fork to close one of them. The motor drives a
/// toothed bar whose gear turns the blade's post.</summary>
public sealed class DiverterPoweredElementDeclaration : ISliderElement, IHingeElement, IMechanicalTransmissionElement, ISupplyElement, ISceneGeometryElement
{
    private static readonly PortId PowerIn = new("PowerIn"), SelectBlueIn = new("SelectBlueIn"), SelectGoldIn = new("SelectGoldIn");
    private static readonly LocalSupplyNodeId Motor = new("motor"), Blue = new("blue"), Gold = new("gold");
    private static readonly CoordinateReference Rack = new(CoordinateKind.Prismatic, 0), Blade = new(CoordinateKind.Revolute, 0);

    private const float Swing = 57f * MathF.PI / 180f, GearRadius = .08f, Slack = .005f;

    /// <summary>The tray falls 8 degrees towards its lanes. The blade turns about the tray's own upright from 28.5 degrees one way to 28.5 degrees the other,
    /// where its end stands behind the line of the inlet's walls and no ball can rest against it. The bar slides down the tray.</summary>
    private static readonly Quaternion Tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -8f * MathF.PI / 180f);
    private static readonly Quaternion Upright = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f);
    private static readonly Quaternion Along = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);
    private static readonly Quaternion Start = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -Swing / 2f);

    public ElementMetadata Metadata => new(Id: "diverter_powered", ElementCategory.Motion, "Powered diverter",
        "A sloping tray with two lanes and a blade between them. Power at Blue lane swings the blade to send balls down the blue lane, and power at Gold lane sends them down the gold one. The blade moves only while Power in has power too, and otherwise stays where it is. A swing takes about a second and a half, so change it before the ball arrives: the moving blade can knock a ball back up the tray.",
        new(.76f, .56f, .32f, 1f), 115, "res://elements/DiverterPowered/icon.svg", ScenePath: "res://elements/DiverterPowered/diverter_powered.tscn", []);
    public ElementFootprint Footprint => new(3, 2, 1, 1);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];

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
    [
        new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new(-1.35854f, .3929f, .61f), Vector3.UnitZ),
        new(SelectBlueIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Blue lane"), null, new(.17637f, .17718f, 1.13f), Vector3.UnitZ),
        new(SelectGoldIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Gold lane"), null, new(1.11713f, .04496f, 1.13f), Vector3.UnitZ)
    ];

    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyConsumerDescriptor(Motor, [new SupplyDriveTarget(Rack)]), new SupplyConsumerDescriptor(Blue, []), new SupplyConsumerDescriptor(Gold, [])], [],
        [new(PowerIn, new(Motor, SupplyTerminal.PowerIn)), new(SelectBlueIn, new(Blue, SupplyTerminal.PowerIn)), new(SelectGoldIn, new(Gold, SupplyTerminal.PowerIn))]);

    /// <summary>The lamp on the gearbox: slate at rest, blue while the motor drives the blade, also against a ball, and gold while both lanes are asked for.</summary>
    public ElementPresentation Presentation => new(1.5f, PresentationAxes.None,
        [Lamp(PresentationProperty.AlbedoRed, .333f, .4f, .969f), Lamp(PresentationProperty.AlbedoGreen, .396f, .72f, .796f), Lamp(PresentationProperty.AlbedoBlue, .451f, .79f, .322f)],
        [new("Visual/Rack", new(1), Vector3.Zero), new("Visual/Blade", new(2), Vector3.Zero)], [], []);

    private static PresentationBinding Lamp(PresentationProperty property, float held, float moving, float blocked) => new("Visual/Tray/Lamp", property,
        PresentationDriver.CommittedPrismaticPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f,
        Actuator: Rack, PrismaticValues: new(held, moving, moving, blocked, blocked, held));
}
