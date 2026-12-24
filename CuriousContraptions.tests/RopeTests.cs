using System.Buffers.Binary;
using System.Numerics;
using Google.FlatBuffers;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Wire = CuriousContraptions.Wire;

namespace CuriousContraptions.Tests;

public sealed class RopeTests
{
    private static WorkshopConstruction Hanging(bool connected = true, float length = 3f)
    {
        var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(1), 0f, 6f, -.18f, 0f, 0f, 0f, 1f);
        var weight = WeightTests.Placed(2, 0, 3 - .57710344f, 0, 4f);
        return new(new(2), WorkshopCadenceSettings.Default(), new(anchor, weight), Connections: connected
            ? new(new WorkshopConnection(new(1), new PortId("Tie"), new(2), new PortId("Tie"), WorkshopConnectionDomain.Rope, length))
            : WorkshopConnections.Empty);
    }

    [Fact]
    public async Task ACompleteRopeSupportsItsLoadWhileAnUnconnectedLoadFalls()
    {
        await using var supported = await WorkshopIntegrationHarness.Running(Hanging());
        await using var free = await WorkshopIntegrationHarness.Running(Hanging(false));
        // A 0.1m support allowance is smaller than the load's height and far smaller than its 2m floor clearance.
        // Across three game seconds a disconnected or cumulatively falling load must fail.
        foreach (var read in await supported.Advance(360))
            Assert.InRange(Height(read), 2.32f, 2.53f);
        await free.Advance(120);
        Assert.True(Height(free.Committed) < 1f);
    }

    [Fact]
    public async Task SlackRopeDoesNotAccelerateTheFallingLoad()
    {
        await using var slack = await WorkshopIntegrationHarness.Running(Hanging(length: 8f));
        await using var free = await WorkshopIntegrationHarness.Running(Hanging(false));
        await slack.Advance(30); await free.Advance(30);
        Assert.InRange(MathF.Abs(Height(slack.Committed) - Height(free.Committed)), 0f, .005f);
        Assert.True(Height(slack.Committed) < 2.3f);
    }

    // ---- a taut rope at rest commits rest (engine-tensile-drive-coupling) ----------------------------------------------------------

    /// <summary>The observed window for a load held at rest: 3 s, the first second left to settle.</summary>
    private const int RestTicks = 360, SettleTicks = 120;
    /// <summary>The 0.5 mm resting envelope (m) of the game-grade envelope: how far a load held at rest may wander over the observed
    /// window.</summary>
    private const float RestingEnvelope = .0005f;
    /// <summary>The committed speed (m/s) a load held at rest may read. Committed body velocity is published state, read through
    /// <see cref="WorkshopRead"/> by every consumer of the committed world. A load held at rest by a rope must read as rest, as a
    /// bench-held load does. Integrated over the run, that reading must not imply motion beyond the resting envelope. The assertions
    /// cover the 2 s after the 1 s settle; the divisor is the full 3 s run, the more conservative choice, so |v| ≤ 0.5 mm / 3 s. A
    /// tensile row soft in relax committed g/(2ζω + hω²) = 1.25 mm/s on a static hang, whatever the mass, while
    /// the pose held still. This is a test bound, distinct from the engine's 0.01 m/s actuator rest speed.</summary>
    private const float HeldRestSpeed = RestingEnvelope / 3f;

    public enum Support { Rope, Bench }

    // A Weight hanging at rest on a taut rope from a static anchor reads as rest through its committed velocity, as one resting on the
    // bench does. The control is the same Weight and anchor, unconnected, on the bench, whose contact is already rigid in relax. The
    // rope case first checks that the rope carries the load: it stays within 0.1 m of its hang height, far above the bench. Both cases
    // check the recipe's "no drift over 3 s" pose control, applied to the 2 s after the 1 s settle: the settled height spread stays
    // within the 0.5 mm envelope. That control held before this slice; only the committed velocity failed. Two masses, since the
    // defect is mass-independent while the rope's tension is not.
    [Theory]
    [InlineData(1f, Support.Rope)]
    [InlineData(6.8f, Support.Rope)]
    [InlineData(1f, Support.Bench)]
    public async Task ALoadAtRestOnATautRopeCommitsNoVelocityLikeOneRestingOnTheBench(float mass, Support support)
    {
        var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(1), 0f, 6f, -.18f, 0f, 0f, 0f, 1f);
        var tie = DeclaredPorts.Current.LocalPosition(WeightTests.Placed(2, 0, 0, 0, mass), new PortId("Tie")).Y;
        var hang = 3f - tie;
        var bench = (float)WorkshopConstruction.WorkbenchSurface.Value;
        var weight = WeightTests.Placed(2, 0, support == Support.Rope ? hang : bench, 0, mass);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(anchor, weight), Connections:
            support == Support.Rope
                ? new(new WorkshopConnection(anchor.Id, new PortId("Tie"), weight.Id, new PortId("Tie"), WorkshopConnectionDomain.Rope, 3f))
                : WorkshopConnections.Empty);
        await using var harness = await WorkshopIntegrationHarness.Running(construction);
        var reads = await harness.Advance(RestTicks);

        Assert.All(reads, read => Assert.InRange(Height(read), support == Support.Rope ? hang - .1f : bench - RestingEnvelope,
            support == Support.Rope ? hang + .1f : bench + RestingEnvelope));
        var settled = reads.Skip(SettleTicks).Select(Height).ToList();
        Assert.True(settled.Max() - settled.Min() <= RestingEnvelope,
            $"the {mass} kg Weight at rest on the {support} drifted {(settled.Max() - settled.Min()) * 1000f:F3} mm over the settled ticks");
        Assert.All(reads.Skip(SettleTicks), read =>
        {
            Assert.True(read.Bodies.TryGet(weight.Id, out var body));
            Assert.True(MathF.Abs(body.Body.Velocity.Y) <= HeldRestSpeed,
                $"tick {read.Tick.Value}: the {mass} kg Weight at rest on the {support} commits Vy {body.Body.Velocity.Y:E3} m/s");
        });
    }

    // Genericity: the same rule holds a supplied prismatic drive. A 1 kg slider driven up toward a 1.2 m target is stopped 0.5 m up by
    // a rope to its static frame. Its command stays at its 1.6 m/s maximum speed (√(2·8·0.7) m/s is above it), so the drive ledger caps
    // its push at P_max ÷ |v_t| = 24 W ÷ 1.6 m/s = 15 N (Multi-Domain §1), under its 16 N effort and above the slider's 9.81 N weight
    // plus its spring's 3 N/m × 0.5 m: the rope carries the 3.7 N left over. (The former 12 W rating gave 7.5 N, under the slider's
    // weight, so the slider never reached its rope.) Once settled it holds short of its target, its rope taut (within the 0.5 mm envelope
    // of the rope's length), and reads as rest through its committed axial velocity (HeldRestSpeed). A rope soft in relax committed
    // T·m_inv/(2ζω + hω²) ≈ 0.6 mm/s here.
    [Fact]
    public void ASuppliedPrismaticDriveHeldByARopeHoldsShortOfItsTargetAndCommitsRest()
    {
        const float rope = .5f;
        var declared = new LawScene(bench: false);
        var frame = declared.StaticBox(new(0, 5, 0), new(.2f, .2f, .2f));
        var moving = declared.Box(new(0, 5, 0), new(.25f, .25f, .25f), 1f, LawMaterial.Domino);
        var joint = declared.Prismatic(frame, moving, ConstraintFrame.Identity, ConstraintFrame.Identity, -.2f, 2f, 3f, .5f,
            ConnectedCollision.Disabled);
        declared.Drive(joint, 1.2f, 1.6f, 8f, 16f, 24f);
        var s = declared.Admit().Scene;
        var span = new TensileSpanDeclaration(new(s.NextIdentity), new(s.NextIdentity + 1), 0, frame, Vector3.Zero, moving, Vector3.Zero,
            rope, true);
        var scene = new PhysicsSceneDeclaration(s.Document, s.NextIdentity + 2, s.Bodies, s.Colliders, s.Materials, [], [],
            prismatics: s.Prismatics, electricalSources: s.Electrical.Sources, supplyNodes: s.SupplyGraph.Nodes.ToArray(),
            supplyEdges: s.SupplyGraph.Edges.ToArray(),
            prismaticDrives: s.PrismaticDrives, tensileSpans: [span]);
        var world = new LawWorld(scene, PhysicsGpuAbi.Admission(scene, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1))), SimulationCadence.Hz120);

        var held = new List<LawBody>();
        world.Step(RestTicks, (tick, state) => { if (tick > SettleTicks) held.Add(state[moving]); }, supplied: true);

        Assert.All(held, body => Assert.InRange(body.Position.Y - 5f, rope - RestingEnvelope, rope + RestingEnvelope));
        Assert.All(held, body => Assert.True(MathF.Abs(body.Velocity.Y) <= HeldRestSpeed,
            $"the slider held by its rope commits an axial velocity of {body.Velocity.Y:E3} m/s"));
    }

    [Theory]
    [InlineData(.05f)]
    [InlineData(200f)]
    public void AuthoredLengthBoundariesRoundTrip(float length)
    {
        var construction = Hanging(length: length);
        construction.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        var saved = new WorkshopSavedConstruction(construction, new(3));
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
        Assert.Equal(length, Assert.Single(loaded.Construction.Connections).RopeLength);
    }

    [Theory]
    [InlineData(0f, WorkshopEditRejection.RopeTooShort)]
    [InlineData(.049f, WorkshopEditRejection.RopeTooShort)]
    [InlineData(200.01f, WorkshopEditRejection.RopeTooLong)]
    [InlineData(float.NaN, WorkshopEditRejection.MalformedConnection)]
    public void InvalidLengthsRefuseBeforeInstallation(float length, WorkshopEditRejection cause) =>
        EditRefusal.Is(cause, () => Hanging(length: length).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));


    [Fact]
    public async Task BrowserRequiresAnExactDeclaredSpanForAppliedCut()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        await transport.Construct(Hanging());
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Pause)).Applicable);
        var span = Assert.Single(transport.Committed.Presentation.Ropes.ToArray()).Id;
        var unknown = new RopeSpanId(ulong.MaxValue);
        var refusal = await client.Execute(WorkshopCommandKind.CutRope, cut: unknown);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.UnknownRopeSpan), refusal.Response.Result);
        transport.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(refusal.Response.Result, actual.Result);
            return WorkshopWireFlatBuffers.EncodeResponse(actual with { Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None) });
        };
        var error = await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.CutRope, cut: unknown));
        Assert.Equal("Applied rope cut requires its exact declared span.", error.Message);
        Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
        var applied = await client.Execute(WorkshopCommandKind.CutRope, cut: span);
        Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), applied.Response.Result);
        Assert.Contains(applied.Response.Sequence, transport.CompletedAcknowledgements);
        Assert.True((await client.Execute(WorkshopCommandKind.Step)).Applicable);
        var cut = Assert.Single(transport.Committed.Presentation.Ropes.ToArray());
        Assert.Equal(span, cut.CutSpan);
        Assert.Equal(RopeIntegrity.Cut, cut.Integrity);
    }

    private static WorkshopConstruction TwoIndependentCutRoutes()
    {
        var construction = TwoPulleyAtwood().Construction;
        var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(5), 8f, 6f, -.18f, 0f, 0f, 0f, 1f);
        var weight = WeightTests.Placed(6, 8f, 3 - .57710344f, 0, 4f);
        var link = new WorkshopConnection(anchor.Id, new PortId("Tie"), weight.Id, new PortId("Tie"), WorkshopConnectionDomain.Rope, 3f);
        return construction with
        {
            Instances = new(construction.Instances.Append(anchor).Append(weight).ToArray()),
            Connections = new(construction.Connections.Append(link).ToArray())
        };
    }

    private static (RopeSpanRead[] Routed, RopeSpanRead Separate) CutRoutes(WorkshopRead read)
    {
        var routes = read.Presentation.Ropes.ToArray().GroupBy(row => row.Route).ToArray();
        Assert.Equal(2, routes.Length);
        var routed = Assert.Single(routes, route => route.Count() == 3).OrderBy(row => row.Order).ToArray();
        var separate = Assert.Single(Assert.Single(routes, route => route.Count() == 1));
        return (routed, separate);
    }

    private static WorkshopCommandReceipt CutReceipt(BrowserWorkshopClient client) =>
        client.Observation.Receipts(client.Observation.Session, default).Value![^1];

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task PendingCutOwnsItsRouteAtArrivalAndSurvivesPauseAndResume(bool anotherSpan, bool beforeFirstTake)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(TwoIndependentCutRoutes())).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        var (routed, separate) = CutRoutes(transport.Committed);
        var target = anotherSpan ? routed[1].Id : routed[0].Id;

        var arrival = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        transport.HoldNextAcknowledgement = true;
        transport.NextAcknowledgementArrival = arrival;
        var first = client.Execute(WorkshopCommandKind.CutRope, cut: routed[0].Id);
        var sequence = client.Pending!.Value.Sequence;
        Assert.Same(arrival.Task, await Task.WhenAny(arrival.Task, first).WaitAsync(timeout, cancellation));
        try
        {
            Assert.False(first.IsCompleted);
            Assert.DoesNotContain(sequence, transport.CompletedAcknowledgements);
            var refused = await client.Execute(WorkshopCommandKind.CutRope, cut: target);
            Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.RopeAlreadyCut), refused.Response.Result);
            Assert.Contains(refused.Response.Sequence, transport.CompletedAcknowledgements);
            if (beforeFirstTake) await RefuseRelabelledPendingCut(transport, target);
        }
        finally { transport.ReleaseAcknowledgement(); }
        var admitted = await first.WaitAsync(timeout, cancellation);
        Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), admitted.Response.Result);
        Assert.Equal(sequence, admitted.Response.Sequence);
        Assert.Contains(sequence, transport.CompletedAcknowledgements);

        var physicalBeforePause = transport.Committed.PhysicalRevision;
        Assert.True((await client.Execute(WorkshopCommandKind.Pause)).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Resume)).Applicable);
        Assert.Equal(physicalBeforePause, transport.Committed.PhysicalRevision);
        Assert.All(transport.Committed.Presentation.Ropes.ToArray(), row => Assert.Equal(RopeIntegrity.Intact, row.Integrity));

        if (!beforeFirstTake) await RefuseRelabelledPendingCut(transport, target);

        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.CutRope, cut: separate.Id)).Response.Result.Outcome);
        Assert.True((await client.Execute(WorkshopCommandKind.Pause)).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Step)).Applicable);
        var cut = transport.Committed.Presentation.Ropes.ToArray();
        Assert.All(cut, row => Assert.Equal(RopeIntegrity.Cut, row.Integrity));
        Assert.True((await client.Execute(WorkshopCommandKind.Reset)).Applicable);
        Assert.All(transport.Committed.Presentation.Ropes.ToArray(), row => Assert.Equal(RopeIntegrity.Intact, row.Integrity));
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.CutRope, cut: routed[0].Id)).Response.Result.Outcome);
    }

    private static async Task RefuseRelabelledPendingCut(WorkshopActivationAnimationTests.NativeClient transport, RopeSpanId target)
    {
        var client = transport.Client;
        var prior = CutReceipt(client);
        transport.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.RopeAlreadyCut), actual.Result);
            return WorkshopWireFlatBuffers.EncodeResponse(actual with { Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None) });
        };
        var error = await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.CutRope, cut: target));
        Assert.Equal("Applied rope cut requires a route without a pending cut.", error.Message);
        Assert.Equal(prior, CutReceipt(client));
        Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task CutDuringAnotherPauseKeepsItsRealBusyOutcome(bool relabel, bool beforePrepare)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(TwoIndependentCutRoutes())).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        var (routed, separate) = CutRoutes(transport.Committed);
        var prior = CutReceipt(client);
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        var controls = transport.ScheduleControls.Count;
        var tickRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reachedDrain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<WorkshopCommandResult>? tick = null;
        Action? heldCandidate = null;
        if (beforePrepare)
            tick = transport.AdvanceWithHeldDelivery(tickRelease.Task, () => reachedDrain.SetResult(),
                () => transport.ReleasePhysicalRead());
        else heldCandidate = transport.HoldPreparedCandidate();

        var pause = client.Execute(WorkshopCommandKind.Pause);
        Action release;
        if (beforePrepare)
        {
            release = () => tickRelease.TrySetResult();
            await reachedDrain.Task.WaitAsync(timeout, cancellation);
            Assert.Equal(controls, transport.ScheduleControls.Count);
        }
        else release = heldCandidate!;
        Assert.False(pause.IsCompleted);
        try
        {
            transport.TransformNextAcknowledgement = actual =>
            {
                Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), actual.Result);
                return WorkshopWireFlatBuffers.EncodeResponse(relabel
                    ? actual with { Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None) }
                    : actual);
            };
            var attempt = client.Execute(WorkshopCommandKind.CutRope, cut: routed[0].Id);
            if (relabel)
            {
                var error = await Assert.ThrowsAsync<ArgumentException>(() => attempt.WaitAsync(timeout, cancellation));
                Assert.Equal("Applied command cannot cross another worker operation.", error.Message);
                Assert.Equal(prior, CutReceipt(client));
                Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
            }
            else
            {
                var busy = await attempt.WaitAsync(timeout, cancellation);
                Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), busy.Response.Result);
                Assert.Equal(busy.Response.Sequence, CutReceipt(client).Sequence);
                Assert.Contains(busy.Response.Sequence, transport.CompletedAcknowledgements);
            }
            Assert.False(pause.IsCompleted);
        }
        finally { release(); }
        var paused = await pause.WaitAsync(timeout, cancellation);
        if (tick is not null) Assert.Equal(WorkshopCommandOutcome.Applied, (await tick.WaitAsync(timeout, cancellation)).Outcome);
        Assert.True(paused.Applicable);
        Assert.Equal(WorkshopSimulationPhase.Paused, paused.Response.Phase);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.CutRope, cut: routed[0].Id)).Response.Result.Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.CutRope, cut: separate.Id)).Response.Result.Outcome);
    }

    [Theory]
    [InlineData(WorkshopCommandKind.CutRope, WorkshopCommandKind.CutRope, false)]
    [InlineData(WorkshopCommandKind.CutRope, WorkshopCommandKind.CutRope, true)]
    [InlineData(WorkshopCommandKind.CutRope, WorkshopCommandKind.ConfigureRunControl, false)]
    [InlineData(WorkshopCommandKind.CutRope, WorkshopCommandKind.ConfigureRunControl, true)]
    [InlineData(WorkshopCommandKind.ConfigureRunControl, WorkshopCommandKind.CutRope, false)]
    [InlineData(WorkshopCommandKind.ConfigureRunControl, WorkshopCommandKind.CutRope, true)]
    [InlineData(WorkshopCommandKind.ConfigureRunControl, WorkshopCommandKind.ConfigureRunControl, false)]
    [InlineData(WorkshopCommandKind.ConfigureRunControl, WorkshopCommandKind.ConfigureRunControl, true)]
    public async Task CommandsDuringAnotherGpuDrainKeepTheirRealBusyOutcome(WorkshopCommandKind earlierKind,
        WorkshopCommandKind neighborKind, bool relabel)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var battery = PlacedParts.Battery(new(18), 3, 7, 0, enabled: ElectricalEnable.Disabled);
        var scene = TwoIndependentCutRoutes();
        Assert.True((await transport.Construct(scene with { Instances = new(scene.Instances.Append(battery).ToArray()) })).Applicable);
        var row = Assert.Single(client.RunControls);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        var (routed, separate) = CutRoutes(transport.Committed);
        var before = ReadFrom(client);
        var prior = CutReceipt(client);
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tick = transport.AdvanceWithHeldDelivery(release.Task, () => { }, () => transport.ReleasePhysicalRead());
        Task<WorkshopDelivery> Control(ElectricalEnable value) => client.Execute(WorkshopCommandKind.ConfigureRunControl,
            runControl: new(battery.Id, row.Id, RunControlValue.Of(value)));
        var earlier = earlierKind == WorkshopCommandKind.CutRope
            ? client.Execute(earlierKind, cut: routed[0].Id)
            : Control(ElectricalEnable.Enabled);
        var neighborEnable = earlierKind == WorkshopCommandKind.CutRope ? ElectricalEnable.Enabled : ElectricalEnable.Disabled;
        var earlierIdentity = client.Pending!.Value;
        try
        {
            Assert.False(tick.IsCompleted);
            Assert.False(earlier.IsCompleted);
            transport.TransformNextAcknowledgement = actual =>
            {
                Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), actual.Result);
                Assert.Equal(before.PhysicalRevision, actual.Read.PhysicalRevision);
                return WorkshopWireFlatBuffers.EncodeResponse(relabel
                    ? actual with { Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None) }
                    : actual);
            };
            var neighbor = neighborKind == WorkshopCommandKind.CutRope
                ? client.Execute(neighborKind, cut: separate.Id) : Control(neighborEnable);
            if (relabel)
            {
                var error = await Assert.ThrowsAsync<ArgumentException>(() => neighbor.WaitAsync(timeout, cancellation));
                Assert.Equal("Applied command cannot cross another worker operation.", error.Message);
                Assert.Equal(prior, CutReceipt(client));
                Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
            }
            else
            {
                var busy = await neighbor.WaitAsync(timeout, cancellation);
                Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), busy.Response.Result);
                Assert.Equal(busy.Response.Sequence, CutReceipt(client).Sequence);
                Assert.Contains(busy.Response.Sequence, transport.CompletedAcknowledgements);
            }
            Assert.False(earlier.IsCompleted);
            Assert.Equal(before.PhysicalRevision, ReadFrom(client).PhysicalRevision);
        }
        finally { release.TrySetResult(); }

        Assert.Equal(WorkshopCommandOutcome.Applied, (await tick.WaitAsync(timeout, cancellation)).Outcome);
        var accepted = await earlier.WaitAsync(timeout, cancellation);
        Assert.Equal(earlierIdentity.Sequence, accepted.Response.Sequence);
        Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), accepted.Response.Result);
        Assert.Contains(earlierIdentity.Sequence, transport.CompletedAcknowledgements);
        await transport.Advance(1);
        var after = ReadFrom(client);
        Assert.True(after.PhysicalRevision.Value > before.PhysicalRevision.Value);
        Assert.Equal(transport.LatestWorkerRead.Publication.Value,
            BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
        if (earlierKind == WorkshopCommandKind.CutRope) AssertCut(after, routed[0], separate);
        Assert.Equal(1, after.Electrical.Count);
        Assert.Equal(battery.Id, after.Electrical[0].Owner);
        Assert.Equal(earlierKind == WorkshopCommandKind.ConfigureRunControl ? ElectricalEnable.Enabled : ElectricalEnable.Disabled,
            after.Electrical[0].Enabled);
        var independent = await (neighborKind == WorkshopCommandKind.CutRope
            ? client.Execute(neighborKind, cut: separate.Id) : Control(neighborEnable)).WaitAsync(timeout, cancellation);
        Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), independent.Response.Result);
        Assert.Equal(independent.Response.Sequence, CutReceipt(client).Sequence);
        Assert.Contains(independent.Response.Sequence, transport.CompletedAcknowledgements);
        if (neighborKind == WorkshopCommandKind.ConfigureRunControl)
        {
            await transport.Advance(1).WaitAsync(timeout, cancellation);
            Assert.Equal(neighborEnable, ReadFrom(client).Electrical[0].Enabled);
        }
    }

    [Fact]
    public async Task ArrivedPauseDoesNotBlockAPausedCutWhileItsTakeIsHeld()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(Hanging())).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        var prior = CutReceipt(client);
        var arrival = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        transport.HoldNextAcknowledgement = true;
        transport.NextAcknowledgementArrival = arrival;
        var pause = client.Execute(WorkshopCommandKind.Pause);
        var paused = client.Pending!.Value;
        try
        {
            Assert.Same(arrival.Task, await Task.WhenAny(arrival.Task, pause).WaitAsync(timeout, cancellation));
            Assert.False(pause.IsCompleted);
            Assert.Equal(prior, CutReceipt(client));
            Assert.Contains(paused.Sequence, transport.ProducedAcknowledgements);
            Assert.DoesNotContain(paused.Sequence, transport.CompletedAcknowledgements);

            var row = Assert.Single(ReadFrom(client).Presentation.Ropes.ToArray());
            Assert.Equal(RopeIntegrity.Intact, row.Integrity);
            var cut = await client.Execute(WorkshopCommandKind.CutRope, cut: row.Id).WaitAsync(timeout, cancellation);
            Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cut.Response.Result);
            Assert.Equal(WorkshopSimulationPhase.Paused, cut.Response.Phase);
            Assert.Equal(cut.Response.Sequence, CutReceipt(client).Sequence);
            Assert.Contains(cut.Response.Sequence, transport.CompletedAcknowledgements);
            Assert.DoesNotContain(paused.Sequence, transport.CompletedAcknowledgements);
        }
        finally { transport.ReleaseAcknowledgement(); }

        var result = await pause.WaitAsync(timeout, cancellation);
        Assert.Equal(paused.Sequence, result.Response.Sequence);
        Assert.Equal(WorkshopSimulationPhase.Paused, result.Response.Phase);
        Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), result.Response.Result);
        Assert.Equal(paused.Sequence, CutReceipt(client).Sequence);
        Assert.Contains(paused.Sequence, transport.CompletedAcknowledgements);
    }

    public enum CutProgress { Read, Acknowledgement, Step }
    public enum CutEndpointAlteration { MissingCut, WrongSpan, ExtraRoute }

    [Theory]
    [InlineData(CutProgress.Read, CutEndpointAlteration.MissingCut)]
    [InlineData(CutProgress.Read, CutEndpointAlteration.WrongSpan)]
    [InlineData(CutProgress.Read, CutEndpointAlteration.ExtraRoute)]
    [InlineData(CutProgress.Acknowledgement, CutEndpointAlteration.MissingCut)]
    [InlineData(CutProgress.Acknowledgement, CutEndpointAlteration.WrongSpan)]
    [InlineData(CutProgress.Acknowledgement, CutEndpointAlteration.ExtraRoute)]
    [InlineData(CutProgress.Step, CutEndpointAlteration.MissingCut)]
    [InlineData(CutProgress.Step, CutEndpointAlteration.WrongSpan)]
    [InlineData(CutProgress.Step, CutEndpointAlteration.ExtraRoute)]
    public async Task NextPhysicalEndpointMustCommitTheExactAdmittedCut(CutProgress channel, CutEndpointAlteration alteration)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(TwoIndependentCutRoutes())).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        if (channel == CutProgress.Step) Assert.True((await client.Execute(WorkshopCommandKind.Pause)).Applicable);
        var (route, independent) = CutRoutes(transport.Committed);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.CutRope, cut: route[0].Id)).Response.Result.Outcome);
        var prior = CutReceipt(client);
        var physical = transport.Committed.PhysicalRevision;
        var before = ReadFrom(client);
        PresentationEndpoint LatestPose()
        {
            transport.Frame(out var sample);
            return Assert.IsType<PresentationEndpoint>(sample.Evidence.Latest);
        }
        var beforePose = LatestPose();
        Assert.Equal(before.Capture, beforePose.Capture);
        WorkshopRead Alter(WorkshopRead read)
        {
            AssertCut(read, route[0], independent);
            return alteration switch
            {
                CutEndpointAlteration.MissingCut => ChangeCut(read, route[0].Route, default),
                CutEndpointAlteration.WrongSpan => ChangeCut(read, route[0].Route, route[1].Id),
                CutEndpointAlteration.ExtraRoute => ChangeCut(read, independent.Route, independent.Id),
                _ => throw new ArgumentOutOfRangeException(nameof(alteration))
            };
        }

        if (channel == CutProgress.Step)
        {
            transport.BeforePrepareEndpoint = (endpoint, transition) =>
            {
                Assert.Equal(ScheduleTransition.Step, transition);
                Assert.Equal(physical.Value + 1, endpoint.Read.PhysicalRevision.Value);
                var wrong = endpoint with { Read = Alter(endpoint.Read) };
                var refusal = Assert.Throws<ArgumentException>(() => transport.DeliverPrepare(wrong, transition));
                Assert.Equal("Rope integrity changed without an admitted cut.", refusal.Message);
                Assert.Equal(prior, CutReceipt(client));
                Assert.Equal(before.PhysicalRevision, ReadFrom(client).PhysicalRevision);
                Assert.Equal(beforePose, LatestPose());
            };
            var step = await client.Execute(WorkshopCommandKind.Step);
            Assert.True(step.Applicable);
            Assert.Equal(step.Response.Sequence, CutReceipt(client).Sequence);
            AssertCut(step.Response.Read, route[0], independent);
            return;
        }

        // No intermediate packet is admitted. The next received physical commit must still carry the exact cut.
        await transport.AdvanceWithoutDelivery(2);
        var genuine = transport.LatestWorkerRead;
        var delivered = transport.DeliveredPhysicalReads;
        Assert.Equal(physical.Value + 2, genuine.Read.PhysicalRevision.Value);
        if (channel == CutProgress.Read)
        {
            var wrong = genuine with { Read = Alter(genuine.Read) };
            var error = Assert.Throws<ArgumentException>(() => transport.DeliverRead(wrong));
            Assert.Equal("Rope integrity changed without an admitted cut.", error.Message);
            Assert.Equal(delivered, transport.DeliveredPhysicalReads);
        }
        else
        {
            transport.TransformNextAcknowledgement = actual =>
            {
                Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), actual.Result);
                Assert.Equal(genuine.Read.PhysicalRevision, actual.Read.PhysicalRevision);
                return WorkshopWireFlatBuffers.EncodeResponse(actual with { Read = Alter(actual.Read) });
            };
            var error = await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.ObserveMemory));
            Assert.Equal("Rope integrity changed without an admitted cut.", error.Message);
            Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
        }
        Assert.Equal(prior, CutReceipt(client));
        Assert.Equal(before.PhysicalRevision, ReadFrom(client).PhysicalRevision);
        Assert.Equal(beforePose, LatestPose());
        if (channel == CutProgress.Acknowledgement)
        {
            var accepted = await client.Execute(WorkshopCommandKind.ObserveMemory);
            Assert.True(accepted.Applicable);
            Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), accepted.Response.Result);
            Assert.Equal(genuine.Read.PhysicalRevision, accepted.Response.Read.PhysicalRevision);
            Assert.Equal(accepted.Response.Sequence, CutReceipt(client).Sequence);
            Assert.Contains(accepted.Response.Sequence, transport.CompletedAcknowledgements);
            AssertCut(ReadFrom(client), route[0], independent);
        }
        transport.DeliverRead(genuine);
        Assert.Equal(genuine.Read.PhysicalRevision, ReadFrom(client).PhysicalRevision);
        Assert.Equal(genuine.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
        AssertCut(ReadFrom(client), route[0], independent);

        await transport.AdvanceWithoutDelivery(2);
        var later = transport.LatestWorkerRead;
        Assert.Throws<ArgumentException>(() => transport.DeliverRead(later with { Read = ChangeCut(later.Read, route[0].Route, default) }));
        transport.DeliverRead(later);
        AssertCut(ReadFrom(client), route[0], independent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IntermediatePhysicalReadKeepsCutTimingBehindALaterAcknowledgement(bool cutBeforeIntermediate)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(TwoIndependentCutRoutes())).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        var first = transport.LatestWorkerRead;
        var (routed, separate) = CutRoutes(first.Read);
        var span = routed[0];
        async Task AdmitCut()
        {
            var cut = await client.Execute(WorkshopCommandKind.CutRope, cut: span.Id);
            Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cut.Response.Result);
            Assert.Contains(cut.Response.Sequence, transport.CompletedAcknowledgements);
        }
        if (cutBeforeIntermediate) await AdmitCut();
        await transport.AdvanceWithoutDelivery();
        var intermediate = transport.LatestWorkerRead;
        Assert.Equal(cutBeforeIntermediate ? RopeIntegrity.Cut : RopeIntegrity.Intact, CutRoutes(intermediate.Read).Routed[0].Integrity);
        if (!cutBeforeIntermediate) await AdmitCut();
        await transport.AdvanceWithoutDelivery();
        var latest = transport.LatestWorkerRead;
        var phase = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), phase.Response.Result);
        Assert.True(phase.Applicable);
        Assert.Equal(latest.Read.PhysicalRevision, phase.Response.Read.PhysicalRevision);
        Assert.True(latest.Read.PhysicalRevision.Value > intermediate.Read.PhysicalRevision.Value);
        AssertCut(phase.Response.Read, span, separate);
        var receipt = CutReceipt(client);
        var delivered = transport.DeliveredPhysicalReads;

        var alternatives = new[]
        {
            ChangeCut(intermediate.Read, separate.Route, separate.Id),
            ChangeCut(intermediate.Read, span.Route, cutBeforeIntermediate ? default : span.Id)
        };
        foreach (var altered in alternatives)
        {
            var error = Assert.Throws<ArgumentException>(() => transport.DeliverRead(intermediate with { Read = altered }));
            Assert.Equal("Rope integrity changed without an admitted cut.", error.Message);
            Assert.Equal(delivered, transport.DeliveredPhysicalReads);
            Assert.Equal(first.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
            Assert.Equal(receipt, CutReceipt(client));
            Assert.Equal(latest.Read.Revision, ReadFrom(client).Revision);
            AssertCut(ReadFrom(client), span, separate);
        }

        transport.DeliverRead(intermediate);
        Assert.Equal(delivered + 1, transport.DeliveredPhysicalReads);
        Assert.Equal(intermediate.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
        Assert.Equal(latest.Read.PhysicalRevision, ReadFrom(client).PhysicalRevision);
        transport.DeliverRead(latest);
        Assert.Equal(delivered + 2, transport.DeliveredPhysicalReads);
        Assert.Equal(latest.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
        AssertCut(ReadFrom(client), span, separate);
        await transport.Advance(1);
        AssertCut(ReadFrom(client), span, separate);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IntermediatePhysicalCaptureMustFitBetweenBothWitnessedTicks(bool useExactUpperCapture)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(Hanging())).Applicable);
        var run = await client.Execute(WorkshopCommandKind.Run);
        Assert.True(run.Applicable);
        var schedule = transport.Schedule;
        var due = schedule.MasterNativeOrigin.Value + schedule.World.AnchorMaster.Value +
            RuntimeTestServices.Core.Scheduling.Deadline(schedule.Settings.SimulationRate, new(2)).Value;
        // A delayed first capture can legitimately be later than the second tick's independent deadline.
        for (var frame = 0; frame < 8 && transport.NativeNow().Value <= due + 1; frame++) transport.Frame();
        Assert.True(transport.NativeNow().Value > due + 1);
        var clockSync = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), clockSync.Response.Result);
        Assert.Equal(run.Response.Read.Tick, clockSync.Response.Read.Tick);

        await transport.Advance(1);
        var first = transport.LatestWorkerRead;
        await transport.AdvanceWithoutDelivery();
        var intermediate = transport.LatestWorkerRead;
        await transport.AdvanceWithoutDelivery();
        var latest = transport.LatestWorkerRead;
        var ahead = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), ahead.Response.Result);
        Assert.True(ahead.Applicable);
        Assert.Equal(latest.Read.Tick, ahead.Response.Read.Tick);
        Assert.Equal(latest.Read.Capture, ahead.Response.Read.Capture);
        Assert.Equal(schedule.World.AnchorTick.Value + 2, intermediate.Read.Tick.Value);
        Assert.True(first.Read.Tick.Value < intermediate.Read.Tick.Value && intermediate.Read.Tick.Value < latest.Read.Tick.Value);
        transport.Frame();

        var capture = intermediate.Read.Capture!.Value;
        var priorCapture = first.Read.Capture!.Value;
        var upperCapture = ahead.Response.Read.Capture!.Value;
        var priorTime = priorCapture.Time.Value;
        var laterTime = upperCapture.Time.Value;
        var received = transport.NativeNow().Value;
        var tooEarly = due + (priorTime - due) / 2;
        var tooLate = laterTime + (received - laterTime) / 2;
        Assert.True(due < tooEarly && tooEarly < priorTime);
        Assert.True(laterTime < tooLate && tooLate < received);
        var receipt = CutReceipt(client);
        var delivered = transport.DeliveredPhysicalReads;
        foreach (var time in new[] { tooEarly, tooLate })
        {
            var forged = intermediate with { Read = intermediate.Read with { Capture = capture with { Time = new(time) } } };
            Assert.Throws<ArgumentException>(() => transport.DeliverRead(forged));
            Assert.Equal(receipt, CutReceipt(client));
            Assert.Equal(latest.Read.Revision, ReadFrom(client).Revision);
            Assert.Equal(latest.Read.Tick, ReadFrom(client).Tick);
            Assert.Equal(latest.Read.Capture, ReadFrom(client).Capture);
            Assert.Equal(delivered, transport.DeliveredPhysicalReads);
            Assert.Equal(first.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
        }

        // The equality case selects the real newer witness's external timestamp for the intermediate packet.
        var selected = useExactUpperCapture ? capture with { Time = upperCapture.Time } : capture;
        Assert.Equal(priorCapture.Domain, selected.Domain);
        Assert.Equal(priorCapture.Generation, selected.Generation);
        Assert.Equal(upperCapture.Domain, selected.Domain);
        Assert.Equal(upperCapture.Generation, selected.Generation);
        Assert.True(due < selected.Time.Value && priorTime < selected.Time.Value);
        Assert.True(selected.Time.Value < received);
        if (useExactUpperCapture) Assert.Equal(upperCapture.Time, selected.Time);

        transport.DeliverRead(intermediate with { Read = intermediate.Read with { Capture = selected } });
        Assert.Equal(delivered + 1, transport.DeliveredPhysicalReads);
        Assert.Equal(intermediate.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
        Assert.Equal(receipt, CutReceipt(client));
        Assert.Equal(latest.Read.Revision, ReadFrom(client).Revision);
        Assert.Equal(latest.Read.Tick, ReadFrom(client).Tick);
        Assert.Equal(latest.Read.Capture, ReadFrom(client).Capture);
        transport.DeliverRead(latest);
        Assert.Equal(delivered + 2, transport.DeliveredPhysicalReads);
        Assert.Equal(latest.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
    }

    [Fact]
    public async Task IntermediatePhysicalWitnessRetiresOnlyItsFirstStaggeredCut()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(TwoIndependentCutRoutes())).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        var (routed, separate) = CutRoutes(ReadFrom(client));
        var firstSpan = routed[0];
        async Task AdmitCut(RopeSpanRead span)
        {
            var cut = await client.Execute(WorkshopCommandKind.CutRope, cut: span.Id);
            Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cut.Response.Result);
            Assert.Equal(cut.Response.Sequence, CutReceipt(client).Sequence);
            Assert.Contains(cut.Response.Sequence, transport.CompletedAcknowledgements);
        }
        await AdmitCut(firstSpan);
        await transport.AdvanceWithoutDelivery();
        var first = transport.LatestWorkerRead;
        AssertCut(first.Read, firstSpan, separate);
        await AdmitCut(separate);
        await transport.AdvanceWithoutDelivery();
        var second = transport.LatestWorkerRead;
        Assert.Equal(separate.Id, CutRoutes(second.Read).Separate.CutSpan);
        await transport.AdvanceWithoutDelivery();
        var latest = transport.LatestWorkerRead;
        var ahead = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.WrongPhase), ahead.Response.Result);
        Assert.True(ahead.Applicable);
        Assert.Equal(latest.Read.PhysicalRevision, ahead.Response.Read.PhysicalRevision);
        Assert.True(latest.Read.Tick.Value > second.Read.Tick.Value);
        var earlierReceipts = transport.DeliveredPhysicalReads;
        var receipt = CutReceipt(client);

        transport.DeliverRead(first);
        Assert.Equal(earlierReceipts + 1, transport.DeliveredPhysicalReads);
        Assert.Equal(first.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
        var missingSecond = second with { Read = ChangeCut(second.Read, separate.Route, default) };
        var error = Assert.Throws<ArgumentException>(() => transport.DeliverRead(missingSecond));
        Assert.Equal("Rope integrity changed without an admitted cut.", error.Message);
        Assert.Equal(earlierReceipts + 1, transport.DeliveredPhysicalReads);
        Assert.Equal(first.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
        Assert.Equal(receipt, CutReceipt(client));
        Assert.Equal(latest.Read.Revision, ReadFrom(client).Revision);

        transport.DeliverRead(second);
        Assert.Equal(earlierReceipts + 2, transport.DeliveredPhysicalReads);
        Assert.Equal(second.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
        transport.DeliverRead(latest);
        Assert.Equal(earlierReceipts + 3, transport.DeliveredPhysicalReads);
        Assert.Equal(latest.Publication.Value, BinaryPrimitives.ReadUInt64LittleEndian(transport.LastPhysicalReceipt!.AsSpan(16)));
        Assert.Equal(separate.Id, CutRoutes(ReadFrom(client)).Separate.CutSpan);
    }

    [Fact]
    public async Task WorkerFaultsAnUncommandedCandidateCutWithoutAdvancingTheWorld()
    {
        await using var worker = await WorkshopIntegrationHarness.Running(Hanging());
        var before = worker.Committed;
        var intact = Assert.Single(before.Presentation.Ropes.ToArray());
        Assert.Equal(RopeIntegrity.Intact, intact.Integrity);
        worker.ChangeNextCandidate = bytes =>
        {
            var layout = PhysicsGpuAbi.Layout(bytes);
            Assert.Equal(1, layout.TensileSpans);
            var row = bytes.AsSpan(layout.TensileSpanOffset(0), PhysicsGpuAbi.TensileSpanBytes);
            BinaryPrimitives.WriteUInt32LittleEndian(row[PhysicsGpuAbi.TensileIntegrityOffset..], (uint)RopeIntegrity.Cut);
            BinaryPrimitives.WriteUInt64LittleEndian(row[PhysicsGpuAbi.TensileCutSpanOffset..], intact.Id.Value);
            BinaryPrimitives.WriteUInt32LittleEndian(row[PhysicsGpuAbi.TensileImpulseOffset..], 0);
            Assert.Equal(intact.Id, PhysicsGpuAbi.ReadTensileSpan(bytes, 0).Id);
        };

        var result = await worker.AdvanceOne();
        Assert.Equal(new(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), result);
        Assert.Equal(WorkshopSimulationPhase.Faulted, worker.Simulation.Phase);
        Assert.Equal(result, worker.Latest.Result);
        Assert.Equal(before.PhysicalRevision, worker.Committed.PhysicalRevision);
        Assert.Equal(before.Revision, worker.Committed.Revision);
        var retained = Assert.Single(worker.Committed.Presentation.Ropes.ToArray());
        Assert.Equal(intact.Id, retained.Id);
        Assert.Equal(RopeIntegrity.Intact, retained.Integrity);
        Assert.Equal(default, retained.CutSpan);
        Assert.Contains(worker.Simulation.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>(),
            fault => fault.Site == FaultSite.Advance && fault.Detail.Contains("Rope integrity changed without an admitted cut.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ResetBeforePhysicalProgressAllowsTheSameRouteToCutAgain()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(Hanging())).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        var initial = transport.Committed;
        var span = Assert.Single(initial.Presentation.Ropes.ToArray());
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.CutRope, cut: span.Id)).Response.Result.Outcome);
        Assert.Equal(initial.PhysicalRevision, transport.Committed.PhysicalRevision);
        Assert.Equal(RopeIntegrity.Intact, Assert.Single(transport.Committed.Presentation.Ropes.ToArray()).Integrity);
        Assert.True((await client.Execute(WorkshopCommandKind.Reset)).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        Assert.True(transport.Committed.Epoch.Value > initial.Epoch.Value);
        Assert.Equal(span.Route, Assert.Single(transport.Committed.Presentation.Ropes.ToArray()).Route);
        var cut = await client.Execute(WorkshopCommandKind.CutRope, cut: span.Id);
        Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), cut.Response.Result);
        Assert.Contains(cut.Response.Sequence, transport.CompletedAcknowledgements);
    }

    [Fact]
    public async Task APreviouslyAdmittedCutKeepsItsHeldReceiptAfterPhysicalProgress()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(Hanging())).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        var span = Assert.Single(transport.Committed.Presentation.Ropes.ToArray());
        var prior = CutReceipt(client);
        var arrival = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeout = TimeSpan.FromSeconds(5);
        var cancellation = TestContext.Current.CancellationToken;
        transport.HoldNextAcknowledgement = true;
        transport.NextAcknowledgementArrival = arrival;
        var command = client.Execute(WorkshopCommandKind.CutRope, cut: span.Id);
        var sequence = client.Pending!.Value.Sequence;
        Assert.Same(arrival.Task, await Task.WhenAny(arrival.Task, command).WaitAsync(timeout, cancellation));
        PhysicalCommitRevision advanced;
        try
        {
            Assert.False(command.IsCompleted);
            await transport.Advance(1);
            advanced = ReadFrom(client).PhysicalRevision;
            var cut = Assert.Single(ReadFrom(client).Presentation.Ropes.ToArray());
            Assert.Equal(RopeIntegrity.Cut, cut.Integrity);
            Assert.Equal(span.Id, cut.CutSpan);
            Assert.Equal(prior, CutReceipt(client));
        }
        finally { transport.ReleaseAcknowledgement(); }
        var taken = await command.WaitAsync(timeout, cancellation);
        Assert.False(taken.Applicable);
        Assert.Equal(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), taken.Response.Result);
        Assert.Equal(sequence, taken.Response.Sequence);
        Assert.Equal(sequence, CutReceipt(client).Sequence);
        Assert.Contains(sequence, transport.CompletedAcknowledgements);
        Assert.Equal(advanced, ReadFrom(client).PhysicalRevision);
    }

    [Fact]
    public async Task AnOlderAppliedCutCannotAcquireAnIntactRouteAtArrival()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(Hanging())).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        var earlier = transport.LatestWorkerRead;
        await transport.Advance(1);
        var incumbent = ReadFrom(client);
        var span = Assert.Single(incumbent.Presentation.Ropes.ToArray());
        Assert.Equal(RopeIntegrity.Intact, span.Integrity);
        var receipt = CutReceipt(client);
        transport.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, actual.Result.Outcome);
            Assert.Equal(incumbent.PhysicalRevision, actual.Read.PhysicalRevision);
            return WorkshopWireFlatBuffers.EncodeResponse(actual with { Read = earlier.Read, SourcePulse = earlier.SourcePulse });
        };
        var error = await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.CutRope, cut: span.Id));
        Assert.Equal("Applied rope cut cannot name an older physical commit.", error.Message);
        Assert.Equal(receipt, CutReceipt(client));
        Assert.Equal(incumbent.PhysicalRevision, ReadFrom(client).PhysicalRevision);
        Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
    }

    private static WorkshopRead ReadFrom(BrowserWorkshopClient client) =>
        client.Observation.Query(client.Observation.Session, WorkshopObservationQuery.Committed).Value.Read;

    private static WorkshopRead ChangeCut(WorkshopRead read, RopeRouteId route, RopeSpanId span)
    {
        var prior = read.Presentation;
        var ropes = prior.Ropes.ToArray();
        for (var i = 0; i < ropes.Length; i++)
            if (ropes[i].Route == route)
                ropes[i] = ropes[i] with { CutSpan = span, Integrity = span == default ? RopeIntegrity.Intact : RopeIntegrity.Cut,
                    State = span == default ? RopeState.Slack : RopeState.Open };
        return read with { Presentation = new(prior.Actuators, prior.Loads, prior.Logic, ropes, prior.Guides,
            prior.Surfaces, prior.Transmissions, prior.Retentions) };
    }

    private static void AssertCut(WorkshopRead read, RopeSpanRead span, RopeSpanRead independent)
    {
        var (route, other) = CutRoutes(read);
        Assert.All(route, row =>
        {
            Assert.Equal(span.Route, row.Route);
            Assert.Equal(RopeIntegrity.Cut, row.Integrity);
            Assert.Equal(span.Id, row.CutSpan);
        });
        Assert.Equal(independent.Route, other.Route);
        Assert.Equal(RopeIntegrity.Intact, other.Integrity);
    }

    [Fact]
    public async Task AnEarlierIntactReplyCannotOverrideTheOrderedCutRoute()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(Hanging())).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        await transport.Advance(1);
        var intact = transport.LatestWorkerRead;
        var id = Assert.Single(intact.Read.Presentation.Ropes.ToArray()).Id;
        Assert.Equal(RopeIntegrity.Intact, Assert.Single(intact.Read.Presentation.Ropes.ToArray()).Integrity);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.CutRope, cut: id)).Response.Result.Outcome);
        await transport.Advance(1);
        Assert.Equal(RopeIntegrity.Cut, Assert.Single(transport.LatestWorkerRead.Read.Presentation.Ropes.ToArray()).Integrity);

        transport.TransformNextAcknowledgement = actual =>
            WorkshopWireFlatBuffers.EncodeResponse(actual with { Read = intact.Read, SourcePulse = intact.SourcePulse });
        var older = await client.Execute(WorkshopCommandKind.ObserveMemory);
        Assert.False(older.Applicable);
        Assert.Equal(intact.Read.Tick, older.Response.Read.Tick);
        Assert.Contains(older.Response.Sequence, transport.CompletedAcknowledgements);

        transport.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.RopeAlreadyCut), actual.Result);
            return WorkshopWireFlatBuffers.EncodeResponse(actual with
            {
                Read = intact.Read, SourcePulse = intact.SourcePulse,
                Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None)
            });
        };
        var refused = await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.CutRope, cut: id));
        Assert.Equal("Applied rope cut requires an intact declared route.", refused.Message);
        Assert.Equal(older.Response.Sequence, CutReceipt(client).Sequence);
        Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BrowserRefusesAnAppliedCutOnTheAlreadyCommittedRoute(bool anotherSpan)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        Assert.True((await transport.Construct(TwoIndependentCutRoutes())).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Run)).Applicable);
        Assert.True((await client.Execute(WorkshopCommandKind.Pause)).Applicable);
        var (routed, separate) = CutRoutes(transport.Committed);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await client.Execute(WorkshopCommandKind.CutRope, cut: routed[0].Id)).Response.Result.Outcome);
        Assert.True((await client.Execute(WorkshopCommandKind.Step)).Applicable);
        var cut = anotherSpan ? routed[1].Id : routed[0].Id;
        var genuine = await client.Execute(WorkshopCommandKind.CutRope, cut: cut);
        Assert.Equal(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.RopeAlreadyCut), genuine.Response.Result);
        Assert.Contains(genuine.Response.Sequence, transport.CompletedAcknowledgements);
        transport.TransformNextAcknowledgement = actual =>
        {
            Assert.Equal(genuine.Response.Result, actual.Result);
            return WorkshopWireFlatBuffers.EncodeResponse(actual with { Result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None) });
        };
        var error = await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.CutRope, cut: cut));
        Assert.Equal("Applied rope cut requires an intact declared route.", error.Message);
        Assert.DoesNotContain(transport.ProducedAcknowledgements[^1], transport.CompletedAcknowledgements);
        var accepted = await client.Execute(WorkshopCommandKind.CutRope, cut: separate.Id);
        Assert.Equal(WorkshopCommandOutcome.Applied, accepted.Response.Result.Outcome);
        Assert.Contains(accepted.Response.Sequence, transport.CompletedAcknowledgements);
        Assert.Contains(transport.Committed.Presentation.Ropes.ToArray(),
            row => row.Id == separate.Id && row.Integrity == RopeIntegrity.Intact);
    }

    [Fact]
    public async Task CutWaitsForCommittedStepAndSurvivesDiscardThenResetRestoresTheRope()
    {
        var construction = Hanging();
        await using var harness = await WorkshopIntegrationHarness.Running(construction);
        await harness.Advance(60);
        await harness.Require(WorkshopCommandKind.Pause);
        var before = harness.Committed;
        var span = Assert.Single(before.Presentation.Ropes.ToArray()).Id;
        await harness.Require(WorkshopCommandKind.CutRope, cut: span);
        Assert.Equal(before.Tick, harness.Committed.Tick);
        Assert.Equal(RopeIntegrity.Intact, Assert.Single(harness.Committed.Presentation.Ropes.ToArray()).Integrity);
        var duplicate = await harness.Execute(WorkshopCommandKind.CutRope, cut: span);
        Assert.Equal(WorkshopRejection.RopeAlreadyCut, duplicate.Result.Reason);
        var unknown = await harness.Execute(WorkshopCommandKind.CutRope, cut: new(999));
        Assert.Equal(WorkshopRejection.UnknownRopeSpan, unknown.Result.Reason);
        harness.FailNextStep = true;
        Assert.Equal(WorkshopCommandOutcome.Rejected, (await harness.Execute(WorkshopCommandKind.Step)).Result.Outcome);
        Assert.Equal(before.Tick, harness.Committed.Tick);
        Assert.Equal(RopeIntegrity.Intact, Assert.Single(harness.Committed.Presentation.Ropes.ToArray()).Integrity);
        harness.FailNextStep = false;
        await harness.Require(WorkshopCommandKind.Step);
        var cut = Assert.Single(harness.Committed.Presentation.Ropes.ToArray());
        Assert.Equal(RopeIntegrity.Cut, cut.Integrity); Assert.Equal(RopeState.Open, cut.State); Assert.Equal(span, cut.CutSpan);
        var committedCut = harness.Committed;
        var cutAgain = await harness.Execute(WorkshopCommandKind.CutRope, cut: span);
        Assert.Equal(WorkshopCommandOutcome.Rejected, cutAgain.Result.Outcome);
        Assert.Equal(WorkshopRejection.RopeAlreadyCut, cutAgain.Result.Reason);
        Assert.Equal(committedCut, harness.Committed);
        await harness.Require(WorkshopCommandKind.Resume);
        await harness.Advance(90);
        Assert.True(Height(harness.Committed) < 1f);
        await harness.Require(WorkshopCommandKind.Reset);
        Assert.Equal(construction.Connections, harness.Construction.Connections);
        Assert.Equal(RopeIntegrity.Intact, Assert.Single(harness.Committed.Presentation.Ropes.ToArray()).Integrity);
        var authored = (WorkshopGenericInstance)construction.Instances.Single(p => p.Id == new GpuBodyId(2));
        Assert.True(harness.Committed.Bodies.TryGet(authored.Id, out var restored));
        Assert.Equal(authored.Cell, restored.Body.Cell); Assert.Equal(authored.Local, restored.Body.Local);
        Assert.Equal(authored.Rotation, restored.Rotation);
        await harness.Run(); await harness.Advance(120);
        Assert.InRange(Height(harness.Committed), 2.32f, 2.53f);
    }

    [Fact]
    public async Task ThreeDimensionalReleaseSwingsWithoutLosingItsTether()
    {
        var construction = Hanging();
        var moved = WeightTests.Placed(2, 1.5, 4, 1.5, 4f);
        var anchor = new System.Numerics.Vector3(0, 6, 0);
        var tie = new System.Numerics.Vector3(1.5f, 4f + .57710344f, 1.5f);
        var length = System.Numerics.Vector3.Distance(anchor, tie);
        construction = construction with { Instances = construction.Instances.With(moved),
            Connections = new(construction.Connections[0] with { RopeLength = length }) };
        await using var harness = await WorkshopIntegrationHarness.Running(construction);
        var swungThrough = false;
        foreach (var read in await harness.Advance(480))
        {
            var rope = Assert.Single(read.Presentation.Ropes.ToArray());
            // Ten centimetres is small relative to the 2.55m free span and the load's clearance.
            Assert.InRange(rope.CurrentLength, 0f, length + .1f);
            if (rope.AttachmentB.Z < -.5f) swungThrough = true;
            Assert.True(rope.AttachmentB.Y < 4.7f, "The freely swinging load gained a visibly higher turning point.");
        }
        Assert.True(swungThrough, "The 3D load must swing through its release plane.");
    }

    [Fact]
    public void SlackArtworkMatchesLengthAndRemainsFiniteForVerticalAndCoincidentEndpoints()
    {
        foreach (var end in new[] { System.Numerics.Vector3.Zero, System.Numerics.Vector3.UnitY, System.Numerics.Vector3.UnitX })
        {
            var points = RopeGeometry.Evaluate(System.Numerics.Vector3.Zero, end, 3f, RopeState.Slack);
            Assert.Equal(System.Numerics.Vector3.Zero, points[0]); Assert.Equal(end, points[^1]);
            var length = 0f;
            for (var i = 1; i < points.Length; i++) length += System.Numerics.Vector3.Distance(points[i - 1], points[i]);
            Assert.InRange(length, 2.998f, 3.002f); // 2mm visual allowance, below the 25mm strand radius.
        }
    }

    [Fact]
    public void OpenGuideTopologyIsIncompleteAndCyclesOrBranchesRefuse()
    {
        WorkshopConnection Edge(ulong a, ulong b) => new(new(a), new PortId("Tie"), new(b), new PortId("Tie"), WorkshopConnectionDomain.Rope, 1f);
        RopeTopology.Attachment Hold(RopeTopology.Endpoint endpoint) =>
            new(endpoint.Body.Value == 1 ? RopeAttachmentRole.Load : RopeAttachmentRole.Guide, default);
        void Refused(WorkshopEditRejection cause, params WorkshopConnection[] spans) => EditRefusal.Is(cause, () => RopeTopology.Compile(spans, Hold));
        var route = Assert.Single(RopeTopology.Compile([Edge(2, 1), Edge(3, 2)], Hold));
        Assert.False(route.Complete); Assert.Equal(new GpuBodyId(1), route.Attachments[0].Body);
        var completeRoute = Assert.Single(RopeTopology.Compile([Edge(1, 2), Edge(2, 3)],
            endpoint => new(endpoint.Body.Value == 2 ? RopeAttachmentRole.Guide : RopeAttachmentRole.Load, default)));
        Assert.True(completeRoute.Complete);
        Assert.Equal(3, completeRoute.Attachments.Length);
        Assert.Equal(2, completeRoute.Spans.Length);
        Refused(WorkshopEditRejection.RopeClosesRing, Edge(2, 3), Edge(3, 4), Edge(4, 2));
        Refused(WorkshopEditRejection.RopeEndTaken, Edge(1, 2), Edge(1, 3));
        Refused(WorkshopEditRejection.RopeEndTaken, Edge(1, 2), Edge(2, 1));
    }

    [Theory]
    [InlineData(.25f)]
    [InlineData(4f)]
    [InlineData(8f)]
    public void TieTracksTheActualMassScaledEye(float mass)
    {
        var instance = WeightTests.Placed(2, 0, 3, 0, mass);
        var tie = DeclaredPorts.Current.LocalPosition(instance, new PortId("Tie"));
        var expected = .5771f * (.136734f * mass + .453070f);
        Assert.InRange(MathF.Abs(tie.Y - expected), 0f, 1e-6f); // bounded linear evaluation roundoff, metres
        Assert.Equal(0f, tie.X); Assert.Equal(0f, tie.Z);
    }


    [Fact]
    public async Task DemandBeyondInitialReservesPreservesIndependentRopesAndSaveLoad()
    {
        var parts = new List<IWorkshopInstance>();
        var links = new List<WorkshopConnection>();
        for (var i = 0; i < 24; i++)
        {
            var x = (i % 6 - 3) * 3f; var z = (i / 6 - 2) * 3f;
            var a = new GpuBodyId((ulong)i * 2 + 1); var b = new GpuBodyId(a.Value + 1);
            parts.Add(WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), a, x, 6f, z - .18f, 0, 0, 0, 1));
            parts.Add(WeightTests.Placed(b.Value, x, 3f - .57710344f, z, 4));
            links.Add(new(a, new PortId("Tie"), b, new PortId("Tie"), WorkshopConnectionDomain.Rope, 3f));
        }
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(parts.ToArray()), Connections: new(links.ToArray()));
        await using var world = await WorkshopIntegrationHarness.Running(construction);
        await world.Advance(30);
        Assert.Equal(24, world.Committed.Presentation.Ropes.Length);
        var selected = world.Committed.Presentation.Ropes[12].Id;
        await world.Require(WorkshopCommandKind.CutRope, cut: selected);
        await world.Advance(90);
        foreach (var rope in world.Committed.Presentation.Ropes.ToArray())
        {
            Assert.Equal(rope.Id == selected ? RopeIntegrity.Cut : RopeIntegrity.Intact, rope.Integrity);
            if (rope.Id != selected) Assert.InRange(rope.AttachmentB.Y, 2.9f, 3.1f);
            else Assert.True(rope.AttachmentB.Y < 1.5f);
        }
        await world.Reset();
        var saved = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,
            WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(49))));
        Assert.Equal(construction.Connections, saved.Construction.Connections);
        await using var loaded = await WorkshopIntegrationHarness.Running(saved.Construction);
        await loaded.Advance(60);
        Assert.All(loaded.Committed.Presentation.Ropes.ToArray(), rope =>
        {
            Assert.Equal(RopeIntegrity.Intact, rope.Integrity); Assert.InRange(rope.AttachmentB.Y, 2.9f, 3.1f);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MeasurementUsesBothNamedSocketsRegardlessOfDeclarationOrder(bool reverse)
    {
        var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(1), 0, 6, 0, 0, 0, 0, 1);
        var load = WeightTests.Placed(2, 0, 2, 0, 4);
        var instances = new WorkshopInstances(anchor, load);
        var first = new PortId("first");
        var second = new PortId("second");
        var nonRope = TestBundle.Entry(new("clock")).Ports.First(port => port.Domain == SimulationDomain.Signal);
        var entries = TestBundle.Entries.Select(entry =>
        {
            if (entry.Metadata.Id is not ("rope_anchor" or "weight")) return entry;
            var socket = entry.Ports.Single(port => port.Domain == SimulationDomain.Rope);
            PortDescriptor[] sockets =
            [
                socket with { Id = first, LocalPosition = Vector3.Zero, PositionBinding = null },
                socket with { Id = second, LocalPosition = Vector3.UnitY, PositionBinding = null },
                nonRope
            ];
            return entry with { Ports = reverse ? sockets.Reverse().ToArray() : sockets };
        }).ToArray();
        using var declared = DeclaredPorts.Scoped(ElementPortCatalogue.FromBundle(entries));
        WorkshopConnection Measure(PortId output, PortId input) =>
            WorkshopConnections.MeasureRope(instances, anchor.Id, load.Id, output, input);
        var longer = Measure(second, first);
        var shorter = Measure(first, second);
        Assert.Equal((second, first), (longer.Output, longer.Input));
        Assert.Equal((first, second), (shorter.Output, shorter.Input));
        // Exact one-dimensional integer-metre geometry: changing either selected socket changes the measured length.
        Assert.Equal(5f, longer.RopeLength);
        Assert.Equal(3f, shorter.RopeLength);
        // Measuring says nothing of whether the rope fits; the one admission does.
        void Refused(WorkshopEditRejection cause, WorkshopConnection rope) =>
            EditRefusal.Is(cause, () => new WorkshopConnections(rope).Validate(RuntimeTestServices.Core.Supply, instances));
        new WorkshopConnections(shorter).Validate(RuntimeTestServices.Core.Supply, instances);
        // No socket, an undeclared one, and one that this part's package binds to nothing.
        foreach (var invalid in new[] { default(PortId), new PortId("absent"), nonRope.Id })
        {
            Refused(WorkshopEditRejection.MalformedConnection, shorter with { Output = invalid });
            Refused(WorkshopEditRejection.MalformedConnection, shorter with { Input = invalid });
        }
        Refused(WorkshopEditRejection.MalformedConnection, shorter with { Source = new(99) });
        Refused(WorkshopEditRejection.MalformedConnection, shorter with { Target = new(99) });
    }

    [Fact]
    public void MeasurementPersistsAcrossMovesAndMassEditsButReconnectMeasuresAgain()
    {
        var original = Hanging(false);
        var measured = WorkshopConnections.MeasureRope(original.Instances, new(1), new(2), new PortId("Tie"), new PortId("Tie"));
        Assert.InRange(measured.RopeLength!.Value, 2.99999f, 3.00001f);
        var withRope = original with { Connections = new(measured) };
        var moved = WeightTests.Placed(2, 0, 4, 0, 8);
        var changed = withRope with { Instances = withRope.Instances.With(moved) };
        changed.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        Assert.Equal(measured.RopeLength, changed.Connections[0].RopeLength);
        var reconnected = WorkshopConnections.MeasureRope(changed.Instances, new(1), new(2), new PortId("Tie"), new PortId("Tie"));
        Assert.True(reconnected.RopeLength < measured.RopeLength - 1f);
        var saved = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(changed, new(3))));
        Assert.Equal(changed, saved.Construction);
        var reversed = WorkshopConnections.MeasureRope(original.Instances, new(2), new(1), new PortId("Tie"), new PortId("Tie"));
        Assert.Equal(measured.RopeLength, reversed.RopeLength);
    }

    [Fact]
    public async Task UnequalDynamicLoadsReactToASeparatingFallAndReversingTheEdgePreservesIt()
    {
        var a = WeightTests.Placed(1, -1, 2.5f, 0, .25f);
        var b = WeightTests.Placed(2, 1, 2.5f, 0, 8f);
        var shelf = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("wall"), new(3), -1f, 2f, 0f, 0, 0, 0, 1,
            new([new(new("width"), 1f), new(new("height"), 1f), new(new("thickness"), 2f)]));
        var instances = new WorkshopInstances(a, b, shelf);
        var rope = WorkshopConnections.MeasureRope(instances, a.Id, b.Id, new PortId("Tie"), new PortId("Tie"));
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), instances, Connections: new(rope));
        await using var forward = await WorkshopIntegrationHarness.Running(construction);
        await using var reverse = await WorkshopIntegrationHarness.Running(construction with
        { Connections = new(rope with { Source = b.Id, Target = a.Id }) });
        await using var control = await WorkshopIntegrationHarness.Running(construction with { Connections = WorkshopConnections.Empty });
        await forward.Advance(120); await reverse.Advance(120); await control.Advance(120);
        Assert.True(forward.Committed.Bodies.TryGet(a.Id, out var pulled));
        Assert.True(control.Committed.Bodies.TryGet(a.Id, out var resting));
        Assert.True(reverse.Committed.Bodies.TryGet(a.Id, out var reversed));
        float X(PhysicsBodyRead body) => (body.Body.Cell.X + body.Body.Local.X) / 16f;
        Assert.True(X(pulled) > X(resting) + .2f, "The falling heavy load must pull the light load off its shelf.");
        Assert.InRange(MathF.Abs(X(pulled) - X(reversed)), 0f, .02f);
    }

    [Fact]
    public async Task SlackAndCutConnectionsKeepOrdinaryLoadContact()
    {
        var lower = WeightTests.Placed(1, 0, -.46f, 0, 4f);
        var upper = WeightTests.Placed(2, 0, 2, 0, 4f);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(lower, upper),
            Connections: new(new WorkshopConnection(lower.Id, new PortId("Tie"), upper.Id, new PortId("Tie"),
                WorkshopConnectionDomain.Rope, 10f)));
        foreach (var cut in new[] { false, true })
        {
            await using var world = await WorkshopIntegrationHarness.Running(construction);
            if (cut) await world.Require(WorkshopCommandKind.CutRope, cut: Assert.Single(world.Committed.Presentation.Ropes.ToArray()).Id);
            await world.Advance(240);
            Assert.True(world.Committed.Bodies.TryGet(lower.Id, out var bottom));
            Assert.True(world.Committed.Bodies.TryGet(upper.Id, out var top));
            var difference = ((top.Body.Cell.Y + top.Body.Local.Y) - (bottom.Body.Cell.Y + bottom.Body.Local.Y)) / 16f;
            Assert.True(difference > .45f, "Connected loads must contact rather than overlap.");
        }
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLengthRowHasMassWeightedReactionAndNeverCreatesKineticEnergy(bool reversed)
    {
        var (world, a, b) = TensileWorld(complete: true, outward: true, coincident: false, reversed: reversed);
        var end = world.Step(30, (_, state) =>
        {
            var first = state[a]; var second = state[b];
            Assert.True(first.Finite && second.Finite);
            Assert.InRange(first.Angular.Length() + second.Angular.Length(), 0f, .005f);
            // Initial momentum is -1 + 4 = 3kg m/s; 0.005 is below a visible 0.01m/s drift of either load.
            Assert.InRange(MathF.Abs(first.Velocity.X + 4f * second.Velocity.X - 3f), 0f, .005f);
            var energy = .5f * first.Velocity.LengthSquared() + 2f * second.Velocity.LengthSquared();
            Assert.True(energy <= 2.51f, "A central tension row must not materially add to the initial 2.5J kinetic energy.");
            Assert.InRange(Vector3.Distance(first.Position, second.Position), 0f, 3.05f);
        });
        Assert.True(end[a].Velocity.X > -.5f); Assert.True(end[b].Velocity.X < .9f);
        var (free, freeA, freeB) = TensileWorld(complete: false, outward: true);
        var control = free.Step(30);
        Assert.True(Vector3.Distance(control[freeA].Position, control[freeB].Position) > 3.4f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InwardMotionAndCoincidentSlackDoNotReceiveConstraintImpulse(bool coincident)
    {
        var (world, a, b) = TensileWorld(complete: true, outward: false, coincident: coincident);
        var (control, controlA, controlB) = TensileWorld(complete: false, outward: false, coincident: coincident);
        var actual = world.Step(30); var free = control.Step(30);
        foreach (var pair in new[] { (a, controlA), (b, controlB) })
        {
            Assert.True(actual[pair.Item1].Finite);
            Assert.InRange(Vector3.Distance(actual[pair.Item1].Position, free[pair.Item2].Position), 0f, .005f);
            Assert.InRange(Vector3.Distance(actual[pair.Item1].Velocity, free[pair.Item2].Velocity), 0f, .005f);
        }
        Assert.True(actual[a].Position.X > .2f && actual[b].Position.X < 2.8f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IncompleteRowsDiscardStaleTensionWhileCompleteRowsReact(bool complete)
    {
        var (world, a, b) = TensileWorld(complete, outward: true);
        // Public ABI boundary input: stale cached tension must not survive an open declaration's warm-start.
        BinaryPrimitives.WriteSingleLittleEndian(world.Admitted.AsSpan(
            world.Scene.World.TensileSpanOffset(0) + PhysicsGpuAbi.TensileImpulseOffset), .25f);
        var actual = world.Step(12);
        if (complete)
        {
            Assert.True(actual[a].Velocity.X > -.5f); Assert.True(actual[b].Velocity.X < .9f);
        }
        else
        {
            Assert.InRange(MathF.Abs(actual[a].Velocity.X + 1f), 0f, .005f);
            Assert.InRange(MathF.Abs(actual[b].Velocity.X - 1f), 0f, .005f);
            Assert.InRange(actual[a].Position.X, -.105f, -.095f);
            Assert.InRange(actual[b].Position.X, 3.095f, 3.105f);
        }
        Assert.True(actual[a].Finite && actual[b].Finite);
        Assert.InRange(actual[a].Angular.Length() + actual[b].Angular.Length(), 0f, .005f);
    }

    private static (LawWorld World, GpuBodyId A, GpuBodyId B) TensileWorld(bool complete, bool outward,
        bool coincident = false, bool reversed = false)
    {
        var declared = new LawScene(bench: false);
        var direction = outward ? -1f : 1f;
        var a = declared.Cylinder(new(0, 5, 0), .1f, .1f, 1f, new(0, 0, 0, 0), velocity: new(direction, 0, 0), gravity: 0f);
        var b = declared.Cylinder(new(3, 5, 0), .1f, .1f, 4f, new(0, 0, 0, 0), velocity: new(-direction, 0, 0), gravity: 0f);
        var compiled = declared.Admit().Scene;
        var localB = coincident ? new Vector3(-3, 0, 0) : Vector3.Zero;
        var row = reversed
            ? new TensileSpanDeclaration(new(1), new(1), 0, b, localB, a, Vector3.Zero, 3f, complete)
            : new TensileSpanDeclaration(new(1), new(1), 0, a, Vector3.Zero, b, localB, 3f, complete);
        var scene = new PhysicsSceneDeclaration(compiled.Document, compiled.NextIdentity, compiled.Bodies,
            compiled.Colliders, compiled.Materials, [], [], tensileSpans: [row]);
        return (new(scene, PhysicsGpuAbi.Admission(scene, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1))), SimulationCadence.Hz120), a, b);
    }


    [Fact]
    public async Task StaticFeasibleRoutesDisplayAndImmovableOverlengthRoutesRefuseAtomically()
    {
        var a = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(1), 0, 6, 0, 0, 0, 0, 1);
        var b = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(2), 0, 3, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(a, b),
            Connections: new(WorkshopConnections.MeasureRope(new(a, b), a.Id, b.Id, new PortId("Tie"), new PortId("Tie"))));
        await using var world = await WorkshopIntegrationHarness.Running(construction);
        await world.Advance(2);
        Assert.Equal(3f, Assert.Single(world.Committed.Presentation.Ropes.ToArray()).CurrentLength);
        var impossible = construction with { Connections = new(construction.Connections[0] with { RopeLength = 2f }) };
        Assert.Throws<ArgumentException>(() => WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, impossible, new(1, 2), new(1)));
        Assert.Equal(RopeIntegrity.Intact, Assert.Single(world.Committed.Presentation.Ropes.ToArray()).Integrity);
    }

    [Fact]
    public async Task MalformedCutCommandsAndCommittedGeometryRefuseWithoutChangingTheInstalledWorld()
    {
        await using var world = await WorkshopIntegrationHarness.Running(Hanging());
        var before = world.Committed;
        var cut = world.Command(WorkshopCommandKind.CutRope);
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(cut));
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(cut with { Cut = new(0) }));
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(cut with
        { Kind = WorkshopCommandKind.Pause, Cut = new(1) }));
        var rope = Assert.Single(before.Presentation.Ropes.ToArray());
        Assert.Throws<ArgumentException>(() => new PhysicsPresentationRead([], [], ropes: [rope with { CurrentLength = float.NaN }]));
        Assert.Throws<ArgumentException>(() => new PhysicsPresentationRead([], [], ropes: [rope with { State = (RopeState)99 }]));
        Assert.Throws<ArgumentException>(() => new PhysicsPresentationRead([], [], ropes: [rope, rope]));
        var foreign = before with { Presentation = new([], [], ropes: [rope with { Route = new(999) }]) };
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeResponse(world.Latest with { Read = foreign, Scene = world.Simulation.Scene }));
        Assert.Equal(before, world.Committed);
        await world.Advance(2);
        Assert.InRange(Height(world.Committed), 2.32f, 2.53f);
    }

    [Fact]
    public void SocketBindingRefusesUnknownParametersNonfiniteCoefficientsAndDefaultDisagreement()
    {
        var entry = TestBundle.Entries.Single(e => e.Metadata.Id == "weight");
        var port = Assert.Single(entry.Ports);
        var binding = port.PositionBinding!.Value;
        var invalid = new[]
        {
            port with { PositionBinding = binding with { Parameter = new("unknown") } },
            port with { PositionBinding = binding with { Multiplier = new(float.NaN, 0, 0) } },
            port with { LocalPosition = System.Numerics.Vector3.Zero },
            port with { Direction = PortDirection.Input },
            port with { AttachmentRole = RopeAttachmentRole.None }
        };
        foreach (var changed in invalid)
            Assert.NotEmpty(CuriousContraptions.Bundle.BundleValidator.Validate([new("weight", entry with { Ports = [changed] })]));
    }


    [Fact]
    public void TensileAdmissionRejectsMissingParticipantsAndUnsupportedMotion()
    {
        var compiled = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Hanging(), new(1, 2));
        var bodies = compiled.Bodies.ToArray();
        var span = Assert.Single(compiled.TensileSpans.ToArray());
        PhysicsSceneDeclaration Declare(RigidBodyDeclaration[] participants, TensileSpanDeclaration row) =>
            new(compiled.Document, compiled.NextIdentity, participants, compiled.Colliders, compiled.Materials, [], [], tensileSpans: [row]);
        var valid = Declare(bodies, span);
        Assert.Equal(span, Assert.Single(valid.TensileSpans.ToArray()));
        Assert.Throws<ArgumentException>(() => Declare(bodies, span with { BodyB = new(999) }));
        // Only Static and Dynamic motions are declared. A prescribed/kinematic tag is unsupported, never silently treated as either.
        var unsupported = bodies.Select(body => body.Id == span.BodyB ? body with { Motion = (RigidMotionKind)2 } : body).ToArray();
        Assert.Throws<ArgumentException>(() => Declare(unsupported, span));
        Assert.Equal(span, Assert.Single(valid.TensileSpans.ToArray()));
    }


    public enum CutWireDefect { Missing, Zero, UnexpectedPayload }

    [Theory]
    [InlineData(CutWireDefect.Missing)]
    [InlineData(CutWireDefect.Zero)]
    [InlineData(CutWireDefect.UnexpectedPayload)]
    public async Task MalformedCutPayloadsRefuseAtDecodeAndRouterWithoutChangingInstalledState(CutWireDefect defect)
    {
        await using var world = await WorkshopIntegrationHarness.Running(Hanging());
        var before = world.Committed;
        var span = Assert.Single(before.Presentation.Ropes.ToArray()).Id;
        var command = world.Command(WorkshopCommandKind.CutRope, cut: span);
        var valid = WorkshopWireFlatBuffers.EncodeCommand(command);
        Assert.Equal(command, WorkshopWireFlatBuffers.DecodeCommand(valid));
        var bytes = (byte[])valid.Clone();
        var root = WireRoot(bytes);
        switch (defect)
        {
            case CutWireDefect.Missing:
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(root.bb_pos - root.bb.GetInt(root.bb_pos) + WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("cut_span")), 0);
                break;
            case CutWireDefect.Zero:
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(WireSlot(root, WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("cut_span"))), 0);
                break;
            case CutWireDefect.UnexpectedPayload:
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(WireSlot(root, WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("kind"))), (uint)WorkshopCommandKind.Pause);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(defect));
        }
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.DecodeCommand(bytes));
        Assert.Throws<ArgumentException>(() => world.Router.Dispatch(bytes));
        Assert.Equal(before, world.Committed);
        Assert.Equal(WorkshopSimulationPhase.Running, world.Simulation.Phase);
        // The same command sequence is still usable: malformed input never entered the executor.
        Assert.Equal(WorkshopCommandOutcome.Applied, (await world.Dispatch(command)).Result.Outcome);
        await world.Advance(1);
        Assert.Equal(RopeIntegrity.Cut, Assert.Single(world.Committed.Presentation.Ropes.ToArray()).Integrity);
        var pause = world.Command(WorkshopCommandKind.Pause);
        Assert.Equal(pause, WorkshopWireFlatBuffers.DecodeCommand(WorkshopWireFlatBuffers.EncodeCommand(pause)));
        Assert.Equal(WorkshopCommandOutcome.Applied, (await world.Dispatch(pause)).Result.Outcome);
    }

    public enum RopeReadWireDefect { TranslatedAttachments, NonfiniteLength, UnknownState, ForeignRoute }

    [Theory]
    [InlineData(RopeReadWireDefect.TranslatedAttachments)]
    [InlineData(RopeReadWireDefect.NonfiniteLength)]
    [InlineData(RopeReadWireDefect.UnknownState)]
    [InlineData(RopeReadWireDefect.ForeignRoute)]
    public async Task MalformedRopeReadBytesRefuseBeforePublishingDetachedOrInvalidKnots(RopeReadWireDefect defect)
    {
        await using var world = await WorkshopIntegrationHarness.Running(Hanging());
        var before = world.Committed;
        var response = world.Latest with { Scene = world.Simulation.Scene };
        var valid = WorkshopWireFlatBuffers.EncodeResponse(response);
        Assert.Equal(before.Presentation.Ropes.ToArray(), WorkshopWireFlatBuffers.DecodeResponse(valid).Read.Presentation.Ropes.ToArray());
        var bytes = (byte[])valid.Clone();
        var root = WireRoot(bytes);
        var vector = root.__vector(root.__offset(WireSchemaLayout.VtableOffset<Wire.WorkshopResponse>("ropes")));
        var rope = new Table(root.__indirect(vector), root.bb);
        switch (defect)
        {
            case RopeReadWireDefect.TranslatedAttachments:
                // Both x coordinates are zero: translation preserves length/state and all record-local validation.
                foreach (var attachment in new[] { "attachment_a", "attachment_b" })
                {
                    var slot = WireSlot(rope, WireSchemaLayout.VtableOffset<Wire.RopeSpanReadRecord>(attachment));
                    var point = new Wire.Vec3f().__assign(slot, root.bb);
                    CompiledSceneBoundaryTests.ReplaceStruct(bytes.AsSpan(slot),
                        builder => Wire.Vec3f.CreateVec3f(builder, X: .5f, Y: point.Y, Z: point.Z));
                }
                var original = Assert.Single(before.Presentation.Ropes.ToArray());
                (original with { AttachmentA = original.AttachmentA + Vector3.UnitX * .5f,
                    AttachmentB = original.AttachmentB + Vector3.UnitX * .5f }).Validate();
                break;
            case RopeReadWireDefect.NonfiniteLength:
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(WireSlot(rope, WireSchemaLayout.VtableOffset<Wire.RopeSpanReadRecord>("current_length"))), float.NaN); break;
            case RopeReadWireDefect.UnknownState:
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(WireSlot(rope, WireSchemaLayout.VtableOffset<Wire.RopeSpanReadRecord>("state"))), 99); break;
            case RopeReadWireDefect.ForeignRoute:
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(WireSlot(rope, WireSchemaLayout.VtableOffset<Wire.RopeSpanReadRecord>("route"))), 999); break;
            default: throw new ArgumentOutOfRangeException(nameof(defect));
        }
        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(bytes)).Reason);
        Assert.Equal(before, world.Committed);
        Assert.Equal(before.Presentation.Ropes.ToArray(), WorkshopWireFlatBuffers.DecodeResponse(valid).Read.Presentation.Ropes.ToArray());
        await world.Advance(2);
        Assert.Equal(before.Tick.Value + 2, world.Committed.Tick.Value);
    }

    [Fact]
    public async Task RopeReadCodecAcceptsRotatedSocketsAndMovingCommittedBodies()
    {
        var original = Hanging();
        var instances = original.Instances.Select(instance => (WorkshopGenericInstance)instance)
            .Select(instance => instance with { Rotation = instance.Id.Value == 1
                ? CanonicalRotation.Normalize(0, .70710677f, 0, .70710677f)
                : CanonicalRotation.Normalize(0, 0, .70710677f, .70710677f) }).ToArray();
        var construction = original with { Instances = new(instances.Cast<IWorkshopInstance>().ToArray()),
            Connections = new(WorkshopConnections.MeasureRope(new(instances.Cast<IWorkshopInstance>().ToArray()), new(1), new(2), new PortId("Tie"), new PortId("Tie"))) };
        await using var world = await WorkshopIntegrationHarness.Running(construction);
        var initial = Assert.Single(world.Committed.Presentation.Ropes.ToArray());
        for (var i = 0; i < 2; i++)
        {
            var response = world.Latest with { Scene = world.Simulation.Scene };
            var decoded = WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(response));
            Assert.Equal(world.Committed.Presentation.Ropes.ToArray(), decoded.Read.Presentation.Ropes.ToArray());
            if (i == 0) await world.Advance(30);
        }
        Assert.True(Vector3.Distance(initial.AttachmentB, world.Committed.Presentation.Ropes[0].AttachmentB) > .01f);
    }

    private static (WorkshopConstruction Construction, GpuBodyId WeightA, GpuBodyId Pulley1, GpuBodyId Pulley2, GpuBodyId WeightB, float TotalLength)
        TwoPulleyAtwood(float massA = 4f, float massB = 4f, float heightA = 3f, float heightB = 3f, float? totalLength = null)
    {
        var a = WeightTests.Placed(1, -2.4f, heightA, 0f, massA);
        var p1 = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("pulley"), new(2), -2f, 6f, -.12f, 0, 0, 0, 1);
        var p2 = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("pulley"), new(3), 2f, 6f, -.12f, 0, 0, 0, 1);
        var b = WeightTests.Placed(4, 2.4f, heightB, 0f, massB);
        var tieA = DeclaredPorts.Current.LocalPosition(a, new PortId("Tie"));
        var tieB = DeclaredPorts.Current.LocalPosition(b, new PortId("Tie"));
        var posA = new Vector3(-2.4f, heightA, 0f) + tieA;
        var posB = new Vector3(2.4f, heightB, 0f) + tieB;
        var guides = new RouteGuideFrame[]
        {
            new(new(-2f, 6f, -.12f), Quaternion.Identity, 0.4f, new(0f, 0f, 0.12f)),
            new(new(2f, 6f, -.12f), Quaternion.Identity, 0.4f, new(0f, 0f, 0.12f))
        };
        var evaluated = RopeGeometry.EvaluateRoute(posA, posB, guides, new RopeRouteWorkspace());
        var len = totalLength ?? evaluated.TotalLength;
        var span1 = 4.0f;
        var remaining = MathF.Max(0.1f, len - span1);
        var span0 = remaining * 0.5f;
        var span2 = remaining * 0.5f;
        var link0 = new WorkshopConnection(a.Id, new PortId("Tie"), p1.Id, new PortId("Tie"), WorkshopConnectionDomain.Rope, span0);
        var link1 = new WorkshopConnection(p1.Id, new PortId("Tie"), p2.Id, new PortId("Tie"), WorkshopConnectionDomain.Rope, span1);
        var link2 = new WorkshopConnection(p2.Id, new PortId("Tie"), b.Id, new PortId("Tie"), WorkshopConnectionDomain.Rope, span2);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(a, p1, p2, b),
            Connections: new(link0, link1, link2));
        return (construction, a.Id, p1.Id, p2.Id, b.Id, len);
    }

    [Fact]
    public async Task TwoPulleyAtwoodBalancesEqualWeightsAtRest()
    {
        var (construction, idA, _, _, idB, _) = TwoPulleyAtwood(massA: 5f, massB: 5f, heightA: 3f, heightB: 3f);
        await using var world = await WorkshopIntegrationHarness.Running(construction);
        var initialA = BodyY(world.Committed, idA);
        var initialB = BodyY(world.Committed, idB);

        await world.Advance(120);

        var finalA = BodyY(world.Committed, idA);
        var finalB = BodyY(world.Committed, idB);

        Assert.InRange(MathF.Abs(finalA - initialA), 0f, .005f);
        Assert.InRange(MathF.Abs(finalB - initialB), 0f, .005f);
        Assert.Equal(3, world.Committed.Presentation.Ropes.Length);
        Assert.All(world.Committed.Presentation.Ropes.ToArray(), span =>
        {
            Assert.Equal(RopeIntegrity.Intact, span.Integrity);
        });
    }

    [Fact]
    public async Task TwoPulleyAtwoodAcceleratesUnequalWeightsWithTheoreticalAtwoodDynamics()
    {
        // Mass A = 2 kg, Mass B = 6 kg: theoretical a = g * (6 - 2) / (6 + 2) = 0.5 * 9.81 = 4.905 m/s²
        var (construction, idA, _, _, idB, _) = TwoPulleyAtwood(massA: 2f, massB: 6f, heightA: 2.5f, heightB: 3.5f);
        await using var world = await WorkshopIntegrationHarness.Running(construction);
        var initialA = BodyY(world.Committed, idA);
        var initialB = BodyY(world.Committed, idB);

        await world.Advance(30); // 0.25 seconds at 120 Hz

        var finalA = BodyY(world.Committed, idA);
        var finalB = BodyY(world.Committed, idB);
        var deltaA = finalA - initialA;
        var deltaB = finalB - initialB;

        Assert.True(deltaA > .05f, "Light 2kg weight must rise.");
        Assert.True(deltaB < -.05f, "Heavy 6kg weight must fall.");
        Assert.InRange(MathF.Abs(deltaA + deltaB), 0f, .02f);

        const float expectedA = 4.905f;
        var measuredA = 2f * MathF.Abs(deltaB) / (0.25f * 0.25f);
        Assert.InRange(MathF.Abs(measuredA - expectedA) / expectedA, 0f, 0.10f);

        // Wheel rotation proportional to rope travel Δθ = Δs / 0.4 rad
        var pulleys = world.Committed.Presentation.Guides.ToArray();
        Assert.Equal(2, pulleys.Length);
        var ropeTravel = MathF.Abs(deltaB);
        var expectedAngle = (ropeTravel / 0.4f) % MathF.Tau;
        foreach (var p in pulleys)
        {
            Assert.InRange(MathF.Abs(p.Travel - ropeTravel), 0f, .02f);
            Assert.InRange(MathF.Abs(p.Angle - expectedAngle), 0f, .05f);
        }
    }

    [Fact]
    public void LawSceneAtwoodTenKilogramAndFiveKilogramAcceleratesWithTheoreticalDynamics()
    {
        var scene = new LawScene(bench: false);
        var a = scene.Cylinder(new(-2.4f, 3f, 0f), .2f, .2f, 5f, LawMaterial.Domino, Quaternion.Identity, gravity: -9.81f);
        var p1 = scene.StaticCylinder(new(-2f, 6f, -.12f), .4f, .17f, Quaternion.Identity);
        var p2 = scene.StaticCylinder(new(2f, 6f, -.12f), .4f, .17f, Quaternion.Identity);
        var b = scene.Cylinder(new(2.4f, 3f, 0f), .2f, .2f, 10f, LawMaterial.Domino, Quaternion.Identity, gravity: -9.81f);
        var posA = new Vector3(-2.4f, 3.2f, 0f);
        var posB = new Vector3(2.4f, 3.2f, 0f);
        var guides = new RouteGuideFrame[]
        {
            new(new(-2f, 6f, -.12f), Quaternion.Identity, 0.4f, new(0f, 0f, 0.12f)),
            new(new(2f, 6f, -.12f), Quaternion.Identity, 0.4f, new(0f, 0f, 0.12f))
        };
        var evaluated = RopeGeometry.EvaluateRoute(posA, posB, guides, new RopeRouteWorkspace());
        var totalLength = evaluated.TotalLength;
        var compiled = scene.Admit().Scene;
        var span0 = (totalLength - 4f) * .5f;
        var spans = new TensileSpanDeclaration[]
        {
            new(new(1), new(1), 0, a, new(0, .2f, 0), p1, new(0, .4f, .12f), span0, true, 0.4f, new(0f, 0f, 0.12f), new(1)),
            new(new(2), new(1), 1, p1, new(0, .4f, .12f), p2, new(0, .4f, .12f), 4f, true, 0.4f, new(0f, 0f, 0.12f), new(2)),
            new(new(3), new(1), 2, p2, new(0, .4f, .12f), b, new(0, .2f, 0), span0, true),
        };
        var physicsScene = new PhysicsSceneDeclaration(compiled.Document, compiled.NextIdentity,
            compiled.Bodies, compiled.Colliders, compiled.Materials, [], [], tensileSpans: spans,
            ropeGuides: [new(new(1), p1, 0.4f, new(0f, 0f, 0.12f)), new(new(2), p2, 0.4f, new(0f, 0f, 0.12f))]);
        var world = new LawWorld(physicsScene, PhysicsGpuAbi.Admission(physicsScene, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1))), SimulationCadence.Hz120);

        var initialA = world.Initial(a).Position.Y;
        var initialB = world.Initial(b).Position.Y;
        var final = world.Step(30);
        var finalA = final[a].Position.Y;
        var finalB = final[b].Position.Y;

        var deltaA = finalA - initialA;
        var deltaB = finalB - initialB;
        Assert.True(deltaA > .05f, "Light 5kg weight must rise.");
        Assert.True(deltaB < -.05f, "Heavy 10kg weight must fall.");
        Assert.InRange(MathF.Abs(deltaA + deltaB), 0f, .01f);
        const float expectedA = 9.81f * (10f - 5f) / (10f + 5f); // 3.27 m/s²
        var measuredA = 2f * MathF.Abs(deltaB) / (0.25f * 0.25f);
        Assert.InRange(MathF.Abs(measuredA - expectedA) / expectedA, 0f, 0.10f);
    }

    [Fact]
    public async Task SinglePulleyRedirectionSupportsSuspendedWeight()
    {
        var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(1), -2f, 6f, -.18f, 0, 0, 0, 1);
        var pulley = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("pulley"), new(2), 0f, 6f, -.12f, 0, 0, 0, 1);
        var weight = WeightTests.Placed(3, 0.4f, 3f, 0f, 4f);
        var tieWeight = DeclaredPorts.Current.LocalPosition(weight, new PortId("Tie"));
        var posAnchor = new Vector3(-2f, 6f, 0f);
        var posWeight = new Vector3(0.4f, 3f, 0f) + tieWeight;
        var guides = new RouteGuideFrame[]
        {
            new(new(0f, 6f, -.12f), Quaternion.Identity, 0.4f, new(0f, 0f, 0.12f))
        };
        var evaluated = RopeGeometry.EvaluateRoute(posAnchor, posWeight, guides, new RopeRouteWorkspace());
        var totalLength = evaluated.TotalLength;
        var span0 = Vector3.Distance(posAnchor, new Vector3(0f, 6.4f, 0f));
        var span1 = totalLength - span0;
        var link0 = new WorkshopConnection(anchor.Id, new PortId("Tie"), pulley.Id, new PortId("Tie"), WorkshopConnectionDomain.Rope, span0);
        var link1 = new WorkshopConnection(pulley.Id, new PortId("Tie"), weight.Id, new PortId("Tie"), WorkshopConnectionDomain.Rope, span1);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(anchor, pulley, weight),
            Connections: new(link0, link1));

        await using var world = await WorkshopIntegrationHarness.Running(construction);
        var freeWeight = WeightTests.Placed(4, 3f, 3f, 0f, 4f);
        await using var control = await WorkshopIntegrationHarness.Running(new WorkshopConstruction(new(2),
            WorkshopCadenceSettings.Default(), new(freeWeight)));

        var initialY = BodyY(world.Committed, weight.Id);
        await world.Advance(120);
        await control.Advance(120);

        var finalY = BodyY(world.Committed, weight.Id);
        var controlY = BodyY(control.Committed, freeWeight.Id);

        Assert.InRange(MathF.Abs(finalY - initialY), 0f, .02f);
        Assert.True(controlY < 1f, "Unconnected control weight must fall freely.");
    }

    [Fact]
    public async Task AtwoodSlackTransitionOnFloorContactReleasesTension()
    {
        var shelf = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("wall"), new(5), 2.4f, 2.0f, 0f, 0, 0, 0, 1,
            new([new(new("width"), 1.5f), new(new("height"), .5f), new(new("thickness"), 1.5f)]));
        var (construction, idA, _, _, idB, _) = TwoPulleyAtwood(massA: 2f, massB: 6f, heightA: 2f, heightB: 2.8f);
        construction = construction with { Instances = construction.Instances.With(shelf) };

        await using var world = await WorkshopIntegrationHarness.Running(construction);

        // Advance 40 ticks: rope is taut, Atwood acceleration in progress
        await world.Advance(40);
        Assert.Equal(RopeState.Taut, world.Committed.Presentation.Ropes[0].State);

        // Advance to 60 ticks: weight B has contacted the shelf at y ~ 2.25m, rope transitions to slack
        await world.Advance(20);
        var yB60 = BodyY(world.Committed, idB);
        Assert.InRange(yB60, 2.24f, 2.27f);
        var rope60 = world.Committed.Presentation.Ropes[0];
        Assert.Equal(RopeState.Slack, rope60.State);
        Assert.True(rope60.CurrentLength < rope60.MaximumLength);
        var yA60 = BodyY(world.Committed, idA);

        // Advance to 80 ticks: lighter weight A continues upward on momentum while rope is slack
        await world.Advance(20);
        var rope80 = world.Committed.Presentation.Ropes[0];
        Assert.Equal(RopeState.Slack, rope80.State);
        var yA80 = BodyY(world.Committed, idA);
        Assert.True(yA80 > yA60 + .1f, "Lighter weight must continue rising on momentum while rope is slack.");

        // Advance to 100 ticks: lighter weight A peaks and falls back downward under gravity
        await world.Advance(20);
        var rope100 = world.Committed.Presentation.Ropes[0];
        Assert.Equal(RopeState.Slack, rope100.State);
        var yA100 = BodyY(world.Committed, idA);
        Assert.True(yA100 < yA80, "Lighter weight must fall back downward under gravity after reaching apex.");
        var yB100 = BodyY(world.Committed, idB);
        Assert.InRange(yB100, 2.24f, 2.27f);
    }

    [Fact]
    public async Task AtwoodCutSpanReleasesTensionAtomicallyAndWeightsFallFreely()
    {
        var (construction, idA, _, _, idB, _) = TwoPulleyAtwood(massA: 5f, massB: 5f, heightA: 3.5f, heightB: 3.5f);
        await using var world = await WorkshopIntegrationHarness.Running(construction);
        await world.Advance(30);

        var spanToCut = world.Committed.Presentation.Ropes[1].Id;
        await world.Require(WorkshopCommandKind.CutRope, cut: spanToCut);
        await world.Advance(1);

        var cutRope = world.Committed.Presentation.Ropes.ToArray().Single(r => r.Id == spanToCut);
        Assert.Equal(RopeIntegrity.Cut, cutRope.Integrity);
        Assert.Equal(RopeState.Open, cutRope.State);

        await world.Advance(60);

        var yA = BodyY(world.Committed, idA);
        var yB = BodyY(world.Committed, idB);
        Assert.True(yA < 2.5f, "Weight A must fall freely after cut.");
        Assert.True(yB < 2.5f, "Weight B must fall freely after cut.");
    }

    [Fact]
    public async Task TwoPulleyRouteSurvivesResetAndSaveLoad()
    {
        var (construction, idA, _, _, idB, _) = TwoPulleyAtwood(massA: 2f, massB: 6f, heightA: 2.5f, heightB: 3.5f);
        await using var world = await WorkshopIntegrationHarness.Running(construction);
        await world.Advance(30);

        var movedB = BodyY(world.Committed, idB);
        Assert.True(movedB < 3.4f);

        await world.Reset();

        var resetA = BodyY(world.Committed, idA);
        var resetB = BodyY(world.Committed, idB);
        Assert.InRange(resetA, 2.495f, 2.505f);
        Assert.InRange(resetB, 3.495f, 3.505f);

        var saved = new WorkshopSavedConstruction(world.Construction, new(10));
        var bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved);
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, bytes);

        Assert.Equal(construction.Connections, loaded.Construction.Connections);
        Assert.Equal(4, loaded.Construction.Instances.Count);

        await using var loadedWorld = await WorkshopIntegrationHarness.Running(loaded.Construction);
        await loadedWorld.Advance(30);
        var loadedMovedB = BodyY(loadedWorld.Committed, idB);
        Assert.InRange(MathF.Abs(loadedMovedB - movedB), 0f, .01f);
    }

    [Theory]
    [InlineData(0.04f, WorkshopEditRejection.RopeTooShort)]
    [InlineData(200.5f, WorkshopEditRejection.RopeTooLong)]
    public void MalformedGuideLengthsRefuseAtomically(float length, WorkshopEditRejection cause)
    {
        WorkshopConnection Edge(ulong a, ulong b, float len) =>
            new(new(a), new PortId("Tie"), new(b), new PortId("Tie"), WorkshopConnectionDomain.Rope, len);
        RopeTopology.Attachment Hold(RopeTopology.Endpoint endpoint) =>
            new(endpoint.Body.Value is 2 or 3 ? RopeAttachmentRole.Guide : RopeAttachmentRole.Load, default);

        EditRefusal.Is(cause, () => RopeTopology.Compile([Edge(1, 2, 1f), Edge(2, 3, length), Edge(3, 4, 1f)], Hold));
    }

    [Fact]
    public void MalformedGuideTopologyBranchingCycleAndGuideEndpointsRefuse()
    {
        WorkshopConnection Edge(ulong a, ulong b) =>
            new(new(a), new PortId("Tie"), new(b), new PortId("Tie"), WorkshopConnectionDomain.Rope, 1f);
        RopeTopology.Attachment Hold(RopeTopology.Endpoint endpoint) =>
            new(endpoint.Body.Value is 2 or 3 ? RopeAttachmentRole.Guide : RopeAttachmentRole.Load, default);

        var incompleteRoute = Assert.Single(RopeTopology.Compile([Edge(1, 2)], Hold));
        Assert.False(incompleteRoute.Complete);

        EditRefusal.Is(WorkshopEditRejection.RopeEndTaken, () => RopeTopology.Compile([Edge(1, 2), Edge(2, 3), Edge(2, 4)], Hold));

        EditRefusal.Is(WorkshopEditRejection.RopeClosesRing, () => RopeTopology.Compile([Edge(2, 3), Edge(3, 2)], Hold));
    }

    [Fact]
    public async Task WorkshopDeclaredPresentationAdvancesPulleyWheelRotationAngle()
    {
        var pulley = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("pulley"), new(1), 0f, 0f, 0f, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(pulley));
        var reads = await WorkshopIntegrationHarness.Observe(construction, 1);
        var read = reads[0];
        var pres = new PhysicsPresentationRead(read.Presentation.Actuators.ToArray(), read.Presentation.Loads.ToArray(),
            read.Presentation.Logic.ToArray(), read.Presentation.Ropes.ToArray(), [new(new(1), 0.8f, 2.0f)]);
        var response = new WorkshopResponse(default, WorkshopResponseKind.Read, new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            WorkshopSimulationPhase.Running, read with { Presentation = pres }, new(101, 206), new(1), new(1), new(1), new(1), new(read.Tick.Value));
        var compiled = CompiledSceneFixture.Compile(construction);
        var evaluator = new WorkshopDeclaredPresentation(new CuriousContraptions.Presentation.AnimationServices(), compiled, response);
        var samples = evaluator.Advance(AnimationTestTime.Seconds(read.Tick.Value / 120.0));
        var wheelSample = Assert.Single(samples, s => s.Owner == new GpuBodyId(1) && s.Binding == 0);
        var angle = BitConverter.UInt32BitsToSingle(wheelSample.Value.CanonicalBits);
        Assert.Equal(2.0f, angle);
    }

    // Q7: three rope ports on one part share the one Tie role and are told apart only by their port ids. A rope attached by role, or
    // to the part's first Tie port, would end 1.5 m from its own port; 0.05 m is far below that spacing and well above the
    // attachment's settle residual. The 0.1 m support band is Hanging's: smaller than the load's height and its 2 m floor clearance.
    [Fact]
    public async Task ThreeTiePortsOnOnePartEachHoldTheirOwnRopeWhileAnUntiedLoadFalls()
    {
        var template = TestBundle.Entry(new("rope_anchor"));
        var tie = Assert.Single(template.Ports);
        (PortId Id, float X)[] sockets = [(new("LeftTie"), -1.5f), (new("MiddleTie"), 0f), (new("RightTie"), 1.5f)];
        var entry = template with
        {
            Metadata = template.Metadata with { Id = "triple_tie" },
            Ports = [.. sockets.Select(socket => tie with { Id = socket.Id, LocalPosition = tie.LocalPosition + new Vector3(socket.X, 0f, 0f) })]
        };
        Assert.All(entry.Ports, port => Assert.Equal(PortRole.Tie, port.Role));
        Assert.Empty(CuriousContraptions.Bundle.BundleValidator.Validate([new(entry.Metadata.Id, entry)]));
        await using var world = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new PartId(entry.Metadata.Id), entry.Ports)]));
        var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new(entry.Metadata.Id), new(1), 0f, 6f, -.18f, 0f, 0f, 0f, 1f);
        var loads = sockets.Select((socket, i) => WeightTests.Placed((ulong)i + 2, socket.X, 3 - .57710344f, 0, 4f)).ToArray();
        var untied = WeightTests.Placed(5, 3.5f, 3 - .57710344f, 0, 4f);
        var loadTie = new PortId("Tie");
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new([anchor, .. loads, untied]),
            Connections: new([.. sockets.Select((socket, i) =>
                new WorkshopConnection(anchor.Id, socket.Id, loads[i].Id, loadTie, WorkshopConnectionDomain.Rope, 3f))]));
        await world.Require(WorkshopCommandKind.Construct, construction);
        await world.Run();
        await world.Advance(360);
        var read = world.Committed;
        var ropes = read.Presentation.Ropes.ToArray();
        for (var i = 0; i < sockets.Length; i++)
        {
            var load = new GpuBodyId(loads[i].Id.Value);
            var rope = Assert.Single(ropes, span => span.BodyA == load || span.BodyB == load);
            var anchorEnd = rope.BodyA == load ? rope.AttachmentB : rope.AttachmentA;
            Assert.InRange(Vector3.Distance(anchorEnd, new Vector3(sockets[i].X, 6f, 0f)), 0f, .05f);
            Assert.Equal(RopeState.Taut, rope.State);
            Assert.InRange(BodyY(read, load), 2.32f, 2.53f);
        }
        Assert.True(BodyY(read, new(untied.Id.Value)) < 1f);
    }

    private static float BodyY(WorkshopRead read, GpuBodyId id)
    {
        Assert.True(read.Bodies.TryGet(id, out var value));
        return (value.Body.Cell.Y + value.Body.Local.Y) / 16f;
    }

    private static Table WireRoot(byte[] bytes)
    {
        var buffer = new ByteBuffer(bytes);
        return new(4 + buffer.GetInt(4), buffer);
    }
    private static int WireSlot(Table table, int field)
    {
        var offset = table.__offset(field);
        Assert.NotEqual(0, offset);
        return table.bb_pos + offset;
    }
    private static float Height(WorkshopRead read)
    {
        Assert.True(read.Bodies.TryGet(new(2), out var value));
        return (value.Body.Cell.Y + value.Body.Local.Y) / 16f;
    }
}
