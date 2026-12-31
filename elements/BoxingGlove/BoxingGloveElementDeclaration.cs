using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Elements.BoxingGlove;

/// <summary>EL-237: a glove on a sprung slider that one activation throws out for a timed window.</summary>
public sealed class BoxingGloveElementDeclaration : ISliderElement, ISupplyElement, ISignalElement, ISceneGeometryElement, IClippedExtrusionElement
{
    private const float Mass = 1f, Effort = 160f;
    private static readonly PortId PowerIn = new("PowerIn"), ActivationIn = new("ActivationIn");
    private static readonly SignalNodeId Strike = new("strike");
    private static readonly LocalSupplyNodeId Window = new("window"), Drive = new("drive");
    private static readonly CoordinateReference Slide = new(CoordinateKind.Prismatic, 0);
    // The slider's axis is its frame's Y; this turns it to the part's +X.
    private static readonly Quaternion Axis = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);

    public ElementMetadata Metadata => new(Id: "boxing_glove", ElementCategory.Power, "Boxing glove",
        "When it gets a signal, the glove shoots out, stays out for the set time, and a spring pulls it back. New signals count only after that time. It also needs power: a stronger Battery gives a faster punch.",
        new(.851f, .42f, .345f, 1f), 309, "res://elements/BoxingGlove/icon.svg", ScenePath: "res://elements/BoxingGlove/boxing_glove.tscn",
        [new("reach", "Reach", ParameterUnit.Metre, ParameterKind.Real, .3f, 1.2f, .8f, []),
         new("punch_speed", "Punch speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, 2f, 8f, 4f, []),
         new("cooldown_seconds", "Time held out", ParameterUnit.Second, ParameterKind.Real, .3f, 5f, .6f, [])]);
    public ElementFootprint Footprint => new(2, 1, 1, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical | SimulationDomain.Signal;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Glove", new(.4f, .4f, 0f, .1f))];

    /// <summary>The spring brings the glove home; the drive outpulls it at every reach. A counterweight in the housing balances the glove along
    /// the arm, so the moving mass is both of them and gravity pulls it neither way, whichever way the glove points.</summary>
    public IReadOnlyList<PrismaticSliderDescriptor> Sliders =>
    [
        new(new(new(.96f, 0, 0), Axis), new(Vector3.Zero, Axis),
            MechanicalValue.Fixed(0f), MechanicalValue.FromParameter("reach"), MechanicalValue.Fixed(10f), MechanicalValue.Fixed(1f), MechanicalValue.Fixed(0f), false,
            new(MassFrameDeclaration.Constant(Mass, new(-.085f, 0, .01f), new(.0315f, .0535f, .0519f), Quaternion.Identity, 0f, Vector3.Zero)),
            new(MechanicalValue.FromParameter("reach"), MechanicalValue.FromParameter("punch_speed"), MechanicalValue.Fixed(100f), MechanicalValue.Fixed(Effort),
                MechanicalValue.Multiply(MechanicalOperand.Fixed(Effort, ParameterUnit.Newton),
                    MechanicalOperand.FromParameter("punch_speed", ParameterUnit.MetrePerSecond))))
    ];
    public IReadOnlyList<ClippedExtrusionDescriptor> Extrusions => [new(Slide, new(1), new(0), new(1), -.56f, 0f, new(.06f))];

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

    /// <summary>The bar is the time left; the lamp is gold only while the glove is driven, so a glove without power counts but stays dark.</summary>
    public ElementPresentation Presentation => new(1f, PresentationAxes.None,
        [Bound("Visual/Remaining", PresentationProperty.ScaleX, PresentationDriver.CommittedTimerRemaining, .001f, 1f, signal: Strike),
         Bound("Visual/Remaining", PresentationProperty.Visible, PresentationDriver.CommittedTimerActive, 0f, 1f, signal: Strike),
         Bound("Visual/Indicator", PresentationProperty.AlbedoRed, PresentationDriver.CommittedActuatorDrive, .333f, .969f, actuator: Slide),
         Bound("Visual/Indicator", PresentationProperty.AlbedoGreen, PresentationDriver.CommittedActuatorDrive, .396f, .796f, actuator: Slide),
         Bound("Visual/Indicator", PresentationProperty.AlbedoBlue, PresentationDriver.CommittedActuatorDrive, .451f, .322f, actuator: Slide)],
        [new("Visual/Glove", new(1), Vector3.Zero)],
        [new("Visual/Glove", Vector3.Zero, "Visual/Arm", new(.4f, 0, 0), .56f)], []);

    private static PresentationBinding Bound(string node, PresentationProperty property, PresentationDriver driver, float ready, float active,
        SignalNodeId? signal = null, CoordinateReference? actuator = null) =>
        new(node, property, driver, PresentationValueMapping.Identity, ready, active, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f, SignalNode: signal, Actuator: actuator);
}
