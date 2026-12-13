using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL acceptance (epics :4652, first half): a device-level discard and retry leaves no stale warm start. The
/// device (<see cref="WorkshopGpuDevice"/> on <c>BrowserGpuTransport</c>) stages a candidate tick, discards it, and retries the tick;
/// <c>BrowserGpuTransport.Discard</c> rolls the engine's carried state (the row warm store, capture reactions and chamber departures,
/// whose roll-back <see cref="CarriedStateRollbackTests"/> proves on each) back to the committed tick. After the retry each dynamic
/// body's committed velocity matches a fresh Run of the same construction at the same tick: linear within the Untouched Motion bound,
/// 10⁻³ m/s per tick, and angular within the retry angular bound, 10⁻³ m/s ÷ r_b, r_b the body's largest distance from its centre of
/// mass to a collider point, so its spin's surface speed is held to the same 10⁻³ m/s (failure: a part kicked, or set spinning, by
/// warm state from a discarded substep).
/// The rig: a Basketball resting on a Conveyor whose Motor's battery is authored disabled. The discarded candidate is staged with the
/// battery enabled, so it drives the belt under the ball (its friction and drive rows carry impulses no committed tick has); the retry
/// and the fresh Run keep the battery disabled, so nothing moves the ball but gravity and its contact.</summary>
public sealed class DeviceDiscardRetryTests
{
    private static readonly GpuBodyId BatteryId = new(1), MotorId = new(2), ConveyorId = new(3), BallId = new(4);

