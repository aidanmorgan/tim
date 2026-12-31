using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.RackPinion;

/// <summary>EL-054: a toothed bar that a load on its pad drives down, and a gear beside it that the bar turns. One two-way transmission ties the two,
/// so the gear's load also holds the bar back.</summary>
public sealed class RackPinionElementDeclaration : ISliderElement, IHingeElement, IMechanicalTransmissionElement, ISceneGeometryElement
{
    private static readonly PortId Drive = new("Drive");
    private static readonly CoordinateReference Bar = new(CoordinateKind.Prismatic, 0), Gear = new(CoordinateKind.Revolute, 0);

    /// <summary>The bar's stroke and the gear's pitch radius (m), and where the gear stands. The drawn teeth fit this radius.</summary>
    private const float Stroke = .6f, PitchRadius = .2f, GearX = .3f, GearY = .8f;

    public ElementMetadata Metadata => new(Id: "rack_pinion", ElementCategory.Motion, "Rack drive",
        "A weight on its pad pushes the toothed bar down, up to 60 cm, and the bar turns the gear by about half a turn. Take a belt from the gear to drive another part. " +
        "It takes a Basketball or something heavier; a Tennis ball or a Pool ball is too light. The pad holds balls up to 1 m across. The bar stays down until you reset.",
        new(.84f, .61f, .28f, 1f), 123, "res://elements/RackPinion/icon.svg", ScenePath: "res://elements/RackPinion/rack_pinion.tscn", []);
    public ElementFootprint Footprint => new(3, 2, 1, 1);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
        [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Rack", new(0f, .3f, 0f, .1f)), new("Visual/Gear", new(0f, .3f, 0f, .1f))];

    /// <summary>The bar, its teeth and its pad: 0.3 kg.</summary>
    public IReadOnlyList<PrismaticSliderDescriptor> Sliders =>
    [
        new(new(Vector3.Zero, Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity), MechanicalValue.Fixed(-Stroke), MechanicalValue.Fixed(0f),
            MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), false,
            new(MassFrameDeclaration.Constant(.3f, new(.00215f, 1.47064f, 0), new(.01324f, .03968f, .03973f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -89.502f * MathF.PI / 180f), 0f, new(0, -9.81f, 0))), null)
    ];

    /// <summary>The gear, its belt wheel and its axle: 0.3 kg. Its friction holds the bar and a load of up to about 0.6 kg.</summary>
    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
    [
        new(new(0), new(new(GearX, GearY, 0), Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity), -MathF.PI, MathF.PI, RevoluteTravel.Continuous,
            Stiffness: MechanicalValue.Fixed(0f), Damping: MechanicalValue.Fixed(0f), FrictionTorque: MechanicalValue.Fixed(1.8f),
            InitialAngle: MechanicalValue.Fixed(0f), BodiesCollide: false,
            new(MassFrameDeclaration.Constant(.3f, new(0, 0, .02475f), new(.00372f, .00372f, .00496f), Quaternion.Identity, 0f, new(0, -9.81f, 0))),
            Drive: null)
    ];

    /// <summary>The bar runs on the gear's left side, so a bar that sinks turns the gear forwards.</summary>
    public IReadOnlyList<MechanicalTransmissionDescriptor> Transmissions =>
        [new(new(1), Bar, Gear, MechanicalValue.Fixed(-1f / PitchRadius), TransmissionConstraintKind.Bilateral)];

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(Drive, SimulationDomain.Mechanical, PortDirection.Output, PortRole.Drive, new("Turning out"), null, new(GearX, GearY, .185f), Vector3.UnitZ,
            Coordinate: Gear, CoordinatePerRadian: 1f, MechanicalRim: new(new(0), new(GearX, GearY, .17f), Quaternion.Identity, .13f, 1f))
    ];

    public ElementPresentation Presentation => new(1.1f, PresentationAxes.None, [],
        [new("Visual/Rack", new(1), Vector3.Zero), new("Visual/Gear", new(2), Vector3.Zero)], [], []);
}
