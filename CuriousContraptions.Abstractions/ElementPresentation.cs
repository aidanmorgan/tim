using System;
using System.Collections.Generic;
using System.Collections.Frozen;
using System.Linq;
using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Abstractions;

[Flags]
public enum PresentationAxes : byte { None = 0, X = 1, Y = 2, Z = 4, XZ = X | Z, All = X | Y | Z }

public enum PresentationProperty : byte
{
    LocalX, LocalY, LocalZ, LocalRotationZ, UniformScale, ScaleX, ScaleY, ScaleZ,
    AlbedoRed, AlbedoGreen, AlbedoBlue, EmissionRed, EmissionGreen, EmissionBlue, Visible
}

public enum PresentationDriver : byte
{
    /// <summary>A one-shot cue started by each event ring record of <see cref="PresentationBinding.Event"/> from the owning instance.</summary>
    Event,
    CommittedActivation, CommittedCount, CommittedOscillatorPhase,
    CommittedTimerProgress = 5, CommittedTimerPhase, CommittedSupply, CommittedCharge, CommittedActuatorDrive,
    CommittedContactLoadPhase, CommittedActuatorState, CommittedTimerRemaining, CommittedTimerActive, CommittedElectricalSocket,
    CommittedWheelAngle,
    /// <summary>The owner's committed compliant-surface deflection in metres (0 at rest): the value is From + (To − From) · deflection.</summary>
    CommittedSurfaceDeflection,
    CommittedTransmissionClosure,
    CommittedTransmissionPhase,
    CommittedRevoluteAngle,
    CommittedPrismaticPhase,
    CommittedRetentionReleased,
    CommittedStoredFraction,
    CommittedFiniteWorkState,
    CommittedGasRadius,
    CommittedFlowSpeed,
    /// <summary>Whether the named supply contact is closed, whatever supply reaches it.</summary>
    CommittedContactClosed
}

public enum PresentationValueMapping : byte { Identity = 1, SineCyclesToUnit = 2, StateValues = 3, ClampToEndpoints = 4 }

public enum ActuatorObservationState : byte { Unpowered, Powered, Blocked }

public readonly record struct PresentationStateValues(float State0, float State1, float State2)
{
    public bool IsFinite() => float.IsFinite(State0) && float.IsFinite(State1) && float.IsFinite(State2);

    public float Map(ActuatorObservationState state) => state switch
    {
        ActuatorObservationState.Unpowered => State0,
        ActuatorObservationState.Powered => State1,
        ActuatorObservationState.Blocked => State2,
        _ => throw new ArgumentOutOfRangeException(nameof(state))
    };

    public float Map(ContactLoadPhase phase) => phase switch
    {
        ContactLoadPhase.Empty => State0,
        ContactLoadPhase.Loaded => State1,
        ContactLoadPhase.Underweight => State2,
        _ => throw new ArgumentOutOfRangeException(nameof(phase))
    };

    public float Map(ActivationTimerPhase phase) => phase switch
    {
        ActivationTimerPhase.Ready => State0,
        ActivationTimerPhase.Counting => State1,
        ActivationTimerPhase.Finished => State2,
        _ => throw new ArgumentOutOfRangeException(nameof(phase))
    };

}

public readonly record struct PresentationFourStateValues(float State0, float State1, float State2, float State3)
{
    public bool IsFinite() => float.IsFinite(State0) && float.IsFinite(State1) && float.IsFinite(State2) && float.IsFinite(State3);

    public float Map(Mechanical.TransmissionEngagementPhase phase) => phase switch
    {
        Mechanical.TransmissionEngagementPhase.Open => State0,
        Mechanical.TransmissionEngagementPhase.Opening => State3,
        Mechanical.TransmissionEngagementPhase.Closing => State1,
        Mechanical.TransmissionEngagementPhase.Engaged => State2,
        _ => throw new ArgumentOutOfRangeException(nameof(phase))
    };
}

public enum PresentationCurve : byte { Linear, SmoothStep, SineSquaredPulse, ExponentialFollow, LinearDecay, CubicSmoothStep, SmoothRiseFall, IntegratedRate }
public enum PresentationOverlap : byte
{
    Replace, SaturatingSum, Maximum, HyperbolicTangentSum,
    /// <summary>The first event of a Run plays the cue, which then holds its end value; later ones change nothing until Reset. Events
    /// only.</summary>
    HoldFirst
}

/// <summary>Package body ordinal: zero is the authored root; subsequent ordinals name declared child bodies.</summary>
public readonly record struct PackageBodyIndex(int Value);
/// <summary>Which records of its kind cue an event binding: any record, or only one whose Magnitude is positive (an Impact that paid
/// energy, so an unpaid or empty-store hit leaves the cue at rest).</summary>
public enum PresentationEventMagnitude : byte { Any, Positive }

