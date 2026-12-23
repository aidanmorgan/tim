using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

/// <summary>The contact rows (Sensors §3, ENGINE-CONTACT-OBSERVATIONS): triggers, contact loads, integrity occurrences per (observer,
/// other body) pair and touches per (touch row, other body) pair, on a static or dynamic owner. Each tick's decode enters every row in
/// the one contact-row index (<see cref="ContactRowIndex"/>); each substep's single pass over its contacts reads only the rows under
/// each contact's two colliders (<see cref="DispatchContactRows"/>), and each row path reads only the contacts delivered to it.</summary>
internal sealed partial class WorkshopPhysicsEngine
{
    /// <summary>One contact delivered to one contact row: the row's kind and slot, the contact's index among the substep's contacts and
    /// whether the row's collider is the contact's A side.</summary>
    private readonly record struct RowHit(ContactRowKind Kind, int Row, int Contact, bool OwnerIsA);

    private const int ContactRowKinds = (int)ContactRowKind.Touch + 1;
    private readonly ContactRowIndex _contactRowIndex = new();
    private readonly List<RowHit> _rowHits = new(64);
    private readonly int[] _hitStart = new int[ContactRowKinds + 1];
    private ContactRowTarget[] _triggerTargets = new ContactRowTarget[4];
    private ContactRowTarget[] _touchTargets = new ContactRowTarget[4];
    private readonly Dictionary<ContactTouchId, int> _touchSlots = new();
    private readonly ContactIntegrity _integrityMeasure = new();
    private readonly List<ContactImpulseSample> _integritySamples = [];
    private readonly List<IntegrityPairKey> _endedPairs = [];
    private readonly List<TouchPairKey> _endedTouches = [];
    private ImmutableDictionary<IntegrityPairKey, IntegrityPairState>.Builder _integrityStates =
        ImmutableDictionary.CreateBuilder<IntegrityPairKey, IntegrityPairState>();
    private ImmutableDictionary<TouchPairKey, TouchPairState>.Builder _touchStates =
        ImmutableDictionary.CreateBuilder<TouchPairKey, TouchPairState>();

    /// <summary>The tick's contact-row decode (D1), after the spatial decode's body → collider ranges: a trigger or work under every
    /// collider of its owner, a load row under its supporting colliders, an integrity observer or touch row under its collider set; and
    /// each selector-bearing row's target route, and each touch row's slot by its identity.</summary>
    private void DecodeContactRows(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        _contactRowIndex.Begin(layout.Colliders);
        Array.Resize(ref _triggerTargets, Math.Max(_triggerTargets.Length, layout.Triggers));
        for (var t = 0; t < layout.Triggers; t++)
        {
            var offset = layout.TriggerOffset(t);
            foreach (var collider in Spatial.BodyColliders((int)ReadU32(world, offset + PhysicsGpuAbi.TriggerOwnerOffset)))
                _contactRowIndex.Add(ContactRowKind.Trigger, collider, t);
            _triggerTargets[t] = new(PhysicsGpuAbi.TargetRoute(ReadU32(world, offset + PhysicsGpuAbi.TriggerTargetKindOffset)),
                ReadU32(world, offset + PhysicsGpuAbi.TriggerNamedTargetOffset), _targetClasses);
        }
        for (var w = 0; w < layout.ContactWorks; w++)
            foreach (var collider in Spatial.BodyColliders((int)ReadU32(world, layout.ContactWorkOffset(w) + PhysicsGpuAbi.ContactWorkOwnerOffset)))
                _contactRowIndex.Add(ContactRowKind.Work, collider, w);
        for (var c = 0; c < layout.Colliders; c++)
        {
            var load = ReadU32(world, layout.ColliderOffset(c) + PhysicsGpuAbi.ColliderContactLoadOffset);
            if (load != 0) _contactRowIndex.Add(ContactRowKind.Load, c, (int)load - 1);
        }
        for (var i = 0; i < layout.IntegrityObservers; i++)
        {
            var row = world.Slice(layout.IntegrityObserverOffset(i), PhysicsGpuAbi.IntegrityObserverBytes);
            AddColliderSet(world, layout, ContactRowKind.Integrity, i, ReadU32(row, PhysicsGpuAbi.IntegrityColliderStartOffset),
                ReadU32(row, PhysicsGpuAbi.IntegrityColliderCountOffset));
        }
        Array.Resize(ref _touchTargets, Math.Max(_touchTargets.Length, layout.ContactTouches));
        _touchSlots.Clear();
        for (var i = 0; i < layout.ContactTouches; i++)
        {
            var row = world.Slice(layout.ContactTouchOffset(i), PhysicsGpuAbi.ContactTouchBytes);
            _touchSlots.Add(new(BinaryPrimitives.ReadUInt64LittleEndian(row)), i);
            AddColliderSet(world, layout, ContactRowKind.Touch, i, ReadU32(row, PhysicsGpuAbi.ContactTouchColliderStartOffset),
                ReadU32(row, PhysicsGpuAbi.ContactTouchColliderCountOffset));
            _touchTargets[i] = new(PhysicsGpuAbi.TargetRoute(ReadU32(row, PhysicsGpuAbi.ContactTouchTargetKindOffset)),
                ReadU32(row, PhysicsGpuAbi.ContactTouchNamedTargetOffset), _targetClasses);
        }
        _contactRowIndex.Build();
    }

