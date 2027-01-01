using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Fluid;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Bundle;

/// <summary>Writes and reads the bundle. f32 values are written in shortest round-trip form, vectors as [x, y, z] and quaternions as
/// [x, y, z, w]; enums are written by name, and reading rejects an unknown name, a number in place of a name, an unknown field, a
/// missing field and a null where a value is required. Serialisation is source generated, so the trimmed game reads the same schema
/// the generator writes.</summary>
public static class BundleSchema
{
    public static BundleEntry Entry(IPuzzleElementDeclaration declaration)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        return new(declaration.Metadata, Domains(declaration.SupportedDomains), declaration.Footprint, declaration.Ports,
            [], declaration.Events,
            declaration is IMechanicalElement mechanical ? Mechanical(mechanical) : null,
            declaration is ISupplyElement supply ? new ElectricalPayload(supply.SupplyGraph) : null,
            declaration is ISignalElement signal ? new SignalPayload(signal.SignalNodes, signal.SignalEdges, signal.SignalPorts) : null,
            declaration is IFluidElement fluid ? new FluidPayload(fluid.FluidProperties, fluid.FluidPorts) : null,
            declaration is IParameterizedGeometryElement geometry ? geometry.GeometryBindings : [],
            declaration is ISnapSocketElement sockets ? new SnapSocketPayload(sockets.SnapSockets) : null,
            declaration is IImmersedPortElement immersed ? new ImmersedPortPayload(immersed.ImmersedPorts) : null,
            declaration.Presentation)
            { MaterialBindings = declaration is IParameterizedMaterialElement material ? material.MaterialBindings : [] };
    }

    private static MechanicalPayload Mechanical(IMechanicalElement mechanical) =>
        new MechanicalPayload(mechanical.KinematicMode, mechanical.MassFrame, mechanical.AnchorPoints,
                    mechanical is ISliderElement slider ? slider.Sliders : [],
                    mechanical is IHingeElement hinge ? hinge.Hinges : [],
                    mechanical is ICompliantSurfaceElement compliant ? compliant.CompliantSurface : null,
                    mechanical is IDrivenSurfaceElement driven ? driven.DrivenSurfaces : [],
                    mechanical is IMechanicalTransmissionElement transmissions ? transmissions.Transmissions : [])
                { TargetClasses = mechanical is ITargetClassElement classed ? classed.TargetClasses : [],
                    ResidenceSensors = mechanical is IResidenceSensorElement sensor ? sensor.ResidenceSensors : [],
                    PlanarGuides = mechanical is IPlanarGuideElement guide ? guide.PlanarGuides : [],
                    Extrusions = mechanical is IClippedExtrusionElement extrusion ? extrusion.Extrusions : [],
                    Retentions = mechanical is IPrismaticRetentionElement retention ? retention.Retentions : [],
                    EnergyStores = mechanical is IEnergyStoreElement storage ? storage.EnergyStores : [],
                    ContactWorks = mechanical is IContactWorkElement work ? work.ContactWorks : [],
                    ChamberRegions = mechanical is IChamberRegionElement chamber ? chamber.ChamberRegions : [],
                    GasStores = mechanical is IGasStoreElement gas ? gas.GasStores : [],
                    GasShapes = mechanical is IGasShapeElement shape ? shape.GasShapes : [],
                    IntegrityObservers = mechanical is IContactIntegrityElement integrity ? integrity.IntegrityObservers : [],
                    ContactTouches = mechanical is IContactTouchElement touch ? touch.ContactTouches : [],
                    AmbientLoads = mechanical is IAmbientLoadElement ambient ? ambient.AmbientLoads : [],
                    AirflowSources = mechanical is IAirflowSourceElement airflow ? airflow.AirflowSources : [],
                    AirflowReceivers = mechanical is IAirflowReceiverElement receiver ? receiver.AirflowReceivers : [],
                    RotaryAirflowCaptures = mechanical is IRotaryAirflowCaptureElement rotary ? rotary.RotaryAirflowCaptures : [],
                    CoordinateTravelObservers = mechanical is ICoordinateTravelElement travel ? travel.CoordinateTravelObservers : [],
                    FiniteWorkActuators = mechanical is IFiniteWorkActuatorElement actuator ? actuator.FiniteWorkActuators : [] };

    /// <summary>The bundle text for these entries, ordered by ordinal element id.</summary>
    public static string WriteEntries(IEnumerable<BundleEntry> entries) =>
        JsonSerializer.Serialize(new BundleDocument(entries.OrderBy(entry => entry.Metadata.Id, StringComparer.Ordinal).ToArray()),
            BundleJsonContext.Default.BundleDocument) + "\n";

    /// <summary>The bundle these bytes hold. Malformed input throws <see cref="JsonException"/>, including a null where a list holds
    /// references (an element, a parameter option or a moving body's collider list), which the nullable annotations cannot reject
    /// inside a list.</summary>
    public static BundleDocument Read(string json)
    {
        var document = JsonSerializer.Deserialize(json, BundleJsonContext.Default.BundleDocument) ?? throw new JsonException("The bundle is null.");
        for (var i = 0; i < document.Elements.Count; i++)
        {
            var entry = document.Elements[i] ?? throw new JsonException($"Elements[{i}] is null.");
            var parameters = entry.Metadata.Parameters;
            for (var p = 0; p < parameters.Count; p++)
                for (var o = 0; o < parameters[p].Options.Count; o++)
                    if (parameters[p].Options[o] is null)
                        throw new JsonException($"Elements[{i}].Metadata.Parameters[{p}].Options[{o}] is null.");
            var moving = entry.Mechanical?.MovingBodyColliders ?? [];
            for (var b = 0; b < moving.Count; b++)
                if (moving[b] is null) throw new JsonException($"Elements[{i}].Mechanical.MovingBodyColliders[{b}] is null.");
        }
        return document;
    }

    /// <summary>The declared domains one set bit each, in ascending bit order. An undefined bit is kept, so validation rejects it.</summary>
    public static IReadOnlyList<SimulationDomain> Domains(SimulationDomain domains) =>
        Enumerable.Range(0, 32).Select(bit => (SimulationDomain)(1u << bit)).Where(flag => (domains & flag) != 0).ToArray();
}

