using System.Buffers.Binary;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Reads a schedule Prepare of the Simulation, and writes it again with other contents.</summary>
internal static class PrepareControl
{
    private const int EndpointOffset = WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.PrepareFieldBytes;
    private const int TransitionOffset = WorkshopScheduleWire.HeaderBytes + 48;

    internal static WorkshopResponse Endpoint(byte[] control) => WorkshopWireFlatBuffers.DecodeResponse(control.AsSpan(EndpointOffset));

    internal static ScheduleTransition Transition(byte[] control) =>
        (ScheduleTransition)BinaryPrimitives.ReadUInt32LittleEndian(control.AsSpan(TransitionOffset));

    /// <summary>The Prepare for <paramref name="endpoint"/>. It states <paramref name="settings"/>, or else those of the scene that it
    /// carries, or else those that it stated before.</summary>
    internal static byte[] Alter(byte[] original, WorkshopResponse endpoint, ScheduleTransition? transition = null,
        WorkshopSchedule? predecessor = null, WorkshopCadenceSettings? settings = null)
    {
        var payload = WorkshopWireFlatBuffers.EncodeResponse(endpoint);
        var altered = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.PrepareBytes(payload.Length)];
        original.AsSpan(0, EndpointOffset).CopyTo(altered);
        WorkshopScheduleWire.WriteHeader(WorkshopScheduleWire.ReadHeader(original) with
        {
            Session = endpoint.Session, Projection = endpoint.Projection, Revision = endpoint.Cadence
        }, altered.AsSpan(0, WorkshopScheduleWire.HeaderBytes), altered.Length - WorkshopScheduleWire.HeaderBytes);
        var fields = altered.AsSpan(WorkshopScheduleWire.HeaderBytes, WorkshopScheduleWire.PrepareFieldBytes);
        if ((settings ?? endpoint.Scene?.Settings) is { } stated) WorkshopCadenceWire.Write(stated, fields[..32]);
        if (transition is { } kind) BinaryPrimitives.WriteUInt32LittleEndian(altered.AsSpan(TransitionOffset), (uint)kind);
        if (predecessor is { } route)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(fields[32..], route.Revision.Value);
            BinaryPrimitives.WriteUInt64LittleEndian(fields[40..], route.World.Epoch.Value);
        }
        BinaryPrimitives.WriteUInt64LittleEndian(fields[56..], endpoint.Read.Epoch.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(fields[64..], endpoint.Read.Tick.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(fields[72..], endpoint.Publication.Value);
        payload.CopyTo(altered, EndpointOffset);
        return altered;
    }
}
