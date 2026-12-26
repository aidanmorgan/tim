using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>A ball in a part with a chamber: what asking about it costs a Run, and whether a level launcher fires it.</summary>
public sealed class BallInHollowPartTests
{
    private static readonly GpuBodyId Part = new(1), Ball = new(2);
    private static readonly Vector3 PartAt = new(0f, 4f, 0f);

    /// <summary>The Tennis ball's smallest radius (m); a hole with less room than this takes no ball.</summary>
    private const float SmallestBall = .0625f;

    /// <summary>A spot on the middle line of a part's hole, relative to the part; <paramref name="Out"/> points out of the hole at its
    /// mouth and is zero elsewhere.</summary>
    private readonly record struct Spot(Vector3 At, Vector3 Out);

    /// <summary>Every catalogue part with a chamber, read from the parts' own declarations, so a new part is covered.</summary>
    public static TheoryData<PartId> PartsWithAChamber => new(TestBundle.Packages.Select(package => new PartId(package.Declaration.Metadata.Id))
        .Where(part => Compile(part, Quaternion.Identity, null).ChamberRegions.Length > 0));

    /// <summary>A ball in the hole of a part with a chamber, from loose to 2 % short of the hole's width, lying at five places along it
    /// or dropped into its upright mouth, takes at most 5,000 surface points in any tick to find what the chamber holds. One question
    /// that runs to its limit measures 16,384 points, and the Toy cannon needs 80. Defect: a ball near the end of a level launcher's
    /// chamber searched for over the whole surface in every tick → the Run falls behind.</summary>
    [Theory]
    [MemberData(nameof(PartsWithAChamber))]
    public void ABallInAChamberIsAskedAboutAtLittleCost(PartId part)
    {
        var laid = false;
        var dropped = false;
        var held = false;
        var counted = 0L;
        var solids = Solids(Compile(part, Quaternion.Identity, null));
        foreach (var spot in Spots(solids))
            foreach (var fit in new[] { .6f, .9f, .98f })
            {
                var radius = fit * Room(solids, spot.At);
                // A ball for the mouth starts just above it; a closed end, such as a barrel's breech, has no room there.
                var start = spot.At + (radius + .05f) * spot.Out;
                if (radius < SmallestBall || Room(solids, start) < radius) continue;
                var turn = spot.Out == Vector3.Zero ? Quaternion.Identity : Upright(spot.Out);
                dropped |= spot.Out != Vector3.Zero;
                var scene = Compile(part, turn, (PartAt + Vector3.Transform(start, turn), radius));
                laid |= spot.Out == Vector3.Zero;
                SpatialQueryTests.StepFixture(scene, 180, (tick, diagnostics, state) =>
                {
                    var points = diagnostics.RegionPoints;
                    counted += points;
                    Assert.True(points <= 5_000, $"{points} points in tick {tick}: radius {radius} m at {spot}");
                    foreach (var chamber in PhysicsGpuAbi.ReadChamberRegions(state.World)) held |= chamber.Candidate == Ball;
                });
            }
        Assert.True(laid && dropped, $"precondition: a ball lay in the part: {laid}, one was dropped into its mouth: {dropped}");
        Assert.True(held, "precondition: the chamber held a ball");
        Assert.True(counted > 0, "precondition: the question of what the chamber holds measured surface points");
    }