/// <summary>The bundle's source-generated serialisation contract. Every enum the schema reaches has its exact-name converter here
/// (the guard in BundleRoundTripTests checks the list against the schema's type graph).</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    AllowDuplicateProperties = false,
    NewLine = "\n",
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    Converters =
    [
        typeof(Vector2Converter), typeof(Vector3Converter), typeof(QuaternionConverter), typeof(ParameterIdConverter), typeof(PackageBodyIndexConverter),
        typeof(PortIdConverter), typeof(SignalNodeIdConverter), typeof(SignalInputIdConverter), typeof(LocalSupplyNodeIdConverter), typeof(LocalSupplyInputIdConverter), typeof(LocalContactWorkIdConverter),
        typeof(LocalGasStoreIdConverter), typeof(LocalMechanicalTransmissionIdConverter), typeof(LocalPrismaticRetentionIdConverter), typeof(PhysicalRequestTargetConverter), typeof(AnimationPeakPhaseConverter),
        typeof(ExactEnumConverter<ElementCategory>), typeof(ExactEnumConverter<ParameterUnit>), typeof(ExactEnumConverter<ParameterKind>), typeof(ExactEnumConverter<ParameterEditorPolicy>), typeof(ExactEnumConverter<ParameterRunEdit>),
        typeof(ExactEnumConverter<SimulationDomain>), typeof(ExactEnumConverter<PortDirection>), typeof(ExactEnumConverter<PortSignalKind>),
        typeof(ExactEnumConverter<CoordinateKind>), typeof(ExactEnumConverter<CuriousContraptions.Gpu.EnergyExpressionKind>), typeof(ExactEnumConverter<CuriousContraptions.Gpu.SensorParticipation>), typeof(ExactEnumConverter<CuriousContraptions.Gpu.PhysicalRequestTargetKind>),
        typeof(ExactEnumConverter<RopeAttachmentRole>), typeof(ExactEnumConverter<CuriousContraptions.Gpu.AirflowSampling>),
        typeof(ExactEnumConverter<CuriousContraptions.Gpu.ContactOwnerForm>), typeof(ExactEnumConverter<CuriousContraptions.Gpu.IntegrityRepeat>),
        typeof(ExactEnumConverter<CuriousContraptions.Gpu.ResidenceOccupancy>),
        typeof(ExactEnumConverter<PortRole>), typeof(ExactEnumConverter<ColliderShapeKind>), typeof(ExactEnumConverter<CollisionParticipation>), typeof(ExactEnumConverter<SimulationEventKind>), typeof(ExactEnumConverter<KinematicMode>),
        typeof(ExactEnumConverter<BoxFace>), typeof(ExactEnumConverter<RevoluteTravel>), typeof(ExactEnumConverter<TargetSelectorKind>),
        typeof(ExactEnumConverter<SupplyTerminal>), typeof(ExactEnumConverter<LogicGateOperation>),typeof(ExactEnumConverter<SignalTerminal>), typeof(ExactEnumConverter<SignalContactState>),typeof(ExactEnumConverter<TimerCompletionPolicy>),
        typeof(ExactEnumConverter<TimerBoundary>), typeof(ExactEnumConverter<TimerElapsedSignal>),
        typeof(ExactEnumConverter<FluidPortRole>), typeof(ExactEnumConverter<MechanicalValueSource>), typeof(ExactEnumConverter<TransmissionConstraintKind>), typeof(ExactEnumConverter<PhysicalRequestOperation>),
        typeof(ExactEnumConverter<EdgePolarity>), typeof(ExactEnumConverter<ThresholdSense>), typeof(ExactEnumConverter<ThresholdLevelKind>), typeof(ExactEnumConverter<CoordinateMeasure>),
        typeof(ExactEnumConverter<PrismaticTargetSelection>), typeof(ExactEnumConverter<PrismaticInactiveResponse>),
        typeof(ExactEnumConverter<MaterialComponent>), typeof(ExactEnumConverter<PrincipalMomentOperation>), typeof(ExactEnumConverter<BodyMassSourceKind>), typeof(ExactEnumConverter<GeometryComponent>), typeof(ExactEnumConverter<GeometryTargetKind>),typeof(ExactEnumConverter<SnapSocketKind>),
        typeof(ExactEnumConverter<PresentationAxes>), typeof(ExactEnumConverter<PresentationProperty>),
        typeof(ExactEnumConverter<PresentationDriver>), typeof(ExactEnumConverter<PresentationValueMapping>), typeof(ExactEnumConverter<PresentationCurve>),
        typeof(ExactEnumConverter<PresentationOverlap>),
        typeof(ExactEnumConverter<CuriousContraptions.Presentation.AnimationImpulseVisibility>),
        typeof(ExactEnumConverter<CuriousContraptions.Presentation.AnimationImpulseTiming>),
        typeof(ExactEnumConverter<PresentationEventMagnitude>)
    ])]
