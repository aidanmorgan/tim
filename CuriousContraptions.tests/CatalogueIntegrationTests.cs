using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed class CatalogueIntegrationTests(ITestOutputHelper output)
{
    public enum GateKind { Both, Nand, Nor, Or, Xor }
    public static TheoryData<GateKind, SimulationCadence> GateCadences()
    {
        var data = new TheoryData<GateKind, SimulationCadence>();
        foreach (var gate in Enum.GetValues<GateKind>())
            foreach (var cadence in new[] { SimulationCadence.Hz60, SimulationCadence.Hz120, SimulationCadence.Hz240 })
                data.Add(gate, cadence);
        return data;
    }

    [Theory]
    [MemberData(nameof(GateCadences))]
    public async Task SuppliedLogicControlsTheDownstreamBladeAndRestoresAfterResetAndFreshLoad(GateKind kind, SimulationCadence cadence)
    {
        foreach (var supply in new[] { true, false })
        {
            var bench = kind switch
            {
                GateKind.Both => BothGateTests.Machine(ElectricalInputState.Both, supply),
                GateKind.Nand => ElectricalNandTests.SwitchMachine(ElectricalInputState.FirstOnly, supply),
                GateKind.Nor => ElectricalNorTests.SwitchMachine(ElectricalInputState.Neither, supply),
                GateKind.Or => ElectricalOrTests.SwitchMachine(ElectricalInputState.FirstOnly, supply),
                GateKind.Xor => ElectricalXorTests.SwitchMachine(ElectricalInputState.FirstOnly, supply),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            bench = bench with { Settings = bench.Settings with { Simulation = cadence } };
            var gate = kind == GateKind.Both ? 4UL : 8UL;
            var consumer = kind == GateKind.Both ? 5UL : 9UL;
            var rate = (int)bench.Settings.SimulationRate.Numerator;
            var saved = new WorkshopSavedConstruction(bench, new(10));
            var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
            Assert.Equal(saved, loaded);
            foreach (var construction in new[] { bench, loaded.Construction })
            {
                await using var harness = await WorkshopIntegrationHarness.Building(construction);
                var built = harness.Committed;
                await harness.Run();
                await harness.Advance(3 * rate);
                var logic = harness.Committed.Presentation.Logic.ToArray().Single(row => row.Owner.Value == gate);
                var blade = harness.Committed.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == consumer);
                Assert.Equal(supply, logic.Supplied);
                Assert.Equal(supply, logic.Active);
                Assert.Equal(supply, blade.SupplyClosed);
                Assert.True(supply ? blade.Coordinate > 1.0f : blade.Coordinate < .2f,
                    "Only separately supplied logic may open the downstream blade.");
                var outputLamp = Assert.Single(harness.Presentation!.Advance(harness.Schedule,
                    PhysicalTime.FromNanoseconds(harness.Time.Nanoseconds)), sample => sample.Owner.Value == gate && sample.Binding == 6);
                Assert.True(supply ? outputLamp.Value.ColourChannel.Value > .9f : outputLamp.Value.ColourChannel.Value < .4f,
                    "The output lamp visibly distinguishes supplied output from off.");
                await harness.Reset();
                NoFixedCapacityTests.AssertSameState(built, harness.Committed, "logic Reset");
                Assert.Equal(bench, harness.Construction);
            }
        }
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public async Task AClockCountsTwoPulsesThenTheSuppliedCounterOpensItsGate(SimulationCadence cadence)
    {
        foreach (var clockPowered in new[] { true, false })
        {
            var bench = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default() with { Simulation = cadence },
                new(PlacedParts.Battery(new(1), -6, 3, 0),
                    PlacedParts.Clock(new(2), -3, 3, 0, 0, 0, 0, 1, .5f),
                    PlacedParts.Counter(new(3), 0, 3, 0, 0, 0, 0, 1, 2),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(4), 5, 3, 0, 0, 0, 0, 1)),
                Connections: new(Power(1, 2), Power(1, 3), Signal(2, 3), Power(3, 4)));
            if (!clockPowered) bench = bench with { Connections = bench.Connections.Without(Power(1, 2)) };
            var rate = (int)bench.Settings.SimulationRate.Numerator;
            var saved = new WorkshopSavedConstruction(bench, new(5));
            var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
            Assert.Equal(saved, loaded);
            foreach (var construction in new[] { bench, loaded.Construction })
            {
                await using var harness = await WorkshopIntegrationHarness.Building(construction);
                var built = harness.Committed;
                await harness.Run();
                await harness.Advance(rate / 2 - 1);
                Assert.Equal(0U, Memory(harness.Committed, 3).Count);
                await harness.Advance(1);
                Assert.Equal(clockPowered ? 1U : 0U, Memory(harness.Committed, 3).Count);
                Assert.False(Blade(harness.Committed, 4).SupplyClosed);
                await harness.Advance(rate / 2);
                Assert.Equal(clockPowered ? 2U : 0U, Memory(harness.Committed, 3).Count);
                await harness.Advance(rate);
                Assert.Equal(clockPowered, Blade(harness.Committed, 4).SupplyClosed);
                Assert.True(clockPowered ? Blade(harness.Committed, 4).Coordinate > 1 : Blade(harness.Committed, 4).Coordinate < .2f);
                await harness.Reset();
                NoFixedCapacityTests.AssertSameState(built, harness.Committed, "clock-counter Reset");
            }
        }
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public async Task ADelayedImpactHoldsASuppliedContactForItsAuthoredDuration(SimulationCadence cadence)
    {
        foreach (var supply in new[] { true, false })
        {
            var bench = HoldTimerTests.Construction(.5f, supply, delayed: true);
            bench = bench with { Settings = bench.Settings with { Simulation = cadence } };
            var rate = (int)bench.Settings.SimulationRate.Numerator;
            var saved = new WorkshopSavedConstruction(bench, new(7));
            var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
            Assert.Equal(saved, loaded);
            foreach (var construction in new[] { bench, loaded.Construction })
            {
                var (built, reads, reset, _) = await WorkshopIntegrationHarness.ObserveReset(construction, 3 * rate);
                var start = reads.First(read => HoldTimerTests.State(read).Phase == ActivationTimerPhase.Counting);
                var state = HoldTimerTests.State(start);
                Assert.Equal((ulong)(rate / 2), state.DueTick - state.StartedTick);
                var holding = reads.Where(read => read.Tick.Value >= state.StartedTick && read.Tick.Value < state.DueTick).ToArray();
                Assert.Equal(rate / 2, holding.Length);
                Assert.All(holding, read => Assert.Equal(supply, Blade(read, 5).SupplyClosed));
                Assert.All(reads.Where(read => read.Tick.Value >= state.DueTick), read => Assert.False(Blade(read, 5).SupplyClosed));
                Assert.Equal(supply, reads.Any(read => Blade(read, 5).Coordinate > .2f));
                NoFixedCapacityTests.AssertSameState(built, reset, "hold Reset");
            }
        }
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public async Task AWeightLoadsItsPlateAndOnlyTheWiredSupplyOpensTheGate(SimulationCadence cadence)
    {
        foreach (var onPlate in new[] { true, false })
        {
            var bench = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default() with { Simulation = cadence },
                new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(1), 0, 3, 0, 0, 0, 0, 1),
                    PlacedParts.Battery(new(2), 3, 3, 0), PlacedParts.Plate(new(3), -4, -.24f, 0, .5f),
                    WeightTests.Placed(4, onPlate ? -4 : -7, .2, 0, 4)),
                Connections: new(Power(2, 3), Power(3, 1)));
            var rate = (int)bench.Settings.SimulationRate.Numerator;
            var saved = new WorkshopSavedConstruction(bench, new(5));
            var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
            Assert.Equal(saved, loaded);
            foreach (var construction in new[] { bench, loaded.Construction })
            {
                var (built, reads, reset, _) = await WorkshopIntegrationHarness.ObserveReset(construction, 3 * rate);
                Assert.Equal(onPlate, Blade(reads[^1], 1).SupplyClosed);
                Assert.True(onPlate ? Blade(reads[^1], 1).Coordinate > 1 : Blade(reads[^1], 1).Coordinate < .2f);
                NoFixedCapacityTests.AssertSameState(built, reset, "weight-plate Reset");
            }
        }
    }


    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public async Task AnImpactSetsTheSuppliedLatchAndLightsItsLampWhileTheDisconnectedControlStaysOff(SimulationCadence cadence)
    {
        foreach (var connected in new[] { true, false })
        {
            var bench = LatchSupplyFixtureTests.Machine(null);
            bench = bench with { Settings = bench.Settings with { Simulation = cadence } };
            if (!connected) bench = bench with { Connections = bench.Connections.Without(
                new WorkshopConnection(new(4), PortId.ActivationOut, new(2), PortId.SetIn, WorkshopConnectionDomain.Activation)) };
            var rate = (int)bench.Settings.SimulationRate.Numerator;
            var saved = new WorkshopSavedConstruction(bench, new(10));
            var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
            Assert.Equal(saved, loaded);
            foreach (var construction in new[] { bench, loaded.Construction })
            {
                await using var harness = await WorkshopIntegrationHarness.Building(construction);
                var built = harness.Committed;
                await harness.Run();
                await harness.Advance(3 * rate);
                Assert.Contains(harness.Records, row => row.Kind == SimulationEventKind.TriggerActivated && row.Source.Value == harness.Construction.Instances.Identities[new(4)].Signals[new("signal")].Node.Value && row.Other == 5);
                Assert.Equal(connected, Blade(harness.Committed, 3).SupplyClosed);
                Assert.True(connected ? Blade(harness.Committed, 3).Coordinate > 1 : Blade(harness.Committed, 3).Coordinate < .2f);
                var lamp = Enumerable.Range(0, harness.Committed.Activations.Count).Select(i => harness.Committed.Activations[i]).Single(row => row.Owner.Value == 8);
                Assert.Equal(connected ? ActivationPhase.Latched : ActivationPhase.Clear, lamp.Phase);
                await harness.Reset();
                NoFixedCapacityTests.AssertSameState(built, harness.Committed, "latch Reset");
            }
        }
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public async Task BothPayloadsReachTheirReceiverRegardlessOfPlacementOrderAndResetFromMotion(SimulationCadence cadence)
    {
        foreach (var payload in new[] { new PartId("ball"), new PartId("bowling") })
        foreach (var reverse in new[] { false, true })
        foreach (var aligned in new[] { true, false })
        {
            IWorkshopInstance[] parts =
            [
                WorkshopInput.Generic(RuntimeTestServices.Bundle, payload, new(1), aligned ? 0 : 2, 2, 0, 0, 0, 0, 1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), new(2), 0, 1, 0, 0, 0, 0, 1)
            ];
            if (reverse) Array.Reverse(parts);
            var bench = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default() with { Simulation = cadence }, new(parts));
            var rate = (int)bench.Settings.SimulationRate.Numerator;
            var saved = new WorkshopSavedConstruction(bench, new(3));
            var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
            Assert.Equal(saved, loaded);
            foreach (var construction in new[] { bench, loaded.Construction })
            {
                await using var harness = await WorkshopIntegrationHarness.Building(construction);
                var built = harness.Committed;
                await harness.Run();
                await harness.Advance(rate / 10);
                Assert.True(harness.Committed.Bodies.TryGet(new(1), out var moving));
                Assert.True(moving.Body.Velocity.Y < -.1f, "The payload is moving before Reset.");
                await harness.Reset();
                NoFixedCapacityTests.AssertSameState(built, harness.Committed, "moving payload Reset");
                await harness.Run();
                await harness.Advance(3 * rate);
                Assert.Equal(aligned, harness.Records.Any(row => row.Kind == SimulationEventKind.Captured && row.Other == 1));
                if (!aligned) Assert.DoesNotContain(harness.Records, row => row.Kind == SimulationEventKind.Captured);
                await harness.Reset();
                NoFixedCapacityTests.AssertSameState(built, harness.Committed, "payload Reset");
            }
        }
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public async Task AFunnelGuidesAnOffsetBallThroughTheDetectorAndLightsItsLamp(SimulationCadence cadence)
    {
        foreach (var guided in new[] { true, false })
        {
            const float turn = -.70710677f, w = .70710677f;
            var bench = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default() with { Simulation = cadence },
                new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("funnel"), new(1), 0, 5, 0, 0, 0, turn, w),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball_detector"), new(2), 0, 3.5f, 0, 0, 0, turn, w),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("lamp"), new(3), 4, 3, 0, 0, 0, 0, 1),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(4), .8f, 6.5f, 0, 0, 0, 0, 1)),
                Connections: new(Signal(2, 3)));
            if (!guided) bench = bench.WithoutInstance(new(1));
            var rate = (int)bench.Settings.SimulationRate.Numerator;
            var saved = new WorkshopSavedConstruction(bench, new(5));
            var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
            Assert.Equal(saved, loaded);
            foreach (var construction in new[] { bench, loaded.Construction })
            {
                await using var harness = await WorkshopIntegrationHarness.Building(construction);
                var built = harness.Committed;
                await harness.Run();
                await harness.Advance(4 * rate);
                Assert.Equal(guided, harness.Records.Any(row => row.Kind == SimulationEventKind.Passage && row.Source.Value == harness.Construction.Instances.Identities[new(2)].Signals[new("signal")].Node.Value && row.Other == 4));
                var lamp = Enumerable.Range(0, harness.Committed.Activations.Count).Select(i => harness.Committed.Activations[i]).Single(row => row.Owner.Value == 3);
                Assert.Equal(guided ? ActivationPhase.Latched : ActivationPhase.Clear, lamp.Phase);
                await harness.Reset();
                NoFixedCapacityTests.AssertSameState(built, harness.Committed, "funnel detector Reset");
            }
        }
    }

    [Fact]
    public async Task EveryAdmittedDeclarationRetainsAuthoredStateAcrossRunResetSaveLoad()
    {
        // One generic instance per declaration, plus the empty boundary. Named interaction tests retain their own oracles.
        var constructions = TestBundle.Packages.Select(package =>
            new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
                new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(package.Declaration.Metadata.Id),
                    new(1), 0, 4, 0, 0, 0, 0, 1))))
            .Append(new(new(2), WorkshopCadenceSettings.Default(), new()));
        foreach (var authored in constructions)
        {
            var saved = new WorkshopSavedConstruction(authored, new(2));
            var decoded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply,
                RuntimeTestServices.Bundle, SaveFixture.Elements,
                WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
            Assert.Equal(saved, decoded);
            foreach (var construction in new[] { authored, decoded.Construction })
            {
                await using var harness = await WorkshopIntegrationHarness.Building(construction);
                Assert.Equal(authored, harness.Construction);
                var built = harness.Committed;
                await harness.Run();
                await harness.Advance(1);
                Assert.True(harness.Committed.Tick.Value > built.Tick.Value);
                await harness.Reset();
                Assert.Equal(authored, harness.Construction);
                NoFixedCapacityTests.AssertSameState(built, harness.Committed, "generic declaration Reset");
            }
        }
    }

    /// <summary>The coincident-hollow precondition (Hollow SDF Geometry §3, Hollow–Hollow Limits): two identical hollow colliders on one
    /// pose read no depth through their own pair, so admission refuses two moving parts authored coincident only through a solid around
    /// each hollow collider. In the committed bundle, every Dynamic body (the base body when its kinematic mode is Dynamic, and every
    /// slider and hinge body) must have, for each Tube, Frustum or Torus collider, a solid collider of the same body that encloses part
    /// of it deeper than the placement tolerance, read by admission's own measure (<see cref="HollowContactQuery.PlacementSlop"/>), at
    /// every corner of the collider-binding parameters' admitted ranges. Failure excluded: a moving part, or a parameter extreme, whose
    /// hollow collider no solid of its body encloses, which two coincident copies would start inside each other. A content guard
    /// (testing guidance, architecture guards): it reads committed bundle data and asserts only that structural rule, through
    /// the compiler's own collider declaration (<see cref="WorkshopPhysicsCompiler.Declare"/>) and admission's own posing and overlap
    /// measure (<see cref="InitialOverlapAdmission.Pose"/>), whose tolerance straddle A1 tests through admission; it writes each
    /// collider it measured, and the bodies it measured must be exactly the Dynamic bodies whose baked collider lists declare a hollow
    /// collider. Slider and hinge bodies share one enumeration, which that equality covers; no committed hinge body declares a hollow
    /// collider, and the slider control exercises the shared enumeration. Its positive controls are committed entries modified so one
    /// hollow collider loses its enclosure: the base body with its solid removed and with its solid shrunk, a slider body, and one
    /// corner of a bound parameter.</summary>
    [Fact]
    public void GuardEveryMovingHollowColliderIsEnclosedByASolidColliderOfItsBody()
    {
        var entries = PartRegistry.Read(RuntimeTestServices.Bundle,
            File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "elements", "elements.bundle.json")));
        var scratch = new List<CuriousContraptions.Simulation.ContactPoint>(16);
        var (failures, measured) = Unenclosed(entries, true);
        // The Dynamic bodies that declare a hollow collider, read from the baked lists themselves (the base body's when its kinematic
        // mode is Dynamic, and each moving body's), not through the guard's own body enumeration.
        var declaring = entries.SelectMany(entry => Declaring(entry).Select(body => $"{entry.Metadata.Id} body {body}"))
            .Order(StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(declaring);
        Assert.Equal(declaring, measured.Order(StringComparer.Ordinal).ToArray());
        Assert.True(failures.Count == 0, "A Dynamic body's hollow collider has no solid collider of its body enclosing part of it " +
            $"deeper than the placement tolerance, so two coincident copies would be admitted: {string.Join("; ", failures)}");

        // The base body with its solid removed: the Baseball's band torus left alone.
        var baseball = entries.Single(entry => entry.Metadata.Id == "baseball");
        var bare = baseball with { Colliders = [.. baseball.Colliders.Where(collider => collider.ShapeKind != CuriousContraptions.Abstractions.ColliderShapeKind.Sphere)] };
        Assert.Equal("baseball body 0, collider 0 (Torus)", Assert.Single(Unenclosed([bare], false).Failures));
        // The base body with its solid kept but shrunk: the Baseball's sphere at 0.22 m, short of the band torus's inner edge at 0.242 m
        // (centreline 0.256 m less its 0.014 m tube), so enclosure decides, not the presence of a solid.
        var shrunk = baseball with { Colliders = [.. baseball.Colliders.Select(collider => Shrunk(collider, .22f))] };
        Assert.Equal("baseball body 0, collider 1 (Torus)", Assert.Single(Unenclosed([shrunk], false).Failures));
        // A slider body: the linear pusher's moving body with its sphere at 0.20 m, short of its torus's inner edge at 0.235 m
        // (0.245 m less 0.01 m); its box lies along the torus's axis, inside the ring.
        var pusher = entries.Single(entry => entry.Metadata.Id == "linear_pusher");
        var narrowed = pusher with
        {
            Mechanical = pusher.Mechanical! with
            {
                MovingBodyColliders = [.. pusher.Mechanical.MovingBodyColliders.Select(list => (IReadOnlyList<ColliderDescriptor>)
                    [.. list.Select(collider => Shrunk(collider, .2f))])]
            }
        };
        Assert.Equal("linear_pusher body 1, collider 2 (Torus)", Assert.Single(Unenclosed([narrowed], false).Failures));
        // A bound parameter's corner: the weight with its lower hook ring's height rebound to 0.12 m per kg + 0.06 m. At the lightest
        // mass, 0.25 kg, the ring sits at 0.09 m, inside the body's cylinder (0 to 0.272 m high), as committed; at the heaviest, 8 kg,
        // it sits at 1.02 m, above the cylinder's top at 0.864 m and clear of every other solid.
        var weight = entries.Single(entry => entry.Metadata.Id == "weight");
        var raised = weight with
        {
            ColliderBindings = [.. weight.ColliderBindings.Select(binding => binding is { Collider: 2, Component: GeometryComponent.OffsetY }
                ? binding with { Multiplier = .12f, Offset = .06f } : binding)]
        };
        Assert.Equal("weight body 0, collider 2 (Torus) at mass = 8", Assert.Single(Unenclosed([raised], false).Failures));

        // Every hollow collider of a Dynamic body, at every corner of the collider-binding parameter ranges, that no solid collider of
        // its body encloses deeper than the placement tolerance, each named by its index in the body's baked list; and the bodies
        // whose hollow colliders were measured.
        (List<string> Failures, HashSet<string> Measured) Unenclosed(IEnumerable<CuriousContraptions.Bundle.BundleEntry> scanned, bool write)
        {
            var (unenclosed, bodiesMeasured) = (new List<string>(), new HashSet<string>(StringComparer.Ordinal));
            foreach (var entry in scanned)
            {
                if (entry.Mechanical is not { } mechanical) continue;
                var moving = mechanical.Sliders.Count + mechanical.Hinges.Count;
                var bodies = Enumerable.Range(1, moving).Prepend(0)
                    .Where(body => body != 0 || mechanical.KinematicMode == CuriousContraptions.Abstractions.Mechanical.KinematicMode.Dynamic);
                var bound = entry.ColliderBindings.Select(binding => binding.Parameter).Distinct(StringComparer.Ordinal).ToArray();
                var ranges = bound.Select(key => entry.Metadata.Parameters.First(parameter => parameter.Key == key)).ToArray();
                for (var corner = 0; corner < 1 << bound.Length; corner++)
                {
                    var values = new Dictionary<string, float>(StringComparer.Ordinal);
                    for (var p = 0; p < bound.Length; p++) values[bound[p]] = (corner >> p & 1) == 0 ? ranges[p].Minimum : ranges[p].Maximum;
                    var at = string.Join(", ", bound.Select(key => $"{key} = {values[key]}"));
                    foreach (var body in bodies)
                    {
                        // The body at the origin with no turn; each collider posed on it as admission poses it.
                        var origin = new CuriousContraptions.Simulation.SimBody { Qw = 1f, Motion = RigidMotionKind.Dynamic };
                        var colliders = RuntimeTestServices.Bundle.BodyColliders(entry, new(body), values)
                            .Select((collider, index) => (Index: index, collider.Participation, Posed: Posed(origin, collider)))
                            .Where(collider => collider.Participation == CollisionParticipation.Enabled).ToArray();
                        foreach (var (index, _, hollow) in colliders)
                        {
                            if (!CuriousContraptions.Simulation.WorkshopCollisionKernels.IsHollow(hollow.Shape)) continue;
                            bodiesMeasured.Add($"{entry.Metadata.Id} body {body}");
                            var name = $"{entry.Metadata.Id} body {body}, collider {index} ({hollow.Shape}){(at.Length == 0 ? "" : $" at {at}")}";
                            var enclosed = colliders.Any(solid => !CuriousContraptions.Simulation.WorkshopCollisionKernels.IsHollow(solid.Posed.Shape) &&
                                CuriousContraptions.Simulation.WorkshopCollisionKernels.Interpenetrates(hollow, solid.Posed,
                                    HollowContactQuery.PlacementSlop, scratch));
                            if (write) output.WriteLine($"{name}: {(enclosed ? "enclosed" : "not enclosed")}");
                            if (!enclosed) unenclosed.Add(name);
                        }
                    }
                }
            }
            return (unenclosed, bodiesMeasured);
        }

        // A baked collider declared as the compiler declares it and posed on a body as admission poses it.
        static CuriousContraptions.Simulation.SimCollider Posed(CuriousContraptions.Simulation.SimBody body, ColliderDescriptor descriptor)
            => InitialOverlapAdmission.Pose(body, WorkshopPhysicsCompiler.Declare(default, default, default, descriptor));

        // The bodies of an entry that are Dynamic and whose baked collider list declares an enabled hollow collider.
        static IEnumerable<int> Declaring(CuriousContraptions.Bundle.BundleEntry entry)
        {
            static bool Hollow(ColliderDescriptor collider) =>
                collider.Participation == CollisionParticipation.Enabled && ColliderDescriptor.Hollow(collider.ShapeKind);
            if (entry.Mechanical is not { } mechanical) yield break;
            if (mechanical.KinematicMode == CuriousContraptions.Abstractions.Mechanical.KinematicMode.Dynamic && entry.Colliders.Any(Hollow))
                yield return 0;
            for (var body = 0; body < mechanical.MovingBodyColliders.Count; body++)
                if (mechanical.MovingBodyColliders[body].Any(Hollow)) yield return body + 1;
        }

        // A sphere shrunk to a radius; every other collider unchanged.
        static ColliderDescriptor Shrunk(ColliderDescriptor collider, float radius) =>
            collider.ShapeKind == CuriousContraptions.Abstractions.ColliderShapeKind.Sphere ? collider with { HalfExtents = new(radius) } : collider;
    }

    private static WorkshopConnection Power(ulong source, ulong target) =>
        new(new(source), PortId.Supply, new(target), PortId.PowerIn, WorkshopConnectionDomain.Electrical);
    private static WorkshopConnection Signal(ulong source, ulong target) =>
        new(new(source), PortId.ActivationOut, new(target), PortId.ActivationIn, WorkshopConnectionDomain.Activation);
    private static ActuatorDriveRead Blade(WorkshopRead read, ulong owner) =>
        read.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == owner);
    private static ActivationMemory Memory(WorkshopRead read, ulong owner) =>
        Enumerable.Range(0, read.Memory.Count).Select(i => read.Memory[i]).Single(row => row.Node == SignalTestNodes.Only(read.Activations, new(owner)));
}
