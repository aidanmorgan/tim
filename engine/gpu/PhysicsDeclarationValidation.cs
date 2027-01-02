using System;
using System.Numerics;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

public static class PhysicsDeclarationValidation
{
    public static void Validate(this PrismaticConstraintDeclaration declaration)
    {
        var (Id, BodyA, BodyB, FrameA, FrameB, Lower, Upper, Stiffness, Damping, Collision) = declaration;
        if (Id.Value == 0 || BodyA.Value == 0 || BodyB.Value == 0 || BodyA == BodyB ||
            !ClosedSet.IsDefined(Collision) || !float.IsFinite(Lower) || !float.IsFinite(Upper) ||
            Lower < -16 || Upper > 16 || Lower >= Upper || Lower > 0 || Upper < 0 ||
            !IsStrength(Stiffness) || !IsStrength(Damping))
            throw new ArgumentException("Invalid prismatic declaration.");
        FrameA.Validate(); FrameB.Validate();
        RequireCompliance(Stiffness, Damping, 1f / WorkshopCadenceSettings.PhysicalFrequency);
    }

    /// <summary>A spring, damper or friction may have any finite strength from zero, which declares none of it.</summary>
    private static bool IsStrength(float value) => float.IsFinite(value) && value >= 0f;

    /// <summary>The kernel's admission of a declared spring or damper (Physics Core §5.5, <c>Declared(k, c, vTarget)</c>): the compliant
    /// row's own mass h·(h·k + c), 1/γ, must be finite and positive, refused with
    /// <see cref="AdmissionRefusal.CompliantMassNotFinitePositive"/>; zero stiffness and damping declare no row.</summary>
    private static void RequireCompliance(float stiffness, float damping, float step)
    {
        if (stiffness == 0f && damping == 0f) return;
        var mass = step * (step * stiffness + damping);
        if (!float.IsFinite(mass) || !(mass > 0f))
            throw new AdmissionRefusedException(AdmissionRefusal.CompliantMassNotFinitePositive);
    }

    public static void Validate(this RevoluteConstraintDeclaration declaration)
    {
        var (Id, BodyA, BodyB, FrameA, FrameB, Lower, Upper, Travel, Stiffness, Damping, FrictionTorque, Collision) = declaration;
        if (Id.Value == 0 || BodyA.Value == 0 || BodyB.Value == 0 || BodyA == BodyB ||
            !ClosedSet.IsDefined(Collision) || !ClosedSet.IsDefined(Travel) || !float.IsFinite(Lower) || !float.IsFinite(Upper) ||
            Lower < -MathF.PI || Upper > MathF.PI || Lower >= Upper ||
            !IsStrength(Stiffness) || !IsStrength(Damping) || !IsStrength(FrictionTorque) ||
            (Travel == RevoluteTravel.Continuous && (Lower != -MathF.PI || Upper != MathF.PI || Stiffness != 0f)))
            throw new ArgumentException("Invalid revolute declaration.");
        FrameA.Validate(); FrameB.Validate();
        RequireCompliance(Stiffness, Damping, RevoluteRows.SubstepSeconds);
    }

    public static void ValidateAll(ReadOnlySpan<MechanicalTransmissionDeclaration> transmissions,
        IReadOnlyDictionary<GpuBodyId, RigidBodyDeclaration> bodies,
        ReadOnlySpan<RevoluteConstraintDeclaration> joints,
        ReadOnlySpan<PrismaticConstraintDeclaration> sliders)
    {
        var jointIds = new HashSet<ConstraintCoordinateReference>();
        foreach (var joint in joints) jointIds.Add(new(joint.Id));
        foreach (var slider in sliders) jointIds.Add(new(slider.Id));
        var ids = new HashSet<MechanicalTransmissionId>();
        var outputs = new HashSet<ConstraintCoordinateReference>();
        var inputs = new HashSet<ConstraintCoordinateReference>();
        foreach (var transmission in transmissions)
        {
            transmission.Validate();
            if (!ids.Add(transmission.Id))
                throw new ArgumentException("Duplicate mechanical transmission identity.");
            if (!outputs.Add(transmission.Driving) || !inputs.Add(transmission.Driven))
                throw new ArgumentException("Mechanical coordinates support one connection per role.");
            if (!jointIds.Contains(transmission.Driving) || !jointIds.Contains(transmission.Driven))
                throw new ArgumentException("A mechanical transmission requires admitted coordinates.");
            if (transmission.Owner != default &&
                !bodies.ContainsKey(transmission.Owner))
                throw new ArgumentException("Mechanical transmission provenance body must be admitted.");
        }
    }

    public static void ValidateAll(ReadOnlySpan<DrivenSurfaceDeclaration> surfaces,
        ReadOnlySpan<ColliderDeclaration> colliders, ReadOnlySpan<RevoluteConstraintDeclaration> joints)
    {
        var geometry = colliders.ToArray().ToDictionary(collider => collider.Id);
        var sources = joints.ToArray().Select(joint => joint.Id).ToHashSet();
        var ids = new HashSet<DrivenSurfaceId>();
        var faces = new HashSet<(GpuColliderId, BoxFace)>();
        foreach (var surface in surfaces)
        {
            surface.Validate();
            if (!ids.Add(surface.Id) || !faces.Add((surface.Collider, surface.Face)) ||
                !geometry.TryGetValue(surface.Collider, out var collider) ||
                collider.Body != surface.Carrier || collider.Shape != ColliderShapeKind.Box ||
                !sources.Contains(surface.Source))
                throw new ArgumentException("Driven surface references must resolve uniquely.");
            var q = collider.Pose.Rotation;
            var normal = Vector3.Transform(BoxFaces.Normal(surface.Face), new Quaternion(q.X, q.Y, q.Z, q.W));
            if (MathF.Abs(Vector3.Dot(normal, surface.LocalDirection)) > 1e-4f)
                throw new ArgumentException("Driven surface tangent must lie in its selected face.");
        }
    }
}


/// <summary>Unique carrying-body membership for compiled packages, independent of the selected hinge support.</summary>
public sealed class PackageBodyMembership
{
    private readonly Dictionary<GpuBodyId, GpuBodyId> _roots = new();

    public PackageBodyMembership(IPhysicsSceneDeclaration physics)
    {
        foreach (var body in physics.Bodies)
            if (body.Owner.Value == 0 || !_roots.TryAdd(body.Id, body.Owner))
                throw new ArgumentException("Missing owner or duplicate physical body.");
        foreach (var owner in _roots.Values)
            if (!_roots.TryGetValue(owner, out var root) || root != owner)
                throw new ArgumentException("A physical owner must resolve to a self-owned root body.");
    }

    public GpuBodyId Root(GpuBodyId body) => _roots.TryGetValue(body, out var root) ? root :
        throw new ArgumentException("Absent physical package body.");

    public bool Owns(GpuBodyId owner, GpuBodyId body) => _roots.TryGetValue(body, out var root) && root == owner;

    public void ValidateOwners(IReadOnlySet<GpuBodyId> owners)
    {
        foreach (var (body, root) in _roots)
        {
            if (owners.Contains(body) && body != root)
                throw new ArgumentException("A package root cannot be carried by another package.");
            if (body != root && !owners.Contains(root))
                throw new ArgumentException("A carried body has no package owner.");
        }
    }
}
