using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using ColliderShapeKind = CuriousContraptions.Gpu.ColliderShapeKind;
using PackageShapeKind = CuriousContraptions.Abstractions.ColliderShapeKind;

namespace CuriousContraptions.Tests;

/// <summary>The collider admission floors (story ENGINE-ROW-KERNEL, epics.md acceptance :4649; Physics Core §3.1, Thinnest Admitted
/// Solid): every collider dimension just below its binding floor is refused with its typed <see cref="AdmissionRefusal"/>, and the floor
/// itself is admitted, through scene admission for a compiled declaration (<see cref="ColliderShapeKind"/>), through the Workshop
/// compiler for a package's collider (<see cref="PackageShapeKind"/>) and through bundle validation for a package's clipped extrusion
/// (failure excluded: a part thinner than the thinnest admitted solid run, so that a body resting within δ_rest reaches its mid-plane, or
/// a part at a floor refused at Run). The floors are the design's values, written here as literals: the wall floor 1/256 m, the
/// half-extent floor 1/512 m, the sweep floor 1/1024 rad, and each kind's radius and bore floors. A package collider's Capsule and Mesh
/// kinds are refused as unsupported before any floor applies, so they have no floor case.</summary>
public sealed class ColliderAdmissionMinimaTests
{
    private const float Wall = 1f / 256;
    private const float HalfExtentFloor = 1f / 512;
    private const float Sweep = 1f / 1024;
    private const float Full = ColliderDeclaration.FullSweep;

    /// <summary>One binding floor: a collider at it (<see cref="Radius"/>, <see cref="Lanes"/>, in the declaration's lanes) and the same
    /// collider with the one dimension just below it (<see cref="BelowRadius"/>, <see cref="BelowLanes"/>).</summary>
    public sealed record FloorCase(string Name, ColliderShapeKind Kind, float Radius, Vector3 Lanes, float BelowRadius, Vector3 BelowLanes,
        AdmissionRefusal Reason)
    {
        public override string ToString() => Name;
    }

    private static float Under(float value) => MathF.BitDecrement(value);
    private static float Over(float value) => MathF.BitIncrement(value);

    private static FloorCase Lane(string name, ColliderShapeKind kind, float radius, Vector3 lanes, Vector3 below, AdmissionRefusal reason) =>
        new(name, kind, radius, lanes, radius, below, reason);

    private static FloorCase Radial(string name, ColliderShapeKind kind, float radius, Vector3 lanes, AdmissionRefusal reason) =>
        new(name, kind, radius, lanes, Under(radius), lanes, reason);

