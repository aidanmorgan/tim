using CuriousContraptions.Abstractions;
using System;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Runtime;

public sealed class CoreAnimationCodec : IAnimationCodec
{
    public byte[] Channels(AnimationChannelBatch batch) => WorkshopWireFlatBuffers.EncodeChannels(batch);
    public AnimationChannelBatch ReadChannels(ReadOnlySpan<byte> bytes) => WorkshopWireFlatBuffers.DecodeChannels(bytes);
    public byte[] Control(RuntimeSessionId session, CadenceRevision cadence, WorkshopAnimationControl control) =>
        WorkshopAnimationWire.Control(session, cadence, control);
    public WorkshopAnimationControl ReadControl(ReadOnlySpan<byte> bytes, RuntimeSessionId session, CadenceRevision cadence) =>
        WorkshopAnimationWire.ReadControl(bytes, session, cadence);
    public WorkshopAnimationReply Read(ReadOnlySpan<byte> bytes, RuntimeSessionId session, CadenceRevision cadence,
        out AnimationOutputKind kind) => WorkshopAnimationWire.Read(bytes, session, cadence, out kind);
    public AnimationValue Value(AnimationProperty channel, float value) => WorkshopAnimationWire.Value(channel, value);
    public int ControlBytes => WorkshopAnimationWire.ControlBytes;
    public int OutputBytes => WorkshopAnimationWire.OutputBytes;
    public int SessionOffset => WorkshopAnimationWire.SessionOffset;
    public int CadenceOffset => WorkshopAnimationWire.CadenceOffset;
    public int OutputGenerationOffset => WorkshopAnimationWire.OutputGenerationOffset;
    public int OutputSequenceOffset => WorkshopAnimationWire.OutputSequenceOffset;
    public int OutputValueOffset => WorkshopAnimationWire.OutputValueOffset;
    public int OutputKindOffset => WorkshopAnimationWire.OutputKindOffset;
    public int OutputTargetOffset => WorkshopAnimationWire.OutputTargetOffset;
    public int OutputWorldOffset => WorkshopAnimationWire.OutputWorldOffset;
    public int OutputEventOrdinalOffset => WorkshopAnimationWire.OutputEventOrdinalOffset;
    public int OutputEventPhaseOffset => WorkshopAnimationWire.OutputEventPhaseOffset;
    public int OutputPropertyOffset => WorkshopAnimationWire.OutputPropertyOffset;
}
