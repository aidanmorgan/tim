using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>The input of one <c>Solve(view, pass)</c> call (Physics Core §5.5, kernel contract): an awake island's rows for Push and
/// Relax, a restitution group's for PostBounce and Kick. Bodies are dynamic only, in ascending body handle (the canonical body order);
/// rows are in the canonical row order. Every column is a flat array indexed by body or row; a row's (body, Jacobian) entries are a
/// start and a count into the entry columns, a Coulomb row's normal rows a start and a count into <see cref="NormalRows"/>.
/// The solver kernel test interface builds views directly or reads them captured from a Run.</summary>
internal sealed class RowView
{
    /// <summary>The substep's duration h (s).</summary>
    public float Step = 1f / 480f;

    // ---- bodies ----
    public int BodyCount;
    public uint[] BodyHandle = [];
    public float[] InverseMass = [];
    /// <summary>World principal axes (three per body, at [3·b + k]) and the inverse principal moments along them (a 0 moment
    /// declares an infinite inertia about that axis).</summary>
    public Vector3[] PrincipalAxis = [];
    public Vector3[] InversePrincipalMoment = [];
    /// <summary>The pass's start velocity, with every warm-applied sweep row's start impulse already in it.</summary>
    public Vector3[] Velocity = [], Spin = [];

    // ---- rows ----
    public int RowCount;
    public int[] EntryStart = [], EntryCount = [];
    public int[] EntryBody = [];
    public Vector3[] EntryTranslation = [], EntryAngular = [];
    public RowSoftness[] Softness = [];
    public RowBoundKind[] Bound = [];
    public RowPasses[] PassMask = [];
    /// <summary>The row's target J·v in this pass (L4's capped Push bias for a <c>Soft</c> row; v_T for a <c>Declared</c> row).</summary>
    public float[] Target = [];
    /// <summary>Position error at substep start (read by the <c>Declared</c> law).</summary>
    public float[] Error = [];
    /// <summary>A <c>Declared</c> row's stiffness k and damping c.</summary>
    public float[] Stiffness = [], Damping = [];
    /// <summary>What the row's C measures and its push cap (+∞ for a row without one): a redundant set's fitted Push targets stay
    /// within their rows' caps, and its residual is reported per measure (Solver Annex, redundant rows).</summary>
    public RowMeasure[] Measure = [];
    public float[] PushCap = [];
    /// <summary>A <c>Fixed</c> or resolved <c>BudgetResolved</c> row's bound {lo, hi}; ±∞ for an open side.</summary>
    public float[] Lower = [], Upper = [];
    /// <summary>A <c>Coulomb</c> row's coefficient, its normal rows ([NormalStart, NormalStart + NormalCount) in
    /// <see cref="NormalRows"/>, each with the <see cref="NormalShare"/> its bound counts that row's impulse by) and its block: rows
    /// sharing a block are one patch, projected together inside one ball.</summary>
    public float[] Coefficient = [];
    public int[] NormalStart = [], NormalCount = [], CoulombBlock = [];
    public int[] NormalRows = [];
    public float[] NormalShare = [];
    /// <summary>Warm state: an exact row's previous activity (unilateral) and bound side (box).</summary>
    public bool[] WarmActive = [];
    public BoxSide[] WarmSide = [];
    /// <summary>A sweep row's impulse at the pass start (its warm impulse in Relax), already applied to the start velocity.</summary>
    public float[] StartImpulse = [];
    /// <summary>A box row's total over the substep's earlier passes after Push (λ_R), for its PostBounce and Kick bounds.</summary>
    public float[] EarlierImpulse = [];

    private int _entries, _normalRows;

    /// <summary>Clears the view for <paramref name="bodies"/> bodies and <paramref name="rows"/> rows.</summary>
    public void Begin(int bodies, int rows)
    {
        BodyCount = bodies; RowCount = 0; _entries = 0; _normalRows = 0;
        Grow(ref BodyHandle, bodies); Grow(ref InverseMass, bodies); Grow(ref PrincipalAxis, 3 * bodies);
        Grow(ref InversePrincipalMoment, bodies); Grow(ref Velocity, bodies); Grow(ref Spin, bodies);
        GrowRows(rows);
    }

    /// <summary>Clears the view for exactly these counts, whose values the caller then writes by index.</summary>
    public void Reserve(int bodies, int rows, int entries, int normalRows)
    {
        Begin(bodies, rows);
        RowCount = rows; _entries = entries; _normalRows = normalRows;
        Grow(ref EntryBody, entries); Grow(ref EntryTranslation, entries); Grow(ref EntryAngular, entries);
        Grow(ref NormalRows, normalRows); Grow(ref NormalShare, normalRows);
    }

    private void GrowRows(int rows)
    {
        Grow(ref EntryStart, rows); Grow(ref EntryCount, rows); Grow(ref Softness, rows); Grow(ref Bound, rows);
        Grow(ref PassMask, rows); Grow(ref Target, rows); Grow(ref Error, rows); Grow(ref Stiffness, rows);
        Grow(ref Measure, rows); Grow(ref PushCap, rows);
        Grow(ref Damping, rows); Grow(ref Lower, rows); Grow(ref Upper, rows); Grow(ref Coefficient, rows); Grow(ref NormalStart, rows);
        Grow(ref NormalCount, rows); Grow(ref CoulombBlock, rows); Grow(ref WarmActive, rows); Grow(ref WarmSide, rows);
        Grow(ref StartImpulse, rows); Grow(ref EarlierImpulse, rows);
    }

