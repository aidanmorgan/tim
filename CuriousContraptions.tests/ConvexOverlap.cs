using System.Numerics;

namespace CuriousContraptions.Tests;

/// <summary>The shapes of the solids a random machine holds.</summary>
internal enum SolidShape { Ball, Box, Cylinder }

/// <summary>A solid where a run has put it. <paramref name="Size"/> is a box's half extents, a ball's radius in X, a cylinder's radius in X and
/// Z and its half length, along its own Y, in Y.</summary>
internal readonly record struct ConvexSolid(SolidShape Shape, Vector3 At, Quaternion Turn, Vector3 Size)
{
    public Vector3 Axis(int i) => Vector3.Transform(i == 0 ? Vector3.UnitX : i == 1 ? Vector3.UnitY : Vector3.UnitZ, Turn);

    public Vector3 Local(Vector3 point) => Vector3.Transform(point - At, Quaternion.Conjugate(Turn));

    /// <summary>How far the solid reaches from its middle along a unit direction.</summary>
    public float Reach(Vector3 direction)
    {
        if (Shape == SolidShape.Ball) return Size.X;
        var local = Vector3.Abs(Vector3.Transform(direction, Quaternion.Conjugate(Turn)));
        return Shape == SolidShape.Box ? Vector3.Dot(Size, local)
            : Size.X * MathF.Sqrt(local.X * local.X + local.Z * local.Z) + Size.Y * local.Y;
    }

    /// <summary>Whether <paramref name="point"/> lies in the solid.</summary>
    public bool Holds(Vector3 point)
    {
        if (Shape == SolidShape.Ball) return Vector3.Distance(point, At) < Size.X;
        var local = Vector3.Abs(Local(point));
        return Shape == SolidShape.Box ? local.X < Size.X && local.Y < Size.Y && local.Z < Size.Z
            : local.Y < Size.Y && local.X * local.X + local.Z * local.Z < Size.X * Size.X;
    }
}

/// <summary>How deep two solids are in each other: the shortest way (m) that would part them. Geometry only; it reads nothing of the
/// engine's contacts.</summary>
internal static class ConvexOverlap
{
    /// <summary>The depth, zero or less when the solids are apart.</summary>
    public static float Depth(ConvexSolid a, ConvexSolid b)
    {
        if (a.Shape == SolidShape.Ball && b.Shape == SolidShape.Ball) return a.Size.X + b.Size.X - Vector3.Distance(a.At, b.At);
        if (a.Shape == SolidShape.Ball) return BallIn(a, b);
        if (b.Shape == SolidShape.Ball) return BallIn(b, a);
        var ways = Ways(a, b);
        if (a.Shape == SolidShape.Box && b.Shape == SolidShape.Box) return ways.Min(way => Along(a, b, way));
        // The round side of a cylinder gives no list of axes that is complete: the best of the listed ones are turned on until none near
        // them is shorter.
        return ways.OrderBy(way => Along(a, b, way)).Take(4).Min(way => Shortest(a, b, way));
    }

    /// <summary>The axes of both solids, the crosses of each pair and the line of their middles. For two boxes they are all that can part
    /// them.</summary>
    private static List<Vector3> Ways(ConvexSolid a, ConvexSolid b)
    {
        var ways = new List<Vector3>();
        for (var i = 0; i < 3; i++)
        {
            ways.Add(a.Axis(i)); ways.Add(b.Axis(i));
            for (var j = 0; j < 3; j++)
            {
                var edge = Vector3.Cross(a.Axis(i), b.Axis(j));
                // Two edges less than a hundredth of a radian from parallel give no axis of their own: the faces' axes part them.
                if (edge.LengthSquared() > 1e-4f) ways.Add(Vector3.Normalize(edge));
            }
        }
        foreach (var (one, other) in new[] { (a, b), (b, a) })
        {
            if (one.Shape != SolidShape.Cylinder) continue;
            var across = other.At - one.At; across -= Vector3.Dot(across, one.Axis(1)) * one.Axis(1);
            if (across.LengthSquared() > 1e-8f) ways.Add(Vector3.Normalize(across));
            if (other.Shape != SolidShape.Box) continue;
            for (var i = 0; i < 3; i++)
            {
                var side = other.Axis(i) - Vector3.Dot(other.Axis(i), one.Axis(1)) * one.Axis(1);
                if (side.LengthSquared() > 1e-4f) ways.Add(Vector3.Normalize(side));
            }
        }
        return ways;
    }

    private static float Shortest(ConvexSolid a, ConvexSolid b, Vector3 way)
    {
        var depth = Along(a, b, way);
        // Down to a ten-thousandth of a radian: 0.03 mm at 0.3 m.
        for (var step = .2f; step > 1e-4f;)
        {
            var across = Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.X) < .7f ? Vector3.UnitX : Vector3.UnitY));
            var up = Vector3.Cross(way, across);
            var (found, least) = (way, depth);
            for (var i = 0; i < 16; i++)
            {
                var (sin, cos) = MathF.SinCos(i * MathF.PI / 8f);
                var turned = Vector3.Normalize(way + step * (cos * across + sin * up));
                var along = Along(a, b, turned);
                if (along < least) (found, least) = (turned, along);
            }
            if (least < depth) (way, depth) = (found, least); else step *= .5f;
        }
        return depth;
    }

    private static float Along(ConvexSolid a, ConvexSolid b, Vector3 way) =>
        a.Reach(way) + b.Reach(way) - MathF.Abs(Vector3.Dot(a.At - b.At, way));

    private static float BallIn(ConvexSolid ball, ConvexSolid solid)
    {
        var local = solid.Local(ball.At);
        if (solid.Shape == SolidShape.Cylinder) local = new(MathF.Sqrt(local.X * local.X + local.Z * local.Z), local.Y, 0f);
        var nearest = Vector3.Clamp(local, -solid.Size, solid.Size);
        if (local != nearest) return ball.Size.X - Vector3.Distance(local, nearest);
        var inside = solid.Size - Vector3.Abs(local);
        return ball.Size.X + MathF.Min(inside.X, MathF.Min(inside.Y, inside.Z));
    }
}
