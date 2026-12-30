using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>The sweep's projection of a friction patch (Solver Annex, method step 2): the exact minimiser of a block of up to three
/// rows inside its Coulomb ball ‖λ‖ ≤ capacity. A cyclic-Jacobi diagonalisation of the block's symmetric 3 × 3 mobility, then
/// Newton steps on the trust-region multiplier that brings an outside point onto the ball.</summary>
internal static class CoulombProjection
{
    /// <summary>Diagonalises the symmetric PSD <paramref name="mass"/> (row-major 3 × 3): eigenvectors as columns of
    /// <paramref name="eigenvectors"/>, eigenvalues clamped at 0. Twelve sweeps bound the work, which ends with the first sweep that
    /// clears nothing: a rotation stops below one f32 relative epsilon of the two diagonals. Non-positive eigenvalues are the numerical nullspace, never a different friction law.</summary>
    public static void Diagonalize(ReadOnlySpan<float> mass, Span<float> eigenvectors, Span<float> eigenvalues)
    {
        Span<float> a = stackalloc float[9];
        mass[..9].CopyTo(a);
        var q = eigenvectors;
        q[..9].Clear();
        q[0] = q[4] = q[8] = 1f;
        for (var sweep = 0; sweep < 12; sweep++)
            if (!(Rotate(a, q, 0, 1) | Rotate(a, q, 0, 2) | Rotate(a, q, 1, 2))) break;
        for (var i = 0; i < 3; i++) eigenvalues[i] = MathF.Max(0f, a[i * 3 + i]);
    }

    /// <summary>Clears the mass between rows i and j; returns whether there was any to clear.</summary>
    private static bool Rotate(Span<float> a, Span<float> q, int i, int j)
    {
        var off = a[i * 3 + j];
        const float epsilon = 1.1920929e-7f;
        if (off * off <= epsilon * epsilon * MathF.Abs(a[i * 3 + i] * a[j * 3 + j])) return false;
        var gap = a[j * 3 + j] - a[i * 3 + i];
        var scale = MathF.Max(MathF.Abs(gap), MathF.Abs(2f * off));
        var g = gap / scale;
        var o = 2f * off / scale;
        var tangent = o / (g + MathF.CopySign(MathF.Sqrt(g * g + o * o), g));
        var cos = 1f / MathF.Sqrt(1f + tangent * tangent);
        var sin = tangent * cos;
        for (var k = 0; k < 3; k++)
        {
            var ai = a[k * 3 + i]; var aj = a[k * 3 + j];
            a[k * 3 + i] = cos * ai - sin * aj;
            a[k * 3 + j] = sin * ai + cos * aj;
            var qi = q[k * 3 + i]; var qj = q[k * 3 + j];
            q[k * 3 + i] = cos * qi - sin * qj;
            q[k * 3 + j] = sin * qi + cos * qj;
        }
        for (var k = 0; k < 3; k++)
        {
            var ai = a[i * 3 + k]; var aj = a[j * 3 + k];
            a[i * 3 + k] = cos * ai - sin * aj;
            a[j * 3 + k] = sin * ai + cos * aj;
        }
        a[i * 3 + j] = a[j * 3 + i] = 0f;
        return true;
    }

    /// <summary>The block impulse minimising ½λᵀAλ + λᵀ<paramref name="free"/> inside ‖λ‖ ≤ <paramref name="capacity"/>, A given by its
    /// diagonalisation; <paramref name="free"/> is each row's velocity less its target with the block's own impulse removed.</summary>
    public static Vector3 Project(ReadOnlySpan<float> eigenvectors, ReadOnlySpan<float> eigenvalues, Vector3 free, float capacity)
    {
        if (capacity <= 0f) return Vector3.Zero;
        var q = eigenvectors;
        var rhs = new Vector3(
            -(q[0] * free.X + q[3] * free.Y + q[6] * free.Z),
            -(q[1] * free.X + q[4] * free.Y + q[7] * free.Z),
            -(q[2] * free.X + q[5] * free.Y + q[8] * free.Z));
        var eigenImpulse = AtShift(eigenvalues, rhs, 0f);
        if (eigenImpulse.LengthSquared() > capacity * capacity) eigenImpulse = AtCapacity(eigenvalues, rhs, capacity, eigenImpulse);
        return new Vector3(q[0] * eigenImpulse.X + q[1] * eigenImpulse.Y + q[2] * eigenImpulse.Z,
            q[3] * eigenImpulse.X + q[4] * eigenImpulse.Y + q[5] * eigenImpulse.Z,
            q[6] * eigenImpulse.X + q[7] * eigenImpulse.Y + q[8] * eigenImpulse.Z);
    }

    /// <summary>The impulse on the ball. Newton steps on 1/‖λ(shift)‖, which is concave in the shift, reach the trust-region multiplier
    /// from below and never pass it, so no bracket is needed; the last step's excess, below one part in a million, is scaled off.</summary>
    private static Vector3 AtCapacity(ReadOnlySpan<float> eigenvalues, Vector3 rhs, float capacity, Vector3 impulse)
    {
        var shift = 0f;
        for (var step = 0; step < 16; step++)
        {
            var length = impulse.Length();
            if (length <= capacity * (1f + 1e-6f)) break;
            var slope = Vector3.Dot(impulse, AtShift(eigenvalues, impulse, shift));
            shift += (length / capacity - 1f) * length * length / slope;
            impulse = AtShift(eigenvalues, rhs, shift);
        }
        return impulse * MathF.Min(1f, capacity / impulse.Length());
    }

    private static Vector3 AtShift(ReadOnlySpan<float> eigenvalues, Vector3 rhs, float shift) => new(
        eigenvalues[0] > 0f ? rhs.X / (eigenvalues[0] + shift) : 0f,
        eigenvalues[1] > 0f ? rhs.Y / (eigenvalues[1] + shift) : 0f,
        eigenvalues[2] > 0f ? rhs.Z / (eigenvalues[2] + shift) : 0f);
}
