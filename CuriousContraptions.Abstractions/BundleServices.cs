using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Abstractions.Fluid;

namespace CuriousContraptions.Bundle;

/// <summary>The element bundle: one schema, every package's declaration, ordered by element id. It carries no timestamp, so the same
/// packages always produce the same bytes.</summary>
public sealed record BundleDocument(IReadOnlyList<BundleEntry> Elements);

/// <summary>One element's complete declaration. A domain payload is present exactly when the element declares that domain's
/// contract.</summary>
public sealed record BundleEntry(
    ElementMetadata Metadata,
    IReadOnlyList<SimulationDomain> Domains,
    ElementFootprint Footprint,
    IReadOnlyList<PortDescriptor> Ports,
    IReadOnlyList<ColliderDescriptor> Colliders,
    IReadOnlyList<EventDescriptor> Events,
    MechanicalPayload? Mechanical,
    ElectricalPayload? Electrical,
    SignalPayload? Signal,
    FluidPayload? Fluid,
    IReadOnlyList<GeometryParameterBinding> GeometryBindings,
    SnapSocketPayload? SnapSockets, ImmersedPortPayload? ImmersedPorts,
    ElementPresentation Presentation)
{
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<MaterialParameterBinding> MaterialBindings { get; init; } = [];
}

/// <summary>Package-owned physical state and its declared capability lists.</summary>
public sealed record MechanicalPayload(KinematicMode KinematicMode, MassFrameDeclaration MassFrame,
    IReadOnlyList<AnchorPointDescriptor> AnchorPoints, IReadOnlyList<PrismaticSliderDescriptor> Sliders,
    IReadOnlyList<RevoluteHingeDescriptor> Hinges, CompliantSurfaceDescriptor? CompliantSurface,
    IReadOnlyList<DrivenSurfaceDescriptor> DrivenSurfaces,
    IReadOnlyList<MechanicalTransmissionDescriptor> Transmissions)
{
    /// <summary>The target classes the part's own body carries (D13); a selector naming any of them admits it.</summary>
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<TargetClassId> TargetClasses { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<ResidenceSensorDescriptor> ResidenceSensors { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<PlanarGuideDescriptor> PlanarGuides { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<ClippedExtrusionDescriptor> Extrusions { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<PrismaticRetentionDescriptor> Retentions { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<CuriousContraptions.Gpu.EnergyStoreDescriptor> EnergyStores { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<ContactWorkDescriptor> ContactWorks { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<CuriousContraptions.Gpu.ChamberRegionDescriptor> ChamberRegions { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<CuriousContraptions.Gpu.FiniteWorkActuatorDescriptor> FiniteWorkActuators { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<CuriousContraptions.Gpu.GasStoreDescriptor> GasStores { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<CuriousContraptions.Gpu.GasShapeDescriptor> GasShapes { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<CuriousContraptions.Gpu.ContactIntegrityDescriptor> IntegrityObservers { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<CuriousContraptions.Gpu.ContactTouchDescriptor> ContactTouches { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<CuriousContraptions.Gpu.AmbientLoadDescriptor> AmbientLoads { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<CuriousContraptions.Gpu.AirflowSourceDescriptor> AirflowSources { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<CuriousContraptions.Gpu.AirflowReceiverDescriptor> AirflowReceivers { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<CuriousContraptions.Gpu.RotaryAirflowCaptureDescriptor> RotaryAirflowCaptures { get; init; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<CuriousContraptions.Gpu.CoordinateTravelDescriptor> CoordinateTravelObservers { get; init; } = [];
    /// <summary>One collider list per moving body, in package body order (sliders, then hinges): the proxies the scene bake finds
    /// under that body's scene root. The bake is its only writer; a list count other than the moving bodies' is refused.</summary>
    [System.Text.Json.Serialization.JsonRequired]
    public IReadOnlyList<IReadOnlyList<ColliderDescriptor>> MovingBodyColliders { get; init; } = [];
}

/// <summary>The Electrical domain's payload: the element's supply graph, which every electrical element declares (D6). An element with
/// no supply has no payload, so the graph is never absent from one.</summary>
public sealed record ElectricalPayload(SupplyGraphDescriptor SupplyGraph)
{
    private readonly SupplyGraphDescriptor _supplyGraph = SupplyGraph ?? throw new ArgumentNullException(nameof(SupplyGraph));
    public SupplyGraphDescriptor SupplyGraph
    {
        get => _supplyGraph;
        init => _supplyGraph = value ?? throw new ArgumentNullException(nameof(SupplyGraph));
    }
}

/// <summary>Independent local signal nodes and their internal and public terminal bindings.</summary>
public sealed record SignalPayload(IReadOnlyList<SignalNodeDescriptor> Nodes,
    IReadOnlyList<SignalEdge> Edges, IReadOnlyList<SignalPortBinding> Ports);

public sealed record FluidPayload(FluidProperties Properties, IReadOnlyList<FluidPortDescriptor> Ports);

/// <summary>Why an entry cannot enter, or be loaded from, the bundle. The number is the error's BUNDLE code.</summary>
public enum BundleErrorCode
{
    DuplicateId = 1,
    NonFinite = 2,
    UndefinedEnum = 3,
    BodyWithoutCollider = 4,
    DeclarationCount = 5,
    OutOfRange = 6,
    UnresolvedReference = 7,
    DuplicatePaletteOrder = 8,
    MissingAsset = 9,
    EmptyText = 10,
    /// <summary>A scene's <c>Loc_Port_</c> locator names no declared port (Story 9A.17), a <c>Loc_Socket_</c> or <c>Loc_Immersed_</c>
    /// locator names no declared snap socket or immersed port (D15), or a locator is stated twice.</summary>
    UndeclaredPortLocator = 11,
    /// <summary>A declared port has no <c>Loc_Port_&lt;socket&gt;</c> locator in its element's scene, or a declared snap socket or
    /// immersed port has no <c>Loc_Socket_&lt;Id&gt;</c> or <c>Loc_Immersed_&lt;Id&gt;</c> locator.</summary>
    MissingPortLocator = 12,
    /// <summary>A port's locator is not at the declared anchor or is not a direct child of its owning body's scene root, or a
    /// <c>Loc_Port_</c> node is a scene root. A locator pose the scene parser cannot read is refused under the parser's code, naming the
    /// locator: <see cref="MalformedScene"/> for unreadable text or a transform that cannot be decomposed, <see cref="OutOfRange"/> for a
    /// nonpositive or mirrored scale, and <see cref="NonFinite"/> for a non-finite number.</summary>
    PortLocatorDisagrees = 13,
    /// <summary>One element declares the same socket twice.</summary>
    DuplicatePort = 14,
    /// <summary>A Signal port without a signal kind, or a non-Signal port with one.</summary>
    PortSignalKind = 15,
    /// <summary>A scene node whose name carries a <c>-col_</c> infix without the <c>col_</c> prefix; the infix never names a collider
    /// proxy.</summary>
    ProxyNameInfix = 16,
    /// <summary>Scene syntax the build cannot read: a malformed section, value, number or quaternion; a line that is neither blank, a
    /// comment, a section header nor a one-line <c>key = value</c>, or a line before the first section; a section attribute or value
    /// stated twice; a sub-resource without its id or type; a node without a valid name; a root that is not a Node3D; a transform that
    /// cannot be decomposed; a cylinder cap that is neither true nor false; or a snap-socket locator without its bore.</summary>
    MalformedScene = 17,
    /// <summary>A collider proxy the build cannot take as authored: an unsupported node or shape kind (including <c>col_capsule</c> and
    /// <c>col_hull</c>), a shape that is not a local sub-resource, a shape value left to its default, a nonuniform scale the shape cannot
    /// take, an open cylinder without both caps open or without its wall, or a tapered cylinder mesh.</summary>
    UnsupportedColliderProxy = 18,
    /// <summary>Inconsistent collider ownership. A package's colliders are its scene's proxies, so this covers: an ownership that does
    /// not name the base and every moving body; overlapping body roots; or a mechanical payload whose moving-body collider lists do
    /// not number exactly its moving bodies.</summary>
    SceneColliderOwnership = 19,
    /// <summary>A declaration value admission would refuse, carried with its typed <see cref="BundleError.Refusal"/>: a
    /// parameter-driven collider dimension below its floor at one of its parameters' extremes (Physics Core §3.1, Thinnest Admitted
    /// Solid).</summary>
    AdmissionRefused = 20,
    /// <summary>A <c>col_</c> mesh collider proxy that would be drawn: its <c>MeshInstance3D</c> does not carry <c>visible = false</c>
    /// (ENGINE-CAPABILITY-INSTANCES D4). A proxy is collision geometry only; visible art is never taken as a collider. A
    /// <c>CollisionShape3D</c> proxy is never drawn.</summary>
    VisibleColliderProxy = 21,
    /// <summary>A <see cref="GeometryParameterBinding"/> of a hinge, port, rim or socket drives a component other than <c>OffsetX</c>,
    /// <c>OffsetY</c> or <c>OffsetZ</c>: only a collider has a size to bind.</summary>
    GeometryBindingComponentNotOffset = 22
}

/// <summary>One validation failure, naming the entry's source (its package, or its element id in a loaded bundle) and the field.</summary>
public sealed record BundleError(BundleErrorCode Code, string Detail)
{
    /// <summary>Admission's typed reason, for an <see cref="BundleErrorCode.AdmissionRefused"/> error; null for every other code.</summary>
    public AdmissionRefusal? Refusal { get; init; }

    public string Text => $"BUNDLE{(int)Code:000}";
    public override string ToString() => $"{Text} {Detail}";
}

/// <summary>One bundle entry and the name its errors report.</summary>
public sealed record NamedEntry(string Source, BundleEntry Entry);

public interface IBundleServices
{
    BundleEntry Entry(IPuzzleElementDeclaration declaration);
    string WriteEntries(IEnumerable<BundleEntry> entries);
    BundleDocument Read(string json);
    IReadOnlyList<BundleError> Validate(IReadOnlyList<NamedEntry> entries);
    IReadOnlyDictionary<string, float> Parameters(BundleEntry entry, IReadOnlyDictionary<string, float>? supplied = null);
    IReadOnlyList<ColliderDescriptor> Colliders(BundleEntry entry, IReadOnlyDictionary<string, float>? supplied = null);
    IReadOnlyList<ColliderDescriptor> BodyColliders(BundleEntry entry, PackageBodyIndex body, IReadOnlyDictionary<string, float>? supplied = null);
    IReadOnlyList<SnapSocket> Sockets(BundleEntry entry, IReadOnlyDictionary<string, float>? supplied = null);
    IReadOnlyList<RunControlLane> Lanes(BundleEntry entry, string key);
    bool IsBoundToNonLane(BundleEntry entry, string key);
}