    // A wall is refused when the bore lane exceeds the outer radius less the wall floor, so the case at the floor is that f32
    // difference and the case below it is the next f32 bore; likewise a frustum's bore against its narrower end.
    public static TheoryData<FloorCase> Floors() => new(
        Radial("sphere radius, 1/32 m", ColliderShapeKind.Sphere, 1f / 32, default, AdmissionRefusal.ColliderRadiusBelowKindFloor),
        Lane("box half-extent x", ColliderShapeKind.Box, 0f, new(HalfExtentFloor, .1f, .1f), new(Under(HalfExtentFloor), .1f, .1f),
            AdmissionRefusal.ColliderHalfExtentBelowFloor),
        Lane("box half-extent y", ColliderShapeKind.Box, 0f, new(.1f, HalfExtentFloor, .1f), new(.1f, Under(HalfExtentFloor), .1f),
            AdmissionRefusal.ColliderHalfExtentBelowFloor),
        Lane("box half-extent z", ColliderShapeKind.Box, 0f, new(.1f, .1f, HalfExtentFloor), new(.1f, .1f, Under(HalfExtentFloor)),
            AdmissionRefusal.ColliderHalfExtentBelowFloor),
        Radial("cylinder radius, 1/16 m", ColliderShapeKind.Cylinder, 1f / 16, new(0f, .1f, 0f), AdmissionRefusal.ColliderRadiusBelowKindFloor),
        Lane("cylinder half-width", ColliderShapeKind.Cylinder, .2f, new(0f, HalfExtentFloor, 0f), new(0f, Under(HalfExtentFloor), 0f),
            AdmissionRefusal.ColliderHalfExtentBelowFloor),
        Radial("tube outer radius, 1/16 m", ColliderShapeKind.Tube, 1f / 16, new(1f / 64, .1f, 0f), AdmissionRefusal.ColliderRadiusBelowKindFloor),
        Lane("tube bore, 1/64 m", ColliderShapeKind.Tube, .5f, new(1f / 64, .1f, 0f), new(Under(1f / 64), .1f, 0f),
            AdmissionRefusal.ColliderBoreBelowKindFloor),
        Lane("tube wall", ColliderShapeKind.Tube, .5f, new(.5f - Wall, .1f, 0f), new(Over(.5f - Wall), .1f, 0f),
            AdmissionRefusal.ColliderWallBelowFloor),
        Lane("tube half-height", ColliderShapeKind.Tube, .5f, new(.4f, HalfExtentFloor, 0f), new(.4f, Under(HalfExtentFloor), 0f),
            AdmissionRefusal.ColliderHalfExtentBelowFloor),
        Radial("frustum outer radius at -h, 1/16 m", ColliderShapeKind.Frustum, 1f / 16, new(Wall, .1f, .5f),
            AdmissionRefusal.ColliderRadiusBelowKindFloor),
        Lane("frustum outer radius at +h, 1/16 m", ColliderShapeKind.Frustum, .5f, new(Wall, .1f, 1f / 16), new(Wall, .1f, Under(1f / 16)),
            AdmissionRefusal.ColliderRadiusBelowKindFloor),
        Lane("frustum wall", ColliderShapeKind.Frustum, .5f, new(Wall, .1f, .3f), new(Under(Wall), .1f, .3f),
            AdmissionRefusal.ColliderWallBelowFloor),
        Lane("frustum bore at the narrower -h end, 1/64 m", ColliderShapeKind.Frustum, .3f, new(.3f - 1f / 64, .1f, .5f),
            new(Over(.3f - 1f / 64), .1f, .5f), AdmissionRefusal.ColliderBoreBelowKindFloor),
        Lane("frustum bore at the narrower +h end, 1/64 m", ColliderShapeKind.Frustum, .5f, new(.3f - 1f / 64, .1f, .3f),
            new(Over(.3f - 1f / 64), .1f, .3f), AdmissionRefusal.ColliderBoreBelowKindFloor),
        Lane("frustum half-height", ColliderShapeKind.Frustum, .5f, new(Wall, HalfExtentFloor, .3f), new(Wall, Under(HalfExtentFloor), .3f),
            AdmissionRefusal.ColliderHalfExtentBelowFloor),
        Radial("torus centreline radius, 1/16 m", ColliderShapeKind.Torus, 1f / 16, new(0f, .03f, Full),
            AdmissionRefusal.ColliderRadiusBelowKindFloor),
        Lane("solid torus tube radius", ColliderShapeKind.Torus, 1f, new(0f, HalfExtentFloor, Full), new(0f, Under(HalfExtentFloor), Full),
            AdmissionRefusal.ColliderHalfExtentBelowFloor),
        Lane("hollow torus bore, 1/256 m", ColliderShapeKind.Torus, 1f, new(1f / 256, .1f, Full), new(Under(1f / 256), .1f, Full),
            AdmissionRefusal.ColliderBoreBelowKindFloor),
        Lane("hollow torus wall", ColliderShapeKind.Torus, 1f, new(.1f - Wall, .1f, Full), new(Over(.1f - Wall), .1f, Full),
            AdmissionRefusal.ColliderWallBelowFloor),
        // R − r_o = 7.5 m, so the inner arc 7.5/1024 m stays above the wall floor and the sweep floor binds.
        Lane("partial torus sweep, 1/1024 rad", ColliderShapeKind.Torus, 8f, new(0f, .5f, Sweep), new(0f, .5f, Under(Sweep)),
            AdmissionRefusal.ColliderSweepBelowFloor),
        // R − r_o = 1 m exactly, so the inner arc is the sweep itself: 1/256 m at the floor, one f32 step under it below.
        Lane("partial torus inner arc", ColliderShapeKind.Torus, 1.5f, new(0f, .5f, Wall), new(0f, .5f, Under(Wall)),
            AdmissionRefusal.ColliderInnerArcBelowFloor));

    private static void Refused(AdmissionRefusal reason, Action admit) =>
        Assert.Equal(reason, Assert.Throws<AdmissionRefusedException>(admit).Reason);

    // ---- a compiled declaration, through scene admission ----

    private static void AdmitScene(ColliderShapeKind kind, float radius, Vector3 lanes)
    {
        var scene = new LawScene(false);
        scene.StaticHollow(kind, new(0f, 3f, 0f), Quaternion.Identity, radius, lanes, LawMaterial.Bench);
        scene.Admit();
    }

