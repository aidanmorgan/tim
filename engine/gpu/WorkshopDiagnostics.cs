using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions.Gpu;

/// <summary>One explicitly owned session journal. Each producer publishes its concrete immutable payload. The newest records of each kind
/// are kept, so that a kind that repeats for hours neither fills the memory nor pushes out a rare one.</summary>
public sealed class WorkshopDiagnostics : IWorkshopDiagnostics
{
    private readonly Dictionary<WorkshopDiagnosticCategory, NewestRecords<WorkshopDiagnostic>> _kinds = new();
    private readonly Action<WorkshopDiagnostic>? _publish;
    public WorkshopDiagnostics(Action<WorkshopDiagnostic>? publish = null) => _publish = publish;
    public string? Incomplete { get; private set; }
    public event Action<string>? BecameIncomplete;
    public event Action<WorkshopDiagnostic>? Dropped;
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
        [.. _kinds.Values.SelectMany(kind => kind.After(after.Value)).OrderBy(kept => kept.Ordinal)
            .Select(kept => new WorkshopDiagnosticReceipt(new(kept.Ordinal), kept.Entry))];
    public void Record(WorkshopDiagnostic record)
    {
        ArgumentNullException.ThrowIfNull(record);
        try
        {
            Newest = new(Newest.Value + 1);
            if (!_kinds.TryGetValue(record.Category, out var kind)) _kinds.Add(record.Category, kind = new());
            if (kind.Add(Newest.Value, record, out var oldest)) Dropped?.Invoke(oldest);
            _publish?.Invoke(record);
        }
        catch (Exception error) when (error is OutOfMemoryException or ArgumentException or InvalidOperationException or
            OverflowException or System.Runtime.InteropServices.JavaScript.JSException or WireFaultException or System.IO.IOException)
        { MarkIncomplete(record.Category + ": " + error); }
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
