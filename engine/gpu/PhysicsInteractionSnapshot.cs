using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions.Gpu;

public readonly record struct WorkPairKey(GpuContactWorkId Policy, GpuBodyId Target);
public readonly record struct CapturePairState(ResidenceRead Residence, CaptureLatch Latch);
public readonly record struct IntegrityPairKey(IntegrityObservationId Observer, GpuBodyId Other);
public readonly record struct TouchPairKey(ContactTouchId Row, GpuBodyId Other);

/// <summary>A published integrity pair (Sensors §3): the observer's number for the pair's latest occurrence, that occurrence's
/// ordinal, and the pair's last touching substep. The pair re-arms when its touch ends (<see cref="ContactTouchRule"/>).</summary>
public readonly record struct IntegrityPairState(uint Number, uint EventOrdinal, uint LastTouch)
{
    public void Validate()
    {
        if (Number == 0 || EventOrdinal == 0 || LastTouch < EventOrdinal)
            throw new ArgumentException("An integrity pair must own a published occurrence and its touch.");
    }
}

/// <summary>A touching pair of a touch row (Sensors §3): the row's number for this touch (its begin count when it began), the
/// ordinal its touch began and its last touching substep. Its <c>TouchBegan</c> and <c>TouchEnded</c> records both carry the number.</summary>
public readonly record struct TouchPairState(uint Number, uint BeganOrdinal, uint LastTouch)
{
    public void Validate()
    {
        if (Number == 0 || BeganOrdinal == 0 || LastTouch < BeganOrdinal)
            throw new ArgumentException("A touch pair must own its number, its begin and its last touch.");
    }
}

/// <summary>The one end rule of a contact-row touch (Sensors §3, D6 of ENGINE-CONTACT-OBSERVATIONS): a touch ends at the first tick
/// boundary at least the Launch window (0.1 s, 48 substeps) after its last touching substep, so a solver hop never ends one.</summary>
public static class ContactTouchRule
{
    public const uint EndSubsteps = 48;

    public static bool Ended(uint lastTouch, uint boundaryOrdinal) => boundaryOrdinal - lastTouch >= EndSubsteps;
}

/// <summary>The committed passage state (ENGINE-SENSOR-VOLUMES D14): each remembered pair's phase and pass count, each aperture's last
/// sequence, and the occurrences of the tick that produced it, ordered by aperture and then by <see cref="PassageSensorRead.CompareWithinAperture"/>.
/// A pair is remembered only while it has passes or is armed inside its rearm band; an aperture without passes has no sequence.</summary>
public sealed class PhysicsPassageState
{
    public static readonly PhysicsPassageState Empty = new(ImmutableDictionary<PassagePairKey, PassageBodyState>.Empty,
        ImmutableDictionary<GpuPassageSensorId, PassageSequence>.Empty, []);
    public ImmutableDictionary<PassagePairKey, PassageBodyState> States { get; }
    public ImmutableDictionary<GpuPassageSensorId, PassageSequence> Sequences { get; }
    /// <summary>The producing tick's crossings: every pass, each with its aperture's sequence.</summary>
    public ImmutableArray<PassageSensorRead> Fired { get; }

    public PhysicsPassageState(ImmutableDictionary<PassagePairKey, PassageBodyState> states,
        ImmutableDictionary<GpuPassageSensorId, PassageSequence> sequences, ImmutableArray<PassageSensorRead> fired)
    {
        ArgumentNullException.ThrowIfNull(states);
        ArgumentNullException.ThrowIfNull(sequences);
        foreach (var (key, state) in states)
            if (key.Sensor.Value == 0 || key.Body.Value == 0 || state.Sensor != key.Sensor || state.Body != key.Body ||
                state.Phase is not (PassageSensorPhase.Unarmed or PassageSensorPhase.Armed) ||
                (state.PassedCount == 0 && state.Phase != PassageSensorPhase.Armed))
                throw new ArgumentException("Passage state must own an armed pair or earned passes.");
        foreach (var (sensor, sequence) in sequences)
            if (sensor.Value == 0 || sequence.Value == 0) throw new ArgumentException("Passage sequence must own an earned pass.");
        ValidateFired(fired.IsDefault ? [] : fired, sequences);
        States = states; Sequences = sequences; Fired = fired.IsDefault ? [] : fired;
    }

