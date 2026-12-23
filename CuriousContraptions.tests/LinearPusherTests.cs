using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed class LinearPusherTests(ITestOutputHelper output)
{
    private static readonly GpuBodyId Pusher = new(1), Power = new(2), Positive = new(3), Negative = new(4), Gate = new(5);
    private static readonly PortId Extend = new("ExtendIn"), Retract = new("RetractIn"), Extended = new("ExtendedOut");
    private static ActuatorDriveRead Read(WorkshopRead read) => read.Presentation.Actuators.ToArray().Single(row => row.Owner == Pusher);
    private static PrismaticMotorRead Motor(WorkshopRead read) => Read(read).Motor!.Value;

    [Fact]
    public void PackageInstallationRoundTripsItsDriveExtrusionAndPhaseBinding()
    {
        var scene = CompiledSceneFixture.Compile(Machine(true, true, false));
        var command = new WorkshopCommand(new(1), WorkshopCommandKind.Construct, new(1), default, scene,
            Session: new(1, 2), Cadence: new(1), Projection: new(1));
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(WorkshopWireFlatBuffers.EncodeCommand(command)).Scene!;
        decoded.Validate();
        var drive = decoded.Physics.PrismaticDrives.ToArray().Single(row => row.Selection == PrismaticTargetSelection.Directional);
        Assert.Equal(60f, drive.MaxPower);
        Assert.Single(decoded.Physics.Colliders.ToArray(), row => row.Extrusion.HasValue);
        Assert.Equal(3, decoded.Presentation.Count(row => row.Declaration.Driver == PresentationDriver.CommittedPrismaticPhase));
        var world = PhysicsGpuAbi.Admission(decoded.Physics, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        _ = PhysicsGpuAbi.ValidateCandidate(world, world, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
    }

    [Theory]
    [InlineData(false, true, false, PrismaticDrivePhase.Unpowered)]
    [InlineData(true, false, false, PrismaticDrivePhase.Holding)]
    [InlineData(true, true, true, PrismaticDrivePhase.Conflict)]
    [InlineData(true, false, true, PrismaticDrivePhase.Holding)]
    public async Task IndependentElectricalInputsHoldWithoutDeliveringWork(bool power, bool positive, bool negative, PrismaticDrivePhase phase)
    {
        var reads = await WorkshopIntegrationHarness.Observe(Machine(power, positive, negative), 120);
        Assert.Equal(0UL, reads[0].Tick.Value);
        Assert.Equal(PrismaticDrivePhase.Unpowered, Motor(reads[0]).Phase); // Admission has not advanced the controller.
        Assert.All(reads.Skip(1), read =>
        {
            Assert.Equal(phase, Motor(read).Phase);
            Assert.Equal(0f, Motor(read).Work);
            Assert.InRange(Read(read).Coordinate, -.005f, .005f); // A held head must not visibly leave its authored home.
        });
    }

    [Fact]
    public async Task ExtensionReportsMotorWorkAndEndpointPowerOnTheNextElectricalTick()
    {
        var reads = await WorkshopIntegrationHarness.Observe(Machine(true, true, false), 300);
        var reached = reads.FindIndex(read => Read(read).Coordinate >= 1f - PhysicalTolerance.ActuatorStopSlopMetres);
        Assert.True(reached > 0, "configured one-metre stroke must finish within the generous 2.5-second guard");
        var powered = reads.FindIndex(read => read.Presentation.Actuators.ToArray().Single(row => row.Owner == Gate).SupplyClosed);
        Assert.Equal(reached + 1, powered); // Declared next-electrical-tick causality, not an incidental arrival deadline.
        Assert.Equal(PrismaticDrivePhase.Holding, Motor(reads[^1]).Phase);
        Assert.True(Motor(reads[^1]).Work > 0f);
        Assert.All(reads, read => Assert.InRange(Motor(read).TickWork, 0f, 40f * 1.5f / 120f + 1e-6f));
    }

    [Fact]
    public async Task BothEndpointConsumersFollowDepartureReturnAndSupplyRemoval()
    {
        GpuBodyId lowerConsumer = new(20);
        var machine = Machine(true, false, false);
        machine = machine with
        {
            Instances = new(machine.Instances.Append(WorkshopInput.Generic(RuntimeTestServices.Bundle,
                new("powered_gate"), lowerConsumer, 10, 3, 0, 0, 0, 0, 1)).ToArray()),
            Connections = new(machine.Connections.Append(new WorkshopConnection(Pusher, new("RetractedOut"),
                lowerConsumer, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)).ToArray())
        };
        var phases = await WorkshopIntegrationHarness.ObservePhases(machine,
            ([], 2),
            ([new(Power, RunControlValue.Of(ElectricalEnable.Disabled))], 2),
            ([new(Power, RunControlValue.Of(ElectricalEnable.Enabled))], 2),
            ([new(Positive, RunControlValue.Of(ElectricalEnable.Enabled))], 300),
            ([new(Power, RunControlValue.Of(ElectricalEnable.Disabled))], 2),
            ([new(Power, RunControlValue.Of(ElectricalEnable.Enabled))], 2),
            ([new(Positive, RunControlValue.Of(ElectricalEnable.Disabled)),
              new(Negative, RunControlValue.Of(ElectricalEnable.Enabled))], 300));
        var previous = 0f;
        for (var phase = 0; phase < phases.Count; phase++)
        foreach (var read in phases[phase])
        {
            var supplied = phase is not (1 or 4);
            var actuators = read.Presentation.Actuators.ToArray();
            Assert.Equal(supplied && previous <= PhysicalTolerance.ActuatorStopSlopMetres,
                actuators.Single(row => row.Owner == lowerConsumer).SupplyClosed);
            Assert.Equal(supplied && previous >= 1f - PhysicalTolerance.ActuatorStopSlopMetres,
                actuators.Single(row => row.Owner == Gate).SupplyClosed);
            previous = Read(read).Coordinate;
        }
        Assert.True(Read(phases[3][^1]).Coordinate >= 1f - PhysicalTolerance.ActuatorStopSlopMetres);
        Assert.True(Read(phases[6][^1]).Coordinate <= PhysicalTolerance.ActuatorStopSlopMetres);
        Assert.Contains(phases[3], read => Read(read).Coordinate is > .2f and < .8f);
        Assert.Contains(phases[6], read => Read(read).Coordinate is > .2f and < .8f);
    }

    [Fact]
    public async Task LosingPowerLocksTheIntermediatePositionAndRetractResumesFromIt()
    {
        var phases = await WorkshopIntegrationHarness.ObservePhases(Machine(true, true, false),
            ([], 45),
            ([new(Power, RunControlValue.Of(ElectricalEnable.Disabled))], 120),
            ([new(Power, RunControlValue.Of(ElectricalEnable.Enabled)),
              new(Positive, RunControlValue.Of(ElectricalEnable.Disabled)),
              new(Negative, RunControlValue.Of(ElectricalEnable.Enabled))], 180));
        var interrupted = Read(phases[0][^1]).Coordinate;
        Assert.InRange(interrupted, .1f, .9f);
        Assert.All(phases[1], read =>
        {
            Assert.Equal(PrismaticDrivePhase.Unpowered, Motor(read).Phase);
            Assert.InRange(Read(read).Coordinate, interrupted - .02f, interrupted + .02f);
            Assert.Equal(0f, Motor(read).TickWork);
        });
        Assert.InRange(Read(phases[2][^1]).Coordinate, -.005f, .005f);
        Assert.Equal(PrismaticDrivePhase.Holding, Motor(phases[2][^1]).Phase);
    }

    /// <summary>The head's push at its speed setting, held against a wall, on the default 120 W Battery (Multi-Domain §1, drive
    /// request and drive ledger; ENGINE-ROW-KERNEL's Linear pusher case, epics.md:4617): the drive asks for its rated power,
    /// `force` × (`speed` + ε_v), and the Battery grants at most 120 W, so the push is `force` while `force` × `speed` is within
    /// 120 W (the defaults, 40 N × 1.5 m/s = 60 W, granted whole) and 120 W ÷ (`speed` + ε_v) above it: 80 N at 1.5 m/s and 30 N
    /// at 4 m/s with `force` 100 N. Failure: the pusher on an on-or-off supply pushes with its whole 100 N in both capped rows; the
    /// control row's failure is a cap taking a fixed share of `force` (0.8 × 40 N = 32 N, the share that gives the 1.5 m/s row's
    /// 80 N). ±4 N is half the smallest gap (the control's 8 N). The 4 m/s row declares the steepest admitted acceleration,
    /// 30 m/s², so its stopping profile, √(2 × 30 m/s² × 0.6 m) = 6 m/s at the wall, still commands the full 4 m/s.</summary>
    [Theory]
    [InlineData(40f, 1.5f, 12f, 40f)]
    [InlineData(100f, 1.5f, 12f, 80f)]
    [InlineData(100f, 4f, 30f, 30f)]
    public async Task ObstructionStopsTheHeadAndReportsBlockedWhileAnAdjacentWallDoesNot(float force, float speed,
        float acceleration, float push)
    {
        async Task<List<WorkshopRead>> Run(float wallZ)
        {
            var machine = Machine(true, true, false);
            var pusher = (WorkshopGenericInstance)machine.Instances[0];
            pusher = pusher with { Parameters = new([new(new("stroke"), 1f), new(new("speed"), speed),
                new(new("acceleration"), acceleration), new(new("force"), force)]) };
            var wall = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("wall"), new(6),
                1.7f, 3f, wallZ, 0, 0, 0, 1,
                new([new(new("width"), .4f), new(new("height"), 2f), new(new("thickness"), .4f)]));
            return await WorkshopIntegrationHarness.Observe(machine with
                { Instances = new(machine.Instances.Select(part => part.Id == Pusher ? pusher : part).Append(wall).ToArray()) }, 360);
        }
        var blocked = await Run(0f);
        var clear = await Run(1f);
        Assert.Equal(PrismaticDrivePhase.Blocked, Motor(blocked[^1]).Phase);
        Assert.InRange(Read(clear[^1]).Coordinate, .98f, 1.02f);
        Assert.Equal(PrismaticDrivePhase.Holding, Motor(clear[^1]).Phase);
        // Stalled-work tolerance (docs/testing-guidance.md#stalled-work-tolerance). The stall observable: the first tick t₀ after
        // which the head's coordinate stays within the held bound b = 5 mm of its value at t₀ for the 0.25 s settle time and the
        // whole 1 s window; b is Physics Core §7 Temporary Penetration's 5 mm, the largest offset the envelope treats as invisible.
        // Guard: t₀ lies within the first second (the slowest row reaches the wall about 0.33 s after leaving home: 0.125 s to reach
        // 1.5 m/s at 12 m/s², then 0.31 m at 1.5 m/s), or the test fails; guard, settle and window, 270 ticks, fit the 360 observed.
        const int guard = 120, settle = 30, span = 120; // ticks at the default 120 Hz cadence
        const float heldBound = .005f;
        bool HeldFrom(int t) => blocked.Skip(t).Take(settle + span + 1)
            .All(read => MathF.Abs(Read(read).Coordinate - Read(blocked[t]).Coordinate) <= heldBound);
        var start = Enumerable.Range(0, guard).FirstOrDefault(HeldFrom, -1);
        Assert.True(start >= 0, $"guard: the head did not stay within {heldBound} m of one position from any tick of the {guard}-tick guard");
        var window = blocked.Skip(start + settle).Take(span + 1).ToList();
        // The wall's near face, 1.5 m, less the 25 cm head radius and the .85 m rest centre, holds the head at q = .4 m within ±2 cm
        // on every tick of the window.
        Assert.All(window, read => Assert.InRange(Read(read).Coordinate, .38f, .42f));
        // The motor read's impulse is its drive row's in the tick's last substep, h = 1/480 s (the default 120 Hz cadence's
        // Canonical 480 Hz profile), so the held push is that impulse × 480 s⁻¹, averaged over the window.
        var held = window.Average(read => MathF.Abs(Motor(read).Impulse) * 480f);
        output.WriteLine($"force {force} N, speed {speed} m/s: held push {held:F2} N (stall from tick {start})");
        Assert.InRange(held, push - 4f, push + 4f);
        // Over the window the held drive's work grows by under max(1 % of push × speed × 1 s, push × b): 0.6 J (40 N at 1.5 m/s),
        // 1.2 J (80 N at 1.5 m/s) and 1.2 J (30 N at 4 m/s), the 1 % term binding in every row. Failure: a stalled pusher draining
        // its Battery as if it moved, push × speed × 1 s = 60 J, 120 J and 120 J; correct: at most the push times the head's creep
        // within b, under 0.4 J.
        Assert.InRange(Motor(window[^1]).Work - Motor(window[0]).Work, 0f, MathF.Max(.01f * push * speed * 1f, push * heldBound));
    }

    [Fact]
    public async Task SaveLoadPauseStepAndResetPreserveCommandsParametersAndAuthoredState()
    {
        var authored = new WorkshopSavedConstruction(Machine(true, true, false), new(6));
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands,
            RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,
            WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, authored));
        Assert.Equal(authored, loaded); // Canonical authored fields and connections, not serialized bytes.
        await using var harness = await WorkshopIntegrationHarness.Building(loaded.Construction);
        var initial = Read(harness.Committed);
        await harness.Run();
        await harness.Advance(45);
        Assert.True(Read(harness.Committed).Coordinate > .1f);
        await harness.Require(WorkshopCommandKind.Pause);
        var pausedTick = harness.Committed.Tick.Value;
        await harness.Require(WorkshopCommandKind.Step);
        Assert.Equal(pausedTick + 1, harness.Committed.Tick.Value);
        await harness.Require(WorkshopCommandKind.Resume);
        await harness.Advance(30);
        Assert.True(Motor(harness.Committed).Work > 0f);
        await harness.Reset();
        Assert.Equal(initial.Coordinate, Read(harness.Committed).Coordinate);
        Assert.Equal(initial.Lower, Read(harness.Committed).Lower);
        Assert.Equal(initial.Upper, Read(harness.Committed).Upper);
        Assert.Equal(0f, Motor(harness.Committed).Work);
        Assert.Equal(PrismaticDrivePhase.Unpowered, Motor(harness.Committed).Phase);
        await harness.Run();
        await harness.Advance(240);
        Assert.InRange(Read(harness.Committed).Coordinate, .98f, 1.02f);
    }

    /// <summary>Advances one tick at a time until the pusher's committed drive reads arrived; false when the 10 s stall guard passes
    /// first (the 1 m stroke at 1.5 m/s takes under a second).</summary>
    private static async Task<bool> AdvanceUntilArrived(WorkshopIntegrationHarness harness)
    {
        for (var tick = 0; tick < 10 * 120; tick++)
        {
            await harness.Advance(1);
            if (Motor(harness.Committed).Arrival == DriveArrival.Arrived) return true;
        }
        return false;
    }

    // ENGINE-ISLANDS-SLEEP S5, the Reset row, on the production simulation: an extend command arrives at its limit; Reset returns the
    // drive's arrival to pending, and the next Run applies the Run-start rule (1 m from its target, so travelling on the first tick)
    // and arrives again. Failure excluded: arrival carried across Reset, so the restored head reads arrived at its retracted start
    // and its target speed stays 0, leaving the pusher still.
    [Fact]
    public async Task ResetReturnsTheDriveArrivalToPendingAndTheNextRunTravelsAndArrivesAgain()
    {
        await using var harness = await WorkshopIntegrationHarness.Building(Machine(true, true, false));
        Assert.Equal(DriveArrival.Pending, Motor(harness.Committed).Arrival);
        await harness.Run();
        Assert.True(await AdvanceUntilArrived(harness), "the first Run's extend command never arrived within the guard");
        await harness.Reset();
        Assert.Equal(DriveArrival.Pending, Motor(harness.Committed).Arrival);
        await harness.Run();
        await harness.Advance(1);
        Assert.Equal(DriveArrival.Travelling, Motor(harness.Committed).Arrival);
        Assert.True(await AdvanceUntilArrived(harness), "the Run after Reset never arrived within the guard");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HeadTransfersLoadThroughCargoToARopeAndDisconnectingTheRopeReleasesTravel(bool reversed)
    {
        const float cargoX = 1.15f + .15932827f + 8f * .04808397f;
        const float tieY = 2.7f + .5771f * (.453070f + 8f * .136734f);
        static float X(WorkshopRead read)
        {
            Assert.True(read.Bodies.TryGet(new(6), out var found));
            var body = found.Body;
            var rotation = found.Rotation;
            var offset = Vector3.Transform(new(0f, tieY - 2.7f, 0f),
                new Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W));
            return (body.Cell.X + body.Local.X) / 16f + offset.X;
        }
        WorkshopConstruction Fixture(bool connected)
        {
            var machine = Machine(true, true, false);
            var pusher = (WorkshopGenericInstance)machine.Instances[0];
            pusher = pusher with { Parameters = new([new(new("stroke"), 1.5f), new(new("speed"), .5f),
                new(new("acceleration"), 2f), new(new("force"), 100f)]) };
            var cargo = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("weight"), new(6),
                cargoX, 2.7f, 0f, 0, 0, 0, 1, new([new(new("mass"), 8f)]));
            var bench = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("wall"), new(7),
                4.1f, 2.5f, 0f, 0, 0, 0, 1,
                new([new(new("width"), 6f), new(new("height"), .4f), new(new("thickness"), 2f)]));
            var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(8),
                cargoX - 4f, tieY, -.18f, 0, 0, 0, 1);
            var instances = machine.Instances.Select(part => part.Id == Pusher ? pusher : part)
                .Append(cargo).Append(bench).Append(anchor).ToArray();
            if (reversed) Array.Reverse(instances); // §7 Order & Replay: the outcome must not depend on declaration order.
            return machine with
            {
                Instances = new(instances),
                Connections = connected ? machine.Connections.With(new(new(8), new PortId("Tie"), new(6), new PortId("Tie"),
                    WorkshopConnectionDomain.Rope, 4.4f)) : machine.Connections
            };
        }
        var tied = await WorkshopIntegrationHarness.Observe(Fixture(true), 960);
        var free = await WorkshopIntegrationHarness.Observe(Fixture(false), 960);
        // The declared geometry: the 8 kg Weight is a cylinder of radius 0.544 m, the rope ties 0.893 m above its base and the spherical
        // head pushes 0.3 m above it, so the weight's restoring moment about its far base edge is m·g·r = 8 × 9.81 × 0.544 = 42.7 N·m.
        // When the taut rope carries the push, the push and the rope's pull make a couple of arm 0.893 − 0.3 = 0.593 m, which tips the
        // weight above 42.7 ÷ 0.593 = 72 N, below the pusher's 100 N force, so the tied weight tips (owner decision 24aj item 1,
        // asserted below in both declaration orders), then falls from the bench and swings on the rope. The case asserts:
        // - the push moves the cargo: its tie travels more than 0.1 m before the rope's 0.4 m slack is taken up;
        // - the rope goes taut and, while taut, its length stays within 2 cm of its declared 4.4 m (the former test's band, under half a
        //   percent of the rope; failure: a taut rope visibly stretching instead of carrying the load), and on every tick it never
        //   exceeds that (the rope restrains its actual Tie attachment, so the tie never passes the rope's reach, cargoX + 0.42 m);
        // - disconnecting only the rope releases travel: the free cargo's tie ends more than 0.8 m past its start, beyond the reach the
        //   rope allows the tied one by more than 0.3 m;
        // - nothing gains energy: on every tick, in both runs, the weight's and the head's mechanical energy has risen by at most the
        //   pusher's committed drive work (Physics Core §7 Store & Drive Ledgers), plus the ledger allowance F_max·ε_v·t (100 N ×
        //   10⁻⁴ m/s × t, ε_v the drive ledger's residual, Multi-Domain §1) and the energy evaluation's own f32 rounding
        //   (IslandEnergyEnvelope.RoundingPerKilogram per kg);
        // - the tied cargo tips.
        // The tipped weight's final pose follows its fall, so neither the rope's length nor the tied tie's position at 8 s is asserted.
        var props = DeclaredPhysics.Of(new PartId("weight")).Mechanical!.MassFrame.Evaluate(
            new Dictionary<ParameterId, float> { [new("mass")] = 8f }, new(0, new Dictionary<LocalGasStoreId, ReferenceGasMass>()));
        const float headMass = .5f, force = 100f, ropeLength = 4.4f, ropeBand = .02f;
        double Energy(WorkshopRead read)
        {
            Assert.True(read.Bodies.TryGet(new(6), out var cargo));
            var q = new Quaternion(cargo.Rotation.X, cargo.Rotation.Y, cargo.Rotation.Z, cargo.Rotation.W);
            var w = Vector3.Transform(new Vector3(cargo.AngularVelocity.X, cargo.AngularVelocity.Y, cargo.AngularVelocity.Z),
                Quaternion.Conjugate(q));
            var v = new Vector3(cargo.Body.Velocity.X, cargo.Body.Velocity.Y, cargo.Body.Velocity.Z);
            var y = (cargo.Body.Cell.Y + cargo.Body.Local.Y) / 16f + Vector3.Transform(props.CentreOfMass, q).Y;
            var head = Read(read).Speed;
            return .5 * props.Mass * v.LengthSquared() + .5 * (props.PrincipalMoments.X * w.X * w.X +
                props.PrincipalMoments.Y * w.Y * w.Y + props.PrincipalMoments.Z * w.Z * w.Z) + props.Mass * 9.81 * y +
                .5 * headMass * head * head;
        }
        foreach (var (label, reads) in new[] { ("tied", tied), ("free", free) })
        {
            var initial = Energy(reads[0]);
            for (var i = 0; i < reads.Count; i++)
            {
                var allowance = force * 1e-4 * i / 120.0 + // ε_v = 10⁻⁴ m/s, Multi-Domain §1 drive ledger
                    (props.Mass + headMass) * IslandEnergyEnvelope.RoundingPerKilogram;
                var gain = Energy(reads[i]) - initial - Motor(reads[i]).Work;
                Assert.True(gain <= allowance, $"{label} tick {i}: the weight and head gained {gain:E3} J beyond the drive's work");
            }
        }
        Assert.True(tied.Max(X) > cargoX + .1f, "The head must physically transfer load into the tethered cargo.");
        Assert.Contains(tied, read => read.Presentation.Ropes[0].State == RopeState.Taut);
        foreach (var read in tied)
        {
            var rope = read.Presentation.Ropes[0];
            Assert.True(rope.CurrentLength <= ropeLength + ropeBand, $"tick {read.Tick.Value}: the rope is {rope.CurrentLength} m long");
            if (rope.State == RopeState.Taut)
                Assert.True(rope.CurrentLength >= ropeLength - ropeBand, $"tick {read.Tick.Value}: a taut rope {rope.CurrentLength} m long");
        }
        // Owner decision 24aj item 1: the tied cargo tips (the outcome the order check found in both declaration orders). Tipped
        // means its axis leans past 0.5 rad, beyond the 0.05 rad a held upright cylinder rocks (failure: the cargo stays upright).
        static float Tilt(WorkshopRead read)
        {
            Assert.True(read.Bodies.TryGet(new(6), out var found));
            var q = new Quaternion(found.Rotation.X, found.Rotation.Y, found.Rotation.Z, found.Rotation.W);
            return MathF.Acos(Math.Clamp(Vector3.Transform(Vector3.UnitY, q).Y, -1f, 1f));
        }
        var tilt = tied.Max(Tilt);
        output.WriteLine($"reversed {reversed}: largest tied cargo tilt {tilt:F4} rad");
        Assert.True(tilt > .5f, $"The tied cargo stayed upright (largest tilt {tilt} rad); owner decision 24aj records that it tips.");
        Assert.True(X(free[^1]) > cargoX + .8f, "Removing only the rope must release useful cargo travel.");
        Assert.True(X(free[^1]) > tied.Max(X) + .3f,
            $"The rope must restrain its actual Tie attachment: free={X(free[^1])}, tied at most={tied.Max(X)}.");
    }

    [Theory]
    [InlineData("stroke", .25f)] [InlineData("stroke", 3f)]
    [InlineData("speed", .25f)] [InlineData("speed", 4f)]
    [InlineData("acceleration", 1f)] [InlineData("acceleration", 30f)]
    [InlineData("force", 1f)] [InlineData("force", 100f)]
    public async Task ParameterEndpointsCompileAndProduceUsefulMotion(string key, float value)
    {
        var machine = Machine(true, true, false);
        var original = (WorkshopGenericInstance)machine.Instances[0];
        var parameters = new InstanceParameterCollection(original.Parameters.Select(p => p.Key == new ParameterId(key) ? new KeyValuePair<ParameterId, float>(p.Key, value) : p).ToArray());
        var changed = original with { Parameters = parameters };
        machine = machine with { Instances = new(machine.Instances.Select(p => p.Id == Pusher ? changed : p).ToArray()) };
        var compiled = CompiledSceneFixture.Compile(machine);
        var drive = compiled.Physics.PrismaticDrives.ToArray().Single(d => d.Selection == PrismaticTargetSelection.Directional);
        Assert.Equal(parameters[new("speed")], drive.MaxSpeed);
        Assert.Equal(parameters[new("acceleration")], drive.StoppingAcceleration);
        Assert.Equal(parameters[new("force")], drive.MaxEffort);
        Assert.Equal(parameters[new("speed")] * parameters[new("force")], drive.MaxPower);
        var reads = await WorkshopIntegrationHarness.Observe(machine, 240);
        Assert.Equal(parameters[new("stroke")], Read(reads[^1]).Upper);
        Assert.True(Read(reads[^1]).Coordinate > .1f, "Every admitted endpoint must produce at least 10 cm of useful stroke within two seconds.");
        Assert.True(Motor(reads[^1]).Work > 0f);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task OneSourceCanSupplyBothPowerAndCommandWithAnUnwiredCommandControl(bool commandConnected)
    {
        var machine = Machine(true, false, false);
        var wires = new List<WorkshopConnection> { new(Power, new PortId("Supply"), Pusher, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical) };
        if (commandConnected) wires.Add(new(Power, new PortId("Supply"), Pusher, Extend, WorkshopConnectionDomain.Electrical));
        machine = machine with { Connections = new(wires.ToArray()) };
        var reads = await WorkshopIntegrationHarness.Observe(machine, 240);
        Assert.True(Read(reads[^1]).SupplyClosed);
        if (commandConnected)
        {
            Assert.True(Read(reads[^1]).Coordinate > .5f);
            Assert.True(Motor(reads[^1]).Work > 0f);
        }
        else
        {
            Assert.All(reads, r => Assert.InRange(Read(r).Coordinate, -.005f, .005f));
            Assert.Equal(0f, Motor(reads[^1]).Work);
        }
    }

    private static Vector3 Position(WorkshopRead read, GpuBodyId id)
    {
        Assert.True(read.Bodies.TryGet(id, out var found));
        return new((found.Body.Cell.X + found.Body.Local.X) / 16f,
            (found.Body.Cell.Y + found.Body.Local.Y) / 16f, (found.Body.Cell.Z + found.Body.Local.Z) / 16f);
    }

    private static WorkshopConstruction CargoMachine(Quaternion rotation, float lateral, float force, bool vertical)
    {
        var machine = Machine(true, true, false);
        var origin = new Vector3(0, 3, 0);
        Vector3 World(Vector3 local) => origin + Vector3.Transform(local, rotation);
        var pusher = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("linear_pusher"), Pusher,
            origin.X, origin.Y, origin.Z, rotation.X, rotation.Y, rotation.Z, rotation.W,
            new([new(new("stroke"), 2.4f), new(new("speed"), 1.5f), new(new("acceleration"), 12f), new(new("force"), force)]));
        // Head radius .25 m, the Basketball's sphere .34 m. The vertical initial gap is 2 cm.
        var cargoPosition = World(new(vertical ? 1.46f : 1.55f, 0f, lateral));
        var cargo = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("ball"), new(6),
            cargoPosition.X, cargoPosition.Y, cargoPosition.Z, 0, 0, 0, 1);
        var instances = new List<IWorkshopInstance> { pusher, cargo,
            PlacedParts.Battery(Power, 10, 3, 10), PlacedParts.Battery(Positive, 12, 3, 10),
            PlacedParts.Battery(Negative, 14, 3, 10, enabled: ElectricalEnable.Disabled) };
        if (!vertical)
        {
            // Bench starts at local x=1.2 m, beyond the initial head and base; its top supports the .35 m cargo envelope.
            var bench = World(new(3.2f, -.55f, .5f));
            instances.Add(WorkshopInput.Generic(RuntimeTestServices.Bundle, new("wall"), new(7),
                bench.X, bench.Y, bench.Z, rotation.X, rotation.Y, rotation.Z, rotation.W,
                new([new(new("width"), 4f), new(new("height"), .4f), new(new("thickness"), 2f)])));
        }
        return machine with { Instances = new(instances.ToArray()),
            Connections = new(machine.Connections.Where(link => link.Target == Pusher).ToArray()) };
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(90f)]
    [InlineData(180f)]
    public async Task RotatedSphericalHeadPushesCargoAndLateralClearanceMisses(float degrees)
    {
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * MathF.PI / 180f);
        var axis = Vector3.Transform(Vector3.UnitX, rotation);
        var hit = await WorkshopIntegrationHarness.Observe(CargoMachine(rotation, 0f, 40f, false), 720);
        var miss = await WorkshopIntegrationHarness.Observe(CargoMachine(rotation, 1f, 40f, false), 720);
        float Advance(List<WorkshopRead> reads) => Vector3.Dot(Position(reads[^1], new(6)) - Position(reads[0], new(6)), axis);
        Assert.True(Advance(hit) > 1f, "The actual spherical head must move cargo by a useful metre in its rotated direction.");
        Assert.InRange(MathF.Abs(Advance(miss)), 0f, .02f); // No axial push across 1 m lateral clearance over six seconds.
        Assert.True(Motor(hit[^1]).Work > 0f);
    }

    [Theory]
    [InlineData(1f, false)]
    [InlineData(40f, true)]
    public async Task VerticalPackageLiftsCargoOnlyWithSufficientDeclaredForce(float force, bool lifts)
    {
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        var reads = await WorkshopIntegrationHarness.Observe(CargoMachine(rotation, 0f, force, true), 720);
        var initial = Position(reads[0], new(6)).Y;
        var lift = reads.Max(read => Position(read, new(6)).Y) - initial;
        if (lifts) Assert.True(lift > .5f, "40 N must lift the actual cargo more than half a metre within six seconds.");
        else Assert.InRange(lift, 0f, .02f); // 1 N cannot lift a 1 kg payload against 9.81 m/s² gravity.
    }

    [Fact]
    public async Task CargoTransferResetRestoresEveryAuthoredBodyAndSemanticReplay()
    {
        var authored = CargoMachine(Quaternion.Identity, 0f, 40f, false);
        var saved = new WorkshopSavedConstruction(authored, new(8));
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply,
            RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
        Assert.Equal(saved, loaded);
        await using var harness = await WorkshopIntegrationHarness.Building(loaded.Construction);
        var initial = harness.Committed;
        for (var replay = 0; replay < 2; replay++)
        {
            await harness.Run(); await harness.Advance(480);
            Assert.True(Position(harness.Committed, new(6)).X > Position(initial, new(6)).X + 1f);
            Assert.True(Motor(harness.Committed).Work > 0f);
            Assert.True(Read(harness.Committed).Coordinate >= 2.4f - PhysicalTolerance.ActuatorStopSlopMetres);
            await harness.Reset();
            Assert.Equal(authored, harness.Construction); // All decoded poses, parameters, connections, settings and puzzle state.
            Assert.Equal(initial.Bodies.Count, harness.Committed.Bodies.Count);
            for (var index = 0; index < initial.Bodies.Count; index++)
            {
                var before = initial.Bodies[index];
                Assert.True(harness.Committed.Bodies.TryGet(before.Body.Id, out var after));
                Assert.Equal(before.Body.Cell, after.Body.Cell); Assert.Equal(before.Body.Local, after.Body.Local);
                Assert.Equal(before.Rotation, after.Rotation); Assert.Equal(before.Body.Velocity, after.Body.Velocity);
                Assert.Equal(before.AngularVelocity, after.AngularVelocity); Assert.Equal(before.LocalCentreOfMass, after.LocalCentreOfMass);
            }
            var head = authored.Instances.Identities[Pusher].Sliders[0].Body;
            Assert.Equal(Position(initial, head), Position(harness.Committed, head));
            Assert.Equal(0f, Motor(harness.Committed).Work);
            Assert.Equal(0f, Read(harness.Committed).Coordinate);
        }
    }

    internal static WorkshopConstruction Machine(bool power, bool positive, bool negative)
    {
        var pusher = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("linear_pusher"), Pusher, 0, 3, 0, 0, 0, 0, 1,
            new([new(new("stroke"), 1f), new(new("speed"), 1.5f), new(new("acceleration"), 12f), new(new("force"), 40f)]));
        var gate = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("powered_gate"), Gate, 6, 3, 0, 0, 0, 0, 1);
        return new(new(2), WorkshopCadenceSettings.Default(),
            new(pusher, PlacedParts.Battery(Power, -3, 3, 0, enabled: power ? ElectricalEnable.Enabled : ElectricalEnable.Disabled),
                PlacedParts.Battery(Positive, -5, 3, 0, enabled: positive ? ElectricalEnable.Enabled : ElectricalEnable.Disabled),
                PlacedParts.Battery(Negative, -7, 3, 0, enabled: negative ? ElectricalEnable.Enabled : ElectricalEnable.Disabled), gate),
            Connections: new(
                new(Power, new PortId("Supply"), Pusher, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
                new(Positive, new PortId("Supply"), Pusher, Extend, WorkshopConnectionDomain.Electrical),
                new(Negative, new PortId("Supply"), Pusher, Retract, WorkshopConnectionDomain.Electrical),
                new(Pusher, Extended, Gate, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)));
    }
}
