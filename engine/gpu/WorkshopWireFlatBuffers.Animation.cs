using System;
using System.Collections.Immutable;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Wire;
using Google.FlatBuffers;
using AnimationProperty = CuriousContraptions.Presentation.AnimationProperty;

namespace CuriousContraptions.Gpu;

public static partial class WorkshopWireFlatBuffers
{
    public static byte[] EncodeChannels(AnimationChannelBatch batch)
    {
        Validate(batch);
        var builder = new FlatBufferBuilder(128 + batch.Channels.Length * 24);
        var identity = new byte[RuntimeSessionId.ByteLength];
        batch.Session.WriteTo(identity);
        var session = Wire.AnimationChannelBatch.CreateSessionVector(builder, identity);
        Wire.AnimationChannelBatch.StartChannelsVector(builder, batch.Channels.Length);
        for (var i = batch.Channels.Length - 1; i >= 0; i--)
        {
            var channel = batch.Channels[i];
            AnimationChannelRecord.CreateAnimationChannelRecord(builder, channel.Target.Value, channel.Generation, (int)channel.Property, channel.Value);
        }
        var channels = builder.EndVector();
        var root = Wire.AnimationChannelBatch.CreateAnimationChannelBatch(builder, session, batch.World.Value, batch.Moment.Ordinal, batch.Moment.Phase, channels);
        builder.FinishSizePrefixed(root.Value, FileIdentifier(WireRootIdentifier.AnimationChannelBatch));
        return builder.SizedByteArray();
    }

    public static AnimationChannelBatch DecodeChannels(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var root = Wire.AnimationChannelBatch.GetRootAsAnimationChannelBatch(
                OpenFrame(bytes, WireRootIdentifier.AnimationChannelBatch, AnimationChannelBatchVerify.Verify));
            var channels = ImmutableArray.CreateBuilder<AnimationChannelValue>(root.ChannelsLength);
            for (var i = 0; i < root.ChannelsLength; i++)
            {
                var channel = root.Channels(i) ?? throw new ArgumentException("Missing animation channel.");
                channels.Add(new(new(channel.Target), channel.Generation, (AnimationProperty)channel.Property, channel.Value));
            }
            var batch = new AnimationChannelBatch(RuntimeSessionCodec.Read(root.GetSessionArray()), new(root.World),
                new(root.Moment, root.Phase), channels.MoveToImmutable());
            Validate(batch);
            return batch;
        }
        catch (ArgumentException error)
        { throw new WireFaultException(WireFaultReason.OutOfRange, "Invalid animation channels.", error); }
    }

    private static void Validate(AnimationChannelBatch batch)
    {
        batch.Session.Validate();
        if (batch.Channels.IsDefault) throw new ArgumentException("An animation batch needs its channels.");
        foreach (var channel in batch.Channels)
        {
            if (channel.Target.Value == 0 || !WorkshopAnimationWire.IsChannel(channel.Property) || !float.IsFinite(channel.Value))
                throw new ArgumentException("Invalid animation channel.");
            _ = WorkshopAnimationWire.Value(channel.Property, channel.Value);
        }
    }
}
