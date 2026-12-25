using System;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

public readonly record struct PresentedBody(GpuBodyId Id, CellOrigin Cell, LocalPosition Local, CanonicalRotation Rotation);

public interface IPhysicsMotionRead
{
    ReadOnlySpan<byte> Bytes { get; }
    /// <summary>False when only the times of the tick were read: then there is no pose to take and nothing to send on.</summary>
    bool HasPaths { get; }
    int Count { get; }
    uint Substeps { get; }
    uint FirstOrdinal { get; }
    uint LastOrdinal { get; }
    void ValidateBinding(PhysicsBodyReadSet bodies, SimulationTick tick);
    /// <summary>A body's place at a moment of this tick. False when another body has that index in the tick's body set.</summary>
    bool TrySample(int bodyIndex, GpuBodyId body, PhysicalTime physicalTime, out PresentedBody pose);
}