/// <summary>A package-owned property writer. Threshold selects count/charge levels. An
/// <see cref="PresentationDriver.Event"/> binding names the ring record kind that cues it and which of its records do (Story 9A.25b);
/// every committed driver names <see cref="SimulationEventKind.None"/> and <see cref="PresentationEventMagnitude.Any"/>. Values and time
/// are f32.</summary>
public readonly record struct PresentationBinding(
    string Node, PresentationProperty Property, PresentationDriver Driver, PresentationValueMapping Mapping,
    float From, float To, PresentationCurve Curve, float Duration,
    PresentationOverlap Overlap, float Threshold, float Response = 0f, PortId? Socket = null,
    SimulationEventKind Event = SimulationEventKind.None, PresentationEventMagnitude EventMagnitude = PresentationEventMagnitude.Any, SignalNodeId? SignalNode = null,
    CoordinateReference? Actuator = null, PortId? GuidePort = null, PresentationStateValues? StateValues = null,
    Electrical.LocalSupplyNodeId? SupplyNode = null, Mechanical.LocalMechanicalTransmissionId? Transmission = null,
    PresentationFourStateValues? FourStateValues = null, PrismaticPhaseValues? PrismaticValues = null, Mechanical.LocalPrismaticRetentionId? Retention = null, LocalFiniteWorkActuatorId? FiniteWork = null,
    LocalEnergyStoreId? Store = null, PresentationFiniteWorkValues? FiniteWorkValues = null, AnimationPeakPhase? ImpulsePeak = null,
    AnimationImpulseVisibility? ImpulseVisibility = null, AnimationImpulseTiming? ImpulseTiming = null,
    LocalColliderReference? GasShape = null, LocalIntegrityObservationId? Integrity = null,
    [property: System.Text.Json.Serialization.JsonRequired] LocalAirflowSourceId? Airflow = null,
    [property: System.Text.Json.Serialization.JsonRequired] ChoicePredicate? Selection = null)
{
    public bool IsSelected(IReadOnlyDictionary<string, float> parameters) =>
        Selection is not { } choice || parameters[choice.Parameter.Value] == choice.Option;
}

public readonly record struct PresentationBodyBinding(string Node, PackageBodyIndex Body, Vector3 RestOffset);
public readonly record struct PresentationSpanBinding(
    string MovingNode, Vector3 MovingAnchor, string SpanNode, Vector3 FixedAnchor, float RestLength);

/// <summary>An authored parameter changes a node component through multiplier * value + offset.</summary>
public readonly record struct PresentationParameterBinding(
    string Node, PresentationProperty Property, string Parameter, float Multiplier, float Offset);

public readonly record struct PresentationResizeParameter(string Parameter, PresentationAxes Axis);
public sealed record PresentationSizing(Vector3 Dimensions, Vector3 RadiusScale, Vector3 RadiusOffset,
    IReadOnlyList<PresentationResizeParameter> Parameters);

public sealed record ElementPresentation(
    float PickRadius, PresentationAxes ResizeAxes,
    IReadOnlyList<PresentationBinding> Bindings,
    IReadOnlyList<PresentationBodyBinding> Bodies,
    IReadOnlyList<PresentationSpanBinding> Spans,
    IReadOnlyList<PresentationParameterBinding> Parameters, PresentationSizing? Sizing = null);


[Flags]
public enum PresentationDriverFamily : byte { None = 0, Physical = 1, Level = 2, Discrete = 4, Event = 8 }

[Flags]
public enum PresentationReference : ushort
{
    None = 0, Signal = 1, Socket = 2, Source = 4, Guide = 8, Surface = 16, Airflow = 32,
    GasShape = 64, Integrity = 128, Work = 256, Store = 512, Retention = 1024,
    Transmission = 2048, Contact = 4096
}

public enum PresentationActuator : byte { None, JointDrive, RevoluteAngle, PrismaticDrive }
public enum PresentationStatePayload : byte { None, ThreeState, FourState, Prismatic, FiniteWork }

[Flags]
internal enum PresentationMappings : byte { None = 0, Identity = 1, Sine = 2, State = 4, Clamp = 8 }

public sealed class PresentationDriverRoute
{
    internal PresentationDriverRoute(PresentationDriverFamily family, PresentationMappings mappings,
        PresentationReference references, SignalNodeKind? signalKind = null,
        PresentationStatePayload payload = PresentationStatePayload.None, PresentationActuator actuator = PresentationActuator.None,
        bool unitBounded = false)
    {
        Family = family;
        Mappings = mappings;
        References = references;
        SignalKind = signalKind;
        Payload = payload;
        Actuator = actuator;
        UnitBounded = unitBounded;
    }

