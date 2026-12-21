using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Which sources pay a drive (Multi-Domain §1, drive request; ENGINE-ROW-KERNEL coordinator ruling R1): a paying list the tick
/// inputs refuse. The paying list, the split by rated power, the settlement and a drive paid whole by its one charged source while the
/// other is empty are proved by Run in <see cref="DriveRequestSplitTests.AnEitherGateFedByTwoBatteriesIsPaidByBothByTheirRatings"/>.</summary>
public sealed class DriveSourceSplitTests
{
    // The tick inputs refuse a paying list no compiled route produces (failure excluded: a drive paid by a source that is not admitted,
    // not enabled, or named twice). One enabled and one disabled source, one driven slot: [0] is admitted; [2], [-1], [0, 0], [1, 0] and
    // [1] (the disabled source) are refused.
    [Fact]
    public void TickInputsRefuseAPayingListThatIsNotAdmittedEnabledAndAscending()
    {
        static PhysicsTickInputs Inputs(params int[] paying) =>
            new([ElectricalEnable.Enabled, ElectricalEnable.Disabled], [paying]) { DriveStores = [-1] };
        Inputs(0).Validate(2, [true], 0, 0, []);
        foreach (var invalid in new[] { new[] { 2 }, [-1], [0, 0], [1, 0], [1] })
            Assert.Equal("Physics tick inputs must name each paying source once, admitted and enabled, in ascending order.",
                Assert.Throws<ArgumentException>(() => Inputs(invalid).Validate(2, [true], 0, 0, [])).Message);
    }
}
