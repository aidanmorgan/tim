using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using ColliderShapeKind = CuriousContraptions.Gpu.ColliderShapeKind;

namespace CuriousContraptions.Tests;

/// <summary>Admission's initial overlap rule (story initial-overlap-refusal, acceptance A1; Scene Graph &amp; Compilation §1, Building
/// Edits &amp; Initial Overlap Rejection; Hollow SDF §1, Scratch &amp; Placement Guard): two bodies that start inside each other by more than
/// the 0.1 mm placement tolerance are refused with <see cref="AdmissionRefusal.InitialInterpenetration"/> when both are dynamic (or one
/// is dynamic and the other a static hollow fixture, whose rows are
/// <c>HollowElementTests.AHollowWallOverlapIsRefusedAtomicallyWhileBoreAndOutsideRemainClear</c> and, for a long partner crossing the
/// thinnest wall between its vertices, the thin static tube rows here). Exempt are exactly the pairs the
/// engine never collides (participation disabled, or the two bodies of a joint whose connected collision is disabled) and the two
/// bodies of a declared revolute or prismatic within one part, both resolving to the same <c>Owner</c> root. Failure excluded: a scene
/// whose solver pushes a buried overlap apart at Run start and flings what it touches (ENGINE-ROW-KERNEL C2i: 130 mm between two rotors
/// of two parts tipped, lifted and drove a carrier).</summary>
public sealed class InitialOverlapAdmissionTests
{
    public enum Placement
    {
        /// <summary>Two dynamic spheres 0.12 mm deep: refused. A missing guard, or one taking 1 mm as the tolerance, admits it.</summary>
        SpheresBeyondTolerance,
        /// <summary>The same spheres 0.08 mm deep: admitted. A guard that ignores the 0.1 mm tolerance refuses it.</summary>
        SpheresWithinTolerance,
        /// <summary>The same spheres touching: admitted.</summary>
        SpheresTouching,
        /// <summary>Two dynamic spheres on one centre, the full 0.2 m deep: refused. A narrowphase with no normal for coincident
        /// centres reports no contact and admits it, and the pair then never separates.</summary>
        SpheresCoincident,
        /// <summary>Two identical dynamic boxes on one pose: refused (the same degenerate start for the box kernel).</summary>
        BoxesCoincident,
        /// <summary>A dynamic sphere centred in a dynamic box: refused.</summary>
        SphereAtBoxCentre,
        /// <summary>A dynamic sphere centred on a dynamic cylinder's axis: refused.</summary>
        SphereAtCylinderCentre,
        /// <summary>A dynamic sphere on a dynamic cylinder's axis 30 mm from its centre, inside its faces: refused (the same zero-radius
        /// case with an axial offset).</summary>
        SphereOnCylinderAxisOffCentre,
        /// <summary>Two identical dynamic cylinders on one pose: refused.</summary>
        CylindersCoincident,
        /// <summary>A dynamic box centred in a dynamic cylinder: refused.</summary>
        BoxAtCylinderCentre,
        /// <summary>The C2i pose: two coplanar dynamic rotor discs of two parts (r 0.3 m, half-width 0.065 m) 0.3 m apart, 130 mm deep
        /// along their axis: refused.</summary>
        RotorDiscsOfTwoParts,
        /// <summary>A dynamic box 0.2 mm into a static box: admitted (the solver pushes it out). A guard that measures static solids
        /// refuses it.</summary>
        BoxIntoStaticSolid,
        /// <summary>A dynamic child 0.2 mm into its own dynamic package root (its declared owner), with no joint between them: refused.
        /// Ownership alone is no mechanism; a guard that exempts every child from its own root admits it.</summary>
        ChildIntoItsOwnRoot,
        /// <summary>The same child, joined to its own root by a revolute with connected collision: admitted, a constrained child's
        /// own-parent contact (Hollow SDF §1: "constrained mechanism children retain their declared own-parent contacts"). A guard that
        /// exempts only pairs the engine never collides refuses it.</summary>
        ChildJointedToItsOwnRoot,
        /// <summary>Two children of one root, 0.2 mm into each other and joined to each other by a revolute with connected collision
        /// (a chained hinge whose support is another hinge body): admitted. A guard that exempts only a child against its root refuses
        /// it.</summary>
        ChildrenOfOneRootJoinedToEachOther,
        /// <summary>A child joined only to a sibling, lying 0.2 mm into its own root with no joint between the two: refused. A guard
        /// that exempts every pair within one part admits it.</summary>
        ChildJoinedOnlyToASiblingInItsRoot,
        /// <summary>A child of one part joined, with connected collision, to the root body of another part and 0.2 mm into it: refused.
        /// A guard that exempts a joint pair when either body is a child, rather than when both resolve to one root, admits it.</summary>
        ChildJoinedToAnotherPart,
        /// <summary>Two self-owned dynamic boxes on one spot, the two bodies of one prismatic with connected collision: refused. Neither
        /// owns the other and the engine collides them; a guard that exempts every jointed pair admits it.</summary>
        BodiesOfOnePrismatic,
        /// <summary>The same boxes with the prismatic's connected collision disabled: admitted (the engine never collides them). A guard
        /// that measures joined pairs regardless of their collision refuses it.</summary>
        BodiesOfOnePrismaticNotColliding,
        /// <summary>Two self-owned dynamic spheres 0.2 mm deep, the two bodies of one revolute with connected collision: refused.</summary>
        BodiesOfOneRevolute,
        /// <summary>The same spheres with the revolute's connected collision disabled: admitted.</summary>
        BodiesOfOneRevoluteNotColliding,
        /// <summary>Two dynamic spheres 0.2 mm deep, one collider with collision participation disabled: admitted (the engine never
        /// collides it). A guard that measures disabled colliders refuses it.</summary>
        SpheresOneNotColliding,
        /// <summary>A dynamic tube and a dynamic frustum (outer radius 1 m each, yawed .137 rad) 1.9998 m apart, their walls 0.2 mm
        /// into each other: refused. A guard that measures hollow bodies only against static ones admits it.</summary>
        HollowPartnersBeyondTolerance,
        /// <summary>The same pair 2.02 m apart, 20 mm clear: admitted. A guard that measures a hollow body's bounding solid refuses
        /// it.</summary>
        HollowPartnersClear,
        /// <summary>A dynamic ball (r 0.1 m) centred in a dynamic tube's wall (radii 0.7 to 1 m): refused.</summary>
        BallInADynamicHollowWall,
        /// <summary>The same ball on the tube's axis, in its bore: admitted. A guard that measures a hollow body as solid refuses it.</summary>
        BallInADynamicHollowBore,
        /// <summary>Two identical coaxial dynamic tubes (radii 0.7 to 1 m, half-height 0.5 m) 0.2 m apart along their axis, one
        /// telescoped 0.8 m into the other: refused. Their walls coincide, so every surface witness is co-oriented; the upper tube's
        /// lower end lies in the lower tube's wall 0.15 m deep (half the wall). A guard that counts only witnesses with an opposing
        /// normal admits it.</summary>
        CoaxialTubesTelescopedFifthMetre,
        /// <summary>The same tubes 0.4 m apart, telescoped 0.6 m: refused, the same 0.15 m depth.</summary>
        CoaxialTubesTelescopedTwoFifthsMetre,
        /// <summary>The same tubes side by side with their centres 1 mm apart: refused. Each wall lies 1 mm inside the other's, with
        /// co-oriented normals on every surface; a guard that counts only opposing witnesses admits it.</summary>
        IdenticalTubesOneMillimetreApart,
        /// <summary>A thin coaxial dynamic sleeve (radii 0.8 to 0.9 m, half-height 0.4 m) wholly inside the tube's wall: refused, every
        /// sleeve surface 0.1 m deep with a co-oriented normal. A guard that counts only opposing witnesses admits it.</summary>
        ThinSleeveInsideATubeWall,
        /// <summary>The same tubes side by side 0.1 mm clear, ends coplanar: admitted. A guard that refuses a hollow pair on
        /// proximity rather than depth (a gap below +0.1 mm instead of −0.1 mm) refuses it. It cannot catch a guard that measures a
        /// hollow body's bounding cylinder, which is as clear here as the walls.</summary>
        IdenticalTubesSideBySideClear,
        /// <summary>The same tubes side by side, their outer walls 0.12 mm into each other: refused. A guard that loses a hollow
        /// pair's opposing outer walls, or takes 1 mm as the tolerance, admits it.</summary>
        IdenticalTubesSideBySideBeyondTolerance,
        /// <summary>The same tubes side by side, their outer walls 0.08 mm into each other: admitted. A guard that ignores the
        /// tolerance for a hollow pair, or reads the outer walls' lens as deeper than it is, refuses it.</summary>
        IdenticalTubesSideBySideWithinTolerance,
        /// <summary>A dynamic box (half 1 × 0.005 × 0.005 m) lying diagonally across a static tube at its thinnest wall (radii
        /// 0.7 − 1/256 to 0.7 m, half-height 2 m), centred in its bore: refused. Its ends lie outside the tube and its centre in the bore,
        /// so it crosses the wall twice between its vertices; a guard that samples only a partner's vertices and centre admits it.</summary>
        BoxAcrossAThinStaticTubeWall,
        /// <summary>The same box 1 mm above the tube's end: admitted. A guard that measures the tube's bounding solid refuses it.</summary>
        BoxAboveAThinStaticTubeEnd,
        /// <summary>A dynamic cylinder (radius 1/16 m, half-width 1 m) lying across the same tube's bore the same way: refused.</summary>
        CylinderAcrossAThinStaticTubeWall,
        /// <summary>The same cylinder 1 mm above the tube's end: admitted.</summary>
        CylinderAboveAThinStaticTubeEnd,
    }

