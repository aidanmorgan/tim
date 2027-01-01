using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.BundleElements.Tests;

/// <summary>Admission of local signal operations, physical references and explicit public terminals.</summary>
public sealed class SignalBundleValidatorTests
{
    private static BundleEntry Entry(string id) => BundleSchema.Read(BundleGenerator.Generate(new CuriousContraptions.Bundle.BundleServices(), TestRepository.Root).Json!).Elements.Single(entry => entry.Metadata.Id == id);
    private static IReadOnlyList<BundleError> Check(BundleEntry entry) => BundleValidator.Validate([new("Candidate", entry)]);
    private static void Refused(BundleEntry entry) => Assert.NotEmpty(Check(entry));
    private static T Node<T>(BundleEntry entry) where T : SignalNodeDescriptor => Assert.IsType<T>(Assert.Single(entry.Signal!.Nodes));
    private static BundleEntry With(BundleEntry entry, SignalNodeDescriptor node) => entry with { Signal = entry.Signal! with { Nodes = [node] } };
    private static BundleEntry Parameter(BundleEntry entry, ParameterDescriptor parameter) => entry with { Metadata = entry.Metadata with { Parameters = [parameter] } };
    private static BundleEntry AddIndicator(BundleEntry entry) => entry with
    {
        Signal = entry.Signal! with { Nodes = [.. entry.Signal.Nodes, new SignalIndicatorDescriptor(new("indicator"))] }
    };

    [Fact]
    public void MissingSignalCollectionsAndNullNodesRefuseAtBundleAdmission()
    {
        var entry = Entry("clock");
        Refused(entry with { Signal = entry.Signal! with { Nodes = null! } });
        Refused(entry with { Signal = entry.Signal! with { Edges = null! } });
        Refused(entry with { Signal = entry.Signal! with { Ports = null! } });
        Refused(entry with { Signal = entry.Signal! with { Nodes = [null!] } });
    }

    [Fact]
    public void IndicatorsAndPassagesComposeWithExplicitPortsAndRangedLocalApertures()
    {
        var lamp = Entry("lamp");
        var detector = Entry("ball_detector");
        Assert.Empty(Check(lamp));
        Assert.Empty(Check(detector));
        Assert.Equal(new SignalNodeId("signal"), Node<SignalIndicatorDescriptor>(lamp).Id);
        var passage = Node<SignalPassageDescriptor>(detector);
        Assert.Equal((.65f, .02f), (passage.ApertureRadius, passage.RearmClearance));
        Assert.Empty(Check(AddIndicator(detector)));
        Refused(lamp with { Signal = lamp.Signal! with { Ports = [new(new("unknown"), new(new("signal"), SignalTerminal.Input))] } });
        Refused(lamp with { Signal = lamp.Signal! with { Ports = [new(new PortId("ActivationIn"), new(new("missing"), SignalTerminal.Input))] } });
        foreach (var (radius, clearance) in new[] { (.01f, .001f), (10f, 10f) })
            Assert.Empty(Check(With(detector, passage with { ApertureRadius = radius, RearmClearance = clearance })));
        foreach (var invalid in new[] { passage with { ApertureRadius = float.NaN }, passage with { ApertureRadius = .0099f },
            passage with { ApertureRadius = 10.01f }, passage with { RearmClearance = float.PositiveInfinity },
            passage with { RearmClearance = .00099f }, passage with { RearmClearance = 10.01f },
            passage with { Frame = new(1) }, passage with { LocalPosition = new(float.NaN, 0, 0) },
            passage with { LocalRotation = default } })
            Refused(With(detector, invalid));
        Refused(detector with { Ports = [] });
        Refused(detector with { Ports = [detector.Ports[0] with { Signal = PortSignalKind.Level }] });
        // A dynamic passage frame is admitted (ENGINE-SENSOR-VOLUMES V12): the ball's dynamic root carries the aperture.
        Assert.Empty(Check(detector with { Mechanical = Entry("ball").Mechanical }));
    }

