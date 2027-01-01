using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.Conveyor;

/// <summary>The Conveyor belt (CAT-019, Story 11.1b): a static carrier box carrying an unpowered dynamic roller on a continuous
/// revolute hinge about local +Z, with a declared driven surface on its top face (+Y) coupled to that roller. Mechanical shaft coupling
/// on DriveIn spins the roller and drives surface transport along local +X with realistic friction and reaction torque. Drive relays
/// rotation onward. Unloaded belt transfers zero work; power cut decelerates the belt to rest under friction. Length and Width size the
/// whole part: both ends stand <see cref="EndInset"/> inside the belt's ends, the wheels <see cref="WheelReach"/> outside its side.</summary>
public sealed class ConveyorElementDeclaration : IHingeElement, IDrivenSurfaceElement, ISceneGeometryElement, IParameterizedGeometryElement
{
    private static readonly PortId DriveIn = new("DriveIn");
    private static readonly PortId Drive = new("Drive");
    private static readonly ParameterId Length = new("length");
    private static readonly ParameterId Width = new("width");
    private const float DefaultLength = 3f;
    private const float DefaultWidth = 1.2f;
    private const float EndInset = .15f;
    private const float WheelReach = .18f;
    private const float RollerRadius = .16f;
    /// <summary>How much longer a roller is than the belt is wide.</summary>
    private const float RollerOverhang = .1f;
    private const float RollerMassPerMetre = .5f / (DefaultWidth + RollerOverhang);

    public ElementPresentation Presentation => new(.85f, PresentationAxes.XZ,
        [new("Visual/PulleyOut", PresentationProperty.LocalRotationZ, PresentationDriver.CommittedRevoluteAngle,
            PresentationValueMapping.Identity, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f,
            Actuator: new(CoordinateKind.Revolute, 0))], [new("Visual/Roller", new PackageBodyIndex(1), Vector3.Zero)], [],
        [
            new("Visual/Visual_Carrier", PresentationProperty.ScaleX, "length", 1f / DefaultLength, 0f),
            new("Visual/Visual_Carrier", PresentationProperty.ScaleZ, "width", 1f / DefaultWidth, 0f),
            new("Visual/Visual_RailA", PresentationProperty.ScaleX, "length", 1f / DefaultLength, 0f),
            new("Visual/Visual_RailA", PresentationProperty.LocalZ, "width", -.5f, 0f),
            new("Visual/Visual_RailB", PresentationProperty.ScaleX, "length", 1f / DefaultLength, 0f),
            new("Visual/Visual_RailB", PresentationProperty.LocalZ, "width", .5f, 0f),
            new("Visual/Visual_IdleRoller", PresentationProperty.LocalX, "length", .5f, -EndInset),
            new("Visual/Visual_IdleRoller", PresentationProperty.ScaleY, "width", 1f / (DefaultWidth + RollerOverhang), RollerOverhang / (DefaultWidth + RollerOverhang)),
            new("Visual/Visual_SupportA", PresentationProperty.LocalX, "length", -.5f, EndInset),
            new("Visual/Visual_SupportA", PresentationProperty.ScaleZ, "width", 1f / DefaultWidth, 0f),
            new("Visual/Visual_SupportB", PresentationProperty.LocalX, "length", .5f, -EndInset),
            new("Visual/Visual_SupportB", PresentationProperty.ScaleZ, "width", 1f / DefaultWidth, 0f),
            new("Visual/Roller/Visual_Roller", PresentationProperty.ScaleY, "width", 1f / (DefaultWidth + RollerOverhang), RollerOverhang / (DefaultWidth + RollerOverhang)),
            new("Visual/Roller/PulleyIn", PresentationProperty.LocalZ, "width", .5f, WheelReach),
            new("Visual/PulleyOut", PresentationProperty.LocalX, "length", .5f, -EndInset),
            new("Visual/PulleyOut", PresentationProperty.LocalZ, "width", .5f, WheelReach)
        ],
        new(new(DefaultLength, .6f, DefaultWidth), new(.25f, 0f, 0f), new(.1f, 0f, 0f),
            [new("length", PresentationAxes.X), new("width", PresentationAxes.Z)]));

