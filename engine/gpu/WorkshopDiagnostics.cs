using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions.Gpu;

/// <summary>One explicitly owned session journal. Each producer publishes its concrete immutable payload. The newest records of each kind,
/// and of each site for a fault, are kept, so that one that repeats for hours neither fills the memory nor pushes out a rare one.</summary>
public sealed class WorkshopDiagnostics : IWorkshopDiagnostics
{
    private const int CapturedRuns = 2;
    private readonly Dictionary<(WorkshopDiagnosticCategory, FaultSite), NewestRecords<WorkshopDiagnostic>> _kinds = new();
    /// <summary>The captures of the newest Runs, oldest first. Each is as long as its Run and of no use in part, so it is kept and
    /// dropped whole.</summary>
    private readonly Queue<(ulong Run, List<(ulong Ordinal, WorkshopCaptureDiagnostic Record)> Records)> _captures = new();
    private readonly Action<WorkshopDiagnostic>? _publish;
    public WorkshopDiagnostics(Action<WorkshopDiagnostic>? publish = null) => _publish = publish;
    public string? Incomplete { get; private set; }
    public event Action<string>? BecameIncomplete;
    public event Action<CompiledSceneId>? CaptureDropped;
    public void MarkIncomplete(string detail)
    {
        if (Incomplete is not null) return;
        Incomplete = detail;
        BecameIncomplete?.Invoke(detail);
    }
    public void Publish(WorkshopDiagnostic record, RuntimeSessionId session, WorkshopRuntimeRole role, Action<byte[]> publish) =>
        publish(WorkshopWireFlatBuffers.EncodeObservations(new(session, role, [record], Incomplete)));
    public WorkshopObservationOrdinal Newest { get; private set; }
    public WorkshopDiagnostic[] Snapshot() => [.. Since(default).Select(receipt => receipt.Record)];
    public WorkshopDiagnosticReceipt[] Since(WorkshopObservationOrdinal after) =>
        [.. _kinds.Values.SelectMany(kind => kind.After(after.Value))
            .Concat(_captures.SelectMany(run => run.Records).Where(kept => kept.Ordinal > after.Value)
                .Select(kept => (kept.Ordinal, Entry: (WorkshopDiagnostic)kept.Record)))
            .OrderBy(kept => kept.Ordinal)
            .Select(kept => new WorkshopDiagnosticReceipt(new(kept.Ordinal), kept.Entry))];
    public void Record(WorkshopDiagnostic record)
    {
        ArgumentNullException.ThrowIfNull(record);
        try
        {
            Newest = new(Newest.Value + 1);
            if (record is WorkshopCaptureDiagnostic capture) KeepCapture(capture);
            else
            {
                var key = (record.Category, record is WorkshopFaultDiagnostic fault ? fault.Site : FaultSite.None);
                if (!_kinds.TryGetValue(key, out var kind)) _kinds.Add(key, kind = new());
                kind.Add(Newest.Value, record);
            }
            _publish?.Invoke(record);
        }
        catch (Exception error) when (error is OutOfMemoryException or ArgumentException or InvalidOperationException or
            OverflowException or System.Runtime.InteropServices.JavaScript.JSException or WireFaultException or System.IO.IOException)
        { MarkIncomplete(record.Category + ": " + error); }
    }
    private void KeepCapture(WorkshopCaptureDiagnostic record)
    {
        if (_captures.Count == 0 || _captures.Last().Run != record.Identity)
        {
            if (_captures.Count == CapturedRuns)
                foreach (var (_, gone) in _captures.Dequeue().Records)
                    if (gone.Scene is { } scene) { CaptureDropped?.Invoke(scene); break; }
            _captures.Enqueue((record.Identity, []));
        }
        _captures.Last().Records.Add((Newest.Value, record));
    }
    public void Capture(Func<WorkshopDiagnostic> capture)
    {
        try { Record(capture()); }
        catch (Exception error) when (error is OutOfMemoryException or ArgumentException or InvalidOperationException or OverflowException)
        { MarkIncomplete(error.ToString()); }
    }
    public void Fault(FaultSite site, Exception exception) => ExceptionRecord(WorkshopFaultKind.Fault, site, exception);
    public void AfterRetirement(FaultSite site, Exception exception) => ExceptionRecord(WorkshopFaultKind.AfterRetirement, site, exception);
    public void Rejection(Exception exception) => ExceptionRecord(WorkshopFaultKind.Rejection, FaultSite.UiHandler, exception);
    private void ExceptionRecord(WorkshopFaultKind kind, FaultSite site, Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        Capture(() => new WorkshopFaultDiagnostic(kind, site, error.GetType().ToString(), error.ToString()));
    }
}
