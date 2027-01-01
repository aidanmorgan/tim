using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.BallDiverter;

/// <summary>EL-162: a sloping tray that forks into two lanes, and a wedge that hangs from a rail across the fork. The player sets where the wedge
/// hangs before Run, and it stays there.</summary>
public sealed class BallDiverterElementDeclaration : IMechanicalElement, ISceneGeometryElement, IParameterizedGeometryElement
{
    private static readonly ParameterId Position = new("position");

    public ElementMetadata Metadata => new(Id: "ball_diverter", ElementCategory.Motion, "Ball diverter",
        "A sloping tray with two lanes and a wedge. At its lowest setting the gold lane is open, at its highest the blue one, and every ball takes the open lane. In between, large balls stop. Send balls up to 85 cm wide one behind another.",
        new(.76f, .56f, .32f, 1f), 113, "res://elements/BallDiverter/icon.svg", ScenePath: "res://elements/BallDiverter/ball_diverter.tscn",
        [new("position", "Wedge position", ParameterUnit.Metre, ParameterKind.Real, -.5f, .5f, -.5f, [])]);
    public ElementFootprint Footprint => new(1, 0, 0, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<PortDescriptor> Ports => [];
    public IReadOnlyList<EventDescriptor> Events => [];

    /// <summary>The tray is as polished as the other diverters', so nothing lodges against the wedge.</summary>
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(.1f, 0f, 0f, .1f))];

    /// <summary>The wedge's five colliders come first in the scene: its two faces, its stem, its shoe on the rail and the round post at its
    /// nose. The post fills the gap between the square ends of the two faces, where a small ball could rest. It stands 2 cm to the front, because
    /// a ball that comes down exactly on the line of a round nose would balance against it.</summary>
    public IReadOnlyList<GeometryParameterBinding> GeometryBindings =>
    [
        new(GeometryTarget.ForCollider(0), GeometryComponent.OffsetZ, Position, 1f, .22f),
        new(GeometryTarget.ForCollider(1), GeometryComponent.OffsetZ, Position, 1f, -.22f),
        new(GeometryTarget.ForCollider(2), GeometryComponent.OffsetZ, Position, 1f, 0f),
        new(GeometryTarget.ForCollider(3), GeometryComponent.OffsetZ, Position, 1f, 0f),
        new(GeometryTarget.ForCollider(4), GeometryComponent.OffsetZ, Position, 1f, .02f)
    ];

    public ElementPresentation Presentation => new(1.4f, PresentationAxes.None, [], [], [],
        [new("Visual/Tray/Plough", PresentationProperty.LocalZ, Position.Value, 1f, 0f)]);
}
