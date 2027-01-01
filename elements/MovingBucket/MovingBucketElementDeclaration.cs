using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.MovingBucket;

/// <summary>EL-069: an open pail that hangs from a rope by its handle. What drops in weighs on the rope through its floor; a second rope at
/// the foot of its front tips it out. The origin is the middle of its base.</summary>
public sealed class MovingBucketElementDeclaration : IMechanicalElement, ISceneGeometryElement
{
    /// <summary>The mass data of all its solids at one density.</summary>
    private const float Mass = 1.5f;
    private static readonly Vector3 Centre = new(0, .34376f, .00103f);
    private static readonly Vector3 Moments = new(.465075f, .648512f, .480852f);
    private static readonly PortId Tie = new("Tie");
    private static readonly PortId TipTie = new("TipTie");

    public ElementMetadata Metadata => new(Id: "hanging_bucket", ElementCategory.Motion, "Hanging bucket",
        "Hangs on a rope. Balls that drop in make it heavier. Tie a second rope to its foot to tip the balls out.",
        new(.29f, .67f, .58f, 1f), 108, "res://elements/MovingBucket/icon.svg", ScenePath: "res://elements/MovingBucket/moving_bucket.tscn", []);
    public ElementFootprint Footprint => new(1, 1, 0, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Rope;
    public KinematicMode KinematicMode => KinematicMode.Dynamic;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(Mass, Centre, Moments, Quaternion.Identity, 0f, new(0, -9.81f, 0));
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(.2f, .5f, .03f, .1f))];

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(Tie, SimulationDomain.Rope, PortDirection.Bidirectional, PortRole.Tie, new("Handle rope"), null, new(0, 1.585f, 0), Vector3.UnitY, RopeAttachmentRole.Load),
        new(TipTie, SimulationDomain.Rope, PortDirection.Bidirectional, PortRole.Tie, new("Tipping rope"), null, new(0, .03f, .73f), Vector3.UnitZ, RopeAttachmentRole.Load)
    ];

    public ElementPresentation Presentation => new(.95f, PresentationAxes.None, [], [], [], []);
}
