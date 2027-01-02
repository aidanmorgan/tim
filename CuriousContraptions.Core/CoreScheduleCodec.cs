using System;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Runtime;

public sealed class CoreScheduleCodec : IScheduleCodec
{
    public WorkshopCadenceSettings ReadCadence(ReadOnlySpan<byte> source) => WorkshopCadenceWire.Read(source);
    public void WriteHeader(ScheduleControlHeader header, Span<byte> destination) => WorkshopScheduleWire.WriteHeader(header, destination);
    public ScheduleControlHeader ReadHeader(ReadOnlySpan<byte> control) => WorkshopScheduleWire.ReadHeader(control);
    public WorkshopSchedule ReadCommit(ReadOnlySpan<byte> control, out ScheduleControlHeader header) => WorkshopScheduleWire.ReadCommit(control, out header);
    public int HeaderBytes => WorkshopScheduleWire.HeaderBytes;
    public int PrepareFieldBytes => WorkshopScheduleWire.PrepareFieldBytes;
    public int AbortBytes => WorkshopScheduleWire.AbortBytes;
}
