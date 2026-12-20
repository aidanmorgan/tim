using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed class ContactIntegrityTests
{
    private static IntegrityPairMeasure[] Measure(ContactIntegrity tracker, ContactImpulseSample[] points, float minimum = .1f) =>
        tracker.Measure(points, minimum).ToArray();

    [Fact]
    public void MultipointImpulseSumsPerOtherBodyOnly()
    {
        // Two points of body 2 sum; body 3 is its own pair; a non-approaching point and a negative impulse add nothing.
        ContactImpulseSample[] points =
        [
            new(new(2), 1f, 1f, 1.5f, true),
            new(new(2), 1f, 1f, 1.75f, true),
            new(new(3), 1f, 1f, 2f, true),
            new(new(2), 1f, 0f, 100f, true),
            new(new(2), 1f, 1f, -1f, true)
        ];
        Assert.Equal([new(new(2), 3.25f), new(new(3), 2f)], Measure(new(), points));
    }

    [Fact]
    public void TheLargestConcentrationAmongABodysTouchingCollidersScalesItsTotal()
    {
        // A blunt and a sharp collider of one body share the impact 1.5 + 0.5: the body total 2 scales by the sharp collider's 3,
        // whichever collider took the larger share.
        ContactImpulseSample[] forward = [new(new(2), 1f, 1f, 1.5f, true), new(new(2), 3f, 1f, .5f, true)];
        ContactImpulseSample[] reverse = [new(new(2), 3f, 1f, 1.5f, true), new(new(2), 1f, 1f, .5f, true)];
        Assert.Equal([new(new(2), 6f)], Measure(new(), forward));
        Assert.Equal([new(new(2), 6f)], Measure(new(), reverse));
    }

    public enum TipCase { ApproachingOnly, TouchingWithoutImpulse }

    // D7's touching concentration (blind review F1). A blunt shaft (concentration 1) takes the whole blow, 2 N·s, while a sharp tip
    // (concentration 8) of the same body approaches at the same 1 m/s:
    // - ApproachingOnly: the tip is a speculative point the solve stops short of its face (not touching, zero impulse); the measure is
    //   the shaft's 2 N·s, unscaled;
    // - TouchingWithoutImpulse: the tip touches (its gap closed by the substep's end) though the solver gave it no share; the body is
    //   touching there, so the measure is 2 × 8 = 16 N·s.
    // Failure excluded: a sharp collider about to arrive scaling the blow a blunt one takes (16 N·s against 2 for the first row), and
    // a touching sharp collider ignored for want of an impulse share (2 N·s against 16).
    [Theory]
    [InlineData(TipCase.ApproachingOnly, 2f)]
    [InlineData(TipCase.TouchingWithoutImpulse, 16f)]
    public void OnlyATouchingPointLendsItsConcentration(TipCase tip, float expected)
    {
        var tipSample = tip switch
        {
            TipCase.ApproachingOnly => new ContactImpulseSample(new(2), 8f, 1f, 0f, false),
            TipCase.TouchingWithoutImpulse => new ContactImpulseSample(new(2), 8f, 1f, 0f, true),
            _ => throw new ArgumentOutOfRangeException(nameof(tip), tip, "Undefined tip case."),
        };
        ContactImpulseSample[] points = [new(new(2), 1f, 1f, 2f, true), tipSample];
        Assert.Equal([new(new(2), expected)], Measure(new(), points));
    }

    [Fact]
    public void ANonApproachingPointLendsNoConcentration()
    {
        ContactImpulseSample[] points = [new(new(2), 1f, 1f, 2f, true), new(new(2), 5f, 0f, 2f, true)];
        Assert.Equal([new(new(2), 2f)], Measure(new(), points));
    }

    [Fact]
    public void EachCallMeasuresOnlyItsOwnSubstep()
    {
        var tracker = new ContactIntegrity();
        Assert.Equal([new(new(2), 2f)], Measure(tracker, [new(new(2), 1f, 1f, 2f, true)]));
        Assert.Empty(Measure(tracker, []));
        Assert.Equal([new(new(3), 2f)], Measure(tracker, [new(new(3), 1f, 1f, 2f, true)]));
    }

    [Theory]
    [InlineData(2.99f, false)]
    [InlineData(3f, false)]
    [InlineData(3.01f, true)]
    public void ThresholdIsStrictWithoutHiddenTolerance(float impulse, bool expected) =>
        Assert.Equal(expected, ContactIntegrity.Ruptures(impulse, 3f));

    [Fact]
    public void ApproachAtTheMinimumDoesNotQualify()
    {
        ContactImpulseSample[] points = [new(new(2), 1f, 0f, 10f, true), new(new(2), 1f, .1f, 10f, true)];
        Assert.Empty(Measure(new(), points));
        Assert.Equal([new(new(2), 4f)], Measure(new(), [new(new(2), 1f, .2f, 4f, true)]));
    }

    [Fact]
    public void MalformedSelectorsAndSamplesAreRefused()
    {
        var tracker = new ContactIntegrity();
        Assert.Throws<ArgumentException>(() => tracker.Measure([], float.NaN));
        Assert.Throws<ArgumentException>(() => tracker.Measure([new(default, 1f, 1f, 1f, true)], .1f));
        Assert.Throws<ArgumentException>(() => tracker.Measure([new(new(2), .5f, 1f, 1f, true)], .1f));
        Assert.Throws<ArgumentException>(() => tracker.Measure([new(new(2), 1f, float.NaN, 1f, true)], .1f));
        Assert.Throws<ArgumentException>(() => ContactIntegrity.Ruptures(1f, float.NaN));
    }
}
