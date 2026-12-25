using System;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

/// <summary>One animated value of an installed part: its Animation channel, its part, the part's own binding and the value that the
/// binding starts with.</summary>
internal readonly record struct DeclaredTarget(AnimationTargetId Id, GpuBodyId Owner, int Binding, AnimationProperty Property, float InitialValue);

/// <summary>The installed machine's animated values, by channel and by part, and which parts the Animation worker still has to be told are
/// shown or hidden. It is built once for each installed machine: a frame may only visit the values that it draws, never every value for
/// every part.</summary>
internal sealed class DeclaredPresentationIndex
{
    private sealed class Part(DeclaredTarget first)
    {
        /// <summary>The value that names the part to the worker, which applies a visibility change to the whole part.</summary>
        public readonly DeclaredTarget First = first;
        /// <summary>The part's values of the batch that they were placed from.</summary>
        public readonly List<DeclaredPresentationSample> Drawn = new(4);
        public AnimationChannelBatch? DrawnFrom;
        /// <summary>Whether the page shows the part, and what the worker was told. The worker starts each new world with every part shown.</summary>
        public bool Shown = true, Told = true;
    }

    private readonly Dictionary<AnimationTargetId, (DeclaredTarget Target, Part Part)> _values = new(16);
    private readonly Dictionary<GpuBodyId, Part> _parts = new(16);
    private readonly List<Part> _inOrder = new(16);
    private AnimationChannelBatch? _placed;
    private int _untold;

    /// <summary>How many values and parts have been looked at one after another, so that a test can count what a whole frame costs.</summary>
    public long Visits { get; private set; }

    public void Install(IEnumerable<DeclaredTarget> targets)
    {
        _values.Clear(); _parts.Clear(); _inOrder.Clear(); _placed = null; _untold = 0;
        foreach (var target in targets)
        {
            if (!_parts.TryGetValue(target.Owner, out var part))
            {
                _parts.Add(target.Owner, part = new(target));
                _inOrder.Add(part);
            }
            _values.Add(target.Id, (target, part));
        }
    }

    /// <summary>The values that a batch of channels has for one part; none while the part is hidden. The first part that is asked for
    /// places the whole batch, each value with its own part, and the others find theirs there.</summary>
    public IReadOnlyList<DeclaredPresentationSample> Of(GpuBodyId owner, AnimationChannelBatch batch, IAnimationCodec codec)
    {
        if (!_parts.TryGetValue(owner, out var part) || !part.Shown) return [];
        if (!ReferenceEquals(batch, _placed)) Place(batch, codec);
        return ReferenceEquals(part.DrawnFrom, batch) ? part.Drawn : [];
    }

    private void Place(AnimationChannelBatch batch, IAnimationCodec codec)
    {
        foreach (var channel in batch.Channels)
        {
            Visits++;
            if (!_values.TryGetValue(channel.Target, out var value) || channel.Property != value.Target.Property)
                throw new ArgumentException("A world's channel has no declared target.");
            var (target, part) = value;
            if (!ReferenceEquals(part.DrawnFrom, batch)) { part.Drawn.Clear(); part.DrawnFrom = batch; }
            part.Drawn.Add(new(target.Id, target.Owner, target.Binding, codec.Value(channel.Property, channel.Value)));
        }
        _placed = batch;
    }

    public void Show(GpuBodyId owner, bool shown)
    {
        if (_parts.TryGetValue(owner, out var part)) Set(part, shown, part.Told);
    }

    /// <summary>The first part whose change the worker has not been told.</summary>
    public bool TryUntold(out DeclaredTarget target, out bool shown)
    {
        if (_untold > 0)
            foreach (var part in _inOrder)
            {
                Visits++;
                if (part.Shown == part.Told) continue;
                (target, shown) = (part.First, part.Shown);
                return true;
            }
        (target, shown) = (default, false);
        return false;
    }

    public void Tell(GpuBodyId owner, bool shown)
    {
        if (_parts.TryGetValue(owner, out var part)) Set(part, part.Shown, shown);
    }

    /// <summary>The worker has built its presentation anew for another world, so it shows every part. For the same world and scene it
    /// keeps its presentation, and with it what it was told.</summary>
    public void BeginWorld()
    {
        foreach (var part in _inOrder) Set(part, part.Shown, told: true);
    }

    private void Set(Part part, bool shown, bool told)
    {
        if (part.Shown != part.Told) _untold--;
        (part.Shown, part.Told) = (shown, told);
        if (shown != told) _untold++;
    }
}
