using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Elements.Fan;

public sealed class FanElementDeclaration : IHingeElement, IEnergyStoreElement, IAirflowSourceElement,
    ISupplyElement, ISignalElement, ISceneGeometryElement
{
    private static readonly PortId DriveIn = new("DriveIn");
    private static readonly PortId ActivationIn = new("ActivationIn");
    private static readonly PortId PowerIn = new("PowerIn");
    private enum SupplyMode { SelfContained, Electrical, Shaft }
    /// <summary>What the player reads: the words of the tools that bring the power.</summary>
    private static string Label(SupplyMode mode) => mode switch
    {
        SupplyMode.SelfContained => "Its own power",
        SupplyMode.Electrical => "Power",
        SupplyMode.Shaft => "Belt",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a way to run a fan.")
    };
    private static ChoicePredicate Select(SupplyMode mode) => new(new("supply"), (int)mode);
    private static readonly Quaternion AxisFrame = new(0, MathF.Sqrt(.5f), 0, MathF.Sqrt(.5f));

    public ElementMetadata Metadata => new(Id: "fan", ElementCategory.Power, "Fan",
        "Blows along its arrow and pushes light things. It runs by itself, or set it to run on power or a belt. Anything solid in the way stops the wind.",
        new(.4f, 184f / 255f, 201f / 255f, 1), 66, "res://elements/Fan/icon.svg", ScenePath: "res://elements/Fan/fan.tscn",
        [new("supply", "Runs on", ParameterUnit.None, ParameterKind.Choice, 0, 2, 0, [.. Enum.GetValues<SupplyMode>().Select(Label)]),
         new("powered", "Switch", ParameterUnit.None, ParameterKind.Choice, 0, 1, 1, ["Off", "On"]),
         new("force", "Force", ParameterUnit.Newton, ParameterKind.Real, 0, 40, 9, []),
         new("reach", "Reach", ParameterUnit.Metre, ParameterKind.Real, .1f, 12, 5, []),
         new("width", "Width", ParameterUnit.Metre, ParameterKind.Real, .1f, 4, .85f, [])]);
    public ElementFootprint Footprint => new(2, 1, 0, 1);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical | SimulationDomain.Signal;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [new(SimulationEventKind.MemoryChanged, new("enable"))];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
        [new(".", new(1, .3f, 0, .1f)), new("Visual/Hub", new(0, .3f, 0, .1f))];

    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
        [new(new(0), new(Vector3.Zero, AxisFrame), new(Vector3.Zero, AxisFrame), -MathF.PI, MathF.PI,
            RevoluteTravel.Continuous, MechanicalValue.Fixed(0), MechanicalValue.Fixed(0), MechanicalValue.Fixed(0),
            MechanicalValue.Fixed(0), false,
            new(MassFrameDeclaration.Constant(.15f, Vector3.Zero, new(.001176f), Quaternion.Identity, 0, Vector3.Zero)), null)];

    public IReadOnlyList<EnergyStoreDescriptor> EnergyStores =>
        [new(new(1), new(0), EnergyExpression.Direct(MechanicalValue.Fixed(14400)),
            EnergyExpression.Direct(MechanicalValue.Fixed(14400)), MechanicalValue.Fixed(0), Select(SupplyMode.SelfContained))];

    public IReadOnlyList<AirflowSourceDescriptor> AirflowSources =>
        [new(new(1), new(0), Vector3.Zero, Vector3.UnitX,
            // The air leaves through the ring's opening: centreline 0.56 m less the 0.07 m tube.
            MechanicalValue.FromParameter("reach"), MechanicalValue.Fixed(.49f), MechanicalValue.FromParameter("width"), MechanicalValue.Fixed(12),
            MechanicalValue.FromParameter("force"),
            MechanicalValue.Multiply(MechanicalOperand.FromParameter("force", ParameterUnit.Newton),
                MechanicalOperand.Fixed(12, ParameterUnit.MetrePerSecond)),
            [new(new(0), new(0)), new(new(0), new(1)), new(new(0), new(2)), new(new(1), new(0))],
            [new StoredAirflowInput(Select(SupplyMode.SelfContained), new(1)) { Enable = new(new("powered"), new("enable")) },
             new ElectricalAirflowInput(Select(SupplyMode.Electrical), new("consumer")) { Enable = null },
             // Shaft mode delivers the electric jet at its rated shaft speed (ENGINE-ROW-KERNEL coordinator ruling R2, 11 December
             // 2026): P_shaft is the jet's power rating, force × 12 m/s (108 W at the default 9 N), and ω_r = 6 rad/s, the default
             // Motor speed, so τ_max = P_shaft / ω_r = force × 2 m (18 N·m at 9 N). A default Motor at 6 rad/s then pays the full
             // 108 W, today's best Motor-driven jet. ω_r is this package's tuning, retuned in CAT-028's slice.
             new CoordinateAirflowInput(Select(SupplyMode.Shaft), new(CoordinateKind.Revolute, 0), DriveIn, -1,
                 ShaftPower: MechanicalValue.Multiply(MechanicalOperand.FromParameter("force", ParameterUnit.Newton),
                     MechanicalOperand.Fixed(12, ParameterUnit.MetrePerSecond)),
                 RatedShaftSpeed: MechanicalValue.Fixed(6)) { Enable = null }])];

    public IReadOnlyList<PortDescriptor> Ports =>
        [new(ActivationIn, SimulationDomain.Signal, PortDirection.Input, PortRole.ActivationIn,
            new("Start"), PortSignalKind.Pulse, Vector3.Zero, Vector3.UnitX,
            Availability: Select(SupplyMode.SelfContained)),
         new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn,
            new("Power in"), null, new(-.3f, -.55f, 0), -Vector3.UnitX,
            Availability: Select(SupplyMode.Electrical)),
         new(DriveIn, SimulationDomain.Mechanical, PortDirection.Input, PortRole.DriveIn,
            new("Turning in"), null, new(-.7f, 0, 0), -Vector3.UnitX,
            Coordinate: new(CoordinateKind.Revolute, 0), CoordinatePerRadian: -1,
            MechanicalRim: new(new(0), new(-.7f, 0, 0), new(0, -MathF.Sqrt(.5f), 0, MathF.Sqrt(.5f)), .14f, 1),
            Availability: Select(SupplyMode.Shaft))];
    public IReadOnlyList<SignalNodeDescriptor> SignalNodes => [new SignalMemoryDescriptor(new("enable"))];
    public IReadOnlyList<SignalEdge> SignalEdges => [];
    public IReadOnlyList<SignalPortBinding> SignalPorts => [new(ActivationIn, new(new("enable"), SignalTerminal.Set))];
    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyConsumerDescriptor(new("consumer"), [new SupplyContinuousWorkTarget(new(1))])], [],
        [new(PowerIn, new(new("consumer"), SupplyTerminal.PowerIn))]);

    public ElementPresentation Presentation => new(.75f, PresentationAxes.None,
        [FlowBinding(SupplyMode.SelfContained), FlowBinding(SupplyMode.Electrical),
         new("Visual/BladeAxis/Blades", PresentationProperty.LocalRotationZ, PresentationDriver.CommittedRevoluteAngle,
            PresentationValueMapping.Identity, 0, 1, PresentationCurve.Linear, 0, PresentationOverlap.Replace, 0,
            Actuator: new(CoordinateKind.Revolute, 0), Selection: Select(SupplyMode.Shaft))],
        [new("Visual/Hub", new(1), Vector3.Zero)], [], []);

    private static PresentationBinding FlowBinding(SupplyMode mode) =>
        new("Visual/BladeAxis/Blades", PresentationProperty.LocalRotationZ, PresentationDriver.CommittedFlowSpeed,
            PresentationValueMapping.Identity, 0, 1.5f, PresentationCurve.IntegratedRate, 0, PresentationOverlap.Replace, 0,
            Airflow: new(1), Selection: Select(mode));
}
