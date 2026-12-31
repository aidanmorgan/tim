using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Elements.MouseMotor;

/// <summary>EL-234: a wheel that a knock on its strike pad sets running for an authored time, on a finite store of the mouse's own stamina.</summary>
public sealed class MouseMotorElementDeclaration : IHingeElement, ISupplyElement, ISignalElement, ISceneGeometryElement, IContactIntegrityElement
{
    private static readonly SignalNodeId Knock = new("knock"), Run = new("run");
    private static readonly LocalSupplyNodeId Stamina = new("stamina"), Running = new("running"), Drive = new("drive");
    private static readonly CoordinateReference Wheel = new(CoordinateKind.Revolute, 0);

    public ElementMetadata Metadata => new(Id: "mouse_motor", ElementCategory.Power, "Mouse motor",
        "A knock on the red roof wakes the mouse, which runs for a set time. A belt takes its turning to another part. It ignores knocks while it runs, and it runs only while its stamina lasts.",
        new(.494f, .737f, .831f, 1f), 307, "res://elements/MouseMotor/icon.svg", ScenePath: "res://elements/MouseMotor/mouse_motor.tscn",
        [new("run_seconds", "Running time", ParameterUnit.Second, ParameterKind.Real, .5f, 12f, 3f, []),
         new("speed", "Speed", ParameterUnit.RadianPerSecond, ParameterKind.Real, 0f, 12f, 6f, []),
         new("trigger_threshold", "Speed to trigger", ParameterUnit.MetrePerSecond, ParameterKind.Real, 0f, 64f, .8f, [], ParameterEditorPolicy.Clamp),
         new("stamina", "Stamina", ParameterUnit.Joule, ParameterKind.Real, 20f, 2000f, 400f, []),
         new("power", "Most power", ParameterUnit.Watt, ParameterKind.Real, 10f, 120f, 48f, []),
         new("initial_charge", "Stamina at start", ParameterUnit.None, ParameterKind.Real, 0f, 1f, 1f, []),
         new("enabled", "Mouse", ParameterUnit.None, ParameterKind.Choice, 0f, 1f, 1f, ["Disabled", "Enabled"], RunEdit: ParameterRunEdit.RunControl)]);
    public ElementFootprint Footprint => new(2, 1, 0, 1);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical | SimulationDomain.Signal;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Wheel", new(0f, .3f, 0f, .1f))];

    /// <summary>The running wheel with its rims, rungs, spokes, axle and belt wheel, one uniform solid of 0.5 kg. Unsupplied, it spins down from
    /// 6 rad/s in about 2.9 s, as the Motor does.</summary>
    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
    [
        new(new(0), new(Vector3.Zero, Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity), -MathF.PI, MathF.PI, RevoluteTravel.Continuous,
            Stiffness: MechanicalValue.Fixed(0f), Damping: MechanicalValue.Fixed(0f), FrictionTorque: MechanicalValue.Fixed(.08f),
            InitialAngle: MechanicalValue.Fixed(0f), BodiesCollide: false,
            new(MassFrameDeclaration.Constant(.5f, new(0, 0, .1348f), new(.041391f, .041617f, .037593f), Quaternion.Identity, 0f, new(0, -9.81f, 0))),
            // Rated at the largest speed the setting admits.
            new(MechanicalValue.FromParameter("speed"), MechanicalValue.Fixed(8f), MechanicalValue.Fixed(12f)))
    ];

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(new("Drive"), SimulationDomain.Mechanical, PortDirection.Output, PortRole.Drive, new("Turning out"), null, new(0, 0, .49f), Vector3.UnitZ,
            Coordinate: Wheel, CoordinatePerRadian: 1f, MechanicalRim: new(new(0), new(0, 0, .46f), Quaternion.Identity, .12f, 1f))
    ];

    /// <summary>The strike pad (the stand's third collider, its roof) reports every separate knock faster than the threshold. The impulse floor
    /// only excludes a touch that carries nothing: the lightest ball, a 0.15 kg Baseball at 0.8 m/s, brings 0.12 N·s.</summary>
    public IReadOnlyList<ContactIntegrityDescriptor> IntegrityObservers =>
        [new(new(1), new(0), ContactOwnerForm.Colliders, [new(2)], MechanicalValue.Fixed(.02f), MechanicalValue.FromParameter("trigger_threshold"),
            IntegrityRepeat.EveryStrike)];
    public IReadOnlyList<EventDescriptor> Events =>
        [new(SimulationEventKind.IntegrityBroken, Integrity: new(1)), new(SimulationEventKind.ElectricalPowered)];
    public IReadOnlyList<SignalNodeDescriptor> SignalNodes =>
        [new SignalIntegrityDescriptor(Knock, new(1)),
         new SignalTimerDescriptor(Run, new("run_seconds"), TimerCompletionPolicy.Rearm, TimerBoundary.BeforeNetworks, TimerElapsedSignal.None)];
    public IReadOnlyList<SignalEdge> SignalEdges => [new(new(Knock, SignalTerminal.Output), new(Run, SignalTerminal.Input))];
    public IReadOnlyList<SignalPortBinding> SignalPorts => [];
    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplySourceDescriptor(Stamina, new SupplySourceStoreDescriptor(new("stamina"), new("power"), new("initial_charge"), new("enabled"))),
         new SupplyContactDescriptor(Running, new SignalStateContactControl(Run, SignalContactState.TimerCounting)),
         new SupplyConsumerDescriptor(Drive, [new SupplyDriveTarget(Wheel)])],
        [new(new(Stamina, SupplyTerminal.Output), new(Running, SupplyTerminal.PowerIn)),
         new(new(Running, SupplyTerminal.Output), new(Drive, SupplyTerminal.PowerIn))], []);

    /// <summary>The lamp is gold while the mouse drives the wheel. The four marks are its stamina, as the Battery's are its charge.</summary>
    public ElementPresentation Presentation => new(1f, PresentationAxes.None,
        [.. Lit("Visual/Lamp", PresentationDriver.CommittedActuatorDrive, 0f, actuator: Wheel),
         .. Enumerable.Range(0, 4).SelectMany(i => Lit($"Visual/Mark{i}", PresentationDriver.CommittedCharge, (i + 1) / 4f, supply: Stamina))],
        [new("Visual/Wheel", new(1), Vector3.Zero)], [], []);

    private static IEnumerable<PresentationBinding> Lit(string node, PresentationDriver driver, float threshold, CoordinateReference? actuator = null, LocalSupplyNodeId? supply = null) =>
        new[] { (PresentationProperty.AlbedoRed, .333f, .969f), (PresentationProperty.AlbedoGreen, .396f, .796f), (PresentationProperty.AlbedoBlue, .451f, .322f) }
            .Select(c => new PresentationBinding(node, c.Item1, driver, PresentationValueMapping.Identity, c.Item2, c.Item3, PresentationCurve.Linear, 0f,
                PresentationOverlap.Replace, threshold, SupplyNode: supply, Actuator: actuator));
}
