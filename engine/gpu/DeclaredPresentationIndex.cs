using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

/// <summary>One animated value of an installed part: its Animation channel, its part, the part's own binding and the value that the
/// binding starts with.</summary>
internal readonly record struct DeclaredTarget(AnimationTargetId Id, GpuBodyId Owner, int Binding, AnimationProperty Property, float InitialValue);

/// <summary>The installed machine's animated values by channel and by part, and which parts the Animation worker still has to be told are
/// shown or hidden. It is built once for each installed machine: the page's code is interpreted, so a frame may only visit the values that
/// it draws, never every value for every part.</summary>
internal sealed class DeclaredPresentationIndex
{
    private sealed class Part
    {
        public readonly List<DeclaredTarget> Targets = new(4);
        /// <summary>Whether the page shows the part, and what the worker knows. An installation starts with every part shown.</summary>
        public bool Shown = true, Told = true;
    }

    private readonly Dictionary<AnimationTargetId, DeclaredTarget> _targets = new(16);
    private readonly Dictionary<GpuBodyId, Part> _parts = new(16);
    private readonly List<Part> _inOrder = new(16);
    private int _untold;

    /// <summary>How many values and parts have been looked at. A test counts with it what a frame costs.</summary>
    public long Visits { get; private set; }

    public void Install(IEnumerable<DeclaredTarget> targets)
    {
        _targets.Clear(); _parts.Clear(); _inOrder.Clear(); _untold = 0;
        foreach (var target in targets)
        {
            _targets.Add(target.Id, target);
            if (!_parts.TryGetValue(target.Owner, out var part))
            {
                _parts.Add(target.Owner, part = new());
                _inOrder.Add(part);
            }
            part.Targets.Add(target);
        }
    }

    public bool TryTarget(AnimationTargetId id, out DeclaredTarget target) => _targets.TryGetValue(id, out target);

    /// <summary>The part's own values; none for a part that has none.</summary>
    public ReadOnlySpan<DeclaredTarget> Of(GpuBodyId owner)
    {
        if (!_parts.TryGetValue(owner, out var part)) return [];
        Visits += part.Targets.Count;
        return CollectionsMarshal.AsSpan(part.Targets);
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
                (target, shown) = (part.Targets[0], part.Shown);
                return true;
            }
        (target, shown) = (default, false);
        return false;
    }

    public void Tell(GpuBodyId owner, bool shown)
    {
        if (_parts.TryGetValue(owner, out var part)) Set(part, part.Shown, shown);
    }

    /// <summary>A new installation in the worker shows every part again.</summary>
    public void ForgetTold()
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
