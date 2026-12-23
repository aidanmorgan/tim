using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

public static partial class PhysicsGpuAbi
{
    /// <summary>A stored target kind is defined when it fits the enum's byte and has a <see cref="BodyTargets"/> row; the row is
    /// returned so a per-tick reader looks it up once.</summary>
    private static bool TryDecodeTarget(uint raw, out BodyTargetKind kind, [MaybeNullWhen(false)] out BodyTargetRoute route)
    {
        route = null;
        kind = raw <= byte.MaxValue && BodyTargets.TryGet((BodyTargetKind)raw, out route) ? (BodyTargetKind)raw : default;
        return route is not null;
    }

    /// <summary>A row's stored target argument has its kind's shape: a body slot within the bodies when the kind names one, a class
    /// set slot within the world's sets when it selects by class, and <see cref="NoBody"/> otherwise.</summary>
    private static bool HasTargetArgumentShape(ReadOnlySpan<byte> data, uint bodyCount, BodyTargetRoute route, uint argument) =>
        route.Named ? argument < bodyCount : route.Classes ? argument < R32(data, HeaderTargetClassSetCountOffset) : argument == NoBody;

    private static bool AdmitsTargetShape(ReadOnlySpan<byte> data, uint bodyCount, BodyTargetRoute route, uint argument) =>
        HasTargetArgumentShape(data, bodyCount, route, argument) && (!route.Named || BodyMotion(data, argument) == RigidMotionKind.Dynamic);

    private static BodyTargetKind ValidateTargetPolicy(ReadOnlySpan<byte> data, uint bodyCount, uint rawKind, uint argument)
    {
        if (!TryDecodeTarget(rawKind, out var kind, out var route) || !AdmitsTargetShape(data, bodyCount, route, argument))
            throw new ArgumentException("Target policy does not name admitted dynamic bodies.");
        return kind;
    }

    /// <summary>The target argument a row stores for <paramref name="targets"/>: the named body's slot, the class set's slot, or
    /// <see cref="NoBody"/>.</summary>
    private static uint TargetArgument(IPhysicsSceneDeclaration scene, BodyTargetSet targets)
    {
        if (!BodyTargets.TryGet(targets.Kind, out var route)) throw new ArgumentException("Undefined body target kind.");
        if (route.Named) return BodySlot(scene, targets.Body);
        if (!route.Classes) return NoBody;
        var sets = scene.TargetClassSets;
        for (var set = 0; set < sets.Length; set++)
            if (sets[set] == targets.Classes) return (uint)set;
        throw new ArgumentException("A class target set is absent from its scene.");
    }

    /// <summary>The target set a stored kind and argument declare, read back from the world: the named body's identity, or the class
    /// set's mask.</summary>
    private static BodyTargetSet ReadTargetSet(ReadOnlySpan<byte> data, PhysicsWorldLayout layout, BodyTargetKind kind, uint argument)
    {
        var route = TargetRoute((uint)kind);
        if (route.Named) return new(kind, new(R64(data, layout.BodyOffset((int)argument))));
        if (!route.Classes) return new(kind, default);
        var set = new uint[layout.TargetClassWords];
        ReadClassWords(data, layout.TargetClassSetOffset((int)argument), set);
        return new(kind, default, new TargetMask(set));
    }

    private static void ReadClassWords(ReadOnlySpan<byte> data, int offset, Span<uint> words)
    {
        for (var i = 0; i < words.Length; i++) words[i] = R32(data, offset + i * sizeof(uint));
    }

    /// <summary>Decodes raw target policy and checks membership in the supplied world's body table. Membership is dynamic bodies
    /// only, so a policy naming a static body matches nothing; whether a family admits such a policy is its declaration's rule. The
    /// kind's row is looked up once and read by the argument shape and membership checks.</summary>
    public static bool MatchesTarget(ReadOnlySpan<byte> data, in PhysicsWorldLayout layout, uint rawKind, uint argument, uint body)
    {
        if (data.Length < HeaderBytes || (uint)layout.Bodies != R32(data, HeaderBodyCountOffset) ||
            (uint)layout.Bodies > (uint)((data.Length - HeaderBytes) / BodyBytes))
            throw new ArgumentException("Target layout does not match the world's body table.");
        if (!TryDecodeTarget(rawKind, out _, out var route) || !HasTargetArgumentShape(data, (uint)layout.Bodies, route, argument))
            throw new ArgumentException("Target policy does not name admitted bodies.");
        return ReadTargetMembership(data, in layout, route, argument, body).Matches;
    }

