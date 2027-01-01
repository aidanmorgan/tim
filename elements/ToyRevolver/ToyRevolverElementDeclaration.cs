using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Elements.ToyRevolver;

/// <summary>EL-095: a toy that shoots one ball at a time out of its barrel when a signal comes. It holds its own supply, by default enough
/// for six shots, and charges itself between them. The barrel lies along X with its mouth at +X; the origin is its middle.</summary>
public sealed class ToyRevolverElementDeclaration : IEnergyStoreElement, IChamberRegionElement, IFiniteWorkActuatorElement, ISupplyElement, ISignalElement, ISceneGeometryElement
{
    /// <summary>What one shot passes on to the ball, in joules.</summary>
    private const float Shot = 8f;
    private const int Dots = 6;
    private static readonly PortId ActivationIn = new("ActivationIn");
    private static readonly LocalEnergyStoreId Store = new(1);
    private static readonly LocalSupplyNodeId Magazine = new("magazine"), Charge = new("charge");
    private static readonly SignalNodeId Release = new("release");

    public ElementMetadata Metadata => new(Id: "toy_revolver", ElementCategory.Motion, "Ball blaster",
        "Put one Tennis ball or one Baseball in its barrel. A signal shoots it out. Two balls jam it until you go back to building and take one out. It needs no wire for power: it holds enough for several shots and needs a moment between them.",
        new(.4f, .72f, .79f, 1f), 173, "res://elements/ToyRevolver/icon.svg", ScenePath: "res://elements/ToyRevolver/toy_revolver.tscn",
        [
            new("magazine", "Energy held", ParameterUnit.Joule, ParameterKind.Real, Shot, 98f, 50f, [], ParameterEditorPolicy.Clamp),
            new("charge_power", "Charging power", ParameterUnit.Watt, ParameterKind.Real, 4f, 32f, 16f, [], ParameterEditorPolicy.Clamp),
            new("initial_charge", "Charge at start", ParameterUnit.None, ParameterKind.Real, 0f, 1f, 1f, [], ParameterEditorPolicy.Clamp),
            new("enabled", "Charging", ParameterUnit.None, ParameterKind.Choice, 0f, 1f, 1f, ["Disabled", "Enabled"], RunEdit: ParameterRunEdit.RunControl)
        ]);
    public ElementFootprint Footprint => new(1, 0, 0, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical | SimulationDomain.Signal;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(0f, .3f, 0f, .1f))];

    public IReadOnlyList<EnergyStoreDescriptor> EnergyStores =>
        [new(Store, new(0), EnergyExpression.Direct(MechanicalValue.Fixed(Shot)), EnergyExpression.Direct(MechanicalValue.Fixed(0f)), MechanicalValue.FromParameter("charge_power"))];
    /// <summary>The rear of the barrel, behind which one ball between .45 and .55 m across is held to be loaded.</summary>
    public IReadOnlyList<ChamberRegionDescriptor> ChamberRegions =>
        [new(new(1), new(0), new(0), new(-.22f, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f), ColliderShapeKind.Cylinder, new(.28f, .28f, .28f), BoxFace.PositiveY, .45f, .55f, .001f, 1f)];
    public IReadOnlyList<FiniteWorkActuatorDescriptor> FiniteWorkActuators => [new(new(1), Store, new(1), MechanicalValue.Fixed(12f), .02f)];

    public IReadOnlyList<PortDescriptor> Ports =>
        [new(ActivationIn, SimulationDomain.Signal, PortDirection.Input, PortRole.ActivationIn, new("Fire"), PortSignalKind.Pulse, new(-.4f, -.84f, .175f), Vector3.UnitZ)];
    /// <summary>Its own supply fills the store of the next shot.</summary>
    public SupplyGraphDescriptor SupplyGraph => new(
        [
            new SupplySourceDescriptor(Magazine, new SupplySourceStoreDescriptor(new("magazine"), new("charge_power"), new("initial_charge"), new("enabled"))),
            new SupplyConsumerDescriptor(Charge, [new SupplyEnergyStoreTarget(Store)])
        ],
        [new(new(Magazine, SupplyTerminal.Output), new(Charge, SupplyTerminal.PowerIn))], []);
    public IReadOnlyList<SignalNodeDescriptor> SignalNodes => [new SignalPhysicalRequestDescriptor(Release, LocalPhysicalRequestTarget.ForActuator(new(1)), PhysicalRequestOperation.Release)];
    public IReadOnlyList<SignalEdge> SignalEdges => [];
    public IReadOnlyList<SignalPortBinding> SignalPorts => [new(ActivationIn, new(Release, SignalTerminal.Input))];
    public IReadOnlyList<EventDescriptor> Events => [new(SimulationEventKind.FiniteWorkReleased, FiniteWork: new(1)), new(SimulationEventKind.ElectricalPowered)];

    /// <summary>The six dots on the grip go out one after another as the supply runs down; the lamp is blue with a ball in the barrel and gold
    /// when it is ready to shoot; the trigger moves with each shot.</summary>
    public ElementPresentation Presentation => new(.9f, PresentationAxes.None,
    [
        .. Enumerable.Range(0, Dots).SelectMany(Dot),
        Lamp(PresentationProperty.AlbedoRed, 85f / 255f, 102f / 255f, 247f / 255f),
        Lamp(PresentationProperty.AlbedoGreen, 101f / 255f, 184f / 255f, 203f / 255f),
        Lamp(PresentationProperty.AlbedoBlue, 115f / 255f, 201f / 255f, 82f / 255f),
        new("Visual/Trigger", PresentationProperty.LocalX, PresentationDriver.Event, PresentationValueMapping.Identity, -.2f, -.26f,
            PresentationCurve.SmoothRiseFall, .53f, PresentationOverlap.HyperbolicTangentSum, 0f, Event: SimulationEventKind.FiniteWorkReleased, FiniteWork: new(1),
            ImpulsePeak: new(.08f / .53f), ImpulseVisibility: AnimationImpulseVisibility.DeferUntilVisible, ImpulseTiming: AnimationImpulseTiming.EventTimeRetainFirstFrame)
    ], [], [], []);

    /// <summary>A dot stands for 16% of all the energy that the blaster can hold: one shot of 8 J at the default 50 J, more or less than one at
    /// another setting.</summary>
    private static IEnumerable<PresentationBinding> Dot(int index) =>
    [
        Dot(index, PresentationProperty.AlbedoRed, 85f / 255f, 247f / 255f),
        Dot(index, PresentationProperty.AlbedoGreen, 101f / 255f, 203f / 255f),
        Dot(index, PresentationProperty.AlbedoBlue, 115f / 255f, 82f / 255f)
    ];
    private static PresentationBinding Dot(int index, PresentationProperty property, float slate, float gold) => new($"Visual/Dot{index}", property,
        PresentationDriver.CommittedCharge, PresentationValueMapping.Identity, slate, gold, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, (index + 1) * .16f, SupplyNode: Magazine);
    private static PresentationBinding Lamp(PresentationProperty property, float slate, float cyan, float gold) => new("Visual/Lamp", property,
        PresentationDriver.CommittedFiniteWorkState, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f,
        FiniteWork: new(1), FiniteWorkValues: new(slate, slate, cyan, gold, slate, slate));
}
