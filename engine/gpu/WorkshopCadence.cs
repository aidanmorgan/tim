using System;
using System.Buffers.Binary;

namespace CuriousContraptions.Gpu;

/// <summary>Absolute ordinal arithmetic. No rounded period is accumulated.</summary>
public static class WorkshopPulse
{
    public const long NanosecondsPerSecond = 1_000_000_000;

    public static PulseOrdinal Due(PulseRate rate, MasterTimeNanoseconds elapsed)
    {
        rate.Validate(); elapsed.Validate();
        var numerator = checked((Int128)elapsed.Value * rate.Numerator);
        var denominator = checked((Int128)NanosecondsPerSecond * rate.Denominator);
        return new(checked((ulong)(numerator / denominator)));
    }

    /// <summary>Earliest integral timestamp at which the exact rational pulse is due.</summary>
    public static MasterTimeNanoseconds Deadline(PulseRate rate, PulseOrdinal ordinal)
    {
        rate.Validate();
        var numerator = checked((Int128)ordinal.Value * NanosecondsPerSecond * rate.Denominator);
        var denominator = (Int128)rate.Numerator;
        var ceiling = numerator / denominator + (numerator % denominator == 0 ? 0 : 1);
        return new(checked((long)ceiling));
    }

    /// <summary>The first pulse after an installation. Each consumer keeps its own floor (<see cref="InstalledFloor"/>) and never
    /// repeats a pulse across installations.</summary>
    public static PulseOrdinal FirstAfter(PulseRate rate, MasterTimeNanoseconds installedAt)
    {
        installedAt.Validate();
        return new(checked(Due(rate, installedAt).Value + 1));
    }

    /// <summary>A consumer's pulse floor when it commits an installation at <paramref name="rate"/>: the pulse due at the later of
    /// the installation and <paramref name="appliedAt"/>, the master time of the last moment the consumer applied. The consumer
    /// carries that moment, never a converted ordinal, so a cadence change (or several with nothing applied between) neither
    /// freezes the consumer nor applies a moment twice.</summary>
    public static PulseOrdinal InstalledFloor(PulseRate rate, MasterTimeNanoseconds installedAt, MasterTimeNanoseconds appliedAt)
    {
        installedAt.Validate(); appliedAt.Validate();
        return Due(rate, new(Math.Max(installedAt.Value, appliedAt.Value)));
    }

    public static MasterTimeNanoseconds FromNative(MonotonicNanoseconds native,
        MonotonicNanoseconds masterOrigin)
    {
        native.Validate(); masterOrigin.Validate();
        if (native.Value < masterOrigin.Value)
            throw new ArgumentException("Native time precedes the admitted master origin.");
        return new(checked(native.Value - masterOrigin.Value));
    }
}

public static class WorkshopProjection
{
    public static SimulationTick DueTick(this WorkshopWorldProjection projection, WorkshopCadenceSettings settings, MasterTimeNanoseconds now)
    {
        projection.Validate(settings); now.Validate();
        if (now.Value < projection.AnchorMaster.Value) throw new ArgumentException("Master time precedes the projection anchor.");
        if (projection.Playback != WorldPlayback.Running) return projection.AnchorTick;
        var due = WorkshopPulse.Due(settings.SimulationRate, new(now.Value - projection.AnchorMaster.Value));
        var remaining = settings.RunTickLimit - projection.AnchorTick.Value;
        return new(projection.AnchorTick.Value + Math.Min(due.Value, remaining));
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

