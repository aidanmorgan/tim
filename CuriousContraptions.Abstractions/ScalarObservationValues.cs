using System;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Gpu;

/// <summary>The committed scalars a threshold node may observe (Sensors §2, Threshold Node). A domain that adds a scalar adds its member,
/// its descriptor and its reader; the threshold rule never changes.</summary>
public enum ScalarObservationKind : uint
{
    /// <summary>A contact-load row's measured mass (kg).</summary>
    ContactLoad = 1,
    /// <summary>A prismatic coordinate's travel (m).</summary>
    PrismaticTravel = 2,
    /// <summary>A prismatic coordinate's distance from its lower stop (m).</summary>
    PrismaticFromLower = 3,
    /// <summary>A prismatic coordinate's distance from its upper stop (m).</summary>
    PrismaticFromUpper = 4,
    /// <summary>A revolute coordinate's accumulated angle (rad).</summary>
    RevoluteAngle = 5,
    /// <summary>A gas store's absolute pressure (Pa).</summary>
    GasPressure = 6,
    /// <summary>An energy store's balance over its capacity.</summary>
    StoreFraction = 7,
    /// <summary>A store-paid electrical source's remaining charge over its capacity.</summary>
    SourceFraction = 8,
    /// <summary>A standing-draw consumer's grant (W): the work its source paid for it in the committed tick, over the tick.</summary>
    ConsumerGrant = 9
}

/// <summary>One committed scalar: its kind and the compiled identity of the row that holds it. Only the factories construct one, so a
/// kind always carries its own identity type; a decoded pair is admitted against the scene.</summary>
public readonly record struct ScalarObservation
{
    private ScalarObservation(ScalarObservationKind kind, ulong target) { Kind = kind; Target = target; }

    public ScalarObservationKind Kind { get; }
    /// <summary>The raw identity within the kind's own table.</summary>
    public ulong Target { get; }
    public bool IsValid => ClosedSet.IsDefined(Kind) && Target != 0;
    /// <summary>Whether the scalar has a value only once a tick has run: a grant is what a tick paid, so the built world holds none. Every
    /// other kind stands in the built world.</summary>
    public bool MeasuredByTick => Kind == ScalarObservationKind.ConsumerGrant;

    public static ScalarObservation ContactLoad(GpuContactLoadSensorId sensor) => new(ScalarObservationKind.ContactLoad, sensor.Value);
    public static ScalarObservation RevoluteAngle(RevoluteConstraintId joint) => new(ScalarObservationKind.RevoluteAngle, joint.Value);
    public static ScalarObservation GasPressure(GasStoreId store) => new(ScalarObservationKind.GasPressure, store.Value);
    public static ScalarObservation StoreFraction(EnergyStoreId store) => new(ScalarObservationKind.StoreFraction, store.Value);
    public static ScalarObservation SourceFraction(ElectricalSourceId source) => new(ScalarObservationKind.SourceFraction, source.Value);
    public static ScalarObservation ConsumerGrant(SupplyNodeId consumer) => new(ScalarObservationKind.ConsumerGrant, consumer.Value);
    public static ScalarObservation Prismatic(PrismaticConstraintId joint, CoordinateMeasure measure) => new(measure switch
    {
        CoordinateMeasure.Position => ScalarObservationKind.PrismaticTravel,
        CoordinateMeasure.FromLower => ScalarObservationKind.PrismaticFromLower,
        CoordinateMeasure.FromUpper => ScalarObservationKind.PrismaticFromUpper,
        _ => throw new ArgumentOutOfRangeException(nameof(measure), measure, "Undefined coordinate measure.")
    }, joint.Value);

    /// <summary>The pair a wire record carries. Its kind is a decoded, defined member; the scene admits its target.</summary>
    public static ScalarObservation Decoded(ScalarObservationKind kind, ulong target) => new(kind, target);
}

/// <summary>One observed value of a tick's candidate world, for the threshold node that names it.</summary>
public readonly record struct ObservationRead(ActivationNodeId Node, float Value);

