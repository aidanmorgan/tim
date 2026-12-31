using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>The sweep's projection of a friction patch (Solver Annex, method step 2): the exact minimiser of a block of up to three
/// rows inside its Coulomb ball ‖λ‖ ≤ capacity. A cyclic-Jacobi diagonalisation of the block's symmetric 3 × 3 mobility, then at
/// most 32 bisection steps on the trust-region multiplier that brings an outside point onto the ball, keeping the feasible endpoint.</summary>
internal static class CoulombProjection
{
    /// <summary>Diagonalises the symmetric PSD <paramref name="mass"/> (row-major 3 × 3): eigenvectors as columns of
    /// <paramref name="eigenvectors"/>, eigenvalues clamped at 0. Twelve sweeps bound the work; a rotation stops below one f32 relative
    /// epsilon of the two diagonals. Non-positive eigenvalues are the numerical nullspace, never a different friction law.</summary>
    public static void Diagonalize(ReadOnlySpan<float> mass, Span<float> eigenvectors, Span<float> eigenvalues)
    {
        Span<float> a = stackalloc float[9];
        mass[..9].CopyTo(a);
        var q = eigenvectors;
        q[..9].Clear();
        q[0] = q[4] = q[8] = 1f;
        for (var sweep = 0; sweep < 12; sweep++)
            for (var i = 0; i < 2; i++)
                for (var j = i + 1; j < 3; j++) Rotate(a, q, i, j);
        for (var i = 0; i < 3; i++) eigenvalues[i] = MathF.Max(0f, a[i * 3 + i]);
    }

    private static void Rotate(Span<float> a, Span<float> q, int i, int j)
    {
        var off = a[i * 3 + j];
        if (MathF.Abs(off) <= 1.1920929e-7f * MathF.Sqrt(MathF.Abs(a[i * 3 + i] * a[j * 3 + j]))) return;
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
        if (eigenImpulse.LengthSquared() > capacity * capacity)
        {
            // ‖rhs‖/capacity brackets the PSD trust-region multiplier. Thirty-two bisections exceed f32's 24-bit significand; the
            // feasible endpoint is kept.
            var low = 0f;
            var high = rhs.Length() / capacity;
            for (var iteration = 0; iteration < 32; iteration++)
            {
                var middle = (low + high) * .5f;
                if (AtShift(eigenvalues, rhs, middle).LengthSquared() > capacity * capacity) low = middle;
                else high = middle;
            }
            eigenImpulse = AtShift(eigenvalues, rhs, high);
        }
        return new Vector3(q[0] * eigenImpulse.X + q[1] * eigenImpulse.Y + q[2] * eigenImpulse.Z,
            q[3] * eigenImpulse.X + q[4] * eigenImpulse.Y + q[5] * eigenImpulse.Z,
            q[6] * eigenImpulse.X + q[7] * eigenImpulse.Y + q[8] * eigenImpulse.Z);
    }

    private static Vector3 AtShift(ReadOnlySpan<float> eigenvalues, Vector3 rhs, float shift) => new(
        eigenvalues[0] > 0f ? rhs.X / (eigenvalues[0] + shift) : 0f,
        eigenvalues[1] > 0f ? rhs.Y / (eigenvalues[1] + shift) : 0f,
        eigenvalues[2] > 0f ? rhs.Z / (eigenvalues[2] + shift) : 0f);
}
