using System;
using System.Collections.Immutable;
using System.Linq;
using Google.FlatBuffers;
using W = CuriousContraptions.Wire;

namespace CuriousContraptions.Gpu;

public static partial class WorkshopWireFlatBuffers
{
    public static byte[] EncodeObservations(WorkshopObservationBatch batch)
    {
        batch.Session.Validate();
        if (!ClosedSet.IsDefined(batch.Role) || batch.Records.IsDefault) throw new ArgumentException("Invalid observation batch.");
        var builder = new FlatBufferBuilder(1024);
        var offsets = new Offset<W.DiagnosticObservation>[batch.Records.Length];
        for (var i = 0; i < offsets.Length; i++) offsets[i] = EncodeDiagnostic(builder, batch.Records[i]);
        var records = W.WorkshopObservationBatch.CreateRecordsVector(builder, offsets);
        var identity = new byte[16]; batch.Session.WriteTo(identity);
        var session = W.WorkshopObservationBatch.CreateSessionVector(builder, identity);
        var incomplete = batch.Incomplete is { } detail ? builder.CreateString(detail) : default;
        var root = W.WorkshopObservationBatch.CreateWorkshopObservationBatch(builder, session, (uint)batch.Role, records, incomplete);
        builder.FinishSizePrefixed(root.Value, FileIdentifier(W.WireRootIdentifier.WorkshopObservationBatch));
        return builder.SizedByteArray();
    }

