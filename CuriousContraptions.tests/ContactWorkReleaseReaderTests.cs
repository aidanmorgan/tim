using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The reader over L1's <c>ContactWork</c> table that decides which releases fire (Multi-Domain §1, contact work; story
/// ENGINE-ROW-KERNEL, the switch's release hook), over a built contact point, at two exact boundaries: a contact closing at exactly
/// its admission speed, and the pair's cooldown ending at an exact event ordinal. The rest of the reader is observed
/// on Runs in <see cref="ContactWorkKickTests"/>: a release only on its owner's contact with a target it admits at or above its
/// admission speed (<c>AReleaseFiresOnlyOnItsOwnersContactWithATargetItAdmitsAtItsAdmissionSpeed</c>), a fired work's launch to
/// its target (<c>AReleaseOnARunChargesItsLaunchAndTheBallRisesToTheTarget</c>), each work paid from its own store
/// (<c>TwoWorksOnOneOwnerWithOverlappingTargetsBothRelease</c>), a kick no larger than its store pays and the cooldown deciding the
/// next kick (<c>APartialKickKeepsTheRestAndTheCooldownDecidesTheNextKick</c>), one release however many points the pair has
/// (<c>AFlatBoxLandingOnSeveralPointsOfOnePairReleasesOnce</c>), none again in the tick once its contact carried impulse
/// (<c>APairReleasesOncePerTickThoughItsKickedTargetClosesOnTheOwnerAgain</c>), and a release again in the tick when it carried none
/// (<c>AReleaseWhoseContactCarriedNoImpulseFiresAgainInTheSameTick</c>). The reader loaded from a compiled Run of the shipped Bumper,
/// and a discarded candidate's occurrence forgotten by the engine's per-tick rebuild of the reader, are observed by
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
            InvI = Vector3.One, Vy = -Closing, V0 = new(0f, -Closing, 0f), BodySlot = 1, BodyIdLow = (uint)TargetId, Id = TargetId };
        WorkshopCollisionKernels.UpdateDynamicFrame(body);
        var point = new ContactPoint { A = body, B = floor, ColA = new() { Index = 0, Body = body }, ColB = new() { Index = 1, Body = floor },
            Ny = 1, Gap = -.0001f, Px = body.CentreOfMass.X, Py = body.CentreOfMass.Y, Pz = body.CentreOfMass.Z };
        return (floor, body, point);
    }

    // The work is owned by the floor (body slot 0) and entered under its collider (slot 1) in the contact-row index.
    private static ContactWorkReleases Reader(float admission)
    {
        var index = new ContactRowIndex();
        index.Begin(2);
        index.Add(ContactRowKind.Work, 1, 0);
        index.Build();
        var reader = new ContactWorkReleases();
        Assert.True(BodyTargets.TryGet(BodyTargetKind.AllDynamic, out var everyDynamic));
        reader.Add(new(Work, Identity, 0, admission, TargetSpeed, 0, Cooldown, new(everyDynamic, PhysicsGpuAbi.NoBody, new TargetClassRegion())));
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick();
        reader.BeginTick(100, index, diagnostics);
        reader.BeginSubstep(0);
        return reader;
    }

    // A work releases on its owner's contact closing at exactly its admission speed, the admission test being "at or above" (failure
    // excluded: a strict comparison refusing the boundary). The contact closes at 0.5 m/s against an admission speed of exactly
    // 0.5 m/s: it releases with the work's slot, store and TargetSpeed. Above and below the boundary on a Run:
    // ContactWorkKickTests.AReleaseFiresOnlyOnItsOwnersContactWithATargetItAdmitsAtItsAdmissionSpeed.
    [Fact]
    public void AWorkReleasesOnAContactClosingAtExactlyItsAdmissionSpeed()
    {
        var (_, _, point) = Contact();
        Assert.True(Reader(Closing).TryRelease(point, Closing, out var release));
        Assert.Equal(new ContactWorkRelease(Work, 0, TargetSpeed), release);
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
}
