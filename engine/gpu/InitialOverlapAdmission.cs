using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Gpu;

/// <summary>Admission's initial overlap rule (Scene Graph &amp; Compilation §1, Building Edits &amp; Initial Overlap Rejection; §3 step 1;
/// Hollow SDF §1, Scratch &amp; Placement Guard). Every participating collider is posed as the engine poses it at admission, and each
/// pair whose bodies are both dynamic, or one dynamic and the other a static hollow fixture, is measured by
/// <see cref="WorkshopCollisionKernels.Interpenetrates"/> against the 0.1 mm placement tolerance. Exempt are exactly the pairs the
/// engine never collides (one body; static with static; a collider whose participation is disabled; the two bodies of a declared
/// revolute or prismatic whose connected collision is disabled) and the two bodies of a declared revolute or prismatic within one
/// part, both resolving to the same <c>Owner</c> root (a constrained mechanism child and the body its joint attaches it to within its
/// own part). A dynamic body against a static solid is not measured (the solver pushes it out). An overlapping pair refuses the whole scene with
/// <see cref="AdmissionRefusal.InitialInterpenetration"/> before any table is built.</summary>
internal static class InitialOverlapAdmission
{
    public static void Validate(ReadOnlySpan<RigidBodyDeclaration> bodies, ReadOnlySpan<ColliderDeclaration> colliders,
        ReadOnlySpan<RevoluteConstraintDeclaration> revolutes, ReadOnlySpan<PrismaticConstraintDeclaration> prismatics)
    {
        var owners = new Dictionary<GpuBodyId, GpuBodyId>(bodies.Length);
        foreach (var body in bodies) owners.Add(body.Id, body.Owner);
        var exempt = new HashSet<(ulong, ulong)>();
        void Joined(GpuBodyId a, GpuBodyId b, ConnectedCollision collision)
        {
            if (collision == ConnectedCollision.Disabled || owners[a] == owners[b]) exempt.Add(Pair(a.Value, b.Value));
        }
        foreach (var joint in revolutes) Joined(joint.BodyA, joint.BodyB, joint.Collision);
        foreach (var joint in prismatics) Joined(joint.BodyA, joint.BodyB, joint.Collision);
        var posed = Posed(bodies, colliders);
        var scratch = new List<ContactPoint>(16);
        for (var i = 0; i < posed.Count; i++)
            for (var j = i + 1; j < posed.Count; j++)
            {
                var (a, b) = (posed[i], posed[j]);
                if (!Measured(a, b) || exempt.Contains(Pair(a.Body.Id, b.Body.Id))) continue;
                if (WorkshopCollisionKernels.Interpenetrates(a, b, HollowContactQuery.PlacementSlop, scratch))
                    throw new AdmissionRefusedException(AdmissionRefusal.InitialInterpenetration);
            }
    }

    private static (ulong, ulong) Pair(ulong a, ulong b) => a < b ? (a, b) : (b, a);

    private static bool Measured(SimCollider a, SimCollider b) =>
        a.Body != b.Body && (a.Body.Motion, b.Body.Motion) switch
        {
            (RigidMotionKind.Dynamic, RigidMotionKind.Dynamic) => true,
            (RigidMotionKind.Dynamic, _) => WorkshopCollisionKernels.IsHollow(b.Shape),
            (_, RigidMotionKind.Dynamic) => WorkshopCollisionKernels.IsHollow(a.Shape),
            _ => false
        };

    /// <summary>The participating colliders at their admitted world poses: a body at its cell and local position over 16 and its
    /// rotation, each collider posed on it by <see cref="Pose"/>.</summary>
    private static List<SimCollider> Posed(ReadOnlySpan<RigidBodyDeclaration> bodies,
        ReadOnlySpan<ColliderDeclaration> colliders)
    {
        var posedBodies = new Dictionary<GpuBodyId, SimBody>(bodies.Length);
        foreach (var body in bodies)
            posedBodies.Add(body.Id, new SimBody
            {
                Id = body.Id.Value, Motion = body.Motion,
                Px = (body.Cell.X + body.Local.X) / 16f, Py = (body.Cell.Y + body.Local.Y) / 16f, Pz = (body.Cell.Z + body.Local.Z) / 16f,
                Qx = body.Rotation.X, Qy = body.Rotation.Y, Qz = body.Rotation.Z, Qw = body.Rotation.W
            });
        var posed = new List<SimCollider>(colliders.Length);
        foreach (var collider in colliders)
        {
            if (collider.Participation == CollisionParticipation.Disabled) continue;
            posed.Add(Pose(posedBodies[collider.Body], collider));
        }
        return posed;
    }

    /// <summary>One collider as admission measures it: at its local pose on <paramref name="body"/> (a clipped extrusion's declared
    /// pose is its coordinate-0 bounds), refreshed as the engine refreshes it.</summary>
    internal static SimCollider Pose(SimBody body, ColliderDeclaration collider)
    {
        var pose = collider.Pose;
        var simulated = new SimCollider
        {
            Body = body, Shape = (ShapeKind)collider.Shape,
            Tx = pose.Translation.X, Ty = pose.Translation.Y, Tz = pose.Translation.Z,
            Rq = new Quaternion(pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z, pose.Rotation.W),
            Radius = collider.Radius.Value, Hx = collider.HalfExtents.X, Hy = collider.HalfExtents.Y, Hz = collider.HalfExtents.Z
        };
        WorkshopCollisionKernels.RefreshCollider(simulated);
        return simulated;
    }
}
