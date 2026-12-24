using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Gpu;

public readonly record struct ActivationNodeId(ulong Value);
/// <summary>StickyFirstInput is a declared indicator's first-input-wins hold (never reset within a run); Memory is the bistable
/// Set/Reset memory (CAT-037); Level is a declared indicator whose input is wired from a level output, mirroring it. PulseCount counts
/// its input pulses, saturating at its declared target, and emits once on reaching it.
/// PassageSource is a declared passage aperture's crossing pulse.
/// Threshold is the level of one committed scalar against its declared on and off levels and holds. Edge pulses on its supply node's
/// power transitions. Boolean combines its declared level inputs under one closed logic operation.
/// IntegritySource is a declared integrity observer's occurrence pulse, one per occurrence in the tick after its commit.
/// The kinds are distinct and share no name.</summary>
public enum ActivationNodeKind : uint { ContactSource = 1, StickyFirstInput = 2, Timer = 3, OrientationSource = 4, PassageSource = 5, PulseCount = 6, Oscillator = 7, Memory = 8, Level = 9, Threshold = 10, PhysicalRequest = 11, IntegritySource = 12, Edge = 13, Boolean = 14 }
public enum ActivationSensor : byte { None, Contact, Orientation, Passage, Integrity }
public enum ActivationInput : byte { None, FirstOccurrence, Count, Timer, Memory, FollowLevel, CombineLevels }

[Flags]
public enum ActivationFields : byte { None = 0, Duration = 1, Count = 2, Interval = 4, Supply = 8, Threshold = 16, Request = 32, Edge = 64, Operation = 128 }

public readonly record struct ActivationNodeRoute
{
    private ActivationNodeRoute(SignalNodeKind operation, ActivationInput input = ActivationInput.None,
        ActivationFields fields = ActivationFields.None, ActivationMemoryFields memory = ActivationMemoryFields.None,
        bool mutable = false, bool clearsEachTick = false)
    {
        Operation = operation;
        Signal = SignalDescriptorRoute.For(operation);
        Input = input;
        Fields = fields;
        Memory = memory;
        Mutable = mutable;
        ClearsEachTick = clearsEachTick;
    }

    public SignalNodeKind Operation { get; }
    public SignalDescriptorRoute Signal { get; }
    public ActivationInput Input { get; }
    public ActivationFields Fields { get; }
    /// <summary>The committed memory this kind keeps between ticks; none when the kind has no memory row.</summary>
    public ActivationMemoryFields Memory { get; }
    public bool Mutable { get; }
    public bool ClearsEachTick { get; }
    public ActivationSensor Sensor => Signal.Sensor;
    public bool HasMemory => Memory != ActivationMemoryFields.None;

    /// <summary>Whether this kind takes levels rather than pulses.</summary>
    public bool TakesLevels => Input is ActivationInput.FollowLevel or ActivationInput.CombineLevels;

    // Passage records come from the aperture's physical observations, not the activation latch.
    public SimulationEventKind TransitionEvent(TimerElapsedSignal elapsed) => Sensor == ActivationSensor.Passage
        ? SimulationEventKind.None : Signal.EventWhen(elapsed);

    private static readonly (ActivationNodeKind Kind, ActivationNodeRoute Route)[] Routes =
    [
        default, // Zero is not a declared node.
        (ActivationNodeKind.ContactSource, new(SignalNodeKind.Contact)),
        (ActivationNodeKind.StickyFirstInput, new(SignalNodeKind.Indicator, ActivationInput.FirstOccurrence)),
        (ActivationNodeKind.Timer, new(SignalNodeKind.Timer, ActivationInput.Timer, ActivationFields.Duration)),
        (ActivationNodeKind.OrientationSource, new(SignalNodeKind.Orientation)),
        (ActivationNodeKind.PassageSource, new(SignalNodeKind.Passage,
            memory: ActivationMemoryFields.Dispatched | ActivationMemoryFields.Sequence)),
        (ActivationNodeKind.PulseCount, new(SignalNodeKind.PulseCount, ActivationInput.Count, ActivationFields.Count,
            ActivationMemoryFields.Count | ActivationMemoryFields.LastInput, mutable: true)),
        (ActivationNodeKind.Oscillator, new(SignalNodeKind.Oscillator, fields: ActivationFields.Interval | ActivationFields.Supply,
            memory: ActivationMemoryFields.Count | ActivationMemoryFields.Oscillator)),
        (ActivationNodeKind.Memory, new(SignalNodeKind.Memory, ActivationInput.Memory, mutable: true)),
        (ActivationNodeKind.Level, new(SignalNodeKind.Indicator, ActivationInput.FollowLevel, mutable: true)),
        (ActivationNodeKind.Threshold, new(SignalNodeKind.Threshold, fields: ActivationFields.Threshold,
            memory: ActivationMemoryFields.Hold | ActivationMemoryFields.Previous, mutable: true)),
        (ActivationNodeKind.PhysicalRequest, new(SignalNodeKind.PhysicalRequest, ActivationInput.FirstOccurrence,
            ActivationFields.Request, mutable: true, clearsEachTick: true)),
        (ActivationNodeKind.IntegritySource, new(SignalNodeKind.Integrity,
            memory: ActivationMemoryFields.Count | ActivationMemoryFields.Dispatched)),
        (ActivationNodeKind.Edge, new(SignalNodeKind.Edge, fields: ActivationFields.Edge | ActivationFields.Supply,
            memory: ActivationMemoryFields.Previous)),
        (ActivationNodeKind.Boolean, new(SignalNodeKind.Boolean, ActivationInput.CombineLevels, ActivationFields.Operation, mutable: true)),
    ];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryGet(ActivationNodeKind kind, out ActivationNodeRoute route)
    {
        var slot = (uint)kind;
        if (slot < (uint)Routes.Length && kind != 0)
        {
            ref readonly var row = ref Routes[slot];
            route = row.Route;
            return row.Kind == kind;
        }
        route = default;
        return false;
    }
}

