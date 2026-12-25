using System;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>The page's animation channels of one world, one batch for each moment that the Animation worker has evaluated
/// (ENGINE-ONE-TICK). The page draws the batch of the moment that it draws the bodies at, so both always show the same time.</summary>
public sealed class WorkshopChannelFrames
{
    /// <summary>The page never draws further behind the newest tick than this, so older batches are of no use: a fifth of a second.</summary>
    private const uint LongestDelaySteps = PhysicalTime.Frequency / 5;
    private readonly List<AnimationChannelBatch> _batches = new(32);
    private SimulationEpoch _world;

    /// <summary>From here on this world's channels are drawn. Each worker installs on its own, so its first batches may be here already.</summary>
    public void Install(SimulationEpoch world)
    {
        if (world.Value < _world.Value) throw new ArgumentException("An earlier world cannot be installed again.");
        _world = world;
        _batches.RemoveAll(batch => batch.World.Value < world.Value);
    }

    /// <summary>Keeps a batch of the installed world or of a later one. One of an earlier world was still under way when that world ended.</summary>
    public void Add(AnimationChannelBatch batch)
    {
        if (batch.World.Value < _world.Value) return;
        if (_batches.Count > 0 && _batches[^1] is var newest)
        {
            if (batch.World.Value < newest.World.Value || batch.World == newest.World && batch.Moment < newest.Moment)
                throw new ArgumentException("Animation channels arrived out of order.");
            // The same moment again: a part was shown or hidden, or an installation starts from the moment at which the last one stood.
            if (batch.World == newest.World && batch.Moment == newest.Moment) _batches.RemoveAt(_batches.Count - 1);
        }
        _batches.Add(batch);
        while (_batches.Count > 2 && _batches[1].World == batch.World && batch.Moment.Ordinal - _batches[1].Moment.Ordinal > LongestDelaySteps)
            _batches.RemoveAt(0);
    }

    /// <summary>The installed world's newest batch that is not later than the drawn moment. The batches before it are not needed again.</summary>
    public AnimationChannelBatch? At(PhysicalTime drawn)
    {
        while (_batches.Count > 1 && Reached(_batches[1])) _batches.RemoveAt(0);
        return _batches.Count > 0 && Reached(_batches[0]) ? _batches[0] : null;

        bool Reached(AnimationChannelBatch batch) => batch.World == _world && batch.Moment <= drawn;
    }
}