    public PresentationDriverFamily Family { get; }
    internal PresentationMappings Mappings { get; }
    private PresentationReference References { get; }
    public SignalNodeKind? SignalKind { get; }
    public PresentationStatePayload Payload { get; }
    public PresentationActuator Actuator { get; }
    public bool IsEvent => Family == PresentationDriverFamily.Event;
    public bool IsDiscrete => Family == PresentationDriverFamily.Discrete;
    internal bool UnitBounded { get; }

    public PresentationReference RequiredReferences(SimulationEventKind kind)
    {
        if (!IsEvent) return References;
        var physical = PresentationDriverRules.EventReferences.GetValueOrDefault(kind);
        return SimulationEvents.SignalSource(kind) ? physical | PresentationReference.Signal : physical;
    }
}

/// <summary>The single supported driver/curve contract shared by package and compiled admission.</summary>
public static class PresentationDriverRules
{
    private const PresentationMappings Scalar = PresentationMappings.Identity | PresentationMappings.Clamp;
    private const PresentationMappings Normalized = Scalar | PresentationMappings.Sine;

    private static readonly FrozenDictionary<PresentationDriver, PresentationDriverRoute> Drivers =
        new Dictionary<PresentationDriver, PresentationDriverRoute>
        {
            [PresentationDriver.Event] = new(PresentationDriverFamily.Event, PresentationMappings.Identity, PresentationReference.None),
            [PresentationDriver.CommittedActivation] = Level(PresentationReference.Signal),
            [PresentationDriver.CommittedCount] = Level(PresentationReference.Signal, SignalNodeKind.PulseCount),
            [PresentationDriver.CommittedOscillatorPhase] = NormalizedPhysical(PresentationReference.Signal, SignalNodeKind.Oscillator),
            [PresentationDriver.CommittedTimerProgress] = NormalizedPhysical(PresentationReference.Signal, SignalNodeKind.Timer),
            [PresentationDriver.CommittedTimerPhase] = Discrete(PresentationStatePayload.ThreeState, PresentationReference.Signal, SignalNodeKind.Timer),
            [PresentationDriver.CommittedSupply] = Level(PresentationReference.Source),
            [PresentationDriver.CommittedCharge] = Level(PresentationReference.Source),
            [PresentationDriver.CommittedActuatorDrive] = Level(PresentationReference.None, actuator: PresentationActuator.JointDrive),
            [PresentationDriver.CommittedContactLoadPhase] = Discrete(PresentationStatePayload.ThreeState, PresentationReference.Signal, SignalNodeKind.Threshold),
            [PresentationDriver.CommittedActuatorState] = Discrete(PresentationStatePayload.ThreeState, PresentationReference.None, actuator: PresentationActuator.JointDrive),
            [PresentationDriver.CommittedTimerRemaining] = NormalizedPhysical(PresentationReference.Signal, SignalNodeKind.Timer),
            [PresentationDriver.CommittedTimerActive] = Level(PresentationReference.Signal, SignalNodeKind.Timer),
            [PresentationDriver.CommittedElectricalSocket] = Level(PresentationReference.Socket),
            [PresentationDriver.CommittedWheelAngle] = Physical(PresentationReference.Guide),
            [PresentationDriver.CommittedSurfaceDeflection] = Physical(PresentationReference.Surface),
            [PresentationDriver.CommittedTransmissionClosure] = NormalizedPhysical(PresentationReference.Transmission),
            [PresentationDriver.CommittedTransmissionPhase] = Discrete(PresentationStatePayload.FourState, PresentationReference.Transmission),
            [PresentationDriver.CommittedRevoluteAngle] = Physical(PresentationReference.None, actuator: PresentationActuator.RevoluteAngle),
            [PresentationDriver.CommittedPrismaticPhase] = Discrete(PresentationStatePayload.Prismatic, PresentationReference.None, actuator: PresentationActuator.PrismaticDrive),
            [PresentationDriver.CommittedRetentionReleased] = Level(PresentationReference.Retention),
            [PresentationDriver.CommittedStoredFraction] = NormalizedPhysical(PresentationReference.Store),
            [PresentationDriver.CommittedFiniteWorkState] = Discrete(PresentationStatePayload.FiniteWork, PresentationReference.Work),
            [PresentationDriver.CommittedGasRadius] = Physical(PresentationReference.GasShape),
            [PresentationDriver.CommittedFlowSpeed] = Physical(PresentationReference.Airflow),
            [PresentationDriver.CommittedContactClosed] = Level(PresentationReference.Contact)
        }.ToFrozenDictionary();

    internal static readonly FrozenDictionary<SimulationEventKind, PresentationReference> EventReferences =
        new Dictionary<SimulationEventKind, PresentationReference>
        {
            [SimulationEventKind.IntegrityBroken] = PresentationReference.Integrity,
            [SimulationEventKind.FiniteWorkReleased] = PresentationReference.Work
        }.ToFrozenDictionary();

    private static PresentationDriverRoute Physical(PresentationReference references, PresentationActuator actuator = PresentationActuator.None) =>
        new(PresentationDriverFamily.Physical, Scalar, references, actuator: actuator);

