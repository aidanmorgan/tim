using System;
using System.Collections.Generic;
using System.Collections.Frozen;
using System.Linq;
using CuriousContraptions.Gpu;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using System.Numerics;
using System.Text.Json.Serialization;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Abstractions.Signal;

public enum TimerCompletionPolicy : byte { Latch, Rearm }
public enum TimerBoundary : byte { BeforeNetworks, BeforePhysics }
public enum TimerElapsedSignal : byte { None, Activation }
/// <summary>A signal node's terminals. <see cref="Output"/> is its pulse or level; <see cref="Crossing"/> is a threshold's pulse on its
/// declared crossings, beside its level.</summary>
public enum SignalTerminal : byte { Input, Set, Reset, Output, Crossing }
public enum SignalNodeKind : byte { Contact, Indicator, Timer, Orientation, Passage, Threshold, Oscillator, PulseCount, Memory, PhysicalRequest, Integrity, Edge, Boolean }

/// <summary>Which transitions a crossing or an edge node pulses on.</summary>
public enum EdgePolarity : byte { Rising = 1, Falling = 2, Both = 3 }

/// <summary>Whether a threshold asserts at and above its on level, or at and below it.</summary>
public enum ThresholdSense : byte { AtOrAbove = 1, AtOrBelow = 2 }

/// <summary>How a threshold's second level is given: a value in the observation's unit, or a ratio of the on level.</summary>
public enum ThresholdLevelKind : byte { Value = 1, RatioOfOn = 2 }

/// <summary>What a coordinate observation measures: its position, or its distance from one of a slider's stops.</summary>
public enum CoordinateMeasure : byte { Position = 1, FromLower = 2, FromUpper = 3 }

/// <summary>One declared input of a boolean node, local to its package; a node's inputs are told apart by these ids.</summary>
public readonly record struct SignalInputId
{
    public string Value { get; }
    public SignalInputId(string value) { ArgumentException.ThrowIfNullOrWhiteSpace(value); Value = value; }
}

/// <summary>One terminal of one node. <see cref="Input"/> names the declared input of a boolean node when <see cref="Terminal"/> is
/// <see cref="SignalTerminal.Input"/>, and is null on every other endpoint.</summary>
public readonly record struct SignalEndpoint(SignalNodeId Node, SignalTerminal Terminal, SignalInputId? Input = null);
public readonly record struct SignalEdge(SignalEndpoint Source, SignalEndpoint Target);
public readonly record struct SignalPortBinding(PortId Port, SignalEndpoint Endpoint);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "Operation")]
[JsonDerivedType(typeof(SignalContactDescriptor), "Contact")]
[JsonDerivedType(typeof(SignalIndicatorDescriptor), "Indicator")]
[JsonDerivedType(typeof(SignalTimerDescriptor), "Timer")]
[JsonDerivedType(typeof(SignalOrientationDescriptor), "Orientation")]
[JsonDerivedType(typeof(SignalPassageDescriptor), "Passage")]
[JsonDerivedType(typeof(SignalThresholdDescriptor), "Threshold")]
[JsonDerivedType(typeof(SignalOscillatorDescriptor), "Oscillator")]
[JsonDerivedType(typeof(SignalPulseCountDescriptor), "PulseCount")]
[JsonDerivedType(typeof(SignalMemoryDescriptor), "Memory")]
[JsonDerivedType(typeof(SignalPhysicalRequestDescriptor), "PhysicalRequest")]
[JsonDerivedType(typeof(SignalIntegrityDescriptor), "Integrity")]
[JsonDerivedType(typeof(SignalSupplyEdgeDescriptor), "Edge")]
[JsonDerivedType(typeof(SignalBooleanDescriptor), "Boolean")]
public abstract record SignalNodeDescriptor(SignalNodeId Id)
{
    // Only descriptors declared here can supply a kind. A derived record created by a caller
    // remains unsupported, including when its base record was copied.
    private protected virtual SignalNodeKind? DeclaredKind => null;

    [JsonIgnore]
    public SignalNodeKind Kind => DeclaredKind ?? throw new System.InvalidOperationException("Unsupported signal operation.");

    public bool TryGetKind(out SignalNodeKind kind)
    {
        var declared = DeclaredKind;
        kind = declared.GetValueOrDefault();
        return declared.HasValue;
    }

    private protected virtual IEnumerable<ParameterId> Parameters => [];
    private protected virtual TimerElapsedSignal RoutedElapsedSignal => TimerElapsedSignal.None;
    private protected virtual bool RoutesCrossing => false;