    private static (bool SlotAdmitted, bool Matches, GpuBodyId Id) ReadTargetMembership(
        ReadOnlySpan<byte> data, in PhysicsWorldLayout layout, BodyTargetRoute route, uint argument, uint body)
    {
        if (body >= layout.Bodies || BodyMotion(data, body) != RigidMotionKind.Dynamic) return (false, false, default);
        var slotAdmitted = !route.Named || body == argument;
        var id = new GpuBodyId(R64(data, layout.BodyOffset((int)body) + RecordIdentityOffset));
        if (!route.Classes) return (slotAdmitted, TargetAdmits(route, argument, body, RigidMotionKind.Dynamic, id, default, default), id);
        // The set's and the body's masks, read into one pooled buffer of the scene's mask width.
        var words = layout.TargetClassWords;
        var storage = ArrayPool<uint>.Shared.Rent(2 * words);
        try
        {
            var set = storage.AsSpan(0, words);
            var classes = storage.AsSpan(words, words);
            ReadClassWords(data, layout.TargetClassSetOffset((int)argument), set);
            ReadClassWords(data, layout.BodyClassesOffset((int)body), classes);
            return (slotAdmitted, TargetAdmits(route, argument, body, RigidMotionKind.Dynamic, id, set, classes), id);
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(storage);
        }
    }

    /// <summary>The one target membership rule over a body's decoded fields: a dynamic, identified body, the named slot when the kind
    /// names one, and a body sharing a class with the row's class set when the kind selects by class (D13). The world reader and the
    /// engine's per-tick body columns both apply it (ENGINE-CONTACT-OBSERVATIONS D2).</summary>
    public static bool TargetAdmits(BodyTargetRoute route, uint argument, uint slot, RigidMotionKind motion, GpuBodyId id,
        ReadOnlySpan<uint> setClasses, ReadOnlySpan<uint> bodyClasses) =>
        motion == RigidMotionKind.Dynamic && (!route.Named || slot == argument) &&
        route.Contains(route.Named ? id : default, id, setClasses, bodyClasses);

    /// <summary>The route of an admitted row's stored target kind, read once a tick by a row's decode; an undefined kind is refused.</summary>
    public static BodyTargetRoute TargetRoute(uint rawKind) =>
        TryDecodeTarget(rawKind, out _, out var route) ? route : throw new ArgumentException("Undefined body target kind.");

    /// <summary>The committed capture latches, ordered by sensor and then body.</summary>
    public static PhysicsCaptureRead ReadCaptures(PhysicsInteractionSnapshot interactions)
    {
        var pairs = OrderedCaptures(interactions);
        var latches = new CaptureLatch[pairs.Length];
        for (var i = 0; i < pairs.Length; i++) latches[i] = pairs[i].Value.Latch;
        return new(latches);
    }

    /// <summary>The committed residence levels (ENGINE-SENSOR-VOLUMES D8), ordered by sensor and then body.</summary>
    public static PhysicsResidenceRead ReadResidences(PhysicsInteractionSnapshot interactions)
    {
        var pairs = OrderedCaptures(interactions);
        var levels = new ResidenceLevelRead[pairs.Length];
        for (var i = 0; i < pairs.Length; i++)
        {
            var (key, state) = (pairs[i].Key, pairs[i].Value.Residence);
            levels[i] = new(key.Policy, key.Target, state.Phase, state.LatestOrdinal, state.LatestPhase);
        }
        return new(levels);
    }

