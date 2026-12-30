using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

/// <summary>Whether a segment-cast crossing is resolved material or geometry the cast could not resolve (ENGINE-SPATIAL-QUERIES D9).</summary>
internal enum CrossingKind : byte { Material, Unresolved }

/// <summary>One collider a region query found (D8): its slot and whether its material intersects the region or the overlap is unresolved.
/// A clear collider is absent.</summary>
internal readonly record struct RegionHit(int Collider, MaterialQueryResult Result);

/// <summary>One maximal interval of a segment inside a collider's material (D9), clipped to [0, 1] of the segment: the collider's slot,
/// its kind, the entry feature (a box's face 2·axis + (0 for +, 1 for −); a cylinder's side 0, top 1, bottom 2; 0 otherwise), the entry
/// and exit parameters, the outward normal at the entry (zero when the segment starts inside) and whether it starts inside.</summary>
internal readonly record struct SegmentCrossing(int Collider, CrossingKind Kind, int Feature, float Entry, float Exit, Vector3 Normal,
    bool StartsInside);

/// <summary>A batched query's results (D8): one growable item column with each input's start and count, so a batch of any size reuses
/// the same storage and allocates nothing once its columns have grown.</summary>
internal sealed class QueryResults<T>
{
    private T[] _items = new T[16];
    private int[] _start = new int[4];
    private int[] _count = new int[4];

    /// <summary>The inputs answered.</summary>
    public int Inputs { get; private set; }

    /// <summary>The items over every input.</summary>
    public int Count { get; private set; }

    /// <summary>Input <paramref name="input"/>'s items, in the query's canonical order.</summary>
    public ReadOnlySpan<T> Of(int input) => _items.AsSpan(_start[input], _count[input]);

    internal void Clear() => (Inputs, Count) = (0, 0);

    internal void BeginInput()
    {
        if (Inputs == _start.Length)
        {
            Array.Resize(ref _start, 2 * Inputs);
            Array.Resize(ref _count, 2 * Inputs);
        }
        _start[Inputs] = Count;
        _count[Inputs] = 0;
        Inputs++;
    }

    internal void Add(T item)
    {
        if (Count == _items.Length) Array.Resize(ref _items, 2 * Count);
        _items[Count++] = item;
        _count[Inputs - 1]++;
    }

    /// <summary>The current input's items, writable for its canonical sort.</summary>
    internal Span<T> Current => _items.AsSpan(_start[Inputs - 1], _count[Inputs - 1]);
}

/// <summary>The one internal query service every capability uses (DOC §3.3, ENGINE-SPATIAL-QUERIES D8): region, point containment and
/// ordered segment cast, each batched (columns in, <see cref="QueryResults{T}"/> out; a single query is a batch of one), over the index's
/// one box query (<see cref="SpatialIndex.Overlapping"/>), which returns every collider whose tight box overlaps and leaves participation
/// to its caller. Each culls through the <see cref="SpatialIndex"/> trees and then applies its exact predicate, so its result never depends
/// on the trees' shape. Region, containment and cast answer about material, so they see enabled colliders only. Material cull boxes grow
/// by 2 × <see cref="PhysicalTolerance.ContactSeparationMetres"/>, because the material query reports <c>Intersecting</c> within that
/// separation.</summary>
internal sealed class SpatialQueries(SpatialIndex index, MaterialQueryWorkspace material)
{
    private const float Cull = 2f * PhysicalTolerance.ContactSeparationMetres;
    private readonly List<int> _candidates = new(32);

    public SpatialIndex Index { get; } = index;