    /// <summary>The aperture's last sequence, 0 before its first pass.</summary>
    public PassageSequence Sequence(GpuPassageSensorId sensor) => Sequences.GetValueOrDefault(sensor);

    /// <summary>The tick's occurrences are fired, grouped by aperture in identity order, ordered within each aperture, and numbered
    /// consecutively up to that aperture's committed sequence (each aperture's last occurrence carries it).</summary>
    private static void ValidateFired(ImmutableArray<PassageSensorRead> fired, ImmutableDictionary<GpuPassageSensorId, PassageSequence> sequences)
    {
        for (var i = 0; i < fired.Length; i++)
        {
            var read = fired[i];
            if (read.Phase != PassageSensorPhase.Fired || read.Id.Value == 0 || read.Body.Value == 0 || read.Sequence.Value == 0 ||
                !float.IsFinite(read.Speed.Value) || read.Speed.Value < 0f)
                throw new ArgumentException("Passage occurrence must be an earned pass.");
            if (i != 0)
            {
                var previous = fired[i - 1];
                var order = previous.Id.Value.CompareTo(read.Id.Value);
                if (order > 0 || (order == 0 && (PassageSensorRead.CompareWithinAperture(new(previous.EventOrdinal, previous.EventPhase),
                        previous.Body, previous.Collider, new(read.EventOrdinal, read.EventPhase), read.Body, read.Collider) >= 0 ||
                    read.Sequence.Value != previous.Sequence.Value + 1)))
                    throw new ArgumentException("Passage occurrences must follow their aperture order and sequence.");
            }
            if ((i + 1 == fired.Length || fired[i + 1].Id != read.Id) && sequences.GetValueOrDefault(read.Id).Value != read.Sequence.Value)
                throw new ArgumentException("Passage occurrences must end at their aperture's sequence.");
        }
    }
}

/// <summary>Immutable actual-interaction state committed with its physical world. Empty potential pairs own no rows.
/// Persistent maps share unchanged state between a staged candidate and its committed predecessor.</summary>
public sealed class PhysicsInteractionSnapshot
{
    public static readonly PhysicsInteractionSnapshot Empty = new(
        ImmutableDictionary<CapturePairKey,CapturePairState>.Empty,
        ImmutableDictionary<WorkPairKey,ContactWorkOccurrence>.Empty,
        ImmutableDictionary<IntegrityPairKey,IntegrityPairState>.Empty,
        ImmutableDictionary<TouchPairKey,TouchPairState>.Empty,
        PhysicsPassageState.Empty);
    public ImmutableDictionary<CapturePairKey,CapturePairState> Captures { get; }
    public ImmutableDictionary<WorkPairKey,ContactWorkOccurrence> Works { get; }
    public ImmutableDictionary<IntegrityPairKey,IntegrityPairState> Integrity { get; }
    public ImmutableDictionary<TouchPairKey,TouchPairState> Touches { get; }
    public PhysicsPassageState Passages { get; }