    /// <summary>The capture pairs ordered by sensor and then body, a total order over the unique pair keys. A sorted array, not a LINQ
    /// ordering: <c>ThenBy</c> and a projection after it dispatch generic virtual methods, whose runtime cache a full collection
    /// discards (ENGINE-SUPPLY-DEMAND run log E12).</summary>
    private static KeyValuePair<CapturePairKey, CapturePairState>[] OrderedCaptures(PhysicsInteractionSnapshot interactions)
    {
        var pairs = new KeyValuePair<CapturePairKey, CapturePairState>[interactions.Captures.Count];
        var next = 0;
        foreach (var pair in interactions.Captures) pairs[next++] = pair;
        Array.Sort(pairs, CaptureOrder);
        return pairs;
    }

    private static int CaptureOrder(KeyValuePair<CapturePairKey, CapturePairState> a, KeyValuePair<CapturePairKey, CapturePairState> b)
    {
        var order = a.Key.Policy.Value.CompareTo(b.Key.Policy.Value);
        return order != 0 ? order : a.Key.Target.Value.CompareTo(b.Key.Target.Value);
    }

    private static bool ValidateCaptureState(ReadOnlySpan<byte> data, PhysicsWorldLayout layout,
        PhysicsInteractionSnapshot interactions, ReadOnlySpan<bool> enabledBodies)
    {
        ArgumentNullException.ThrowIfNull(interactions);
        var eligible = true;
        foreach(var pair in interactions.Captures)
        {
            var sensor=-1; var body=-1;
            for(var i=0;i<layout.Sensors;i++)
                if(R64(data,layout.SensorOffset(i))==pair.Key.Policy.Value) sensor=i;
            for(var i=0;i<layout.Bodies;i++)
                if(R64(data,layout.BodyOffset(i))==pair.Key.Target.Value) body=i;
            if(sensor<0 || body<0) throw new ArgumentException("Capture pair has a foreign policy or target.");
            var offset=layout.SensorOffset(sensor);
            if(!MatchesTarget(data, in layout, R32(data,offset+SensorTargetKindOffset),
                R32(data,offset+SensorTargetOffset),(uint)body))
                throw new ArgumentException("Capture target does not belong to its policy.");
            pair.Value.Residence.Validate(R32(data,HeaderSourceOrdinalOffset));
            pair.Value.Latch.Validate();
            if(!AdmittedTime(pair.Value.Latch.EventOrdinal,pair.Value.Latch.EventPhase,R32(data,HeaderSourceOrdinalOffset)))
                throw new ArgumentException("Capture latch time exceeds the committed world.");
            if (!enabledBodies.IsEmpty)
                eligible &= IPhysicsSceneDeclaration.CaptureParticipationAdmitted(
                    (SensorParticipation)R32(data, offset + SensorParticipationOffset), enabledBodies[body]);
        }
        return eligible;
    }

    private static bool ValidateProposedCaptureState(ReadOnlySpan<byte> data, PhysicsWorldLayout layout, PhysicsInteractionSnapshot interactions)
    {
        ArgumentNullException.ThrowIfNull(interactions);
        if (interactions.Captures.Count == 0) return true;
        bool[]? rented = null;
        Span<bool> enabledBodies = layout.Bodies <= 256
            ? stackalloc bool[layout.Bodies]
            : (rented = ArrayPool<bool>.Shared.Rent(layout.Bodies)).AsSpan(0, layout.Bodies);
        try
        {
            enabledBodies.Clear();
            for (var collider = 0; collider < layout.Colliders; collider++)
            {
                var offset = layout.ColliderOffset(collider);
                var body = R32(data, offset + ColliderBodyOffset);
                if (body < enabledBodies.Length && (CollisionParticipation)R32(data, offset + ColliderParticipationOffset) == CollisionParticipation.Enabled)
                    enabledBodies[(int)body] = true;
            }
            return ValidateCaptureState(data, layout, interactions, enabledBodies);
        }
        finally
        {
            if (rented is not null) ArrayPool<bool>.Shared.Return(rented);
        }
    }

