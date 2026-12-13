using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>The rotary capture's prepared response (Multi-Domain §4, rotary capture; owner decision 24ae): the target rate
/// Ω = clamp(g·R₀, ±Ω_max), the pitch p (the first root of R(p, Ω) within p_max, else p_max) and the damping of the capture's one
/// Declared(0, b, Ω) row, b = max(0, p·R(p, 0) ÷ Ω), so the row exerts the standstill torque p·R(p, 0) at rest and nothing at Ω,
/// on the root branch included. Every expected value is derived by hand from the branch law min(limit, c·max(0, u − v − p·a·ω)).</summary>
public sealed class RotaryAirflowLawTests
{
    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void LowFlowSelectsFirstZeroAndItsRowStillDrivesFromRest(float sign)
    {
        // R(p, 0) = .75·sign; Ω = 4 × .75 = 3; the first root of 1 − p·3 is p = 1/3 (inside p_max .4); b = (1/3)(.75)/3 = 1/12, so
        // the row exerts p·R(p, 0) = .25 N·m at rest (the replaced damping p·R(p, Ω)/Ω was 0 here and left the rotor unturned).
        RotaryAirflowBranch[] branches = [new(1, 0, .75f, .75f, sign)];
        var value = RotaryAirflowLaw.Prepare(branches, .4f, 4, .05f, 12);
        PitchClose(1f / 3, value.Pitch);
        ResistanceClose(1f / 12, value.Resistance);
        Assert.Equal(sign * 3, value.TargetRate);
        TorqueClose(sign * .25f, value.Resistance * value.TargetRate);
    }

    [Theory]
    [InlineData(.25f, .25f, .0625f)]
    [InlineData(1f / 3, 1f / 3, 1f / 12)]
    [InlineData(.4f, 1f / 3, 1f / 12)]
    public void DeclaredPitchLimitBeforeAtOrAfterBoundaryUsesSameLaw(float limit, float expected, float damping)
    {
        // Below the 1/3 root the pitch is the limit .25 and b = .25 × .75 ÷ 3 = .0625; at or above it the root 1/3, b = 1/12.
        RotaryAirflowBranch[] branches = [new(1, 0, .75f, .75f, 1)];
        var value = RotaryAirflowLaw.Prepare(branches, limit, 4, .05f, 12);
        PitchClose(expected, value.Pitch);
        ResistanceClose(damping, value.Resistance);
        RateClose(3, value.TargetRate);
    }

