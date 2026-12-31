using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.ScrewSlide;

/// <summary>EL-053: an input wheel turns a long screw, and the screw carries a block along its bed. One two-way transmission ties the wheel's turning
/// to the block's sliding, so a load on the block also pushes back on whatever turns the wheel.</summary>
public sealed class ScrewSlideElementDeclaration : ISliderElement, IHingeElement, IMechanicalTransmissionElement, ISceneGeometryElement
{
    private static readonly PortId DriveIn = new("DriveIn");
    private static readonly CoordinateReference Block = new(CoordinateKind.Prismatic, 0), Wheel = new(CoordinateKind.Revolute, 0);
    private static readonly Quaternion Along = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);

    private const float Travel = 1f, WheelMass = .25f, WheelRadius = .28f, WheelWidth = .13f;
    private const float AboutAxle = WheelMass * WheelRadius * WheelRadius / 2f;
    private const float AcrossAxle = WheelMass * (3f * WheelRadius * WheelRadius + WheelWidth * WheelWidth) / 12f;

    public ElementMetadata Metadata => new(Id: "screw_slide", ElementCategory.Motion, "Screw slide",
        "Turn its wheel with a belt and the screw carries the block along the bed, up to one metre and back again when the wheel turns the other way. A bigger slide rate is faster but pushes less. Nothing locks it: a heavy load can push the block back.",
        new(.84f, .61f, .28f, 1f), 122, "res://elements/ScrewSlide/icon.svg",
        ScenePath: "res://elements/ScrewSlide/screw_slide.tscn",
        [new("lead", "Slide rate", ParameterUnit.MetrePerRadian, ParameterKind.Real, .025f, .2f, .05f, [])]);
    public ElementFootprint Footprint => new(3, 2, 1, 1);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
        [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Block", new(0f, .3f, 0f, .1f)), new("Visual/Wheel", new(0f, .3f, 0f, .1f))];

    public IReadOnlyList<PrismaticSliderDescriptor> Sliders =>
    [
        new(new(new(-.5f, .3f, 0), Along), new(Vector3.Zero, Along), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(Travel),
            MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), false,
            new(MassFrameDeclaration.Constant(1f, Vector3.Zero, new(.34f / 12f, .5f / 12f, .34f / 12f), Quaternion.Identity, 0f, new(0, -9.81f, 0))), null)
    ];

    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
    [
        new(new(0), new(new(-.8f, 0, .32f), Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity), -MathF.PI, MathF.PI, RevoluteTravel.Continuous,
            Stiffness: MechanicalValue.Fixed(0f), Damping: MechanicalValue.Fixed(0f), FrictionTorque: MechanicalValue.Fixed(.02f),
            InitialAngle: MechanicalValue.Fixed(0f), BodiesCollide: false,
            new(MassFrameDeclaration.Constant(WheelMass, Vector3.Zero, new(AcrossAxle, AcrossAxle, AboutAxle), Quaternion.Identity, 0f, new(0, -9.81f, 0))),
            Drive: null)
    ];

    public IReadOnlyList<MechanicalTransmissionDescriptor> Transmissions =>
        [new(new(1), Wheel, Block, MechanicalValue.FromParameter("lead"), TransmissionConstraintKind.Bilateral)];

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(DriveIn, SimulationDomain.Mechanical, PortDirection.Input, PortRole.DriveIn, new("Turning in"), null, new(-.8f, 0, .4f), Vector3.UnitZ,
            Coordinate: Wheel, CoordinatePerRadian: 1f, MechanicalRim: new(new(0), new(-.8f, 0, .385f), Quaternion.Identity, WheelRadius, 1f))
    ];

    /// <summary>The screw's thread turns with the wheel. The rod under it is round, so its solid shape never changes.</summary>
    public ElementPresentation Presentation => new(1.2f, PresentationAxes.None,
        [new("Visual/ScrewAxis/Thread", PresentationProperty.LocalRotationZ, PresentationDriver.CommittedRevoluteAngle, PresentationValueMapping.Identity,
            0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, Actuator: Wheel)],
        [new("Visual/Block", new(1), Vector3.Zero), new("Visual/Wheel", new(2), Vector3.Zero)], [], []);
}
