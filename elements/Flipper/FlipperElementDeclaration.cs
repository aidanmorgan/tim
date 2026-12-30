using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.Flipper;

/// <summary>EL-222: a sprung paddle that a supplied drive throws against its upper stop while the strike command is on.</summary>
public sealed class FlipperElementDeclaration : IHingeElement, ISupplyElement, ISceneGeometryElement
{
    private const float Mass = .6f, Length = 1f, Thickness = .2f, Width = .5f;
    private static readonly PortId PowerIn = new("PowerIn"), StrikeIn = new("StrikeIn");
    private static readonly LocalSupplyNodeId Power = new("power"), Commanded = new("commanded"), Drive = new("drive");
    private static readonly LocalSupplyInputId Supplied = new("supplied"), Strike = new("strike");
    private static readonly CoordinateReference Pivot = new(CoordinateKind.Revolute, 0);

    public ElementMetadata Metadata => new(Id: "flipper", ElementCategory.Power, "Flipper",
        "A strike command throws the paddle up and holds it there. When the command or the power goes, a spring brings it back.",
        new(.851f, .42f, .345f, 1f), 310, "res://elements/Flipper/icon.svg", ScenePath: "res://elements/Flipper/flipper.tscn",
        [new("strike_speed", "Strike speed", ParameterUnit.RadianPerSecond, ParameterKind.Real, 2f, 8f, 5f, [])]);
    public ElementFootprint Footprint => new(2, 1, 0, 1);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Paddle", new(.3f, .4f, 0f, .1f))];

    /// <summary>The paddle turns 50° up from rest. The spring's zero is the rest angle, so it only pulls once the paddle has left it.</summary>
    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
    [
        new(new(0), new(Vector3.Zero, Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity), 0f, .873f, RevoluteTravel.Limited,
            Stiffness: MechanicalValue.Fixed(6f), Damping: MechanicalValue.Fixed(.4f), FrictionTorque: MechanicalValue.Fixed(0f),
            InitialAngle: MechanicalValue.Fixed(0f), BodiesCollide: false,
            new(MassFrameDeclaration.Constant(Mass, new(Length / 2, 0, 0),
                new(Mass * (Thickness * Thickness + Width * Width) / 12, Mass * (Length * Length + Width * Width) / 12, Mass * (Length * Length + Thickness * Thickness) / 12),
                Quaternion.Identity, 0f, new(0, -9.81f, 0))),
            // Rated at the largest speed the setting admits: 480 W, the strongest Battery. On a default Battery the paddle still lifts a Ball
            // at every setting; a faster one pushes less hard, so a stronger throw needs a stronger Battery.
            new(MechanicalValue.FromParameter("strike_speed"), MechanicalValue.Fixed(60f), MechanicalValue.Fixed(8f)))
    ];

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new(-.2f, -.25f, .4f), Vector3.UnitZ),
        new(StrikeIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Strike"), null, new(.2f, -.25f, .4f), Vector3.UnitZ)
    ];

    /// <summary>The gate passes the supply to the drive while the supply and the strike command are both on. The command itself pays for nothing.</summary>
    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyJunctionDescriptor(Power), new SupplyLogicDescriptor(Commanded, LogicGateOperation.And, [Supplied, Strike]),
         new SupplyConsumerDescriptor(Drive, [new SupplyDriveTarget(Pivot)])],
        [new(new(Power, SupplyTerminal.Output), new(Commanded, SupplyTerminal.PowerIn)),
         new(new(Power, SupplyTerminal.Output), new(Commanded, SupplyTerminal.Input, Supplied)),
         new(new(Commanded, SupplyTerminal.Output), new(Drive, SupplyTerminal.PowerIn))],
        [new(PowerIn, new(Power, SupplyTerminal.PowerIn)), new(StrikeIn, new(Commanded, SupplyTerminal.Input, Strike))]);

    public ElementPresentation Presentation => new(1.1f, PresentationAxes.None,
        [Lamp(PresentationProperty.AlbedoRed, .333f, .969f), Lamp(PresentationProperty.AlbedoGreen, .396f, .796f), Lamp(PresentationProperty.AlbedoBlue, .451f, .322f)],
        [new("Visual/Paddle", new(1), Vector3.Zero)], [], []);

    private static PresentationBinding Lamp(PresentationProperty property, float off, float on) => new("Visual/Lamp", property, PresentationDriver.CommittedActuatorDrive,
        PresentationValueMapping.Identity, off, on, PresentationCurve.SmoothStep, .1f, PresentationOverlap.Replace, 0f, Actuator: Pivot);
}
