using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

/// <summary>The engine's side of the stored islands (Physics Core §5.3, life of an island): which components are set aside at a substep's
/// end, which are released before the pair search, and the contacts the substep's observers read.</summary>
internal sealed partial class WorkshopPhysicsEngine
{
    private readonly RestingIslands _resting;
    private ContactPoint[] _contactSpare = [];
    /// <summary>Per component, by its root body: whether it cannot be stored, and the island being filled for it.</summary>
    private bool[] _unsettled = [];
    private RestingIsland?[] _settling = [];

    /// <summary>Before the substep's first sync: an island named by a wake request (a changed mass or shape, its own or one it rests on) is
    /// released, so its contacts are found again. A request the last committed tick left may name a body another world does not hold.</summary>
    private void ReleaseRequestedIslands()
    {
        for (var i = 0; i < _wakes.Pending.Count; i++)
            if (_allBodies.TryGetValue((int)_wakes.Pending[i].Body, out var body) && body.Resting is { } island) _resting.Release(island);
    }

    /// <summary>After the partition: the substep's contacts gain the returned islands' points and the points of the stored ones that an
    /// observer reads, in the canonical pair order.</summary>
    private void CompleteContacts()
    {
        _contacts.AddRange(_resting.Returned);
        foreach (var island in _resting.Stored) _contacts.AddRange(island.Observed);
        Ordering.Sort(CollectionsMarshal.AsSpan(_contacts), ref _contactSpare, default(ContactPointOrder));
    }

    /// <summary>The substep's last act: sets aside every component whose bodies have all slept one whole substep, so that its impulses no
    /// longer change. One stays that touches a <c>ContactWork</c> that releases on a body at rest, and one with a contact on a face that
    /// belongs to another body than its collider does (a clipped extrusion's cut face): the collider's body is then no part of the
    /// component and may move, so the pair is still searched and the contact would be found a second time.</summary>
    private void StoreSettledIslands()
    {
        var islands = _rowPasses.Islands;
        Scratch(ref _unsettled, _dynamicBodies.Count).Clear();
        var any = false;
        for (var i = 0; i < _dynamicBodies.Count; i++)
        {
            var body = _dynamicBodies[i];
            var settled = body.Asleep && body.SleepSubsteps >= 1 && body.Resting is null;
            any |= settled;
            _unsettled[islands.RootOf(i)] |= !settled;
        }
        if (!any) return;
        var points = _rowAssembler.SortedContacts;
        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            if (ComponentOf(point) is { } root && (_contactWorkReleases.ReleasesAtRest(point) || point.A != point.ColA.Body || point.B != point.ColB.Body))
                _unsettled[root] = true;
        }
        Scratch(ref _settling, _dynamicBodies.Count).Clear();
        for (var i = 0; i < _dynamicBodies.Count; i++)
        {
            var root = islands.RootOf(i);
            if (!_unsettled[root]) (_settling[root] ??= _resting.Take()).Bodies.Add(RestingBody.Of(_dynamicBodies[i]));
        }
        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            if (ComponentOf(point) is not { } root || _settling[root] is not { } island) continue;
            island.Points.Add(point);
            if (Observed(point)) island.Observed.Add(point);
        }
        foreach (var r in _rowTable.Rows)
        {
            if (!SleepRowWatch.IsContact(_rowTable.Key[r].Family)) continue;
            var key = _rowTable.CoSolveKey(r);
            if (key.Length == 0 || _settling[islands.RootOf(_rowBodies.IndexOf(key[0]))] is not { } island) continue;
            island.Rows.Add(r);
            _rowTable.Park(r);
        }
        for (var i = 0; i < _dynamicBodies.Count; i++) if (_settling[i] is { } island) _resting.Add(island);
    }

    /// <summary>The root of the component <paramref name="point"/> belongs to; null when it joins no dynamic body.</summary>
    private int? ComponentOf(ContactPoint point) =>
        BodyEntries.IsDynamic(point.A) ? _rowPasses.Islands.RootOf(point.A.DynamicIndex)
        : BodyEntries.IsDynamic(point.B) ? _rowPasses.Islands.RootOf(point.B.DynamicIndex) : null;

    /// <summary>Whether anything reads <paramref name="point"/> after the solve: a trigger, load, integrity or touch row under one of its
    /// colliders, or a prismatic joint it can press (its drive's, its retention's and its moving-contact reads).</summary>
    private bool Observed(ContactPoint point)
    {
        for (var kind = ContactRowKind.Trigger; kind <= ContactRowKind.Touch; kind++)
            if (kind != ContactRowKind.Work && (_contactRowIndex.Rows(kind, point.ColA.Index).Length > 0 ||
                _contactRowIndex.Rows(kind, point.ColB.Index).Length > 0)) return true;
        foreach (var joint in _joints)
            if (point.A == joint.B || point.B == joint.B ||
                (BodyEntries.IsDynamic(joint.A) && (point.A == joint.A || point.B == joint.A))) return true;
        return false;
    }
}
