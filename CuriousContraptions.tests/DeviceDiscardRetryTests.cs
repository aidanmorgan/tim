using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL acceptance (epics :4652, first half): a device-level discard and retry leaves no carried state from the
/// discarded candidate. The device (<see cref="WorkshopGpuDevice"/> on <c>BrowserGpuTransport</c>) stages a candidate tick, discards it,
/// and retries the tick; <c>BrowserGpuTransport.Discard</c> rolls the engine's carried state (the row warm store, capture reactions,
/// chamber departures and shaft allowances) back to the committed tick, the device drops the candidate's interactions, and the next
/// tick's prologue rebuilds the <c>ContactWork</c> release reader from the committed world and interactions. Each carrier rig runs
/// four phases, each compared with a fresh Run of the same construction at the same tick: a discarded staged tick and its retry; two
/// discards before the retry; a discard of the first tick after Run; and Reset then a replay. Each moving body's committed velocity
/// matches the fresh Run's linear within the Untouched Motion bound, 10⁻³ m/s, and angular within 10⁻³ m/s ÷ r_b, r_b the body's
/// largest distance from its centre of mass to a collider point, so its spin's surface speed is held to the same 10⁻³ m/s. A control
/// on the discarded candidate shows it carried the state its rig's defect would leak, and a control before Reset shows the rigs with
/// a battery were driven. A fifth phase, on the Windmill and Cannon rigs, discards a tick after committed ticks whose carried state the
/// retry depends on, so a no-op Keep shows: the Windmill's driven shaft allowance, and the Cannon's chamber departure, which the
/// discarded candidate also ends, so a Discard that does not restore an ended departure shows too. The carriers' own keep, discard
/// and Clear contracts that no Run observes stay in <see cref="CarriedStateRollbackTests"/>.</summary>
public sealed class DeviceDiscardRetryTests(ITestOutputHelper output)
{
    public enum CarrierRig { ConveyorAndBall, ShaftFanAndWindmill, FiniteWorkActuator, Bumper }

    /// <summary>A rig: its construction; its moving bodies with r_b (m); the battery its candidate is staged with enabled, when it has
    /// one; the tick count its staged tick follows, or the event the staged tick is the first of, found on the fresh Run within
    /// <paramref name="Guard"/> ticks; its defect's failure note; and, for a rig whose committed ticks after that staged tick's
    /// predecessor carry state a no-op <c>Keep</c> would lose, the keep phase's committed ticks (with its battery held enabled, when it
    /// has one) and that defect's failure note.</summary>
    private sealed record Carrier(WorkshopConstruction Construction, (GpuBodyId Body, float Reach)[] Moving, GpuBodyId? StagedBattery,
        int Guard, Func<WorkshopRead, bool>? Event, string Defect, (int Ticks, string Defect)? Keep = null);

    /// <summary>The Bumper's catalogue TargetSpeed: its default strength, 8 m/s (CAT-015 §8, <c>PlacedParts.Bumper</c>).</summary>
    private const float BumperTargetSpeed = 8f;
    private const int Settle = 30;
    /// <summary>The driven-Keep phase's committed ticks with the battery held enabled, 0.2 s: the Fan shaft reaches the Motor's 6 rad/s
    /// within 35 substeps (0.17 rad/s a substep, run log E8).</summary>
    private const int DrivenTicks = 24;
    private static readonly float MotorRotorReach = MathF.Sqrt(.3f * .3f + .065f * .065f);

