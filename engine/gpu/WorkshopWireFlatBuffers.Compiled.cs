using CuriousContraptions.Abstractions;
using System;
using CuriousContraptions.Abstractions.Mechanical;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using Google.FlatBuffers;
using W = CuriousContraptions.Wire;

namespace CuriousContraptions.Gpu;

public static partial class WorkshopWireFlatBuffers
{
    private static Offset<W.TensileSpanRecord> EncodeTensile(FlatBufferBuilder b, TensileSpanDeclaration value)
    {
        W.TensileSpanRecord.StartTensileSpanRecord(b);
        W.TensileSpanRecord.AddId(b, value.Id.Value); W.TensileSpanRecord.AddRoute(b, value.Route.Value);
        W.TensileSpanRecord.AddOrder(b, value.Order);
        W.TensileSpanRecord.AddBodyA(b, value.BodyA.Value); W.TensileSpanRecord.AddBodyB(b, value.BodyB.Value);
        W.TensileSpanRecord.AddLocalA(b, W.Vec3f.CreateVec3f(b, value.LocalA.X, value.LocalA.Y, value.LocalA.Z));
        W.TensileSpanRecord.AddLocalB(b, W.Vec3f.CreateVec3f(b, value.LocalB.X, value.LocalB.Y, value.LocalB.Z));
        W.TensileSpanRecord.AddMaximumLength(b, value.MaximumLength); W.TensileSpanRecord.AddComplete(b, value.Complete);
        W.TensileSpanRecord.AddGuide(b, value.Guide.Value);
        W.TensileSpanRecord.AddGuideRadius(b, value.GuideRadius);
        W.TensileSpanRecord.AddGuideOffset(b, W.Vec3f.CreateVec3f(b, value.GuideOffset.X, value.GuideOffset.Y, value.GuideOffset.Z));
        W.TensileSpanRecord.AddGuideGroove(b, EncodeGroove(b, value.GuideGroove));
        W.TensileSpanRecord.AddFrictionArmA(b, value.FrictionArmA); W.TensileSpanRecord.AddFrictionArmB(b, value.FrictionArmB);
        return W.TensileSpanRecord.EndTensileSpanRecord(b);
    }

    private static Offset<W.GuideGrooveRecord> EncodeGroove(FlatBufferBuilder b, GuideGroove value) =>
        W.GuideGrooveRecord.CreateGuideGrooveRecord(b, value.Axle.X, value.Axle.Y, value.Axle.Z, value.HalfWidth, value.Height);

    private static GuideGroove DecodeGroove(W.GuideGrooveRecord row)
    {
        var axle = row.Axle;
        return new(new(axle.X, axle.Y, axle.Z), row.HalfWidth, row.Height);
    }

    private static TensileSpanDeclaration DecodeTensile(W.TensileSpanRecord row)
    {
        var a = Required(row.LocalA, "tensile local A"); var b = Required(row.LocalB, "tensile local B");
        var offset = row.GuideOffset;
        var guideOffset = offset.HasValue ? new Vector3(offset.Value.X, offset.Value.Y, offset.Value.Z) : Vector3.Zero;
        return new(new(row.Id), new(row.Route), row.Order, new(row.BodyA), new(a.X, a.Y, a.Z),
            new(row.BodyB), new(b.X, b.Y, b.Z), row.MaximumLength, row.Complete,
            Required(row.FrictionArmA, "tensile friction arm A"), Required(row.FrictionArmB, "tensile friction arm B"),
            row.GuideRadius, guideOffset, new(row.Guide), DecodeGroove(Required(row.GuideGroove, "tensile guide groove")));
    }

    private static Offset<W.CapabilityRopeGuideRecord> EncodeRopeGuide(FlatBufferBuilder b, RopeGuideDeclaration value)
    {
        W.CapabilityRopeGuideRecord.StartCapabilityRopeGuideRecord(b);
        W.CapabilityRopeGuideRecord.AddId(b, value.Id.Value);
        W.CapabilityRopeGuideRecord.AddBody(b, value.Body.Value);
        W.CapabilityRopeGuideRecord.AddRadius(b, value.Radius);
        W.CapabilityRopeGuideRecord.AddOffset(b, W.Vec3f.CreateVec3f(b, value.Offset.X, value.Offset.Y, value.Offset.Z));
        W.CapabilityRopeGuideRecord.AddGroove(b, EncodeGroove(b, value.Groove));
        return W.CapabilityRopeGuideRecord.EndCapabilityRopeGuideRecord(b);
    }

    private static RopeGuideDeclaration DecodeRopeGuide(W.CapabilityRopeGuideRecord row)
    {
        var offset = Required(row.Offset, "rope guide offset");
        return new(new(row.Id), new(row.Body), row.Radius, new(offset.X, offset.Y, offset.Z), DecodeGroove(Required(row.Groove, "rope guide groove")));
    }

    private static Offset<W.MechanicalTransmissionRecord> EncodeMechanicalTransmission(FlatBufferBuilder b, MechanicalTransmissionDeclaration value) =>
        W.MechanicalTransmissionRecord.CreateMechanicalTransmissionRecord(
            b, value.Id.Value, CoordinateIdentity(value.Driving), CoordinateIdentity(value.Driven),
            (byte)value.Driving.Kind, (byte)value.Driven.Kind, (byte)value.ConstraintKind, value.Ratio, value.CloseSeconds, value.Owner.Value,
            value.Retention?.Value ?? 0, value.InitialRetentionCoordinate);

    private static MechanicalTransmissionDeclaration DecodeMechanicalTransmission(W.MechanicalTransmissionRecord row) =>
        new(new(row.Id), DecodeCoordinate(row.DrivingKind, row.DrivingCoordinate), DecodeCoordinate(row.DrivenKind, row.DrivenCoordinate),
            row.Ratio, ObservationEnum<TransmissionConstraintKind>(row.ConstraintKind), row.CloseSeconds, new(row.Owner),
            row.Retention == 0 ? null : new PrismaticRetentionId(row.Retention), row.InitialRetentionCoordinate);

    private static ulong CoordinateIdentity(ConstraintCoordinateReference coordinate) =>
        CoordinateKinds.TryGet(coordinate.Kind, out var route) ? route.Identity(coordinate) : throw new ArgumentException("Unsupported coordinate kind.");

    /// <summary>An undefined stored kind is refused by <see cref="ObservationEnum{T}"/> first; the miss arm is the lookup's required else.</summary>
    private static ConstraintCoordinateReference DecodeCoordinate(byte kind, ulong identity) =>
        CoordinateKinds.TryGet(ObservationEnum<CoordinateKind>(kind), out var route) ? route.Of(identity)
            : throw new ArgumentException("Unsupported coordinate kind.");

    private static Offset<W.DrivenSurfaceRecord> EncodeDrivenSurface(FlatBufferBuilder b, DrivenSurfaceDeclaration value)
    {
        W.DrivenSurfaceRecord.StartDrivenSurfaceRecord(b);
        W.DrivenSurfaceRecord.AddId(b, value.Id.Value);
        W.DrivenSurfaceRecord.AddCarrier(b, value.Carrier.Value);
        W.DrivenSurfaceRecord.AddCollider(b, value.Collider.Value);
        W.DrivenSurfaceRecord.AddFace(b, (byte)value.Face);
        W.DrivenSurfaceRecord.AddSource(b, value.Source.Value);
        W.DrivenSurfaceRecord.AddDirection(b, W.Vec3f.CreateVec3f(b, value.LocalDirection.X, value.LocalDirection.Y, value.LocalDirection.Z));
        W.DrivenSurfaceRecord.AddTravelPerRadian(b, value.TravelPerRadian);
        return W.DrivenSurfaceRecord.EndDrivenSurfaceRecord(b);
    }

    private static DrivenSurfaceDeclaration DecodeDrivenSurface(W.DrivenSurfaceRecord row)
    {
        var direction = Required(row.Direction, "surface direction");
        return new(new(row.Id), new(row.Carrier), new(row.Collider),
            (CuriousContraptions.Abstractions.Mechanical.BoxFace)row.Face, new(row.Source),
            new(direction.X, direction.Y, direction.Z), row.TravelPerRadian);
    }

    private static Offset<W.CompliantSurfaceRecord> EncodeCompliantSurface(FlatBufferBuilder b, CompliantSurfaceDeclaration value) =>
        W.CompliantSurfaceRecord.CreateCompliantSurfaceRecord(b, value.Id.Value, value.Body.Value, value.HalfX, value.HalfZ,
            value.RestHeight, value.MaxStroke, value.Tension, value.DampingRatio, value.ArrivalDepth);

    private static CompliantSurfaceDeclaration DecodeCompliantSurface(W.CompliantSurfaceRecord row) => new(new(row.Id), new(row.Body),
        row.HalfX, row.HalfZ, row.RestHeight, row.MaxStroke, row.ArrivalDepth, row.Tension, row.DampingRatio);

