using System;
using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

/// <summary>Physics Core §7 Position: a body's position reaches ±<see cref="CanonicalBody.MaximumCell"/> cells along each axis. A body
/// that a substep would carry past that edge is held at it on that axis alone, and loses the outward part of its velocity there.</summary>
internal static class PositionEdge
{
    /// <summary>Holds a body just integrated over <paramref name="dt"/> at the edge it has passed, or on which it stands while it moves
    /// outwards (so far out a slow step is lost in f32), and records the movement it made as the substep's motion.
    /// <paramref name="offset"/> is its centre of mass from its origin; the body's recorded centre of mass is still the substep's
    /// first.</summary>
    public static void Limit(SimBody b, Vector3 offset, float dt)
    {
        var x = Limit(ref b.CellX, ref b.LocalX, b.MotionV.X);
        var y = Limit(ref b.CellY, ref b.LocalY, b.MotionV.Y);
        var z = Limit(ref b.CellZ, ref b.LocalZ, b.MotionV.Z);
        if (!x && !y && !z) return;
        b.Px = (b.CellX + b.LocalX) / 16f;
        b.Py = (b.CellY + b.LocalY) / 16f;
        b.Pz = (b.CellZ + b.LocalZ) / 16f;
        var made = (b.Position + offset - b.CentreOfMass) / dt;
        b.MotionV = WorkshopConstraintSolver.Clamped(new(x ? made.X : b.MotionV.X, y ? made.Y : b.MotionV.Y, z ? made.Z : b.MotionV.Z),
            WorkshopConstraintSolver.SpeedClamp);
    }

    /// <summary>The part of <paramref name="velocity"/> that a body where <paramref name="b"/> is can keep: none of it points out of the
    /// world from the edge.</summary>
    public static Vector3 Kept(SimBody b, Vector3 velocity) =>
        new(Kept(b.CellX, b.LocalX, velocity.X), Kept(b.CellY, b.LocalY, velocity.Y), Kept(b.CellZ, b.LocalZ, velocity.Z));

    // Cell and remainder are compared apart: their f32 sum rounds a body just past the edge onto it.
    private static bool Limit(ref int cell, ref float local, float velocity)
    {
        const int edge = CanonicalBody.MaximumCell;
        if (cell > edge || (cell == edge && (local > 0f || (local == 0f && velocity > 0f)))) cell = edge;
        else if (cell < -edge || (cell == -edge && (local < 0f || (local == 0f && velocity < 0f)))) cell = -edge;
        else return false;
        local = 0f;
        return true;
    }

    private static float Kept(int cell, float local, float velocity) =>
        local != 0f ? velocity
        : cell == CanonicalBody.MaximumCell ? MathF.Min(velocity, 0f)
        : cell == -CanonicalBody.MaximumCell ? MathF.Max(velocity, 0f)
        : velocity;
}