    private static PresentationDriverRoute NormalizedPhysical(PresentationReference references, SignalNodeKind? signal = null) =>
        new(PresentationDriverFamily.Physical, Normalized, references, signal, unitBounded: true);

    private static PresentationDriverRoute Level(PresentationReference references, SignalNodeKind? signal = null,
        PresentationActuator actuator = PresentationActuator.None) =>
        new(PresentationDriverFamily.Level, PresentationMappings.Identity, references, signal, actuator: actuator, unitBounded: true);

    private static PresentationDriverRoute Discrete(PresentationStatePayload payload, PresentationReference references,
        SignalNodeKind? signal = null, PresentationActuator actuator = PresentationActuator.None) =>
        new(PresentationDriverFamily.Discrete, PresentationMappings.State, references, signal, payload, actuator);

    public static PresentationDriverRoute? Route(PresentationDriver driver) => Drivers.GetValueOrDefault(driver);

    public static PresentationReference References(PresentationDriver driver, SimulationEventKind kind) =>
        Route(driver)?.RequiredReferences(kind) ?? PresentationReference.None;

    public static bool SignalSource(PresentationDriver driver, SimulationEventKind kind) =>
        (References(driver, kind) & PresentationReference.Signal) != 0;

    public static bool ContinuousNormalized(PresentationDriver driver) =>
        (Route(driver)?.Mappings & PresentationMappings.Sine) == PresentationMappings.Sine;

    public static bool Discrete3State(PresentationDriver driver) => Route(driver)?.Payload == PresentationStatePayload.ThreeState;

    public static bool Discrete4State(PresentationDriver driver) => Route(driver)?.Payload == PresentationStatePayload.FourState;

    public static bool ContinuousPhysical(PresentationDriver driver) => Route(driver)?.Family == PresentationDriverFamily.Physical;

    public static bool LevelDriver(PresentationDriver driver) => Route(driver)?.Family == PresentationDriverFamily.Level;

    private static readonly Func<float, float, float, float> Interpolate = float.Lerp;
    public sealed class MappingRoute
    {
        private readonly Func<float, float>? _map;
        private readonly Func<float, float, float, float> _project;
        internal PresentationMappings Kind { get; }

        internal MappingRoute(PresentationMappings kind, Func<float, float>? map, Func<float, float, float, float> project)
        {
            Kind = kind;
            _map = map;
            _project = project;
        }

        internal float Map(float input, PresentationValueMapping mapping) =>
            (_map ?? throw new ArgumentOutOfRangeException(nameof(mapping)))(input);

        public float MapCommitted(float input)
        {
            if (!float.IsFinite(input)) throw new ArgumentException("Nonfinite presentation input.");
            return (_map ?? throw new InvalidOperationException("The mapping has no committed scalar input."))(input);
        }

        public float Output(float input, float from, float to) => _project(from, to, input);
    }
    private static readonly FrozenDictionary<PresentationValueMapping, MappingRoute> Mappings =
        new Dictionary<PresentationValueMapping, MappingRoute>
        {
            [PresentationValueMapping.Identity] = new(PresentationMappings.Identity, static input => input, Interpolate),
            [PresentationValueMapping.SineCyclesToUnit] = new(PresentationMappings.Sine, static input => .5f + .5f * MathF.Sin(MathF.Tau * input), Interpolate),
            [PresentationValueMapping.StateValues] = new(PresentationMappings.State, null, Interpolate),
            [PresentationValueMapping.ClampToEndpoints] = new(PresentationMappings.Clamp, static input => input, ClampOutput)
        }.ToFrozenDictionary();

    public static bool SupportsMapping(PresentationDriver driver, PresentationValueMapping mapping) =>
        Mappings.TryGetValue(mapping, out var rule) &&
        ((Route(driver)?.Mappings ?? PresentationMappings.Identity) & rule.Kind) != 0;

    private static float ClampOutput(float from, float to, float input) => Math.Clamp(input, from, to);

    public static bool AdmitsPayload(PresentationStatePayload expected, PresentationStateValues? three,
        PresentationFourStateValues? four, PrismaticPhaseValues? prismatic, PresentationFiniteWorkValues? work) =>
        ClosedSet.IsDefined(expected) &&
        Present(expected == PresentationStatePayload.ThreeState, three?.IsFinite()) &&
        Present(expected == PresentationStatePayload.FourState, four?.IsFinite()) &&
        Present(expected == PresentationStatePayload.Prismatic, prismatic?.IsFinite()) &&
        Present(expected == PresentationStatePayload.FiniteWork, work?.IsFinite());

    private static bool Present(bool required, bool? finite) => required ? finite == true : finite is null;

