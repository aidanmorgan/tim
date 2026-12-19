using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.PassiveImpactScoop;

/// <summary>The Passive impact scoop (EL-223, docs/planning/elements/EL-223-passive-impact-scoop.md §2): a static frame on two feet,
/// carrying a curved guide and two perch rails, and one passive limited hinge whose moving body is a light finger cup. A ball rolling
/// in at about 5.5 m/s swings the cup up on its own momentum; the guide turns the ball off the rising cup, over its top and onto the
/// perch rails above its entry height, and the empty cup falls back. A slower ball falls out of the cup's front through the open floor,
/// clear of the swing. No drive, spring, store or counterweight.</summary>
public sealed class PassiveImpactScoopElementDeclaration : IHingeElement, ISceneGeometryElement
{
    /// <summary>The swing's mass (kg): a light cup, so the arriving ball keeps most of its momentum (§2).</summary>
    private const float SwingMass = .2f;

    public ElementMetadata Metadata => new(
        Id: "passive_impact_scoop",
        Category: ElementCategory.Motion,
        DisplayName: "Passive impact scoop",
        Description: "A fast ball swings the hanging cup up and is turned onto the perch above its entry.",
        Color: new(0.4f, 0.72f, 0.79f, 1f),
        PaletteOrder: 130,
        IconPath: "res://elements/PassiveImpactScoop/icon.svg",
        ScenePath: "res://elements/PassiveImpactScoop/passive_impact_scoop.tscn",
        Parameters: []);

    public ElementPresentation Presentation => new(
        PickRadius: 1.5f,
        ResizeAxes: PresentationAxes.None,
        Bindings: [],
        Bodies: [new("Visual/Swing", new PackageBodyIndex(1), Vector3.Zero)],
        Spans: [],
        Parameters: []);

    public ElementFootprint Footprint => new(Bodies: 2, MovingBodies: 1, PrismaticConstraints: 0, RevoluteConstraints: 1);

    public IReadOnlyList<PortDescriptor> Ports => [];

    /// <summary>Both bodies are slick (friction 0) and dead (§2). The cup moves the ball only through its centre, so the ball's rolling
    /// spin is not turned against the swing. On the frame, friction on the guide steers an off-centre ball from side to side and slows it
    /// below the guide's top, and friction at the perch turns the ball's leftover spin into a roll back off the rails onto the swing (both
    /// measured at the catalogue's 0.3; card §6). One material serves the whole frame body, so its posts and feet are slick too. The frame
    /// takes the catalogue Ball's rolling resistance, 0.035: on slick rails only rolling resistance can spin a perched ball down, and a
    /// Tennis ball brings none of its own.</summary>
    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0f, 0f, 0.035f, 0.1f)),
        new("Visual/Swing", new(0.05f, 0f, 0f, 0.1f))
    ];

    public IReadOnlyList<EventDescriptor> Events => [];

    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;

    public KinematicMode KinematicMode => KinematicMode.Static;

    public PayloadPolicy Payload => PayloadPolicy.None;

    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(
        mass: 0f,
        centreOfMass: Vector3.Zero,
        principalMoments: Vector3.Zero,
        principalFrame: Quaternion.Identity,
        linearDrag: 0f,
        gravity: Vector3.Zero);

    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];

    /// <summary>The cup turns about the pivot (the package origin) on local Z, positive towards its back wall (+X). Its mass properties
    /// are those of its thirteen boxes at uniform density (§2): centre of mass (0.0428, −0.8281, 0) m below and behind the pivot;
    /// principal moments 0.03325, 0.04050 and 0.02319 kg·m² about axes turned 0.0629 rad about Z.</summary>
    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
    [
        new(
            Support: new(0),
            BaseFrame: new(Vector3.Zero, Quaternion.Identity),
            MovingFrame: new(Vector3.Zero, Quaternion.Identity),
            LowerLimit: -5f * MathF.PI / 180f,
            UpperLimit: 80f * MathF.PI / 180f,
            Travel: RevoluteTravel.Limited,
            Stiffness: MechanicalValue.Fixed(0f),
            Damping: MechanicalValue.Fixed(0f),
            FrictionTorque: MechanicalValue.Fixed(.05f),
            InitialAngle: MechanicalValue.Fixed(0f),
            BodiesCollide: false,
            MovingBody: new(
                MassFrame: MassFrameDeclaration.Constant(
                    mass: SwingMass,
                    centreOfMass: new Vector3(.0428f, -.8281f, 0f),
                    principalMoments: new Vector3(.03325f, .04050f, .02319f),
                    principalFrame: new Quaternion(0f, 0f, .0314448f, .9995055f),
                    linearDrag: 0f,
                    gravity: new Vector3(0f, -9.81f, 0f))),
            Drive: null)
    ];
}
