using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

/// <summary>The contact rows' substep commit (Sensors §3, ENGINE-CONTACT-OBSERVATIONS): integrity occurrences per (observer, other
/// body) pair. Every read of a row's contacts goes through <see cref="CollectRowContacts"/>, the one seam the contact-row index
/// (G1) replaces.</summary>
internal sealed partial class WorkshopPhysicsEngine
{
    private readonly ContactIntegrity _integrityMeasure = new();
    private readonly List<ContactImpulseSample> _integritySamples = [];
    private readonly List<ContactPoint> _rowContacts = [];
    private readonly List<IntegrityPairKey> _endedPairs = [];
    private int[] _rowColliderSlots = [];
    private int[] _contactStarts = [];
    private int[] _contactsByCollider = [];
    private int[] _contactCursor = [];
    private bool _contactsGrouped;
    private ImmutableDictionary<IntegrityPairKey, IntegrityPairState>.Builder _integrityStates =
        ImmutableDictionary.CreateBuilder<IntegrityPairKey, IntegrityPairState>();

    /// <summary>Opens the contact rows' commit of one substep, after its contacts are final.</summary>
    private void BeginContactRowSubstep() => _contactsGrouped = false;

    /// <summary>The seam (R4): the substep's contact points on any of <paramref name="colliderSlots"/>, each once. On this base it
    /// is backed by one grouping of the substep's contacts by collider slot, built on the first call of a substep.</summary>
    private void CollectRowContacts(ReadOnlySpan<int> colliderSlots, List<ContactPoint> into)
    {
        into.Clear();
        if (!_contactsGrouped) GroupContactsByCollider();
        foreach (var slot in colliderSlots)
            for (var i = _contactStarts[slot]; i < _contactStarts[slot + 1]; i++)
            {
                var contact = _contacts[_contactsByCollider[i]];
                var other = contact.ColA.Index == slot ? contact.ColB.Index : contact.ColA.Index;
                // A point between two of the row's own colliders is not a contact with another body.
                if (colliderSlots.IndexOf(other) < 0) into.Add(contact);
            }
    }

    private void GroupContactsByCollider()
    {
        var colliders = _colliderPool.Count;
        if (_contactStarts.Length < colliders + 1) _contactStarts = new int[colliders + 1];
        if (_contactCursor.Length < colliders) _contactCursor = new int[colliders];
        Array.Clear(_contactStarts, 0, colliders + 1);
        foreach (var contact in _contacts) { _contactStarts[contact.ColA.Index + 1]++; _contactStarts[contact.ColB.Index + 1]++; }
        for (var c = 0; c < colliders; c++) _contactStarts[c + 1] += _contactStarts[c];
        if (_contactsByCollider.Length < 2 * _contacts.Count) _contactsByCollider = new int[2 * _contacts.Count];
        Array.Copy(_contactStarts, _contactCursor, colliders);
        for (var i = 0; i < _contacts.Count; i++)
        {
            _contactsByCollider[_contactCursor[_contacts[i].ColA.Index]++] = i;
            _contactsByCollider[_contactCursor[_contacts[i].ColB.Index]++] = i;
        }
        _contactsGrouped = true;
    }

    /// <summary>The one touch predicate (D6): a point whose gap is within the tolerance, or one that carried normal impulse.</summary>
    private static bool Touching(ContactPoint contact, float tolerance) => contact.Gap <= tolerance || contact.MaxImpulse > 0f;

    private ReadOnlySpan<int> RowColliderSlots(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, uint start, uint count)
    {
        if (_rowColliderSlots.Length < count) _rowColliderSlots = new int[count];
        for (var i = 0; i < count; i++)
            _rowColliderSlots[i] = (int)ReadU32(world, layout.ContactRowColliderOffset((int)(start + i)) + PhysicsGpuAbi.ContactRowColliderSlotOffset);
        return _rowColliderSlots.AsSpan(0, (int)count);
    }

    /// <summary>Integrity occurrences of one substep. Each observer measures each other body against its threshold (D7); an armed pair
    /// that exceeds it publishes the observer's next occurrence, and stays published until its touch ends (D6). The first occurrence
    /// sets the observer Broken, keeps its time for goals, and opens its outlet when it names one.</summary>
    private void CommitIntegrity(Span<byte> world, PhysicsWorldLayout layout, uint ordinal)
    {
        for (var i = 0; i < layout.IntegrityObservers; i++)
        {
            var row = world.Slice(layout.IntegrityObserverOffset(i), PhysicsGpuAbi.IntegrityObserverBytes);
            var observer = new IntegrityObservationId(BinaryPrimitives.ReadUInt64LittleEndian(row));
            var owner = (int)ReadU32(row, PhysicsGpuAbi.IntegrityOwnerOffset);
            CollectRowContacts(RowColliderSlots(world, layout, ReadU32(row, PhysicsGpuAbi.IntegrityColliderStartOffset),
                ReadU32(row, PhysicsGpuAbi.IntegrityColliderCountOffset)), _rowContacts);
            if (_rowContacts.Count == 0) continue;
            _integritySamples.Clear();
            foreach (var contact in _rowContacts)
            {
                var other = contact.ColA.BodySlot == owner ? contact.ColB : contact.ColA;
                var key = new IntegrityPairKey(observer, new(other.Body.Id));
                if (Touching(contact, 0f) && _integrityStates.TryGetValue(key, out var published))
                    _integrityStates[key] = published with { LastTouch = ordinal };
                _integritySamples.Add(new(key.Other, other.StressConcentration, -contact.RelVel, contact.LambdaN));
            }
            var threshold = ReadF32(row, PhysicsGpuAbi.IntegrityThresholdOffset);
            foreach (var measure in _integrityMeasure.Measure(CollectionsMarshal.AsSpan(_integritySamples),
                ReadF32(row, PhysicsGpuAbi.IntegritySpeedOffset)))
            {
                var key = new IntegrityPairKey(observer, measure.Other);
                if (!ContactIntegrity.Ruptures(measure.Impulse, threshold) || _integrityStates.ContainsKey(key)) continue;
                var number = checked(ReadU32(row, PhysicsGpuAbi.IntegrityCountOffset) + 1);
                WriteU32(row, PhysicsGpuAbi.IntegrityCountOffset, number);
                _integrityStates[key] = new(number, ordinal, ordinal);
                if (number != 1) continue;
                WriteU32(row, PhysicsGpuAbi.IntegrityPhaseOffset, (uint)IntegrityPhase.Broken);
                WriteU32(row, PhysicsGpuAbi.IntegrityOrdinalOffset, ordinal);
                WriteF32(row, PhysicsGpuAbi.IntegrityEventPhaseOffset, 0);
                var store = ReadU32(row, PhysicsGpuAbi.IntegrityStoreOffset);
                if (store != PhysicsGpuAbi.NoStore)
                    WriteU32(world, layout.GasStoreOffset((int)store) + PhysicsGpuAbi.GasOutletOffset, (uint)GasOutletPhase.Open);
            }
        }
    }

    /// <summary>At the tick boundary, every published integrity pair whose touch has ended re-arms (D6).</summary>
    private void ExpireContactRowPairs(uint boundaryOrdinal)
    {
        _endedPairs.Clear();
        foreach (var (key, state) in _integrityStates)
            if (ContactTouchRule.Ended(state.LastTouch, boundaryOrdinal)) _endedPairs.Add(key);
        foreach (var key in _endedPairs) _integrityStates.Remove(key);
    }
}
