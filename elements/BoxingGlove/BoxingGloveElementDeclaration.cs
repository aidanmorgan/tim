using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Elements.BoxingGlove;

/// <summary>EL-237: a glove on a sprung slider that one activation throws out for a timed window.</summary>
public sealed class BoxingGloveElementDeclaration : ISliderElement, ISupplyElement, ISignalElement, ISceneGeometryElement, IClippedExtrusionElement
{
    private const float Mass = .5f, Radius = .28f, Effort = 80f;
    private static readonly PortId PowerIn = new("PowerIn"), ActivationIn = new("ActivationIn");
    private static readonly SignalNodeId Strike = new("strike");
    private static readonly LocalSupplyNodeId Window = new("window"), Drive = new("drive");
    private static readonly CoordinateReference Slide = new(CoordinateKind.Prismatic, 0);
    // The slider's axis is its frame's Y; this turns it to the part's +X.
    private static readonly Quaternion Axis = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);

    public ElementMetadata Metadata => new(Id: "boxing_glove", ElementCategory.Power, "Boxing glove",
        "One activation throws the glove out and holds it there for the cooldown; then a spring brings it home. It ignores activations until it is ready again.",
        new(.851f, .42f, .345f, 1f), 309, "res://elements/BoxingGlove/icon.svg", ScenePath: "res://elements/BoxingGlove/boxing_glove.tscn",
        [new("reach", "Reach", ParameterUnit.Metre, ParameterKind.Real, .3f, 1.2f, .8f, []),
         new("punch_speed", "Punch speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, 2f, 8f, 3f, []),
         new("cooldown_seconds", "Time between punches", ParameterUnit.Second, ParameterKind.Real, .3f, 5f, .6f, [])]);
    public ElementFootprint Footprint => new(2, 1, 1, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical | SimulationDomain.Signal;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Glove", new(.2f, .4f, 0f, .1f))];

    /// <summary>The spring brings the glove home; the drive outpulls it at every reach.</summary>
    public IReadOnlyList<PrismaticSliderDescriptor> Sliders =>
    [
        new(new(new(.7f, 0, 0), Axis), new(Vector3.Zero, Axis),
            MechanicalValue.Fixed(0f), MechanicalValue.FromParameter("reach"), MechanicalValue.Fixed(30f), MechanicalValue.Fixed(4f), MechanicalValue.Fixed(0f), false,
            new(MassFrameDeclaration.Constant(Mass, Vector3.Zero, new(.4f * Mass * Radius * Radius), Quaternion.Identity, 0f, new(0, -9.81f, 0))),
            new(MechanicalValue.FromParameter("reach"), MechanicalValue.FromParameter("punch_speed"), MechanicalValue.Fixed(60f), MechanicalValue.Fixed(Effort),
                MechanicalValue.Multiply(MechanicalOperand.Fixed(Effort, ParameterUnit.Newton),
                    MechanicalOperand.FromParameter("punch_speed", ParameterUnit.MetrePerSecond))))
    ];
    public IReadOnlyList<ClippedExtrusionDescriptor> Extrusions => [new(Slide, new(1), new(0), new(1), -.3f, 0f, new(.06f))];

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new(-.4f, -.2f, .3f), Vector3.UnitZ),
        new(ActivationIn, SimulationDomain.Signal, PortDirection.Input, PortRole.ActivationIn, new("Punch"), PortSignalKind.Pulse, new(-.4f, .2f, .3f), Vector3.UnitZ)
    ];
    public IReadOnlyList<SignalNodeDescriptor> SignalNodes =>
        [new SignalTimerDescriptor(Strike, new("cooldown_seconds"), TimerCompletionPolicy.Rearm, TimerBoundary.BeforeNetworks, TimerElapsedSignal.None)];
    public IReadOnlyList<SignalEdge> SignalEdges => [];
    public IReadOnlyList<SignalPortBinding> SignalPorts => [new(ActivationIn, new(Strike, SignalTerminal.Input))];
    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyContactDescriptor(Window, new SignalStateContactControl(Strike, SignalContactState.TimerCounting)),
         new SupplyConsumerDescriptor(Drive, [new SupplyDriveTarget(Slide)])],
        [new(new(Window, SupplyTerminal.Output), new(Drive, SupplyTerminal.PowerIn))],
        [new(PowerIn, new(Window, SupplyTerminal.PowerIn))]);

    public ElementPresentation Presentation => new(1f, PresentationAxes.None,
        [Timer("Visual/Remaining", PresentationProperty.ScaleX, PresentationDriver.CommittedTimerRemaining, .001f, 1f),
         Timer("Visual/Remaining", PresentationProperty.Visible, PresentationDriver.CommittedTimerActive, 0f, 1f),
         Timer("Visual/Indicator", PresentationProperty.AlbedoRed, PresentationDriver.CommittedTimerActive, .333f, .969f),
         Timer("Visual/Indicator", PresentationProperty.AlbedoGreen, PresentationDriver.CommittedTimerActive, .396f, .796f),
         Timer("Visual/Indicator", PresentationProperty.AlbedoBlue, PresentationDriver.CommittedTimerActive, .451f, .322f)],
        [new("Visual/Glove", new(1), Vector3.Zero)],
        [new("Visual/Glove", Vector3.Zero, "Visual/Arm", new(.4f, 0, 0), .3f)], []);

    private static PresentationBinding Timer(string node, PresentationProperty property, PresentationDriver driver, float ready, float active) =>
        new(node, property, driver, PresentationValueMapping.Identity, ready, active, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: Strike);
}
