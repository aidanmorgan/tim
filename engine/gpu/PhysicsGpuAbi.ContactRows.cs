using System;
using System.Collections.Generic;

namespace CuriousContraptions.Gpu;

/// <summary>The contact-row records (Sensors §3, ENGINE-CONTACT-OBSERVATIONS): integrity observers, touch rows and the collider list
/// that names each row's collider set. Every owner form is resolved at compile to one span of that list, so the runtime reads one
/// form. Every field is named; <c>WorkshopAbiLiteralScanTests</c> fails on a literal offset in this file.</summary>
public static partial class PhysicsGpuAbi
{
    /// <summary>One collider-list row: the collider slot U32, then padding.</summary>
    public const int ContactRowColliderBytes = 16, ContactRowColliderSlotOffset = 0, ContactRowColliderPaddingOffset = 4;

    // Integrity observer record (IntegrityObserverBytes): identity U64, owner body slot, collider-list start and count, gas store
    // slot (NoStore when it opens none), f32 threshold (N·s) and minimum approach (m/s), and its IntegrityRepeat; then the committed
    // state: phase, the first occurrence's ordinal and phase, and the occurrence count, which only rises (to at most 1 for Once). Its
    // first IntegrityDeclarationBytes never change.
    public const int IntegrityObserverBytes = 64;
    public const int IntegrityOwnerOffset = 8, IntegrityColliderStartOffset = 12, IntegrityColliderCountOffset = 16;
    public const int IntegrityStoreOffset = 20, IntegrityThresholdOffset = 24, IntegritySpeedOffset = 28, IntegrityRepeatOffset = 32;
    public const int IntegrityDeclarationBytes = 36, IntegrityPhaseOffset = 36, IntegrityOrdinalOffset = 40, IntegrityEventPhaseOffset = 44;
    public const int IntegrityCountOffset = 48, IntegrityPaddingOffset = 52;

    // Touch row record (ContactTouchBytes): identity U64, owner body slot, collider-list start and count, target kind, named target
    // slot (NoBody unless the target names one body), f32 gap tolerance (m); then the committed counts of touches begun and ended,
    // which only rise. Its first ContactTouchDeclarationBytes never change.
    public const int ContactTouchBytes = 48;
    public const int ContactTouchOwnerOffset = 8, ContactTouchColliderStartOffset = 12, ContactTouchColliderCountOffset = 16;
    public const int ContactTouchTargetKindOffset = 20, ContactTouchNamedTargetOffset = 24, ContactTouchToleranceOffset = 28;
    public const int ContactTouchDeclarationBytes = 32, ContactTouchBeginCountOffset = 32, ContactTouchEndCountOffset = 36;
    public const int ContactTouchPaddingOffset = 40;

    private static void AdmitContactRows(Span<byte> world, IPhysicsSceneDeclaration scene)
    {
        var listed = 0;
        foreach (var observer in scene.IntegrityObservers)
        {
            var row = world.Slice(scene.Layout.GetIntegrityObserverOffset(observer.Id), IntegrityObserverBytes);
            U64(row, RecordIdentityOffset, observer.Id.Value);
            U32(row, IntegrityOwnerOffset, BodySlot(scene, observer.Owner));
            listed = AdmitColliderList(world, scene, row, IntegrityColliderStartOffset, IntegrityColliderCountOffset, observer.Colliders, listed);
            U32(row, IntegrityStoreOffset, observer.Store is { } store ? (uint)scene.Layout.GetGasStoreSlot(store) : NoStore);
            F32(row, IntegrityThresholdOffset, observer.Threshold); F32(row, IntegritySpeedOffset, observer.MinimumApproachSpeed);
            U32(row, IntegrityRepeatOffset, (uint)observer.Repeat);
        }
        for (var i = 0; i < scene.ContactTouches.Length; i++)
        {
            var touch = scene.ContactTouches[i];
            var row = world.Slice(scene.World.ContactTouchOffset(i), ContactTouchBytes);
            U64(row, RecordIdentityOffset, touch.Id.Value);
            U32(row, ContactTouchOwnerOffset, BodySlot(scene, touch.Owner));
            listed = AdmitColliderList(world, scene, row, ContactTouchColliderStartOffset, ContactTouchColliderCountOffset, touch.Colliders, listed);
            U32(row, ContactTouchTargetKindOffset, (uint)touch.Targets.Kind);
            U32(row, ContactTouchNamedTargetOffset, touch.Targets.Kind == BodyTargetKind.NamedBody ? BodySlot(scene, touch.Targets.Body) : NoBody);
            F32(row, ContactTouchToleranceOffset, touch.Tolerance);
        }
    }