    private static void ValidateCaptureCandidate(ReadOnlySpan<byte> candidate,ReadOnlySpan<byte> source,
        PhysicsWorldLayout layout, PhysicsInteractionSnapshot after, PhysicsInteractionSnapshot before, bool admission)
    {
        ValidateCaptureState(source, layout, before, default);
        var eligible = ValidateProposedCaptureState(candidate, layout, after);
        ValidateSpatialPolicies(candidate, source, layout, admission);
        var evidence = ValidateCaptureAdvance(candidate, source, layout, after, before);
        if (!eligible) throw new ArgumentException("Capture pair has no participating sensor or target collider.");
        if (!evidence.WithinCandidate) throw new ArgumentException("Capture occurrence time exceeds the candidate boundary.");
        if (!evidence.OnsetWithinCandidate) throw new ArgumentException("Residence onset time exceeds the candidate boundary.");
        if (!evidence.DwellEarned) throw new ArgumentException("Capture occurred before its declared dwell.");
    }

    private static void ValidateSpatialPolicies(ReadOnlySpan<byte> candidate, ReadOnlySpan<byte> source,
        PhysicsWorldLayout layout, bool admission)
    {
        var registration = admission && (layout.Sensors != 0 || layout.Guides != 0)
            ? new PhysicsSceneDeclaration.SpatialPolicyRegistration(R64(source, HeaderNextIdentityOffset), OccupiedDocumentIds(source, layout))
            : null;
        for (var i = 0; i < layout.Sensors; i++)
        {
            var offset = layout.SensorOffset(i);
            var row = source.Slice(offset, SensorBytes);
            if (!candidate.Slice(offset, SensorBytes).SequenceEqual(row) || !AllZero(row[SensorPaddingOffset..]))
                throw new ArgumentException("Residence policy changed or contains nonzero padding.");
            ValidateResidencePolicy(source, layout, row, registration);
        }
        for (var i = 0; i < layout.Guides; i++)
        {
            var offset = layout.GuideOffset(i);
            ValidateGuidePolicy(source, layout, source.Slice(offset, GuideBytes), candidate.Slice(offset, GuideBytes), registration);
        }
    }

    private static HashSet<ulong> OccupiedDocumentIds(ReadOnlySpan<byte> source, PhysicsWorldLayout layout)
    {
        // The typed document validator owns allocation. Here only existing owner lanes
        // seed spatial enrollment. Sensors and guides register in their normal order below.
        var ids = new HashSet<ulong>();
        IncludeOccupiedIds(source, ids, PhysicsWorldLayout.BodiesOffset, layout.Bodies, BodyBytes);
        IncludeOccupiedIds(source, ids, layout.CollidersOffset, layout.Colliders, ColliderBytes);
        IncludeOccupiedIds(source, ids, layout.MaterialsOffset, layout.Materials, MaterialBytes);
        IncludeOccupiedIds(source, ids, layout.GasStoresOffset, layout.GasStores, GasStoreBytes);
        IncludeOccupiedIds(source, ids, layout.IntegrityObserversOffset, layout.IntegrityObservers, IntegrityObserverBytes);
        IncludeOccupiedIds(source, ids, layout.ContactTouchesOffset, layout.ContactTouches, ContactTouchBytes);
        IncludeOccupiedIds(source, ids, layout.EnergyStoresOffset, layout.EnergyStores, EnergyStoreBytes);
        IncludeOccupiedIds(source, ids, layout.ChamberRegionsOffset, layout.ChamberRegions, ChamberRegionBytes);
        IncludeOccupiedIds(source, ids, layout.FiniteWorkActuatorsOffset, layout.FiniteWorkActuators, FiniteWorkActuatorBytes);
        IncludeOccupiedIds(source, ids, layout.TriggersOffset, layout.Triggers, TriggerBytes);
        IncludeOccupiedIds(source, ids, layout.ContactWorksOffset, layout.ContactWorks, ContactWorkBytes);
        IncludeOccupiedIds(source, ids, layout.OrientationSensorsOffset, layout.OrientationSensors, OrientationSensorBytes);
        IncludeOccupiedIds(source, ids, layout.ContactLoadsOffset, layout.ContactLoads, ContactLoadSensorBytes);
        IncludeOccupiedIds(source, ids, layout.PrismaticsOffset, layout.Prismatics, PrismaticBytes);
        IncludeOccupiedIds(source, ids, layout.RevoluteJointsOffset, layout.Revolutes, RevoluteBytes);
        IncludeOccupiedIds(source, ids, layout.CompliantSurfacesOffset, layout.CompliantSurfaces, CompliantSurfaceBytes);
        IncludeOccupiedIds(source, ids, layout.MechanicalTransmissionsOffset, layout.MechanicalTransmissions, MechanicalTransmissionBytes,
            MechanicalTransmissionRetentionOffset);
        IncludeOccupiedIds(source, ids, layout.ElectricalSourcesOffset, layout.ElectricalSources, ElectricalSourceBytes);
        IncludeOccupiedIds(source, ids, layout.AirflowSourcesOffset, layout.AirflowSources, AirflowSourceBytes);
        IncludeOccupiedIds(source, ids, layout.AirflowReceiversOffset, layout.AirflowReceivers, AirflowReceiverBytes);
        IncludeOccupiedIds(source, ids, layout.RotaryAirflowCapturesOffset, layout.RotaryAirflowCaptures, RotaryAirflowCaptureBytes);
        IncludeOccupiedIds(source, ids, layout.CoordinateTravelObserversOffset, layout.CoordinateTravelObservers, CoordinateTravelBytes);
        IncludeOccupiedIds(source, ids, layout.PassagesOffset, layout.Passages, PassageBytes);
        return ids;
    }

