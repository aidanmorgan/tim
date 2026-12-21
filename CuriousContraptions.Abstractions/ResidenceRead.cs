using CuriousContraptions.Abstractions;
using System;
using System.Collections.Immutable;

namespace CuriousContraptions.Gpu;

public enum ResidencePhase : uint { Outside, Dwelling, Qualified }

/// <summary>One residence pair's committed level (Sensors §3, ENGINE-SENSOR-VOLUMES D7). <see cref="Phase"/> follows occupancy: Dwelling
/// while the body occupies the volume under the speed limit, Qualified once its dwell is met and for as long as it stays, Outside when it
/// leaves. <see cref="StartOrdinal"/> is the current episode's first inside endpoint. <see cref="OccurrenceCount"/> is 1 when the pair
/// qualified in this tick, and <see cref="EventOrdinal"/> is then the tick's first qualification, which the capture latch consumes.
/// <see cref="LatestOrdinal"/> is the latest qualification of the Run, kept while the pair leaves and returns (0 before the first).</summary>
public readonly record struct ResidenceRead(GpuSensorId Id, GpuBodyId Target, ResidencePhase Phase, uint OccurrenceCount,
    uint StartOrdinal, float StartPhase, uint EventOrdinal, float EventPhase, uint LatestOrdinal, float LatestPhase)
{
    public static bool ReachesDwell(PhysicalTime start, PhysicalTime end, DurationSeconds dwell)
    {
        // Preserve endpoint rounding from the residence producer while admitting the bounded physical phase.
        var elapsedOrdinals = (float)((Int128)end.Ordinal - start.Ordinal) +
            (end.Phase - start.Phase) / PhysicalTime.UnitsPerOrdinal;
        return elapsedOrdinals * (1f / PhysicalTime.Frequency) >= dwell.Value;
    }

    public void Validate(uint ordinal)
    {
        if(Id.Value==0 || Target.Value==0 || !ClosedSet.IsDefined(Phase) || OccurrenceCount>1 ||
            !PhysicalPhase.IsAdmitted(StartOrdinal,StartPhase) || !PhysicalPhase.IsAdmitted(EventOrdinal,EventPhase) ||
            !PhysicalPhase.IsAdmitted(LatestOrdinal,LatestPhase) ||
            StartOrdinal>ordinal || EventOrdinal>ordinal || LatestOrdinal>ordinal ||
            (Phase==ResidencePhase.Outside && (StartOrdinal!=0 || StartPhase!=0)) ||
            (OccurrenceCount==0 && (EventOrdinal!=0 || EventPhase!=0)) ||
            (OccurrenceCount!=0 && Before(LatestOrdinal, LatestPhase, EventOrdinal, EventPhase)) ||
            (Phase==ResidencePhase.Qualified && (LatestOrdinal==0 || Before(LatestOrdinal, LatestPhase, StartOrdinal, StartPhase))))
            throw new ArgumentException("Invalid committed residence state.");
    }

    private static bool Before(uint ordinal, float phase, uint otherOrdinal, float otherPhase) =>
        ordinal < otherOrdinal || (ordinal == otherOrdinal && phase < otherPhase);
}

public readonly record struct CapturePairKey(GpuSensorId Policy, GpuBodyId Target);

/// <summary>One residence pair's level on the committed read (ENGINE-SENSOR-VOLUMES D8): its sensor and body, its phase and the time of
/// its latest qualification (0 before the first), which a goal reads as a level.</summary>
public readonly record struct ResidenceLevelRead(GpuSensorId Sensor, GpuBodyId Target, ResidencePhase Phase, uint LatestOrdinal,
    float LatestPhase)
{
    public void Validate()
    {
        if (Sensor.Value == 0 || Target.Value == 0 || !ClosedSet.IsDefined(Phase) || !PhysicalPhase.IsAdmitted(LatestOrdinal, LatestPhase) ||
            (Phase == ResidencePhase.Qualified && LatestOrdinal == 0))
            throw new ArgumentException("Invalid residence level.");
    }
}

/// <summary>The committed residence levels of the actual pairs, ordered by sensor and then body.</summary>
public readonly struct PhysicsResidenceRead
{
    private readonly ImmutableArray<ResidenceLevelRead> _values;
    public int Count => _values.IsDefault ? 0 : _values.Length;
    public ResidenceLevelRead this[int index] => index >= 0 && index < Count ? _values[index] : throw new ArgumentOutOfRangeException(nameof(index));

    public PhysicsResidenceRead(ReadOnlySpan<ResidenceLevelRead> values)
    {
        _values = ImmutableArray.Create(values);
        for (var i = 0; i < _values.Length; i++)
        {
            _values[i].Validate();
            if (i > 0 && (_values[i - 1].Sensor.Value > _values[i].Sensor.Value ||
                (_values[i - 1].Sensor == _values[i].Sensor && _values[i - 1].Target.Value >= _values[i].Target.Value)))
                throw new ArgumentException("Residence levels require ordered unique pairs.");
        }
    }

    public bool HasSameValues(PhysicsResidenceRead other)
    {
        if (Count != other.Count) return false;
        for (var i = 0; i < Count; i++)
            if (this[i] != other[i] || !F32Bits.Equal(this[i].LatestPhase, other[i].LatestPhase)) return false;
        return true;
    }

    public bool TryGet(CapturePairKey key, out ResidenceLevelRead level)
    {
        for (var i = 0; i < Count; i++)
            if (this[i].Sensor == key.Policy && this[i].Target == key.Target) { level = this[i]; return true; }
        level = default; return false;
    }
}
