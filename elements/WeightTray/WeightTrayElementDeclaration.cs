using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Elements.WeightTray;

/// <summary>The Weight tray (EL-059): a rimmed pan on a pedestal. It senses the resting mass on its pan by the contact-load rule of the
/// Pressure plate and switches a circuit when the mass reaches its minimum. The rim keeps rolling cargo in the pan.</summary>
public sealed class WeightTrayElementDeclaration : IMechanicalElement, ISupplyElement, ISignalElement, ISceneGeometryElement
{
    private static readonly PortId PowerIn = new("PowerIn");
    private static readonly PortId ActivationOut = new("ActivationOut");
    private static readonly PortId Supply = new("Supply");

    /// <summary>The gauge is slate when the pan is empty, ochre when its load is short and green when it is met. Gold cannot be told from ochre
    /// in the workshop's light.</summary>
    public ElementPresentation Presentation => new(1.1f, PresentationAxes.None,
        [
            new("Visual/Gauge", PresentationProperty.AlbedoRed, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(85f / 255f, 74f / 255f, 232f / 255f)),
            new("Visual/Gauge", PresentationProperty.AlbedoGreen, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(101f / 255f, 171f / 255f, 183f / 255f)),
            new("Visual/Gauge", PresentationProperty.AlbedoBlue, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(115f / 255f, 148f / 255f, 100f / 255f))
        ], [], [], []);

    public ElementMetadata Metadata => new(
        Id: "weight_tray",
        Category: ElementCategory.Control,
        DisplayName: "Weight tray",
        Description: "Holds what lands in its pan. While the load is heavy enough, it gives a signal and lets power through.",
        Color: new(0.91f, 0.72f, 0.39f, 1f),
        PaletteOrder: 402,
        IconPath: "res://elements/WeightTray/icon.svg",
        ScenePath: "res://elements/WeightTray/weight_tray.tscn",
        Parameters:
        [
            new("minimum_mass", "Lightest load", ParameterUnit.Kilogram, ParameterKind.Real, Minimum: 0.1f, Maximum: 16f, Default: 2f, Options: [])
        ]);

    public ElementFootprint Footprint => new(Bodies: 1, MovingBodies: 0, PrismaticConstraints: 0, RevoluteConstraints: 0);

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new Vector3(-.575f, -.12f, 0f), -Vector3.UnitX),
        new(ActivationOut, SimulationDomain.Signal, PortDirection.Output, PortRole.ActivationOut, new("Signal out"), PortSignalKind.Level, new Vector3(0f, -.12f, .575f), Vector3.UnitZ),
        new(Supply, SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Power out"), null, new Vector3(.575f, -.12f, 0f), Vector3.UnitX)
    ];

    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0.1f, 0.3f, 0f, 0.1f))
    ];

    public IReadOnlyList<EventDescriptor> Events => [new(SimulationEventKind.LevelChanged, new("signal"))];

    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical | SimulationDomain.Signal;

    public KinematicMode KinematicMode => KinematicMode.Static;

    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(
        mass: 0f,
        centreOfMass: Vector3.Zero,
        principalMoments: Vector3.Zero,
        principalFrame: Quaternion.Identity,
        linearDrag: 0f,
        gravity: Vector3.Zero);

    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];

    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyContactDescriptor(new("contact"), new SignalStateContactControl(new("signal"), SignalContactState.Asserted))], [],
        [
            new(PowerIn, new(new("contact"), SupplyTerminal.PowerIn)),
            new(Supply, new(new("contact"), SupplyTerminal.Output))
        ]);

    /// <summary>The pan's top face (collider 1) senses resting mass along its +Y normal. It names no other collider, so nothing resting on the rim counts.
    /// The level is held 0.1 s after the last qualifying contact, as on the Pressure plate.</summary>
    public IReadOnlyList<SignalNodeDescriptor> SignalNodes =>
    [
        new SignalThresholdDescriptor(new("signal"), new ContactLoadObservation(new(0), 1, Vector3.UnitY, 1f - 1e-6f, 1e-4f, 1e-6f, [1]),
            ThresholdSense.AtOrAbove, MechanicalValue.FromParameter("minimum_mass"), ThresholdLevel.OfOn(1f), ReleaseHold: MechanicalValue.Fixed(.1f))
    ];
    public IReadOnlyList<SignalEdge> SignalEdges => [];
    public IReadOnlyList<SignalPortBinding> SignalPorts =>
    [
        new(ActivationOut, new(new("signal"), SignalTerminal.Output))
    ];
}
