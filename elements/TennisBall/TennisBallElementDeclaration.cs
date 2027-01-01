using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Elements.TennisBall;

public sealed class TennisBallElementDeclaration : ITargetClassElement, ISceneGeometryElement,
    IParameterizedGeometryElement, IParameterizedMaterialElement, IAmbientLoadElement, IAirflowReceiverElement
{
    public ElementMetadata Metadata => new(Id: "tennis", Category: ElementCategory.Motion, DisplayName: "Tennis ball",
        Description: "A light ball that bounces high. You can set its weight, size and bounce.", Color: new(184f / 255f, 219f / 255f, 89f / 255f, 1f),
        PaletteOrder: 64, IconPath: "res://elements/TennisBall/icon.svg", ScenePath: "res://elements/TennisBall/tennis.tscn",
        Parameters: [
            new("mass", "Mass", ParameterUnit.Kilogram, ParameterKind.Real, 1f / 1024f, 1024f, .35f, []),
            new("bounce", "Bounce", ParameterUnit.None, ParameterKind.Real, 0f, 1f, .85f, []),
            new("radius", "Radius", ParameterUnit.Metre, ParameterKind.Real, 1f / 16f, 16f, .25f, []),
            new("buoyancy", "Lift", ParameterUnit.MetrePerSecondSquared, ParameterKind.Real, 0f, 16f, 0f, []),
            new("drag", "Air drag", ParameterUnit.InverseSecond, ParameterKind.Real, 0f, .125f, .04f, [])
        ]);

    public ElementPresentation Presentation => new(.35f, PresentationAxes.None, [], [], [],
        [new("Visual", PresentationProperty.UniformScale, "radius", 4f, 0f)]);
    public ElementFootprint Footprint => new(1, 1, 0, 0);
    public IReadOnlyList<PortDescriptor> Ports => [];
    public IReadOnlyList<AirflowReceiverDescriptor> AirflowReceivers =>
        [new(new(1), new(new(0), new(0)), AirflowSampling.ColliderNormalized,
            [new(new(0, .5f, 0), .25f), new(new(0, -.5f, 0), .25f),
             new(new(0, 0, .5f), .25f), new(new(0, 0, -.5f), .25f)])];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".", new(.85f, .3f, 0f, .1f))];
    public IReadOnlyList<GeometryParameterBinding> GeometryBindings =>
    [
        new(GeometryTarget.ForCollider(0), GeometryComponent.HalfExtentX, new("radius"), 1f, 0f),
        new(GeometryTarget.ForCollider(0), GeometryComponent.HalfExtentY, new("radius"), 1f, 0f),
        new(GeometryTarget.ForCollider(0), GeometryComponent.HalfExtentZ, new("radius"), 1f, 0f)
    ];
    public IReadOnlyList<MaterialParameterBinding> MaterialBindings =>
        [new(new(0), MaterialComponent.Restitution, new("bounce"))];
    public IReadOnlyList<EventDescriptor> Events => [];
    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical;
    public KinematicMode KinematicMode => KinematicMode.Dynamic;
    /// <summary>A Receiver catches it: it carries the capture-payload class its sensor and guide select.</summary>
    public IReadOnlyList<TargetClassId> TargetClasses => [new("capture-payload")];
    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];

    public MassFrameDeclaration MassFrame => new(
        BodyMassSourceDeclaration.Declared(new(new ParameterId("mass"), 0f, 1f, 0f, 0f),
        new(PrincipalMomentOperation.ScaledMassLengthSquared, default,
            new(new ParameterId("mass"), 0f), new(new ParameterId("radius"), 0f), new(.4f))), MassVector.Constant(Vector3.Zero),
        Quaternion.Identity, MassScalar.Constant(0),
        WorldAccelerationDeclaration.Constant(new(0f, -9.81f, 0f)));

    public IReadOnlyList<AmbientLoadDescriptor> AmbientLoads =>
        [new(new(0), new(new ParameterId("buoyancy"), Vector3.Zero, Vector3.UnitY),
            new(new ParameterId("drag"), 0, 1, 0, 0), null)];
}
