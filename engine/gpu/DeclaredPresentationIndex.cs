using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

/// <summary>One animated value of an installed part: its Animation channel, its part, the part's own binding and the value that the
/// binding starts with.</summary>
internal readonly record struct DeclaredTarget(AnimationTargetId Id, GpuBodyId Owner, int Binding, AnimationProperty Property, float InitialValue);

/// <summary>One animated value of an installed part and its samples that no frame has drawn yet.</summary>
internal sealed class DeclaredValue(DeclaredTarget target)
{
    public DeclaredTarget Target { get; } = target;
    public ChannelSamples Waiting { get; } = new();
}

/// <summary>One animation channel's samples in the order of their times. The one that is due stays shown until the next one is due,
/// so a channel moves with every frame wherever the frames fall between the worker's pulses, and however far the page's clock is off
/// within its mapping.</summary>
internal sealed class ChannelSamples
{
    private readonly List<WorkshopAnimationSample> _samples = new(4);
    public WorkshopAnimationSample? Newest => _samples.Count > 0 ? _samples[^1] : null;
    public void Clear() => _samples.Clear();

    /// <summary>While no frame comes, samples wait no longer than the poses' own stale limit. That bounds the queue: one sample that
    /// is due, and those of the 50 ms before the newest.</summary>
    public void Add(WorkshopAnimationSample sample)
    {
        _samples.Add(sample);
        while (_samples.Count > 1 && _samples[1].AppliedAt.Value <= sample.AppliedAt.Value - WorkshopPoseHistory.StaleNanoseconds) _samples.RemoveAt(0);
    }

    /// <summary>The newest sample whose time the frame has reached.</summary>
    public bool TryDue(MasterTimeNanoseconds frame, out WorkshopAnimationSample sample)
    {
        while (_samples.Count > 1 && _samples[1].AppliedAt.Value <= frame.Value) _samples.RemoveAt(0);
        sample = _samples.Count > 0 ? _samples[0] : default;
        return _samples.Count > 0 && sample.AppliedAt.Value <= frame.Value;
    }

    /// <summary>The due sample is applied and not needed again.</summary>
    public void RemoveDue() => _samples.RemoveAt(0);
}

/// <summary>The installed machine's animated values and their waiting samples, by channel and by part, and which parts the Animation
/// worker still has to be told are shown or hidden. It is built once for each installed machine: the page's code is interpreted, so a
/// frame may only visit the values that it draws, never every value for every part.</summary>
internal sealed class DeclaredPresentationIndex
{
    private sealed class Part
    {
        public readonly List<DeclaredValue> Values = new(4);
        /// <summary>Whether the page shows the part, and what the worker was told. The worker starts each new world with every part shown.</summary>
        public bool Shown = true, Told = true;
    }

    private readonly Dictionary<AnimationTargetId, DeclaredValue> _values = new(16);
    private readonly Dictionary<GpuBodyId, Part> _parts = new(16);
    private readonly List<Part> _inOrder = new(16);
    private int _untold;

    /// <summary>How many values and parts have been looked at. The samples can be reached only through a counted value, so a test counts
    /// with it what a whole frame costs.</summary>
    public long Visits { get; private set; }

    public void Install(IEnumerable<DeclaredTarget> targets)
    {
        _values.Clear(); _parts.Clear(); _inOrder.Clear(); _untold = 0;
        foreach (var target in targets)
        {
            var value = new DeclaredValue(target);
            _values.Add(target.Id, value);
            if (!_parts.TryGetValue(target.Owner, out var part))
            {
                _parts.Add(target.Owner, part = new());
                _inOrder.Add(part);
            }
            part.Values.Add(value);
        }
    }

    public bool TryValue(AnimationTargetId id, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out DeclaredValue? value)
    {
        Visits++;
        return _values.TryGetValue(id, out value);
    }

    /// <summary>The part's own values; none for a part that has none.</summary>
    public ReadOnlySpan<DeclaredValue> Of(GpuBodyId owner)
    {
        if (!_parts.TryGetValue(owner, out var part)) return [];
        Visits += part.Values.Count;
        return CollectionsMarshal.AsSpan(part.Values);
    }

    /// <summary>A new schedule's samples replace every one that still waits.</summary>
    public void ClearWaiting()
    {
        foreach (var value in _values.Values)
        {
            Visits++;
            value.Waiting.Clear();
        }
    }

    public bool IsShown(GpuBodyId owner) => !_parts.TryGetValue(owner, out var part) || part.Shown;

    public void Show(GpuBodyId owner, bool shown)
    {
        if (_parts.TryGetValue(owner, out var part)) Set(part, shown, part.Told);
    }

    /// <summary>The first part whose change the worker has not been told, named by its first value: the worker applies it to the whole
    /// part.</summary>
    public bool TryUntold(out DeclaredTarget target, out bool shown)
    {
        if (_untold > 0)
            foreach (var part in _inOrder)
            {
                Visits++;
                if (part.Shown == part.Told) continue;
                (target, shown) = (part.Values[0].Target, part.Shown);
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
