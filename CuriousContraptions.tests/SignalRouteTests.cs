using System.Text.Json;
using System.Text.Json.Nodes;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>Route contracts at declaration, compiled-network, committed-read and publication boundaries.</summary>
public sealed class SignalRouteTests
{
    private static readonly GpuBodyId Owner = new(41);
    private static readonly SignalNodeId Signal = new("signal");

    [Theory]
    [InlineData("switch", ActivationNodeKind.ContactSource, SignalNodeKind.Contact, SimulationEventKind.TriggerActivated)]
    [InlineData("domino", ActivationNodeKind.OrientationSource, SignalNodeKind.Orientation, SimulationEventKind.TriggerActivated)]
    [InlineData("ball_detector", ActivationNodeKind.PassageSource, SignalNodeKind.Passage, SimulationEventKind.None)]
    [InlineData("pressure_plate", ActivationNodeKind.Threshold, SignalNodeKind.Threshold, SimulationEventKind.LevelChanged)]
    [InlineData("counter", ActivationNodeKind.PulseCount, SignalNodeKind.PulseCount, SimulationEventKind.ThresholdReached)]
    [InlineData("latch", ActivationNodeKind.Memory, SignalNodeKind.Memory, SimulationEventKind.MemoryChanged)]
    [InlineData("delay", ActivationNodeKind.Timer, SignalNodeKind.Timer, SimulationEventKind.TriggerActivated)]
    [InlineData("clock", ActivationNodeKind.Oscillator, SignalNodeKind.Oscillator, SimulationEventKind.TriggerActivated)]
    [InlineData("cannon", ActivationNodeKind.PhysicalRequest, SignalNodeKind.PhysicalRequest, SimulationEventKind.None)]
    [InlineData("lamp", ActivationNodeKind.StickyFirstInput, SignalNodeKind.Indicator, SimulationEventKind.None)]
    [InlineData("lamp", ActivationNodeKind.Level, SignalNodeKind.Indicator, SimulationEventKind.None)]
    public void DeclaredKindCompilesToItsExactOperationAndOwner(string package, ActivationNodeKind kind,
        SignalNodeKind operation, SimulationEventKind eventKind)
    {
        _ = SaveFixture.Elements;
        var declaration = TestBundle.Entry(new(package));
        Assert.Empty(BundleValidator.Validate([new(package, declaration)]));
        var local = Assert.Single(declaration.Signal!.Nodes);
        Assert.Equal(operation, local.Kind);

        IWorkshopInstance[] parts = kind == ActivationNodeKind.Level
            ? [Part(package, Owner, 0), Part("latch", new(4), -3)]
            : kind == ActivationNodeKind.StickyFirstInput
                ? [Part(package, Owner, 0), Part("clock", new(4), -3)]
                : [Part(package, Owner, 0)];
        var links = parts.Length == 2 ? new WorkshopConnections(Link(new(4), Owner)) : default;
        var bench = Bench(parts, links);
        var scene = CompiledSceneFixture.Compile(bench);
        var node = Assert.Single(scene.Activation.Nodes.ToArray(), value => value.Owner == Owner);
        var identities = bench.Instances.Identities[Owner].Signals[local.Id];
        Assert.Equal((kind, identities.Node, Owner, operation),
            (node.Kind, node.Id, node.Owner, Operation(node.Kind)));
        Assert.DoesNotContain(scene.Activation.Nodes.ToArray(), row => row.Id == node.Id && row.Owner != Owner);
        var observed = node.Threshold?.Observation.Target ?? 0;
        Assert.Equal((identities.Trigger, identities.Orientation, identities.Passage, identities.ContactLoad.Value),
            (node.Trigger, node.Sensor, node.Passage, observed));
        Assert.Equal((kind == ActivationNodeKind.ContactSource, kind == ActivationNodeKind.OrientationSource,
                kind == ActivationNodeKind.PassageSource, kind == ActivationNodeKind.Threshold),
            (node.Trigger.Value != 0, node.Sensor.Value != 0, node.Passage.Value != 0, observed != 0));
        var reordered = CompiledSceneFixture.Compile(Bench(parts.Reverse().ToArray(), links));
        Assert.Equal(node, Assert.Single(reordered.Activation.Nodes.ToArray(), value => value.Owner == Owner));
        var sensors = new[] { node.Trigger.Value, node.Sensor.Value, node.Passage.Value, observed };
        Assert.DoesNotContain(node.Id.Value, sensors);
        if (node.Trigger != default)
            Assert.Equal(node.Trigger, Assert.Single(scene.Physics.Triggers.ToArray(), trigger => trigger.Owner == Owner).Id);
        if (node.Sensor != default)
            Assert.Equal(node.Sensor, Assert.Single(scene.Physics.OrientationSensors.ToArray(), sensor => sensor.Body == Owner).Id);
        if (node.Passage != default)
        {
            Assert.Equal(node.Passage, Assert.Single(scene.Physics.PassageSensors.ToArray(), passage => passage.Frame == Owner).Id);
            Assert.Contains(declaration.Events, row => row.Kind == SimulationEventKind.Passage && row.SignalNode == local.Id);
        }
        if (observed != 0)
            Assert.Equal(observed, Assert.Single(scene.Physics.ContactLoadSensors.ToArray(), load => load.Frame == Owner).Id.Value);
        Assert.Equal(eventKind, EventRecordProducer.KindOf(node.Kind, node.ElapsedSignal));
    }

    private static SignalNodeKind? Operation(ActivationNodeKind kind) =>
        ActivationNodeRoute.TryGet(kind, out var route) ? route.Operation : null;

    [Fact]
    public void BundleJsonContainsOperationWithoutDerivedKind()
    {
        var expected = new Dictionary<string, (SignalNodeKind Kind, string Operation)>
        {
            ["switch"] = (SignalNodeKind.Contact, "Contact"),
            ["lamp"] = (SignalNodeKind.Indicator, "Indicator"),
            ["delay"] = (SignalNodeKind.Timer, "Timer"),
            ["domino"] = (SignalNodeKind.Orientation, "Orientation"),
            ["ball_detector"] = (SignalNodeKind.Passage, "Passage"),
            ["pressure_plate"] = (SignalNodeKind.Threshold, "Threshold"),
            ["clock"] = (SignalNodeKind.Oscillator, "Oscillator"),
            ["counter"] = (SignalNodeKind.PulseCount, "PulseCount"),
            ["latch"] = (SignalNodeKind.Memory, "Memory"),
            ["cannon"] = (SignalNodeKind.PhysicalRequest, "PhysicalRequest")
        };
        var entries = expected.Keys.Select(id => TestBundle.Entry(new(id))).OrderBy(entry => entry.Metadata.Id, StringComparer.Ordinal).ToArray();
        var text = BundleSchema.WriteEntries(entries);
        using var json = JsonDocument.Parse(text);
        foreach (var (element, entry) in json.RootElement.GetProperty("Elements").EnumerateArray().Zip(entries))
        {
            var node = Assert.Single(element.GetProperty("Signal").GetProperty("Nodes").EnumerateArray().ToArray());
            Assert.Equal(expected[entry.Metadata.Id].Operation, node.GetProperty("Operation").GetString());
            Assert.False(node.TryGetProperty("Kind", out _));
        }
        Assert.All(BundleSchema.Read(text).Elements, entry =>
            Assert.Equal(expected[entry.Metadata.Id].Kind, Assert.Single(entry.Signal!.Nodes).Kind));
    }