    /// <summary>Whether an installed binding is drawn from its first committed sample (ENGINE-ONE-WAY-INSTALL D8): every committed-state
    /// binding, timed or followed. An event-driven binding has no committed state and an integrated rate draws a phase whose origin is 0;
    /// those keep the construction projection.</summary>
    public static bool HasCommittedSample(PresentationDriver driver, PresentationCurve curve) =>
        Route(driver) is { IsEvent: false } && Curve(curve).Playback is CurvePlayback.Timed or CurvePlayback.Follow;

    /// <summary>Construction/Reset projection: zero scalar input or the declared State0 state.</summary>
    public static float InitialValue(PresentationBinding binding) =>
        binding.Curve == PresentationCurve.IntegratedRate ? 0f :
            InitialValue(binding.Mapping, binding.From, binding.To, binding.StateValues, binding.FourStateValues, binding.PrismaticValues, binding.FiniteWorkValues);

    public static float InitialValue(CompiledPresentationBinding binding) =>
        binding.Curve == PresentationCurve.IntegratedRate ? 0f :
            InitialValue(binding.Mapping, binding.From, binding.To, binding.StateValues, binding.FourStateValues, binding.PrismaticValues, binding.FiniteWorkValues);

    public static float InitialValue(PresentationValueMapping mapping, float from, float to, PresentationStateValues? stateValues,
        PresentationFourStateValues? fourStateValues, PrismaticPhaseValues? prismaticValues = null, PresentationFiniteWorkValues? finiteWorkValues = null)
    {
        var amount = mapping == PresentationValueMapping.StateValues
            ? InitialState(stateValues?.State0, fourStateValues?.State0, prismaticValues?.Unpowered, finiteWorkValues?.Empty)
            : Map(0, mapping);
        return Output(amount, mapping, from, to);
    }

    private static float InitialState(float? three, float? four, float? prismatic, float? work)
    {
        ReadOnlySpan<float?> values = [three, four, prismatic, work];
        float? initial = null;
        foreach (var value in values)
        {
            if (!value.HasValue) continue;
            if (initial.HasValue) throw new ArgumentException("Reset requires exactly one state payload.");
            initial = value;
        }
        return initial ?? throw new ArgumentException("Reset requires exactly one state payload.");
    }

    public static float Map(float input, PresentationValueMapping mapping)
    {
        if (!float.IsFinite(input)) throw new ArgumentException("Nonfinite presentation input.");
        return Mapping(mapping).Map(input, mapping);
    }

    public static bool AdmitsPropertyValue(PresentationProperty property, float value) => PresentationPropertyRules.Admits(property, value);

    public static bool AdmitsOutput(PresentationDriver driver, PresentationProperty property, PresentationValueMapping mapping,
        PresentationCurve curve)
    {
        if (mapping != PresentationValueMapping.Identity || Route(driver) is not { Family: PresentationDriverFamily.Physical, UnitBounded: false })
            return true;
        return !ClosedSet.IsDefined(curve) || !PresentationPropertyRules.TryGetBounded(property, out var bounded) ||
            (!bounded && curve != PresentationCurve.ExponentialFollow);
    }

    public static bool AdmitsEvent(SimulationEventKind kind) =>
        kind is not (SimulationEventKind.CoordinateTravelReached or SimulationEventKind.TouchBegan or SimulationEventKind.TouchEnded);

    public static bool ValidPropertyValues(CompiledPresentationBinding d) =>
        AdmitsOutput(d.Driver, d.Property, d.Mapping, d.Curve) &&
        (d.Curve != PresentationCurve.IntegratedRate || d.Property == PresentationProperty.LocalRotationZ && d.Mapping == PresentationValueMapping.Identity) &&
        AdmitsPropertyValue(d.Property, d.From) && AdmitsPropertyValue(d.Property, d.To) &&
        AdmitsStateValues(d.Property, d.From, d.To, d.StateValues) && AdmitsStateValues(d.Property, d.From, d.To, d.FourStateValues) &&
        AdmitsStateValues(d.Property, d.From, d.To, d.PrismaticValues) && AdmitsStateValues(d.Property, d.From, d.To, d.FiniteWorkValues);

    public static bool AdmitsStateValues(PresentationProperty property, float from, float to, PresentationStateValues? values) =>
        values is not { } s || AdmitsPropertyValue(property, Output(s.State0, PresentationValueMapping.StateValues, from, to)) &&
        AdmitsPropertyValue(property, Output(s.State1, PresentationValueMapping.StateValues, from, to)) && AdmitsPropertyValue(property, Output(s.State2, PresentationValueMapping.StateValues, from, to));

    public static bool AdmitsStateValues(PresentationProperty property, float from, float to, PresentationFourStateValues? values) =>
        values is not { } s || AdmitsPropertyValue(property, Output(s.State0, PresentationValueMapping.StateValues, from, to)) &&
        AdmitsPropertyValue(property, Output(s.State1, PresentationValueMapping.StateValues, from, to)) && AdmitsPropertyValue(property, Output(s.State2, PresentationValueMapping.StateValues, from, to)) &&
        AdmitsPropertyValue(property, Output(s.State3, PresentationValueMapping.StateValues, from, to));

