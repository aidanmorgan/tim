using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;

namespace CuriousContraptions.Elements.ElectricalNand;

/// <summary>CAT-024: an independent energy supply passes unless both conditions hold.</summary>
public sealed class ElectricalNandElementDeclaration : ISupplyElement, ISceneGeometryElement
{
    // The two condition sockets, package-local ids (D8): both are energy inputs of the logic node, told apart by id.
    private static readonly PortId First = new("FirstIn"), Second = new("SecondIn");
    private static readonly PortId PowerIn = new("PowerIn");
    private static readonly PortId Supply = new("Supply");
    public ElementMetadata Metadata => new(
        Id: "electrical_nand",
        Category: ElementCategory.Control,
        DisplayName: "Not both gate",
        Description: "Passes the separate bottom supply when the numbered inputs are not both powered. No supply means no output. The numbered inputs are conditions, not the source of output power.",
        Color: new(.4f, .72f, .79f, 1f),
        PaletteOrder: 27,
        IconPath: "res://elements/ElectricalNand/icon.svg",
        ScenePath: "res://elements/ElectricalNand/electrical_nand.tscn",
        Parameters: []);
    public ElementFootprint Footprint => new(1, 0, 0, 0);
    public SimulationDomain SupportedDomains => SimulationDomain.Electrical;
    public IReadOnlyList<PortDescriptor> Ports =>
    [
        new(First,SimulationDomain.Electrical,PortDirection.Input,PortRole.PowerIn, new("FirstIn", "res://elements/ElectricalNand/socket_first.svg"),null,new(-.94f,.35f,0),-Vector3.UnitX),
        new(Second,SimulationDomain.Electrical,PortDirection.Input,PortRole.PowerIn, new("SecondIn", "res://elements/ElectricalNand/socket_second.svg"),null,new(-.94f,-.35f,0),-Vector3.UnitX),
        new(PowerIn,SimulationDomain.Electrical,PortDirection.Input,PortRole.PowerIn, new("PowerIn", "res://elements/ElectricalNand/socket_power.svg"),null,new(0,-.75f,.55f),Vector3.UnitZ),
        new(Supply,SimulationDomain.Electrical,PortDirection.Output,PortRole.Supply, new("Supply"),null,new(.94f,0,0),Vector3.UnitX)
    ];
    public IReadOnlyList<SceneBodyGeometry> SceneBodies => [new(".",new(1f,.3f,0f,.1f))];
    public IReadOnlyList<EventDescriptor> Events => [];
    public SupplyGraphDescriptor SupplyGraph => new(
        [new SupplyLogicDescriptor(new("logic"), LogicGateOperation.Nand, [new("first"), new("second")])], [],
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
