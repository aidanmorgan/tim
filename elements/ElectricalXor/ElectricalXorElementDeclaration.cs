using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;

namespace CuriousContraptions.Elements.ElectricalXor;

/// <summary>CAT-027: an independent energy supply passes while exactly one condition holds.</summary>
public sealed class ElectricalXorElementDeclaration : ISupplyElement, ISceneGeometryElement
{
    // The two condition sockets, package-local ids (D8): both are energy inputs of the logic node, told apart by id.
    private static readonly PortId First = new("FirstIn"), Second = new("SecondIn");
    private static readonly PortId PowerIn = new("PowerIn");
    private static readonly PortId Supply = new("Supply");
    public ElementMetadata Metadata => new(
        Id: "electrical_xor",
        Category: ElementCategory.Control,
        DisplayName: "Exactly one gate",
        Description: "Passes the separate bottom supply when exactly one numbered input is powered. No supply means no output. The numbered inputs are conditions, not the source of output power.",
        Color: new(.4f, .72f, .79f, 1f),
        PaletteOrder: 30,
        IconPath: "res://elements/ElectricalXor/icon.svg",
        ScenePath: "res://elements/ElectricalXor/electrical_xor.tscn",
        Parameters: []);
    public ElementFootprint Footprint => new(1, 0, 0, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Electrical;
    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(First,SimulationDomain.Electrical,PortDirection.Input,PortRole.PowerIn, new("FirstIn", "res://elements/ElectricalXor/socket_first.svg"),null,new(-.94f,.35f,0),-Vector3.UnitX),
        new(Second,SimulationDomain.Electrical,PortDirection.Input,PortRole.PowerIn, new("SecondIn", "res://elements/ElectricalXor/socket_second.svg"),null,new(-.94f,-.35f,0),-Vector3.UnitX),
        new(PowerIn,SimulationDomain.Electrical,PortDirection.Input,PortRole.PowerIn, new("PowerIn", "res://elements/ElectricalXor/socket_power.svg"),null,new(0,-.75f,.55f),Vector3.UnitZ),
        new(Supply,SimulationDomain.Electrical,PortDirection.Output,PortRole.Supply, new("Supply"),null,new(.94f,0,0),Vector3.UnitX)
    ];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".",new(1f,.3f,0f,.1f))];
    public IReadOnlyList<EventDescriptor> Events => [];
    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyLogicDescriptor(new("logic"), LogicGateOperation.Xor, [new("first"), new("second")])], [],
        [
            new(PowerIn, new(new("logic"), SupplyTerminal.PowerIn)),
            new(First, new(new("logic"), SupplyTerminal.Input, new LocalSupplyInputId("first"))),
            new(Second, new(new("logic"), SupplyTerminal.Input, new LocalSupplyInputId("second"))),
            new(Supply, new(new("logic"), SupplyTerminal.Output))
        ]);
    public ElementPresentation Presentation => new(1.1f,PresentationAxes.None,
    [
        new("Visual/FirstLamp",PresentationProperty.AlbedoRed,PresentationDriver.CommittedElectricalSocket, PresentationValueMapping.Identity,85f/255f,247f/255f,PresentationCurve.SmoothStep,.1f,PresentationOverlap.Replace,0f, Socket:First),
        new("Visual/FirstLamp",PresentationProperty.AlbedoGreen,PresentationDriver.CommittedElectricalSocket, PresentationValueMapping.Identity,101f/255f,203f/255f,PresentationCurve.SmoothStep,.1f,PresentationOverlap.Replace,0f, Socket:First),
        new("Visual/FirstLamp",PresentationProperty.AlbedoBlue,PresentationDriver.CommittedElectricalSocket, PresentationValueMapping.Identity,115f/255f,82f/255f,PresentationCurve.SmoothStep,.1f,PresentationOverlap.Replace,0f, Socket:First),
        new("Visual/SecondLamp",PresentationProperty.AlbedoRed,PresentationDriver.CommittedElectricalSocket, PresentationValueMapping.Identity,85f/255f,247f/255f,PresentationCurve.SmoothStep,.1f,PresentationOverlap.Replace,0f, Socket:Second),
        new("Visual/SecondLamp",PresentationProperty.AlbedoGreen,PresentationDriver.CommittedElectricalSocket, PresentationValueMapping.Identity,101f/255f,203f/255f,PresentationCurve.SmoothStep,.1f,PresentationOverlap.Replace,0f, Socket:Second),
        new("Visual/SecondLamp",PresentationProperty.AlbedoBlue,PresentationDriver.CommittedElectricalSocket, PresentationValueMapping.Identity,115f/255f,82f/255f,PresentationCurve.SmoothStep,.1f,PresentationOverlap.Replace,0f, Socket:Second),
        new("Visual/OutputLamp",PresentationProperty.AlbedoRed,PresentationDriver.CommittedElectricalSocket, PresentationValueMapping.Identity,85f/255f,247f/255f,PresentationCurve.SmoothStep,.1f,PresentationOverlap.Replace,0f, Socket:Supply),
        new("Visual/OutputLamp",PresentationProperty.AlbedoGreen,PresentationDriver.CommittedElectricalSocket, PresentationValueMapping.Identity,101f/255f,203f/255f,PresentationCurve.SmoothStep,.1f,PresentationOverlap.Replace,0f, Socket:Supply),
        new("Visual/OutputLamp",PresentationProperty.AlbedoBlue,PresentationDriver.CommittedElectricalSocket, PresentationValueMapping.Identity,115f/255f,82f/255f,PresentationCurve.SmoothStep,.1f,PresentationOverlap.Replace,0f, Socket:Supply)
    ],[],[],[]);
}