    private static void IncludeOccupiedIds(ReadOnlySpan<byte> source, HashSet<ulong> ids, int table, int count, int rowBytes,
        int identityOffset = RecordIdentityOffset)
    {
        var offset = table + identityOffset;
        for (var i = 0; i < count; i++, offset += rowBytes)
        {
            var id = R64(source, offset);
            if (id != 0) ids.Add(id);
        }
    }

    private static void ValidateResidencePolicy(ReadOnlySpan<byte> source, PhysicsWorldLayout layout, ReadOnlySpan<byte> row,
        PhysicsSceneDeclaration.SpatialPolicyRegistration? registration)
    {
        var named = R32(row, SensorTargetOffset);
        var kind = ValidateTargetPolicy(source, (uint)layout.Bodies, R32(row, SensorTargetKindOffset), named);
        var participation = (SensorParticipation)R32(row, SensorParticipationOffset);
        if (!ClosedSet.IsDefined(participation)) throw new ArgumentException("Undefined residence participation.");
        var occupancy = ReadOccupancy(R32(row, SensorOccupancyOffset));
        var frame = ReadSpatialFrame(source, layout, R32(row, SensorFrameOffset), "Residence requires an admitted frame body.");
        if (registration is null) return;
        var declaration = new ResidenceSensorDeclaration(new(R64(row, RecordIdentityOffset)), frame, ReadTargetSet(source, layout, kind, named),
            ReadSpatialPose(row, SensorPoseOffset), ReadMetreVector(row, SensorMinimumOffset), ReadMetreVector(row, SensorMaximumOffset),
            new(RF(row, SensorSpeedLimitOffset)), new(RF(row, SensorDwellOffset)), participation, occupancy);
        declaration.Validate();
        registration.Register(declaration);
    }

    /// <summary>A stored occupancy rule: a defined <see cref="ResidenceOccupancy"/> in its byte, or the typed refusal.</summary>
    private static ResidenceOccupancy ReadOccupancy(uint raw) =>
        raw <= byte.MaxValue && ClosedSet.IsDefined((ResidenceOccupancy)raw)
            ? (ResidenceOccupancy)raw
            : throw new AdmissionRefusedException(AdmissionRefusal.UndefinedResidenceOccupancy);

    private static void ValidateGuidePolicy(ReadOnlySpan<byte> source, PhysicsWorldLayout layout, ReadOnlySpan<byte> row,
        ReadOnlySpan<byte> candidate, PhysicsSceneDeclaration.SpatialPolicyRegistration? registration)
    {
        var named = R32(row, GuideTargetOffset);
        var kind = ValidateTargetPolicy(source, (uint)layout.Bodies, R32(row, GuideTargetKindOffset), named);
        if (!AllZero(candidate[GuidePaddingOffset..])) throw new ArgumentException("Nonzero guide padding.");
        var frame = ReadSpatialFrame(source, layout, R32(row, GuideFrameOffset), "Guide requires an admitted frame body.");
        if (registration is null) return;
        var declaration = new PlanarGuideDeclaration(new(R64(row, RecordIdentityOffset)), frame, ReadTargetSet(source, layout, kind, named),
            ReadSpatialPose(row, GuidePoseOffset), ReadMetreVector(row, GuideMinimumOffset), ReadMetreVector(row, GuideMaximumOffset),
            new(RF(row, GuideSupportHeightOffset)), new(RF(row, GuideSupportMarginOffset)), new(RF(row, GuideMaximumAccelerationOffset)));
        declaration.Validate();
        registration.Register(declaration);
    }

