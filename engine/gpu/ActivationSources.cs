using CuriousContraptions.Abstractions;
using System;

namespace CuriousContraptions.Gpu;

/// <summary>Admits one tick's physical reads as the pulses of the nodes that read them. Every read is matched to its node, its order and
/// its cause before the network evaluates anything; a replayed read of a sticky source pulses nothing.</summary>
internal sealed class ActivationSources(ActivationGraph graph, ActivationOrigins origins)
{
    public void Contacts(ReadOnlySpan<ContactTriggerRead> events, ActivationWork work, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        for (var i = 0; i < events.Length; i++)
        {
            var item = events[i];
            var slot = graph.SensorSlot(ActivationSensor.Contact, item.Id.Value);
            if (slot < 0 || item.OccurrenceCount > 1) throw new ArgumentException("Unowned contact occurrence.");
            for (var j = 0; j < i; j++) if (events[j].Id == item.Id)
                throw new ArgumentException("Duplicate contact occurrence batch.");
            if (item.OccurrenceCount == 0) continue;
            var time = new ActivationTime(item.EventOrdinal, item.EventPhase);
            var pulse = new ActivationOccurrence(ActivationOccurrenceKind.Contact, graph.Nodes[slot].Id, time,
                new(new(item.Id.Value), item.Target, item.Collider, time, item.ApproachSpeed, ActivationCauseKind.Physical));
            RequireArrived(pulse, end, "Future contact occurrence.");
            var latch = work.Values[slot];
            var replay = latch.Phase == ActivationPhase.Latched;
            if (replay && (time < latch.Occurrence.Time || time == latch.Occurrence.Time && pulse != latch.Occurrence))
                throw new ArgumentException("Stale or changed occurrence.");
            if (item.Owner != graph.Nodes[slot].Owner) throw new ArgumentException("Activation cause differs from the declared contact.");
            origins.Validate(pulse, slot, scene);
            if (!replay) work.Arrive(slot, pulse);
        }
    }

    /// <summary>Every orientation node is read each tick: a missing read would silently leave its owner unlatched. A fired sensor is
    /// sticky within its world, so the committed latch and the read must agree exactly.</summary>
    public void Orientations(ReadOnlySpan<OrientationSensorRead> reads, ActivationWork work, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        for (var slot = 0; slot < graph.Nodes.Length; slot++)
        {
            if (graph.Routes[slot].Sensor != ActivationSensor.Orientation) continue;
            var found = false;
            foreach (var read in reads) if (read.Id == graph.Nodes[slot].Sensor) found = true;
            if (!found) throw new ArgumentException("Orientation sensor read is missing.");
        }
        for (var i = 0; i < reads.Length; i++)
        {
            var item = reads[i];
            var slot = graph.SensorSlot(ActivationSensor.Orientation, item.Id.Value);
            if (slot < 0 || !ClosedSet.IsDefined(item.Phase)) throw new ArgumentException("Unowned orientation occurrence.");
            for (var j = 0; j < i; j++) if (reads[j].Id == item.Id)
                throw new ArgumentException("Duplicate orientation occurrence batch.");
            var latch = work.Values[slot];
            var replay = latch.Phase == ActivationPhase.Latched;
            if (item.Phase == OrientationSensorPhase.Armed)
            {
                if (replay) throw new ArgumentException("Orientation sensor regressed.");
                continue;
            }
            var time = new ActivationTime(item.EventOrdinal, item.EventPhase);
            var pulse = new ActivationOccurrence(ActivationOccurrenceKind.Orientation, graph.Nodes[slot].Id, time,
                new(new(item.Id.Value), item.Body, item.Collider, time, new(0f), ActivationCauseKind.Physical));
            RequireArrived(pulse, end, "Future orientation occurrence.");
            if (replay && latch.Occurrence != pulse) throw new ArgumentException("Changed orientation occurrence.");
            origins.Validate(pulse, slot, scene);
            if (!replay) work.Arrive(slot, pulse);
        }
    }

