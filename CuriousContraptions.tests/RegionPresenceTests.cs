using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>Whether a body is in a chamber or a residence sensor's volume, through Runs: the answer a launcher and a goal act on, at
/// the region's boundary and at rest inside it.</summary>
public sealed class RegionPresenceTests
{
    public enum Region { Chamber, Sensor }

    /// <summary>A body 1 mm short of a region is not in it and one reaching 50 mm in is, level or tilted. Defects: a clearance that
    /// cannot be shown within the search's limit reported as presence → an empty launcher or goal reads occupied; an overlap missed →
    /// a loaded one reads empty.</summary>
    [Theory]
    [InlineData(Region.Chamber, ColliderShapeKind.Box, 0f)]
    [InlineData(Region.Chamber, ColliderShapeKind.Box, .3f)]
    [InlineData(Region.Chamber, ColliderShapeKind.Cylinder, 0f)]
    [InlineData(Region.Chamber, ColliderShapeKind.Cylinder, .3f)]
    [InlineData(Region.Sensor, ColliderShapeKind.Box, 0f)]
    [InlineData(Region.Sensor, ColliderShapeKind.Box, .3f)]
    [InlineData(Region.Sensor, ColliderShapeKind.Cylinder, 0f)]
    [InlineData(Region.Sensor, ColliderShapeKind.Cylinder, .3f)]
    public void ABodyIsInARegionOnlyWhenItReachesInside(Region region, ColliderShapeKind shape, float tilt)
    {
        Assert.False(Present(.001f));
        Assert.True(Present(-.05f));

        bool Present(float gap)
        {
            var scene = new LawScene(bench: false);
            var frame = scene.StaticBox(new(0f, 3f, 0f), new(.1f), colliderOffset: new(0f, -2f, 0f));
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, tilt);
            // A sensor of this size is admitted only with bodies up to 0.57 m across.
            const float half = .25f;
            // How far below its centre the turned body reaches.
            var reach = half * (MathF.Cos(tilt) + MathF.Sin(tilt));
            var at = new Vector3(.03f, 3f + .55f + gap + (tilt == 0f ? half : reach), 0f);
            var body = shape == ColliderShapeKind.Box
                ? scene.Box(at, new(half), 1f, LawMaterial.Domino, turn, gravity: 0f)
                : scene.Cylinder(at, half, half, 1f, LawMaterial.Domino, turn, gravity: 0f);
            GpuSensorId sensor = default;
            if (region == Region.Chamber) scene.FiniteWork(frame, body, 45f, 0f);
            else sensor = scene.Residence(frame, new(BodyTargetKind.AllDynamic, default), Vector3.Zero, new(-.48f, -.55f, -.48f),
                new(.48f, .55f, .48f), 2f, .02f, ResidenceOccupancy.ShapeOverlap);
            var end = scene.Admit().Step(1);
            return region == Region.Chamber
                ? Assert.Single(PhysicsGpuAbi.ReadChamberRegions(end.World)).Phase != ChamberPhase.Empty
                : end.Interactions.Capture(new(sensor, body)).Residence.Phase != ResidencePhase.Outside;
        }
    }

    /// <summary>A 1 m sensor counts a 0.57 m cube that reaches 20 mm in, and a scene with a 0.58 m cube is refused: dividing either
    /// surface to the 10 mm a sensor may miss would then take more points than one question has. Defect: such a pair admitted → a goal
    /// can miss a body that is plainly in it.</summary>
    [Theory]
    [InlineData(.285f, true)]
    [InlineData(.29f, false)]
    public void ASensorIsAdmittedOnlyWithBodiesItCanAnswerFor(float half, bool admitted)
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, -3f, 0f), new(.1f));
        var body = scene.Box(new(.5f + half - .02f, 3f, 0f), new(half), 1f, LawMaterial.Domino, gravity: 0f);
        var sensor = scene.Residence(frame, new(BodyTargetKind.AllDynamic, default), new(0f, 6f, 0f), new(-.5f), new(.5f), 2f, .02f,
            ResidenceOccupancy.ShapeOverlap);
        if (admitted)
            Assert.NotEqual(ResidencePhase.Outside, scene.Admit().Step(1).Interactions.Capture(new(sensor, body)).Residence.Phase);
        else
            Assert.Equal(AdmissionRefusal.ResidenceRegionTooLarge, Assert.Throws<AdmissionRefusedException>(() => scene.Admit()).Reason);
    }

    /// <summary>The same sensor counts a 0.57 m cube that also has a collider of 0.58 m which takes no part in contacts. Defect: a collider the
    /// sensor never asks about decides the size limit → a part it can answer for is refused.</summary>
    [Fact]
    public void AColliderThatTakesNoPartDoesNotDecideTheSensorsLimit()
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, -3f, 0f), new(.1f));
        var body = scene.Box(new(.765f, 3f, 0f), new(.285f), 1f, LawMaterial.Domino, gravity: 0f);
        scene.DisableCollision(scene.ChildCollider(body, ColliderShapeKind.Box, new(1f, 0f, 0f), 0f, new(.29f)));
        var sensor = scene.Residence(frame, new(BodyTargetKind.AllDynamic, default), new(0f, 6f, 0f), new(-.5f), new(.5f), 2f, .02f,
            ResidenceOccupancy.ShapeOverlap);
        Assert.NotEqual(ResidencePhase.Outside, scene.Admit().Step(1).Interactions.Capture(new(sensor, body)).Residence.Phase);
    }

    public enum Rest { AgainstTheWall, NearTheExit }

    /// <summary>A box and a cylinder at rest on a chamber's floor, against its wall or with their top 1 mm under its exit, read seated and
    /// clear in every tick of their second second, on under a quarter of a tick's worth of surface points, and are launched when asked.
    /// Defect: a question that stops at its limit for a body in contact → the loaded launcher refuses its shot.</summary>
    [Theory]
    [InlineData(ColliderShapeKind.Box, Rest.AgainstTheWall)]
    [InlineData(ColliderShapeKind.Box, Rest.NearTheExit)]
    [InlineData(ColliderShapeKind.Cylinder, Rest.AgainstTheWall)]
    [InlineData(ColliderShapeKind.Cylinder, Rest.NearTheExit)]
    public void ABodyAtRestInAChamberIsReadyAndFires(ColliderShapeKind shape, Rest rest)
    {
        const float half = .32f;
        const int release = 241;
        var height = rest == Rest.NearTheExit ? half + .0005f : .55f;
        var scene = new LawScene(bench: false);
        // The frame's floor lies at the region's lower end, and its wall's inner face at x = 0.45 m.
        var frame = scene.StaticBox(new(0f, 3f, 0f), new(.6f, .1f, .6f), colliderOffset: new(0f, -height - .1f, 0f));
        scene.ChildCollider(frame, ColliderShapeKind.Box, new(.5f, 0f, 0f), 0f, new(.05f, height, .5f));
        var at = new Vector3(rest == Rest.AgainstTheWall ? .45f - half - .001f : 0f, 3f - height + half + .001f, 0f);
        var drift = new Vector3(rest == Rest.AgainstTheWall ? .05f : 0f, 0f, 0f);
        var body = shape == ColliderShapeKind.Box
            ? scene.Box(at, new(half), 1f, LawMaterial.Domino, velocity: drift)
            : scene.Cylinder(at, half, half, 1f, LawMaterial.Domino, velocity: drift);
        // The allowance exceeds the 2 mm a resting contact may sink.
        var actuator = scene.FiniteWork(frame, body, 45f, 45f, regionHalfExtents: new(.6f, height, .6f), containmentAllowance: .005f);
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0f),
            new(new(1), frame, new(1), new(0, 0f), new(0f), ActivationCauseKind.Physical));
        WorkshopPhysicsEngine engine = null!;
        var end = scene.Admit().Step(release, (tick, state) =>
        {
            if (tick is <= 120 or release) return;
            Assert.Equal(ChamberPhase.Seated, Assert.Single(PhysicsGpuAbi.ReadChamberRegions(state.World)).Phase);
            Assert.Equal(FiniteWorkClearance.Clear, Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(state.World)).Clearance);
            var points = engine.RowDiagnostics.RegionPoints + engine.RowDiagnostics.ExitSweepPoints;
            Assert.True(points <= 10_000, $"tick {tick}: {points} points");
        }, supplied: true, prepare: e => engine = e, edit: (tick, _, inputs) => tick == release
            ? inputs with { PhysicalRequests = [new(PhysicalRequestTarget.ForActuator(actuator), PhysicalRequestOperation.Release, occurrence)] }
            : inputs);
        Assert.Equal(FiniteWorkRequestResult.Fired, Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(end.World)).LastResult);
        Assert.True(end[body].Velocity.Y > 1f);
    }
}
