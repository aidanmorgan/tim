using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>The order of the per-tick interaction reads whose LINQ orderings became sorted arrays (ENGINE-SUPPLY-DEMAND run log E12:
/// <c>ThenBy</c> and a projection after an ordering dispatch generic virtual methods, whose runtime cache a full collection discards).
/// Each read is fed pairs whose primary keys tie, so only the secondary key decides their order; a comparison that dropped or swapped a
/// key fails here. The physical request order is pinned by <c>RetentionRequestTests</c>.</summary>
public sealed class InteractionReadOrderTests
{
    [Fact]
    public void CapturesAndResidencesReadBySensorThenBody()
    {
        (ulong Sensor, ulong Body, uint Marker)[] pairs = [(2, 5, 50), (1, 9, 90), (1, 3, 30), (2, 1, 10)];
        var captures = ImmutableDictionary<CapturePairKey, CapturePairState>.Empty;
        foreach (var (sensor, body, marker) in pairs)
        {
            var key = new CapturePairKey(new(sensor), new(body));
            var residence = new ResidenceRead(key.Policy, key.Target, ResidencePhase.Dwelling, 0, 0, 0f, 0, 0f, marker, 0f);
            captures = captures.Add(key, new(residence, CaptureLatch.Clear(key.Policy, key.Target)));
        }
        var interactions = new PhysicsInteractionSnapshot(captures, PhysicsInteractionSnapshot.Empty.Works,
            PhysicsInteractionSnapshot.Empty.Integrity, PhysicsInteractionSnapshot.Empty.Touches, PhysicsPassageState.Empty);

        (ulong, ulong)[] expected = [(1, 3), (1, 9), (2, 1), (2, 5)];
        var latches = PhysicsGpuAbi.ReadCaptures(interactions);
        Assert.Equal(expected, Enumerable.Range(0, latches.Count).Select(i => (latches[i].Sensor.Value, latches[i].Target.Value)));
        var levels = PhysicsGpuAbi.ReadResidences(interactions);
        Assert.Equal(expected, Enumerable.Range(0, levels.Count).Select(i => (levels[i].Sensor.Value, levels[i].Target.Value)));
        // Each level carries its own pair's state, not a neighbour's.
        Assert.Equal(new uint[] { 30, 90, 10, 50 }, Enumerable.Range(0, levels.Count).Select(i => levels[i].LatestOrdinal));
    }

    [Fact]
    public void IntegrityOccurrencesReadByObserverThenNumberThenBodyInsideTheirTick()
    {
        const uint substeps = 8;
        // Tick 2 owns ordinals (8, 16]: the pairs at 8 and 17 lie outside it.
        (ulong Observer, ulong Other, uint Number, uint Ordinal)[] pairs =
            [(2, 4, 1, 10), (1, 7, 3, 12), (1, 8, 2, 9), (1, 5, 2, 16), (3, 2, 1, 8), (3, 6, 1, 17)];
        var integrity = ImmutableDictionary<IntegrityPairKey, IntegrityPairState>.Empty;
        foreach (var (observer, other, number, ordinal) in pairs)
            integrity = integrity.Add(new(new(observer), new(other)), new(number, ordinal, ordinal));
        var interactions = new PhysicsInteractionSnapshot(PhysicsInteractionSnapshot.Empty.Captures, PhysicsInteractionSnapshot.Empty.Works,
            integrity, PhysicsInteractionSnapshot.Empty.Touches, PhysicsPassageState.Empty);

        var reads = interactions.IntegrityOccurredIn(new(2), substeps);

        Assert.Equal(new (ulong, ulong, uint)[] { (1, 5, 2), (1, 8, 2), (1, 7, 3), (2, 4, 1) },
            reads.Select(read => (read.Observer.Value, read.Other.Value, read.Number)));
    }

    [Fact]
    public void ContactWorkOccurrencesReadByWorkThenTarget()
    {
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 6, 0, 0, 0, 0, 1),
            PlacedParts.Bumper(new(2), 0, 4, 0),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(3), 3, 6, 0, 0, 0, 0, 1),
            PlacedParts.Bumper(new(4), 3, 4, 0)));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var bytes = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var works = scene.ContactWorks.ToArray();
        Assert.Equal(2, works.Length); // setup precondition: one work per bumper
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderSourceOrdinalOffset), 1);
        // Work 0 holds two occurrences (both balls), work 1 one; the snapshot's hash order is not the read order.
        uint[] counts = [2, 1];
        for (var slot = 0; slot < works.Length; slot++)
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(scene.World.ContactWorkOffset(slot) + PhysicsGpuAbi.ContactWorkOccurrenceCountOffset),
                counts[slot]);
        var colliders = scene.Colliders.ToArray();
        (int Slot, ulong Target, uint Sequence)[] occurrences = [(1, 1, 1), (0, 3, 2), (0, 1, 1)];
        var pairs = ImmutableDictionary<WorkPairKey, ContactWorkOccurrence>.Empty;
        foreach (var (slot, target, sequence) in occurrences)
        {
            var collider = Array.FindIndex(colliders, value => value.Body == works[slot].Owner);
            pairs = pairs.Add(new(works[slot].Id, new(target)), new ContactWorkOccurrence(new((uint)slot), new(checked((uint)collider)),
                new(target), sequence, 1, 0, new(4f), new(1f), ContactWorkEffect.Paid));
        }
        var interactions = new PhysicsInteractionSnapshot(PhysicsInteractionSnapshot.Empty.Captures, pairs,
            PhysicsInteractionSnapshot.Empty.Integrity, PhysicsInteractionSnapshot.Empty.Touches, PhysicsPassageState.Empty);

        var ledger = PhysicsGpuAbi.ReadContactWorks(bytes, interactions);

        Assert.Equal(new (uint, ulong)[] { (0, 1), (0, 3), (1, 1) },
            Enumerable.Range(0, ledger.OccurrenceCount).Select(i => (ledger.Occurrence(i).Work.Value, ledger.Occurrence(i).Target.Value)));
    }

    [Fact]
    public void PresentationGuidesReadByGuideIdentity()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new(1),
            WorkshopCadenceSettings.Default(), new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 6, 0, 0, 0, 0, 1))),
            new(1, 2));
        var bytes = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var inputs = PhysicsTickInputs.Admission with
        {
            Guides = [new(new(30), new(1), .1f, Vector3.Zero), new(new(10), new(1), .1f, Vector3.Zero), new(new(20), new(1), .1f, Vector3.Zero)],
        };

        var guides = PhysicsGpuAbi.ReadPresentation(bytes, inputs, admission: true).Guides.ToArray();

        Assert.Equal(new ulong[] { 10, 20, 30 }, guides.Select(guide => guide.Guide.Value));
    }
}