    /// <summary>Every parameter this node's declaration reads.</summary>
    public IEnumerable<ParameterId> BoundParameters() => Parameters;
    public TimerElapsedSignal DeclaredElapsedSignal() => RoutedElapsedSignal;
    /// <summary>Whether this node declares a crossing pulse.</summary>
    public bool EmitsCrossing() => RoutesCrossing;

    private protected static IEnumerable<ParameterId> Read(params MechanicalValue[] values) => values.SelectMany(static value =>
        new[] { value.Parameter, value.Product?.Left.Parameter, value.Product?.Right.Parameter }).OfType<string>().Select(static key => new ParameterId(key));
}

public sealed record SignalTimerDescriptor(SignalNodeId Id, ParameterId DurationParameter,
    TimerCompletionPolicy Completion, TimerBoundary Boundary, TimerElapsedSignal ElapsedSignal) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Timer;
    private protected override IEnumerable<ParameterId> Parameters => [DurationParameter];
    private protected override TimerElapsedSignal RoutedElapsedSignal => ElapsedSignal;
}
public sealed record SignalContactDescriptor(SignalNodeId Id, PackageBodyIndex Body, ParameterId ThresholdParameter,
    TargetSelector Target = default) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Contact;
    private protected override IEnumerable<ParameterId> Parameters => [ThresholdParameter];
}
public sealed record SignalIndicatorDescriptor(SignalNodeId Id) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Indicator;
}
/// <summary>A passage aperture on its frame body (any body of the package, static or dynamic): its centre and orientation relative to
/// the instance root, its radius, its rearm clearance and its minimum crossing speed, a constant or a metre-per-second parameter in
/// [0, 64] (0 counts every forward crossing).</summary>
public sealed record SignalPassageDescriptor(SignalNodeId Id, PackageBodyIndex Frame, Vector3 LocalPosition,
    Quaternion LocalRotation, float ApertureRadius, float RearmClearance, MechanicalValue MinimumCrossingSpeed) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Passage;
}
public sealed record SignalOrientationDescriptor(SignalNodeId Id, PackageBodyIndex Body,
    float ThresholdDegrees) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Orientation;
}

/// <summary>One committed scalar of this package that a threshold observes, and the unit its levels are declared in. A domain that adds
/// a scalar adds one descriptor here and one member of <see cref="ScalarObservationKind"/>.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "Scalar")]
[JsonDerivedType(typeof(ContactLoadObservation), "ContactLoad")]
[JsonDerivedType(typeof(CoordinateObservation), "Coordinate")]
[JsonDerivedType(typeof(GasPressureObservation), "GasPressure")]
[JsonDerivedType(typeof(StoreFractionObservation), "StoreFraction")]
[JsonDerivedType(typeof(SourceFractionObservation), "SourceFraction")]
[JsonDerivedType(typeof(ConsumerGrantObservation), "ConsumerGrant")]
public abstract record ScalarObservationDescriptor
{
    // As a node's kind: only observations declared here supply a unit.
    private protected virtual ParameterUnit? DeclaredUnit => null;

    public bool TryGetUnit(out ParameterUnit unit)
    {
        var declared = DeclaredUnit;
        unit = declared.GetValueOrDefault();
        return declared.HasValue;
    }
}
/// <summary>The mass (kg) resting on one face of <see cref="Frame"/> (CAT-052 §2).</summary>
public sealed record ContactLoadObservation(PackageBodyIndex Frame, int RegionCollider, Vector3 LocalNormal, float MinimumAlignment,
    float ContactDistance, float DepthMargin, IReadOnlyList<int> SupportingColliders) : ScalarObservationDescriptor
{
    private protected override ParameterUnit? DeclaredUnit => ParameterUnit.Kilogram;
}
/// <summary>A joint coordinate, driven or passive: a slider's travel or its distance from a stop (m), or a hinge's accumulated angle
/// (degrees).</summary>
public sealed record CoordinateObservation(CoordinateReference Coordinate, CoordinateMeasure Measure) : ScalarObservationDescriptor
{
    private protected override ParameterUnit? DeclaredUnit =>
        Coordinate.Kind == CoordinateKind.Prismatic ? ParameterUnit.Metre : ParameterUnit.Degree;
}
/// <summary>A gas store's absolute pressure (Pa).</summary>
public sealed record GasPressureObservation(LocalGasStoreId Store) : ScalarObservationDescriptor
{
    private protected override ParameterUnit? DeclaredUnit => ParameterUnit.Pascal;
}
/// <summary>An energy store's balance over its capacity, from 0 to 1.</summary>
public sealed record StoreFractionObservation(LocalEnergyStoreId Store) : ScalarObservationDescriptor
{
    private protected override ParameterUnit? DeclaredUnit => ParameterUnit.None;
}
/// <summary>The remaining charge of a store-paid supply source over its capacity, from 0 to 1.</summary>
public sealed record SourceFractionObservation(LocalSupplyNodeId Source) : ScalarObservationDescriptor
{
    private protected override ParameterUnit? DeclaredUnit => ParameterUnit.None;
}
/// <summary>What a consumer with a standing draw was granted in the committed tick (W); 0 W while it is unpowered or unwired.</summary>
public sealed record ConsumerGrantObservation(LocalSupplyNodeId Consumer) : ScalarObservationDescriptor
{
    private protected override ParameterUnit? DeclaredUnit => ParameterUnit.Watt;
}