    [Theory]
    [MemberData(nameof(Floors))]
    public void ADeclaredColliderAtItsFloorIsAdmittedAndJustBelowItIsRefusedWithItsReason(FloorCase floor)
    {
        AdmitScene(floor.Kind, floor.Radius, floor.Lanes);
        Refused(floor.Reason, () => AdmitScene(floor.Kind, floor.BelowRadius, floor.BelowLanes));
    }

    // ---- a package's collider, through the Workshop compiler ----

    /// <summary>The package lanes of a declaration's collider: a sphere's radius in all three half-extents, a cylinder's as (r, h, r), the
    /// hollow kinds' radius and lanes unchanged (<see cref="ColliderDescriptor"/>).</summary>
    private static ColliderDescriptor Package(ColliderShapeKind kind, float radius, Vector3 lanes, MaterialProperties material) => kind switch
    {
        ColliderShapeKind.Sphere => new(PackageShapeKind.Sphere, new(radius), Vector3.Zero, Quaternion.Identity, material, 0f),
        ColliderShapeKind.Box => new(PackageShapeKind.Box, lanes, Vector3.Zero, Quaternion.Identity, material, 0f),
        ColliderShapeKind.Cylinder => new(PackageShapeKind.Cylinder, new(radius, lanes.Y, radius), Vector3.Zero, Quaternion.Identity, material, 0f),
        ColliderShapeKind.Tube => new(PackageShapeKind.Tube, lanes, Vector3.Zero, Quaternion.Identity, material, radius),
        ColliderShapeKind.Frustum => new(PackageShapeKind.Frustum, lanes, Vector3.Zero, Quaternion.Identity, material, radius),
        ColliderShapeKind.Torus => new(PackageShapeKind.Torus, lanes, Vector3.Zero, Quaternion.Identity, material, radius),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    /// <summary>Compiles a placed static package (the Ramp's declaration with its one collider replaced and its collider bindings
    /// removed) through the Workshop compiler, the path a placed part takes at Run.</summary>
    private static void CompilePackage(ColliderShapeKind kind, float radius, Vector3 lanes)
    {
        var part = new PartId("ramp");
        var ramp = DeclaredPhysics.Of(part);
        using var scope = DeclaredPhysics.Scoped([ramp with
        {
            Colliders = [Package(kind, radius, lanes, ramp.Colliders[0].Material)], ColliderBindings = [], MaterialBindings = []
        }]);
        var placed = WorkshopInput.Generic(RuntimeTestServices.Bundle, part, new GpuBodyId(10), 0, 3, 0, 0, 0, 0, 1);
        WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(), new WorkshopInstances(placed)), new(1, 2));
    }

    [Theory]
    [MemberData(nameof(Floors))]
    public void APackageColliderAtItsFloorCompilesAndJustBelowItIsRefusedWithItsReason(FloorCase floor)
    {
        CompilePackage(floor.Kind, floor.Radius, floor.Lanes);
        Refused(floor.Reason, () => CompilePackage(floor.Kind, floor.BelowRadius, floor.BelowLanes));
    }

    // ---- a clipped extrusion, through scene admission ----

    /// <summary>A box exposure on a prismatic coordinate of travel [0, 2] m with its distal end at the moving body and the cut at
    /// <paramref name="cut"/>, so its remaining thickness at the lower limit is −cut. Its box collider sits at the exposure's bounds at
    /// coordinate 0 with half-extents <paramref name="colliderHalf"/>, kept at or above the floor so that only the exposure's own rule
    /// can refuse (admission aligns the collider to the exposure within 10⁻⁴ m, far above the one f32 step a below-floor case moves).</summary>
    private static void AdmitExtrusion(float cut, Vector2 half, Vector3 colliderHalf)
    {
        var source = new LawScene(false);
        var frame = source.StaticBox(new(1, 5, 0), new(.1f));
        var moving = source.Box(new(0, 5, 0), new(.1f), .5f, LawMaterial.Domino, gravity: 0f);
        var joint = source.Prismatic(frame, moving, new(new(-1, 0, 0), Quaternion.Identity), ConstraintFrame.Identity,
            0f, 2f, 0f, 0f, ConnectedCollision.Disabled);
        var rod = source.ChildCollider(moving, ColliderShapeKind.Box, new(0, cut * .5f, 0), 0f, colliderHalf);
        var original = source.Admit().Scene;
        var colliders = original.Colliders.ToArray().Select(collider => collider.Id == rod
            ? collider with { Extrusion = new(joint, moving, frame, cut, 0f, half) } : collider).ToArray();
        _ = new PhysicsSceneDeclaration(original.Document, 1000, original.Bodies, colliders, original.Materials, [], [],
            prismatics: original.Prismatics);
    }

    [Fact]
    public void AnExtrusionHalfExtentAtItsFloorIsAdmittedAndJustBelowItIsRefused()
    {
        AdmitExtrusion(-.25f, new(HalfExtentFloor, HalfExtentFloor), new(HalfExtentFloor, .125f, HalfExtentFloor));
        Refused(AdmissionRefusal.ColliderHalfExtentBelowFloor, () => AdmitExtrusion(-.25f, new(Under(HalfExtentFloor), .06f), new(HalfExtentFloor, .125f, .06f)));
        Refused(AdmissionRefusal.ColliderHalfExtentBelowFloor, () => AdmitExtrusion(-.25f, new(.06f, Under(HalfExtentFloor)), new(.06f, .125f, HalfExtentFloor)));
    }

    [Fact]
    public void AnExtrusionsRemainingThicknessAtTheWallFloorIsAdmittedAndJustBelowItIsRefused()
    {
        AdmitExtrusion(-Wall, new(.06f), new(.06f, HalfExtentFloor, .06f));
        Refused(AdmissionRefusal.ExtrusionRemainingThicknessBelowFloor, () => AdmitExtrusion(-Under(Wall), new(.06f), new(.06f, HalfExtentFloor, .06f)));
    }

    // ---- a package's clipped extrusion, through bundle validation (the declaration's one rule) ----

    /// <summary>The Linear pusher's declaration with its exposure's cut and cross-section replaced and its collider moved to the
    /// exposure's bounds at coordinate 0 in the slider's moving frame, so only the exposure's own rule can refuse it.</summary>
    private static BundleEntry Pusher(float cut, Vector2 half)
    {
        var entry = TestBundle.Entry(new("linear_pusher"));
        var mechanical = entry.Mechanical!;
        var extrusion = mechanical.Extrusions[0] with { Cut = cut, HalfExtents = half };
        Assert.Equal(0f, extrusion.DistalOffset);
        var slider = mechanical.Sliders[extrusion.Coordinate.Index];
        var body = extrusion.MaterialBody.Value - 1;
        var colliders = mechanical.MovingBodyColliders[body].ToArray();
        colliders[extrusion.Collider.Value] = colliders[extrusion.Collider.Value] with
        {
            Offset = slider.MovingFrame.Position + Vector3.Transform(new Vector3(0f, cut * .5f, 0f), slider.MovingFrame.Rotation),
            HalfExtents = new(half.X, -cut * .5f, half.Y)
        };
        var moving = mechanical.MovingBodyColliders.ToArray();
        moving[body] = colliders;
        return entry with { Mechanical = mechanical with { Extrusions = [extrusion], MovingBodyColliders = moving } };
    }

    private static IReadOnlyList<BundleError> Validate(BundleEntry entry) => BundleValidator.Validate([new("pusher", entry)]);

    private static void BundleRefused(BundleEntry entry, AdmissionRefusal reason) =>
        Assert.Contains(Validate(entry), error => error.Code == BundleErrorCode.AdmissionRefused && error.Refusal == reason &&
            error.Detail == "linear_pusher.Extrusions.Geometry");

    [Fact]
    public void APackagesExtrusionAtItsFloorsIsAValidBundleAndJustBelowThemIsRefused()
    {
        // The Linear pusher's slider travels from 0, so its remaining thickness at the lower limit is −cut.
        Assert.Empty(Validate(Pusher(-Wall, new(HalfExtentFloor, HalfExtentFloor))));
        BundleRefused(Pusher(-Under(Wall), new(.06f)), AdmissionRefusal.ExtrusionRemainingThicknessBelowFloor);
        BundleRefused(Pusher(-.25f, new(Under(HalfExtentFloor), .06f)), AdmissionRefusal.ColliderHalfExtentBelowFloor);
        BundleRefused(Pusher(-.25f, new(.06f, Under(HalfExtentFloor))), AdmissionRefusal.ColliderHalfExtentBelowFloor);
    }
}
