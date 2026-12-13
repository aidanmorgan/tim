using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>Euler's gyroscopic term (Physics Core §5.4), applied by L7 to every dynamic body, contacting or free: the body turns by its
/// midpoint spin ω + ½h·ω̇ (<see cref="Turn"/>), ω̇ = I⁻¹(Iω × ω) the free-rotation (Euler) rate at the substep's start inertia (torques
/// act through the rows, so ω̇ is the gyroscopic term only); then, once its orientation is integrated, the momentum carry
/// (<see cref="Carry"/>): its world angular momentum L = I(q₀)·ω, ω its solved angular velocity and I(q₀) its world inertia at the
/// substep's start orientation (the inertia the rows were solved with), is carried unchanged to the integrated orientation q₁, and ω is
/// recomputed from L with the inertia there, ω' = I(q₁)⁻¹·L; were that to raise the rotational kinetic energy ½ω'·L above its value
/// before the carry, ½ω·L, ω' is scaled back to it, so the carry never adds rotational energy. The midpoint turn keeps the carry's
/// energy change third order in h·|ω|, so the clamp seldom acts and |L| is kept: a free body keeps its angular momentum, not ω (a rolling
/// ring precesses and stays upright above its critical speed; an intermediate-axis spin flips), and a tumbling body keeps its spin. A
/// body with an infinite principal moment about any axis (a zero inverse moment) keeps its ω: Euler's law has no finite gyroscopic
/// torque there.</summary>
internal static class GyroscopicStep
{
    /// <summary>The spin the body turns by over a substep of <paramref name="step"/> s: ω + ½h·ω̇, ω̇ = I⁻¹(Iω × ω) in the principal frame
    /// <paramref name="frame"/> (orientation times principal frame, at the substep's start).</summary>
    public static Vector3 Turn(Vector3 spin, Quaternion frame, Vector3 inverseMoments, float step)
    {
        if (inverseMoments.X <= 0f || inverseMoments.Y <= 0f || inverseMoments.Z <= 0f) return spin;
        var w = Rotate(spin, Quaternion.Conjugate(frame));
        var momentum = new Vector3(w.X / inverseMoments.X, w.Y / inverseMoments.Y, w.Z / inverseMoments.Z);
        var rate = inverseMoments * Vector3.Cross(momentum, w);
        return spin + Rotate(.5f * step * rate, frame);
    }

    /// <summary>The spin L7 commits after the momentum carry: <see cref="Carry"/>, then held to the spin clamp
    /// <paramref name="spinClamp"/> by the one clamp rule (Physics Core §7 Max Speeds), which commits a non-finite spin as zero, since a
    /// carried spin can move towards a smaller principal moment.</summary>
    public static Vector3 CarryWithinClamp(Vector3 spin, Quaternion start, Quaternion end, Vector3 inverseMoments, float spinClamp) =>
        WorkshopConstraintSolver.Clamped(Carry(spin, start, end, inverseMoments), spinClamp);

    /// <summary>The body's world angular velocity carried from principal frame <paramref name="start"/> (orientation times principal
    /// frame, at the substep's start) to <paramref name="end"/> (the same after integration).</summary>
    public static Vector3 Carry(Vector3 spin, Quaternion start, Quaternion end, Vector3 inverseMoments)
    {
        if (inverseMoments.X <= 0f || inverseMoments.Y <= 0f || inverseMoments.Z <= 0f) return spin;
        // An isotropic body's inertia is the same at every orientation, so the carry's value is ω itself: returned exactly, not through
        // the rotations' rounding, which would otherwise wander a ball's spin by an ulp a substep.
        if (inverseMoments.X == inverseMoments.Y && inverseMoments.Y == inverseMoments.Z) return spin;
        var w = Rotate(spin, Quaternion.Conjugate(start));
        var momentum = new Vector3(w.X / inverseMoments.X, w.Y / inverseMoments.Y, w.Z / inverseMoments.Z);
        var energy = Vector3.Dot(w, momentum);
        if (!(energy > 0f) || !float.IsFinite(energy)) return spin;
        // The world momentum in the end frame's principal coordinates, and the spin it gives there.
        var relative = Quaternion.Multiply(Quaternion.Conjugate(end), start);
        var carried = Rotate(momentum, relative);
        var next = inverseMoments * carried;
        var nextEnergy = Vector3.Dot(next, carried);
        if (nextEnergy > energy) next *= MathF.Sqrt(energy / nextEnergy);
        // Only the change is rotated to world axes, so a body whose momentum is parallel to its spin (an isotropic body, or a spin about
        // a principal axis, turned about that axis) keeps its world ω rather than picking up the round trip's rounding every substep.
        return spin + Rotate(next - Rotate(spin, Quaternion.Conjugate(end)), end);
    }

    /// <summary>The unit quaternion <paramref name="q"/> applied to <paramref name="v"/> as v + w·t + u × t, t = 2u × v (u its vector
    /// part, w its scalar part): linear and homogeneous in v, so a zero change rotates to exactly zero. The library's
    /// <c>Vector3.Transform</c> does not have that property (it returns a component of a few 10⁻⁹ for a zero vector), and that
    /// rounding, added every substep, spun a body that has no gyroscopic torque.</summary>
    private static Vector3 Rotate(Vector3 v, Quaternion q)
    {
        var u = new Vector3(q.X, q.Y, q.Z);
        var t = 2f * Vector3.Cross(u, v);
        return v + q.W * t + Vector3.Cross(u, t);
    }
}