    public static bool AdmitsStateValues(PresentationProperty property, float from, float to, PrismaticPhaseValues? values) =>
        values is not { } s || AdmitsPropertyValue(property, Output(s.Holding, PresentationValueMapping.StateValues, from, to)) &&
        AdmitsPropertyValue(property, Output(s.Positive, PresentationValueMapping.StateValues, from, to)) && AdmitsPropertyValue(property, Output(s.Negative, PresentationValueMapping.StateValues, from, to)) &&
        AdmitsPropertyValue(property, Output(s.Blocked, PresentationValueMapping.StateValues, from, to)) && AdmitsPropertyValue(property, Output(s.Conflict, PresentationValueMapping.StateValues, from, to)) &&
        AdmitsPropertyValue(property, Output(s.Unpowered, PresentationValueMapping.StateValues, from, to));

    public static bool AdmitsStateValues(PresentationProperty property, float from, float to, PresentationFiniteWorkValues? values) =>
        values is not { } s || AdmitsPropertyValue(property, Output(s.Empty, PresentationValueMapping.StateValues, from, to)) &&
        AdmitsPropertyValue(property, Output(s.Loading, PresentationValueMapping.StateValues, from, to)) && AdmitsPropertyValue(property, Output(s.SeatedUncharged, PresentationValueMapping.StateValues, from, to)) &&
        AdmitsPropertyValue(property, Output(s.SeatedCharged, PresentationValueMapping.StateValues, from, to)) && AdmitsPropertyValue(property, Output(s.Departing, PresentationValueMapping.StateValues, from, to)) &&
        AdmitsPropertyValue(property, Output(s.Unavailable, PresentationValueMapping.StateValues, from, to));

    public static MappingRoute Mapping(PresentationValueMapping mapping) =>
        Mappings.TryGetValue(mapping, out var route) ? route : throw new ArgumentOutOfRangeException(nameof(mapping));

    public static float Output(float input, PresentationValueMapping mapping, float from, float to) =>
        Mappings.TryGetValue(mapping, out var route) ? route.Output(input, from, to) : float.Lerp(from, to, input);

    public enum CurvePlayback : byte { Timed, Follow, Impulse, IntegratedRate }

    public sealed record CurveRoute
    {
        internal CurveRoute(PresentationDriverFamily instant, PresentationDriverFamily positive,
            CurvePlayback playback, AnimationCurve? clip = null, AnimationImpulseCurve? impulse = null)
        {
            Instant = instant;
            Positive = positive;
            Playback = playback;
            Clip = clip;
            Impulse = impulse;
        }
        internal PresentationDriverFamily Instant { get; }
        internal PresentationDriverFamily Positive { get; }
        public CurvePlayback Playback { get; }
        public AnimationCurve? Clip { get; }
        public AnimationImpulseCurve? Impulse { get; }
    }

    private static readonly FrozenDictionary<PresentationCurve, CurveRoute> Curves =
        new Dictionary<PresentationCurve, CurveRoute>
        {
            [PresentationCurve.Linear] = new(PresentationDriverFamily.Physical | PresentationDriverFamily.Discrete | PresentationDriverFamily.Level,
                PresentationDriverFamily.Level, CurvePlayback.Timed, AnimationCurve.Linear),
            [PresentationCurve.SmoothStep] = new(PresentationDriverFamily.None, PresentationDriverFamily.Level | PresentationDriverFamily.Event,
                CurvePlayback.Timed, AnimationCurve.SmoothStep),
            [PresentationCurve.CubicSmoothStep] = new(PresentationDriverFamily.None, PresentationDriverFamily.Level | PresentationDriverFamily.Event,
                CurvePlayback.Timed, AnimationCurve.CubicSmoothStep),
            [PresentationCurve.ExponentialFollow] = new(PresentationDriverFamily.Physical, PresentationDriverFamily.None, CurvePlayback.Follow),
            [PresentationCurve.IntegratedRate] = new(PresentationDriverFamily.Physical, PresentationDriverFamily.None, CurvePlayback.IntegratedRate),
            [PresentationCurve.LinearDecay] = Impulse(AnimationImpulseCurve.LinearDecay),
            [PresentationCurve.SineSquaredPulse] = Impulse(AnimationImpulseCurve.SineSquaredPulse),
            [PresentationCurve.SmoothRiseFall] = Impulse(AnimationImpulseCurve.SmoothRiseFall)
        }.ToFrozenDictionary();

    private static CurveRoute Impulse(AnimationImpulseCurve curve) =>
        new(PresentationDriverFamily.None, PresentationDriverFamily.Event, CurvePlayback.Impulse, impulse: curve);

