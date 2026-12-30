using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Bundle;

/// <summary>The package rule of a threshold node (Sensors §2): its observation names a capability of its own package, and its levels and
/// holds are admitted over every value of their parameters.</summary>
internal static class ThresholdBundleValidation
{
    private readonly record struct Range(float Minimum, float Maximum);

    /// <summary>Why a threshold is refused; null when it is admitted.</summary>
    public static AdmissionRefusal? Refusal(BundleEntry entry, SignalThresholdDescriptor threshold)
    {
        if (threshold.Observation is null || !threshold.Observation.TryGetUnit(out var unit) || !Observes(entry, threshold.Observation))
            return AdmissionRefusal.UndefinedThresholdObservation;
        if (!ClosedSet.IsDefined(threshold.Sense) || threshold.Crossing is { } crossing && !ClosedSet.IsDefined(crossing))
            return AdmissionRefusal.UndefinedThresholdRule;
        var weighs = threshold.Observation is ContactLoadObservation;
        if (Read(entry, threshold.On, unit) is not { } on || weighs && !(on.Minimum > 0) || !Ordered(entry, threshold, unit, on))
            return AdmissionRefusal.ThresholdLevelsOutOfOrder;
        if (Hold(entry, threshold.AssertHold) is null || Hold(entry, threshold.ReleaseHold) is not { } release)
            return AdmissionRefusal.ThresholdHoldOutsideRange;
        return weighs && release.Minimum < ThresholdAdmission.ContactLoadReleaseSeconds ? AdmissionRefusal.ContactLoadReleaseBelowFloor : null;
    }

    /// <summary>Whatever the parameters are, the off level never lies past the on level, nor the re-arm level past the off level.</summary>
    private static bool Ordered(BundleEntry entry, SignalThresholdDescriptor threshold, ParameterUnit unit, Range on)
    {
        bool Follows(ThresholdLevel prior, ThresholdLevel next)
        {
            if (Level(entry, unit, on, prior) is not { } before || Level(entry, unit, on, next) is not { } after) return false;
            if (prior == next) return true;
            // Two levels that scale with the on level move together, so their ratios are compared, not their whole ranges.
            if (Ratio(entry, threshold.On, prior) is { } first && Ratio(entry, threshold.On, next) is { } second) (before, after) = (first, second);
            return threshold.Sense == ThresholdSense.AtOrAbove ? after.Maximum <= before.Minimum : after.Minimum >= before.Maximum;
        }
        return Follows(ThresholdLevel.At(threshold.On), threshold.Off) && (threshold.Rearm is not { } rearm || Follows(threshold.Off, rearm));
    }

    /// <summary>The range of one level in the observation's unit; null when it is not admitted. A ratio scales a positive on level.</summary>
    private static Range? Level(BundleEntry entry, ParameterUnit unit, Range on, ThresholdLevel level) => level.Kind switch
    {
        ThresholdLevelKind.Value => Read(entry, level.Value, unit),
        ThresholdLevelKind.RatioOfOn when on.Minimum > 0 && Read(entry, level.Value, ParameterUnit.None) is { Minimum: > 0 } ratio =>
            new Range(ratio.Minimum * on.Minimum, ratio.Maximum * on.Maximum),
        _ => null
    };

    /// <summary>A level as a ratio of the on level: the declared ratio, or 1 for the on value itself; null for any other value.</summary>
    private static Range? Ratio(BundleEntry entry, MechanicalValue on, ThresholdLevel level) =>
        level.Kind == ThresholdLevelKind.RatioOfOn ? Read(entry, level.Value, ParameterUnit.None) : level.Value == on ? new Range(1, 1) : null;

    private static Range? Read(BundleEntry entry, MechanicalValue value, ParameterUnit unit) =>
        MechanicalValueDomain.TryRange(value, entry.Metadata.Parameters, unit, out var minimum, out var maximum) &&
        float.IsFinite(minimum) && float.IsFinite(maximum) ? new Range(minimum, maximum) : null;

    private static Range? Hold(BundleEntry entry, MechanicalValue seconds) =>
        Read(entry, seconds, ParameterUnit.Second) is { Minimum: >= 0 } hold && hold.Maximum <= RunLength.Maximum.Seconds ? hold : null;

    private static bool Observes(BundleEntry entry, ScalarObservationDescriptor observation) => observation switch
    {
        ContactLoadObservation load => Weighs(entry, load),
        CoordinateObservation { Coordinate: { Kind: CoordinateKind.Prismatic, Index: >= 0 } slider } travel =>
            slider.Index < (entry.Mechanical?.Sliders.Count ?? 0) && ClosedSet.IsDefined(travel.Measure),
        CoordinateObservation { Coordinate: { Kind: CoordinateKind.Revolute, Index: >= 0 } hinge, Measure: CoordinateMeasure.Position } =>
            hinge.Index < (entry.Mechanical?.Hinges.Count ?? 0),
        GasPressureObservation gas => (entry.Mechanical?.GasStores ?? []).Any(store => store.Id == gas.Store),
        StoreFractionObservation energy => (entry.Mechanical?.EnergyStores ?? []).Any(store => store.Id == energy.Store),
        SourceFractionObservation source => (entry.Electrical?.SupplyGraph?.Nodes ?? [])
            .Any(node => node is SupplySourceDescriptor { Payment: SupplySourceStoreDescriptor } && node.Id == source.Source),
        // Only a standing draw commits what it was granted.
        ConsumerGrantObservation consumer => (entry.Electrical?.SupplyGraph?.Nodes ?? [])
            .Any(node => node is SupplyConsumerDescriptor draw && draw.Id == consumer.Consumer && draw.Targets.OfType<SupplyStandingDrawTarget>().Any()),
        _ => false
    };

    /// <summary>A contact load reads one unrotated box face of a body of its package.</summary>
    private static bool Weighs(BundleEntry entry, ContactLoadObservation load)
    {
        var colliders = PackageBodyGeometry.Colliders(entry, load.Frame) ?? [];
        return SignalBundleValidation.Body(entry, load.Frame, null) && load.RegionCollider >= 0 && load.RegionCollider < colliders.Count &&
            colliders[load.RegionCollider].ShapeKind == ColliderShapeKind.Box && colliders[load.RegionCollider].Rotation == Quaternion.Identity &&
            load.SupportingColliders is { Count: > 0 } supporting && supporting.Distinct().Count() == supporting.Count &&
            supporting.All(index => index >= 0 && index < colliders.Count) &&
            MathF.Abs(load.LocalNormal.LengthSquared() - 1) <= 1e-6f && load.MinimumAlignment is > 0 and <= 1 &&
            load.ContactDistance is >= 0 and <= .01f && load.DepthMargin is >= 0 and <= .01f;
    }
}