    public PhysicsInteractionSnapshot(ImmutableDictionary<CapturePairKey,CapturePairState> captures,
        ImmutableDictionary<WorkPairKey,ContactWorkOccurrence> works,
        ImmutableDictionary<IntegrityPairKey,IntegrityPairState> integrity,
        ImmutableDictionary<TouchPairKey,TouchPairState> touches,
        PhysicsPassageState passages)
    {
        ArgumentNullException.ThrowIfNull(captures);
        ArgumentNullException.ThrowIfNull(works);
        ArgumentNullException.ThrowIfNull(integrity);
        ArgumentNullException.ThrowIfNull(touches);
        ArgumentNullException.ThrowIfNull(passages);
        foreach(var pair in captures)
        {
            var state=pair.Value;
            state.Residence.Validate(uint.MaxValue);
            state.Latch.Validate();
            if(pair.Key.Policy!=state.Residence.Id || pair.Key.Target!=state.Residence.Target ||
                state.Latch.Sensor!=pair.Key.Policy || state.Latch.Target!=pair.Key.Target ||
                (state.Residence.Phase==ResidencePhase.Outside && state.Latch.Phase!=CaptureLatchPhase.Latched))
                throw new ArgumentException("Capture state must own an actual dwelling or earned pair.");
        }
        foreach(var pair in works)
        {
            pair.Value.Validate();
            if(pair.Key.Policy.Value==0 || pair.Key.Target!=pair.Value.Target || pair.Value.Sequence==0)
                throw new ArgumentException("Work state must own an actual earned occurrence.");
        }
        foreach(var pair in integrity)
        {
            pair.Value.Validate();
            if(pair.Key.Observer.Value==0 || pair.Key.Other.Value==0)
                throw new ArgumentException("Integrity state must own an actual observer and body.");
        }
        foreach(var pair in touches)
        {
            pair.Value.Validate();
            if(pair.Key.Row.Value==0 || pair.Key.Other.Value==0)
                throw new ArgumentException("Touch state must own an actual row and body.");
        }
        Captures=captures; Works=works; Integrity=integrity; Touches=touches; Passages=passages;
    }

    /// <summary>An absent interaction is outside with no earned event, without materializing state.</summary>
    public CapturePairState Capture(CapturePairKey pair) => Captures.TryGetValue(pair, out var state)
        ? state
        : new(new(pair.Policy, pair.Target, ResidencePhase.Outside, 0, 0, 0, 0, 0, 0, 0), CaptureLatch.Clear(pair.Policy, pair.Target));

    /// <summary>The integrity occurrences this snapshot's tick committed (substeps in (tick − 1, tick] × <paramref name="substeps"/>),
    /// in occurrence-number order: what the tick stage reads in the next tick (Sensors §3, D4).</summary>
    public IntegrityOccurrenceRead[] IntegrityOccurredIn(SimulationTick tick, uint substeps)
    {
        var end = tick.Value * substeps;
        var count = 0;
        foreach (var pair in Integrity) if (OccurredIn(pair.Value, end, substeps)) count++;
        if (count == 0) return [];
        var reads = new IntegrityOccurrenceRead[count];
        var next = 0;
        foreach (var pair in Integrity)
            if (OccurredIn(pair.Value, end, substeps))
                reads[next++] = new(pair.Key.Observer, pair.Key.Other, pair.Value.Number, pair.Value.EventOrdinal);
        Array.Sort(reads, OccurrenceOrder);
        return reads;
    }

    private static bool OccurredIn(IntegrityPairState state, ulong end, uint substeps) =>
        state.EventOrdinal <= end && state.EventOrdinal + (ulong)substeps > end;

    /// <summary>Observer, then occurrence number, then the other body: the number orders one observer's occurrences, and the other body
    /// makes the order total over the unique pair keys. A comparison, not a LINQ ordering: <c>ThenBy</c> dispatches a generic virtual
    /// method, whose runtime cache a full collection discards (ENGINE-SUPPLY-DEMAND run log E12).</summary>
    private static int OccurrenceOrder(IntegrityOccurrenceRead a, IntegrityOccurrenceRead b)
    {
        var order = a.Observer.Value.CompareTo(b.Observer.Value);
        if (order == 0) order = a.Number.CompareTo(b.Number);
        return order != 0 ? order : a.Other.Value.CompareTo(b.Other.Value);
    }
}
