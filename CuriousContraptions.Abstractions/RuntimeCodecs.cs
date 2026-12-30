using CuriousContraptions.Abstractions;
using System;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

public interface ICommandCodec
{
    void ValidateSaveFrame(ReadOnlySpan<byte> bytes);
    byte[] EncodeCommand(WorkshopCommand command);
    WorkshopCommand DecodeCommand(ReadOnlySpan<byte> bytes);
    bool MatchesScene(ICompiledScene expected, ICompiledScene supplied);
    byte[] EncodeResponse(WorkshopResponse response);
    WorkshopResponse DecodeResponse(ReadOnlySpan<byte> bytes, TickContent content = TickContent.Whole);
    /// <summary>The bytes to keep free for each tick of an installed machine: its first read, which has no motion yet, and every body's paths.</summary>
    int TickRoom(WorkshopResponse installation, WorkshopCadenceSettings settings);
    byte[] EncodeObservations(WorkshopObservationBatch batch);
    WorkshopObservationBatch DecodeObservations(ReadOnlySpan<byte> bytes);
    IWorkshopResponseEncoder CreateResponseEncoder();
}

public interface IAnimationCodec
{
    byte[] Channels(AnimationChannelBatch batch);
    AnimationChannelBatch ReadChannels(ReadOnlySpan<byte> bytes);
    byte[] Control(RuntimeSessionId session, CadenceRevision cadence, WorkshopAnimationControl control);
    WorkshopAnimationControl ReadControl(ReadOnlySpan<byte> bytes, RuntimeSessionId session, CadenceRevision cadence);
    void Validate(WorkshopAnimationControl value);
    WorkshopAnimationReply Read(ReadOnlySpan<byte> bytes, RuntimeSessionId session, CadenceRevision cadence, out AnimationOutputKind kind);
    bool IsChannel(AnimationProperty channel);
    AnimationValue Value(AnimationProperty channel, float value);
    int ControlBytes { get; }
    int OutputBytes { get; }
    int SessionOffset { get; }
    int CadenceOffset { get; }
    int ControlSequenceOffset { get; }
    int ControlGenerationOffset { get; }
    int ControlKindOffset { get; }
    int ControlVisibleOffset { get; }
    int ControlTargetOffset { get; }
    int ControlWorldOffset { get; }
    int ControlFromOffset { get; }
    int ControlToOffset { get; }
    int ControlCurveOffset { get; }
    int ControlEventOrdinalOffset { get; }
    int ControlEventPhaseOffset { get; }
    int ControlDurationOffset { get; }
    int ControlPropertyOffset { get; }
    int OutputGenerationOffset { get; }
    int OutputSequenceOffset { get; }
    int OutputValueOffset { get; }
    int OutputKindOffset { get; }
    int OutputTargetOffset { get; }
    int OutputWorldOffset { get; }
    int OutputEventOrdinalOffset { get; }
    int OutputEventPhaseOffset { get; }
    int OutputPropertyOffset { get; }
}

public interface IScheduleCodec
{
    WorkshopCadenceSettings ReadCadence(ReadOnlySpan<byte> source);
    void WriteCadence(WorkshopCadenceSettings settings, Span<byte> destination);
    int CadenceBytes { get; }
    int PrepareBytes(int endpointBytes);
    int PayloadBytes(ScheduleControlKind kind);
    void WriteHeader(ScheduleControlHeader header, Span<byte> destination);
    void WriteHeader(ScheduleControlHeader header, Span<byte> destination, int payloadBytes);
    ScheduleControlHeader ReadHeader(ReadOnlySpan<byte> control);
    void WriteSchedule(WorkshopSchedule schedule, Span<byte> destination);
    WorkshopSchedule ReadSchedule(ReadOnlySpan<byte> source);
    void WriteCommit(ScheduleControlHeader header, WorkshopSchedule schedule, Span<byte> destination);
    WorkshopSchedule ReadCommit(ReadOnlySpan<byte> control, out ScheduleControlHeader header);
    int HeaderBytes { get; }
    int ScheduleBytes { get; }
    int PrepareFieldBytes { get; }
    int AbortBytes { get; }
}

public interface ICanonicalBodyCodec
{
    byte[] Encode(CanonicalBody body);
    void Write(CanonicalBody body, Span<byte> data);
    CanonicalBody Decode(ReadOnlySpan<byte> data);
}

public interface IRuntimeSessionCodec
{
    void WriteTo(RuntimeSessionId session, Span<byte> destination);
    RuntimeSessionId Read(ReadOnlySpan<byte> source);
}

public interface IWorkshopResponseEncoder
{
    byte[] EncodeResponse(WorkshopResponse response);
}

public interface IRuntimeCodecs
{
    ICommandCodec Commands { get; }
    IAnimationCodec Animation { get; }
    IScheduleCodec Schedules { get; }
    ICanonicalBodyCodec Bodies { get; }
    IRuntimeSessionCodec Sessions { get; }
}
