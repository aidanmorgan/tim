using System;

namespace CuriousContraptions;

/// <summary>Which pointer's place is looked for while a part in hand follows the pointer. A search that takes several frames is finished
/// before the newest pointer is asked, and those between are left out: begun anew at every movement it would never end. Where the answers
/// stay away too long the part goes with the pointer unjudged, until the place at the newest pointer is known.</summary>
internal sealed class PlaceSearch
{
    /// <summary>The longest that a part in hand stands still under a moving pointer (s): a longer stop looks like a hung page.</summary>
    private const float LongestStill = .2f;
    private PointedSurface? _underWay, _newest;
    private float _waited;

    /// <summary>Whether a pointer still waits for its answer.</summary>
    public bool Open => _newest is not null;
    /// <summary>Where the pointer is, while the part goes with it unjudged.</summary>
    public PointedSurface? Unjudged { get; private set; }

    public void PointAt(PointedSurface pointed)
    {
        _newest = pointed;
        if (Unjudged is not null) Unjudged = pointed;
    }

    /// <summary>Leaves out the search under way, for a release, which waits for the place at the newest pointer.</summary>
    public void OnlyNewest() => _underWay = null;

    public void Stop() => (_underWay, _newest, Unjudged, _waited) = (null, null, null, 0f);

    /// <summary>Goes on with the search for one frame of <paramref name="seconds"/>: the answer to show, or null while there is none.</summary>
    public ComposedPlacement? Continue(Func<PointedSurface, ComposedPlacement?> search, float seconds)
    {
        if (_newest is not { } newest) return null;
        var at = _underWay ?? newest;
        var found = search(at);
        _underWay = found is null ? at : null;
        if (found is not null && at == newest) _newest = null;
        // A part that already went on with the pointer does not go back to an older place.
        if (found is not null && (Unjudged is null || at == newest))
        {
            (Unjudged, _waited) = (null, 0f);
            return found;
        }
        _waited += seconds;
        if (_waited >= LongestStill) Unjudged = newest;
        return null;
    }
}