    public void Passages(ReadOnlySpan<PassageSensorRead> passages, PhysicsMemoryRead committed, ActivationWork work, ActivationTime end,
        IPhysicsSceneDeclaration scene)
    {
        foreach (var item in passages)
        {
            var slot = graph.SensorSlot(ActivationSensor.Passage, item.Id.Value);
            if (slot < 0 || !ClosedSet.IsDefined(item.Phase)) throw new ArgumentException("Unowned passage occurrence.");
            if (item.Phase != PassageSensorPhase.Fired || item.Sequence.Value == 0 || !PassageFrameMatches(scene, item))
                throw new ArgumentException("Invalid passage occurrence identity.");
            var time = new ActivationTime(item.EventOrdinal, item.EventPhase);
            var pulse = new ActivationOccurrence(ActivationOccurrenceKind.Passage, graph.Nodes[slot].Id, time,
                new(new(item.Id.Value), item.Body, item.Collider, time, new(item.Speed.Value), ActivationCauseKind.Physical));
            RequireArrived(pulse, end, "Future passage occurrence.");
            var row = graph.MemorySlot(slot);
            var prior = work.Rows[row];
            var replay = item.Sequence == prior.PassageSequence;
            if (replay && pulse != prior.Dispatched) throw new ArgumentException("Changed passage replay.");
            if (!replay && IsStalePassage(pulse, item.Sequence, prior, work.Values[slot].Occurrence, committed[row]))
                throw new ArgumentException("Stale, gapped or duplicate passage occurrence.");
            origins.Validate(pulse, slot, scene);
            if (replay) continue;
            work.Rows[row] = prior with { Dispatched = pulse, PassageSequence = item.Sequence };
            work.Arrive(slot, pulse);
        }
    }

    /// <summary>The occurrence names its aperture's declared frame body in the physics scene.</summary>
    private static bool PassageFrameMatches(IPhysicsSceneDeclaration scene, PassageSensorRead item)
    {
        foreach (var sensor in scene.PassageSensors)
            if (sensor.Id == item.Id) return sensor.Frame == item.Frame;
        return false;
    }

    /// <summary>A pass must carry the next number, fall no earlier than the pass before it, and repeat no pass the aperture is known to
    /// have made: its first, its latest, or the latest committed one. Within one tick's batch, passes at one time ascend by body and
    /// collider; a pass committed in an earlier tick may share the time with a later batch in any order.</summary>
    private static bool IsStalePassage(ActivationOccurrence pulse, PassageSequence sequence, ActivationMemory prior,
        ActivationOccurrence first, ActivationMemory committed) =>
        prior.PassageSequence.Value == ulong.MaxValue || sequence.Value != prior.PassageSequence.Value + 1 ||
        prior.Dispatched != default && pulse.Time < prior.Dispatched.Time ||
        SamePass(first, pulse) || SamePass(prior.Dispatched, pulse) || SamePass(committed.Dispatched, pulse) ||
        prior.PassageSequence != committed.PassageSequence && pulse.Time == prior.Dispatched.Time && ComparePasses(pulse, prior.Dispatched) < 0;

    private static bool SamePass(ActivationOccurrence known, ActivationOccurrence pulse) =>
        known.Kind == ActivationOccurrenceKind.Passage && known.Emitter == pulse.Emitter && ComparePasses(known, pulse) == 0;

    private static int ComparePasses(ActivationOccurrence first, ActivationOccurrence second) =>
        PassageSensorRead.CompareWithinAperture(first.Time, first.Cause.Body, first.Cause.Collider,
            second.Time, second.Cause.Body, second.Cause.Collider);

    /// <summary>One pulse per integrity occurrence an integrity node names, at this tick's boundary (D4): the previous tick committed the
    /// occurrence, so the pulse follows its cause by one tick. An observer with no node publishes only its record. Each node counts its
    /// pulses this Run; an occurrence must carry the next number, so a gapped or repeated read is refused.</summary>
    public void Integrity(ReadOnlySpan<IntegrityOccurrenceRead> occurrences, ActivationWork work, ActivationTime end,
        IPhysicsSceneDeclaration scene)
    {
        foreach (var item in occurrences)
        {
            var slot = graph.SensorSlot(ActivationSensor.Integrity, item.Observer.Value);
            if (slot < 0) continue;
            if (item.Ordinal > end.Ordinal - graph.Substeps || item.Ordinal + 2 * graph.Substeps <= end.Ordinal)
                throw new ArgumentException("Integrity occurrence is not the previous tick's.");
            var pulse = new ActivationOccurrence(ActivationOccurrenceKind.Integrity, graph.Nodes[slot].Id, end,
                new(new(item.Observer.Value), item.Other, ActivationOrigins.StrikerCollider(scene, item.Other), new(item.Ordinal, 0f),
                    default, ActivationCauseKind.Physical));
            RequireArrived(pulse, end, "Future integrity occurrence.");
            var row = graph.MemorySlot(slot);
            var prior = work.Rows[row];
            if (item.Number != prior.Count + 1) throw new ArgumentException("Stale or gapped integrity occurrence.");
            origins.Validate(pulse, slot, scene);
            work.Rows[row] = prior with { Count = item.Number, Dispatched = pulse };
            work.Arrive(slot, pulse);
        }
    }

    private static void RequireArrived(in ActivationOccurrence occurrence, ActivationTime end, string future)
    {
        occurrence.Validate();
        if (occurrence.Time > end) throw new ArgumentException(future);
    }
}
