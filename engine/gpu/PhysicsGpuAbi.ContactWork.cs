using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>The contact-work and work-occurrence records: admission, read and candidate validation. Every field is named
/// (Story 9.4b, Murdoch-2 R2-F4); <c>WorkshopAbiLiteralScanTests</c> fails on a literal offset in this file.</summary>
public static partial class PhysicsGpuAbi
{
    private static void AdmitContactWorks(Span<byte> data, IPhysicsSceneDeclaration scene)
    {
        for (var i = 0; i < scene.ContactWorks.Length; i++)
        {
            var work = scene.ContactWorks[i]; var record = data.Slice(scene.Layout.GetContactWorkOffset(work.Id), ContactWorkBytes);
            U64(record, RecordIdentityOffset, work.Id.Value); U32(record, ContactWorkOwnerOffset, BodySlot(scene, work.Owner));
            U32(record, ContactWorkTargetKindOffset, (uint)work.Targets.Kind);
            U32(record, ContactWorkNamedTargetOffset, BodyTargets.Named(work.Targets.Kind) ? BodySlot(scene, work.Targets.Body) : NoBody);
            BinaryPrimitives.WriteSingleLittleEndian(record[ContactWorkTargetSpeedOffset..], work.TargetSpeed.Value);
            BinaryPrimitives.WriteSingleLittleEndian(record[ContactWorkAdmissionSpeedOffset..], work.Threshold.Value);
            U32(record, ContactWorkCooldownOffset, work.CooldownPhysicalSteps);
            U32(record, ContactWorkStoreOffset, work.Store is { } store ? (uint)scene.Layout.GetEnergyStoreSlot(store) : NoStore);
        }
    }

    /// <summary>The device-private contact-work ledger of a world: its owners' stores and occurrence rows (Story 9A.23 D9).</summary>
    public static ContactWorkLedger ReadContactWorks(ReadOnlySpan<byte> data, PhysicsInteractionSnapshot interactions)
    {
        if (ReadFailure(data)!=PhysicsFailure.None) throw new ArgumentException("Invalid contact-work read.");
        var layout=Layout(data);
        var count=layout.ContactWorks;
        // Exactly the world's populations; the read owns these arrays (no fixed work or occurrence table, Story 9R.5b).
        var stores=new ContactWorkRead[count];
        var pairs=OrderedWorks(interactions.Works);
        var events=new ContactWorkOccurrence[pairs.Length];
        ReadContactWorkStores(data, layout, stores);
        // Each occurrence's target is found by its identity, not by a scan of the bodies per occurrence.
        var slots=new Dictionary<ulong, uint>(pairs.Length==0 ? 0 : layout.Bodies);
        for (var body=0; pairs.Length!=0 && body<layout.Bodies; body++) slots.Add(R64(data,layout.BodyOffset(body)),(uint)body);
        for (var i=0; i<pairs.Length; i++)
        {
            var value=pairs[i].Value;
            value.Validate();
            if (value.Work.Value>=count || pairs[i].Key.Policy!=stores[(int)value.Work.Value].Id)
                throw new ArgumentException("Occurrence has no owner.");
            var declaration=data.Slice(layout.ContactWorkOffset((int)value.Work.Value),ContactWorkBytes);
            var found=slots.TryGetValue(value.Target.Value, out var target) && BodyMotion(data,target)==RigidMotionKind.Dynamic &&
                MatchesTarget(data, in layout, R32(declaration,ContactWorkTargetKindOffset),R32(declaration,ContactWorkNamedTargetOffset),target);
            if (!found || (value.Sequence!=0 && (value.Collider.Value>=R32(data,HeaderColliderCountOffset) ||
                R32(data,layout.ColliderOffset((int)value.Collider.Value)+ColliderBodyOffset)!=R32(declaration,ContactWorkOwnerOffset) ||
                !AdmittedTime(value.EventOrdinal,value.EventPhase,R32(data,HeaderSourceOrdinalOffset)) || value.ApproachSpeed.Value<RF(declaration,ContactWorkAdmissionSpeedOffset))))
                throw new ArgumentException("Occurrence does not bind its dynamic target, collider or time.");
            events[i]=value;
        }
        return ContactWorkLedger.Adopt(stores,events);
    }

    /// <summary>The occurrence pairs in the ledger's order: by owning work slot, then target body, then policy, a total order over the
    /// unique pair keys. A sorted array, not a LINQ ordering: <c>ThenBy</c> dispatches a generic virtual method, whose runtime cache a
    /// full collection discards, so every check after a collection rebuilt it (ENGINE-SUPPLY-DEMAND run log E12).</summary>
    private static KeyValuePair<WorkPairKey, ContactWorkOccurrence>[] OrderedWorks(ImmutableDictionary<WorkPairKey, ContactWorkOccurrence> works)
    {
        var pairs = new KeyValuePair<WorkPairKey, ContactWorkOccurrence>[works.Count];
        var next = 0;
        foreach (var pair in works) pairs[next++] = pair;
        Array.Sort(pairs, WorkOrder);
        return pairs;
    }

