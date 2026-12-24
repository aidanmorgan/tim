using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>Contract row Q12 (ENGINE-CAPABILITY-INSTANCES D14): a chamber region declared as a box with an exit face seats a payload
/// by its widths across the exit's two transverse axes and releases it through that face. The fixture's box region is 1.2 m long along
/// its exit and 0.6 m across; its payload is a 1.0 m box lying along the exit, 0.4 m across, so its exit-transverse widths lie inside
/// the declared 0.2–0.5 m range while its length does not.</summary>
public sealed class ChamberRegionShapeTests
{
    private static readonly Vector3 Centre = new(0f, 3f, 0f);
    private static readonly Vector3 RegionHalf = new(.6f, .3f, .3f);
    private static readonly Vector3 PayloadHalf = new(.5f, .2f, .2f);

    public enum Obstacle { None, PastExitFace, PastOtherFace }

    /// <summary>The exit face decides which widths are measured. failure: widths read on the region's local X and Z whatever the exit
    /// (the cylinder rule) → the −X box reads the payload's 1.0 m length and stays Loading; correct: Seated through −X, and Loading
    /// through +Y, whose transverse axes X and Z hold that length (the control).</summary>
    [Theory]
    [InlineData(BoxFace.NegativeX, ChamberPhase.Seated)]
    [InlineData(BoxFace.PositiveY, ChamberPhase.Loading)]
    public void PayloadIsSeatedByItsWidthsAcrossTheExitFace(BoxFace exit, ChamberPhase expected) =>
        AssertOccupied(Scene(exit, RegionHalf, PayloadHalf), expected);

    /// <summary>A payload is seated only while its material is inside the region across every side face. The region is 0.3 m half-wide on
    /// both lateral axes and the payload 0.2 m, so 0.15 m off centre it stands 0.05 m out of a side face and 0.09 m off centre it does
    /// not (the controls); its widths, 0.4 m, qualify in every row. failure: containment read along the exit alone, or on one lateral
    /// axis → a protruding row reads Seated.</summary>
    [Theory]
    [InlineData(0f, .15f, ChamberPhase.Loading)]
    [InlineData(0f, -.15f, ChamberPhase.Loading)]
    [InlineData(.15f, 0f, ChamberPhase.Loading)]
    [InlineData(-.15f, 0f, ChamberPhase.Loading)]
    [InlineData(0f, .09f, ChamberPhase.Seated)]
    [InlineData(.09f, 0f, ChamberPhase.Seated)]
    public void APayloadProtrudingThroughASideFaceIsNotSeated(float acrossY, float acrossZ, ChamberPhase expected) =>
        AssertOccupied(Scene(BoxFace.NegativeX, RegionHalf, PayloadHalf, offset: new(0f, acrossY, acrossZ)), expected);

    public static TheoryData<BoxFace, Obstacle> EveryFaceAndObstacle
    {
        get
        {
            var rows = new TheoryData<BoxFace, Obstacle>();
            foreach (var face in Enum.GetValues<BoxFace>())
                foreach (var obstacle in Enum.GetValues<Obstacle>())
                    rows.Add(face, obstacle);
            return rows;
        }
    }

