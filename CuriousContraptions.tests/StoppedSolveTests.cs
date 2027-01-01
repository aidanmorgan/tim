using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL's stop rule and energy certificate (Physics Core §8, Solver Annex, Terms, stop rule). Under the earlier
/// rule a stalled exact solve projected its last iterate's multipliers onto their bounds and rebuilt the velocity from them; on a
/// near-degenerate stacked face those multipliers had any size, and the fair moving scene's stalls at tick 195 returned a body at
/// 338.7 m/s (Push) and 38.5 m/s (Relax), R2's at tick 414 one at 3.9·10⁶ m/s (run logs of spec-engine-row-kernel, E24 and E25). A
/// converged exact solve can also certify a wrong face: R2's step 3, reduced to six bodies, converges 62 J above the energy bound. The
/// failure these cases exclude: a stopped or wrongly converged solve launches a part.</summary>
public sealed class StoppedSolveTests(ITestOutputHelper output)
{
    /// <summary>§7 Launch at the fixtures' default gravity, 9.81 m/s²: a passive body leaves its supports with unpaid speed below
    /// min(g × 0.05 s, √(2g · 1/64 m)) = 0.49 m/s, the speed at which a hop outlasts the shortest release hold.</summary>
    private const float LaunchSpeed = .49f;
    private const float Gravity = 9.81f;
    /// <summary>§7 Push-Out Speed, 0.15 m/s, the most a position-only recovery moves a body in one of the scene's 120 Hz ticks.</summary>
    private const float PushOutSpeed = .15f, TicksPerSecond = 120f;

