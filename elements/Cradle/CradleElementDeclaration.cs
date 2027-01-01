using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.Cradle;

/// <summary>The Ball cradle (EL-216): two end boards between corner posts, with a low rail along each side. It holds what settles in it
/// by contact alone. Its floor falls 5° toward a doorway in the +X end whose width is the player's; closed, the cradle keeps its cargo, and
/// open, a separately placed gate can release it. The origin is the centre of the floor's top face.</summary>
public sealed class CradleElementDeclaration : IMechanicalElement, ISceneGeometryElement, IParameterizedGeometryElement
{
    /// <summary>The outlet panel's full length along Z when the doorway is closed; the panel stands on the −Z side.</summary>
    private const float Panel = .66f;

    public ElementPresentation Presentation => new(.6f, PresentationAxes.None,
        [], [], [], [new("Visual/Visual_Outlet", PresentationProperty.ScaleZ, "outlet_width", -1f / Panel, 1f)]);

    public ElementMetadata Metadata => new(
        Id: "cradle",
        Category: ElementCategory.Motion,
        DisplayName: "Ball cradle",
        Description: "Holds a ball that settles in it. With one end open, a gate there can hold the ball back and let it go.",
        Color: new(0.29f, 0.67f, 0.58f, 1f),
        PaletteOrder: 105,
        IconPath: "res://elements/Cradle/icon.svg",
        ScenePath: "res://elements/Cradle/cradle.tscn",
        Parameters:
        [
            new("outlet_width", "Opening", ParameterUnit.Metre, ParameterKind.Real, Minimum: 0f, Maximum: 0.62f, Default: 0f, Options: [])
        ]);

    public ElementFootprint Footprint => new(Bodies: 1, MovingBodies: 0, PrismaticConstraints: 0, RevoluteConstraints: 0);

    public IReadOnlyList<PortDescriptor> Ports => [];

    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0.1f, 0.5f, 0f, 0.1f))
    ];

    /// <summary>The outlet panel (collider 4) keeps its −Z end inside that corner's post and draws back from the +Z one as the doorway opens.
    /// Fully open, what is left of it lies inside the post.</summary>
    public IReadOnlyList<GeometryParameterBinding> GeometryBindings =>
    [
        new(GeometryTarget.ForCollider(4), GeometryComponent.HalfExtentZ, new("outlet_width"), -.5f, Panel / 2f),
        new(GeometryTarget.ForCollider(4), GeometryComponent.OffsetZ, new("outlet_width"), -.5f, -.02f)
    ];

    public IReadOnlyList<EventDescriptor> Events => [];

    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;

    public KinematicMode KinematicMode => KinematicMode.Static;

    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(
        mass: 0f,
        centreOfMass: Vector3.Zero,
        principalMoments: Vector3.Zero,
        principalFrame: Quaternion.Identity,
        linearDrag: 0f,
        gravity: Vector3.Zero);

    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
}