    private void AddColliderSet(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, ContactRowKind kind, int row, uint start, uint count)
    {
        for (var i = 0; i < count; i++)
            _contactRowIndex.Add(kind, (int)ReadU32(world, layout.ContactRowColliderOffset((int)(start + i)) + PhysicsGpuAbi.ContactRowColliderSlotOffset), row);
    }

    /// <summary>The substep's one pass over its final contacts (D1): each contact reads the triggers (only when it carried normal
    /// impulse), loads, integrity observers and touch rows entered under its two colliders, and is delivered to each such row once,
    /// unless both its colliders carry the row (a point between two of the row's own colliders is not a contact with another body).
    /// The deliveries are then ordered by kind, row and contact, so each row reads its contacts in the substep's contact order.</summary>
    private void DispatchContactRows()
    {
        _rowHits.Clear();
        for (var i = 0; i < _contacts.Count; i++)
        {
            var contact = _contacts[i];
            for (var kind = ContactRowKind.Trigger; kind <= ContactRowKind.Touch; kind++)
            {
                if (kind == ContactRowKind.Work || (kind == ContactRowKind.Trigger && contact.MaxImpulse <= 0f)) continue;
                var onA = _contactRowIndex.Rows(kind, contact.ColA.Index);
                var onB = _contactRowIndex.Rows(kind, contact.ColB.Index);
                var delivered = _rowHits.Count;
                foreach (var row in onA)
                    if (!onB.Contains(row)) _rowHits.Add(new(kind, row, i, true));
                foreach (var row in onB)
                    if (!onA.Contains(row)) _rowHits.Add(new(kind, row, i, false));
                RowDiagnostics.RecordRowVisit(kind, onA.Length + onB.Length, _rowHits.Count - delivered);
            }
        }
        var hits = CollectionsMarshal.AsSpan(_rowHits);
        hits.Sort(static (x, y) => x.Kind != y.Kind ? x.Kind.CompareTo(y.Kind) : x.Row != y.Row ? x.Row.CompareTo(y.Row) : x.Contact.CompareTo(y.Contact));
        Array.Clear(_hitStart);
        foreach (var hit in hits) _hitStart[(int)hit.Kind + 1]++;
        for (var k = 0; k < ContactRowKinds; k++) _hitStart[k + 1] += _hitStart[k];
    }

    /// <summary>The substep's deliveries to rows of <paramref name="kind"/>, ordered by row and then contact.</summary>
    private ReadOnlySpan<RowHit> Hits(ContactRowKind kind) =>
        CollectionsMarshal.AsSpan(_rowHits)[_hitStart[(int)kind].._hitStart[(int)kind + 1]];