    [Theory]
    [InlineData(1f, .6666667f, 6f, .6f)]
    [InlineData(-1f, .6666667f, 6f, .6f)]
    [InlineData(1f, 4f, 12f, .3f)]
    [InlineData(-1f, 4f, 12f, .3f)]
    public void OrdinaryCaptureDampsTowardItsTargetFromItsStandstillTorque(float sign, float response,
        float speed, float damping)
    {
        // R(p, 0) = min(9, .75 × 12) = 9; Ω = response × 9 (6, or 36 clamped to 12); R(.4, Ω) > 0, so p = p_max = .4 and
        // b = .4 × 9 ÷ Ω: .6 at 6 rad/s, .3 at 12 rad/s; its standstill torque b·Ω is p·R(p, 0) = 3.6 N·m either way.
        RotaryAirflowBranch[] branches = [new(12, 0, .75f, 9, sign)];
        var value = RotaryAirflowLaw.Prepare(branches, .4f, response, .05f, 12);
        PitchClose(.4f, value.Pitch); ResistanceClose(damping, value.Resistance); RateClose(sign * speed, value.TargetRate);
        TorqueClose(sign * 3.6f, value.Resistance * value.TargetRate);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void CappedOpposedBranchesKeepTheirDeclaredCapsDuringSearch(float sign)
    {
        // H(p)=min(.75,max(2-p,0))-.5*(1+p); R0=.25, response 4 => target 1, first zero .5; b = .5 × .25 ÷ 1 = .125.
        RotaryAirflowBranch[] branches = [new(2, 0, 1, .75f, sign), new(1, 0, .5f, 4, -sign)];
        var value = RotaryAirflowLaw.Prepare(branches, 1, 4, .05f, 12);
        PitchClose(.5f, value.Pitch); ResistanceClose(.125f, value.Resistance); RateClose(sign, value.TargetRate);
        Assert.Equal(.75f, branches[0].ForceLimit);
        Array.Reverse(branches);
        var reordered = RotaryAirflowLaw.Prepare(branches, 1, 4, .05f, 12);
        PitchClose(value.Pitch, reordered.Pitch); RateClose(value.TargetRate, reordered.TargetRate);
        ResistanceClose(value.Resistance, reordered.Resistance);
    }

    [Fact]
    public void MovingSampleOrChangedAllocationRecomputesRestForceAndResponse()
    {
        // Stationary: R₀ = 9, Ω = 9, p = .4 (R(.4, 9) = .75 × 8.4 > 0), b = .4 × 9 ÷ 9 = .4. A sample moving at 4 m/s: R₀ = .75 × 8 = 6,
        // Ω = 6, b = .4 × 6 ÷ 6 = .4. Depleted: below cut-in, the passive row b = p_max ÷ g = .4 with Ω = 0.
        RotaryAirflowBranch[] stationary = [new(12, 0, .75f, 9, 1)];
        RotaryAirflowBranch[] moving = [new(12, 4, .75f, 9, 1)];
        RotaryAirflowBranch[] depleted = [new(12, 0, 0, 0, 1)];
        var a = RotaryAirflowLaw.Prepare(stationary, .4f, 1, .05f, 12);
        var b = RotaryAirflowLaw.Prepare(moving, .4f, 1, .05f, 12);
        Assert.Equal(9, a.TargetRate); Assert.Equal(6, b.TargetRate);
        ResistanceClose(.4f, a.Resistance); ResistanceClose(.4f, b.Resistance);
        var c = RotaryAirflowLaw.Prepare(depleted, .4f, 1, .05f, 12);
        Assert.Equal(0, c.TargetRate); Assert.Equal(0, c.Pitch); Assert.Equal(.4f, c.Resistance);
    }

    [Theory]
    [InlineData(.049f, false)]
    [InlineData(.05f, true)]
    public void CutInIsInclusiveForceThreshold(float force, bool active)
    {
        RotaryAirflowBranch[] branches = [new(1, 0, force, force, 1)];
        var value = RotaryAirflowLaw.Prepare(branches, .4f, 1, .05f, 12);
        Assert.Equal(active, value.Pitch > 0);
        Assert.Equal(active ? force : 0, value.TargetRate);
    }

    [Fact]
    public void EqualOppositionAndEdgeOnArePassive()
    {
        RotaryAirflowBranch[] opposed = [new(12, 0, .75f, 9, 1), new(12, 0, .75f, 9, -1)];
        Assert.Equal(0, RotaryAirflowLaw.Prepare(opposed, .4f, 1, .05f, 12).Pitch);
        Assert.Equal(0, RotaryAirflowLaw.Prepare([new(12, 0, .75f, 9, 0)], .4f, 1, .05f, 12).Pitch);
        Assert.Equal(0, RotaryAirflowLaw.Prepare([], .4f, 1, .05f, 12).Pitch);
    }

    [Fact]
    public void InvalidParametersAndFrozenBranchesAreRefused()
    {
        Assert.Throws<ArgumentException>(() => RotaryAirflowLaw.Prepare([], 0, 1, .05f, 12));
        // A non-finite response g is refused with its typed reason (ReleaseAdmissionTests holds the g rule's other cases).
        Assert.Equal(CuriousContraptions.Abstractions.AdmissionRefusal.NonFiniteCaptureResponse,
            Assert.Throws<CuriousContraptions.Abstractions.AdmissionRefusedException>(() => RotaryAirflowLaw.Prepare([], .4f, float.NaN, .05f, 12)).Reason);
        Assert.Throws<ArgumentException>(() => RotaryAirflowLaw.Prepare([new(1, 0, 1, 1, 2)], .4f, 1, .05f, 12));
    }

    // Local constitutive interfaces only, never scene-motion allowances. Pitch discriminates
    // the .4 vs 1/3 boundary; resistance separates the standstill-load damping from the replaced p·R(p, Ω)/Ω.
    private static void PitchClose(float expected, float actual) =>
        Assert.InRange(actual, expected - 2e-6f, expected + 2e-6f); // m/rad
    private static void ResistanceClose(float expected, float actual) =>
        Assert.InRange(actual, expected - 2e-6f, expected + 2e-6f); // N m s/rad
    // Rate protects response/cap mapping through at most 12 rad/s; torque protects the zero
    // of opposing terms up to 3.6 N m. These permit local f32 evaluation without hiding a changed law.
    private static void RateClose(float expected, float actual) =>
        Assert.InRange(actual, expected - 2e-5f, expected + 2e-5f); // rad/s
    private static void TorqueClose(float expected, float actual) =>
        Assert.InRange(actual, expected - 2e-5f, expected + 2e-5f); // N m
}