    private readonly record struct OverlapRoute(AnimationImpulseOverlap? Impulse, bool EventOnly = false);
    private static readonly FrozenDictionary<PresentationOverlap, OverlapRoute> Overlaps =
        new Dictionary<PresentationOverlap, OverlapRoute>
        {
            [PresentationOverlap.Replace] = new(null),
            [PresentationOverlap.HoldFirst] = new(null, EventOnly: true),
            [PresentationOverlap.Maximum] = new(AnimationImpulseOverlap.Maximum),
            [PresentationOverlap.SaturatingSum] = new(AnimationImpulseOverlap.SaturatingSum),
            [PresentationOverlap.HyperbolicTangentSum] = new(AnimationImpulseOverlap.HyperbolicTangentSum)
        }.ToFrozenDictionary();

    public static CurveRoute Curve(PresentationCurve curve) => Curves.TryGetValue(curve, out var route)
        ? route : throw new ArgumentException("Unsupported compiled endpoint curve.");

    public static bool IsImpulseCurve(PresentationCurve curve) =>
        Curves.TryGetValue(curve, out var route) && route.Impulse.HasValue;

    public static AnimationImpulseCurve ImpulseCurve(PresentationCurve curve) =>
        Curves.GetValueOrDefault(curve)?.Impulse ?? throw new ArgumentOutOfRangeException(nameof(curve));

    public static AnimationImpulseOverlap ImpulseOverlap(PresentationOverlap overlap) =>
        Overlaps.GetValueOrDefault(overlap).Impulse ?? throw new ArgumentOutOfRangeException(nameof(overlap));

    public static bool ValidImpulsePeak(PresentationCurve curve, AnimationPeakPhase? peak) =>
        Curves.GetValueOrDefault(curve)?.Impulse is { } impulse
            ? peak is { } value && AnimationImpulseDefinition.SupportsPeak(impulse, value)
            : peak is null;

    public static bool ValidImpulseChoices(PresentationCurve curve, AnimationImpulseVisibility? visibility, AnimationImpulseTiming? timing) =>
        IsImpulseCurve(curve) ? visibility is { } v && ClosedSet.IsDefined(v) && timing is { } t && ClosedSet.IsDefined(t)
            : visibility is null && timing is null;

    public static bool Supports(PresentationDriver driver, PresentationCurve curve, float duration, PresentationOverlap overlap)
    {
        var driverRoute = Route(driver);
        if (driverRoute is null || !Curves.TryGetValue(curve, out var curveRoute) ||
            !Overlaps.TryGetValue(overlap, out var overlapRoute) ||
            overlapRoute.Impulse.HasValue != curveRoute.Impulse.HasValue)
            return false;

        var family = driverRoute.Family;
        if (overlapRoute.EventOnly && family != PresentationDriverFamily.Event) return false;
        if (duration == 0f) return (curveRoute.Instant & family) != 0;
        return duration > 0f && (curveRoute.Positive & family) != 0;
    }
}

public static class PresentationPropertyRules
{
    private readonly record struct PropertyRoute(AnimationProperty Channel, Func<float, bool> Admits,
        bool Bounded = true, PresentationAxes ScaleAxes = PresentationAxes.None);
    private static readonly FrozenDictionary<PresentationProperty, PropertyRoute> Properties =
        new Dictionary<PresentationProperty, PropertyRoute>
        {
            [PresentationProperty.LocalX] = new(AnimationProperty.LocalTranslation, Unbounded, Bounded: false),
            [PresentationProperty.LocalY] = new(AnimationProperty.LocalTranslation, Unbounded, Bounded: false),
            [PresentationProperty.LocalZ] = new(AnimationProperty.LocalTranslation, Unbounded, Bounded: false),
            [PresentationProperty.LocalRotationZ] = new(AnimationProperty.LocalRotationAngle, Unbounded, Bounded: false),
            [PresentationProperty.UniformScale] = new(AnimationProperty.UniformScale, Positive, ScaleAxes: PresentationAxes.All),
            [PresentationProperty.ScaleX] = new(AnimationProperty.UniformScale, Positive, ScaleAxes: PresentationAxes.X),
            [PresentationProperty.ScaleY] = new(AnimationProperty.UniformScale, Positive, ScaleAxes: PresentationAxes.Y),
            [PresentationProperty.ScaleZ] = new(AnimationProperty.UniformScale, Positive, ScaleAxes: PresentationAxes.Z),
            [PresentationProperty.AlbedoRed] = new(AnimationProperty.ColourRed, Unit),
            [PresentationProperty.AlbedoGreen] = new(AnimationProperty.ColourGreen, Unit),
            [PresentationProperty.AlbedoBlue] = new(AnimationProperty.ColourBlue, Unit),
            [PresentationProperty.EmissionRed] = new(AnimationProperty.ColourRed, Unit),
            [PresentationProperty.EmissionGreen] = new(AnimationProperty.ColourGreen, Unit),
            [PresentationProperty.EmissionBlue] = new(AnimationProperty.ColourBlue, Unit),
            [PresentationProperty.Visible] = new(AnimationProperty.ColourBlend, static value => value is 0f or 1f)
        }.ToFrozenDictionary();

