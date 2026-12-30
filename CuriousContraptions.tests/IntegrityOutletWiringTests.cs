using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-SIGNAL-NODES, the Wiring row: an observer's pulse opens an outlet only through the outlet's own signal input. Two parts
/// no package matches: a 1 kg ball of radius 0.1 m without gravity, and a fixed block that carries an integrity observer (threshold
/// 1 N·s, minimum approach 0.1 m/s) and, on a weightless arm out of the ball's way, a charged gas store. Neither bounces, so a strike's
/// impulse is the ball's momentum.</summary>
public sealed class IntegrityOutletWiringTests
{
    private const float BallRadius = .1f, HalfThickness = .125f, SubstepsAway = 7f / 480f;
    /// <summary>Contacts settle 0.2 mm deep. The ball starts that much nearer, so it is stopped whole in one substep, not in two.</summary>
    private const float Settled = .0002f;
    private static readonly GpuBodyId BlockId = new(1), BallId = new(2);

    private static BundleEntry Block(bool wired)
    {
        var pusher = TestBundle.Entry(new("linear_pusher"));
        var slider = pusher.Mechanical!.Sliders[0];
        return Plain(pusher, "struck_block", pusher.Colliders[0] with
            { ShapeKind = ColliderShapeKind.Box, HalfExtents = new(1f, 1f, HalfThickness), Offset = Vector3.Zero, Rotation = Quaternion.Identity }) with
        {
            Domains = [SimulationDomain.Mechanical, SimulationDomain.Signal], Ports = [], Electrical = null,
            Events = [new(SimulationEventKind.IntegrityBroken, Integrity: new(1))],
            Signal = new([new SignalIntegrityDescriptor(new("struck"), new(1)),
                    new SignalPhysicalRequestDescriptor(new("vent"), LocalPhysicalRequestTarget.ForGasOutlet(new(1)), PhysicalRequestOperation.Release)],
                wired ? [new(new(new("struck"), SignalTerminal.Output), new(new("vent"), SignalTerminal.Input))] : [], []),
            Mechanical = pusher.Mechanical with
            {
                Extrusions = [],
                Sliders = [slider with { BaseFrame = slider.BaseFrame with { Position = new(3f, 0f, 0f) }, UpperLimit = MechanicalValue.Fixed(1f), Drive = null,
                    MovingBody = new(new(new(BodyMassSourceKind.CenteredInventory, MassScalar.Constant(2f), default, [new(1)], new(.002f)),
                        MassVector.Constant(Vector3.Zero), Quaternion.Identity, MassScalar.Constant(0f), WorldAccelerationDeclaration.Constant(Vector3.Zero))) }],
                GasStores = [new(new(1), new(1), new(2000, 3000, 1, 1000, 1, 200000), MassScalar.Constant(.1f), 102325, 300, 1000, .001f)],
                IntegrityObservers = [new(new(1), new(0), ContactOwnerForm.Body, [], MechanicalValue.Fixed(1f), MechanicalValue.Fixed(.1f), IntegrityRepeat.Once)]
            }
        };
    }

    private static BundleEntry Ball()
    {
        var ball = TestBundle.Entry(new("bowling"));
        return Plain(ball, "striking_ball", ball.Colliders[0] with { HalfExtents = new(BallRadius) }) with
        {
            Mechanical = ball.Mechanical! with
            {
                MassFrame = MassFrameDeclaration.Constant(1f, Vector3.Zero, new(.4f * BallRadius * BallRadius), Quaternion.Identity, 0f, Vector3.Zero),
                AmbientLoads = [], AirflowReceivers = []
            }
        };
    }

    private static BundleEntry Plain(BundleEntry entry, string id, ColliderDescriptor shape) => entry with
    {
        Metadata = entry.Metadata with { Id = id, Parameters = [] },
        Colliders = [shape with { Material = shape.Material with { Restitution = 0f } }], ColliderBindings = [], MaterialBindings = [],
        Presentation = new(1, PresentationAxes.None, [], entry.Presentation.Bodies, [], [])
    };

    /// <summary>Builds the pair with the ball seven substeps' travel from the block and already moving at <paramref name="speed"/>. Parts
    /// are placed at rest, so the ball's speed is written into the compiled scene the worker is sent.</summary>
    private static Task Strike(bool wired, float speed, Func<WorkshopIntegrationHarness, Task> act) => Strike(Block(wired), speed, act);

