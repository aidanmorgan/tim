using CuriousContraptions.Abstractions;
using System;

namespace CuriousContraptions.Gpu;

public enum ResidencePhase : uint { Outside, Dwelling, Qualified }
public readonly record struct ResidenceRead(GpuSensorId Id, GpuBodyId Target, ResidencePhase Phase, uint OccurrenceCount,
    uint StartOrdinal, float StartPhase, uint EventOrdinal, float EventPhase)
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
        if(Id.Value==0 || Target.Value==0 || !Enum.IsDefined(Phase) || OccurrenceCount>1 ||
            !PhysicalPhase.IsAdmitted(StartOrdinal,StartPhase) || !PhysicalPhase.IsAdmitted(EventOrdinal,EventPhase) ||
            StartOrdinal>ordinal || EventOrdinal>ordinal ||
            (Phase==ResidencePhase.Outside && (StartOrdinal!=0 || StartPhase!=0)) ||
            (OccurrenceCount==0 && (EventOrdinal!=0 || EventPhase!=0)) ||
            (OccurrenceCount!=0 && Phase==ResidencePhase.Qualified &&
                (EventOrdinal<StartOrdinal || (EventOrdinal==StartOrdinal && EventPhase<StartPhase))))
            throw new ArgumentException("Invalid committed residence state.");
    }
}

public readonly record struct CapturePairKey(GpuSensorId Policy, GpuBodyId Target);