    private static WorkshopConstruction Ordered(IWorkshopInstance[] parts, bool reversed, params WorkshopConnection[] connections) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(reversed ? parts.Reverse().ToArray() : parts), Connections: new(connections));

    private static GpuBodyId Rotor(WorkshopConstruction rig, ulong part) => rig.Instances.Identities[new(part)].Hinges[0].Body;

    private static Carrier Rig(CarrierRig kind, bool reversed) => kind switch
    {
        CarrierRig.ConveyorAndBall => Conveyor(reversed),
        CarrierRig.ShaftFanAndWindmill => Windmill(reversed),
        CarrierRig.FiniteWorkActuator => Cannon(reversed),
        CarrierRig.Bumper => Bumper(reversed),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Undefined carrier rig.")
    };

    /// <summary>Warm store: a Basketball resting on a Conveyor whose Motor's battery is authored disabled; the candidate drives the belt
    /// under the ball (its friction and drive rows carry impulses no committed tick has). r_b: the Basketball's seam stripe 0.35 m
    /// (ball.tscn, the torus's outer radius); the Conveyor roller, a 0.16 m cylinder 1.3 m wide, √(0.16² + 0.65²); the Motor rotor, a
    /// 0.3 m cylinder 0.13 m wide, √(0.3² + 0.065²).
    /// Hand model of the defect (two coordinates, the ball's contact slip and the shared roller–Motor spin; ℓ_k the substep's friction impulse and σ_k their running sum, both over the leaked 6.1 × 10⁻³ N·s): ℓ₀ = 1, σ₀ = 0; ℓ_k = ℓ_{k−1} − (1 − ρ)(σ_{k−1} + ℓ_{k−1}), σ_k = σ_{k−1} + ℓ_k, ρ = (c − c′) ÷ (a + c) = 0.74; so σ₁…σ₄ = 0.74, 1.10, 1.08, 0.78, a retention of 0.78 at the tick's end.
    /// </summary>
    private static Carrier Conveyor(bool reversed)
    {
        GpuBodyId battery = new(1), motor = new(2), conveyor = new(3), ball = new(4);
        var rig = Ordered(
        [
            PlacedParts.Battery(battery, -5, 4, 0, enabled: ElectricalEnable.Disabled),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), motor, -2f, 4f, 0f, 0, 0, 0, 1,
                new([new(new("speed"), 6f), new(new("torque"), 20f)])),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("conveyor"), conveyor, 0f, 4f, 0f, 0, 0, 0, 1,
                new([new(new("length"), 3f), new(new("width"), 1.2f), new(new("surface_per_radian"), .6666667f)])),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), ball, -.5f, 4f + .12f + .34f, 0f, 0, 0, 0, 1),
        ], reversed,
            new(battery, PortId.Supply, motor, PortId.PowerIn, WorkshopConnectionDomain.Electrical),
            new(motor, PortId.Drive, conveyor, PortId.DriveIn, WorkshopConnectionDomain.Mechanical));
        return new(rig, [(ball, .35f), (Rotor(rig, 3), MathF.Sqrt(.16f * .16f + .65f * .65f)), (Rotor(rig, 2), MotorRotorReach)],
            battery, Settle + 1, null,
            "defect: the belt's friction patch warm-started with the discarded driven tick's last impulse, sliding at its Coulomb bound " +
            "μ·m·g·h = 0.3 × 1 kg × 9.81 m/s² × (1/480 s) = 6.1 × 10⁻³ N·s (μ = √(0.3 × 0.3), the ball's and belt's catalogue " +
            "frictions; 1 kg the Basketball). The retry's one projected friction sweep removes only part of it: it projects with the " +
            "ball's mobility at its contact a = 1/m + r²/I = 3.5 kg⁻¹ and the roller's alone, c = (0.667 m/rad)² ÷ 0.0064 kg·m² = " +
            "69 kg⁻¹, while the rigid 1 : 1 drive link (both ports 1 rad per radian) shares the roller's spin with the Motor's " +
            "0.0225 kg·m² rotor, c′ = 15 kg⁻¹, so the first substep keeps (c − c′) ÷ (a + c) = 0.74 of it, and a two-coordinate " +
            "model of the next three substeps, each warm-started from the last, ends the tick at about 0.78 of it: the roller about " +
            "0.11 rad/s off the fresh Run's (bound 1.5 × 10⁻³ rad/s), the ball about 4.8 × 10⁻³ m/s and 3.5 × 10⁻² rad/s off (bounds " +
            "10⁻³ m/s and 2.9 × 10⁻³ rad/s); correct: the fresh Run's velocities");
    }

    /// <summary>Shaft allowance and capture reactions: the <c>ShaftPaidJetAllowanceTests</c> Motor-driven Shaft-mode Fan (Motor 6 rad/s,
    /// 20 N·m; Fan jet 9 N) with a Windmill receiver in place of the ball, its battery authored disabled; the candidate turns the shaft,
    /// pays the jet and turns the Windmill. r_b: the Motor rotor as above; the Fan hub, a 0.14 m sphere (fan.tscn); the Windmill rotor,
    /// its blade boxes' far corners √(0.66² + 0.0375² + 0.105²) = 0.669 m (windmill.tscn). Its driven-Keep phase holds the battery
    /// enabled for <see cref="DrivenTicks"/> committed ticks, so the committed tick ends with the shaft at 6 rad/s and its allowance
    /// paying the full jet; the capture law's damping b and target Ω are <c>RotaryAirflowLaw.Prepare</c>'s (b = p·R₀ ÷ Ω at or above
    /// cut-in, p_max ÷ g below it).</summary>
    private static Carrier Windmill(bool reversed)
    {
        var battery = PlacedParts.Battery(new(4), -6, 5, 0, enabled: ElectricalEnable.Disabled);
        var motor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("motor"), new(3), -3, 5, 0, 0, 0, 0, 1,
            new([new(new("speed"), 6), new(new("torque"), 20)]));
        var rig = Ordered([FanIntegrationTests.Fan(FanIntegrationTests.Supply.Shaft), WindmillIntegrationTests.Windmill(), motor, battery],
            reversed,
            new(battery.Id, PortId.Supply, motor.Id, PortId.PowerIn, WorkshopConnectionDomain.Electrical),
            new(motor.Id, PortId.Drive, new(1), PortId.DriveIn, WorkshopConnectionDomain.Mechanical));
        return new(rig, [(Rotor(rig, 3), MotorRotorReach), (Rotor(rig, 1), .14f), (Rotor(rig, 2), .669f)], battery.Id, Settle + 1, null,
            "defect: the discarded tick's last shaft allowance, 18 N·m × h × 0.69 rad/s = 25.7 mJ (h = 1/480 s; the shaft spins up " +
            "(20 − 18 − 0.05) N·m × h ÷ 0.02368 kg·m² = 0.17 rad/s a substep), carried into the retry blows 25.7 mJ ÷ (12 m/s × h) = " +
            "1.03 N in its first substep, turning the Windmill 0.4 m × 1.03 N × h ÷ 0.245 kg·m² = 3.5 × 10⁻³ rad/s, 2.3 × 10⁻³ m/s " +
            "at r_b 0.669 m (catalogue inputs, run log E8, rollback chunk); correct: at rest, as the fresh Run",
            (DrivenTicks, "defect: a no-op Keep leaves the allowances' kept copy empty, so the discard restores none and the retry's first substep " +
            "blows no jet, where the committed tick's last allowance, 18 N·m × h × 6 rad/s = 0.225 J, pays the full 9 N " +
            "(min(9 N, 108 W ÷ 12 m/s, 0.225 J ÷ (12 m/s × h))); with the jet the capture row drives the Windmill at b·(Ω − ω), " +
            "without it the passive damper gives b·(0 − ω), b = 0.4 m × 9 N ÷ 6 rad/s = p_max ÷ g = 0.4 m ÷ 0.6667 rad/s/N = " +
            "0.6 N·m·s either way (Ω = g × 9 N = 6 rad/s), so the retried Windmill misses b·Ω × h ÷ 0.245 kg·m² = 3.6 N·m × (1/480 s) " +
            "÷ 0.245 kg·m² = 3.1 × 10⁻² rad/s, 2.0 × 10⁻² m/s at r_b 0.669 m, whatever its speed (catalogue inputs, run log E8); " +
            "correct: the fresh driven Run's"));
    }

    /// <summary>Chamber departure: <c>CannonIntegrationTests.Vertical</c>'s vertical Cannon and the Basketball that falls into its
    /// barrel, the Cannon's capacity 95 J and its clock requesting a release every 0.1 s, the clock's shortest interval
    /// (⌈0.1 s × 120⌉ = 12 ticks); the staged tick R is the first release (its request comes from the committed activations, so the
    /// candidate and the retry both carry it). r_b: the Basketball's 0.35 m. Its keep phase stages R + 12, the next request. The
    /// release sends the 1 kg ball out at 95 J ÷ 12 m/s − g·h = 7.896 m/s (the release's impulse its capacity over its 12 m/s
    /// TargetSpeed, CannonIntegrationTests); before 0-based substep n after the release it has risen h·(n·v₀ − g·h·n(n − 1)/2), and
    /// its centre leaves the region 0.76 m from its seat (region half-length 0.55 m; seated centre at axial −0.21 m, the breech face
    /// at −0.55 m plus the 0.34 m radius). So the committed tick R + 11 ends departing, R + 12's request in its substep 0 meets the
    /// departure (0.742 m risen, 18 mm short) and reads Busy, and the departure ends at R + 12's substep 2 (0.770 m), inside the
    /// candidate.</summary>
    private static Carrier Cannon(bool reversed)
    {
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        GpuBodyId cannon = new(1), ball = new(2), clock = new(3), battery = new(4);
        var rig = Ordered(
        [
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new("cannon"), cannon, 0, 3, 0, q.X, q.Y, q.Z, q.W,
                new([new(new("capacity"), 95f), new(new("charge_power"), 60f)])),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new("ball"), ball, 0, 5, 0, 0, 0, 0, 1),
            PlacedParts.Clock(clock, -4, 3, 0, 0, 0, 0, 1, .1f),
            PlacedParts.Battery(battery, -7, 3, 0),
        ], reversed,
            new(battery, PortId.Supply, clock, PortId.PowerIn, WorkshopConnectionDomain.Electrical),
            new(clock, PortId.ActivationOut, cannon, PortId.ActivationIn, WorkshopConnectionDomain.Activation),
            new(battery, PortId.Supply, cannon, PortId.PowerIn, WorkshopConnectionDomain.Electrical));
        return new(rig, [(ball, .35f)], null, 480, read => read.FiniteWorkActuators[0].LastResult == FiniteWorkRequestResult.Fired,
            "defect: the discarded release's chamber departure carried makes the retried release read Busy and leaves the 1 kg ball " +
            "in the barrel, about 7.9 m/s below the fresh Run's launch (95 J over 12 m/s, CannonIntegrationTests); correct: Fired, the " +
            "fresh Run's launch",
            (12, "defect: a no-op Keep leaves the departures' kept copy without the departure the committed tick R + 11 ended with, " +
            "and a Discard that does not restore a departure its candidate ended (R + 12's substep 2) does the same: the retried " +
            "request at R + 12 finds no departure, the ball 0.742 m out of its seat and rising at about 6.9 m/s, and reads Unseated, " +
            "Empty or Ambiguous by the region's occupancy (Uncharged were it seated: the store holds 12 ticks × 0.5 J of its 95 J); " +
            "correct: Busy, as the fresh Run"));
    }

    /// <summary>ContactWork occurrence: the <c>ContactWorkReleaseReaderTests</c> drop, a 0.35 kg Tennis ball (restitution 0.85, no
    /// drag) dropped 2 m onto the shipped Bumper; the staged tick is the landing, the first that turns the ball upward. r_b: the Tennis
    /// ball's 0.25 m collision sphere (tennis.tscn).</summary>
    private static Carrier Bumper(bool reversed)
    {
        GpuBodyId ball = new(2);
        var rig = Ordered([PlacedParts.Bumper(new(1), 0, 1, 0), TennisBallTests.Ball(id: 2, x: 0, y: 3, drag: 0)], reversed);
        return new(rig, [(ball, .25f)], null, 240, read => BallRise(read, ball) > 0f,
            "defect: the discarded landing's ContactWork occurrence carried (in the release reader's tick set, or as a committed " +
            "occurrence whose 72-ordinal cooldown covers the retried landing) adds no release row to the retry and leaves the ball its " +
            "bounce alone, at most 0.85 × 6.3 m/s = 5.3 m/s; correct: at least 0.95 × the Bumper's 8 m/s TargetSpeed (CAT-015 §8), " +
            "7.6 m/s, as the fresh Run");
    }

    /// <summary>The Bowling rig's committed ticks with the battery held enabled before its staged tick: the slide up to the belt and
    /// its decay to steady rolling (<see cref="ADiscardedRollingTickRetriesFromTheKeptWarmStore"/>).</summary>
    private const int RollingTicks = 225;

    /// <summary>Warm store, Keep: the Conveyor rig's Motor, Conveyor and battery (authored disabled) with a Bowling ball in place of the
    /// Basketball, resting on the belt 1 m behind the Conveyor's centre, and the Motor at 3 rad/s, so the belt runs at
    /// 0.6667 m/rad × 3 rad/s = 2 m/s and the ball stays on the 3 m belt; it runs only the keep phase. r_b: the Bowling ball's 0.28 m
    /// sphere (bowling.tscn); the Conveyor roller as above. <paramref name="reversed"/> places the parts in the opposite order.</summary>
    private static Carrier BowlingConveyor(bool reversed)
    {
        GpuBodyId battery = new(1), motor = new(2), conveyor = new(3), ball = new(4);
        var rig = Ordered(
        [
            PlacedParts.Battery(battery, -5, 4, 0, enabled: ElectricalEnable.Disabled),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), motor, -2f, 4f, 0f, 0, 0, 0, 1,
                new([new(new("speed"), 3f), new(new("torque"), 20f)])),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("conveyor"), conveyor, 0f, 4f, 0f, 0, 0, 0, 1,
                new([new(new("length"), 3f), new(new("width"), 1.2f), new(new("surface_per_radian"), .6666667f)])),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bowling"), ball, -1f, 4f + .12f + .28f, 0f, 0, 0, 0, 1),
        ], reversed,
            new(battery, PortId.Supply, motor, PortId.PowerIn, WorkshopConnectionDomain.Electrical),
            new(motor, PortId.Drive, conveyor, PortId.DriveIn, WorkshopConnectionDomain.Mechanical));
        const string keepDefect =
            "defect: a no-op Keep leaves the warm store's kept copy empty, so the discard restores none and the retried tick's friction " +
            "patch starts cold; its one projected sweep a substep restores q = a ÷ (a + c) = 0.0124 of the patch's error (a = 1/m + " +
            "r²/I = 0.875 kg⁻¹, the ball at its contact; c = (0.6667 m/rad)² ÷ 0.0064 kg·m² = 69.4 kg⁻¹, the roller's share, which " +
            "the Motor's exact drive row takes back), each later substep warm-starting from the retry's own short impulse, so the " +
            "tick misses 3.757 × λ* = 6.58 × 10⁻³ N·s of the rolling ball's patch impulse λ* = r·τ·h ÷ (I·a) = 1.752 × 10⁻³ N·s " +
            "(τ = 0.03 × 0.28 m × 4 kg × 9.81 m/s² = 0.330 N·m rolling resistance) and leaves the ball's spin 6.58 × 10⁻³ N·s × " +
            "0.28 m ÷ 0.12544 kg·m² = 1.47 × 10⁻² rad/s below the fresh Run's (bound 3.57 × 10⁻³ rad/s); correct: the fresh driven " +
            "Run's spin";
        return new(rig, [(ball, .28f), (Rotor(rig, 3), MathF.Sqrt(.16f * .16f + .65f * .65f))], battery, Settle + 1, null, keepDefect,
            (RollingTicks, keepDefect));
    }

    private static float BallRise(WorkshopRead read, GpuBodyId ball)
    {
        Assert.True(read.Bodies.TryGet(ball, out var body));
        return body.Body.Velocity.Y;
    }

    private static Vector3 Spin(WorkshopRead read, GpuBodyId body)
    {
        Assert.True(read.Bodies.TryGet(body, out var entry));
        return new(entry.AngularVelocity.X, entry.AngularVelocity.Y, entry.AngularVelocity.Z);
    }

    private static Vector3 Velocity(WorkshopRead read, GpuBodyId body)
    {
        Assert.True(read.Bodies.TryGet(body, out var entry));
        return new(entry.Body.Velocity.X, entry.Body.Velocity.Y, entry.Body.Velocity.Z);
    }

    /// <summary>The fresh Run's committed reads from its first tick: through the tick after <see cref="Settle"/>, or through the
    /// rig's event tick, which must occur within its guard.</summary>
    private static async Task<List<WorkshopRead>> Fresh(Carrier rig)
    {
        await using var harness = await WorkshopIntegrationHarness.Running(rig.Construction);
        var reads = new List<WorkshopRead>();
        while (reads.Count < rig.Guard)
        {
            reads.AddRange(await harness.Advance(1));
            if (rig.Event?.Invoke(reads[^1]) == true) return reads;
        }
        Assert.True(rig.Event is null, $"The rig's event did not occur within {rig.Guard} ticks of the fresh Run.");
        return reads;
    }

    /// <summary>The keep phase's Run of the rig: <paramref name="settle"/> committed ticks, then its keep ticks with its battery, when
    /// it has one, held enabled by its run control; then its next tick, staged (with the battery enabled), discarded and retried when
    /// <paramref name="discard"/>, else committed directly. Returns the committed read before that tick and the tick's own.</summary>
    private static async Task<(WorkshopRead Before, WorkshopRead Tick)> KeepTick(Carrier rig, int settle, bool discard)
    {
        var keep = rig.Keep ?? throw new InvalidOperationException("The keep phase needs a rig with a keep defect.");
        await using var harness = await WorkshopIntegrationHarness.Running(rig.Construction);
        await harness.Advance(settle);
        if (rig.StagedBattery is { } battery)
            await harness.Require(WorkshopCommandKind.ConfigureRunControl,
                runControl: harness.RunControl(battery, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Enabled)));
        await harness.Advance(keep.Ticks);
        var before = harness.Committed;
        if (discard) await DiscardAndRetry(harness, rig, 1, 900031UL);
        else Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.AdvanceOne()).Outcome);
        return (before, harness.Committed);
    }

    /// <summary>Stages the harness's next tick, with the rig's battery enabled when it has one, and discards it
    /// <paramref name="discards"/> times, then retries that tick through the ordinary path; returns the first discarded read.</summary>
    private static async Task<WorkshopRead> DiscardAndRetry(WorkshopIntegrationHarness harness, Carrier rig, int discards, ulong sequence)
    {
        var before = harness.Committed;
        (RunControlRow Row, RunControlValue Value)[] held = rig.StagedBattery is { } battery
            ? [(harness.Simulation.Scene.RunControls.Single(row => row.Owner == battery && row.Lane == RunControlLane.SourceEnable),
                RunControlValue.Of(ElectricalEnable.Enabled))]
            : [];
        WorkshopRead first = default!;
        for (var attempt = 0; attempt < discards; attempt++)
        {
            var controls = TickControlComposition.For(before.Electrical, before.DriveTargets, held);
            var staged = await harness.Device.Advance(before, new(sequence + (ulong)attempt), controls);
            if (attempt == 0) first = staged.Read;
            harness.Device.Discard(staged.Sequence);
        }
        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.AdvanceOne()).Outcome);
        return first;
    }

    /// <summary>The Reset phase's failure note: a Reset that kept the in-run controls or the engine's carried state leaves the replay
    /// off the fresh Run. The current Reset re-admits the construction onto a fresh engine (<c>BrowserGpuTransport.cs:52</c>,
    /// <c>:112</c>), so this phase guards that lifecycle, not the carriers' <c>Clear()</c>.</summary>
    private static string ResetDefect(Carrier rig) =>
        "defect: " + (rig.StagedBattery is null ? "" :
            "a Reset that keeps the in-run controls (the battery the run control held enabled) drives the replay's first tick as " +
            "the discarded candidate drove its own (roller above 1 rad/s, Fan shaft about 0.69 rad/s, where the fresh Run is at rest); ") +
        "a Reset that keeps the carried state (a staged battery's 12 driven ticks of warm store and shaft allowance, the Cannon's " +
        "departure, the Bumper's committed occurrence) leaves the replay off the fresh Run by at least the discard defect: " +
        rig.Defect.Replace("defect: ", "", StringComparison.Ordinal) + "; the current Reset installs a fresh engine " +
        "(BrowserGpuTransport.cs:52, :112)";

    private static void AssertMatches(Carrier rig, string phase, WorkshopRead actual, WorkshopRead fresh, string? defect = null)
    {
        Assert.Equal(fresh.Tick, actual.Tick);
        foreach (var (body, reach) in rig.Moving)
        {
            var linear = (Velocity(actual, body) - Velocity(fresh, body)).Length();
            var angular = (Spin(actual, body) - Spin(fresh, body)).Length();
            Assert.True(linear <= 1e-3f,
                $"{phase}, body {body.Value}: velocity differs from a fresh Run's by {linear:E3} m/s (bound 1.0E-003); {defect ?? rig.Defect}");
            var bound = 1e-3f / reach;
            Assert.True(angular <= bound,
                $"{phase}, body {body.Value}: spin differs from a fresh Run's by {angular:E3} rad/s (bound {bound:E3}); {defect ?? rig.Defect}");
        }
    }

    /// <summary>The event tick's own outcome on a retry or replay: the Cannon's release Fired, the Bumper's ball kicked.</summary>
    private static void AssertEvent(CarrierRig kind, Carrier rig, string phase, WorkshopRead read, string? defect = null)
    {
        if (kind == CarrierRig.FiniteWorkActuator)
            Assert.True(read.FiniteWorkActuators[0].LastResult == FiniteWorkRequestResult.Fired,
                $"{phase}: the release read {read.FiniteWorkActuators[0].LastResult}; {defect ?? rig.Defect}");
        if (kind == CarrierRig.Bumper)
            Assert.True(BallRise(read, rig.Moving[0].Body) >= .95f * BumperTargetSpeed,
                $"{phase}: the ball left at {BallRise(read, rig.Moving[0].Body)} m/s; {defect ?? rig.Defect}");
    }

    /// <summary>The control on the discarded candidate (the fresh Run's read at its tick): it carried what its rig's defect would leak.
    /// Predicted values: conveyor, the driven roller above 1 rad/s while the fresh Run's stays below 0.05 rad/s, and the ball moved off
    /// the fresh Run's by more than 2 × 10⁻³ m/s; Windmill, its rotor at about 5.3 × 10⁻³ rad/s and the Fan shaft at about 0.69 rad/s
    /// (run log E8, rollback chunk), asserted above 2 × 10⁻³ m/s ÷ r_b and above half of 0.69 rad/s; Cannon, the release Fired, so it
    /// began a departure; Bumper, the ball kicked to at least 0.95 × 8 m/s.</summary>
    private void AssertControl(CarrierRig kind, Carrier rig, WorkshopRead discarded, WorkshopRead fresh)
    {
        switch (kind)
        {
            case CarrierRig.ConveyorAndBall:
            {
                var roller = rig.Moving[1].Body;
                var ball = (Velocity(discarded, rig.Moving[0].Body) - Velocity(fresh, rig.Moving[0].Body)).Length();
                output.WriteLine($"conveyor control: candidate roller {Spin(discarded, roller).Z:F4} rad/s, fresh roller " +
                    $"{Spin(fresh, roller).Z:F4} rad/s, candidate ball off the fresh Run's by {ball:E3} m/s");
                Assert.True(Spin(discarded, roller).Z > 1f, $"control: the candidate drove the roller at {Spin(discarded, roller).Z} rad/s");
                Assert.True(MathF.Abs(Spin(fresh, roller).Z) < .05f, $"control: the fresh Run's roller turns at {Spin(fresh, roller).Z} rad/s");
                Assert.True(ball > 2e-3f, $"control: the candidate's ball is off the fresh Run's by only {ball:E3} m/s");
                break;
            }
            case CarrierRig.ShaftFanAndWindmill:
            {
                var (rotor, reach) = rig.Moving[2];
                var windmill = Spin(discarded, rotor).Length();
                var shaft = Spin(discarded, rig.Moving[1].Body).Length();
                output.WriteLine($"windmill control: candidate Windmill {windmill:E3} rad/s ({windmill * reach:E3} m/s at r_b), " +
                    $"Fan shaft {shaft:F4} rad/s");
                Assert.True(windmill > 2e-3f / reach,
                    $"control: the candidate turned the Windmill at {windmill:E3} rad/s, predicted 5.3E-003 (bound {2e-3f / reach:E3})");
                Assert.True(shaft > .34f, $"control: the candidate turned the Fan shaft at {shaft} rad/s, predicted 0.69 rad/s");
                break;
            }
            case CarrierRig.FiniteWorkActuator:
                output.WriteLine($"cannon control: candidate release {discarded.FiniteWorkActuators[0].LastResult}");
                Assert.Equal(FiniteWorkRequestResult.Fired, discarded.FiniteWorkActuators[0].LastResult);
                break;
            case CarrierRig.Bumper:
                output.WriteLine($"bumper control: candidate ball left at {BallRise(discarded, rig.Moving[0].Body):F4} m/s");
                Assert.True(BallRise(discarded, rig.Moving[0].Body) >= .95f * BumperTargetSpeed,
                    $"control: the candidate's ball left at {BallRise(discarded, rig.Moving[0].Body)} m/s");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Undefined carrier rig.");
        }
    }

    /// <summary>The Reset phase's control, on the committed tick before Reset: the 12 battery-enabled ticks drove the rig, so the run
    /// control and the engine hold driven state a Reset must forget. Predicted: the Conveyor roller and the Fan shaft each at the
    /// Motor's 6 rad/s, each drive link 1 : 1 (both ports 1 rad per radian); the shaft spins up 0.17 rad/s a substep (run log E8), so
    /// it reaches 6 rad/s within the 48 driven substeps; each asserted above half its prediction, where an undriven rig is at rest. The
    /// Cannon and the Bumper have no battery: their departure and occurrence are already carried.</summary>
    private void AssertDriven(CarrierRig kind, Carrier rig, WorkshopRead read)
    {
        switch (kind)
        {
            case CarrierRig.ConveyorAndBall:
            {
                var roller = Spin(read, rig.Moving[1].Body).Z;
                output.WriteLine($"conveyor before Reset: roller {roller:F4} rad/s");
                Assert.True(roller > 3f, $"control: the run control's 12 battery-enabled ticks drove the roller at only {roller} rad/s, " +
                    "predicted 6 rad/s; undriven, the Reset phase guards neither in-run controls nor carried state surviving Reset");
                break;
            }
            case CarrierRig.ShaftFanAndWindmill:
            {
                var shaft = Spin(read, rig.Moving[1].Body).Length();
                output.WriteLine($"windmill before Reset: Fan shaft {shaft:F4} rad/s");
                Assert.True(shaft > 3f, $"control: the run control's 12 battery-enabled ticks turned the Fan shaft at only {shaft} rad/s, " +
                    "predicted 6 rad/s; undriven, the Reset phase guards neither in-run controls nor carried state surviving Reset");
                break;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only a rig with a staged battery is driven before Reset.");
        }
    }

    /// <summary>The keep phase's control, on the fresh Run's committed tick before the staged one and the staged tick itself: that
    /// committed tick carries the state the keep defect would lose. Predicted: Windmill, the Fan shaft at the Motor's 6 rad/s after
    /// <see cref="DrivenTicks"/> driven ticks, so its allowance pays the full jet (asserted above half); Cannon, the committed tick
    /// R + 11 ends Departing, R + 12's request reads Busy (it met that departure) and R + 12 ends no longer Departing (the candidate
    /// ended it), so a Discard must restore it.</summary>
    private void AssertKeepControl(CarrierRig kind, Carrier rig, WorkshopRead before, WorkshopRead fresh)
    {
        switch (kind)
        {
            case CarrierRig.ShaftFanAndWindmill:
            {
                var shaft = Spin(fresh, rig.Moving[1].Body).Length();
                output.WriteLine($"keep control: fresh Fan shaft {shaft:F4} rad/s");
                Assert.True(shaft > 3f, $"control: the fresh driven Run's Fan shaft turns at only {shaft} rad/s, predicted 6 rad/s, so " +
                    "the committed tick's allowance would not pay the full jet the Keep defect's prediction assumes");
                break;
            }
            case CarrierRig.FiniteWorkActuator:
                output.WriteLine($"keep control: committed tick {before.Tick} chamber {before.ChamberRegions[0].Phase}; fresh tick " +
                    $"{fresh.Tick} request {fresh.FiniteWorkActuators[0].LastResult}, chamber {fresh.ChamberRegions[0].Phase}");
                Assert.True(before.ChamberRegions[0].Phase == ChamberPhase.Departing,
                    $"control: the committed tick {before.Tick} ends {before.ChamberRegions[0].Phase}, predicted Departing (0.74 m of 0.76 m risen)");
                Assert.True(fresh.FiniteWorkActuators[0].LastResult == FiniteWorkRequestResult.Busy,
                    $"control: the fresh Run's request at tick {fresh.Tick} read {fresh.FiniteWorkActuators[0].LastResult}, predicted Busy");
                Assert.True(fresh.ChamberRegions[0].Phase != ChamberPhase.Departing,
                    $"control: the fresh Run's tick {fresh.Tick} still ends Departing, predicted ended at its substep 2 (0.770 m risen)");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only a rig with a keep defect has a keep phase.");
        }
    }

    // Each rig in both declaration orders (epics :4651). Phase 1: a discarded staged tick's retry matches the fresh Run, with the control
    // on the candidate. Phase 4: before Reset a staged battery is held enabled for 0.1 s through the Run's own run control, so the
    // run control and the engine hold driven state Reset must forget, with its control (the Cannon and Bumper already carry their
    // departure and occurrence); after Reset and Run the replay matches the fresh Run on its first tick and at the staged tick. Phases 2
    // and 3: a discarded first tick after Run, then two discards before the staged tick's retry. The staged tick follows at least one
    // committed tick, so phase 3's first-tick discard and the staged tick are distinct ticks.
    // Phase 5, a rig with a keep defect (the Windmill and the Cannon): after its keep ticks (the Windmill's battery held enabled
    // through DrivenTicks committed ticks and through the candidate; the Cannon's 12 committed ticks from its release), the discarded
    // tick's retry matches a fresh Run of the same ticks, and the Cannon's retried request reads the fresh Run's Busy, so the committed
    // tick's carried state was kept and, for the Cannon, the departure the candidate ended was restored; its control shows that state
    // is carried (AssertKeepControl).
    [Theory]
    [InlineData(CarrierRig.ConveyorAndBall, false)]
    [InlineData(CarrierRig.ConveyorAndBall, true)]
    [InlineData(CarrierRig.ShaftFanAndWindmill, false)]
    [InlineData(CarrierRig.ShaftFanAndWindmill, true)]
    [InlineData(CarrierRig.FiniteWorkActuator, false)]
    [InlineData(CarrierRig.FiniteWorkActuator, true)]
    [InlineData(CarrierRig.Bumper, false)]
    [InlineData(CarrierRig.Bumper, true)]
    public async Task ADiscardedTickLeavesNoCarriedStateInItsRetry(CarrierRig kind, bool reversed)
    {
        var rig = Rig(kind, reversed);
        var fresh = await Fresh(rig);
        var settle = fresh.Count - 1;
        Assert.True(settle >= 1, $"precondition: the staged tick follows at least one committed tick (phase 3 discards the first tick " +
            $"and advances settle − 1 ticks before the staged one); the fresh Run reached it at its tick {fresh.Count}");
        await using (var harness = await WorkshopIntegrationHarness.Running(rig.Construction))
        {
            await harness.Advance(settle);
            var discarded = await DiscardAndRetry(harness, rig, 1, 900001UL);
            AssertControl(kind, rig, discarded, fresh[settle]);
            AssertMatches(rig, "a discarded tick's retry", harness.Committed, fresh[settle]);
            AssertEvent(kind, rig, "a discarded tick's retry", harness.Committed);
            if (rig.StagedBattery is { } battery)
            {
                await harness.Require(WorkshopCommandKind.ConfigureRunControl,
                    runControl: harness.RunControl(battery, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Enabled)));
                await harness.Advance(12);
                AssertDriven(kind, rig, harness.Committed);
            }
            await harness.Reset();
            await harness.Run();
            var replay = await harness.Advance(settle + 1);
            AssertMatches(rig, "the first tick after Reset", replay[0], fresh[0], ResetDefect(rig));
            AssertMatches(rig, "the replay after Reset", replay[settle], fresh[settle], ResetDefect(rig));
            AssertEvent(kind, rig, "the replay after Reset", replay[settle], ResetDefect(rig));
        }
        await using (var harness = await WorkshopIntegrationHarness.Running(rig.Construction))
        {
            await DiscardAndRetry(harness, rig, 1, 900011UL);
            AssertMatches(rig, "a discarded first tick's retry", harness.Committed, fresh[0]);
            await harness.Advance(settle - 1);
            await DiscardAndRetry(harness, rig, 2, 900021UL);
            AssertMatches(rig, "the retry after two discards", harness.Committed, fresh[settle]);
            AssertEvent(kind, rig, "the retry after two discards", harness.Committed);
        }
        if (rig.Keep is { } keep)
        {
            var (committed, freshKept) = await KeepTick(rig, settle, discard: false);
            AssertKeepControl(kind, rig, committed, freshKept);
            var (_, retried) = await KeepTick(rig, settle, discard: true);
            AssertMatches(rig, "a discarded kept tick's retry", retried, freshKept, keep.Defect);
            if (kind == CarrierRig.FiniteWorkActuator)
                Assert.True(retried.FiniteWorkActuators[0].LastResult == freshKept.FiniteWorkActuators[0].LastResult,
                    $"a discarded kept tick's retry: the request read {retried.FiniteWorkActuators[0].LastResult}, the fresh Run's " +
                    $"{freshKept.FiniteWorkActuators[0].LastResult}; {keep.Defect}");
        }
    }

    // The warm store's Keep on a Run (failure excluded: a retried tick warm-started from nothing where the committed tick ended rolling
    // with a loaded friction patch). The Bowling ball, sphere-only, is used because the Basketball's seam-stripe torus collider stands
    // 1 cm proud of its 0.34 m sphere and touches the belt within about 3 ticks of the slide ending, before steady rolling: a known
    // defect queued for repair (the owner ruled on 16 December that the seam is cosmetic only; deferred-work.md#basketball-seam-flush).
    // The battery is held enabled from tick 30 for RollingTicks committed ticks and the staged tick 30 + 225 + 1 = 256 is committed
    // (fresh) or discarded and retried. Prediction from catalogue inputs (Bowling 4 kg, r 0.28 m, I 0.12544 kg·m², friction 0.3,
    // rolling 0.03; Conveyor friction 0.3, rolling 0, roller I 0.0064 kg·m²; μ = √(0.3 × 0.3), rolling the larger, 0.03):
    // - the slide: the belt drags the contact at μg(1 + mr²/I) less the rolling torque's r·τ/I, 10.30 − 0.74 = 9.57 m/s², so it closes
    //   the 2 m/s slip in 0.209 s (about 26 ticks with the Motor's spin-up), the ball at 0.62 m/s and 4.9 rad/s;
    // - rolling: the patch holds λ* = 1.752 × 10⁻³ N·s a substep (keep defect note), the ball gaining 0.21 m/s² and losing 0.75 rad/s²,
    //   so at tick 256 it rolls at about 0.97 m/s and 3.7 rad/s, 1.4 m along the belt; the slide's end leaves the warm patch at its
    //   Coulomb cap, 0.3 × 4 kg × 9.81 m/s² × h = 2.45 × 10⁻² N·s, and the warm-started patch returns to λ* as √(1 − q) a substep
    //   (q = 0.0124), e⁻⁵ of the way by tick 256 (about 800 substeps), so the kept patch is within 10 % of λ*;
    // - the gap: a cold patch in the retry's first substep, then each substep warm-started from the last, misses δ₁…δ₄ = 0.988, 0.963,
    //   0.927, 0.879 of λ* (δ_k = δ_{k−1} − q·e_k, the error e_k = s_{k−1} + a·δ_{k−1} and the slip s_k = (1 − q)·e_k), 3.757 λ*, so the
    //   retried ball spins 1.47 × 10⁻² rad/s below the fresh Run's (4.1 × the 3.57 × 10⁻³ rad/s bound, 10⁻³ m/s ÷ r_b; linear, 1.6 ×
    //   10⁻³ m/s against 10⁻³ m/s, is not asserted).
    // Controls on the fresh staged tick: the roller at the Motor's 3 rad/s (above half); the ball rolling relative to the belt at its
    // predicted 3.7 rad/s (above half), so rolling resistance loads the patch; and the contact sticking, v + ω·r − 0.6667 m/rad × ω_roller
    // within 10⁻² m/s of 0 (predicted 0): a ball still sliding clamps its patch to the same Coulomb cap cold or warm, and a Keep that
    // dropped the live warm store would start every tick's first substep cold and hold a slip of about 0.05 m/s.
    // Run in forward and reverse declaration order (epics :4651): reversed, the parts are placed in the opposite order, the same rig.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADiscardedRollingTickRetriesFromTheKeptWarmStore(bool reversed)
    {
        var rig = BowlingConveyor(reversed);
        var (ball, reach) = rig.Moving[0];
        var roller = rig.Moving[1].Body;
        var (_, fresh) = await KeepTick(rig, Settle, discard: false);
        var spin = Spin(fresh, ball).Z;
        var belt = .6666667f * Spin(fresh, roller).Z;
        var slip = Velocity(fresh, ball).X + spin * reach - belt;
        output.WriteLine($"rolling control: tick {fresh.Tick}, roller {Spin(fresh, roller).Z:F4} rad/s, ball {Velocity(fresh, ball).X:F4} m/s " +
            $"and {spin:F4} rad/s, contact slip {slip:E3} m/s");
        Assert.True(Spin(fresh, roller).Z > 1.5f, $"control: the roller turns at {Spin(fresh, roller).Z} rad/s, predicted 3 rad/s");
        Assert.True(spin > 1.85f, $"control: the ball rolls relative to the belt at {spin} rad/s, predicted 3.7 rad/s");
        Assert.True(MathF.Abs(slip) <= 1e-2f, $"control: the contact slips at {slip} m/s, predicted 0 (rolling)");
        var (_, retried) = await KeepTick(rig, Settle, discard: true);
        var gap = (Spin(retried, ball) - Spin(fresh, ball)).Length();
        Assert.Equal(fresh.Tick, retried.Tick);
        Assert.True(gap <= 1e-3f / reach, $"a discarded rolling tick's retry: the ball's spin differs from the fresh Run's by {gap:E3} " +
            $"rad/s (bound {1e-3f / reach:E3}); {rig.Keep!.Value.Defect}");
    }
}
