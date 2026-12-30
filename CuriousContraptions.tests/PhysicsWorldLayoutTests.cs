using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>A physical world's tables follow one another without a gap, for every shape and also for a shape made from another by changing
/// a count (ENGINE-SPEED-1: the offsets are kept, so they must belong to the counts they are kept with).</summary>
public sealed class PhysicsWorldLayoutTests
{
    /// <summary>Every table in the documented order: where the layout puts it, and its rows × a row's bytes. A target class mask has one
    /// bit for each class, in 32-bit words.</summary>
    private static (int Start, long Length)[] Tables(PhysicsWorldLayout layout, PhysicsWorldCounts counts) =>
    [
        (PhysicsWorldLayout.BodiesOffset, (long)counts.Bodies * PhysicsGpuAbi.BodyBytes),
        (layout.MaterialsOffset, (long)counts.Materials * PhysicsGpuAbi.MaterialBytes),
        (layout.SensorsOffset, (long)counts.Sensors * PhysicsGpuAbi.SensorBytes),
        (layout.GuidesOffset, (long)counts.Guides * PhysicsGpuAbi.GuideBytes),
        (layout.TriggersOffset, (long)counts.Triggers * PhysicsGpuAbi.TriggerBytes),
        (layout.ContactWorksOffset, (long)counts.ContactWorks * PhysicsGpuAbi.ContactWorkBytes),
        (layout.OrientationSensorsOffset, (long)counts.OrientationSensors * PhysicsGpuAbi.OrientationSensorBytes),
        (layout.MotionOffset, PhysicsMotionRead.ByteLength(counts.Dynamic)),
        (layout.ElectricalSourcesOffset, (long)counts.ElectricalSources * PhysicsGpuAbi.ElectricalSourceBytes),
        (layout.ElectricalBindingsOffset, (long)counts.ElectricalBindings * PhysicsGpuAbi.ElectricalBindingBytes),
        (layout.StandingDrawsOffset, (long)counts.StandingDraws * PhysicsGpuAbi.StandingDrawBytes),
        (layout.PrismaticsOffset, (long)counts.Prismatics * PhysicsGpuAbi.PrismaticBytes),
        (layout.ContactLoadsOffset, (long)counts.ContactLoads * PhysicsGpuAbi.ContactLoadSensorBytes),
        (layout.TensileSpansOffset, (long)counts.TensileSpans * PhysicsGpuAbi.TensileSpanBytes),
        (layout.RevoluteJointsOffset, (long)counts.Revolutes * PhysicsGpuAbi.RevoluteBytes),
        (layout.CompliantSurfacesOffset, (long)counts.CompliantSurfaces * PhysicsGpuAbi.CompliantSurfaceBytes),
        (layout.CompliantEngagementsOffset, (long)counts.CompliantSurfaces * counts.Dynamic * PhysicsGpuAbi.CompliantEngagementBytes),
        (layout.MechanicalTransmissionsOffset, (long)counts.MechanicalTransmissions * PhysicsGpuAbi.MechanicalTransmissionBytes),
        (layout.EnergyStoresOffset, (long)counts.EnergyStores * PhysicsGpuAbi.EnergyStoreBytes),
        (layout.ChamberRegionsOffset, (long)counts.ChamberRegions * PhysicsGpuAbi.ChamberRegionBytes),
        (layout.FiniteWorkActuatorsOffset, (long)counts.FiniteWorkActuators * PhysicsGpuAbi.FiniteWorkActuatorBytes),
        (layout.GasStoresOffset, (long)counts.GasStores * PhysicsGpuAbi.GasStoreBytes),
        (layout.GasShapesOffset, (long)counts.GasShapes * PhysicsGpuAbi.GasShapeBytes),
        (layout.InventoryMassesOffset, (long)counts.InventoryMasses * PhysicsGpuAbi.InventoryMassBytes),
        (layout.AmbientLoadsOffset, (long)counts.AmbientLoads * PhysicsGpuAbi.AmbientLoadBytes),
        (layout.IntegrityObserversOffset, (long)counts.IntegrityObservers * PhysicsGpuAbi.IntegrityObserverBytes),
        (layout.ContactTouchesOffset, (long)counts.ContactTouches * PhysicsGpuAbi.ContactTouchBytes),
        (layout.CoordinateTravelObserversOffset, (long)counts.CoordinateTravelObservers * PhysicsGpuAbi.CoordinateTravelBytes),
        (layout.AirflowSourcesOffset, (long)counts.AirflowSources * PhysicsGpuAbi.AirflowSourceBytes),
        (layout.AirflowReceiversOffset, (long)counts.AirflowReceivers * PhysicsGpuAbi.AirflowReceiverBytes),
        (layout.RotaryAirflowCapturesOffset, (long)counts.RotaryAirflowCaptures * PhysicsGpuAbi.RotaryAirflowCaptureBytes),
        (layout.AirflowSamplesOffset, (long)counts.AirflowSamples * PhysicsGpuAbi.AirflowSampleBytes),
        (layout.AirflowExclusionsOffset, (long)counts.AirflowExclusions * PhysicsGpuAbi.AirflowExclusionBytes),
        (layout.ContactRowCollidersOffset, (long)counts.ContactRowColliders * PhysicsGpuAbi.ContactRowColliderBytes),
        (layout.CollidersOffset, (long)counts.Colliders * PhysicsGpuAbi.ColliderBytes),
        (layout.PassagesOffset, (long)counts.Passages * PhysicsGpuAbi.PassageBytes),
        (layout.TargetClassesOffset, (long)(counts.Bodies + counts.TargetClassSets) * ((counts.TargetClasses + 31) / 32) * sizeof(uint))
    ];

