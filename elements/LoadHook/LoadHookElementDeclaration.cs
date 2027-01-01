using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.LoadHook;

/// <summary>EL-065: a crane hook on the end of a rope. It lifts what its bowl reaches under, by contact alone. The origin
/// is where the rope is tied, at its top; the open side is +X.</summary>
public sealed class LoadHookElementDeclaration : IMechanicalElement, ISceneGeometryElement
{
    /// <summary>The mass data of its ten blocks at one density. Its own axes lie a degree off the drawing's.</summary>
    private const float Mass = .3f;
    private static readonly Vector3 Centre = new(-.01211f, -.17474f, 0);
    private static readonly Vector3 Moments = new(.004793f, .000925f, .005548f);
    private static readonly Quaternion Axes = new(0, 0, .00898f, .99996f);
    private static readonly PortId Tie = new("Tie");

    public ElementMetadata Metadata => new(Id: "hook", ElementCategory.Motion, "Hook",
        "Hangs on a rope and lifts what it reaches under. Put it through the ring of a Weight, the handle of a bucket or the ring of a cage. It stays there when the load is set down. A fast lift that stops suddenly can throw the load off.",
        new(.8f, .85f, .87f, 1f), 106, "res://elements/LoadHook/icon.svg", ScenePath: "res://elements/LoadHook/load_hook.tscn", []);
    public ElementFootprint Footprint => new(1, 1, 0, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Rope;
    public KinematicMode KinematicMode => KinematicMode.Dynamic;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(Mass, Centre, Moments, Axes, 0f, new(0, -9.81f, 0));
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(.1f, .6f, 0f, .1f))];

    public IReadOnlyList<PortDescriptor> Ports =>
        [new(Tie, SimulationDomain.Rope, PortDirection.Bidirectional, PortRole.Tie, new("Rope"), null, Vector3.Zero, Vector3.UnitY, RopeAttachmentRole.Load)];

    public ElementPresentation Presentation => new(.35f, PresentationAxes.None, [], [], [], []);
}