    /// <summary>The end of the run of <paramref name="hits"/> on the row of <paramref name="hits"/>[<paramref name="start"/>].</summary>
    private static int RowEnd(ReadOnlySpan<RowHit> hits, int start)
    {
        var end = start + 1;
        while (end < hits.Length && hits[end].Row == hits[start].Row) end++;
        return end;
    }

    /// <summary>The one touch predicate (D6): a point whose gap at the substep's end is within the tolerance, or one that carried normal
    /// impulse. A speculative point the solve stops short of its face does not touch; one it closes does, whatever share of the
    /// impulse the solver's order gave it.</summary>
    private static bool Touching(ContactPoint contact, float tolerance) => contact.EndGap <= tolerance || contact.MaxImpulse > 0f;

    /// <summary>Each trigger a contact delivered to it fires this substep: the first contact, in contact order, that carried impulse
    /// with a target the trigger admits at or above its threshold (<see cref="ContactQualification"/>). A <c>ContactWork</c>'s release
    /// is L4's (<see cref="ContactWorkReleases"/>), never this observation's.</summary>
    private void CommitTriggers(Span<byte> span, PhysicsWorldLayout layout, uint sourceOrdinal, int substep)
    {
        foreach (var hit in Hits(ContactRowKind.Trigger))
        {
            var offset = layout.TriggerOffset(hit.Row);
            if (ReadU32(span, offset + PhysicsGpuAbi.TriggerCountOffset) != 0) continue;
            var contact = _contacts[hit.Contact];
            var (owner, target) = hit.OwnerIsA ? (contact.ColA, contact.B) : (contact.ColB, contact.A);
            var approach = -contact.RelVel;
            if (!ContactQualification.Admits(_triggerTargets[hit.Row], owner.BodySlot, target) ||
                !ContactQualification.Reaches(approach, ReadF32(span, offset + PhysicsGpuAbi.TriggerThresholdOffset))) continue;
            WriteU32(span, offset + PhysicsGpuAbi.TriggerCountOffset, 1);
            WriteU32(span, offset + PhysicsGpuAbi.TriggerColliderOffset, (uint)owner.Index);
            WriteU32(span, offset + PhysicsGpuAbi.TriggerOrdinalOffset, sourceOrdinal + (uint)substep + 1);
            WriteF32(span, offset + PhysicsGpuAbi.TriggerPhaseOffset, 0f);
            WriteF32(span, offset + PhysicsGpuAbi.TriggerApproachOffset, approach);
            WriteU32(span, offset + PhysicsGpuAbi.TriggerBodyOffset, (uint)target.BodySlot);
        }
    }

    /// <summary>Each contact-load row's mass this substep through ContactLoadSensorTracker, from the contacts delivered to it, each seen
    /// from the row's frame side against a dynamic body, and keeps each row's maximum qualifying mass (Story 9R.4 D2).</summary>
    private void MeasureContactLoads(ReadOnlySpan<ContactLoadSensorDeclaration> rows, ReadOnlySpan<int> frames, Span<float> maximum)
    {
        var hits = Hits(ContactRowKind.Load);
        for (var start = 0; start < hits.Length;)
        {
            var end = RowEnd(hits, start);
            var row = hits[start].Row;
            _loadRowContacts.Clear();
            foreach (var hit in hits[start..end])
            {
                var c = _contacts[hit.Contact];
                // ContactPoint.Normal points from B toward A.
                var (frameSide, other, towardOther) = hit.OwnerIsA ? (c.ColA, c.B, -c.Normal) : (c.ColB, c.A, c.Normal);
                if (other.Motion != RigidMotionKind.Dynamic) continue;
                _loadRowContacts.Add(new(new(frameSide.Body.Id), new(frameSide.Id), new(other.Id), other.Mass, c.Point, towardOther, c.Gap, c.MaxImpulse > 0f));
            }
            _ = Scratch(ref _loadCounted, _loadRowContacts.Count);
            var frame = _allBodies[frames[row]];
            maximum[row] = MathF.Max(maximum[row], ContactLoadSensorTracker.Measure(rows[row], frame.Position, frame.Rotation,
                CollectionsMarshal.AsSpan(_loadRowContacts), _loadCounted));
            start = end;
        }
    }