    private static Offset<W.CapabilityRigidBodyDeclarationRecord> EncodeCapabilityRigidBodyDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.RigidBodyDeclaration value)
    {
        var cell = EncodeCapabilityCellOriginRecord(b, value.Cell);
        var local = EncodeCapabilityLocalPositionRecord(b, value.Local);
        var rotation = EncodeCapabilityCanonicalRotationRecord(b, value.Rotation);
        var velocity = EncodeCapabilityLinearVelocityRecord(b, value.Velocity);
        var angular_velocity = EncodeCapabilityAngularVelocityRecord(b, value.AngularVelocity);
        var gravity = EncodeCapabilityAccelerationVectorRecord(b, value.Gravity);
        var mass_properties = EncodeCapabilityRigidMassPropertiesRecord(b, value.MassProperties);
        var target_mask = W.CapabilityRigidBodyDeclarationRecord.CreateTargetMaskVector(b, value.Classes.Words.ToArray());
        W.CapabilityRigidBodyDeclarationRecord.StartCapabilityRigidBodyDeclarationRecord(b);
        W.CapabilityRigidBodyDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityRigidBodyDeclarationRecord.AddOwner(b, value.Owner.Value);
        W.CapabilityRigidBodyDeclarationRecord.AddMotion(b, (uint)value.Motion);
        W.CapabilityRigidBodyDeclarationRecord.AddCell(b, cell);
        W.CapabilityRigidBodyDeclarationRecord.AddLocal(b, local);
        W.CapabilityRigidBodyDeclarationRecord.AddRotation(b, rotation);
        W.CapabilityRigidBodyDeclarationRecord.AddVelocity(b, velocity);
        W.CapabilityRigidBodyDeclarationRecord.AddAngularVelocity(b, angular_velocity);
        W.CapabilityRigidBodyDeclarationRecord.AddMass(b, value.Mass.Value);
        W.CapabilityRigidBodyDeclarationRecord.AddGravity(b, gravity);
        W.CapabilityRigidBodyDeclarationRecord.AddLinearDrag(b, value.LinearDrag.Value);
        W.CapabilityRigidBodyDeclarationRecord.AddMassProperties(b, mass_properties);
        W.CapabilityRigidBodyDeclarationRecord.AddTargetMask(b, target_mask);
        return W.CapabilityRigidBodyDeclarationRecord.EndCapabilityRigidBodyDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.RigidBodyDeclaration DecodeCapabilityRigidBodyDeclarationRecord(W.CapabilityRigidBodyDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.GpuBodyId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.Owner),
        ObservationEnum<CuriousContraptions.Gpu.RigidMotionKind>(row.Motion),
        DecodeCapabilityCellOriginRecord(Required(row.Cell, "Cell")),
        DecodeCapabilityLocalPositionRecord(Required(row.Local, "Local")),
        DecodeCapabilityCanonicalRotationRecord(Required(row.Rotation, "Rotation")),
        DecodeCapabilityLinearVelocityRecord(Required(row.Velocity, "Velocity")),
        DecodeCapabilityAngularVelocityRecord(Required(row.AngularVelocity, "AngularVelocity")),
        new CuriousContraptions.Gpu.Kilograms(row.Mass),
        DecodeCapabilityAccelerationVectorRecord(Required(row.Gravity, "Gravity")),
        new CuriousContraptions.Gpu.InverseSeconds(row.LinearDrag),
        DecodeCapabilityRigidMassPropertiesRecord(Required(row.MassProperties, "MassProperties")),
        DecodeTargetMask(row.TargetMaskLength, row.TargetMask));

    private static Offset<W.CapabilityCellOriginRecord> EncodeCapabilityCellOriginRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.CellOrigin value)
    {
        W.CapabilityCellOriginRecord.StartCapabilityCellOriginRecord(b);
        W.CapabilityCellOriginRecord.AddX(b, value.X);
        W.CapabilityCellOriginRecord.AddY(b, value.Y);
        W.CapabilityCellOriginRecord.AddZ(b, value.Z);
        return W.CapabilityCellOriginRecord.EndCapabilityCellOriginRecord(b);
    }

    private static CuriousContraptions.Gpu.CellOrigin DecodeCapabilityCellOriginRecord(W.CapabilityCellOriginRecord row) => new(
        row.X,
        row.Y,
        row.Z);

    private static Offset<W.CapabilityLocalPositionRecord> EncodeCapabilityLocalPositionRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.LocalPosition value)
    {
        W.CapabilityLocalPositionRecord.StartCapabilityLocalPositionRecord(b);
        W.CapabilityLocalPositionRecord.AddX(b, value.X);
        W.CapabilityLocalPositionRecord.AddY(b, value.Y);
        W.CapabilityLocalPositionRecord.AddZ(b, value.Z);
        return W.CapabilityLocalPositionRecord.EndCapabilityLocalPositionRecord(b);
    }

    private static CuriousContraptions.Gpu.LocalPosition DecodeCapabilityLocalPositionRecord(W.CapabilityLocalPositionRecord row) => new(
        row.X,
        row.Y,
        row.Z);

    private static Offset<W.CapabilityCanonicalRotationRecord> EncodeCapabilityCanonicalRotationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.CanonicalRotation value)
    {
        W.CapabilityCanonicalRotationRecord.StartCapabilityCanonicalRotationRecord(b);
        W.CapabilityCanonicalRotationRecord.AddX(b, value.X);
        W.CapabilityCanonicalRotationRecord.AddY(b, value.Y);
        W.CapabilityCanonicalRotationRecord.AddZ(b, value.Z);
        W.CapabilityCanonicalRotationRecord.AddW(b, value.W);
        return W.CapabilityCanonicalRotationRecord.EndCapabilityCanonicalRotationRecord(b);
    }

    private static CuriousContraptions.Gpu.CanonicalRotation DecodeCapabilityCanonicalRotationRecord(W.CapabilityCanonicalRotationRecord row) => new(
        row.X,
        row.Y,
        row.Z,
        row.W);

    private static Offset<W.CapabilityLinearVelocityRecord> EncodeCapabilityLinearVelocityRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.LinearVelocity value)
    {
        W.CapabilityLinearVelocityRecord.StartCapabilityLinearVelocityRecord(b);
        W.CapabilityLinearVelocityRecord.AddX(b, value.X);
        W.CapabilityLinearVelocityRecord.AddY(b, value.Y);
        W.CapabilityLinearVelocityRecord.AddZ(b, value.Z);
        return W.CapabilityLinearVelocityRecord.EndCapabilityLinearVelocityRecord(b);
    }

    private static CuriousContraptions.Gpu.LinearVelocity DecodeCapabilityLinearVelocityRecord(W.CapabilityLinearVelocityRecord row) => new(
        row.X,
        row.Y,
        row.Z);

    private static Offset<W.CapabilityAngularVelocityRecord> EncodeCapabilityAngularVelocityRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.AngularVelocity value)
    {
        W.CapabilityAngularVelocityRecord.StartCapabilityAngularVelocityRecord(b);
        W.CapabilityAngularVelocityRecord.AddX(b, value.X);
        W.CapabilityAngularVelocityRecord.AddY(b, value.Y);
        W.CapabilityAngularVelocityRecord.AddZ(b, value.Z);
        return W.CapabilityAngularVelocityRecord.EndCapabilityAngularVelocityRecord(b);
    }

    private static CuriousContraptions.Gpu.AngularVelocity DecodeCapabilityAngularVelocityRecord(W.CapabilityAngularVelocityRecord row) => new(
        row.X,
        row.Y,
        row.Z);

    private static Offset<W.CapabilityAccelerationVectorRecord> EncodeCapabilityAccelerationVectorRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.AccelerationVector value)
    {
        W.CapabilityAccelerationVectorRecord.StartCapabilityAccelerationVectorRecord(b);
        W.CapabilityAccelerationVectorRecord.AddX(b, value.X);
        W.CapabilityAccelerationVectorRecord.AddY(b, value.Y);
        W.CapabilityAccelerationVectorRecord.AddZ(b, value.Z);
        return W.CapabilityAccelerationVectorRecord.EndCapabilityAccelerationVectorRecord(b);
    }

    private static CuriousContraptions.Gpu.AccelerationVector DecodeCapabilityAccelerationVectorRecord(W.CapabilityAccelerationVectorRecord row) => new(
        row.X,
        row.Y,
        row.Z);

    private static Offset<W.CapabilityRigidMassPropertiesRecord> EncodeCapabilityRigidMassPropertiesRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.RigidMassProperties value)
    {
        var local_centre_of_mass = EncodeCapabilityMetreVectorRecord(b, value.LocalCentreOfMass);
        var principal_frame = EncodeCapabilityCanonicalRotationRecord(b, value.PrincipalFrame);
        W.CapabilityRigidMassPropertiesRecord.StartCapabilityRigidMassPropertiesRecord(b);
        W.CapabilityRigidMassPropertiesRecord.AddLocalCentreOfMass(b, local_centre_of_mass);
        W.CapabilityRigidMassPropertiesRecord.AddPrincipalFrame(b, principal_frame);
        W.CapabilityRigidMassPropertiesRecord.AddX(b, value.X.Moment);
        W.CapabilityRigidMassPropertiesRecord.AddY(b, value.Y.Moment);
        W.CapabilityRigidMassPropertiesRecord.AddZ(b, value.Z.Moment);
        return W.CapabilityRigidMassPropertiesRecord.EndCapabilityRigidMassPropertiesRecord(b);
    }

    private static CuriousContraptions.Gpu.RigidMassProperties DecodeCapabilityRigidMassPropertiesRecord(W.CapabilityRigidMassPropertiesRecord row) => new(
        DecodeCapabilityMetreVectorRecord(Required(row.LocalCentreOfMass, "LocalCentreOfMass")),
        DecodeCapabilityCanonicalRotationRecord(Required(row.PrincipalFrame, "PrincipalFrame")),
        new CuriousContraptions.Gpu.PrincipalInertia(row.X),
        new CuriousContraptions.Gpu.PrincipalInertia(row.Y),
        new CuriousContraptions.Gpu.PrincipalInertia(row.Z));

    private static Offset<W.CapabilityMetreVectorRecord> EncodeCapabilityMetreVectorRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.MetreVector value)
    {
        W.CapabilityMetreVectorRecord.StartCapabilityMetreVectorRecord(b);
        W.CapabilityMetreVectorRecord.AddX(b, value.X);
        W.CapabilityMetreVectorRecord.AddY(b, value.Y);
        W.CapabilityMetreVectorRecord.AddZ(b, value.Z);
        return W.CapabilityMetreVectorRecord.EndCapabilityMetreVectorRecord(b);
    }

    private static CuriousContraptions.Gpu.MetreVector DecodeCapabilityMetreVectorRecord(W.CapabilityMetreVectorRecord row) => new(
        row.X,
        row.Y,
        row.Z);

    private static Offset<W.CapabilityColliderDeclarationRecord> EncodeCapabilityColliderDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.ColliderDeclaration value)
    {
        var pose = EncodeCapabilityRigidLocalPoseRecord(b, value.Pose);
        var half_extents = EncodeCapabilityMetreVectorRecord(b, value.HalfExtents);
        var extrusion = value.Extrusion is { } exposure ? W.ClippedExtrusionRecord.CreateClippedExtrusionRecord(b,
            exposure.Coordinate.Value, exposure.MaterialBody.Value, exposure.ClippingBody.Value, exposure.Cut,
            exposure.DistalOffset, exposure.HalfExtents.X, exposure.HalfExtents.Y) : default;
        W.CapabilityColliderDeclarationRecord.StartCapabilityColliderDeclarationRecord(b);
        W.CapabilityColliderDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityColliderDeclarationRecord.AddBody(b, value.Body.Value);
        W.CapabilityColliderDeclarationRecord.AddMaterial(b, value.Material.Value);
        W.CapabilityColliderDeclarationRecord.AddShape(b, (uint)value.Shape);
        W.CapabilityColliderDeclarationRecord.AddPose(b, pose);
        W.CapabilityColliderDeclarationRecord.AddRadius(b, value.Radius.Value);
        W.CapabilityColliderDeclarationRecord.AddHalfExtents(b, half_extents);
        if (value.Extrusion.HasValue) W.CapabilityColliderDeclarationRecord.AddExtrusion(b, extrusion);
        W.CapabilityColliderDeclarationRecord.AddParticipation(b,
            W.CollisionParticipationRecord.CreateCollisionParticipationRecord(b, (uint)value.Participation));
        W.CapabilityColliderDeclarationRecord.AddStressConcentration(b, value.StressConcentration);
        return W.CapabilityColliderDeclarationRecord.EndCapabilityColliderDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.ColliderDeclaration DecodeCapabilityColliderDeclarationRecord(W.CapabilityColliderDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.GpuColliderId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.Body),
        new CuriousContraptions.Gpu.GpuMaterialId(row.Material),
        ObservationEnum<CuriousContraptions.Abstractions.ColliderShapeKind>(row.Shape),
        DecodeCapabilityRigidLocalPoseRecord(Required(row.Pose, "Pose")),
        new CuriousContraptions.Gpu.Metres(row.Radius),
        DecodeCapabilityMetreVectorRecord(Required(row.HalfExtents, "HalfExtents")),
        row.Extrusion is { } extrusion ? new ClippedExtrusionDeclaration(new(extrusion.Coordinate),
            new(extrusion.MaterialBody), new(extrusion.ClippingBody), extrusion.Cut, extrusion.DistalOffset,
            new(extrusion.HalfX, extrusion.HalfZ)) : null)
        {
            Participation = ObservationEnum<CuriousContraptions.Abstractions.CollisionParticipation>(Required(row.Participation, "Participation").Value),
            StressConcentration = row.StressConcentration
        };

    private static Offset<W.CapabilityRigidLocalPoseRecord> EncodeCapabilityRigidLocalPoseRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.RigidLocalPose value)
    {
        var translation = EncodeCapabilityMetreVectorRecord(b, value.Translation);
        var rotation = EncodeCapabilityCanonicalRotationRecord(b, value.Rotation);
        W.CapabilityRigidLocalPoseRecord.StartCapabilityRigidLocalPoseRecord(b);
        W.CapabilityRigidLocalPoseRecord.AddTranslation(b, translation);
        W.CapabilityRigidLocalPoseRecord.AddRotation(b, rotation);
        return W.CapabilityRigidLocalPoseRecord.EndCapabilityRigidLocalPoseRecord(b);
    }

    private static CuriousContraptions.Gpu.RigidLocalPose DecodeCapabilityRigidLocalPoseRecord(W.CapabilityRigidLocalPoseRecord row) => new(
        DecodeCapabilityMetreVectorRecord(Required(row.Translation, "Translation")),
        DecodeCapabilityCanonicalRotationRecord(Required(row.Rotation, "Rotation")));

    private static Offset<W.CapabilityContactMaterialDeclarationRecord> EncodeCapabilityContactMaterialDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.ContactMaterialDeclaration value)
    {
        W.CapabilityContactMaterialDeclarationRecord.StartCapabilityContactMaterialDeclarationRecord(b);
        W.CapabilityContactMaterialDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityContactMaterialDeclarationRecord.AddRestitution(b, value.Restitution.Value);
        W.CapabilityContactMaterialDeclarationRecord.AddBounceThreshold(b, value.BounceThreshold.Value);
        W.CapabilityContactMaterialDeclarationRecord.AddFriction(b, value.Friction.Value);
        W.CapabilityContactMaterialDeclarationRecord.AddRollingResistance(b, value.RollingResistance.Value);
        return W.CapabilityContactMaterialDeclarationRecord.EndCapabilityContactMaterialDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.ContactMaterialDeclaration DecodeCapabilityContactMaterialDeclarationRecord(W.CapabilityContactMaterialDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.GpuMaterialId(row.Id),
        new CuriousContraptions.Gpu.Restitution(row.Restitution),
        new CuriousContraptions.Gpu.LinearSpeed(row.BounceThreshold),
        new CuriousContraptions.Gpu.FrictionCoefficient(row.Friction),
        new CuriousContraptions.Gpu.RollingResistance(row.RollingResistance));

    private static Offset<W.CapabilityResidenceSensorDeclarationRecord> EncodeCapabilityResidenceSensorDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.ResidenceSensorDeclaration value)
    {
        var targets = EncodeCapabilityBodyTargetSetRecord(b, value.Targets);
        var pose = EncodeCapabilityRigidLocalPoseRecord(b, value.Pose);
        var minimum = EncodeCapabilityMetreVectorRecord(b, value.Minimum);
        var maximum = EncodeCapabilityMetreVectorRecord(b, value.Maximum);
        W.CapabilityResidenceSensorDeclarationRecord.StartCapabilityResidenceSensorDeclarationRecord(b);
        W.CapabilityResidenceSensorDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityResidenceSensorDeclarationRecord.AddFrame(b, value.Frame.Value);
        W.CapabilityResidenceSensorDeclarationRecord.AddTargets(b, targets);
        W.CapabilityResidenceSensorDeclarationRecord.AddPose(b, pose);
        W.CapabilityResidenceSensorDeclarationRecord.AddMinimum(b, minimum);
        W.CapabilityResidenceSensorDeclarationRecord.AddMaximum(b, maximum);
        W.CapabilityResidenceSensorDeclarationRecord.AddSpeedLimit(b, value.SpeedLimit.Value);
        W.CapabilityResidenceSensorDeclarationRecord.AddDwell(b, value.Dwell.Value);
        W.CapabilityResidenceSensorDeclarationRecord.AddParticipation(b, (uint)value.Participation);
        W.CapabilityResidenceSensorDeclarationRecord.AddOccupancy(b, (byte)value.Occupancy);
        return W.CapabilityResidenceSensorDeclarationRecord.EndCapabilityResidenceSensorDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.ResidenceSensorDeclaration DecodeCapabilityResidenceSensorDeclarationRecord(W.CapabilityResidenceSensorDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.GpuSensorId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.Frame),
        DecodeCapabilityBodyTargetSetRecord(Required(row.Targets, "Targets")),
        DecodeCapabilityRigidLocalPoseRecord(Required(row.Pose, "Pose")),
        DecodeCapabilityMetreVectorRecord(Required(row.Minimum, "Minimum")),
        DecodeCapabilityMetreVectorRecord(Required(row.Maximum, "Maximum")),
        new CuriousContraptions.Gpu.LinearSpeed(row.SpeedLimit),
        new CuriousContraptions.Gpu.DurationSeconds(row.Dwell),
        ObservationEnum<CuriousContraptions.Gpu.SensorParticipation>(row.Participation),
        ObservationEnum<CuriousContraptions.Gpu.ResidenceOccupancy>(row.Occupancy));

    private static Offset<W.CapabilityBodyTargetSetRecord> EncodeCapabilityBodyTargetSetRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.BodyTargetSet value)
    {
        var mask = W.CapabilityBodyTargetSetRecord.CreateMaskVector(b, value.Classes.Words.ToArray());
        W.CapabilityBodyTargetSetRecord.StartCapabilityBodyTargetSetRecord(b);
        W.CapabilityBodyTargetSetRecord.AddKind(b, (uint)value.Kind);
        W.CapabilityBodyTargetSetRecord.AddBody(b, value.Body.Value);
        W.CapabilityBodyTargetSetRecord.AddMask(b, mask);
        return W.CapabilityBodyTargetSetRecord.EndCapabilityBodyTargetSetRecord(b);
    }

    private static CuriousContraptions.Gpu.BodyTargetSet DecodeCapabilityBodyTargetSetRecord(W.CapabilityBodyTargetSetRecord row) => new(
        ObservationEnum<CuriousContraptions.Gpu.BodyTargetKind>(row.Kind),
        new CuriousContraptions.Gpu.GpuBodyId(row.Body),
        DecodeTargetMask(row.MaskLength, row.Mask));

    /// <summary>A class mask's words as the wire carries them; the scene declaration refuses a mask that does not fit its classes.</summary>
    private static TargetMask DecodeTargetMask(int length, Func<int, uint> word)
    {
        var words = new uint[length];
        for (var i = 0; i < length; i++) words[i] = word(i);
        return new(words);
    }

    private static Offset<W.CapabilityPlanarGuideDeclarationRecord> EncodeCapabilityPlanarGuideDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.PlanarGuideDeclaration value)
    {
        var targets = EncodeCapabilityBodyTargetSetRecord(b, value.Targets);
        var pose = EncodeCapabilityRigidLocalPoseRecord(b, value.Pose);
        var minimum = EncodeCapabilityMetreVectorRecord(b, value.Minimum);
        var maximum = EncodeCapabilityMetreVectorRecord(b, value.Maximum);
        W.CapabilityPlanarGuideDeclarationRecord.StartCapabilityPlanarGuideDeclarationRecord(b);
        W.CapabilityPlanarGuideDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityPlanarGuideDeclarationRecord.AddFrame(b, value.Frame.Value);
        W.CapabilityPlanarGuideDeclarationRecord.AddTargets(b, targets);
        W.CapabilityPlanarGuideDeclarationRecord.AddPose(b, pose);
        W.CapabilityPlanarGuideDeclarationRecord.AddMinimum(b, minimum);
        W.CapabilityPlanarGuideDeclarationRecord.AddMaximum(b, maximum);
        W.CapabilityPlanarGuideDeclarationRecord.AddSupportHeight(b, value.SupportHeight.Value);
        W.CapabilityPlanarGuideDeclarationRecord.AddSupportMargin(b, value.SupportMargin.Value);
        W.CapabilityPlanarGuideDeclarationRecord.AddMaximumAcceleration(b, value.MaximumAcceleration.Value);
        return W.CapabilityPlanarGuideDeclarationRecord.EndCapabilityPlanarGuideDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.PlanarGuideDeclaration DecodeCapabilityPlanarGuideDeclarationRecord(W.CapabilityPlanarGuideDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.GpuForceId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.Frame),
        DecodeCapabilityBodyTargetSetRecord(Required(row.Targets, "Targets")),
        DecodeCapabilityRigidLocalPoseRecord(Required(row.Pose, "Pose")),
        DecodeCapabilityMetreVectorRecord(Required(row.Minimum, "Minimum")),
        DecodeCapabilityMetreVectorRecord(Required(row.Maximum, "Maximum")),
        new CuriousContraptions.Gpu.Metres(row.SupportHeight),
        new CuriousContraptions.Gpu.Metres(row.SupportMargin),
        new CuriousContraptions.Gpu.Acceleration(row.MaximumAcceleration));

    private static Offset<W.CapabilityContactTriggerDeclarationRecord> EncodeCapabilityContactTriggerDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.ContactTriggerDeclaration value)
    {
        var targets = EncodeCapabilityBodyTargetSetRecord(b, value.Targets);
        W.CapabilityContactTriggerDeclarationRecord.StartCapabilityContactTriggerDeclarationRecord(b);
        W.CapabilityContactTriggerDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityContactTriggerDeclarationRecord.AddOwner(b, value.Owner.Value);
        W.CapabilityContactTriggerDeclarationRecord.AddTargets(b, targets);
        W.CapabilityContactTriggerDeclarationRecord.AddThreshold(b, value.Threshold.Value);
        return W.CapabilityContactTriggerDeclarationRecord.EndCapabilityContactTriggerDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.ContactTriggerDeclaration DecodeCapabilityContactTriggerDeclarationRecord(W.CapabilityContactTriggerDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.GpuContactTriggerId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.Owner),
        DecodeCapabilityBodyTargetSetRecord(Required(row.Targets, "Targets")),
        new CuriousContraptions.Gpu.ContactSpeed(row.Threshold));

    private static VectorOffset EncodeEnergyStores(FlatBufferBuilder builder, ReadOnlySpan<EnergyStoreDeclaration> stores)
    {
        W.CompiledSceneRecord.StartEnergyStoresVector(builder, stores.Length);
        for (var i = stores.Length - 1; i >= 0; i--)
        {
            var store = stores[i];
            W.EnergyStoreDeclarationRecord.CreateEnergyStoreDeclarationRecord(builder, store.Id.Value, store.Owner.Value,
                store.Capacity.Value, store.InitialEnergy.Value, store.MaximumChargePower.Value);
        }
        return builder.EndVector();
    }

    private static Offset<W.CapabilityContactWorkDeclarationRecord> EncodeCapabilityContactWorkDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.ContactWorkDeclaration value)
    {
        var targets = EncodeCapabilityBodyTargetSetRecord(b, value.Targets);
        W.CapabilityContactWorkDeclarationRecord.StartCapabilityContactWorkDeclarationRecord(b);
        W.CapabilityContactWorkDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityContactWorkDeclarationRecord.AddOwner(b, value.Owner.Value);
        W.CapabilityContactWorkDeclarationRecord.AddTargets(b, targets);
        W.CapabilityContactWorkDeclarationRecord.AddTargetSpeed(b, value.TargetSpeed.Value);
        W.CapabilityContactWorkDeclarationRecord.AddStore(b, value.Store?.Value);
        W.CapabilityContactWorkDeclarationRecord.AddThreshold(b, value.Threshold.Value);
        W.CapabilityContactWorkDeclarationRecord.AddCooldownPhysicalSteps(b, value.CooldownPhysicalSteps);
        return W.CapabilityContactWorkDeclarationRecord.EndCapabilityContactWorkDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.ContactWorkDeclaration DecodeCapabilityContactWorkDeclarationRecord(W.CapabilityContactWorkDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.GpuContactWorkId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.Owner),
        DecodeCapabilityBodyTargetSetRecord(Required(row.Targets, "Targets")),
        new CuriousContraptions.Gpu.ContactSpeed(row.TargetSpeed),
        row.Store is { } store ? new CuriousContraptions.Gpu.EnergyStoreId(store) : null,
        new CuriousContraptions.Gpu.ContactSpeed(row.Threshold),
        row.CooldownPhysicalSteps);

    private static Offset<W.CapabilityOrientationSensorDeclarationRecord> EncodeCapabilityOrientationSensorDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.OrientationSensorDeclaration value)
    {
        var initial = EncodeCapabilityCanonicalRotationRecord(b, value.Initial);
        W.CapabilityOrientationSensorDeclarationRecord.StartCapabilityOrientationSensorDeclarationRecord(b);
        W.CapabilityOrientationSensorDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityOrientationSensorDeclarationRecord.AddBody(b, value.Body.Value);
        W.CapabilityOrientationSensorDeclarationRecord.AddInitial(b, initial);
        W.CapabilityOrientationSensorDeclarationRecord.AddThreshold(b, value.Threshold.CosineHalfAngle);
        return W.CapabilityOrientationSensorDeclarationRecord.EndCapabilityOrientationSensorDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.OrientationSensorDeclaration DecodeCapabilityOrientationSensorDeclarationRecord(W.CapabilityOrientationSensorDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.GpuOrientationSensorId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.Body),
        DecodeCapabilityCanonicalRotationRecord(Required(row.Initial, "Initial")),
        new CuriousContraptions.Gpu.OrientationThreshold(row.Threshold));

    private static Offset<W.CapabilityElectricalSourceDeclarationRecord> EncodeCapabilityElectricalSourceDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.ElectricalSourceDeclaration value)
    {
        var shaft = value.Shaft is { } payment
            ? W.CapabilityElectricalShaftPaymentRecord.CreateCapabilityElectricalShaftPaymentRecord(b, payment.Coordinate.Value,
                payment.MaximumTorque, payment.CutInSpeed, payment.Efficiency)
            : default;
        W.CapabilityElectricalSourceDeclarationRecord.StartCapabilityElectricalSourceDeclarationRecord(b);
        W.CapabilityElectricalSourceDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityElectricalSourceDeclarationRecord.AddOwner(b, value.Owner.Value);
        W.CapabilityElectricalSourceDeclarationRecord.AddCapacity(b, value.Capacity.Value);
        W.CapabilityElectricalSourceDeclarationRecord.AddMaximumPower(b, value.MaximumPower.Value);
        W.CapabilityElectricalSourceDeclarationRecord.AddInitialFraction(b, value.InitialFraction);
        W.CapabilityElectricalSourceDeclarationRecord.AddEnabled(b, (uint)value.Enabled);
        W.CapabilityElectricalSourceDeclarationRecord.AddPayment(b, (uint)value.Payment);
        if (value.Shaft is not null) W.CapabilityElectricalSourceDeclarationRecord.AddShaft(b, shaft);
        return W.CapabilityElectricalSourceDeclarationRecord.EndCapabilityElectricalSourceDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.ElectricalSourceDeclaration DecodeCapabilityElectricalSourceDeclarationRecord(W.CapabilityElectricalSourceDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.ElectricalSourceId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.Owner),
        new CuriousContraptions.Gpu.Joules(row.Capacity),
        new CuriousContraptions.Gpu.Watts(row.MaximumPower),
        row.InitialFraction,
        ObservationEnum<CuriousContraptions.Gpu.ElectricalEnable>(row.Enabled),
        ObservationEnum<CuriousContraptions.Gpu.ElectricalSourcePayment>(row.Payment))
    {
        Shaft = row.Shaft is { } shaft
            ? new CuriousContraptions.Gpu.ElectricalShaftPayment(new CuriousContraptions.Gpu.RevoluteConstraintId(shaft.Coordinate),
                shaft.MaximumTorque, shaft.CutInSpeed, shaft.Efficiency)
            : null,
    };

    private static Offset<W.CapabilityElectricalStorageBindingRecord> EncodeCapabilityElectricalStorageBindingRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.ElectricalStorageBinding value)
    {
        W.CapabilityElectricalStorageBindingRecord.StartCapabilityElectricalStorageBindingRecord(b);
        W.CapabilityElectricalStorageBindingRecord.AddSource(b, value.Source.Value);
        W.CapabilityElectricalStorageBindingRecord.AddStorage(b, value.Storage.Value);
        W.CapabilityElectricalStorageBindingRecord.AddRoute(b, value.Route.Value);
        return W.CapabilityElectricalStorageBindingRecord.EndCapabilityElectricalStorageBindingRecord(b);
    }

    private static CuriousContraptions.Gpu.ElectricalStorageBinding DecodeCapabilityElectricalStorageBindingRecord(W.CapabilityElectricalStorageBindingRecord row) => new(
        new CuriousContraptions.Gpu.ElectricalSourceId(row.Source),
        new CuriousContraptions.Gpu.EnergyStoreId(row.Storage), new SupplyNodeId(row.Route));

    private static Offset<W.CapabilityStandingDrawBindingRecord> EncodeStandingDraw(FlatBufferBuilder b, StandingDrawBinding value) =>
        W.CapabilityStandingDrawBindingRecord.CreateCapabilityStandingDrawBindingRecord(b, value.Route.Value, value.Source.Value, value.Power.Value);

    private static StandingDrawBinding[] DecodeStandingDraws(W.CompiledSceneRecord row) =>
        Enumerable.Range(0, row.ElectricalStandingDrawsLength).Select(i =>
        {
            var draw = Required(row.ElectricalStandingDraws(i), "ElectricalStandingDraws");
            return new StandingDrawBinding(new CuriousContraptions.Gpu.ElectricalSourceId(draw.Source), new SupplyNodeId(draw.Route), new(draw.Power));
        }).ToArray();

    private static Offset<W.CapabilityPrismaticConstraintDeclarationRecord> EncodeCapabilityPrismaticConstraintDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.PrismaticConstraintDeclaration value)
    {
        var frame_a = EncodeCapabilityConstraintFrameRecord(b, value.FrameA);
        var frame_b = EncodeCapabilityConstraintFrameRecord(b, value.FrameB);
        W.CapabilityPrismaticConstraintDeclarationRecord.StartCapabilityPrismaticConstraintDeclarationRecord(b);
        W.CapabilityPrismaticConstraintDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityPrismaticConstraintDeclarationRecord.AddBodyA(b, value.BodyA.Value);
        W.CapabilityPrismaticConstraintDeclarationRecord.AddBodyB(b, value.BodyB.Value);
        W.CapabilityPrismaticConstraintDeclarationRecord.AddFrameA(b, frame_a);
        W.CapabilityPrismaticConstraintDeclarationRecord.AddFrameB(b, frame_b);
        W.CapabilityPrismaticConstraintDeclarationRecord.AddLower(b, value.Lower);
        W.CapabilityPrismaticConstraintDeclarationRecord.AddUpper(b, value.Upper);
        W.CapabilityPrismaticConstraintDeclarationRecord.AddStiffness(b, value.Stiffness);
        W.CapabilityPrismaticConstraintDeclarationRecord.AddDamping(b, value.Damping);
        W.CapabilityPrismaticConstraintDeclarationRecord.AddCollision(b, (uint)value.Collision);
        return W.CapabilityPrismaticConstraintDeclarationRecord.EndCapabilityPrismaticConstraintDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.PrismaticConstraintDeclaration DecodeCapabilityPrismaticConstraintDeclarationRecord(W.CapabilityPrismaticConstraintDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.PrismaticConstraintId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.BodyA),
        new CuriousContraptions.Gpu.GpuBodyId(row.BodyB),
        DecodeCapabilityConstraintFrameRecord(Required(row.FrameA, "FrameA")),
        DecodeCapabilityConstraintFrameRecord(Required(row.FrameB, "FrameB")),
        row.Lower,
        row.Upper,
        row.Stiffness,
        row.Damping,
        ObservationEnum<CuriousContraptions.Gpu.ConnectedCollision>(row.Collision));

    private static Offset<W.CapabilityRevoluteConstraintDeclarationRecord> EncodeCapabilityRevoluteConstraintDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.RevoluteConstraintDeclaration value)
    {
        var frame_a = EncodeCapabilityConstraintFrameRecord(b, value.FrameA);
        var frame_b = EncodeCapabilityConstraintFrameRecord(b, value.FrameB);
        W.CapabilityRevoluteConstraintDeclarationRecord.StartCapabilityRevoluteConstraintDeclarationRecord(b);
        W.CapabilityRevoluteConstraintDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityRevoluteConstraintDeclarationRecord.AddBodyA(b, value.BodyA.Value);
        W.CapabilityRevoluteConstraintDeclarationRecord.AddBodyB(b, value.BodyB.Value);
        W.CapabilityRevoluteConstraintDeclarationRecord.AddFrameA(b, frame_a);
        W.CapabilityRevoluteConstraintDeclarationRecord.AddFrameB(b, frame_b);
        W.CapabilityRevoluteConstraintDeclarationRecord.AddLower(b, value.Lower);
        W.CapabilityRevoluteConstraintDeclarationRecord.AddUpper(b, value.Upper);
        W.CapabilityRevoluteConstraintDeclarationRecord.AddStiffness(b, value.Stiffness);
        W.CapabilityRevoluteConstraintDeclarationRecord.AddDamping(b, value.Damping);
        W.CapabilityRevoluteConstraintDeclarationRecord.AddCollision(b, (uint)value.Collision);
        W.CapabilityRevoluteConstraintDeclarationRecord.AddFrictionTorque(b, value.FrictionTorque);
        W.CapabilityRevoluteConstraintDeclarationRecord.AddTravel(b, (uint)value.Travel);
        return W.CapabilityRevoluteConstraintDeclarationRecord.EndCapabilityRevoluteConstraintDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.RevoluteConstraintDeclaration DecodeCapabilityRevoluteConstraintDeclarationRecord(W.CapabilityRevoluteConstraintDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.RevoluteConstraintId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.BodyA),
        new CuriousContraptions.Gpu.GpuBodyId(row.BodyB),
        DecodeCapabilityConstraintFrameRecord(Required(row.FrameA, "FrameA")),
        DecodeCapabilityConstraintFrameRecord(Required(row.FrameB, "FrameB")),
        row.Lower,
        row.Upper,
        ObservationEnum<CuriousContraptions.Abstractions.Mechanical.RevoluteTravel>(row.Travel),
        row.Stiffness,
        row.Damping,
        row.FrictionTorque,
        ObservationEnum<CuriousContraptions.Gpu.ConnectedCollision>(row.Collision));

    private static Offset<W.CapabilityConstraintFrameRecord> EncodeCapabilityConstraintFrameRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.ConstraintFrame value)
    {
        var position = EncodeCapabilityVector3Record(b, value.Position);
        var rotation = EncodeCapabilityQuaternionRecord(b, value.Rotation);
        W.CapabilityConstraintFrameRecord.StartCapabilityConstraintFrameRecord(b);
        W.CapabilityConstraintFrameRecord.AddPosition(b, position);
        W.CapabilityConstraintFrameRecord.AddRotation(b, rotation);
        return W.CapabilityConstraintFrameRecord.EndCapabilityConstraintFrameRecord(b);
    }

    private static CuriousContraptions.Gpu.ConstraintFrame DecodeCapabilityConstraintFrameRecord(W.CapabilityConstraintFrameRecord row) => new(
        DecodeCapabilityVector3Record(Required(row.Position, "Position")),
        DecodeCapabilityQuaternionRecord(Required(row.Rotation, "Rotation")));

    private static Offset<W.CapabilityVector3Record> EncodeCapabilityVector3Record(FlatBufferBuilder b, System.Numerics.Vector3 value)
    {
        W.CapabilityVector3Record.StartCapabilityVector3Record(b);
        W.CapabilityVector3Record.AddX(b, value.X);
        W.CapabilityVector3Record.AddY(b, value.Y);
        W.CapabilityVector3Record.AddZ(b, value.Z);
        return W.CapabilityVector3Record.EndCapabilityVector3Record(b);
    }

    private static System.Numerics.Vector3 DecodeCapabilityVector3Record(W.CapabilityVector3Record row) => new(
        row.X,
        row.Y,
        row.Z);

    private static Offset<W.CapabilityQuaternionRecord> EncodeCapabilityQuaternionRecord(FlatBufferBuilder b, System.Numerics.Quaternion value)
    {
        W.CapabilityQuaternionRecord.StartCapabilityQuaternionRecord(b);
        W.CapabilityQuaternionRecord.AddX(b, value.X);
        W.CapabilityQuaternionRecord.AddY(b, value.Y);
        W.CapabilityQuaternionRecord.AddZ(b, value.Z);
        W.CapabilityQuaternionRecord.AddW(b, value.W);
        return W.CapabilityQuaternionRecord.EndCapabilityQuaternionRecord(b);
    }

    private static System.Numerics.Quaternion DecodeCapabilityQuaternionRecord(W.CapabilityQuaternionRecord row) => new(
        row.X,
        row.Y,
        row.Z,
        row.W);

    private static Offset<W.CapabilitySupplyNodeDeclarationRecord> EncodeCapabilitySupplyNodeDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.SupplyNodeDeclaration value)
    {
        var consumers = W.CapabilitySupplyNodeDeclarationRecord.CreateConsumersVector(b,
            (value.Consumers.IsDefault ? [] : value.Consumers).Select(item => EncodeCapabilitySupplyConsumerRecord(b, item)).ToArray());
        var storages = W.CapabilitySupplyNodeDeclarationRecord.CreateStoragesVector(b,
            (value.Storages.IsDefault ? [] : value.Storages).Select(id => id.Value).ToArray());
        var continuous = W.CapabilitySupplyNodeDeclarationRecord.CreateContinuousWorkVector(b,
            (value.ContinuousWork.IsDefault ? [] : value.ContinuousWork).Select(id => id.Value).ToArray());
        W.CapabilitySupplyNodeDeclarationRecord.StartCapabilitySupplyNodeDeclarationRecord(b);
        W.CapabilitySupplyNodeDeclarationRecord.AddContinuousWork(b, continuous);
        W.CapabilitySupplyNodeDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilitySupplyNodeDeclarationRecord.AddStorages(b, storages);
        W.CapabilitySupplyNodeDeclarationRecord.AddOwner(b, value.Owner.Value);
        W.CapabilitySupplyNodeDeclarationRecord.AddKind(b, (uint)value.Kind);
        W.CapabilitySupplyNodeDeclarationRecord.AddSource(b, value.Source.Value);
        W.CapabilitySupplyNodeDeclarationRecord.AddConsumers(b, consumers);
        W.CapabilitySupplyNodeDeclarationRecord.AddStore(b, value.Store.Value);
        W.CapabilitySupplyNodeDeclarationRecord.AddStandingDraw(b, value.StandingDraw.Value);
        W.CapabilitySupplyNodeDeclarationRecord.AddInputCount(b, (uint)value.InputCount);
        if (value.Operation is { } operation) W.CapabilitySupplyNodeDeclarationRecord.AddOperation(b, (uint)operation);
        return W.CapabilitySupplyNodeDeclarationRecord.EndCapabilitySupplyNodeDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.SupplyNodeDeclaration DecodeCapabilitySupplyNodeDeclarationRecord(W.CapabilitySupplyNodeDeclarationRecord row) => new(
        new SupplyNodeId(row.Id), new CuriousContraptions.Gpu.GpuBodyId(row.Owner),
        ObservationEnum<CuriousContraptions.Gpu.SupplyNodeKind>(row.Kind),
        new CuriousContraptions.Gpu.ElectricalSourceId(row.Source),
        Enumerable.Range(0, row.ConsumersLength).Select(i => DecodeCapabilitySupplyConsumerRecord(Required(row.Consumers(i), "Consumers"))).ToImmutableArray(),
        row.Operation is { } operation ? ObservationEnum<CuriousContraptions.Abstractions.Electrical.LogicGateOperation>(operation) : null,
        Enumerable.Range(0, row.StoragesLength).Select(i => new EnergyStoreId(row.Storages(i))).ToImmutableArray(),
        Enumerable.Range(0, row.ContinuousWorkLength).Select(i => new AirflowSourceId(row.ContinuousWork(i))).ToImmutableArray(),
        new EnergyStoreId(row.Store), new Watts(row.StandingDraw), DecodedCount(row.InputCount));

    /// <summary>A decoded count or position; one past the C# range decodes as −1, which supply admission refuses.</summary>
    private static int DecodedCount(uint value) => value > int.MaxValue ? -1 : (int)value;

    private static Offset<W.CapabilitySupplyConsumerRecord> EncodeCapabilitySupplyConsumerRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.SupplyConsumer value)
    {
        W.CapabilitySupplyConsumerRecord.StartCapabilitySupplyConsumerRecord(b);
        W.CapabilitySupplyConsumerRecord.AddKind(b, (uint)value.Kind);
        W.CapabilitySupplyConsumerRecord.AddJoint(b, CuriousContraptions.Gpu.SupplyConsumerRoutes.TryGet(value.Kind, out var route)
            ? route.Target(value) : throw new ArgumentException("Undefined supply consumer kind."));
        return W.CapabilitySupplyConsumerRecord.EndCapabilitySupplyConsumerRecord(b);
    }

    private static CuriousContraptions.Gpu.SupplyConsumer DecodeCapabilitySupplyConsumerRecord(W.CapabilitySupplyConsumerRecord row) =>
        SupplyConsumerOf(row.Kind, row.Joint);

    /// <summary>The wire's kind selects the identity type its target is decoded as in compiled supply graphs; an undefined kind is refused.</summary>
    private static CuriousContraptions.Gpu.SupplyConsumer SupplyConsumerOf(uint kind, ulong joint) =>
        CuriousContraptions.Gpu.SupplyConsumerRoutes.TryGet(ObservationEnum<CuriousContraptions.Gpu.SupplyConsumerKind>(kind), out var route)
            ? route.Of(joint) : throw new ArgumentException("Undefined supply consumer kind.");

    /// <summary>Actuator drive wires and presentation tracks accept only prismatic or revolute drives, never transmission targets.</summary>
    private static CuriousContraptions.Gpu.SupplyConsumer ActuatorConsumerOf(uint kind, ulong joint) =>
        CuriousContraptions.Gpu.SupplyConsumerRoutes.TryGet(ObservationEnum<CuriousContraptions.Gpu.SupplyConsumerKind>(kind), out var route) &&
        route.ActuatorDrive ? route.Of(joint) : throw new ArgumentException("Undefined actuator drive kind.");

    private static Offset<W.CapabilitySupplyEdgeRecord> EncodeCapabilitySupplyEdgeRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.SupplyEdge value)
    {
        W.CapabilitySupplyEdgeRecord.StartCapabilitySupplyEdgeRecord(b);
        W.CapabilitySupplyEdgeRecord.AddSource(b, value.Source.Value);
        W.CapabilitySupplyEdgeRecord.AddTarget(b, value.Target.Value);
        W.CapabilitySupplyEdgeRecord.AddInput(b, (uint)value.Input);
        W.CapabilitySupplyEdgeRecord.AddInputOrdinal(b, (uint)value.InputOrdinal);
        return W.CapabilitySupplyEdgeRecord.EndCapabilitySupplyEdgeRecord(b);
    }

    private static CuriousContraptions.Gpu.SupplyEdge DecodeCapabilitySupplyEdgeRecord(W.CapabilitySupplyEdgeRecord row) => new(
        new SupplyNodeId(row.Source), new SupplyNodeId(row.Target),
        ObservationEnum<CuriousContraptions.Abstractions.Electrical.SupplyTerminal>(row.Input), DecodedCount(row.InputOrdinal));

    private static Offset<W.CapabilityContactLoadSensorDeclarationRecord> EncodeCapabilityContactLoadSensorDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.ContactLoadSensorDeclaration value)
    {
        var local_normal = EncodeCapabilityVector3Record(b, value.LocalNormal);
        var supporting_colliders = W.CapabilityContactLoadSensorDeclarationRecord.CreateSupportingCollidersVector(b, (value.SupportingColliders.IsDefault ? [] : value.SupportingColliders).Select(item => item.Value).ToArray());
        W.CapabilityContactLoadSensorDeclarationRecord.StartCapabilityContactLoadSensorDeclarationRecord(b);
        W.CapabilityContactLoadSensorDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityContactLoadSensorDeclarationRecord.AddFrame(b, value.Frame.Value);
        W.CapabilityContactLoadSensorDeclarationRecord.AddRegion(b, value.Region.Value);
        W.CapabilityContactLoadSensorDeclarationRecord.AddMinimumX(b, value.MinimumX);
        W.CapabilityContactLoadSensorDeclarationRecord.AddMaximumX(b, value.MaximumX);
        W.CapabilityContactLoadSensorDeclarationRecord.AddMinimumZ(b, value.MinimumZ);
        W.CapabilityContactLoadSensorDeclarationRecord.AddMaximumZ(b, value.MaximumZ);
        W.CapabilityContactLoadSensorDeclarationRecord.AddLocalNormal(b, local_normal);
        W.CapabilityContactLoadSensorDeclarationRecord.AddMinimumAlignment(b, value.MinimumAlignment);
        W.CapabilityContactLoadSensorDeclarationRecord.AddMaximumGap(b, value.MaximumGap);
        W.CapabilityContactLoadSensorDeclarationRecord.AddMinimumMass(b, value.MinimumMass);
        W.CapabilityContactLoadSensorDeclarationRecord.AddSupportingColliders(b, supporting_colliders);
        return W.CapabilityContactLoadSensorDeclarationRecord.EndCapabilityContactLoadSensorDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.ContactLoadSensorDeclaration DecodeCapabilityContactLoadSensorDeclarationRecord(W.CapabilityContactLoadSensorDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.GpuContactLoadSensorId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.Frame),
        new CuriousContraptions.Gpu.GpuColliderId(row.Region),
        row.MinimumX,
        row.MaximumX,
        row.MinimumZ,
        row.MaximumZ,
        DecodeCapabilityVector3Record(Required(row.LocalNormal, "LocalNormal")),
        row.MinimumAlignment,
        row.MaximumGap,
        row.MinimumMass,
        Enumerable.Range(0, row.SupportingCollidersLength).Select(i => new CuriousContraptions.Gpu.GpuColliderId(row.SupportingColliders(i))).ToImmutableArray());

    private static Offset<W.CapabilityPrismaticDriveDeclarationRecord> EncodeCapabilityPrismaticDriveDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.PrismaticDriveDeclaration value)
    {
        W.CapabilityPrismaticDriveDeclarationRecord.StartCapabilityPrismaticDriveDeclarationRecord(b);
        W.CapabilityPrismaticDriveDeclarationRecord.AddJoint(b, value.Joint.Value);
        W.CapabilityPrismaticDriveDeclarationRecord.AddTarget(b, value.Target);
        W.CapabilityPrismaticDriveDeclarationRecord.AddMaxSpeed(b, value.MaxSpeed);
        W.CapabilityPrismaticDriveDeclarationRecord.AddStoppingAcceleration(b, value.StoppingAcceleration);
        W.CapabilityPrismaticDriveDeclarationRecord.AddMaxEffort(b, value.MaxEffort);
        W.CapabilityPrismaticDriveDeclarationRecord.AddMaxPower(b, value.MaxPower);
        W.CapabilityPrismaticDriveDeclarationRecord.AddSelection(b, (byte)value.Selection);
        W.CapabilityPrismaticDriveDeclarationRecord.AddInactive(b, (byte)value.Inactive);
        W.CapabilityPrismaticDriveDeclarationRecord.AddPositive(b, value.Positive.Value);
        W.CapabilityPrismaticDriveDeclarationRecord.AddNegative(b, value.Negative.Value);
        return W.CapabilityPrismaticDriveDeclarationRecord.EndCapabilityPrismaticDriveDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.PrismaticDriveDeclaration DecodeCapabilityPrismaticDriveDeclarationRecord(W.CapabilityPrismaticDriveDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.PrismaticConstraintId(row.Joint),
        row.Target,
        row.MaxSpeed,
        row.StoppingAcceleration,
        row.MaxEffort,
        row.MaxPower,
        ObservationEnum<CuriousContraptions.Abstractions.Mechanical.PrismaticTargetSelection>(row.Selection),
        ObservationEnum<CuriousContraptions.Abstractions.Mechanical.PrismaticInactiveResponse>(row.Inactive),
        new(row.Positive), new(row.Negative));

    private static Offset<W.CapabilityRevoluteDriveDeclarationRecord> EncodeCapabilityRevoluteDriveDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.RevoluteDriveDeclaration value)
    {
        W.CapabilityRevoluteDriveDeclarationRecord.StartCapabilityRevoluteDriveDeclarationRecord(b);
        W.CapabilityRevoluteDriveDeclarationRecord.AddJoint(b, value.Joint.Value);
        W.CapabilityRevoluteDriveDeclarationRecord.AddTargetSpeed(b, value.TargetSpeed);
        W.CapabilityRevoluteDriveDeclarationRecord.AddMaxTorque(b, value.MaxTorque);
        W.CapabilityRevoluteDriveDeclarationRecord.AddMaxSpeed(b, value.MaxSpeed);
        return W.CapabilityRevoluteDriveDeclarationRecord.EndCapabilityRevoluteDriveDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.RevoluteDriveDeclaration DecodeCapabilityRevoluteDriveDeclarationRecord(W.CapabilityRevoluteDriveDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.RevoluteConstraintId(row.Joint),
        row.TargetSpeed,
        row.MaxTorque,
        row.MaxSpeed);

    private static Offset<W.CapabilityActivationNodeDeclarationRecord> EncodeCapabilityActivationNodeDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.ActivationNodeDeclaration value)
    {
        var threshold = value.Threshold is { } declared ? EncodeThresholdDeclarationRecord(b, declared) : default;
        W.CapabilityActivationNodeDeclarationRecord.StartCapabilityActivationNodeDeclarationRecord(b);
        W.CapabilityActivationNodeDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityActivationNodeDeclarationRecord.AddOwner(b, value.Owner.Value);
        W.CapabilityActivationNodeDeclarationRecord.AddKind(b, (uint)value.Kind);
        W.CapabilityActivationNodeDeclarationRecord.AddTrigger(b, value.Trigger.Value);
        W.CapabilityActivationNodeDeclarationRecord.AddDurationTicks(b, value.DurationTicks);
        W.CapabilityActivationNodeDeclarationRecord.AddSensor(b, value.Sensor.Value);
        W.CapabilityActivationNodeDeclarationRecord.AddPassage(b, value.Passage.Value);
        W.CapabilityActivationNodeDeclarationRecord.AddTargetCount(b, value.TargetCount);
        W.CapabilityActivationNodeDeclarationRecord.AddIntervalTicks(b, value.IntervalTicks);
        W.CapabilityActivationNodeDeclarationRecord.AddSupply(b, value.Supply.Value);
        W.CapabilityActivationNodeDeclarationRecord.AddCompletion(b, (uint)value.Completion);
        W.CapabilityActivationNodeDeclarationRecord.AddBoundary(b, (uint)value.Boundary);
        W.CapabilityActivationNodeDeclarationRecord.AddElapsedSignal(b, (uint)value.ElapsedSignal);
        W.CapabilityActivationNodeDeclarationRecord.AddRequestTarget(b,
            W.PhysicalRequestTargetRecord.CreatePhysicalRequestTargetRecord(b, (uint)value.RequestTarget.Kind,
                value.RequestTarget.Retention.Value, value.RequestTarget.Actuator.Value, value.RequestTarget.GasStore.Value));
        if (value.RequestOperation is { } request) W.CapabilityActivationNodeDeclarationRecord.AddRequestOperation(b, (byte)request);
        W.CapabilityActivationNodeDeclarationRecord.AddIntegrity(b, value.Integrity.Value);
        if (value.Threshold.HasValue) W.CapabilityActivationNodeDeclarationRecord.AddThreshold(b, threshold);
        if (value.Edge is { } polarity) W.CapabilityActivationNodeDeclarationRecord.AddEdge(b, (byte)polarity);
        if (value.Operation is { } operation) W.CapabilityActivationNodeDeclarationRecord.AddOperation(b, (byte)operation);
        W.CapabilityActivationNodeDeclarationRecord.AddInputCount(b, checked((uint)value.InputCount));
        return W.CapabilityActivationNodeDeclarationRecord.EndCapabilityActivationNodeDeclarationRecord(b);
    }

    private static Offset<W.ThresholdDeclarationRecord> EncodeThresholdDeclarationRecord(FlatBufferBuilder b, ThresholdDeclaration value) =>
        W.ThresholdDeclarationRecord.CreateThresholdDeclarationRecord(b, (uint)value.Observation.Kind, value.Observation.Target, (byte)value.Sense,
            value.On, value.Off, value.Rearm, value.AssertHoldTicks, value.ReleaseHoldTicks, (byte?)value.Crossing);

    private static ThresholdDeclaration DecodeThresholdDeclarationRecord(W.ThresholdDeclarationRecord row) => new(
        ScalarObservation.Decoded(ObservationEnum<ScalarObservationKind>(row.Observation), row.Target),
        ObservationEnum<CuriousContraptions.Abstractions.Signal.ThresholdSense>(row.Sense), row.On, row.Off, row.Rearm,
        row.AssertHoldTicks, row.ReleaseHoldTicks,
        row.Crossing is { } crossing ? ObservationEnum<CuriousContraptions.Abstractions.Signal.EdgePolarity>(crossing) : null);

    private static CuriousContraptions.Gpu.ActivationNodeDeclaration DecodeCapabilityActivationNodeDeclarationRecord(W.CapabilityActivationNodeDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.ActivationNodeId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.Owner),
        ObservationEnum<CuriousContraptions.Gpu.ActivationNodeKind>(row.Kind),
        new CuriousContraptions.Gpu.GpuContactTriggerId(row.Trigger),
        row.DurationTicks,
        new CuriousContraptions.Gpu.GpuOrientationSensorId(row.Sensor),
        new CuriousContraptions.Gpu.GpuPassageSensorId(row.Passage),
        row.TargetCount,
        row.IntervalTicks,
        new SupplyNodeId(row.Supply),
        ObservationEnum<CuriousContraptions.Abstractions.Signal.TimerCompletionPolicy>(row.Completion),
        ObservationEnum<CuriousContraptions.Abstractions.Signal.TimerBoundary>(row.Boundary),
        ObservationEnum<CuriousContraptions.Abstractions.Signal.TimerElapsedSignal>(row.ElapsedSignal),
        DecodePhysicalRequestTarget(Required(row.RequestTarget, "RequestTarget")), row.RequestOperation is { } request ? ObservationEnum<PhysicalRequestOperation>(request) : null,
        new CuriousContraptions.Gpu.IntegrityObservationId(row.Integrity),
        row.Threshold is { } threshold ? DecodeThresholdDeclarationRecord(threshold) : null,
        row.Edge is { } polarity ? ObservationEnum<CuriousContraptions.Abstractions.Signal.EdgePolarity>(polarity) : null,
        row.Operation is { } operation ? ObservationEnum<CuriousContraptions.Abstractions.Electrical.LogicGateOperation>(operation) : null,
        DecodedCount(row.InputCount));

    private static PhysicalRequestTarget DecodePhysicalRequestTarget(W.PhysicalRequestTargetRecord value) =>
        new(ObservationEnum<PhysicalRequestTargetKind>(value.Kind), new(value.Retention), new(value.Actuator), new(value.GasStore));

    private static Offset<W.CapabilityActivationEdgeRecord> EncodeCapabilityActivationEdgeRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.ActivationEdge value)
    {
        W.CapabilityActivationEdgeRecord.StartCapabilityActivationEdgeRecord(b);
        W.CapabilityActivationEdgeRecord.AddSource(b, value.Source.Value);
        W.CapabilityActivationEdgeRecord.AddTarget(b, value.Target.Value);
        W.CapabilityActivationEdgeRecord.AddInput(b, (uint)value.Input);
        W.CapabilityActivationEdgeRecord.AddInputOrdinal(b, checked((uint)value.InputOrdinal));
        return W.CapabilityActivationEdgeRecord.EndCapabilityActivationEdgeRecord(b);
    }

    private static CuriousContraptions.Gpu.ActivationEdge DecodeCapabilityActivationEdgeRecord(W.CapabilityActivationEdgeRecord row) => new(
        new CuriousContraptions.Gpu.ActivationNodeId(row.Source),
        new CuriousContraptions.Gpu.ActivationNodeId(row.Target),
        ObservationEnum<CuriousContraptions.Abstractions.PortRole>(row.Input), DecodedCount(row.InputOrdinal));

    private static Offset<W.CapabilityPassageSensorDeclarationRecord> EncodeCapabilityPassageSensorDeclarationRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.PassageSensorDeclaration value)
    {
        var pose = EncodeCapabilityRigidLocalPoseRecord(b, value.Pose);
        W.CapabilityPassageSensorDeclarationRecord.StartCapabilityPassageSensorDeclarationRecord(b);
        W.CapabilityPassageSensorDeclarationRecord.AddId(b, value.Id.Value);
        W.CapabilityPassageSensorDeclarationRecord.AddFrame(b, value.Frame.Value);
        W.CapabilityPassageSensorDeclarationRecord.AddRadius(b, value.Radius.Value);
        W.CapabilityPassageSensorDeclarationRecord.AddRearmClearance(b, value.RearmClearance.Value);
        W.CapabilityPassageSensorDeclarationRecord.AddMinimumCrossingSpeed(b, value.MinimumCrossingSpeed.Value);
        W.CapabilityPassageSensorDeclarationRecord.AddPose(b, pose);
        return W.CapabilityPassageSensorDeclarationRecord.EndCapabilityPassageSensorDeclarationRecord(b);
    }

    private static CuriousContraptions.Gpu.PassageSensorDeclaration DecodeCapabilityPassageSensorDeclarationRecord(W.CapabilityPassageSensorDeclarationRecord row) => new(
        new CuriousContraptions.Gpu.GpuPassageSensorId(row.Id),
        new CuriousContraptions.Gpu.GpuBodyId(row.Frame),
        DecodeCapabilityRigidLocalPoseRecord(Required(row.Pose, "Pose")),
        new CuriousContraptions.Gpu.Metres(row.Radius),
        new CuriousContraptions.Gpu.Metres(row.RearmClearance),
        new CuriousContraptions.Gpu.LinearSpeed(row.MinimumCrossingSpeed));

    private static Offset<W.CapabilityPresentationBindingRecord> EncodeCapabilityPresentationBindingRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.CompiledPresentationBinding value)
    {
        W.CapabilityPresentationBindingRecord.StartCapabilityPresentationBindingRecord(b);
        if (value.FiniteWorkValues is { } work)
            W.CapabilityPresentationBindingRecord.AddFiniteWorkValues(b,
                W.FiniteWorkStateValuesRecord.CreateFiniteWorkStateValuesRecord(b, work.Empty, work.Loading,
                    work.SeatedUncharged, work.SeatedCharged, work.Departing, work.Unavailable));
        if (value.ImpulseVisibility is { } visibility) W.CapabilityPresentationBindingRecord.AddImpulseVisibility(b, (uint)visibility);
        if (value.ImpulseTiming is { } timing) W.CapabilityPresentationBindingRecord.AddImpulseTiming(b, (uint)timing);
        if (value.ImpulsePeak is { } peak) W.CapabilityPresentationBindingRecord.AddImpulsePeak(b, peak.Value);
        if (value.PrismaticValues is { } phases)
            W.CapabilityPresentationBindingRecord.AddPrismaticValues(b,
                W.PrismaticPhaseValuesRecord.CreatePrismaticPhaseValuesRecord(b, phases.Holding, phases.Positive,
                    phases.Negative, phases.Blocked, phases.Conflict, phases.Unpowered));
        if (value.FourStateValues is { } four)
            W.CapabilityPresentationBindingRecord.AddFourStateValues(b,
                W.FourStateValuesRecord.CreateFourStateValuesRecord(b, four.State0, four.State1, four.State2, four.State3));
        if (value.StateValues is { } states)
            W.CapabilityPresentationBindingRecord.AddStateValues(b,
                W.ActuatorStateValuesRecord.CreateActuatorStateValuesRecord(b, states.State0, states.State1, states.State2));
        W.CapabilityPresentationBindingRecord.AddProperty(b, (uint)value.Property);
        W.CapabilityPresentationBindingRecord.AddDriver(b, (uint)value.Driver);
        W.CapabilityPresentationBindingRecord.AddMapping(b, (uint)value.Mapping);
        W.CapabilityPresentationBindingRecord.AddFrom(b, value.From);
        W.CapabilityPresentationBindingRecord.AddTo(b, value.To);
        W.CapabilityPresentationBindingRecord.AddCurve(b, (uint)value.Curve);
        W.CapabilityPresentationBindingRecord.AddDuration(b, value.Duration);
        W.CapabilityPresentationBindingRecord.AddOverlap(b, (uint)value.Overlap);
        W.CapabilityPresentationBindingRecord.AddThreshold(b, value.Threshold);
        W.CapabilityPresentationBindingRecord.AddResponse(b, value.Response);
        if (value.Socket is { } socket)
        {
            W.CapabilityPresentationBindingRecord.AddSocket(b, (uint)socket.Terminal);
            W.CapabilityPresentationBindingRecord.AddSocketInput(b, (uint)socket.Input);
        }
        W.CapabilityPresentationBindingRecord.AddEvent(b, (uint)value.Event);
        W.CapabilityPresentationBindingRecord.AddEventMagnitude(b, (uint)value.EventMagnitude);
        return W.CapabilityPresentationBindingRecord.EndCapabilityPresentationBindingRecord(b);
    }

    /// <summary>A binding's socket read: its terminal and input position, or none; an input position without a socket is refused.</summary>
    private static CuriousContraptions.Gpu.CompiledSupplySocket? DecodeSocket(W.CapabilityPresentationBindingRecord row) =>
        row.Socket is { } socket
            ? new(ObservationEnum<CuriousContraptions.Abstractions.Electrical.SupplyTerminal>(socket), DecodedCount(row.SocketInput))
            : row.SocketInput == 0 ? null : throw new ArgumentException("A socket input position requires its socket.");

    private static CuriousContraptions.Gpu.CompiledPresentationBinding DecodeCapabilityPresentationBindingRecord(W.CapabilityPresentationBindingRecord row) => new(
        ObservationEnum<CuriousContraptions.Abstractions.PresentationProperty>(row.Property),
        ObservationEnum<CuriousContraptions.Abstractions.PresentationDriver>(row.Driver),
        ObservationEnum<CuriousContraptions.Abstractions.PresentationValueMapping>(row.Mapping),
        row.From,
        row.To,
        ObservationEnum<CuriousContraptions.Abstractions.PresentationCurve>(row.Curve),
        row.Duration,
        ObservationEnum<CuriousContraptions.Abstractions.PresentationOverlap>(row.Overlap),
        row.Threshold,
        row.Response,
        DecodeSocket(row),
        ObservationEnum<CuriousContraptions.Abstractions.SimulationEventKind>(row.Event),
        ObservationEnum<CuriousContraptions.Abstractions.PresentationEventMagnitude>(row.EventMagnitude),
        row.StateValues is { } states ? new CuriousContraptions.Abstractions.PresentationStateValues(states.Unpowered, states.Powered, states.Blocked) : null,
        row.FourStateValues is { } four ? new CuriousContraptions.Abstractions.PresentationFourStateValues(four.State0, four.State1, four.State2, four.State3) : null,
        row.PrismaticValues is { } phases ? new CuriousContraptions.Abstractions.PrismaticPhaseValues(phases.Holding,
            phases.Positive, phases.Negative, phases.Blocked, phases.Conflict, phases.Unpowered) : null,
        row.FiniteWorkValues is { } work ? new CuriousContraptions.Abstractions.PresentationFiniteWorkValues(work.Empty,
            work.Loading, work.SeatedUncharged, work.SeatedCharged, work.Departing, work.Unavailable) : null,
        row.ImpulsePeak is { } peak ? new CuriousContraptions.Presentation.AnimationPeakPhase(peak) : null,
        row.ImpulseVisibility is { } visibility ? ObservationEnum<CuriousContraptions.Presentation.AnimationImpulseVisibility>(visibility) : null,
        row.ImpulseTiming is { } timing ? ObservationEnum<CuriousContraptions.Presentation.AnimationImpulseTiming>(timing) : null);

    private static Offset<W.CapabilityWorkshopCadenceSettingsRecord> EncodeCapabilityWorkshopCadenceSettingsRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.WorkshopCadenceSettings value)
    {
        var presentation_rate = EncodeCapabilityPulseRateRecord(b, value.PresentationRate);
        W.CapabilityWorkshopCadenceSettingsRecord.StartCapabilityWorkshopCadenceSettingsRecord(b);
        W.CapabilityWorkshopCadenceSettingsRecord.AddSimulation(b, (uint)value.Simulation);
        W.CapabilityWorkshopCadenceSettingsRecord.AddPhysical(b, (uint)value.Physical);
        W.CapabilityWorkshopCadenceSettingsRecord.AddAnimation(b, (uint)value.Animation);
        W.CapabilityWorkshopCadenceSettingsRecord.AddPresentation(b, (uint)value.Presentation);
        W.CapabilityWorkshopCadenceSettingsRecord.AddPresentationRate(b, presentation_rate);
        W.CapabilityWorkshopCadenceSettingsRecord.AddRunLength(b, value.RunLength.Seconds);
        return W.CapabilityWorkshopCadenceSettingsRecord.EndCapabilityWorkshopCadenceSettingsRecord(b);
    }

    private static CuriousContraptions.Gpu.WorkshopCadenceSettings DecodeCapabilityWorkshopCadenceSettingsRecord(W.CapabilityWorkshopCadenceSettingsRecord row) => new(
        ObservationEnum<CuriousContraptions.Gpu.SimulationCadence>(row.Simulation),
        ObservationEnum<CuriousContraptions.Gpu.PhysicalStepProfile>(row.Physical),
        ObservationEnum<CuriousContraptions.Gpu.AnimationCadence>(row.Animation),
        ObservationEnum<CuriousContraptions.Gpu.PresentationCadence>(row.Presentation),
        DecodeCapabilityPulseRateRecord(Required(row.PresentationRate, "PresentationRate")),
        new(row.RunLength));

    private static Offset<W.CapabilityPulseRateRecord> EncodeCapabilityPulseRateRecord(FlatBufferBuilder b, CuriousContraptions.Gpu.PulseRate value)
    {
        W.CapabilityPulseRateRecord.StartCapabilityPulseRateRecord(b);
        W.CapabilityPulseRateRecord.AddNumerator(b, value.Numerator);
        W.CapabilityPulseRateRecord.AddDenominator(b, value.Denominator);
        return W.CapabilityPulseRateRecord.EndCapabilityPulseRateRecord(b);
    }

    private static CuriousContraptions.Gpu.PulseRate DecodeCapabilityPulseRateRecord(W.CapabilityPulseRateRecord row) => new(
        row.Numerator,
        row.Denominator);

    internal static bool MatchesScene(ICompiledScene expected, ICompiledScene supplied)
    {
        return expected.Identity == supplied.Identity && Canonical(expected).AsSpan().SequenceEqual(Canonical(supplied));

        static byte[] Canonical(ICompiledScene scene)
        {
            var builder = new FlatBufferBuilder(1024);
            builder.Finish(EncodeCompiledScene(builder, scene).Value);
            return builder.SizedByteArray();
        }
    }

    internal static Offset<W.CompiledSceneRecord> EncodeCompiledScene(FlatBufferBuilder b, ICompiledScene scene)
    {
        scene.Validate();
        var settings = EncodeCapabilityWorkshopCadenceSettingsRecord(b, scene.Settings);
        var bodies = W.CompiledSceneRecord.CreateBodiesVector(b, scene.Physics.Bodies.ToArray().Select(value => EncodeCapabilityRigidBodyDeclarationRecord(b, value)).ToArray());
        var colliders = W.CompiledSceneRecord.CreateCollidersVector(b, scene.Physics.Colliders.ToArray().Select(value => EncodeCapabilityColliderDeclarationRecord(b, value)).ToArray());
        var materials = W.CompiledSceneRecord.CreateMaterialsVector(b, scene.Physics.Materials.ToArray().Select(value => EncodeCapabilityContactMaterialDeclarationRecord(b, value)).ToArray());
        var sensors = W.CompiledSceneRecord.CreateSensorsVector(b, scene.Physics.Sensors.ToArray().Select(value => EncodeCapabilityResidenceSensorDeclarationRecord(b, value)).ToArray());
        var guides = W.CompiledSceneRecord.CreateGuidesVector(b, scene.Physics.Guides.ToArray().Select(value => EncodeCapabilityPlanarGuideDeclarationRecord(b, value)).ToArray());
        var triggers = W.CompiledSceneRecord.CreateTriggersVector(b, scene.Physics.Triggers.ToArray().Select(value => EncodeCapabilityContactTriggerDeclarationRecord(b, value)).ToArray());
        var energyStores = EncodeEnergyStores(b, scene.Physics.EnergyStores);
        var chamberRegions = EncodeChamberDeclarations(b, scene.Physics.ChamberRegions);
        var finiteWorkActuators = EncodeFiniteWorkActuatorDeclarations(b, scene.Physics.FiniteWorkActuators);
        var airflowSources = W.CompiledSceneRecord.CreateAirflowSourcesVector(b, scene.Physics.AirflowSources.ToArray().Select(s => EncodeAirflowSource(b, s)).ToArray());
        var airflowReceivers = W.CompiledSceneRecord.CreateAirflowReceiversVector(b, scene.Physics.AirflowReceivers.ToArray().Select(r => EncodeAirflowReceiver(b, r)).ToArray());
        var rotaryAirflow = W.CompiledSceneRecord.CreateRotaryAirflowCapturesVector(b, scene.Physics.RotaryAirflowCaptures.ToArray().Select(r => EncodeRotaryAirflow(b, r)).ToArray());
        var coordinateTravel = W.CompiledSceneRecord.CreateCoordinateTravelObserversVector(b, scene.Physics.CoordinateTravelObservers.ToArray().Select(o => EncodeCoordinateTravel(b, o)).ToArray());
        var gasStores = EncodeGasStores(b, scene.Physics.GasStores);
        var gasShapes = EncodeGasShapes(b, scene.Physics.GasShapes);
        var inventoryMasses = EncodeInventoryMasses(b, scene.Physics.InventoryMasses);
        var ambientLoads = EncodeAmbientLoads(b, scene.Physics.AmbientLoads);
        var integrityObservers = EncodeIntegrityObservers(b, scene.Physics.IntegrityObservers);
        var contactTouches = EncodeContactTouches(b, scene.Physics.ContactTouches);
        var contact_works = W.CompiledSceneRecord.CreateContactWorksVector(b, scene.Physics.ContactWorks.ToArray().Select(value => EncodeCapabilityContactWorkDeclarationRecord(b, value)).ToArray());
        var orientation_sensors = W.CompiledSceneRecord.CreateOrientationSensorsVector(b, scene.Physics.OrientationSensors.ToArray().Select(value => EncodeCapabilityOrientationSensorDeclarationRecord(b, value)).ToArray());
        var electrical_sources = W.CompiledSceneRecord.CreateElectricalSourcesVector(b, scene.Physics.Electrical.Sources.ToArray().Select(value => EncodeCapabilityElectricalSourceDeclarationRecord(b, value)).ToArray());
        var electrical_bindings = W.CompiledSceneRecord.CreateElectricalBindingsVector(b, scene.Physics.Electrical.Bindings.ToArray().Select(value => EncodeCapabilityElectricalStorageBindingRecord(b, value)).ToArray());
        var standingDraws = W.CompiledSceneRecord.CreateElectricalStandingDrawsVector(b, scene.Physics.Electrical.StandingDraws.ToArray().Select(value => EncodeStandingDraw(b, value)).ToArray());
        var prismatics = W.CompiledSceneRecord.CreatePrismaticsVector(b, scene.Physics.Prismatics.ToArray().Select(value => EncodeCapabilityPrismaticConstraintDeclarationRecord(b, value)).ToArray());
        var revolutes = W.CompiledSceneRecord.CreateRevolutesVector(b, scene.Physics.Revolutes.ToArray().Select(value => EncodeCapabilityRevoluteConstraintDeclarationRecord(b, value)).ToArray());
        var tensile = W.CompiledSceneRecord.CreateTensileSpansVector(b, scene.Physics.TensileSpans.ToArray().Select(value => EncodeTensile(b, value)).ToArray());
        var compliant_surfaces = W.CompiledSceneRecord.CreateCompliantSurfacesVector(b, scene.Physics.CompliantSurfaces.ToArray().Select(value => EncodeCompliantSurface(b, value)).ToArray());
        var supply_nodes = W.CompiledSceneRecord.CreateSupplyNodesVector(b, scene.Physics.SupplyGraph.Nodes.ToArray().Select(value => EncodeCapabilitySupplyNodeDeclarationRecord(b, value)).ToArray());
        var supply_edges = W.CompiledSceneRecord.CreateSupplyEdgesVector(b, scene.Physics.SupplyGraph.Edges.ToArray().Select(value => EncodeCapabilitySupplyEdgeRecord(b, value)).ToArray());
        var contact_load_sensors = W.CompiledSceneRecord.CreateContactLoadSensorsVector(b, scene.Physics.ContactLoadSensors.ToArray().Select(value => EncodeCapabilityContactLoadSensorDeclarationRecord(b, value)).ToArray());
        var prismatic_drives = W.CompiledSceneRecord.CreatePrismaticDrivesVector(b, scene.Physics.PrismaticDrives.ToArray().Select(value => EncodeCapabilityPrismaticDriveDeclarationRecord(b, value)).ToArray());
        var revolute_drives = W.CompiledSceneRecord.CreateRevoluteDrivesVector(b, scene.Physics.RevoluteDrives.ToArray().Select(value => EncodeCapabilityRevoluteDriveDeclarationRecord(b, value)).ToArray());
        var rope_guides = scene.Physics.RopeGuides.IsEmpty ? default :
            W.CompiledSceneRecord.CreateRopeGuidesVector(b, scene.Physics.RopeGuides.ToArray().Select(v => EncodeRopeGuide(b, v)).ToArray());
        var mechanicalLinks = W.CompiledSceneRecord.CreateMechanicalLinksVector(b,
            scene.MechanicalLinks.Select(link => EncodeMechanicalLink(b, link)).ToArray());
        var drivenSurfaces = W.CompiledSceneRecord.CreateDrivenSurfacesVector(b,
            scene.Physics.DrivenSurfaces.ToArray().Select(value => EncodeDrivenSurface(b, value)).ToArray());
        var transmissions = scene.Physics.Transmissions.IsEmpty ? default :
            W.CompiledSceneRecord.CreateTransmissionsVector(b, scene.Physics.Transmissions.ToArray().Select(v => EncodeMechanicalTransmission(b, v)).ToArray());
        var activation_nodes = W.CompiledSceneRecord.CreateActivationNodesVector(b, scene.Activation.Nodes.ToArray().Select(value => EncodeCapabilityActivationNodeDeclarationRecord(b, value)).ToArray());
        var activation_edges = W.CompiledSceneRecord.CreateActivationEdgesVector(b, scene.Activation.Edges.ToArray().Select(value => EncodeCapabilityActivationEdgeRecord(b, value)).ToArray());
        var passage_sensors = W.CompiledSceneRecord.CreatePassageSensorsVector(b, scene.Physics.PassageSensors.ToArray().Select(value => EncodeCapabilityPassageSensorDeclarationRecord(b, value)).ToArray());
        var contactRows = scene.Activation.Contacts.ToArray();
        W.CompiledSceneRecord.StartSignalContactsVector(b, contactRows.Length);
        for (var i = contactRows.Length - 1; i >= 0; i--)
            W.SignalContactRecord.CreateSignalContactRecord(b, contactRows[i].Contact.Value, contactRows[i].Owner.Value, contactRows[i].Node.Value, (uint)contactRows[i].State);
        var contacts = b.EndVector();
        var owners = W.CompiledSceneRecord.CreateOwnersVector(b, scene.Owners.Select(owner => owner.Value).ToArray());
        W.CompiledSceneRecord.StartRunControlsVector(b, scene.RunControls.Length);
        for (var i = scene.RunControls.Length - 1; i >= 0; i--)
        {
            var control = scene.RunControls[i];
            W.RunControlRecord.CreateRunControlRecord(b, control.Source.Value, control.Id.Value, control.Owner.Value, checked((uint)control.LaneIndex), (byte)control.Lane,
                control.Minimum, control.Maximum);
        }
        var runControls = b.EndVector();
        var presentation = W.CompiledSceneRecord.CreatePresentationVector(b, scene.Presentation.Select(track =>
        {
            var declaration = EncodeCapabilityPresentationBindingRecord(b, track.Declaration);
            var activation = track.Activation == default ? default : EncodeCapabilityActivationNodeDeclarationRecord(b, track.Activation);
            var actuator = track.Actuator is { } drive ? EncodeCapabilitySupplyConsumerRecord(b, drive) : default;
            W.CompiledPresentationRecord.StartCompiledPresentationRecord(b);
            W.CompiledPresentationRecord.AddTarget(b, track.Target.Value);
            W.CompiledPresentationRecord.AddOwner(b, track.Owner.Value);
            W.CompiledPresentationRecord.AddBinding(b, track.Binding);
            W.CompiledPresentationRecord.AddDeclaration(b, declaration);
            W.CompiledPresentationRecord.AddActivation(b, activation);
            W.CompiledPresentationRecord.AddSourceCapacity(b, track.SourceCapacity);
            W.CompiledPresentationRecord.AddActuator(b, actuator);
            W.CompiledPresentationRecord.AddGuide(b, track.Guide.Value);
            W.CompiledPresentationRecord.AddSource(b, track.Source.Value);
            W.CompiledPresentationRecord.AddSupplyNode(b, track.SupplyNode.Value);
            W.CompiledPresentationRecord.AddTransmission(b, track.Transmission.Value);
            W.CompiledPresentationRecord.AddRetention(b, track.Retention.Value);
            W.CompiledPresentationRecord.AddFiniteWork(b, track.FiniteWork.Value);
            W.CompiledPresentationRecord.AddGasShape(b, track.GasShape.Value);
            W.CompiledPresentationRecord.AddIntegrity(b, track.Integrity.Value);
            W.CompiledPresentationRecord.AddAirflow(b, track.Airflow.Value);
            W.CompiledPresentationRecord.AddStore(b, track.Store.Value);
            return W.CompiledPresentationRecord.EndCompiledPresentationRecord(b);
        }).ToArray());
        W.CompiledSceneRecord.StartCompiledSceneRecord(b);
        W.CompiledSceneRecord.AddIdentity(b, scene.Identity.Value);
        W.CompiledSceneRecord.AddRevision(b, scene.Revision.Value);
        W.CompiledSceneRecord.AddSettings(b, settings);
        W.CompiledSceneRecord.AddDocumentLow(b, scene.Physics.Document.Low);
        W.CompiledSceneRecord.AddDocumentHigh(b, scene.Physics.Document.High);
        W.CompiledSceneRecord.AddNextIdentity(b, scene.Physics.NextIdentity);
        W.CompiledSceneRecord.AddBodies(b, bodies);
        W.CompiledSceneRecord.AddColliders(b, colliders);
        W.CompiledSceneRecord.AddMaterials(b, materials);
        W.CompiledSceneRecord.AddSensors(b, sensors);
        W.CompiledSceneRecord.AddGuides(b, guides);
        W.CompiledSceneRecord.AddTriggers(b, triggers);
        W.CompiledSceneRecord.AddContactWorks(b, contact_works);
        W.CompiledSceneRecord.AddEnergyStores(b, energyStores);
        W.CompiledSceneRecord.AddChamberRegions(b, chamberRegions);
        W.CompiledSceneRecord.AddFiniteWorkActuators(b, finiteWorkActuators);
        W.CompiledSceneRecord.AddAirflowSources(b, airflowSources);
        W.CompiledSceneRecord.AddAirflowReceivers(b, airflowReceivers);
        W.CompiledSceneRecord.AddRotaryAirflowCaptures(b, rotaryAirflow);
        W.CompiledSceneRecord.AddCoordinateTravelObservers(b, coordinateTravel);
        W.CompiledSceneRecord.AddContactTouches(b, contactTouches);
        W.CompiledSceneRecord.AddGasStores(b, gasStores);
        W.CompiledSceneRecord.AddGasShapes(b, gasShapes);
        W.CompiledSceneRecord.AddInventoryMasses(b, inventoryMasses);
        W.CompiledSceneRecord.AddAmbientLoads(b, ambientLoads);
        W.CompiledSceneRecord.AddIntegrityObservers(b, integrityObservers);
        W.CompiledSceneRecord.AddOrientationSensors(b, orientation_sensors);
        W.CompiledSceneRecord.AddElectricalSources(b, electrical_sources);
        W.CompiledSceneRecord.AddElectricalBindings(b, electrical_bindings);
        W.CompiledSceneRecord.AddElectricalStandingDraws(b, standingDraws);
        W.CompiledSceneRecord.AddTargetClassCount(b, checked((uint)scene.Physics.TargetClassCount));
        W.CompiledSceneRecord.AddPrismatics(b, prismatics);
        W.CompiledSceneRecord.AddTensileSpans(b, tensile);
        W.CompiledSceneRecord.AddSupplyNodes(b, supply_nodes);
        W.CompiledSceneRecord.AddSupplyEdges(b, supply_edges);
        W.CompiledSceneRecord.AddContactLoadSensors(b, contact_load_sensors);
        W.CompiledSceneRecord.AddPrismaticDrives(b, prismatic_drives);
        W.CompiledSceneRecord.AddActivationNodes(b, activation_nodes);
        W.CompiledSceneRecord.AddActivationEdges(b, activation_edges);
        W.CompiledSceneRecord.AddPassageSensors(b, passage_sensors);
        W.CompiledSceneRecord.AddActivationSubsteps(b, scene.Activation.Substeps);
        W.CompiledSceneRecord.AddSignalContacts(b, contacts);
        W.CompiledSceneRecord.AddOwners(b, owners);
        W.CompiledSceneRecord.AddRunControls(b, runControls);
        W.CompiledSceneRecord.AddPresentation(b, presentation);
        W.CompiledSceneRecord.AddRevolutes(b, revolutes);
        W.CompiledSceneRecord.AddCompliantSurfaces(b, compliant_surfaces);
        W.CompiledSceneRecord.AddRevoluteDrives(b, revolute_drives);
        if (rope_guides.Value != 0) W.CompiledSceneRecord.AddRopeGuides(b, rope_guides);
        W.CompiledSceneRecord.AddDrivenSurfaces(b, drivenSurfaces);
        W.CompiledSceneRecord.AddMechanicalLinks(b, mechanicalLinks);
        if (transmissions.Value != 0) W.CompiledSceneRecord.AddTransmissions(b, transmissions);
        return W.CompiledSceneRecord.EndCompiledSceneRecord(b);
    }

    private static Offset<W.MechanicalRimPresentationRecord> EncodeMechanicalRim(FlatBufferBuilder b, CompiledMechanicalRim rim)
    {
        var centre = EncodeCapabilityVector3Record(b, rim.Centre);
        var frame = EncodeCapabilityQuaternionRecord(b, rim.Frame);
        return W.MechanicalRimPresentationRecord.CreateMechanicalRimPresentationRecord(b, rim.Support.Value, rim.Joint.Value,
            rim.CoordinateSupport.Value, centre, frame, rim.Radius, rim.AnglePerCoordinate);
    }
    private static Offset<W.MechanicalLinkPresentationRecord> EncodeMechanicalLink(FlatBufferBuilder b, CompiledMechanicalLink link)
    {
        var source = EncodeMechanicalRim(b, link.Source); var target = EncodeMechanicalRim(b, link.TargetRim);
        return W.MechanicalLinkPresentationRecord.CreateMechanicalLinkPresentationRecord(b, link.Target.Value, source, target);
    }
    private static CompiledMechanicalRim DecodeMechanicalRim(W.MechanicalRimPresentationRecord rim) =>
        new(new(rim.Support), new(rim.Joint), new(rim.CoordinateSupport),
            DecodeCapabilityVector3Record(Required(rim.Centre, "rim centre")),
            DecodeCapabilityQuaternionRecord(Required(rim.Frame, "rim frame")), rim.Radius, rim.AnglePerCoordinate);
    private static CompiledMechanicalLink DecodeMechanicalLink(W.MechanicalLinkPresentationRecord link) =>
        new(new(link.Target), DecodeMechanicalRim(Required(link.Source, "source rim")), DecodeMechanicalRim(Required(link.TargetRim, "target rim")));

    internal static WorkshopCompiledScene DecodeCompiledScene(W.CompiledSceneRecord row)
    {
        try
        {
            var bodies = Enumerable.Range(0, row.BodiesLength).Select(i => DecodeCapabilityRigidBodyDeclarationRecord(Required(row.Bodies(i), "Bodies"))).ToArray();
            var colliders = Enumerable.Range(0, row.CollidersLength).Select(i => DecodeCapabilityColliderDeclarationRecord(Required(row.Colliders(i), "Colliders"))).ToArray();
            var materials = Enumerable.Range(0, row.MaterialsLength).Select(i => DecodeCapabilityContactMaterialDeclarationRecord(Required(row.Materials(i), "Materials"))).ToArray();
            var sensors = Enumerable.Range(0, row.SensorsLength).Select(i => DecodeCapabilityResidenceSensorDeclarationRecord(Required(row.Sensors(i), "Sensors"))).ToArray();
            var guides = Enumerable.Range(0, row.GuidesLength).Select(i => DecodeCapabilityPlanarGuideDeclarationRecord(Required(row.Guides(i), "Guides"))).ToArray();
            var triggers = Enumerable.Range(0, row.TriggersLength).Select(i => DecodeCapabilityContactTriggerDeclarationRecord(Required(row.Triggers(i), "Triggers"))).ToArray();
            var contact_works = Enumerable.Range(0, row.ContactWorksLength).Select(i => DecodeCapabilityContactWorkDeclarationRecord(Required(row.ContactWorks(i), "ContactWorks"))).ToArray();
            var energyStores = Enumerable.Range(0, row.EnergyStoresLength).Select(i =>
            {
                var store = row.EnergyStores(i)!.Value;
                return new EnergyStoreDeclaration(new(store.Id), new(store.Owner), new(store.Capacity),
                    new(store.InitialEnergy), new(store.MaximumChargePower));
            }).ToArray();
            var orientation_sensors = Enumerable.Range(0, row.OrientationSensorsLength).Select(i => DecodeCapabilityOrientationSensorDeclarationRecord(Required(row.OrientationSensors(i), "OrientationSensors"))).ToArray();
            var electrical_sources = Enumerable.Range(0, row.ElectricalSourcesLength).Select(i => DecodeCapabilityElectricalSourceDeclarationRecord(Required(row.ElectricalSources(i), "ElectricalSources"))).ToArray();
            var electrical_bindings = Enumerable.Range(0, row.ElectricalBindingsLength).Select(i => DecodeCapabilityElectricalStorageBindingRecord(Required(row.ElectricalBindings(i), "ElectricalBindings"))).ToArray();
            var prismatics = Enumerable.Range(0, row.PrismaticsLength).Select(i => DecodeCapabilityPrismaticConstraintDeclarationRecord(Required(row.Prismatics(i), "Prismatics"))).ToArray();
            var revolutes = Enumerable.Range(0, row.RevolutesLength).Select(i => DecodeCapabilityRevoluteConstraintDeclarationRecord(Required(row.Revolutes(i), "Revolutes"))).ToArray();
            var supply_nodes = Enumerable.Range(0, row.SupplyNodesLength).Select(i => DecodeCapabilitySupplyNodeDeclarationRecord(Required(row.SupplyNodes(i), "SupplyNodes"))).ToArray();
            var supply_edges = Enumerable.Range(0, row.SupplyEdgesLength).Select(i => DecodeCapabilitySupplyEdgeRecord(Required(row.SupplyEdges(i), "SupplyEdges"))).ToArray();
            var contact_load_sensors = Enumerable.Range(0, row.ContactLoadSensorsLength).Select(i => DecodeCapabilityContactLoadSensorDeclarationRecord(Required(row.ContactLoadSensors(i), "ContactLoadSensors"))).ToArray();
            var prismatic_drives = Enumerable.Range(0, row.PrismaticDrivesLength).Select(i => DecodeCapabilityPrismaticDriveDeclarationRecord(Required(row.PrismaticDrives(i), "PrismaticDrives"))).ToArray();
            var revolute_drives = Enumerable.Range(0, row.RevoluteDrivesLength).Select(i => DecodeCapabilityRevoluteDriveDeclarationRecord(Required(row.RevoluteDrives(i), "RevoluteDrives"))).ToArray();
            var tensile = Enumerable.Range(0, row.TensileSpansLength).Select(i => DecodeTensile(Required(row.TensileSpans(i), "TensileSpans"))).ToArray();
            var compliant_surfaces = Enumerable.Range(0, row.CompliantSurfacesLength).Select(i => DecodeCompliantSurface(Required(row.CompliantSurfaces(i), "CompliantSurfaces"))).ToArray();
            var rope_guides = Enumerable.Range(0, row.RopeGuidesLength).Select(i =>
                DecodeRopeGuide(Required(row.RopeGuides(i), "rope guide declaration"))).ToArray();
            var drivenSurfaces = Enumerable.Range(0, row.DrivenSurfacesLength).Select(i =>
                DecodeDrivenSurface(Required(row.DrivenSurfaces(i), "driven surfaces"))).ToArray();
            var transmissions = Enumerable.Range(0, row.TransmissionsLength).Select(i =>
                DecodeMechanicalTransmission(Required(row.Transmissions(i), "transmissions"))).ToArray();
            var activation_nodes = Enumerable.Range(0, row.ActivationNodesLength).Select(i => DecodeCapabilityActivationNodeDeclarationRecord(Required(row.ActivationNodes(i), "ActivationNodes"))).ToArray();
            var activation_edges = Enumerable.Range(0, row.ActivationEdgesLength).Select(i => DecodeCapabilityActivationEdgeRecord(Required(row.ActivationEdges(i), "ActivationEdges"))).ToArray();
            var passage_sensors = Enumerable.Range(0, row.PassageSensorsLength).Select(i => DecodeCapabilityPassageSensorDeclarationRecord(Required(row.PassageSensors(i), "PassageSensors"))).ToArray();
            var physics = new PhysicsSceneDeclaration(new(row.DocumentLow, row.DocumentHigh), row.NextIdentity,
                bodies, colliders, materials, sensors, guides, triggers, contact_works, orientation_sensors,
                electrical_sources, electrical_bindings, prismatics, supply_nodes, supply_edges, contact_load_sensors, prismatic_drives, tensile,
                revolutes: revolutes, compliantSurfaces: compliant_surfaces, revoluteDrives: revolute_drives,
                ropeGuides: rope_guides, transmissions: transmissions, drivenSurfaces: drivenSurfaces, energyStores: energyStores,
                chamberRegions: DecodeChamberDeclarations(row), finiteWorkActuators: DecodeFiniteWorkActuatorDeclarations(row),
                gasStores: DecodeGasStores(row), gasShapes: DecodeGasShapes(row), inventoryMasses: DecodeInventoryMasses(row), ambientLoads: DecodeAmbientLoads(row), integrityObservers: DecodeIntegrityObservers(row),
                airflowSources: Enumerable.Range(0, row.AirflowSourcesLength).Select(i => DecodeAirflowSource(Required(row.AirflowSources(i), "airflow source"))).ToArray(),
                airflowReceivers: Enumerable.Range(0, row.AirflowReceiversLength).Select(i => DecodeAirflowReceiver(Required(row.AirflowReceivers(i), "airflow receiver"))).ToArray(),
                rotaryAirflowCaptures: Enumerable.Range(0, row.RotaryAirflowCapturesLength).Select(i => DecodeRotaryAirflow(Required(row.RotaryAirflowCaptures(i), "rotary airflow capture"))).ToArray(),
                coordinateTravelObservers: Enumerable.Range(0, row.CoordinateTravelObserversLength).Select(i => DecodeCoordinateTravel(Required(row.CoordinateTravelObservers(i), "coordinate travel observer"))).ToArray(),
                contactTouches: DecodeContactTouches(row), passageSensors: passage_sensors, standingDraws: DecodeStandingDraws(row),
                targetClassCount: row.TargetClassCount <= int.MaxValue ? (int)row.TargetClassCount
                    : throw new WireFaultException(WireFaultReason.OutOfRange, "Target class count is not representable."));
            var activation = new ActivationNetwork(activation_nodes, activation_edges, row.ActivationSubsteps,
                Enumerable.Range(0, row.SignalContactsLength).Select(i =>
                {
                    var contact = row.SignalContacts(i)!.Value;
                    return new CompiledSignalContact(new(contact.Contact), new(contact.Owner), new(contact.Node), ObservationEnum<CuriousContraptions.Abstractions.SignalContactState>(contact.State));
                }).ToArray());
            var presentation = Enumerable.Range(0, row.PresentationLength).Select(i =>
            {
                var track = Required(row.Presentation(i), "presentation");
                return new CompiledPresentationTrack(new(track.Target), new(track.Owner), track.Binding,
                    DecodeCapabilityPresentationBindingRecord(Required(track.Declaration, "declaration")),
                    track.Activation is { } node ? DecodeCapabilityActivationNodeDeclarationRecord(node) : default, track.SourceCapacity,
                    track.Actuator is { } drive ? ActuatorConsumerOf(drive.Kind, drive.Joint) : null, new(track.Guide),
                    new(track.Source), new(track.SupplyNode), new MechanicalTransmissionId(track.Transmission), new PrismaticRetentionId(track.Retention),
                    new FiniteWorkActuatorId(track.FiniteWork), new EnergyStoreId(track.Store),
                    new GpuColliderId(track.GasShape), new IntegrityObservationId(track.Integrity),
                    new AirflowSourceId(Required(track.Airflow, "airflow")));
            });
            return new(new(row.Identity), new(row.Revision), DecodeCapabilityWorkshopCadenceSettingsRecord(Required(row.Settings, "settings")),
                physics, activation, presentation,
                Enumerable.Range(0, row.OwnersLength).Select(i => new GpuBodyId(row.Owners(i))),
                Enumerable.Range(0, row.RunControlsLength).Select(i => Required(row.RunControls(i), "RunControls")).Select(control =>
                    new RunControlRow(new(control.Id), new(control.Owner), (CuriousContraptions.Abstractions.RunControlLane)control.Lane,
                        checked((int)control.LaneIndex), control.Minimum, control.Maximum, new(control.Source))),
                Enumerable.Range(0, row.MechanicalLinksLength).Select(i => DecodeMechanicalLink(Required(row.MechanicalLinks(i), "mechanical link"))));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException)
        { throw new WireFaultException(WireFaultReason.OutOfRange, "Invalid compiled scene capabilities.", error); }
    }
}
