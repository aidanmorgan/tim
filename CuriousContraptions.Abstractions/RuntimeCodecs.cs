using CuriousContraptions.Abstractions;
using System;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

public interface ICommandCodec
{
    void ValidateSaveFrame(ReadOnlySpan<byte> bytes);
    byte[] EncodeCommand(WorkshopCommand command);
    bool MatchesScene(ICompiledScene expected, ICompiledScene supplied);
    byte[] EncodeResponse(WorkshopResponse response);
    WorkshopResponse DecodeResponse(ReadOnlySpan<byte> bytes, TickContent content = TickContent.Whole);
    /// <summary>The bytes to keep free for each tick of an installed machine: its first read, which has no motion yet, and every body's paths.</summary>
    int TickRoom(WorkshopResponse installation, WorkshopCadenceSettings settings);
    WorkshopObservationBatch DecodeObservations(ReadOnlySpan<byte> bytes);
    IWorkshopResponseEncoder CreateResponseEncoder();
}

public interface IAnimationCodec
{
    byte[] Channels(AnimationChannelBatch batch);
    AnimationChannelBatch ReadChannels(ReadOnlySpan<byte> bytes);
    byte[] Control(RuntimeSessionId session, CadenceRevision cadence, WorkshopAnimationControl control);
    WorkshopAnimationControl ReadControl(ReadOnlySpan<byte> bytes, RuntimeSessionId session, CadenceRevision cadence);
    WorkshopAnimationReply Read(ReadOnlySpan<byte> bytes, RuntimeSessionId session, CadenceRevision cadence, out AnimationOutputKind kind);
    AnimationValue Value(AnimationProperty channel, float value);
    int ControlBytes { get; }
    int OutputBytes { get; }
    int SessionOffset { get; }
    int CadenceOffset { get; }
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
    void WriteHeader(ScheduleControlHeader header, Span<byte> destination);
    ScheduleControlHeader ReadHeader(ReadOnlySpan<byte> control);
    WorkshopSchedule ReadCommit(ReadOnlySpan<byte> control, out ScheduleControlHeader header);
    int HeaderBytes { get; }
    int PrepareFieldBytes { get; }
    int AbortBytes { get; }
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
    IRuntimeSessionCodec Sessions { get; }
}