/// <summary>A threshold's off or re-arm level.</summary>
public readonly record struct ThresholdLevel(ThresholdLevelKind Kind, MechanicalValue Value)
{
    public static ThresholdLevel At(MechanicalValue value) => new(ThresholdLevelKind.Value, value);
    public static ThresholdLevel OfOn(float ratio) => new(ThresholdLevelKind.RatioOfOn, MechanicalValue.Fixed(ratio));

    /// <summary>The level in the observation's unit, from an on level of <paramref name="on"/>.</summary>
    public float Resolve(float on, IReadOnlyDictionary<string, float> parameters) => Kind switch
    {
        ThresholdLevelKind.Value => Value.Evaluate(parameters),
        ThresholdLevelKind.RatioOfOn => Value.Evaluate(parameters) * on,
        _ => throw new ArgumentException("Undefined threshold level.")
    };
}

/// <summary>A level over one committed scalar (Sensors §2, Threshold Node). It asserts once the scalar has stood at or past
/// <see cref="On"/> for <see cref="AssertHold"/> seconds, and releases once it has stood short of <see cref="Off"/> for
/// <see cref="ReleaseHold"/> seconds; each hold is a whole number of ticks, rounded up. With a <see cref="Rearm"/> level it asserts
/// again only after the scalar has reached that level. <see cref="Crossing"/> names the changes that also pulse its
/// <see cref="SignalTerminal.Crossing"/> terminal.</summary>
public sealed record SignalThresholdDescriptor(SignalNodeId Id, ScalarObservationDescriptor Observation, ThresholdSense Sense,
    MechanicalValue On, ThresholdLevel Off, MechanicalValue AssertHold = default, MechanicalValue ReleaseHold = default,
    ThresholdLevel? Rearm = null, EdgePolarity? Crossing = null) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Threshold;
    private protected override IEnumerable<ParameterId> Parameters =>
        Read(On, Off.Value, AssertHold, ReleaseHold, Rearm?.Value ?? default);
    private protected override bool RoutesCrossing => Crossing.HasValue;
}

/// <summary>A pulse source on the power of one supply node of its own package: one pulse per declared transition, in the tick the node
/// changes. It never pulses for the state its supply holds when a Run starts.</summary>
public sealed record SignalSupplyEdgeDescriptor(SignalNodeId Id, LocalSupplyNodeId Supply, EdgePolarity Polarity) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Edge;
}

/// <summary>A level combining two or more declared level inputs under one closed logic operation; an unwired input reads false.</summary>
public sealed record SignalBooleanDescriptor(SignalNodeId Id, LogicGateOperation Combination, IReadOnlyList<SignalInputId> Inputs)
    : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Boolean;
}

/// <summary>A clock: one pulse per interval while <see cref="Supply"/>, a supply node of its own package, is powered.</summary>
public sealed record SignalOscillatorDescriptor(SignalNodeId Id, ParameterId IntervalParameter,
    LocalSupplyNodeId Supply) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Oscillator;
    private protected override IEnumerable<ParameterId> Parameters => [IntervalParameter];
}
public sealed record SignalPulseCountDescriptor(SignalNodeId Id, ParameterId TargetParameter) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.PulseCount;
    private protected override IEnumerable<ParameterId> Parameters => [TargetParameter];
}
public sealed record SignalMemoryDescriptor(SignalNodeId Id) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Memory;
}
public sealed record SignalPhysicalRequestDescriptor(SignalNodeId Id, LocalPhysicalRequestTarget Target,
    PhysicalRequestOperation Request) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.PhysicalRequest;
}
/// <summary>A pulse source on an integrity observer of its own element (Sensors §3): one pulse per occurrence of that observer, in the
/// tick after the occurrence's commit. The observer's own <c>IntegrityBroken</c> record publishes the occurrence; the node publishes
/// no record of its own.</summary>
public sealed record SignalIntegrityDescriptor(SignalNodeId Id, LocalIntegrityObservationId Observation) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Integrity;
}