public enum ActivationPhase : uint { Clear, Latched }
/// <summary>The committed bistable state of one memory signal node (Sensors §2, the <c>Memory</c> node).</summary>
public enum SimulationMemoryPhase : uint { Off = 0, On = 1 }
/// <summary>Requests a memory node accumulates within one tick; Reset dominates Set at the boundary.</summary>
[Flags]
public enum MemoryRequest : uint { None = 0, Set = 1, Reset = 2 }
/// <summary>One compiled node. Only its kind's own fields are set (<see cref="ActivationNodeRoute.Fields"/>). <see cref="Supply"/> is the
/// supply node of the same package whose power an oscillator runs on or an edge node samples; <see cref="InputCount"/> is a boolean
/// node's number of declared level inputs.</summary>
public readonly record struct ActivationNodeDeclaration(ActivationNodeId Id, GpuBodyId Owner,
    ActivationNodeKind Kind, GpuContactTriggerId Trigger, uint DurationTicks = 0, GpuOrientationSensorId Sensor = default, GpuPassageSensorId Passage = default, uint TargetCount = 0, uint IntervalTicks = 0, SupplyNodeId Supply = default,
    TimerCompletionPolicy Completion = TimerCompletionPolicy.Latch, TimerBoundary Boundary = TimerBoundary.BeforePhysics,
    TimerElapsedSignal ElapsedSignal = TimerElapsedSignal.Activation,
    PhysicalRequestTarget RequestTarget = default, PhysicalRequestOperation? RequestOperation = null,
    IntegrityObservationId Integrity = default, ThresholdDeclaration? Threshold = null, EdgePolarity? Edge = null,
    LogicGateOperation? Operation = null, int InputCount = 0);
/// <summary>One supply contact switched by a signal node's committed state.</summary>
public readonly record struct CompiledSignalContact(SupplyNodeId Contact, GpuBodyId Owner, ActivationNodeId Node, SignalContactState State);
/// <summary>One routed signal; <see cref="Input"/> names the target socket (ActivationIn, SetIn or ResetIn), and
/// <see cref="InputOrdinal"/> the declared input of a boolean node, 0 on every other node. Its source's level output feeds a node that
/// takes levels, and its pulse output any other.</summary>
public readonly record struct ActivationEdge(ActivationNodeId Source, ActivationNodeId Target, PortRole Input, int InputOrdinal = 0);

