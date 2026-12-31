using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>What the contact of a solid cylinder with a board says of the distance between them, against a distance worked out from the
/// two shapes alone: the nearest points of two convex solids are found by going back and forth between them, each time to the nearest
/// point of the other solid.</summary>
public sealed class CylinderDepthTests
{
    /// <summary>A board with straight edges, or a round one.</summary>
    public enum Board { Straight, Round }

    /// <summary>The search for the nearest point of an edge or a rim ends within a tenth of this, and it is a tenth of the penetration that the
    /// envelope allows for a moment (Physics Core §7).</summary>
    private const float Near = .0005f;
    private const float Margin = .004f;
    private const float HalfThickness = .03f;

    private static SimCollider Collider(int index, ColliderShapeKind kind, Vector3 at, Quaternion turn, float radius, Vector3 half)
    {
        var body = new SimBody
        {
            BodySlot = index, Id = (ulong)index + 1, Motion = index == 0 ? RigidMotionKind.Static : RigidMotionKind.Dynamic,
            Px = at.X, Py = at.Y, Pz = at.Z, Qx = turn.X, Qy = turn.Y, Qz = turn.Z, Qw = turn.W,
            Mass = 1, InvMass = 1, Principal = Quaternion.Identity, Q0 = turn, InvI = Vector3.One
        };
        var collider = new SimCollider
        {
            Index = index, Body = body, BodySlot = index, Shape = kind, Radius = radius, Hx = half.X, Hy = half.Y, Hz = half.Z,
            Rq = Quaternion.Identity
        };
        WorkshopCollisionKernels.RefreshCollider(collider);
        return collider;
    }

    private static SimCollider Make(Board board) => board == Board.Straight
        ? Collider(0, ColliderShapeKind.Box, Vector3.Zero, Quaternion.Identity, 0f, new(2f, HalfThickness, 1.5f))
        : Collider(0, ColliderShapeKind.Cylinder, Vector3.Zero, Quaternion.Identity, 2f, new(0f, HalfThickness, 0f));

    private static SimCollider Cylinder(Vector3 at, Quaternion turn, float radius, float half) =>
        Collider(1, ColliderShapeKind.Cylinder, at, turn, radius, new(0f, half, 0f));

    private static List<ContactPoint> Contacts(SimCollider board, SimCollider cylinder)
    {
        var contacts = new List<ContactPoint>();
        WorkshopCollisionKernels.GenerateManifold(board, cylinder, Margin, contacts);
        return contacts;
    }

    /// <summary>The point of the sphere, box or cylinder that is nearest p.</summary>
    private static Vector3 Nearest(SimCollider solid, Vector3 p)
    {
        var d = p - solid.Position;
        if (solid.Shape == ColliderShapeKind.Sphere) return solid.Position + MathF.Min(1f, solid.Radius / MathF.Max(d.Length(), 1e-9f)) * d;
        if (solid.Shape == ColliderShapeKind.Box)
            return solid.Position + Math.Clamp(Vector3.Dot(d, solid.U0), -solid.Hx, solid.Hx) * solid.U0 +
                Math.Clamp(Vector3.Dot(d, solid.U1), -solid.Hy, solid.Hy) * solid.U1 + Math.Clamp(Vector3.Dot(d, solid.U2), -solid.Hz, solid.Hz) * solid.U2;
        var y = Vector3.Dot(d, solid.U1);
        var radial = d - y * solid.U1;
        return solid.Position + Math.Clamp(y, -solid.Hy, solid.Hy) * solid.U1 + MathF.Min(1f, Round(solid) / MathF.Max(radial.Length(), 1e-9f)) * radial;
    }

    /// <summary>The outer radius; a ring's reaches to the outside of its tube.</summary>
    private static float Round(SimCollider solid) => solid.Shape == ColliderShapeKind.Torus ? solid.Radius + solid.Hy : solid.Radius;