/// <summary>One compiled threshold. It asserts once the value has stood at or past <see cref="On"/> for <see cref="AssertHoldTicks"/>
/// and releases once the value has stood strictly short of <see cref="Off"/> for <see cref="ReleaseHoldTicks"/>; a tick that breaks the
/// run restarts the hold. With a <see cref="Rearm"/> level, a released threshold asserts again only after the value has stood at or short
/// of that level. <see cref="Crossing"/> names the transitions that also emit a pulse; none when null.</summary>
public readonly record struct ThresholdDeclaration(ScalarObservation Observation, ThresholdSense Sense, float On, float Off,
    float? Rearm, uint AssertHoldTicks, uint ReleaseHoldTicks, EdgePolarity? Crossing)
{
    /// <summary>Whether <paramref name="value"/> stands at or past the on level.</summary>
    public bool Reaches(float value) => Sense == ThresholdSense.AtOrAbove ? value >= On : value <= On;

    /// <summary>Whether <paramref name="value"/> stands strictly short of the off level.</summary>
    public bool Releases(float value) => Sense == ThresholdSense.AtOrAbove ? value < Off : value > Off;

    /// <summary>Whether <paramref name="value"/> re-arms a released threshold: always without a re-arm level.</summary>
    public bool Rearms(float value) => Rearm is not { } level || (Sense == ThresholdSense.AtOrAbove ? value <= level : value >= level);

    /// <summary>Whether the change to <paramref name="asserted"/> emits a pulse.</summary>
    public bool Pulses(bool asserted) => Crossing is { } polarity && EdgePolarities.Selects(polarity, asserted);

    /// <summary>The typed admission of one threshold. The levels are ordered for the sense: the off level never lies past the on level,
    /// nor the re-arm level past the off level, so one value cannot both assert and release. A contact load's release hold is at least
    /// the Launch window (<see cref="ThresholdAdmission.ContactLoadReleaseSeconds"/>).</summary>
    public AdmissionRefusal? Admit(uint substeps)
    {
        if (!Observation.IsValid) return AdmissionRefusal.UndefinedThresholdObservation;
        if (!ClosedSet.IsDefined(Sense) || Crossing is { } polarity && !ClosedSet.IsDefined(polarity)) return AdmissionRefusal.UndefinedThresholdRule;
        if (!ThresholdAdmission.Ordered(Sense, On, Off, Rearm)) return AdmissionRefusal.ThresholdLevelsOutOfOrder;
        if ((ulong)Math.Max(AssertHoldTicks, ReleaseHoldTicks) * substeps > RunLength.Maximum.PhysicalOrdinalLimit)
            return AdmissionRefusal.ThresholdHoldOutsideRange;
        return Observation.Kind == ScalarObservationKind.ContactLoad &&
            (ulong)ReleaseHoldTicks * substeps < ThresholdAdmission.ContactLoadReleaseSubsteps
            ? AdmissionRefusal.ContactLoadReleaseBelowFloor : null;
    }
}

public static class EdgePolarities
{
    public static bool Selects(EdgePolarity polarity, bool rising) =>
        polarity == EdgePolarity.Both || polarity == (rising ? EdgePolarity.Rising : EdgePolarity.Falling);
}

/// <summary>The admission bounds of thresholds, read by package validation and by the compiled network.</summary>
public static class ThresholdAdmission
{
    /// <summary>The shortest release hold of a threshold over a contact load: a resting body may hop, airborne for less than the game-grade
    /// envelope's Launch window (0.1 s), and such a hop must not release its load.</summary>
    public const float ContactLoadReleaseSeconds = .1f;

    /// <summary>The same window in physical substeps (480 Hz).</summary>
    public const uint ContactLoadReleaseSubsteps = 48;

    public static bool Ordered(ThresholdSense sense, float on, float off, float? rearm)
    {
        if (!float.IsFinite(on) || !float.IsFinite(off) || rearm is { } level && !float.IsFinite(level)) return false;
        return sense == ThresholdSense.AtOrAbove ? off <= on && !(rearm > off) : off >= on && !(rearm < off);
    }
}