public readonly record struct ActivationLatch(ActivationNodeId Node, GpuBodyId Owner, ActivationPhase Phase,
    GpuEventSourceId Source, GpuBodyId Body, GpuColliderId Collider, uint EventOrdinal,
    float EventPhase, ContactSpeed ApproachSpeed, ActivationOccurrenceKind Kind = default,
    ActivationNodeId Emitter = default, uint CauseOrdinal = 0, float CausePhase = default, ActivationCauseKind CauseKind = ActivationCauseKind.Unknown)
{
    public ActivationOccurrence Occurrence => new(Kind, Emitter, new(EventOrdinal, EventPhase),
        new(Source, Body, Collider, new(CauseOrdinal, CausePhase), ApproachSpeed, CauseKind));
    public static ActivationLatch From(ActivationNodeDeclaration node, ActivationOccurrence occurrence) =>
        new(node.Id, node.Owner, ActivationPhase.Latched, occurrence.Cause.Source, occurrence.Cause.Body,
            occurrence.Cause.Collider, occurrence.Time.Ordinal, occurrence.Time.Phase, occurrence.Cause.ApproachSpeed,
            occurrence.Kind, occurrence.Emitter, occurrence.Cause.Time.Ordinal, occurrence.Cause.Time.Phase, occurrence.Cause.Kind);
    public static ActivationLatch Clear(ActivationNodeDeclaration node) => new(node.Id, node.Owner,
        ActivationPhase.Clear, default, default, default, 0, 0f, new(0f));
    public void Validate()
    {
        if (Node.Value == 0 || Owner.Value == 0 || !ClosedSet.IsDefined(Phase) ||
            !PhysicalPhase.IsAdmitted(EventOrdinal, EventPhase) ||
            !float.IsFinite(ApproachSpeed.Value) || ApproachSpeed.Value < 0f || ApproachSpeed.Value > 4096f)
            throw new ArgumentException("Invalid activation latch.");
        if (Phase == ActivationPhase.Clear)
        {
            if (Source.Value != 0 || Body.Value != 0 || Collider.Value != 0 || EventOrdinal != 0 ||
                EventPhase != 0f || ApproachSpeed.Value != 0f ||
                CauseKind != ActivationCauseKind.Unknown || Kind != 0 || Emitter.Value != 0 || CauseOrdinal != 0 || CausePhase != 0f)
                throw new ArgumentException("Clear activation retained an event.");
        }
        else _ = Occurrence.ValidateAfterTime();
    }
}

/// <summary>The committed activation population, sized exactly from the compiled network (no fixed activation table; owner
/// decision, 20 Oct 2026; Story 9R.5b: no instance bound either).</summary>
public readonly struct PhysicsActivationRead
{
    private readonly ActivationLatch[]? _values;
    public int Count => _values?.Length ?? 0;
    public PhysicsActivationRead(ReadOnlySpan<ActivationLatch> values)
    {
        _values = values.ToArray();
        for (var i = 0; i < _values.Length; i++)
        {
            _values[i].Validate();
            if (i != 0 && _values[i - 1].Node.Value >= _values[i].Node.Value)
                throw new ArgumentException("Activation nodes must be uniquely ordered.");
        }
    }
    public ReadOnlySpan<ActivationLatch> Values => _values;
    public ActivationLatch this[int index] => index >= 0 && index < Count ? _values![index] : throw new ArgumentOutOfRangeException(nameof(index));
}

/// <summary>Emitted: a node emitted an occurrence at this boundary. LevelChanged: a level node's committed level rose or released.</summary>
public enum ActivationTransitionKind : uint { Emitted = 1, LevelChanged = 2 }

/// <summary>One discrete transition a Physical-stage candidate made (Story 9A.22): never committed state. Count is the emitting
/// node's memory-row count after the emission (0 without a row); Level is the new level of a LevelChanged node; Occurrence is the
/// emitted occurrence, or the occurrence a rising level holds (default when a level releases); Observed is the scalar a threshold's
/// level changed on (0 for every other node).</summary>
public readonly record struct ActivationTransition(ActivationTransitionKind Kind, ActivationNodeId Node,
    ActivationOccurrence Occurrence, uint Count, ActivationPhase Level, float Observed = 0f);

/// <summary>The transitions of one candidate, in the order the network made them.</summary>
public readonly struct ActivationTransitionRead
{
    private readonly ActivationTransition[]? _values;
    public int Count => _values?.Length ?? 0;
    public ActivationTransitionRead(ReadOnlySpan<ActivationTransition> values) => _values = values.ToArray();
    public ActivationTransition this[int index] => index >= 0 && index < Count ? _values![index] : throw new ArgumentOutOfRangeException(nameof(index));
}

/// <summary>The committed discrete checkpoint: activations, timers and the pulse-count and oscillator memory rows (Story 9R.1 D3), with the
/// transitions the Physical stage made to reach it (empty at admission and in the scheduled stage; never committed).</summary>
public readonly record struct ActivationCheckpoint(PhysicsActivationRead Activations, PhysicsTimerRead Timers,
    PhysicsMemoryRead Memory = default, ActivationTransitionRead Transitions = default);
