using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.SizeGrate;

/// <summary>The Size grate (EL-058): four parallel tines on a head rail, with three slots of the chosen clear width between them. A ball
/// narrower than a slot drops through and a wider one is carried on two tines, by contact alone; pitched, it rolls the wide ones off its
/// open tips. The tines run along Z.</summary>
public sealed class SizeGrateElementDeclaration : IMechanicalElement, ISceneGeometryElement, IParameterizedGeometryElement
{
    /// <summary>The head rail's drawn length, at the default opening.</summary>
    private const float DrawnRail = 2.34f;

    public ElementPresentation Presentation => new(1.8f, PresentationAxes.None,
        [], [], [],
        [
            new("Visual/Tine_0", PresentationProperty.LocalX, "opening", -1.5f, -.18f),
            new("Visual/Tine_1", PresentationProperty.LocalX, "opening", -.5f, -.06f),
            new("Visual/Tine_2", PresentationProperty.LocalX, "opening", .5f, .06f),
            new("Visual/Tine_3", PresentationProperty.LocalX, "opening", 1.5f, .18f),
            new("Visual/HeadRail", PresentationProperty.ScaleX, "opening", 3f / DrawnRail, .48f / DrawnRail)
        ]);

    public ElementMetadata Metadata => new(
        Id: "size_grate",
        Category: ElementCategory.Structure,
        DisplayName: "Size grate",
        Description: "Lets small balls drop between its bars and carries large ones. Tilt it to roll the large ones away.",
        Color: new(0.76f, 0.56f, 0.32f, 1f),
        PaletteOrder: 511,
        IconPath: "res://elements/SizeGrate/icon.svg",
        ScenePath: "res://elements/SizeGrate/size_grate.tscn",
        Parameters:
        [
            new("opening", "Opening", ParameterUnit.Metre, ParameterKind.Real, Minimum: 0.3f, Maximum: 1.2f, Default: 0.62f, Options: [])
        ]);

    public ElementFootprint Footprint => new(Bodies: 1, MovingBodies: 0, PrismaticConstraints: 0, RevoluteConstraints: 0);

    public IReadOnlyList<PortDescriptor> Ports => [];

    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0.3f, 0.3f, 0f, 0.1f))
    ];

    /// <summary>Tines (colliders 0 to 3) keep their 0.12 m section and move apart with the opening; the head rail (4) spans them.</summary>
    public IReadOnlyList<GeometryParameterBinding> GeometryBindings =>
    [
        new(GeometryTarget.ForCollider(0), GeometryComponent.OffsetX, new("opening"), -1.5f, -.18f),
        new(GeometryTarget.ForCollider(1), GeometryComponent.OffsetX, new("opening"), -.5f, -.06f),
        new(GeometryTarget.ForCollider(2), GeometryComponent.OffsetX, new("opening"), .5f, .06f),
        new(GeometryTarget.ForCollider(3), GeometryComponent.OffsetX, new("opening"), 1.5f, .18f),
        new(GeometryTarget.ForCollider(4), GeometryComponent.HalfExtentX, new("opening"), 1.5f, .24f)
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
