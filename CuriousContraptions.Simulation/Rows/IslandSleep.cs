using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>Why a producer wakes a sleeping body (seam contract 2, <c>WakeRequest{bodies, cause}</c>). L5 finds every other cause itself:
/// a load past the load-change threshold, a source delivery starting, stopping or changing (<see cref="IslandSleep"/>), and a row
/// added, removed or changed (D8's row rule, <see cref="SleepRowWatch"/>). Contact with an awake body needs no request: its row joins
/// the two islands at the partition.</summary>
internal enum WakeCause : byte
{
    /// <summary>A body's mass or collider shape changed (a gas body's inventory), or a collider beside it did: neither is a row value
    /// nor an L2S load, and a contact row is made from the shapes.</summary>
    ShapeChange,
}

/// <summary>One typed wake request: the dynamic body (its body handle) and why it wakes.</summary>
internal readonly record struct WakeRequest(uint Body, WakeCause Cause);

/// <summary>The wake requests producers write between one partition and the next (seam contract 2). L5 reads them at the partition
/// (<see cref="Mark"/>) and they are then cleared; a request naming a static body names no island and is not kept.</summary>
internal sealed class WakeRequests
{
    private readonly List<WakeRequest> _pending = [], _committed = [];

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

    /// <summary>Keeps what the committed tick's last substep requested after its partition, for the next tick's first one.</summary>
    public void Keep()
    {
        _committed.Clear();
        _committed.AddRange(_pending);
    }

    /// <summary>A tick starts with the requests the last committed tick left, whatever a discarded one requested.</summary>
    public void BeginTick()
    {
        _pending.Clear();
        _pending.AddRange(_committed);
    }
}

/// <summary>A body's running rest window (Physics Core §5.3, rest rule): the travel (m) and turn (rad) it has made since
/// the window began, both as they stood at its half, and the substeps it has run.</summary>
internal readonly record struct RestWindow(Vector3 Travel, Vector3 Turn, Vector3 HalfTravel, Vector3 HalfTurn, int Substeps)
{
    /// <summary>The window one substep later, out of the <paramref name="length"/> substeps of a full one.</summary>
    public RestWindow Next(Vector3 travel, Vector3 turn, int length)
    {
        var next = this with { Travel = Travel + travel, Turn = Turn + turn, Substeps = Substeps + 1 };
        return 2 * next.Substeps == length ? next with { HalfTravel = next.Travel, HalfTurn = next.Turn } : next;
    }

    /// <summary>How far (m) the window has moved a body of <paramref name="radius"/>, one half after the other, its turn counted at that
    /// radius.</summary>
    public float Distance(float radius) => HalfTravel.Length() + (Travel - HalfTravel).Length() +
        radius * (HalfTurn.Length() + (Turn - HalfTurn).Length());

    /// <summary>How differently (m) the two halves have moved the body: a steady acceleration a makes it a·(½·window)², whatever the
    /// body's speed.</summary>
    public float Change(float radius) => (Travel - 2f * HalfTravel).Length() + radius * (Turn - 2f * HalfTurn).Length();

    /// <summary>How much further (m) the second half has moved the body than the first; negative for one that slows.</summary>
    public float Growth(float radius) => (Travel - HalfTravel).Length() - HalfTravel.Length() +
        radius * ((Turn - HalfTurn).Length() - HalfTurn.Length());
}

