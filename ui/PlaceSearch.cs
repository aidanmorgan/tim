using System;

namespace CuriousContraptions;

/// <summary>Which pointer's place is looked for while a part in hand follows the pointer. A search that takes several frames is finished
/// before the newest pointer is asked, and those between are left out: begun anew at every movement it would never end. Where the answers
/// stay away too long the part goes with the pointer unjudged, until the place at the newest pointer is known.</summary>
internal sealed class PlaceSearch
{
    /// <summary>The longest that a part in hand stands still under a moving pointer: a longer stop looks like a hung page.</summary>
    private static readonly TimeSpan LongestStill = TimeSpan.FromMilliseconds(200);
    private PointedSurface? _underWay, _newest;
    /// <summary>When the wait for the next answer began.</summary>
    private long? _since;

    /// <summary>The time that a player waits, however long the frames are.</summary>
    public TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>Whether a pointer still waits for its answer.</summary>
    public bool Open => _newest is not null;
    /// <summary>Where the pointer is, while the part goes with it unjudged.</summary>
    public PointedSurface? Unjudged { get; private set; }
    /// <summary>Whether a click or a release waits for the place at its own pointer.</summary>
    public bool Finishing { get; private set; }

    public void PointAt(PointedSurface pointed)
    {
        _newest = pointed;
        _since ??= Clock.GetTimestamp();
        if (Unjudged is not null) Unjudged = pointed;
    }

    /// <summary>Leaves out the search under way for a click or a release, which waits for the place at the newest pointer: until it is known
    /// the part is there unjudged.</summary>
    public void Finish() => (_underWay, Finishing) = (null, true);

    public void Stop() => (_underWay, _newest, Unjudged, _since, Finishing) = (null, null, null, null, false);

    /// <summary>Goes on with the search for one frame: the answer to show, or null while there is none.</summary>
    public ComposedPlacement? Continue(Func<PointedSurface, ComposedPlacement?> search)
    {
        if (_newest is not { } newest || _since is not { } since) return null;
        var at = _underWay ?? newest;
        var found = search(at);
        _underWay = found is null ? at : null;
        if (found is not null && at == newest) (_newest, Finishing) = (null, false);
        // A part that already went on with the pointer does not go back to an older place.
        if (found is not null && (Unjudged is null || at == newest))
        {
            (Unjudged, _since) = (null, Open ? Clock.GetTimestamp() : null);
            return found;
        }
        if (Finishing || Clock.GetElapsedTime(since) >= LongestStill) Unjudged = newest;
        return null;
    }
}