    /// <summary>Integrity occurrences of one substep. Each observer measures each other body against its threshold (D7); an armed pair
    /// that exceeds it publishes the observer's next occurrence, and stays published until its touch ends (D6). The first occurrence
    /// sets the observer Broken, keeps its time for goals, and opens its outlet when it names one. A <see cref="IntegrityRepeat.Once"/>
    /// observer publishes one occurrence per Run: when several bodies exceed its threshold in its first rupturing substep, the body with
    /// the largest measure ruptures it, the lowest body identity on a tie (coordinator ruling N1, 20 December 2026).</summary>
    private void CommitIntegrity(Span<byte> world, PhysicsWorldLayout layout, uint ordinal)
    {
        var hits = Hits(ContactRowKind.Integrity);
        for (var start = 0; start < hits.Length;)
        {
            var end = RowEnd(hits, start);
            var row = world.Slice(layout.IntegrityObserverOffset(hits[start].Row), PhysicsGpuAbi.IntegrityObserverBytes);
            var observer = new IntegrityObservationId(BinaryPrimitives.ReadUInt64LittleEndian(row));
            _integritySamples.Clear();
            foreach (var hit in hits[start..end])
            {
                var contact = _contacts[hit.Contact];
                // The other body is the one taking the contact, as for every contact row (a clipped extrusion's cut face is its
                // support's); the concentration is the other collider's.
                var (other, otherCollider) = hit.OwnerIsA ? (contact.B, contact.ColB) : (contact.A, contact.ColA);
                var key = new IntegrityPairKey(observer, new(other.Id));
                var touching = Touching(contact, 0f);
                if (touching && _integrityStates.TryGetValue(key, out var published))
                    _integrityStates[key] = published with { LastTouch = ordinal };
                _integritySamples.Add(new(key.Other, otherCollider.StressConcentration, -contact.RelVel, contact.LambdaN, touching));
            }
            start = end;
            var once = (IntegrityRepeat)ReadU32(row, PhysicsGpuAbi.IntegrityRepeatOffset) == IntegrityRepeat.Once;
            if (once && ReadU32(row, PhysicsGpuAbi.IntegrityCountOffset) != 0) continue;
            var threshold = ReadF32(row, PhysicsGpuAbi.IntegrityThresholdOffset);
            var measures = _integrityMeasure.Measure(CollectionsMarshal.AsSpan(_integritySamples),
                ReadF32(row, PhysicsGpuAbi.IntegritySpeedOffset));
            var strongest = -1;
            for (var m = 0; m < measures.Length; m++)
            {
                if (!ContactIntegrity.Ruptures(measures[m].Impulse, threshold) ||
                    _integrityStates.ContainsKey(new(observer, measures[m].Other))) continue;
                if (!once) { PublishIntegrity(world, layout, row, new(observer, measures[m].Other), ordinal); continue; }
                // Measures ascend by body identity, so a strictly larger one alone displaces the strongest so far.
                if (strongest < 0 || measures[m].Impulse > measures[strongest].Impulse) strongest = m;
            }
            if (strongest >= 0) PublishIntegrity(world, layout, row, new(observer, measures[strongest].Other), ordinal);
        }
    }

