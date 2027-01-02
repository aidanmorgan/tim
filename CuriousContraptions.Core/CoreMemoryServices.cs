using System;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Runtime;

public sealed class CoreMemoryServices : IMemoryServices
{
    public WorkshopMemoryMeasurement Capture() => WorkshopMemorySampler.Capture();
    public bool IsStopped(WorkshopSimulationPhase phase) => WorkshopMemoryQuery.IsStopped(phase);
    public void ValidateCarriage(WorkshopCommandKind kind, WorkshopResponse acknowledgement) => WorkshopMemoryQuery.ValidateCarriage(kind, acknowledgement);
    public IMemoryQueryOwner CreateOwner() => new WorkshopMemoryQueryOwner();
}
