using System.Numerics;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>Why L5 wakes a sleeping body (seam contract 2, <c>WakeRequest{bodies, cause}</c>): a load past the load-change threshold
/// is found by L5 itself; every other cause is a typed request from the producer that changed something the body's island depends on.
/// Contact with an awake body needs no request: its row joins the two islands at the partition.</summary>
internal enum WakeCause : byte
{
    /// <summary>A drive's committed target, speed or supply changed (a re-sent equal value is not a cause).</summary>
    DriveCommand,
    /// <summary>A body's mass or collider shape changed (a gas body's inventory), or a collider beside it did.</summary>
    ShapeChange,
    /// <summary>A body or row the island leaned on was removed: a cut, a broken collider, a released retention.</summary>
    Removal,
    /// <summary>A finite-work actuator was admitted against the body.</summary>
    FiniteWork,
    /// <summary>A player edit or run-control command changed a committed value the body depends on.</summary>
    Edit,
    /// <summary>The load a continuous source's producer delivers to the body changed: it started, ended, or changed in size (final F1
    /// ruling on D7, 20 December 2026). No threshold applies: a sleeping body's pose and velocity are frozen, so an unchanged source
    /// delivers a bit-identical load.</summary>
    DeliveredLoad,
}

/// <summary>One typed wake request: the dynamic body (its body handle) and why it wakes.</summary>
internal readonly record struct WakeRequest(uint Body, WakeCause Cause);

/// <summary>The wake requests producers write between one partition and the next (seam contract 2). L5 reads them at the partition
/// (<see cref="Mark"/>) and they are then cleared; a request naming a static body names no island and is not kept.</summary>
internal sealed class WakeRequests
{
    private readonly List<WakeRequest> _pending = [];

    /// <summary>The requests written since the last partition, in the order they were written.</summary>
    public IReadOnlyList<WakeRequest> Pending => _pending;

    /// <summary>Requests that <paramref name="body"/> wake for <paramref name="cause"/>, when it is dynamic.</summary>
    public void Add(SimBody body, WakeCause cause)
    {
        if (BodyEntries.IsDynamic(body)) _pending.Add(new(BodyEntries.Handle(body), cause));
    }

    /// <summary>Marks every requested body of <paramref name="bodies"/> for the partition.</summary>
    public void Mark(RowBodyTable bodies)
    {
        foreach (var request in _pending)
        {
            var i = bodies.IndexOf(request.Body);
            if (i >= 0) bodies.WakeRequested[i] = true;
        }
    }

    public void Clear() => _pending.Clear();
}