    private static void Grow<T>(ref T[] a, int n) { if (a.Length < n) Array.Resize(ref a, Math.Max(n, 2 * a.Length)); }

    /// <summary>Sets body <paramref name="b"/>: its handle, inverse mass, world principal frame and inverse principal moments, and
    /// its pass-start velocity.</summary>
    public void SetBody(int b, uint handle, float inverseMass, Quaternion principalFrame, Vector3 inverseMoments, Vector3 velocity,
        Vector3 spin)
    {
        BodyHandle[b] = handle; InverseMass[b] = inverseMass;
        PrincipalAxis[3 * b] = Vector3.Transform(Vector3.UnitX, principalFrame);
        PrincipalAxis[3 * b + 1] = Vector3.Transform(Vector3.UnitY, principalFrame);
        PrincipalAxis[3 * b + 2] = Vector3.Transform(Vector3.UnitZ, principalFrame);
        InversePrincipalMoment[b] = inverseMoments; Velocity[b] = velocity; Spin[b] = spin;
    }

    /// <summary>Lets the next solve of this view start from the activity and sides <paramref name="solved"/> ended with.</summary>
    public void WarmFrom(KernelResult solved)
    {
        solved.FinalActive.AsSpan(0, RowCount).CopyTo(WarmActive);
        solved.FinalSide.AsSpan(0, RowCount).CopyTo(WarmSide);
    }

    /// <summary>Opens a row with every field at its neutral value: rigid, a fixed equality bound, in every pass, no warm state.</summary>
    public int AddRow(RowSoftness softness, RowBoundKind bound, RowPasses passes, float target)
    {
        var r = RowCount++;
        GrowRows(RowCount);
        EntryStart[r] = _entries; EntryCount[r] = 0;
        Softness[r] = softness; Bound[r] = bound; PassMask[r] = passes; Target[r] = target; Error[r] = 0f;
        Stiffness[r] = 0f; Damping[r] = 0f; Lower[r] = float.NegativeInfinity; Upper[r] = float.PositiveInfinity; Coefficient[r] = 0f;
        Measure[r] = RowMeasure.Linear; PushCap[r] = float.PositiveInfinity;
        NormalStart[r] = 0; NormalCount[r] = 0; CoulombBlock[r] = -1; WarmActive[r] = false; WarmSide[r] = BoxSide.Free; StartImpulse[r] = 0f;
        EarlierImpulse[r] = 0f;
        return r;
    }

    /// <summary>Appends a (body, Jacobian) entry to the last row opened (a static body has none).</summary>
    public void AddEntry(int body, Vector3 linear, Vector3 angular)
    {
        var e = _entries++;
        Grow(ref EntryBody, _entries); Grow(ref EntryTranslation, _entries); Grow(ref EntryAngular, _entries);
        EntryBody[e] = body; EntryTranslation[e] = linear; EntryAngular[e] = angular;
        EntryCount[RowCount - 1]++;
    }

    /// <summary>Names the normal rows a <c>Coulomb</c> row's bound sums over and the share it counts each by (<paramref name="factors"/>),
    /// appended after the rows named so far.</summary>
    public void SetNormalRows(int row, ReadOnlySpan<int> normals, ReadOnlySpan<float> factors)
    {
        var start = _normalRows;
        Grow(ref NormalRows, start + normals.Length);
        Grow(ref NormalShare, start + normals.Length);
        normals.CopyTo(NormalRows.AsSpan(start));
        factors.CopyTo(NormalShare.AsSpan(start));
        NormalStart[row] = start; NormalCount[row] = normals.Length;
        _normalRows = start + normals.Length;
    }

    /// <summary>J·v of row <paramref name="r"/> at the given body velocities.</summary>
    public float RowVelocity(int r, ReadOnlySpan<Vector3> velocity, ReadOnlySpan<Vector3> spin)
    {
        var s = 0f;
        for (var e = EntryStart[r]; e < EntryStart[r] + EntryCount[r]; e++)
            s += Vector3.Dot(EntryTranslation[e], velocity[EntryBody[e]]) + Vector3.Dot(EntryAngular[e], spin[EntryBody[e]]);
        return s;
    }

    /// <summary>The world inverse inertia applied to a torque impulse: Σ_k a_k I_k⁻¹ (a_k · τ).</summary>
    public Vector3 InverseInertia(int b, Vector3 torque) =>
        PrincipalAxis[3 * b] * (InversePrincipalMoment[b].X * Vector3.Dot(PrincipalAxis[3 * b], torque)) +
        PrincipalAxis[3 * b + 1] * (InversePrincipalMoment[b].Y * Vector3.Dot(PrincipalAxis[3 * b + 1], torque)) +
        PrincipalAxis[3 * b + 2] * (InversePrincipalMoment[b].Z * Vector3.Dot(PrincipalAxis[3 * b + 2], torque));
}
