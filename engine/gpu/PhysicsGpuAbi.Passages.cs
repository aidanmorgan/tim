using System;
using System.Collections.Generic;

namespace CuriousContraptions.Gpu;

/// <summary>The passage aperture table (ENGINE-SENSOR-VOLUMES D12–D14): written once at admission, fixed afterwards, and the committed
/// passage state each candidate proposes, checked against the table before it can commit.</summary>
public static partial class PhysicsGpuAbi
{
    /// <summary>The largest crossing speed a passage occurrence reports, the clamp the crossing law applies.</summary>
    public const float PassageSpeedCeiling = 4096f;

    private static void AdmitPassages(Span<byte> data, IPhysicsSceneDeclaration scene)
    {
        if (scene.PassageSensors.IsEmpty) return;
        var layout = Layout(data);
        for (var i = 0; i < scene.PassageSensors.Length; i++)
        {
            var passage = scene.PassageSensors[i];
            var record = data.Slice(layout.PassageOffset(i), PassageBytes);
            U64(record, RecordIdentityOffset, passage.Id.Value); U32(record, PassageFrameOffset, BodySlot(scene, passage.Frame));
            Pose(record, PassagePoseOffset, passage.Pose);
            F32(record, PassageRadiusOffset, passage.Radius.Value); F32(record, PassageRearmOffset, passage.RearmClearance.Value);
            F32(record, PassageMinimumSpeedOffset, passage.MinimumCrossingSpeed.Value);
        }
    }

    /// <summary>The passage row at <paramref name="slot"/> as its declaration, its frame named by the body the slot addresses. A row
    /// with nonzero padding, a frame outside the body table or a value outside its declared domain is refused.</summary>
    public static PassageSensorDeclaration ReadPassage(ReadOnlySpan<byte> data, PhysicsWorldLayout layout, int slot)
    {
        var row = data.Slice(layout.PassageOffset(slot), PassageBytes);
        var frame = R32(row, PassageFrameOffset);
        if (frame >= (uint)layout.Bodies || !AllZero(row[PassageFramePaddingOffset..PassagePoseOffset]) || !AllZero(row[PassagePaddingOffset..]))
            throw new ArgumentException("Passage row names a foreign frame or contains nonzero padding.");
        var declaration = new PassageSensorDeclaration(new(R64(row, RecordIdentityOffset)), new(R64(data, layout.BodyOffset((int)frame))),
            ReadSpatialPose(row, PassagePoseOffset), new(RF(row, PassageRadiusOffset)), new(RF(row, PassageRearmOffset)),
            new(RF(row, PassageMinimumSpeedOffset)));
        declaration.Validate();
        return declaration;
    }

    /// <summary>The passage table is unchanged and admitted, and the candidate's passage state follows from the committed one: an
    /// admitted world proposes none; afterwards every pair and sequence names an admitted aperture, no sequence falls, each aperture's
    /// sequence rises by exactly its occurrences, and every occurrence names its aperture's frame, lies inside the candidate's
    /// ordinals and reaches its aperture's minimum crossing speed. Every pair names a dynamic body of the world other than its
    /// aperture's frame, its passes never fall and rise by exactly its occurrences, and a pair with passes is never dropped.</summary>
    private static void ValidatePassageCandidate(ReadOnlySpan<byte> candidate, ReadOnlySpan<byte> source, PhysicsWorldLayout layout,
        PhysicsInteractionSnapshot after, PhysicsInteractionSnapshot before, bool admission)
    {
        var table = layout.PassagesOffset; var end = table + layout.Passages * PassageBytes;
        if (!candidate[table..end].SequenceEqual(source[table..end])) throw new ArgumentException("Passage declaration changed.");
        // A tick that changed no passage state proposes the committed state itself, with no occurrence: every relation below holds
        // with zero change, and its pairs name bodies whose population and motion the body check holds fixed for the Run.
        if (!admission && ReferenceEquals(after.Passages, before.Passages) && after.Passages.Fired.IsEmpty) return;
        var apertures = new Dictionary<GpuPassageSensorId, PassageSensorDeclaration>(layout.Passages);
        for (var i = 0; i < layout.Passages; i++)
        {
            var passage = ReadPassage(source, layout, i);
            if (!apertures.TryAdd(passage.Id, passage)) throw new ArgumentException("Passage identities must be unique.");
        }
        var proposed = after.Passages;
        if (admission)
        {
            if (proposed.States.Count != 0 || proposed.Sequences.Count != 0 || proposed.Fired.Length != 0)
                throw new ArgumentException("An admitted world has no passage state.");
            return;
        }
        foreach (var key in proposed.States.Keys)
            if (!apertures.ContainsKey(key.Sensor)) throw new ArgumentException("Passage state names a foreign aperture.");
        ValidatePassageSequences(R32(source, HeaderSourceOrdinalOffset), R32(candidate, HeaderSourceOrdinalOffset), apertures, proposed,
            before.Passages);
        ValidatePassagePairs(candidate, layout, apertures, proposed, before.Passages);
    }