[JsonSerializable(typeof(BundleDocument))]
internal sealed partial class BundleJsonContext : JsonSerializerContext;

/// <summary>Enums by exact member name only: a number, a different case, surrounding space or a comma-joined flag list is rejected on
/// read, and a value with no single member name is rejected on write.</summary>
internal sealed class ExactEnumConverter<TEnum> : JsonConverter<TEnum> where TEnum : struct, Enum
{
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw new JsonException($"Expected a {typeof(TEnum).Name} name.");
        var name = reader.GetString();
        return CuriousContraptions.Gpu.ClosedSet.TryParseName<TEnum>(name, out var value) ? value
            : throw new JsonException($"'{name}' is not a {typeof(TEnum).Name} name.");
    }

    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Enum.GetName(value) ?? throw new JsonException($"{typeof(TEnum).Name} {value} has no member name."));
}

/// <summary>The bundle boundary represents an extensible parameter identity as one required nonempty string.</summary>
internal sealed class PackageBodyIndexConverter : JsonConverter<PackageBodyIndex>
{
    public override PackageBodyIndex Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out var value) || value < 0)
            throw new JsonException("A package body index is a nonnegative integer.");
        return new(value);
    }
    public override void Write(Utf8JsonWriter writer, PackageBodyIndex value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value.Value);
}

internal sealed class ParameterIdConverter : JsonConverter<ParameterId>
{
    public override ParameterId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String || string.IsNullOrWhiteSpace(reader.GetString()))
            throw new JsonException("A mass binding requires a parameter identity.");
        return new(reader.GetString()!);
    }

    public override void Write(Utf8JsonWriter writer, ParameterId value, JsonSerializerOptions options)
    {
        if (value == default) throw new JsonException("A mass binding requires a parameter identity.");
        writer.WriteStringValue(value.Value);
    }
}

internal sealed class SignalNodeIdConverter : JsonConverter<SignalNodeId>
{
    public override SignalNodeId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String || !SignalNodeId.Admits(reader.GetString()))
            throw new JsonException("A signal node requires an identity.");
        return new(reader.GetString()!);
    }
    public override void Write(Utf8JsonWriter writer, SignalNodeId value, JsonSerializerOptions options)
    {
        if (value == default) throw new JsonException("A signal node requires an identity.");
        writer.WriteStringValue(value.Value);
    }
}

