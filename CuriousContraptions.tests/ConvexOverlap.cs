using System.Numerics;

namespace CuriousContraptions.Tests;

/// <summary>A ball or a box where a run has put it.</summary>
internal readonly record struct ConvexSolid(bool IsBall, Vector3 At, Quaternion Turn, Vector3 Size)
{
    public Vector3 Axis(int i) => Vector3.Transform(i == 0 ? Vector3.UnitX : i == 1 ? Vector3.UnitY : Vector3.UnitZ, Turn);

    public float Reach(Vector3 direction) => IsBall ? Size.X
        : Size.X * MathF.Abs(Vector3.Dot(Axis(0), direction)) + Size.Y * MathF.Abs(Vector3.Dot(Axis(1), direction)) +
          Size.Z * MathF.Abs(Vector3.Dot(Axis(2), direction));

    /// <summary>Whether <paramref name="point"/> lies in the solid.</summary>
    public bool Holds(Vector3 point)
    {
        if (IsBall) return Vector3.Distance(point, At) < Size.X;
        var local = Vector3.Abs(Vector3.Transform(point - At, Quaternion.Conjugate(Turn)));
        return local.X < Size.X && local.Y < Size.Y && local.Z < Size.Z;
    }
}

/// <summary>How deep two solids are in each other: the shortest way (m) that would part them, by the separating axes of the two shapes.
/// Geometry only; it reads nothing of the engine's contacts.</summary>
internal static class ConvexOverlap
{
    /// <summary>The depth, zero or less when the solids are apart.</summary>
    public static float Depth(ConvexSolid a, ConvexSolid b)
    {
        if (a.IsBall && b.IsBall) return a.Size.X + b.Size.X - Vector3.Distance(a.At, b.At);
        if (a.IsBall) return BallInBox(a, b);
        if (b.IsBall) return BallInBox(b, a);
        var depth = float.PositiveInfinity;
        for (var i = 0; i < 3; i++)
        {
            depth = MathF.Min(depth, MathF.Min(Along(a, b, a.Axis(i)), Along(a, b, b.Axis(i))));
            for (var j = 0; j < 3; j++)
            {
                var edge = Vector3.Cross(a.Axis(i), b.Axis(j));
                // Two edges less than a hundredth of a radian from parallel give no axis of their own: the faces' axes part them.
                if (edge.LengthSquared() > 1e-4f) depth = MathF.Min(depth, Along(a, b, Vector3.Normalize(edge)));
            }
        }
        return depth;
    }

    private static float Along(ConvexSolid a, ConvexSolid b, Vector3 axis) =>
        a.Reach(axis) + b.Reach(axis) - MathF.Abs(Vector3.Dot(a.At - b.At, axis));

    private static float BallInBox(ConvexSolid ball, ConvexSolid box)
    {
        var local = Vector3.Transform(ball.At - box.At, Quaternion.Conjugate(box.Turn));
        var nearest = Vector3.Clamp(local, -box.Size, box.Size);
        if (local != nearest) return ball.Size.X - Vector3.Distance(local, nearest);
        var inside = box.Size - Vector3.Abs(local);
        return ball.Size.X + MathF.Min(inside.X, MathF.Min(inside.Y, inside.Z));
    }
}
