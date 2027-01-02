using System.Buffers.Binary;
using System.Numerics;
using CuriousContraptions.Gpu;
using AdmissionRefusal = CuriousContraptions.Abstractions.AdmissionRefusal;
using AdmissionRefusedException = CuriousContraptions.Abstractions.AdmissionRefusedException;

namespace CuriousContraptions.Tests;

public sealed class PrismaticConstraintTests
{

    public enum RotationBoundary { BodyPayload, Candidate, Motion }

    [Theory]
    [InlineData(RotationBoundary.BodyPayload, .5f)]
    [InlineData(RotationBoundary.Candidate, .5f)]
    [InlineData(RotationBoundary.Motion, .5f)]
    [InlineData(RotationBoundary.BodyPayload, 1.5f)]
    [InlineData(RotationBoundary.Candidate, 1.5f)]
    [InlineData(RotationBoundary.Motion, 1.5f)]
    public void CommittedF32RotationRejectsNonunitBeforeAdmission(RotationBoundary boundary, float w)
    {
        Assert.Throws<ArgumentException>(() => ReadRotationBoundary(boundary, w));
    }

    [Theory]
    [InlineData(RotationBoundary.BodyPayload, 1f)]
    [InlineData(RotationBoundary.BodyPayload, -1f)]
    [InlineData(RotationBoundary.Candidate, 1f)]
    [InlineData(RotationBoundary.Candidate, -1f)]
    [InlineData(RotationBoundary.Motion, 1f)]
    [InlineData(RotationBoundary.Motion, -1f)]
    public void CommittedF32RotationAcceptsEquivalentQuaternionSigns(RotationBoundary boundary, float w)
        => ReadRotationBoundary(boundary, w);