/// <summary>L5's sleep rule (Physics Core §5.3, sleep rule; seam contract 2), applied to one substep's partition before any island is
/// solved. It reads only the body table and row data: each body's speed and spin at the substep start (its committed velocity), its
/// L2S velocity change (the substep's loads), the source deliveries measured on it, the wake requests and row changes naming it, and
/// whether any of its island's rows keeps the island awake (<see cref="RowTable.HoldsAwake"/>). An island is a union-find component of
/// the bodies, rowless bodies included; every body of a component shares its state.
/// <list type="bullet">
/// <item>An awake body is quiet by how far it moves (<see cref="Observe"/>): one window of <see cref="QuietSeconds"/> after another sums
/// the movement its substeps made, and each full window is judged alone. A speed at or above <see cref="QuietSpeed"/> or
/// <see cref="QuietSpin"/> restarts the window and ends the verdict. So does a net L2S force m·Δv/h or torque I·Δω/h that departs from its
/// last substep's past the load-change threshold, or a source starting or stopping on it: a load starting on the very substep it
/// would fall asleep keeps it awake.</item>
/// <item>An awake component all of whose bodies are quiet, holding no row that keeps it awake and named by no request, falls asleep: its
/// velocities are set to zero as part of that transition (coordinator ruling R4). Each body keeps the load and deliveries of that last
/// awake substep as its record.</item>
/// <item>A sleeping body wakes when its net L2S force or torque departs from that record by more than 2⁻¹³ of the record's magnitude
/// plus its scale m·g_ref (torque: m·g_ref·r_body), when the number of deliveries loading it differs from the record, or, after its
/// first substep asleep records the magnitudes of the impulse and moment delivered to it (its pose and velocity now frozen), when
/// either differs from that record at all.</item>
/// <item>A component holding an awake body, a requested body, a body whose load changed or a row that keeps it awake is awake (a
/// drive given a non-zero target, a finite-work release, a surface set moving: a sleeping island never holds such a row), and each of
/// its woken bodies restarts its window.</item>
/// </list>
/// A sleeping body's velocities in the body table are zero, so nothing is solved or integrated for it.</summary>
internal static class IslandSleep
{
    /// <summary>The §5.3 speeds that restart a window (m/s, rad/s) and the window's length (s).</summary>
    public const float QuietSpeed = .01f, QuietSpin = .02f, QuietSeconds = Window * WorkshopConstraintSolver.SubstepSeconds;
    /// <summary>The substeps of a full window.</summary>
    private const int Window = (int)PhysicsGpuAbi.BodyRestWindowSubsteps;
    /// <summary>The distance (m) within which a window's motion is quiet: a pile that trembles in place stays inside it, a slow slide does
    /// not.</summary>
    public const float QuietDistance = 2e-4f;
    /// <summary>The least steady acceleration a_q (m/s²) that keeps a body awake (Physics Core §5.3, owner ruling of 20 December 2026): an
    /// unbalanced load accelerates its body, and a frozen body would stop a push the puzzle relies on. A balanced load leaves only the
    /// solver's residual.</summary>
    public const float QuietAcceleration = 1e-5f;
    /// <summary>The steady acceleration (m/s², of the body or of its rim) from which on no window is quiet, whatever the body was doing: one
    /// that a push slows and is about to turn back looks like one that brakes, and the two halves of a turn are equally long. It is
    /// half the 1e-3 m/s² that has to move a body against any motion.</summary>
    public const float TurningAcceleration = 5e-4f;
    /// <summary>The window's half, squared (s²): how differently (m) a steady acceleration of 1 m/s² moves a body in its two halves.</summary>
    private const float HalfWindowSquared = .25f * QuietSeconds * QuietSeconds;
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
        awake.Clear(); held.Clear(); quiet.Fill(true);
        for (var i = 0; i < n; i++)
        {
            var r = root[i];
            if (bodies.Asleep[i]) awake[r] |= bodies.WakeRequested[i] || LoadChanged(bodies, i, step) || DeliveryChanged(bodies, i);
            else
            {
                if (TrackLoad(bodies, i, step) || !Below(bodies.StartVelocity[i], bodies.StartSpin[i])) RestartWindow(bodies, i);
                awake[r] = true;
            }
            quiet[r] &= !bodies.Asleep[i] && !bodies.WakeRequested[i] && bodies.SleepSubsteps[i] == Window;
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

    /// <summary>After L7's integration, the rest rule (Physics Core §5.3): each awake body's window gains the movement the substep made,
    /// given as the <paramref name="velocity"/> and <paramref name="spin"/> it was made with: Push's, less what a hold at the edge of the
    /// world took away (<see cref="SimBody.MotionV"/>). A full window makes the body quiet when its halves together moved it less than
    /// <see cref="QuietDistance"/>, the second no further than the first but for what <see cref="QuietAcceleration"/> adds, and the two
    /// differ by less than <see cref="TurningAcceleration"/> makes them differ; then the next one starts from zero. The verdict,
    /// <see cref="RowBodyTable.SleepSubsteps"/> at the full window, stands while the next window runs, until that has moved the body
    /// <see cref="QuietDistance"/> or is restarted. A movement at a threshold speed restarts it although the committed velocity may be still
    /// (push-out moves a pose and commits no speed).</summary>
    public static void Observe(RowBodyTable bodies, ReadOnlySpan<Vector3> velocity, ReadOnlySpan<Vector3> spin, float step)
    {
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies.Asleep[i]) continue;
            if (!Below(velocity[i], spin[i])) { RestartWindow(bodies, i); continue; }
            var window = bodies.Window[i].Next(velocity[i] * step, spin[i] * step, Window);
            var radius = bodies.LoadScale[i] > 0f ? bodies.TorqueScale[i] / bodies.LoadScale[i] : 0f;
            var near = window.Distance(radius) < QuietDistance;
            var full = window.Substeps == Window;
            var quiet = near && (full
                ? window.Growth(radius) <= QuietAcceleration * HalfWindowSquared && window.Change(radius) < TurningAcceleration * HalfWindowSquared
                : bodies.SleepSubsteps[i] == Window);
            bodies.Window[i] = full ? default : window;
            bodies.SleepSubsteps[i] = quiet ? Window : bodies.Window[i].Substeps;
        }
    }

    /// <summary>Starts body <paramref name="i"/>'s window anew and ends its verdict.</summary>
    private static void RestartWindow(RowBodyTable bodies, int i)
    {
        bodies.SleepSubsteps[i] = 0;
        bodies.Window[i] = default;
    }

    /// <summary>An awake body's substep load against its last substep's: whether its net L2S force or torque departed past the
    /// load-change threshold or the number of deliveries loading it changed. This substep's load and deliveries become the record.</summary>
    private static bool TrackLoad(RowBodyTable bodies, int i, float step)
    {
        var (force, torque) = Load(bodies, i, step);
        var changed = Departs(bodies, i, force, torque) || bodies.Deliveries[i] != bodies.SleepDeliveries[i];
        bodies.SleepForce[i] = force; bodies.SleepTorque[i] = torque;
        bodies.SleepDeliveries[i] = bodies.Deliveries[i];
        return changed;
    }

    private static bool Below(Vector3 velocity, Vector3 spin) => velocity.Length() < QuietSpeed && spin.Length() < QuietSpin;

    /// <summary>The transition to sleep: its load and deliveries stay recorded, as the reference the sleeping body compares against.</summary>
    private static void FallAsleep(RowBodyTable bodies, int i)
    {
        bodies.Asleep[i] = true;
        RestartWindow(bodies, i);
        bodies.SleepDeliveredImpulse[i] = bodies.SleepDeliveredMoment[i] = 0f;
    }

    private static void Wake(RowBodyTable bodies, int i)
    {
        bodies.Asleep[i] = false;
        RestartWindow(bodies, i);
        bodies.SleepDeliveredImpulse[i] = bodies.SleepDeliveredMoment[i] = 0f;
    }

    /// <summary>A sleeping body's load-change test (seam contract 2): whether its net L2S force or torque (about its centre of mass, in
    /// its principal frame, which does not turn while it sleeps) departs from the load recorded at its last awake substep past the
    /// threshold.</summary>
    private static bool LoadChanged(RowBodyTable bodies, int i, float step)
    {
        var (force, torque) = Load(bodies, i, step);
        return Departs(bodies, i, force, torque);
    }

    /// <summary>A sleeping body's delivered-load test (seam contract 2; final F1 ruling on D7, 20 December 2026): the number of
    /// deliveries loading it differs from its record; otherwise its first substep asleep records the delivered impulse and moment
    /// magnitudes and stays asleep, and every later substep compares against them with no threshold, so a source starting, ending or
    /// changing in size wakes it however small.</summary>
    private static bool DeliveryChanged(RowBodyTable bodies, int i)
    {
        if (bodies.Deliveries[i] != bodies.SleepDeliveries[i]) return true;
        if (bodies.SleepSubsteps[i] == 0)
        {
            (bodies.SleepDeliveredImpulse[i], bodies.SleepDeliveredMoment[i]) = (bodies.DeliveredImpulse[i], bodies.DeliveredMoment[i]);
            bodies.SleepSubsteps[i] = 1;
            return false;
        }
        return bodies.DeliveredImpulse[i] != bodies.SleepDeliveredImpulse[i] || bodies.DeliveredMoment[i] != bodies.SleepDeliveredMoment[i];
    }

    /// <summary>Body <paramref name="i"/>'s net L2S force and its torque in its principal frame over the substep of <paramref name="step"/> s.</summary>
    private static (Vector3 Force, Vector3 Torque) Load(RowBodyTable bodies, int i, float step)
    {
        var force = (bodies.Velocity[i] - bodies.StartVelocity[i]) / (bodies.InverseMass[i] * step);
        var frame = bodies.PrincipalFrame[i];
        var turn = Vector3.Transform((bodies.Spin[i] - bodies.StartSpin[i]) / step, Quaternion.Conjugate(frame));
        var moments = bodies.InverseMoments[i];
        return (force, new(Moment(turn.X, moments.X), Moment(turn.Y, moments.Y), Moment(turn.Z, moments.Z)));
    }

    /// <summary>Whether a load departs from body <paramref name="i"/>'s record past the load-change threshold.</summary>
    private static bool Departs(RowBodyTable bodies, int i, Vector3 force, Vector3 torque) =>
        (force - bodies.SleepForce[i]).Length() > LoadChange * (bodies.SleepForce[i].Length() + bodies.LoadScale[i]) ||
        (torque - bodies.SleepTorque[i]).Length() > LoadChange * (bodies.SleepTorque[i].Length() + bodies.TorqueScale[i]);

    /// <summary>One principal component of I·α: an axis with zero inverse moment takes no angular change, so carries no torque.</summary>
    private static float Moment(float acceleration, float inverseMoment) => inverseMoment > 0f ? acceleration / inverseMoment : 0f;
}