    /// <summary>The way from the first solid to the second between their nearest points; its length is never less than the distance.</summary>
    private static Vector3 Between(SimCollider first, SimCollider second, int steps)
    {
        var (p, q) = (first.Position, first.Position);
        for (var i = 0; i < steps; i++)
        {
            q = Nearest(second, p);
            p = Nearest(first, q);
        }
        return q - p;
    }

    /// <summary>The distance of a solid from a convex one; a ring's is its nearest point's on the circle in its tube, less the tube.</summary>
    private static float Distance(SimCollider convex, SimCollider solid, int steps)
    {
        if (solid.Shape != ColliderShapeKind.Torus) return Between(convex, solid, steps).Length();
        return Enumerable.Range(0, 64).Min(i =>
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 64);
            var point = solid.Position + solid.Radius * (cos * solid.U0 + sin * solid.U2);
            return MathF.Max(0f, (point - Nearest(convex, point)).Length() - solid.Hy);
        });
    }

    /// <summary>The gap between the two solids as seen along a way; the distance is never less than this.</summary>
    private static float Seen(SimCollider first, SimCollider second, Vector3 way) => way.Length() < 1e-6f ? 0f
        : MathF.Max(0f, Vector3.Dot(second.Position - first.Position, way) / way.Length() - Extent(first, way / way.Length()) - Extent(second, way / way.Length()));

    /// <summary>The way from the board to the cylinder when it is found to 0.1 mm: the search is slow where two surfaces are nearly
    /// parallel, and such a cylinder is left out.</summary>
    private static bool Clear(SimCollider board, SimCollider cylinder, float least, out Vector3 way)
    {
        way = Between(board, cylinder, 3000);
        return way.Length() > least && way.Length() - Seen(board, cylinder, way) < Near / 5;
    }

    /// <summary>Cylinders like a Weight's body and its band, a rod and a coin, around the board's edge, turned every way.</summary>
    private static IEnumerable<(Vector3 At, Quaternion Turn, float Radius, float HalfLength)> Poses(Board board)
    {
        (float Radius, float HalfLength)[] sizes = [(.21f, .165f), (.21f, .015f), (.03f, .5f), (.3f, .01f)];
        var random = new Random(1);
        float Next(float from, float to) => from + (to - from) * random.NextSingle();
        for (var i = 0; i < 1200; i++)
        {
            var (radius, half) = sizes[i % sizes.Length];
            var turn = Quaternion.Normalize(new(Next(-1, 1), Next(-1, 1), Next(-1, 1), Next(-1, 1)));
            var angle = Next(0, 2 * MathF.PI);
            var rim = board == Board.Round ? 2f * new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) : new Vector3(2f, 0, Next(-1.6f, 1.6f));
            yield return (rim + new Vector3(Next(-.5f, .5f), Next(-.6f, .6f), Next(-.5f, .5f)), turn, radius, half);
        }
    }

    /// <summary>A Weight of 4 kg: its declared radius and half its height.</summary>
    private const float WeightRadius = .3516642f, WeightHalf = .2792627f;

    // Defect: rounding stores a unit axis a hair short, and the share of the radius in a cylinder's extent, taken as √(1 − t²), then reads
    // √(1.2e-7) r = 0.12 mm along the cylinder's own axis, where it is 0. The bound lies between 0 and that. Controls: across the axis the
    // extent is the radius, and at 45 degrees the two halves of it add up.
    [Fact]
    public void ACylinderReachesHalfItsLengthAlongItsOwnAxisHoweverTheAxisIsRounded()
    {
        const float bound = .00005f;
        var cylinder = Cylinder(Vector3.Zero, Quaternion.Identity, WeightRadius, WeightHalf);
        foreach (var length in new[] { 1f, MathF.BitDecrement(1f) })
        {
            cylinder.U1 = new(0f, length, 0f);
            Assert.InRange(WorkshopCollisionKernels.CylinderProjection(cylinder, Vector3.UnitY), WeightHalf - bound, WeightHalf + bound);
            Assert.InRange(WorkshopCollisionKernels.CylinderProjection(cylinder, cylinder.U1), WeightHalf - bound, WeightHalf + bound);
            Assert.InRange(WorkshopCollisionKernels.CylinderProjection(cylinder, Vector3.UnitX), WeightRadius - bound, WeightRadius + bound);
            var slanted = MathF.Sqrt(.5f) * (WeightRadius + WeightHalf);
            Assert.InRange(WorkshopCollisionKernels.CylinderProjection(cylinder, Vector3.Normalize(new(1f, 1f, 0f))), slanted - bound, slanted + bound);
        }
    }

    // Defect: a Weight that stands on another, 0.2 mm in it, and half beside it, is said to be 0.32 mm deep, and since no place of their
    // flat ends is that deep, a contact of their round sides is added, which pushes the two apart. Both are turned about their upright
    // axis by every third degree, because only some turns store an axis that is short. The bound on the depth lies inside that 0.12 mm.
    [Fact]
    public void AWeightStandingOnAnotherIsHeldUpAndNotPushedAside()
    {
        const float depth = .0002f, bound = .00005f;
        var wrong = new List<string>();
        for (var degrees = 0; degrees < 360; degrees += 3)
        {
            var lower = Collider(0, ColliderShapeKind.Cylinder, Vector3.Zero, PlayRun.Turn(Vector3.UnitY, degrees), WeightRadius, new(0f, WeightHalf, 0f));
            var upper = Cylinder(new(.4f, 2f * WeightHalf - depth, .4f), PlayRun.Turn(Vector3.UnitY, 7f * degrees), WeightRadius, WeightHalf);
            var contacts = Contacts(lower, upper);
            Assert.NotEmpty(contacts);
            wrong.AddRange(contacts.Where(contact => MathF.Abs(contact.Normal.Y) < .999f || MathF.Abs(contact.Gap + depth) > bound)
                .Select(contact => $"turned {degrees}: normal {contact.Normal}, {contact.Gap} m"));
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} contacts: {string.Join("; ", wrong.Take(5))}");
    }

    // Defect: a cylinder that is clear of a thin board is said to be deep in it, because its lowest point lies over the board's face, but
    // far below the board; it is pushed by nothing. Each cylinder is moved straight at the board until the distance is the one asked. At
    // 20 mm and 5 mm it has no contact, at 3 mm one that says 3 mm: the margin is 4 mm.
    [Theory]
    [InlineData(Board.Straight, .02f)]
    [InlineData(Board.Straight, .005f)]
    [InlineData(Board.Straight, .003f)]
    [InlineData(Board.Round, .02f)]
    [InlineData(Board.Round, .005f)]
    [InlineData(Board.Round, .003f)]
    public void ACylinderClearOfABoardIsNeverSaidToBeInIt(Board shape, float gap)
    {
        var board = Make(shape);
        var (seen, wrong) = (0, new List<string>());
        foreach (var (at, turn, radius, half) in Poses(shape))
        {
            if (!Clear(board, Cylinder(at, turn, radius, half), gap, out var way)) continue;
            var place = at - way + gap * Vector3.Normalize(way);
            var contacts = Contacts(board, Cylinder(place, turn, radius, half));
            seen++;
            var least = contacts.Count == 0 ? float.PositiveInfinity : contacts.Min(contact => contact.Gap);
            if (gap > Margin ? contacts.Count > 0 : MathF.Abs(least - gap) > Near) wrong.Add($"{radius} by {half} m at {place} turned {turn}: {least} m");
        }
        Assert.True(seen > 300, $"only {seen} cylinders are clear of the board");
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {seen}: {string.Join("; ", wrong.Take(5))}");
    }

    // Defect: a cylinder that has gone a little into the board's edge is thrown out as if it were deep in it. It is moved 3 mm past touching
    // along the shortest way, so 3 mm back frees it, and no contact may say more. A cylinder's rim that meets an edge is measured on a core
    // 1 mm smaller, which adds at most 0.3 mm.
    [Theory]
    [InlineData(Board.Straight)]
    [InlineData(Board.Round)]
    public void ACylinderALittleInABoardIsNotSaidToBeDeepInIt(Board shape)
    {
        const float depth = .003f;
        var board = Make(shape);
        var (seen, wrong) = (0, new List<string>());
        foreach (var (at, turn, radius, half) in Poses(shape))
        {
            if (!Clear(board, Cylinder(at, turn, radius, half), .001f, out var way)) continue;
            var place = at - way - depth * Vector3.Normalize(way);
            var contacts = Contacts(board, Cylinder(place, turn, radius, half));
            seen++;
            var least = contacts.Count == 0 ? float.PositiveInfinity : contacts.Min(contact => contact.Gap);
            if (least > 0f || least < -depth - Near) wrong.Add($"{radius} by {half} m at {place} turned {turn}: {least} m");
        }
        Assert.True(seen > 300, $"only {seen} cylinders are clear of the board");
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {seen}: {string.Join("; ", wrong.Take(5))}");
    }

    // Defect: the contact is lost where a cylinder really stands through a board, far from every edge. Moved along the contact's way by the
    // depth it says, the cylinder is free of the board. Upright, leaning, and leaning so far that its lowest point is beside the board.
    [Theory]
    [InlineData(Board.Straight, 0f, 0f)]
    [InlineData(Board.Straight, 0f, 30f)]
    [InlineData(Board.Straight, 1.6f, 50f)]
    [InlineData(Board.Round, 0f, 0f)]
    [InlineData(Board.Round, 0f, 30f)]
    [InlineData(Board.Round, 1.6f, 50f)]
    public void ACylinderThatStandsThroughABoardIsInContact(Board shape, float aside, float degrees)
    {
        var board = Make(shape);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, degrees * MathF.PI / 180);
        var at = new Vector3(aside, 0, 0) + Vector3.Transform(Vector3.UnitY, turn) * .15f;
        var contacts = Contacts(board, Cylinder(at, turn, .1f, .9f));
        Assert.NotEmpty(contacts);
        var deepest = contacts.MinBy(contact => contact.Gap)!;
        Assert.True(deepest.Gap < -HalfThickness, $"it is said to be {deepest.Gap} m from the board");
        var shortest = ShortestWayOut(Cylinder(at, turn, .1f, .9f), board);
        Assert.InRange(-deepest.Gap, shortest - Near, shortest * 1.05f);

        // Walked out in steps of 5 mm along the way that each contact says, it goes one way all the time and is free after that depth.
        var way = Vector3.Normalize(deepest.Normal) * MathF.Sign(Vector3.Dot(deepest.Normal, FromBoard(board, at, turn, deepest)));
        var walked = 0f;
        while (contacts.Count > 0 && contacts.Min(contact => contact.Gap) < -.005f && walked < 2f * shortest)
        {
            var next = contacts.MinBy(contact => contact.Gap)!;
            Assert.True(Vector3.Dot(next.Normal, deepest.Normal) > .9f, $"after {walked} m the way turns from {deepest.Normal} to {next.Normal}");
            at += .005f * way;
            walked += .005f;
            contacts = Contacts(board, Cylinder(at, turn, .1f, .9f));
        }
        Assert.InRange(walked, shortest - .02f, shortest * 1.05f);
    }

    // Defect: two cylinders stand through each other and no contact says so. A rod comes in through the curved side of a round board, a flat
    // or a tall one, and out of a flat end; its middle is beside the board and past the other end. In the third pose the rim of a wide disc
    // cuts a thin post between two of the places at which the rim is sampled. Each time the depth is 43 to 173 mm: moved by the depth
    // and the way that the contact says, the two are free but for a tenth of that depth.
    [Theory]
    [InlineData(1.271f, .051f, .021f, .298f, .19709292f, -.08313293f, -1.3210242f, .21449836f, .55454654f, .2574392f, .7617044f)]
    [InlineData(.518f, .13f, .027f, .656f, -.6295247f, .18791892f, .053791255f, 0f, 0f, .38268346f, .9238795f)]
    [InlineData(.052f, .898f, .461f, .031f, .002932366f, -.39560705f, -.084346354f, .59347206f, .6605135f, -.33916482f, -.31061247f)]
    public void ARodThroughTheSideAndAFlatEndIsInContact(float boardRadius, float boardHalf, float radius, float halfLength,
        float x, float y, float z, float turnX, float turnY, float turnZ, float turnW)
    {
        var board = Collider(0, ColliderShapeKind.Cylinder, Vector3.Zero, Quaternion.Identity, boardRadius, new(0f, boardHalf, 0f));
        var (at, turn) = (new Vector3(x, y, z), new Quaternion(turnX, turnY, turnZ, turnW));
        var shortest = ShortestWayOut(Cylinder(at, turn, radius, halfLength), board);
        Assert.True(shortest > .04f, $"the two are only {shortest} m in each other");
        var contacts = Contacts(board, Cylinder(at, turn, radius, halfLength));
        Assert.NotEmpty(contacts);
        var deepest = contacts.MinBy(contact => contact.Gap)!;
        // The contact's way leads from the cylinder to the board, which comes first in the pair.
        var left = ShortestWayOut(Cylinder(at + deepest.Gap * deepest.Normal, turn, radius, halfLength), board);
        Assert.True(left < .1f * shortest, $"{deepest.Gap} m along {deepest.Normal} leaves {left} m of {shortest} m");
    }

    // Defect: a cylinder whose rim is cut by a board's edge is pushed back in by the next contact, or sent the long way. It leans by 0 to 90
    // degrees, turned round the upright, and has gone in from below, level and above. In steps of at most 2 mm along the way that each contact
    // says, it comes free. No step turns back on the one before: the flat end and the side are at right angles. It takes no more than twice the
    // shortest way: one stretch along each of the two, neither longer than that. Up to 50 mm for a Weight's body; for thin discs up to three
    // quarters of half their thickness, since past the middle of a disc the other end is nearer to the edge. It is free when it is in by less
    // than the 2 mm of the shallowest start; a rim that meets an edge is measured on a core 1 mm smaller.
    [Theory]
    [InlineData(.21f, .165f, .05f)]
    [InlineData(.21f, .015f, .011f)]
    [InlineData(.3f, .01f, .0075f)]
    public void ACylinderCutByAnEdgeLeavesWithoutTurningBack(float radius, float halfLength, float deepest)
    {
        const float least = .002f;
        var board = Make(Board.Straight);
        var (seen, wrong) = (0, new List<string>());
        for (var pose = 0; pose < 7 * 3 * 5; pose++)
        {
            var (lean, round, from) = (pose % 7 * 15f, new[] { 0f, 35f, 80f }[pose / 7 % 3], pose / 21 * 30f - 60f);
            var turn = About(Vector3.UnitY, round) * About(Vector3.UnitZ, lean);
            var start = new Vector3(2f, 0f, 0f) + Vector3.Transform(Vector3.UnitX, About(Vector3.UnitZ, from));
            if (!Clear(board, Cylinder(start, turn, radius, halfLength), .001f, out var way)) continue;
            foreach (var depth in new[] { .003f, .006f, .01f, .02f, .03f, .05f })
            {
                var at = start - way - depth * Vector3.Normalize(way);
                var shortest = ShortestWayOut(Cylinder(at, turn, radius, halfLength), board);
                if (shortest < least || shortest > deepest) continue;
                seen++;
                var (walked, straightest, last) = (0f, 1f, Vector3.Zero);
                var contacts = Contacts(board, Cylinder(at, turn, radius, halfLength));
                while (contacts.Count > 0 && contacts.Min(contact => contact.Gap) < -Near / 5 && walked < 3f * shortest)
                {
                    var next = contacts.MinBy(contact => contact.Gap)!;
                    if (last != Vector3.Zero) straightest = MathF.Min(straightest, Vector3.Dot(last, next.Normal));
                    last = next.Normal;
                    var step = MathF.Min(.002f, -next.Gap);
                    at += step * last;
                    walked += step;
                    contacts = Contacts(board, Cylinder(at, turn, radius, halfLength));
                }
                var left = ShortestWayOut(Cylinder(at, turn, radius, halfLength), board);
                if (straightest < -.02f || walked > 2f * shortest + Near || left > least)
                    wrong.Add($"leaning {lean}, turned {round}, from {from}, {shortest} m in: walked {walked} m, turned {straightest}, {left} m left");
            }
        }
        Assert.True(seen > 100, $"only {seen} cylinders are cut by the edge");
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {seen}: {string.Join("; ", wrong.Take(8))}");
    }

    private static Quaternion About(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180);

    /// <summary>The way along the contact's normal that lessens its depth.</summary>
    private static Vector3 FromBoard(SimCollider board, Vector3 at, Quaternion turn, ContactPoint contact) =>
        Contacts(board, Cylinder(at + .005f * contact.Normal, turn, .1f, .9f)).Min(point => point.Gap) > contact.Gap ? contact.Normal : -contact.Normal;

    /// <summary>The shortest way that frees two solids that meet: the least by which their extents overlap, over directions spread evenly
    /// and at right angles to each straight line of the two, and then ever closer round the best of each kind, since a board of 2 m turns a
    /// hundredth of a degree into 0.3 mm: a direction that is a little off can look worse than one of another kind.</summary>
    private static float ShortestWayOut(SimCollider first, SimCollider second)
    {
        const int count = 10_000;
        var (least, best) = (float.PositiveInfinity, Vector3.UnitY);
        void Refine()
        {
            for (var near = .02f; near > 1e-6f; near *= .7f)
                for (var i = 0; i < count; i += 100) Try(Vector3.Normalize(best + near * Spread(i)));
        }
        void Try(Vector3 way)
        {
            var overlap = Extent(first, way) + Extent(second, way) - Vector3.Dot(first.Position - second.Position, way);
            if (overlap < least) (least, best) = (overlap, way);
        }
        Vector3 Spread(int i)
        {
            var y = 1f - 2f * i / (count - 1);
            var level = MathF.Sqrt(MathF.Max(0f, 1f - y * y));
            return new(level * MathF.Cos(i * 2.39996323f), y, level * MathF.Sin(i * 2.39996323f));
        }
        for (var i = 0; i < count; i++) Try(Spread(i));
        Refine();
        var shortest = least;
        foreach (var line in new[] { first.U0, first.U1, first.U2, second.U0, second.U1, second.U2 })
        {
            least = float.PositiveInfinity;
            Try(line);
            Try(-line);
            Refine();
            shortest = MathF.Min(shortest, least);
            least = float.PositiveInfinity;
            var across = Vector3.Normalize(Vector3.Cross(line, MathF.Abs(line.X) < .7f ? Vector3.UnitX : Vector3.UnitY));
            for (var i = 0; i < 1440; i++) Try(Vector3.Transform(across, Quaternion.CreateFromAxisAngle(line, i * MathF.Tau / 1440)));
            Refine();
            shortest = MathF.Min(shortest, least);
        }
        return shortest;
    }

    /// <summary>How far a solid reaches from its middle in a direction.</summary>
    private static float Extent(SimCollider solid, Vector3 way)
    {
        var along = MathF.Abs(Vector3.Dot(way, solid.U1));
        return solid.Shape == ColliderShapeKind.Box
            ? solid.Hx * MathF.Abs(Vector3.Dot(way, solid.U0)) + solid.Hy * along + solid.Hz * MathF.Abs(Vector3.Dot(way, solid.U2))
            : solid.Hy * along + Round(solid) * MathF.Sqrt(MathF.Max(0f, 1f - along * along));
    }

    private static SimBody Moved(LawBody body) => new()
    {
        Id = 1, Motion = RigidMotionKind.Dynamic, Px = body.Position.X, Py = body.Position.Y, Pz = body.Position.Z,
        Qx = body.Rotation.X, Qy = body.Rotation.Y, Qz = body.Rotation.Z, Qw = body.Rotation.W
    };

    // Defect: a Weight that tips over the edge of the bench is jerked by a contact with nothing. Between two ticks it can have touched the bench
    // only if the fastest point of one of its solids can go from its first distance to the bench and out to its second one. In the other ticks
    // only its weight acts: the change of its speed is gravity's to 0.02 m/s, several times what the air takes from it in a tick; the jerk is
    // 0.1 to 0.6 m/s. Control: the Weights do meet the bench, where their speed changes by more.
    [Fact]
    public void AWeightThatTipsOverTheEdgeOfTheBenchIsMovedOnlyByWhatItTouches()
    {
        const int drops = 400;
        var (free, touched, jerks) = (0, 0, new List<string>());
        for (var drop = 0; drop < drops; drop++)
        {
            var random = new Random(drop);
            float Next(float from, float to) => from + (to - from) * random.NextSingle();
            var at = new Vector3(Next(8f, 8.8f), Next(-.2f, 1.5f), Next(-4f, 4f));
            var turn = PlayRun.Turn(Vector3.UnitY, Next(0, 360));
            var push = new Vector3(Next(-1, 2), Next(-3, 0), Next(-1, 1));
            var construction = PlayRun.Scene(PlayRun.Part("weight", 1, at, turn));
            var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
            var solids = scene.Colliders.ToArray();
            var mass = scene.Bodies.ToArray().Single(body => body.Id == new GpuBodyId(1)).MassProperties.LocalCentreOfMass;
            var middle = new Vector3(mass.X, mass.Y, mass.Z);
            var weight = solids.Where(solid => solid.Body == new GpuBodyId(1)).ToArray();
            var bench = solids.Where(solid => solid.Body != new GpuBodyId(1))
                .Select(solid => InitialOverlapAdmission.Pose(new() { Id = 2, Motion = RigidMotionKind.Static, Qw = 1 }, solid)).ToArray();
            // Whether a solid of the Weight can have been at the bench between two ticks. A short search finds most of those that were.
            bool Reached(LawBody before, LawBody now, int steps) => weight.Any(solid =>
            {
                var (first, second) = (InitialOverlapAdmission.Pose(Moved(before), solid), InitialOverlapAdmission.Pose(Moved(now), solid));
                var arm = (first.Position - before.Position - Vector3.Transform(middle, before.Rotation)).Length() + MathF.Sqrt(Round(first) * Round(first) + first.Hy * first.Hy);
                var way = (MathF.Max(before.Velocity.Length(), now.Velocity.Length()) + arm * MathF.Max(before.Angular.Length(), now.Angular.Length()) + .1f) / PlayRun.Hz;
                return bench.Any(theirs =>
                {
                    var (from, to) = (Distance(theirs, first, steps), Distance(theirs, second, steps));
                    return MathF.Min(from, to) <= 2 * Margin || from + to <= way + 2 * Margin;
                });
            });
            var (speed, last) = (push, default(LawBody?));
            PlayRun.Thrown(construction, (1, push)).Step(PlayRun.Hz * 3 / 2, (tick, state) =>
            {
                var now = state[new(1)];
                var change = (now.Velocity - speed + Vector3.UnitY * (9.81f / PlayRun.Hz)).Length();
                if (last is { } before && change > .02f)
                {
                    if (Reached(before, now, 100) || Reached(before, now, 10_000)) touched++;
                    else jerks.Add($"drop {drop} tick {tick}: {change} m/s at {now.Position}");
                }
                else free++;
                (speed, last) = (now.Velocity, now);
            });
        }
        Assert.True(free > 20 * drops && touched > drops, $"{free} ticks with gravity alone, {touched} with a touch");
        Assert.True(jerks.Count == 0, $"{jerks.Count} jerks: {string.Join("; ", jerks.Take(40))}");
    }
}