    private static void ReadRotationBoundary(RotationBoundary boundary, float w)
    {
        var source = PhysicsGpuAbi.Admission(Scene(Joint), new(1), Profile);
        var candidate = Advance(source);
        if (boundary == RotationBoundary.BodyPayload)
        {
            var payload = new byte[PhysicsBodyWire.ByteLength];
            PhysicsBodyWire.Write(PhysicsGpuAbi.ReadDynamicBodies(source)[0], payload);
            BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(PhysicsBodyWire.RotationOffset + PhysicsGpuAbi.RotationWOffset), w);
            PhysicsBodyWire.Read(payload, new(1), new(0));
        }
        else if (boundary == RotationBoundary.Candidate)
        {
            BinaryPrimitives.WriteSingleLittleEndian(candidate.AsSpan(PhysicsGpuAbi.Layout(candidate).BodyOffset(1) + PhysicsGpuAbi.BodyRotationOffset + PhysicsGpuAbi.RotationWOffset), w);
            PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        }
        else
        {
            var layout = PhysicsGpuAbi.Layout(candidate);
            BinaryPrimitives.WriteSingleLittleEndian(candidate.AsSpan(layout.MotionOffset + PhysicsMotionRead.HeaderBytes + PhysicsMotionRead.RotationOffset + PhysicsGpuAbi.RotationWOffset), w);
            PhysicsMotionRead.Decode(candidate.AsSpan(layout.MotionOffset, layout.MotionBytes),
                PhysicsGpuAbi.ReadDynamicBodies(candidate), new(1));
        }
    }



    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(3u)]
    public void CandidateAllowsCurrentTriggerEventStateWithoutChangingDeclaration(uint ordinal)
    {
        var basis = Scene(Joint);
        var scene = new PhysicsSceneDeclaration(basis.Document, 102, basis.Bodies,
            [..basis.Colliders, new(new(5), new(1), new(3), ColliderShapeKind.Box,
                RigidLocalPose.Identity, new(0f), new(.5f, .5f, .5f))],
            basis.Materials, [], [],
            [new(new(101), new(1), new(BodyTargetKind.NamedBody, new(2)), new(.8f))],
            prismatics: basis.Prismatics);
        var source = PhysicsGpuAbi.Admission(scene, new(1), Profile);
        var candidate = Advance(source);
        if (ordinal != 0)
        {
            var record = candidate.AsSpan(PhysicsGpuAbi.Layout(candidate).TriggerOffset(0), PhysicsGpuAbi.TriggerBytes);
            BinaryPrimitives.WriteUInt32LittleEndian(record[PhysicsGpuAbi.TriggerCountOffset..], 1);
            BinaryPrimitives.WriteUInt32LittleEndian(record[PhysicsGpuAbi.TriggerColliderOffset..], 1);
            BinaryPrimitives.WriteUInt32LittleEndian(record[PhysicsGpuAbi.TriggerOrdinalOffset..], ordinal);
            BinaryPrimitives.WriteSingleLittleEndian(record[PhysicsGpuAbi.TriggerApproachOffset..], 1f);
            BinaryPrimitives.WriteUInt32LittleEndian(record[PhysicsGpuAbi.TriggerBodyOffset..], 1);
        }
        PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty); // Repeated observation is equally valid.
        Assert.Equal(ordinal == 0 ? 0u : 1u, PhysicsGpuAbi.ReadTrigger(candidate, 0).OccurrenceCount);
        Assert.Equal(0u, PhysicsGpuAbi.ReadTrigger(source, 0).OccurrenceCount);
    }


    private static readonly WorkshopGpuProfile Profile = new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1));
    private static PrismaticConstraintDeclaration Joint => new(new(100), new(1), new(2),
        new(new Vector3(0, .14f, 0), Quaternion.Identity), ConstraintFrame.Identity,
        -.25f, 0, 400.00003f, .2f, ConnectedCollision.Disabled);

    private static PhysicsSceneDeclaration Scene(PrismaticConstraintDeclaration joint) => new(new(1, 2), 101,
        [new(new(1), new(1), RigidMotionKind.Static, default, default, CanonicalRotation.Identity, default, default, new(0f), default, new(0f), default),
         new(new(2), new(1), RigidMotionKind.Dynamic, default, default, CanonicalRotation.Identity, default, default, new(.25f), default, new(0f), MassFixtures.Primitive(ColliderShapeKind.Box, .25f, 0f, new(.65f, .075f, .6f)))],
        [new(new(4), new(2), new(3), ColliderShapeKind.Box, RigidLocalPose.Identity, new(0f), new(.65f, .075f, .6f))],
        [new(new(3), new(0f), new(.05f), new(.1f), new(0f))], [], [], prismatics: [joint]);

    [Fact]
    public void CanonicalFramesParametersAndZeroStateRoundTrip()
    {
        var bytes = PhysicsGpuAbi.Admission(Scene(Joint), new(1), Profile);
        Assert.Equal(Joint, PhysicsGpuAbi.ReadPrismatic(bytes, 0));
        Assert.True(TestPrecision.NeedsMoreThanElevenSignificantBits(Joint.Stiffness));
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderPrismaticCountOffset)));
        Assert.All(bytes.AsSpan(PhysicsGpuAbi.Layout(bytes).PrismaticOffset(0) + PhysicsGpuAbi.PrismaticImpulseOffset, 32).ToArray(),
            value => Assert.Equal((byte)0, value));
    }

    [Fact]
    public void InvalidIdentityFramesParametersAndPairsReject()
    {
        PrismaticConstraintDeclaration[] invalid =
        [
            Joint with { BodyB = new(99) }, Joint with { BodyB = Joint.BodyA }, Joint with { Id = new(3) },
            Joint with { FrameA = new(Vector3.Zero, default) },
            Joint with { FrameB = new(new Vector3(float.NaN, 0, 0), Quaternion.Identity) },
            Joint with { Stiffness = float.NaN }, Joint with { Stiffness = -1 }, Joint with { Damping = float.NaN }, Joint with { Damping = -1 },
            Joint with { Lower = .1f }, Joint with { Upper = -.5f },
            Joint with { Collision = (ConnectedCollision)256 }
        ];
        foreach (var value in invalid) Assert.Throws<ArgumentException>(() => Scene(value));
        Assert.Equal(Joint, Scene(Joint).Prismatics[0]);
    }

    // The kernel solves a declared spring or damper as a compliant row whose own mass is h·(h·k + c) (Physics Core §5.5), so admission
    // refuses one whose mass is not finite and positive: it overflows f32 (k = c = float.MaxValue) or underflows to zero
    // (k = float.Epsilon with c = 0, or c = float.Epsilon with k = 0), and the solve would divide by it. A representable spring and a
    // damper alone are admitted (the controls), and k = c = 0 declares no row and is admitted.
    [Theory]
    [InlineData(float.MaxValue, float.MaxValue, false)]
    [InlineData(float.Epsilon, 0f, false)]
    [InlineData(0f, float.Epsilon, false)]
    [InlineData(400f, .2f, true)]
    [InlineData(0f, 4f, true)]
    [InlineData(0f, 0f, true)]
    public void ASpringOrDamperWhoseCompliantMassIsNotFiniteAndPositiveIsRefused(float stiffness, float damping, bool admitted)
    {
        var joint = Joint with { Stiffness = stiffness, Damping = damping };
        if (admitted) Assert.Equal(joint, Scene(joint).Prismatics[0]);
        else Assert.Equal(AdmissionRefusal.CompliantMassNotFinitePositive, Assert.Throws<AdmissionRefusedException>(() => Scene(joint)).Reason);
    }

    [Theory]
    [InlineData(8, 99u)]
    [InlineData(88, 256u)]
    [InlineData(92, 1u)]
    [InlineData(128, 1u)]
    public void MalformedAbiDoesNotAlterAcceptedSource(int field, uint value)
    {
        var source = PhysicsGpuAbi.Admission(Scene(Joint), new(1), Profile);
        var malformed = source.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(PhysicsGpuAbi.Layout(malformed).PrismaticOffset(0) + field), value);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadPrismatic(malformed, 0));
        Assert.Equal(Joint, PhysicsGpuAbi.ReadPrismatic(source, 0));
    }

    private static byte[] Advance(byte[] source)
    {
        var bytes = source.ToArray();
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderTickOffset), 1);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderPhysicalRevisionOffset), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderSourceOrdinalOffset), 4);
        var layout = PhysicsGpuAbi.Layout(bytes);
        var motion = bytes.AsSpan(layout.MotionOffset, layout.MotionBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(motion[PhysicsMotionRead.CountOffset..], 4);
        BinaryPrimitives.WriteUInt32LittleEndian(motion[PhysicsMotionRead.SubstepsOffset..], 4);
        BinaryPrimitives.WriteUInt32LittleEndian(motion[PhysicsMotionRead.LastOrdinalOffset..], 4);
        var body = bytes.AsSpan(layout.BodyOffset(1), PhysicsGpuAbi.BodyBytes);
        for (var step = 0; step < 4; step++)
        {
            var piece = motion.Slice(PhysicsMotionRead.HeaderBytes + step * PhysicsMotionRead.PieceBytes, PhysicsMotionRead.PieceBytes);
            BinaryPrimitives.WriteUInt32LittleEndian(piece[PhysicsMotionRead.StartOrdinalOffset..], (uint)step);
            BinaryPrimitives.WriteUInt32LittleEndian(piece[PhysicsMotionRead.EndOrdinalOffset..], (uint)step + 1);
            OrientationSensorTests.CopyRestingPose(body, piece);
        }
        return bytes;
    }

    [Fact]
    public void CandidateAcceptsSignedAlignmentAndSpringAndNonnegativeStops()
    {
        var source = PhysicsGpuAbi.Admission(Scene(Joint), new(1), Profile);
        PhysicsGpuAbi.ValidateCandidate(source, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        var candidate = Advance(source);
        float[] impulses = [-1, 2, -3, 4, -5, -6, 7, 8];
        var joint = PhysicsGpuAbi.Layout(source).PrismaticOffset(0);
        for (var row = 0; row < impulses.Length; row++)
            BinaryPrimitives.WriteSingleLittleEndian(candidate.AsSpan(joint +
                PhysicsGpuAbi.PrismaticImpulseOffset + row * 4), impulses[row]);
        PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        for (var row = 0; row < impulses.Length; row++)
        {
            Assert.Equal(0f, BinaryPrimitives.ReadSingleLittleEndian(source.AsSpan(joint + PhysicsGpuAbi.PrismaticImpulseOffset + row * 4)));
            Assert.Equal(impulses[row], BinaryPrimitives.ReadSingleLittleEndian(candidate.AsSpan(joint + PhysicsGpuAbi.PrismaticImpulseOffset + row * 4)));
        }
    }

    [Theory]
    [InlineData(0, 99u)]
    [InlineData(80, 1u)]
    [InlineData(92, 1u)]
    [InlineData(96, 0x7fc00000u)]
    [InlineData(120, 0xbf800000u)]
    [InlineData(124, 0xbf800000u)]
    [InlineData(128, 1u)]
    public void FullCandidateRejectsMalformedDeclarationPaddingOrState(int field, uint value)
    {
        var source = PhysicsGpuAbi.Admission(Scene(Joint), new(1), Profile);
        var candidate = Advance(source);
        BinaryPrimitives.WriteUInt32LittleEndian(candidate.AsSpan(PhysicsGpuAbi.Layout(candidate).PrismaticOffset(0) + field), value);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        Assert.Equal(Joint, PhysicsGpuAbi.ReadPrismatic(source, 0));
        PhysicsGpuAbi.ValidateCandidate(Advance(source), source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
    }

    [Fact]
    public void FullCandidateRejectsChangedConstraintCount()
    {
        var source = PhysicsGpuAbi.Admission(Scene(Joint), new(1), Profile);
        var candidate = Advance(source);
        BinaryPrimitives.WriteUInt32LittleEndian(candidate.AsSpan(PhysicsGpuAbi.HeaderPrismaticCountOffset), 0);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
    }

    [Fact]
    public void DuplicateReversedAndStaticOnlyPairsReject()
    {
        var valid = Scene(Joint);
        foreach (var duplicate in new[]
        {
            Joint with { Id = new(101) },
            Joint with { Id = new(101), BodyA = Joint.BodyB, BodyB = Joint.BodyA }
        })
            Assert.Throws<ArgumentException>(() => new PhysicsSceneDeclaration(new(1, 2), 102,
                valid.Bodies.ToArray(), valid.Colliders.ToArray(), valid.Materials.ToArray(), [], [],
                prismatics: [Joint, duplicate]));
        var bodies = valid.Bodies.ToArray();
        bodies[1] = bodies[0] with { Id = new(2) };
        Assert.Throws<ArgumentException>(() => new PhysicsSceneDeclaration(new(1, 2), 101,
            bodies, valid.Colliders.ToArray(), valid.Materials.ToArray(), [], [], prismatics: [Joint]));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(.7f)]
    [InlineData(-1.3f)]
    public void LinearJacobiansMatchMovingRotatingOffCentreFrames(float angle)
    {
        var a = new ConstraintBodyFrame(new(1, 2, -1), Quaternion.CreateFromYawPitchRoll(angle, .2f, -.3f), new(1.1f, 1.8f, -.9f));
        var b = new ConstraintBodyFrame(new(-.4f, 2.4f, .8f), Quaternion.CreateFromYawPitchRoll(-.2f, angle, .5f), new(-.5f, 2.6f, .7f));
        var localA = new ConstraintFrame(new(.2f, -.1f, .3f), Quaternion.CreateFromYawPitchRoll(.1f, -.2f, .4f));
        var localB = new ConstraintFrame(new(-.3f, .2f, .1f), Quaternion.CreateFromYawPitchRoll(.3f, .1f, -.2f));
        Vector3 va = new(.3f, -.2f, .7f), vb = new(-.4f, .6f, .2f), wa = new(.5f, .2f, -.3f), wb = new(-.2f, .4f, .3f);
        var rows = Rows(a, b, localA, localB);
        const float h = .001f;
        var before = Rows(Move(a, va, wa, -h), Move(b, vb, wb, -h), localA, localB);
        var after = Rows(Move(a, va, wa, h), Move(b, vb, wb, h), localA, localB);
        foreach (var index in new[] { 0, 1, 5, 6, 7 })
        {
            var row = rows[index];
            var expected = (after[index].Error - before[index].Error) / (2 * h);
            var actual = Vector3.Dot(row.LinearA, va) + Vector3.Dot(row.LinearB, vb) +
                Vector3.Dot(row.AngularA, wa) + Vector3.Dot(row.AngularB, wb);
            Assert.InRange(MathF.Abs(actual - expected), 0, .001f);
        }
        Assert.Equal(rows[5].LinearA, rows[6].LinearA);
        Assert.Equal(-rows[6].LinearA, rows[7].LinearA);
        Assert.Equal(-rows[6].AngularA, rows[7].AngularA);
        Assert.Equal(-rows[6].AngularB, rows[7].AngularB);
        var rotation = Quaternion.CreateFromYawPitchRoll(.4f, -.6f, .2f);
        var shift = new Vector3(2, -1, .5f);
        ConstraintBodyFrame Transform(ConstraintBodyFrame value) => new(
            Vector3.Transform(value.Position, rotation) + shift, Quaternion.Multiply(rotation, value.Rotation),
            Vector3.Transform(value.CentreOfMass, rotation) + shift);
        var transformed = Rows(Transform(a), Transform(b), localA, localB);
        foreach (var index in new[] { 0, 1, 5, 6, 7 })
        {
            Assert.InRange(MathF.Abs(rows[index].Error - transformed[index].Error), 0, 4e-6f);
            Assert.InRange(Vector3.Distance(Vector3.Transform(rows[index].AngularA, rotation), transformed[index].AngularA), 0, 4e-6f);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AngularRowsRestoreEachAxisAndIgnoreQuaternionSign(int axis)
    {
        var unit = axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ;
        var a = new ConstraintBodyFrame(Vector3.Zero, Quaternion.Identity, Vector3.Zero);
        var rotation = Quaternion.CreateFromAxisAngle(unit, .2f);
        var b = new ConstraintBodyFrame(Vector3.Zero, rotation, Vector3.Zero);
        var rows = Rows(a, b, ConstraintFrame.Identity, ConstraintFrame.Identity);
        var opposite = Rows(a, b with { Rotation = new(-rotation.X, -rotation.Y, -rotation.Z, -rotation.W) },
            ConstraintFrame.Identity, ConstraintFrame.Identity);
        Assert.InRange(rows[axis + 2].Error, .19999f, .20001f);
        Assert.Equal(-unit, rows[axis + 2].AngularA);
        Assert.Equal(unit, rows[axis + 2].AngularB);
        for (var row = 0; row < 8; row++) Assert.Equal(rows[row], opposite[row]);
    }


    [Fact]
    public void RowKindsHaveOneCanonicalConstitutiveOrder()
    {
        Assert.Equal(new[] { PrismaticRowKind.TransverseX, PrismaticRowKind.TransverseZ,
            PrismaticRowKind.AngularX, PrismaticRowKind.AngularY, PrismaticRowKind.AngularZ,
            PrismaticRowKind.Spring, PrismaticRowKind.LowerStop, PrismaticRowKind.UpperStop }, Enum.GetValues<PrismaticRowKind>());
        Assert.Equal(Enumerable.Range(0, PrismaticRows.Count), Enum.GetValues<PrismaticRowKind>().Select(kind => (int)kind));
        foreach (var kind in Enum.GetValues<PrismaticRowKind>())
            Assert.Equal(kind is PrismaticRowKind.LowerStop or PrismaticRowKind.UpperStop, PrismaticRows.IsStop(kind));
    }

    [Theory]
    [InlineData(179.5f)]
    [InlineData(180.5f)]
    public void CompoundLocalFramesUseEquivalentShortestArcAcrossQuaternionSigns(float degrees)
    {
        var qa = Quaternion.CreateFromYawPitchRoll(.4f, -.2f, .3f);
        var la = new ConstraintFrame(new(.2f, 0, -.1f), Quaternion.CreateFromYawPitchRoll(-.3f, .4f, .2f));
        var lb = new ConstraintFrame(new(-.1f, .2f, .3f), Quaternion.CreateFromYawPitchRoll(.2f, -.4f, .1f));
        var delta = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1, 2, -3)), degrees * MathF.PI / 180f);
        var qb = Quaternion.Normalize(delta * qa * la.Rotation * Quaternion.Conjugate(lb.Rotation));
        var a = new ConstraintBodyFrame(Vector3.Zero, qa, Vector3.Zero);
        var b = new ConstraintBodyFrame(Vector3.One, qb, Vector3.One);
        var rows = Rows(a, b, la, lb);
        var opposite = Rows(a, b with { Rotation = -qb }, la, lb with { Rotation = -lb.Rotation });
        var error = new Vector3(rows[(int)PrismaticRowKind.AngularX].Error,
            rows[(int)PrismaticRowKind.AngularY].Error, rows[(int)PrismaticRowKind.AngularZ].Error);
        Assert.InRange(MathF.Abs(error.Length() - 179.5f * MathF.PI / 180f), 0, 2e-6f);
        foreach (var kind in Enum.GetValues<PrismaticRowKind>())
        {
            var row = rows[(int)kind]; var equivalent = opposite[(int)kind];
            Assert.InRange(MathF.Abs(row.Error - equivalent.Error), 0, 2e-6f);
            Assert.InRange(Vector3.Distance(row.AngularA, equivalent.AngularA), 0, 2e-6f);
            Assert.InRange(Vector3.Distance(row.AngularB, equivalent.AngularB), 0, 2e-6f);
        }
    }

    private static PrismaticRow[] Rows(ConstraintBodyFrame a, ConstraintBodyFrame b, ConstraintFrame localA, ConstraintFrame localB)
    {
        var rows = new PrismaticRow[8];
        PrismaticRows.Prepare(a, b, localA, localB, -.25f, 0, rows);
        return rows;
    }

    private static ConstraintBodyFrame Move(ConstraintBodyFrame body, Vector3 velocity, Vector3 angular, float h)
    {
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.Normalize(angular), angular.Length() * h);
        var centre = body.CentreOfMass + velocity * h;
        return new(centre + Vector3.Transform(body.Position - body.CentreOfMass, rotation),
            Quaternion.Multiply(rotation, body.Rotation), centre);
    }
}
