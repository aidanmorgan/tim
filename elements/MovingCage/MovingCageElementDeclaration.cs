using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.MovingCage;

/// <summary>EL-070: a barred box that hangs from a rope by the ring on its roof. Its front is a gate that slides up between two guides; how
/// far it stands open is set while building. The origin is the middle of its base.</summary>
public sealed class MovingCageElementDeclaration : IMechanicalElement, ISceneGeometryElement, IParameterizedGeometryElement
{
    private const string Gate = "door_opening";
    /// <summary>The mass data of its solids at one density. The thick rail at the back balances the closed gate, so that the cage hangs
    /// level.</summary>
    private const float Mass = 2.5f;
    private static readonly Vector3 Centre = new(0, .5378f, -.0012f);
    private static readonly Vector3 Moments = new(.9241f, .8001f, .8541f);
    private static readonly PortId Tie = new("Tie");

    public ElementMetadata Metadata => new(Id: "cage", ElementCategory.Motion, "Cage",
        "Hangs on a rope and keeps a ball in. Put the ball inside while you build. Raise the gate to let it roll out when the cage tips. Balls thinner than the gaps slip through the bars.",
        new(.8f, .85f, .875f, 1f), 109, "res://elements/MovingCage/icon.svg", ScenePath: "res://elements/MovingCage/moving_cage.tscn",
        [new(Gate, "Gate opening", ParameterUnit.Metre, ParameterKind.Real, 0f, .9f, 0f, [])]);
    public ElementFootprint Footprint => new(1, 1, 0, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Rope;
    public KinematicMode KinematicMode => KinematicMode.Dynamic;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(Mass, Centre, Moments, Quaternion.Identity, 0f, new(0, -9.81f, 0));
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(.2f, .4f, 0f, .1f))];

    /// <summary>The gate's two rails and three bars come first in the scene; they rise together.</summary>
    public IReadOnlyList<GeometryParameterBinding> GeometryBindings =>
    [
        new(GeometryTarget.ForCollider(0), GeometryComponent.OffsetY, new(Gate), 1f, .085f),
        new(GeometryTarget.ForCollider(1), GeometryComponent.OffsetY, new(Gate), 1f, .915f),
        new(GeometryTarget.ForCollider(2), GeometryComponent.OffsetY, new(Gate), 1f, .5f),
        new(GeometryTarget.ForCollider(3), GeometryComponent.OffsetY, new(Gate), 1f, .5f),
        new(GeometryTarget.ForCollider(4), GeometryComponent.OffsetY, new(Gate), 1f, .5f)
    ];

    public IReadOnlyList<PortDescriptor> Ports =>
        [new(Tie, SimulationDomain.Rope, PortDirection.Bidirectional, PortRole.Tie, new("Rope"), null, new(0, 1.15f, 0), Vector3.UnitY, RopeAttachmentRole.Load)];

    public ElementPresentation Presentation => new(.9f, PresentationAxes.None, [], [], [], [new("Visual/Gate", PresentationProperty.LocalY, Gate, 1f, 0f)]);
}