    /// <summary>A Domino or a Weight laid into a raised cannon's mouth comes to rest hanging out of it, with a part of it in the chamber.
    /// From 2 to 4 s, while it lies there, finding it takes at most 5,000 surface points in any tick. The angles are the barrel's rise in
    /// the bench's plane and its lean out of it. Defects: a thin overlap found only by dividing the whole surface (the Domino), and a
    /// body already found in the chamber asked about its trim ring 1 mm from the barrel's wall (the Weight) → the Run falls behind for
    /// as long as the body lies there. The few ticks in which it slides in are not covered.</summary>
    [Theory]
    [InlineData("domino", 30f, 0f, .9f)]
    [InlineData("weight", 30f, 0f, .5f)]
    [InlineData("weight", 30f, 15f, .5f)]
    public void ABodyThatHangsOutOfAChamberIsFoundAtLittleCost(string load, float rise, float lean, float along)
    {
        var turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitX, lean * MathF.PI / 180f) *
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, rise * MathF.PI / 180f));
        // A Weight lies with its axis along the barrel; a Domino's length already does.
        var lying = load == "weight" ? Quaternion.Normalize(turn * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f)) : turn;
        var at = PartAt + Vector3.Transform(new(along, .02f, .01f), turn);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new(new(1), WorkshopCadenceSettings.Default(),
            new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new("cannon"), Part, PartAt.X, PartAt.Y, PartAt.Z, turn.X, turn.Y, turn.Z, turn.W),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new(load), Ball, at.X, at.Y, at.Z, lying.X, lying.Y, lying.Z, lying.W))), new(1, 2));
        SpatialQueryTests.StepFixture(scene, 480, (tick, diagnostics, state) =>
        {
            if (tick <= 240) return;
            Assert.True(diagnostics.RegionPoints <= 5_000, $"{diagnostics.RegionPoints} points in tick {tick}");
            Assert.Equal(Ball, Assert.Single(PhysicsGpuAbi.ReadChamberRegions(state.World)).Candidate);
        });
    }

    public enum Lying { AgainstTheBreech, JustInsideTheMouth, JustOutsideTheMouth }

    /// <summary>A powered, level cannon is asked for a shot after 4 s by a clock. A ball that lies wholly inside its 1.1 m chamber,
    /// against the breech or with its front 5 mm short of the mouth, leaves the barrel; one whose front lies 10 mm out of the mouth is
    /// refused as unseated and stays where it is. The widths, 0.64 to 0.83 m, lie in the 0.6 to 0.84 m that the cannon takes. Defects:
    /// a cheaper question that answers wrongly → a loaded cannon that does not fire, or one that fires a ball lying in its mouth.</summary>
    [Theory]
    [InlineData("ball", .34f, Lying.AgainstTheBreech)]
    [InlineData("ball", .34f, Lying.JustInsideTheMouth)]
    [InlineData("ball", .34f, Lying.JustOutsideTheMouth)]
    [InlineData("cannonball", .32f, Lying.AgainstTheBreech)]
    [InlineData("cannonball", .32f, Lying.JustInsideTheMouth)]
    [InlineData("cannonball", .32f, Lying.JustOutsideTheMouth)]
    [InlineData("tennis", .415f, Lying.AgainstTheBreech)]
    [InlineData("tennis", .415f, Lying.JustInsideTheMouth)]
    [InlineData("tennis", .415f, Lying.JustOutsideTheMouth)]
    public async Task ALevelCannonFiresOnlyABallWhollyInItsChamber(string ball, float radius, Lying lying)
    {
        const float halfLength = .55f, bore = .48f, height = 1.6f;
        const int request = 4 * 120;
        var along = lying switch
        {
            Lying.AgainstTheBreech => radius + .002f - halfLength,
            Lying.JustInsideTheMouth => halfLength - .005f - radius,
            Lying.JustOutsideTheMouth => halfLength + .01f - radius,
            _ => throw new ArgumentOutOfRangeException(nameof(lying))
        };
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new("cannon"), new(1), 0f, height, 0f, 0f, 0f, 0f, 1f),
            BallOf(new(ball), new Vector3(along, height - bore + radius + .001f, 0f), radius),
            PlacedParts.Clock(new(3), -4f, 3f, -1f, 0f, 0f, 0f, 1f, 4f), PlacedParts.Battery(new(4), -4f, .6f, -3f)), Connections: new(
            new(new(4), new PortId("Supply"), new(1), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
            new(new(4), new PortId("Supply"), new(3), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
            new(new(3), new PortId("ActivationOut"), new(1), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)));
        await using var h = await WorkshopIntegrationHarness.Running(construction);
        await h.Advance(request - 1);
        Assert.Equal(along, Along(), .01f);
        Assert.Equal(lying == Lying.JustOutsideTheMouth ? ChamberPhase.Loading : ChamberPhase.Seated, h.Committed.ChamberRegions[0].Phase);
        await h.Advance(121);
        var launcher = h.Committed.FiniteWorkActuators[0];
        if (lying == Lying.JustOutsideTheMouth)
        {
            Assert.Equal((0u, FiniteWorkRequestResult.Unseated), (launcher.OccurrenceCount, launcher.LastResult));
            Assert.Equal(along, Along(), .01f);
        }
        else
        {
            Assert.Equal((1u, Ball), (launcher.OccurrenceCount, launcher.LastPayload));
            Assert.True(Along() > halfLength, $"{Along()} m along the barrel a second after the shot");
        }

        float Along()
        {
            Assert.True(h.Committed.Bodies.TryGet(Ball, out var body));
            return (body.Body.Cell.X + body.Body.Local.X) / 16f;
        }
    }

    private static IPhysicsSceneDeclaration Compile(PartId part, Quaternion turn, (Vector3 At, float Radius)? ball)
    {
        var placed = WorkshopInput.Generic(RuntimeTestServices.Bundle, part, Part, PartAt.X, PartAt.Y, PartAt.Z, turn.X, turn.Y, turn.Z, turn.W);
        return WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new(new(1), WorkshopCadenceSettings.Default(),
            ball is { } load ? new(placed, BallOf(new("tennis"), load.At, load.Radius)) : new(placed)), new(1, 2));
    }

    /// <summary>The ball at a place; only the Tennis ball's size is the player's to set.</summary>
    private static WorkshopGenericInstance BallOf(PartId ball, Vector3 at, float radius) => WorkshopInput.Generic(RuntimeTestServices.Bundle, ball, Ball,
        at.X, at.Y, at.Z, 0f, 0f, 0f, 1f, ball == new PartId("tennis")
            ? new InstanceParameterCollection([.. InstanceParameterCollection.Defaults(ball).Select(pair =>
                pair.Key == new ParameterId("radius") ? new KeyValuePair<ParameterId, float>(pair.Key, radius) : pair)])
            : null);

    /// <summary>The part's solids, placed relative to the part.</summary>
    private static List<HollowPartner> Solids(IPhysicsSceneDeclaration scene)
    {
        var bodies = new Dictionary<GpuBodyId, RigidBodyDeclaration>();
        foreach (var body in scene.Bodies) bodies.Add(body.Id, body);
        var solids = new List<HollowPartner>();
        foreach (var collider in scene.Colliders)
        {
            if (collider.Participation == CollisionParticipation.Disabled || !bodies.TryGetValue(collider.Body, out var body) || body.Owner != Part) continue;
            var carrier = Turn(body.Rotation);
            var own = Quaternion.Normalize(carrier * Turn(collider.Pose.Rotation));
            var offset = collider.Pose.Translation;
            var at = new Vector3(body.Cell.X + body.Local.X, body.Cell.Y + body.Local.Y, body.Cell.Z + body.Local.Z) / 16f - PartAt +
                Vector3.Transform(new(offset.X, offset.Y, offset.Z), carrier);
            solids.Add(new(collider.Shape, at, Vector3.Transform(Vector3.UnitX, own), Vector3.Transform(Vector3.UnitY, own),
                Vector3.Transform(Vector3.UnitZ, own), collider.Radius.Value, collider.HalfExtents.X, collider.HalfExtents.Y, collider.HalfExtents.Z));
        }
        return solids;
    }

    /// <summary>The radius of the largest ball about a point that stays clear of a part's solids.</summary>
    private static float Room(List<HollowPartner> solids, Vector3 at) =>
        solids.Min(solid => HollowContactQuery.SurfaceDistance(solid, at, out _, out _));

    /// <summary>The spots on the middle lines of a part's holes.</summary>
    private static IEnumerable<Spot> Spots(List<HollowPartner> solids) =>
        solids.Where(solid => ShapeRoutes.Row(solid.Shape).Hollow).SelectMany(MiddleLine);

    /// <summary>Five spots along a hollow solid's axis and its two mouths.</summary>
    private static IEnumerable<Spot> MiddleLine(HollowPartner solid)
    {
        foreach (var part in new[] { .05f, .25f, .5f, .75f, .95f }) yield return new(On(part), Vector3.Zero);
        yield return new(On(0f), -solid.U1);
        yield return new(On(1f), solid.U1);

        Vector3 On(float part) => solid.Position + (2f * part - 1f) * solid.Hy * solid.U1;
    }

    private static Quaternion Turn(CanonicalRotation rotation) => new(rotation.X, rotation.Y, rotation.Z, rotation.W);

    /// <summary>The turn that points a direction straight up.</summary>
    private static Quaternion Upright(Vector3 direction)
    {
        var axis = Vector3.Cross(direction, Vector3.UnitY);
        return axis.Length() > 1e-4f
            ? Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(direction.Y, -1f, 1f)))
            : direction.Y > 0f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
    }
}
