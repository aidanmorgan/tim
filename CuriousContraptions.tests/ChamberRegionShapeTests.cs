using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>Contract row Q12 (ENGINE-CAPABILITY-INSTANCES D14): a chamber region declared as a box with an exit face seats a payload
/// by its widths across the exit's two transverse axes and releases it through that face. The fixture's box region is 1.2 × 0.6 ×
/// 0.6 m, leaving through −X; its payload is a 1.0 × 0.4 × 0.4 m box lying along X, so its exit-transverse widths (Y and Z, 0.4 m)
/// lie inside the declared 0.2–0.5 m range while its length along the exit (1.0 m) does not.</summary>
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
    public void PayloadIsSeatedByItsWidthsAcrossTheExitFace(BoxFace exit, ChamberPhase expected)
    {
        var scene = Scene(exit, Obstacle.None);
        var world = scene.Fixture.Admit();
        var candidate = new byte[world.Admitted.Length];
        var interactions = new WorkshopPhysicsEngine().Advance(world.Admitted, candidate, new([], []), PhysicsInteractionSnapshot.Empty);
        _ = PhysicsGpuAbi.ValidateCandidate(candidate, world.Admitted, new(1), interactions, PhysicsInteractionSnapshot.Empty);
        var chamber = Assert.Single(PhysicsGpuAbi.ReadChamberRegions(candidate));
        Assert.Equal(expected, chamber.Phase);
        Assert.Equal(1u, chamber.Occupancy);
        Assert.Equal(scene.Payload, chamber.Candidate);
    }

    /// <summary>A released payload clears along the exit face only. failure: the clearance sweep or the release push along the region's
    /// local +Y (the fixed cylinder exit) → a wall past +Y obstructs and a wall past −X does not, and a fired payload moves along +Y;
    /// correct: the wall 1.3 m out past −X (inside the 1.12 m sweep's reach of the payload's 0.5 m half length) obstructs with the store
    /// untouched, the wall past +Y does not, and the fired payload moves along −X (its direction within 2.6° of −X; the defect is a
    /// 90° or 180° error).</summary>
    [Theory]
    [InlineData(Obstacle.None)]
    [InlineData(Obstacle.PastExitFace)]
    [InlineData(Obstacle.PastOtherFace)]
    public void ReleaseClearsAndPushesAlongTheExitFace(Obstacle obstacle)
    {
        var scene = Scene(BoxFace.NegativeX, obstacle);
        var world = scene.Fixture.Admit();
        var candidate = new byte[world.Admitted.Length];
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0f),
            new(new(1), scene.Frame, new(1), new(0, 0f), new(0f), ActivationCauseKind.Physical));
        var input = new PhysicsTickInputs([], [])
        { PhysicalRequests = [new(PhysicalRequestTarget.ForActuator(scene.Actuator), PhysicalRequestOperation.Release, occurrence)] };
        var interactions = new WorkshopPhysicsEngine().Advance(world.Admitted, candidate, input, PhysicsInteractionSnapshot.Empty);
        _ = PhysicsGpuAbi.ValidateCandidate(candidate, world.Admitted, new(1), interactions, PhysicsInteractionSnapshot.Empty);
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
        Assert.InRange(body.Velocity.Length(), 1f, float.PositiveInfinity);
        Assert.InRange(Vector3.Dot(Vector3.Normalize(body.Velocity), -Vector3.UnitX), .999f, 1f);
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

    private static RegionScene Scene(BoxFace exit, Obstacle obstacle)
    {
        var fixture = new LawScene(false);
        var material = new LawMaterial(0f, 0f, 0f, 0f);
        var frame = fixture.StaticBox(Centre, new(.1f), colliderOffset: new(0f, -2f, 0f));
        var payload = fixture.Box(Centre, PayloadHalf, 1f, material, gravity: 0f);
        if (obstacle == Obstacle.PastExitFace)
            fixture.StaticBox(Centre + new Vector3(-1.3f, 0f, 0f), new(ColliderDeclaration.MinimumHalfExtent, 1f, 1f), material: material);
        if (obstacle == Obstacle.PastOtherFace)
            fixture.StaticBox(Centre + new Vector3(0f, .8f, 0f), new(1f, ColliderDeclaration.MinimumHalfExtent, 1f), material: material);
        var actuator = fixture.FiniteWork(frame, payload, 45f, 45f, regionShape: ColliderShapeKind.Box, regionHalfExtents: RegionHalf,
            regionExit: exit, minimumWidth: .2f, maximumWidth: .5f, containmentAllowance: .002f, maximumRelativeSpeed: 8f);
        return new(fixture, frame, payload, actuator);
    }
}