/// <summary>L5's sleep rule (Physics Core §5.3, sleep rule; seam contract 2), applied to one substep's partition before any island is
/// solved. It reads only the body table and row data: each body's speed and spin at the substep start (its committed velocity), its
/// L2S velocity change (the substep's loads), the wake requests naming it, and whether any of its island's rows keeps the island
/// awake (<see cref="RowTable.HoldsAwake"/>). An island is a union-find component of the bodies, rowless bodies included; every body
/// of a component shares its state.
/// <list type="bullet">
/// <item>An awake body counts its consecutive substeps below <see cref="QuietSpeed"/> and <see cref="QuietSpin"/>.</item>
/// <item>An awake component all of whose bodies have counted <see cref="QuietSeconds"/>, holding no row that keeps it awake and named by
/// no request, falls asleep: its velocities are set to zero as part of that transition (coordinator ruling R4).</item>
/// <item>A sleeping body records its net L2S force m·Δv/h and torque I·Δω/h at its first substep asleep and wakes when either departs
/// from the record by more than 2⁻¹³ of the record's magnitude plus its scale m·g_ref (torque: m·g_ref·r_body).</item>
/// <item>A component holding an awake body, a requested body, a body whose load changed or a row that keeps it awake is awake (a
/// drive given a non-zero target, a finite-work release, a surface set moving: a sleeping island never holds such a row), and each of
/// its woken bodies restarts its count.</item>
/// </list>
/// A sleeping body's velocities in the body table are zero, so nothing is solved or integrated for it.</summary>
internal static class IslandSleep
{
    /// <summary>The §5.3 sleep thresholds (m/s, rad/s) and the time a component must stay below them (s).</summary>
    public const float QuietSpeed = .01f, QuietSpin = .02f, QuietSeconds = .5f;
    /// <summary>The balanced-load test's growth bound a_q (m/s² of speed, rad/s² of spin; Physics Core §5.3, owner ruling of 20 December
    /// 2026): a body below the thresholds is quiet only while its speed and its spin each grow by less than this rate over the window's
    /// second half. An unbalanced load, however small, accelerates its body steadily and keeps it awake (a frozen body would stop a push
    /// the puzzle relies on); a balanced load leaves only the solver's residual, measured at no more than 1.4e-6 m/s² of speed growth on
    /// a jet-held sphere, so a settled stack still sleeps.</summary>
    public const float QuietGrowth = 1e-5f;
    /// <summary>The load-change threshold's relative part (seam contract 2): 2⁻¹³, the f32 rounding of a few accumulated substep loads.</summary>
    public const float LoadChange = 1f / 8192f;
    /// <summary>The least gravity g_ref of the load scales (m/s²): a body under weaker gravity, or none, still scales by standard weight.</summary>
    public const float ReferenceGravity = 9.81f;

    /// <summary>Applies the sleep rule to <paramref name="bodies"/> given each body's component root <paramref name="root"/> (a body
    /// index), the table's rows and the substep length <paramref name="step"/> (s), with three scratch flags per root. On return every
    /// body's <see cref="RowBodyTable.Asleep"/> holds its component's state for this substep and every sleeping body's velocities are
    /// zero.</summary>
    public static void Settle(RowTable table, RowBodyTable bodies, ReadOnlySpan<int> root, float step, Span<bool> awake,
        Span<bool> quiet, Span<bool> held)
    {
        var n = bodies.Count;
        var quietSubsteps = (int)MathF.Round(QuietSeconds / step);
        awake.Clear(); held.Clear(); quiet.Fill(true);
        for (var i = 0; i < n; i++)
        {
            var r = root[i];
            if (bodies.Asleep[i]) awake[r] |= bodies.WakeRequested[i] || LoadChanged(bodies, i, step);
            else
            {
                bodies.SleepSubsteps[i] = QuietSubsteps(bodies, i, quietSubsteps, step);
                awake[r] = true;
            }
            quiet[r] &= !bodies.Asleep[i] && !bodies.WakeRequested[i] && bodies.SleepSubsteps[i] >= quietSubsteps;
        }
        for (var t = 0; t < table.Count; t++)
        {
            var key = table.CoSolveKey(t);
            if (key.Length > 0 && table.HoldsAwake(t)) held[root[bodies.IndexOf(key[0])]] = true;
        }
        for (var i = 0; i < n; i++)
        {
            var r = root[i];
            if (awake[r] && quiet[r] && !held[r]) FallAsleep(bodies, i);
            else if ((awake[r] || held[r]) && (bodies.Asleep[i] || bodies.WakeRequested[i])) Wake(bodies, i);
            if (!bodies.Asleep[i]) continue;
            bodies.Velocity[i] = Vector3.Zero;
            bodies.Spin[i] = Vector3.Zero;
        }
    }

