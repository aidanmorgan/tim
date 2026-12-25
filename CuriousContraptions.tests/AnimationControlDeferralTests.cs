using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Verification gap V4 (Story 9.4b): the Animation worker's one deferred channel control. A control held while an
/// installation is prepared is given back once, and every hold is one counted, typed AnimationControlDeferred diagnostic.</summary>
public sealed class AnimationControlDeferralTests
{
    [Fact]
    public void AHeldControlIsGivenBackOnceAndCounted()
    {
        var deferral = new AnimationControlDeferral();
        var control = new byte[] { 1, 2, 3 };
        deferral.Hold(control, AnimationDeferralCause.Preparation);
        Assert.Same(control, deferral.Release());
        Assert.Null(deferral.Release());
        var record = Assert.IsType<AnimationDeferralDiagnostic>(Assert.Single(deferral.Diagnostics.Snapshot()));
        Assert.Equal((AnimationDeferralCause.Preparation, 1UL), (record.Cause, record.Count));
    }

    [Fact]
    public void TheDeferralHoldsOneControlAndRejectsAnUnknownCause()
    {
        var deferral = new AnimationControlDeferral();
        deferral.Hold([1], AnimationDeferralCause.Preparation);
        Assert.Contains("capacity exceeded", Assert.Throws<InvalidOperationException>(() => deferral.Hold([2], AnimationDeferralCause.Preparation)).Message);
        Assert.Equal(new byte[] { 1 }, deferral.Release());
        Assert.Throws<ArgumentOutOfRangeException>(() => deferral.Hold([3], (AnimationDeferralCause)0));
        Assert.Throws<ArgumentNullException>(() => deferral.Hold(null!, AnimationDeferralCause.Preparation));
        Assert.Equal(1UL, deferral.Deferrals);
    }
}
