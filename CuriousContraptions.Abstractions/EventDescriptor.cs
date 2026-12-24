using System;
using System.Runtime.CompilerServices;

namespace CuriousContraptions.Abstractions;

/// <summary>The closed set of one-shot transitions the Simulation publishes on the event ring (Story 9A.22). Each kind names a
/// capability, never an element, and exactly one compiled engine row produces it. Its domain and the meaning of each record field
/// are engine-owned (<see cref="SimulationEvents"/>); a package only declares which kinds its compiled rows produce. None is never a
/// record and is refused in a declaration.</summary>
public enum SimulationEventKind : uint
{
    None = 0,
    /// <summary>A contact-work owner's qualified hit (one per occurrence). Magnitude: the energy supplied to the target (J);
    /// Count: the owner's occurrence ordinal this run; Other: the struck body.</summary>
    Impact = 1,
    /// <summary>A passage aperture's forward pass (every pass). Magnitude: the crossing speed (m/s); Count: the n-th pass of that
    /// aperture this run; Other: the passing body.</summary>
    Passage = 2,
    /// <summary>A tally reaching its declared target. Count: the target; Other: the body that caused the final input.</summary>
    ThresholdReached = 3,
    /// <summary>A bistable memory's boundary resolution changing its state. Level: the new state (1 on, 0 off).</summary>
    MemoryChanged = 4,
    /// <summary>A threshold's or a boolean node's level rising or releasing. Magnitude: the scalar the threshold observed that tick, in
    /// its own unit, or 0 for a boolean node; Level: 1 or 0.</summary>
    LevelChanged = 5,
    /// <summary>A residence capture latching. Other: the captured body.</summary>
    Captured = 6,
    /// <summary>A supply source's availability edge. Magnitude: the remaining energy (J); Level: 1 available, 0 unavailable.</summary>
    ElectricalPowered = 7,
    /// <summary>A signal source's emitted pulse (contact, orientation, oscillator or elapsed latching timer). Magnitude: the
    /// approach speed or 0 (m/s); Count: the oscillator's pulse count or 0; Other: the causing body.</summary>
    TriggerActivated = 8,
    /// <summary>One paid release. Source: exact actuator (whose immutable declaration identifies its store); Other: payload;
    /// Magnitude: actual debit (J); Count: actuator occurrence ordinal. Level is zero.</summary>
    FiniteWorkReleased = 9,
    /// <summary>An integrity occurrence (one per armed pair whose measure exceeds the threshold). Source: exact observation; Count: the
    /// observer's occurrence number this Run; Other: the striking body; Magnitude and Level: zero.</summary>
    IntegrityBroken = 10,
    /// <summary>First threshold of absolute accepted revolute travel. Source: exact observer; magnitude: threshold radians; Count: one.</summary>
    CoordinateTravelReached = 11,
    /// <summary>A touch row's pair starting to touch (Sensors §3). Source: exact touch row; Other: the touching body; Ordinal: the
    /// substep the touch began; Count: the row's touch number this Run. Phase, Magnitude and Level: zero.</summary>
    TouchBegan = 12,
    /// <summary>That touch ending, at the first tick boundary 0.1 s after its last touching substep. Source: exact touch row; Other:
    /// the body; Ordinal: the boundary's substep; Count: the touch's number, as its <see cref="TouchBegan"/>. Phase, Magnitude and
    /// Level: zero.</summary>
    TouchEnded = 13
}

/// <summary>One kind of event ring record an element's compiled rows produce. The layout is the kind's engine-owned layout.</summary>
public readonly record struct EventDescriptor(SimulationEventKind Kind, SignalNodeId? SignalNode = null,
    CuriousContraptions.Gpu.LocalFiniteWorkActuatorId? FiniteWork = null,
    CuriousContraptions.Gpu.LocalIntegrityObservationId? Integrity = null,
    CuriousContraptions.Gpu.LocalCoordinateTravelId? CoordinateTravel = null,
    CuriousContraptions.Gpu.LocalContactTouchId? Touch = null);

