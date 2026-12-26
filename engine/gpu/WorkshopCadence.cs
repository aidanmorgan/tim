using CuriousContraptions.Abstractions;
using System;
using System.Buffers.Binary;

namespace CuriousContraptions.Gpu;

/// <summary>Absolute ordinal arithmetic. No rounded period is accumulated.</summary>
public static class WorkshopPulse
{
    public const long NanosecondsPerSecond = 1_000_000_000;

    public static PulseOrdinal Due(PulseRate rate, ElapsedNanoseconds elapsed)
    {
        rate.Validate(); elapsed.Validate();
        var numerator = checked((Int128)elapsed.Value * rate.Numerator);
        var denominator = checked((Int128)NanosecondsPerSecond * rate.Denominator);
        return new(checked((ulong)(numerator / denominator)));
    }

    /// <summary>The first whole nanosecond at which the exact rational pulse is due.</summary>
    public static ElapsedNanoseconds Deadline(PulseRate rate, PulseOrdinal ordinal)
    {
        rate.Validate();
        var numerator = checked((Int128)ordinal.Value * NanosecondsPerSecond * rate.Denominator);
        var denominator = (Int128)rate.Numerator;
        var ceiling = numerator / denominator + (numerator % denominator == 0 ? 0 : 1);
        return new(checked((long)ceiling));
    }
}

/// <summary>When the ticks of a run that goes on are due, on the Simulation's own clock: the tick it goes on from and the moment that tick
/// counts from. A run that falls far behind gives time up: that moment moves, and no tick is skipped.</summary>
public readonly record struct WorkshopRunClock(SimulationTick From, MonotonicNanoseconds Start)
{
    /// <summary>A run that is later than this gives time up instead of trying to make all of it good.</summary>
    public const long LatenessLimitNanoseconds = 100_000_000;
    /// <summary>The lateness that is left then, four ticks at 120 Hz: the run still has work to make good, and the limit is not reached
    /// again at once.</summary>
    public const long LatenessKeptNanoseconds = 33_333_334;

    public SimulationTick DueTick(WorkshopCadenceSettings settings, MonotonicNanoseconds now)
    {
        var due = WorkshopPulse.Due(settings.SimulationRate, now.Since(Start)).Value;
        return new(From.Value + Math.Min(due, settings.RunTickLimit - From.Value));
    }

    /// <summary>The same run once its lateness is judged at <paramref name="now"/>.</summary>
    public WorkshopRunClock WithoutLateTime(WorkshopCadenceSettings settings, SimulationTick committed, MonotonicNanoseconds now)
    {
        var done = WorkshopPulse.Deadline(settings.SimulationRate, new(checked(committed.Value - From.Value)));
        var late = checked(now.Since(Start).Value - done.Value);
        return late > LatenessLimitNanoseconds ? this with { Start = new(Start.Value + late - LatenessKeptNanoseconds) } : this;
    }
}

/// <summary>The sole current settings encoding. Noncanonical values and reserved bytes reject.</summary>
public static class WorkshopCadenceWire
{
    public const int ByteLength = 32;

    public static void Write(WorkshopCadenceSettings settings, Span<byte> destination)
    {
        settings.Validate();
        if (destination.Length != ByteLength) throw new ArgumentException("Invalid settings length.");
        destination.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(destination, (uint)settings.Simulation);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[4..], (uint)settings.Physical);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[8..], (uint)settings.Animation);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[12..], (uint)settings.Presentation);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[16..], settings.PresentationRate.Numerator);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[20..], settings.PresentationRate.Denominator);
        BinaryPrimitives.WriteSingleLittleEndian(destination[24..], settings.RunLength.Seconds);
    }

    /// <summary>Six u32 fields, the f32 Run length and 4 zero padding bytes (one bundle, one schema). Enum ranges, the canonical
    /// ratio and the Run length are checked by <see cref="WorkshopCadenceSettings.Validate"/>.</summary>
    public static WorkshopCadenceSettings Read(ReadOnlySpan<byte> source)
    {
        if (source.Length != ByteLength || BinaryPrimitives.ReadUInt32LittleEndian(source[28..]) != 0)
            throw new ArgumentException("Unsupported settings shape.");
        var settings = new WorkshopCadenceSettings(
            (SimulationCadence)BinaryPrimitives.ReadUInt32LittleEndian(source),
            (PhysicalStepProfile)BinaryPrimitives.ReadUInt32LittleEndian(source[4..]),
            (AnimationCadence)BinaryPrimitives.ReadUInt32LittleEndian(source[8..]),
            (PresentationCadence)BinaryPrimitives.ReadUInt32LittleEndian(source[12..]),
            new(BinaryPrimitives.ReadUInt32LittleEndian(source[16..]),
                BinaryPrimitives.ReadUInt32LittleEndian(source[20..])),
            new(BinaryPrimitives.ReadSingleLittleEndian(source[24..])));
        settings.Validate();
        return settings;
    }
}
