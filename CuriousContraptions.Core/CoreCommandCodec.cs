using System;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Runtime;

public sealed class CoreCommandCodec : ICommandCodec
{
    public void ValidateSaveFrame(ReadOnlySpan<byte> bytes) => WorkshopWireFlatBuffers.OpenFrame(bytes,
        CuriousContraptions.Wire.WireRootIdentifier.SavedConstruction, CuriousContraptions.Wire.SavedConstructionVerify.Verify);
    public byte[] EncodeCommand(WorkshopCommand command) => WorkshopWireFlatBuffers.EncodeCommand(command);
    public WorkshopCommand DecodeCommand(ReadOnlySpan<byte> bytes) => WorkshopWireFlatBuffers.DecodeCommand(bytes);
    public bool MatchesScene(ICompiledScene expected, ICompiledScene supplied) => WorkshopWireFlatBuffers.MatchesScene(expected, supplied);
    public byte[] EncodeResponse(WorkshopResponse response) => WorkshopWireFlatBuffers.EncodeResponse(response);
    public WorkshopResponse DecodeResponse(ReadOnlySpan<byte> bytes, TickContent content = TickContent.Whole) =>
        WorkshopWireFlatBuffers.DecodeResponse(bytes, content);
    public int TickRoom(WorkshopResponse installation, WorkshopCadenceSettings settings) =>
        checked(EncodeResponse(installation with { Scene = null, InstalledScene = null }).Length +
            PhysicsMotionRead.RecordBytes((long)installation.Read.Bodies.Count * settings.PhysicalStepsPerCommit));
    public byte[] EncodeObservations(WorkshopObservationBatch batch) => WorkshopWireFlatBuffers.EncodeObservations(batch);
    public WorkshopObservationBatch DecodeObservations(ReadOnlySpan<byte> bytes) => WorkshopWireFlatBuffers.DecodeObservations(bytes);
    public IWorkshopResponseEncoder CreateResponseEncoder() => new CoreResponseEncoder();
}