public enum EventSourceIdentity : byte { Owner, Signal, FiniteWorkActuator, IntegrityObserver, CoordinateTravelObserver, ContactTouch }
public enum SignalEventMagnitude : byte { None, ApproachSpeed, ObservedScalar }

internal delegate void EventPayloadValidation(in SimulationEventRecord record);

public readonly record struct SimulationEventRoute(SimulationDomain Domain, EventSourceIdentity Source,
    SignalEventMagnitude SignalMagnitude = SignalEventMagnitude.None)
{
    internal EventPayloadValidation? ValidatePayload { get; init; }
}

/// <summary>The engine-owned facts of each event kind. None has no record route.</summary>
public static class SimulationEvents
{
    // The stable wire discriminant addresses each row. The typed key guards its association.
    private static readonly (SimulationEventKind Kind, SimulationEventRoute Route)[] Routes =
    [
        (SimulationEventKind.None, default),
        (SimulationEventKind.Impact, new(SimulationDomain.Mechanical, EventSourceIdentity.Owner)),
        (SimulationEventKind.Passage, new(SimulationDomain.Mechanical, EventSourceIdentity.Signal)),
        (SimulationEventKind.ThresholdReached, new(SimulationDomain.Signal, EventSourceIdentity.Signal)),
        (SimulationEventKind.MemoryChanged, new(SimulationDomain.Signal, EventSourceIdentity.Signal)),
        (SimulationEventKind.LevelChanged, new(SimulationDomain.Signal, EventSourceIdentity.Signal, SignalEventMagnitude.ObservedScalar)),
        (SimulationEventKind.Captured, new(SimulationDomain.Mechanical, EventSourceIdentity.Owner)),
        (SimulationEventKind.ElectricalPowered, new(SimulationDomain.Electrical, EventSourceIdentity.Owner)),
        (SimulationEventKind.TriggerActivated, new(SimulationDomain.Signal, EventSourceIdentity.Signal, SignalEventMagnitude.ApproachSpeed)),
        (SimulationEventKind.FiniteWorkReleased, new(SimulationDomain.Mechanical, EventSourceIdentity.FiniteWorkActuator)
            { ValidatePayload = SimulationEventRecord.ValidateFiniteWork }),
        (SimulationEventKind.IntegrityBroken, new(SimulationDomain.Mechanical, EventSourceIdentity.IntegrityObserver)
            { ValidatePayload = SimulationEventRecord.ValidateIntegrity }),
        (SimulationEventKind.CoordinateTravelReached, new(SimulationDomain.Mechanical, EventSourceIdentity.CoordinateTravelObserver)
            { ValidatePayload = SimulationEventRecord.ValidateCoordinateTravel }),
        (SimulationEventKind.TouchBegan, new(SimulationDomain.Mechanical, EventSourceIdentity.ContactTouch)
            { ValidatePayload = SimulationEventRecord.ValidateTouch }),
        (SimulationEventKind.TouchEnded, new(SimulationDomain.Mechanical, EventSourceIdentity.ContactTouch)
            { ValidatePayload = SimulationEventRecord.ValidateTouch }),
    ];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryGet(SimulationEventKind kind, out SimulationEventRoute route)
    {
        var slot = (uint)kind;
        if (slot < (uint)Routes.Length && kind != SimulationEventKind.None)
        {
            ref readonly var row = ref Routes[slot];
            route = row.Route;
            return row.Kind == kind;
        }
        route = default;
        return false;
    }

    public static bool SignalSource(SimulationEventKind kind) =>
        TryGet(kind, out var route) && route.Source == EventSourceIdentity.Signal;

    public static SimulationEventRoute Route(SimulationEventKind kind) =>
        TryGet(kind, out var route) ? route : throw new ArgumentOutOfRangeException(nameof(kind), kind, "No event record has this kind.");

    /// <summary>The domain a kind's records carry, for consumer filtering. An undefined kind or None is refused.</summary>
    public static SimulationDomain Domain(SimulationEventKind kind) => Route(kind).Domain;
}