    private static async Task Strike(BundleEntry block, float speed, Func<WorkshopIntegrationHarness, Task> act)
    {
        BundleEntry[] fixtures = [block, Ball()];
        Assert.Empty(BundleValidator.Validate([.. fixtures.Select(entry => new NamedEntry(entry.Metadata.Id, entry))]));
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var entries = PartRegistry.Read(RuntimeTestServices.Bundle, BundleSchema.WriteEntries(fixtures));
        using var physics = DeclaredPhysics.Scoped(entries);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend(entries.Select(read => (new PartId(read.Metadata.Id), read.Ports))));
        var command = harness.Command(WorkshopCommandKind.Construct, new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new("struck_block"), BlockId, 0, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new("striking_ball"), BallId, 0, 3, HalfThickness + BallRadius + speed * SubstepsAway - Settled, 0, 0, 0, 1))));
        var built = await harness.Dispatch(command with { Scene = Launched(command.Scene!, new(0f, 0f, -speed)) });
        Assert.Equal(WorkshopCommandOutcome.Applied, built.Result.Outcome);
        await harness.Run();
        await act(harness);
    }

    private static WorkshopCompiledScene Launched(ICompiledScene scene, LinearVelocity velocity)
    {
        var source = scene.Physics;
        return new(scene.Identity, scene.Revision, scene.Settings, RuntimeTestServices.Core.CreatePhysicsScene(source.Document, source.NextIdentity,
                source.Bodies.ToArray().Select(body => body.Id == BallId ? body with { Velocity = velocity } : body).ToArray(), source.Colliders,
                source.Materials, source.Sensors, source.Guides, prismatics: source.Prismatics, gasStores: source.GasStores,
                inventoryMasses: source.InventoryMasses, integrityObservers: source.IntegrityObservers, targetClassCount: source.TargetClassCount),
            scene.Activation, scene.Presentation, scene.Owners, scene.RunControls, scene.MechanicalLinks);
    }

    private static GasStoreRead Store(WorkshopRead read) => read.GasStores[0];

    /// <summary>A strike above the threshold opens the wired outlet in the tick after its own, and gas leaves from that tick on. Reset
    /// closes the outlet and refills the store, and a fresh Run opens it again on its own strike. Failures excluded: an outlet opened
    /// in the strike's own tick by a path beside the signal, an outlet that opens without discharging, and one left open across Reset.
    /// </summary>
    [Fact]
    public Task AStrikeOpensTheWiredOutletInTheNextTickAndResetClosesIt() => Strike(wired: true, 2f, async harness =>
    {
        var full = Store(harness.Committed);
        for (var run = 1; run <= 2; run++)
        {
            var reads = await harness.Advance(12);
            Assert.Equal(run, harness.Of(SimulationEventKind.IntegrityBroken).Count());
            var struck = reads.Single(read => read.Tick.Value == harness.Of(SimulationEventKind.IntegrityBroken).Last().Tick);
            Assert.Equal((GasOutletPhase.Closed, full.State), (Store(struck).Outlet, Store(struck).State));
            var masses = reads.Where(read => read.Tick.Value >= struck.Tick.Value).Select(read => Store(read).State.Mass).ToArray();
            Assert.All(reads.Where(read => read.Tick.Value > struck.Tick.Value), read => Assert.Equal(GasOutletPhase.Open, Store(read).Outlet));
            Assert.All(masses.Zip(masses.Skip(1)), pair => Assert.True(pair.Second < pair.First, "An open outlet loses gas every tick."));
            await harness.Reset();
            Assert.Equal((GasOutletPhase.Closed, full.State), (Store(harness.Committed).Outlet, Store(harness.Committed).State));
            await harness.Run();
        }
    });

    /// <summary>The store holds gas at 1,000 Pa above the air's 101,325 Pa. Three levels watch its pressure while the strike empties it:
    /// one at 101,825 Pa is asserted exactly while gas is left, one at 50,000 Pa always, and one at 103,000 Pa never. Failures excluded:
    /// a pressure read above the air's instead of absolute, which would never reach 50,000 Pa, one that adds the store's own pressure
    /// twice, and a burst store that still reads as full.</summary>
    [Fact]
    public Task APressureLevelReadsAbsolutePressureUntilTheStoreIsEmpty()
    {
        SignalThresholdDescriptor Above(string id, float pascals) => new(new(id), new GasPressureObservation(new(1)), ThresholdSense.AtOrAbove,
            MechanicalValue.Fixed(pascals), ThresholdLevel.At(MechanicalValue.Fixed(pascals)));
        var block = Block(wired: true);
        SignalThresholdDescriptor[] levels = [Above("full", 101825f), Above("air", 50000f), Above("excess", 103000f)];
        return Strike(block with
        {
            Events = [.. block.Events, .. levels.Select(level => new EventDescriptor(SimulationEventKind.LevelChanged, level.Id))],
            Signal = block.Signal! with { Nodes = [.. block.Signal.Nodes, .. levels] }
        }, 2f, async harness =>
        {
            bool Asserted(string id) => Enumerable.Range(0, harness.Committed.Activations.Count).Select(i => harness.Committed.Activations[i])
                .Single(row => row.Node == harness.Construction.Instances.Identities[BlockId].Signals[new(id)].Node).Phase == ActivationPhase.Latched;
            for (var tick = 1; tick <= 240; tick++)
            {
                await harness.Advance(1);
                Assert.Equal((tick, Store(harness.Committed).State.Mass > 0f, true, false), (tick, Asserted("full"), Asserted("air"), Asserted("excess")));
            }
            Assert.Equal(0f, Store(harness.Committed).State.Mass); // Setup precondition: the strike empties the store.
        });
    }

    /// <summary>For 2 s after launch the store of an unwired outlet stays closed and full although its observer has broken, and so does
    /// that of a wired outlet struck at 0.98 N·s; 1.02 N·s opens it. Failures excluded: an outlet opened by the observer itself, and by a
    /// strike below the observer's threshold.</summary>
    [Theory]
    [InlineData(false, 2f, true, GasOutletPhase.Closed)]
    [InlineData(true, .98f, false, GasOutletPhase.Closed)]
    [InlineData(true, 1.02f, true, GasOutletPhase.Open)]
    public Task AnOutletOpensOnlyThroughItsInputAndOnlyAboveTheThreshold(bool wired, float speed, bool breaks, GasOutletPhase outlet) =>
        Strike(wired, speed, async harness =>
        {
            var full = Store(harness.Committed).State;
            var reads = await harness.Advance(240);
            Assert.True(reads[^1].Bodies.TryGet(BallId, out var ball) && MathF.Abs(ball.Body.Velocity.Z) < .5f * speed, "Setup precondition: the ball struck the block.");
            Assert.Equal(breaks, harness.Of(SimulationEventKind.IntegrityBroken).Any());
            Assert.Equal(outlet, Store(reads[^1]).Outlet);
            Assert.Equal(outlet == GasOutletPhase.Closed, Store(reads[^1]).State == full);
        });
}
