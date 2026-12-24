using System;
using System.Buffers.Binary;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

public enum PhysicalStepProfile : uint { Canonical480Hz = 1 }
public enum AnimationCadence : uint { Hz30 = 1, Hz60 = 2, Hz90 = 3, Hz120 = 4 }
public enum PresentationCadence : uint { AdmittedDisplay = 0, Hz30 = 1, Hz60 = 2, Hz90 = 3, Hz120 = 4, Hz144 = 5 }
public enum WorldPlayback : uint { Building, Running, Paused, Completed, Faulted }

public readonly record struct CadenceRevision(ulong Value)
{
    public void Validate() { if (Value == 0) throw new ArgumentOutOfRangeException(nameof(Value)); }
}
public readonly record struct ProjectionEpoch(ulong Value)
{
    public void Validate() { if (Value == 0) throw new ArgumentOutOfRangeException(nameof(Value)); }
}
public readonly record struct PulseOrdinal(ulong Value);

/// <summary>A reduced external scheduling ratio, not a game-value or integration timestep.</summary>
public readonly record struct PulseRate(uint Numerator, uint Denominator)
{
    internal const string NoncanonicalMessage = "Unsupported or noncanonical pulse rate.";

    public void Validate()
    {
        if (!IsCanonical) throw new ArgumentException(NoncanonicalMessage);
    }

    internal bool IsCanonical => Numerator != 0 && Numerator <= 240_000 && Denominator != 0 && Denominator <= 10_000 &&
        Numerator >= 30UL * Denominator && Numerator <= 240UL * Denominator && GreatestCommonDivisor(Numerator, Denominator) == 1;

    private static uint GreatestCommonDivisor(uint left, uint right)
    {
        while (right != 0) { var remainder = left % right; left = right; right = remainder; }
        return left;
    }
}

/// <summary>How long a level's Run lasts, in game seconds. The level declares it; every tick and physical-ordinal limit is derived
/// from it here.</summary>
public readonly record struct RunLength(float Seconds)
{
    /// <summary>The length a new construction starts with. A level, a save and the wire always name their own.</summary>
    public static RunLength Default => new(30f);
    /// <summary>The longest length a level may declare.</summary>
    public static RunLength Maximum => new(300f);

    // The slowest admitted commit: 60 a second, eight physical steps each. Every faster cadence divides it.
    private const float SlowestCommitsPerSecond = 60f;
    private const uint SlowestStepsPerCommit = 8;

    /// <summary>Why this length is not admitted, or null when it is. An absent length reads as zero and is refused.</summary>
    public AdmissionRefusal? Refusal =>
        !float.IsFinite(Seconds) ? AdmissionRefusal.NonFiniteRunLength
        : Seconds <= 0f || Seconds > Maximum.Seconds ? AdmissionRefusal.RunLengthOutsideRange
        : null;

    public void Validate()
    {
        if (Refusal is { } refusal) throw new AdmissionRefusedException(refusal);
    }

    /// <summary>The Run's last physical ordinal: the length rounded up to a whole slowest commit, so a Run ends at the same game time
    /// at every cadence and any admitted length has at least one tick.</summary>
    public ulong PhysicalOrdinalLimit
    {
        get
        {
            Validate();
            return (ulong)MathF.Ceiling(Seconds * SlowestCommitsPerSecond) * SlowestStepsPerCommit;
        }
    }

    public ulong TickLimit(uint physicalStepsPerCommit) => PhysicalOrdinalLimit / physicalStepsPerCommit;

    /// <summary>A goal's hold can be met only when it is shorter than the Run.</summary>
    public bool AdmitsHold(DurationSeconds hold) => hold.Value < Seconds;
}