    private static WorkshopConstruction Rig(bool reversed)
    {
        IWorkshopInstance[] parts =
        [
            PlacedParts.Battery(BatteryId, -5, 4, 0, enabled: ElectricalEnable.Disabled),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), MotorId, -2f, 4f, 0f, 0, 0, 0, 1,
                new([new(new("speed"), 6f), new(new("torque"), 20f)])),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("conveyor"), ConveyorId, 0f, 4f, 0f, 0, 0, 0, 1,
                new([new(new("length"), 3f), new(new("width"), 1.2f), new(new("surface_per_radian"), .6666667f)])),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), BallId, -.5f, 4f + .12f + .34f, 0f, 0, 0, 0, 1),
        ];
        return new(new(2), WorkshopCadenceSettings.Default(), new(reversed ? parts.Reverse().ToArray() : parts),
            Connections: new([new(BatteryId, PortId.Supply, MotorId, PortId.PowerIn, WorkshopConnectionDomain.Electrical),
                new(MotorId, PortId.Drive, ConveyorId, PortId.DriveIn, WorkshopConnectionDomain.Mechanical)]));
    }

    /// <summary>r_b of each moving body, from its declared geometry: the Basketball's seam stripe reaches 0.35 m from its centre
    /// (ball.tscn, the torus's outer radius); the Conveyor roller is a 0.16 m cylinder 1.3 m wide (its corners √(0.16² + 0.65²) from
    /// its centre); the Motor rotor a 0.3 m cylinder 0.13 m wide (√(0.3² + 0.065²)).</summary>
    private static float Reach(WorkshopConstruction rig, GpuBodyId body) =>
        body == BallId ? .35f :
        body == rig.Instances.Identities[ConveyorId].Hinges[0].Body ? MathF.Sqrt(.16f * .16f + .65f * .65f) :
        body == rig.Instances.Identities[MotorId].Hinges[0].Body ? MathF.Sqrt(.3f * .3f + .065f * .065f) :
        throw new ArgumentOutOfRangeException(nameof(body), body, "Not a moving body of the rig.");

    /// <summary>Runs <paramref name="settle"/> committed ticks, stages the next tick with the battery enabled and discards it (twice when
    /// <paramref name="twice"/>), then retries that tick through the ordinary path; returns the retried read and the discarded one.</summary>
    private static async Task<(WorkshopRead Retried, WorkshopRead Discarded)> DiscardAndRetry(WorkshopConstruction rig, int settle, bool twice)
    {
        await using var harness = await WorkshopIntegrationHarness.Running(rig);
        if (settle > 0) await harness.Advance(settle);
        var before = harness.Committed;
        WorkshopRead discarded = default!;
        for (var attempt = 0; attempt < (twice ? 2 : 1); attempt++)
        {
            var controls = TickControlComposition.For(before, []);
            controls.SourceEnable[0] = ElectricalEnable.Enabled;
            var staged = await harness.Device.Advance(before, new(900001UL + (ulong)attempt), controls);
            discarded = staged.Read;
            harness.Device.Discard(staged.Sequence);
        }
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.AdvanceOne()).Outcome);
        return (harness.Committed, discarded);
    }

    private static async Task<WorkshopRead> Fresh(WorkshopConstruction rig, int ticks)
    {
        await using var harness = await WorkshopIntegrationHarness.Running(rig);
        await harness.Advance(ticks);
        return harness.Committed;
    }

    private static void AssertMatches(WorkshopConstruction rig, WorkshopRead retried, WorkshopRead fresh)
    {
        Assert.Equal(fresh.Tick, retried.Tick);
        var moving = 0;
        for (var i = 0; i < fresh.Bodies.Count; i++)
        {
            var expected = fresh.Bodies[i];
            if (expected.Body.Id != BallId && expected.Body.Id != rig.Instances.Identities[ConveyorId].Hinges[0].Body &&
                expected.Body.Id != rig.Instances.Identities[MotorId].Hinges[0].Body) continue;
            moving++;
            Assert.True(retried.Bodies.TryGet(expected.Body.Id, out var actual));
            var linear = new Vector3(actual.Body.Velocity.X - expected.Body.Velocity.X, actual.Body.Velocity.Y - expected.Body.Velocity.Y,
                actual.Body.Velocity.Z - expected.Body.Velocity.Z).Length();
            var angular = new Vector3(actual.AngularVelocity.X - expected.AngularVelocity.X,
                actual.AngularVelocity.Y - expected.AngularVelocity.Y, actual.AngularVelocity.Z - expected.AngularVelocity.Z).Length();
            Assert.True(linear <= 1e-3f, $"body {expected.Body.Id.Value}: the retried tick's velocity differs from a fresh Run's by {linear:E3} m/s");
            var bound = 1e-3f / Reach(rig, expected.Body.Id);
            Assert.True(angular <= bound,
                $"body {expected.Body.Id.Value}: the retried tick's spin differs from a fresh Run's by {angular:E3} rad/s (bound {bound:E3})");
        }
        Assert.Equal(3, moving);
    }

    private static float RollerSpin(WorkshopConstruction rig, WorkshopRead read)
    {
        Assert.True(read.Bodies.TryGet(rig.Instances.Identities[ConveyorId].Hinges[0].Body, out var roller));
        return roller.AngularVelocity.Z;
    }

    // Positive: after 30 settled ticks a discarded driven tick and its retry leave every moving body as a fresh Run leaves it. Control:
    // the discarded candidate itself drove the belt (the roller turning faster than 1 rad/s while the fresh Run's is still), so the
    // roll-back has something to undo.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADiscardedDrivenTickLeavesNoWarmStateInItsRetry(bool reversed)
    {
        var rig = Rig(reversed);
        var (retried, discarded) = await DiscardAndRetry(rig, 30, twice: false);
        var fresh = await Fresh(rig, 31);
        Assert.True(RollerSpin(rig, discarded) > 1f, $"guard: the discarded candidate drove the roller at {RollerSpin(rig, discarded)} rad/s");
        Assert.True(MathF.Abs(RollerSpin(rig, fresh)) < .05f, $"guard: the fresh Run's roller turns at {RollerSpin(rig, fresh)} rad/s");
        AssertMatches(rig, retried, fresh);
    }

    // Boundaries: two discards in a row before the retry roll back to the same committed tick, and a discard of the first tick after
    // Run (the committed state is the admitted one) leaves its retry as the fresh Run's first tick.
    [Theory]
    [InlineData(30, true, false)]
    [InlineData(0, false, false)]
    [InlineData(30, true, true)]
    [InlineData(0, false, true)]
    public async Task RepeatedOrFirstTickDiscardsLeaveNoWarmStateInTheRetry(int settle, bool twice, bool reversed)
    {
        var rig = Rig(reversed);
        var (retried, _) = await DiscardAndRetry(rig, settle, twice);
        AssertMatches(rig, retried, await Fresh(rig, settle + 1));
    }
}
