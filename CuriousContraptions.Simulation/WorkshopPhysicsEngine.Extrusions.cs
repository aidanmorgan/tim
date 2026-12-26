using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    /// <summary>The colliders of static bodies whose shape or place follows other bodies.</summary>
    private readonly List<SimCollider> _movingOnStatic = [];

    private void BindExtrusions(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        _movingOnStatic.Clear();
        foreach (var collider in _colliders)
        {
            var offset = layout.ColliderOffset(collider.Index);
            var joint = ReadU32(world, offset + PhysicsGpuAbi.ColliderExtrusionJointOffset);
            if (joint == 0) continue;
            collider.Extrusion = _joints[checked((int)joint - 1)];
            collider.Cut = ReadF32(world, offset + PhysicsGpuAbi.ColliderExtrusionCutOffset);
            collider.DistalOffset = ReadF32(world, offset + PhysicsGpuAbi.ColliderExtrusionDistalOffset);
            WorkshopCollisionKernels.RefreshCollider(collider);
            if (collider.Body.Motion == RigidMotionKind.Static) _movingOnStatic.Add(collider);
        }
    }

    /// <summary>Once the bodies have moved: a collider of a static body whose shape or place followed them wakes what touches it, as a
    /// changed gas shape does (Physics Core §5.3, <see cref="WakeCause.ShapeChange"/>). One that did not change wakes nothing.</summary>
    private void WakeAroundMovedColliders()
    {
        foreach (var collider in _movingOnStatic)
        {
            var before = (collider.Px, collider.Py, collider.Pz, collider.Qx, collider.Qy, collider.Qz, collider.Qw, collider.Hy);
            WorkshopCollisionKernels.RefreshCollider(collider);
            if (before != (collider.Px, collider.Py, collider.Pz, collider.Qx, collider.Qy, collider.Qz, collider.Qw, collider.Hy))
                WakeAround(collider, WakeCause.ShapeChange);
        }
    }

    private void AddOwnedManifolds(int first)
    {
        var firstManifold = _manifolds.Count;
        for (var i = first; i < _contacts.Count;)
        {
            var contact = _contacts[i];
            contact.FaceA = Face(contact.ColA, -contact.Normal);
            contact.FaceB = Face(contact.ColB, contact.Normal);
            contact.A = Owner(contact.ColA, contact.FaceA);
            contact.B = Owner(contact.ColB, contact.FaceB);
            if (contact.A == contact.B) { _contacts.RemoveAt(i); continue; }
            ContactManifold? match = null;
            for (var m = firstManifold; m < _manifolds.Count; m++)
            {
                var existing = _manifolds[m];
                if (existing.Points[0].A == contact.A && existing.Points[0].B == contact.B) { match = existing; break; }
            }
            if (match is null)
            {
                while (_manifoldPool.Count <= _manifolds.Count) _manifoldPool.Add(new());
                match = _manifoldPool[_manifolds.Count];
                match.Points.Clear();
                _manifolds.Add(match);
            }
            match.Points.Add(contact);
            i++;
        }
    }

    private static SimBody Owner(SimCollider collider, BoxFace? face) =>
        collider.Extrusion is { } joint && face == BoxFace.NegativeY ? joint.A : collider.Body;

    private static BoxFace? Face(SimCollider collider, Vector3 outward)
    {
        if (collider.Shape != ColliderShapeKind.Box) return null;
        var local = new Vector3(Vector3.Dot(outward, collider.U0), Vector3.Dot(outward, collider.U1),
            Vector3.Dot(outward, collider.U2));
        var absolute = Vector3.Abs(local);
        if (absolute.X >= absolute.Y && absolute.X >= absolute.Z) return local.X >= 0 ? BoxFace.PositiveX : BoxFace.NegativeX;
        if (absolute.Y >= absolute.Z) return local.Y >= 0 ? BoxFace.PositiveY : BoxFace.NegativeY;
        return local.Z >= 0 ? BoxFace.PositiveZ : BoxFace.NegativeZ;
    }
}