    /// <summary>A sensor's or guide's frame body: any admitted body, static or dynamic (ENGINE-SENSOR-VOLUMES D11).</summary>
    private static GpuBodyId ReadSpatialFrame(ReadOnlySpan<byte> source, PhysicsWorldLayout layout, uint frame, string diagnostic)
    {
        if (frame >= layout.Bodies) throw new ArgumentException(diagnostic);
        return new(R64(source, layout.BodyOffset((int)frame)));
    }

    private static RigidLocalPose ReadSpatialPose(ReadOnlySpan<byte> row, int offset) =>
        new(ReadMetreVector(row, offset), ReadRotation(row, offset + PoseRotationOffset));

    private static MetreVector ReadMetreVector(ReadOnlySpan<byte> row, int offset) =>
        new(RF(row, offset), RF(row, offset + sizeof(float)), RF(row, offset + 2 * sizeof(float)));

    private static (bool WithinCandidate, bool OnsetWithinCandidate, bool DwellEarned) ValidateCaptureAdvance(ReadOnlySpan<byte> candidate,
        ReadOnlySpan<byte> source, PhysicsWorldLayout layout, PhysicsInteractionSnapshot after, PhysicsInteractionSnapshot before)
    {
        var (captured, withinCandidate, onsetWithinCandidate, dwellEarned) = ValidateResidenceAdvance(source, layout, after, before,
            R32(candidate, HeaderSourceOrdinalOffset));
        foreach(var pair in before.Captures)
            if(pair.Value.Latch.Phase==CaptureLatchPhase.Latched && !after.Captures.ContainsKey(pair.Key))
                throw new ArgumentException("Earned capture state was lost.");
        if(R32(candidate,HeaderCapturedCountOffset)!=captured) throw new ArgumentException("Capture count differs from actual occurrences.");
        return (withinCandidate, onsetWithinCandidate, dwellEarned);
    }

    private static (uint Captured, bool WithinCandidate, bool OnsetWithinCandidate, bool DwellEarned) ValidateResidenceAdvance(
        ReadOnlySpan<byte> source, PhysicsWorldLayout layout, PhysicsInteractionSnapshot after, PhysicsInteractionSnapshot before, uint endOrdinal)
    {
        uint captured=0;
        var withinCandidate = true;
        var onsetWithinCandidate = true;
        var dwellEarned = true;
        var ordinal = R32(source, HeaderSourceOrdinalOffset);
        foreach(var pair in after.Captures)
        {
            var current=pair.Value.Residence;
            var (previous, previousLatch) = before.Capture(pair.Key);
            if(pair.Value.Latch!=previousLatch.Consume(current)) throw new ArgumentException("Capture latch changed without its earned event.");
            var sensor=-1;
            for(var i=0;i<layout.Sensors;i++) if(R64(source,layout.SensorOffset(i))==pair.Key.Policy.Value) sensor=i;
            var offset=layout.SensorOffset(sensor);
            if((SensorParticipation)R32(source,offset+SensorParticipationOffset)==SensorParticipation.Disabled &&
                (current.Phase!=ResidencePhase.Outside || current.OccurrenceCount!=0))
                throw new ArgumentException("Disabled capture policy produced residence.");
            ValidateResidenceProgression(current, previous, ordinal);
            withinCandidate &= ResidenceOccurrenceInCandidate(current, endOrdinal);
            onsetWithinCandidate &= ResidenceOnsetInCandidate(current, endOrdinal);
            dwellEarned &= HasEarnedResidenceDwell(source, offset, current, previous, ordinal);
            captured=checked(captured+current.OccurrenceCount);
        }
        return (captured, withinCandidate, onsetWithinCandidate, dwellEarned);
    }

