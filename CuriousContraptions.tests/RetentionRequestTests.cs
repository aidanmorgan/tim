using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed class RetentionRequestTests
{
    [Fact]
    public void SimultaneousSourcesCoalesceByOccurrenceAndExactTargetThenExpire()
    {
        var scene = ActivationTestTicks.ContactScene(new(1), new(2));
        var network = new ActivationNetwork([
            new(new(1), new(1), ActivationNodeKind.ContactSource, ActivationTestTicks.ContactId(scene, new(1))),
            new(new(2), new(2), ActivationNodeKind.ContactSource, ActivationTestTicks.ContactId(scene, new(2))),
            new(new(3), new(7), ActivationNodeKind.PhysicalRequest, default, RequestTarget: PhysicalRequestTarget.ForRetention(new(11)), RequestOperation: PhysicalRequestOperation.Release),
            new(new(4), new(7), ActivationNodeKind.PhysicalRequest, default, RequestTarget: PhysicalRequestTarget.ForRetention(new(12)), RequestOperation: PhysicalRequestOperation.Release),
            new(new(5), new(7), ActivationNodeKind.PhysicalRequest, default, RequestTarget: PhysicalRequestTarget.ForActuator(new(11)), RequestOperation: PhysicalRequestOperation.Release),
            new(new(6), new(7), ActivationNodeKind.PhysicalRequest, default, RequestTarget: PhysicalRequestTarget.ForActuator(new(11)), RequestOperation: PhysicalRequestOperation.Release)
        ], [new(new(1), new(3), PortRole.ActivationIn), new(new(2), new(3), PortRole.ActivationIn),
            new(new(1), new(4), PortRole.ActivationIn), new(new(1), new(5), PortRole.ActivationIn), new(new(2), new(5), PortRole.ActivationIn), new(new(2), new(6), PortRole.ActivationIn)]);
        var early = ActivationTestTicks.Hit(scene, new(1), 2);
        var late = ActivationTestTicks.Hit(scene, new(2), 3);
        var initial = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()), [late, early], new(1), []);
        var requests = PhysicalRequestComposition.Compose(network, initial.Activations);
        Assert.Equal(3, requests.Length);
        Assert.Equal(new PrismaticRetentionId(11), requests[0].Target.Retention);
        Assert.Equal(new PrismaticRetentionId(12), requests[1].Target.Retention);
        Assert.Equal(PhysicalRequestTarget.ForActuator(new(11)), requests[2].Target);
        Assert.All(requests, request => Assert.Equal(new ActivationNodeId(1), request.Occurrence.Emitter));
        Assert.All(requests, request => Assert.Equal(new ActivationTime(2, 0f), request.Occurrence.Time));
        var consumed = network.ConsumeScheduled(network.AdvanceScheduled(initial, new(2), scene), [], new(2), [], [], default, []);
        Assert.Empty(PhysicalRequestComposition.Compose(network, consumed.Activations));
        Assert.Equal(3, PhysicalRequestComposition.Compose(network, initial.Activations).Length);
        Assert.Equal(ActivationPhase.Latched, consumed.Activations[0].Phase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SharedResourceRequestsFollowOccurrenceBeforeTargetId(bool reverseDeclarations)
    {
        var scene = ActivationTestTicks.ContactScene(new(1), new(2));
        ActivationNodeDeclaration[] nodes = [
            new(new(1), new(1), ActivationNodeKind.ContactSource, ActivationTestTicks.ContactId(scene, new(1))),
            new(new(2), new(2), ActivationNodeKind.ContactSource, ActivationTestTicks.ContactId(scene, new(2))),
            new(new(3), new(7), ActivationNodeKind.PhysicalRequest, default,
                RequestTarget: PhysicalRequestTarget.ForActuator(new(99)), RequestOperation: PhysicalRequestOperation.Release),
            new(new(4), new(7), ActivationNodeKind.PhysicalRequest, default,
                RequestTarget: PhysicalRequestTarget.ForActuator(new(1)), RequestOperation: PhysicalRequestOperation.Release),
            new(new(5), new(7), ActivationNodeKind.PhysicalRequest, default,
                RequestTarget: PhysicalRequestTarget.ForActuator(new(100)), RequestOperation: PhysicalRequestOperation.Release)
        ];
        if (reverseDeclarations) Array.Reverse(nodes);
        var network = new ActivationNetwork(nodes, [
            new(new(1), new(3), PortRole.ActivationIn),
            new(new(2), new(4), PortRole.ActivationIn),
            new(new(1), new(5), PortRole.ActivationIn)]);
        var early = ActivationTestTicks.Hit(scene, new(1), 2);
        var late = ActivationTestTicks.Hit(scene, new(2), 3);
        var committed = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()), [late, early], new(1), []);
        var requests = PhysicalRequestComposition.Compose(network, committed.Activations);
        // Resource priority is causal; exact actuator ID breaks the common-occurrence tie.
        Assert.Equal(new ulong[] { 99, 100, 1 }, requests.Select(request => request.Target.Actuator.Value));
    }

    // Two requests whose occurrences share a time but come from different emitters are ordered by emitter, before their targets: the
    // emitter-1 request on actuator 100 precedes the emitter-2 request on actuator 1, in either declaration order (failure: an order
    // that skips the emitter key and falls to the target identity, which inverts this pair). A tie on the cause body or collider does
    // not reach the composition: requests from one emitter at one time latch that emitter's one occurrence, so their causes are equal
    // and the target keys decide (SharedResourceRequestsFollowOccurrenceBeforeTargetId).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EqualTimeRequestsFollowTheirEmitterBeforeTheirTarget(bool reverseDeclarations)
    {
        var scene = ActivationTestTicks.ContactScene(new(1), new(2));
        ActivationNodeDeclaration[] nodes = [
            new(new(1), new(1), ActivationNodeKind.ContactSource, ActivationTestTicks.ContactId(scene, new(1))),
            new(new(2), new(2), ActivationNodeKind.ContactSource, ActivationTestTicks.ContactId(scene, new(2))),
            new(new(3), new(7), ActivationNodeKind.PhysicalRequest, default,
                RequestTarget: PhysicalRequestTarget.ForActuator(new(1)), RequestOperation: PhysicalRequestOperation.Release),
            new(new(4), new(7), ActivationNodeKind.PhysicalRequest, default,
                RequestTarget: PhysicalRequestTarget.ForActuator(new(100)), RequestOperation: PhysicalRequestOperation.Release)
        ];
        if (reverseDeclarations) Array.Reverse(nodes);
        var network = new ActivationNetwork(nodes, [new(new(2), new(3), PortRole.ActivationIn), new(new(1), new(4), PortRole.ActivationIn)]);
        var first = ActivationTestTicks.Hit(scene, new(1), 2);
        var second = ActivationTestTicks.Hit(scene, new(2), 2);
        var committed = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()),
            [second, first], new(1), []);
        var requests = PhysicalRequestComposition.Compose(network, committed.Activations);
        Assert.Single(requests.Select(request => request.Occurrence.Time).Distinct()); // setup precondition: one shared time
        Assert.Equal(new ulong[] { 1, 2 }, requests.Select(request => request.Occurrence.Emitter.Value));
        Assert.Equal(new ulong[] { 100, 1 }, requests.Select(request => request.Target.Actuator.Value));
    }

    [Fact]
    public void MalformedPhysicalRequestNodesAndEdgesAreRefusedAtNetworkAdmission()
    {
        var source = new ActivationNodeDeclaration(new(1), new(1), ActivationNodeKind.ContactSource, new(9));
        var timer = new ActivationNodeDeclaration(new(2), new(2), ActivationNodeKind.Timer, default, 12);
        var request = new ActivationNodeDeclaration(new(3), new(3), ActivationNodeKind.PhysicalRequest, default,
            RequestTarget: PhysicalRequestTarget.ForRetention(new(11)), RequestOperation: PhysicalRequestOperation.Release);
        var lamp = new ActivationNodeDeclaration(new(4), new(4), ActivationNodeKind.Level, default);
        static ActivationEdge Routed(ActivationNodeId from, ActivationNodeId to) => new(from, to, PortRole.ActivationIn);
        _ = new ActivationNetwork([source, timer, request], [Routed(source.Id, timer.Id), Routed(timer.Id, request.Id)]);
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([source, request with { RequestOperation = null }],
            [Routed(source.Id, request.Id)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([source, request with { RequestTarget = default }],
            [Routed(source.Id, request.Id)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([source, timer with { RequestTarget = PhysicalRequestTarget.ForRetention(new(11)) }, request],
            [Routed(source.Id, timer.Id), Routed(timer.Id, request.Id)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([source with { RequestTarget = PhysicalRequestTarget.ForRetention(new(11)) }, request],
            [Routed(source.Id, request.Id)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([source with { RequestOperation = PhysicalRequestOperation.Release }, request],
            [Routed(source.Id, request.Id)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([source, request with
        {
            RequestTarget = new(PhysicalRequestTargetKind.FiniteWorkActuator, new(11), new(11), default)
        }], [Routed(source.Id, request.Id)]));
        // A request is a sink: it emits nothing onward, to a timer or to an indicator.
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([source, timer, request],
            [Routed(source.Id, request.Id), Routed(request.Id, timer.Id)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([source, request, lamp],
            [Routed(source.Id, request.Id), Routed(request.Id, lamp.Id)]));
    }

    [Fact]
    public void CommittedRequestLatchMustBeOwnedByARoutedOccurrence()
    {
        var instances = new WorkshopInstances(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 4, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2), 0, 2, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wound_spring"), new(3), 4, 4, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(5), 0, 1, 0, 0, 0, 0, 1));
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), instances, Connections: new(
            new WorkshopConnection(new(2), new PortId("ActivationOut"), new(3), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var press = new ContactTriggerRead(instances.Identities[new(2)].Signals[new("signal")].Trigger, new(2), new(1), 1,
            scene.Colliders.ToArray().First(collider => collider.Body.Value == 2).Id, 10, 0f, new(1f));
        var consumed = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()), [press], new(3), []);
        var request = Assert.Single(PhysicalRequestComposition.Compose(network, consumed.Activations));
        var routed = request.Occurrence.Emitter;
        network.ValidateRead(consumed, new(3), 4, scene);
        // The same committed latch, with its edge now routed from the other switch: the latch's emitter no longer owns it.
        var other = network.Nodes.ToArray().Single(node => node.Owner == new GpuBodyId(5) && node.Kind == ActivationNodeKind.ContactSource).Id;
        var rerouted = new ActivationNetwork(network.Nodes, network.Edges.ToArray()
                .Select(edge => edge.Source == routed ? edge with { Source = other } : edge).ToArray(),
            network.Substeps, network.Contacts.ToArray());
        Assert.Throws<ArgumentException>(() => rerouted.ValidateRead(consumed, new(3), 4, scene));
    }

    [Fact]
    public void ScheduledTimerOccurrenceReachesSinkAtCommittedBoundaryOnly()
    {
        var scene = ActivationTestTicks.ContactScene(new GpuBodyId(1));
        var network = new ActivationNetwork([
            new(new(1), new(1), ActivationNodeKind.ContactSource, ActivationTestTicks.ContactId(scene, new(1))),
            new(new(2), new(2), ActivationNodeKind.Timer, default, 12),
            new(new(3), new(3), ActivationNodeKind.PhysicalRequest, default, RequestTarget: PhysicalRequestTarget.ForRetention(new(11)), RequestOperation: PhysicalRequestOperation.Release)
        ], [new(new(1), new(2), PortRole.ActivationIn), new(new(2), new(3), PortRole.ActivationIn)]);
        var trigger = ActivationTestTicks.Hit(scene, new(1), 0);
        var first = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()), [trigger], new(0), []);
        var scheduled = network.AdvanceScheduled(first, new(12), scene);
        Assert.Empty(PhysicalRequestComposition.Compose(network, scheduled.State.Activations));
        var committed = network.ConsumeScheduled(scheduled, [], new(12), [], [], default, []);
        var request = Assert.Single(PhysicalRequestComposition.Compose(network, committed.Activations));
        Assert.Equal(new ActivationNodeId(2), request.Occurrence.Emitter);
        Assert.Equal(new ActivationTime(48, 0f), request.Occurrence.Time);
        Assert.Equal(new ActivationTime(0, 0f), request.Occurrence.Cause.Time);
    }
}
