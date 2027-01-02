using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.Pulley;

public sealed class PulleyElementDeclaration : IMechanicalElement, ISceneGeometryElement
{
    private static readonly PortId Tie = new("Tie");
    public ElementMetadata Metadata => new(Id: "pulley", Category: ElementCategory.Motion, DisplayName: "Pulley",
        Description: "A rope runs over it and changes direction. Connect the rope to a part on each side; with a loose end it holds nothing. The wheel has to stand in line with its rope, or the rope comes off.",
        Color: new(.84f, .61f, .28f, 1f), PaletteOrder: 33, IconPath: "res://elements/Pulley/icon.svg",
        ScenePath: "res://elements/Pulley/pulley.tscn", Parameters: []);
    public ElementPresentation Presentation => new(.65f, PresentationAxes.None,
        [
            new("Visual/Wheel", PresentationProperty.LocalRotationZ, PresentationDriver.CommittedWheelAngle, PresentationValueMapping.Identity,
                0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, GuidePort: Tie)
        ], [], [], []);
    public ElementFootprint Footprint => new(1, 0, 0, 0);
    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(Tie, SimulationDomain.Rope, PortDirection.Bidirectional, PortRole.Tie, new("Rope"), null,
            new(0f, .4f, 0f), Vector3.UnitY, RopeAttachmentRole.Guide,
            GuideRadius: 0.4f, GuideOffset: Vector3.Zero, GuideGroove: new(Axle: Vector3.UnitZ, HalfWidth: 0.08f, Height: 0.04f))
    ];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(1f, .3f, 0f, .1f))];
    public IReadOnlyList<EventDescriptor> Events => [];
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Rope;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero,
        Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
}
