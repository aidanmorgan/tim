using System;

namespace CuriousContraptions.Gpu;

/// <summary>The contact-row records (Sensors §3, ENGINE-CONTACT-OBSERVATIONS): integrity observers and the collider list that names
/// each row's collider set. Every owner form is resolved at compile to one span of that list, so the runtime reads one form. Every
/// field is named; <c>WorkshopAbiLiteralScanTests</c> fails on a literal offset in this file.</summary>
public static partial class PhysicsGpuAbi
{
    /// <summary>One collider-list row: the collider slot U32, then padding.</summary>
    public const int ContactRowColliderBytes = 16, ContactRowColliderSlotOffset = 0, ContactRowColliderPaddingOffset = 4;

    // Integrity observer record (IntegrityObserverBytes): identity U64, owner body slot, collider-list start and count, gas store
    // slot (NoStore when it opens none), f32 threshold (N·s) and minimum approach (m/s); then the committed state: phase, the first
    // occurrence's ordinal and phase, and the occurrence count, which only rises. Its first IntegrityDeclarationBytes never change.
    public const int IntegrityObserverBytes = 64;
    public const int IntegrityOwnerOffset = 8, IntegrityColliderStartOffset = 12, IntegrityColliderCountOffset = 16;
    public const int IntegrityStoreOffset = 20, IntegrityThresholdOffset = 24, IntegritySpeedOffset = 28, IntegrityDeclarationBytes = 32;
    public const int IntegrityPhaseOffset = 32, IntegrityOrdinalOffset = 36, IntegrityEventPhaseOffset = 40;
    public const int IntegrityCountOffset = 44, IntegrityPaddingOffset = 48;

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

    public static IntegrityRead[] ReadIntegrity(ReadOnlySpan<byte> world)
    {
        var layout = Layout(world); var values = new IntegrityRead[layout.IntegrityObservers];
        for (var i = 0; i < values.Length; i++)
        {
            var row = world.Slice(layout.IntegrityObserverOffset(i), IntegrityObserverBytes);
            var value = new IntegrityRead(new(R64(row, RecordIdentityOffset)), (IntegrityPhase)R32(row, IntegrityPhaseOffset),
                R32(row, IntegrityOrdinalOffset), RF(row, IntegrityEventPhaseOffset), R32(row, IntegrityCountOffset));
            value.Validate(); values[i] = value;
        }
        return values;
    }

    /// <summary>A candidate keeps every contact-row declaration and collider list. An integrity observer's count never falls, and
    /// once Broken its first occurrence's time never changes.</summary>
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
    }

    /// <summary>Every published integrity pair names a declared observer, a body of the world, and a number the observer has
    /// published, at a committed time.</summary>
    private static void ValidateIntegrityPairs(ReadOnlySpan<byte> world, PhysicsInteractionSnapshot interactions)
    {
        if (interactions.Integrity.IsEmpty) return;
        var layout = Layout(world);
        var counts = new System.Collections.Generic.Dictionary<IntegrityObservationId, uint>(layout.IntegrityObservers);
        for (var i = 0; i < layout.IntegrityObservers; i++)
        {
            var row = world.Slice(layout.IntegrityObserverOffset(i), IntegrityObserverBytes);
            counts.Add(new(R64(row, RecordIdentityOffset)), R32(row, IntegrityCountOffset));
        }
        var bodies = new System.Collections.Generic.HashSet<ulong>(layout.Bodies);
        for (var i = 0; i < layout.Bodies; i++) bodies.Add(R64(world, layout.BodyOffset(i) + RecordIdentityOffset));
        var end = R32(world, HeaderSourceOrdinalOffset);
        foreach (var (key, state) in interactions.Integrity)
            if (!counts.TryGetValue(key.Observer, out var count) || state.Number > count || !bodies.Contains(key.Other.Value) ||
                state.LastTouch > end)
                throw new ArgumentException("Integrity pair does not bind its observer, body or time.");
    }
}