    private static int AdmitColliderList(Span<byte> world, IPhysicsSceneDeclaration scene, Span<byte> row, int startOffset, int countOffset,
        System.Collections.Immutable.ImmutableArray<GpuColliderId> colliders, int listed)
    {
        U32(row, startOffset, checked((uint)listed));
        U32(row, countOffset, checked((uint)colliders.Length));
        foreach (var collider in colliders)
            U32(world, scene.World.ContactRowColliderOffset(listed++) + ContactRowColliderSlotOffset,
                checked((uint)scene.Layout.GetColliderSlot(collider)));
        return listed;
    }

    /// <summary>Every integrity observer's committed state, in slot order. Its repeat must be defined, and a <see cref="IntegrityRepeat.Once"/>
    /// observer has published at most one occurrence.</summary>
    public static IntegrityRead[] ReadIntegrity(ReadOnlySpan<byte> world)
    {
        var layout = Layout(world); var values = new IntegrityRead[layout.IntegrityObservers];
        for (var i = 0; i < values.Length; i++)
        {
            var row = world.Slice(layout.IntegrityObserverOffset(i), IntegrityObserverBytes);
            var value = new IntegrityRead(new(R64(row, RecordIdentityOffset)), (IntegrityPhase)R32(row, IntegrityPhaseOffset),
                R32(row, IntegrityOrdinalOffset), RF(row, IntegrityEventPhaseOffset), R32(row, IntegrityCountOffset));
            value.Validate(); values[i] = value;
            var raw = R32(row, IntegrityRepeatOffset);
            if (raw > byte.MaxValue || !ClosedSet.IsDefined((IntegrityRepeat)raw) ||
                ((IntegrityRepeat)raw == IntegrityRepeat.Once && value.OccurrenceCount > 1))
                throw new ArgumentException("Undefined integrity repeat, or a once-only observer published again.");
        }
        return values;
    }

    /// <summary>Every touch row's identity and committed begin and end counts, in slot (identity) order.</summary>
    public static ContactTouchRead[] ReadContactTouches(ReadOnlySpan<byte> world)
    {
        var layout = Layout(world); var values = new ContactTouchRead[layout.ContactTouches];
        for (var i = 0; i < values.Length; i++)
        {
            var row = world.Slice(layout.ContactTouchOffset(i), ContactTouchBytes);
            var value = new ContactTouchRead(new(R64(row, RecordIdentityOffset)), R32(row, ContactTouchBeginCountOffset),
                R32(row, ContactTouchEndCountOffset));
            value.Validate(); values[i] = value;
        }
        return values;
    }

    /// <summary>A candidate keeps every contact-row declaration and collider list. An integrity observer's count never falls, and
    /// once Broken its first occurrence's time never changes. A touch row's counts never fall, and its open touches are exactly the
    /// committed touch pairs.</summary>
    private static void ValidateContactRowCandidate(ReadOnlySpan<byte> candidate, ReadOnlySpan<byte> source,
        PhysicsInteractionSnapshot interactions)
    {
        ValidateIntegrityPairs(candidate, interactions);
        var layout = Layout(candidate);
        if (!candidate[layout.ContactRowCollidersOffset..layout.CollidersOffset].SequenceEqual(
            source[layout.ContactRowCollidersOffset..layout.CollidersOffset]))
            throw new ArgumentException("Contact-row collider list changed.");
        for (var i = 0; i < layout.IntegrityObservers; i++)
        {
            var offset = layout.IntegrityObserverOffset(i);
            var row = candidate.Slice(offset, IntegrityObserverBytes); var previous = source.Slice(offset, IntegrityObserverBytes);
            if (!row[..IntegrityDeclarationBytes].SequenceEqual(previous[..IntegrityDeclarationBytes]) ||
                !AllZero(row[IntegrityPaddingOffset..]) || R32(row, IntegrityCountOffset) < R32(previous, IntegrityCountOffset) ||
                (R32(previous, IntegrityPhaseOffset) == (uint)IntegrityPhase.Broken &&
                 !row[IntegrityPhaseOffset..IntegrityCountOffset].SequenceEqual(previous[IntegrityPhaseOffset..IntegrityCountOffset])))
                throw new ArgumentException("Integrity declaration or committed occurrence changed.");
        }
        _ = ReadIntegrity(candidate);
        for (var i = 0; i < layout.ContactTouches; i++)
        {
            var offset = layout.ContactTouchOffset(i);
            var row = candidate.Slice(offset, ContactTouchBytes); var previous = source.Slice(offset, ContactTouchBytes);
            if (!row[..ContactTouchDeclarationBytes].SequenceEqual(previous[..ContactTouchDeclarationBytes]) ||
                !AllZero(row[ContactTouchPaddingOffset..]) ||
                R32(row, ContactTouchBeginCountOffset) < R32(previous, ContactTouchBeginCountOffset) ||
                R32(row, ContactTouchEndCountOffset) < R32(previous, ContactTouchEndCountOffset))
                throw new ArgumentException("Touch row declaration changed or a count fell.");
        }
        ValidateTouchPairs(candidate, layout, interactions);
    }