    [Theory]
    [InlineData(ActivationNodeKind.ContactSource)]
    [InlineData(ActivationNodeKind.StickyFirstInput)]
    [InlineData(ActivationNodeKind.Timer)]
    [InlineData(ActivationNodeKind.OrientationSource)]
    [InlineData(ActivationNodeKind.PassageSource)]
    [InlineData(ActivationNodeKind.PulseCount)]
    [InlineData(ActivationNodeKind.Oscillator)]
    [InlineData(ActivationNodeKind.Memory)]
    [InlineData(ActivationNodeKind.Level)]
    [InlineData(ActivationNodeKind.Threshold)]
    [InlineData(ActivationNodeKind.IntegritySource)]
    [InlineData(ActivationNodeKind.Edge)]
    [InlineData(ActivationNodeKind.Boolean)]
    [InlineData(ActivationNodeKind.PhysicalRequest)]
    public void NodeAdmitsOnlyItsOwnDeclarationFields(ActivationNodeKind kind)
    {
        var valid = Node(kind);
        ActivationNetwork Admit(ActivationNodeDeclaration row) => Network(row);
        void Refuse(ActivationNodeDeclaration row) =>
            Assert.Equal("Invalid activation node declaration.", Assert.Throws<ArgumentException>(() => Admit(row)).Message);
        Assert.Contains(Admit(valid).Nodes.ToArray(), row => row == valid);

        Refuse(valid with { Trigger = valid.Trigger == default ? new(51) : default });
        Refuse(valid with { Sensor = valid.Sensor == default ? new(52) : default });
        Refuse(valid with { Passage = valid.Passage == default ? new(53) : default });
        Refuse(valid with { Integrity = valid.Integrity == default ? new(55) : default });
        Refuse(valid with { Threshold = valid.Threshold is null ? Load(54) : null });
        Refuse(valid with { Edge = valid.Edge is null ? EdgePolarity.Rising : null });
        Refuse(valid with { Edge = (EdgePolarity)255 });
        Refuse(valid with { Operation = valid.Operation is null ? LogicGateOperation.Or : null });
        Refuse(valid with { InputCount = valid.InputCount == 0 ? 2 : 1 });
        Refuse(valid with { Supply = valid.Supply == default ? new(61) : default });
        if (kind != ActivationNodeKind.Timer) Refuse(valid with { DurationTicks = 1 });
        Refuse(valid with { TargetCount = valid.TargetCount == 0 ? 1u : 0u });
        Refuse(valid with { IntervalTicks = valid.IntervalTicks == 0 ? 1u : 0u });
        Refuse(valid with { RequestTarget = valid.RequestTarget == default ? PhysicalRequestTarget.ForRetention(new(120)) : default });
        Refuse(valid with { RequestOperation = valid.RequestOperation is null ? PhysicalRequestOperation.Release : null });
        if (kind == ActivationNodeKind.Timer)
        {
            foreach (var changed in new[] { valid with { Completion = (TimerCompletionPolicy)255 },
                         valid with { Boundary = (TimerBoundary)255 }, valid with { ElapsedSignal = (TimerElapsedSignal)255 },
                         valid with { Boundary = TimerBoundary.BeforeNetworks }, valid with { ElapsedSignal = TimerElapsedSignal.None } })
                Assert.Equal("Invalid timer declaration.", Assert.Throws<ArgumentException>(() => Admit(changed)).Message);
        }
        else
        {
            Refuse(valid with { Completion = (TimerCompletionPolicy)255 });
            Refuse(valid with { Boundary = (TimerBoundary)255 });
            Refuse(valid with { ElapsedSignal = (TimerElapsedSignal)255 });
            var unused = valid with { Completion = TimerCompletionPolicy.Rearm, Boundary = TimerBoundary.BeforePhysics, ElapsedSignal = TimerElapsedSignal.Activation };
            Assert.Contains(Admit(unused).Nodes.ToArray(), row => row == unused);
        }
        if (valid.Trigger != default || valid.Sensor != default || valid.Passage != default || valid.Integrity != default)
            Assert.Equal("Invalid activation node declaration.", Assert.Throws<ArgumentException>(() =>
                new ActivationNetwork([valid, valid with { Id = new(70), Owner = new(71) }], [])).Message);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    [InlineData("\t\n", false)]
    [InlineData("signal", true)]
    [InlineData(" signal ", true)]
    public void SignalNodeTextUsesOneAdmissionRule(string? text, bool admitted)
    {
        Assert.Equal(admitted, SignalNodeId.Admits(text));
        if (admitted)
        {
            Assert.Equal(text, new SignalNodeId(text!).Value);
            return;
        }
        var refusal = Assert.Throws<ArgumentException>(() => new SignalNodeId(text!));
        Assert.Equal("value", refusal.ParamName);
    }

    [Theory]
    [InlineData("\"\"", false)]
    [InlineData("\"   \"", false)]
    [InlineData("\"\\t\"", false)]
    [InlineData("\" renamed \"", true)]
    public void BundleReaderAdmitsSignalNodeTextByTheSameRule(string encoded, bool admitted)
    {
        var json = File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "elements", "elements.bundle.json"));
        const string declared = "\"Id\": \"signal\"";
        Assert.Contains(declared, json, StringComparison.Ordinal);
        var candidate = json.Replace(declared, "\"Id\": " + encoded, StringComparison.Ordinal);
        if (admitted)
        {
            Assert.NotEmpty(BundleSchema.Read(candidate).Elements);
            return;
        }
        var refusal = Assert.Throws<JsonException>(() => BundleSchema.Read(candidate));
        Assert.Contains("A signal node requires an identity.", refusal.Message, StringComparison.Ordinal);
    }

    public enum UnknownBoundary { Node, Contact, Operation, ProducerNode, ProducerTimer, Occurrence, Terminal, NoEvent, Event, Descriptor }

    [Theory]
    [InlineData(UnknownBoundary.Node)]
    [InlineData(UnknownBoundary.Contact)]
    [InlineData(UnknownBoundary.Operation)]
    [InlineData(UnknownBoundary.ProducerNode)]
    [InlineData(UnknownBoundary.ProducerTimer)]
    [InlineData(UnknownBoundary.Occurrence)]
    [InlineData(UnknownBoundary.Terminal)]
    [InlineData(UnknownBoundary.NoEvent)]
    [InlineData(UnknownBoundary.Event)]
    [InlineData(UnknownBoundary.Descriptor)]
    public void UnknownValuesKeepTheirBoundarySpecificOutcome(UnknownBoundary boundary)
    {
        const ActivationNodeKind unknownNode = (ActivationNodeKind)0;
        var known = Node(ActivationNodeKind.ContactSource);
        var contact = new CompiledSignalContact(new(72), known.Owner, known.Id, SignalContactState.Latched);
        var invalid = known with { Kind = unknownNode };

        switch (boundary)
        {
            case UnknownBoundary.Node:
                Assert.Equal(known, Assert.Single(Network(known).Nodes.ToArray()));
                Assert.Equal("Invalid activation node declaration.", Assert.Throws<ArgumentException>(() => Network(invalid)).Message);
                break;
            case UnknownBoundary.Contact:
                Assert.Equal(contact, Assert.Single(new ActivationNetwork([known], [], contacts: [contact]).Contacts));
                Assert.Equal("Invalid activation node declaration.",
                    Assert.Throws<ArgumentException>(() => new ActivationNetwork([invalid], [], contacts: [contact])).Message);
                break;
            case UnknownBoundary.Operation:
                Assert.Equal(SignalNodeKind.Contact, Operation(known.Kind));
                Assert.Null(Operation(unknownNode));
                break;
            case UnknownBoundary.ProducerNode:
                Assert.Equal(SimulationEventKind.TriggerActivated, EventRecordProducer.KindOf(known.Kind, TimerElapsedSignal.Activation));
                var nodeError = Assert.Throws<ArgumentOutOfRangeException>(() => EventRecordProducer.KindOf(unknownNode, TimerElapsedSignal.Activation));
                Assert.Equal("kind", nodeError.ParamName);
                Assert.StartsWith("Undefined activation node kind.", nodeError.Message, StringComparison.Ordinal);
                break;
            case UnknownBoundary.ProducerTimer:
                Assert.Equal(SimulationEventKind.None, EventRecordProducer.KindOf(ActivationNodeKind.Timer, TimerElapsedSignal.None));
                Assert.Equal(SimulationEventKind.TriggerActivated, EventRecordProducer.KindOf(ActivationNodeKind.Timer, TimerElapsedSignal.Activation));
                var signalError = Assert.Throws<ArgumentOutOfRangeException>(() => EventRecordProducer.KindOf(ActivationNodeKind.Timer, (TimerElapsedSignal)255));
                Assert.Equal("elapsed", signalError.ParamName);
                Assert.StartsWith("Undefined timer signal.", signalError.Message, StringComparison.Ordinal);
                break;
            case UnknownBoundary.Occurrence:
                var occurrence = Occurrence(known, ActivationOccurrenceKind.Contact, 1);
                occurrence.Validate();
                var bad = occurrence with { Kind = 0 };
                Assert.Equal("Invalid activation occurrence.", Assert.Throws<ArgumentException>(bad.Validate).Message);
                Assert.Equal("Invalid activation occurrence time.", Assert.Throws<ArgumentException>(() => (bad with { Time = new(1, float.NaN) }).Validate()).Message);
                Assert.Equal("Invalid activation provenance.", Assert.Throws<ArgumentException>(() => (bad with { Cause = default }).Validate()).Message);
                break;
            case UnknownBoundary.Terminal:
                var indicator = new SignalIndicatorDescriptor(Signal);
                Assert.Equal(PortSignalKind.Level, SignalTerminals.Kind(indicator, SignalTerminal.Input));
                Assert.Null(SignalTerminals.Kind(indicator, (SignalTerminal)255));
                break;
            case UnknownBoundary.NoEvent:
            case UnknownBoundary.Event:
                var eventKind = boundary == UnknownBoundary.NoEvent ? SimulationEventKind.None : (SimulationEventKind)uint.MaxValue;
                Assert.False(SimulationEvents.SignalSource(eventKind));
                Assert.Equal(SimulationDomain.Signal, SimulationEvents.Domain(SimulationEventKind.TriggerActivated));
                var eventError = Assert.Throws<ArgumentOutOfRangeException>(() => SimulationEvents.Domain(eventKind));
                Assert.Equal("kind", eventError.ParamName);
                Assert.StartsWith("No event record has this kind.", eventError.Message, StringComparison.Ordinal);
                break;
            case UnknownBoundary.Descriptor:
                var entry = TestBundle.Entry(new("lamp"));
                Assert.Empty(BundleValidator.Validate([new("lamp", entry)]));
                var mystery = new UnsupportedDescriptor(Signal);
                var errors = BundleValidator.Validate([new("lamp", entry with { Signal = new([mystery], [], []),
                    Ports = [], Presentation = entry.Presentation with { Bindings = [] } })]);
                Assert.Contains(errors, error => error.Code == BundleErrorCode.OutOfRange && error.Detail == "lamp.Signal.Operation");
                Assert.All(new[] { SignalTerminal.Input, SignalTerminal.Output, SignalTerminal.Set, SignalTerminal.Reset },
                    terminal => Assert.Null(SignalTerminals.Kind(mystery, terminal)));
                Assert.Equal("Unsupported signal operation.", Assert.Throws<InvalidOperationException>(() => _ = mystery.Kind).Message);
                CheckUnsupportedSourceReferences();
                break;
        }
    }

    private static void CheckUnsupportedSourceReferences()
    {
        var entry = TestBundle.Entry(new("switch"));
        var supported = Assert.Single(entry.Signal!.Nodes);
        Assert.Equal(SignalNodeKind.Contact, supported.Kind);
        Assert.Empty(BundleValidator.Validate([new("switch", entry)]));
        var unsupported = entry with { Signal = entry.Signal with { Nodes = [new UnsupportedDescriptor(supported.Id)] } };
        var diagnostics = BundleValidator.Validate([new("switch", unsupported)]).Select(error => error.Detail).ToArray();
        var operation = Array.IndexOf(diagnostics, "switch.Signal.Operation");
        var source = Array.IndexOf(diagnostics, "switch.Signal.Event.Source");
        var cue = Array.IndexOf(diagnostics, "switch.Signal.Presentation.Source");
        Assert.True(operation >= 0 && operation < source && source < cue);
    }

    [Fact]
    public void MissingSignalNodesReachCollectionDiagnosticWithAValidRunLane()
    {
        var battery = TestBundle.Entry(new("battery"));
        var normal = battery with { Signal = new([], [], []) };
        Assert.Equal(RunControlLane.SourceEnable, Assert.Single(RunControlBindings.Lanes(normal, "enabled")));
        Assert.Empty(BundleValidator.Validate([new("battery", normal)]));
        var missing = normal with { Signal = normal.Signal! with { Nodes = null! } };
        Assert.Contains(BundleValidator.Validate([new("battery", missing)]),
            error => error.Detail == "battery.Signal.Collections");
    }

    [Theory]
    [InlineData(ActivationOccurrenceKind.Contact, ActivationNodeKind.ContactSource)]
    [InlineData(ActivationOccurrenceKind.TimerElapsed, ActivationNodeKind.Timer)]
    [InlineData(ActivationOccurrenceKind.Orientation, ActivationNodeKind.OrientationSource)]
    [InlineData(ActivationOccurrenceKind.Passage, ActivationNodeKind.PassageSource)]
    [InlineData(ActivationOccurrenceKind.ThresholdReached, ActivationNodeKind.PulseCount)]
    [InlineData(ActivationOccurrenceKind.OscillatorTick, ActivationNodeKind.Oscillator)]
    public void ProducedOccurrencesKeepTheirRepeatAndLatchRules(ActivationOccurrenceKind kind, ActivationNodeKind emitter)
    {
        var node = Node(emitter);
        switch (kind)
        {
            case ActivationOccurrenceKind.Contact:
            case ActivationOccurrenceKind.Orientation:
                CheckRawDuplicate(node, kind);
                break;
            case ActivationOccurrenceKind.TimerElapsed:
                CheckDueTimer(node);
                break;
            case ActivationOccurrenceKind.OscillatorTick:
                CheckClockPulses(node);
                break;
            default:
                CheckPassagePulses(node, kind);
                break;
        }
    }

    private static ActivationCheckpoint Clear(IActivationProgram network) => new(network.Clear(), network.ClearTimers(), network.ClearMemory());

    private static void CheckDueTimer(ActivationNodeDeclaration timer)
    {
        var scene = ActivationTestTicks.ContactScene(Owner);
        var hit = Node(ActivationNodeKind.ContactSource, 21) with { Trigger = ActivationTestTicks.ContactId(scene, Owner) };
        var edge = new ActivationEdge(hit.Id, timer.Id, PortRole.ActivationIn);
        var network = new ActivationNetwork([hit, timer], [edge]);
        var counting = ActivationTestTicks.Advance(network, scene, Clear(network), [ActivationTestTicks.Hit(scene, hit.Owner, 3)], new(1), []);
        var boundary = new SimulationTick(2);
        var due = network.AdvanceScheduled(counting, boundary, scene);
        var elapsed = Assert.Single(due.Deferred.ToArray());
        Assert.Equal((timer.Id, new ActivationTime(8, 0), Latch(counting, hit.Id).Occurrence.Cause),
            (elapsed.Emitter, elapsed.Time, elapsed.Cause));
        Assert.Equal(ActivationPhase.Clear, Latch(due.State, timer.Id).Phase);
        void RefuseToken(IActivationProgram recipient, SimulationTick tick) =>
            Assert.Equal("Activation schedule differs from its producing network or boundary.", Assert.Throws<ArgumentException>(() =>
                recipient.ConsumeScheduled(due, [], tick, [], [], default, [])).Message);
        RefuseToken(new ActivationNetwork([hit, timer], [edge]), boundary);
        RefuseToken(network, new(3));

        // The committed read refuses a countdown no wire started and one whose deadline is not its own.
        const string differs = "Timer read differs from its declaration, input or deadline.";
        network.ValidateRead(counting, new(1), network.Substeps, scene);
        Assert.Equal(differs, Assert.Throws<ArgumentException>(() =>
            new ActivationNetwork([hit, timer], []).ValidateRead(counting, new(1), network.Substeps, scene)).Message);
        var shifted = counting with { Timers = new([counting.Timers[0] with { DueTick = 3 }]) };
        Assert.Equal(differs, Assert.Throws<ArgumentException>(() => network.ValidateRead(shifted, new(1), network.Substeps, scene)).Message);
        Assert.Equal(2UL, counting.Timers[0].DueTick);
        var final = network.ConsumeScheduled(due, [], boundary, [], [], default, []);
        Assert.Equal(elapsed, Assert.Single(Transitions(final)).Occurrence);
        Assert.Equal(elapsed, Latch(final, timer.Id).Occurrence);
        var next = network.AdvanceScheduled(final, new(3), scene);
        Assert.True(next.Deferred.IsEmpty);
        Assert.Empty(Transitions(network.ConsumeScheduled(next, [], new(3), [], [], default, [])));
    }

    private static void CheckClockPulses(ActivationNodeDeclaration oscillator)
    {
        var network = Network(oscillator);
        var power = new SupplyOutputRead([new(oscillator.Supply, true, true)]);
        var clear = Clear(network);
        var first = ActivationTestTicks.Advance(network, ActivationTestTicks.EmptyScene, clear, [], new(1), [], supply: power);
        var second = ActivationTestTicks.Advance(network, ActivationTestTicks.EmptyScene, first, [], new(2), [], supply: power);
        Assert.Equal((oscillator.Id, ActivationOccurrenceKind.OscillatorTick, new ActivationTime(4, 0)), Coordinates(Assert.Single(Transitions(first))));
        Assert.Equal((oscillator.Id, ActivationOccurrenceKind.OscillatorTick, new ActivationTime(8, 0)), Coordinates(Assert.Single(Transitions(second))));
        Assert.Equal(Latch(first, oscillator.Id), Latch(second, oscillator.Id));
    }

    private static void CheckPassagePulses(ActivationNodeDeclaration node, ActivationOccurrenceKind kind)
    {
        var source = kind == ActivationOccurrenceKind.Passage ? node : Node(ActivationNodeKind.PassageSource, 21);
        GpuBodyId payload = new(75);
        var scene = CompiledSceneFixture.Compile(Bench([Part("ball", payload, 8), Part("ball_detector", source.Owner, 0)]));
        // The physics scene owns the aperture the synthetic node routes, allocated at the document's next identity.
        var aperture = new PassageSensorDeclaration(new(scene.Physics.NextIdentity), source.Owner, RigidLocalPose.Identity, new(.5f),
            new(.1f), new(0f));
        var passage = source with { Passage = aperture.Id };
        if (kind == ActivationOccurrenceKind.Passage) node = passage;
        var network = kind == ActivationOccurrenceKind.Passage
            ? new ActivationNetwork([node], [])
            : new ActivationNetwork([passage, node], [new(passage.Id, node.Id, PortRole.ActivationIn)]);
        var physics = new PhysicsSceneDeclaration(scene.Physics.Document, scene.Physics.NextIdentity + 1, scene.Physics.Bodies,
            scene.Physics.Colliders, scene.Physics.Materials, scene.Physics.Sensors, scene.Physics.Guides, passageSensors: [aperture],
            targetClassCount: scene.Physics.TargetClassCount);
        ActivationCheckpoint Cross(ActivationCheckpoint prior, uint tick) =>
            ActivationTestTicks.Advance(network, physics, prior, [], new(tick), [],
                [new(aperture.Id, aperture.Frame, payload, Collider(scene, payload), PassageSensorPhase.Fired, tick * 4, 0, new(2), new(tick))]);
        var first = Cross(Clear(network), 1);
        var second = Cross(first, 2);
        Assert.Equal((node.Id, kind, new ActivationTime(4, 0)), Coordinates(Assert.Single(Transitions(first), row => row.Node == node.Id)));
        Assert.Equal(Latch(first, node.Id), Latch(second, node.Id));
        if (kind == ActivationOccurrenceKind.Passage)
            Assert.Equal((node.Id, kind, new ActivationTime(8, 0)), Coordinates(Assert.Single(Transitions(second))));
        else
        {
            Assert.DoesNotContain(Transitions(second), row => row.Node == node.Id);
            Assert.Equal(1u, network.Memory(second.Memory, node.Id).Count);
        }
    }

    private static (ActivationNodeId, ActivationOccurrenceKind, ActivationTime) Coordinates(ActivationTransition row) =>
        (row.Node, row.Occurrence.Kind, row.Occurrence.Time);

    private static void CheckRawDuplicate(ActivationNodeDeclaration node, ActivationOccurrenceKind kind)
    {
        if (kind == ActivationOccurrenceKind.Contact)
        {
            var scene = ActivationTestTicks.ContactScene(node.Owner);
            var contact = ActivationTestTicks.Hit(scene, node.Owner, 1);
            node = node with { Trigger = contact.Id };
            var program = Network(node);
            var clear = Clear(program);
            Assert.Equal("Duplicate contact occurrence batch.", Assert.Throws<ArgumentException>(() =>
                ActivationTestTicks.Advance(program, scene, clear, [contact, contact], new(1), [])).Message);
            var control = new CompiledSignalContact(new(301), node.Owner, node.Id, SignalContactState.Latched);
            var network = new ActivationNetwork([node], [], contacts: [control]);
            var controlStart = Clear(network);
            Assert.False(network.ContactClosed(controlStart.Activations, controlStart.Timers, control.Contact));
            var admitted = ActivationTestTicks.Advance(network, scene, controlStart, [contact], new(1), []);
            Assert.Equal(node.Id, Assert.Single(Transitions(admitted)).Occurrence.Emitter);
            Assert.Equal(new GpuEventSourceId(contact.Id.Value), Latch(admitted, node.Id).Occurrence.Cause.Source);
            Assert.True(network.ContactClosed(admitted.Activations, admitted.Timers, control.Contact));
        }
        if (kind == ActivationOccurrenceKind.Orientation)
        {
            var scene = CompiledSceneFixture.Compile(Bench([PlacedParts.Domino(node.Owner, 0, 2, 0, 0, 0, 0, 1)]));
            var sensor = Assert.Single(scene.Physics.OrientationSensors.ToArray());
            var program = Network(node with { Sensor = sensor.Id });
            var clear = Clear(program);
            var turned = new OrientationSensorRead(sensor.Id, node.Owner, Collider(scene, node.Owner), OrientationSensorPhase.Fired, 1, 0);
            Assert.Equal("Duplicate orientation occurrence batch.", Assert.Throws<ArgumentException>(() =>
                ActivationTestTicks.Advance(program, scene.Physics, clear, [], new(1), [turned, turned])).Message);
            var admitted = ActivationTestTicks.Advance(program, scene.Physics, clear, [], new(1), [turned]);
            Assert.Equal(node.Id, Assert.Single(Transitions(admitted)).Occurrence.Emitter);
            Assert.Equal(new GpuEventSourceId(turned.Id.Value), Latch(admitted, node.Id).Occurrence.Cause.Source);
        }
    }

    private sealed record UnsupportedDescriptor(SignalNodeId Id) : SignalNodeDescriptor(Id);

    private static ActivationTransition[] Transitions(ActivationCheckpoint state) =>
        Enumerable.Range(0, state.Transitions.Count).Select(index => state.Transitions[index]).ToArray();

    private static ActivationLatch Latch(ActivationCheckpoint state, ActivationNodeId id) =>
        Enumerable.Range(0, state.Activations.Count).Select(index => state.Activations[index]).Single(row => row.Node == id);

    private static ActivationOccurrence Occurrence(ActivationNodeDeclaration node, ActivationOccurrenceKind kind, uint ordinal)
    {
        var time = new ActivationTime(ordinal, 0);
        var cause = kind == ActivationOccurrenceKind.OscillatorTick
            ? new ActivationCause(new(node.Id.Value), node.Owner, default, time, default, ActivationCauseKind.Node)
            : new ActivationCause(new(80), new(75), new(81), time, new(2f), ActivationCauseKind.Physical);
        return new(kind, node.Id, time, cause);
    }

    private static ActivationNodeDeclaration Node(ActivationNodeKind kind, ulong id = 31) =>
        new(new(id), Owner, kind,
            kind == ActivationNodeKind.ContactSource ? new(id + 10) : default,
            DurationTicks: kind == ActivationNodeKind.Timer ? 1u : 0u,
            Sensor: kind == ActivationNodeKind.OrientationSource ? new(id + 10) : default,
            Passage: kind == ActivationNodeKind.PassageSource ? new(id + 10) : default,
            TargetCount: kind == ActivationNodeKind.PulseCount ? 1u : 0u,
            IntervalTicks: kind == ActivationNodeKind.Oscillator ? 1u : 0u,
            Supply: kind is ActivationNodeKind.Oscillator or ActivationNodeKind.Edge ? new(id + 10) : default,
            RequestTarget: kind == ActivationNodeKind.PhysicalRequest ? PhysicalRequestTarget.ForRetention(new(120)) : default,
            RequestOperation: kind == ActivationNodeKind.PhysicalRequest ? PhysicalRequestOperation.Release : null,
            Integrity: kind == ActivationNodeKind.IntegritySource ? new(id + 10) : default,
            Threshold: kind == ActivationNodeKind.Threshold ? Load(id + 10) : null,
            Edge: kind == ActivationNodeKind.Edge ? EdgePolarity.Both : null,
            Operation: kind == ActivationNodeKind.Boolean ? LogicGateOperation.And : null,
            InputCount: kind == ActivationNodeKind.Boolean ? 2 : 0);

    private static ThresholdDeclaration Load(ulong sensor) =>
        new(ScalarObservation.ContactLoad(new(sensor)), ThresholdSense.AtOrAbove, 1f, 1f, null, 0, 12, null);

    private static ActivationNetwork Network(ActivationNodeDeclaration node)
    {
        if (node.Kind != ActivationNodeKind.Level) return new([node], []);
        var source = Node(ActivationNodeKind.Memory, 99);
        return new([node, source], [new(source.Id, node.Id, PortRole.ActivationIn)]);
    }

    private static WorkshopGenericInstance Part(string id, GpuBodyId owner, float x, float y = 3) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new(id), owner, x, y, 0, 0, 0, 0, 1);

    private static WorkshopConnection Link(GpuBodyId source, GpuBodyId target, PortId input = default) =>
        new(source, new PortId("ActivationOut"), target, input == default ? new PortId("ActivationIn") : input, WorkshopConnectionDomain.Activation);

    private static WorkshopConstruction Bench(IWorkshopInstance[] parts, WorkshopConnections? links = null) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(parts), Connections: links ?? WorkshopConnections.Empty);

    [Theory]
    [InlineData(SimulationEventKind.None, SimulationDomain.None, false, "lamp")]
    [InlineData(SimulationEventKind.Impact, SimulationDomain.Mechanical, false, "bumper")]
    [InlineData(SimulationEventKind.Passage, SimulationDomain.Mechanical, true, "ball_detector")]
    [InlineData(SimulationEventKind.ThresholdReached, SimulationDomain.Signal, true, "counter")]
    [InlineData(SimulationEventKind.MemoryChanged, SimulationDomain.Signal, true, "latch")]
    [InlineData(SimulationEventKind.LevelChanged, SimulationDomain.Signal, true, "pressure_plate")]
    [InlineData(SimulationEventKind.Captured, SimulationDomain.Mechanical, false, "basket")]
    [InlineData(SimulationEventKind.ElectricalPowered, SimulationDomain.Electrical, false, "battery")]
    [InlineData(SimulationEventKind.TriggerActivated, SimulationDomain.Signal, true, "clock")]
    [InlineData(SimulationEventKind.FiniteWorkReleased, SimulationDomain.Mechanical, false, "cannon")]
    [InlineData(SimulationEventKind.IntegrityBroken, SimulationDomain.Mechanical, false, "balloon")]
    [InlineData(SimulationEventKind.CoordinateTravelReached, SimulationDomain.Mechanical, false, "windmill")]
    public async Task EventKindAdmitsOnlyItsDeclaredAndRingPayload(SimulationEventKind kind, SimulationDomain domain, bool signal, string package)
    {
        var entry = TestBundle.Entry(new(package));
        var kinds = Assert.Single(entry.Events.Where(row => row.Kind == kind).DefaultIfEmpty(new(kind)));
        Assert.Equal(signal, SimulationEvents.SignalSource(kind));
        if (kind == SimulationEventKind.None)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SimulationEvents.Domain(kind));
            var refused = BundleValidator.Validate([new("events", entry with { Events = [kinds] })]);
            Assert.Contains(refused, error => error.Code == BundleErrorCode.UndefinedEnum && error.Detail.Contains("Events[0].Kind:", StringComparison.Ordinal));
            Assert.Throws<ArgumentOutOfRangeException>(() => Record(kind).Validate());
            return;
        }

        Assert.Equal(domain, SimulationEvents.Domain(kind));
        Assert.Contains(kinds, entry.Events);
        Assert.Equal(signal, kinds.SignalNode.HasValue);
        Assert.Empty(BundleValidator.Validate([new(package, entry)]));
        if (signal)
        {
            var node = Assert.Single(entry.Signal!.Nodes, row => row.Id == kinds.SignalNode);
            Assert.True(SignalObservationRules.Emits(node.Kind,
                node is SignalTimerDescriptor timer ? timer.ElapsedSignal : TimerElapsedSignal.None, kind));
            Assert.False(SignalObservationRules.Emits(SignalNodeKind.Indicator, TimerElapsedSignal.None, kind));
            var invalid = BundleValidator.Validate([new(package, entry with { Events = [kinds with { SignalNode = new("foreign") }] })]);
            Assert.Contains(invalid, error => error.Detail.EndsWith(".Signal.Event.Source", StringComparison.Ordinal));
        }
        if (kind is SimulationEventKind.FiniteWorkReleased or SimulationEventKind.IntegrityBroken)
        {
            var finite = kind == SimulationEventKind.FiniteWorkReleased;
            var mechanical = entry.Mechanical!;
            var missing = finite ? mechanical with { FiniteWorkActuators = null! } : mechanical with { IntegrityObservers = null! };
            var missingErrors = BundleValidator.Validate([new(package, entry with { Mechanical = missing })]);
            var field = finite ? "FiniteWork" : "Integrity";
            Assert.Contains(missingErrors, error => error.Code == BundleErrorCode.OutOfRange &&
                error.Detail.StartsWith($"{package}.Events[0].{field}:", StringComparison.Ordinal));
        }
        CheckEventSelector(entry, kinds);
        var wrong = kinds with { FiniteWork = new(999), Integrity = new(999), CoordinateTravel = new(999), Touch = new(999) };
        var fields = BundleValidator.Validate([new(package, entry with { Events = [wrong] })])
            .Where(error => error.Detail.Contains("Events[0].", StringComparison.Ordinal))
            .Select(error => error.Detail.Split(':')[0].Split('.')[^1]).ToArray();
        Assert.Collection(fields, field => Assert.Equal("FiniteWork", field), field => Assert.Equal("Integrity", field),
            field => Assert.Equal("CoordinateTravel", field), field => Assert.Equal("Touch", field));

        var value = Record(kind);
        var bytes = new byte[EventRingBuffer.SlotBytes];
        value.Write(bytes);
        var decoded = SimulationEventRecord.Read(bytes);
        Assert.Equal(value, decoded);
        Assert.Equal(domain, decoded.Domain);
        var invalidRecord = kind switch
        {
            SimulationEventKind.FiniteWorkReleased => value with { Other = 0 },
            SimulationEventKind.IntegrityBroken => value with { Magnitude = 1 },
            SimulationEventKind.CoordinateTravelReached => value with { Count = 2 },
            _ => value with { Source = default }
        };
        invalidRecord.Write(bytes);
        Assert.Throws<ArgumentException>(() => SimulationEventRecord.Read(bytes));
        if (kind is SimulationEventKind.IntegrityBroken or SimulationEventKind.CoordinateTravelReached)
        {
            // An integrity occurrence must name its striking body; a coordinate travel occurrence names none.
            (value with { Other = kind == SimulationEventKind.IntegrityBroken ? 0ul : 92ul }).Write(bytes);
            var reason = kind == SimulationEventKind.IntegrityBroken
                ? "Invalid integrity occurrence event." : "Invalid coordinate travel occurrence event.";
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() => SimulationEventRecord.Read(bytes)).Message);
        }
        if (kind is SimulationEventKind.FiniteWorkReleased or SimulationEventKind.IntegrityBroken)
            await CheckCueOwnership(kind);
    }

    private static void CheckEventSelector(BundleEntry entry, EventDescriptor declared)
    {
        (EventDescriptor Absent, EventDescriptor Foreign, string Field) fields;
        switch (declared.Kind)
        {
            case SimulationEventKind.FiniteWorkReleased:
                Assert.Equal(Assert.Single(entry.Mechanical!.FiniteWorkActuators).Id, declared.FiniteWork);
                fields = (declared with { FiniteWork = null }, declared with { FiniteWork = new(999) }, "FiniteWork");
                break;
            case SimulationEventKind.IntegrityBroken:
                Assert.Equal(Assert.Single(entry.Mechanical!.IntegrityObservers).Id, declared.Integrity);
                fields = (declared with { Integrity = null }, declared with { Integrity = new(999) }, "Integrity");
                break;
            case SimulationEventKind.CoordinateTravelReached:
                Assert.Equal(Assert.Single(entry.Mechanical!.CoordinateTravelObservers).Id, declared.CoordinateTravel);
                fields = (declared with { CoordinateTravel = null }, declared with { CoordinateTravel = new(999) }, "CoordinateTravel");
                break;
            default:
                return;
        }
        foreach (var invalid in new[] { fields.Absent, fields.Foreign })
        {
            var diagnostics = BundleValidator.Validate([new(entry.Metadata.Id, entry with { Events = [invalid] })]);
            var found = Assert.Single(diagnostics, error => error.Detail.StartsWith(
                $"{entry.Metadata.Id}.Events[0].{fields.Field}:", StringComparison.Ordinal));
            Assert.Equal(BundleErrorCode.OutOfRange, found.Code);
        }
    }

    private static async Task CheckCueOwnership(SimulationEventKind kind)
    {
        var finite = kind == SimulationEventKind.FiniteWorkReleased;
        var sibling = new GpuBodyId(42);
        var part = finite ? "cannon" : "balloon";
        var bench = Bench(finite ? [Part(part, Owner, 0), Part(part, sibling, 6), Part("ball", new(43), 0, 5)] :
            [Part(part, Owner, 0), Part(part, sibling, 6)]);
        await using var host = await WorkshopIntegrationHarness.Initialized(bench.Settings);
        var entry = DeclaredPhysics.Of(new(part));
        var integrityCue = new PresentationBinding("Envelope", PresentationProperty.LocalX, PresentationDriver.Event, PresentationValueMapping.Identity,
            0f, 1f, PresentationCurve.SmoothStep, 1f, PresentationOverlap.Replace, 0f,
            Event: SimulationEventKind.IntegrityBroken, Integrity: new(1));
        using var scope = DeclaredPhysics.Scoped([finite ? entry : entry with
            { Presentation = entry.Presentation with { Bindings = [.. entry.Presentation.Bindings, integrityCue] } }]);
        await host.Require(WorkshopCommandKind.Construct, bench);
        await host.Run();
        var scene = host.Simulation.Scene;
        var world = host.Schedule.World;
        var track = Assert.Single(scene.Presentation, row => row.Owner == Owner && row.Declaration.Event == kind);
        var other = Assert.Single(scene.Presentation, row => row.Owner == sibling && row.Declaration.Event == kind);
        var source = finite ? track.FiniteWork.Value : track.Integrity.Value;
        var valid = Record(kind) with { Source = new(source), Other = 43UL };
        var evaluator = new WorkshopDeclaredPresentation(new AnimationServices(), scene, host.Latest);
        (float Own, float Sibling) ReadAt(ulong ordinal)
        {
            var samples = evaluator.Advance(new PhysicalTime(ordinal));
            return (Assert.Single(samples, row => row.Target == track.Target && row.Binding == track.Binding).Value.Number,
                Assert.Single(samples, row => row.Target == other.Target && row.Binding == other.Binding).Value.Number);
        }
        var initial = ReadAt(0);
        var foreign = valid with { Sequence = 2, Source = new(ulong.MaxValue) };
        var refusal = Assert.Throws<ArgumentException>(() =>
            evaluator.AcceptEvents(new(world.WorldGeneration.Value, 0, [valid, foreign]), world));
        Assert.Equal(finite ? "Finite-work event source is absent from this installation." :
            "Integrity event source is absent from this installation.", refusal.Message);
        var visibleTime = valid.Ordinal + (finite ? 48UL : 120UL);
        Assert.Equal(initial, ReadAt(visibleTime));
        evaluator.AcceptEvents(new(world.WorldGeneration.Value, 0, [valid]), world);
        var changed = ReadAt(visibleTime);
        // A visibly meaningful part of the authored recoil or envelope stroke has run.
        Assert.True(finite ? initial.Own - changed.Own > .04f : changed.Own - initial.Own > .1f);
        Assert.Equal(initial.Sibling, changed.Sibling);
        Assert.Equal("An event record was delivered twice.", Assert.Throws<ArgumentException>(() =>
            evaluator.AcceptEvents(new(world.WorldGeneration.Value, 0, [valid]), world)).Message);

        if (!finite) return;
        var actuator = scene.Physics.FiniteWorkActuators.ToArray().Single(row => row.Id == track.FiniteWork);
        var foreignStore = scene.Physics.FiniteWorkActuators.ToArray().Single(row => row.Id == other.FiniteWork).Store;
        Assert.NotEqual(actuator.Store, foreignStore);
        var bindings = scene.Presentation.Select(row => row.Target == track.Target && row.Binding == track.Binding
            ? row with { Store = foreignStore } : row).ToArray();
        Assert.Throws<ArgumentException>(() => new WorkshopCompiledScene(scene.Identity, scene.Revision, scene.Settings,
            scene.Physics, scene.Activation, bindings, scene.Owners, scene.RunControls, scene.MechanicalLinks));
    }

    [Fact]
    public async Task PassageCountsUseOccurrencePhaseBeforeBodyTie()
    {
        var low = new GpuBodyId(42);
        var high = new GpuBodyId(43);
        await using var host = await WorkshopIntegrationHarness.Running(Bench(
            [Part("ball_detector", Owner, 0), Part("ball", low, -3, 4), Part("ball", high, 3, 4)]));
        var scene = host.Simulation.Scene;
        var aperture = Assert.Single(scene.Physics.PassageSensors.ToArray());
        var source = Assert.Single(scene.Activation.Nodes.ToArray(), node => node.Owner == Owner).Id;
        var producer = EventRecordProducer.Compile(scene.Physics, scene.Activation,
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var colliders = scene.Physics.Colliders.ToArray();
        PassageSensorRead Cross(GpuBodyId body, float phase, ulong sequence) =>
            new(aperture.Id, Owner, body, colliders.Where(row => row.Body == body && row.Participation == CollisionParticipation.Enabled).MinBy(row => row.Id.Value).Id, PassageSensorPhase.Fired,
                7, phase, new(1), new(sequence));
        void Verify(PassageSensorRead[] observations, GpuBodyId first, float firstPhase, GpuBodyId second, float secondPhase)
        {
            var records = new List<SimulationEventRecord>();
            producer.AppendPassages(records, new(2), observations);
            var bytes = new byte[EventRingBuffer.SlotBytes];
            Assert.Collection(records, row => Check(row, first, firstPhase, 3), row => Check(row, second, secondPhase, 4));
            void Check(SimulationEventRecord row, GpuBodyId body, float phase, uint count)
            {
                (row with { Sequence = count - 2 }).Write(bytes);
                var decoded = SimulationEventRecord.Read(bytes);
                Assert.Equal((SimulationEventKind.Passage, source.Value, body.Value, 7u, phase, count),
                    (decoded.Kind, decoded.Source.Value, decoded.Other, decoded.Ordinal, decoded.Phase, decoded.Count));
            }
        }
        // These are exact interface times for one ordinal; each record's Count is its occurrence's aperture sequence (two earlier
        // passes this Run, so the third and fourth), whatever order the occurrences arrive in.
        Verify([Cross(low, 1024, 4), Cross(high, 256, 3)], high, 256, low, 1024);
        Verify([Cross(high, 256, 4), Cross(low, 256, 3)], low, 256, high, 256);
    }

    private static SimulationEventRecord Record(SimulationEventKind kind) => kind switch
    {
        SimulationEventKind.FiniteWorkReleased => new(1, 2, kind, new(91), 92, 8, 0, 1, 1, 0),
        SimulationEventKind.IntegrityBroken => new(1, 2, kind, new(91), 92, 8, 0, 0, 2, 0),
        SimulationEventKind.CoordinateTravelReached => new(1, 2, kind, new(91), 0, 8, 0, 1, 1, 0),
        _ => new(1, 2, kind, new(91), 92, 8, 0, 1, 0, 0)
    };

    [Theory]
    [InlineData(ActivationNodeKind.ContactSource, "switch", true, false, false, false)]
    [InlineData(ActivationNodeKind.StickyFirstInput, "lamp", false, false, true, false)]
    [InlineData(ActivationNodeKind.Timer, "delay", true, false, true, false)]
    [InlineData(ActivationNodeKind.OrientationSource, "domino", true, false, false, false)]
    [InlineData(ActivationNodeKind.PassageSource, "ball_detector", true, false, false, true)]
    [InlineData(ActivationNodeKind.PulseCount, "counter", true, false, true, true)]
    [InlineData(ActivationNodeKind.Oscillator, "clock", true, false, false, true)]
    [InlineData(ActivationNodeKind.Memory, "latch", true, true, true, false)]
    [InlineData(ActivationNodeKind.Level, "lamp", false, false, true, false)]
    [InlineData(ActivationNodeKind.Threshold, "pressure_plate", true, true, false, true)]
    [InlineData(ActivationNodeKind.PhysicalRequest, "cannon", false, false, true, false)]
    public void NodeEdgesContactAndMemoryFollowDeclaredKind(ActivationNodeKind kind, string package,
        bool emits, bool level, bool takesInput, bool memory)
    {
        var node = Node(kind);
        var pulseSource = Node(ActivationNodeKind.ContactSource, 81);
        var levelSource = Node(ActivationNodeKind.Memory, 82);
        var target = Node(level ? ActivationNodeKind.Level : ActivationNodeKind.StickyFirstInput, 83);
        var edge = new ActivationEdge(node.Id, target.Id, PortRole.ActivationIn);
        var prerequisites = kind == ActivationNodeKind.Level
            ? new[] { new ActivationEdge(levelSource.Id, node.Id, PortRole.ActivationIn) } : [];
        if (emits)
        {
            var network = new ActivationNetwork([node, target, levelSource], [.. prerequisites, edge]);
            Assert.Contains(edge, network.Edges.ToArray());
        }
        else AssertEdgeRefusal([node, target, levelSource], [.. prerequisites, edge]);

        var input = kind == ActivationNodeKind.Memory ? PortRole.SetIn : PortRole.ActivationIn;
        var partner = kind == ActivationNodeKind.Level ? levelSource : pulseSource;
        var incoming = new ActivationEdge(partner.Id, node.Id, input);
        if (takesInput)
        {
            var network = new ActivationNetwork([node, partner], [incoming]);
            Assert.Equal(incoming, Assert.Single(network.Edges.ToArray()));
        }
        else AssertEdgeRefusal([node, partner], [incoming]);
        var wrongRole = incoming with { Input = input == PortRole.SetIn ? PortRole.ActivationIn : PortRole.SetIn };
        AssertEdgeRefusal([node, partner], [wrongRole]);
        var other = kind == ActivationNodeKind.Level ? pulseSource : levelSource;
        AssertEdgeRefusal([node, other], [incoming with { Source = other.Id }]);
        if (kind == ActivationNodeKind.Level)
        {
            var second = Node(ActivationNodeKind.Threshold, 84);
            Assert.Equal("A level input takes exactly one source.", Assert.Throws<SignalTopologyException>(() =>
                new ActivationNetwork([node, partner, second], [incoming, incoming with { Source = second.Id }])).Message);
        }

        foreach (var state in new[] { SignalContactState.Latched, SignalContactState.TimerCounting, SignalContactState.Asserted })
            CheckContactState(node, TestBundle.Entry(new(package)), state, prerequisites, levelSource);
        CheckMemory(node, memory);
    }

    private static void AssertEdgeRefusal(ActivationNodeDeclaration[] nodes, ActivationEdge[] edges) =>
        Assert.Equal("Unsupported activation edge.", Assert.Throws<ArgumentException>(() => new ActivationNetwork(nodes, edges)).Message);

    private static void CheckContactState(ActivationNodeDeclaration node, BundleEntry entry, SignalContactState state,
        ActivationEdge[] prerequisites, ActivationNodeDeclaration level)
    {
        var kind = node.Kind;
        var expected = state switch
        {
            SignalContactState.TimerCounting => kind == ActivationNodeKind.Timer,
            SignalContactState.Asserted => kind is ActivationNodeKind.Threshold or ActivationNodeKind.StickyFirstInput or ActivationNodeKind.Level,
            _ => kind is ActivationNodeKind.ContactSource or ActivationNodeKind.PulseCount or ActivationNodeKind.Memory or
                ActivationNodeKind.OrientationSource or ActivationNodeKind.PassageSource
        };
        var contact = new CompiledSignalContact(new(301), node.Owner, node.Id, state);
        if (expected)
            Assert.Equal(contact, Assert.Single(new ActivationNetwork([node, level], prerequisites, contacts: [contact]).Contacts));
        else
            Assert.Equal("Declared contact must own an admitted activation state.", Assert.Throws<ArgumentException>(() =>
                new ActivationNetwork([node, level], prerequisites, contacts: [contact])).Message);
        var foreign = contact with { Owner = new(999) };
        Assert.Equal("Declared contact must own an admitted activation state.", Assert.Throws<ArgumentException>(() =>
            new ActivationNetwork([node, level], prerequisites, contacts: [foreign])).Message);

        var timer = TestBundle.Entry(new("hold_timer"));
        var electrical = timer.Electrical!;
        var graph = electrical.SupplyGraph!;
        var descriptor = Assert.Single(entry.Signal!.Nodes);
        var controls = graph.Nodes.Select(row => row is SupplyContactDescriptor control
            ? control with { Control = new SignalStateContactControl(descriptor.Id, state) } : row).ToArray();
        var fixture = entry with { Electrical = electrical with { SupplyGraph = graph with { Nodes = controls } } };
        var errors = BundleValidator.Validate([new(entry.Metadata.Id, fixture)]);
        Assert.Equal(!expected, errors.Any(error => error.Detail.EndsWith(".Signal.Contact.Control", StringComparison.Ordinal)));
    }

    private static void CheckMemory(ActivationNodeDeclaration node, bool expected)
    {

        var row = ActivationMemory.Clear(node);
        if (!expected)
        {
            Assert.Equal("Invalid activation memory.", Assert.Throws<ArgumentException>(row.Validate).Message);
            return;
        }
        row.Validate();
        const string foreign = "Activation memory holds a field its node does not keep.";
        switch (node.Kind)
        {
            case ActivationNodeKind.PulseCount:
                (row with { Count = 2, Last = new(3, 0) }).Validate();
                Assert.Equal(foreign, Assert.Throws<ArgumentException>(() =>
                    (row with { DueTick = 1 }).Validate()).Message);
                break;
            case ActivationNodeKind.Oscillator:
                (row with { Count = 2, Phase = OscillatorPhase.Running, DueTick = 7 }).Validate();
                Assert.Equal("An oscillator's memory is Running exactly while it has a due tick.", Assert.Throws<ArgumentException>(() =>
                    (row with { Phase = OscillatorPhase.Running }).Validate()).Message);
                break;
            case ActivationNodeKind.PassageSource:
                var passage = Occurrence(node, ActivationOccurrenceKind.Passage, 2);
                (row with { Dispatched = passage, PassageSequence = new(1) }).Validate();
                Assert.Equal("A source's latest pulse and its number must be present together.", Assert.Throws<ArgumentException>(() =>
                    (row with { Dispatched = passage }).Validate()).Message);
                break;
            case ActivationNodeKind.Threshold:
                (row with { DueTick = 7, Previous = true }).Validate();
                Assert.Equal(foreign, Assert.Throws<ArgumentException>(() =>
                    (row with { Count = 1 }).Validate()).Message);
                break;
        }
    }

    [Theory]
    [InlineData(ActivationOccurrenceKind.Contact, "switch")]
    [InlineData(ActivationOccurrenceKind.TimerElapsed, "delay")]
    [InlineData(ActivationOccurrenceKind.Orientation, "domino")]
    [InlineData(ActivationOccurrenceKind.Passage, "ball_detector")]
    [InlineData(ActivationOccurrenceKind.ThresholdReached, "counter")]
    [InlineData(ActivationOccurrenceKind.OscillatorTick, "clock")]
    [InlineData(ActivationOccurrenceKind.LevelCrossed, "pressure_plate")]
    public async Task CommittedOccurrencePreservesEmitterProvenanceAndTime(ActivationOccurrenceKind kind, string package)
    {
        var payload = new GpuBodyId(54);
        var button = new GpuBodyId(55);
        IWorkshopInstance source = kind == ActivationOccurrenceKind.ThresholdReached
            ? PlacedParts.Counter(Owner, 0, 3, 0, 0, 0, 0, 1, 1) : Part(package, Owner, 0);
        var parts = new List<IWorkshopInstance> { source, Part("ball", payload, 8), Part("switch", button, -8) };
        if (kind == ActivationOccurrenceKind.Passage) parts.Add(Part("ball_detector", new(61), -12));
        if (kind == ActivationOccurrenceKind.Contact) parts.Add(Part("clock", new(62), -12));
        WorkshopConnections? links = null;
        if (kind is ActivationOccurrenceKind.TimerElapsed or ActivationOccurrenceKind.ThresholdReached)
            links = new(Link(button, Owner));
        if (kind == ActivationOccurrenceKind.OscillatorTick)
        {
            var battery = new GpuBodyId(63);
            parts.Add(Part("battery", battery, -16));
            links = new(new WorkshopConnection(battery, new PortId("Supply"), Owner, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical));
        }
        await using var host = await WorkshopIntegrationHarness.Running(Bench(parts.ToArray(), links));
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var nodes = network.Nodes.ToArray();
        var emitter = Assert.Single(nodes, node => node.Owner == Owner);
        var trigger = Assert.Single(nodes, node => node.Owner == button);
        var (checkpoint, tick) = ProduceCommittedOccurrence(scene, emitter, trigger, payload);
        await host.Advance(checked((int)tick.Value));
        var frame = host.Latest with { Read = host.Committed with
            { Activations = checkpoint.Activations, Timers = checkpoint.Timers, Memory = checkpoint.Memory } };
        var occurrence = Latch(checkpoint, emitter.Id).Occurrence;
        Assert.Equal((kind, emitter.Id), (occurrence.Kind, occurrence.Emitter));
        WorkshopMessages.ValidatePresentationOwners(frame.Read, scene);
        var decoded = WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(frame));
        Assert.Equal(occurrence, Enumerable.Range(0, decoded.Read.Activations.Count).Select(index => decoded.Read.Activations[index])
            .Single(row => row.Node == emitter.Id).Occurrence);

        WorkshopRead Change(ActivationOccurrence changed) => frame.Read with
        {
            Activations = ChangeLatch(frame.Read.Activations, emitter, ActivationLatch.From(emitter, changed))
        };
        var cause = occurrence.Cause;
        if (kind is ActivationOccurrenceKind.Contact or ActivationOccurrenceKind.Orientation or ActivationOccurrenceKind.Passage)
        {
            var malformed = frame with { Read = Change(occurrence with { Cause = cause with { Body = new(ulong.MaxValue) } }) };
            Assert.Equal("Activation event does not belong to a running physical world.",
                Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeResponse(malformed)).Message);
        }
        void Refuse(ActivationOccurrence invalid, string reason) => Assert.Equal(reason,
            Assert.Throws<ArgumentException>(() => WorkshopMessages.ValidatePresentationOwners(Change(invalid), scene)).Message);
        Refuse(occurrence with { Emitter = new(ulong.MaxValue) }, "Foreign activation emitter.");
        var wrongKind = nodes.First(node => node.Kind != emitter.Kind);
        Refuse(occurrence with { Emitter = wrongKind.Id }, "Foreign activation emitter.");
        if (kind == ActivationOccurrenceKind.Passage)
        {
            var otherAperture = Assert.Single(scene.Physics.PassageSensors.ToArray(), aperture => aperture.Id != emitter.Passage);
            Refuse(occurrence with { Cause = cause with { Source = new(otherAperture.Id.Value) } },
                "Activation cause differs from the declared passage sensor.");
        }
        if (kind == ActivationOccurrenceKind.LevelCrossed)
        {
            // A threshold originates its own crossing, so a physical contact cannot be its cause.
            var foreign = new ActivationCause(new(trigger.Trigger.Value), payload, Collider(scene, trigger.Owner),
                occurrence.Time, new(16), ActivationCauseKind.Physical);
            Refuse(occurrence with { Cause = foreign }, "Scheduled node output has physical provenance.");
        }
        if (kind == ActivationOccurrenceKind.TimerElapsed)
        {
            var ready = frame.Read with { Timers = network.ClearTimers() };
            Assert.Equal("Timer read differs from its declaration, input or deadline.", Assert.Throws<ArgumentException>(() =>
                WorkshopMessages.ValidatePresentationOwners(ready, scene)).Message);
            var early = new ActivationTime(occurrence.Time.Ordinal - network.Substeps, 0);
            Refuse(occurrence with { Time = early }, "Timer completion output changed.");
        }
        var future = ActivationTime.Boundary(new(tick.Value + 1), network.Substeps);
        Refuse(occurrence with { Time = future, Cause = cause with { Time = future } }, "Future activation read.");
        Refuse(occurrence with { Cause = cause with { Source = new(ulong.MaxValue) } }, cause.Kind == ActivationCauseKind.Node
            ? "Activation cause names no originating node." : "Activation cause names no declared source.");
    }

    private static (ActivationCheckpoint State, SimulationTick Tick) ProduceCommittedOccurrence(ICompiledScene scene,
        ActivationNodeDeclaration node, ActivationNodeDeclaration trigger, GpuBodyId payload)
    {
        var network = scene.Activation;
        var clear = Clear(network);
        var first = new SimulationTick(1);
        var boundary = network.Substeps;
        ActivationCheckpoint Advance(ActivationCheckpoint prior, SimulationTick tick, ContactTriggerRead[]? hits = null,
            OrientationSensorRead[]? turns = null, PassageSensorRead[]? passes = null, bool powered = false,
            ObservationRead[]? observed = null) => ActivationTestTicks.Advance(network, scene.Physics, prior, hits ?? [],
                tick, turns ?? [], passes ?? [], ActivationTestTicks.Supply(network, powered), observed ?? []);
        switch (node.Kind)
        {
            case ActivationNodeKind.ContactSource:
                return (Advance(clear, first, hits: [ContactHit(scene, node, payload, boundary)]), first);
            case ActivationNodeKind.OrientationSource:
                var turned = Assert.Single(scene.Physics.OrientationSensors.ToArray(), row => row.Id == node.Sensor);
                return (Advance(clear, first, turns:
                    [new(node.Sensor, turned.Body, Collider(scene, turned.Body),OrientationSensorPhase.Fired, boundary, 0)]), first);
            case ActivationNodeKind.PassageSource:
                var aperture = Assert.Single(scene.Physics.PassageSensors.ToArray(), row => row.Id == node.Passage);
                return (Advance(clear, first, passes:
                    [new(aperture.Id, aperture.Frame, payload, Collider(scene, payload), PassageSensorPhase.Fired, boundary, 0, new(2), new(1))]), first);
            case ActivationNodeKind.Oscillator:
                var running = Advance(clear, first, powered: true);
                var pulse = new SimulationTick(node.IntervalTicks);
                return (pulse == first ? running : Advance(running, pulse, powered: true), pulse);
            case ActivationNodeKind.Threshold:
                return (Advance(clear, first, observed: [new(node.Id, 2f)]), first);
            case ActivationNodeKind.PulseCount:
                return (Advance(clear, first, hits: [ContactHit(scene, trigger, payload, boundary)]), first);
            case ActivationNodeKind.Timer:
                var counting = Advance(clear, first, hits: [ContactHit(scene, trigger, payload, boundary)]);
                var due = new SimulationTick(counting.Timers[0].DueTick);
                return (Advance(counting, due), due);
            default:
                throw new ArgumentOutOfRangeException(nameof(node));
        }
    }

    [Fact]
    public async Task CommittedIndicatorRejectsAValidOccurrenceFromItsUnwiredSibling()
    {
        GpuBodyId first = new(41), later = new(42), unwired = new(43), lamp = new(44), ball = new(45),
            latch = new(46), follower = new(47), hold = new(48);
        var bench = Bench([Part("switch", first, 0), Part("switch", later, 4), Part("switch", unwired, 8), Part("lamp", lamp, -4),
            Part("ball", ball, 12), Part("latch", latch, -8), Part("lamp", follower, -12), Part("hold_timer", hold, -16)],
            new(Link(first, lamp), Link(later, lamp), Link(first, latch, new PortId("SetIn")), Link(latch, follower), Link(first, hold)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        await host.Advance(1);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var nodes = network.Nodes.ToArray();
        ActivationNodeDeclaration NodeFor(GpuBodyId owner) => Assert.Single(nodes, node => node.Owner == owner);
        var clear = Clear(network);
        var triggered = ActivationTestTicks.Advance(network, scene.Physics, clear,
            [ContactHit(scene, NodeFor(unwired), ball, 3), ContactHit(scene, NodeFor(later), ball, 2), ContactHit(scene, NodeFor(first), ball, 1)],
            new(1), []);
        var lampNode = NodeFor(lamp);
        const string wrongRoute = "Activation target differs from its routed source.";

        await host.Advance(1);
        var held = Deliver(scene, triggered, new(2));
        var earliest = Latch(held, NodeFor(first).Id).Occurrence;
        Assert.Equal(earliest, Latch(held, NodeFor(lamp).Id).Occurrence);
        Assert.Equal(earliest, Latch(held, NodeFor(latch).Id).Occurrence);
        Assert.Equal(earliest, Latch(held, NodeFor(follower).Id).Occurrence);
        var incumbent = host.Latest;
        var presentation = new WorkshopDeclaredPresentation(new AnimationServices(), scene, incumbent);
        WorkshopResponse Update(PhysicsActivationRead read) => incumbent with
        {
            Publication = new(incumbent.Publication.Value + 1),
            Read = incumbent.Read with { Activations = read, Timers = held.Timers, Memory = held.Memory }
        };
        void Refuse(PhysicsActivationRead read, string reason)
        {
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() => presentation.Accept(Update(read))).Message);
            Assert.Equal(incumbent, presentation.Endpoint);
        }
        var unrelated = Latch(held, NodeFor(unwired).Id).Occurrence;
        Refuse(ChangeLatch(held.Activations, lampNode, ActivationLatch.From(lampNode, unrelated)), wrongRoute);
        Refuse(ChangeLatch(held.Activations, NodeFor(follower), ActivationLatch.Clear(NodeFor(follower))), wrongRoute);
        Refuse(ChangeLatch(held.Activations, NodeFor(first), ActivationLatch.Clear(NodeFor(first))), wrongRoute);
        var silent = new ActivationOccurrence(ActivationOccurrenceKind.TimerElapsed, NodeFor(hold).Id, new(8, 0), earliest.Cause);
        Refuse(ChangeLatch(held.Activations, NodeFor(hold), ActivationLatch.From(NodeFor(hold), silent)), "Silent timer retained an output.");
        presentation.Accept(Update(held.Activations));
        Assert.Equal(earliest, Enumerable.Range(0, presentation.Endpoint.Read.Activations.Count)
            .Select(i => presentation.Endpoint.Read.Activations[i]).Single(row => row.Owner == lamp).Occurrence);
    }

    /// <summary>A contact and the counter it completes emit at one instant with one cause. Every receiver wired to both takes the lower
    /// emitter identity: an indicator, a delay's input, a memory's Set and a physical request; a counter takes both. Failures excluded:
    /// receivers that disagree on which pulse came first, a winner chosen by wire order, and a pulse dropped as a duplicate.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void PulsesOfOneInstantResolveToTheLowestEmitter(bool counterFirst, bool reversed)
    {
        GpuBodyId button = new(45), counter = new(counterFirst ? 44UL : 46UL), lamp = new(47), delay = new(48), latch = new(49),
            request = new(50), tally = new(51), ball = new(52);
        WorkshopConnection[] links = [Link(button, counter), .. new[] { button, counter }.SelectMany(source => new[]
            { Link(source, lamp), Link(source, delay), Link(source, latch, new PortId("SetIn")), Link(source, request), Link(source, tally) })];
        var bench = Bench([Part("switch", button, 0), PlacedParts.Counter(counter, -4, 3, 0, 0, 0, 0, 1, 1), Part("lamp", lamp, -8),
            Part("delay", delay, -12), Part("latch", latch, -16), Part("wound_spring", request, 8),
            PlacedParts.Counter(tally, 12, 3, 0, 0, 0, 0, 1, 5), Part("ball", ball, 0, 5)],
            new(reversed ? [.. links.Reverse()] : links));
        var scene = CompiledSceneFixture.Compile(bench);
        var network = scene.Activation;
        Assert.Equal(counterFirst, NodeFor(scene, counter).Id.Value < NodeFor(scene, button).Id.Value);
        var produced = Deliver(scene, Clear(network), new(1), ContactHit(scene, NodeFor(scene, button), ball, 4));
        var direct = Latch(produced, NodeFor(scene, button).Id).Occurrence;
        var derived = Latch(produced, NodeFor(scene, counter).Id).Occurrence;
        Assert.Equal((direct.Time, direct.Cause), (derived.Time, derived.Cause));
        var winner = counterFirst ? derived : direct;
        Assert.Equal(winner, Latch(produced, NodeFor(scene, lamp).Id).Occurrence);
        Assert.Equal(winner, TimerFor(produced, NodeFor(scene, delay)).Input);
        Assert.Equal(winner, Latch(produced, NodeFor(scene, latch).Id).Occurrence);
        AssertRelease(PhysicalRequestComposition.Compose(network, produced.Activations), SpringTarget(bench, request), winner);
        Assert.Equal(2u, network.Memory(produced.Memory, NodeFor(scene, tally).Id).Count);
        network.ValidateRead(produced, new(1), network.Substeps, scene.Physics);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task IndependentEqualTimePulsesRetainTheirProducedRoutes(int target)
    {
        GpuBodyId first = new(41), second = new(42), lamp = new(43), timer = new(44), firstBall = new(45), secondBall = new(46), counter = new(47), third = new(48);
        var bench = Bench([Part("switch", first, 0), Part("switch", second, 4), Part("lamp", lamp, -4),
            Part("delay", timer, -8), Part("ball", firstBall, 0, 5), Part("ball", secondBall, 4, 5),
            PlacedParts.Counter(counter, -12, 3, 0, 0, 0, 0, 1, target), Part("switch", third, 8)],
            new(Link(first, lamp), Link(second, lamp), Link(first, timer), Link(second, timer),
                Link(first, counter), Link(second, counter), Link(third, counter)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        await host.Advance(1);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var firstNode = NodeFor(scene, first);
        var secondNode = NodeFor(scene, second);
        var lampNode = NodeFor(scene, lamp);
        var early = ContactHit(scene, firstNode, firstBall, 4);
        var twin = ContactHit(scene, secondNode, secondBall, 4);
        var last = ContactHit(scene, NodeFor(scene, third), secondBall, 4);
        var clear = Clear(network);
        ActivationCheckpoint Deliver(ContactTriggerRead[] hits) =>
            ActivationTestTicks.Advance(network, scene.Physics, clear, hits, new(1), []);
        var ordered = Deliver([early, twin, last]);
        var reversed = Deliver([last, twin, early]);
        var retained = Latch(ordered, lampNode.Id).Occurrence;
        Assert.Equal(retained, Latch(reversed, lampNode.Id).Occurrence);
        Assert.Equal(retained, ordered.Timers[0].Input);
        Assert.Equal(ordered.Timers[0], reversed.Timers[0]);
        var losingSource = Assert.Single(new[] { Latch(ordered, firstNode.Id).Occurrence, Latch(ordered, secondNode.Id).Occurrence },
            occurrence => occurrence != retained);
        Assert.Equal(retained.Time, losingSource.Time);
        Assert.NotEqual(retained.Cause, losingSource.Cause);

        var count = NodeFor(scene, counter);
        var threshold = Latch(reversed, count.Id).Occurrence;
        var crossing = target == 1 ? retained : losingSource;
        Assert.Equal((ActivationOccurrenceKind.ThresholdReached, crossing.Time, crossing.Cause),
            (threshold.Kind, threshold.Time, threshold.Cause));
        Assert.Equal(threshold, Latch(ordered, count.Id).Occurrence);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, reversed));
    }

    [Fact]
    public async Task ASetIsRetainedAndARequestLastsOneTick()
    {
        GpuBodyId switchForSet = new(41), switchForRequest = new(42), latch = new(43), request = new(44),
            firstBall = new(45), secondBall = new(46);
        var bench = Bench([Part("switch", switchForSet, 0), Part("switch", switchForRequest, 4),
            Part("latch", latch, -4), Part("wound_spring", request, -8),
            Part("ball", firstBall, 0, 5), Part("ball", secondBall, 4, 5)],
            new(Link(switchForSet, latch, new PortId("SetIn")), Link(switchForRequest, request)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        await host.Advance(1);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var setSource = NodeFor(scene, switchForSet);
        var requestSource = NodeFor(scene, switchForRequest);
        var setNode = NodeFor(scene, latch);
        var requestNode = NodeFor(scene, request);
        var clear = Clear(network);
        var live = ActivationTestTicks.Advance(network, scene.Physics, clear,
            [ContactHit(scene, setSource, firstBall, 4), ContactHit(scene, requestSource, secondBall, 4)], new(1), []);

        var set = Latch(live, setNode.Id).Occurrence;
        var pulse = Latch(live, requestNode.Id).Occurrence;
        Assert.Equal(pulse, Assert.Single(PhysicalRequestComposition.Compose(network, live.Activations)).Occurrence);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, live));

        await host.Advance(1);
        var next = ActivationTestTicks.Advance(network, scene.Physics, live, [], new(2), []);
        Assert.Equal(set, Latch(next, setNode.Id).Occurrence);
        Assert.Equal(pulse, Latch(next, requestSource.Id).Occurrence);
        Assert.Empty(PhysicalRequestComposition.Compose(network, next.Activations));
        var after = WithCheckpoint(host.Committed, next);
        AssertInstalledRefusals(scene, host.Latest, after);
    }

    [Fact]
    public async Task TwoTimersDueTogetherGiveEveryReceiverTheSamePulse()
    {
        GpuBodyId root = new(41), lower = new(43), higher = new(44), lamp = new(45), request = new(46), ball = new(47), hold = new(51);
        var bench = Bench([Part("switch", root, 0), Part("delay", lower, -4), Part("delay", higher, -8), Part("lamp", lamp, -12),
            Part("wound_spring", request, -16), Part("ball", ball, 0, 5), HoldPart(hold)],
            new(Link(root, higher), Link(root, lower), Link(higher, lamp), Link(lower, lamp),
                Link(higher, request), Link(lower, request), Link(lower, hold), Link(higher, hold)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var counting = Deliver(scene, Clear(network), new(1), ContactHit(scene, NodeFor(scene, root), ball, 4));
        var due = new SimulationTick(TimerFor(counting, NodeFor(scene, higher)).DueTick);
        var schedule = network.AdvanceScheduled(counting, due, scene.Physics);
        Assert.Equal(2, schedule.Deferred.Length);
        var applied = network.ConsumeScheduled(schedule, [], due, [], [], default, []);
        var output = Latch(applied, NodeFor(scene, lower).Id).Occurrence;
        Assert.Equal(Latch(applied, NodeFor(scene, higher).Id).Occurrence.Time, output.Time);
        var holding = TimerFor(applied, NodeFor(scene, hold));
        Assert.Equal(output, holding.Input);
        Assert.Equal(output, Latch(applied, NodeFor(scene, lamp).Id).Occurrence);
        Assert.Equal(output, Latch(applied, NodeFor(scene, request).Id).Occurrence);
        await host.Advance(checked((int)due.Value));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, applied));
        var expired = Deliver(scene, applied, new(holding.DueTick));
        Assert.Equal(ActivationTimerState.Ready(holding.Node), TimerFor(expired, NodeFor(scene, hold)));
    }

    private static PhysicalRequestTarget SpringTarget(WorkshopConstruction bench, GpuBodyId owner) =>
        PhysicalRequestTarget.ForRetention(Assert.Single(bench.Instances.Identities[owner].Retentions).Value);

    private static void AssertRelease(PhysicalRequestInput[] requests, PhysicalRequestTarget target, ActivationOccurrence pulse)
    {
        var request = Assert.Single(requests, row => row.Target == target);
        Assert.Equal(PhysicalRequestOperation.Release, request.Operation);
        Assert.Equal(pulse, request.Occurrence);
    }

    [Fact]
    public async Task HoldFirstContactUsesItsQueueAndLaterRearmIgnoresOldContacts()
    {
        GpuBodyId first = new(41), second = new(42), hold = new(43), firstBall = new(44), secondBall = new(45);
        var bench = Bench([Part("switch", first, 0), Part("switch", second, 4), HoldPart(hold),
            Part("ball", firstBall, 0, 5), Part("ball", secondBall, 4, 5)], new(Link(first, hold), Link(second, hold)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        await host.Advance(1);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var firstNode = NodeFor(scene, first);
        var secondNode = NodeFor(scene, second);
        var early = ContactHit(scene, firstNode, firstBall, 4);
        var other = ContactHit(scene, secondNode, secondBall, 4);
        var joint = Deliver(scene, Clear(network), new(1), other, early);
        Assert.Equal(firstNode.Id, joint.Timers[0].Input.Emitter);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, joint));

        var firstOnly = Deliver(scene, Clear(network), new(1), early);
        var expires = new SimulationTick(firstOnly.Timers[0].DueTick);
        var secondHit = other with { EventOrdinal = ActivationTime.Boundary(expires, network.Substeps).Ordinal };
        var later = Deliver(scene, firstOnly, expires, secondHit);
        Assert.Equal(secondNode.Id, later.Timers[0].Input.Emitter);
        Assert.True(Latch(later, firstNode.Id).Occurrence.Time < later.Timers[0].Input.Time);
        network.ValidateRead(later, expires, network.Substeps, scene.Physics);
        AssertRearmsAtDue(scene, later, default);
    }

    [Fact]
    public async Task AResetClearsAnEarlierSetAndARequestIsSpent()
    {
        GpuBodyId set = new(41), reset = new(42), rival = new(43), latch = new(44), request = new(45), ball = new(46);
        var bench = Bench([Part("switch", set, 0), Part("switch", reset, 4), Part("switch", rival, 8),
            Part("latch", latch, -4), Part("wound_spring", request, -8), Part("ball", ball, 0, 5)],
            new(Link(set, latch, new PortId("SetIn")), Link(rival, latch, new PortId("SetIn")), Link(reset, latch, new PortId("ResetIn")),
                Link(set, request), Link(rival, request)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        await host.Advance(1);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var requestNode = NodeFor(scene, request);
        var latchNode = NodeFor(scene, latch);
        var active = Deliver(scene, Clear(network), new(1),
            ContactHit(scene, NodeFor(scene, rival), ball, 4), ContactHit(scene, NodeFor(scene, set), ball, 4));
        Assert.Equal(NodeFor(scene, set).Id, Latch(active, requestNode.Id).Emitter);
        Assert.Equal(Latch(active, requestNode.Id).Occurrence, Latch(active, latchNode.Id).Occurrence);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, active));

        await host.Advance(1);
        var cleared = Deliver(scene, active, new(2), ContactHit(scene, NodeFor(scene, reset), ball, 8));
        Assert.Equal(ActivationPhase.Clear, Latch(cleared, latchNode.Id).Phase);
        Assert.Equal(ActivationPhase.Clear, Latch(cleared, requestNode.Id).Phase);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, cleared));
    }

    [Fact]
    public async Task ACrossingWithoutItsCountOrFromTheFutureIsRefused()
    {
        GpuBodyId first = new(41), second = new(42), count = new(43), hold = new(44), ball = new(45);
        var bench = Bench([Part("switch", first, 0), Part("switch", second, 4),
            PlacedParts.Counter(count, -4, 3, 0, 0, 0, 0, 1, 2), HoldPart(hold), Part("ball", ball, 0, 5)],
            new(Link(first, count), Link(second, count), Link(count, hold)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        await host.Advance(1);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var produced = Deliver(scene, Clear(network), new(1),
            ContactHit(scene, NodeFor(scene, first), ball, 3), ContactHit(scene, NodeFor(scene, second), ball, 4));
        var row = network.Memory(produced.Memory, NodeFor(scene, count).Id);
        Assert.Equal(2u, row.Count);
        var threshold = produced.Timers[0].Input;
        Assert.Equal(ActivationOccurrenceKind.ThresholdReached, threshold.Kind);
        var unearned = produced with { Memory = new([row with { Count = 1 }]) };
        var future = produced with { Memory = new([row with { Last = ActivationTime.Boundary(new(2), network.Substeps) }]) };
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, produced),
            (WithCheckpoint(host.Committed, unearned), "Pulse-count activation differs from its count."),
            (WithCheckpoint(host.Committed, future), "Future counted input."));
        AssertRearmsAtDue(scene, produced, default);
    }

    [Theory]
    [InlineData(ActivationNodeKind.PulseCount, "Pulse-count activation differs from its count.")]
    [InlineData(ActivationNodeKind.PassageSource, "A source's latest pulse differs from its first.")]
    [InlineData(ActivationNodeKind.Oscillator, "A source's pulse and its number differ.")]
    public async Task AProducerThatEmittedCannotShowAClearLatch(ActivationNodeKind kind, string reason)
    {
        GpuBodyId source = new(41), trigger = new(42), ball = new(43), battery = new(44);
        var producer = kind switch
        {
            ActivationNodeKind.PulseCount => (IWorkshopInstance)PlacedParts.Counter(source, 0, 3, 0, 0, 0, 0, 1, 1),
            ActivationNodeKind.PassageSource => Part("ball_detector", source, 0),
            ActivationNodeKind.Oscillator => Part("clock", source, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var links = kind switch
        {
            ActivationNodeKind.PulseCount => new WorkshopConnections(Link(trigger, source)),
            ActivationNodeKind.Oscillator => new WorkshopConnections(
                new WorkshopConnection(battery, new PortId("Supply"), source, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)),
            _ => WorkshopConnections.Empty
        };
        var bench = Bench([producer, Part("switch", trigger, 4), Part("ball", ball, 8), Part("battery", battery, -4)], links);
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var node = NodeFor(scene, source);
        var (produced, tick) = ProduceCommittedOccurrence(scene, node, NodeFor(scene, trigger), ball);
        Assert.Equal(ActivationPhase.Latched, Latch(produced, node.Id).Phase);
        await host.Advance(checked((int)tick.Value));
        var valid = WithCheckpoint(host.Committed, produced);
        AssertInstalledRefusals(scene, host.Latest, valid,
            (valid with { Activations = ChangeLatch(valid.Activations, node, ActivationLatch.Clear(node)) }, reason));
    }

    [Fact]
    public void LatchingTimerDueRequiresFinishedElapsedSource()
    {
        GpuBodyId button = new(41), first = new(42), second = new(43), ball = new(44), other = new(45);
        var scene = CompiledSceneFixture.Compile(Bench([Part("switch", button, 0), Part("delay", first, -4),
            Part("delay", second, -8), Part("ball", ball, 0, 5), Part("switch", other, 4)],
            new(Link(button, first), Link(first, second))));
        var network = scene.Activation;
        var root = NodeFor(scene, button);
        var sibling = NodeFor(scene, other);
        var started = Deliver(scene, Clear(network), new(1),
            ContactHit(scene, root, ball, 4), ContactHit(scene, sibling, ball, 4));
        var from = NodeFor(scene, first);
        var to = NodeFor(scene, second);
        var counting = Deliver(scene, started, new(TimerFor(started, from).DueTick));
        var input = TimerFor(counting, to).Input;
        Assert.Equal(Latch(counting, from.Id).Occurrence, input);
        var due = new SimulationTick(TimerFor(counting, to).DueTick);
        var at = new SimulationTick(TimerFor(started, from).DueTick);
        var sourceTimer = TimerFor(counting, from);
        void Refuse(ActivationCheckpoint state, string reason) => Assert.Equal(reason, Assert.Throws<ArgumentException>(() =>
            network.ValidateRead(state, at, network.Substeps, scene.Physics)).Message);
        network.ValidateRead(counting, at, network.Substeps, scene.Physics);
        const string differs = "Timer read differs from its declaration, input or deadline.";
        Refuse(ReplaceTimerRow(counting, ActivationTimerState.Ready(from.Id)), differs);
        Refuse(ReplaceTimerRow(counting, sourceTimer with { DueTick = sourceTimer.DueTick + 1 }), differs);
        // The sibling contact fires at the same time but is not wired to the first timer.
        var unrelated = Latch(counting, sibling.Id).Occurrence;
        Assert.Equal((sourceTimer.Input.Kind, sourceTimer.Input.Time), (unrelated.Kind, unrelated.Time));
        Refuse(ReplaceTimerRow(counting, sourceTimer with { Input = unrelated }), differs);
        Refuse(ReplaceTimerRow(counting, sourceTimer with { Input = sourceTimer.Input with { Cause = unrelated.Cause } }),
            "Activation cause differs from the declared contact.");

        var scheduled = network.AdvanceScheduled(counting, due, scene.Physics);
        Assert.Equal(input.Cause, Assert.Single(scheduled.Deferred.ToArray()).Cause);
        var finished = network.ConsumeScheduled(scheduled, [], due, [], [], default, []);
        network.ValidateRead(finished, due, network.Substeps, scene.Physics);
    }


    [Fact]
    public void OrientationDelayRequiresTheSelectedOwnedCollider()
    {
        GpuBodyId body = new(41), delay = new(42), other = new(43);
        var bench = Bench([PlacedParts.Domino(body, 0, 3, 0, 0, 0, 0, 1), Part("delay", delay, 4), Part("ball", other, 20)], new(Link(body, delay)));
        var compiled = CompiledSceneFixture.Compile(bench);
        var (scene, selected, sameBodyAlternate, _) = SceneWithExtraColliders(compiled, body, rotate: true);
        Assert.True(scene.Layout.GetColliderSlot(selected) < scene.Layout.GetColliderSlot(sameBodyAlternate));
        Assert.Equal(CollisionParticipation.Disabled, scene.Colliders[scene.Layout.GetColliderSlot(selected)].Participation);
        var foreignBody = scene.Colliders.ToArray().First(row => row.Body == other).Id;
        Assert.Throws<ArgumentOutOfRangeException>(() => new SensorColliderSelection(ActivationSensor.Contact));
        var profile = new WorkshopGpuProfile(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1));
        var bytes = PhysicsGpuAbi.Admission(scene, new(1), profile);
        var next = new byte[bytes.Length];
        var engine = new WorkshopPhysicsEngine();
        var contacts = PhysicsInteractionSnapshot.Empty;
        var fired = PhysicsGpuAbi.ReadOrientationSensor(bytes, 0);
        ulong ticks = 0;
        while (fired.Phase == OrientationSensorPhase.Armed && ticks < 120)
        {
            contacts = engine.Advance(bytes, next, new([], []), contacts);
            fired = PhysicsGpuAbi.ReadOrientationSensor(next, 0);
            (bytes, next) = (next, bytes);
            ticks++;
        }
        Assert.Equal(OrientationSensorPhase.Fired, fired.Phase);
        Assert.Equal(selected, fired.Collider);

        var network = compiled.Activation;
        var clear = Clear(network);
        var tick = new SimulationTick(ticks);
        var token = network.AdvanceScheduled(clear, tick, scene);
        const string wrongCollider = "Activation cause collider is unowned.";
        foreach (var (bad, reason) in new[] { (fired with { Collider = sameBodyAlternate }, wrongCollider),
            (fired with { Body = other, Collider = foreignBody }, "Activation cause differs from the declared orientation sensor.") })
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() =>
                network.ConsumeScheduled(token, [], tick, [bad], [], default, [])).Message);
        var counting = network.ConsumeScheduled(token, [], tick, [fired], [], default, []);
        var timer = NodeFor(compiled, delay);
        var owner = NodeFor(compiled, body);
        var real = TimerFor(counting, timer);
        var foreign = real.Input with { Cause = real.Input.Cause with { Collider = sameBodyAlternate } };
        var latches = ChangeLatch(counting.Activations, owner, ActivationLatch.From(owner, foreign));
        var malformed = ReplaceTimerRow(counting with { Activations = latches }, real with { Input = foreign });
        var due = new SimulationTick(real.DueTick);
        Assert.Equal(wrongCollider, Assert.Throws<ArgumentException>(() =>
            network.ValidateRead(malformed, tick, network.Substeps, scene)).Message);

        var scheduled = network.AdvanceScheduled(counting, due, scene);
        var done = network.ConsumeScheduled(scheduled, [], due, [fired], [], default, []);
        Assert.Equal(selected, Latch(done, timer.Id).Occurrence.Cause.Collider);
        network.ValidateRead(done, due, network.Substeps, scene);
    }

    [Fact]
    public void PassageDelayRequiresSelectedColliderAndOwnedBoundedCursor()
    {
        GpuBodyId detector = new(41), ball = new(42), delay = new(43);
        var compiled = CompiledSceneFixture.Compile(Bench([Part("ball_detector", detector, 0), Part("ball", ball, -1),
            Part("delay", delay, 4)], new(Link(detector, delay))));
        // The ball starts on the bore axis 0.45 m upstream, beyond its 0.34 m reach plus the 0.02 m clearance, moving at 60 m/s along
        // the detector's +X, so it crosses within the first tick; it is weightless and drag-free so nothing else moves it.
        var frame = compiled.Physics.Bodies.ToArray().Single(row => row.Id == detector);
        var start = WorkshopInput.Position((frame.Cell.X + frame.Local.X) / 16f - .45f);
        var (scene, disabled, selected, alternate) = SceneWithExtraColliders(compiled, ball, rotate: false, launch: row => row with
        {
            Cell = new(start.Cell, frame.Cell.Y, frame.Cell.Z), Local = new(start.Local, frame.Local.Y, frame.Local.Z),
            Velocity = new(60f, 0f, 0f), Gravity = default, LinearDrag = new(0f)
        });
        Assert.True(disabled.Value < selected.Value && selected.Value < alternate.Value);
        Assert.True(scene.Layout.GetColliderSlot(disabled) < scene.Layout.GetColliderSlot(selected));
        var staticCollider = scene.Colliders.ToArray().First(row => row.Body == detector).Id;
        var network = compiled.Activation;
        var cadence = compiled.Settings.Simulation;
        var crossings = new List<PassageSensorRead>();
        new LawWorld(scene, PhysicsGpuAbi.Admission(scene, new(1), new(cadence, PhysicalStepProfile.Canonical480Hz, new(1))), cadence)
            .Step(1, (_, state) => crossings.AddRange(state.Interactions.Passages.Fired));
        var first = Assert.Single(crossings);
        Assert.Equal(selected, first.Collider);
        Assert.NotEqual(disabled, first.Collider);
        // The same ball's second pass, two ticks later, is the aperture's second occurrence.
        var repeat = first with { EventOrdinal = first.EventOrdinal + 2 * network.Substeps, Sequence = new(2) };

        var clear = Clear(network);
        var opening = new SimulationTick(2);
        var token = network.AdvanceScheduled(clear, opening, scene);
        const string unowned = "Activation cause collider is unowned.";
        foreach (var (bad, reason) in new[] { (first with { Collider = disabled }, unowned), (first with { Collider = alternate }, unowned),
            (first with { Body = detector, Collider = staticCollider }, "Activation cause target is not dynamic.") })
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() =>
                network.ConsumeScheduled(token, [], opening, [], [bad], default, [])).Message);
        var counting = network.ConsumeScheduled(token, [], opening, [], [first], default, []);
        var later = new SimulationTick(6);
        var repeated = network.ConsumeScheduled(network.AdvanceScheduled(counting, later, scene), [], later, [], [repeat], default, []);
        var timer = TimerFor(repeated, NodeFor(compiled, delay));
        var due = new SimulationTick(timer.DueTick);
        var cursor = network.Memory(repeated.Memory, NodeFor(compiled, detector).Id);
        Assert.Equal(first.Collider, timer.Input.Cause.Collider);
        Assert.True(cursor.Dispatched.Time > timer.Input.Time);
        var late = ActivationTime.Boundary(new(due.Value + 1), network.Substeps);
        var foreignLatest = cursor.Dispatched with { Cause = cursor.Dispatched.Cause with { Collider = alternate } };
        var futureLatest = cursor.Dispatched with { Time = late, Cause = cursor.Dispatched.Cause with { Time = late } };
        var genuine = network.AdvanceScheduled(repeated, due, scene);
        foreach (var (latest, reason) in new[] { (foreignLatest, "Activation cause collider is unowned."), (futureLatest, "Future activation read.") })
        {
            var memory = new PhysicsMemoryRead([cursor with { Dispatched = latest }]);
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() =>
                network.ValidateRead(repeated with { Memory = memory }, later, network.Substeps, scene)).Message);        }
        var done = network.ConsumeScheduled(genuine, [], due, [], [], default, []);
        Assert.Equal(selected, Latch(done, timer.Node).Occurrence.Cause.Collider);
        network.ValidateRead(done, due, network.Substeps, scene);
    }

    private static (PhysicsSceneDeclaration Scene, GpuColliderId Original, GpuColliderId Next, GpuColliderId Alternate)
        SceneWithExtraColliders(ICompiledScene compiled, GpuBodyId owner, bool rotate,
            Func<RigidBodyDeclaration, RigidBodyDeclaration>? launch = null)
    {
        var original = compiled.Physics;
        var first = original.Colliders.ToArray().First(c => c.Body == owner);
        var next = new GpuColliderId(original.NextIdentity);
        var alternate = new GpuColliderId(original.NextIdentity + 1);
        var bodies = original.Bodies.ToArray();
        var slot = Array.FindIndex(bodies, b => b.Id == owner);
        if (rotate)
            bodies[slot] = bodies[slot] with { AngularVelocity = new(0, 0, 20) };
        if (launch is not null) bodies[slot] = launch(bodies[slot]);
        // Passages ignore the lower disabled colliders. Orientation reads the first owned slot.
        var colliders = original.Colliders.ToArray().Select(c => c.Body == owner
            ? c with { Participation = CollisionParticipation.Disabled } : c);
        var scene = new PhysicsSceneDeclaration(original.Document, original.NextIdentity + 2, bodies,
            [.. colliders, first with { Id = next }, first with { Id = alternate }], original.Materials,
            [], [], orientationSensors: original.OrientationSensors, passageSensors: original.PassageSensors,
            targetClassCount: original.TargetClassCount);
        return (scene, first.Id, next, alternate);
    }

    [Fact]
    public async Task DueAndDeferredTimerWitnessRequireTheEarnedAncestorChain()
    {
        GpuBodyId button = new(41), derivative = new(42), first = new(43), middle = new(44),
            relay = new(45), last = new(46), ball = new(47), sibling = new(48);
        var bench = Bench([Part("switch", button, 0), PlacedParts.Counter(derivative, 4, 3, 0, 0, 0, 0, 1, 1),
            Part("delay", first, -4), PlacedParts.Counter(middle, -8, 3, 0, 0, 0, 0, 1, 1),
            PlacedParts.Counter(relay, -12, 3, 0, 0, 0, 0, 1, 1), Part("delay", last, -16), Part("ball", ball, 0, 5),
            PlacedParts.Counter(sibling, -20, 3, 0, 0, 0, 0, 1, 1)],
            new(Link(button, derivative), Link(button, first), Link(derivative, first), Link(first, middle),
                Link(first, sibling), Link(middle, relay), Link(relay, last)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var source = NodeFor(scene, button);
        var upstream = NodeFor(scene, first);
        var downstream = NodeFor(scene, last);
        var relayNode = NodeFor(scene, relay);
        var middleNode = NodeFor(scene, middle);
        var started = Deliver(scene, Clear(network), new(1), ContactHit(scene, source, ball, network.Substeps));
        var upstreamDue = new SimulationTick(TimerFor(started, upstream).DueTick);
        var produced = Deliver(scene, started, upstreamDue);
        var firstTimer = TimerFor(produced, upstream);
        var loser = Latch(produced, NodeFor(scene, derivative).Id).Occurrence;
        Assert.Equal(Latch(produced, source.Id).Occurrence, firstTimer.Input);
        Assert.Equal((ActivationOccurrenceKind.ThresholdReached, firstTimer.Input.Time, firstTimer.Input.Cause),
            (loser.Kind, loser.Time, loser.Cause));
        var lastTimer = TimerFor(produced, downstream);
        Assert.Equal(Latch(produced, relayNode.Id).Occurrence, lastTimer.Input);
        Assert.Equal(firstTimer.Elapsed(network.Substeps).Cause, lastTimer.Input.Cause);
        var due = new SimulationTick(lastTimer.DueTick);
        var middlePulse = Latch(produced, middleNode.Id).Occurrence;
        var unwiredPulse = Latch(produced, NodeFor(scene, sibling).Id).Occurrence;
        Assert.Equal(middlePulse with { Emitter = unwiredPulse.Emitter }, unwiredPulse);

        var schedule = network.AdvanceScheduled(produced, due, scene.Physics);
        var emitted = Assert.Single(schedule.Deferred.ToArray());
        var finished = network.ConsumeScheduled(schedule, [], due, [], [], default, []);
        Assert.Equal(emitted, Latch(finished, downstream.Id).Occurrence);
        await host.Advance(checked((int)due.Value));
        var valid = WithCheckpoint(host.Committed, finished);
        AssertInstalledRefusals(scene, host.Latest, valid,
            (valid with { Activations = ChangeLatch(finished.Activations, middleNode, ActivationLatch.Clear(middleNode)) },
                "Pulse-count activation differs from its count."),
            (valid with { Activations = ChangeLatch(finished.Activations, middleNode, ActivationLatch.From(middleNode, unwiredPulse)) },
                "Activation does not own its emission."));
    }

    private static ActivationTimerState TimerFor(ActivationCheckpoint checkpoint, ActivationNodeDeclaration node) =>
        Assert.Single(Enumerable.Range(0, checkpoint.Timers.Count).Select(i => checkpoint.Timers[i]), state => state.Node == node.Id);

    private static ActivationCheckpoint ReplaceTimerRow(ActivationCheckpoint checkpoint, ActivationTimerState value) =>
        checkpoint with { Timers = new(Enumerable.Range(0, checkpoint.Timers.Count).Select(i => checkpoint.Timers[i])
            .Select(state => state.Node == value.Node ? value : state).ToArray()) };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HoldContactsAndOrientationsShareFirstPhysicalQueue(bool orientationFirst)
    {
        GpuBodyId button = new(41), domino = new(42), hold = new(43), ball = new(44);
        var bench = Bench([Part("switch", button, 0), PlacedParts.Domino(domino, -4, 2, 0, 0, 0, 0, 1),
            HoldPart(hold), Part("ball", ball, 0, 5)], new(Link(button, hold), Link(domino, hold)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        await host.Advance(1);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var contact = NodeFor(scene, button);
        var orientation = NodeFor(scene, domino);
        var trigger = ContactHit(scene, contact, ball, orientationFirst ? 4u : 3u);
        var tilted = new OrientationSensorRead(orientation.Sensor, domino, Collider(scene, domino),
            OrientationSensorPhase.Fired, orientationFirst ? 3u : 4u, 0f);
        var clear = Clear(network);
        var produced = ActivationTestTicks.Advance(network, scene.Physics, clear, [trigger], new(1), [tilted]);
        var earlier = Latch(produced, orientationFirst ? orientation.Id : contact.Id).Occurrence;
        var later = Latch(produced, orientationFirst ? contact.Id : orientation.Id).Occurrence;
        Assert.Equal(earlier, produced.Timers[0].Input);
        Assert.Equal(orientationFirst ? ActivationOccurrenceKind.Contact : ActivationOccurrenceKind.Orientation, later.Kind);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, produced));
    }

    public enum LateResetRoute { Passage, Contact, Counter }

    [Theory]
    [InlineData(LateResetRoute.Passage)]
    [InlineData(LateResetRoute.Contact)]
    [InlineData(LateResetRoute.Counter)]
    public async Task LateResetCanClearACurrentSet(LateResetRoute route)
    {
        GpuBodyId source = new(41), sensor = new(42), latch = new(43), ball = new(44), counter = new(45);
        var parts = new List<IWorkshopInstance>
        {
            Part("switch", source, 0), Part(route == LateResetRoute.Passage ? "ball_detector" : "switch", sensor, 4),
            Part("latch", latch, -4), Part("ball", ball, 0, 5)
        };
        var links = new List<WorkshopConnection> { Link(source, latch, new PortId("SetIn")) };
        var reset = sensor;
        if (route == LateResetRoute.Counter)
        {
            parts.Add(PlacedParts.Counter(counter, -8, 3, 0, 0, 0, 0, 1, 1));
            links.Add(Link(sensor, counter));
            reset = counter;
        }
        links.Add(Link(reset, latch, new PortId("ResetIn")));
        await using var host = await WorkshopIntegrationHarness.Running(Bench(parts.ToArray(), new(links.ToArray())));
        await host.Advance(2);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var setNode = NodeFor(scene, source);
        var receiver = NodeFor(scene, latch);
        var sensorNode = NodeFor(scene, sensor);
        var resetNode = NodeFor(scene, reset);
        var opening = new SimulationTick(1);
        var observed = new SimulationTick(2);
        var setHit = ContactHit(scene, setNode, ball, ActivationTime.Boundary(observed, network.Substeps).Ordinal);
        var resetHit = route == LateResetRoute.Passage ? default :
            ContactHit(scene, sensorNode, ball, ActivationTime.Boundary(opening, network.Substeps).Ordinal);
        var pass = route == LateResetRoute.Passage ? PassageAt(scene, sensorNode, ball, opening) : default;
        ActivationCheckpoint Apply(ActivationCheckpoint before, SimulationTick tick, bool withSet, bool withReset)
        {
            ContactTriggerRead[] hits = withSet ? [setHit] : [];
            if (withReset && route != LateResetRoute.Passage) hits = [.. hits, resetHit];
            return ActivationTestTicks.Advance(network, scene.Physics, before, hits, tick, [],
                passages: withReset && route == LateResetRoute.Passage ? [pass] : []);
        }

        var clear = Clear(network);
        var awaiting = Apply(clear, opening, false, false);
        var late = Apply(awaiting, observed, true, true);
        var prompt = Apply(Apply(clear, opening, false, true), observed, true, false);
        var resetPulse = Latch(late, resetNode.Id).Occurrence;
        var kind = route switch
        {
            LateResetRoute.Passage => ActivationOccurrenceKind.Passage,
            LateResetRoute.Contact => ActivationOccurrenceKind.Contact,
            _ => ActivationOccurrenceKind.ThresholdReached
        };
        var currentSet = Latch(late, setNode.Id).Occurrence;
        Assert.Equal(kind, resetPulse.Kind);
        Assert.True(resetPulse.Time < currentSet.Time);
        Assert.Equal(resetPulse, Latch(prompt, resetNode.Id).Occurrence);
        Assert.Equal(currentSet, Latch(prompt, receiver.Id).Occurrence);
        Assert.Equal(ActivationPhase.Clear, Latch(late, receiver.Id).Phase);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, prompt));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, late));
    }

    [Fact]
    public async Task ShorterTimerWinsRetainedInputWithoutBlockingLaterRequest()
    {
        GpuBodyId button = new(41), shorter = new(42), longer = new(43), receiver = new(44), request = new(45), ball = new(46);
        WorkshopGenericInstance Delay(GpuBodyId owner, float x, float seconds) =>
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new("delay"), owner, x, 3, 0, 0, 0, 0, 1,
                new([new(new ParameterId("delay_seconds"), seconds)]));
        var bench = Bench([Part("switch", button, 0), Delay(shorter, -4, .1f), Delay(longer, -8, .2f),
            Part("delay", receiver, -12), Part("wound_spring", request, -16), Part("ball", ball, 0, 5)],
            new(Link(button, shorter), Link(button, longer), Link(shorter, receiver), Link(longer, receiver),
                Link(shorter, request), Link(longer, request)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var started = Deliver(scene, Clear(network), new(1), ContactHit(scene, NodeFor(scene, button), ball, 4));
        var shortNode = NodeFor(scene, shorter);
        var longNode = NodeFor(scene, longer);
        var sink = NodeFor(scene, receiver);
        var shortDue = new SimulationTick(TimerFor(started, shortNode).DueTick);
        var longDue = new SimulationTick(TimerFor(started, longNode).DueTick);
        var early = Deliver(scene, started, shortDue);
        var both = Deliver(scene, early, longDue);
        var first = Latch(both, shortNode.Id).Occurrence;
        var second = Latch(both, longNode.Id).Occurrence;
        Assert.True(first.Time < second.Time);
        Assert.Equal(first, TimerFor(both, sink).Input);
        Assert.Equal(second, Assert.Single(PhysicalRequestComposition.Compose(network, both.Activations)).Occurrence);
        await host.Advance(checked((int)longDue.Value));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, both));
    }

    /// <summary>A switch wired to a counter and a detector wired to nothing fire at one instant. The counter's emission is refused when
    /// it names the detector's pass as its cause. Failure excluded: a count credited to a sensor the player never connected.</summary>
    [Fact]
    public async Task ACounterCannotNameAnUnwiredSensorAsItsCause()
    {
        GpuBodyId trigger = new(41), detector = new(42), counter = new(43), ball = new(45);
        await using var host = await WorkshopIntegrationHarness.Running(Bench([Part("switch", trigger, 0), Part("ball_detector", detector, 4),
            PlacedParts.Counter(counter, -4, 3, 0, 0, 0, 0, 1, 1), Part("ball", ball, 0, 5)], new(Link(trigger, counter))));
        await host.Advance(1);
        var scene = host.Simulation.Scene;
        var node = NodeFor(scene, counter);
        var produced = ActivationTestTicks.Advance(scene.Activation, scene.Physics, Clear(scene.Activation),
            [ContactHit(scene, NodeFor(scene, trigger), ball, 4)], new(1), [], passages: [PassageAt(scene, NodeFor(scene, detector), ball, new(1))]);
        var own = Latch(produced, node.Id).Occurrence;
        var unrelated = Latch(produced, NodeFor(scene, detector).Id).Occurrence;
        Assert.Equal(own.Time, unrelated.Time);
        var valid = WithCheckpoint(host.Committed, produced);
        AssertInstalledRefusals(scene, host.Latest, valid,
            (valid with { Activations = ChangeLatch(produced.Activations, node, ActivationLatch.From(node, own with { Cause = unrelated.Cause })) },
                "Activation cause reaches its emitter by no wire."));
    }

    private static PassageSensorRead PassageAt(ICompiledScene scene, ActivationNodeDeclaration detector,
        GpuBodyId body, SimulationTick tick)
    {
        var aperture = Assert.Single(scene.Physics.PassageSensors.ToArray(), row => row.Id == detector.Passage);
        return new(aperture.Id, aperture.Frame, body, Collider(scene, body), PassageSensorPhase.Fired,
            ActivationTime.Boundary(tick, scene.Activation.Substeps).Ordinal, 0, new(2), new(1));
    }

    private static ActivationCheckpoint Deliver(ICompiledScene scene, ActivationCheckpoint before, SimulationTick tick,
        params ContactTriggerRead[] hits) =>
        ActivationTestTicks.Advance(scene.Activation, scene.Physics, before, hits, tick, []);

    private static ActivationNodeDeclaration NodeFor(ICompiledScene scene, GpuBodyId owner) =>
        Assert.Single(scene.Activation.Nodes.ToArray(), row => row.Owner == owner);

    private static WorkshopRead WithCheckpoint(WorkshopRead read, ActivationCheckpoint state) =>
        read with { Activations = state.Activations, Timers = state.Timers, Memory = state.Memory };

    private static void AssertInstalledRefusals(ICompiledScene scene, WorkshopResponse incumbent, WorkshopRead valid,
        params (WorkshopRead Read, string Reason)[] rejected)
    {
        var presentation = new WorkshopDeclaredPresentation(new AnimationServices(), scene, incumbent);
        WorkshopResponse Endpoint(WorkshopRead candidate) => incumbent with
        {
            Read = candidate, Publication = new(incumbent.Publication.Value + 1)
        };
        foreach (var (candidate, reason) in rejected)
        {
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() => WorkshopMessages.ValidatePresentationOwners(candidate, scene)).Message);
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() => presentation.Accept(Endpoint(candidate))).Message);
            Assert.Equal(incumbent, presentation.Endpoint);
        }
        WorkshopMessages.ValidatePresentationOwners(valid, scene);
        presentation.Accept(Endpoint(valid));
        Assert.Equal(Endpoint(valid), presentation.Endpoint);
    }

    [Fact]
    public async Task ARearmingTimersInputNamesAnEmitterOfItsKind()
    {
        GpuBodyId source = new(41), timer = new(42), ball = new(43);
        await using var host = await WorkshopIntegrationHarness.Running(Bench(
            [Part("switch", source, 0), Part("hold_timer", timer, 4), Part("ball", ball, 8)], new(Link(source, timer))));
        await host.Advance(1);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var trigger = Assert.Single(network.Nodes.ToArray(), row => row.Owner == source);
        var clear = Clear(network);
        var counting = ActivationTestTicks.Advance(network, scene.Physics, clear,
            [ContactHit(scene, trigger, ball, 4)], new(1), []);
        // Keeping the routed emitter while claiming a different kind used to index its absent memory row.
        var wrongKind = counting.Timers[0].Input with { Kind = ActivationOccurrenceKind.Passage };
        var wrongEmitter = counting with { Timers = new([counting.Timers[0] with { Input = wrongKind }]) };
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, counting),
            (WithCheckpoint(host.Committed, wrongEmitter), "Foreign activation emitter."),
            (WithCheckpoint(host.Committed, counting with { Activations = clear.Activations }), "Timer read differs from its declaration, input or deadline."));
        var due = new SimulationTick(counting.Timers[0].DueTick);
        var promoted = network.AdvanceScheduled(counting, due, scene.Physics);
        Assert.Equal(ActivationTimerState.Ready(counting.Timers[0].Node), promoted.State.Timers[0]);
        Assert.True(promoted.Deferred.IsEmpty);
    }

    [Fact]
    public void RearmingTimerRetainsAMiddlePassageAtTheLatestPassageTime()
    {
        GpuBodyId provider = new(41), timer = new(42), firstBall = new(43), middleBall = new(44), lastBall = new(45);
        var scene = CompiledSceneFixture.Compile(Bench([Part("ball_detector", provider, 0), HoldPart(timer),
            Part("ball", firstBall, 8), Part("ball", middleBall, 10), Part("ball", lastBall, 12)], new(Link(provider, timer))));
        var network = scene.Activation;
        var aperture = Assert.Single(scene.Physics.PassageSensors.ToArray());
        var source = NodeFor(scene, provider);
        PassageSensorRead Pass(GpuBodyId body, SimulationTick tick, ulong sequence) =>
            new(aperture.Id, aperture.Frame, body, Collider(scene, body), PassageSensorPhase.Fired,
                ActivationTime.Boundary(tick, network.Substeps).Ordinal, 0, new(2), new(sequence));
        ActivationCheckpoint Advance(ActivationCheckpoint before, SimulationTick tick, params PassageSensorRead[] passes) =>
            ActivationTestTicks.Advance(network, scene.Physics, before, [], tick, [], passes);

        var first = Advance(Clear(network), new(1), Pass(firstBall, new(1), 1));
        var tie =new SimulationTick(first.Timers[0].DueTick);
        var shared = Advance(first, tie, Pass(middleBall, tie, 2), Pass(lastBall, tie, 3));
        var at = new SimulationTick(tie.Value + 1);
        var counting = Advance(shared, at);
        var middle = counting.Timers[0].Input;
        var firstOccurrence = Latch(first, source.Id).Occurrence;
        var cursor = network.Memory(counting.Memory, source.Id);
        Assert.Equal(firstOccurrence, Latch(counting, source.Id).Occurrence);
        Assert.Equal((middleBall, Collider(scene, middleBall)), (middle.Cause.Body, middle.Cause.Collider));
        Assert.Equal((lastBall, Collider(scene, lastBall), middle.Time, 3UL),
            (cursor.Dispatched.Cause.Body, cursor.Dispatched.Cause.Collider, cursor.Dispatched.Time, cursor.PassageSequence.Value));
        Assert.True(firstOccurrence.Time < middle.Time);

        network.ValidateRead(counting, at, network.Substeps, scene.Physics);
        AssertRearmsAtDue(scene, counting, default);
    }

    [Fact]
    public void RearmingTimerRetainsAClockRepeatAcrossAStoppedAndShiftedRestart()
    {
        GpuBodyId provider = new(41), timer = new(42), battery = new(43);
        var watts = new WorkshopConnection(battery, new PortId("Supply"), provider, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        var scene = CompiledSceneFixture.Compile(Bench([Part("clock", provider, 0), HoldPart(timer), Part("battery", battery, -4)],
            new(Link(provider, timer), watts)));
        var network = scene.Activation;
        var clock = NodeFor(scene, provider);
        ActivationCheckpoint Advance(ActivationCheckpoint before, SimulationTick tick, bool powered) =>
            ActivationTestTicks.Advance(network, scene.Physics, before, [], tick, [],
                supply: new([new(clock.Supply, powered, powered)]));

        var started = Advance(Clear(network), new(1), true);
        var firstTick = new SimulationTick(clock.IntervalTicks);
        var first = Advance(started, firstTick, true);
        network.ValidateRead(first, firstTick, network.Substeps, scene.Physics);
        var secondTick = new SimulationTick(firstTick.Value + clock.IntervalTicks);
        var repeat = Advance(first, secondTick, true);
        var input = repeat.Timers[0].Input;
        Assert.Equal(ActivationOccurrenceKind.OscillatorTick, input.Kind);
        Assert.Equal(ActivationTime.Boundary(secondTick, network.Substeps), input.Time);
        Assert.Equal(Latch(first, clock.Id), Latch(repeat, clock.Id));
        Assert.NotEqual(Latch(repeat, clock.Id).Occurrence, input);

        var onlyOne = Advance(first, secondTick, false);
        Assert.Equal(1u, network.Memory(onlyOne.Memory, clock.Id).Count);
        Assert.Equal(2u, network.Memory(repeat.Memory, clock.Id).Count);
        Assert.Equal("Activation memory population changed.", Assert.Throws<ArgumentException>(() =>
            network.ValidateRead(repeat with { Memory = default }, secondTick, network.Substeps, scene.Physics)).Message);

        var stopTick = new SimulationTick(secondTick.Value + 1);
        var stopped = Advance(repeat, stopTick, false);
        Assert.Equal((2u, OscillatorPhase.Stopped, 0UL), ClockState(stopped));
        network.ValidateRead(stopped, stopTick, network.Substeps, scene.Physics);
        var restartTick = new SimulationTick(stopTick.Value + 1);
        var restarted = Advance(stopped, restartTick, true);
        Assert.Equal((2u, OscillatorPhase.Running, restartTick.Value + clock.IntervalTicks), ClockState(restarted));
        Assert.Equal(input, restarted.Timers[0].Input);
        network.ValidateRead(restarted, restartTick, network.Substeps, scene.Physics);
        var laterTick = new SimulationTick(restartTick.Value + 1);
        var running = Advance(restarted, laterTick, true);
        AssertRearmsAtDue(scene, running, new([new(clock.Supply, true, true)]));

        (uint Count, OscillatorPhase Phase, ulong Due) ClockState(ActivationCheckpoint state)
        {
            var memory = network.Memory(state.Memory, clock.Id);
            return (memory.Count, memory.Phase, memory.DueTick);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFinishedDelayAndAStickyLampKeepTheFirstPulseWhileAMemorySetsAgain(bool throughCounter)
    {
        GpuBodyId provider = new(41), battery = new(42), contact = new(43), delay = new(44),
            lamp = new(45), hold = new(46), latch = new(47), counter = new(48), ball = new(49);
        var watts = new WorkshopConnection(battery, new PortId("Supply"), provider, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        var shortDelay = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("delay"), delay, -8, 3, 0, 0, 0, 0, 1,
            new([new(new ParameterId("delay_seconds"), .1f)]));
        var bench = Bench([Part("clock", provider, 0), Part("battery", battery, -4), Part("switch", contact, 8),
            shortDelay, Part("lamp", lamp, -12), HoldPart(hold), Part("latch", latch, -16),
            PlacedParts.Counter(counter, -20, 3, 0, 0, 0, 0, 1, 1), Part("ball", ball, 12, 5)],
            new(watts, Link(throughCounter ? counter : provider, delay), Link(throughCounter ? counter : provider, lamp), Link(contact, lamp), Link(provider, counter),
                Link(delay, hold), Link(contact, hold), Link(provider, latch, new PortId("SetIn")), Link(contact, latch, new PortId("ResetIn"))));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var clock = NodeFor(scene, provider);
        var delayNode = NodeFor(scene, delay);
        var holdNode = NodeFor(scene, hold);
        var lampNode = NodeFor(scene, lamp);
        var latchNode = NodeFor(scene, latch);
        var count = NodeFor(scene, counter);
        var supply = new SupplyOutputRead([new(clock.Supply, true, true)]);
        ActivationCheckpoint Advance(ActivationCheckpoint before, SimulationTick tick) =>
            ActivationTestTicks.Advance(network, scene.Physics, before, [], tick, [],
                supply: supply);

        var firstTick = new SimulationTick(clock.IntervalTicks);
        var first = Advance(Advance(Clear(network), new(1)), firstTick);
        var firstClock = Latch(first, clock.Id).Occurrence;
        Assert.Equal(firstClock, Latch(first, latchNode.Id).Occurrence);
        var seed = throughCounter ? Latch(first, count.Id).Occurrence : firstClock;
        Assert.Equal(seed, TimerFor(first, delayNode).Input);
        var due = new SimulationTick(TimerFor(first, delayNode).DueTick);
        var boundary = ActivationTime.Boundary(due, network.Substeps);
        var staged = network.AdvanceScheduled(first, due, scene.Physics);
        var elapsed = Assert.Single(staged.Deferred.ToArray());
        Assert.Equal(firstClock.Cause, elapsed.Cause);
        Assert.Equal(elapsed, TimerFor(staged.State, holdNode).Input);
        var hit = ContactHit(scene, NodeFor(scene, contact), ball, boundary.Ordinal - 1);
        var applied = network.ConsumeScheduled(staged, [hit], due, [], [], supply, []);
        var raw = Latch(applied, NodeFor(scene, contact).Id).Occurrence;
        Assert.True(firstClock.Time < raw.Time && raw.Time < elapsed.Time);
        Assert.Equal(seed, Latch(applied, lampNode.Id).Occurrence);
        Assert.Equal(elapsed, TimerFor(applied, holdNode).Input);
        Assert.Equal(ActivationPhase.Clear, Latch(applied, latchNode.Id).Phase);
        await host.Advance(checked((int)due.Value));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, applied));

        var nextTick = new SimulationTick(firstTick.Value + clock.IntervalTicks);
        var next = Advance(applied, nextTick);
        var repeat = Latch(next, latchNode.Id).Occurrence;
        Assert.Equal((clock.Id, ActivationTime.Boundary(nextTick, network.Substeps)), (repeat.Emitter, repeat.Time));
        Assert.Equal(firstClock, Latch(next, clock.Id).Occurrence);
        Assert.Equal(seed, TimerFor(next, delayNode).Input);
        Assert.Equal(1u, network.Memory(next.Memory, count.Id).Count);
        Assert.Equal(firstClock.Cause, Latch(next, count.Id).Occurrence.Cause);
        await host.Advance(checked((int)(nextTick.Value - due.Value)));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, next));
    }

    [Fact]
    public async Task SimultaneousClocksKeepOneWinnerAndTheRequestRepeats()
    {
        GpuBodyId first = new(41), second = new(42), battery = new(43), lamp = new(44), counter = new(45), latch = new(46), request = new(47);
        WorkshopConnection Power(GpuBodyId to) => new(battery, new PortId("Supply"), to, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        var bench = Bench([Part("clock", first, 0), Part("clock", second, 4), Part("battery", battery, -4),
            Part("lamp", lamp, 8), PlacedParts.Counter(counter, 12, 3, 0, 0, 0, 0, 1, 2),
            Part("latch", latch, 16), Part("wound_spring", request, -8)],
            new(Power(first), Power(second), Link(first, lamp), Link(second, lamp), Link(first, counter), Link(second, counter),
                Link(first, latch, new PortId("SetIn")), Link(counter, latch, new PortId("SetIn")), Link(first, request)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var left = NodeFor(scene, first);
        var right = NodeFor(scene, second);
        var sink = NodeFor(scene, lamp);
        var supply = new SupplyOutputRead(new[] { left.Supply, right.Supply }.Distinct()
            .Select(node => new SupplyOutput(node, true, true)).ToArray());
        var started = DeliverWithPower(scene, Clear(network), new(1), supply);
        var joint = new SimulationTick(left.IntervalTicks);
        var emitted = DeliverWithPower(scene, started, joint, supply);
        var readAt = new SimulationTick(joint.Value + 1);
        var retained = DeliverWithPower(scene, emitted, readAt, supply);
        var winner = Latch(retained, left.Id).Occurrence;
        var rival = Latch(retained, right.Id).Occurrence;
        Assert.Equal(ActivationTime.Boundary(joint, network.Substeps), winner.Time);
        Assert.Equal(winner.Time, rival.Time);
        Assert.Equal(winner, Latch(retained, sink.Id).Occurrence);
        var receiver = NodeFor(scene, counter);
        var threshold = Latch(retained, receiver.Id).Occurrence;
        Assert.Equal(rival.Cause, threshold.Cause);
        Assert.Equal(2u, network.Memory(retained.Memory, receiver.Id).Count);
        await host.Advance(checked((int)readAt.Value));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, retained));

        var set = NodeFor(scene, latch);
        var requestNode = NodeFor(scene, request);
        Assert.Equal(winner, Latch(retained, set.Id).Occurrence);
        Assert.Equal(winner, Latch(emitted, requestNode.Id).Occurrence);
        Assert.Empty(PhysicalRequestComposition.Compose(network, retained.Activations));
        var repeat = new SimulationTick(joint.Value + left.IntervalTicks);
        var repeated = DeliverWithPower(scene, retained, repeat, supply);
        var repeatPulse = Latch(repeated, requestNode.Id).Occurrence;
        Assert.Equal((left.Id, ActivationTime.Boundary(repeat, network.Substeps)), (repeatPulse.Emitter, repeatPulse.Time));
        Assert.Equal(2u, network.Memory(repeated.Memory, left.Id).Count);
        Assert.Equal(winner, Latch(repeated, set.Id).Occurrence);
        AssertRelease(PhysicalRequestComposition.Compose(network, repeated.Activations), SpringTarget(bench, request), repeatPulse);
        await host.Advance(checked((int)(repeat.Value - readAt.Value)));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, repeated));

        var expired = DeliverWithPower(scene, repeated, new(repeat.Value + 1), supply);
        Assert.Equal(ActivationPhase.Clear, Latch(expired, requestNode.Id).Phase);
        Assert.Empty(PhysicalRequestComposition.Compose(network, expired.Activations));
        Assert.Equal(winner, Latch(expired, set.Id).Occurrence);
        await host.Advance(1);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, expired));
    }

    [Fact]
    public async Task AnEarlierPassageThroughACounterBeatsALaterContact()
    {
        GpuBodyId contact = new(41), passage = new(42), counter = new(43), lamp = new(44), ball = new(45);
        var bench = Bench([Part("switch", contact, -4), Part("ball_detector", passage, 0), Part("ball", ball, 8),
            PlacedParts.Counter(counter, 12, 3, 0, 0, 0, 0, 1, 1), Part("lamp", lamp, 16)],
            new(Link(passage, counter), Link(counter, lamp), Link(contact, lamp)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var direct = NodeFor(scene, contact);
        var derived = NodeFor(scene, counter);
        var receiver = NodeFor(scene, lamp);
        var tick = new SimulationTick(1);
        var end = ActivationTime.Boundary(tick, network.Substeps);
        var emitted = network.ConsumeScheduled(network.AdvanceScheduled(Clear(network), tick, scene.Physics),
            [ContactHit(scene, direct, ball, end.Ordinal)], tick, [], [PassageRead(scene, ball, new(end.Ordinal - 1, 0), 1)], default, []);
        var winner = Latch(emitted, derived.Id).Occurrence;
        var loser = Latch(emitted, direct.Id).Occurrence;
        Assert.True(winner.Time < loser.Time);
        Assert.Equal(Latch(emitted, NodeFor(scene, passage).Id).Occurrence.Cause, winner.Cause);
        Assert.Equal(winner, Latch(emitted, receiver.Id).Occurrence);
        await host.Advance(1);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, emitted));
    }

    private static PassageSensorRead PassageRead(ICompiledScene scene, GpuBodyId body, ActivationTime time, ulong sequence)
    {
        var aperture = Assert.Single(scene.Physics.PassageSensors.ToArray());
        return new(aperture.Id, aperture.Frame, body, Collider(scene, body), PassageSensorPhase.Fired,
            time.Ordinal, time.Phase, new(2), new(sequence));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheEarlierOfTwoPulsesWinsOnlyWithinOneTick(bool delayed)
    {
        GpuBodyId earlySource = new(41), lateSource = new(42), earlyRelay = new(43), lateRelay = new(44),
            lamp = new(45), ball = new(46);
        var bench = Bench([Part("switch", earlySource, 0), Part("switch", lateSource, 4), Part("ball", ball, 8),
            PlacedParts.Counter(earlyRelay, 12, 3, 0, 0, 0, 0, 1, 1), PlacedParts.Counter(lateRelay, 16, 3, 0, 0, 0, 0, 1, 1),
            Part("lamp", lamp, 20)], new(Link(earlySource, earlyRelay), Link(lateSource, lateRelay), Link(earlyRelay, lamp), Link(lateRelay, lamp)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var terminal = NodeFor(scene, lamp);
        var first = new SimulationTick(1);
        var end = ActivationTime.Boundary(first, network.Substeps).Ordinal;
        var early = ContactHit(scene, NodeFor(scene, earlySource), ball, end - 1);
        var late = ContactHit(scene, NodeFor(scene, lateSource), ball, end);
        var before = Clear(network);
        var produced = delayed
            ? Deliver(scene, Deliver(scene, before, first, late), new(2), early)
            : Deliver(scene, before, first, late, early);
        var sooner = Latch(produced, NodeFor(scene, earlyRelay).Id).Occurrence;
        var after = Latch(produced, NodeFor(scene, lateRelay).Id).Occurrence;
        Assert.True(sooner.Time < after.Time);
        Assert.Equal(delayed ? after : sooner, Latch(produced, terminal.Id).Occurrence);
        await host.Advance(delayed ? 2 : 1);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, produced));
    }

    [Fact]
    public async Task ACrossingKeepsTheCauseOfThePulseThatReachedTheTarget()
    {
        GpuBodyId clock = new(41), contact = new(42), counter = new(43), battery = new(44), ball = new(45);
        var power = new WorkshopConnection(battery, new PortId("Supply"), clock, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        var bench = Bench([Part("clock", clock, 0), Part("switch", contact, 4), Part("battery", battery, 8), Part("ball", ball, 12),
            PlacedParts.Counter(counter, 16, 3, 0, 0, 0, 0, 1, 2)], new(power, Link(clock, counter), Link(contact, counter)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var oscillator = NodeFor(scene, clock);
        var switchNode = NodeFor(scene, contact);
        var receiver = NodeFor(scene, counter);
        var powered = new SupplyOutputRead([new(oscillator.Supply, true, true)]);
        var started = DeliverWithPower(scene, Clear(network), new(1), powered);
        var firstTick = new SimulationTick(oscillator.IntervalTicks);
        var first = DeliverWithPower(scene, started, firstTick, powered);
        var repeatTick = new SimulationTick(firstTick.Value + oscillator.IntervalTicks);
        var repeated = DeliverWithPower(scene, first, repeatTick, powered);
        var boundary = new SimulationTick(repeatTick.Value + 1);
        var hit = ContactHit(scene, switchNode, ball, ActivationTime.Boundary(boundary, network.Substeps).Ordinal);
        var unpowered = new SupplyOutputRead([new(oscillator.Supply, false, false)]);
        var stopped = DeliverWithPower(scene, repeated, boundary, unpowered, hit);
        var oneReceipt = DeliverWithPower(scene, first, boundary, unpowered, hit);
        var memory = network.Memory(stopped.Memory, oscillator.Id);
        Assert.Equal((OscillatorPhase.Stopped, 2u), (memory.Phase, memory.Count));
        Assert.Equal(2u, network.Memory(stopped.Memory, receiver.Id).Count);
        var winning = Latch(stopped, receiver.Id).Occurrence;
        Assert.Equal(ActivationTime.Boundary(repeatTick, network.Substeps), winning.Time);
        Assert.Equal(oscillator.Id.Value, winning.Cause.Source.Value);
        var contactCrossing = Latch(oneReceipt, receiver.Id).Occurrence;
        Assert.Equal((Latch(stopped, switchNode.Id).Occurrence.Time, Latch(stopped, switchNode.Id).Occurrence.Cause),
            (contactCrossing.Time, contactCrossing.Cause));

        await host.Advance(checked((int)boundary.Value));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, stopped));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, oneReceipt));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrientationAndClockCrossOnlyAfterTwoRoutedInputs(bool repeat)
    {
        GpuBodyId body = new(41), clockBody = new(42), counter = new(43), battery = new(44);
        var power = new WorkshopConnection(battery, new PortId("Supply"), clockBody, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        var bench = Bench([PlacedParts.Domino(body, 0, 3, 0, 0, 0, 0, 1), Part("clock", clockBody, 4),
            Part("battery", battery, -4), PlacedParts.Counter(counter, 8, 3, 0, 0, 0, 0, 1, 2)],
            new(power, Link(body, counter), Link(clockBody, counter)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var orientation = NodeFor(scene, body);
        var clock = NodeFor(scene, clockBody);
        var target = NodeFor(scene, counter);
        Assert.True(orientation.Id.Value < clock.Id.Value);
        var source = Assert.Single(scene.Physics.OrientationSensors.ToArray());
        var collider = Collider(scene, body);
        var supplies = new SupplyOutputRead([new(clock.Supply, true, true)]);
        var armed = new OrientationSensorRead(source.Id, body, collider, OrientationSensorPhase.Armed, 0, 0);
        ActivationCheckpoint Advance(ActivationCheckpoint before, SimulationTick tick, OrientationSensorRead row) =>
            ActivationTestTicks.Advance(network, scene.Physics, before, [], tick, [row],
                supply: supplies);
        var prior = Advance(Clear(network), new(1), armed);
        if (repeat) prior = Advance(prior, new(clock.IntervalTicks), armed);
        Assert.Equal(repeat ? 1u : 0u, network.Memory(prior.Memory, target.Id).Count);
        var joint = new SimulationTick(clock.IntervalTicks * (repeat ? 2UL : 1UL));
        var time = ActivationTime.Boundary(joint, network.Substeps);
        var produced = Advance(prior, joint, armed with { Phase = OrientationSensorPhase.Fired, EventOrdinal = time.Ordinal });
        var turned = Latch(produced, orientation.Id).Occurrence;
        var firstClock = Latch(produced, clock.Id).Occurrence;
        var currentClock = firstClock with { Time = time, Cause = firstClock.Cause with { Time = time } };
        Assert.Equal(repeat ? 2u : 1u, network.Memory(produced.Memory, clock.Id).Count);
        Assert.Equal((time, (repeat ? turned : currentClock).Cause),
            (Latch(produced, target.Id).Occurrence.Time, Latch(produced, target.Id).Occurrence.Cause));

        await host.Advance(checked((int)joint.Value));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, produced));
    }

    /// <summary>A clock starts two delays in a row. The second one's pulse reaches a hold timer before a contact from an earlier substep
    /// of the same tick, because timers are served before the tick's physics.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADelayChainIsServedBeforeItsTicksContacts(bool throughCounter)
    {
        GpuBodyId root = new(41), battery = new(43), early = new(44), last = new(45),
            button = new(46), hold = new(47), ball = new(48), counter = new(49);
        WorkshopConnection Power(GpuBodyId to) => new(battery, new PortId("Supply"), to, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        WorkshopGenericInstance Delay(GpuBodyId id, float x) =>
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new("delay"), id, x, 3, 0, 0, 0, 0, 1,
                new([new(new ParameterId("delay_seconds"), .1f)]));
        var links = new List<WorkshopConnection> { Power(root), Link(root, early), Link(last, hold), Link(button, hold) };
        if (throughCounter) links.AddRange([Link(early, counter), Link(counter, last), Link(button, counter)]);
        else links.Add(Link(early, last));
        var bench = Bench([Part("clock", root, 0),
            Part("battery", battery, -4), Delay(early, -8), Delay(last, -12), Part("switch", button, 12),
            HoldPart(hold), Part("ball", ball, 16, 5), PlacedParts.Counter(counter, -16, 3, 0, 0, 0, 0, 1, 1)],
            new(links.ToArray()));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var clock = NodeFor(scene, root);
        var prefix = NodeFor(scene, early);
        var tail = NodeFor(scene, last);
        var sink = NodeFor(scene, hold);
        var bypass = NodeFor(scene, button);
        var supply = new SupplyOutputRead([new(clock.Supply, true, true)]);
        var started = DeliverWithPower(scene, Clear(network), new(1), supply);
        var first = DeliverWithPower(scene, started, new(clock.IntervalTicks), supply);
        var incoming = DeliverWithPower(scene, first, new(TimerFor(first, prefix).DueTick), supply);
        var due = new SimulationTick(TimerFor(incoming, tail).DueTick);
        var token = network.AdvanceScheduled(incoming, due, scene.Physics);
        Assert.Equal(tail.Id, Assert.Single(token.Deferred.ToArray()).Emitter);
        var hit = ContactHit(scene, bypass, ball, ActivationTime.Boundary(due, network.Substeps).Ordinal - 1);
        var delivered = network.ConsumeScheduled(token, [hit], due, [], [], supply, []);
        var elapsed = Latch(delivered, tail.Id).Occurrence;
        Assert.Equal((ActivationTime.Boundary(due, network.Substeps), Latch(first, clock.Id).Occurrence.Cause),
            (elapsed.Time, elapsed.Cause));
        Assert.True(Latch(delivered, bypass.Id).Occurrence.Time < elapsed.Time);
        Assert.Equal(elapsed, TimerFor(delivered, sink).Input);
        if (throughCounter)
        {
            var threshold = Latch(delivered, NodeFor(scene, counter).Id).Occurrence;
            var prefixPulse = Latch(delivered, prefix.Id).Occurrence;
            Assert.Equal((ActivationOccurrenceKind.ThresholdReached, prefixPulse.Time, prefixPulse.Cause),
                (threshold.Kind, threshold.Time, threshold.Cause));
            Assert.Equal(threshold, TimerFor(delivered, tail).Input);
        }
        await host.Advance(checked((int)due.Value));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, delivered));
    }

    [Fact]
    public async Task ARestartedClockRequestsAgainAndCompletesTheCount()
    {
        GpuBodyId provider = new(42), counter = new(41), battery = new(43), button = new(44), request = new(45), ball = new(46);
        var watts = new WorkshopConnection(battery, new PortId("Supply"), provider, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        var bench = Bench([Part("clock", provider, 0), PlacedParts.Counter(counter, 4, 3, 0, 0, 0, 0, 1, 2),
            Part("battery", battery, -4), Part("switch", button, 8), Part("wound_spring", request, -8), Part("ball", ball, 12, 5)],
            new(watts, Link(provider, counter), Link(button, counter), Link(provider, request)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var clock = NodeFor(scene, provider);
        var count = NodeFor(scene, counter);
        var sink = NodeFor(scene, request);
        var supply = new SupplyOutputRead([new(clock.Supply, true, true)]);
        var off = new SupplyOutputRead([new(clock.Supply, false, false)]);
        var warming = DeliverWithPower(scene, Clear(network), new(1), supply);
        var firstTick = new SimulationTick(clock.IntervalTicks);
        var first = DeliverWithPower(scene, warming, firstTick, supply);
        Assert.Equal(1u, network.Memory(first.Memory, count.Id).Count);
        Assert.Equal(ActivationPhase.Clear, Latch(first, count.Id).Phase);
        var stopped = DeliverWithPower(scene, first, new(firstTick.Value + 1), off);
        var startedAt = new SimulationTick(firstTick.Value + 2);
        var restarted = DeliverWithPower(scene, stopped, startedAt, supply);
        var next = new SimulationTick(startedAt.Value + clock.IntervalTicks);

        var repeated = DeliverWithPower(scene, restarted, next, supply);
        var direct = Latch(repeated, sink.Id).Occurrence;
        var reached = Latch(repeated, count.Id).Occurrence;
        Assert.Equal((clock.Id, ActivationTime.Boundary(next, network.Substeps)), (direct.Emitter, direct.Time));
        Assert.Equal((count.Id, direct.Time, direct.Cause), (reached.Emitter, reached.Time, reached.Cause));
        Assert.Equal(2u, network.Memory(repeated.Memory, clock.Id).Count);
        AssertRelease(PhysicalRequestComposition.Compose(network, repeated.Activations), SpringTarget(bench, request), direct);
        await host.Advance(checked((int)next.Value));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, repeated));

        var lateHit = ContactHit(scene, NodeFor(scene, button), ball, ActivationTime.Boundary(next, network.Substeps).Ordinal);
        var crossedByContact = DeliverWithPower(scene, stopped, next, off, lateHit);
        var earned = Latch(crossedByContact, count.Id).Occurrence;
        Assert.Equal(Latch(crossedByContact, NodeFor(scene, button).Id).Occurrence.Cause, earned.Cause);
        var later = new SimulationTick(next.Value + 1);
        var clear = DeliverWithPower(scene, crossedByContact, later, off);
        Assert.Empty(PhysicalRequestComposition.Compose(network, clear.Activations));
        await host.Advance(1);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, clear));
        var afterRepeat = DeliverWithPower(scene, repeated, later, supply);
        Assert.Empty(PhysicalRequestComposition.Compose(network, afterRepeat.Activations));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, afterRepeat));
    }


    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CurrentPassageQueueKeepsItsCrossingAndTheEarliestSet(bool oneStamp)
    {
        GpuBodyId counter = new(41), detector = new(42), latch = new(43), left = new(44), right = new(45);
        var links = new List<WorkshopConnection> { Link(detector, counter), Link(detector, latch, new PortId("SetIn")) };
        if (!oneStamp) links.Add(Link(counter, latch, new PortId("SetIn")));
        var bench = Bench([Part("ball_detector", detector, 0), PlacedParts.Counter(counter, 4, 3, 0, 0, 0, 0, 1, 2),
            Part("latch", latch, -4), Part("ball", left, 8, 5), Part("ball", right, 12, 5)], new(links.ToArray()))
            with { Settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 } };
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var source = NodeFor(scene, detector);
        var count = NodeFor(scene, counter);
        var target = NodeFor(scene, latch);
        Assert.True(count.Id.Value < source.Id.Value);
        var aperture = Assert.Single(scene.Physics.PassageSensors.ToArray());
        // The engine's one tick of crossings by two balls, in its within-aperture order (time, then body): both at the boundary
        // substep, or the left ball one substep earlier.
        var boundary = new SimulationTick(1);
        var last = ActivationTime.Boundary(boundary, network.Substeps).Ordinal;
        PassageSensorRead Pass(GpuBodyId body, uint ordinal, ulong sequence) =>
            new(aperture.Id, aperture.Frame, body, Collider(scene, body), PassageSensorPhase.Fired, ordinal, 0, new(2), new(sequence));
        var fired = new[] { Pass(left, oneStamp ? last : last - 1, 1), Pass(right, last, 2) };
        Assert.Equal(new[] { left, right }, fired.Select(row => row.Body));
        Assert.Equal((1UL, 2UL), (fired[0].Sequence.Value, fired[1].Sequence.Value));
        var firstTime = new ActivationTime(fired[0].EventOrdinal, fired[0].EventPhase);
        var secondTime = new ActivationTime(fired[1].EventOrdinal, fired[1].EventPhase);
        if (oneStamp) Assert.Equal(firstTime, secondTime);
        else Assert.True(firstTime < secondTime);
        var clear = Clear(network);
        var schedule = network.AdvanceScheduled(clear, boundary, scene.Physics);
        var reversed = new[] { fired[1] with { Sequence = new(1) }, fired[0] with { Sequence = new(2) } };
        Assert.Equal("Stale, gapped or duplicate passage occurrence.", Assert.Throws<ArgumentException>(() =>
            network.ConsumeScheduled(schedule, [], boundary, [], reversed, default, [])).Message);
        var produced = network.ConsumeScheduled(schedule, [], boundary, [], fired, default, []);
        var first = Latch(produced, source.Id).Occurrence;
        var second = network.Memory(produced.Memory, source.Id).Dispatched;
        var crossing = Latch(produced, count.Id).Occurrence;
        Assert.Equal((left, right), (first.Cause.Body, second.Cause.Body));
        Assert.Equal(second.Cause, crossing.Cause);
        Assert.Equal(first, Latch(produced, target.Id).Occurrence);
        Assert.Equal(2u, network.Memory(produced.Memory, count.Id).Count);

        await host.Advance(1);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, produced));
    }

    [Fact]
    public async Task CurrentPassageBatchBoundsThreeReceiptsAndATiedAperture()
    {
        GpuBodyId early = new(41), batch = new(42), relay = new(43), late = new(44), sameSource = new(45),
            mixed = new(46), laterTarget = new(47), lamp = new(48), solo = new(49), tail = new(53);
        var bodies = new[] { new GpuBodyId(50), new GpuBodyId(51), new GpuBodyId(52) };
        var bench = Bench([Part("ball_detector", early, 0), Part("ball_detector", batch, 5), Part("ball_detector", late, 10),
            PlacedParts.Counter(sameSource, -4, 3, 0, 0, 0, 0, 1, 2), PlacedParts.Counter(mixed, -8, 3, 0, 0, 0, 0, 1, 2),
            PlacedParts.Counter(laterTarget, -12, 3, 0, 0, 0, 0, 1, 2), PlacedParts.Counter(relay, -16, 3, 0, 0, 0, 0, 1, 1),
            Part("lamp", lamp, -20), Part("ball", solo, 16), Part("ball", tail, 32),
            .. bodies.Select((body, index) => Part("ball", body, 20 + 4 * index))],
            new(Link(batch, sameSource), Link(early, mixed), Link(batch, mixed), Link(batch, laterTarget), Link(late, laterTarget),
                Link(early, relay), Link(relay, lamp), Link(late, lamp)))
            with { Settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 } };
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var firstSource = NodeFor(scene, early);
        var batchSource = NodeFor(scene, batch);
        var laterSource = NodeFor(scene, late);
        var generated = NodeFor(scene, relay);
        Assert.True(firstSource.Id.Value < batchSource.Id.Value && batchSource.Id.Value < laterSource.Id.Value);
        Assert.True(firstSource.Id.Value < generated.Id.Value && generated.Id.Value < laterSource.Id.Value);
        var apertures = scene.Physics.PassageSensors.ToArray();
        var firstAperture = Assert.Single(apertures, aperture => aperture.Id == firstSource.Passage);
        var batchAperture = Assert.Single(apertures, aperture => aperture.Id == batchSource.Passage);
        var lastAperture = Assert.Single(apertures, aperture => aperture.Id == laterSource.Passage);
        Assert.True(firstAperture.Id.Value < batchAperture.Id.Value && batchAperture.Id.Value < lastAperture.Id.Value);
        // The engine's one tick of crossings, all at the boundary substep, grouped by aperture and ordered by body within each, each
        // aperture numbering its own sequence.
        var tick = new SimulationTick(1);
        var boundary = ActivationTime.Boundary(tick, network.Substeps).Ordinal;
        PassageSensorRead Pass(PassageSensorDeclaration aperture, GpuBodyId body, ulong sequence) =>
            new(aperture.Id, aperture.Frame, body, Collider(scene, body), PassageSensorPhase.Fired, boundary, 0, new(2), new(sequence));
        PassageSensorRead[] fired = [Pass(firstAperture, solo, 1), .. bodies.Select((body, index) => Pass(batchAperture, body, (ulong)index + 1)),
            Pass(lastAperture, tail, 1)];
        Assert.Equal(5, fired.Length);
        var stamp = new ActivationTime(fired[0].EventOrdinal, fired[0].EventPhase);
        Assert.All(fired, read => Assert.Equal(stamp, new ActivationTime(read.EventOrdinal, read.EventPhase)));
        var firstInBatch = Array.FindIndex(fired, read => read.Id == batchAperture.Id);
        var firstCrossing = fired[firstInBatch];
        var secondCrossing = fired[firstInBatch + 1];
        Assert.Equal((batchAperture.Id, bodies[0], bodies[1]), (secondCrossing.Id, firstCrossing.Body, secondCrossing.Body));
        var reversed = fired.ToArray();
        reversed[firstInBatch] = secondCrossing with { Sequence = firstCrossing.Sequence };
        reversed[firstInBatch + 1] = firstCrossing with { Sequence = secondCrossing.Sequence };
        var clear = Clear(network);
        var scheduled = network.AdvanceScheduled(clear, tick, scene.Physics);
        Assert.Equal("Stale, gapped or duplicate passage occurrence.", Assert.Throws<ArgumentException>(() =>
            network.ConsumeScheduled(scheduled, [], tick, [], reversed, default, [])).Message);
        var produced = network.ConsumeScheduled(scheduled, [], tick, [], fired, default, []);
        var sameTarget = NodeFor(scene, sameSource);
        var mixedTarget = NodeFor(scene, mixed);
        var first = Latch(produced, firstSource.Id).Occurrence;
        var batchFirst = Latch(produced, batchSource.Id).Occurrence;
        var batchMiddle = Latch(produced, sameTarget.Id).Occurrence;
        var mixedCrossing = Latch(produced, mixedTarget.Id).Occurrence;
        var batchLast = network.Memory(produced.Memory, batchSource.Id).Dispatched;
        var last = Latch(produced, laterSource.Id).Occurrence;
        var lateReceiver = NodeFor(scene, laterTarget);
        var lateCrossing = Latch(produced, lateReceiver.Id).Occurrence;
        var lampNode = NodeFor(scene, lamp);
        var relayPulse = Latch(produced, generated.Id).Occurrence;
        Assert.Equal((solo, bodies[0], bodies[1], bodies[2], tail), (first.Cause.Body, batchFirst.Cause.Body,
            batchMiddle.Cause.Body, batchLast.Cause.Body, last.Cause.Body));
        Assert.Equal(batchFirst.Cause, mixedCrossing.Cause);
        Assert.Equal(batchMiddle.Cause, lateCrossing.Cause);
        Assert.Equal((first.Cause, first.Time), (relayPulse.Cause, relayPulse.Time));
        Assert.Equal(relayPulse, Latch(produced, lampNode.Id).Occurrence);
        // Three or four crossings of one tick into counters of target 2.
        Assert.All(new[] { sameTarget, mixedTarget, lateReceiver }, row => Assert.Equal(2u, network.Memory(produced.Memory, row.Id).Count));
        await host.Advance(1);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, produced));
    }

    [Fact]
    public async Task ExactPassageCrossingWinsEvenAfterTheCursorMoves()
    {
        GpuBodyId detector = new(41), count = new(42), hold = new(43), request = new(44), derivedRequest = new(45),
            firstBall = new(46), crossingBall = new(47), latestBall = new(48), set = new(49), reset = new(50), setRelay = new(51);
        var bench = Bench([Part("ball_detector", detector, 0), PlacedParts.Counter(count, 4, 3, 0, 0, 0, 0, 1, 2),
            HoldPart(hold), Part("wound_spring", request, -4), Part("wound_spring", derivedRequest, -8),
            Part("ball", firstBall, 12, 5), Part("ball", crossingBall, 16, 5), Part("ball", latestBall, 20, 5),
            Part("latch", set, 24), Part("switch", reset, 28),
            PlacedParts.Counter(setRelay, 32, 3, 0, 0, 0, 0, 1, 2)],
            new(Link(detector, count), Link(detector, request), Link(detector, hold), Link(count, request),
                Link(count, hold), Link(count, derivedRequest), Link(detector, set, new PortId("SetIn")),
                Link(detector, setRelay), Link(setRelay, set, new PortId("SetIn")), Link(reset, set, new PortId("ResetIn"))));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var source = NodeFor(scene, detector);
        var timer = NodeFor(scene, hold);
        var counter = NodeFor(scene, count);
        var sink = NodeFor(scene, request);
        ActivationCheckpoint Cross(ActivationCheckpoint state, SimulationTick tick, params PassageSensorRead[] rows) =>
            ActivationTestTicks.Advance(network, scene.Physics, state, [], tick, [],
                passages: rows);

        var first = Cross(Clear(network), new(1), PassageAt(scene, source, firstBall, new(1)));
        Assert.Equal(1u, network.Memory(first.Memory, counter.Id).Count);
        var latch = NodeFor(scene, set);
        Assert.Equal(firstBall, Latch(first, latch.Id).Occurrence.Cause.Body);
        var resetTick = new SimulationTick(2);
        var resetHit = ContactHit(scene, NodeFor(scene, reset), firstBall, ActivationTime.Boundary(resetTick, network.Substeps).Ordinal);
        var armed = Deliver(scene, first, resetTick, resetHit);
        Assert.Equal(ActivationPhase.Clear, Latch(armed, latch.Id).Phase);
        var boundary = new SimulationTick(TimerFor(armed, timer).DueTick);
        var early = new SimulationTick(boundary.Value - 1);
        var delivered = Cross(armed, boundary,
            PassageAt(scene, source, crossingBall, early) with { Sequence = new(2) },
            PassageAt(scene, source, latestBall, boundary) with { Sequence = new(3) });
        var direct = Latch(delivered, sink.Id).Occurrence;
        var threshold = Latch(delivered, counter.Id).Occurrence;
        Assert.Equal((source.Id, crossingBall, ActivationTime.Boundary(early, network.Substeps)),
            (direct.Emitter, direct.Cause.Body, direct.Time));
        Assert.Equal((threshold.Time, threshold.Cause), (direct.Time, direct.Cause));
        Assert.Equal(latestBall, network.Memory(delivered.Memory, source.Id).Dispatched.Cause.Body);
        var setThreshold = Latch(delivered, NodeFor(scene, setRelay).Id).Occurrence;
        Assert.True(direct.Emitter.Value < threshold.Emitter.Value && direct.Emitter.Value < setThreshold.Emitter.Value);
        Assert.Equal((direct.Time, direct.Cause), (setThreshold.Time, setThreshold.Cause));
        Assert.Equal(direct, Latch(delivered, latch.Id).Occurrence);
        Assert.Equal(direct, TimerFor(delivered, timer).Input);
        var receipts = PhysicalRequestComposition.Compose(network, delivered.Activations);
        Assert.Equal(2, receipts.Length);
        AssertRelease(receipts, SpringTarget(bench, request), direct);
        AssertRelease(receipts, SpringTarget(bench, derivedRequest), threshold);
        await host.Advance(checked((int)boundary.Value));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, delivered));

        var next = new SimulationTick(boundary.Value + 1);
        var cleared = Cross(delivered, next);
        Assert.Equal(direct, Latch(cleared, latch.Id).Occurrence);
        Assert.Empty(PhysicalRequestComposition.Compose(network, cleared.Activations));
        await host.Advance(1);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, cleared));
        var later = new SimulationTick(next.Value + 1);
        var laterRequest = Cross(cleared, later, PassageAt(scene, source, firstBall, later) with { Sequence = new(4) });
        var last = Latch(laterRequest, sink.Id).Occurrence;
        Assert.Equal((firstBall, ActivationTime.Boundary(later, network.Substeps)), (last.Cause.Body, last.Time));
        AssertRelease(PhysicalRequestComposition.Compose(network, laterRequest.Activations), SpringTarget(bench, request), last);
        await host.Advance(1);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, laterRequest));
    }

    private static ActivationCheckpoint DeliverWithPower(ICompiledScene scene, ActivationCheckpoint before,
        SimulationTick tick, SupplyOutputRead power, params ContactTriggerRead[] hits) =>
        ActivationTestTicks.Advance(scene.Activation, scene.Physics, before, hits, tick, [],
            supply: power);

    [Fact]
    public void ClockRequestWitnessDistinguishesAnEmissionFromAShiftedRestart()
    {
        GpuBodyId provider = new(41), battery = new(42), request = new(43);
        var watts = new WorkshopConnection(battery, new PortId("Supply"), provider, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        var scene = CompiledSceneFixture.Compile(Bench([Part("clock", provider, 0), Part("battery", battery, -4),
            Part("wound_spring", request, 4)], new(Link(provider, request), watts)));
        var network = scene.Activation;
        var clock = NodeFor(scene, provider);
        var sink = NodeFor(scene, request);
        ActivationCheckpoint Advance(ActivationCheckpoint state, SimulationTick tick, bool powered) =>
            ActivationTestTicks.Advance(network, scene.Physics, state, [], tick, [],
                supply: new([new(clock.Supply, powered, powered)]));

        var started = Advance(Clear(network), new(1), true);
        var first = Advance(started, new(clock.IntervalTicks), true);
        var secondTick = new SimulationTick(2UL * clock.IntervalTicks);
        var repeat = Advance(first, secondTick, true);
        Assert.Equal(2u, network.Memory(repeat.Memory, clock.Id).Count);
        Assert.Equal(ActivationTime.Boundary(secondTick, network.Substeps), Latch(repeat, sink.Id).Occurrence.Time);
        network.ValidateRead(repeat, secondTick, network.Substeps, scene.Physics);

        var stopped = Advance(repeat, new(secondTick.Value + 1), false);
        var restartTick = new SimulationTick(secondTick.Value + 2);
        var restarted = Advance(stopped, restartTick, true);
        var memory = network.Memory(restarted.Memory, clock.Id);
        Assert.Equal((2u, restartTick.Value + clock.IntervalTicks), (memory.Count, memory.DueTick));
        Assert.Equal(ActivationPhase.Clear, Latch(restarted, sink.Id).Phase);
        network.ValidateRead(restarted, restartTick, network.Substeps, scene.Physics);
    }

    [Fact]
    public async Task PassageCursorDistinguishesExactReplayFromConflictingPayloadAndSequence()
    {
        GpuBodyId aperture = new(41), counter = new(42), low = new(43), high = new(44), later = new(45);
        var bench = Bench([Part("ball_detector", aperture, 0), Part("ball", low, 4), Part("ball", high, 8), Part("ball", later, 12),
            PlacedParts.Counter(counter, 16, 3, 0, 0, 0, 0, 1, 2)], new(Link(aperture, counter)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var source = NodeFor(scene, aperture);
        var receiver = NodeFor(scene, counter);
        var firstTick = new SimulationTick(1);
        var secondTick = new SimulationTick(2);
        var shared = ActivationTime.Boundary(firstTick, network.Substeps);
        var first = PassageRead(scene, low, shared, 1);
        var newest = PassageRead(scene, high, shared, 2);
        var final = PassageRead(scene, later, ActivationTime.Boundary(secondTick, network.Substeps), 3);
        ActivationCheckpoint DeliverPassages(ActivationCheckpoint before, SimulationTick tick, params PassageSensorRead[] reads) =>
            network.ConsumeScheduled(network.AdvanceScheduled(before, tick, scene.Physics), [], tick, [], reads, default, []);
        void Refuse(ActivationCheckpoint before, SimulationTick tick, string reason, params PassageSensorRead[] reads) =>
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() => DeliverPassages(before, tick, reads)).Message);
        const string duplicate = "Stale, gapped or duplicate passage occurrence.";
        const string changed = "Changed passage replay.";

        var clear = Clear(network);
        Refuse(clear, firstTick, duplicate, first, newest, first with { Sequence = final.Sequence, Speed = new(1) });
        var firstDelivery = DeliverPassages(clear, firstTick, first);
        Refuse(firstDelivery, secondTick, changed, first with { Speed = new(1) });
        Refuse(firstDelivery, secondTick, duplicate, first with { Sequence = newest.Sequence, Speed = new(1) });
        var secondDelivery = DeliverPassages(firstDelivery, secondTick, first, newest);
        var firstLatch = Latch(secondDelivery, source.Id).Occurrence;
        var crossing = Latch(secondDelivery, receiver.Id).Occurrence;
        Assert.Equal(low, firstLatch.Cause.Body);
        Assert.Equal(high, crossing.Cause.Body);
        Assert.Equal(firstLatch.Time, crossing.Time);

        var thirdTick = new SimulationTick(3);
        Refuse(secondDelivery, thirdTick, changed, newest with { Speed = new(1) });
        Refuse(secondDelivery, thirdTick, duplicate, newest with { Sequence = final.Sequence, Speed = new(1) });
        Refuse(secondDelivery, thirdTick, duplicate, first);
        Refuse(secondDelivery, thirdTick, duplicate, first with { Sequence = final.Sequence, Speed = new(1) });
        var retried = DeliverPassages(secondDelivery, thirdTick, newest, final);
        var cursor = network.Memory(retried.Memory, source.Id);
        Assert.Equal(final.Sequence, cursor.PassageSequence);
        Assert.Equal(later, cursor.Dispatched.Cause.Body);
        Assert.Equal(2u, network.Memory(retried.Memory, receiver.Id).Count);
        Assert.Equal(crossing, Latch(retried, receiver.Id).Occurrence);
        Assert.Equal(firstLatch, Latch(retried, source.Id).Occurrence);
        await host.Advance(2);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, secondDelivery));
        await host.Advance(1);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, retried));
    }

    [Fact]
    public async Task HistoricalPassageEnvelopeLeavesTheMiddleBodyUnknown()
    {
        GpuBodyId earlier = new(39), trigger = new(40), detector = new(41), counter = new(42),
            first = new(43), claimed = new(44), alternative = new(45), last = new(46);
        var bench = Bench([PlacedParts.Counter(earlier, -8, 3, 0, 0, 0, 0, 1, 1), Part("switch", trigger, -4),
            Part("ball_detector", detector, 0), Part("ball", first, 4), Part("ball", claimed, 8),
            Part("ball", alternative, 12), Part("ball", last, 16), PlacedParts.Counter(counter, 20, 3, 0, 0, 0, 0, 1, 4)],
            new(Link(trigger, earlier), Link(detector, counter)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var source = NodeFor(scene, detector);
        var receiver = NodeFor(scene, counter);
        var otherMemory = NodeFor(scene, earlier);
        Assert.Equal(ActivationNodeKind.PassageSource, source.Kind);
        Assert.Equal(ActivationNodeKind.PulseCount, receiver.Kind);
        Assert.Equal(ActivationNodeKind.PulseCount, otherMemory.Kind);
        Assert.True(otherMemory.Id.Value < source.Id.Value);

        var primeTick = new SimulationTick(1);
        var contact = ContactHit(scene, NodeFor(scene, trigger), first, ActivationTime.Boundary(primeTick, network.Substeps).Ordinal);
        var primed = Deliver(scene, Clear(network), primeTick, contact);
        var independent = network.Memory(primed.Memory, otherMemory.Id);
        Assert.Equal(1u, independent.Count);
        Assert.Equal((ActivationOccurrenceKind.ThresholdReached, NodeFor(scene, trigger).Trigger.Value),
            (Latch(primed, otherMemory.Id).Kind, Latch(primed, otherMemory.Id).Occurrence.Cause.Source.Value));
        Assert.Equal(0u, network.Memory(primed.Memory, receiver.Id).Count);
        var firstTick = new SimulationTick(2);
        var stamp = ActivationTime.Boundary(firstTick, network.Substeps);
        ActivationCheckpoint Envelope(GpuBodyId middle) =>
            network.ConsumeScheduled(network.AdvanceScheduled(primed, firstTick, scene.Physics), [], firstTick, [],
                [PassageRead(scene, first, stamp, 1), PassageRead(scene, middle, stamp, 2), PassageRead(scene, last, stamp, 3)], default, []);
        var alreadySeen = Envelope(claimed);
        var neverSeen = Envelope(alternative);
        Assert.Equal(Latch(alreadySeen, source.Id), Latch(neverSeen, source.Id));
        Assert.Equal(network.Memory(alreadySeen.Memory, source.Id), network.Memory(neverSeen.Memory, source.Id));

        var later = new SimulationTick(3);
        var schedule = network.AdvanceScheduled(neverSeen, later, scene.Physics);
        var fresh = PassageRead(scene, claimed, stamp, 4);
        var latest = PassageRead(scene, last, stamp, 3);
        ActivationCheckpoint Submit(params PassageSensorRead[] reads) =>
            network.ConsumeScheduled(schedule, [], later, [], reads, default, []);
        const string duplicate = "Stale, gapped or duplicate passage occurrence.";
        foreach (var replay in new[] { latest with { Sequence = new(5) }, latest with { Sequence = new(5), Speed = new(1) } })
            Assert.Equal(duplicate, Assert.Throws<ArgumentException>(() => Submit(fresh, replay)).Message);
        var delivered = Submit(fresh);
        // The same sequence and payload still replay either admitted cursor without delivering it again.
        var replayed = Submit(latest, fresh, fresh);
        Assert.Equal(network.Memory(delivered.Memory, source.Id), network.Memory(replayed.Memory, source.Id));
        Assert.Equal(network.Memory(delivered.Memory, receiver.Id), network.Memory(replayed.Memory, receiver.Id));
        Assert.Equal(independent, network.Memory(delivered.Memory, otherMemory.Id));
        Assert.Equal(independent, network.Memory(replayed.Memory, otherMemory.Id));
        var arrival = network.Memory(delivered.Memory, source.Id).Dispatched;
        var detectorSource = new GpuEventSourceId(bench.Instances.Identities[detector].Signals[Signal].Passage.Value);
        Assert.Equal((ActivationOccurrenceKind.Passage, source.Id, detectorSource, claimed, stamp),
            (arrival.Kind, arrival.Emitter, arrival.Cause.Source, arrival.Cause.Body, arrival.Time));
        var crossing = Latch(delivered, receiver.Id).Occurrence;
        Assert.Equal((ActivationOccurrenceKind.ThresholdReached, receiver.Id, detectorSource, stamp),
            (crossing.Kind, crossing.Emitter, crossing.Cause.Source, crossing.Time));
        Assert.Equal(arrival.Cause, crossing.Cause);
        Assert.Equal(4u, network.Memory(delivered.Memory, receiver.Id).Count);
        await host.Advance(3);
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, delivered));
    }

    [Fact]
    public async Task EqualPassageStampCanNameTwoSeparatePhysicalDeliveries()
    {
        GpuBodyId provider = new(41), timer = new(42), button = new(43), low = new(44), high = new(45),
            next = new(46), last = new(47), counter = new(48), direct = new(49), derived = new(50);
        var bench = Bench([Part("ball_detector", provider, 0), HoldPart(timer),
            Part("switch", button, -4), Part("ball", low, 8), Part("ball", high, 10),
            Part("ball", next, 12), Part("ball", last, 14), PlacedParts.Counter(counter, 16, 3, 0, 0, 0, 0, 1, 2),
            Part("wound_spring", direct, -8), Part("wound_spring", derived, -12)],
            new(Link(provider, timer), Link(button, timer), Link(provider, direct), Link(provider, counter), Link(counter, derived)));
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var scene = host.Simulation.Scene;
        var network = scene.Activation;
        var aperture = Assert.Single(scene.Physics.PassageSensors.ToArray());
        var source = NodeFor(scene, provider);
        PassageSensorRead Pass(GpuBodyId body, SimulationTick stamp, ulong sequence) =>
            new(aperture.Id, aperture.Frame, body, Collider(scene, body), PassageSensorPhase.Fired,
                ActivationTime.Boundary(stamp, network.Substeps).Ordinal, 0, new(2), new(sequence));
        ActivationCheckpoint Advance(ActivationCheckpoint before, SimulationTick tick, params PassageSensorRead[] passes) =>
            ActivationTestTicks.Advance(network, scene.Physics, before, [], tick, [], passes);

        var opening = new SimulationTick(1);
        var joint = Advance(Clear(network), opening, Pass(high, opening, 1), Pass(next, opening, 2), Pass(last, opening, 3));
        Assert.Equal(high, Latch(joint, source.Id).Occurrence.Cause.Body);
        network.ValidateRead(joint, opening, network.Substeps, scene.Physics);

        var occupied = Deliver(scene, Clear(network), opening, ContactHit(scene, NodeFor(scene, button), low, 4));
        var rearm = new SimulationTick(occupied.Timers[0].DueTick);
        var sharedStamp = new SimulationTick(rearm.Value - 1);
        var whileBusy = Advance(occupied, sharedStamp, Pass(high, sharedStamp, 1));
        var afterRearm = Advance(whileBusy, rearm, Pass(low, sharedStamp, 2));
        var held = Latch(afterRearm, source.Id).Occurrence;
        Assert.Equal(high, held.Cause.Body);
        Assert.Equal(held.Time, afterRearm.Timers[0].Input.Time);
        Assert.Equal(low, afterRearm.Timers[0].Input.Cause.Body);
        var late = afterRearm.Timers[0].Input;
        var counted = Latch(afterRearm, NodeFor(scene, counter).Id).Occurrence;
        Assert.Equal((ActivationOccurrenceKind.ThresholdReached, late.Time, late.Cause), (counted.Kind, counted.Time, counted.Cause));
        Assert.Equal(late, Latch(afterRearm, NodeFor(scene, direct).Id).Occurrence);
        Assert.Equal(counted, Latch(afterRearm, NodeFor(scene, derived).Id).Occurrence);
        await host.Advance(checked((int)rearm.Value));
        AssertInstalledRefusals(scene, host.Latest, WithCheckpoint(host.Committed, afterRearm));
        AssertRearmsAtDue(scene, afterRearm, default);
    }

    private static WorkshopGenericInstance HoldPart(GpuBodyId owner) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new("hold_timer"), owner, 4, 3, 0, 0, 0, 0, 1,
            new([new(new ParameterId("hold_seconds"), .5f)]));

    private static void AssertRearmsAtDue(ICompiledScene scene, ActivationCheckpoint checkpoint, SupplyOutputRead supply)
    {
        var network = scene.Activation;
        var counting = checkpoint.Timers[0];
        var due = new SimulationTick(counting.DueTick);
        var schedule = network.AdvanceScheduled(checkpoint, due, scene.Physics);
        Assert.True(schedule.Deferred.IsEmpty);
        var settled = network.ConsumeScheduled(schedule, [], due, [], [], supply, []);
        Assert.Equal(ActivationTimerState.Ready(counting.Node), settled.Timers[0]);
        network.ValidateRead(settled, due, network.Substeps, scene.Physics);
    }

    private static PhysicsActivationRead ChangeLatch(PhysicsActivationRead read, ActivationNodeDeclaration node, ActivationLatch changed) =>
        new(Enumerable.Range(0, read.Count).Select(i => read[i].Node == node.Id ? changed : read[i]).ToArray());

    private static GpuColliderId Collider(ICompiledScene scene, GpuBodyId body) =>
        scene.Physics.Colliders.ToArray().First(collider => collider.Body == body).Id;

    private static ContactTriggerRead ContactHit(ICompiledScene scene, ActivationNodeDeclaration node, GpuBodyId payload, uint ordinal)
    {
        var declared = Assert.Single(scene.Physics.Triggers.ToArray(), row => row.Id == node.Trigger);
        return new(node.Trigger, declared.Owner, payload, 1, Collider(scene, declared.Owner), ordinal, 0, new(16));
    }

    [Theory]
    [InlineData(WorkshopGoalKind.None)]
    [InlineData(WorkshopGoalKind.Captured)]
    [InlineData(WorkshopGoalKind.ActivatedAfter)]
    [InlineData(WorkshopGoalKind.IntegrityBroken)]
    public async Task NamedGoalResolvesOnlyItsCommittedOccurrence(WorkshopGoalKind kind)
    {
        _ = SaveFixture.Elements;
        var ball = new GpuBodyId(8);
        var receiver = new GpuBodyId(9);
        var clock = new GpuBodyId(10);
        var counter = new GpuBodyId(11);
        var balloon = new GpuBodyId(12);
        var bench = Bench([Part("ball", ball, 3, 2), Part("basket", receiver, 3, 1),
            Part("clock", clock, -4), Part("counter", counter, -8), Part("balloon", balloon, -12)]);
        await using var host = await WorkshopIntegrationHarness.Running(bench);
        var start = host.Committed;
        var scene = host.Simulation.Scene;
        var ids = bench.Instances.Identities;
        var selector = new IntegrityGoalSelector(balloon, new(1));
        WorkshopGoal goal = kind switch
        {
            WorkshopGoalKind.Captured => new(kind, ball, receiver),
            WorkshopGoalKind.ActivatedAfter => new(kind, clock, counter, Signal, Signal, new(.5f)),
            WorkshopGoalKind.IntegrityBroken => new(kind, default, default, Integrity: selector),
            _ => default
        };
        goal.Validate();
        var wake = new WorkshopGoalWake(goal, scene.Physics, ids, start.Epoch);
        var changed = start with { Tick = new(90) };
        var record = Record(SimulationEventKind.Captured) with { Tick = 90, Ordinal = 360 };
        var time = new ActivationTime(360, 0);
        if (kind == WorkshopGoalKind.None)
        {
            Assert.Equal(WorkshopGoalPhase.NotApplicable, WorkshopGoalEvaluator.Evaluate(goal, start, start.Epoch, ids, scene.Physics));
            Assert.Null(WorkshopGoalEvaluator.Occurrence(goal, start, start.Epoch, ids, scene.Physics));
            wake.Observe(new(start.Epoch.Value, 2, [record]), start.Tick);
            Assert.False(wake.Due(changed.Tick));
            Assert.Equal(0UL, wake.Lapped);
            Assert.Equal("Unsupported named goal.", Assert.Throws<ArgumentException>(() => (goal with { Body = ball }).Validate()).Message);
            return;
        }

        Assert.Equal(WorkshopGoalPhase.Waiting, WorkshopGoalEvaluator.Evaluate(goal, start, start.Epoch, ids, scene.Physics));
        WorkshopRead wrong;
        SimulationEventRecord foreign;
        if (kind == WorkshopGoalKind.Captured)
        {
            Assert.Equal(CaptureInstallation.Installed, WorkshopGoalEvaluator.Installation(goal, ids, scene.Physics, out var pair));
            var capture = pair.Policy;
            var latched = new CaptureLatch(capture, ball, CaptureLatchPhase.Latched, time.Ordinal, time.Phase);
            changed = changed with { Captures = new([latched]) };
            wrong = changed with { Captures = new([latched with { Sensor = new(ulong.MaxValue) }]) };
            record = record with { Source = new(receiver.Value), Other = ball.Value };
            foreign = record with { Source = new(ball.Value) };
            Assert.Equal("Unsupported named goal.", Assert.Throws<ArgumentException>(() => (goal with { Body = receiver }).Validate()).Message);
        }
        else if (kind == WorkshopGoalKind.ActivatedAfter)
        {
            var source = Assert.Single(scene.Activation.Nodes.ToArray(), value => value.Owner == clock);
            var target = Assert.Single(scene.Activation.Nodes.ToArray(), value => value.Owner == counter);
            var pulse = Occurrence(source, ActivationOccurrenceKind.OscillatorTick, 120);
            var reached = new ActivationOccurrence(ActivationOccurrenceKind.ThresholdReached, target.Id, time, pulse.Cause);
            PhysicsActivationRead Latches(ActivationOccurrence finish) => new(new[] { ActivationLatch.From(source, pulse), ActivationLatch.From(target, finish) }
                .OrderBy(value => value.Node.Value).ToArray());
            changed = changed with { Activations = Latches(reached) };
            // Exactly one physical step short of the authored half-second interval must still wait.
            wrong = changed with { Activations = Latches(reached with { Time = new(359, 0) }) };
            record = record with { Source = new(99999), Kind = SimulationEventKind.Impact };
            foreign = record;
            Assert.Equal(WorkshopGoalPhase.Waiting, WorkshopGoalEvaluator.Evaluate(
                goal with { SourceNode = new("undeclared") }, changed, start.Epoch, ids, scene.Physics));
            Assert.Equal(WorkshopGoalPhase.Waiting, WorkshopGoalEvaluator.Evaluate(
                goal with { TargetNode = new("undeclared") }, changed, start.Epoch, ids, scene.Physics));
            (goal with { MinimumDuration = new(120) }).Validate();
            (goal with { MinimumDuration = default }).Validate();
            Assert.ThrowsAny<ArgumentException>(() => (goal with { MinimumDuration = new(MathF.BitIncrement(120)) }).Validate());
        }
        else
        {
            Assert.True(ids.TryIntegrity(selector, out var observation));
            var broken = new IntegrityRead(observation, IntegrityPhase.Broken, time.Ordinal, time.Phase, 1);
            changed = changed with { IntegrityObservers = new([broken]) };
            wrong = changed with { IntegrityObservers = new([broken with { Id = new(ulong.MaxValue) }]) };
            record = Record(SimulationEventKind.IntegrityBroken) with { Source = new(observation.Value), Tick = 90, Ordinal = 360 };
            foreign = record with { Source = new(ulong.MaxValue) };
            Assert.Equal("Unsupported named goal.", Assert.Throws<ArgumentException>(() => (goal with { Target = ball }).Validate()).Message);
        }

        Assert.Equal(WorkshopGoalPhase.Waiting, WorkshopGoalEvaluator.Evaluate(goal, wrong, start.Epoch, ids, scene.Physics));
        Assert.Equal(time, WorkshopGoalEvaluator.Occurrence(goal, changed, start.Epoch, ids, scene.Physics));
        Assert.Equal(WorkshopGoalPhase.Solved, WorkshopGoalEvaluator.Evaluate(goal, changed, start.Epoch, ids, scene.Physics));
        wake.Observe(new(start.Epoch.Value + 1, 0, [record]), changed.Tick);
        Assert.False(wake.Due(changed.Tick));
        if (kind != WorkshopGoalKind.ActivatedAfter)
        {
            wake.Observe(new(start.Epoch.Value, 0, [foreign]), changed.Tick);
            Assert.False(wake.Due(changed.Tick));
        }
        wake.Observe(new(start.Epoch.Value, 0, [record]), start.Tick);
        Assert.Equal(record.Tick, wake.WakeTick);
        Assert.False(wake.Due(new(record.Tick - 1)));
        Assert.True(wake.Due(changed.Tick));
        wake.Evaluated(changed.Tick, true);
        Assert.False(wake.Due(changed.Tick));
    }

    public enum AuthoredBoundary { CaptureFields, SignalFields, IntegrityFields, MissingIntegrity, UnknownKind, None, UnexpectedField }

    [Theory]
    [InlineData(AuthoredBoundary.CaptureFields)]
    [InlineData(AuthoredBoundary.SignalFields)]
    [InlineData(AuthoredBoundary.IntegrityFields)]
    [InlineData(AuthoredBoundary.MissingIntegrity)]
    [InlineData(AuthoredBoundary.UnknownKind)]
    [InlineData(AuthoredBoundary.None)]
    [InlineData(AuthoredBoundary.UnexpectedField)]
    public void AuthoredGoalFieldsRetainFirstTypedRefusal(AuthoredBoundary boundary)
    {
        _ = SaveFixture.Elements;
        var content = ReadAuthored();
        var id = new PuzzleId(boundary == AuthoredBoundary.SignalFields ? "delayed_signal" : "first_principles");
        var row = content.Single(item => item!["id"]!.GetValue<string>() == id.Value)!;
        if (boundary is AuthoredBoundary.IntegrityFields or AuthoredBoundary.MissingIntegrity) SetIntegrityGoal(row);
        var goal = row["goal"]!.AsObject();
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        var admitted = PuzzleCatalogue.ReadDefinitions(core, bundle, content.ToJsonString())[id];
        var built = admitted.CreateSolution(bundle, new(2), WorkshopCadenceSettings.Default(), new(100), new(.45f));
        var expectedKind = boundary switch
        {
            AuthoredBoundary.SignalFields => WorkshopGoalKind.ActivatedAfter,
            AuthoredBoundary.IntegrityFields or AuthoredBoundary.MissingIntegrity => WorkshopGoalKind.IntegrityBroken,
            _ => WorkshopGoalKind.Captured
        };
        Assert.Equal(CanonicalGoal(expectedKind, 100), built.Puzzle.Goal);
        if (boundary == AuthoredBoundary.MissingIntegrity)
        {
            goal["observation"] = "1";
            Assert.Contains("invalid integrity owner or observation", Assert.Throws<InvalidDataException>(() =>
                PuzzleCatalogue.ReadDefinitions(core, bundle, content.ToJsonString())).Message, StringComparison.Ordinal);
            goal["observation"] = 999;
            Assert.Contains("missing local integrity observation", Assert.Throws<InvalidDataException>(() =>
                PuzzleCatalogue.ReadDefinitions(core, bundle, content.ToJsonString())).Message, StringComparison.Ordinal);
            goal["observation"] = 1;
        }
        var (field, value, diagnostic) = boundary switch
        {
            AuthoredBoundary.CaptureFields => ("target", null, "missing or unknown field"),
            AuthoredBoundary.SignalFields => ("target_node", null, "missing or unknown field"),
            AuthoredBoundary.IntegrityFields => ("source", "fixture_1", "missing or unknown field"),
            AuthoredBoundary.MissingIntegrity => ("observation", null, "missing or unknown field"),
            AuthoredBoundary.UnknownKind => ("kind", "unrecognized", "undefined enum value"),
            AuthoredBoundary.None => ("kind", "None", "invalid authored references or duration"),
            _ => ("unexpected", "fixture_1", "missing or unknown field")
        };
        if (value is null) Assert.True(goal.Remove(field));
        else goal[field] = value;
        var refused = Assert.Throws<InvalidDataException>(() => PuzzleCatalogue.ReadDefinitions(core, bundle, content.ToJsonString()));
        Assert.Contains(diagnostic, refused.Message, StringComparison.OrdinalIgnoreCase);
    }


    [Theory]
    [InlineData(WorkshopGoalKind.Captured)]
    [InlineData(WorkshopGoalKind.ActivatedAfter)]
    [InlineData(WorkshopGoalKind.IntegrityBroken)]
    public void AuthoredGoalTargetRequiresAFixedSlotOrUniqueInventoryAuthority(WorkshopGoalKind kind)
    {
        var id = kind switch
        {
            WorkshopGoalKind.IntegrityBroken => new PuzzleId("burst_of_motion"),
            WorkshopGoalKind.ActivatedAfter => new PuzzleId("delayed_signal"),
            _ => new PuzzleId("first_principles")
        };
        var definition = PuzzleCatalogue.Definition(id);
        var placements = definition.Placements;
        var slots = placements.Select(row => row.Slot).ToHashSet();
        var existing = definition.Goal.Target;
        var missing = new AuthoredSlot("inventory_target");
        var fixedPart = placements.Single(row => row.Slot == existing).Instance.Part;
        var first = definition.Inventory[0] with { GoalTarget = true, Part = fixedPart };
        var incompatible = definition.Inventory[0] with
        {
            GoalTarget = true,
            Part = kind == WorkshopGoalKind.ActivatedAfter ? new("ramp") : definition.Inventory[0].Part
        };

        AuthoredGoal Parse(AuthoredSlot target, params AuthoredInventory[] inventory)
        {
            var source = definition.Goal.Source.Value;
            var json = kind switch
            {
                WorkshopGoalKind.IntegrityBroken => JsonSerializer.SerializeToElement(new { owner = target.Value, observation = 1 }),
                WorkshopGoalKind.ActivatedAfter => JsonSerializer.SerializeToElement(new
                    { source, target = target.Value, minimum_seconds = 0, source_node = "signal", target_node = "signal" }),
                _ => JsonSerializer.SerializeToElement(new { source, target = target.Value, minimum_seconds = 0 })
            };
            var fields = json.EnumerateObject().ToDictionary(item => item.Name, item => item.Value);
            const string where = "target authority";
            var parsed = kind == WorkshopGoalKind.IntegrityBroken
                ? PuzzleDefinitionReader.ParseIntegrityGoal(kind, fields, slots, placements, inventory, where)
                : PuzzleDefinitionReader.ParseOwnerGoal(kind, GoalRoute.Get(kind), fields, slots, placements, inventory, where);
            Assert.Equal(target == existing, parsed.Target.IsFixed);
            return parsed.Goal;
        }

        Assert.Equal(existing, Parse(existing, first, incompatible).Target);
        Assert.Equal(existing, Parse(existing, incompatible).Target);
        Assert.Equal(missing, Parse(missing, first).Target);
        if (kind is WorkshopGoalKind.ActivatedAfter or WorkshopGoalKind.IntegrityBroken)
        {
            var wrongPart = Assert.Throws<InvalidDataException>(() => Parse(missing, incompatible));
            Assert.Contains(kind == WorkshopGoalKind.IntegrityBroken ? "missing local integrity observation" : "missing local signal node",
                wrongPart.Message, StringComparison.Ordinal);
        }
        foreach (var inventory in new[] { Array.Empty<AuthoredInventory>(), new[] { first, incompatible } })
        {
            var refused = Assert.Throws<InvalidDataException>(() => Parse(missing, inventory));
            Assert.Contains(kind == WorkshopGoalKind.IntegrityBroken ? "invalid integrity owner or observation" : "invalid authored references or duration",
                refused.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void FixedGoalSpareInventoryKeepsTheThreeAuthoredBoundaries()
    {
        var content = ReadAuthored();
        JsonNode Lesson(string id) => content.Single(item => item!["id"]!.GetValue<string>() == id)!;
        var fixedLesson = Lesson("first_principles").DeepClone();
        var stock = fixedLesson["inventory"]!.AsArray();
        var firstStock = Lesson("burst_of_motion")["inventory"]![0]!.DeepClone();
        firstStock["goal_target"] = true;
        stock.Add(firstStock);
        stock.Add(Lesson("ready_to_rebound")["inventory"]![0]!.DeepClone());
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        var supply = core.Supply;
        var id = new PuzzleId("first_principles");
        PuzzleDefinition Parse(JsonNode lesson) => PuzzleCatalogue.ReadDefinitions(core, bundle,
            new JsonArray(lesson.DeepClone()).ToJsonString())[id];

        var definition = Parse(fixedLesson);
        var settings = WorkshopCadenceSettings.Default();
        var precision = new PuzzlePrecision(.45f);
        var initial = PuzzleCatalogue.Create(definition, supply, bundle, new(1), settings, new(100), precision);
        var solution = PuzzleCatalogue.CreateSolution(definition, supply, bundle, new(2), settings, new(100), precision);
        Assert.Equal(initial.Puzzle.Goal, solution.Puzzle.Goal);
        var ramp = solution.Instances.First(instance => !instance.Locked);
        var ordinary = PuzzleCatalogue.WithInstance(bundle, definition, initial, ramp);
        ordinary.Validate(supply, bundle, definition);
        Assert.Equal(initial.Puzzle.Goal, ordinary.Puzzle.Goal);
        Assert.Equal(ramp, ordinary.Instances.Single(row => row.Id == ramp.Id));

        var usesStock = fixedLesson.DeepClone();
        var spareSolution = Lesson("ready_to_rebound")["solution"]![0]!.DeepClone();
        usesStock["solution"]!.AsArray().Add(spareSolution);
        Assert.Contains("incorrect goal target slot", Assert.Throws<InvalidDataException>(() => Parse(usesStock)).Message,
            StringComparison.Ordinal);
        spareSolution["instance"]!["locked"] = true;
        Assert.Contains("locked, unsupported or excess inventory", Assert.Throws<InvalidDataException>(() => Parse(usesStock)).Message,
            StringComparison.Ordinal);

        IWorkshopInstance FirstStock() => Part("bowling", new(120), 12);
        IWorkshopInstance LaterStock() => Part("basket", new(121), 16);
        WorkshopConstruction Import(IWorkshopInstance raw)
        {
            var row = definition.Inventory.Single(item => item.Part == raw.PartId);
            return ordinary with { Instances = ordinary.Instances.With(row.Configure(bundle, raw, precision)) };
        }

        void PuzzleRefusal(string message, Action edit)
        {
            var rejection = Assert.Throws<WorkshopEditRejectedException>(edit);
            Assert.Equal(WorkshopEditRejection.PuzzleSettings, rejection.Reason);
            Assert.Equal(message, rejection.Message);
        }

        var firstOnly = Import(FirstStock());
        var laterOnly = Import(LaterStock());
        PuzzleRefusal("Placed goal owner changed.", () => firstOnly.Validate(supply, bundle, definition));
        laterOnly.Validate(supply, bundle, definition);
        Assert.Equal(initial.Puzzle.Goal, laterOnly.Puzzle.Goal);
        foreach (var (incumbent, spare) in new[] { (firstOnly, FirstStock()), (laterOnly, LaterStock()) })
        {
            var live = PuzzleCatalogue.WithInstance(bundle, definition, incumbent, spare);
            Assert.Equal(spare.Id, live.Puzzle.Goal.Target);
            PuzzleRefusal("Authored goal changed.", () => live.Validate(supply, bundle, definition));
            PuzzleRefusal("Authored goal changed.", () =>
                PuzzleCatalogue.WithPrecision(supply, bundle, definition, incumbent, new(.65f)));
            Assert.Equal(initial.Puzzle.Goal, incumbent.Puzzle.Goal);
            Assert.Equal(precision, incumbent.Puzzle.Precision);
            Assert.Contains(incumbent.Instances, row => row.Id == spare.Id);
        }

        var proposed = PuzzleCatalogue.WithInstance(bundle, definition, laterOnly, LaterStock());
        Assert.Equal("Construction revision must be nonzero.", Assert.Throws<ArgumentException>(() =>
            (proposed with { Revision = default }).Validate(supply, bundle, definition)).Message);
        PuzzleRefusal("Authored goal changed.", () => proposed.Validate(supply, bundle, definition));
        laterOnly.Validate(supply, bundle, definition);
        Assert.Equal(initial.Puzzle.Goal, laterOnly.Puzzle.Goal);
    }

    [Fact]
    public void LocalActivatedAfterSolutionCompilesWithItsAuthoredSettings()
    {
        var catalogue = ReadAuthored();
        JsonNode Lesson(string id) => catalogue.Single(item => item!["id"]!.GetValue<string>() == id)!;
        var local = Lesson("delayed_signal").DeepClone();
        local["goal"]!["minimum_seconds"] = 1.5f;
        local["inventory"]!.AsArray().Add(Lesson("ready_to_rebound")["inventory"]![0]!.DeepClone());
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        var id = new PuzzleId("delayed_signal");
        const string where = "local activated-after definition";
        var definition = PuzzleCatalogue.ReadDefinitions(core, bundle, new JsonArray(local).ToJsonString())[id];
        var solution = PuzzleCatalogue.CreateSolution(definition, core.Supply, bundle, new(1), WorkshopCadenceSettings.Default(), new(100), new(.45f));
        Assert.Equal(id, solution.Puzzle.Id);
        var goal = solution.Puzzle.Goal;
        Assert.Equal(new DurationSeconds(1.5f), goal.MinimumDuration);
        Assert.Equal((WorkshopGoalKind.ActivatedAfter, new GpuBodyId(101), new GpuBodyId(102)), (goal.Kind, goal.Body, goal.Target));
        var compiled = WorkshopActivationCompiler.Compile(core, bundle, solution, definition);
        var identities = solution.Instances.Identities;
        var source = identities[goal.Body].Signals[goal.SourceNode].Node;
        var target = identities[goal.Target].Signals[goal.TargetNode].Node;
        Assert.Contains(compiled.Nodes.ToArray(), row => row.Id == source && row.Owner == goal.Body && row.Kind == ActivationNodeKind.ContactSource);
        Assert.Contains(compiled.Nodes.ToArray(), row => row.Id == target && row.Owner == goal.Target && row.Kind == ActivationNodeKind.StickyFirstInput);
        PuzzleDefinitionReader.CheckActivation(core, bundle, solution, definition, where);

        // An independently parsed lesson has identical settings and layout, but owns a different ID.
        var foreignLesson = local.DeepClone();
        foreignLesson["id"] = "first_principles";
        var foreign = PuzzleCatalogue.ReadDefinitions(core, bundle,
            new JsonArray(foreignLesson).ToJsonString())[new("first_principles")];
        var mismatch = Assert.Throws<WorkshopEditRejectedException>(() =>
            WorkshopActivationCompiler.Compile(core, bundle, solution, foreign));
        Assert.Equal((WorkshopEditRejection.PuzzleSettings, "Authored puzzle settings changed."), (mismatch.Reason, mismatch.Message));
        Assert.Equal("Construction revision must be nonzero.", Assert.Throws<ArgumentException>(() =>
            WorkshopActivationCompiler.Compile(core, bundle, solution with { Revision = default }, foreign)).Message);
        Assert.Contains(WorkshopActivationCompiler.Compile(core, bundle, solution, definition).Nodes.ToArray(), row => row.Id == target);

        var changed = solution with { Puzzle = solution.Puzzle with { Goal = goal with { MinimumDuration = new(2) } } };
        var refused = Assert.Throws<WorkshopEditRejectedException>(() =>
            PuzzleDefinitionReader.CheckActivation(core, bundle, changed, definition, where));
        Assert.Equal((WorkshopEditRejection.PuzzleSettings, "Authored goal changed."), (refused.Reason, refused.Message));
        Assert.Equal("Construction revision must be nonzero.", Assert.Throws<ArgumentException>(() =>
            PuzzleDefinitionReader.CheckActivation(core, bundle, changed with { Revision = default }, definition, where)).Message);
    }

    [Fact]
    public void InventoryGoalRetargetsARealReadyToReboundPlacement()
    {
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        var id = new PuzzleId("ready_to_rebound");
        var definition = PuzzleCatalogue.Definition(id);
        var initial = PuzzleCatalogue.Create(core.Supply, bundle, id, new(1), WorkshopCadenceSettings.Default(), new(100), new(.45f));
        var placed = Part("basket", new(120), 2, 1);
        Assert.NotEqual(initial.Puzzle.Goal.Target, placed.Id);
        var proposal = PuzzleCatalogue.WithInstance(bundle, definition, initial, placed);
        proposal.Validate(core.Supply, bundle, definition);
        proposal.Validate(core.Supply, bundle);
        Assert.Equal(initial.Puzzle.Goal with { Target = placed.Id }, proposal.Puzzle.Goal);
        var refined = PuzzleCatalogue.WithPrecision(core.Supply, bundle, proposal, new(.65f));
        Assert.Equal(proposal.Puzzle.Goal, refined.Puzzle.Goal);
        Assert.Contains(refined.Instances, row => row.Id == placed.Id && row.PartId == placed.PartId);
        Assert.DoesNotContain(initial.Instances, row => row.Id == placed.Id);
    }

    private static WorkshopGoal CanonicalGoal(WorkshopGoalKind kind, ulong first) => kind switch
    {
        WorkshopGoalKind.Captured => new(kind, new(first), new(first + 1)),
        WorkshopGoalKind.ActivatedAfter => new(kind, new(first + 1), new(first + 2), new("signal"), new("signal"), new(1f)),
        WorkshopGoalKind.IntegrityBroken => new(kind, default, default, Integrity: new(new(first), new(1))),
        WorkshopGoalKind.None => default,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static JsonArray ReadAuthored() => JsonNode.Parse(File.ReadAllText(
        Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json")))!.AsArray();

    private static void SetIntegrityGoal(JsonNode row)
    {
        var instance = row["placements"]![0]!["instance"]!;
        instance["part"] = "balloon";
        instance["parameters"] = JsonNode.Parse("""{"mass":0.5,"radius":0.36,"bounce":0.2,"buoyancy":11.5,"drag":0.4}""");
        row["goal"] = JsonNode.Parse("""{"kind":"IntegrityBroken","owner":"fixture_1","observation":1}""");
    }

    [Theory]
    [InlineData(WorkshopGoalKind.None)]
    [InlineData(WorkshopGoalKind.Captured)]
    [InlineData(WorkshopGoalKind.ActivatedAfter)]
    [InlineData(WorkshopGoalKind.IntegrityBroken)]
    public void GoalSaveFieldsKeepBoundaryReasonAndOrder(WorkshopGoalKind kind)
    {
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        var elements = SaveFixture.Elements;
        var id = new PuzzleId(kind switch
        {
            WorkshopGoalKind.ActivatedAfter => "delayed_signal",
            WorkshopGoalKind.IntegrityBroken => "burst_of_motion",
            _ => "first_principles"
        });
        Assert.Contains(id, PuzzleCatalogue.Playable);
        var bench = PuzzleCatalogue.CreateSolution(core.Supply, bundle, id, new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var installed = kind == WorkshopGoalKind.None ? bench with { Puzzle = default } : bench;
        var original = installed.Puzzle.Goal;
        Assert.Equal(CanonicalGoal(kind, 1), original);
        var encoded = WorkshopSaveCodec.Encode(core.Supply, bundle, new(installed, new(101)));
        var decoded = WorkshopSaveCodec.Decode(core.Codecs.Commands, core.Supply, bundle, elements, encoded);
        Assert.Equal((installed.Puzzle.Id, CanonicalGoal(kind, 1)), (decoded.Construction.Puzzle.Id, decoded.Construction.Puzzle.Goal));
        if (kind == WorkshopGoalKind.ActivatedAfter)
        {
            var foreign = original with { SourceNode = new("unowned") };
            var forged = SaveFixture.Forged(bench with { Puzzle = bench.Puzzle with { Goal = foreign } }, 101);
            Assert.Equal(WorkshopEditRejection.PuzzleSettings, Assert.Throws<WorkshopEditRejectedException>(() =>
                WorkshopSaveCodec.Decode(core.Codecs.Commands, core.Supply, bundle, elements, forged)).Reason);
        }

        var malformed = kind switch
        {
            WorkshopGoalKind.Captured => original with { Target = original.Body },
            WorkshopGoalKind.ActivatedAfter => original with { TargetNode = default },
            WorkshopGoalKind.IntegrityBroken => original with { Integrity = new(new(1), default) },
            _ => original with { Body = new(1) }
        };
        void Refuse(WorkshopGoal candidate, WorkshopSaveRejection reason, string message)
        {
            var forged = SaveFixture.Forged(bench with { Puzzle = bench.Puzzle with { Goal = candidate } }, 101);
            var error = SaveFixture.Refused(reason, () => WorkshopSaveCodec.Decode(core.Codecs.Commands, core.Supply, bundle, elements, forged));
            Assert.Contains(message, error.Message, StringComparison.Ordinal);
        }
        Refuse(malformed, WorkshopSaveRejection.OutOfRange, "not a supported named goal");
        Refuse(malformed with { MinimumDuration = new(121) }, WorkshopSaveRejection.OutOfRange, "goal delay is outside its range");
        Refuse(malformed with { MinimumDuration = new(float.NaN) }, WorkshopSaveRejection.NonFinite, "non-finite precision or goal delay");
        Refuse(malformed with { Kind = (WorkshopGoalKind)255, MinimumDuration = new(float.NaN) }, WorkshopSaveRejection.UndefinedEnum, "undefined puzzle, placement or goal");

        // Present but blank node text is refused as an unsupported goal before the goal maps. The domain cannot hold blank text,
        // so the stored marker is blanked in the forged input.
        const string marker = "blank_node_marker";
        foreach (var named in new[] { original with { SourceNode = new(marker) }, original with { TargetNode = new(marker) } })
        {
            var forged = SaveFixture.Forged(bench with { Puzzle = bench.Puzzle with { Goal = named } }, 101);
            var text = System.Text.Encoding.UTF8.GetBytes(marker);
            var at = forged.AsSpan().IndexOf(text);
            Assert.True(at >= 0);
            Assert.Equal(-1, forged.AsSpan(at + 1).IndexOf(text));
            forged.AsSpan(at, text.Length).Fill((byte)' ');
            var error = SaveFixture.Refused(WorkshopSaveRejection.OutOfRange,
                () => WorkshopSaveCodec.Decode(core.Codecs.Commands, core.Supply, bundle, elements, forged));
            Assert.Contains("not a supported named goal", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(-1f, false)]
    [InlineData(0f, true)]
    [InlineData(.125f, true)]
    [InlineData(120f, true)]
    [InlineData(121f, false)]
    public void AuthoredGoalDurationUsesTheSameClosedRange(float seconds, bool admitted)
    {
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        var id = new PuzzleId("delayed_signal");
        var json = ReadAuthored();
        var authored = json.Single(item => item!["id"]!.GetValue<string>() == id.Value)!;
        authored["goal"]!["minimum_seconds"] = seconds;
        authored["run_seconds"] = 300f; // the longest Run, so that only the goal's own range decides
        var original = PuzzleCatalogue.CreateSolution(core.Supply, bundle, id, new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var goal = original.Puzzle.Goal with { MinimumDuration = new(seconds) };
        var bench = original with { Puzzle = original.Puzzle with { Goal = goal }, Settings = original.Settings with { RunLength = new(300f) } };

        if (!admitted)
        {
            AssertGoalDurationRefusals(json, bench, goal);
            return;
        }
        goal.Validate();
        var arrival = new ActivationTime(checked((uint)(seconds * WorkshopCadenceSettings.PhysicalFrequency)), 0);
        Assert.True(WorkshopGoalEvaluator.ElapsedAtLeast(default, arrival, goal.MinimumDuration));
        if (arrival.Ordinal != 0)
            Assert.False(WorkshopGoalEvaluator.ElapsedAtLeast(default, new(arrival.Ordinal - 1, 0), goal.MinimumDuration));
        var definition = PuzzleCatalogue.ReadDefinitions(core, bundle, json.ToJsonString())[id];
        var built = definition.CreateSolution(bundle, new(2), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        Assert.Equal(goal, built.Puzzle.Goal);
        var encoded = SaveFixture.Forged(bench, 101);
        var saved = WorkshopSaveCodec.Open(core.Codecs.Commands, encoded);
        WorkshopSavePrevalidation.Check(core.Supply, saved, SaveFixture.Elements);
        // Structural range admission precedes the immutable shipped lesson check.
        var catalogue = Assert.Throws<WorkshopEditRejectedException>(() =>
            WorkshopSaveCodec.Decode(core.Codecs.Commands, core.Supply, bundle, SaveFixture.Elements, encoded));
        Assert.Equal(WorkshopEditRejection.PuzzleSettings, catalogue.Reason);
        Assert.Equal("Authored puzzle settings changed.", catalogue.Message);
    }

    private static void AssertGoalDurationRefusals(JsonArray authored, WorkshopConstruction bench, WorkshopGoal goal)
    {
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        const string domain = "Physical declaration exceeds its admitted domain.";
        Assert.Equal(domain, Assert.Throws<ArgumentException>(() => goal.Validate()).Message);
        Assert.Equal(domain, Assert.Throws<ArgumentException>(() =>
            WorkshopGoalEvaluator.ElapsedAtLeast(default, default, goal.MinimumDuration)).Message);
        Assert.Equal("Unsupported named goal.", Assert.Throws<ArgumentException>(() =>
            (goal with { TargetNode = default }).Validate()).Message);
        Assert.Equal("Invalid activation occurrence time.", Assert.Throws<ArgumentException>(() =>
            WorkshopGoalEvaluator.ElapsedAtLeast(new(0, -1), default, goal.MinimumDuration)).Message);
        Assert.Contains("invalid authored references or duration", Assert.Throws<InvalidDataException>(() =>
            PuzzleCatalogue.ReadDefinitions(core, bundle, authored.ToJsonString())).Message, StringComparison.Ordinal);
        var bytes = SaveFixture.Forged(bench, 101);
        var error = SaveFixture.Refused(WorkshopSaveRejection.OutOfRange, () =>
            WorkshopSaveCodec.Decode(core.Codecs.Commands, core.Supply, bundle, SaveFixture.Elements, bytes));
        Assert.Contains("goal delay is outside its range", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SignalTerminal.Input, PortDirection.Input)]
    [InlineData(SignalTerminal.Set, PortDirection.Input)]
    [InlineData(SignalTerminal.Reset, PortDirection.Input)]
    [InlineData(SignalTerminal.Output, PortDirection.Output)]
    public void TerminalRoutesOnlyItsAdmittedSignalKinds(SignalTerminal terminal, PortDirection direction)
    {
        Assert.Equal(direction, SignalTerminals.Direction(terminal));
        if (terminal == SignalTerminal.Input) CheckPulsePortDirection();
        var pulse = PortSignalKind.Pulse;
        var level = PortSignalKind.Level;
        (string Package, PortSignalKind? Input, PortSignalKind? Set, PortSignalKind? Reset, PortSignalKind? Output)[] ports =
        [
            ("switch", null, null, null, pulse), ("lamp", level, null, null, null), ("delay", pulse, null, null, pulse),
            ("hold_timer", pulse, null, null, null), ("domino", null, null, null, pulse),
            ("ball_detector", null, null, null, pulse), ("pressure_plate", null, null, null, level),
            ("clock", null, null, null, pulse), ("counter", pulse, null, pulse, pulse), ("latch", null, pulse, pulse, level),
            ("cannon", pulse, null, null, null)
        ];
        foreach (var (package, input, set, reset, output) in ports)
        {
            var entry = TestBundle.Entry(new(package));
            var node = Assert.Single(entry.Signal!.Nodes);
            var expected = terminal switch
                { SignalTerminal.Output => output, SignalTerminal.Input => input, SignalTerminal.Set => set, _ => reset };
            Assert.Equal(expected, SignalTerminals.Kind(node, terminal));
            foreach (var binding in entry.Signal.Ports.Where(binding => binding.Endpoint.Terminal == terminal))
            {
                var port = Assert.Single(entry.Ports, port => port.Id == binding.Port);
                Assert.Equal((expected, direction), (port.Signal, port.Direction));
            }
        }
    }

    private static void CheckPulsePortDirection()
    {
        var delay = TestBundle.Entry(new("delay"));
        var signal = delay.Signal!;
        var input = Assert.Single(signal.Ports, port => port.Endpoint.Terminal == SignalTerminal.Input);
        var timer = Assert.Single(signal.Nodes);
        Assert.Equal(PortSignalKind.Pulse, SignalTerminals.Kind(timer, SignalTerminal.Input));
        Assert.Equal(PortSignalKind.Pulse, SignalTerminals.Kind(timer, SignalTerminal.Output));
        Assert.Empty(BundleValidator.Validate([new("delay", delay)]));
        var redirected = input with { Endpoint = input.Endpoint with { Terminal = SignalTerminal.Output } };
        var ports = signal.Ports.Select(port => port == input ? redirected : port).ToArray();
        var errors = BundleValidator.Validate([new("delay", delay with { Signal = signal with { Ports = ports } })]);
        Assert.Contains(errors, error => error.Code == BundleErrorCode.OutOfRange && error.Detail == "delay.Signal.Port.Terminal");
    }

    [Theory]
    [InlineData(TimerCompletionPolicy.Latch, "delay", TimerBoundary.BeforePhysics, TimerElapsedSignal.Activation)]
    [InlineData(TimerCompletionPolicy.Rearm, "hold_timer", TimerBoundary.BeforeNetworks, TimerElapsedSignal.None)]
    public void TimerPolicyPreservesElapsedSignalAndBoundary(TimerCompletionPolicy policy, string package, TimerBoundary boundary,
        TimerElapsedSignal signal)
    {
        var entry = TestBundle.Entry(new(package));
        var timer = Assert.IsType<SignalTimerDescriptor>(Assert.Single(entry.Signal!.Nodes));
        Assert.Equal((policy, boundary, signal), (timer.Completion, timer.Boundary, timer.ElapsedSignal));
        Assert.Empty(BundleValidator.Validate([new(package, entry)]));
        var scene = CompiledSceneFixture.Compile(Bench([Part(package, Owner, 0)]));
        var saved = Assert.Single(scene.Activation.Nodes.ToArray());
        Assert.Equal((policy, boundary, signal), (saved.Completion, saved.Boundary, saved.ElapsedSignal));
        var wrong = timer with { Boundary = boundary == TimerBoundary.BeforePhysics ? TimerBoundary.BeforeNetworks : TimerBoundary.BeforePhysics };
        Assert.Contains(BundleValidator.Validate([new(package, entry with { Signal = entry.Signal with { Nodes = [wrong] } })]),
            error => error.Detail.EndsWith(".Signal.Timer", StringComparison.Ordinal));

        var provenance = ActivationTestTicks.ContactScene(Owner);
        var source = Node(ActivationNodeKind.ContactSource, 21) with { Trigger = ActivationTestTicks.ContactId(provenance, Owner) };
        var target = Node(ActivationNodeKind.Timer) with { Completion = policy, Boundary = boundary, ElapsedSignal = signal, DurationTicks = 2 };
        var lamp = Node(ActivationNodeKind.StickyFirstInput, 84);
        var inputEdge = new ActivationEdge(source.Id, target.Id, PortRole.ActivationIn);
        var outputEdge = new ActivationEdge(target.Id, lamp.Id, PortRole.ActivationIn);
        var contact = new CompiledSignalContact(new(301), target.Owner, target.Id, SignalContactState.TimerCounting);
        ActivationEdge[] edges;
        if (policy == TimerCompletionPolicy.Rearm)
        {
            AssertEdgeRefusal([source, target, lamp], [inputEdge, outputEdge]);
            edges = [inputEdge];
        }
        else edges = [inputEdge, outputEdge];
        var network = new ActivationNetwork([source, target, lamp], edges, contacts: [contact]);
        var state = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        var input = ActivationTestTicks.Hit(provenance, source.Owner, 1);
        var first = network.ConsumeScheduled(network.AdvanceScheduled(state, new(1), provenance), [input], new(1), [], [], default, []);
        Assert.Equal((ActivationTimerPhase.Counting, 1UL, 3UL), (first.Timers[0].Phase, first.Timers[0].StartedTick, first.Timers[0].DueTick));
        var prior = network.ConsumeScheduled(network.AdvanceScheduled(first, new(2), provenance), [], new(2), [], [], default, []);
        Assert.Equal(ActivationTimerPhase.Counting, prior.Timers[0].Phase);
        Assert.Equal(ActivationPhase.Clear, Latch(prior, target.Id).Phase);
        Assert.True(network.ContactClosed(prior.Activations, prior.Timers, contact.Contact));
        var due = network.AdvanceScheduled(prior, new(3), provenance);
        Assert.False(network.ContactClosed(due.State.Activations, due.State.Timers, contact.Contact));
        Assert.Equal(ActivationPhase.Clear, Latch(due.State, lamp.Id).Phase);
        var committed = network.ConsumeScheduled(due, [], new(3), [], [], default, []);
        if (policy == TimerCompletionPolicy.Latch)
        {
            Assert.Equal(ActivationTimerPhase.Finished, committed.Timers[0].Phase);
            var elapsed = Assert.Single(Transitions(committed));
            Assert.Equal((target.Id, ActivationOccurrenceKind.TimerElapsed, new ActivationTime(12, 0)),
                (elapsed.Node, elapsed.Occurrence.Kind, elapsed.Occurrence.Time));
            Assert.Equal(first.Timers[0].Input.Cause, elapsed.Occurrence.Cause);
            Assert.Equal(elapsed.Occurrence, Assert.Single(due.Deferred.ToArray()));
            Assert.Equal(elapsed.Occurrence, Latch(committed, lamp.Id).Occurrence);
        }
        else
        {
            Assert.Equal(ActivationTimerState.Ready(target.Id), due.State.Timers[0]);
            Assert.True(due.Deferred.IsEmpty);
            Assert.Equal(ActivationTimerState.Ready(target.Id), committed.Timers[0]);
            Assert.Empty(Transitions(committed));
            Assert.Equal(ActivationPhase.Clear, Latch(committed, target.Id).Phase);
        }
    }

    [Theory]
    [InlineData(PhysicalRequestTargetKind.None)]
    [InlineData(PhysicalRequestTargetKind.Retention)]
    [InlineData(PhysicalRequestTargetKind.FiniteWorkActuator)]
    public async Task RequestTargetsKeepTypedIdentityAndFirstRefusal(PhysicalRequestTargetKind kind)
    {
        var spring = new GpuBodyId(6);
        var cannon = new GpuBodyId(1);
        var machine = CannonIntegrationTests.Vertical(powered: false);
        var bench = machine with { Instances = machine.Instances.With(Part("wound_spring", spring, -10)) };
        var scene = CompiledSceneFixture.Compile(bench);
        var nodes = scene.Activation.Nodes.ToArray();
        var owner = kind == PhysicalRequestTargetKind.Retention ? spring : cannon;
        var node = Assert.Single(nodes, row => row.Owner == owner);
        var entry = TestBundle.Entry(new(owner == spring ? "wound_spring" : "cannon"));
        var descriptor = Assert.IsType<SignalPhysicalRequestDescriptor>(Assert.Single(entry.Signal!.Nodes));
        Assert.Equal(PhysicalRequestOperation.Release, node.RequestOperation);
        Assert.True(descriptor.Target.IsValid);
        var identities = bench.Instances.Identities[owner];
        var valid = owner == spring
            ? PhysicalRequestTarget.ForRetention(Assert.Single(identities.Retentions).Value)
            : PhysicalRequestTarget.ForActuator(Assert.Single(identities.FiniteWorkActuators).Value);
        Assert.Equal(valid, node.RequestTarget);
        var badLocal = descriptor with { Target = descriptor.Target with { Kind = kind == PhysicalRequestTargetKind.None ? kind : (PhysicalRequestTargetKind)255 } };
        Assert.Contains(BundleValidator.Validate([new(entry.Metadata.Id, entry with { Signal = entry.Signal with { Nodes = [badLocal] } })]),
            error => error.Detail.EndsWith(".Signal.PhysicalRequest", StringComparison.Ordinal));

        if (kind != PhysicalRequestTargetKind.None)
        {
            Assert.Equal(kind, descriptor.Target.Kind);
            var foreign = node with { Owner = owner == spring ? cannon : spring };
            var invalidNodes = nodes.Select(row => row.Id == foreign.Id ? foreign : row).ToArray();
            var invalid = new ActivationNetwork(invalidNodes, scene.Activation.Edges);
            Assert.Equal("Physical request names a foreign capability.", Assert.Throws<ArgumentException>(() =>
                new WorkshopCompiledScene(scene.Identity, scene.Revision, scene.Settings, scene.Physics, invalid,
                    scene.Presentation, scene.Owners, scene.RunControls, scene.MechanicalLinks)).Message);
        }

        var profile = new WorkshopGpuProfile(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1));
        var source = PhysicsGpuAbi.Admission(scene.Physics, new(1), profile);
        if (owner == cannon)
        {
            await using var harness = await WorkshopIntegrationHarness.Initialized(bench.Settings, observeWorld: true);
            await harness.Require(WorkshopCommandKind.Construct, bench);
            await harness.Run();
            // A four-second stall guard allows the payload to settle into the chamber.
            for (var tick = 0; tick < 480 && harness.Committed.ChamberRegions[0].Phase != ChamberPhase.Seated; tick++)
                await harness.Advance(1);
            Assert.Equal(ChamberPhase.Seated, harness.Committed.ChamberRegions[0].Phase);
            Assert.Null(harness.Committed.FiniteWorkActuators[0].LastResult);
            source = harness.CommittedWorld.ToArray();
        }
        var candidate = new byte[source.Length];
        var layout = PhysicsGpuAbi.Layout(source);
        var engine = new WorkshopPhysicsEngine();
        var request = new PhysicalRequestInput(valid, PhysicalRequestOperation.Release, Occurrence(node, ActivationOccurrenceKind.Contact, 1));
        var inputs = new PhysicsTickInputs(new ElectricalEnable[layout.ElectricalSources],
            Enumerable.Repeat(Array.Empty<int>(), layout.Prismatics + layout.Revolutes).ToArray())
        {
            DriveStores = Enumerable.Repeat(-1, layout.Prismatics + layout.Revolutes).ToArray(),
            TransmissionClosed = new bool[layout.MechanicalTransmissions],
            StorageRoutes = new bool[layout.ElectricalBindings]
        };
        void Advance(params PhysicalRequestInput[] requests) =>
            engine.Advance(source, candidate, inputs with { PhysicalRequests = requests }, PhysicsInteractionSnapshot.Empty);
        void Refuse(string reason, params PhysicalRequestInput[] requests) =>
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() => Advance(requests)).Message);

        var malformed = kind == PhysicalRequestTargetKind.None ? default(PhysicalRequestTarget) : new(kind, new(17), new(19), new(23));
        Refuse("Invalid activation provenance.", request with { Target = malformed, Occurrence = request.Occurrence with { Cause = default } });
        Refuse("Invalid or duplicate physical request.", request with { Target = malformed });
        Refuse("Invalid or duplicate physical request.", request with { Target = valid with { Kind = (PhysicalRequestTargetKind)255 } });
        Refuse("Invalid or duplicate physical request.", request with { Operation = (PhysicalRequestOperation)255 });
        Refuse("Invalid or duplicate physical request.", request, request);
        var absent = owner == spring ? PhysicalRequestTarget.ForRetention(new(ulong.MaxValue)) : PhysicalRequestTarget.ForActuator(new(ulong.MaxValue));
        Refuse("Unknown physical request target.", request with { Target = absent }, request with { Target = malformed });
        Advance();
        if (owner == cannon)
            Assert.Null(Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate)).LastResult);
        Advance(request);
        Assert.Equal(PhysicsFailure.None, PhysicsGpuAbi.ReadFailure(candidate));
        if (owner == spring)
            Assert.Equal(RetentionRequestResult.Empty, Assert.Single(PhysicsGpuAbi.ReadRetentions(candidate)).RequestResult);
        else
        {
            var result = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate));
            Assert.Equal((valid.Actuator, FiniteWorkRequestResult.Uncharged, 0u), (result.Id, result.LastResult, result.OccurrenceCount));
        }
    }

    [Theory]
    [InlineData("delay", "delay_seconds")]
    [InlineData("switch", "trigger_threshold")]
    [InlineData("pressure_plate", "minimum_mass")]
    [InlineData("clock", "interval_seconds")]
    [InlineData("counter", "target_count")]
    [InlineData("lamp", null)]
    [InlineData("domino", null)]
    [InlineData("ball_detector", null)]
    [InlineData("latch", null)]
    [InlineData("cannon", null)]
    public void ParametersFollowTheirDeclaredSignalBinding(string package, string? parameter)
    {
        var entry = TestBundle.Entry(new(package));
        const string unused = "fixture_parameter";
        var isolated = entry with
        {
            Metadata = entry.Metadata with { Parameters = [.. entry.Metadata.Parameters, new(unused, "Fixture parameter", ParameterUnit.Second, ParameterKind.Real, .1f, 2f, 1f, [])] },
            Mechanical = null, Electrical = null, Ports = [], MaterialBindings = [], ColliderBindings = [], SnapSockets = null,
            Presentation = entry.Presentation with { Bindings = [], Parameters = [], Sizing = null }
        };
        Assert.False(RunControlBindings.IsBoundToNonLane(isolated, unused));
        if (parameter is not null) Assert.True(RunControlBindings.IsBoundToNonLane(isolated, parameter));
        else Assert.All(isolated.Metadata.Parameters, metadata => Assert.False(RunControlBindings.IsBoundToNonLane(isolated, metadata.Key)));
    }

    [Fact]
    public async Task IndependentDeclaredRoutesSurviveSiblingReorderingAndReset()
    {
        var owner = new GpuBodyId(11);
        var battery = new GpuBodyId(5);
        var part = new PartId("signal_route_fixture");
        var original = TestBundle.Entry(new("clock"));
        SignalNodeId fast = new("fast"), slow = new("slow"), lamp = new("indicator"), memory = new("memory");
        SignalNodeDescriptor[] nodes =
        [
            new SignalOscillatorDescriptor(fast, new("fast_seconds"), new("consumer")),
            new SignalOscillatorDescriptor(slow, new("slow_seconds"), new("consumer")),
            new SignalIndicatorDescriptor(lamp), new SignalMemoryDescriptor(memory)
        ];
        SignalEdge Edge(SignalNodeId source) => new(new(source, SignalTerminal.Output), new(lamp, SignalTerminal.Input));
        var fixture = original with
        {
            Metadata = original.Metadata with { Id = part.Value, PaletteOrder = 500,
                Parameters = [new("fast_seconds", "Fast seconds", ParameterUnit.Second, ParameterKind.Real, .1f, 2f, .1f, []),
                    new("slow_seconds", "Slow seconds", ParameterUnit.Second, ParameterKind.Real, .1f, 2f, .2f, [])] },
            Ports = original.Ports.Where(port => port.Domain == SimulationDomain.Electrical).ToArray(),
            Signal = new(nodes, [Edge(fast), Edge(slow)], []),
            Events = [new(SimulationEventKind.TriggerActivated, fast), new(SimulationEventKind.TriggerActivated, slow), new(SimulationEventKind.MemoryChanged, memory)],
            Presentation = original.Presentation with { Bindings = [] }
        };
        var mixed = fixture with { Signal = fixture.Signal! with { Edges = [Edge(fast), Edge(memory)] } };
        Assert.Contains(BundleValidator.Validate([new(part.Value, mixed)]),
            error => error.Detail.EndsWith(".Signal.Topology", StringComparison.Ordinal));

        ActivationNodeId? fastId = null;
        foreach (var entry in new[] { fixture, fixture with { Signal = fixture.Signal! with { Nodes = nodes.Reverse().ToArray(),
                     Edges = [Edge(slow), Edge(fast)] } } })
        {
            Assert.Empty(BundleValidator.Validate([new(part.Value, entry)]));
            await using var host = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
            using var declarations = DeclaredPhysics.Scoped([entry]);
            using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(part, entry.Ports)]));
            var bench = Bench([PlacedParts.Battery(battery, -5, 3, 0), Part(part.Value, owner, 0)], new(
                new WorkshopConnection(battery, new PortId("Supply"), owner, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)));
            await host.Require(WorkshopCommandKind.Construct, bench);
            await host.Run();
            var ids = bench.Instances.Identities[owner].Signals;
            fastId ??= ids[fast].Node;
            Assert.Equal(fastId.Value, ids[fast].Node);
            await host.Advance(24);
            var read = host.Committed;
            var lampValue = Enumerable.Range(0, read.Activations.Count).Select(i => read.Activations[i]).Single(row => row.Node == ids[lamp].Node);
            Assert.Equal((ActivationPhase.Latched, ids[fast].Node), (lampValue.Phase, lampValue.Emitter));
            var goal = new WorkshopGoal(WorkshopGoalKind.ActivatedAfter, owner, owner, fast, slow, new(.1f));
            Assert.Equal(WorkshopGoalPhase.Solved, WorkshopGoalEvaluator.Evaluate(goal, read, read.Epoch, bench.Instances.Identities, host.Simulation.Scene.Physics));
            var pulses = host.Of(SimulationEventKind.TriggerActivated).ToArray();
            Assert.Equal(2, pulses.Count(record => record.Source.Value == ids[fast].Node.Value));
            var slowPulse = Assert.Single(pulses, record => record.Source.Value == ids[slow].Node.Value);
            Assert.True(pulses[0].Ordinal < slowPulse.Ordinal);
            await host.Reset();
            Assert.Equal(bench.Instances, host.Construction.Instances);
            Assert.Equal(WorkshopGoalPhase.Waiting, WorkshopGoalEvaluator.Evaluate(goal, host.Committed, host.Committed.Epoch, bench.Instances.Identities, host.Simulation.Scene.Physics));
        }
    }
}