    [Theory]
    [InlineData(Placement.SpheresBeyondTolerance, false)]
    [InlineData(Placement.SpheresWithinTolerance, true)]
    [InlineData(Placement.SpheresTouching, true)]
    [InlineData(Placement.SpheresCoincident, false)]
    [InlineData(Placement.BoxesCoincident, false)]
    [InlineData(Placement.SphereAtBoxCentre, false)]
    [InlineData(Placement.SphereAtCylinderCentre, false)]
    [InlineData(Placement.SphereOnCylinderAxisOffCentre, false)]
    [InlineData(Placement.CylindersCoincident, false)]
    [InlineData(Placement.BoxAtCylinderCentre, false)]
    [InlineData(Placement.RotorDiscsOfTwoParts, false)]
    [InlineData(Placement.BoxIntoStaticSolid, true)]
    [InlineData(Placement.ChildIntoItsOwnRoot, false)]
    [InlineData(Placement.ChildJointedToItsOwnRoot, true)]
    [InlineData(Placement.ChildrenOfOneRootJoinedToEachOther, true)]
    [InlineData(Placement.ChildJoinedOnlyToASiblingInItsRoot, false)]
    [InlineData(Placement.ChildJoinedToAnotherPart, false)]
    [InlineData(Placement.BodiesOfOnePrismatic, false)]
    [InlineData(Placement.BodiesOfOnePrismaticNotColliding, true)]
    [InlineData(Placement.BodiesOfOneRevolute, false)]
    [InlineData(Placement.BodiesOfOneRevoluteNotColliding, true)]
    [InlineData(Placement.SpheresOneNotColliding, true)]
    [InlineData(Placement.HollowPartnersBeyondTolerance, false)]
    [InlineData(Placement.HollowPartnersClear, true)]
    [InlineData(Placement.BallInADynamicHollowWall, false)]
    [InlineData(Placement.BallInADynamicHollowBore, true)]
    [InlineData(Placement.CoaxialTubesTelescopedFifthMetre, false)]
    [InlineData(Placement.CoaxialTubesTelescopedTwoFifthsMetre, false)]
    [InlineData(Placement.IdenticalTubesOneMillimetreApart, false)]
    [InlineData(Placement.ThinSleeveInsideATubeWall, false)]
    [InlineData(Placement.IdenticalTubesSideBySideClear, true)]
    [InlineData(Placement.IdenticalTubesSideBySideBeyondTolerance, false)]
    [InlineData(Placement.IdenticalTubesSideBySideWithinTolerance, true)]
    [InlineData(Placement.BoxAcrossAThinStaticTubeWall, false)]
    [InlineData(Placement.BoxAboveAThinStaticTubeEnd, true)]
    [InlineData(Placement.CylinderAcrossAThinStaticTubeWall, false)]
    [InlineData(Placement.CylinderAboveAThinStaticTubeEnd, true)]
    public void BodiesAuthoredInsideEachOtherBeyondThePlacementToleranceAreRefused(Placement placement, bool admitted)
    {
        // The 0.1 mm tolerance (Scene Graph §1) is straddled at ±20 %, not sat on: positions are f32 near the origin and the
        // narrowphase's gap carries rounding of order 1e-7 m, two hundred times smaller than the 0.02 mm margin.
        var scene = Build(placement);
        if (admitted)
        {
            Assert.NotEmpty(scene.Admit().Scene.Bodies.ToArray());
            return;
        }
        Assert.Equal(AdmissionRefusal.InitialInterpenetration, Assert.Throws<AdmissionRefusedException>(() => scene.Admit()).Reason);
    }

