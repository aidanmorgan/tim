using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.MechanicalBrake;

/// <summary>EL-055: a drum on a shaft that a belt turns and that turns a second belt. While it has power, the drum is held: its hinge carries
/// a drive whose target speed is 0, with at most the brake's torque. Without power it turns freely.</summary>
public sealed class MechanicalBrakeElementDeclaration : IHingeElement, ISupplyElement, ISceneGeometryElement
{
    private const string Torque = "torque_capacity";
    /// <summary>The drum and its double pulley are one body of one density: its mass (kg), the distance of its centre in front of the drum's
    /// middle, and its moments about and across the shaft.</summary>
    private const float DrumMass = .5f, DrumCentre = .07934f, AxialMoment = .025338f, TransverseMoment = .019253f;
    /// <summary>The drive's greatest speed (rad/s). The drum is held at 0, so this only sizes the power that the brake asks of its Battery. It is
    /// small because holding uses none, and a Battery shares its power by what its parts ask for.</summary>
    private const float RatedSpeed = .01f;
    /// <summary>The radius of both belt pulleys, and how far in front of the back plate their middles lie.</summary>
    private const float PulleyRadius = .22f, InnerPulley = .245f, OuterPulley = .365f;
    private static readonly PortId DriveIn = new("DriveIn");
    private static readonly PortId Drive = new("Drive");
    private static readonly PortId PowerIn = new("PowerIn");
    private static readonly LocalSupplyNodeId Consumer = new("consumer");
    private static readonly CoordinateReference Shaft = new(CoordinateKind.Revolute, 0);

    public ElementMetadata Metadata => new(Id: "brake", ElementCategory.Power, "Brake",
        "Holds turning parts still while it has power, and lets them turn when it has none. Put it between two belts. A load stronger than the brake makes it slip.",
        new(.4f, .72f, .79f, 1f), 305, "res://elements/MechanicalBrake/icon.svg", ScenePath: "res://elements/MechanicalBrake/mechanical_brake.tscn",
        [new(Torque, "Holding force", ParameterUnit.NewtonMetre, ParameterKind.Real, 1f, 200f, 30f, [])]);
    public ElementFootprint Footprint => new(2, 1, 0, 1);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Drum", new(0f, .3f, 0f, .1f))];

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(DriveIn, SimulationDomain.Mechanical, PortDirection.Input, PortRole.DriveIn, new("Turning in"), null, new(-PulleyRadius, 0, InnerPulley), Vector3.UnitZ,
            Coordinate: Shaft, CoordinatePerRadian: 1f, MechanicalRim: new(new(0), new(0, 0, InnerPulley), Quaternion.Identity, PulleyRadius, 1f)),
        new(Drive, SimulationDomain.Mechanical, PortDirection.Output, PortRole.Drive, new("Turning out"), null, new(PulleyRadius, 0, OuterPulley), Vector3.UnitZ,
            Coordinate: Shaft, CoordinatePerRadian: 1f, MechanicalRim: new(new(0), new(0, 0, OuterPulley), Quaternion.Identity, PulleyRadius, 1f)),
        new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new(-.44f, -.38f, .02f), Vector3.UnitZ)
    ];

    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
        [new(new(0), new(new(0, 0, .12f), Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity), -MathF.PI, MathF.PI, RevoluteTravel.Continuous,
            MechanicalValue.Fixed(0), MechanicalValue.Fixed(0), MechanicalValue.Fixed(.02f), MechanicalValue.Fixed(0), BodiesCollide: false,
            new(MassFrameDeclaration.Constant(DrumMass, new(0, 0, DrumCentre), new(TransverseMoment, TransverseMoment, AxialMoment), Quaternion.Identity, 0f, new(0, -9.81f, 0))),
            Drive: new(MechanicalValue.Fixed(0), MechanicalValue.FromParameter(Torque), MechanicalValue.Fixed(RatedSpeed)))];

    public SupplyGraphDescriptor SupplyGraph => new([new SupplyConsumerDescriptor(Consumer, [new SupplyDriveTarget(Shaft)])], [],
        [new(PowerIn, new(Consumer, SupplyTerminal.PowerIn))]);

    /// <summary>While the brake holds, the two pads come out of their blocks onto the drum and the lamp turns from slate to gold.</summary>
    public ElementPresentation Presentation => new(1f, PresentationAxes.None,
        [Applied("Visual/PadLeft", PresentationProperty.LocalX, -.452f, -.411f), Applied("Visual/PadRight", PresentationProperty.LocalX, .452f, .411f),
         Applied("Visual/Lamp", PresentationProperty.AlbedoRed, 85f / 255f, 247f / 255f), Applied("Visual/Lamp", PresentationProperty.AlbedoGreen, 101f / 255f, 203f / 255f),
         Applied("Visual/Lamp", PresentationProperty.AlbedoBlue, 115f / 255f, 82f / 255f)],
        [new("Visual/Drum", new(1), Vector3.Zero)], [], []);

    private static PresentationBinding Applied(string node, PresentationProperty property, float released, float held) =>
        new(node, property, PresentationDriver.CommittedActuatorDrive, PresentationValueMapping.Identity, released, held, PresentationCurve.SmoothStep, .1f,
            PresentationOverlap.Replace, 0f, Actuator: Shaft);
}
