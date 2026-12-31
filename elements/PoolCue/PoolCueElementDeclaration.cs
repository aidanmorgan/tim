using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.PoolCue;

/// <summary>EL-097: a round tapered cue that a supplied motor shoots forward out of its rest and draws back again. A ball moves only when the tip
/// meets it.</summary>
public sealed class PoolCueElementDeclaration : ISliderElement, ISupplyElement, ISceneGeometryElement
{
    private static readonly PortId PowerIn = new("PowerIn"), StrikeIn = new("StrikeIn"), ReturnIn = new("ReturnIn");
    private static readonly LocalSupplyNodeId Motor = new("motor"), Strike = new("strike"), Return = new("return");
    private static readonly CoordinateReference Stick = new(CoordinateKind.Prismatic, 0);
    private static readonly Quaternion Along = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);

    // The cue is one density: a thick butt 0.6 m long and a thinner shaft 1 m long, whose centres lie at -0.5 and 0.3 m.
    private const float Mass = .5f, Stroke = .6f, ButtRadius = .085f, ShaftRadius = .0625f, ButtLength = .6f, ShaftLength = 1f, ButtX = -.5f, ShaftX = .3f;
    private const float ButtVolume = ButtRadius * ButtRadius * ButtLength, ShaftVolume = ShaftRadius * ShaftRadius * ShaftLength;
    private const float Butt = Mass * ButtVolume / (ButtVolume + ShaftVolume), Shaft = Mass - Butt, Centre = (Butt * ButtX + Shaft * ShaftX) / Mass;
    private const float AboutAxis = Butt * ButtRadius * ButtRadius / 2f + Shaft * ShaftRadius * ShaftRadius / 2f;
    private const float AcrossAxis = Butt * (3f * ButtRadius * ButtRadius + ButtLength * ButtLength) / 12f + Butt * (ButtX - Centre) * (ButtX - Centre) +
        Shaft * (3f * ShaftRadius * ShaftRadius + ShaftLength * ShaftLength) / 12f + Shaft * (ShaftX - Centre) * (ShaftX - Centre);

    public ElementMetadata Metadata => new(Id: "pool_cue", ElementCategory.Power, "Pool cue",
        "A cue that reaches 60 cm forward and strikes the ball in front of its tip. It needs power, and power at Strike to shoot or at Draw back to return. Put the ball about 30 cm ahead of the tip for the hardest shot; a ball beside the tip is missed.",
        new(.76f, .56f, .32f, 1f), 311, "res://elements/PoolCue/icon.svg", ScenePath: "res://elements/PoolCue/pool_cue.tscn",
        [new("speed", "Strike speed", ParameterUnit.MetrePerSecond, ParameterKind.Real, 1f, 4f, 3f, [])]);
    public ElementFootprint Footprint => new(2, 1, 1, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];

    /// <summary>The leather tip grips and gives most of the hit back.</summary>
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(0f, .3f, 0f, .1f)), new("Visual/Stick", new(.7f, .5f, 0f, .1f))];

    /// <summary>The motor gives 30 N at up to 4 m/s, 120 W: what one ordinary Battery gives, so the push is whole at every setting.</summary>
    public IReadOnlyList<PrismaticSliderDescriptor> Sliders =>
    [
        new(new(new(0, .2f, 0), Along), new(Vector3.Zero, Along), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(Stroke),
            MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), MechanicalValue.Fixed(0f), false,
            new(MassFrameDeclaration.Constant(Mass, new(Centre, 0, 0), new(AboutAxis, AcrossAxis, AcrossAxis), Quaternion.Identity, 0f, new(0, -9.81f, 0))),
            new(MechanicalValue.Fixed(Stroke), MechanicalValue.FromParameter("speed"), MechanicalValue.Fixed(30f), MechanicalValue.Fixed(30f), MechanicalValue.Fixed(120f),
                PrismaticTargetSelection.Directional, PrismaticInactiveResponse.SelfLock, Strike, Return))
    ];

    /// <summary>The three sockets take the same cord, so they stand 0.95 m apart: nearer ones are easily mistaken for one another.</summary>
    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new(-1.35f, .08f, .3f), Vector3.UnitZ),
        new(StrikeIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Strike"), null, new(.55f, .08f, .3f), Vector3.UnitZ),
        new(ReturnIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Draw back"), null, new(-.4f, .08f, .3f), Vector3.UnitZ)
    ];

    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyConsumerDescriptor(Motor, [new SupplyDriveTarget(Stick)]), new SupplyConsumerDescriptor(Strike, []), new SupplyConsumerDescriptor(Return, [])], [],
        [new(PowerIn, new(Motor, SupplyTerminal.PowerIn)), new(StrikeIn, new(Strike, SupplyTerminal.PowerIn)), new(ReturnIn, new(Return, SupplyTerminal.PowerIn))]);

    /// <summary>The lamp on the housing: slate at rest, blue while the cue moves, gold while something stops it or both commands are given.</summary>
    public ElementPresentation Presentation => new(1.1f, PresentationAxes.None,
        [Lamp(PresentationProperty.AlbedoRed, .333f, .4f, .969f), Lamp(PresentationProperty.AlbedoGreen, .396f, .72f, .796f), Lamp(PresentationProperty.AlbedoBlue, .451f, .79f, .322f)],
        [new("Visual/Stick", new(1), Vector3.Zero)], [], []);

    private static PresentationBinding Lamp(PresentationProperty property, float held, float moving, float blocked) => new("Visual/Lamp", property,
        PresentationDriver.CommittedPrismaticPhase, PresentationValueMapping.StateValues, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace, 0f,
        Actuator: Stick, PrismaticValues: new(held, moving, moving, blocked, blocked, held));
}
