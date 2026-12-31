using System;

namespace CuriousContraptions.Gpu;

/// <summary>
/// The Animation worker's one deferred channel control (Story 9.4b). A control that arrives while an installation is
/// prepared, or before the installation that it names, is held unapplied and so unacknowledged: the browser sends no other, so the
/// capacity is one. The Commit or Abort that ends a preparation gives it back. Every hold is a counted, typed AnimationControlDeferred diagnostic.
/// </summary>
public sealed class AnimationControlDeferral : IAnimationControlDeferral
{
    public IWorkshopDiagnostics Diagnostics { get; }
    public AnimationControlDeferral(IWorkshopDiagnostics? diagnostics = null) => Diagnostics = diagnostics ?? new WorkshopDiagnostics();
    private byte[]? _held;

    public ulong Deferrals { get; private set; }

    public void Hold(byte[] control, AnimationDeferralCause cause)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (!ClosedSet.IsDefined(cause)) throw new ArgumentOutOfRangeException(nameof(cause), cause, "Unknown animation deferral cause.");
        if (_held is not null) throw new InvalidOperationException("Deferred animation control capacity exceeded.");
        if (Deferrals == ulong.MaxValue) throw new InvalidOperationException("Animation deferral count exhausted.");
        _held = control;
        Deferrals++;
        Diagnostics.Capture(() => new AnimationDeferralDiagnostic(cause, Deferrals));
    }

    public byte[]? Release()
    {
        var held = _held;
        _held = null;
        return held;
    }
}
