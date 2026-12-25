using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Elements.PressurePlate;

public sealed class PressurePlateElementDeclaration : IMechanicalElement, ISupplyElement, ISignalElement, ISceneGeometryElement
{
    private static readonly PortId PowerIn = new("PowerIn");
    private static readonly PortId ActivationOut = new("ActivationOut");
    private static readonly PortId Supply = new("Supply");
    public ElementPresentation Presentation => new(1.5f, PresentationAxes.None,
        [
            new("Visual/Stud_0", PresentationProperty.AlbedoRed, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(85f / 255f, 74f / 255f, 232f / 255f)),
            new("Visual/Stud_0", PresentationProperty.AlbedoGreen, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(101f / 255f, 171f / 255f, 183f / 255f)),
            new("Visual/Stud_0", PresentationProperty.AlbedoBlue, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(115f / 255f, 148f / 255f, 100f / 255f)),
            new("Visual/Stud_1", PresentationProperty.AlbedoRed, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(85f / 255f, 74f / 255f, 232f / 255f)),
            new("Visual/Stud_1", PresentationProperty.AlbedoGreen, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(101f / 255f, 171f / 255f, 183f / 255f)),
            new("Visual/Stud_1", PresentationProperty.AlbedoBlue, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(115f / 255f, 148f / 255f, 100f / 255f)),
            new("Visual/Stud_2", PresentationProperty.AlbedoRed, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(85f / 255f, 74f / 255f, 232f / 255f)),
            new("Visual/Stud_2", PresentationProperty.AlbedoGreen, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(101f / 255f, 171f / 255f, 183f / 255f)),
            new("Visual/Stud_2", PresentationProperty.AlbedoBlue, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(115f / 255f, 148f / 255f, 100f / 255f)),
            new("Visual/Stud_3", PresentationProperty.AlbedoRed, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(85f / 255f, 74f / 255f, 232f / 255f)),
            new("Visual/Stud_3", PresentationProperty.AlbedoGreen, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(101f / 255f, 171f / 255f, 183f / 255f)),
            new("Visual/Stud_3", PresentationProperty.AlbedoBlue, PresentationDriver.CommittedContactLoadPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: new("signal"), StateValues: new(115f / 255f, 148f / 255f, 100f / 255f))
        ], [], [], []);

    public ElementMetadata Metadata => new(
        Id: "pressure_plate",
        Category: ElementCategory.Control,
        DisplayName: "Pressure plate",
        Description: "Senses resting mass on its top plate. Closes an internal electrical circuit while its threshold mass is met.",
        Color: new(0.91f, 0.72f, 0.39f, 1f),
        PaletteOrder: 21,
        IconPath: "res://elements/PressurePlate/icon.svg",
        ScenePath: "res://elements/PressurePlate/pressure_plate.tscn",
        Parameters:
        [
            new("minimum_mass", "Lightest load", ParameterUnit.Kilogram, ParameterKind.Real, Minimum: 0.1f, Maximum: 16f, Default: 0.5f, Options: [])
        ]);

    public ElementFootprint Footprint => new(Bodies: 1, MovingBodies: 0, PrismaticConstraints: 0, RevoluteConstraints: 0);

    /// <summary>Story 9R.5 D3/D4: the level ActivationOut on the +Z edge, level with the supply sockets, precedes Supply.</summary>
    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new Vector3(-1.18f, -.08f, 0f), -Vector3.UnitX),
        new(ActivationOut, SimulationDomain.Signal, PortDirection.Output, PortRole.ActivationOut, new("Signal out"), PortSignalKind.Level, new Vector3(0f, -.08f, 1.18f), Vector3.UnitZ),
        new(Supply, SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Power out"), null, new Vector3(1.18f, -.08f, 0f), Vector3.UnitX)
    ];

    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0.1f, 0.3f, 0f, 0.1f))
    ];

    public IReadOnlyList<EventDescriptor> Events => [new(SimulationEventKind.LevelChanged,new("signal"))];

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


    /// <summary>CAT-052 §2: the top face (baked collider 1) senses resting mass along its +Y normal (alignment 1 − 10⁻⁶, contact distance
    /// 10⁻⁴ m, z margin 10⁻⁶ m) against <c>minimum_mass</c>; the level is held 0.1 s after the last qualifying contact (Q3).</summary>
    public IReadOnlyList<SignalNodeDescriptor> SignalNodes =>
    [
        new SignalThresholdDescriptor(new("signal"), new ContactLoadObservation(new(0), 1, Vector3.UnitY, 1f - 1e-6f, 1e-4f, 1e-6f, [1, 7]),
            ThresholdSense.AtOrAbove, MechanicalValue.FromParameter("minimum_mass"), ThresholdLevel.OfOn(1f), ReleaseHold: MechanicalValue.Fixed(.1f))
    ];
    public IReadOnlyList<SignalEdge> SignalEdges => [];
    public IReadOnlyList<SignalPortBinding> SignalPorts =>
    [
        new(ActivationOut, new(new("signal"), SignalTerminal.Output))
    ];
}
