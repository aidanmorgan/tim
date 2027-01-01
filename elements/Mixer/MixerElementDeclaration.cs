using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.Mixer;

/// <summary>EL-079: a paddle that turns in a six-sided bowl while it has power. It sweeps the balls round and pushes them out over
/// the two low sides. The bowl has six sides and not four so that the paddle reaches a ball in every corner. Two sides are low and not one,
/// because the paddle pushes along the side and would press a large ball against the end of the next high one.</summary>
public sealed class MixerElementDeclaration : IHingeElement, ISupplyElement, ISceneGeometryElement
{
    private const string Speed = "speed";
    private const string Torque = "torque";
    /// <summary>The paddle and its spindle are one body of one density: its mass (kg), the height of its centre above the paddle's middle, and
    /// its moments about the paddle's length, the spindle, and across both.</summary>
    private const float PaddleMass = .8f, PaddleCentre = .1974f;
    private static readonly Vector3 Moments = new(.06997f, .08224f, .15143f);
    private static readonly PortId PowerIn = new("PowerIn");
    private static readonly LocalSupplyNodeId Consumer = new("consumer");
    private static readonly CoordinateReference Spindle = new(CoordinateKind.Revolute, 0);

    public ElementMetadata Metadata => new(Id: "mixer", ElementCategory.Power, "Electric mixer",
        "Turns a paddle in a bowl while it has power. A fast paddle throws light balls out over the two low sides. A slow one only stirs them. Parts on one Battery share its power, so give it a Battery of its own.",
        new(.4f, .72f, .79f, 1f), 342, "res://elements/Mixer/icon.svg", ScenePath: "res://elements/Mixer/mixer.tscn",
        [new(Speed, "Speed", ParameterUnit.RadianPerSecond, ParameterKind.Real, 1f, 10f, 6f, [], RunEdit: ParameterRunEdit.RunControl),
         new(Torque, "Turning force", ParameterUnit.NewtonMetre, ParameterKind.Real, 1f, 12f, 8f, [])]);
    public ElementFootprint Footprint => new(2, 1, 0, 1);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical;
    public KinematicMode KinematicMode => KinematicMode.Static;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    /// <summary>The bowl and the paddle are slippery, so that balls slide along the sides and past the corners instead of jamming the paddle.</summary>
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(0f, .05f, 0f, .1f)), new("Visual/Paddle", new(.2f, .05f, 0f, .1f))];

    public IReadOnlyList<PortDescriptor> Ports =>
        [new(PowerIn, SimulationDomain.Electrical, PortDirection.Input, PortRole.PowerIn, new("Power in"), null, new(-1.15f, 1.35f, 0), -Vector3.UnitX)];
    public SupplyGraphDescriptor SupplyGraph => new([new SupplyConsumerDescriptor(Consumer, [new SupplyDriveTarget(Spindle)])], [],
        [new(PowerIn, new(Consumer, SupplyTerminal.PowerIn))]);

    /// <summary>The spindle stands upright: both frames turn the hinge's axis, their Z, to the part's Y.</summary>
    public IReadOnlyList<RevoluteHingeDescriptor> Hinges
    {
        get
        {
            var upright = new Quaternion(-MathF.Sqrt(.5f), 0, 0, MathF.Sqrt(.5f));
            return [new(new(0), new(new(0, .3f, 0), upright), new(Vector3.Zero, upright), -MathF.PI, MathF.PI, RevoluteTravel.Continuous,
                MechanicalValue.Fixed(0), MechanicalValue.Fixed(0), MechanicalValue.Fixed(.05f), MechanicalValue.Fixed(0), BodiesCollide: false,
                new(MassFrameDeclaration.Constant(PaddleMass, new(0, PaddleCentre, 0), Moments, Quaternion.Identity, 0f, new(0, -9.81f, 0))),
                Drive: new(MechanicalValue.FromParameter(Speed), MechanicalValue.FromParameter(Torque), MechanicalValue.Fixed(10f)))];
        }
    }

    public ElementPresentation Presentation => new(1.7f, PresentationAxes.None,
        [Lit(PresentationProperty.AlbedoRed, 85f / 255f, 247f / 255f), Lit(PresentationProperty.AlbedoGreen, 101f / 255f, 203f / 255f),
         Lit(PresentationProperty.AlbedoBlue, 115f / 255f, 82f / 255f)],
        [new("Visual/Paddle", new(1), Vector3.Zero)], [], []);

    private static PresentationBinding Lit(PresentationProperty colour, float dark, float lit) =>
        new("Visual/Lamp", colour, PresentationDriver.CommittedActuatorDrive, PresentationValueMapping.Identity, dark, lit, PresentationCurve.SmoothStep, .1f,
            PresentationOverlap.Replace, 0f, Actuator: Spindle);
}
