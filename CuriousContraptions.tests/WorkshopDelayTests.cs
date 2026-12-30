using CuriousContraptions.Abstractions;
using System.Buffers.Binary;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed class WorkshopDelayTests
{
    private static WorkshopGenericInstance Delay(float seconds) => WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"), new(3), 1, 2, -.5f, 0, 0, 0, 1, new InstanceParameterCollection([new(new ParameterId("delay_seconds"), seconds)]));
    [Fact]
    public void CanonicalF32ProductCeilingPreservesDeadlineBoundaries()
    {
        foreach (var (rate, expected) in new[] {
            (SimulationCadence.Hz60, new uint[] {6,60,537,720}),
            (SimulationCadence.Hz120, new uint[] {12,120,1073,1440}),
            (SimulationCadence.Hz240, new uint[] {24,240,2145,2880}) })
        {
            var durations = new float[] {.1f,1f,8.9375f,12f};
            for (var i = 0; i < durations.Length; i++)
                Assert.Equal(expected[i], ActivationTimerTransitions.Duration(durations[i], rate));
        }
        // Fixed boundary expectations: the primitive accepts positive values below the package minimum.
        foreach (var (seconds, ticks) in new[] { (MathF.BitDecrement(.1f), 12u), (.1f, 12u), (MathF.BitIncrement(.1f), 13u),
            (MathF.BitDecrement(1f), 120u), (1f, 120u), (MathF.BitIncrement(1f), 121u), (12f, 1440u) })
            Assert.Equal(ticks, ActivationTimerTransitions.Duration(seconds, SimulationCadence.Hz120));
        Assert.Equal(12u, ActivationTimerTransitions.Duration(.1f, SimulationCadence.Hz120));
        Assert.Equal(24u, ActivationTimerTransitions.Duration(.2f, SimulationCadence.Hz120));
    }
    [Fact]
    public void DurationPoseAndConnectionsRoundTripAndCompileTheBaseHousingAndFace()
    {
        var trigger = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(1), -2, 2, 0, 0, 0, 0, 1);
        var lamp = PlacedParts.Lamp(new(2), 3, 2, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(),
            new(trigger, lamp, Delay(8.9375f)), Connections: new(
                new(new(1), new PortId("ActivationOut"), new(3), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation),
                new(new(3), new PortId("ActivationOut"), new(2), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)));
        var saved = new WorkshopSavedConstruction(construction, new(4));
        Assert.Equal(saved, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved)));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1,2));
        var colliders = scene.Colliders.ToArray().Where(c => c.Body == new GpuBodyId(3)).ToArray();
        // The base, housing and face (below), then the hub pip, the indicator and the two port sockets as spheres
        // (elements-visible-solid; the collider-vs-art test checks them against the art).
        Assert.Equal(7, colliders.Length);
        var box = colliders[0];
        Assert.Equal(CuriousContraptions.Abstractions.ColliderShapeKind.Box, box.Shape);
        Assert.Equal(new MetreVector(0f,-.7f,0f), box.Pose.Translation);
        Assert.Equal(new MetreVector(.675f,.075f,.4f), box.HalfExtents);
        // elements-visible-solid: the drawn 1.25 × 1.25 × 0.6 housing at the origin, and the r 0.55, 0.035 m face disc at z 0.32
        // with its axis along +Z.
        Assert.Equal((CuriousContraptions.Abstractions.ColliderShapeKind.Box, new MetreVector(0f, 0f, 0f), new MetreVector(.625f, .625f, .3f)),
            (colliders[1].Shape, colliders[1].Pose.Translation, colliders[1].HalfExtents));
        Assert.Equal((CuriousContraptions.Abstractions.ColliderShapeKind.Cylinder, .55f, .035f * .5f), (colliders[2].Shape, colliders[2].Radius.Value, colliders[2].HalfExtents.Y));
        Assert.Equal(new MetreVector(0f, 0f, .32f), colliders[2].Pose.Translation);
        var face = colliders[2].Pose.Rotation;
        var axis = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitY, new System.Numerics.Quaternion(face.X, face.Y, face.Z, face.W));
        Assert.True(System.Numerics.Vector3.Distance(axis, System.Numerics.Vector3.UnitZ) < 1e-6f, $"the face's axis is {axis}");
        var material = Assert.Single(scene.Materials.ToArray(), m => m.Id == box.Material);
        Assert.Equal(new Restitution(1f), material.Restitution);
        Assert.Equal(new LinearSpeed(.1f), material.BounceThreshold);
        Assert.Equal(new FrictionCoefficient(.3f), material.Friction);
    }
    [Fact]
    public void InvalidCanonicalDurationPaddingAndPreviousSchemasReject()
    {
        var saved = new WorkshopSavedConstruction(new(new(1), WorkshopCadenceSettings.Default(), new(Delay(1f))), new(4));
        var bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved);
        foreach (var invalid in new[] { 0f, -.1f, .09f, 13f, float.NaN, float.PositiveInfinity, MathF.BitDecrement(.1f), MathF.BitIncrement(12f) })
        {
            var malformedConstruction = saved.Construction with {
                Instances = new WorkshopInstances(new WorkshopGenericInstance(new PartId("delay"), new(2), new(0, 0, 0), new(0, 0, 0), CanonicalRotation.Identity) { Parameters = new([new(new ParameterId("delay_seconds"), invalid)]) })
            };
            var builder = new Google.FlatBuffers.FlatBufferBuilder(512);
            var crOffset = SaveFixture.Record(builder, malformedConstruction);
            var savedBytes = SaveFixture.Finish(builder, crOffset, saved.NextBodyId.Value);
            SaveFixture.Refused(float.IsFinite(invalid) ? WorkshopSaveRejection.OutOfRange : WorkshopSaveRejection.NonFinite, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,savedBytes));
        }
        foreach (var invalid in new[] {float.NaN,float.PositiveInfinity,.09f,12.01f})
            Assert.Throws<ArgumentException>(() => Delay(invalid));
    }
    [Fact]
    public void FullPopulationAndDelayDirectionUseExistingCapacities()
    {
        var instances = new WorkshopInstances(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1),0,5,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), new(2),4,1,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ramp"), new(3),-4,2,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ramp"), new(4),-2,2,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(5),0,1,0,0,0,0,1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(6),2,1,0,0,0,0,1),
            PlacedParts.Lamp(new(7),5,2,0,0,0,0,1), Delay(1f) with {Id=new(8)});
        var construction = new WorkshopConstruction(new(1),WorkshopCadenceSettings.Default(),instances);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction,new(1,2));
        Assert.Equal(9,scene.Bodies.Length);
        // Free play has no per-kind count: a third switch is admitted within the compiled tables.
        new WorkshopInstances(instances[4],instances[5],
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(9),3,1,0,0,0,0,1)).Validate(RuntimeTestServices.Bundle);
        foreach (var (cause, edge) in new[] {
            (WorkshopEditRejection.SocketDirectionSame, new WorkshopConnection(new(8),new PortId("ActivationIn"),new(7),new PortId("ActivationIn"),WorkshopConnectionDomain.Activation)),
            (WorkshopEditRejection.SocketDirectionSame, new WorkshopConnection(new(5),new PortId("ActivationOut"),new(8),new PortId("ActivationOut"),WorkshopConnectionDomain.Activation)),
            (WorkshopEditRejection.MalformedConnection, new WorkshopConnection(new(8),new PortId("ActivationOut"),new(7),new PortId("ActivationIn"),WorkshopConnectionDomain.Electrical)) })
            EditRefusal.Is(cause, () => (construction with {Connections=new(edge)}).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
    }
    [Fact]
    public void PortsAndPuzzlePopulationRemainBounded()
    {
        Assert.True(DeclaredPorts.Current.Has(new PartId("delay"), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation, WorkshopPortDirection.Input));
        Assert.True(DeclaredPorts.Current.Has(new PartId("delay"), new PortId("ActivationOut"), WorkshopConnectionDomain.Activation, WorkshopPortDirection.Output));
        Assert.False(DeclaredPorts.Current.Has(new PartId("delay"), new PortId("Supply"), WorkshopConnectionDomain.Electrical, WorkshopPortDirection.Output));
        new WorkshopInstances(Delay(1f), Delay(2f) with {Id=new(4)}).Validate(RuntimeTestServices.Bundle); // No per-kind delay count in free play.
        var puzzle = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("first_principles"), new(1), WorkshopCadenceSettings.Default(), new(1), new(0f));
        EditRefusal.Is(WorkshopEditRejection.InventoryUnsupported, () => puzzle.WithInstance(RuntimeTestServices.Bundle, Delay(1f)).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
    }

    private static WorkshopConnection Signal(ulong source, ulong target) =>
        new(new(source), new PortId("ActivationOut"), new(target), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation);
    private static ActivationLatch Lamp(WorkshopRead read) =>
        Enumerable.Range(0, read.Activations.Count).Select(i => read.Activations[i]).Single(value => value.Owner.Value == 4);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RealContactChainedTimersFireAtThirtySixTicksRegardlessOfEntityOrder(bool reverse)
    {
        var first = Delay(.1f) with { Id = new(3) };
        var second = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"), new(5), 2, 1, 0, 0, 0, 0, 1,
            new InstanceParameterCollection([new(new ParameterId("delay_seconds"), .2f)]));
        IWorkshopInstance[] parts = [
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), 0, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2), 0, 1, 0, 0, 0, 0, 1),
            first, PlacedParts.Lamp(new(4), 4, 1, 0, 0, 0, 0, 1), second];
        if (reverse) Array.Reverse(parts);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(parts),
            Connections: new(Signal(2, 3), Signal(3, 5), Signal(5, 4)));
        var (built, reads, reset, _) = await WorkshopIntegrationHarness.ObserveReset(construction, 180);
        var started = reads.First(read => read.Timers[0].Phase == ActivationTimerPhase.Counting).Timers[0].StartedTick;
        var lit = reads.First(read => Lamp(read).Phase == ActivationPhase.Latched);
        Assert.Equal(started + 36, lit.Tick.Value);
        Assert.All(reads.Where(read => read.Tick.Value < started + 36), read => Assert.Equal(ActivationPhase.Clear, Lamp(read).Phase));
        Assert.Equal(ActivationOccurrenceKind.TimerElapsed, Lamp(lit).Kind);
        Assert.Equal((uint)((started + 36) * 4), Lamp(lit).EventOrdinal);
        NoFixedCapacityTests.AssertSameState(built, reset, "chained timer Reset");
        var disconnected = construction with { Connections = new(Signal(3, 5), Signal(5, 4)) };
        var (_, control, _, _) = await WorkshopIntegrationHarness.ObserveReset(disconnected, 180);
        Assert.All(control, read => Assert.Equal(ActivationPhase.Clear, Lamp(read).Phase));
    }

    [Fact]
    public async Task RealContactNonHalfDurationSurvivesSaveLoadAndResetExactly()
    {
        const float seconds = .1234567f;
        Assert.True(TestPrecision.NeedsMoreThanElevenSignificantBits(seconds));
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
            new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), 0, 3, 0, 0, 0, 0, 1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2), 0, 1, 0, 0, 0, 0, 1),
                Delay(seconds), PlacedParts.Lamp(new(4), 4, 1, 0, 0, 0, 0, 1)),
            Connections: new(Signal(2, 3), Signal(3, 4)));
        var saved = new WorkshopSavedConstruction(construction, new(5));
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
        Assert.Equal(saved, loaded);
        var restored = Assert.IsType<WorkshopGenericInstance>(loaded.Construction.Instances.Single(part => part.Id.Value == 3));
        Assert.True(F32Bits.Equal(seconds, restored.Parameters[new("delay_seconds")]));
        var (built, run, reset, _) = await WorkshopIntegrationHarness.ObserveReset(construction, 180);
        var counting = run.First(read => read.Timers[0].Phase == ActivationTimerPhase.Counting).Timers[0];
        Assert.Equal(15UL, counting.DueTick - counting.StartedTick);
        Assert.Equal(counting.DueTick, run.First(read => Lamp(read).Phase == ActivationPhase.Latched).Tick.Value);
        NoFixedCapacityTests.AssertSameState(built, reset, "timer Reset");
        var (_, replay, _, _) = await WorkshopIntegrationHarness.ObserveReset(loaded.Construction, 180);
        var replayTimer = replay.First(read => read.Timers[0].Phase == ActivationTimerPhase.Counting).Timers[0];
        Assert.Equal(15UL, replayTimer.DueTick - replayTimer.StartedTick);
        Assert.Equal(replayTimer.DueTick, replay.First(read => Lamp(read).Phase == ActivationPhase.Latched).Tick.Value);
    }

    [Fact]
    public void UndeclaredOldDurationKeyRejectsAtomically()
    {
        var current = Delay(.1234567f);
        var invalid = current with { Parameters = new([new(new ParameterId("duration_seconds"), 1f)]) };
        Assert.Throws<ArgumentException>(() => invalid.Validate(RuntimeTestServices.Bundle));
        Assert.True(F32Bits.Equal(.1234567f, current.Parameters[new("delay_seconds")]));
        var saved = new WorkshopSavedConstruction(new(new(1), WorkshopCadenceSettings.Default(), new(current)), new(4));
        var malformed = saved.Construction with { Instances = new(invalid) };
        var builder = new Google.FlatBuffers.FlatBufferBuilder(512);
        var record = SaveFixture.Record(builder, malformed);
        SaveFixture.Refused(WorkshopSaveRejection.OutOfRange, () =>
            WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, SaveFixture.Finish(builder, record, 4)));
        Assert.Equal(current, saved.Construction.Instances[0]);
    }

}
