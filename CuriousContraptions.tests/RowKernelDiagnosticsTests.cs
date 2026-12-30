using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The solver diagnostics read (story ENGINE-ROW-KERNEL, solver diagnostics read; a test interface) and the architecture guards
/// read through it: G1, the L6 invocations per substep on a designed Run, and G5, the performance criterion's compared counters R2 and
/// R5 on their committed fixtures, each read from the Run's own engine. The recorder's shortfall and residual records are read on
/// built records: no Run sets a drive's shortfall to a chosen size, since excess arises only from a stop-rule-ended solve or a Declared
/// re-solve, and the Runs only add it as slack; no delivered Run has a conflicting redundant row set; that one is sub-slice B's
/// <see cref="RedundantRowFitTests"/>. Its allocation measurement and its refusals are read on records no Run can stage (stated in
/// that test).</summary>
public sealed class RowKernelDiagnosticsTests(ITestOutputHelper output)
{
    private const float Step = 1f / 480f;

    /// <summary>The L6 calls (Push, Relax, PostBounce, Kick) of every substep of G1's fixture, each with the time its substep ends, and
    /// box A's and ball B's touched static bodies per tick, at the tick's end time: the distinct static bodies among the body's contacts
    /// with gap ≤ 0 in the tick's substeps (read as <see cref="RestitutionRunTests"/> reads its tile drop's touched tiles; B's all 0
    /// when the fixture has no ball).</summary>
    private static (List<(float Time, (int Push, int Relax, int PostBounce, int Kick) Calls)> Calls, List<(float Time, int Tiles)> ATouched,
        List<(float Time, int Tiles)> BTouched) G1Calls(bool thirdRestingBoxAndNoBall)
    {
        const float runSeconds = .35f;
        var tile = new Vector3(.15f, .1f, .15f);
        var support = new LawMaterial(1f, .5f, .5f, 0f);
        var dropped = new LawMaterial(.5f, .5f, .5f, 0f);
        var scene = new LawScene(bench: false);
        // Boxes at rest, each a 0.2 m cube on its own static tile (top y = 1 m), its bottom face on the tile: one island each.
        foreach (var x in thirdRestingBoxAndNoBall ? new[] { -3f, 3f, 6f } : new[] { -3f, 3f })
        {
            scene.StaticBox(new(x, .9f, 0f), tile, material: support);
            scene.Box(new(x, 1.1f, 0f), new(.1f), 1f, dropped);
        }
        // Box A, 0.2 × 0.1 × 0.2 m, its bottom 0.2 m above two static tiles that meet under its centre.
        scene.StaticBox(new(-.15f, .9f, 0f), tile, material: support);
        scene.StaticBox(new(.15f, .9f, 0f), tile, material: support);
        var boxA = scene.Box(new(0f, 1.25f, 0f), new(.1f, .05f, .1f), 1f, dropped);
        GpuBodyId? ballB = null;
        if (!thirdRestingBoxAndNoBall)
        {
            // Ball B, radius 0.1 m, its bottom 0.44 m above a static non-catalogue ContactWork owner, target speed 4 m/s, 50 J store.
            var owner = scene.StaticBox(new(0f, .9f, 3f), new(.2f, .1f, .2f), material: support);
            var ball = scene.Sphere(new(0f, 1.54f, 3f), .1f, 1f, dropped, Vector3.Zero, Vector3.Zero, 0f, LawScene.Gravity);
            scene.ContactWork(owner, new(BodyTargetKind.NamedBody, ball), 4f, 50f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
            ballB = ball;
        }
        var world = scene.Admit();
        WorkshopPhysicsEngine engine = null!;
        var a = world.Scene.Layout.GetBodySlot(boxA);
        var b = ballB is { } named ? world.Scene.Layout.GetBodySlot(named) : -1;
        var calls = new List<(float, (int, int, int, int))>();
        var aTouched = new List<(float, int)>();
        var bTouched = new List<(float, int)>();
        var (aTiles, bTiles) = (0, 0);
        int Touching(int slot) => engine.CapturedSources.Contacts
            .Where(p => p.Gap <= 0f && (p.A.BodySlot == slot || p.B.BodySlot == slot) &&
                (p.A.Motion == RigidMotionKind.Static || p.B.Motion == RigidMotionKind.Static))
            .Select(p => p.A.Motion == RigidMotionKind.Static ? p.A.BodySlot : p.B.BodySlot).Distinct().Count();
        world.Step((int)MathF.Round(runSeconds * world.TicksPerSecond), (tick, _) =>
        {
            var diagnostics = engine.RowDiagnostics;
            for (var s = 0; s < diagnostics.Substeps; s++)
                calls.Add(((diagnostics.Substeps * (tick - 1) + s + 1) / (float)(diagnostics.Substeps * world.TicksPerSecond),
                    (diagnostics.Calls(s, SolverPass.Push), diagnostics.Calls(s, SolverPass.Relax), diagnostics.Calls(s, SolverPass.PostBounce),
                        diagnostics.Calls(s, SolverPass.Kick))));
            aTouched.Add((tick / (float)world.TicksPerSecond, aTiles));
            bTouched.Add((tick / (float)world.TicksPerSecond, bTiles));
            (aTiles, bTiles) = (0, 0);
        }, prepare: e =>
        {
            engine = e;
            engine.RowAssembled = (_, _, _) => (aTiles, bTiles) = (Math.Max(aTiles, Touching(a)), Math.Max(bTiles, Touching(b)));
        });
        return (calls, aTouched, bTouched);
    }

    /// <summary>Architecture guard G1 (epics.md, story ENGINE-ROW-KERNEL, Architecture guards): L6 runs once per island per pass and
    /// once per restitution or kick group, never per row, contact or trial (failure excluded: a surviving trial, round or replay loop
    /// re-solving a substep, or a pass invoked per contact pair or per row). One fixture with time-separated events, its counts fixed by
    /// its design (Physics Core §5.6 items 4 and 5), gravity 9.81 m/s², bounce threshold 0.5 m/s and pair restitution 0.5 throughout:
    /// <list type="bullet">
    /// <item>two boxes at rest on separate static tiles, one island each, so every substep away from a landing records (Push, Relax,
    /// PostBounce, Kick) = (2, 2, 0, 0), where a per-row invocation would record one call per row, several per box;</item>
    /// <item>box A dropped flat 0.2 m across the joint of two static tiles lands (predicted √(2 × 0.2 m ÷ g) = 0.20 s, at 1.98 m/s): one
    /// restitution group over both tile contacts, so one PostBounce call in one substep, where a per-contact invocation records 2;</item>
    /// <item>ball B dropped 0.44 m onto the ContactWork owner lands (predicted 0.30 s, at 2.94 m/s) and is kicked to 4 m/s: one
    /// PostBounce and one Kick call in its landing substep (a kicked landing also bounces); it returns after 0.8 s and A lands again at
    /// 0.40 s, both after the Run's 0.35 s.</item>
    /// </list>
    /// Each landing is observed, not predicted: the end of the first tick in which that body touches a static body with gap ≤ 0 (the
    /// predicted times only keep the two landings 0.1 s apart, five windows). So PostBounce falls in exactly two substeps, one call
    /// each, one within 0.02 s of each observed landing, and Kick totals 1, in B's landing substep. Substeps within 0.02 s of a landing
    /// are left out of the steady count, since a landing body is an island of its own there.
    /// Positive control, the same fixture with a third resting box and no ball B: (3, 3, 0, 0) away from A's landing, PostBounce in exactly
    /// one substep (A's), Kick 0, so the steady count follows the islands the scene holds.</summary>
    [Fact]
    public void GuardG1L6RunsOncePerIslandAndOncePerRestitutionOrKickGroup()
    {
        const float window = .02f;
        static bool Near(float time, float landing) => MathF.Abs(time - landing) <= window;
        static float Lands(List<(float Time, int Tiles)> touched) => touched.FirstOrDefault(t => t.Tiles > 0, (Time: -1f, Tiles: 0)).Time;
        var (fixture, fixtureTouched, ballTouched) = G1Calls(thirdRestingBoxAndNoBall: false);
        var (control, controlTouched, _) = G1Calls(thirdRestingBoxAndNoBall: true);
        var (aLands, bLands, controlALands) = (Lands(fixtureTouched), Lands(ballTouched), Lands(controlTouched));
        Assert.True(aLands > 0f && bLands > 0f && controlALands > 0f,
            $"precondition: box A lands at {aLands} s, ball B at {bLands} s and the control's box A at {controlALands} s (−1: never)");
        int TilesAtALanding(List<(float Time, int Tiles)> touched, float landing) => touched.Where(t => Near(t.Time, landing)).Max(t => t.Tiles);
        foreach (var (name, calls, steady, touched, landing) in new[] { ("fixture", fixture, (2, 2, 0, 0), fixtureTouched, aLands),
            ("control", control, (3, 3, 0, 0), controlTouched, controlALands) })
            output.WriteLine($"G1 {name}: {calls.Count} substeps; box A lands at {landing:F4} s on {TilesAtALanding(touched, landing)} tile(s); " +
                "off-steady: " + string.Join("; ", calls.Where(c => c.Calls != steady).Select(c => $"{c.Time:F4} s {c.Calls}")));
        output.WriteLine($"G1 fixture: ball B lands at {bLands:F4} s");
        // Fixture validity: box A lands across the joint, on both tiles, so its one PostBounce call is one group over two contact pairs.
        Assert.True(TilesAtALanding(fixtureTouched, aLands) >= 2,
            $"precondition: box A touches {TilesAtALanding(fixtureTouched, aLands)} tile(s) at its landing");
        Assert.True(TilesAtALanding(controlTouched, controlALands) >= 2,
            $"precondition: the control's box A touches {TilesAtALanding(controlTouched, controlALands)} tile(s) at its landing");

        var offSteady = fixture.Where(c => !Near(c.Time, aLands) && !Near(c.Time, bLands) && c.Calls != (2, 2, 0, 0)).ToArray();
        Assert.True(offSteady.Length == 0, "fixture substeps away from the landings not at (2, 2, 0, 0): " + string.Join("; ", offSteady));
        var bounces = fixture.Where(c => c.Calls.PostBounce > 0).ToArray();
        Assert.True(bounces.Length == 2 && bounces.All(c => c.Calls.PostBounce == 1) && Near(bounces[0].Time, aLands) &&
            Near(bounces[1].Time, bLands), "fixture PostBounce substeps: " + string.Join("; ", bounces));
        var kicks = fixture.Where(c => c.Calls.Kick > 0).ToArray();
        Assert.True(kicks.Sum(c => c.Calls.Kick) == 1 && kicks[0].Time == bounces[1].Time,
            "fixture Kick substeps: " + string.Join("; ", kicks));

        var controlOffSteady = control.Where(c => !Near(c.Time, controlALands) && c.Calls != (3, 3, 0, 0)).ToArray();
        Assert.True(controlOffSteady.Length == 0, "control substeps away from A's landing not at (3, 3, 0, 0): " + string.Join("; ", controlOffSteady));
        var controlBounces = control.Where(c => c.Calls.PostBounce > 0).ToArray();
        Assert.True(controlBounces.Length == 1 && controlBounces[0].Calls.PostBounce == 1 && Near(controlBounces[0].Time, controlALands),
            "control PostBounce substeps: " + string.Join("; ", controlBounces));
        Assert.Equal(0, control.Sum(c => c.Calls.Kick));
    }

    /// <summary>Steps <paramref name="fixture"/> through the production engine (<see cref="LawWorld.Step"/>, every drive's route closed)
    /// for <paramref name="ticks"/> ticks, handing each tick's solver diagnostics read to <paramref name="observe"/>.</summary>
    private static LawState Run(FixtureScene fixture, int ticks, Action<int, SolverDiagnostics, LawState> observe,
        Action<WorkshopPhysicsEngine>? prepare = null)
    {
        var world = new LawWorld(fixture.Physics, PhysicsGpuAbi.Admission(fixture.Physics, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1))), SimulationCadence.Hz120);
        WorkshopPhysicsEngine engine = null!;
        return world.Step(ticks, (tick, state) => observe(tick, engine.RowDiagnostics, state), supplied: true, prepare: e =>
        {
            engine = e;
            prepare?.Invoke(e);
        });
    }

    /// <summary>Architecture guard G5, R5's compared counter (epics :4681–:4682, the compared counters; failure excluded: a drive or an
    /// airflow load adding solves per substep, as a trial replay would): over the fixture's 600 measured ticks after its 2 s settle, the mean bodies solved
    /// per substep (each solve's body count summed over the substep's passes) is at most the replaced engine's 12.574 (its measured
    /// before-value, run log of spec-engine-row-kernel: 50.2950 per tick, three trial solves per substep from the continuous airflow
    /// trial). Preconditions, so the counter is read on the loaded scene the definition names: the rotor turns at its grant-limited
    /// bound against the damper, 1 N·m ÷ 0.2 N·m·s/rad = 5 rad/s (4.91 rad/s at the end of the settle; within 10 %, where an unpowered
    /// drive leaves it at 0), and the airflow pushes the plate off its hanging pose along the jet (its centre more than 1 cm downstream of
    /// x = 3 m; a 2 N jet on the 1 kg plate holds it about 5 cm out, an unpowered jet leaves it hanging at 3 m). Lower bound, so a
    /// counter that drops solves cannot pass vacuously: the mean is at least 2, the fixture's two dynamic bodies (rotor and plate), each
    /// an island of its own and awake, so each solved at least once per substep.</summary>
    [Fact]
    public void R5sBodiesSolvedPerSubstepStayWithinTheReplacedEngines()
    {
        var fixture = RowKernelPerformanceFixtures.DriveAndAirflow();
        long bodies = 0, substeps = 0;
        var final = Run(fixture, RowKernelPerformanceFixtures.SettleTicks + RowKernelPerformanceFixtures.MeasuredTicks, (tick, diagnostics, _) =>
        {
            if (tick <= RowKernelPerformanceFixtures.SettleTicks) return;
            for (var s = 0; s < diagnostics.Substeps; s++, substeps++) bodies += diagnostics.BodiesSolved(s);
        });
        var (rotor, plate) = (final[fixture.Bodies[0]], final[fixture.Bodies[1]]);
        var mean = (double)bodies / substeps;
        output.WriteLine($"R5: {mean:F4} bodies solved per substep over {substeps} substeps; rotor {rotor.Angular.Length():F3} rad/s, " +
            $"plate centre x {plate.Position.X:F4} m");
        Assert.InRange(rotor.Angular.Length(), 4.5f, 5.5f);
        Assert.True(plate.Position.X > 3.01f, $"precondition: the jet holds the plate at x = {plate.Position.X:F4} m");
        Assert.True(mean >= 2, $"precondition: R5 counts {mean:F4} bodies solved per substep, under the fixture's two awake bodies");
        Assert.True(mean <= 12.574, $"R5 solves {mean:F4} bodies per substep, above the replaced engine's 12.574");
    }

    /// <summary>Architecture guard G5, R2's compared counter (epics :4680–:4682; failure excluded: candidate pairs growing while
    /// contacts do not): L3's candidate pairs per contact produced, the mean candidate pairs per tick over the mean contacts produced (touching collider pairs)
    /// per tick, is at most the replaced engine's 50.1585 on its own pile (run log of spec-engine-row-kernel: 79,077.27 pairs and
    /// 1,576.55 contacts per tick). Both are read over the same window, the story's: the fixture settles for its 2 s, then the ratio is
    /// taken over all 600 measured ticks, as the before-value was (stage 0, run log E13), so a pile that shifts later in the window,
    /// as this one does (a body reaching about 1 m/s), is compared with the replaced engine over the same stretch. The 840 ticks of the
    /// 256-body pile run for a few minutes, the price of comparing like with like (coordinator ruling 6 of 13 December 2026, run log E46).
    /// Lower bounds, so a counter reading nothing cannot pass vacuously: the pile on its floor produces contacts (more than 0), and every
    /// contact produced is one of L3's candidate pairs, so the pairs are at least the contacts. Calibration of the guard's contact
    /// counter, so an inflated or loose counter cannot pass by shrinking the ratio (the diagnostics read is the guard's own interface;
    /// the hook read that stages the open pair is a labelled setup precondition, testing guidance, setup preconditions):
    /// - on R1's resting 8 × 8 grid each box touches only the floor (the boxes stand 0.05 m apart), and L3 runs once a substep, four a
    ///   tick, so once they lie still and before they sleep (tick 50 of the 60 a body must be quiet for; the contacts of a sleeping island
    ///   are not worked) a tick's contacts produced are 4 × 64 = 256 box–floor pairs, asserted exactly: the count is the
    ///   contract (64 boxes × 4 L3 passes). A counter of contact points reads 4 × 256 = 1,024 (four corners a box), one counting each
    ///   pair twice 512, and one counting once a tick 64;
    /// - a box held 2 mm above a static floor (gravity 0, at rest) is inside the narrowphase margin, which admits pairs within 4 mm at
    ///   rest (Physics Core §5.2 item 4), but not touching: precondition, its floor pair enters L3 with open points (gap &gt; 0) and none
    ///   touching. Its tick produces 0 contacts; a counter that drops the touching filter (gap ≤ 0) reads 4, one pair a substep.
    /// ENGINE-SPATIAL-QUERIES E12 (failure excluded: candidates fattened by a body's possible reach instead of its motion): on R1's
    /// resting grid the boxes stand 0.05 m apart and at rest their margin is the 4 mm slop, so the tick's candidate pairs are exactly the
    /// 256 box–floor pairs; the replaced engine's fattening made 2,440. On R2's moving pile, on the first substep of every 60th measured
    /// tick (ten ticks), L3's candidate pairs equal the D3 definition evaluated over every collider pair at the engine's own poses and
    /// velocities (<see cref="SpatialQueryTests.D3Reference"/>): no fattening beyond each collider's own motion margin, and no pair
    /// lost to culling.</summary>
    [Fact]
    public void R2sCandidatePairsPerContactStayWithinTheReplacedEngines()
    {
        long grid = 0, gridPairs = 0;
        const int settled = 50;
        Run(RowKernelPerformanceFixtures.RestingGrid(8), settled, (tick, diagnostics, _) =>
        {
            if (tick == settled) (grid, gridPairs) = (diagnostics.ContactsProduced, diagnostics.CandidatePairs);
        });
        var (held, open, touching) = HeldAboveTheFloor();
        output.WriteLine($"G5 calibration: the resting grid's last tick produced {grid} contacts from {gridPairs} candidate pairs; the held " +
            $"box's {held}, with at most {open} open and {touching} touching points a substep");
        Assert.Equal(256, grid);
        Assert.Equal(256, gridPairs);
        Assert.True(open > 0 && touching == 0,
            $"precondition: the held box's floor pair entered L3 open ({open} points with a positive gap, {touching} touching)");
        Assert.Equal(0, held);
        const int measured = RowKernelPerformanceFixtures.MeasuredTicks;
        const int settle = RowKernelPerformanceFixtures.SettleTicks;
        var fixture = RowKernelPerformanceFixtures.MixedPile();
        long pairs = 0, contacts = 0, sampled = 0;
        var reference = new HashSet<(int, int)>();
        var sampling = false;
        Run(fixture, settle + measured, (tick, diagnostics, _) =>
        {
            sampling = tick >= settle && (tick + 1 - settle) % 60 == 0;
            if (tick <= settle) return;
            pairs += diagnostics.CandidatePairs;
            contacts += diagnostics.ContactsProduced;
        }, engine => engine.RowAssembled = (substep, _, _) =>
        {
            if (!sampling || substep != 0) return;
            SpatialQueryTests.D3Reference(engine.CapturedSources, reference);
            Assert.Equal(reference.Count, engine.CapturedCandidatePairs);
            sampled++;
        });
        var ratio = (double)pairs / contacts;
        output.WriteLine($"R2: {pairs / (double)measured:F2} candidate pairs and {contacts / (double)measured:F2} contacts per tick over " +
            $"{measured} ticks, ratio {ratio:F4}");
        Assert.Equal(measured / 60, sampled);
        Assert.True(contacts > 0, "precondition: the pile produced no contacts in the measured window");
        Assert.True(pairs >= contacts, $"precondition: {pairs} candidate pairs, fewer than the {contacts} contacts produced");
        Assert.True(ratio <= 50.1585, $"R2 makes {ratio:F4} candidate pairs per contact, above the replaced engine's 50.1585");
    }

    /// <summary>G5's open-pair calibration: a 0.2 m box held 2 mm above a static floor (gravity 0, at rest), stepped for 50 ticks, before
    /// it sleeps, through the production engine. Returns, for the last tick, the contacts produced and the most open (gap &gt; 0) and touching (gap ≤ 0) L3
    /// points in one of its substeps, read through the row hook as the setup precondition on the same tick as the counter.</summary>
    private static (long Produced, int Open, int Touching) HeldAboveTheFloor()
    {
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, -.5f, 0f), new(1f, .5f, 1f), material: material);
        scene.Box(new(0f, .102f, 0f), new(.1f), 1f, material, gravity: 0f);
        var world = scene.Admit();
        WorkshopPhysicsEngine engine = null!;
        var (open, touching) = (0, 0);
        (long Produced, int Open, int Touching) last = default;
        const int ticks = 50;
        world.Step(ticks, (tick, _) =>
        {
            if (tick == ticks) last = (engine.RowDiagnostics.ContactsProduced, open, touching);
            (open, touching) = (0, 0);
        }, prepare: e =>
        {
            engine = e;
            engine.RowAssembled = (_, _, _) =>
            {
                open = Math.Max(open, engine.CapturedSources.Contacts.Count(p => p.Gap > 0f));
                touching = Math.Max(touching, engine.CapturedSources.Contacts.Count(p => p.Gap <= 0f));
            };
        });
        return last;
    }

    /// <summary>Shortfalls are kept per row and substep, and a redundant set's residual is the tick's largest: two conflicting welds
    /// (the redundant-row fit's rig) report 0.003 m, the larger of their errors. Built records: no Run sets a drive's shortfall to a
    /// chosen size, since excess arises only from a stop-rule-ended solve or a Declared re-solve, and the Runs only add it as slack; no
    /// delivered Run has a conflicting redundant row set; that one is sub-slice B's <see cref="RedundantRowFitTests"/>.</summary>
    [Fact]
    public void ShortfallsAndTheLargestRedundantResidualAreRecorded()
    {
        var view = new RowView { Step = Step };
        view.Begin(1, 2);
        view.SetBody(0, 1, 1f, Quaternion.Identity, Vector3.One, Vector3.Zero, Vector3.Zero);
        foreach (var (target, scale, error) in new[] { (.04f, 1f, -.003f), (.12f, 2f, .001f) })
        {
            var row = view.AddRow(RowSoftness.Soft, RowBoundKind.Fixed, RowPasses.Push, target);
            view.AddEntry(0, scale * Vector3.UnitX, Vector3.Zero);
            view.Error[row] = error; view.PushCap[row] = RowAssembly.PushSpeed;
        }
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick();
        diagnostics.BeginSubstep();
        diagnostics.BeginSubstep();
        diagnostics.RecordSolve(SolverPass.Push, view, new IslandKernel().Solve(view, SolverPass.Push));
        var key = new RowWarmKey(RowSourceTable.Drives, 3, 0, 0, 0);
        diagnostics.RecordShortfall(key, .3f);
        diagnostics.EndTick();

        Assert.Equal(2, diagnostics.Substeps);
        Assert.Equal(.003f, diagnostics.ResidualMetres);
        Assert.Equal(new ShortfallRecord(1, key, .3f), Assert.Single(diagnostics.Shortfalls.ToArray()));
    }

    /// <summary>The tick's managed allocation is measured on the recording thread (no Run injects a known allocation): a 1 MiB array
    /// allocated inside the tick is counted (positive control), and once its columns have grown the recorder itself allocates nothing over
    /// a tick of 200 records. The measured tick runs fully optimised inside a no-GC region (<see cref="ThreadAllocations"/>).</summary>
    [Fact]
    public void TheTicksManagedAllocationIsMeasuredAndRecordingAllocatesNothing()
    {
        var view = new RowView();
        view.Begin(1, 0);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        var diagnostics = new SolverDiagnostics();
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        void Tick(bool allocate)
        {
            diagnostics.BeginTick();
            diagnostics.BeginSubstep();
            for (var i = 0; i < 200; i++) diagnostics.RecordSolve(SolverPass.Relax, view, result);
            diagnostics.RecordPairs(5, 2);
            if (allocate) GC.KeepAlive(new byte[1 << 20]);
            diagnostics.EndTick();
        }
        Tick(false);
        ThreadAllocations.WithoutCollection(() => Tick(false));
        Assert.Equal(0, diagnostics.AllocatedBytes);
        Tick(true);
        Assert.True(diagnostics.AllocatedBytes >= 1 << 20, $"{diagnostics.AllocatedBytes} bytes");
    }

    /// <summary>Recording needs an open tick and substep (no Run records outside one): a solve recorded on a recorder never opened,
    /// after the tick has closed, or in a tick with no open substep, is a typed refusal, not a silent count.</summary>
    [Fact]
    public void RecordingOutsideAnOpenTickAndSubstepIsRefused()
    {
        var view = new RowView();
        view.Begin(1, 0);
        var result = new IslandKernel().Solve(view, SolverPass.Relax);
        var diagnostics = new SolverDiagnostics();
        Assert.Throws<InvalidOperationException>(() => diagnostics.RecordSolve(SolverPass.Relax, view, result));
        diagnostics.BeginTick();
        diagnostics.BeginSubstep();
        diagnostics.RecordSolve(SolverPass.Relax, view, result);
        diagnostics.EndTick();
        Assert.Throws<InvalidOperationException>(() => diagnostics.RecordSolve(SolverPass.Relax, view, result));
        diagnostics.BeginTick();
        Assert.Throws<InvalidOperationException>(() => diagnostics.RecordSolve(SolverPass.Relax, view, result));
    }
}
