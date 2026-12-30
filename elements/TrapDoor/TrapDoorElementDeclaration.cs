using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.TrapDoor;

/// <summary>EL-238: a counterweighted flap in a track. A light ball rolls over it; a heavy one tips it and drops through.</summary>
public sealed class TrapDoorElementDeclaration : IHingeElement, ISceneGeometryElement
{
    // The plate is a fifth of the door's mass and the two weights the rest, two fifths each; the arms' mass is counted with the weights.
    private const float Plate = .2f, Weights = .8f, PlateX = .605f, WeightX = -.525f, WeightZ = .64f;
    private const float PlateLength = 1.18f, PlateThickness = .06f, PlateWidth = .9f, WeightLength = .25f, WeightHeight = .2f, WeightDepth = .16f;
    private const float Centre = Plate * PlateX + Weights * WeightX;
    private const float Along = Plate * (PlateX - Centre) * (PlateX - Centre) + Weights * (WeightX - Centre) * (WeightX - Centre);
    private const float Across = Weights * WeightZ * WeightZ;
    private const float MomentX = Plate * (PlateThickness * PlateThickness + PlateWidth * PlateWidth) / 12f + Weights * (WeightHeight * WeightHeight + WeightDepth * WeightDepth) / 12f + Across;
    private const float MomentY = Plate * (PlateLength * PlateLength + PlateWidth * PlateWidth) / 12f + Weights * (WeightLength * WeightLength + WeightDepth * WeightDepth) / 12f + Along + Across;
    private const float MomentZ = Plate * (PlateLength * PlateLength + PlateThickness * PlateThickness) / 12f + Weights * (WeightLength * WeightLength + WeightHeight * WeightHeight) / 12f + Along;
    private static readonly ParameterId Counterweight = new("counterweight");

    public ElementMetadata Metadata => new(Id: "trap_door", ElementCategory.Motion, "Trap door",
        "Balls come in at the end with the weights. Light ones roll across. One heavy enough to lift the weights tips the door and drops through, and the weights close it again. Turned upside down, the weights hang it open.",
        new(.851f, .62f, .196f, 1f), 120, "res://elements/TrapDoor/icon.svg", ScenePath: "res://elements/TrapDoor/trap_door.tscn",
        [new("counterweight", "Counterweight", ParameterUnit.Kilogram, ParameterKind.Real, 1f, 12f, 6f, [])]);
    public ElementFootprint Footprint => new(2, 1, 0, 1);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<PortDescriptor> Ports => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Door", new(0f, .3f, 0f, .1f))];

    /// <summary>The door hangs 80° open and is level when shut. Its centre of mass is on the weights' side of the hinge, so gravity shuts it.</summary>
    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
    [
        new(new(0), new(new(-.6f, 0, 0), Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity), -1.4f, 0f, RevoluteTravel.Limited,
            Stiffness: MechanicalValue.Fixed(0f), Damping: MechanicalValue.Fixed(0f), FrictionTorque: MechanicalValue.Fixed(.3f),
            InitialAngle: MechanicalValue.Fixed(0f), BodiesCollide: false,
            new(new(BodyMassSourceDeclaration.Declared(new(Counterweight, 0f, 1f, 0f, 0f), PrincipalMomentDeclaration.FromPolynomial(new(
                    new(Counterweight, 0f, MomentX, 0f, 0f), new(Counterweight, 0f, MomentY, 0f, 0f), new(Counterweight, 0f, MomentZ, 0f, 0f)))),
                MassVector.Constant(new(Centre, 0, 0)), Quaternion.Identity, MassScalar.Constant(0f), WorldAccelerationDeclaration.Constant(new(0, -9.81f, 0)))),
            Drive: null)
    ];

    /// <summary>The gold bar on the front weight is as tall as the weight is heavy.</summary>
    public ElementPresentation Presentation => new(1.3f, PresentationAxes.None, [], [new("Visual/Door", new(1), Vector3.Zero)], [],
        [new("Visual/Door/Mark", PresentationProperty.ScaleY, "counterweight", 1f / 12f, 0f)]);
}