    /// <summary>Per finite region, every body with an enabled collider whose material intersects it, or whose overlap is unresolved, by
    /// the shared material query's overlap question (<see cref="MaterialSweepQuery.Overlaps"/>), ascending by collider slot. A body found
    /// to intersect is asked about no further, so a thin trim that lies close along the region's wall costs nothing once the body's main
    /// solid is found; the solid kinds are asked first, because they are found in fewer points than the hollow ones.</summary>
    public void Region(ReadOnlySpan<HollowPartner> regions, QueryResults<RegionHit> results, QueryUser user)
    {
        results.Clear();
        var measured = material.SweepPoints;
        foreach (var region in regions)
        {
            results.BeginInput();
            PartnerBounds(region, out var min, out var max);
            _candidates.Clear();
            Index.Overlapping(min - new Vector3(Cull), max + new Vector3(Cull), _candidates, user);
            Ask(region, hollow: false, results);
            Ask(region, hollow: true, results);
            results.Current.Sort(static (a, b) => a.Collider.CompareTo(b.Collider));
        }
        Index.Diagnostics.RecordRegionSweep(material.SweepPoints - measured);
    }

    private void Ask(HollowPartner region, bool hollow, QueryResults<RegionHit> results)
    {
        foreach (var slot in _candidates)
        {
            var collider = Index.Collider(slot)!;
            if (collider.Participation == CollisionParticipation.Disabled || ShapeRoutes.Row(collider.Shape).Hollow != hollow ||
                Found(collider.Body, results.Current)) continue;
            var result = material.OverlapsMaterial(region, WorkshopCollisionKernels.Partner(collider));
            if (result != MaterialQueryResult.Clear) results.Add(new(slot, result));
        }
    }

    private bool Found(SimBody body, ReadOnlySpan<RegionHit> hits)
    {
        foreach (var hit in hits)
            if (hit.Result == MaterialQueryResult.Intersecting && Index.Collider(hit.Collider)!.Body == body) return true;
        return false;
    }

    /// <summary>Per point, every enabled collider whose closed material contains it (its kind's signed distance at most zero; a hollow
    /// kind's bore is not material), ascending by slot.</summary>
    public void Contains(ReadOnlySpan<Vector3> points, QueryResults<int> results, QueryUser user)
    {
        results.Clear();
        foreach (var point in points)
        {
            results.BeginInput();
            _candidates.Clear();
            Index.Overlapping(point - new Vector3(Cull), point + new Vector3(Cull), _candidates, user);
            foreach (var slot in _candidates)
            {
                var collider = Index.Collider(slot)!;
                if (collider.Participation != CollisionParticipation.Disabled && SegmentCrossings.SignedDistance(collider, point) <= 0f)
                    results.Add(slot);
            }
        }
    }

    /// <summary>Per segment, every crossing of an enabled collider's material (D9), ordered by entry parameter, then slot.</summary>
    public void SegmentCast(ReadOnlySpan<(Vector3 From, Vector3 To)> segments, QueryResults<SegmentCrossing> results, QueryUser user)
    {
        results.Clear();
        foreach (var (from, to) in segments)
        {
            results.BeginInput();
            _candidates.Clear();
            Index.Overlapping(Vector3.Min(from, to) - new Vector3(Cull), Vector3.Max(from, to) + new Vector3(Cull), _candidates, user);
            foreach (var slot in _candidates)
            {
                var collider = Index.Collider(slot)!;
                if (collider.Participation != CollisionParticipation.Disabled) SegmentCrossings.Cast(collider, from, to, results);
            }
            results.Current.Sort(static (a, b) => a.Entry != b.Entry ? a.Entry.CompareTo(b.Entry) : a.Collider.CompareTo(b.Collider));
        }
    }

    /// <summary>The box of a finite region's material: its supports along ± each world axis (its kind's geometry row; a plane, which has
    /// no support, is refused there).</summary>
    public static void PartnerBounds(HollowPartner region, out Vector3 min, out Vector3 max)
    {
        min =new(MaterialSupport.Point(region, -Vector3.UnitX).X, MaterialSupport.Point(region, -Vector3.UnitY).Y,
            MaterialSupport.Point(region, -Vector3.UnitZ).Z);
        max = new(MaterialSupport.Point(region, Vector3.UnitX).X, MaterialSupport.Point(region, Vector3.UnitY).Y,
            MaterialSupport.Point(region, Vector3.UnitZ).Z);
    }
}
