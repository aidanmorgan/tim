using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.PausingCam;

/// <summary>EL-158: a lobe with a broad round top. As a belt turns it, it pushes the table above up, holds it there for the quarter turn that the top
/// takes to pass, and lets it down again. The top is an arc about the axle, so the hold is its shape and nothing times it.</summary>
public sealed class PausingCamElementDeclaration : ISliderElement, IHingeElement, ISceneGeometryElement
{
    private static readonly PortId DriveIn = new("DriveIn");
    private static readonly CoordinateReference Shaft = new(CoordinateKind.Revolute, 0);
    private static readonly MaterialProperties Smooth = new(0f, .1f, 0f, .1f);

    /// <summary>The axle's height, the foot of the resting table (axle plus the 0.18 m radius of the hub) and the table's guides.</summary>
    private const float Axle = .5f, Foot = .68f, Guide = .2f;

    public ElementMetadata Metadata => new(Id: "pausing_cam", ElementCategory.Motion, "Hold cam",
        "Turn its shaft with a belt: once each turn its broad lobe lifts the table 12 cm, holds it up for a quarter turn and lets it down again. It can lift a ball, or push up what stands above it. At more than one turn a second the table begins to jump. It works upright or on its side; upside down the table hangs clear of the lobe.",
        new(.84f, .61f, .28f, 1f), 128, "res://elements/PausingCam/icon.svg", ScenePath: "res://elements/PausingCam/pausing_cam.tscn", []);
    public ElementFootprint Footprint => new(3, 2, 1, 1);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
        [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Follower", Smooth), new("Visual/Cam", Smooth)];

    /// <summary>The table hangs on nothing: it stands on the hub or the lobe, 5 mm above its lower stop. The weak spring keeps it there when the part
    /// lies on its side.</summary>
    public IReadOnlyList<PrismaticSliderDescriptor> Sliders =>
    [
        new(new(new(0, Foot, 0), Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity), MechanicalValue.Fixed(-.005f), MechanicalValue.Fixed(Guide),
            MechanicalValue.Fixed(20f), MechanicalValue.Fixed(1f), MechanicalValue.Fixed(0f), false,
            new(MassFrameDeclaration.Constant(.4f, new(0, .39307f, 0), new(.02051f, .01704f, .02417f), Quaternion.Identity, 0f, new(0, -9.81f, 0))), null)
    ];

    /// <summary>The hub, the lobe, the belt wheel and the axle turn as one: 0.6 kg, whose middle is 56 mm off the axle.</summary>
    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
    [
        new(new(0), new(new(0, Axle, 0), Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity), -MathF.PI, MathF.PI, RevoluteTravel.Continuous,
            Stiffness: MechanicalValue.Fixed(0f), Damping: MechanicalValue.Fixed(0f), FrictionTorque: MechanicalValue.Fixed(.02f),
            InitialAngle: MechanicalValue.Fixed(0f), BodiesCollide: false,
            new(MassFrameDeclaration.Constant(.6f, new(0, -.05632f, .01737f), new(.01057f, .0078f, .01385f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitX, 5.63f * MathF.PI / 180f), 0f, new(0, -9.81f, 0))),
            Drive: null)
    ];

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(DriveIn, SimulationDomain.Mechanical, PortDirection.Input, PortRole.DriveIn, new("Turning in"), null, new(0, Axle, .175f), Vector3.UnitZ,
            Coordinate: Shaft, CoordinatePerRadian: 1f, MechanicalRim: new(new(0), new(0, Axle, .16f), Quaternion.Identity, .13f, 1f))
    ];

    public ElementPresentation Presentation => new(1.1f, PresentationAxes.None, [],
        [new("Visual/Follower", new(1), Vector3.Zero), new("Visual/Cam", new(2), Vector3.Zero)], [], []);
}