    private static LawScene Build(Placement placement)
    {
        const float r = .1f;
        var scene = new LawScene(bench: false);
        GpuBodyId Ball(float x) => scene.Sphere(new(x, 1f, 0f), r, 1f, LawMaterial.Bench, Vector3.Zero, Vector3.Zero, 0f, LawScene.Gravity);
        GpuBodyId Cube() => scene.Box(new(0f, 1f, 0f), new(r), 1f, LawMaterial.Bench);
        GpuBodyId Disc() => scene.Cylinder(new(0f, 1f, 0f), .3f, .065f, 2f, LawMaterial.Bench);
        // A hinge between two balls 0.2 mm deep, its anchor at their contact point.
        void Hinge(GpuBodyId a, GpuBodyId b, ConnectedCollision collision) => scene.Revolute(a, b,
            new(new(r - .0001f, 0f, 0f), Quaternion.Identity), new(new(.0001f - r, 0f, 0f), Quaternion.Identity), -1f, 1f, 0f, collision);
        void Slider(ConnectedCollision collision) => scene.Prismatic(scene.Box(new(0f, 1f, 0f), new(r), 2f, LawMaterial.Bench, gravity: 0f),
            scene.Box(new(0f, 1f, 0f), new(r), .5f, LawMaterial.Bench, gravity: 0f), ConstraintFrame.Identity, ConstraintFrame.Identity, 0f, 2f,
            0f, 0f, collision);
        GpuBodyId Tube() => Hollow(scene, ColliderShapeKind.Tube, new(0f, 4f, 0f), new(.7f, .5f, 0f));
        switch (placement)
        {
            case Placement.SpheresBeyondTolerance: Ball(0f); Ball(2 * r - .00012f); break;
            case Placement.SpheresWithinTolerance: Ball(0f); Ball(2 * r - .00008f); break;
            case Placement.SpheresTouching: Ball(0f); Ball(2 * r); break;
            case Placement.SpheresCoincident: Ball(0f); Ball(0f); break;
            case Placement.BoxesCoincident: Cube(); Cube(); break;
            case Placement.SphereAtBoxCentre: Cube(); Ball(0f); break;
            case Placement.SphereAtCylinderCentre: Disc(); Ball(0f); break;
            case Placement.SphereOnCylinderAxisOffCentre:
                Disc();
                scene.Sphere(new(0f, 1.03f, 0f), r, 1f, LawMaterial.Bench, Vector3.Zero, Vector3.Zero, 0f, LawScene.Gravity);
                break;
            case Placement.CylindersCoincident: Disc(); Disc(); break;
            case Placement.BoxAtCylinderCentre: Disc(); Cube(); break;
            case Placement.RotorDiscsOfTwoParts:
            {
                var axisZ = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
                scene.Cylinder(new(0f, 1f, 0f), .3f, .065f, 2f, LawMaterial.Bench, axisZ);
                scene.Cylinder(new(0f, 1.3f, 0f), .3f, .065f, 2f, LawMaterial.Bench, axisZ);
                break;
            }
            case Placement.BoxIntoStaticSolid:
                scene.StaticBox(new(0f, 1f, 0f), new(1f, .1f, 1f));
                scene.Box(new(0f, 1.2f - .0002f, 0f), new(.1f), 1f, LawMaterial.Bench);
                break;
            case Placement.ChildIntoItsOwnRoot: scene.Own(Ball(2 * r - .0002f), Ball(0f)); break;
            case Placement.ChildJointedToItsOwnRoot:
            {
                var (root, child) = (Ball(0f), Ball(2 * r - .0002f));
                scene.Own(child, root);
                Hinge(root, child, ConnectedCollision.Enabled);
                break;
            }
            case Placement.ChildrenOfOneRootJoinedToEachOther:
            {
                var (root, first, second) = (Ball(-1f), Ball(0f), Ball(2 * r - .0002f));
                scene.Own(first, root);
                scene.Own(second, root);
                Hinge(first, second, ConnectedCollision.Enabled);
                break;
            }
            case Placement.ChildJoinedOnlyToASiblingInItsRoot:
            {
                // The sibling sits where the hinge frames put it (one diameter less 0.2 mm beyond the child), clear of the root.
                var (root, child, sibling) = (Ball(0f), Ball(2 * r - .0002f), Ball(4 * r - .0004f));
                scene.Own(child, root);
                scene.Own(sibling, root);
                Hinge(child, sibling, ConnectedCollision.Enabled);
                break;
            }
            case Placement.ChildJoinedToAnotherPart:
            {
                var (root, child, other) = (Ball(-1f), Ball(0f), Ball(2 * r - .0002f));
                scene.Own(child, root);
                Hinge(child, other, ConnectedCollision.Enabled);
                break;
            }
            case Placement.BodiesOfOnePrismatic: Slider(ConnectedCollision.Enabled); break;
            case Placement.BodiesOfOnePrismaticNotColliding: Slider(ConnectedCollision.Disabled); break;
            case Placement.BodiesOfOneRevolute: Hinge(Ball(0f), Ball(2 * r - .0002f), ConnectedCollision.Enabled); break;
            case Placement.BodiesOfOneRevoluteNotColliding: Hinge(Ball(0f), Ball(2 * r - .0002f), ConnectedCollision.Disabled); break;
            case Placement.SpheresOneNotColliding:
                Ball(0f);
                scene.DisableCollision(scene.ColliderOf(Ball(2 * r - .0002f)));
                break;
            case Placement.HollowPartnersBeyondTolerance or Placement.HollowPartnersClear:
            {
                var separation = placement == Placement.HollowPartnersClear ? 2.02f : 1.9998f;
                Tube();
                Hollow(scene, ColliderShapeKind.Frustum, new Vector3(0f, 4f, 0f) + separation * Vector3.Transform(Vector3.UnitX, Yaw),
                    new(.3f, .5f, .8f));
                break;
            }
            case Placement.BallInADynamicHollowWall or Placement.BallInADynamicHollowBore:
                Tube();
                var inWall = placement == Placement.BallInADynamicHollowWall;
                scene.Sphere(new(inWall ? .85f : 0f, 4f, 0f), r, 1f, LawMaterial.Bench, Vector3.Zero, Vector3.Zero, 0f, 0f);
                break;
            case Placement.CoaxialTubesTelescopedFifthMetre or Placement.CoaxialTubesTelescopedTwoFifthsMetre:
                Tube();
                Hollow(scene, ColliderShapeKind.Tube,
                    new(0f, placement == Placement.CoaxialTubesTelescopedFifthMetre ? 4.2f : 4.4f, 0f), new(.7f, .5f, 0f));
                break;
            case Placement.IdenticalTubesOneMillimetreApart or Placement.IdenticalTubesSideBySideClear
                or Placement.IdenticalTubesSideBySideBeyondTolerance or Placement.IdenticalTubesSideBySideWithinTolerance:
                Tube();
                // Outer radius 1 m each, so centres 2 m apart touch; the side-by-side rows sit 0.1 mm clear, 0.12 mm in and 0.08 mm in.
                var apart = placement switch
                {
                    Placement.IdenticalTubesOneMillimetreApart => .001f,
                    Placement.IdenticalTubesSideBySideClear => 2.0001f,
                    Placement.IdenticalTubesSideBySideBeyondTolerance => 1.99988f,
                    _ => 1.99992f,
                };
                Hollow(scene, ColliderShapeKind.Tube, new(apart, 4f, 0f), new(.7f, .5f, 0f));
                break;
            case Placement.ThinSleeveInsideATubeWall:
                Tube();
                scene.DynamicHollow(ColliderShapeKind.Tube, new(0f, 4f, 0f), Yaw, .9f, new(.8f, .4f, 0f), LawMaterial.Bench, 1f, Vector3.One);
                break;
            case Placement.BoxAcrossAThinStaticTubeWall or Placement.BoxAboveAThinStaticTubeEnd
                or Placement.CylinderAcrossAThinStaticTubeWall or Placement.CylinderAboveAThinStaticTubeEnd:
            {
                // The tube's wall is the thinnest admitted, 1/256 m (Physics Core §3.1); its end is at y = 6 m. The partner's long axis
                // runs along (1, 0, 1)/√2; lifted, its lowest point sits 1 mm above the end.
                scene.StaticHollow(ColliderShapeKind.Tube, new(0f, 4f, 0f), Quaternion.Identity, .7f, new(.7f - 1f / 256, 2f, 0f),
                    LawMaterial.Bench);
                var diagonal = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 4);
                var lifted = placement is Placement.BoxAboveAThinStaticTubeEnd or Placement.CylinderAboveAThinStaticTubeEnd;
                if (placement is Placement.BoxAcrossAThinStaticTubeWall or Placement.BoxAboveAThinStaticTubeEnd)
                    scene.Box(new(0f, lifted ? 6.006f : 4f, 0f), new(1f, .005f, .005f), 1f, LawMaterial.Bench, diagonal);
                else
                    scene.Cylinder(new(0f, lifted ? 6.0635f : 4f, 0f), .0625f, 1f, 1f, LawMaterial.Bench,
                        diagonal * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2));
                break;
            }
            default: throw new ArgumentOutOfRangeException(nameof(placement));
        }
        return scene;
    }

    private static readonly Quaternion Yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, .137f);

    private static GpuBodyId Hollow(LawScene scene, ColliderShapeKind kind, Vector3 position, Vector3 lanes) =>
        scene.DynamicHollow(kind, position, Yaw, 1f, lanes, LawMaterial.Bench, 1f, Vector3.One);
}