    private static int WorkOrder(KeyValuePair<WorkPairKey, ContactWorkOccurrence> a, KeyValuePair<WorkPairKey, ContactWorkOccurrence> b)
    {
        var order = a.Value.Work.Value.CompareTo(b.Value.Work.Value);
        if (order == 0) order = a.Key.Target.Value.CompareTo(b.Key.Target.Value);
        return order != 0 ? order : a.Key.Policy.Value.CompareTo(b.Key.Policy.Value);
    }

    private static void ReadContactWorkStores(ReadOnlySpan<byte> data, PhysicsWorldLayout layout, ContactWorkRead[] stores)
    {
        for (var i=0; i<stores.Length; i++)
        {
            var record=data.Slice(layout.ContactWorkOffset(i),ContactWorkBytes);
            var owner=R32(record,ContactWorkOwnerOffset);
            var rawPolicy = R32(record,ContactWorkTargetKindOffset);
            if (rawPolicy > byte.MaxValue) throw new ArgumentException("Contact-work target policy exceeds its enum domain.");
            var target=R32(record,ContactWorkNamedTargetOffset);
            var store=R32(record,ContactWorkStoreOffset);
            var bodyCount = (uint)layout.Bodies;
            if (owner >= bodyCount ||
                !TryDecodeTarget(rawPolicy, out _, out var policy) || !AdmitsTargetShape(data, bodyCount, policy, target) ||
                (policy.Named && target == owner) || !ContactWorkDeclaration.AdmitsCooldown(R32(record,ContactWorkCooldownOffset)) ||
                (store != NoStore && store >= layout.EnergyStores) || !AllZero(record[ContactWorkPaddingOffset..]))
                throw new ArgumentException("Invalid contact-work declaration or padding.");
            new ContactSpeed(RF(record,ContactWorkTargetSpeedOffset)).Validate(LinearVelocity.MaximumSpeed);
            new ContactSpeed(RF(record,ContactWorkAdmissionSpeedOffset)).Validate(LinearVelocity.MaximumSpeed);
            if (store == NoStore && RF(record,ContactWorkTargetSpeedOffset) > 0f)
                throw new AdmissionRefusedException(AdmissionRefusal.StorelessWorkWithTargetSpeed);
            stores[i]=new(new(R64(record,RecordIdentityOffset)),new(R64(data,layout.BodyOffset((int)owner))),R32(record,ContactWorkOccurrenceCountOffset),
                store == NoStore ? null : new EnergyStoreId(R64(data, layout.EnergyStoreOffset((int)store))));
        }
    }

    /// <summary>The body table is the first table after the header, so a body row needs no other population.</summary>
    private static RigidMotionKind BodyMotion(ReadOnlySpan<byte> data, uint slot) => slot < R32(data, HeaderBodyCountOffset)
        ? (RigidMotionKind)R32(data, HeaderBytes + checked((int)slot * BodyBytes) + BodyMotionOffset)
        : throw new ArgumentException("A body slot exceeds the world's body table.");

    private static void ValidateContactWorkCandidate(ReadOnlySpan<byte> candidate,ReadOnlySpan<byte> source,SimulationTick expectedTick,
        PhysicsInteractionSnapshot candidateInteractions, PhysicsInteractionSnapshot sourceInteractions)
    {
        var before=ReadContactWorks(source,sourceInteractions); var after=ReadContactWorks(candidate,candidateInteractions);
        after.ValidateAdvance(before);
        after.ValidateReleasedWork(before, new PhysicsEnergyStoreRead(ReadEnergyStores(candidate)),
            new PhysicsEnergyStoreRead(ReadEnergyStores(source)),
            new PhysicsFiniteWorkActuatorRead(ReadFiniteWorkActuators(candidate)), new PhysicsFiniteWorkActuatorRead(ReadFiniteWorkActuators(source)),
            expectedTick.Value == R64(source, HeaderTickOffset) ? [] : ReadAirflowStoreDebits(candidate));
        var layout=Layout(source);
        for (var i=0; i<before.Count; i++)
        {
            var offset=layout.ContactWorkOffset(i);
            if (!source.Slice(offset,ContactWorkDeclarationBytes).SequenceEqual(candidate.Slice(offset,ContactWorkDeclarationBytes)))
                throw new ArgumentException("Contact-work declaration changed.");
        }
        for (var i=0; i<after.OccurrenceCount; i++)
        {
            var current=after.Occurrence(i);
            before.TryOccurrence(current.Work,current.Target,out var previous);
            if (current.Sequence==previous.Sequence) continue;
            var cooldown=R32(source,layout.ContactWorkOffset((int)current.Work.Value)+ContactWorkCooldownOffset);
            if (expectedTick.Value==0 || Before(current.EventOrdinal,current.EventPhase,R32(source,HeaderSourceOrdinalOffset),0f) ||
                (previous.Sequence!=0 && Before(current.EventOrdinal,current.EventPhase,
                    checked(previous.EventOrdinal+cooldown),previous.EventPhase)))
                throw new ArgumentException("Contact work occurred outside this commit or before cooldown.");
        }
    }
}
