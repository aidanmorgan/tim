using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Presentation;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed class CannonIntegrationTests
{
    // CAT-016 §9's store resize: the default store holds 114 J and charges at 60 W, so it fills from empty in 1.9 s (228 ticks) at
    // 0.5 J per tick. One release row is capped at the full store over the declared 12 m/s target (CannonElementDeclaration),
    // λ = 114 J ÷ 12 m/s = 9.5 N·s (the 10⁻⁴ m/s drive residual in the cap's divisor moves it 0.0008 %, dropped), so the 1 kg
    // Basketball (BallElementDeclaration) at rest in the barrel leaves at 9.5 m/s and the shot is charged λ·v_after ≈ λ²/m = 90.25 J,
    // leaving about 24 J; one substep of gravity along the barrel moves that charge by under 0.2 %. failure: a store debited the
    // launch's kinetic energy → 45.1 J; the old √(2E/m) launch draining the full store → 114 J; correct 90.25 J ± 1.8 J (2 %, under
    // half the 23.75 J gap to 114 J), which also excludes a shot per full store more or fewer than the one CAT-016 §9 keeps.
    private const float Capacity = 114f, ChargePower = 60f, BallMass = 1f;
    private const float ShotImpulse = 9.5f, ShotCharge = 90.25f, ChargeTolerance = .02f * ShotCharge;


    [Fact]
    public async Task StaleCannonReplacementPreservesInstalledCapabilitiesAndPresentation()
    {
        var original = Vertical();
        await using var h = await WorkshopIntegrationHarness.Building(original);
        var heldRevision = h.Committed.Revision;
        var heldScene = CompiledSceneFixture.Compile(original with { Revision = new(3) }, new(99));
        var changed = Vertical(clockInterval: 3f) with { Revision = new(h.Construction.Revision.Value + 1) };
        await h.Require(WorkshopCommandKind.Construct, changed);
        var installed = h.Simulation.Scene;
        var before = h.Committed;
        var presentation = h.Presentation;
        var samples = presentation!.Advance(AnimationTestTime.Seconds(0)).ToArray();
        var fresh = h.Command(WorkshopCommandKind.Construct, original with { Revision = new(h.Construction.Revision.Value + 1) });
        var refused = await h.Dispatch(fresh with { Revision = heldRevision, Scene = heldScene });
        Assert.Equal(WorkshopCommandOutcome.Rejected, refused.Result.Outcome);
        // The worker rejects stale authority before attempting construction-revision admission.
        Assert.Equal(WorkshopRejection.StaleGeneration, refused.Result.Reason);
        Assert.Same(installed, h.Simulation.Scene);
        Assert.Equal(before.Revision, h.Committed.Revision);
        Assert.Equal(before.Epoch, h.Committed.Epoch);
        Assert.Equal(before.PhysicalRevision, h.Committed.PhysicalRevision);
        Assert.Equal(before.EnergyStores[0], h.Committed.EnergyStores[0]);
        Assert.Equal(before.ChamberRegions[0], h.Committed.ChamberRegions[0]);
        Assert.Equal(before.FiniteWorkActuators[0], h.Committed.FiniteWorkActuators[0]);
        Assert.Same(presentation, h.Presentation);
        Assert.Equal(samples, h.Presentation!.Advance(AnimationTestTime.Seconds(0)));
        Assert.Empty(h.Records);
        await h.Run();
        await h.Advance(390);
        Assert.Equal(1u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        Assert.Single(h.Records, record => record.Kind == SimulationEventKind.FiniteWorkReleased);
        await h.Reset();
        await h.Require(WorkshopCommandKind.Construct, original with { Revision = new(h.Construction.Revision.Value + 1) });
        Assert.NotEqual(installed.Identity, h.Simulation.Scene.Identity);
        Assert.Equal(0f, h.Committed.EnergyStores[0].Energy.Value);
    }

    // The default store charges at 60 W from empty and is full after 114 ÷ 60 = 1.9 s (CAT-016 §9); removing power keeps the partial
    // charge, and restoring it charges the rest at the same rate. The 12 s clock never requests a shot in the window.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DefaultChargeTakesOnePointNineSecondsAndPowerLossRetainsPartialEnergy(bool removePower)
    {
        await using var h = await WorkshopIntegrationHarness.Running(Vertical(clockInterval: 12f));
        Assert.Equal(0f, h.Committed.EnergyStores[0].Energy.Value);
        if (removePower)
        {
            await h.Advance(90); // 60 W × 0.75 s = 45 J, independently of physical arrival.
            var partial = h.Committed.EnergyStores[0];
            Assert.InRange(partial.Energy.Value - ChargePower * .75f, -.005f, .005f);
            await h.Require(WorkshopCommandKind.ConfigureRunControl,
                runControl: h.RunControl(new(4), RunControlLane.SourceEnable,
                    RunControlValue.Of(ElectricalEnable.Disabled)));
            var source = h.Committed.Electrical[0];
            await h.Advance(1); // The acknowledged control takes effect at the next physical boundary.
            Assert.Equal(ElectricalEnable.Disabled, h.Committed.Electrical[0].Enabled);
            Assert.Equal(0f, h.Committed.Electrical[0].Debit.Value);
            Assert.Equal(source.Remaining, h.Committed.Electrical[0].Remaining);
            Assert.Equal(partial with { CommitSupplied = default, CommitReleased = default, Transactions = 0 },
                h.Committed.EnergyStores[0]);
            var disabled = h.Committed.Electrical[0];
            await h.Advance(179);
            Assert.Equal(partial with { CommitSupplied = default, CommitReleased = default, Transactions = 0 },
                h.Committed.EnergyStores[0]);
            Assert.Equal(disabled, h.Committed.Electrical[0]);
            Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
            await h.Require(WorkshopCommandKind.ConfigureRunControl,
                runControl: h.RunControl(new(4), RunControlLane.SourceEnable,
                    RunControlValue.Of(ElectricalEnable.Enabled)));
            await h.Advance(138); // the remaining 69 J at 0.5 J per tick
            Assert.Equal(ElectricalEnable.Enabled, h.Committed.Electrical[0].Enabled);
            Assert.True(h.Committed.Electrical[0].Remaining.Value < disabled.Remaining.Value);
        }
        else
        {
            await h.Advance(227);
            Assert.True(h.Committed.EnergyStores[0].Energy.Value < Capacity);
            Assert.InRange(h.Committed.EnergyStores[0].Energy.Value - ChargePower * 227f / 120f, -.005f, .005f);
            await h.Advance(1);
        }
        Assert.Equal(Capacity, h.Committed.EnergyStores[0].Energy.Value);
        Assert.InRange(h.Committed.EnergyStores[0].Supplied.Value - Capacity, -.005f, .005f);
        await h.Advance(60);
        Assert.Equal(Capacity, h.Committed.EnergyStores[0].Energy.Value);
        Assert.Equal(0f, h.Committed.EnergyStores[0].Released.Value);
        Assert.DoesNotContain(h.Records, record => record.Kind == SimulationEventKind.FiniteWorkReleased);
        await h.Reset();
        Assert.Equal(0f, h.Committed.EnergyStores[0].Energy.Value);
    }

    /// <summary>A ball dropped into a raised cannon comes to rest in its barrel, the chamber reports that ball, and no tick on the way or at
    /// rest spends more surface points on asking than a small part of a tick's time. The rows are balls smaller than the barrel by a
    /// little and by a lot, the Baseball with its raised band, at two angles a player loads from above. Defect: searching the whole
    /// chamber surface beside a ball near it → tens to hundreds of thousands of points a tick, several ticks' time → the Run falls behind.</summary>
    [Theory]
    [InlineData("ball", 60f)]
    [InlineData("ball", 90f)]
    [InlineData("tennis", 60f)]
    [InlineData("tennis", 90f)]
    [InlineData("baseball", 60f)]
    [InlineData("baseball", 90f)]
    public void ABallLoadedIntoARaisedCannonIsFoundAtLittleCost(string ball, float degrees)
    {
        var angle = degrees * MathF.PI / 180f;
        var raised = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle);
        // Above the muzzle, which lies up the barrel from the cannon's origin.
        var above = new Vector3(1.2f * MathF.Cos(angle), 1.6f + 2f, 0f);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            new(new(1), WorkshopCadenceSettings.Default(), new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("cannon"), new(1), 0f, 1.6f, 0f, raised.X, raised.Y, raised.Z, raised.W),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new(ball), new(2), above.X, above.Y, 0f, 0f, 0f, 0f, 1f))), new(1, 2));
        var points = new List<long>();
        var end = SpatialQueryTests.StepFixture(scene, 480, (_, diagnostics, _) => points.Add(diagnostics.RegionPoints + diagnostics.ExitSweepPoints));
        var chamber = Assert.Single(PhysicsGpuAbi.ReadChamberRegions(end.World));
        Assert.Equal((new GpuBodyId(2), 1u), (chamber.Candidate, chamber.Occupancy));
        Assert.True(points.Max() <= 5_000, $"{points.Max()} points in tick {points.IndexOf(points.Max()) + 1}, {points[^1]} at rest");
    }

    /// <summary>A powered cannon stands upright and leans 15° out of the bench's plane; a clock asks it for a shot every 4 s. A Tennis ball
    /// of 0.34 m, dropped from above, comes to rest in the barrel and reads seated for the second before the first request. That request
    /// fires it: half a second later it is farther up the barrel's line than the 1.2 m muzzle. The next request, at 8 s, finds an empty
    /// barrel. The points counted are those of the questions "what is in the chamber" and "is the way out clear"; the contact search and
    /// the seat test are not in them, so this does not guard the time those take. Defect: a ball in a barrel out of the bench's plane
    /// read as absent or as sticking out → no shot; one of the two questions taken to its limit → a slow tick.</summary>
    [Fact]
    public async Task ABallThatLandsInALeaningBarrelSeatsAndIsFired()
    {
        const int request = 4 * 120;
        var leaning = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 15f * MathF.PI / 180f) *
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        var breech = new Vector3(0f, 1.6f, -3f);
        IWorkshopInstance Set(string part, ulong id, Vector3 at, Quaternion turn, params (string Name, float Value)[] settings) =>
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new(part), new(id), at.X, at.Y, at.Z, turn.X, turn.Y, turn.Z, turn.W,
                new InstanceParameterCollection([.. InstanceParameterCollection.Defaults(new(part)).Select(pair => new KeyValuePair<ParameterId, float>(
                    pair.Key, settings.Where(setting => setting.Name == pair.Key.Value).Select(setting => setting.Value).DefaultIfEmpty(pair.Value).Single()))]));
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(
            Set("cannon", 1, breech, leaning, ("charge_power", 80f)),
            Set("tennis", 2, new(0f, 4.5f, -2.6f), Quaternion.Identity, ("radius", .34f), ("bounce", 0f)),
            PlacedParts.Clock(new(3), -4f, 3f, -1f, 0f, 0f, 0f, 1f, 4f), PlacedParts.Battery(new(4), -4f, .6f, -3f)), Connections: new(
            new(new(4), new PortId("Supply"), new(1), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
            new(new(4), new PortId("Supply"), new(3), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
            new(new(3), new PortId("ActivationOut"), new(1), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)));
        // The physics alone, up to the first request: a Run does not report its work.
        var points = new List<long>();
        SpatialQueryTests.StepFixture(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2)),
            request, (_, diagnostics, _) => points.Add(diagnostics.RegionPoints + diagnostics.ExitSweepPoints));
        Assert.True(points.Max() <= 5_000, $"{points.Max()} points in tick {points.IndexOf(points.Max()) + 1}");

        await using var h = await WorkshopIntegrationHarness.Running(construction);
        await h.Advance(request - 120);
        foreach (var read in await h.Advance(119)) Assert.Equal(ChamberPhase.Seated, read.ChamberRegions[0].Phase);
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        await h.Advance(61);
        Assert.Equal((1u, new GpuBodyId(2)), (h.Committed.FiniteWorkActuators[0].OccurrenceCount, h.Committed.FiniteWorkActuators[0].LastPayload));
        Assert.True(h.Committed.Bodies.TryGet(new(2), out var ball));
        var at = new Vector3(ball.Body.Cell.X + ball.Body.Local.X, ball.Body.Cell.Y + ball.Body.Local.Y, ball.Body.Cell.Z + ball.Body.Local.Z) / 16f;
        var along = Vector3.Dot(at - breech, Vector3.Transform(Vector3.UnitX, leaning));
        Assert.True(along > 1.2f, $"{along} m up the barrel's line half a second after the shot");
        await h.Advance(request);
        Assert.Equal((1u, FiniteWorkRequestResult.Empty), (h.Committed.FiniteWorkActuators[0].OccurrenceCount, h.Committed.FiniteWorkActuators[0].LastResult));
    }

    /// <summary>A Weight, small to as large as the chamber admits, put into a cannon raised to 60° slides against the barrel's lower wall
    /// and reads seated in every tick of its second second, on under a small part of a tick's surface points. At 90° it stands where it
    /// was put, 20 mm off the axis. Defect: a load that touches the wall, 1 mm from the limit of the chamber, taken for one that sticks
    /// out → the loaded cannon never fires.</summary>
    [Theory]
    [InlineData(2.9f, 60f)]
    [InlineData(4f, 60f)]
    [InlineData(5f, 60f)]
    [InlineData(2.9f, 90f)]
    [InlineData(5f, 90f)]
    public void AWeightAgainstTheBarrelsWallIsSeated(float mass, float degrees)
    {
        var angle = degrees * MathF.PI / 180f;
        var raised = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle);
        // The Weight's axis along the barrel, its base just above the breech.
        var along = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle - MathF.PI / 2f);
        var muzzle = new Vector3(0f, 4f, 0f);
        var at = muzzle + Vector3.Transform(new Vector3(.02f, -.545f, 0f), along);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            new(new(1), WorkshopCadenceSettings.Default(), new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("cannon"), new(1), muzzle.X, muzzle.Y, 0f, raised.X, raised.Y, raised.Z, raised.W),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("weight"), new(2), at.X, at.Y, 0f, along.X, along.Y, along.Z, along.W,
                    new InstanceParameterCollection([new KeyValuePair<ParameterId, float>(new("mass"), mass)])))), new(1, 2));
        var points = new List<long>();
        var end = SpatialQueryTests.StepFixture(scene, 240, (tick, diagnostics, state) =>
        {
            points.Add(diagnostics.RegionPoints + diagnostics.ExitSweepPoints);
            if (tick > 120) Assert.Equal(ChamberPhase.Seated, Assert.Single(PhysicsGpuAbi.ReadChamberRegions(state.World)).Phase);
        });
        var across = Vector3.Transform(end[new GpuBodyId(2)].Position - muzzle, Quaternion.Conjugate(along)).X;
        Assert.True(degrees < 90f ? across > .05f : MathF.Abs(across - .02f) < .005f, $"rests {across} m off the axis");
        Assert.True(points.Max() <= 5_000, $"{points.Max()} points in tick {points.IndexOf(points.Max()) + 1}");
    }

    [Fact]
    public async Task TwoPhysicalOccupantsPresentUnavailableAndResetToEmpty()
    {
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        var cannon = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("cannon"), new(1), 0f, 3f, 0f,
            rotation.X, rotation.Y, rotation.Z, rotation.W);
        var first = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("ball"), new(2), 0f, 3f, 0f, 0f, 0f, 0f, 1f);
        var second = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("ball"), new(3), 0f, 3.75f, 0f, 0f, 0f, 0f, 1f);
        await using var h = await WorkshopIntegrationHarness.Running(
            new(new(2), WorkshopCadenceSettings.Default(), new(cannon, first, second)));
        await h.Advance(1);
        Assert.Equal(ChamberPhase.Ambiguous, h.Committed.ChamberRegions[0].Phase);
        Assert.Equal(2u, h.Committed.ChamberRegions[0].Occupancy);
        AssertUnavailableCue(h);
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        await h.Reset();
        Assert.Equal(ChamberPhase.Empty, h.Committed.ChamberRegions[0].Phase);
        AssertUnavailableCue(h);
    }

    private static void AssertUnavailableCue(WorkshopIntegrationHarness h)
    {
        var cue = h.Presentation!.Advance(AnimationTestTime.Seconds(h.Committed.Tick.Value / 120d))
            .Where(sample => sample.Owner == new GpuBodyId(1)).OrderBy(sample => sample.Binding)
            .Select(sample => BitConverter.UInt32BitsToSingle(sample.Value.CanonicalBits)).ToArray();
        Assert.Equal(-70f * MathF.PI / 180f, cue[1]);
        Assert.Equal(new[] { 85f / 255f, 101f / 255f, 115f / 255f }, cue[2..5]);
    }


    [Theory]
    [InlineData(5f, FiniteWorkRequestResult.Uncharged)]
    [InlineData(10f, FiniteWorkRequestResult.Empty)]
    public async Task AnExpiredAttemptDoesNotWaitForChargeOrArrival(float height, FiniteWorkRequestResult refusal)
    {
        await using var h = await WorkshopIntegrationHarness.Running(Vertical(initialHeight: height, clockInterval: 1f));
        await h.Advance(130);
        Assert.Equal(refusal, h.Committed.FiniteWorkActuators[0].LastResult);
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        await h.Advance(100); // full at 228 ticks (CAT-016 §9: 114 J at 60 W), ready before the clock's next request at 240
        Assert.Equal(ChamberPhase.Seated, h.Committed.ChamberRegions[0].Phase);
        Assert.Equal(Capacity, h.Committed.EnergyStores[0].Energy.Value);
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        Assert.DoesNotContain(h.Records, record => record.Kind == SimulationEventKind.FiniteWorkReleased);
        for (var tick = 0; tick < 90 && h.Committed.FiniteWorkActuators[0].OccurrenceCount == 0; tick++)
            await h.Advance(1);
        Assert.Equal(FiniteWorkRequestResult.Fired, h.Committed.FiniteWorkActuators[0].LastResult);
        Assert.Equal(1u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        Assert.Equal(2UL, Assert.Single(h.Records, record => record.Kind == SimulationEventKind.FiniteWorkReleased).Other);
        await h.Reset();
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
    }


    [Fact]
    public async Task HiddenReleaseRetainsOneVisibleRecoilFrameAndResetCancelsIt()
    {
        var construction = Vertical();
        await using var h = await WorkshopIntegrationHarness.Running(construction);
        var sleeve = WorkshopDeclaredPresentation.Targets(CompiledSceneFixture.Compile(construction))
            .Single(target => target.Owner == new GpuBodyId(1) && target.Binding == 5).Target;
        h.Presentation!.SetVisible(sleeve, AnimationProperty.LocalTranslation, false);
        await h.Advance(324); // after the two-second shot and its authored0.53s clip, before another request
        Assert.Single(h.Records, record => record.Kind == SimulationEventKind.FiniteWorkReleased);
        Assert.DoesNotContain(h.Presentation.Advance(AnimationTestTime.Seconds(2.7)), sample => sample.Owner == new GpuBodyId(1));
        h.Presentation.SetVisible(sleeve, AnimationProperty.LocalTranslation, true);
        float Sleeve(double seconds) => BitConverter.UInt32BitsToSingle(h.Presentation.Advance(AnimationTestTime.Seconds(seconds))
            .Single(sample => sample.Owner == new GpuBodyId(1) && sample.Binding == 5).Value.CanonicalBits);
        Assert.InRange(Sleeve(2.7) - (-.22f - .16f * MathF.Tanh(1f)), -.005f, .005f);
        Assert.Equal(-.22f, Sleeve(2.71));
        Assert.Equal(-.22f, Sleeve(3));
        var count = h.Committed.FiniteWorkActuators[0].OccurrenceCount;
        await h.Reset();
        Assert.Equal(1u, count);
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        Assert.Equal(-.22f, BitConverter.UInt32BitsToSingle(h.Presentation!.Advance(AnimationTestTime.Seconds(0))
            .Single(sample => sample.Owner == new GpuBodyId(1) && sample.Binding == 5).Value.CanonicalBits));
    }


    [Fact]
    public async Task PauseRetainsTheClockRequestUntilStepAndResumeDoesNotReplayIt()
    {
        await using var h = await WorkshopIntegrationHarness.Running(Vertical());
        await h.Advance(240); // authored two-second clock boundary at the declared120Hz commit cadence
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        Assert.Equal(ChamberPhase.Seated, h.Committed.ChamberRegions[0].Phase);
        Assert.Equal(Capacity, h.Committed.EnergyStores[0].Energy.Value);
        await h.Require(WorkshopCommandKind.Pause);
        var pausedTick = h.Committed.Tick;
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        await h.Require(WorkshopCommandKind.Step);
        Assert.Equal(pausedTick.Value + 1, h.Committed.Tick.Value);
        Assert.Equal(1u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        float Sleeve(PhysicalTime master) => BitConverter.UInt32BitsToSingle(h.Presentation!.Advance(h.Schedule, master)
            .Single(sample => sample.Owner == new GpuBodyId(1) && sample.Binding == 5).Value.CanonicalBits);
        var first = Sleeve(AnimationTestTime.Seconds(10));
        Assert.True(first < -.22f, "The accepted step must show its actual recoil.");
        Assert.Equal(first, Sleeve(AnimationTestTime.Seconds(20))); // stopped world time, independently advancing master
        await h.Require(WorkshopCommandKind.Resume);
        await h.Advance(1);
        Assert.Equal(1u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        Assert.Single(h.Records, record => record.Kind == SimulationEventKind.FiniteWorkReleased);
        await h.Reset();
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
    }

    internal static WorkshopConstruction Vertical(bool powered = true, float initialHeight = 5f, float clockInterval = 2f)
    {
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        var cannon = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("cannon"), new(1), 0, 3, 0, q.X, q.Y, q.Z, q.W);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("ball"), new(2), 0, initialHeight, 0, 0, 0, 0, 1);
        var clock = PlacedParts.Clock(new(3), -4, 3, 0, 0, 0, 0, 1, clockInterval);
        var battery = PlacedParts.Battery(new(4), -7, 3, 0);
        var wires = new List<WorkshopConnection>
        {
            new(new(4), new PortId("Supply"), new(3), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
            new(new(3), new PortId("ActivationOut"), new(1), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)
        };
        if (powered) wires.Add(new(new(4), new PortId("Supply"), new(1), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical));
        return new(new(2), WorkshopCadenceSettings.Default(), new(cannon, ball, clock, battery), Connections: new(wires.ToArray()));
    }





    [Fact]
    public async Task OpeningTheMuzzleGateDoesNotReplayAnExpiredRequest()
    {
        var vertical = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        IWorkshopInstance Part(string kind, ulong id, Vector3 position, Quaternion rotation) =>
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new(kind), new(id), position.X, position.Y, position.Z,
                rotation.X, rotation.Y, rotation.Z, rotation.W);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
            new(Part("cannon", 1, new(0f, 3f, 0f), vertical),
                Part("ball", 2, new(0f, 3f, 0f), Quaternion.Identity),
                PlacedParts.Clock(new(3), -4f, 3f, 0f, 0f, 0f, 0f, 1f, 2f),
                PlacedParts.Battery(new(4), -7f, 3f, 0f),
                Part("delay", 5, new(-5f, 6f, -2f), Quaternion.Identity),
                Part("latch", 6, new(3f, 5f, 2f), Quaternion.Identity),
                Part("powered_gate", 7, new(0f, 3.8f, 0f), vertical)), Connections: new(
                    new(new(4), new PortId("Supply"), new(1), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
                    new(new(4), new PortId("Supply"), new(3), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
                    new(new(4), new PortId("Supply"), new(6), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
                    new(new(3), new PortId("ActivationOut"), new(1), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation),
                    new(new(3), new PortId("ActivationOut"), new(5), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation),
                    new(new(5), new PortId("ActivationOut"), new(6), new PortId("SetIn"), WorkshopConnectionDomain.Activation),
                    new(new(6), new PortId("Supply"), new(7), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)));
        await using var h = await WorkshopIntegrationHarness.Running(construction);
        var blade = construction.Instances.Identities[new(7)].Sliders[0].Body;
        Assert.True(h.Committed.Bodies.TryGet(blade, out var closed));
        await h.Advance(300); // after the authored two-second attempt, before the one-second delay opens the gate
        Assert.Equal(FiniteWorkRequestResult.Obstructed, h.Committed.FiniteWorkActuators[0].LastResult);
        AssertUnavailableCue(h);
        Assert.Equal(Capacity, h.Committed.EnergyStores[0].Energy.Value);
        Assert.Equal(0f, h.Committed.EnergyStores[0].Released.Value);
        Assert.DoesNotContain(h.Records, record => record.Kind == SimulationEventKind.FiniteWorkReleased);
        await h.Advance(170); // after opening, still before the clock's next four-second request
        Assert.True(h.Committed.Bodies.TryGet(blade, out var open));
        var opening = MathF.Abs((open.Body.Cell.X + open.Body.Local.X - closed.Body.Cell.X - closed.Body.Local.X) / 16f);
        Assert.True(opening > 1.1f, "The blade must actually clear its0.72m half-width plus the ball's0.35m extent.");
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        Assert.Equal(Capacity, h.Committed.EnergyStores[0].Energy.Value);
        Assert.DoesNotContain(h.Records, record => record.Kind == SimulationEventKind.FiniteWorkReleased);
        for (var tick = 0; tick < 130 && h.Committed.FiniteWorkActuators[0].OccurrenceCount == 0; tick++)
            await h.Advance(1);
        var shot = Assert.Single(h.Records, record => record.Kind == SimulationEventKind.FiniteWorkReleased);
        Assert.Equal(2UL, shot.Other);
        Assert.Equal(ShotCharge, shot.Magnitude, ChargeTolerance);
        Assert.Equal(FiniteWorkRequestResult.Fired, h.Committed.FiniteWorkActuators[0].LastResult);
        await h.Reset();
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        Assert.Equal(0f, h.Committed.EnergyStores[0].Energy.Value);
    }

    // A supplied default Cannon (114 J, 100 W) on any mount fires its seated 1 kg ball along its authored barrel on the clock's request
    // (CAT-016 §9; Physics Core §5.5 finite-work actuator): the release row's impulse is capped at the full store over the target,
    // 114 J ÷ 12 m/s = 9.5 N·s (ε_v dropped, 0.0008 %), so the ball's axial speed changes by 9.5 m/s less what one tick of gravity changes along
    // the barrel (g·T ≤ 0.082 m/s), one tick of the ball's declared drag at that speed (v·(1 − e^(−c·T))) and, on a tilted barrel, one
    // tick of wall friction (at most μ·g·T, μ = √(μ_ball·μ_cannon) the pair friction of the two packages' declared materials, 0.3, and
    // the barrel wall carrying at most the ball's weight across the axis, 0.025 m/s), and the store is debited the row's charge, that
    // impulse times the ball's committed axial speed (within the same tick's change). Failure excluded: a mount that aims
    // the shot elsewhere, or a shot paid more than its work. The
    // ball falls freely inside the chamber before the shot, so a barrel pointing up starts it moving down the axis and a 1 J store
    // (0.083 N·s) would leave it falling and charge nothing.
    [Theory]
    [InlineData(0f, 0f, 0f)]
    [InlineData(0f, 90f, 0f)]
    [InlineData(0f, 0f, 90f)]
    [InlineData(0f, 30f, 75f)]
    [InlineData(30f, 45f, 60f)]
    public async Task SuppliedAuthoredMountLaunchesOnItsClockRequest(float xDegrees, float yDegrees, float zDegrees)
    {
        var radians = MathF.PI / 180f;
        var rotation = Quaternion.CreateFromYawPitchRoll(yDegrees * radians, xDegrees * radians, zDegrees * radians);
        var cannon = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("cannon"), new(1), 0f, 3f, 0f,
            rotation.X, rotation.Y, rotation.Z, rotation.W, new([new(new("capacity"), 114f), new(new("charge_power"), 100f)]));
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("ball"), new(2), 0f, 3f, 0f, 0f, 0f, 0f, 1f);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
            new(cannon, ball, PlacedParts.Clock(new(3), -4f, 3f, 0f, 0f, 0f, 0f, 1f, .1f),
                PlacedParts.Battery(new(4), -7f, 3f, 0f)), Connections: new(
                new(new(4), new PortId("Supply"), new(1), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
                new(new(4), new PortId("Supply"), new(3), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
                new(new(3), new PortId("ActivationOut"), new(1), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)));
        await using var h = await WorkshopIntegrationHarness.Running(construction);
        var charged = false;
        var seated = false;
        WorkshopRead before = h.Committed;
        for (var tick = 0; tick < 240 && h.Committed.FiniteWorkActuators[0].OccurrenceCount == 0; tick++)
        {
            before = h.Committed;
            charged |= before.EnergyStores[0].Energy.Value == 114f;
            seated |= before.ChamberRegions[0].Phase == ChamberPhase.Seated;
            await h.Advance(1);
        }
        Assert.True(charged);
        Assert.True(seated);
        var shot = Assert.Single(h.Records, record => record.Kind == SimulationEventKind.FiniteWorkReleased);
        Assert.Equal(2UL, shot.Other);
        Assert.True(before.Bodies.TryGet(new(2), out var prior));
        Assert.True(h.Committed.Bodies.TryGet(new(2), out var after));
        var change = new Vector3(after.Body.Velocity.X - prior.Body.Velocity.X,
            after.Body.Velocity.Y - prior.Body.Velocity.Y, after.Body.Velocity.Z - prior.Body.Velocity.Z);
        var axis = Vector3.Transform(Vector3.UnitX, rotation);
        const float impulse = 114f / 12f, gravityTick = 9.81f / 120f; // CAT-016 §9: the 114 J store over the declared 12 m/s target
        var allowance = gravityTick + impulse * (1f - MathF.Exp(-LawBalls.Drag(LawBall.Basketball) / 120f));
        var friction = MathF.Sqrt(new CuriousContraptions.Elements.Ball.BallElementDeclaration().SceneBodies.Single().Material.Friction *
            new CuriousContraptions.Elements.Cannon.CannonElementDeclaration().SceneBodies.Single().Material.Friction);
        var wallFriction = friction * gravityTick;
        Assert.InRange(Vector3.Dot(change, axis), impulse - allowance - wallFriction, impulse + allowance);
        var axial = Vector3.Dot(new Vector3(after.Body.Velocity.X, after.Body.Velocity.Y, after.Body.Velocity.Z), axis);
        Assert.InRange(shot.Magnitude, impulse * (axial - allowance), impulse * (axial + allowance));
        // A 0.1 m/s transverse allowance excludes a visibly wrong aim without pinning the incidental trigger substep.
        Assert.InRange((change - axis * Vector3.Dot(change, axis)).Length(), 0f, .1f);
        await h.Reset();
        Assert.Equal(0f, h.Committed.EnergyStores[0].Energy.Value);
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
    }

    // The production package compiled at each named mount, its default store full (CAT-016 §9, 114 J), the ball seated at rest, and one
    // release request in the first substep of a tick (Physics Core §5.5, the physical request route). A 10 mm wall across the muzzle
    // blocks the padded exit sweep: the request reads Obstructed, nothing is paid and the ball moves at most one tick of gravity,
    // g·T = 0.082 m/s (failure excluded: a launcher firing into a wall). Without the wall the same request reads Fired and the ball
    // leaves along the authored barrel: its axial speed at least the 9.5 m/s the capped row gives less one tick of gravity, the
    // ball's declared drag and wall friction (the allowances of SuppliedAuthoredMountLaunchesOnItsClockRequest), and at most 0.1 m/s
    // across the barrel (the same aim allowance; failure excluded: a mount that aims the shot elsewhere).
    [Theory]
    [InlineData(0f, 0f, 0f, false)]
    [InlineData(0f, 30f, 75f, false)]
    [InlineData(30f, 45f, 60f, false)]
    [InlineData(0f, 0f, 0f, true)]
    [InlineData(0f, 30f, 75f, true)]
    [InlineData(30f, 45f, 60f, true)]
    public void AuthoredMountAimsAlongItsBarrelAndTenMillimetreMuzzleWallRefuses(float xDegrees, float yDegrees, float zDegrees,
        bool blocked)
    {
        var radians = MathF.PI / 180f;
        var rotation = Quaternion.CreateFromYawPitchRoll(yDegrees * radians, xDegrees * radians, zDegrees * radians);
        IWorkshopInstance Part(string kind, ulong id) => WorkshopInput.Generic(RuntimeTestServices.Bundle,
            new(kind), new(id), 0f, 3f, 0f, rotation.X, rotation.Y, rotation.Z, rotation.W);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(Part("cannon", 1), Part("ball", 2)));
        var source = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(101, 206), new(1)).Physics;
        var bodies = source.Bodies.ToArray().ToList();
        var colliders = source.Colliders.ToArray().ToList();
        var next = source.NextIdentity;
        if (blocked)
        {
            var wall = new GpuBodyId(next++);
            bodies.Add(bodies.Single(body => body.Id == new GpuBodyId(1)) with { Id = wall, Owner = wall });
            colliders.Add(new(new(next++), wall, colliders.First(value => value.Body == new GpuBodyId(1)).Material,
                CuriousContraptions.Abstractions.ColliderShapeKind.Box, new(new(.7f, 0f, 0f), CanonicalRotation.Identity), new(0f), new(.005f, 1f, 1f)));
        }
        var physics = RuntimeTestServices.Core.CreatePhysicsScene(source.Document, next, bodies.ToArray(), colliders.ToArray(),
            source.Materials, source.Sensors, source.Guides, source.Triggers, source.ContactWorks, source.OrientationSensors,
            source.Electrical.Sources, source.Electrical.Bindings, source.Prismatics, source.SupplyGraph.Nodes, source.SupplyGraph.Edges,
            source.ContactLoadSensors, source.PrismaticDrives, source.TensileSpans, source.Revolutes, source.CompliantSurfaces,
            source.RevoluteDrives, source.RopeGuides, source.Transmissions, source.DrivenSurfaces,
            source.EnergyStores.ToArray().Select(store => store with { InitialEnergy = store.Capacity }).ToArray(),
            source.ChamberRegions, source.FiniteWorkActuators, source.GasStores, source.GasShapes, source.InventoryMasses,
            source.AmbientLoads, source.IntegrityObservers, source.AirflowSources, source.AirflowReceivers, source.RotaryAirflowCaptures,
            source.CoordinateTravelObservers, targetClassCount: source.TargetClassCount);
        var admitted = PhysicsGpuAbi.Admission(physics, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var actuator = Assert.Single(physics.FiniteWorkActuators.ToArray()).Id;
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0f),
            new(new(1), new(1), new(1), new(0, 0f), new(0f), ActivationCauseKind.Physical));
        var inputs = new PhysicsTickInputs(SupplyRoutes.Enables(physics), SupplyRoutes.Open(physics))
        {
            DriveStores = SupplyRoutes.NoStores(physics),
            PhysicalRequests = [new(PhysicalRequestTarget.ForActuator(actuator), CuriousContraptions.Abstractions.Mechanical.PhysicalRequestOperation.Release, occurrence)]
        };
        var candidate = new byte[admitted.Length];
        var interactions = new CuriousContraptions.Simulation.WorkshopPhysicsEngine().Advance(admitted, candidate, inputs, PhysicsInteractionSnapshot.Empty);
        _ = PhysicsGpuAbi.ValidateCandidate(candidate, admitted, new(1), interactions, PhysicsInteractionSnapshot.Empty);
        var work = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate));
        var store = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(candidate));
        var ball = LawState.Read(physics, candidate, new(2)).Velocity;
        const float gravityTick = 9.81f / 120f;
        Assert.Equal(blocked ? FiniteWorkRequestResult.Obstructed : FiniteWorkRequestResult.Fired, work.LastResult);
        Assert.Equal(blocked ? 0u : 1u, work.OccurrenceCount);
        if (blocked)
        {
            Assert.InRange(ball.Length(), 0f, gravityTick);
            Assert.Equal((Capacity, 0f), (store.Energy.Value, store.Released.Value));
            return;
        }
        var axis = Vector3.Transform(Vector3.UnitX, rotation);
        var allowance = gravityTick + ShotImpulse * (1f - MathF.Exp(-LawBalls.Drag(LawBall.Basketball) / 120f));
        var friction = MathF.Sqrt(new CuriousContraptions.Elements.Ball.BallElementDeclaration().SceneBodies.Single().Material.Friction *
            new CuriousContraptions.Elements.Cannon.CannonElementDeclaration().SceneBodies.Single().Material.Friction);
        Assert.InRange(Vector3.Dot(ball, axis), ShotImpulse / BallMass - allowance - friction * gravityTick, ShotImpulse / BallMass + allowance);
        Assert.InRange((ball - axis * Vector3.Dot(ball, axis)).Length(), 0f, .1f);
        Assert.Equal(ShotCharge, store.Released.Value, ChargeTolerance);
    }

    [Theory]
    [InlineData(0f, true)]
    [InlineData(.05f, true)]
    [InlineData(0f, false)]
    public async Task ClockDelayLatchAndGateFeedADistinctSecondBall(float feederX, bool suppliedGate)
    {
        IWorkshopInstance Part(string kind, uint id, float x, float y, float z, float degrees = 0f)
        {
            var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, degrees * MathF.PI / 180f);
            return WorkshopInput.Generic(RuntimeTestServices.Bundle, new(kind), new(id), x, y, z,
                rotation.X, rotation.Y, rotation.Z, rotation.W);
        }
        var parts = new WorkshopInstances(Part("cannon", 1, 0, 3, 0, 75), Part("ball", 2, 0, 3, 0),
            Part("ball", 3, feederX, 8.8f, 0), Part("battery", 4, -4, 3, 2), Part("clock", 5, -3, 5, -2),
            Part("delay", 6, -5, 6, -2), Part("latch", 7, 3, 5, 2), Part("powered_gate", 8, feederX, 8, 0, 90));
        var wires = new List<WorkshopConnection>
        {
            new(new(4), new PortId("Supply"), new(1), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
            new(new(4), new PortId("Supply"), new(5), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
            new(new(4), new PortId("Supply"), new(7), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
            new(new(5), new PortId("ActivationOut"), new(1), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation),
            new(new(5), new PortId("ActivationOut"), new(6), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation),
            new(new(6), new PortId("ActivationOut"), new(7), new PortId("SetIn"), WorkshopConnectionDomain.Activation)
        };
        if (suppliedGate) wires.Add(new(new(7), new PortId("Supply"), new(8), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical));
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), parts, Connections: new(wires.ToArray()));
        await using var h = await WorkshopIntegrationHarness.Running(construction);
        await h.Advance(1440); // twelve-second stall guard; authored clock/delay periods remain unchanged
        var shots = h.Records.Where(value => value.Kind == SimulationEventKind.FiniteWorkReleased).ToArray();
        Assert.Equal(suppliedGate ? 2 : 1, shots.Length);
        Assert.Equal(2UL, shots[0].Other);
        if (suppliedGate)
        {
            Assert.Equal(3UL, shots[1].Other);
            Assert.True(shots[0].Ordinal < shots[1].Ordinal);
        }
        else
        {
            Assert.True(h.Committed.Bodies.TryGet(new(3), out var held));
            var bladeId = construction.Instances.Identities[new(8)].Sliders[0].Body;
            Assert.True(h.Committed.Bodies.TryGet(bladeId, out var blade));
            var collider = Assert.Single(h.Simulation.Scene.Physics.Colliders.ToArray(), value => value.Body == bladeId);
            var rotation = new Quaternion(blade.Rotation.X, blade.Rotation.Y, blade.Rotation.Z, blade.Rotation.W);
            var localRotation = new Quaternion(collider.Pose.Rotation.X, collider.Pose.Rotation.Y, collider.Pose.Rotation.Z, collider.Pose.Rotation.W);
            var shapeRotation = Quaternion.Normalize(rotation * localRotation);
            Vector3 Position(CanonicalBody body) => new((body.Cell.X + body.Local.X) / 16f,
                (body.Cell.Y + body.Local.Y) / 16f, (body.Cell.Z + body.Local.Z) / 16f);
            var centre = Position(blade.Body) + Vector3.Transform(new Vector3(collider.Pose.Translation.X,
                collider.Pose.Translation.Y, collider.Pose.Translation.Z), rotation);
            var relative = Vector3.Transform(Position(held.Body) - centre, Quaternion.Conjugate(shapeRotation));
            // Relative to the actual closed blade: sphere stays over its footprint, with no visible centimetre-sized support gap.
            var normal = Vector3.Transform(Vector3.UnitX, shapeRotation);
            var ballRotation = new Quaternion(held.Rotation.X, held.Rotation.Y, held.Rotation.Z, held.Rotation.W);
            var supportGap = float.PositiveInfinity;
            foreach (var child in h.Simulation.Scene.Physics.Colliders)
            {
                if (child.Body != new GpuBodyId(3) || child.Participation == CollisionParticipation.Disabled) continue;
                var childRotation = Quaternion.Normalize(ballRotation * new Quaternion(child.Pose.Rotation.X,
                    child.Pose.Rotation.Y, child.Pose.Rotation.Z, child.Pose.Rotation.W));
                var childCentre = Position(held.Body) + Vector3.Transform(new Vector3(child.Pose.Translation.X,
                    child.Pose.Translation.Y, child.Pose.Translation.Z), ballRotation);
                var shape = new HollowPartner(child.Shape, childCentre, Vector3.Transform(Vector3.UnitX, childRotation),
                    Vector3.Transform(Vector3.UnitY, childRotation), Vector3.Transform(Vector3.UnitZ, childRotation),
                    child.Radius.Value, child.HalfExtents.X, child.HalfExtents.Y, child.HalfExtents.Z);
                var bottom = MaterialSupport.Point(shape, -normal);
                supportGap = MathF.Min(supportGap, Vector3.Dot(bottom - centre, normal) - collider.HalfExtents.X);
            }
            Assert.InRange(supportGap, -.01f, .01f);
            Assert.InRange(MathF.Abs(relative.Y), 0f, collider.HalfExtents.Y);
            Assert.InRange(MathF.Abs(relative.Z), 0f, collider.HalfExtents.Z);
        }
        Assert.Equal(8, h.Simulation.Scene.Owners.Length);
        Assert.Equal((suppliedGate ? 2 : 1) * ShotCharge, h.Committed.EnergyStores[0].Released.Value, (suppliedGate ? 2 : 1) * ChargeTolerance);
        await h.Reset();
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        Assert.Equal(0f, h.Committed.EnergyStores[0].Energy.Value);
    }

    [Fact]
    public async Task TwentyRunResetsAndFiveSaveLoadsRestoreOnlyAuthoredConstruction()
    {
        var construction = Vertical();
        for (var load = 0; load < 5; load++)
        {
            var saved = new WorkshopSavedConstruction(construction, new(5));
            var decoded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply,
                RuntimeTestServices.Bundle, SaveFixture.Elements,
                WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
            Assert.Equal(saved, decoded); // decoded typed construction, never serialized buffer identity
            construction = decoded.Construction;
            await using var h = await WorkshopIntegrationHarness.Building(construction);
            for (var reset = 0; reset < 4; reset++)
            {
                await h.Run(); await h.Advance(250);
                Assert.Equal(1u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
                Assert.Equal(ShotCharge, h.Committed.EnergyStores[0].Released.Value, ChargeTolerance);
                await h.Reset();
                Assert.Equal(new SimulationTick(0), h.Committed.Tick);
                Assert.Equal(new PhysicalCommitRevision(0), h.Committed.PhysicalRevision);
                Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
                Assert.Null(h.Committed.FiniteWorkActuators[0].LastResult);
                Assert.Equal(default, h.Committed.FiniteWorkActuators[0].LastPayload);
                Assert.Equal(0f, h.Committed.EnergyStores[0].Energy.Value);
                Assert.Equal(0f, h.Committed.EnergyStores[0].Released.Value);
                Assert.Equal(ChamberPhase.Empty, h.Committed.ChamberRegions[0].Phase);
                Assert.True(h.Committed.Bodies.TryGet(new(2), out var body));
                Assert.Equal(5f, (body.Body.Cell.Y + body.Body.Local.Y) / 16f);
                Assert.Equal(Vector3.Zero, new Vector3(body.Body.Velocity.X, body.Body.Velocity.Y, body.Body.Velocity.Z));
            }
        }
    }

    [Fact]
    public async Task GravityReturnsTheSameBallForAnotherPaidShot()
    {
        await using var h = await WorkshopIntegrationHarness.Building(Vertical());
        await h.Run();
        var departed = false;
        var returned = false;
        for (var tick = 0; tick < 1440 && h.Committed.FiniteWorkActuators[0].OccurrenceCount < 2; tick++)
        {
            await h.Advance(1);
            var work = h.Committed.FiniteWorkActuators[0];
            if (work.OccurrenceCount == 1)
            {
                departed |= h.Committed.ChamberRegions[0].Phase == ChamberPhase.Empty;
                returned |= departed && h.Committed.ChamberRegions[0].Phase == ChamberPhase.Seated;
            }
        }
        Assert.True(departed, "The first launched ball must leave the chamber.");
        Assert.True(returned, "Gravity must return that ball to a seated chamber before another shot.");
        Assert.True(h.Committed.FiniteWorkActuators[0].OccurrenceCount == 2,
            $"Reload guard: actuator={h.Committed.FiniteWorkActuators[0]}, chamber={h.Committed.ChamberRegions[0]}, store={h.Committed.EnergyStores[0]}");
        Assert.Equal(1, h.Committed.Bodies.Count);
        Assert.Equal(2 * ShotCharge, h.Committed.EnergyStores[0].Released.Value, 2 * ChargeTolerance);
        var events = h.Records.Where(value => value.Kind == SimulationEventKind.FiniteWorkReleased).ToArray();
        Assert.Equal(2, events.Length);
        Assert.All(events, value => Assert.Equal(2UL, value.Other));
        Assert.True(events[0].Sequence < events[1].Sequence && events[0].Ordinal < events[1].Ordinal);
        await h.Reset();
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        Assert.Equal(0f, h.Committed.EnergyStores[0].Energy.Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PhysicalLoadChargesAndFiresOnlyWithItsSeparateSupply(bool powered)
    {
        var construction = Vertical(powered);
        await using var h = await WorkshopIntegrationHarness.Building(construction);
        var ids = construction.Instances.Identities[new(1)];
        var actuator = ids.FiniteWorkActuators[new(1)];
        var store = ids.EnergyStores[new(1)];
        Assert.Equal(0f, h.Committed.EnergyStores[0].Energy.Value);
        await h.Run();
        var seated = false;
        var ready = false;
        var partialCharge = false;
        var loading = false;
        WorkshopRead? shot = null;
        for (var tick = 0; tick < 360; tick++) // three seconds: generous guard after the authored two-second trigger
        {
            await h.Advance(1);
            var chamber = h.Committed.ChamberRegions[0];
            var charge = h.Committed.EnergyStores[0].Energy.Value;
            var cue = h.Presentation!.Advance(AnimationTestTime.Seconds(h.Committed.Tick.Value / 120d))
                .Where(sample => sample.Owner == new GpuBodyId(1)).OrderBy(sample => sample.Binding)
                .Select(sample => BitConverter.UInt32BitsToSingle(sample.Value.CanonicalBits)).ToArray();
            Assert.Equal(6, cue.Length);
            Assert.Equal(MathF.Max(.001f, charge / Capacity), cue[0]); // defined package mapping, not an interpolated range
            if (chamber.Phase == ChamberPhase.Departing)
            {
                Assert.Equal(-70f * MathF.PI / 180f, cue[1]);
                Assert.Equal(new[] { 85f / 255f, 101f / 255f, 115f / 255f }, cue[2..5]);
            }
            if (chamber.Phase == ChamberPhase.Loading)
            {
                loading = true;
                Assert.Equal(-70f * MathF.PI / 180f, cue[1]);
                Assert.Equal(new[] { 85f / 255f, 101f / 255f, 115f / 255f }, cue[2..5]);
            }
            if (chamber.Phase == ChamberPhase.Seated && charge > 0f && charge < Capacity)
            {
                partialCharge = true;
                Assert.Equal(-70f * MathF.PI / 180f, cue[1]);
                Assert.Equal(new[] { 102f / 255f, 184f / 255f, 201f / 255f }, cue[2..5]);
            }
            if (chamber.Phase == ChamberPhase.Seated && charge == Capacity)
            {
                Assert.Equal(0f, cue[1]);
                Assert.Equal(new[] { 247f / 255f, 203f / 255f, 82f / 255f }, cue[2..5]);
            }
            seated |= chamber.Phase == ChamberPhase.Seated;
            ready |= chamber.Phase == ChamberPhase.Seated && h.Committed.EnergyStores[0].Energy.Value == Capacity;
            if (h.Committed.FiniteWorkActuators[0].OccurrenceCount > 0) { shot = h.Committed; break; }
        }
        Assert.True(loading, "A physically arriving ball must first expose Loading.");
        Assert.True(seated, "The real falling ball must settle in the physical barrel before release.");
        if (powered)
        {
            Assert.True(ready);
            Assert.True(partialCharge);
            Assert.True(shot.HasValue, "A charged seated ball needs one accepted launch after the clock trigger.");
            var released = Assert.IsType<WorkshopRead>(shot);
            var work = released.FiniteWorkActuators[0];
            Assert.Equal(actuator, work.Id); Assert.Equal(store, work.Store);
            Assert.Equal(FiniteWorkRequestResult.Fired, work.LastResult);
            Assert.Equal(new GpuBodyId(2), work.LastPayload);
            Assert.Equal(1u, work.OccurrenceCount);
            Assert.Equal(ShotCharge, work.LastDebit.Value, ChargeTolerance);
            Assert.True(released.Bodies.TryGet(new(2), out var ball));
            // The default store can lift its 1 kg ball several metres; the first completed
            // interval includes ordinary gravity and drag, so it is not an exact speed golden.
            Assert.InRange(ball.Body.Velocity.Y, 8f, 10f);
            var occurrence = Assert.Single(h.Records, value => value.Kind == SimulationEventKind.FiniteWorkReleased);
            Assert.Equal(actuator.Value, occurrence.Source.Value);
            Assert.Equal(2UL, occurrence.Other);
            Assert.InRange(occurrence.Magnitude - work.LastDebit.Value, -.005f, .005f);
            var eventSeconds = (occurrence.Ordinal + occurrence.Phase / (double)PhysicalTime.UnitsPerOrdinal) / PhysicalTime.Frequency;
            float Sleeve(double seconds) => BitConverter.UInt32BitsToSingle(h.Presentation!.Advance(AnimationTestTime.Seconds(seconds))
                .Single(sample => sample.Owner == new GpuBodyId(1) && sample.Binding == 5).Value.CanonicalBits);
            // A 5 mm cosmetic allowance distinguishes the visible 16 cm sleeve stroke from a missing cue.
            Assert.InRange(Sleeve(eventSeconds + .08) - (-.22f - .16f * MathF.Tanh(1f)), -.005f, .005f);
            Assert.Equal(-.22f, Sleeve(eventSeconds + .7));
            Assert.Equal(released.PhysicalRevision, h.Committed.PhysicalRevision);
            Assert.True(h.Committed.Bodies.TryGet(new(2), out var unchanged));
            Assert.Equal(ball.Body, unchanged.Body); // cosmetic evaluation cannot mutate the installed physical read
        }
        else
        {
            Assert.False(ready); Assert.False(partialCharge); Assert.Null(shot);
            Assert.Equal(-.22f, BitConverter.UInt32BitsToSingle(h.Presentation!.Advance(AnimationTestTime.Seconds(3))
                .Single(sample => sample.Owner == new GpuBodyId(1) && sample.Binding == 5).Value.CanonicalBits));
            Assert.Equal(FiniteWorkRequestResult.Uncharged, h.Committed.FiniteWorkActuators[0].LastResult);
            Assert.Equal(0f, h.Committed.EnergyStores[0].Energy.Value);
            Assert.DoesNotContain(h.Records, value => value.Kind == SimulationEventKind.FiniteWorkReleased);
        }
        Assert.Equal(1, h.Committed.Bodies.Count); // the existing payload remains the sole dynamic body
        await h.Reset();
        Assert.Equal(0f, h.Committed.EnergyStores[0].Energy.Value);
        Assert.Equal(0u, h.Committed.FiniteWorkActuators[0].OccurrenceCount);
        Assert.Null(h.Committed.FiniteWorkActuators[0].LastResult);
        Assert.Equal(ChamberPhase.Empty, h.Committed.ChamberRegions[0].Phase);
        Assert.True(h.Committed.Bodies.TryGet(new(2), out var restored));
        Assert.Equal(Vector3.Zero, new Vector3(restored.Body.Velocity.X, restored.Body.Velocity.Y, restored.Body.Velocity.Z));
        Assert.Equal(5f, (restored.Body.Cell.Y + restored.Body.Local.Y) / 16f);
    }
}
