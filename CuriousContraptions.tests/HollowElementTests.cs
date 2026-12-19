using CuriousContraptions.Gpu;
using SimulationEventKind = CuriousContraptions.Abstractions.SimulationEventKind;
using NumQuaternion = System.Numerics.Quaternion;
using NumVector3 = System.Numerics.Vector3;

namespace CuriousContraptions.Tests;

/// <summary>
/// engine-hollow-shapes on the production simulation (<see cref="WorkshopIntegrationHarness"/>): the Basketball through the pipe
/// family's true hollow colliders. Bounds as in <see cref="WorkshopPhysicsLawHollowTests"/>: the surface-error bound 1e-5 m and the
/// envelope's 0.5 mm resting penetration. The Basketball's only solid is its 0.34 m sphere (its seam is printed, owner ruling of
/// 16 December 2026), so on the 0.65 m bore its centre rides 0.31 m from the centreline.
/// </summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class HollowElementTests
{

    /// <summary>The production snap joins the equal 0.65 m mouths. Within 2 cm
    /// either side both packages expose straight stubs. The ball's centre stays within the 5 mm art bound of its 0.31 m offset from
    /// the centreline on both sides: a step at the joint lifts or drops it by more.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ABallCrossesASnappedStraightOrFunnelToBendJointWithoutAStep(bool funnel)
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        // The funnel wall rises atan(0.65 / 1.8) = 19.9 degrees toward its throat.
        // A 30-degree tilt makes that floor descend; a straight bore needs only 10.
        var turn = AboutZ(funnel ? -30 : -10);
        var origin = new NumVector3(-2, 5, 0);
        var axis = NumVector3.Transform(NumVector3.UnitX, turn);
        var down = NumVector3.Transform(-NumVector3.UnitY, turn);
        IWorkshopInstance first = funnel
            ? WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("funnel"), First, (float)(origin.X), (float)(origin.Y), (float)(origin.Z), (float)(turn.X), (float)(turn.Y), (float)(turn.Z), (float)(turn.W))
            : WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"),First, (float)(origin.X), (float)(origin.Y), (float)(origin.Z), (float)(turn.X), (float)(turn.Y), (float)(turn.Z), (float)(turn.W));
        var joint = origin + (funnel ? .99f : 1.89f) * axis;
        var near = joint - NumVector3.Transform(new NumVector3(-1.00844f, .182689f, 0), turn);
        var snap = TubeMouthSnap.Find(registry.Definitions, [first], new(new PartId("pipe_bend_45"), Second, false),
            new(near.X, near.Y, near.Z), new(turn.X, turn.Y, turn.Z, turn.W));
        Assert.NotNull(snap);
        var pose = snap.Value;
        var bend = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), Second, (float)(pose.Position.X), (float)(pose.Position.Y), (float)(pose.Position.Z),
            (float)(pose.Rotation.X), (float)(pose.Rotation.Y), (float)(pose.Rotation.Z), (float)(pose.Rotation.W));
        var start = funnel ? origin + .4f * axis + .35f * down : joint - 1.5f * axis + .31f * down;
        var construction = Bench(first, bend, BallAt(start));
        await using var ring = await WorkshopIntegrationHarness.Running(construction);
        await ring.Advance(480);
        var before = false;
        var after = false;
        var crossed = false;
        foreach (var read in ring.Reads)
        {
            var (p, speed) = Read(read);
            var offset = p - joint;
            var along = NumVector3.Dot(offset, axis);
            crossed |= along > .3f;
            if (MathF.Abs(along) > .02f) continue;
            before |= along < 0;
            after |= along >= 0;
            var radial = (offset - along * axis).Length();
            Assert.InRange(radial, .31f - .005f, .31f + .005f);
            Assert.True(speed > .1, "the payload caught at the joined mouths");
        }
        Assert.True(before && after && crossed, "the payload did not traverse both sides of the snapped joint");
    }


    [Fact]
    public async Task AConnectedHollowPassageRestoresConstructionAndRepeatsAfterResetAndSaveLoad()
    {
        var turn = AboutZ(-90);
        var pipe = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"),First, 0, 6, 0, (float)(turn.X), (float)(turn.Y), (float)(turn.Z), (float)(turn.W), new InstanceParameterCollection([new(new("length"), 1f)]));
        var detector = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball_detector"), Second, 0, 5.13f, 0, (float)(turn.X), (float)(turn.Y), (float)(turn.Z), (float)(turn.W));
        var lamp = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("lamp"), new(3), 3, 2, 0, 0, 0, 0, 1);
        var construction = Bench(pipe, detector, lamp, BallAt(new(0, 7.2f, 0))) with
        {
            Connections = new([new(Second, PortId.ActivationOut, lamp.Id, PortId.ActivationIn,
                WorkshopConnectionDomain.Activation)])
        };
        await using var ring = await WorkshopIntegrationHarness.Building(construction);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await ring.Execute(WorkshopCommandKind.Save)).Result.Outcome);
        var encoded = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(10)));
        var decoded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, encoded);
        Assert.Equal(construction.Instances, decoded.Construction.Instances);
        Assert.Equal(construction.Connections, decoded.Construction.Connections);
        await ring.Run();
        await ring.Advance(20);
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await ring.Execute(WorkshopCommandKind.Pause)).Result).Outcome);
        var pausedTick = ring.Committed.Tick;
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await ring.Execute(WorkshopCommandKind.Step)).Result).Outcome);
        ring.Publish();
        Assert.Equal(pausedTick.Value + 1, ring.Committed.Tick.Value);
        Assert.Equal(WorkshopCommandOutcome.Applied, ((await ring.Execute(WorkshopCommandKind.Resume)).Result).Outcome);
        await ring.Advance(159);
        var firstPassage = Assert.Single(ring.Of(SimulationEventKind.Passage));
        Assert.Equal((construction.Instances.Identities[Second].Signals[new("signal")].Node.Value, Ball.Value), (firstPassage.Source.Value, firstPassage.Other));
        var finish = Read(ring.Committed).Position;
        Assert.True(finish.Y < 4, "the ball did not pass through both hollow packages");
        await ring.Reset();
        Assert.Equal(construction.Instances, ring.Construction.Instances);
        Assert.Equal(construction.Connections, ring.Construction.Connections);
        Assert.InRange(Read(ring.Committed).Position.Y, 7.2f - 1e-6f, 7.2f + 1e-6f);
        ring.Records.Clear();
        await ring.Run();
        await ring.Advance(180);
        var repeated = Assert.Single(ring.Of(SimulationEventKind.Passage));
        Assert.Equal((construction.Instances.Identities[Second].Signals[new("signal")].Node.Value, Ball.Value), (repeated.Source.Value, repeated.Other));
        Assert.True(Read(ring.Committed).Position.Y < 4, "Reset replay passes through both hollow packages.");
        await using var loaded = await WorkshopIntegrationHarness.Running(decoded.Construction);
        await loaded.Advance(180);
        var restored = Assert.Single(loaded.Of(SimulationEventKind.Passage));
        Assert.Equal((construction.Instances.Identities[Second].Signals[new("signal")].Node.Value, Ball.Value), (restored.Source.Value, restored.Other));
        Assert.True(Read(loaded.Committed).Position.Y < 4, "Loaded replay passes through both hollow packages.");
    }


    [Theory]
    [InlineData(.999f)]
    [InlineData(8.001f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public async Task AnInvalidHollowLengthIsRefusedWithoutChangingThePriorConstruction(float length)
    {
        var pipe = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"),First, 0, 3, 0, 0, 0, 0, 1);
        var construction = Bench(pipe, BallAt(new(0, 4.5f, 0)));
        await using var ring = await WorkshopIntegrationHarness.Building(construction);
        var before = ring.Committed;
        var malformed = construction with { Instances = new(pipe with { Parameters = new([new(new("length"), length)]) }) };
        await Assert.ThrowsAnyAsync<ArgumentException>(() => ring.Execute(WorkshopCommandKind.Construct, malformed));
        Assert.Equal(construction, ring.Construction);
        Assert.Equal(before.Revision, ring.Committed.Revision);
        Assert.Equal(before.Tick, ring.Committed.Tick);
        Assert.Equal(Read(before), Read(ring.Committed));
        await ring.Run();
        await ring.Advance(60);
        Assert.True(Read(ring.Committed).Position.Y < 4.5f);
    }


    [Theory]
    [InlineData(0f, true)]
    [InlineData(.6f, false)]
    [InlineData(1.2f, true)]
    [InlineData(.3099f, true)]
    [InlineData(.31005f, true)]
    [InlineData(.3102f, false)]
    public async Task AHollowWallOverlapIsRefusedAtomicallyWhileBoreAndOutsideRemainClear(float offset, bool admitted)
    {
        var pipe = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"),First, 0, 3, 0, 0, 0, 0, 1);
        var prior = Bench(pipe);
        await using var ring = await WorkshopIntegrationHarness.Building(prior);
        var before = ring.Committed;
        var candidate = Bench(pipe, BallAt(new(0, 3 + offset, 0))) with { Revision = new(3) };
        if (admitted)
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, (await ring.Execute(WorkshopCommandKind.Construct, candidate)).Result.Outcome);
            Assert.Equal(candidate.Instances, ring.Construction.Instances);
        }
        else
        {
            var refusal = await Assert.ThrowsAsync<WorkshopEditRejectedException>(() => ring.Execute(WorkshopCommandKind.Construct, candidate));
            Assert.Equal(WorkshopEditRejection.InitialOverlap, refusal.Reason);
            // The edit refusal's cause is admission's typed refusal (InitialInterpenetration), read by its enum, never by text.
            var cause = Assert.IsType<CuriousContraptions.Abstractions.AdmissionRefusedException>(refusal.InnerException);
            Assert.Equal(CuriousContraptions.Abstractions.AdmissionRefusal.InitialInterpenetration, cause.Reason);
            Assert.Equal(prior, ring.Construction);
            Assert.Equal(before.Revision, ring.Committed.Revision);
            Assert.Equal(before.Tick, ring.Committed.Tick);
            Assert.Equal(before.Bodies, ring.Committed.Bodies);
        }
    }

    private const double BallRadius = .34, Bore = .65, OnWall = Bore - BallRadius;
    private const double Low = OnWall - WorkshopPhysicsLawHollowTests.SurfaceError;
    private const double High = OnWall + WorkshopPhysicsLawHollowTests.Resting + WorkshopPhysicsLawHollowTests.SurfaceError;

    private const float Y = 3f;
    private static readonly GpuBodyId First = new(1), Second = new(2), Ball = new(9);

    private static WorkshopConstruction Bench(params IWorkshopInstance[] instances) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(instances));

    private static WorkshopGenericInstance BallAt(NumVector3 at) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), Ball, (float)(at.X), (float)(at.Y), (float)(at.Z), 0, 0, 0, 1);

    private static NumQuaternion AboutZ(double degrees) => NumQuaternion.CreateFromAxisAngle(NumVector3.UnitZ, (float)(degrees * Math.PI / 180));

    private static (NumVector3 Position, double Speed) Read(WorkshopRead read)
    {
        Assert.True(read.Bodies.TryGet(Ball, out var row));
        var v = row.Body.Velocity;
        return (new((float)((row.Body.Cell.X + (double)row.Body.Local.X) / 16), (float)((row.Body.Cell.Y + (double)row.Body.Local.Y) / 16),
            (float)((row.Body.Cell.Z + (double)row.Body.Local.Z) / 16)), Math.Sqrt((double)v.X * v.X + (double)v.Y * v.Y + (double)v.Z * v.Z));
    }

    private static LawBody Body(WorkshopRead read)
    {
        Assert.True(read.Bodies.TryGet(Ball, out var row));
        var q = row.Rotation; var v = row.Body.Velocity; var w = row.AngularVelocity;
        return new(Read(read).Position, new(q.X, q.Y, q.Z, q.W), new(v.X, v.Y, v.Z), new(w.X, w.Y, w.Z), row.Body.Cell, row.Body.Local);
    }

    /// <summary>The 1 kg Basketball's mechanical energy (J): its declared solid-sphere moments 0.4·m·0.34².</summary>
    private static double Energy(LawBody body) =>
        .5 * body.Speed * body.Speed + .5 * (.4 * .34 * .34) * body.Spin * body.Spin + 9.81 * body.Position.Y;

    /// <summary>Physics Core §7 Island Energy (<see cref="IslandEnergyEnvelope"/>) on the Basketball alone, the pipe being static: no
    /// sustained gain over the state before its first wall contact, and no transient that could carry it more than 1/128 m. Contact is
    /// read from geometry: the ball's centre at or beyond the wall line less the surface-error bound.</summary>
    private static void AssertIslandEnergy(IReadOnlyList<(LawBody Body, bool Contact)> run, string label)
    {
        var samples = run.Select((sample, i) => new IslandEnergyEnvelope.Sample(Energy(sample.Body), 0, i > 0 && sample.Contact ? 1 : 0,
            IslandEnergyEnvelope.Still(sample.Body))).ToList();
        IslandEnergyEnvelope.Assert(IslandEnergyEnvelope.Read(samples, 0, 1, 1.0 / 120), 1, label);
    }

    /// <summary>The allowed reach of a rolling ball's colliders beyond the bore. Failure excluded: the ball leaving the bore, which it does
    /// only by crossing the pipe wall's mid-plane. A rolling ball is a moving body, so Physics Core §7 Temporary Penetration binds it:
    /// each contact is less than min(5 mm, t/2) deep, t the wall's thickness, here the declared shell Tube's outer radius less its bore
    /// (0.7 − 0.65 = 0.05 m, so t/2 = 25 mm and 5 mm binds). The surface-error bound 1e-5 m covers the SDF.</summary>
    private static readonly double RollingBoreAllowance = PipeRollingAllowance();

    private static double PipeRollingAllowance()
    {
        var shell = Assert.Single(DeclaredPhysics.Of(new PartId("pipe")).Colliders,
            collider => collider.ShapeKind == CuriousContraptions.Abstractions.ColliderShapeKind.Tube);
        Assert.Equal(Bore, (double)shell.HalfExtents.X, 1e-6);
        var wall = (double)shell.Radius - shell.HalfExtents.X;
        return Math.Min(5e-3, wall / 2) + WorkshopPhysicsLawHollowTests.SurfaceError;
    }

    private static readonly NumVector3[] RingSamples = Enumerable.Range(0, 8192)
        .Select(i => new NumVector3((float)Math.Cos(2 * Math.PI * i / 8192), 0, (float)Math.Sin(2 * Math.PI * i / 8192))).ToArray();

    /// <summary>The farthest reach from a centreline (<paramref name="distance"/>, 1-Lipschitz) of a ball's sphere and its torus band at
    /// the committed pose. Any point of the band's centreline circle lies within radius·π/N of its nearest sample, and the tube adds its
    /// own radius.</summary>
    private static double BandedReach(LawBody body, double sphere, double band, double tube, NumQuaternion bandPose,
        Func<NumVector3, double> distance)
    {
        var q = body.Rotation * bandPose;
        var x = NumVector3.Transform(NumVector3.UnitX, q);
        var z = NumVector3.Transform(NumVector3.UnitZ, q);
        var farthest = 0.0;
        foreach (var direction in RingSamples)
            farthest = Math.Max(farthest, distance(body.Position + (float)band * direction.X * x + (float)band * direction.Z * z));
        return Math.Max(distance(body.Position) + sphere, farthest + tube + band * Math.PI / RingSamples.Length);
    }

    /// <summary>A ball rolling down a straight bore: until it passes <paramref name="stop"/> along the axis it rides the wall, its centre
    /// within the surface-error bound inside and the resting penetration beyond 0.31 m of the centreline (a slot or step lifts or sinks
    /// it further), it never slows (it rolls downhill; a catch slows it) and it holds Physics Core §7 Island Energy.</summary>
    private static void AssertStraightTraversal(IEnumerable<LawBody> history, NumVector3 centre, NumVector3 axis,
        float stop, float requiredProgress)
    {
        double nearest = double.PositiveInfinity, farthest = 0, previousSpeed = 0;
        var run = new List<(LawBody Body, bool Contact)>();
        var progressed = false;
        double Distance(NumVector3 p)
        {
            var offset = p - centre;
            return (offset - NumVector3.Dot(offset, axis) * axis).Length();
        }
        foreach (var body in history)
        {
            var along = NumVector3.Dot(body.Position - centre, axis);
            progressed |= along > requiredProgress;
            if (along > stop) break;
            var distance = Distance(body.Position);
            nearest = Math.Min(nearest, distance);
            farthest = Math.Max(farthest, distance);
            Assert.True(body.Speed >= previousSpeed - 1e-4, $"the ball slowed from {previousSpeed} to {body.Speed}");
            previousSpeed = body.Speed;
            run.Add((body, distance >= Low));
        }
        Assert.True(progressed, "the payload did not traverse the bore/joint by the original deadline");
        Assert.True(nearest >= Low && farthest <= High, $"the ball's radial range {nearest}..{farthest}");
        AssertIslandEnergy(run, "the ball rolling down the bore");
    }

    /// <summary>A pipe of each length (the minimum, the default and the maximum), tilted 10° downhill toward +X, with the Basketball
    /// released on its bore's floor 0.4 m inside its upper mouth. It rolls the whole bore and out of the lower mouth: while it is inside,
    /// it keeps its 0.31 m wall offset, gains no energy and keeps accelerating (about (5/7)·g·(sin 10° − C_rr)).</summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(3.6f)]
    [InlineData(8f)]
    public async Task ABallRollsThroughAStraightPipeOfEveryLengthOnItsWallWithoutCatching(float length)
    {
        var tilt = AboutZ(-10);
        var centre = new NumVector3(0, Y, 0);
        var axis = NumVector3.Transform(NumVector3.UnitX, tilt);
        var down = NumVector3.Transform(-NumVector3.UnitY, tilt);
        var reach = length / 2 + .09f;
        var start = centre + (.4f - reach) * axis + (float)OnWall * down;
        var construction = Bench(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"),First, (float)(centre.X), (float)(centre.Y), (float)(centre.Z), (float)(tilt.X), (float)(tilt.Y), (float)(tilt.Z), (float)(tilt.W), new InstanceParameterCollection([new(new("length"), length)])), BallAt(start));
        await using var ring = await WorkshopIntegrationHarness.Running(construction);
        await ring.Advance(600);
        AssertStraightTraversal(ring.Reads.Select(Body), centre, axis, reach, reach);
    }

    /// <summary>Two default pipes joined by the production tube-mouth snap (the second mover's start mouth onto the first's end mouth),
    /// the first tilted 10° downhill toward +X. The Basketball released in the first rolls across the joint into the second, keeping
    /// its 0.31 m centre offset and a rising speed, without energy gain.</summary>
    [Fact]
    public async Task ABallRollingThroughTwoSnappedPipesKeepsItsHeightAcrossTheJoint()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var tilt = AboutZ(-10);
        var centre = new NumVector3(-2f, Y + .5f, 0);
        var first = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"),First, (float)(centre.X), (float)(centre.Y), (float)(centre.Z), (float)(tilt.X), (float)(tilt.Y), (float)(tilt.Z), (float)(tilt.W));
        var axis = NumVector3.Transform(NumVector3.UnitX, tilt);
        var godotTilt = new Godot.Quaternion(tilt.X, tilt.Y, tilt.Z, tilt.W);
        var near = centre + 3.9f * axis;
        var snap = TubeMouthSnap.Find(registry.Definitions, [first], new(new PartId("pipe"), Second, false, InstanceParameterCollection.Defaults(new("pipe"))),
            new Godot.Vector3(near.X, near.Y, near.Z), godotTilt);
        Assert.NotNull(snap);
        var pose = snap.Value;
        var second = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"),Second, (float)(pose.Position.X), (float)(pose.Position.Y), (float)(pose.Position.Z), (float)(pose.Rotation.X), (float)(pose.Rotation.Y),
            (float)(pose.Rotation.Z), (float)(pose.Rotation.W));
        var joint = new NumVector3(pose.Joint.X, pose.Joint.Y, pose.Joint.Z);
        var down = NumVector3.Transform(-NumVector3.UnitY, tilt);
        var construction = Bench(first, second, BallAt(joint - 1.5f * axis + (float)OnWall * down));
        await using var ring = await WorkshopIntegrationHarness.Running(construction);
        await ring.Advance(240);
        AssertStraightTraversal(ring.Reads.Select(Body), joint, axis, 1.5f, .3f);
    }

    /// <summary>Each bend in the quarter_bend lesson's pose (turned −90° about Z: its start mouth up, its end mouth facing −X), the
    /// Basketball released 0.5 m above the start mouth's centre. It strikes the outer wall, and its rebound is derived from that
    /// impact: the pair restitution 0.55 × 0.15 (CAT-001, CAT-050) times its normal approach speed, rising against at least the turn's
    /// pull v_t² ÷ r (gravity presses it outward throughout this pose), so it lifts at most v_r² ÷ (2·pull) and lands within
    /// 2·v_r ÷ pull. The solver gates restitution on the approach speed, so that landing (at about v_r, above the 0.1 m/s bounce
    /// threshold) rebounds once more at e·v_r, which lands within a further 2·e·v_r ÷ pull and meets the wall below the threshold,
    /// so the third contact does not bounce. After that settle window, 2·(1 + e)·v_r ÷ pull, it rides the outer wall, never nearer
    /// the centreline than 0.31 m less the
    /// surface-error bound (a step or ridge in the bore, or a lost contact, would lift it). Throughout it sinks no deeper than Physics
    /// Core §7 Temporary Penetration, 5 mm plus the surface error (a dip or slot in the wall would let it sink further), and it holds
    /// §7 Island Energy. It leaves at
    /// speed v with v ≤ √(2 g Δh) (no energy gained over the drop Δh from release to the exit's floor line) and v ≥ (5/7) √(2 g Δh)
    /// less what rolling resistance and drag can remove over the run: a ball entering the wall without spin and spun up to rolling by
    /// friction keeps at least 5/7 of its speed, and resistance removes at most (C_rr (g + v_max² / (R − 0.31)) + c v_max) t over the
    /// run's time t (C_rr 0.035, c 0.04, v_max = √(2 g Δh), R 2.4).</summary>
    [Theory]
    [InlineData(45)]
    [InlineData(90)]
    public async Task ABallDroppedIntoABendRidesItsOuterWallAndLeavesAtTheDerivedSpeed(int degrees)
    {
        var part = degrees == 45 ? new PartId("pipe_bend_45") : new PartId("pipe_bend_90");
        var turn = AboutZ(-90);
        var origin = new NumVector3(0, Y + 2, 0);
        NumVector3 World(float x, float y) => origin + NumVector3.Transform(new(x, y, 0), turn);
        var sweep = degrees * MathF.PI / 180;
        var startCollar = degrees == 45 ? new NumVector3(-.91844f, .182689f, 0) : new NumVector3(-1.697056f, .702944f, 0);
        var arcCentre = World(startCollar.X, startCollar.Y - 2.4f);
        var endTangent = NumVector3.Transform(new NumVector3(MathF.Cos(sweep), -MathF.Sin(sweep), 0), turn);
        var endCollar = World(startCollar.X + 2.4f * MathF.Sin(sweep), startCollar.Y - 2.4f + 2.4f * MathF.Cos(sweep));
        var endMouth = endCollar + .09f * endTangent;
        var startMouth = World(startCollar.X - .09f, startCollar.Y);
        var release = startMouth + new NumVector3(0, .5f, 0);
        var construction = Bench(WorkshopInput.Generic(RuntimeTestServices.Bundle, part, First, (float)(origin.X), (float)(origin.Y), (float)(origin.Z), (float)(turn.X), (float)(turn.Y), (float)(turn.Z), (float)(turn.W)), BallAt(release));
        await using var ring = await WorkshopIntegrationHarness.Running(construction);
        await ring.Advance(240);

        // The centreline: the arc's circle within its sweep, or a stub's axis.
        var planeNormal = NumVector3.UnitZ;
        var startDirection = NumVector3.Normalize(World(startCollar.X, startCollar.Y) - arcCentre);
        double FromCentreline(NumVector3 p, out bool outer)
        {
            var offset = p - arcCentre;
            var inPlane = offset - NumVector3.Dot(offset, planeNormal) * planeNormal;
            var radial = inPlane.Length();
            var angle = Math.Acos(Math.Clamp(NumVector3.Dot(inPlane / radial, startDirection), -1, 1));
            outer = radial > 2.4;
            return angle <= sweep ? Math.Sqrt(Math.Pow(radial - 2.4, 2) + Math.Pow(NumVector3.Dot(offset, planeNormal), 2)) : double.NaN;
        }
        Verify(ring.Reads.Select(Body));
        void Verify(IEnumerable<LawBody> history)
        {
            var run = new List<(LawBody Body, double Distance, bool Outer)>();
            var exitSpeed = double.NaN;
            foreach (var body in history)
            {
                if (NumVector3.Dot(body.Position - endMouth, endTangent) > 0) { exitSpeed = body.Speed; break; }
                run.Add((body, FromCentreline(body.Position, out var outer), outer));
            }
            var ticks = run.Count + 1;
            var touch = run.FindIndex(sample => sample.Distance >= Low);
            Assert.True(touch > 0 && !double.IsNaN(exitSpeed), $"{degrees}°: the ball never rode the arc out of the end mouth");

            // The impact, from the committed state before it. The approach can grow within that tick by at most a free body's relative
            // acceleration toward the wall, v² ÷ 2.4 + g. Both materials declare friction 0.3, so the impulse removes at most
            // 0.3·(1 + e)·v_n of tangential speed, and the turn then pulls the rebounding ball back at least v_t² ÷ r, r the outer path's
            // radius 2.4 + 0.31 m plus the 5 mm sink.
            const double g = 9.81, tick = 1.0 / 120, restitution = .55 * .15, friction = .3, bounceThreshold = .1;
            var before = run[touch - 1].Body;
            var radial = before.Position - arcCentre;
            var outward = NumVector3.Normalize(radial - NumVector3.Dot(radial, planeNormal) * planeNormal);
            var normalSpeed = (double)NumVector3.Dot(before.Velocity, outward);
            // The window must start at the impact. The first sample at the wall clears Low by only about 0.2 mm; if it fell short,
            // `touch` would land on the rebound's landing, whose prior state moves outward at most the rebound speed (about 0.2 m/s),
            // while an earlier free-fall state approached at the impact's 2–3 m/s, and the lift and window checks would watch the wrong
            // flight. So no state before `before` approaches the wall faster than it does.
            double OutwardSpeed(LawBody body)
            {
                var offset = body.Position - arcCentre;
                return NumVector3.Dot(body.Velocity, NumVector3.Normalize(offset - NumVector3.Dot(offset, planeNormal) * planeNormal));
            }
            var fastest = run.Take(touch - 1).Select(sample => OutwardSpeed(sample.Body)).DefaultIfEmpty(double.NegativeInfinity).Max();
            Assert.True(normalSpeed > bounceThreshold && normalSpeed >= fastest,
                $"{degrees}°: the state before the first wall sample approaches the wall at {normalSpeed:F3} m/s, but an earlier state " +
                $"approached at {fastest:F3} m/s, so the impact came before `touch` and the rebound window would start after it");
            var approach = normalSpeed + (before.Speed * before.Speed / 2.4 + g) * tick;
            var tangential = Math.Sqrt(Math.Max(0, before.Speed * before.Speed - normalSpeed * normalSpeed));
            var rebound = restitution * approach;
            var slowest = tangential - friction * (1 + restitution) * approach;
            var pull = slowest * slowest / (2.4 + OnWall + .005);
            var lift = rebound * rebound / (2 * pull);
            // The first flight and the second, smaller one (restitution gates on the approach, and v_r is above the threshold).
            var settled = touch + (int)Math.Ceiling(2 * (1 + restitution) * rebound / pull / tick) + 1;
            Assert.True(restitution * rebound < bounceThreshold,
                $"{degrees}°: the derived second rebound {restitution * rebound:F4} m/s would bounce a third time, so the window would not settle");

            double nearest = double.PositiveInfinity, settledNearest = double.PositiveInfinity, farthest = 0;
            for (var i = touch; i < run.Count; i++)
            {
                var (body, distance, outer) = run[i];
                if (double.IsNaN(distance)) continue;
                Assert.True(outer, $"{degrees}°: the ball left the outer wall at {body.Position}");
                if (i < settled) nearest = Math.Min(nearest, distance);
                else settledNearest = Math.Min(settledNearest, distance);
                farthest = Math.Max(farthest, distance);
            }
            // The rebound lifts it nearer the centreline by at most the derived lift; a harder kick (a step or ridge at the impact) lifts it
            // further.
            Assert.True(nearest >= OnWall - lift - WorkshopPhysicsLawHollowTests.SurfaceError,
                $"{degrees}°: within {settled - touch} ticks of the impact the ball came {nearest:F6} m from the centreline, nearer than the " +
                $"derived rebound allows ({OnWall - lift:F6}: approach {approach:F3} m/s, pull {pull:F2} m/s²)");
            // Settled, it rides the wall; a step or ridge in the bore, or a lost contact, lifts it nearer the centreline.
            Assert.True(settledNearest >= Low,
                $"{degrees}°: after the settle window (tick {settled}) the ball came {settledNearest:F6} m from the centreline, off the wall at {OnWall}");
            // A dip or slot in the wall lets it sink away from the centreline, beyond §7 Temporary Penetration (5 mm) and the surface error.
            Assert.True(farthest <= OnWall + .005 + WorkshopPhysicsLawHollowTests.SurfaceError,
                $"{degrees}°: the ball sank to {farthest:F6} m from the centreline, more than 5 mm into the wall at {OnWall}");
            AssertIslandEnergy(run.Select(sample => (sample.Body, sample.Distance >= Low)).ToList(), $"{degrees}° bend");
            const double rolling = .035, drag = .04;
            var drop = release.Y - (endMouth.Y - OnWall);
            var free = Math.Sqrt(2 * g * drop);
            var loss = (rolling * (g + free * free / (2.4 - OnWall)) + drag * free) * ticks / 120;
            Assert.True(exitSpeed <= free && exitSpeed >= 5.0 / 7 * free - loss,
                $"{degrees}°: the ball left at {exitSpeed:F3} m/s, outside [{5.0 / 7 * free - loss:F3}, {free:F3}]");
        }
        await AssertPhysicalReplay(construction, ring, 240, replay => Verify(replay.Reads.Select(Body)));
    }

    /// <summary>The Funnel (CAT-030) stood on its outlet (turned −90° about Z: its inlet, local −X, up). The Basketball dropped 0.6 m
    /// off its axis into the 1.3 m inlet falls onto the conical wall, rolls down it and leaves through the 0.65 m throat: it reaches
    /// below the outlet mouth, and at no tick does its centre lie farther from the funnel's axis than the wall's inner radius at its
    /// height plus the resting penetration (a centre beyond the inner surface would have passed into or through the wall).</summary>
    [Fact]
    public async Task ABallDroppedIntoTheFunnelsInletLeavesThroughItsThroatInsideTheWall()
    {
        var turn = AboutZ(-90);
        var centre = new NumVector3(0, Y + 1, 0);
        var construction = Bench(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("funnel"), First, (float)(centre.X), (float)(centre.Y), (float)(centre.Z), (float)(turn.X), (float)(turn.Y), (float)(turn.Z), (float)(turn.W)),
            BallAt(centre + new NumVector3(.6f, 1.2f, 0)));
        await using var ring = await WorkshopIntegrationHarness.Running(construction);
        await ring.Advance(360);
        Verify(ring.Reads);
        await AssertPhysicalReplay(construction, ring, 360, replay => Verify(replay.Reads));
        void Verify(IEnumerable<WorkshopRead> history)
        {
            var left = false;
            foreach (var read in history)
            {
                var (p, _) = Read(read);
                var height = p.Y - centre.Y; // local −X: +0.9 at the inlet collar, −0.9 at the outlet collar
                if (height < -.99f) { left = true; break; }
                if (height > .9f) continue;
                // The wall's inner radius at this height: 1.3 at the inlet (+0.9) narrowing linearly to 0.65 at the outlet (−0.9).
                var inner = .65 + (1.3 - .65) * (height + .9) / 1.8;
                var off = Math.Sqrt((double)p.X * p.X + (double)p.Z * p.Z);
                Assert.True(off <= inner + WorkshopPhysicsLawHollowTests.Resting, $"the ball's centre is {off:F4} m off the axis at height {height:F3}, " +
                    $"beyond the wall's inner radius {inner:F4}");
            }
            Assert.True(left, "the ball never left through the throat");

        }
    }

    /// <summary>The Baseball (EL-239), whose band stands 10 mm proud of its 0.26 m sphere with its own torus collider (the owner's choice,
    /// 21–22 November 2026; `baseball.tscn`: band inner 0.242, outer 0.27 m, turned by (0, 0, −0.3007058, 0.95371695)), released on the
    /// floor of a default pipe tilted 10° downhill, 0.4 m inside its upper mouth. The band is a second collider on a moving body: at every
    /// tick inside the bore the union of sphere and band stays within the bore wall's rolling allowance (a band without a collider sinks
    /// up to 10 mm into the wall, beyond the 5 mm allowance), and the ball leaves the lower mouth. Control: the band carries the ball: at
    /// some tick its sphere is held more than half the band's 10 mm off the wall, which a ball colliding as its sphere alone never is.</summary>
    [Fact]
    public async Task ABandedBaseballRollsThroughAPipeWithItsBandInsideTheWall()
    {
        const double sphere = .26, band = (.242 + .27) / 2, tube = (.27 - .242) / 2;
        var bandPose = new NumQuaternion(0, 0, -.3007058f, .95371695f);
        var tilt = AboutZ(-10);
        var centre = new NumVector3(0, Y, 0);
        var axis = NumVector3.Transform(NumVector3.UnitX, tilt);
        var down = NumVector3.Transform(-NumVector3.UnitY, tilt);
        var reach = 3.6f / 2 + .09f;
        var start = centre + (.4f - reach) * axis + (float)(Bore - sphere) * down;
        var construction = Bench(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"), First, centre.X, centre.Y, centre.Z, tilt.X, tilt.Y, tilt.Z, tilt.W),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("baseball"), Ball, start.X, start.Y, start.Z, 0, 0, 0, 1));
        await using var ring = await WorkshopIntegrationHarness.Running(construction);
        await ring.Advance(600);
        double Distance(NumVector3 p)
        {
            var offset = p - centre;
            return (offset - NumVector3.Dot(offset, axis) * axis).Length();
        }
        bool left = false, carried = false;
        foreach (var body in ring.Reads.Select(Body))
        {
            if (NumVector3.Dot(body.Position - centre, axis) > reach) { left = true; break; }
            var union = BandedReach(body, sphere, band, tube, bandPose, Distance);
            Assert.True(union <= Bore + RollingBoreAllowance,
                $"the Baseball's sphere and band reach {union:F6} m from the axis, beyond the bore wall's allowance {Bore + RollingBoreAllowance:F6}");
            carried |= Distance(body.Position) + sphere <= Bore - .005;
        }
        Assert.True(left, "the Baseball did not leave the lower mouth within 5 s");
        Assert.True(carried, "the Baseball's band never held its sphere off the wall");
    }

    private static async Task AssertPhysicalReplay(WorkshopConstruction construction, WorkshopIntegrationHarness ring, int ticks,
        Action<WorkshopIntegrationHarness> verify)
    {
        var save = new WorkshopSavedConstruction(construction, new(10));
        var decoded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, save));
        Assert.Equal(save, decoded);
        await ring.Reset();
        Assert.Equal(construction.Instances, ring.Construction.Instances);
        Assert.Equal(construction.Connections, ring.Construction.Connections);
        var (authored, _) = TubeMouthSnap.Pose(construction.Instances.Single(instance => instance.Id == Ball));
        var restored = Read(ring.Committed);
        Assert.InRange(NumVector3.Distance(restored.Position, new(authored.X, authored.Y, authored.Z)), 0, 1e-6f);
        Assert.Equal(0, restored.Speed);
        Assert.Equal(0UL, ring.Committed.Tick.Value);
        await ring.Run();
        await ring.Advance(ticks);
        verify(ring);
        await using var fresh = await WorkshopIntegrationHarness.Running(decoded.Construction);
        await fresh.Advance(ticks);
        verify(fresh);
    }

    [Fact]
    public void ATangentialFunnelReleaseTravelsAroundTheWallAndExitsWithFullSphereClearance()
    {
        var scene = new LawScene();
        var centre = new NumVector3(0, 4, 0);
        var turn = AboutZ(-90);
        foreach (var collider in DeclaredPhysics.Colliders(RuntimeTestServices.Bundle, new PartId("funnel")))
        {
            var p = collider.LocalPose.Translation;
            var q = collider.LocalPose.Rotation;
            scene.StaticHollow(collider.ShapeKind, centre + NumVector3.Transform(new(p.X, p.Y, p.Z), turn),
                turn * new NumQuaternion(q.X, q.Y, q.Z, q.W), collider.Radius,
                new(collider.HalfExtents.X, collider.HalfExtents.Y, collider.HalfExtents.Z), new(.15f, .1f, .3f, 0));
        }
        var ball = scene.Sphere(centre + new NumVector3(.6f, 1.2f, 0), .34f, 1, new(.55f, .1f, .3f, .035f),
            new(0, 0, 1.5f), default, .04f, -9.81f);
        var world = scene.Admit();
        double angularTravel = 0, previous = 0;
        var exited = false;
        world.Step(3 * world.TicksPerSecond, (_, state) =>
        {
            if (exited) return;
            var p = state[ball].Position - centre;
            var angle = Math.Atan2(p.Z, p.X);
            var delta = Math.Atan2(Math.Sin(angle - previous), Math.Cos(angle - previous));
            angularTravel += delta;
            previous = angle;
            if (p.Y < -.99f) { exited = true; return; }
            // Independent inner-wall segment in (rho,y): (.65,-.9)..(1.3,.9).
            // Distance to that finite segment includes each rim, not just centre containment.
            var rho = Math.Sqrt((double)p.X * p.X + (double)p.Z * p.Z);
            var t = Math.Clamp(((rho - .65) * .65 + (p.Y + .9) * 1.8) / (.65 * .65 + 1.8 * 1.8), 0, 1);
            var gap = Math.Sqrt(Math.Pow(rho - (.65 + .65 * t), 2) + Math.Pow(p.Y - (-.9 + 1.8 * t), 2));
            Assert.True(gap >= .34 - .05 * .34 - WorkshopPhysicsLawHollowTests.SurfaceError,
                $"sphere/wall clearance {gap} at {p}");
            if (p.Y is >= -.9f and <= .9f)
                Assert.True(rho < .65 + .65 * (p.Y + .9) / 1.8, "the sphere escaped through the wall");
        });
        Assert.True(exited);
        Assert.True(angularTravel > Math.PI / 4, $"angular travel {angularTravel} rad");
    }

}
