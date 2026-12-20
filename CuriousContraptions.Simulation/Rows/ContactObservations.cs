using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>L8's contact observations from the committed rows (Physics Core §4 step 8; Multi-Domain §1, contact work): what the
/// triggers, <c>ContactWork</c> events, contact-load sensors and integrity samples read of each contact point, and the work windows'
/// contact impulses each dynamic body accumulates. Impulses are the rows' committed totals after Push
/// (<see cref="SubstepPasses.Impulse"/>).</summary>
internal static class ContactObservations
{
    /// <summary>Writes each contact point's committed normal impulse (<see cref="ContactPoint.LambdaN"/> and
    /// <see cref="ContactPoint.MaxImpulse"/>): its normal row's impulse plus its share of each <c>ContactWork</c> release row covering
    /// it, since a kick's λ counts as its loaded contacts' normal impulse, split as the kick is (Multi-Domain §1, contact work); and its
    /// substep-start approach <see cref="ContactPoint.RelVel"/>, the negative of its normal row's approach speed; and its end-of-substep
    /// gap <see cref="ContactPoint.EndGap"/>, its gap plus its normal row's velocity at <paramref name="integratedVelocity"/> and
    /// <paramref name="integratedSpin"/> times <paramref name="dt"/>, indexed as <paramref name="bodies"/>: the gap predicted to first
    /// order from the velocities L7 integrated with (Push's, as clamped), not the committed velocities the next substep starts from.
    /// It is exact for translation; the angular term uses the spin before the midpoint turn (GyroscopicStep.Turn applies ω+½hω̇), an
    /// O(h²) difference of the same order as the linear prediction's own error for a rotating point (R29). <paramref name="sorted"/> are L4's points in the canonical pair order with their normal rows, and
    /// <paramref name="releases"/> the substep's release rows, each covering the points that join its first point's two bodies.</summary>
    public static void CommitPoints(IReadOnlyList<ContactPoint> sorted, ReadOnlySpan<int> normalRows,
        IReadOnlyList<ContactReleaseRow> releases, RowTable table, ReadOnlySpan<float> impulses, RowBodyTable bodies,
        ReadOnlySpan<Vector3> integratedVelocity, ReadOnlySpan<Vector3> integratedSpin, float dt)
    {
        if (normalRows.Length != sorted.Count) throw new ArgumentException("Each contact point needs its normal row.");
        for (var i = 0; i < sorted.Count; i++)
        {
            var normal = normalRows[i];
            var total = impulses[normal];
            foreach (var release in releases)
                if (ContactRowAssembly.SameBodies(sorted[release.Point], sorted[i]))
                    total += table.NormalShareOf(release.Row, normal) * impulses[release.Row];
            var point = sorted[i];
            point.LambdaN = total;
            point.MaxImpulse = total;
            point.RelVel = -table.Approach[normal];
            point.EndGap = point.Gap + BudgetResolver.RowSpeed(table, bodies, integratedVelocity, integratedSpin, normal) * dt;
        }
    }

    /// <summary>Adds each contact row's committed impulse times its entries to its dynamic bodies' open work windows
    /// (<see cref="SimBody.WindowContactTranslationalImpulse"/>, <see cref="SimBody.WindowContactAngularImpulse"/>): every normal,
    /// friction, rolling and <c>ContactWork</c> release row. <paramref name="bySlot"/> maps a row entry's body handle (its L1 slot) to its
    /// body.</summary>
    public static void AccumulateWindows(RowTable table, ReadOnlySpan<float> impulses, IReadOnlyList<SimBody> bySlot)
    {
        for (var r = 0; r < table.Count; r++)
        {
            if (table.Key[r].Family is not (RowFamily.ContactNormal or RowFamily.FrictionPatch or RowFamily.RollingRow
                or RowFamily.ContactWorkRelease) || impulses[r] == 0f) continue;
            for (var e = table.EntryStart[r]; e < table.EntryStart[r] + table.EntryCount[r]; e++)
            {
                var body = bySlot[(int)table.EntryBody[e]];
                body.WindowContactTranslationalImpulse += table.EntryTranslation[e] * impulses[r];
                body.WindowContactAngularImpulse += table.EntryAngular[e] * impulses[r];
            }
        }
    }
}