    /// <summary>Publishes observer <paramref name="row"/>'s next occurrence for <paramref name="key"/>'s pair at substep
    /// <paramref name="ordinal"/>. The first sets the observer Broken, keeps its time for goals, and opens its outlet when it names one.</summary>
    private void PublishIntegrity(Span<byte> world, PhysicsWorldLayout layout, Span<byte> row, IntegrityPairKey key, uint ordinal)
    {
        var number = checked(ReadU32(row, PhysicsGpuAbi.IntegrityCountOffset) + 1);
        WriteU32(row, PhysicsGpuAbi.IntegrityCountOffset, number);
        _integrityStates[key] = new(number, ordinal, ordinal);
        if (number != 1) return;
        WriteU32(row, PhysicsGpuAbi.IntegrityPhaseOffset, (uint)IntegrityPhase.Broken);
        WriteU32(row, PhysicsGpuAbi.IntegrityOrdinalOffset, ordinal);
        WriteF32(row, PhysicsGpuAbi.IntegrityEventPhaseOffset, 0);
        var store = ReadU32(row, PhysicsGpuAbi.IntegrityStoreOffset);
        if (store != PhysicsGpuAbi.NoStore)
            WriteU32(world, layout.GasStoreOffset((int)store) + PhysicsGpuAbi.GasOutletOffset, (uint)GasOutletPhase.Open);
    }

    /// <summary>Touches of one substep (D6). A body the row admits that touches the owner's colliders begins the row's next touch
    /// unless its pair is already touching; either way the pair's last touching substep becomes this one.</summary>
    private void CommitTouches(Span<byte> world, PhysicsWorldLayout layout, uint ordinal)
    {
        var hits = Hits(ContactRowKind.Touch);
        for (var start = 0; start < hits.Length;)
        {
            var end = RowEnd(hits, start);
            var slot = hits[start].Row;
            var row = world.Slice(layout.ContactTouchOffset(slot), PhysicsGpuAbi.ContactTouchBytes);
            var touch = new ContactTouchId(BinaryPrimitives.ReadUInt64LittleEndian(row));
            var owner = (int)ReadU32(row, PhysicsGpuAbi.ContactTouchOwnerOffset);
            var tolerance = ReadF32(row, PhysicsGpuAbi.ContactTouchToleranceOffset);
            foreach (var hit in hits[start..end])
            {
                var contact = _contacts[hit.Contact];
                var other = hit.OwnerIsA ? contact.B : contact.A;
                if (!Touching(contact, tolerance) || !ContactQualification.Admits(_touchTargets[slot], owner, other)) continue;
                var key = new TouchPairKey(touch, new(other.Id));
                if (_touchStates.TryGetValue(key, out var open)) { _touchStates[key] = open with { LastTouch = ordinal }; continue; }
                var number = checked(ReadU32(row, PhysicsGpuAbi.ContactTouchBeginCountOffset) + 1);
                WriteU32(row, PhysicsGpuAbi.ContactTouchBeginCountOffset, number);
                _touchStates[key] = new(number, ordinal, ordinal);
            }
            start = end;
        }
    }

    /// <summary>At the tick boundary, every published integrity pair whose touch has ended re-arms, and every touch that has ended
    /// closes and counts on its row, found by its identity in the tick's decode (D6).</summary>
    private void ExpireContactRowPairs(Span<byte> world, PhysicsWorldLayout layout, uint boundaryOrdinal)
    {
        _endedPairs.Clear();
        foreach (var (key, state) in _integrityStates)
            if (ContactTouchRule.Ended(state.LastTouch, boundaryOrdinal)) _endedPairs.Add(key);
        foreach (var key in _endedPairs) _integrityStates.Remove(key);
        _endedTouches.Clear();
        foreach (var (key, state) in _touchStates)
            if (ContactTouchRule.Ended(state.LastTouch, boundaryOrdinal)) _endedTouches.Add(key);
        foreach (var key in _endedTouches)
        {
            _touchStates.Remove(key);
            if (!_touchSlots.TryGetValue(key.Row, out var slot))
                throw new InvalidOperationException("An open touch names no touch row of this tick's decode.");
            var row = world.Slice(layout.ContactTouchOffset(slot), PhysicsGpuAbi.ContactTouchBytes);
            WriteU32(row, PhysicsGpuAbi.ContactTouchEndCountOffset, checked(ReadU32(row, PhysicsGpuAbi.ContactTouchEndCountOffset) + 1));
        }
    }
}