    public ElementMetadata Metadata => new(
        Id: "conveyor",
        Category: ElementCategory.Motion,
        DisplayName: "Conveyor belt",
        Description: "Carries what lies on it while a belt turns it. It can pass the turning on to another part. A Reverse gear in between makes it run the other way.",
        Color: new(0.84f, 0.61f, 0.28f, 1f),
        PaletteOrder: 37,
        IconPath: "res://elements/Conveyor/icon.svg",
        ScenePath: "res://elements/Conveyor/conveyor.tscn",
        Parameters:
        [
            new("length", "Length", ParameterUnit.Metre, ParameterKind.Real, Minimum: 1.0f, Maximum: 10.0f, Default: 3.0f, Options: []),
            new("width", "Width", ParameterUnit.Metre, ParameterKind.Real, Minimum: 0.6f, Maximum: 4.0f, Default: 1.2f, Options: []),
            new("surface_per_radian", "Belt per turn", ParameterUnit.MetrePerRadian, ParameterKind.Real, Minimum: 0.1f, Maximum: 5.0f, Default: 0.6666667f, Options: [])
        ]);

    public ElementFootprint Footprint => new(Bodies: 2, MovingBodies: 1, PrismaticConstraints: 0, RevoluteConstraints: 1);

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(DriveIn, SimulationDomain.Mechanical, PortDirection.Input, PortRole.DriveIn, new("Turning in"), null,
            new Vector3(-1.35f, -.07f, .78f), Vector3.UnitZ,
            Coordinate: new CoordinateReference(CoordinateKind.Revolute, 0), CoordinatePerRadian: 1f,
            MechanicalRim: new(new(0), new(-1.35f, -.07f, .78f), Quaternion.Identity, .22f, 1f)),
        new(Drive, SimulationDomain.Mechanical, PortDirection.Output, PortRole.Drive, new("Turning out"), null,
            new Vector3(1.35f, -.07f, .78f), Vector3.UnitZ,
            Coordinate: new CoordinateReference(CoordinateKind.Revolute, 0), CoordinatePerRadian: 1f,
            MechanicalRim: new(new(0), new(1.35f, -.07f, .78f), Quaternion.Identity, .22f, 1f))
    ];

    /// <summary>Colliders of the carrier: 0 belt, 1 and 2 rails, 3 idle roller, 4 and 5 supports, 6 output wheel. Of the roller's body:
    /// 0 roller, 1 input wheel.</summary>
    public IReadOnlyList<GeometryParameterBinding> GeometryBindings =>
    [
        new(GeometryTarget.ForCollider(0), GeometryComponent.HalfExtentX, Length, .5f, 0f),
        new(GeometryTarget.ForCollider(0), GeometryComponent.HalfExtentZ, Width, .5f, 0f),
        new(GeometryTarget.ForCollider(1), GeometryComponent.HalfExtentX, Length, .5f, 0f),
        new(GeometryTarget.ForCollider(1), GeometryComponent.OffsetZ, Width, -.5f, 0f),
        new(GeometryTarget.ForCollider(2), GeometryComponent.HalfExtentX, Length, .5f, 0f),
        new(GeometryTarget.ForCollider(2), GeometryComponent.OffsetZ, Width, .5f, 0f),
        new(GeometryTarget.ForCollider(3), GeometryComponent.OffsetX, Length, .5f, -EndInset),
        new(GeometryTarget.ForCollider(3), GeometryComponent.HalfExtentY, Width, .5f, RollerOverhang / 2f),
        new(GeometryTarget.ForCollider(4), GeometryComponent.OffsetX, Length, -.5f, EndInset),
        new(GeometryTarget.ForCollider(4), GeometryComponent.HalfExtentZ, Width, .4f, 0f),
        new(GeometryTarget.ForCollider(5), GeometryComponent.OffsetX, Length, .5f, -EndInset),
        new(GeometryTarget.ForCollider(5), GeometryComponent.HalfExtentZ, Width, .4f, 0f),
        new(GeometryTarget.ForCollider(6), GeometryComponent.OffsetX, Length, .5f, -EndInset),
        new(GeometryTarget.ForCollider(6), GeometryComponent.OffsetZ, Width, .5f, WheelReach),
        new(GeometryTarget.ForCollider(0, body: 1), GeometryComponent.HalfExtentY, Width, .5f, RollerOverhang / 2f),
        new(GeometryTarget.ForCollider(1, body: 1), GeometryComponent.OffsetZ, Width, .5f, WheelReach),
        new(GeometryTarget.ForHinge(0), GeometryComponent.OffsetX, Length, -.5f, EndInset),
        new(GeometryTarget.ForPort(DriveIn), GeometryComponent.OffsetX, Length, -.5f, EndInset),
        new(GeometryTarget.ForPort(DriveIn), GeometryComponent.OffsetZ, Width, .5f, WheelReach),
        new(GeometryTarget.ForRim(DriveIn), GeometryComponent.OffsetX, Length, -.5f, EndInset),
        new(GeometryTarget.ForRim(DriveIn), GeometryComponent.OffsetZ, Width, .5f, WheelReach),
        new(GeometryTarget.ForPort(Drive), GeometryComponent.OffsetX, Length, .5f, -EndInset),
        new(GeometryTarget.ForPort(Drive), GeometryComponent.OffsetZ, Width, .5f, WheelReach),
        new(GeometryTarget.ForRim(Drive), GeometryComponent.OffsetX, Length, .5f, -EndInset),
        new(GeometryTarget.ForRim(Drive), GeometryComponent.OffsetZ, Width, .5f, WheelReach)
    ];

    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0.05f, 0.3f, 0f, 0.1f)),
        new("Visual/Roller", new(0.05f, 0.3f, 0f, 0.1f))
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
            BaseFrame: new(new Vector3(-1.35f, -.07f, 0f), Quaternion.Identity),
            MovingFrame: new(Vector3.Zero, Quaternion.Identity),
            LowerLimit: -MathF.PI,
            UpperLimit: MathF.PI,
            Travel: RevoluteTravel.Continuous,
            Stiffness: MechanicalValue.Fixed(0f),
            Damping: MechanicalValue.Fixed(0f),
            FrictionTorque: MechanicalValue.Fixed(0.02f),
            InitialAngle: MechanicalValue.Fixed(0f),
            BodiesCollide: false,
            MovingBody: new(
                MassFrame: new(
                    BodyMassSourceDeclaration.Declared(
                        new(Width, RollerMassPerMetre * RollerOverhang, RollerMassPerMetre, 0f, 0f),
                        PrincipalMomentDeclaration.FromPolynomial(new(TransverseMoment, AxialMoment, TransverseMoment))),
                    MassVector.Constant(Vector3.Zero),
                    new Quaternion(MathF.Sqrt(.5f), 0f, 0f, MathF.Sqrt(.5f)),
                    MassScalar.Constant(0f),
                    WorldAccelerationDeclaration.Constant(new(0f, -9.81f, 0f)))),
            Drive: null)
    ];

    // A solid cylinder of length l = width + overhang and mass k·l: ½·k·l·r² about its axis and k·l·(3r² + l²)/12 across it.
    private static MassScalar AxialMoment => new(Width,
        RollerMassPerMetre * RollerRadius * RollerRadius / 2f * RollerOverhang,
        RollerMassPerMetre * RollerRadius * RollerRadius / 2f, 0f, 0f);
    private static MassScalar TransverseMoment => new(Width,
        RollerMassPerMetre / 12f * RollerOverhang * (3f * RollerRadius * RollerRadius + RollerOverhang * RollerOverhang),
        RollerMassPerMetre / 12f * (3f * RollerRadius * RollerRadius + 3f * RollerOverhang * RollerOverhang),
        RollerMassPerMetre / 12f * 3f * RollerOverhang,
        RollerMassPerMetre / 12f);

    public IReadOnlyList<DrivenSurfaceDescriptor> DrivenSurfaces =>
    [
        new(Id: new(1), Carrier: new(0), Collider: new(0), Face: BoxFace.PositiveY,
            Source: new(CoordinateKind.Revolute, 0), LocalDirection: Vector3.UnitX,
            TravelPerRadian: MechanicalValue.FromParameter("surface_per_radian"))
    ];
}