    // Near-degenerate stacked faces in a Run (failure excluded: an exact solve launching a part, as an earlier stop rule launched
    // bodies at 38.5 and 338.7 m/s in this scene, or one keeping its bounds but not its targets, so a part sinks into its support). The
    // fair moving scene (RowKernelPerformanceFixtures.FairMovingScene: 210 boxes and spheres of half-size 0.1 m and 1 to 4 kg sliding
    // and rolling down fourteen lanes tilted 0.12 rad, above a floor at y = 0, all starting at rest) runs its 480 ticks. Its solves
    // need not stop: the solves that do stop, and the energy they return, are read by RedundantContactTests on its leaning stacks
    // (deferred-work.md#energy-certificate-stop-reachability). Outcomes, at every tick: the scene's kinetic plus potential energy rises
    // by at most the Launch allowance, ½ × 1 kg × (0.49 m/s)² = 0.12 J, its lightest body launched at Launch's bound, plus what Push's
    // position-only recovery may lift, m·g·v_push ÷ 120 Hz for each body (0.049 J at 4 kg), summed over every dynamic body since which
    // bodies recover in a tick is not observed here, so a correct kernel cannot fail it (the scene has no drive or store, and its
    // contacts and friction only take energy: probed, it never rises; a part launched at 38.5 m/s adds 741 J, far past the sum);
    // and no body's lowest point, a sphere's centre less its radius or a box's lowest turned corner, goes deeper than Temporary
    // Penetration, 5 mm, below its lane's top face (measured in the lane's frame, for a body above the lane's mid-plane and within its
    // footprint) or below the floor (any other body).
    [Fact]
    public void TheFairMovingSceneLaunchesAndSinksNoPart()
    {
        const float half = .1f, temporaryPenetration = .005f, laneHalfLength = 6.5f, laneHalfWidth = .3f, laneTop = .1f;
        var fixture = RowKernelPerformanceFixtures.FairMovingScene();
        var world = new LawWorld(fixture.Physics, PhysicsGpuAbi.Admission(fixture.Physics, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1))), SimulationCadence.Hz120);
        var declared = fixture.Physics.Bodies.ToArray();
        var colliders = fixture.Physics.Colliders.ToArray();
        var mass = fixture.Bodies.Select(id => declared.Single(body => body.Id == id).Mass.Value).ToArray();
        var sphere = fixture.Bodies.Select(id => colliders.Single(collider => collider.Body == id).Shape == ColliderShapeKind.Sphere).ToArray();
        // A solid sphere's moment of inertia is 0.4·m·r², a solid cube's m·(2a)² ÷ 6, at half-size a = r = 0.1 m.
        var inertia = mass.Select((m, i) => sphere[i] ? .4f * m * half * half : m * 4f * half * half / 6f).ToArray();
        var allowance = .5f * mass.Min() * LaunchSpeed * LaunchSpeed + mass.Sum() * Gravity * PushOutSpeed / TicksPerSecond;
        // A lane's frame: its centre at (0, 1, z), turned −0.12 rad about z; a body's position in it, turned back, puts the lane's top
        // face at y = 0.1 m.
        var intoLane = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .12f);
        // A body's lowest height in a frame turned by `into` from the world (identity for the floor's): a sphere's centre less its
        // radius, a box's lowest of its eight turned corners.
        static float Lowest(LawBody body, bool isSphere, Vector3 origin, Quaternion into)
        {
            var centre = Vector3.Transform(body.Position - origin, into);
            if (isSphere) return centre.Y - half;
            var lowest = float.PositiveInfinity;
            for (var c = 0; c < 8; c++)
                lowest = MathF.Min(lowest, centre.Y + Vector3.Transform(Vector3.Transform(new Vector3((c & 1) == 0 ? -half : half,
                    (c & 2) == 0 ? -half : half, (c & 4) == 0 ? -half : half), body.Rotation), into).Y);
            return lowest;
        }
        var previous = double.NaN;
        var rise = (Joules: 0d, Tick: 0);
        var deepest = (Metres: float.NegativeInfinity, Tick: 0);
        world.Step(RowKernelPerformanceFixtures.FairTicks, (tick, state) =>
        {
            var energy = 0d;
            for (var i = 0; i < fixture.Bodies.Count; i++)
            {
                var body = state[fixture.Bodies[i]];
                energy += .5 * mass[i] * body.Speed * body.Speed + .5 * inertia[i] * body.Spin * body.Spin + mass[i] * Gravity * body.Position.Y;
                var origin = new Vector3(0f, 1f, MathF.Round(body.Position.Z + 6.5f) - 6.5f);
                var lane = Vector3.Transform(body.Position - origin, intoLane);
                var onLane = lane.Y >= 0f && MathF.Abs(lane.X) <= laneHalfLength && MathF.Abs(lane.Z) <= laneHalfWidth;
                var depth = onLane ? laneTop - Lowest(body, sphere[i], origin, intoLane) : -Lowest(body, sphere[i], Vector3.Zero, Quaternion.Identity);
                if (depth > deepest.Metres) deepest = (depth, tick);
            }
            if (!double.IsNaN(previous) && energy - previous > rise.Joules) rise = (energy - previous, tick);
            previous = energy;
        }, supplied: true);
        Assert.True(rise.Joules <= allowance, $"tick {rise.Tick}: the scene's energy rose {rise.Joules:F4} J, above the Launch and push-out allowance {allowance:F3} J");
        Assert.True(deepest.Metres <= temporaryPenetration,
            $"tick {deepest.Tick}: a body's lowest point is {deepest.Metres * 1000:F2} mm below its support, deeper than Temporary Penetration");
    }

    // Stopped solves that hold hinges (RedundantContactTests reads them on contacts alone). Three to six planks of 0.3 to 5 kg are hinged
    // end to end between two posts, every second one rests on a block, and each carries two boxes of 0.1 to 20 kg. The hinges, the blocks
    // and the boxes hold the planks more often than they need. At least one solve stops in each Run of 2 s. Outcomes and the failure that
    // each excludes:
    // - a bridge that has landed is held: from 0.25 s on, when the boxes have dropped their 10 to 20 mm (0.06 s), a stopped solve leaves
    //   no contact or hinge moving 0.01 m/s past its target. Failure: the solve gives its loads away and starts from none, so what it
    //   held falls for one substep, at 9.81 m/s² ÷ 480 = 0.020 m/s. Right: 0. While the boxes land a stopped solve may leave more, for
    //   single substeps (ENGINE-SOLVER-STALL in deferred-work.md). All that a player could see of it is a hinge that opens, and the
    //   5 mm below are read from the first tick on.
    // - after a solve that calls itself converged none moves 0.007 m/s past it. Failure: a contact that the solve could meet still
    //   approaches, by 0.014 m/s at the least where it was found in a Run (RedundantContactTests). Right: 0.
    //   One solve's answer cannot be seen from outside a Run, so these two replay each substep through the solver kernel test interface.
    // - no hinge ever opens by a gap that shows, 5 mm, and after 2 s each is closed to Joint Rest Error, 0.5 mm (Physics Core §7).
    //   Failure: a bridge that comes apart, for good or for a moment.
    // - all planks sleep. Failure: stopped solves that keep the bridge moving.
    // The starts are those of the first twelve in which a solve stops. Start 2 is excepted by name from the sleep, and from nothing else:
    // its planks stay awake, as in 34 of 200 such bridges, which is the open entry ENGINE-SOLVER-STALL in deferred-work.md.
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(6, true)]
    [InlineData(9, true)]
    [InlineData(10, true)]
    public void AStoppedSolveHoldsTheHingesOfALoadedBridge(int seed, bool sleeps)
    {
        const float hingeAt = .25f, pitch = 2f * hingeAt, height = 1f, plankHalf = .11f, jointRestError = .0005f, visibleGap = .005f;
        const float stoppedMiss = .01f, convergedMiss = .007f;
        var random = new Random(seed);
        float Between(float low, float high) => low + (high - low) * random.NextSingle();
        float Mass(float low, float high) => MathF.Exp(Between(MathF.Log(low), MathF.Log(high)));
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, -.5f, 0f), new(8f, .5f, 8f), material: material);
        var count = random.Next(3, 7);
        Vector3 Hinge(int i) => new(i * pitch, height, 0f);
        void Join(GpuBodyId left, GpuBodyId right) => scene.Revolute(left, right, new(new(hingeAt, 0f, 0f), Quaternion.Identity),
            new(new(-hingeAt, 0f, 0f), Quaternion.Identity), -.4f, .4f, .02f);

        var planks = new List<GpuBodyId>();
        var previous = scene.StaticBox(Hinge(0) - new Vector3(hingeAt, 0f, 0f), new(.02f), material: material);
        for (var i = 0; i < count; i++)
        {
            planks.Add(scene.Box(Hinge(i) + new Vector3(hingeAt, 0f, 0f), new(.23f, plankHalf, .2f), Mass(.3f, 5f), material));
            Join(previous, planks[i]);
            previous = planks[i];
        }
        Join(previous, scene.StaticBox(Hinge(count) + new Vector3(hingeAt, 0f, 0f), new(.02f), material: material));
        for (var i = 0; i < count; i += 2)
            scene.StaticBox(new(i * pitch + hingeAt, height - plankHalf - .15f, 0f), new(.15f), material: material);
        for (var i = 0; i < 2 * count; i++)
            scene.Box(new(i % count * pitch + hingeAt + Between(-.05f, .05f), height + .22f + i / count * .21f, Between(-.05f, .05f)), new(.1f), Mass(.1f, 20f), material);

        // How far the two sides of hinge i are apart.
        Vector3 End(LawBody plank, float side) => plank.Position + Vector3.Transform(new Vector3(side * hingeAt, 0f, 0f), plank.Rotation);
        float Opening(LawState state, int i) => Vector3.Distance(i == 0 ? Hinge(0) : End(state[planks[i - 1]], 1f), i == count ? Hinge(count) : End(state[planks[i]], -1f));

        var world = scene.Admit();
        var ticks = 2 * world.TicksPerSecond;
        var stopped = 0; float opened = 0f, widest = 0f; var resting = 0;
        WorkshopPhysicsEngine engine = null!;
        var solves = new ReplayedSolves();
        var landed = false;
        world.Step(ticks, (tick, state) =>
        {
            landed = tick >= world.TicksPerSecond / 4;
            foreach (var solve in engine.RowDiagnostics.Solves) if (Stopped(solve)) stopped++;
            opened = 0f;
            for (var i = 0; i <= count; i++) opened = MathF.Max(opened, Opening(state, i));
            widest = MathF.Max(widest, opened);
            resting = planks.Count(state.Asleep);
        }, prepare: run =>
        {
            engine = run;
            run.RowAssembled = (_, table, bodies) => solves.Replay(RowCapture.From(run, table, bodies), landed);
        });
        output.WriteLine($"{count} planks: {stopped} stopped solves, a hinge is open {widest * 1000f:F3} mm at most and {opened * 1000f:F3} mm at the end, {resting} planks asleep; " +
            $"missed by {solves.StoppedMiss:E1} m/s where one of {solves.StoppedLanded} solves stopped after the landing, {solves.ConvergedMiss:E1} m/s where it converged");
        Assert.True(stopped > 0, "precondition: no solve stopped, so the stop rule was not read");
        Assert.True(solves.Stopped == stopped, $"precondition: {solves.Stopped} replayed solves stopped, {stopped} of the Run, so the replay is not the Run's");
        Assert.True(solves.StoppedMiss < stoppedMiss, $"on a bridge that has landed a stopped solve leaves a contact or hinge moving {solves.StoppedMiss} m/s past its target: it gave its load away");
        Assert.True(solves.ConvergedMiss < convergedMiss, $"a solve that calls itself converged leaves a contact or hinge moving {solves.ConvergedMiss} m/s past its target");
        Assert.True(widest < visibleGap, $"a hinge opens by {widest * 1000f:F2} mm, which shows");
        Assert.True(opened < jointRestError, $"after 2 s a hinge is open by {opened * 1000f:F2} mm, more than Joint Rest Error");
        if (sleeps) Assert.True(resting == count, $"after 2 s {resting} of {count} planks sleep: the stopped solves keep the others moving");
    }

    private static bool Stopped(SolveRecord solve) => solve.WorkCapStops + solve.Stalls + solve.CertificateStops > 0;

    /// <summary>Solves a Run's substeps a second time, as it goes, and reads how far each solve of Push and Relax leaves the contacts and
    /// hinges it holds from their targets: a contact that approaches faster than it may, a hinge that moves either way.</summary>
    private sealed class ReplayedSolves
    {
        private const float Step = 1f / 480f;
        private readonly SubstepPasses _passes = new();

        private bool _landed;

        public int Stopped { get; private set; }
        public int StoppedLanded { get; private set; }
        /// <summary>Read only after the landing.</summary>
        public float StoppedMiss { get; private set; }
        public float ConvergedMiss { get; private set; }

        public void Replay(RowCapture capture, bool landed)
        {
            _landed = landed;
            var push = Diagnostics(); var relax = Diagnostics();
            _passes.Push(capture.Table, capture.Bodies, Step, push);
            Read(push, SolverPass.Push, _passes.PushVelocity, _passes.PushSpin);
            _passes.Finish(capture.Table, capture.Bodies, Step, relax, new LedgerPayers());
            Read(relax, SolverPass.Relax, capture.Bodies.Velocity, capture.Bodies.Spin);
        }

        private static SolverDiagnostics Diagnostics()
        {
            var diagnostics = new SolverDiagnostics();
            diagnostics.BeginTick(); diagnostics.BeginSubstep();
            return diagnostics;
        }

        /// <summary>The pass records one solve per island, in the order of the islands.</summary>
        private void Read(SolverDiagnostics diagnostics, SolverPass pass, Vector3[] velocity, Vector3[] spin)
        {
            for (var island = 0; island < _passes.Islands.IslandCount; island++)
            {
                var solve = diagnostics.Solves[island];
                Assert.Equal(pass, solve.Pass);
                var view = _passes.Islands.ViewOf(island);
                var bodies = _passes.Islands.IslandBodies(island).ToArray();
                Vector3[] v = [.. bodies.Select(b => velocity[b])], w = [.. bodies.Select(b => spin[b])];
                var miss = 0f;
                for (var r = 0; r < view.RowCount; r++)
                {
                    if (!Admitted(view, r, pass) || view.Measure[r] != RowMeasure.Linear || !float.IsPositiveInfinity(view.Upper[r])) continue;
                    var shortfall = view.Target[r] - view.RowVelocity(r, v, w);
                    miss = MathF.Max(miss, view.Lower[r] < 0f ? MathF.Abs(shortfall) : shortfall);
                }
                if (!StoppedSolveTests.Stopped(solve)) { ConvergedMiss = MathF.Max(ConvergedMiss, miss); continue; }
                Stopped++;
                if (!_landed) continue;
                StoppedLanded++;
                StoppedMiss = MathF.Max(StoppedMiss, miss);
            }
        }
    }

    // A converged exact solve whose returned state breaks E(v) ≤ E(v*) + Σ λ·t certified a wrong face: R2's step 3, reduced to six
    // bodies, converges 62 J above that bound and returns a body 10.6 m/s faster. The energy certificate stops it, and the stop rule
    // returns a state within the bound. Owner-delegated exception (coordinator, 19 December 2026), on its captured view: no Run has
    // reached a certificate stop (the fair moving scene, 12 stalls and 0 certificate stops; R2 for 840 ticks, 96 stalls and 0); the
    // engine kernel performance stories decide whether one can be reached or the stop is deleted, and this view goes with that
    // decision (deferred-work.md#energy-certificate-stop-reachability).
    [Fact]
    public void AnExactSolveThatBreaksTheEnergyCertificateEndsByTheStopRuleAndLaunchesNoPart()
    {
        const string fixture = "r2-tick414-step3-certificate.view";
        var (view, pass) = RowViewFixtureFile.Read(fixture);
        var (result, diagnostics) = SolveRecorded(view, pass);

        AssertWithinEnergyBound(fixture, view, pass, result);
        Assert.Equal((1, 0, 0), (diagnostics.CertificateStops(0), diagnostics.Stalls(0), diagnostics.WorkCapStops(0)));
    }

    /// <summary>E(after) ≤ E(start) + Σ λ·t + ½·m_min·v_L², the allowance being the island's lightest body at the Launch bound, so any
    /// launch of any part exceeds it; and no body leaves faster than the fastest entered plus the Launch bound.</summary>
    private static void AssertWithinEnergyBound(string fixture, RowView view, SolverPass pass, KernelResult result)
    {
        Assert.False(result.Discarded);
        var (velocity, spin) = After(view, result);
        var start = 0f; var end = 0f; var lightest = float.PositiveInfinity;
        for (var b = 0; b < view.BodyCount; b++)
        {
            start += KineticEnergy(view, b, view.Velocity[b], view.Spin[b]);
            end += KineticEnergy(view, b, velocity[b], spin[b]);
            lightest = MathF.Min(lightest, 1f / view.InverseMass[b]);
        }
        var work = 0f;
        for (var r = 0; r < view.RowCount; r++) if (Admitted(view, r, pass)) work += result.Lambda[r] * view.Target[r];
        var allowance = .5f * lightest * LaunchSpeed * LaunchSpeed;
        Assert.True(end <= start + work + allowance,
            $"{fixture}: kinetic energy {end} J after the solve, {start} J at its start, target work {work} J");
        var before = MaxSpeed(view.Velocity, view.BodyCount);
        var after = MaxSpeed(velocity, view.BodyCount);
        Assert.True(after <= before + LaunchSpeed, $"{fixture}: a body leaves at {after} m/s; the fastest entered at {before} m/s");
    }

    private static (KernelResult Result, SolverDiagnostics Diagnostics) SolveRecorded(RowView view, SolverPass pass)
    {
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick();
        diagnostics.BeginSubstep();
        var result = new IslandKernel().Solve(view, pass);
        diagnostics.RecordSolve(pass, view, result);
        diagnostics.EndTick();
        return (result, diagnostics);
    }

    private static bool Admitted(RowView view, int r, SolverPass pass) =>
        (view.PassMask[r] & (RowPasses)(1 << (int)pass)) != 0 &&
        view.Bound[r] != RowBoundKind.Coulomb && view.Softness[r] != RowSoftness.Declared;

    private static (Vector3[] Velocity, Vector3[] Spin) After(RowView view, KernelResult result)
    {
        var velocity = new Vector3[view.BodyCount]; var spin = new Vector3[view.BodyCount];
        for (var b = 0; b < view.BodyCount; b++)
        {
            velocity[b] = view.Velocity[b] + result.DeltaVelocity[b];
            spin[b] = view.Spin[b] + result.DeltaSpin[b];
        }
        return (velocity, spin);
    }

    private static float MaxSpeed(Vector3[] velocity, int bodies)
    {
        var max = 0f;
        for (var b = 0; b < bodies; b++) max = MathF.Max(max, velocity[b].Length());
        return max;
    }

    private static float KineticEnergy(RowView view, int b, Vector3 velocity, Vector3 spin)
    {
        var energy = .5f * velocity.LengthSquared() / view.InverseMass[b];
        var inverse = view.InversePrincipalMoment[b];
        for (var k = 0; k < 3; k++)
        {
            var moment = k == 0 ? inverse.X : k == 1 ? inverse.Y : inverse.Z;
            var about = Vector3.Dot(view.PrincipalAxis[3 * b + k], spin);
            if (moment > 0f) energy += .5f * about * about / moment;
        }
        return energy;
    }
}