    /// <summary>Every occurrence names its aperture's frame, lies inside the candidate's ordinals (<paramref name="first"/>,
    /// <paramref name="last"/>] and reaches its aperture's minimum crossing speed; each aperture's sequence rises by exactly its
    /// occurrences, and no sequence names a foreign aperture.</summary>
    private static void ValidatePassageSequences(uint first, uint last, Dictionary<GpuPassageSensorId, PassageSensorDeclaration> apertures,
        PhysicsPassageState proposed, PhysicsPassageState prior)
    {
        var passes = new Dictionary<GpuPassageSensorId, ulong>(4);
        foreach (var read in proposed.Fired)
        {
            if (!apertures.TryGetValue(read.Id, out var aperture) || aperture.Frame != read.Frame)
                throw new ArgumentException("Passage occurrence names a foreign aperture or frame.");
            if (read.EventOrdinal <= first || read.EventOrdinal > last || read.EventPhase != 0f)
                throw new ArgumentException("Passage occurrence lies outside the candidate's substeps.");
            if (read.Speed.Value < aperture.MinimumCrossingSpeed.Value || read.Speed.Value > PassageSpeedCeiling)
                throw new ArgumentException("Passage occurrence is below its aperture's minimum crossing speed.");
            passes[read.Id] = passes.GetValueOrDefault(read.Id) + 1;
        }
        foreach (var id in apertures.Keys)
        {
            var was = prior.Sequence(id).Value; var next = proposed.Sequence(id).Value;
            if (next < was || next - was != passes.GetValueOrDefault(id))
                throw new ArgumentException("Passage sequence must rise by exactly its occurrences.");
        }
        foreach (var id in proposed.Sequences.Keys)
            if (!apertures.ContainsKey(id)) throw new ArgumentException("Passage sequence names a foreign aperture.");
    }

    /// <summary>Each proposed pair names a dynamic body of the world that is not its aperture's frame; its passes never fall and rise
    /// by exactly the pair's occurrences in the tick; a committed pair with passes is not dropped, and no occurrence names a pair the
    /// candidate drops.</summary>
    private static void ValidatePassagePairs(ReadOnlySpan<byte> candidate, PhysicsWorldLayout layout,
        Dictionary<GpuPassageSensorId, PassageSensorDeclaration> apertures, PhysicsPassageState proposed, PhysicsPassageState prior)
    {
        var occurrences = new Dictionary<PassagePairKey, ulong>(proposed.Fired.Length);
        foreach (var read in proposed.Fired)
        {
            var key = new PassagePairKey(read.Id, read.Body);
            occurrences[key] = occurrences.GetValueOrDefault(key) + 1;
        }
        var slots = new Dictionary<ulong, uint>(proposed.States.Count == 0 ? 0 : layout.Bodies);
        for (var body = 0; proposed.States.Count != 0 && body < layout.Bodies; body++) slots.Add(R64(candidate, layout.BodyOffset(body)), (uint)body);
        foreach (var (key, state) in proposed.States)
        {
            if (!slots.TryGetValue(key.Body.Value, out var slot) || BodyMotion(candidate, slot) != RigidMotionKind.Dynamic ||
                key.Body == apertures[key.Sensor].Frame)
                throw new ArgumentException("Passage state names a body that is not a dynamic participant of its aperture.");
            var passed = prior.States.TryGetValue(key, out var kept) ? kept.PassedCount : 0UL;
            if (state.PassedCount < passed || state.PassedCount - passed != occurrences.GetValueOrDefault(key))
                throw new ArgumentException("Passage passes must rise by exactly the pair's occurrences.");
        }
        foreach (var (key, state) in prior.States)
            if (state.PassedCount != 0 && !proposed.States.ContainsKey(key))
                throw new ArgumentException("A passage pair with passes is never dropped.");
        foreach (var key in occurrences.Keys)
            if (!proposed.States.ContainsKey(key)) throw new ArgumentException("A passage occurrence names a dropped pair.");
    }
}