    /// <summary>After Push: an awake body whose Push velocity (the velocity L7 moves its pose with) is at or above a threshold is
    /// moving, though its committed velocity may be still (push-out moves a pose and commits no speed), so its window restarts.</summary>
    public static void CountPush(RowBodyTable bodies, ReadOnlySpan<Vector3> velocity, ReadOnlySpan<Vector3> spin)
    {
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies.Asleep[i] || Below(velocity[i], spin[i])) continue;
            bodies.SleepSubsteps[i] = 0;
            bodies.MidSpeed[i] = bodies.MidSpin[i] = 0f;
        }
    }

    /// <summary>An awake body's quiet substeps after this substep, out of the <paramref name="window"/> of §5.3: one more (up to the
    /// window) while its starting speed and spin are below the thresholds, else 0. At the window's midpoint it records its speed and
    /// spin; once the window is full, growth of either past <see cref="QuietGrowth"/> over the second half restarts it. A body held
    /// awake at a full window keeps comparing against that midpoint, so a slow, late acceleration still restarts it. A restart clears
    /// the record.</summary>
    private static int QuietSubsteps(RowBodyTable bodies, int i, int window, float step)
    {
        var (speed, spin) = (bodies.StartVelocity[i].Length(), bodies.StartSpin[i].Length());
        var substeps = speed < QuietSpeed && spin < QuietSpin ? Math.Min(bodies.SleepSubsteps[i] + 1, window) : 0;
        var half = window / 2;
        if (substeps == half) (bodies.MidSpeed[i], bodies.MidSpin[i]) = (speed, spin);
        var growth = QuietGrowth * (window - half) * step;
        if (substeps == window && (speed - bodies.MidSpeed[i] >= growth || spin - bodies.MidSpin[i] >= growth)) substeps = 0;
        if (substeps == 0) bodies.MidSpeed[i] = bodies.MidSpin[i] = 0f;
        return substeps;
    }

    private static bool Below(Vector3 velocity, Vector3 spin) => velocity.Length() < QuietSpeed && spin.Length() < QuietSpin;

    private static void FallAsleep(RowBodyTable bodies, int i)
    {
        bodies.Asleep[i] = true;
        bodies.SleepSubsteps[i] = 0;
        bodies.SleepForce[i] = bodies.SleepTorque[i] = Vector3.Zero;
        bodies.MidSpeed[i] = bodies.MidSpin[i] = 0f;
    }

    private static void Wake(RowBodyTable bodies, int i)
    {
        bodies.Asleep[i] = false;
        bodies.SleepSubsteps[i] = 0;
        bodies.SleepForce[i] = bodies.SleepTorque[i] = Vector3.Zero;
        bodies.MidSpeed[i] = bodies.MidSpin[i] = 0f;
    }

    /// <summary>A sleeping body's load-change test (seam contract 2): at its first substep asleep it records its net L2S force and torque
    /// (about its centre of mass, in its principal frame, which does not turn while it sleeps) and stays asleep; afterwards it wakes when
    /// either departs from its record past the threshold.</summary>
    private static bool LoadChanged(RowBodyTable bodies, int i, float step)
    {
        var force = (bodies.Velocity[i] - bodies.StartVelocity[i]) / (bodies.InverseMass[i] * step);
        var frame = bodies.PrincipalFrame[i];
        var turn = Vector3.Transform((bodies.Spin[i] - bodies.StartSpin[i]) / step, Quaternion.Conjugate(frame));
        var moments = bodies.InverseMoments[i];
        var torque = new Vector3(Moment(turn.X, moments.X), Moment(turn.Y, moments.Y), Moment(turn.Z, moments.Z));
        if (bodies.SleepSubsteps[i] == 0)
        {
            bodies.SleepForce[i] = force; bodies.SleepTorque[i] = torque; bodies.SleepSubsteps[i] = 1;
            return false;
        }
        return (force - bodies.SleepForce[i]).Length() > LoadChange * (bodies.SleepForce[i].Length() + bodies.LoadScale[i]) ||
            (torque - bodies.SleepTorque[i]).Length() > LoadChange * (bodies.SleepTorque[i].Length() + bodies.TorqueScale[i]);
    }

    /// <summary>One principal component of I·α: an axis with zero inverse moment takes no angular change, so carries no torque.</summary>
    private static float Moment(float acceleration, float inverseMoment) => inverseMoment > 0f ? acceleration / inverseMoment : 0f;
}
