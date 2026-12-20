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
            new(new(2), 1f, 1f, 1.5f),
            new(new(2), 1f, 1f, 1.75f),
            new(new(3), 1f, 1f, 2f),
            new(new(2), 1f, 0f, 100f),
            new(new(2), 1f, 1f, -1f)
        ];
        Assert.Equal([new(new(2), 3.25f), new(new(3), 2f)], Measure(new(), points));
    }

    [Fact]
    public void TheLargestConcentrationAmongABodysTouchingCollidersScalesItsTotal()
    {
        // A blunt and a sharp collider of one body share the impact 1.5 + 0.5: the body total 2 scales by the sharp collider's 3,
        // whichever collider took the larger share.
        ContactImpulseSample[] forward = [new(new(2), 1f, 1f, 1.5f), new(new(2), 3f, 1f, .5f)];
        ContactImpulseSample[] reverse = [new(new(2), 3f, 1f, 1.5f), new(new(2), 1f, 1f, .5f)];
        Assert.Equal([new(new(2), 6f)], Measure(new(), forward));
        Assert.Equal([new(new(2), 6f)], Measure(new(), reverse));
    }

    [Fact]
    public void ANonApproachingPointLendsNoConcentration()
    {
        ContactImpulseSample[] points = [new(new(2), 1f, 1f, 2f), new(new(2), 5f, 0f, 2f)];
        Assert.Equal([new(new(2), 2f)], Measure(new(), points));
    }

    [Fact]
    public void EachCallMeasuresOnlyItsOwnSubstep()
    {
        var tracker = new ContactIntegrity();
        Assert.Equal([new(new(2), 2f)], Measure(tracker, [new(new(2), 1f, 1f, 2f)]));
        Assert.Empty(Measure(tracker, []));
        Assert.Equal([new(new(3), 2f)], Measure(tracker, [new(new(3), 1f, 1f, 2f)]));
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
        ContactImpulseSample[] points = [new(new(2), 1f, 0f, 10f), new(new(2), 1f, .1f, 10f)];
        Assert.Empty(Measure(new(), points));
        Assert.Equal([new(new(2), 4f)], Measure(new(), [new(new(2), 1f, .2f, 4f)]));
    }

    [Fact]
    public void MalformedSelectorsAndSamplesAreRefused()
    {
        var tracker = new ContactIntegrity();
        Assert.Throws<ArgumentException>(() => tracker.Measure([], float.NaN));
        Assert.Throws<ArgumentException>(() => tracker.Measure([new(default, 1f, 1f, 1f)], .1f));
        Assert.Throws<ArgumentException>(() => tracker.Measure([new(new(2), .5f, 1f, 1f)], .1f));
        Assert.Throws<ArgumentException>(() => tracker.Measure([new(new(2), 1f, float.NaN, 1f)], .1f));
        Assert.Throws<ArgumentException>(() => ContactIntegrity.Ruptures(1f, float.NaN));
    }
}
