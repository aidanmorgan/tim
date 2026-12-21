using System.Collections.Generic;
using System.Collections.Frozen;
using CuriousContraptions.Gpu;
using CuriousContraptions.Abstractions.Mechanical;
using System.Numerics;
using System.Text.Json.Serialization;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Abstractions.Signal;

public enum TimerCompletionPolicy : byte { Latch, Rearm }
public enum TimerBoundary : byte { BeforeNetworks, BeforePhysics }
public enum TimerElapsedSignal : byte { None, Activation }
public enum SignalTerminal : byte { Input, Set, Reset, Output }
public enum SignalNodeKind : byte { Contact, Indicator, Timer, Orientation, Passage, ContactLoad, Oscillator, PulseCount, Memory, PhysicalRequest, Integrity }

public readonly record struct SignalEndpoint(SignalNodeId Node, SignalTerminal Terminal);
public readonly record struct SignalEdge(SignalEndpoint Source, SignalEndpoint Target);
public readonly record struct SignalPortBinding(PortId Port, SignalEndpoint Endpoint);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "Operation")]
[JsonDerivedType(typeof(SignalContactDescriptor), "Contact")]
[JsonDerivedType(typeof(SignalIndicatorDescriptor), "Indicator")]
[JsonDerivedType(typeof(SignalTimerDescriptor), "Timer")]
[JsonDerivedType(typeof(SignalOrientationDescriptor), "Orientation")]
[JsonDerivedType(typeof(SignalPassageDescriptor), "Passage")]
[JsonDerivedType(typeof(SignalContactLoadDescriptor), "ContactLoad")]
[JsonDerivedType(typeof(SignalOscillatorDescriptor), "Oscillator")]
[JsonDerivedType(typeof(SignalPulseCountDescriptor), "PulseCount")]
[JsonDerivedType(typeof(SignalMemoryDescriptor), "Memory")]
[JsonDerivedType(typeof(SignalPhysicalRequestDescriptor), "PhysicalRequest")]
[JsonDerivedType(typeof(SignalIntegrityDescriptor), "Integrity")]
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

    private protected virtual ParameterId? Parameter => null;
    private protected virtual TimerElapsedSignal RoutedElapsedSignal => TimerElapsedSignal.None;

    public ParameterId? BoundParameter() => Parameter;
    public TimerElapsedSignal DeclaredElapsedSignal() => RoutedElapsedSignal;
}

public sealed record SignalTimerDescriptor(SignalNodeId Id, ParameterId DurationParameter,
    TimerCompletionPolicy Completion, TimerBoundary Boundary, TimerElapsedSignal ElapsedSignal) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Timer;
    private protected override ParameterId? Parameter => DurationParameter;
    private protected override TimerElapsedSignal RoutedElapsedSignal => ElapsedSignal;
}
public sealed record SignalContactDescriptor(SignalNodeId Id, PackageBodyIndex Body, ParameterId ThresholdParameter,
    TargetSelector Target = default) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Contact;
    private protected override ParameterId? Parameter => ThresholdParameter;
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
public sealed record SignalContactLoadDescriptor(SignalNodeId Id, PackageBodyIndex Frame, ParameterId MinimumMassParameter,
    int RegionCollider, Vector3 LocalNormal, float MinimumAlignment, float ContactDistance, float DepthMargin,
    float ReleaseHoldSeconds, IReadOnlyList<int> SupportingColliders) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.ContactLoad;
    private protected override ParameterId? Parameter => MinimumMassParameter;
}
public sealed record SignalOscillatorDescriptor(SignalNodeId Id, ParameterId IntervalParameter,
    PortId SupplyInput) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.Oscillator;
    private protected override ParameterId? Parameter => IntervalParameter;
}
public sealed record SignalPulseCountDescriptor(SignalNodeId Id, ParameterId TargetParameter) : SignalNodeDescriptor(Id)
{
    private protected override SignalNodeKind? DeclaredKind => SignalNodeKind.PulseCount;
    private protected override ParameterId? Parameter => TargetParameter;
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

public readonly record struct SignalDescriptorRoute(
    PortSignalKind? Input = null, PortSignalKind? Output = null, bool SetReset = false,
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
            [SignalNodeKind.Indicator] = new(Input: PortSignalKind.Level),
            [SignalNodeKind.Timer] = new(PortSignalKind.Pulse, PortSignalKind.Pulse, Event: SimulationEventKind.TriggerActivated,
                Contact: SignalContactState.TimerCounting, Delayed: true),
            [SignalNodeKind.Orientation] = new(Output: PortSignalKind.Pulse, Event: SimulationEventKind.TriggerActivated,
                Sensor: ActivationSensor.Orientation, Contact: SignalContactState.Latched),
            [SignalNodeKind.Passage] = new(Output: PortSignalKind.Pulse, Event: SimulationEventKind.Passage,
                Sensor: ActivationSensor.Passage, Contact: SignalContactState.Latched),
            [SignalNodeKind.ContactLoad] = new(Output: PortSignalKind.Level, Event: SimulationEventKind.ContactLoad,
                Sensor: ActivationSensor.ContactLoad, Contact: SignalContactState.Latched),
            [SignalNodeKind.Oscillator] = new(Output: PortSignalKind.Pulse, Event: SimulationEventKind.TriggerActivated),
            [SignalNodeKind.PulseCount] = new(PortSignalKind.Pulse, PortSignalKind.Pulse,
                Event: SimulationEventKind.ThresholdReached, Contact: SignalContactState.Latched),
            [SignalNodeKind.Memory] = new(Output: PortSignalKind.Level, SetReset: true,
                Event: SimulationEventKind.MemoryChanged, Contact: SignalContactState.Latched),
            [SignalNodeKind.PhysicalRequest] = new(Input: PortSignalKind.Pulse),
            [SignalNodeKind.Integrity] = new(Output: PortSignalKind.Pulse, Sensor: ActivationSensor.Integrity),
        }.ToFrozenDictionary();

    public static bool TryGet(SignalNodeKind kind, out SignalDescriptorRoute route) => Routes.TryGetValue(kind, out route);
}

/// <summary>The terminal contract of the existing signal operations, independent of public port roles.</summary>