    /// <summary>A released payload clears along its exit face only, for each of the six faces. The payload's rear is 0.5 m behind the
    /// centre, so its sweep is 0.6 + 0.5 + 0.02 = 1.12 m and its front reaches 1.62 m: the wall whose near face is 1.298 m out past the
    /// exit obstructs it, with the store untouched. The other wall's near face is 0.498 m out past a side face. A sweep through that
    /// face instead would carry the payload's 0.2 m half width 0.3 + 0.2 + 0.02 = 0.52 m, to 0.72 m, and meet the wall; the correct one
    /// passes 0.298 m beside it. failure: the clearance sweep or the release push along a fixed axis (the former cylinder's +Y) → the
    /// exit wall does not obstruct, the side wall does, or the payload leaves along another axis: its direction lies within 2.6° of the
    /// exit's, and the defect is a 90° or 180° error.</summary>
    [Theory]
    [MemberData(nameof(EveryFaceAndObstacle))]
    public void ReleaseClearsAndPushesAlongTheExitFace(BoxFace exit, Obstacle obstacle)
    {
        var scene = Scene(exit, Along(exit, .6f, .3f), Along(exit, .5f, .2f), obstacle);
        var world = scene.Fixture.Admit();
        var candidate = Released(world, scene, 1)[0];
        var work = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate));
        var store = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(candidate));
        var body = LawState.Read(world.Scene, candidate, scene.Payload);
        if (obstacle == Obstacle.PastExitFace)
        {
            Assert.Equal(FiniteWorkRequestResult.Obstructed, work.LastResult);
            Assert.Equal(45f, store.Energy.Value);
            Assert.InRange(body.Velocity.Length(), 0f, .01f);
            return;
        }
        Assert.Equal(FiniteWorkRequestResult.Fired, work.LastResult);
        AssertLeavesAlong(Outward(exit), body.Velocity);
    }

    /// <summary>A departure lasts until the payload's centre passes the exit face, on a region whose three half-extents differ (0.6, 0.3
    /// and 0.4 m): the phase is Departing at every committed tick whose centre is still short of the face and no longer Departing at
    /// every tick that began with it past. failure: the centre tested against another axis's half-extent → the 0.6 m exit ends 0.2 or
    /// 0.3 m early and the 0.4 m one 0.1 m early or 0.2 m late, each several ticks at the payload's 0.03 m a tick.</summary>
    [Theory]
    [InlineData(BoxFace.NegativeX, .6f)]
    [InlineData(BoxFace.PositiveZ, .4f)]
    public void ADepartureLastsUntilThePayloadsCentrePassesTheExitFace(BoxFace exit, float reach)
    {
        var scene = Scene(exit, new(.6f, .3f, .4f), PayloadHalf, maximumWidth: 1.1f);
        var world = scene.Fixture.Admit();
        var (before, departing, after) = (0f, 0, 0);
        foreach (var committed in Released(world, scene, 60))
        {
            var travelled = Vector3.Dot(LawState.Read(world.Scene, committed, scene.Payload).Position - Centre, Outward(exit));
            var region = Assert.Single(PhysicsGpuAbi.ReadChamberRegions(committed));
            if (travelled < reach)
            {
                Assert.Equal((ChamberPhase.Departing, scene.Payload), (region.Phase, region.Departing));
                departing++;
            }
            if (before > reach)
            {
                Assert.NotEqual(ChamberPhase.Departing, region.Phase);
                Assert.Equal(default, region.Departing);
                after++;
            }
            before = travelled;
        }
        Assert.True(departing > 0 && after > 0, $"{departing} ticks short of the face and {after} past it were checked.");
    }

    /// <summary>A region posed off its frame's origin, on a turned frame, seats and releases in its own pose: the frame stands at (1, 3,
    /// −1) turned 40° about a slanted axis, the region is 0.6 m off it, turned a further 30°, and leaves through its −Z face. failure:
    /// the region's offset or either turn ignored → the payload, lying in the declared region, is not seated and the request does not
    /// fire, or the push is at least 30° off the turned face's normal.</summary>
    [Fact]
    public void ATurnedOffsetRegionReleasesThroughItsOwnFace()
    {
        var frameAt = new Vector3(1f, 3f, -1f);
        var frameTurn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new(1f, 1f, 0f)), 40f * MathF.PI / 180f);
        var (regionAt, regionTurn) = (new Vector3(.3f, .5f, -.2f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, 30f * MathF.PI / 180f));
        var fixture = new LawScene(false);
        var frame = fixture.StaticBox(frameAt, new(.1f), frameTurn, colliderOffset: new(0f, -2f, 0f));
        var payload = fixture.Box(frameAt + Vector3.Transform(regionAt, frameTurn), Along(BoxFace.NegativeZ, .5f, .2f), 1f, new(0f, 0f, 0f, 0f),
            Quaternion.Multiply(frameTurn, regionTurn), gravity: 0f);
        var actuator = fixture.FiniteWork(frame, payload, 45f, 45f, regionCentre: regionAt, regionRotation: regionTurn,
            regionShape: ColliderShapeKind.Box, regionHalfExtents: Along(BoxFace.NegativeZ, .6f, .3f), regionExit: BoxFace.NegativeZ,
            minimumWidth: .2f, maximumWidth: .5f, containmentAllowance: .002f, maximumRelativeSpeed: 8f);
        var world = fixture.Admit();
        var candidate = Released(world, new(fixture, frame, payload, actuator), 1)[0];
        Assert.Equal(FiniteWorkRequestResult.Fired, Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate)).LastResult);
        AssertLeavesAlong(Vector3.Transform(Vector3.Transform(-Vector3.UnitZ, regionTurn), frameTurn),
            LawState.Read(world.Scene, candidate, payload).Velocity);
    }

    public enum Refusal { SphereShape, UndefinedShape, UndefinedFace, CylinderNotRound, CylinderSideExit }

    /// <summary>A region shape other than a box or a cylinder, an undefined shape or face, and a cylinder that is not round or leaves
    /// through its side are refused with their typed reasons by the bundle validator, and the world boundary refuses the same values
    /// before admitting anything; the declared −X box is the control.</summary>
    [Theory]
    [InlineData(Refusal.SphereShape, BundleErrorCode.OutOfRange, ".Shape")]
    [InlineData(Refusal.UndefinedShape, BundleErrorCode.UndefinedEnum, ".Shape")]
    [InlineData(Refusal.UndefinedFace, BundleErrorCode.UndefinedEnum, ".Exit")]
    [InlineData(Refusal.CylinderNotRound, BundleErrorCode.OutOfRange, ".Geometry")]
    [InlineData(Refusal.CylinderSideExit, BundleErrorCode.OutOfRange, ".Geometry")]
    public void UnsupportedRegionShapesAndFacesAreRefused(Refusal refusal, BundleErrorCode code, string field)
    {
        var (shape, half, exit) = refusal switch
        {
            Refusal.SphereShape => (ColliderShapeKind.Sphere, RegionHalf, BoxFace.NegativeX),
            Refusal.UndefinedShape => ((ColliderShapeKind)99, RegionHalf, BoxFace.NegativeX),
            Refusal.UndefinedFace => (ColliderShapeKind.Box, RegionHalf, (BoxFace)6),
            Refusal.CylinderNotRound => (ColliderShapeKind.Cylinder, new Vector3(.3f, .6f, .4f), BoxFace.PositiveY),
            Refusal.CylinderSideExit => (ColliderShapeKind.Cylinder, new Vector3(.3f, .6f, .3f), BoxFace.NegativeX),
            _ => throw new ArgumentOutOfRangeException(nameof(refusal))
        };
        var wall = TestBundle.Entry(new("wall"));
        BundleEntry Declaring(ColliderShapeKind s, Vector3 h, BoxFace f) => wall with
        {
            Metadata = wall.Metadata with { Id = "region_shape" },
            Mechanical = wall.Mechanical! with
            {
                ChamberRegions = [new(new(1), new(0), new(0), Vector3.Zero, Quaternion.Identity, s, h, f, .2f, .5f, .002f, 8f)]
            }
        };
        var refused = Declaring(shape, half, exit);
        var error = Assert.Single(BundleValidator.Validate([new(refused.Metadata.Id, refused)]));
        Assert.Equal(new BundleError(code, "region_shape.ChamberRegions" + field), error);
        var control = Declaring(ColliderShapeKind.Box, RegionHalf, BoxFace.NegativeX);
        Assert.Empty(BundleValidator.Validate([new(control.Metadata.Id, control)]));

        var fixture = new LawScene(false);
        var frame = fixture.StaticBox(Centre, new(.1f), colliderOffset: new(0f, -2f, 0f));
        var payload = fixture.Box(Centre, PayloadHalf, 1f, new(0, 0, 0, 0), gravity: 0f);
        fixture.FiniteWork(frame, payload, 45f, 45f, regionShape: shape, regionHalfExtents: half, regionExit: exit);
        Assert.Throws<ArgumentException>(() => fixture.Admit());
    }

    private readonly record struct RegionScene(LawScene Fixture, GpuBodyId Frame, GpuBodyId Payload, FiniteWorkActuatorId Actuator);

    private static Vector3 Outward(BoxFace face) => face switch
    {
        BoxFace.PositiveX => Vector3.UnitX, BoxFace.NegativeX => -Vector3.UnitX,
        BoxFace.PositiveY => Vector3.UnitY, BoxFace.NegativeY => -Vector3.UnitY,
        BoxFace.PositiveZ => Vector3.UnitZ, BoxFace.NegativeZ => -Vector3.UnitZ,
        _ => throw new ArgumentOutOfRangeException(nameof(face))
    };

    /// <summary>The half-extents with <paramref name="along"/> on the exit's axis and <paramref name="across"/> on the other two.</summary>
    private static Vector3 Along(BoxFace exit, float along, float across) => new Vector3(across) + (along - across) * Vector3.Abs(Outward(exit));

    /// <summary>A direction transverse to the exit: the next axis in X, Y, Z order, so +Y for an X exit.</summary>
    private static Vector3 Beside(BoxFace exit)
    {
        var axis = Vector3.Abs(Outward(exit));
        return new(axis.Z, axis.X, axis.Y);
    }

    private static RegionScene Scene(BoxFace exit, Vector3 regionHalf, Vector3 payloadHalf, Obstacle obstacle = Obstacle.None,
        Vector3 offset = default, float maximumWidth = .5f)
    {
        var fixture = new LawScene(false);
        var material = new LawMaterial(0f, 0f, 0f, 0f);
        var frame = fixture.StaticBox(Centre, new(.1f), colliderOffset: new(0f, -2f, 0f));
        var payload = fixture.Box(Centre + offset, payloadHalf, 1f, material, gravity: 0f);
        if (obstacle != Obstacle.None)
        {
            var (normal, distance) = obstacle == Obstacle.PastExitFace ? (Outward(exit), 1.3f) : (Beside(exit), .5f);
            fixture.StaticBox(Centre + distance * normal, Vector3.One + (ColliderDeclaration.MinimumHalfExtent - 1f) * Vector3.Abs(normal),
                material: material);
        }
        var actuator = fixture.FiniteWork(frame, payload, 45f, 45f, regionShape: ColliderShapeKind.Box, regionHalfExtents: regionHalf,
            regionExit: exit, minimumWidth: .2f, maximumWidth: maximumWidth, containmentAllowance: .002f, maximumRelativeSpeed: 8f);
        return new(fixture, frame, payload, actuator);
    }

    private static void AssertOccupied(RegionScene scene, ChamberPhase expected)
    {
        var world = scene.Fixture.Admit();
        var chamber = Assert.Single(PhysicsGpuAbi.ReadChamberRegions(Advance(world, 1, _ => new([], []))[0]));
        Assert.Equal((expected, 1u, scene.Payload), (chamber.Phase, chamber.Occupancy, chamber.Candidate));
    }

    private static void AssertLeavesAlong(Vector3 direction, Vector3 velocity)
    {
        Assert.InRange(velocity.Length(), 1f, float.PositiveInfinity);
        Assert.InRange(Vector3.Dot(Vector3.Normalize(velocity), direction), .999f, 1.001f);
    }

    /// <summary>The committed worlds of <paramref name="ticks"/> ticks whose first requests the release.</summary>
    private static List<byte[]> Released(LawWorld world, RegionScene scene, int ticks)
    {
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0f),
            new(new(1), scene.Frame, new(1), new(0, 0f), new(0f), ActivationCauseKind.Physical));
        return Advance(world, ticks, tick => new([], [])
        {
            PhysicalRequests = tick == 1
                ? [new(PhysicalRequestTarget.ForActuator(scene.Actuator), PhysicalRequestOperation.Release, occurrence)] : []
        });
    }

    private static List<byte[]> Advance(LawWorld world, int ticks, Func<int, PhysicsTickInputs> inputs)
    {
        var engine = new WorkshopPhysicsEngine();
        var worlds = new List<byte[]>();
        var (source, previous) = (world.Admitted, PhysicsInteractionSnapshot.Empty);
        for (var tick = 1; tick <= ticks; tick++)
        {
            var candidate = new byte[source.Length];
            var interactions = engine.Advance(source, candidate, inputs(tick), previous);
            _ = PhysicsGpuAbi.ValidateCandidate(candidate, source, new((ulong)tick), interactions, previous);
            worlds.Add(candidate);
            (source, previous) = (candidate, interactions);
        }
        return worlds;
    }
}