/// <summary>What one signal operation is: the kinds of its input, output, set and reset terminals, whether it combines named inputs, its
/// event, its physical sensor, the one contact state it presents, and whether its output is delayed past the tick of its input.</summary>
public readonly record struct SignalDescriptorRoute(
    PortSignalKind? Input = null, PortSignalKind? Output = null, bool Sets = false, bool Resets = false, bool NamedInputs = false,
    SimulationEventKind Event = SimulationEventKind.None, ActivationSensor Sensor = ActivationSensor.None,
    SignalContactState? Contact = null, bool Delayed = false)
{
    public PortSignalKind? OutputWhen(TimerElapsedSignal elapsed) =>
        Delayed && elapsed != TimerElapsedSignal.Activation ? null : Output;

    public SimulationEventKind EventWhen(TimerElapsedSignal elapsed) =>
        OutputWhen(elapsed).HasValue ? Event : SimulationEventKind.None;

    public static bool Delays(SignalNodeDescriptor node) =>
        node.TryGetKind(out var kind) && TryGet(kind, out var route) && route.Delayed;

    internal static SignalDescriptorRoute For(SignalNodeKind kind) => Routes[kind];

    private static readonly FrozenDictionary<SignalNodeKind, SignalDescriptorRoute> Routes =
        new Dictionary<SignalNodeKind, SignalDescriptorRoute>
        {
            [SignalNodeKind.Contact] = new(Output: PortSignalKind.Pulse, Event: SimulationEventKind.TriggerActivated,
                Sensor: ActivationSensor.Contact, Contact: SignalContactState.Latched),
            [SignalNodeKind.Indicator] = new(Input: PortSignalKind.Level, Contact: SignalContactState.Asserted),
            [SignalNodeKind.Timer] = new(PortSignalKind.Pulse, PortSignalKind.Pulse, Event: SimulationEventKind.TriggerActivated,
                Contact: SignalContactState.TimerCounting, Delayed: true),
            [SignalNodeKind.Orientation] = new(Output: PortSignalKind.Pulse, Event: SimulationEventKind.TriggerActivated,
                Sensor: ActivationSensor.Orientation, Contact: SignalContactState.Latched),
            [SignalNodeKind.Passage] = new(Output: PortSignalKind.Pulse, Event: SimulationEventKind.Passage,
                Sensor: ActivationSensor.Passage, Contact: SignalContactState.Latched),
            [SignalNodeKind.Threshold] = new(Output: PortSignalKind.Level, Event: SimulationEventKind.LevelChanged,
                Contact: SignalContactState.Asserted),
            [SignalNodeKind.Oscillator] = new(Output: PortSignalKind.Pulse, Event: SimulationEventKind.TriggerActivated),
            [SignalNodeKind.PulseCount] = new(PortSignalKind.Pulse, PortSignalKind.Pulse, Resets: true,
                Event: SimulationEventKind.ThresholdReached, Contact: SignalContactState.Latched),
            [SignalNodeKind.Memory] = new(Output: PortSignalKind.Level, Sets: true, Resets: true,
                Event: SimulationEventKind.MemoryChanged, Contact: SignalContactState.Latched),
            [SignalNodeKind.PhysicalRequest] = new(Input: PortSignalKind.Pulse),
            [SignalNodeKind.Integrity] = new(Output: PortSignalKind.Pulse, Sensor: ActivationSensor.Integrity),
            [SignalNodeKind.Edge] = new(Output: PortSignalKind.Pulse, Event: SimulationEventKind.TriggerActivated),
            [SignalNodeKind.Boolean] = new(PortSignalKind.Level, PortSignalKind.Level, NamedInputs: true,
                Event: SimulationEventKind.LevelChanged, Contact: SignalContactState.Asserted),
        }.ToFrozenDictionary();

    public static bool TryGet(SignalNodeKind kind, out SignalDescriptorRoute route) => Routes.TryGetValue(kind, out route);
}
