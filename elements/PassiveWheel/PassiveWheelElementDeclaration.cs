using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.PassiveWheel;

/// <summary>EL-116: a loose wheel, a solid cylinder that stands on its tread. It has no drive: contact, grip and gravity move it.</summary>
public sealed class PassiveWheelElementDeclaration : IMechanicalElement, ISceneGeometryElement
{
    private const float Mass = .5f, Radius = .3f, Width = .2f;
    private const float Across = Mass * (3f * Radius * Radius + Width * Width) / 12f, AboutAxle = Mass * Radius * Radius / 2f;

    public ElementMetadata Metadata => new(Id: "passive_wheel", ElementCategory.Motion, "Wheel",
        "A loose wheel with a grippy tyre. Nothing drives it: it rolls when something pushes it or the ground slopes, and it slowly stops on the level.",
        new(1f, .973f, .914f, 1f), 111, "res://elements/PassiveWheel/icon.svg", ScenePath: "res://elements/PassiveWheel/passive_wheel.tscn", []);
    public ElementFootprint Footprint => new(1, 1, 0, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;
    public KinematicMode KinematicMode => KinematicMode.Dynamic;
    public MassFrameDeclaration MassFrame => MassFrameDeclaration.Constant(Mass, Vector3.Zero, new(Across, Across, AboutAxle), Quaternion.Identity, 0f, new(0, -9.81f, 0));
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];
    public IReadOnlyList<PortDescriptor> Ports => [];
    public IReadOnlyList<EventDescriptor> Events => [];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(.1f, .8f, .03f, .1f))];
    public ElementPresentation Presentation => new(.4f, PresentationAxes.None, [], [], [], []);
}
