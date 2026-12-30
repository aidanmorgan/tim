using System;
using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

/// <summary>Physics Core §7 Position: a body's position reaches ±<see cref="CanonicalBody.MaximumCell"/> cells along each axis. A body
/// that a substep would carry past that edge is held at it on that axis alone, and loses the outward part of its velocity there. While
/// the edge holds it, the rest of its velocity and all of its spin fade by <see cref="FadeSeconds"/>: nothing else out there would ever
/// stop it.</summary>
internal static class PositionEdge
{
    /// <summary>The time in which the velocity and the spin of a held body fall to 1/e.</summary>
    private const float FadeSeconds = .5f;

    /// <summary>Holds a body just integrated over <paramref name="dt"/> at the edge it has passed, or on which it stands while it moves
    /// outwards (so far out a slow step is lost in f32), and records the movement it made as the substep's motion.
    /// <paramref name="offset"/> is its centre of mass from its origin; the body's recorded centre of mass is still the substep's
    /// first. Returns whether the edge holds the body in this substep.</summary>
    public static bool Limit(SimBody b, Vector3 offset, float dt)
    {
        var x = Limit(ref b.CellX, ref b.LocalX, b.MotionV.X);
        var y = Limit(ref b.CellY, ref b.LocalY, b.MotionV.Y);
        var z = Limit(ref b.CellZ, ref b.LocalZ, b.MotionV.Z);
        if (!x && !y && !z) return false;
        b.Px = (b.CellX + b.LocalX) / 16f;
        b.Py = (b.CellY + b.LocalY) / 16f;
        b.Pz = (b.CellZ + b.LocalZ) / 16f;
        var made = (b.Position + offset - b.CentreOfMass) / dt;
        b.MotionV = WorkshopConstraintSolver.Clamped(new(x ? made.X : b.MotionV.X, y ? made.Y : b.MotionV.Y, z ? made.Z : b.MotionV.Z),
            WorkshopConstraintSolver.SpeedClamp);
        return true;
    }

    /// <summary>The part of <paramref name="velocity"/> and <paramref name="spin"/> that <paramref name="b"/> keeps where it is: no
    /// velocity points out of the world from the edge, and both fade while the edge holds the body.</summary>
    public static (Vector3 Velocity, Vector3 Spin) Kept(SimBody b, Vector3 velocity, Vector3 spin, float dt)
    {
        var inside = new Vector3(Kept(b.CellX, b.LocalX, velocity.X), Kept(b.CellY, b.LocalY, velocity.Y), Kept(b.CellZ, b.LocalZ, velocity.Z));
        if (!b.HeldAtEdge) return (inside, spin);
        var left = MathF.Exp(-dt / FadeSeconds);
        return (inside * left, spin * left);
    }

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