    /// <summary>Every published integrity pair names a declared observer, a body of the world, and a number the observer has
    /// published, at a committed time.</summary>
    private static void ValidateIntegrityPairs(ReadOnlySpan<byte> world, PhysicsInteractionSnapshot interactions)
    {
        if (interactions.Integrity.IsEmpty) return;
        var layout = Layout(world);
        var counts = new Dictionary<IntegrityObservationId, uint>(layout.IntegrityObservers);
        for (var i = 0; i < layout.IntegrityObservers; i++)
        {
            var row = world.Slice(layout.IntegrityObserverOffset(i), IntegrityObserverBytes);
            counts.Add(new(R64(row, RecordIdentityOffset)), R32(row, IntegrityCountOffset));
        }
        var bodies = new HashSet<ulong>(layout.Bodies);
        for (var i = 0; i < layout.Bodies; i++) bodies.Add(R64(world, layout.BodyOffset(i) + RecordIdentityOffset));
        var end = R32(world, HeaderSourceOrdinalOffset);
        foreach (var (key, state) in interactions.Integrity)
            if (!counts.TryGetValue(key.Observer, out var count) || state.Number > count || !bodies.Contains(key.Other.Value) ||
                state.LastTouch > end)
                throw new ArgumentException("Integrity pair does not bind its observer, body or time.");
    }

    /// <summary>Every open touch names a declared row and a body that row admits, a number the row has begun, at a committed time; each
    /// row's open touches number exactly its begun less its ended touches.</summary>
    private static void ValidateTouchPairs(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, PhysicsInteractionSnapshot interactions)
    {
        var rows = new Dictionary<ContactTouchId, (int Slot, uint Begun, uint Open)>(layout.ContactTouches);
        for (var i = 0; i < layout.ContactTouches; i++)
        {
            var row = world.Slice(layout.ContactTouchOffset(i), ContactTouchBytes);
            rows.Add(new(R64(row, RecordIdentityOffset)), (i, R32(row, ContactTouchBeginCountOffset),
                R32(row, ContactTouchBeginCountOffset) - R32(row, ContactTouchEndCountOffset)));
        }
        var slots = new Dictionary<ulong, uint>(layout.Bodies);
        for (var i = 0; i < layout.Bodies; i++) slots.Add(R64(world, layout.BodyOffset(i) + RecordIdentityOffset), (uint)i);
        var end = R32(world, HeaderSourceOrdinalOffset);
        foreach (var (key, state) in interactions.Touches)
        {
            if (!rows.TryGetValue(key.Row, out var declared) || !slots.TryGetValue(key.Other.Value, out var body) ||
                state.Number > declared.Begun || declared.Open == 0 || state.LastTouch > end)
                throw new ArgumentException("Touch pair does not bind its row, body or time.");
            var row = world.Slice(layout.ContactTouchOffset(declared.Slot), ContactTouchBytes);
            if (!MatchesTarget(world, in layout, R32(row, ContactTouchTargetKindOffset), R32(row, ContactTouchNamedTargetOffset), body))
                throw new ArgumentException("Touch pair names a body its row does not admit.");
            rows[key.Row] = declared with { Open = declared.Open - 1 };
        }
        foreach (var (_, declared) in rows)
            if (declared.Open != 0) throw new ArgumentException("Touch row counts differ from its open touches.");
    }
}
