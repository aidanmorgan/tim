using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Elements.Airlift;

/// <summary>EL-108: a blower under a clear tube. A ball that rolls in at the foot is blown up the tube, follows the bend at the top and
/// leaves through the upper mouth, which slopes down by 7.5 degrees so that a ball rolls on through the pipes behind it. The air is a
/// powered airflow source that points up; the tube keeps it in.</summary>
public sealed class AirliftElementDeclaration : IAirflowSourceElement, ISupplyElement, ISceneGeometryElement, IParameterizedGeometryElement, ISnapSocketElement
{
    private const string Height = "height";
    private const string Force = "force";
    /// <summary>The top of the blower's housing, where a ball stands and the air comes out.</summary>
    private const float Floor = .6f;
    /// <summary>The speed of the air (m/s). It bounds how fast a ball can rise, and with the force it sets the power that the Airlift asks of
    /// its Battery, also while it is empty: 80 W by default, which leaves some for another part.</summary>
    private const float AirSpeed = 4f;
    private const float JoinRange = .45f, JoinAngle = MathF.PI / 9f;
    /// <summary>The tube stands between the foot's room, which ends 1.9 m up, and the bend at the top, which starts 1 m below the upper
    /// mouth's middle: it is the height less 2.9 m long, and its middle lies half the height plus 0.45 m up.</summary>
    private const float EndsHeight = 2.9f, TubeRise = .45f, DrawnTube = 4f - EndsHeight, BendDrop = -1f;
    private static readonly PortId PowerIn = new("PowerIn");
    private static readonly LocalAirflowSourceId Air = new(1);
    private static readonly LocalSupplyNodeId Consumer = new("consumer");

    public ElementMetadata Metadata => new(Id: "airlift", ElementCategory.Power, "Airlift",
        "Blows balls up a clear tube and out at the top. Roll them in at the foot, one at a time. Parts on one Battery share its power, so give it a Battery of its own. Heavy balls need more force, and a Battery that gives more power. A Cannonball is too heavy for it.",
        new(.4f, .72f, .79f, 1f), 304, "res://elements/Airlift/icon.svg", ScenePath: "res://elements/Airlift/airlift.tscn",
        [new(Height, "Exit height", ParameterUnit.Metre, ParameterKind.Real, 3f, 7f, 4f, []),
         new(Force, "Force", ParameterUnit.Newton, ParameterKind.Real, 0f, 60f, 20f, [])]);
    public ElementFootprint Footprint => new(1, 0, 0, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(.1f, .3f, 0f, .1f))];

    /// <summary>Collider 8 is the tube, 9 the bend, 10 and 11 the upper mouth: they follow the height, and so does the socket in that mouth.</summary>
    public IReadOnlyList<GeometryParameterBinding> GeometryBindings =>
    [
        new(GeometryTarget.ForCollider(8), GeometryComponent.HalfExtentY, new(Height), .5f, -EndsHeight / 2),
        new(GeometryTarget.ForCollider(8), GeometryComponent.OffsetY, new(Height), .5f, TubeRise),
        new(GeometryTarget.ForCollider(9), GeometryComponent.OffsetY, new(Height), 1f, BendDrop),
        new(GeometryTarget.ForCollider(10), GeometryComponent.OffsetY, new(Height), 1f, -.014429f),
        new(GeometryTarget.ForCollider(11), GeometryComponent.OffsetY, new(Height), 1f, -.008555f),
        new(GeometryTarget.ForSocket(new("end")), GeometryComponent.OffsetY, new(Height), 1f, -.020302f)
    ];

    /// <summary>The air fills the tube from wall to wall and reaches the top of the bend, so a ball is still pushed while the bend turns it
    /// towards the mouth. The walls stop it everywhere else.</summary>
    public IReadOnlyList<AirflowSourceDescriptor> AirflowSources =>
        [new(Air, new(0), new(0, Floor, 0), Vector3.UnitY, MechanicalValue.FromParameter(Height), MechanicalValue.Fixed(.8f), MechanicalValue.Fixed(1f),
            MechanicalValue.Fixed(AirSpeed), MechanicalValue.FromParameter(Force),
            MechanicalValue.Multiply(MechanicalOperand.FromParameter(Force, ParameterUnit.Newton), MechanicalOperand.Fixed(AirSpeed, ParameterUnit.MetrePerSecond)),
            [new(new(0), new(0))], [new ElectricalAirflowInput(null, Consumer) { Enable = null }])];

    public IReadOnlyList<PortDescriptor> Ports =>
        [new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new(-.55f, .3f, .8f), Vector3.UnitZ)];
    public SupplyGraphDescriptor SupplyGraph => new([new SupplyConsumerDescriptor(Consumer, [new SupplyContinuousWorkTarget(Air)])], [],
        [new(PowerIn, new(Consumer, SupplyTerminal.PowerIn))]);

    /// <summary>Both mouths join a tube mouth within the reach and angle of the straight pipe's.</summary>
    public IReadOnlyList<SnapSocketDescriptor> SnapSockets =>
        [new(new("start"), SnapSocketKind.Joinable, JoinRange, JoinAngle), new(new("end"), SnapSocketKind.Joinable, JoinRange, JoinAngle)];

    public ElementPresentation Presentation => new(1.6f, PresentationAxes.None,
        [new("Visual/Blades", PresentationProperty.LocalRotationZ, PresentationDriver.CommittedFlowSpeed, PresentationValueMapping.Identity, 0, 1.5f,
            PresentationCurve.IntegratedRate, 0, PresentationOverlap.Replace, 0, Airflow: Air)],
        [], [],
        [new("Visual/Shaft", PresentationProperty.ScaleY, Height, 1f / DrawnTube, -EndsHeight / DrawnTube),
         new("Visual/Shaft", PresentationProperty.LocalY, Height, .5f, TubeRise), new("Visual/Head", PresentationProperty.LocalY, Height, 1f, 0f)]);
}