    private static void AssertTablesFollowOneAnother(PhysicsWorldLayout layout, PhysicsWorldCounts counts)
    {
        var tables = Tables(layout, counts);
        long end = PhysicsGpuAbi.HeaderBytes;
        foreach (var (start, length) in tables)
        {
            Assert.Equal(end, start);
            end += length;
        }
        Assert.Equal(end, layout.ByteLength);
    }

    private static PhysicsWorldCounts RandomCounts(Random random)
    {
        int Next() => random.Next(4) == 0 ? 0 : random.Next(1, 70);
        return new(Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(),
            Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(), Next(),
            Next(), Next(), Next(), Next(), Next(), Next());
    }

    [Fact]
    public void EveryTableStartsWhereTheOneBeforeItEndsAlsoAfterACountChanges()
    {
        AssertTablesFollowOneAnother(new(default), default);
        var random = new Random(3);
        for (var shape = 0; shape < 100; shape++)
        {
            var counts = RandomCounts(random);
            var layout = new PhysicsWorldLayout(counts);
            AssertTablesFollowOneAnother(layout, counts);

            // Failure: a changed copy that keeps the offsets of the shape it came from → its later tables overlap or leave a gap.
            foreach (var changed in new[] { counts with { Bodies = counts.Bodies + 1 }, counts with { Dynamic = counts.Dynamic + 1 },
                counts with { EnergyStores = counts.EnergyStores + 3 }, counts with { TargetClasses = counts.TargetClasses + 32 } })
                AssertTablesFollowOneAnother(new(layout.Counts with
                {
                    Bodies = changed.Bodies, Dynamic = changed.Dynamic, EnergyStores = changed.EnergyStores, TargetClasses = changed.TargetClasses
                }), changed);
            AssertTablesFollowOneAnother(layout, counts);
        }
    }

    [Fact]
    public void ShapesAreEqualExactlyWhenTheirCountsAre()
    {
        var counts = RandomCounts(new Random(4));
        var header = new byte[PhysicsGpuAbi.HeaderBytes];
        new PhysicsWorldLayout(counts).WriteCounts(header);
        Assert.Equal(counts, PhysicsWorldLayout.Read(header).Counts);
        Assert.NotEqual(counts, new PhysicsWorldLayout(counts with { TargetClassSets = counts.TargetClassSets + 1 }).Counts);
    }

    [Fact]
    public void ANegativePopulationIsRefused() =>
        Assert.Throws<ArgumentException>(() => new PhysicsWorldLayout(default(PhysicsWorldCounts) with { Guides = -1 }));
}