    private static void ValidateResidenceProgression(ResidenceRead current, ResidenceRead previous, uint priorOrdinal)
    {
        var sameEpisode = current.Phase != ResidencePhase.Outside && previous.Phase != ResidencePhase.Outside &&
            current.StartOrdinal == previous.StartOrdinal && current.StartPhase == previous.StartPhase;
        var occurred = current.OccurrenceCount != 0;
        if (occurred && Before(current.EventOrdinal, current.EventPhase, priorOrdinal, 0) ||
            current.Phase != ResidencePhase.Outside && Before(current.StartOrdinal, current.StartPhase, priorOrdinal, 0) && !sameEpisode ||
            InvalidResidenceTransition(current, occurred, sameEpisode, previous.Phase) || InvalidLatestQualification(current, previous, occurred))
            throw new ArgumentException("Residence episode or qualification changed illegally.");
    }

    /// <summary>The latest qualification (D7) moves only with a qualification in the candidate tick, and never back.</summary>
    private static bool InvalidLatestQualification(ResidenceRead current, ResidenceRead previous, bool occurred) =>
        occurred
            ? Before(current.LatestOrdinal, current.LatestPhase, previous.LatestOrdinal, previous.LatestPhase)
            : current.LatestOrdinal != previous.LatestOrdinal || current.LatestPhase != previous.LatestPhase;

    private static bool InvalidResidenceTransition(ResidenceRead current, bool occurred, bool sameEpisode, ResidencePhase priorPhase)
    {
        var alreadyQualified = sameEpisode && priorPhase == ResidencePhase.Qualified;
        if (current.Phase == ResidencePhase.Qualified) return occurred == alreadyQualified;
        if (current.Phase != ResidencePhase.Dwelling) return false;
        // A new dwelling can carry the completed episode's event at or before the separation.
        return alreadyQualified || occurred &&
            (sameEpisode || Before(current.StartOrdinal, current.StartPhase, current.EventOrdinal, current.EventPhase));
    }

    private static bool ResidenceOccurrenceInCandidate(ResidenceRead current, uint endOrdinal) =>
        current.OccurrenceCount == 0 || AdmittedTime(current.EventOrdinal, current.EventPhase, endOrdinal);

    private static bool ResidenceOnsetInCandidate(ResidenceRead current, uint endOrdinal) =>
        current.Phase == ResidencePhase.Outside || AdmittedTime(current.StartOrdinal, current.StartPhase, endOrdinal);

    private static bool HasEarnedResidenceDwell(ReadOnlySpan<byte> source, int offset, ResidenceRead current,
        ResidenceRead previous, uint priorOrdinal)
    {
        if (current.OccurrenceCount == 0) return true;
        var dwell = new DurationSeconds(RF(source, offset + SensorDwellOffset));
        // The tick's first qualification belongs to the current episode unless it precedes the episode's onset (the pair qualified,
        // left and returned within the tick); a still-Qualified pair's latest qualification always belongs to the current episode.
        var currentEpisode = current.Phase == ResidencePhase.Qualified &&
            !Before(current.EventOrdinal, current.EventPhase, current.StartOrdinal, current.StartPhase);
        var onset = currentEpisode
            ? new PhysicalTime(current.StartOrdinal, current.StartPhase)
            : EarliestUnsettledOnset(previous, priorOrdinal);
        return ResidenceRead.ReachesDwell(onset, new(current.EventOrdinal, current.EventPhase), dwell) &&
            (current.Phase != ResidencePhase.Qualified || ResidenceRead.ReachesDwell(new(current.StartOrdinal, current.StartPhase),
                new(current.LatestOrdinal, current.LatestPhase), dwell));
    }

    private static PhysicalTime EarliestUnsettledOnset(ResidenceRead previous, uint priorOrdinal) =>
        previous.Phase == ResidencePhase.Dwelling
            ? new(previous.StartOrdinal, previous.StartPhase)
            : new(priorOrdinal);

}
