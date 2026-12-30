using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>Physics Core §7 Island Energy, checked on the committed ticks of one set of bodies that no store, source or drive pays
/// into (W_paid = 0) and on which no field force, airflow, buoyancy, guide acceleration or gas chamber acts. The row is written once in
/// the design text; this is its one test reading, shared by every energy case.
/// <list type="bullet">
/// <item>Reference: the committed state before the dropped pair's first contact, t₀, the last tick before the first tick whose solve
/// holds a row of the pair (the solver diagnostics read: a Relax island with rows holding more bodies than the set holds at rest from
/// its admission). Sample 0 is the admitted state, so a pair that starts in contact takes it as its reference. The bound is
/// E_mech(t₀) + Σ m·g_lim·H(t₀).</item>
/// <item>Windows: each contact event of the pair (its contact appearing, the first one and each one after the pair has separated) opens
/// a window that ends when its contacts settle (the pair holds no row, or every body of the set is slower than <see cref="StillSpeed"/>
/// and <see cref="StillSpin"/>) or
/// <see cref="SettleTicks"/> ticks after the tick before the event, whichever comes first.</item>
/// <item>Sustained: at every tick from the first event on that lies outside every window, E_mech ≤ the bound (no net gain).</item>
/// <item>Transient: inside a window the excess X(j) = E_mech(j) − bound, where positive, may displace a body by at most
/// <see cref="TransientMetres"/> beyond its passive motion. The excess as kinetic energy of the set's lightest body m moves it at most
/// √(2X/m) faster than it would otherwise move, so its extra travel is at most Σ_j √(2·X(j)/m)·T over the window's ticks, T the commit
/// period: an upper bound on any body's extra centre-of-mass travel, since a heavier body or a share of X spent in rotation moves its
/// centre less.</item>
/// </list>
/// Gains that build over time are not this reading's: §7 Creep bounds drift after rest and
/// <c>WorkshopPhysicsLawRestitutionTests.AnElasticBallDroppedHalfAMetreNeverBouncesHigher</c> bounds the gain of repeated bounces.
/// Margin (Physics Core §7 Island Energy): the transient margin is half the smallest admitted capture margin, 1/64 m ÷ 2 = 1/128 m
/// (7.8 mm), so a transient cannot carry a body out of a capture or sensor window. The sustained margin is the energy that raises the
/// set's lightest body by <see cref="StillMetres"/>, the least movement the rest rule tells from standing still, plus the energy
/// evaluation's own f32 rounding over the whole set. Failure: a contact that keeps its Push speed (§7 Push-Out Speed, 0.15 m/s) gives
/// a body 11.25 mJ per kilogram, 37 times the margin's 0.30 mJ. Taking the lightest body keeps a heavy set from hiding a light part's
/// launch.</summary>
internal static class IslandEnergyEnvelope
{
    /// <summary>The settling window of Physics Core §7 Island Energy, in committed ticks.</summary>
    public const int SettleTicks = 10;

    /// <summary>A transient excess's largest displacement beyond passive motion: half the smallest admitted capture margin (§7).</summary>
    public const double TransientMetres = 1.0 / 128;

    /// <summary>The f32 rounding of an energy evaluated in double from committed f32 poses and speeds, per kilogram of the set: under
    /// 1 µm of height (a few f32 steps of a position near 2 m) at default gravity, J/kg.</summary>
    public const double RoundingPerKilogram = 1e-5;

    /// <summary>The least difference between two half windows that the rest rule (§5.3) reads as movement, 31 µm.</summary>
    private const double StillMetres = 31e-6;

    /// <summary>The largest unpaid gain that no player could see: the lightest body raised by <see cref="StillMetres"/> at default
    /// gravity, plus the evaluation's rounding over the whole set (J).</summary>
    public static double SustainedMargin(double totalMass, double lightestMass) =>
        lightestMass * 9.81 * StillMetres + totalMass * RoundingPerKilogram;

    /// <summary>The speeds (m/s, rad/s) up to which a set has settled, those that restart a rest window (§5.3, rest rule). Settled is not
    /// yet at rest, which is measured by distance.</summary>
    public const double StillSpeed = .01, StillSpin = .02;

    /// <summary>One committed sample of the set: E_mech (J), its sink allowance Σ m_b·g_lim,b·H (J; zero where the case derives no
    /// sink), the bodies of the tick's contact islands (<see cref="BodiesInContact"/>) and whether every body of the set is still.</summary>
    public readonly record struct Sample(double Energy, double SinkAllowance, int BodiesInContact, bool Still);

    public readonly record struct Reading(int Reference, double SustainedExcess, int SustainedAt, double TransientMetres, int TransientFrom,
        double LightestMass)
    {
        public static readonly Reading None = new(-1, double.NegativeInfinity, -1, 0, -1, 0);
    }

