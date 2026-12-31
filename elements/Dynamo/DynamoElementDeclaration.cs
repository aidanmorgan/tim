using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Elements.Dynamo;

/// <summary>The Generator (EL-233): a static housing carrying a rotor on a continuous hinge about its local +Z. Turning the shaft through
/// DriveIn makes electricity on Supply; what is drawn brakes the shaft by the power over the <c>efficiency</c>, with at most
/// <c>max_torque</c>. It stores nothing, so it supplies only while the shaft turns, either way, at <c>cut_in</c> or faster. The lamp
/// follows its committed supply. The package Id is "dynamo", because the solver's word for a cylinder's side line is "generator" and no
/// solver name may be a part's.</summary>
public sealed class DynamoElementDeclaration : IHingeElement, ISupplyElement, ISceneGeometryElement
{
    private static readonly PortId DriveIn = new("DriveIn");
    private static readonly PortId Supply = new("Supply");
    private static readonly LocalSupplyNodeId Source = new("source");
    private static readonly CoordinateReference Shaft = new(CoordinateKind.Revolute, 0);
    private const float RotorMass = .5f;
    private const float RotorRadius = .3f;
    private const float RotorWidth = .13f;
    private const float TransverseMoment = RotorMass * (3f * RotorRadius * RotorRadius + RotorWidth * RotorWidth) / 12f;

    /// <summary>The lamp blends slate #556573 to gold #f7cb52 over 0.1 s while the generator supplies.</summary>
    public ElementPresentation Presentation => new(.9f, PresentationAxes.None,
        [
            Lamp(PresentationProperty.AlbedoRed, 85f, 247f),
            Lamp(PresentationProperty.AlbedoGreen, 101f, 203f),
            Lamp(PresentationProperty.AlbedoBlue, 115f, 82f)
        ], [new("Visual/Rotor", new PackageBodyIndex(1), Vector3.Zero)], [], []);

    private static PresentationBinding Lamp(PresentationProperty channel, float off, float on) =>
        new("Visual/Lamp", channel, PresentationDriver.CommittedSupply, PresentationValueMapping.Identity, off / 255f, on / 255f,
            PresentationCurve.SmoothStep, .1f, PresentationOverlap.Replace, 0f, SupplyNode: Source);

    public ElementMetadata Metadata => new(
        Id: "dynamo",
        Category: ElementCategory.Power,
        DisplayName: "Generator",
        Description: "A belt that turns its wheel makes power for other parts. It stores none.",
        Color: new(0.851f, 0.62f, 0.196f, 1f),
        PaletteOrder: 306,
        IconPath: "res://elements/Dynamo/icon.svg",
        ScenePath: "res://elements/Dynamo/dynamo.tscn",
        Parameters:
        [
            // The default is the Battery's, so a well-turned generator runs what a Battery runs.
            new("power_limit", "Most power", ParameterUnit.Watt, ParameterKind.Real, Minimum: 10f, Maximum: 240f, Default: 120f, Options: []),
            new("max_torque", "Hardest to turn", ParameterUnit.NewtonMetre, ParameterKind.Real, Minimum: 1f, Maximum: 20f, Default: 10f, Options: []),
            new("cut_in", "Speed to start", ParameterUnit.RadianPerSecond, ParameterKind.Real, Minimum: .5f, Maximum: 5f, Default: 1f, Options: []),
            // Always below 1, so a motor and generator that turn each other run down.
            new("efficiency", "Efficiency", ParameterUnit.None, ParameterKind.Real, Minimum: .1f, Maximum: .95f, Default: .8f, Options: []),
            new("enabled", "Supply", ParameterUnit.None, ParameterKind.Choice, Minimum: 0f, Maximum: 1f, Default: 1f, Options: ["Disabled", "Enabled"],
                RunEdit: ParameterRunEdit.RunControl)
        ]);

    public ElementFootprint Footprint => new(Bodies: 2, MovingBodies: 1, PrismaticConstraints: 0, RevoluteConstraints: 1);

    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(DriveIn, SimulationDomain.Mechanical, PortDirection.Input, PortRole.DriveIn, new("Turning in"), null, new Vector3(0f, 0f, .65f), Vector3.UnitZ,
            Coordinate: Shaft, CoordinatePerRadian: 1f,
            MechanicalRim: new(new(0), new(0f, 0f, .605f), Quaternion.Identity, RotorRadius, 1f)),
        new(Supply, SimulationDomain.Electrical, PortDirection.Output, PortRole.Supply, new("Power out"), null, new Vector3(.55f, 0f, 0f), Vector3.UnitX)
    ];

    /// <summary>The catalogue's rigid-part contact material, as the Electric motor's.</summary>
    public IReadOnlyList<SceneBodyGeometry> SceneBodies =>
    [
        new(".", new(0f, 0.3f, 0f, 0.1f)),
        new("Visual/Rotor", new(0f, 0.3f, 0f, 0.1f))
    ];

    public IReadOnlyList<EventDescriptor> Events => [new(SimulationEventKind.ElectricalPowered)];

    public SimulationDomain SupportedDomains => SimulationDomain.Mechanical | SimulationDomain.Electrical;

    public KinematicMode KinematicMode => KinematicMode.Static;

    public MassFrameDeclaration MassFrame =>
        MassFrameDeclaration.Constant(0f, Vector3.Zero, Vector3.Zero, Quaternion.Identity, 0f, Vector3.Zero);

    public IReadOnlyList<AnchorPointDescriptor> AnchorPoints => [];

    /// <summary>The rotor's solid-disc moments in its collider's axes, whose turn Rx(90°) lays the disc's axis on the hinge's +Z. Bearing
    /// friction 0.05 N·m stops an undriven shaft.</summary>
    public IReadOnlyList<RevoluteHingeDescriptor> Hinges =>
    [
        new(
            Support: new(0),
            BaseFrame: new(new Vector3(0f, 0f, .54f), Quaternion.Identity),
            MovingFrame: new(Vector3.Zero, Quaternion.Identity),
            LowerLimit: -MathF.PI,
            UpperLimit: MathF.PI,
            Travel: RevoluteTravel.Continuous,
            Stiffness: MechanicalValue.Fixed(0f),
            Damping: MechanicalValue.Fixed(0f),
            FrictionTorque: MechanicalValue.Fixed(.05f),
            InitialAngle: MechanicalValue.Fixed(0f),
            BodiesCollide: false,
            MovingBody: new(MassFrameDeclaration.Constant(RotorMass, Vector3.Zero,
                new Vector3(TransverseMoment, RotorMass * RotorRadius * RotorRadius / 2f, TransverseMoment),
                new Quaternion(MathF.Sqrt(.5f), 0f, 0f, MathF.Sqrt(.5f)), 0f, new Vector3(0f, -9.81f, 0f))),
            Drive: null)
    ];

    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplySourceDescriptor(Source, new SupplySourceShaftDescriptor(Shaft, new("power_limit"), new("max_torque"), new("cut_in"),
            new("efficiency"), new("enabled")))], [],
        [new(Supply, new(Source, SupplyTerminal.Output))]);
}