    public static WorkshopObservationBatch DecodeObservations(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var root = W.WorkshopObservationBatch.GetRootAsWorkshopObservationBatch(
                OpenFrame(bytes, W.WireRootIdentifier.WorkshopObservationBatch, W.WorkshopObservationBatchVerify.Verify));
            var session = RuntimeSessionCodec.Read(root.GetSessionArray());
            var role = ObservationEnum<WorkshopRuntimeRole>(root.Role);
            var records = ImmutableArray.CreateBuilder<WorkshopDiagnostic>(root.RecordsLength);
            for (var i = 0; i < root.RecordsLength; i++)
            {
                var value = DecodeDiagnostic(root.Records(i) ?? throw new ArgumentException("Missing diagnostic."));
                ValidateDiagnostic(value);
                if (value is WorkshopCaptureDiagnostic capture && capture.Session != session)
                    throw new ArgumentException("Foreign capture session.");
                records.Add(value);
            }
            return new(session, role, records.MoveToImmutable(), root.Incomplete);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException)
        { throw new WireFaultException(WireFaultReason.OutOfRange, "Invalid typed observation payload.", error); }
    }

    private static T ObservationEnum<T>(uint value) where T : struct, Enum
    {
        var result = (T)Enum.ToObject(typeof(T), value);
        if (!ClosedSet.IsDefined(result) || Convert.ToUInt64(result, System.Globalization.CultureInfo.InvariantCulture) != value)
            throw new ArgumentException("Undefined observation discriminant.");
        return result;
    }

    /// <summary>Whether a record of fixed size has the value that it states beside this flag. An absent one that is not zero is refused.</summary>
    private static bool HasStated(bool present, uint value) =>
        present || value == 0 ? present : throw new ArgumentException("An absent observation carries a value.");

    private static Offset<W.DiagnosticObservation> EncodeDiagnostic(FlatBufferBuilder b, WorkshopDiagnostic diagnostic)
    {
        ValidateDiagnostic(diagnostic);
        W.ObservationPayload kind; int offset;
        switch (diagnostic)
        {
            case WorkshopFaultDiagnostic d:
                kind = W.ObservationPayload.Fault;
                var exception = b.CreateString(d.ExceptionType); var detail = b.CreateString(d.Detail);
                offset = W.FaultObservation.CreateFaultObservation(b, (uint)d.Kind, (uint)d.Site, exception, detail).Value; break;
            case AnimationDeferralDiagnostic d:
                kind = W.ObservationPayload.Deferral; offset = W.DeferralObservation.CreateDeferralObservation(b, (uint)d.Cause, d.Count).Value; break;
            case WorkshopTickFailureDiagnostic d:
                kind = W.ObservationPayload.TickFailure; offset = W.TickFailureObservation.CreateTickFailureObservation(b,
                    (uint)d.Result.Outcome, (uint)d.Result.Reason, (uint)d.Fault).Value; break;
            case WorkshopCaptureDiagnostic d:
                kind = W.ObservationPayload.Capture;
                offset = EncodeCaptureDiagnostic(b, d); break;
            default: throw new ArgumentException("Unsupported diagnostic payload.");
        }
        return WrapDiagnostic(b, kind, offset);
    }

    private static WorkshopDiagnostic DecodeDiagnostic(W.DiagnosticObservation value)
    {
        ValidateDiagnosticPayload(value);
        switch (value.Kind)
        {
            case W.ObservationPayload.Fault:
                var fault = value.Fault!.Value;
                return new WorkshopFaultDiagnostic(ObservationEnum<WorkshopFaultKind>(fault.Kind), ObservationEnum<FaultSite>(fault.Site), fault.ExceptionType, fault.Detail);
            case W.ObservationPayload.Deferral:
                var deferred = value.Deferral!.Value; return new AnimationDeferralDiagnostic(ObservationEnum<AnimationDeferralCause>(deferred.Cause), deferred.Count);
            case W.ObservationPayload.TickFailure:
                var failed = value.TickFailure!.Value; return new WorkshopTickFailureDiagnostic(
                    new(ObservationEnum<WorkshopCommandOutcome>(failed.Outcome), ObservationEnum<WorkshopRejection>(failed.Reason)), ObservationEnum<WorkshopRejection>(failed.Fault));
            case W.ObservationPayload.Capture:
                return DecodeCaptureDiagnostic(value.Capture!.Value);
            case W.ObservationPayload.None:
            default: throw new ArgumentException($"Undefined diagnostic payload {value.Kind}.");
        }
    }

    // External host elapsed-time observations retain their existing f64 lane; game values never enter these helpers.
    private static VectorOffset EncodeDurations(FlatBufferBuilder builder, ImmutableArray<double> values) =>
        W.CaptureObservation.CreateMillisecondsVector(builder, values.ToArray());
    private static ImmutableArray<double> DecodeDurations(W.CaptureObservation source) =>
        source.GetMillisecondsArray().ToImmutableArray();
    private static void ValidateDurations(ImmutableArray<double> values)
    {
        foreach (var duration in values)
            if (!double.IsFinite(duration) || duration < 0) throw new ArgumentException("Invalid capture duration.");
    }
    private static void ValidateDiagnostic(WorkshopDiagnostic value)
    {
        switch (value)
        {
            case WorkshopFaultDiagnostic d: ValidateDiagnostic(d); break;
            case AnimationDeferralDiagnostic d: ValidateDiagnostic(d); break;
            case WorkshopTickFailureDiagnostic d: ValidateDiagnostic(d); break;
            case WorkshopCaptureDiagnostic d: ValidateDiagnostic(d); break;
            default: throw new ArgumentException("Unknown diagnostic type.");
        }
    }

    private static void Defined<T>(T item) where T : struct, Enum
    { if (!ClosedSet.IsDefined(item)) throw new ArgumentException("Undefined diagnostic enum."); }

    private static Offset<W.DiagnosticObservation> WrapDiagnostic(FlatBufferBuilder b, W.ObservationPayload kind, int offset)
    {
        W.DiagnosticObservation.StartDiagnosticObservation(b);
        W.DiagnosticObservation.AddKind(b, kind);
        switch (kind)
        {
            case W.ObservationPayload.Fault: W.DiagnosticObservation.AddFault(b, new Offset<W.FaultObservation>(offset)); break;
            case W.ObservationPayload.Deferral: W.DiagnosticObservation.AddDeferral(b, new Offset<W.DeferralObservation>(offset)); break;
            case W.ObservationPayload.TickFailure: W.DiagnosticObservation.AddTickFailure(b, new Offset<W.TickFailureObservation>(offset)); break;
            case W.ObservationPayload.Capture: W.DiagnosticObservation.AddCapture(b, new Offset<W.CaptureObservation>(offset)); break;
            case W.ObservationPayload.None:
            default: throw new ArgumentException($"Unsupported diagnostic kind {kind}.");
        }
        return W.DiagnosticObservation.EndDiagnosticObservation(b);
    }

    private static int EncodeCaptureDiagnostic(FlatBufferBuilder b, WorkshopCaptureDiagnostic d)
    {
        var samples = new Offset<W.TraceSampleObservation>[d.Samples.Length];
        for (var i = 0; i < samples.Length; i++)
        {
            var sample = d.Samples[i];
            var encoded = WorkshopTraceRecord.Encode(sample, d.Profile);
            samples[i] = W.TraceSampleObservation.CreateTraceSampleObservation(b, W.TraceSampleObservation.CreateRecordVector(b, encoded));
        }
        var sampleVector = W.CaptureObservation.CreateSamplesVector(b, samples);
        var times = EncodeDurations(b, d.Milliseconds);
        return W.CaptureObservation.CreateCaptureObservation(b, (uint)d.Kind, (uint)d.Stage, d.Identity, d.Epoch.Value,
            (uint)d.Profile.Cadence, (uint)d.Profile.Physical, d.Profile.Revision.Value, (uint)d.End, (uint)d.Status,
            d.ExpectedCount, d.Count, d.Chunk, d.Chunks, d.First, d.Scene?.Value, W.CaptureObservation.CreateSessionVector(b, RuntimeSessionBytes(d.Session)), sampleVector, times).Value;
    }

    private static void ValidateDiagnosticPayload(W.DiagnosticObservation value)
    {
        if (!ClosedSet.IsDefined(value.Kind) || value.Kind == W.ObservationPayload.None ||
            value.Fault.HasValue != (value.Kind == W.ObservationPayload.Fault) ||
            value.Deferral.HasValue != (value.Kind == W.ObservationPayload.Deferral) ||
            value.TickFailure.HasValue != (value.Kind == W.ObservationPayload.TickFailure) ||
            value.Capture.HasValue != (value.Kind == W.ObservationPayload.Capture))
            throw new ArgumentException("Diagnostic kind requires exactly its matching concrete payload.");
    }

    private static WorkshopCaptureDiagnostic DecodeCaptureDiagnostic(W.CaptureObservation capture)
    {
        var profile = new WorkshopGpuProfile(ObservationEnum<SimulationCadence>(capture.Cadence), ObservationEnum<PhysicalStepProfile>(capture.Physical), new(capture.Revision));
        var samples = ImmutableArray.CreateBuilder<WorkshopTraceSample>(capture.SamplesLength);
        for (var i = 0; i < capture.SamplesLength; i++)
        {
            var bytes = (capture.Samples(i) ?? throw new ArgumentException("Missing trace sample.")).GetRecordArray();
            if (WorkshopTraceRecord.ReadProfile(bytes) != profile) throw new ArgumentException("Trace profile mismatch.");
            samples.Add(WorkshopTraceRecord.Decode(bytes));
        }
        return new WorkshopCaptureDiagnostic(ObservationEnum<WorkshopCaptureKind>(capture.Kind), ObservationEnum<WorkshopCaptureStage>(capture.Stage), RequiredSession(capture.GetSessionArray()),
            capture.Identity, new(capture.Epoch), profile, ObservationEnum<TraceEnd>(capture.End), ObservationEnum<TraceTimingStatus>(capture.Status),
            capture.ExpectedCount, capture.Count, capture.Chunk, capture.Chunks, capture.First,
            capture.Scene is { } scene ? new CompiledSceneId(scene) : null,
            samples.MoveToImmutable(), DecodeDurations(capture));
    }

    private static void ValidateDiagnostic(WorkshopCaptureDiagnostic d)
    {
        Defined(d.Kind); Defined(d.Stage); Defined(d.End); Defined(d.Status); d.Profile.Validate(); d.Session.Validate();
        ValidateCaptureFields(d);
        if (d.Status == TraceTimingStatus.Complete && (d.End != TraceEnd.Complete ||
            (d.Stage == WorkshopCaptureStage.End && d.Count != d.ExpectedCount)))
            throw new ArgumentException("Contradictory complete capture metadata.");
        ValidateDurations(d.Milliseconds);
        foreach (var sample in d.Samples) if (sample.Epoch != d.Epoch) throw new ArgumentException("Foreign trace epoch.");
    }

    private static void ValidateDiagnostic(WorkshopTickFailureDiagnostic d)
    {
        Defined(d.Result.Outcome); Defined(d.Result.Reason); Defined(d.Fault);
    }

    private static void ValidateDiagnostic(AnimationDeferralDiagnostic d)
    {
        Defined(d.Cause); if (d.Count == 0) throw new ArgumentException("Invalid deferral count.");
    }

    private static void ValidateDiagnostic(WorkshopFaultDiagnostic d)
    {
        Defined(d.Kind); Defined(d.Site); ArgumentException.ThrowIfNullOrEmpty(d.ExceptionType); ArgumentNullException.ThrowIfNull(d.Detail);
    }


    private static void ValidateCaptureFields(WorkshopCaptureDiagnostic d)
    {
        if ((d.Stage == WorkshopCaptureStage.Begin) != d.Scene.HasValue || d.Scene is { Value: 0 } ||
            d.Identity == 0 || d.Epoch.Value == 0 || d.Count < 0 || d.ExpectedCount < 0 || d.Chunks < 0 || d.Chunk < 0 || d.First < 0 ||
            d.Samples.IsDefault || d.Milliseconds.IsDefault || (d.Kind == WorkshopCaptureKind.Pose && d.Milliseconds.Length != 0) ||
            (d.Kind == WorkshopCaptureKind.Timing && d.Samples.Length != 0) ||
            (d.Stage != WorkshopCaptureStage.Chunk && (d.Samples.Length != 0 || d.Milliseconds.Length != 0)) ||
            (d.Stage == WorkshopCaptureStage.Chunk && (d.Chunk >= d.Chunks || d.Count != d.Samples.Length + d.Milliseconds.Length)))
            throw new ArgumentException("Invalid capture fields.");
    }

}