    /// <summary>The bodies held by the committed tick's contact islands: per substep, the bodies of its Relax solves that hold a row,
    /// the largest over the tick's substeps (the solver diagnostics read).</summary>
    public static int BodiesInContact(WorkshopPhysicsEngine engine)
    {
        var diagnostics = engine.RowDiagnostics;
        var largest = 0;
        for (var substep = 0; substep < diagnostics.Substeps; substep++)
        {
            var bodies = 0;
            foreach (var solve in diagnostics.Solves)
                if (solve.Substep == substep && solve.Pass == SolverPass.Relax && solve.Rows > 0) bodies += solve.Bodies;
            largest = Math.Max(largest, bodies);
        }
        return largest;
    }

    /// <summary>Whether every body has settled: no faster than <see cref="StillSpeed"/> and <see cref="StillSpin"/>.</summary>
    public static bool Still(params LawBody[] bodies) => bodies.All(b => b.Speed <= StillSpeed && b.Spin <= StillSpin);

    /// <summary>The worst sustained excess (J, at its tick) and the worst transient travel (m, with its event tick) of one sampled run.
    /// <paramref name="samples"/>[0] is the admitted state; <paramref name="restingBodies"/> is the number of the set's bodies that rest
    /// in contact from admission, so the dropped pair holds a row when a tick's contact islands hold more.</summary>
    public static Reading Read(IReadOnlyList<Sample> samples, int restingBodies, double lightestMass, double tickSeconds)
    {
        var n = samples.Count;
        bool Contact(int i) => i > 0 && samples[i].BodiesInContact > restingBodies;
        var first = -1;
        for (var i = 1; i < n && first < 0; i++) if (Contact(i)) first = i;
        if (first < 0) throw new InvalidOperationException("The dropped pair never made contact: the case has no contact event to read.");
        var reference = first - 1;
        var bound = samples[reference].Energy + samples[reference].SinkAllowance;
        var reading = Reading.None with { Reference = reference, LightestMass = lightestMass };
        var windowEnd = first;
        for (var i = first; i < n; i++)
        {
            if (Contact(i) && (i == first || !Contact(i - 1)))
            {
                var end = Math.Min(n, i - 1 + SettleTicks);
                for (var j = i + 1; j < end; j++)
                    if (!Contact(j) || samples[j].Still) { end = j; break; }
                var travel = 0.0;
                for (var j = i; j < end; j++)
                    travel += Math.Sqrt(2 * Math.Max(0, samples[j].Energy - bound) / lightestMass) * tickSeconds;
                if (travel > reading.TransientMetres) reading = reading with { TransientMetres = travel, TransientFrom = i };
                windowEnd = end;
            }
            if (i >= windowEnd && samples[i].Energy - bound > reading.SustainedExcess)
                reading = reading with { SustainedExcess = samples[i].Energy - bound, SustainedAt = i };
        }
        return reading;
    }

    /// <summary>Whether both parts of the row hold on one reading of a set of total mass <paramref name="totalMass"/> kg.</summary>
    public static bool Holds(Reading reading, double totalMass) =>
        reading.SustainedExcess <= SustainedMargin(totalMass, reading.LightestMass) && reading.TransientMetres <= TransientMetres;

    /// <summary>Asserts both parts of the row on one reading of a set of total mass <paramref name="totalMass"/> kg.</summary>
    public static void Assert(Reading reading, double totalMass, string label)
    {
        Xunit.Assert.True(reading.SustainedExcess <= SustainedMargin(totalMass, reading.LightestMass),
            $"{label}: tick {reading.SustainedAt} holds {reading.SustainedExcess * 1000:F3} mJ above the state before the first " +
            $"contact (tick {reading.Reference})");
        Xunit.Assert.True(reading.TransientMetres <= TransientMetres,
            $"{label}: the excess after the event at tick {reading.TransientFrom} can carry a body {reading.TransientMetres * 1000:F3} mm " +
            $"(transient bound {TransientMetres * 1000:F1} mm)");
    }

    /// <summary>Samples a passive set over <paramref name="ticks"/>: the admitted state, then every committed tick, each with the
    /// bodies of the tick's contact islands read from the engine that ran it.</summary>
    public static List<Sample> Run(LawWorld world, int ticks, Func<Func<GpuBodyId, LawBody>, (double Energy, double Sink, bool Still)> measure)
    {
        var samples = new List<Sample>();
        var initial = measure(world.Initial);
        samples.Add(new(initial.Energy, initial.Sink, 0, initial.Still));
        WorkshopPhysicsEngine engine = null!;
        world.Step(ticks, (_, state) =>
        {
            var m = measure(id => state[id]);
            samples.Add(new(m.Energy, m.Sink, BodiesInContact(engine), m.Still));
        }, prepare: e => engine = e);
        return samples;
    }
}