/// <summary>A level's settings: its cadences and its <see cref="RunLength"/>.</summary>
public readonly record struct WorkshopCadenceSettings(
    SimulationCadence Simulation,
    PhysicalStepProfile Physical,
    AnimationCadence Animation,
    PresentationCadence Presentation,
    PulseRate PresentationRate,
    RunLength RunLength)
{
    public static WorkshopCadenceSettings Default() =>
        new WorkshopCadenceSettings(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz,
            AnimationCadence.Hz60, PresentationCadence.Hz60, new(60, 1), RunLength.Default).Validated();

    /// <summary>Whether two settings differ at most in their level's Run length: a cadence revision identifies the cadence, and the
    /// length is installed with the level.</summary>
    public bool SameCadence(WorkshopCadenceSettings other) => this with { RunLength = other.RunLength } == other;

    public PulseRate SimulationRate => Simulation switch
    {
        SimulationCadence.Hz60 => new(60, 1),
        SimulationCadence.Hz120 => new(120, 1),
        SimulationCadence.Hz240 => new(240, 1),
        _ => throw new InvalidOperationException("Unknown simulation cadence.")
    };

    public PulseRate AnimationRate => Animation switch
    {
        AnimationCadence.Hz30 => new(30, 1),
        AnimationCadence.Hz60 => new(60, 1),
        AnimationCadence.Hz90 => new(90, 1),
        AnimationCadence.Hz120 => new(120, 1),
        _ => throw new InvalidOperationException("Unknown animation cadence.")
    };

    public uint PhysicalStepsPerCommit => Simulation switch
    {
        SimulationCadence.Hz60 => 8,
        SimulationCadence.Hz120 => 4,
        SimulationCadence.Hz240 => 2,
        _ => throw new InvalidOperationException("Unknown simulation cadence.")
    };

    public ulong RunTickLimit => RunLength.TickLimit(PhysicalStepsPerCommit);
    public const uint PhysicalFrequency = 480;

    public void Validate()
    {
        if (Rejection() is { } reason) throw new ArgumentException(reason);
        RunLength.Validate();
    }

    /// <summary>Why these cadences are not admitted, or null when they are: the one rule <see cref="Validate"/> enforces and a
    /// stored save's pre-validation reports as its typed refusal. The Run length's own rule is <see cref="RunLength.Refusal"/>.</summary>
    public string? Rejection()
    {
        if (!ClosedSet.IsDefined(Simulation) || Physical != PhysicalStepProfile.Canonical480Hz ||
            !ClosedSet.IsDefined(Animation) || !ClosedSet.IsDefined(Presentation))
            return "Unsupported cadence selection.";
        if ((ulong)SimulationRate.Numerator * PhysicalStepsPerCommit != PhysicalFrequency)
            return "Physical profile rate is not exactly representable.";
        if (!PresentationRate.IsCanonical) return PulseRate.NoncanonicalMessage;
        var fixedRate = Presentation switch
        {
            PresentationCadence.AdmittedDisplay => PresentationRate,
            PresentationCadence.Hz30 => new PulseRate(30, 1),
            PresentationCadence.Hz60 => new PulseRate(60, 1),
            PresentationCadence.Hz90 => new PulseRate(90, 1),
            PresentationCadence.Hz120 => new PulseRate(120, 1),
            PresentationCadence.Hz144 => new PulseRate(144, 1),
            _ => default,
        };
        return PresentationRate != fixedRate ? "Fixed presentation cadence has a different rate." : null;
    }

    private WorkshopCadenceSettings Validated() { Validate(); return this; }
}

/// <summary>
/// One world projection on the continuously advancing master. Paused world time does not
/// pause autonomous consumers; they continue using the master directly.
/// </summary>
public readonly record struct WorkshopWorldProjection(
    SimulationEpoch WorldGeneration, ProjectionEpoch Epoch, SimulationTick AnchorTick,
    MasterTimeNanoseconds AnchorMaster, WorldPlayback Playback)
{
    public void Validate(WorkshopCadenceSettings settings)
    {
        settings.Validate(); Epoch.Validate(); AnchorMaster.Validate();
        if (WorldGeneration.Value == 0 || !ClosedSet.IsDefined(Playback) || AnchorTick.Value > settings.RunTickLimit ||
            (Playback == WorldPlayback.Building && AnchorTick.Value != 0) ||
            (Playback == WorldPlayback.Completed && AnchorTick.Value != settings.RunTickLimit))
            throw new ArgumentException("Invalid world projection.");
    }


}