internal sealed class SignalInputIdConverter : JsonConverter<SignalInputId>
{
    public override SignalInputId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String || string.IsNullOrWhiteSpace(reader.GetString()))
            throw new JsonException("A signal input requires an identity.");
        return new(reader.GetString()!);
    }
    public override void Write(Utf8JsonWriter writer, SignalInputId value, JsonSerializerOptions options)
    {
        if (value == default) throw new JsonException("A signal input requires an identity.");
        writer.WriteStringValue(value.Value);
    }
}

internal sealed class PortIdConverter : JsonConverter<PortId>
{
    public override PortId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String || string.IsNullOrWhiteSpace(reader.GetString()))
            throw new JsonException("A port requires an identity.");
        return new(reader.GetString()!);
    }

    public override void Write(Utf8JsonWriter writer, PortId value, JsonSerializerOptions options)
    {
        if (value == default) throw new JsonException("A port requires an identity.");
        writer.WriteStringValue(value.Value);
    }
}

internal sealed class LocalMechanicalTransmissionIdConverter : JsonConverter<LocalMechanicalTransmissionId>
{
    public override LocalMechanicalTransmissionId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetUInt32(out var value) || value == 0)
            throw new JsonException("A mechanical transmission id is a nonzero unsigned integer.");
        return new(value);
    }

    public override void Write(Utf8JsonWriter writer, LocalMechanicalTransmissionId value, JsonSerializerOptions options)
    {
        if (value.Value == 0) throw new JsonException("A mechanical transmission id is nonzero.");
        writer.WriteNumberValue(value.Value);
    }
}

internal sealed class LocalPrismaticRetentionIdConverter : JsonConverter<LocalPrismaticRetentionId>
{
    public override LocalPrismaticRetentionId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetUInt32(out var value) || value == 0)
            throw new JsonException("A prismatic retention id is a nonzero unsigned integer.");
        return new(value);
    }

    public override void Write(Utf8JsonWriter writer, LocalPrismaticRetentionId value, JsonSerializerOptions options)
    {
        if (value.Value == 0) throw new JsonException("A prismatic retention id is nonzero.");
        writer.WriteNumberValue(value.Value);
    }
}

internal sealed class Vector2Converter : JsonConverter<Vector2>
{
    public override Vector2 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        Span<float> values = stackalloc float[2];
        Components.Read(ref reader, values);
        return new(values[0], values[1]);
    }

    public override void Write(Utf8JsonWriter writer, Vector2 value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(value.X);
        writer.WriteNumberValue(value.Y);
        writer.WriteEndArray();
    }
}

internal sealed class Vector3Converter : JsonConverter<Vector3>
{
    public override Vector3 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        Span<float> values = stackalloc float[3];
        Components.Read(ref reader, values);
        return new(values[0], values[1], values[2]);
    }

    public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(value.X);
        writer.WriteNumberValue(value.Y);
        writer.WriteNumberValue(value.Z);
        writer.WriteEndArray();
    }
}

internal sealed class QuaternionConverter : JsonConverter<Quaternion>
{
    public override Quaternion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        Span<float> values = stackalloc float[4];
        Components.Read(ref reader, values);
        return new(values[0], values[1], values[2], values[3]);
    }

    public override void Write(Utf8JsonWriter writer, Quaternion value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(value.X);
        writer.WriteNumberValue(value.Y);
        writer.WriteNumberValue(value.Z);
        writer.WriteNumberValue(value.W);
        writer.WriteEndArray();
    }
}

internal static class Components
{
    /// <summary>Reads exactly <paramref name="values"/>.Length numbers as one array.</summary>
    public static void Read(ref Utf8JsonReader reader, scoped Span<float> values)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException($"Expected an array of {values.Length} numbers.");
        for (var i = 0; i < values.Length; i++)
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.Number)
                throw new JsonException($"Expected an array of {values.Length} numbers.");
            values[i] = reader.GetSingle();
        }
        if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray)
            throw new JsonException($"Expected an array of {values.Length} numbers.");
    }
}

internal sealed class LocalGasStoreIdConverter : JsonConverter<CuriousContraptions.Gpu.LocalGasStoreId>
{
    public override CuriousContraptions.Gpu.LocalGasStoreId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetUInt32(out var value) || value == 0)
            throw new JsonException("A gas store id is a nonzero unsigned integer.");
        return new(value);
    }

    public override void Write(Utf8JsonWriter writer, CuriousContraptions.Gpu.LocalGasStoreId value, JsonSerializerOptions options)
    {
        if (value.Value == 0) throw new JsonException("A gas store id is nonzero.");
        writer.WriteNumberValue(value.Value);
    }
}