    [Fact]
    public void OrientationRequiresItsSelectedDynamicBodyAndDefinedAngleDomain()
    {
        var domino = Entry("domino");
        var node = Node<SignalOrientationDescriptor>(domino);
        Assert.Empty(Check(domino));
        Assert.Equal(45f, node.ThresholdDegrees);
        Assert.Empty(Check(AddIndicator(domino)));
        foreach (var degrees in new[] { 4f, 179f }) Assert.Empty(Check(With(domino, node with { ThresholdDegrees = degrees })));
        // Exact adjacent values test the declared angle domain, not motion precision.
        foreach (var degrees in new[] { MathF.BitDecrement(4f), MathF.BitIncrement(179f), float.NaN, float.PositiveInfinity })
            Refused(With(domino, node with { ThresholdDegrees = degrees }));
        Refused(With(domino, node with { Body = new(8) }));
        Refused(domino with { Mechanical = null });
        Refused(domino with { Mechanical = Entry("wall").Mechanical });
        Refused(domino with { Ports = [] });
        Refused(domino with { Ports = [domino.Ports[0] with { Signal = PortSignalKind.Level }] });
        Refused(domino with { Ports = [domino.Ports[0] with { Direction = PortDirection.Input }] });
    }

    [Fact]
    public void ContactLoadsValidateSelectedFrameFaceParameterAndGeometricDomain()
    {
        var plate = Entry("pressure_plate");
        var node = Node<SignalThresholdDescriptor>(plate);
        var load = Assert.IsType<ContactLoadObservation>(node.Observation);
        Assert.Empty(Check(plate));
        Assert.Empty(Check(AddIndicator(plate)));
        Assert.Equal([1, 7], load.SupportingColliders);
        foreach (var valid in new[] { load with { MinimumAlignment = 1 }, load with { ContactDistance = 0 },
            load with { ContactDistance = .01f }, load with { DepthMargin = 0 }, load with { DepthMargin = .01f },
            load with { LocalNormal = -Vector3.UnitX } })
            Assert.Empty(Check(With(plate, node with { Observation = valid })));
        foreach (var invalid in new[] { load with { Frame = new(9) },
            load with { RegionCollider = -1 }, load with { RegionCollider = plate.Colliders.Count },
            load with { LocalNormal = new(0, 1.001f, 0) }, load with { LocalNormal = new(float.NaN, 1, 0) },
            load with { MinimumAlignment = 0 }, load with { MinimumAlignment = MathF.BitIncrement(1) },
            load with { ContactDistance = MathF.BitDecrement(0) }, load with { ContactDistance = MathF.BitIncrement(.01f) },
            load with { ContactDistance = float.PositiveInfinity }, load with { DepthMargin = MathF.BitIncrement(.01f) },
            load with { SupportingColliders = [] }, load with { SupportingColliders = [1, 1] }, load with { SupportingColliders = [99] } })
            Refused(With(plate, node with { Observation = invalid }));
        Assert.Empty(Check(With(plate, node with { ReleaseHold = MechanicalValue.Fixed(1) })));
        foreach (var invalid in new[] { node with { On = MechanicalValue.FromParameter("absent") }, node with { ReleaseHold = MechanicalValue.Fixed(0) },
            node with { ReleaseHold = MechanicalValue.Fixed(float.NaN) } })
            Refused(With(plate, invalid));
        var parameter = plate.Metadata.Parameters[0];
        foreach (var invalid in new[] { parameter with { Unit = ParameterUnit.Metre }, parameter with { Minimum = 0 },
            parameter with { Kind = ParameterKind.WholeNumber, Minimum = 1, Maximum = 16, Default = 1 } })
            Refused(Parameter(plate, invalid));
        foreach (var shape in new[] { plate.Colliders[1] with { ShapeKind = ColliderShapeKind.Sphere },
            plate.Colliders[1] with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .1f) } })
            Refused(plate with { Colliders = plate.Colliders.Select((old, i) => i == 1 ? shape : old).ToArray() });
        Assert.Empty(Check(plate with { Mechanical = null })); // A collider-owning root without mechanical motion is static.
        Assert.Empty(Check(plate with { Mechanical = Entry("ball").Mechanical })); // A dynamic frame owns its load row (ENGINE-CONTACT-OBSERVATIONS D2).
        var output = plate.Ports.Single(port => port.Id == new PortId("ActivationOut"));
        Refused(plate with { Ports = plate.Ports.Where(port => port != output).ToArray() });
        Refused(plate with { Ports = plate.Ports.Select(port => port == output ? port with { Signal = PortSignalKind.Pulse } : port).ToArray() });
    }

    [Fact]
    public void OscillatorsSelectPositiveSecondsAndAnElectricalConsumerWithoutPhysicalRestrictions()
    {
        var clock = Entry("clock");
        var node = Node<SignalOscillatorDescriptor>(clock);
        var parameter = Assert.Single(clock.Metadata.Parameters);
        Assert.Empty(Check(clock));
        Assert.Empty(Check(AddIndicator(clock)));
        Refused(With(clock, node with { IntervalParameter = new("missing") }));
        Refused(With(clock, node with { Supply = new("missing") }));
        foreach (var invalid in new[] { parameter with { Unit = ParameterUnit.Metre },
            parameter with { Kind = ParameterKind.WholeNumber }, parameter with { Minimum = 0 } })
            Refused(Parameter(clock, invalid));
        Assert.Empty(Check(Parameter(clock, parameter with { Minimum = float.Epsilon })));
        Refused(clock with { Ports = clock.Ports.Where(port => port.Id != new PortId("PowerIn")).ToArray() });
        foreach (var id in new[] { "wall", "ball", "powered_gate" })
        {
            var physical = Entry(id);
            var mechanical = physical.Mechanical is null ? null : physical.Mechanical with
            { Sliders = physical.Mechanical.Sliders.Select(slider => slider with { Drive = null }).ToArray() };
            Assert.Empty(Check(clock with { Mechanical = mechanical, Presentation = clock.Presentation with { Bodies = physical.Presentation.Bodies } }));
        }
        Assert.Empty(Check(clock with { Footprint = default, Colliders = [] }));
        Refused(clock with { Signal = clock.Signal! with { Nodes = [] } });
    }

    // An oscillator's supply is a node of its own package's supply graph (Sensors §2), so a clock whose oscillator names none is refused
    // for its oscillator (failure: an oscillator admitted with no supply node runs unpowered or reads another node's power). Control:
    // the authored clock, whose oscillator names its consumer.
    [Fact]
    public void AnOscillatorWithoutASupplyNodeOfItsPackageIsRefused()
    {
        var clock = Entry("clock");
        var graph = clock.Electrical!.SupplyGraph;
        static bool RefusesOscillator(BundleEntry entry) =>
            Check(entry).Any(error => error.Detail.EndsWith(".Signal.Oscillator", StringComparison.Ordinal));
        Assert.False(RefusesOscillator(clock));
        foreach (var (name, entry) in new (string, BundleEntry)[]
        {
            ("a node the graph does not declare", clock with { Electrical = new(graph with { Nodes = [], Ports = [] }) }),
            ("no supply graph", clock with { Electrical = null }),
        })
            Assert.True(RefusesOscillator(entry), name);
    }

    // A part without a body may move its ports by a setting, and has no solid, hinge or wheel that a setting could move. Failure: a setting
    // that names one is admitted and moves nothing. Control: the same binding on the port itself is admitted.
    [Fact]
    public void ABodylessPartBindsItsPortsAndNoPhysicalGeometry()
    {
        var port = new PortId("ActivationOut");
        var delay = Entry("delay") with { Footprint = default, Colliders = [] };
        static IReadOnlyList<BundleError> Bound(BundleEntry entry, GeometryTarget target) =>
            Check(entry with { GeometryBindings = [new(target, GeometryComponent.OffsetY, new("delay_seconds"), .5f, -.5f)] });
        Assert.Empty(Bound(delay, GeometryTarget.ForPort(port)));
        foreach (var target in new[] { GeometryTarget.ForCollider(0), GeometryTarget.ForHinge(0), GeometryTarget.ForRim(port) })
            Assert.Equal(new BundleError(BundleErrorCode.UnresolvedReference, "delay.GeometryBindings.Target"), Assert.Single(Bound(delay, target)));

        // A wheel declared on such a port is itself refused, so a binding cannot name it either.
        var wheeled = delay with
        {
            Ports = [.. delay.Ports.Select(declared => declared.Id == port
                ? declared with { MechanicalRim = new(new(0), declared.LocalPosition, Quaternion.Identity, .2f, 1f) } : declared)]
        };
        var refused = Assert.Single(Bound(wheeled, GeometryTarget.ForRim(port)));
        Assert.Equal(BundleErrorCode.OutOfRange, refused.Code);
        Assert.Contains(".MechanicalRim.Support", refused.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void CountTargetsUseTheUintDomainAndExactSelectedBindings()
    {
        var counter = Entry("counter");
        var node = Node<SignalPulseCountDescriptor>(counter);
        var parameter = Assert.Single(counter.Metadata.Parameters);
        Assert.Empty(Check(counter));
        Assert.Empty(Check(AddIndicator(counter)));
        Refused(With(counter, node with { TargetParameter = new("missing") }));
        foreach (var invalid in new[] { parameter with { Kind = ParameterKind.Real }, parameter with { Unit = ParameterUnit.Second },
            parameter with { Minimum = 0 }, parameter with { Maximum = 4294967296f } })
            Refused(Parameter(counter, invalid));
        foreach (var maximum in new[] { 10f, 200f, MathF.BitDecrement(4294967296f) })
            Assert.Empty(Check(Parameter(counter, parameter with { Maximum = maximum })));
        Refused(counter with { Ports = [] });
        Assert.Empty(Check(counter with { Ports = counter.Ports.Where(p => p.Domain != SimulationDomain.Electrical).ToArray(), Electrical = null }));
        Assert.Empty(Check(counter with { Footprint = default, Colliders = [] }));
        Refused(counter with { Signal = counter.Signal! with { Nodes = [] } });
        Refused(counter with { Presentation = counter.Presentation with { Bindings = [counter.Presentation.Bindings[0] with { SignalNode = new("missing") }] } });
    }

    [Fact]
    public void MemoryPortsResolveExplicitSetResetAndLevelOutputWithOptionalSelectedContact()
    {
        var latch = Entry("latch");
        Assert.Empty(Check(latch));
        Assert.Empty(Check(AddIndicator(latch)));
        var reset = latch.Ports.Single(port => port.Id == new PortId("ResetIn"));
        Refused(latch with { Ports = latch.Ports.Where(port => port != reset).ToArray() });
        Refused(latch with { Ports = latch.Ports.Select(port => port == reset ? port with { Signal = PortSignalKind.Level } : port).ToArray() });
        var output = latch.Ports.Single(port => port.Id == new PortId("ActivationOut"));
        Refused(latch with { Ports = latch.Ports.Select(port => port == output ? port with { Signal = PortSignalKind.Pulse } : port).ToArray() });
        Refused(latch with { Signal = latch.Signal! with { Ports = [.. latch.Signal.Ports, latch.Signal.Ports[0]] } });
        Refused(latch with { Signal = latch.Signal! with { Ports = [new(new PortId("SetIn"), new(new("signal"), SignalTerminal.Input))] } });
        Assert.Empty(Check(latch with { Ports = latch.Ports.Where(p => p.Domain != SimulationDomain.Electrical).ToArray(), Electrical = null }));
        var contact = latch.Electrical!.SupplyGraph!.Nodes.OfType<CuriousContraptions.Abstractions.Electrical.SupplyContactDescriptor>().Single();
        Refused(latch with { Electrical = latch.Electrical with { SupplyGraph = latch.Electrical.SupplyGraph with { Nodes = [contact with { Control = new SignalStateContactControl(new("missing"), SignalContactState.Latched) }] } } });
        Refused(latch with { Electrical = latch.Electrical with { SupplyGraph = latch.Electrical.SupplyGraph with { Nodes = [contact with { Control = new SignalStateContactControl(new("signal"), (SignalContactState)99) }] } } });
        foreach (var id in new[] { "wall", "ball", "powered_gate" })
        {
            var physical = Entry(id);
            var mechanical = physical.Mechanical! with { Sliders = physical.Mechanical!.Sliders.Select(slider => slider with { Drive = null }).ToArray() };
            Assert.Empty(Check(latch with { Mechanical = mechanical, Presentation = latch.Presentation with { Bodies = physical.Presentation.Bodies } }));
        }
    }
}
