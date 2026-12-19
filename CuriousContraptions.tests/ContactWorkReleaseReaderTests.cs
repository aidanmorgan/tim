using System.Buffers.Binary;
using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The reader over L1's <c>ContactWork</c> table that decides which releases fire (Multi-Domain §1, contact work; story
/// ENGINE-ROW-KERNEL, the switch's release hook): owner and target match, admission speed, the pair's cooldown in event ordinals and
/// one release per work and target per tick, feeding <see cref="ContactRowAssembly"/>'s release rows and the Kick pass, over built
/// contact points, and the reader loaded from a compiled Run of the shipped Bumper. The Kick its release rows pay is observed on Runs
/// in <see cref="ContactWorkKickTests"/>: a fired work's launch to its target
/// (<c>AReleaseOnARunChargesItsLaunchAndTheBallRisesToTheTarget</c>), each work paid from its own store
/// (<c>TwoWorksOnOneOwnerWithOverlappingTargetsBothRelease</c>) and a kick no larger than its store pays
/// (<c>APartialKickKeepsTheRestAndTheCooldownDecidesTheNextKick</c>). One release per work and target per tick is observed there
/// too: one release however many points the pair has (<c>AFlatBoxLandingOnSeveralPointsOfOnePairReleasesOnce</c>), none again in
/// the tick once its contact carried impulse (<c>APairReleasesOncePerTickThoughItsKickedTargetClosesOnTheOwnerAgain</c>), and a
/// release again in the tick when it carried none (<c>AReleaseWhoseContactCarriedNoImpulseFiresAgainInTheSameTick</c>). A
/// discarded candidate's occurrence is forgotten by the engine's per-tick rebuild of the reader, observed on a Run by
/// DeviceDiscardRetryTests' Bumper rig.</summary>
public sealed class ContactWorkReleaseReaderTests
{
    private const ulong Work = 3, Identity = 77, TargetId = 42;
    private const float TargetSpeed = 3f, Closing = .5f;
    private const uint Cooldown = 24;

    private static (SimBody Floor, SimBody Body, ContactPoint Point) Contact()
    {
        var floor = new SimBody { Motion = RigidMotionKind.Static, Qw = 1, Principal = Quaternion.Identity, BodySlot = 0 };
        var body = new SimBody { Motion = RigidMotionKind.Dynamic, Mass = 1, InvMass = 1, Qw = 1, Principal = Quaternion.Identity,
            InvI = Vector3.One, Vy = -Closing, V0 = new(0f, -Closing, 0f), BodySlot = 1, BodyIdLow = (uint)TargetId };
        WorkshopCollisionKernels.UpdateDynamicFrame(body);
        var point = new ContactPoint { A = body, B = floor, ColA = new() { Index = 0, Body = body }, ColB = new() { Index = 1, Body = floor },
            Ny = 1, Gap = -.0001f, Px = body.CentreOfMass.X, Py = body.CentreOfMass.Y, Pz = body.CentreOfMass.Z };
        return (floor, body, point);
    }

    private static ContactWorkReleases Reader(float admission, int owner = 0, bool admitted = true)
    {
        var reader = new ContactWorkReleases();
        reader.Add(new(Work, Identity, owner, admission, TargetSpeed, 0, Cooldown), admitted ? [1] : []);
        reader.BeginTick(100);
        reader.BeginSubstep(0);
        return reader;
    }

    // A work releases on its owner's contact with a target its selector admits, at or above its admission speed (failure excluded: a
    // release on a slow touch, on a body the work does not target, or on another body's contact). The contact closes at 0.5 m/s: an
    // admission speed of 0.25 or exactly 0.5 m/s releases with the work's slot, store and TargetSpeed; 0.75 m/s does not; nor does a
    // work whose selector does not admit the body, or one owned by another body.
    [Theory]
    [InlineData(.25f, 0, true, true)]
    [InlineData(.5f, 0, true, true)]
    [InlineData(.75f, 0, true, false)]
    [InlineData(.25f, 0, false, false)]
    [InlineData(.25f, 5, true, false)]
    public void AWorkReleasesOnItsOwnersContactWithAnAdmittedTargetAtItsAdmissionSpeed(float admission, int owner, bool admitted,
        bool releases)
    {
        var (_, _, point) = Contact();
        Assert.Equal(releases, Reader(admission, owner, admitted).TryRelease(point, Closing, out var release));
        if (releases) Assert.Equal(new ContactWorkRelease(Work, 0, TargetSpeed), release);
    }

    // The pair's cooldown runs from its last committed occurrence in event ordinals (source ordinal + substep + 1; failure excluded: a
    // work re-firing inside its cooldown, or never again after it). Last occurrence at ordinal 80, cooldown 24: in the tick whose source
    // ordinal is 100, substep 2 (ordinal 103) is inside it and substep 3 (ordinal 104 = 80 + 24) is its first ordinal outside.
    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void APairsCooldownExpiresAtItsLastOccurrencePlusItsCooldown(int substep, bool releases)
    {
        var (_, _, point) = Contact();
        var reader = Reader(.25f);
        reader.Committed(Identity, TargetId, 80);
        reader.BeginSubstep(substep);
        Assert.Equal(releases, reader.TryRelease(point, Closing, out _));
    }

    private static float VelocityY(ReadOnlySpan<byte> world, int slot) =>
        BinaryPrimitives.ReadSingleLittleEndian(world[(PhysicsGpuAbi.Layout(world).BodyOffset(slot) + PhysicsGpuAbi.BodyVelocityOffset + 4)..]);

    // The reader loaded from a compiled Run (failure excluded: a loader that drops the work, reads another work's store or speed, or
    // admits no target, so the ball only bounces): a 0.35 kg ball (restitution 0.85) dropped 2 m onto the shipped Bumper. At the end of
    // the production tick that turns the ball upward it leaves the Bumper at no less than 95 % of the Bumper's TargetSpeed, read from
    // its work's record (asserted above 6 m/s), above the at most 0.85 × 6.3 m/s = 5.3 m/s its bounce alone would give: a premise from
    // the ball's declared restitution and the 2 m drop, not read from the world.
    [Fact]
    public async Task TheReaderLoadedFromACompiledRunKicksTheBallOffTheBumper()
    {
        await using var h = await WorkshopIntegrationHarness.Running(
            TennisBallTests.Scene(PlacedParts.Bumper(new(1), 0, 1, 0), TennisBallTests.Ball(id: 2, x: 0, y: 3, drag: 0)));
        for (var tick = 0; tick < 240; tick++)
        {
            var before = h.Device.CommittedWorld.ToArray();
            await h.Advance(1);
            var leaves = VelocityY(h.Device.CommittedWorld.Span, 1);
            if (!(leaves > 0f)) continue;
            var layout = PhysicsGpuAbi.Layout(before);
            var target = BinaryPrimitives.ReadSingleLittleEndian(before.AsSpan(layout.ContactWorkOffset(0) + PhysicsGpuAbi.ContactWorkTargetSpeedOffset));
            Assert.True(target > 6f, $"the Bumper's TargetSpeed {target} m/s");
            Assert.True(leaves >= .95f * target, $"the ball left at {leaves} m/s against the TargetSpeed {target} m/s");
            return;
        }
        Assert.Fail("The 2 s drop never turned the ball upward.");
    }
}
