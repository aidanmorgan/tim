using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.PoweredGate;

/// <summary>The scene-owned frame and blade, with declared material, mass and fixed prismatic slider values. The frame's colliders: the
/// sleeve tube, solid from the 0.65 m bore to the drawn 0.70 m; the two collar tubes at its mouths, solid from the bore to 0.78 m; the
/// motor housing above it; the two blade rails; and the PowerIn socket and indicator spheres.</summary>
public sealed class PoweredGateElementDeclaration : ISliderElement, ISupplyElement, ISceneGeometryElement, ISnapSocketElement
{
    private static readonly PortId PowerIn = new("PowerIn");
    /// <summary>The lamp is slate without power, cyan with power and ochre when the blade is blocked. Cyan does not say that the gate is
    /// open: a weak battery supplies the drive and does not lift the blade.</summary>
    public ElementPresentation Presentation => new(1.5f, PresentationAxes.None,
        [
            new("Visual/Visual_Indicator", PresentationProperty.AlbedoRed, PresentationDriver.CommittedActuatorState, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, Actuator: new(CoordinateKind.Prismatic, 0), StateValues: new(85f / 255f, 102f / 255f, 232f / 255f)),
            new("Visual/Visual_Indicator", PresentationProperty.AlbedoGreen, PresentationDriver.CommittedActuatorState, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, Actuator: new(CoordinateKind.Prismatic, 0), StateValues: new(101f / 255f, 184f / 255f, 183f / 255f)),
            new("Visual/Visual_Indicator", PresentationProperty.AlbedoBlue, PresentationDriver.CommittedActuatorState, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, Actuator: new(CoordinateKind.Prismatic, 0), StateValues: new(115f / 255f, 201f / 255f, 100f / 255f))
        ], [new("Visual/Blade", new PackageBodyIndex(1), Vector3.Zero)], [], []);

    public ElementMetadata Metadata => new(
        Id: "powered_gate",
        Category: ElementCategory.Motion,
        DisplayName: "Powered gate",
        Description: "Electricity retracts the gold shutter. Without power it returns closed, stopping if a ball blocks its path. Its mouths snap to tubes.",
        Color: new(0.97f, 0.796f, 0.322f, 1f),
        PaletteOrder: 20,
        IconPath: "res://elements/PoweredGate/icon.svg",
        ScenePath: "res://elements/PoweredGate/powered_gate.tscn",
        Parameters: []);

    public ElementFootprint Footprint => new(Bodies: 2, MovingBodies: 1, PrismaticConstraints: 1, RevoluteConstraints: 0);

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new Vector3(0f, 1.65f, .92f), Vector3.UnitZ)
    ];

    /// <summary>The frame and the blade both take the gate's documented contact material (CAT-051 §2): restitution 0.1, friction 0.3,
    /// threshold 0.1 m/s.</summary>
    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0.1f, 0.3f, 0f, 0.1f)),
        new("Visual/Blade", new(0.1f, 0.3f, 0f, 0.1f))
    ];

    /// <summary>No row produces a slider-limit record yet; the first story with a limit cue adds the kind and its producer.</summary>
    public IReadOnlyList<EventDescriptor> Events => [];

    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical;

    public KinematicMode KinematicMode => KinematicMode.Static;

    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(
        mass: 0f,
        centreOfMass: Vector3.Zero,
        principalMoments: Vector3.Zero,
        principalFrame: Quaternion.Identity,
        linearDrag: 0f,
        gravity: Vector3.Zero);

    /// <summary>The blade slides along the frame's +Y.</summary>
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints =>
    [
        new("slider", Vector3.Zero, Quaternion.Identity, Vector3.UnitY)
    ];

    /// <summary>The blade on its 14 N/m, 4 N·s/m return spring (the fail-closed law, CAT-051 Q1), and the supplied drive that opens it
    /// to the full 1.55 m stroke: at most 2.8 m/s on a 14 m/s² stopping profile, 60 N and 120 W (CAT-051 §2).</summary>
    public IReadOnlyList<PrismaticSliderDescriptor> Sliders =>
    [
        new(new(Vector3.Zero, Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity),
            MechanicalValue.Fixed(0f), MechanicalValue.Fixed(1.55f), MechanicalValue.Fixed(14f), MechanicalValue.Fixed(4f), MechanicalValue.Fixed(0f), false,
            new(MassFrameDeclaration.Constant(1f, Vector3.Zero,
                new Vector3((.72f * .72f + .72f * .72f) / 3f,
                    (.06f * .06f + .72f * .72f) / 3f, (.06f * .06f + .72f * .72f) / 3f),
                Quaternion.Identity, 0f, new Vector3(0f, -9.81f, 0f))),
            new(Target: MechanicalValue.Fixed(1.55f), MaxSpeed: MechanicalValue.Fixed(2.8f), StoppingAcceleration: MechanicalValue.Fixed(14f),
                MaxEffort: MechanicalValue.Fixed(60f), MaxPower: MechanicalValue.Fixed(120f)))
    ];

    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyConsumerDescriptor(new("consumer"), [new SupplyDriveTarget(new(CoordinateKind.Prismatic, 0))])], [],
        [new(PowerIn, new(new("consumer"), SupplyTerminal.PowerIn))]);

    /// <summary>Both sleeve mouths join a compatible tube mouth within 0.45 m and 20°.</summary>
    public IReadOnlyList<SnapSocketDescriptor> SnapSockets =>
        [new(new("start"), SnapSocketKind.Joinable, .45f, MathF.PI / 9f), new(new("end"), SnapSocketKind.Joinable, .45f, MathF.PI / 9f)];
    public IReadOnlyList<SocketParameterBinding> SocketBindings => [];
}