    private static bool Unbounded(float value) => true;
    private static bool Positive(float value) => value > 0f;
    private static bool Unit(float value) => value is >= 0f and <= 1f;

    public static AnimationProperty Channel(PresentationProperty property) =>
        Properties.TryGetValue(property, out var route) ? route.Channel : throw new ArgumentException("Unknown declared property.");

    public static PresentationAxes ScaleAxes(PresentationProperty property) =>
        Properties.TryGetValue(property, out var route) ? route.ScaleAxes : PresentationAxes.None;

    internal static bool TryGetBounded(PresentationProperty property, out bool bounded)
    {
        var found = Properties.TryGetValue(property, out var route);
        bounded = route.Bounded;
        return found;
    }

    internal static bool Admits(PresentationProperty property, float value) =>
        float.IsFinite(value) && (!Properties.TryGetValue(property, out var route) || route.Admits(value));
}

/// <summary>One writer per effective component, for every value of a bounded BuildOnly choice.</summary>
public static class PresentationSelection
{
    public static void Validate<TTarget>(ElementPresentation presentation, IReadOnlyList<ParameterDescriptor> parameters,
        Func<string, TTarget> resolveTarget)
    {
        var committed = WriterGroups(presentation.Bindings.Select(binding => (binding.Node, binding.Property, binding.Selection)),
            resolveTarget);
        foreach (var group in committed)
            ValidateWriters(group.ToArray(), parameters);

        var parameterWriters = WriterGroups(presentation.Parameters.Select(binding =>
            (binding.Node, binding.Property, (ChoicePredicate?)null)), resolveTarget);
        if (parameterWriters.Any(group => committed.Contains(group.Key)))
            throw new ArgumentException("Parameter and committed presentation writers overlap.");
        foreach (var group in parameterWriters)
            ValidateWriters(group.ToArray(), parameters);
    }

    private static ILookup<(TTarget Target, PresentationProperty Property), ChoicePredicate?> WriterGroups<TTarget>(
        IEnumerable<(string Node, PresentationProperty Property, ChoicePredicate? Selection)> writers, Func<string, TTarget> resolveTarget) =>
        writers.Select(writer => (Target: resolveTarget(writer.Node), writer.Property, writer.Selection))
            .SelectMany(writer => EffectiveProperties(writer.Property).Select(property => (writer.Target, Property: property, writer.Selection)))
            .ToLookup(writer => (writer.Target, writer.Property), writer => writer.Selection);

    private static void ValidateWriters(ChoicePredicate?[] selections, IReadOnlyList<ParameterDescriptor> parameters)
    {
        if (selections.All(selection => selection is null))
        {
            if (selections.Length != 1) throw new ArgumentException("duplicate property writer");
            return;
        }
        if (selections.Any(selection => selection is null))
            throw new ArgumentException("Unconditional and selected presentation writers overlap.");
        var selected = selections[0]!.Value;
        var parameter = ChoiceParameter(parameters, selected.Parameter);
        var options = new HashSet<int>();
        foreach (var selection in selections)
        {
            var choice = selection!.Value;
            if (choice.Parameter != selected.Parameter || choice.Option < 0 || choice.Option >= parameter.Options.Count ||
                !options.Add(choice.Option))
                throw new ArgumentException("Presentation property writers overlap or name incompatible choices.");
        }
        if (options.Count != parameter.Options.Count)
            throw new ArgumentException("Presentation property is missing a choice writer.");
    }

    private static ParameterDescriptor ChoiceParameter(IReadOnlyList<ParameterDescriptor> parameters, ParameterId parameter)
    {
        var matches = parameters.Where(value => value.Key == parameter.Value).ToArray();
        if (matches.Length != 1 || matches[0].Kind != ParameterKind.Choice || matches[0].RunEdit != ParameterRunEdit.BuildOnly)
            throw new ArgumentException("Presentation selection requires a declared BuildOnly choice.");
        return matches[0];
    }

    private static IEnumerable<PresentationProperty> EffectiveProperties(PresentationProperty property)
    {
        var axes = PresentationPropertyRules.ScaleAxes(property);
        if (axes == PresentationAxes.None) yield return property;
        if (axes.HasFlag(PresentationAxes.X)) yield return PresentationProperty.ScaleX;
        if (axes.HasFlag(PresentationAxes.Y)) yield return PresentationProperty.ScaleY;
        if (axes.HasFlag(PresentationAxes.Z)) yield return PresentationProperty.ScaleZ;
    }
}
