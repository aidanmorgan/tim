using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.TipsyPlatform;

/// <summary>The Tipsy platform (EL-096): a plank balanced above a stiff pivot on a narrow ridge. A resting load turns it only when its
/// moment about the pivot beats the pivot's friction, and a load that stays past that point carries it to its 20° stop. A falling or passing
/// load turns it as far as its energy allows. The pivot's friction holds the plank wherever it stops, because its own weight is too small to
/// move it. The origin is on the bench under the ridge.</summary>
public sealed class TipsyPlatformElementDeclaration : IHingeElement, ISceneGeometryElement
{
    public ElementPresentation Presentation => new(
        PickRadius: 1.3f,
        ResizeAxes: PresentationAxes.None,
        Bindings: [],
        Bodies: [new("Visual/Deck", new PackageBodyIndex(1), Vector3.Zero)],
        Spans: [],
        Parameters: []);

    public ElementMetadata Metadata => new(
        Id: "tipsy_platform",
        Category: ElementCategory.Motion,
        DisplayName: "Tipsy platform",
        Description: "A plank balanced on a stiff pivot. Too much weight too far out tips it over, and it stays tipped.",
        Color: new(0.76f, 0.56f, 0.32f, 1f),
        PaletteOrder: 168,
        IconPath: "res://elements/TipsyPlatform/icon.svg",
        ScenePath: "res://elements/TipsyPlatform/tipsy_platform.tscn",
        Parameters: []);

    public ElementFootprint Footprint => new(Bodies: 2, MovingBodies: 1, PrismaticConstraints: 0, RevoluteConstraints: 1);

    public IReadOnlyList<PortDescriptor> Ports => [];

    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(1f, 0.3f, 0f, 0.1f)),
        // The plank's rolling resistance keeps a light ball where it was put: without it a Tennis ball, which has none of its own, rolls off
        // a held plank, which still tilts about 10⁻⁴ rad under it.
        new("Visual/Deck", new(0.05f, 0.6f, 0.01f, 0.1f))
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

    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
    [
        new(
            Support: new(0),
            BaseFrame: new(new Vector3(0f, .6f, 0f), Quaternion.Identity),
            // The pivot is the cap's axis, 0.0625 m of cap and 0.06 m of plank below the plank's centre.
            MovingFrame: new(new Vector3(0f, -.1225f, 0f), Quaternion.Identity),
            LowerLimit: -20f * MathF.PI / 180f,
            UpperLimit: 20f * MathF.PI / 180f,
            Travel: RevoluteTravel.Limited,
            Stiffness: MechanicalValue.Fixed(0f),
            Damping: MechanicalValue.Fixed(0f),
            // Holds a 1 kg Basketball resting 0.20 m out (1.96 N m) and yields to it at 0.30 m (2.94 N m).
            FrictionTorque: MechanicalValue.Fixed(2.5f),
            InitialAngle: MechanicalValue.Fixed(0f),
            BodiesCollide: false,
            MovingBody: new(
                // A uniform 1.5 kg plank, 2.4 x 0.12 x 0.8 m.
                MassFrame: MassFrameDeclaration.Constant(
                    mass: 1.5f,
                    centreOfMass: Vector3.Zero,
                    principalMoments: new Vector3(.0818f, .8f, .7218f),
                    principalFrame: Quaternion.Identity,
                    linearDrag: 0f,
                    gravity: new Vector3(0f, -9.81f, 0f))),
            Drive: null)
    ];
}
