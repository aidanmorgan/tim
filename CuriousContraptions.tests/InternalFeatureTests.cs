using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>Two solids that lie flush form one surface: a ball that rolls over their joint must not catch on the edge inside it. The edge
/// contact goes only when a neighbour of the same surface holds the ball nearer (ENGINE-SPEED-1 asks for the neighbour first).</summary>
public sealed class InternalFeatureTests
{
    private const float Extent = .5f, Radius = .1f;

    /// <summary>What stands beside the solid whose edge the ball touches.</summary>
    public enum Beside { Nothing, FlushSolid, FlushSolidNoNearer, SolidBehindAGap, FlushSolidOfAMovingBody }

    private static SimBody Body(int slot, RigidMotionKind motion) => new()
    {
        BodySlot = slot, Id = (ulong)slot + 1, Motion = motion, Qw = 1, Mass = 1, InvMass = 1, Principal = Quaternion.Identity,
        Q0 = Quaternion.Identity, InvI = Vector3.One
    };

    private static SimCollider Box(int index, SimBody body, float x)
    {
        var box = new SimCollider
        {
            Index = index, Body = body, BodySlot = body.BodySlot, Shape = ColliderShapeKind.Box, Hx = Extent, Hy = Extent, Hz = Extent,
            Tx = x, Rq = Quaternion.Identity
        };
        WorkshopCollisionKernels.RefreshCollider(box);
        return box;
    }

    private static ContactManifold Touch(SimCollider ball, SimCollider box, Vector3 at, Vector3 normal, float gap)
    {
        var manifold = new ContactManifold();
        manifold.Points.Add(new()
        {
            A = ball.Body, B = box.Body, ColA = ball, ColB = box, Px = at.X, Py = at.Y, Pz = at.Z,
            Nx = normal.X, Ny = normal.Y, Nz = normal.Z, Gap = gap
        });
        return manifold;
    }

    [Theory]
    [InlineData(Beside.Nothing, false, true)]
    [InlineData(Beside.FlushSolid, false, false)]
    [InlineData(Beside.FlushSolid, true, false)]
    [InlineData(Beside.FlushSolidNoNearer, false, true)]
    [InlineData(Beside.SolidBehindAGap, false, true)]
    [InlineData(Beside.SolidBehindAGap, true, true)]
    [InlineData(Beside.FlushSolidOfAMovingBody, false, true)]
    public void AContactAtAnEdgeStaysUnlessANearerNeighbourMakesTheEdgeInternal(Beside beside, bool surfaceFirst, bool stays)
    {
        // The ball's lowest point is 2 cm to the left of the solid's edge at x = 0, on what stands beside it.
        var ballBody = Body(0, RigidMotionKind.Dynamic);
        ballBody.Px = -.02f; ballBody.Py = Extent + Radius;
        var ball = new SimCollider { Index = 0, Body = ballBody, Shape = ColliderShapeKind.Sphere, Radius = Radius, Rq = Quaternion.Identity };
        WorkshopCollisionKernels.RefreshCollider(ball);
        var solid = Box(1, Body(1, RigidMotionKind.Static), Extent);
        var edge = new Vector3(0, Extent, 0);
        var toBall = new Vector3(ballBody.Px, ballBody.Py, 0) - edge;
        var edgeGap = toBall.Length() - Radius;
        // A pair may name the surface first or the ball first; its normal points from the second to the first.
        ContactManifold Rest(SimCollider surface, Vector3 at, Vector3 normal, float gap) =>
            surfaceFirst ? Touch(surface, ball, at, -normal, gap) : Touch(ball, surface, at, normal, gap);
        var manifolds = new List<ContactManifold> { Rest(solid, edge, Vector3.Normalize(toBall), edgeGap) };
        if (beside != Beside.Nothing)
        {
            // 5 mm is five times the distance at which two surfaces still count as joined.
            var apart = beside == Beside.SolidBehindAGap ? .005f : 0f;
            var motion = beside == Beside.FlushSolidOfAMovingBody ? RigidMotionKind.Dynamic : RigidMotionKind.Static;
            var neighbour = Box(2, Body(2, motion), -Extent - apart);
            manifolds.Add(Rest(neighbour, new(ballBody.Px, Extent, 0), Vector3.UnitY, beside == Beside.FlushSolidNoNearer ? edgeGap : 0f));
        }
        var expected = manifolds.Count - (stays ? 0 : 1);
        var edgeContact = manifolds[0].Points[0];
        var contacts = manifolds.SelectMany(manifold => manifold.Points).ToList();

        WorkshopCollisionKernels.RemoveInternalFeatures(manifolds, contacts, new());

        Assert.Equal(expected, contacts.Count);
        Assert.Equal(stays, contacts.Contains(edgeContact));
    }

    /// <summary>One index serves every substep: what a crowded one left in it must not make neighbours in the next.</summary>
    [Fact]
    public void ALaterSubstepHasNoNeighbourOfAnEarlierOne()
    {
        var bodies = Enumerable.Range(0, 6).Select(slot => Body(slot, RigidMotionKind.Static)).ToArray();
        List<ContactManifold> Pairs(params (int A, int B)[] pairs) =>
            [.. pairs.Select(pair => Touch(Box(pair.A, bodies[pair.A], 0), Box(pair.B, bodies[pair.B], 0), default, Vector3.UnitY, 0f))];
        List<int> Of(ManifoldNeighbours index, int body)
        {
            var found = new List<int>();
            foreach (var manifold in index.Of(bodies[body])) found.Add(manifold);
            return found;
        }

        var neighbours = new ManifoldNeighbours();
        neighbours.Index(Pairs((0, 5), (1, 5), (2, 5), (0, 1)));
        Assert.Equal([0, 1, 2], Of(neighbours, 5).Order());
        Assert.Equal([0, 3], Of(neighbours, 0).Order());
        neighbours.Index(Pairs((0, 1)));
        Assert.Equal([0], Of(neighbours, 0));
        Assert.Empty(Of(neighbours, 5));
    }
}
