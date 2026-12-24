using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using Google.FlatBuffers;

namespace CuriousContraptions.Tests;

/// <summary>S6g: the five mechanical kind enums (coordinate, continuous-work input, body target, target selector, value source) route
/// through tables. The guard reaches every table through its production lookup; G1 to G5 prove each row's behaviour through real
/// packages, compiles, the wire, the worker ABI and Runs, and that undefined values are refused at every reachable site.</summary>
public sealed class MechanicalKindRouteTests
{
    // ---- Guard -------------------------------------------------------------------------------------------------------------------

    /// <summary>Each of the 256 byte values of each enum resolves through each of its tables' production lookups exactly when it is a
    /// defined member: every member has a row, and no undefined value (the first one after the last member, an interior hole such as
    /// <c>(BodyTargetKind)0</c>, or 255) finds one. A keyed table also holds each member exactly once and no other key. A dense or
    /// private table cannot be enumerated, so for it the guard claims the lookup walk only.</summary>
    [Fact]
    public void EveryMechanicalKindHasExactlyOneRowInEveryTable()
    {
        Resolves<CoordinateKind>(kind => CoordinateKinds.TryGet(kind, out _));
        Resolves<CoordinateKind>(kind => PackageCoordinates.TryGet(kind, out _));
        Keyed(PackageCoordinates.Ordered.Select(row => row.Kind));
        Keyed(WorkshopPhysicsCompiler.CompiledCoordinates);
        Keyed(PhysicsGpuAbi.CoordinateSlots);
        Keyed(WorkshopCompiledScene.JointOwners);
        Resolves<CoordinateKind>(kind => WorkshopPhysicsEngine.CoordinateBindings.TryGet(kind, out _));
        // The supply consumer table owns the coordinate-to-consumer pairing; its inverse (built with Add, so a kind claimed twice throws)
        // names exactly one drive consumer per coordinate kind, and that consumer drives the same kind back.
        Resolves<CoordinateKind>(kind => SupplyConsumerRoutes.TryGetDrive(kind, out var consumer) && SupplyConsumerRoutes.CoordinateOf(consumer) == kind);

        Resolves<ContinuousWorkInputKind>(kind => ContinuousWorkInputs.TryGet(kind, out _));
        Keyed(AirflowDomain.InputRoutes);
        Keyed(WorkshopPhysicsCompiler.CompiledAirflowInputs);
        Keyed(AirflowSceneValidation.InputAdmission);
        Keyed(PhysicsGpuAbi.AirflowInputSlots);
        Resolves<ContinuousWorkInputKind>(kind => WorkshopPhysicsEngine.AirflowPayers.TryGet(kind, out _));

        Resolves<BodyTargetKind>(kind => BodyTargets.TryGet(kind, out _));
        Resolves<TargetSelectorKind>(kind => TargetSelectors.TryGet(kind, out _));

        Resolves<MechanicalValueSource>(source => MechanicalValueSources.TryGet(source, out _));
        Keyed(MechanicalValueDomain.Ranges);
    }

    private static void Resolves<T>(Func<T, bool> lookup) where T : struct, Enum
    {
        for (var raw = 0; raw <= byte.MaxValue; raw++)
        {
            var value = (T)Enum.ToObject(typeof(T), raw);
            Assert.True(Enum.IsDefined(value) == lookup(value), $"{typeof(T).Name} value {raw}: defined {Enum.IsDefined(value)}, row {lookup(value)}.");
        }
    }

    private static void Keyed<T, TRow>(IReadOnlyDictionary<T, TRow> table) where T : struct, Enum
    {
        Resolves<T>(table.ContainsKey);
        Keyed(table.Keys);
    }

    private static void Keyed<T>(IEnumerable<T> keys) where T : struct, Enum =>
        Assert.Equal(Enum.GetValues<T>().Order(), keys.Order());

    // ---- G1 coordinates ----------------------------------------------------------------------------------------------------------

    /// <summary>The Wound spring's transmission drives a revolute and is driven prismatic; the Linear pusher's supply drive is
    /// prismatic and the Motor's revolute. Every coordinate of the kind names a joint of that kind and keeps its kind and identity
    /// through the wire and the worker ABI; the wind-then-release lesson's Run binds the transmission (its Motor-driven revolute winds
    /// the prismatic store). Control: a transmission end one past its kind's joints is refused; boundary: the last index is admitted.</summary>
    [Theory]
    [InlineData(CoordinateKind.Prismatic, SupplyConsumerKind.PrismaticDrive)]
    [InlineData(CoordinateKind.Revolute, SupplyConsumerKind.RevoluteDrive)]
    public async Task EveryCoordinateKindResolvesRoundTripsAndBinds(CoordinateKind kind, SupplyConsumerKind drive)
    {
        var scene = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            Free(Part("wound_spring", 1, 0, 3), Part("linear_pusher", 2, 8, 3), Part("motor", 3, 16, 3)), new(101, 206), new(7));
        var physics = scene.Physics;
        var joints = kind == CoordinateKind.Prismatic
            ? physics.Prismatics.ToArray().Select(joint => joint.Id.Value).ToHashSet()
            : physics.Revolutes.ToArray().Select(joint => joint.Id.Value).ToHashSet();
        var ends = Ends(physics.Transmissions.ToArray(), kind);
        Assert.NotEmpty(ends);
        Assert.All(ends, end => Assert.Contains(end.Prismatic.Value + end.Revolute.Value, joints));
        var drives = physics.SupplyGraph.Nodes.ToArray().Where(node => !node.Consumers.IsDefault)
            .SelectMany(node => node.Consumers).Where(consumer => consumer.Kind == drive).ToArray();
        Assert.NotEmpty(drives);
        Assert.All(drives, consumer => Assert.Contains(consumer.PrismaticJoint.Value + consumer.RevoluteJoint.Value, joints));

        Assert.Equal(ends, Ends(RoundTrip(scene).Physics.Transmissions.ToArray(), kind));
        var world = Admit(physics);
        Assert.Equal(ends, Ends(Enumerable.Range(0, physics.Transmissions.Length)
            .Select(index => PhysicsGpuAbi.ReadMechanicalTransmission(world, index)).ToArray(), kind));

        var lesson = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
            new("wind_then_release"), new(2), WorkshopCadenceSettings.Default(), new(1), new(0f));
        await using var harness = await WorkshopIntegrationHarness.Building(lesson);
        await harness.Run();
        var wound = false;
        // Ten seconds is a generous stall guard for the lesson's Motor to start winding.
        for (var tick = 0; tick < 1200 && !wound; tick += 30)
        {
            await harness.Advance(30);
            wound = Assert.Single(harness.Committed.Presentation.Retentions.ToArray()).Compression > 0f;
        }
        Assert.True(wound, "The bound revolute coordinate winds the bound prismatic coordinate.");

        var entry = DeclaredPhysics.Of(new PartId("wound_spring"));
        var mechanical = entry.Mechanical!;
        var count = kind == CoordinateKind.Prismatic ? mechanical.Sliders.Count : mechanical.Hinges.Count;
        var transmission = Assert.Single(mechanical.Transmissions!);
        var coordinates = new BundleError(BundleErrorCode.OutOfRange, "wound_spring.Transmissions.Coordinates");
        Assert.Equal(count - 1, new[] { transmission.Driving, transmission.Driven }.Single(end => end.Kind == kind).Index);
        Assert.DoesNotContain(coordinates, Check(entry));
        CoordinateReference Beyond(CoordinateReference end) => end.Kind == kind ? end with { Index = count } : end;
        var beyond = entry with { Mechanical = mechanical with { Transmissions =
            [transmission with { Driving = Beyond(transmission.Driving), Driven = Beyond(transmission.Driven) }] } };
        Assert.Contains(coordinates, Check(beyond));
    }

    /// <summary>A transmission end is bounded by its own kind's joint count: the Wound spring given a second hinge (one slider, two
    /// hinges) admits a revolute end at index 1 and refuses a prismatic end at index 1, so the two kinds' counts are not exchanged.</summary>
    [Theory]
    [InlineData(CoordinateKind.Revolute, true)]
    [InlineData(CoordinateKind.Prismatic, false)]
    public void ATransmissionEndIsBoundedByItsOwnKindsJointCount(CoordinateKind kind, bool admitted)
    {
        var entry = DeclaredPhysics.Of(new PartId("wound_spring"));
        var mechanical = entry.Mechanical!;
        Assert.Single(mechanical.Sliders);
        mechanical = mechanical with { Hinges = [mechanical.Hinges[0], mechanical.Hinges[0]] };
        var transmission = Assert.Single(mechanical.Transmissions!);
        CoordinateReference Second(CoordinateReference end) => end.Kind == kind ? end with { Index = 1 } : end;
        entry = entry with { Mechanical = mechanical with { Transmissions =
            [transmission with { Driving = Second(transmission.Driving), Driven = Second(transmission.Driven) }] } };
        var coordinates = new BundleError(BundleErrorCode.OutOfRange, "wound_spring.Transmissions.Coordinates");
        Assert.Equal(!admitted, Check(entry).Contains(coordinates));
    }

    /// <summary>A presentation actuator binding on each coordinate kind, through bundle validation of the Motor given a driven then an
    /// undriven hinge and an undriven then a driven slider. The two kinds read opposite drive patterns at the same index, so each
    /// kind's drive column is told apart from the other's. The rule: a joint drive binds only a driven joint of either kind; a
    /// revolute angle binds any hinge, driven or not, and no slider; a prismatic phase binds only a driven slider and no hinge.</summary>
    [Theory]
    [InlineData(CoordinateKind.Revolute, 0, PresentationDriver.CommittedActuatorDrive, true)]
    [InlineData(CoordinateKind.Revolute, 1, PresentationDriver.CommittedActuatorDrive, false)]
    [InlineData(CoordinateKind.Revolute, 1, PresentationDriver.CommittedRevoluteAngle, true)]
    [InlineData(CoordinateKind.Revolute, 0, PresentationDriver.CommittedPrismaticPhase, false)]
    [InlineData(CoordinateKind.Prismatic, 1, PresentationDriver.CommittedActuatorDrive, true)]
    [InlineData(CoordinateKind.Prismatic, 0, PresentationDriver.CommittedActuatorDrive, false)]
    [InlineData(CoordinateKind.Prismatic, 1, PresentationDriver.CommittedPrismaticPhase, true)]
    [InlineData(CoordinateKind.Prismatic, 0, PresentationDriver.CommittedPrismaticPhase, false)]
    [InlineData(CoordinateKind.Prismatic, 1, PresentationDriver.CommittedRevoluteAngle, false)]
    public void EachCoordinateKindAdmitsItsActuatorBindings(CoordinateKind kind, int index, PresentationDriver driver, bool admitted)
    {
        var motor = DeclaredPhysics.Of(new PartId("motor"));
        var slider = DeclaredPhysics.Of(new PartId("linear_pusher")).Mechanical!.Sliders[0];
        Assert.NotNull(slider.Drive);
        var hinge = motor.Mechanical!.Hinges[0];
        Assert.NotNull(hinge.Drive);
        var binding = motor.Presentation.Bindings.First(candidate => candidate.Actuator is not null) with
        {
            Driver = driver, Actuator = new(kind, index),
        };
        var entry = motor with
        {
            Mechanical = motor.Mechanical with { Hinges = [hinge, hinge with { Drive = null }], Sliders = [slider with { Drive = null }, slider] },
            Presentation = motor.Presentation with { Bindings = [binding] },
        };
        var actuator = new BundleError(BundleErrorCode.OutOfRange, "motor.Presentation.Actuator: outside its declared range");
        Assert.Equal(!admitted, Check(entry).Contains(actuator));
    }

    private static ConstraintCoordinateReference[] Ends(MechanicalTransmissionDeclaration[] transmissions, CoordinateKind kind) =>
        transmissions.SelectMany(transmission => new[] { transmission.Driving, transmission.Driven }).Where(end => end.Kind == kind).ToArray();

    private static WorkshopCompiledScene RoundTrip(ICompiledScene scene)
    {
        var builder = new FlatBufferBuilder(1024);
        builder.Finish(WorkshopWireFlatBuffers.EncodeCompiledScene(builder, scene).Value);
        return WorkshopWireFlatBuffers.DecodeCompiledScene(
            CuriousContraptions.Wire.CompiledSceneRecord.GetRootAsCompiledSceneRecord(new ByteBuffer(builder.SizedByteArray())));
    }

    // ---- G2 continuous-work inputs -------------------------------------------------------------------------------------------------

    /// <summary>The Fan in each supply mode, its payer connected, pushes a ball: the input compiles and reads back as its kind, pays
    /// its own source and the jet does work and moves the ball. A store input draws the Fan's own store; an electrical input owns no
    /// store and draws the Fan's linked battery (3), which the unlinked control leaves full; a shaft input owns no store and is driven
    /// by the linked Motor. Control: the same Fan unpaid (unpowered store, unconnected battery or unconnected Motor) does no work; for
    /// a shaft input the Motor's battery (5) still falls in that control, so the Motor runs either way and the shaft link is what pays.</summary>
    [Theory]
    [InlineData(ContinuousWorkInputKind.Store, FanIntegrationTests.Supply.SelfContained, 0ul)]
    [InlineData(ContinuousWorkInputKind.Electrical, FanIntegrationTests.Supply.Electrical, 3ul)]
    [InlineData(ContinuousWorkInputKind.Coordinate, FanIntegrationTests.Supply.Shaft, 5ul)]
    public async Task EveryContinuousWorkInputPaysItsOwnSource(ContinuousWorkInputKind kind, FanIntegrationTests.Supply supply,
        ulong payerBattery)
    {
        var paid = await RunFan(supply, paid: true, new(payerBattery));
        Assert.Equal(kind, paid.Compiled);
        Assert.Equal(kind, paid.Read);
        Assert.True(paid.Work > 0f, "The paid jet does work.");
        Assert.True(paid.BallSpeed > 0f, "The paid jet pushes the ball along its axis.");
        if (kind == ContinuousWorkInputKind.Store)
        {
            Assert.True(paid.FanStores > 0, "A store input owns its store.");
            Assert.True(paid.StoreDrop > 0f, "A store input draws its own store.");
        }
        else Assert.Equal(0, paid.FanStores);
        var unpaid = await RunFan(supply, paid: false, new(payerBattery));
        Assert.Equal(kind, unpaid.Read);
        Assert.Equal(0f, unpaid.Work);
        if (kind == ContinuousWorkInputKind.Electrical)
        {
            Assert.True(paid.PayerDrop > 0f, "The linked battery pays the electrical input.");
            Assert.Equal(0f, unpaid.PayerDrop);
        }
        if (kind == ContinuousWorkInputKind.Coordinate) Assert.True(unpaid.PayerDrop > 0f, "The unlinked Motor still runs on its battery.");
    }

    private sealed record FanRun(ContinuousWorkInputKind Compiled, ContinuousWorkInputKind Read, float Work, float BallSpeed,
        int FanStores, float StoreDrop, float PayerDrop);

    private static async Task<FanRun> RunFan(FanIntegrationTests.Supply supply, bool paid, GpuBodyId payerBattery)
    {
        var fan = FanIntegrationTests.Fan(supply, powered: supply != FanIntegrationTests.Supply.SelfContained || paid);
        var parts = new List<IWorkshopInstance> { fan, TennisBallTests.Ball(id: 2, x: 2, y: 5, drag: 0) };
        var links = new List<WorkshopConnection>();
        if (supply == FanIntegrationTests.Supply.Electrical)
        {
            parts.Add(PlacedParts.Battery(new(3), -6, 5, 0));
            if (paid) links.Add(new(new(3), new PortId("Supply"), fan.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical));
        }
        if (supply == FanIntegrationTests.Supply.Shaft)
        {
            parts.Add(Part("motor", 4, -3, 5));
            parts.Add(PlacedParts.Battery(new(5), -7, 9, 0));
            links.Add(new(new(5), new PortId("Supply"), new(4), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical));
            if (paid) links.Add(new(new(4), new PortId("Drive"), fan.Id, new PortId("DriveIn"), WorkshopConnectionDomain.Mechanical));
        }
        var construction = TennisBallTests.Scene(parts.ToArray()) with { Connections = new(links.ToArray()) };
        await using var h = await WorkshopIntegrationHarness.Initialized(construction.Settings);
        await h.Require(WorkshopCommandKind.Construct, construction);
        var initial = h.Committed;
        await h.Run();
        await h.Advance(30);
        var read = h.Committed;
        Assert.True(read.Bodies.TryGet(new(2), out var ball));
        return new(Assert.Single(h.Simulation.Scene.Physics.AirflowSources.ToArray()).Input.Kind, read.Airflow[0].Input,
            read.Airflow[0].Work.Value, ball.Body.Velocity.X, Stores(read, fan.Id).Count(),
            StoreEnergy(initial, fan.Id) - StoreEnergy(read, fan.Id), BatteryCharge(initial, payerBattery) - BatteryCharge(read, payerBattery));
    }

    private static IEnumerable<EnergyStoreRead> Stores(WorkshopRead read, GpuBodyId owner) =>
        Enumerable.Range(0, read.EnergyStores.Count).Select(i => read.EnergyStores[i]).Where(store => store.Owner == owner);

    private static float StoreEnergy(WorkshopRead read, GpuBodyId owner) => Stores(read, owner).Sum(store => store.Energy.Value);

    private static float BatteryCharge(WorkshopRead read, GpuBodyId owner) =>
        Enumerable.Range(0, read.Electrical.Count).Select(i => read.Electrical[i]).Where(source => source.Owner == owner)
            .Sum(source => source.Remaining.Value);

    // ---- G3 targets ----------------------------------------------------------------------------------------------------------------

    /// <summary>Each selector, resolved against a level puzzle whose interaction target is ball 20, selects exactly its bodies among a
    /// capture-payload ball (10), the named capture-payload ball (20) and a classless dynamic Weight (30), both through the declared
    /// set's membership and through the admitted world's target dispatch. Boundary: in a scene holding only the Weight (the puzzle's
    /// target), the capture-payload class selects none.</summary>
    [Theory]
    [InlineData(TargetSelectorKind.AllDynamic, new ulong[] { 10, 20, 30 }, new ulong[] { 30 })]
    [InlineData(TargetSelectorKind.Classes, new ulong[] { 10, 20 }, new ulong[0])]
    [InlineData(TargetSelectorKind.Named, new ulong[] { 20 }, new ulong[] { 30 })]
    public void EverySelectorSelectsItsBodies(TargetSelectorKind kind, ulong[] selected, ulong[] boundarySelected)
    {
        var selector = kind switch
        {
            TargetSelectorKind.Named => TargetSelector.Named("interaction_target"),
            TargetSelectorKind.Classes => TargetSelector.OfClasses(new TargetClassId("capture-payload")),
            _ => new TargetSelector(kind)
        };
        Assert.Equal(selected, Selected(selector, 20, Part("ball", 10, -3, 4), Part("ball", 20, 3, 4), Part("weight", 30, 10, 4)));
        Assert.Equal(boundarySelected, Selected(selector, 30, Part("weight", 30, 10, 4)));
    }

    /// <summary>The bodies the selector selects, by both membership paths, which must agree. A Receiver far from the parts puts the
    /// capture-payload class set into the world, so the class selector's set has a world slot to dispatch through.</summary>
    private static ulong[] Selected(TargetSelector selector, ulong interactionTarget, params WorkshopGenericInstance[] parts)
    {
        var puzzle = new WorkshopPuzzle(new("test"), WorkshopPlacementMode.Manual, new(1f), default, default, default, default, default,
            InteractionTarget: new GpuBodyId(interactionTarget));
        var instances = new WorkshopInstances([.. parts, Part("basket", 90, -12, 1)]);
        var targets = WorkshopPhysicsCompiler.ResolveTarget(selector, puzzle, instances);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            new(new(2), WorkshopCadenceSettings.Default(), instances), new(1, 2));
        var world = Admit(scene);
        var layout = PhysicsGpuAbi.Layout(world);
        var argument = targets.Kind switch
        {
            BodyTargetKind.NamedBody => (uint)scene.Layout.GetBodySlot(targets.Body),
            BodyTargetKind.Classes => (uint)scene.TargetClassSets.IndexOf(targets.Classes),
            _ => PhysicsGpuAbi.NoBody
        };
        var byDeclaration = parts.Where(part => targets.Contains(part.Id, instances.Identities.BodyClasses(part.Id)))
            .Select(part => part.Id.Value).ToArray();
        var byWorld = parts.Where(part => PhysicsGpuAbi.MatchesTarget(world, in layout, (uint)targets.Kind, argument,
            (uint)scene.Layout.GetBodySlot(part.Id))).Select(part => part.Id.Value).ToArray();
        Assert.Equal(byDeclaration, byWorld);
        return byDeclaration;
    }

    /// <summary>A contact trigger admits a named or all-dynamic target and refuses a class target: the Switch's admitted trigger read
    /// back from the world with each kind (and its named slot when the kind names a body).</summary>
    [Theory]
    [InlineData(BodyTargetKind.NamedBody, true)]
    [InlineData(BodyTargetKind.AllDynamic, true)]
    [InlineData(BodyTargetKind.Classes, false)]
    public void AContactTriggerAdmitsItsTargetKinds(BodyTargetKind kind, bool admitted)
    {
        var entry = DeclaredPhysics.Of(new PartId("switch"));
        var contact = Assert.IsType<SignalContactDescriptor>(Assert.Single(entry.Signal!.Nodes));
        entry = entry with { Signal = entry.Signal with { Nodes = [contact with { Target = TargetSelector.Named("1") }] } };
        byte[] world;
        using (DeclaredPhysics.Scoped([entry]))
            world = Admit(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
                Free(Part("ball", 1, 0, 3), Part("switch", 3, 0, 1)), new(1, 2)));
        var record = PhysicsGpuAbi.Layout(world).TriggerOffset(0);
        var namedSlot = U32(world, record + PhysicsGpuAbi.TriggerNamedTargetOffset);
        Assert.NotEqual(PhysicsGpuAbi.NoBody, namedSlot);
        WriteU32(world, record + PhysicsGpuAbi.TriggerTargetKindOffset, (uint)kind);
        WriteU32(world, record + PhysicsGpuAbi.TriggerNamedTargetOffset, kind == BodyTargetKind.NamedBody ? namedSlot : PhysicsGpuAbi.NoBody);
        var refusal = Record.Exception(() => PhysicsGpuAbi.ReadTrigger(world, 0));
        Assert.Equal(admitted, refusal is null);
        if (refusal is not null) Assert.Equal("Invalid contact trigger declaration or padding.", refusal.Message);
    }

    // ---- G4 value sources ----------------------------------------------------------------------------------------------------------

    public enum ValueReader
    {
        Evaluate, SliderCompression, SliderStiffness, HingeStiffness, HingeDriveTargetSpeed, AirflowMaximumPower,
        TransmissionRatio, TransmissionCloseSeconds, DrivenSurfaceTravel, RunControlBinding
    }

    /// <summary>The sources each reader admits, derived from the reader's own rule: evaluation reads every source; a plain field
    /// (compression, stiffness, ratio, close duration, travel) takes a constant or an unsigned parameter; a hinge's own stiffness has no
    /// rotational unit, so only a constant; a drive's signed target speed takes a scalar range in rad/s, which a product (watts only)
    /// has not; an airflow power is non-negative watts, which a negated positive parameter is not; and only a plain parameter target
    /// speed is a run-control drive lane.</summary>
    private static readonly Dictionary<ValueReader, MechanicalValueSource[]> Admits = new()
    {
        [ValueReader.Evaluate] = [MechanicalValueSource.Constant, MechanicalValueSource.Parameter, MechanicalValueSource.Product,
            MechanicalValueSource.NegatedParameter],
        [ValueReader.SliderCompression] = [MechanicalValueSource.Constant, MechanicalValueSource.Parameter],
        [ValueReader.SliderStiffness] = [MechanicalValueSource.Constant, MechanicalValueSource.Parameter],
        [ValueReader.HingeStiffness] = [MechanicalValueSource.Constant],
        [ValueReader.HingeDriveTargetSpeed] = [MechanicalValueSource.Constant, MechanicalValueSource.Parameter,
            MechanicalValueSource.NegatedParameter],
        [ValueReader.AirflowMaximumPower] = [MechanicalValueSource.Constant, MechanicalValueSource.Parameter, MechanicalValueSource.Product],
        [ValueReader.TransmissionRatio] = [MechanicalValueSource.Constant, MechanicalValueSource.Parameter],
        [ValueReader.TransmissionCloseSeconds] = [MechanicalValueSource.Constant, MechanicalValueSource.Parameter],
        [ValueReader.DrivenSurfaceTravel] = [MechanicalValueSource.Constant, MechanicalValueSource.Parameter],
        [ValueReader.RunControlBinding] = [MechanicalValueSource.Parameter],
    };

    public static TheoryData<ValueReader, MechanicalValueSource> ReaderSources()
    {
        var data = new TheoryData<ValueReader, MechanicalValueSource>();
        foreach (var reader in Enum.GetValues<ValueReader>())
            foreach (var source in Enum.GetValues<MechanicalValueSource>()) data.Add(reader, source);
        return data;
    }

    /// <summary>Each of ten readers admits or refuses each source as its rule says (<see cref="Admits"/>), on a real package field; a
    /// refusal keeps its bundle code and path. Evaluation yields the constant, the parameter, its negation or the product; the airflow
    /// power's range is the constant, the parameter's bounds, their negation or the product of the operand ranges.</summary>
    [Theory]
    [MemberData(nameof(ReaderSources))]
    public void EveryValueSourceIsAdmittedByItsReaders(ValueReader reader, MechanicalValueSource source)
    {
        var admitted = Admits[reader].Contains(source);
        switch (reader)
        {
            case ValueReader.Evaluate:
                var values = new Dictionary<string, float> { ["g4"] = 2f, ["g4v"] = 3f };
                var expected = new Dictionary<MechanicalValueSource, float>
                {
                    [MechanicalValueSource.Constant] = 5f, [MechanicalValueSource.Parameter] = 2f,
                    [MechanicalValueSource.Product] = 6f, [MechanicalValueSource.NegatedParameter] = -2f,
                };
                Assert.Equal(expected[source], Value(source, 5f, "g4v").Evaluate(values));
                break;
            case ValueReader.SliderCompression:
                SliderField(source, admitted, Real("g4", ParameterUnit.Metre, 0f, .01f, 0f), .005f,
                    (slider, value) => slider with { Compression = value }, "Compression");
                break;
            case ValueReader.SliderStiffness:
                SliderField(source, admitted, Real("g4", ParameterUnit.NewtonPerMetre, 0f, 500f, 100f), 100f,
                    (slider, value) => slider with { Stiffness = value }, "Stiffness");
                break;
            case ValueReader.HingeStiffness:
                MotorField(source, admitted, Real("g4", ParameterUnit.None, 0f, 1f, 0f), 0f,
                    (hinge, value) => hinge with { Stiffness = value }, "motor.Hinges[0].Stiffness");
                break;
            case ValueReader.HingeDriveTargetSpeed:
                MotorField(source, admitted, Real("g4", ParameterUnit.RadianPerSecond, 1f, 2f, 1f), 3f,
                    (hinge, value) => hinge with { Drive = hinge.Drive!.Value with { TargetSpeed = value } }, "motor.Hinges[0].Drive.TargetSpeed");
                break;
            case ValueReader.AirflowMaximumPower:
                AirflowPower(source, admitted);
                break;
            case ValueReader.TransmissionRatio:
                TransmissionField("wound_spring", source, admitted, _ => Real("g4", ParameterUnit.MetrePerRadian, .01f, .02f, .01f),
                    _ => .05f, (transmission, value) => transmission with { Ratio = value }, "Ratio");
                break;
            case ValueReader.TransmissionCloseSeconds:
                TransmissionField("clutch", source, admitted, entry => Renamed(entry, "close_seconds"),
                    entry => Renamed(entry, "close_seconds").Default, (transmission, value) => transmission with { CloseSeconds = value },
                    "CloseSeconds");
                break;
            case ValueReader.DrivenSurfaceTravel:
                var conveyor = DeclaredPhysics.Of(new PartId("conveyor"));
                var travel = Renamed(conveyor, "surface_per_radian");
                conveyor = WithParameters(conveyor, travel) with { Mechanical = conveyor.Mechanical! with { DrivenSurfaces =
                    conveyor.Mechanical.DrivenSurfaces.Select(surface => surface with { TravelPerRadian = Value(source, travel.Default) }).ToArray() } };
                AssertField(conveyor, admitted, "conveyor.DrivenSurfaces.TravelPerRadian",
                    new(BundleErrorCode.OutOfRange, "conveyor.DrivenSurfaces.TravelPerRadian"));
                break;
            case ValueReader.RunControlBinding:
                var motor = Motor(source, Real("g4", ParameterUnit.RadianPerSecond, 1f, 2f, 1f), 3f,
                    (hinge, value) => hinge with { Drive = hinge.Drive!.Value with { TargetSpeed = value } });
                Assert.Equal(admitted ? 1 : 0, RunControlBindings.Lanes(motor, "g4").Count);
                Assert.Equal(source is MechanicalValueSource.Product or MechanicalValueSource.NegatedParameter,
                    RunControlBindings.IsBoundToNonLane(motor, "g4"));
                break;
        }
    }

    /// <summary>A plain travel (a constant or a parameter) that also carries a product is not a plain value, so the driven surface's
    /// travel reader refuses it at bundle validation; the same fields without the product are admitted by
    /// <see cref="EveryValueSourceIsAdmittedByItsReaders"/>.</summary>
    [Theory]
    [InlineData(MechanicalValueSource.Constant)]
    [InlineData(MechanicalValueSource.Parameter)]
    public void APlainTravelCarryingAProductIsRefused(MechanicalValueSource source)
    {
        var conveyor = DeclaredPhysics.Of(new PartId("conveyor"));
        var travel = Renamed(conveyor, "surface_per_radian");
        var product = MechanicalValue.Multiply(MechanicalOperand.Fixed(2f, ParameterUnit.Newton),
            MechanicalOperand.Fixed(3f, ParameterUnit.MetrePerSecond)).Product;
        var carried = Value(source, travel.Default) with { Product = product };
        conveyor = WithParameters(conveyor, travel) with { Mechanical = conveyor.Mechanical! with { DrivenSurfaces =
            conveyor.Mechanical.DrivenSurfaces.Select(surface => surface with { TravelPerRadian = carried }).ToArray() } };
        Assert.Contains(new BundleError(BundleErrorCode.OutOfRange, "conveyor.DrivenSurfaces.TravelPerRadian"), Check(conveyor));
    }

    /// <summary>A value of the source: the constant, parameter g4, g4 negated, or 2 N times the m/s parameter
    /// <paramref name="productKey"/>.</summary>
    private static MechanicalValue Value(MechanicalValueSource source, float constant, string productKey = "g4") => source switch
    {
        MechanicalValueSource.Constant => MechanicalValue.Fixed(constant),
        MechanicalValueSource.Parameter => MechanicalValue.FromParameter("g4"),
        MechanicalValueSource.Product => MechanicalValue.Multiply(MechanicalOperand.Fixed(2f, ParameterUnit.Newton),
            MechanicalOperand.FromParameter(productKey, ParameterUnit.MetrePerSecond)),
        MechanicalValueSource.NegatedParameter => MechanicalValue.NegatedParameter("g4"),
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    private static ParameterDescriptor Real(string key, ParameterUnit unit, float minimum, float maximum, float value) =>
        new(key, key.Replace('_', ' '), unit, ParameterKind.Real, minimum, maximum, value, []);

    /// <summary>The package's parameter <paramref name="key"/> copied as g4, so its unit, range and edit policy fit the field.</summary>
    private static ParameterDescriptor Renamed(BundleEntry entry, string key) =>
        entry.Metadata.Parameters.Single(parameter => parameter.Key == key) with { Key = "g4", Label = "Renamed" };

    private static BundleEntry WithParameters(BundleEntry entry, params ParameterDescriptor[] added) =>
        entry with { Metadata = entry.Metadata with { Parameters = [.. entry.Metadata.Parameters, .. added] } };

    private static void SliderField(MechanicalValueSource source, bool admitted, ParameterDescriptor parameter, float constant,
        Func<PrismaticSliderDescriptor, MechanicalValue, PrismaticSliderDescriptor> set, string field)
    {
        var entry = WithParameters(DeclaredPhysics.Of(new PartId("wound_spring")), parameter);
        entry = entry with { Mechanical = entry.Mechanical! with { Sliders = [set(entry.Mechanical.Sliders[0], Value(source, constant))] } };
        var path = $"wound_spring.Sliders[0].{field}";
        AssertField(entry, admitted, path, new(BundleErrorCode.OutOfRange, $"{path}: outside its declared range"));
    }

    private static BundleEntry Motor(MechanicalValueSource source, ParameterDescriptor parameter, float constant,
        Func<RevoluteHingeDescriptor, MechanicalValue, RevoluteHingeDescriptor> set)
    {
        var entry = WithParameters(DeclaredPhysics.Of(new PartId("motor")), parameter);
        return entry with { Mechanical = entry.Mechanical! with { Hinges = [set(entry.Mechanical.Hinges[0], Value(source, constant))] } };
    }

    private static void MotorField(MechanicalValueSource source, bool admitted, ParameterDescriptor parameter, float constant,
        Func<RevoluteHingeDescriptor, MechanicalValue, RevoluteHingeDescriptor> set, string path) =>
        AssertField(Motor(source, parameter, constant, set), admitted, path,
            new(BundleErrorCode.OutOfRange, $"{path}: outside its declared range"));

    private static void TransmissionField(string part, MechanicalValueSource source, bool admitted,
        Func<BundleEntry, ParameterDescriptor> parameter, Func<BundleEntry, float> constant,
        Func<MechanicalTransmissionDescriptor, MechanicalValue, MechanicalTransmissionDescriptor> set, string field)
    {
        var shipped = DeclaredPhysics.Of(new PartId(part));
        var entry = WithParameters(shipped, parameter(shipped));
        var transmission = Assert.Single(entry.Mechanical!.Transmissions!);
        entry = entry with { Mechanical = entry.Mechanical with { Transmissions = [set(transmission, Value(source, constant(shipped)))] } };
        var path = $"{part}.Transmissions.{field}";
        AssertField(entry, admitted, path, new(BundleErrorCode.OutOfRange, path));
    }

    private static void AirflowPower(MechanicalValueSource source, bool admitted)
    {
        var fan = WithParameters(DeclaredPhysics.Of(new PartId("fan")), Real("g4", ParameterUnit.Watt, 1f, 10f, 5f),
            Real("g4v", ParameterUnit.MetrePerSecond, 1f, 10f, 5f));
        var value = Value(source, 5f, "g4v");
        var ranges = new Dictionary<MechanicalValueSource, (float, float)>
        {
            [MechanicalValueSource.Constant] = (5f, 5f), [MechanicalValueSource.Parameter] = (1f, 10f),
            [MechanicalValueSource.Product] = (2f, 20f), [MechanicalValueSource.NegatedParameter] = (-10f, -1f),
        };
        Assert.True(MechanicalValueDomain.TryRange(value, fan.Metadata.Parameters, ParameterUnit.Watt, out var minimum, out var maximum));
        Assert.Equal(ranges[source], (minimum, maximum));
        fan = fan with { Mechanical = fan.Mechanical! with { AirflowSources =
            fan.Mechanical.AirflowSources.Select(airflow => airflow with { MaximumPower = value }).ToArray() } };
        AssertField(fan, admitted, "fan.Airflow", new(BundleErrorCode.OutOfRange, "fan.Airflow: outside its declared range"));
    }

    /// <summary>An admitted field draws no error on its path; a refused one draws exactly its reader's refusal.</summary>
    private static void AssertField(BundleEntry entry, bool admitted, string path, BundleError refusal)
    {
        var errors = Check(entry);
        if (admitted) Assert.DoesNotContain(errors, error => error.Detail.StartsWith(path, StringComparison.Ordinal));
        else Assert.Contains(refusal, errors);
    }

    // ---- G5 undefined values -------------------------------------------------------------------------------------------------------

    /// <summary>The reachable rows of the contract's undefined-value site list (#21 counts two).</summary>
    public enum UndefinedSite
    {
        CoordinateReference, TransmissionCoordinate, PresentationActuator, CompiledTransmissionCoordinate, CompiledActuator,
        CompiledSupplyDrive, WorldTransmissionTag, InputValidation, BundleAirflowInput, CompiledAirflowInput, TargetSetValidation,
        TargetSetMembership, WorldTargetMembership, SelectorResolution, BundleTargetSelector, ChamberSelector, ContactSelector,
        ValueEvaluation, OperandEvaluation, ValueRange, SliderCompressionSource, DriveTargetSpeedSource, RatioSource, RunControlSource
    }

    public static TheoryData<UndefinedSite> UndefinedSites() => new(Enum.GetValues<UndefinedSite>());

    /// <summary>A record whose descriptor type declares no continuous-work input kind.</summary>
    private sealed record UndeclaredAirflowInput(ChoicePredicate? Selection) : AirflowInputDescriptor(Selection);

    /// <summary>Each reachable site refuses an undefined value as it did before the tables: the same type and message, or the same bundle
    /// code and path. The transmission coordinate case also pins decision D9: a parameter ratio whose driving kind is undefined has no
    /// unit and is refused.</summary>
    [Theory]
    [MemberData(nameof(UndefinedSites))]
    public void UndefinedValuesAreRefusedAtEverySite(UndefinedSite site)
    {
        const CoordinateKind coordinate = (CoordinateKind)9;
        var undefinedSource = (MechanicalValueSource)9;
        switch (site)
        {
            case UndefinedSite.CoordinateReference:
                Refused("Invalid constraint coordinate reference.", () => default(ConstraintCoordinateReference).Validate());
                break;
            case UndefinedSite.TransmissionCoordinate:
            {
                var entry = WithParameters(DeclaredPhysics.Of(new PartId("wound_spring")),
                    Real("g4", ParameterUnit.RadianPerMetre, .01f, .02f, .01f));
                var transmission = Assert.Single(entry.Mechanical!.Transmissions!);
                entry = entry with { Mechanical = entry.Mechanical with { Transmissions =
                    [transmission with { Driving = new(coordinate, 0), Ratio = MechanicalValue.FromParameter("g4") }] } };
                var errors = Check(entry);
                Assert.Contains(new BundleError(BundleErrorCode.OutOfRange, "wound_spring.Transmissions.Coordinates"), errors);
                Assert.Contains(new BundleError(BundleErrorCode.OutOfRange, "wound_spring.Transmissions.Ratio"), errors);
                break;
            }
            case UndefinedSite.PresentationActuator:
                Assert.Contains(new BundleError(BundleErrorCode.OutOfRange, "motor.Presentation.Actuator: outside its declared range"),
                    Check(MotorActuator(coordinate)));
                break;
            case UndefinedSite.CompiledTransmissionCoordinate:
            {
                var entry = DeclaredPhysics.Of(new PartId("wound_spring"));
                var transmission = Assert.Single(entry.Mechanical!.Transmissions!);
                entry = entry with { Mechanical = entry.Mechanical with { Transmissions = [transmission with { Driving = new(coordinate, 0) }] } };
                CompileRefused(entry, "Unsupported constraint coordinate.", Part("wound_spring", 1, 0, 3));
                break;
            }
            case UndefinedSite.CompiledActuator:
                CompileRefused(MotorActuator(coordinate), "Unsupported or out-of-range actuator coordinate.", Part("motor", 1, 0, 3));
                break;
            case UndefinedSite.CompiledSupplyDrive:
            {
                var entry = DeclaredPhysics.Of(new PartId("motor"));
                entry = entry with { Electrical = entry.Electrical! with { SupplyGraph = entry.Electrical.SupplyGraph! with { Nodes =
                    [new SupplyConsumerDescriptor(new("consumer"), [new SupplyDriveTarget(new(coordinate, 0))])] } } };
                CompileRefused(entry, "Unknown supply consumer target.", Part("motor", 1, 0, 3));
                break;
            }
            case UndefinedSite.WorldTransmissionTag:
            {
                var world = Admit(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
                    Free(Part("wound_spring", 1, 0, 3)), new(1, 2)));
                WriteU32(world, PhysicsGpuAbi.Layout(world).MechanicalTransmissionOffset(0) + PhysicsGpuAbi.MechanicalTransmissionDrivingKindOffset,
                    (uint)coordinate);
                Refused("Undefined mechanical transmission ABI tag.", () => PhysicsGpuAbi.ReadMechanicalTransmission(world, 0));
                break;
            }
            case UndefinedSite.InputValidation:
                Refused("Invalid exact continuous-work input.",
                    () => new ContinuousWorkInput((ContinuousWorkInputKind)9, default, default, default, 0, true).Validate());
                break;
            case UndefinedSite.BundleAirflowInput:
                Refused("Unsupported airflow input.", () => AirflowDomain.Validate(UndeclaredFanInput()));
                break;
            case UndefinedSite.CompiledAirflowInput:
                CompileRefused(UndeclaredFanInput(), "Unknown continuous-work input.", FanIntegrationTests.Fan());
                break;
            case UndefinedSite.TargetSetValidation:
                Refused("Invalid declared body target set.", () => new BodyTargetSet((BodyTargetKind)9, default).Validate());
                break;
            case UndefinedSite.TargetSetMembership:
                Refused("Undefined target policy.", () => new BodyTargetSet((BodyTargetKind)9, default).Contains(new(1), TargetMask.Empty));
                break;
            case UndefinedSite.WorldTargetMembership:
            {
                var world = Admit(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
                    Free(Part("ball", 1, 0, 3)), new(1, 2)));
                var layout = PhysicsGpuAbi.Layout(world);
                Refused("Target policy does not name admitted bodies.",
                    () => PhysicsGpuAbi.MatchesTarget(world, in layout, 9u, PhysicsGpuAbi.NoBody, 0u));
                break;
            }
            case UndefinedSite.SelectorResolution:
                Refused("Undefined target selector kind.", () => WorkshopPhysicsCompiler.ResolveTarget(
                    new TargetSelector((TargetSelectorKind)9), default, new WorkshopInstances(Part("ball", 1, 0, 3))));
                break;
            case UndefinedSite.BundleTargetSelector:
            {
                var entry = DeclaredPhysics.Of(new PartId("bumper"));
                var work = Assert.Single(entry.Mechanical!.ContactWorks) with { Target = new TargetSelector((TargetSelectorKind)9) };
                Assert.Contains(new BundleError(BundleErrorCode.UndefinedEnum, "bumper.ContactWorks.Target.Kind: undefined enum value"),
                    Check(entry with { Mechanical = entry.Mechanical with { ContactWorks = [work] } }));
                break;
            }
            case UndefinedSite.ChamberSelector:
            {
                var entry = DeclaredPhysics.Of(new PartId("cannon"));
                entry = entry with { Mechanical = entry.Mechanical! with { ChamberRegions = entry.Mechanical.ChamberRegions!
                    .Select(region => region with { Target = new TargetSelector((TargetSelectorKind)9) }).ToArray() } };
                Assert.Contains(new BundleError(BundleErrorCode.OutOfRange, "cannon.ChamberRegions.Geometry"), Check(entry));
                break;
            }
            case UndefinedSite.ContactSelector:
            {
                var entry = DeclaredPhysics.Of(new PartId("switch"));
                var contact = Assert.IsType<SignalContactDescriptor>(Assert.Single(entry.Signal!.Nodes));
                entry = entry with { Signal = entry.Signal with { Nodes = [contact with { Target = new TargetSelector((TargetSelectorKind)9) }] } };
                Assert.Contains(new BundleError(BundleErrorCode.OutOfRange, "switch.Signal.Contact"), Check(entry));
                break;
            }
            case UndefinedSite.ValueEvaluation:
                Refused("Invalid or unresolved mechanical value.",
                    () => new MechanicalValue(undefinedSource, 0f, null).Evaluate(new Dictionary<string, float>()));
                break;
            case UndefinedSite.OperandEvaluation:
                Refused("Invalid mechanical product operand.",
                    () => new MechanicalOperand(undefinedSource, ParameterUnit.Newton, 0f, null).Evaluate(new Dictionary<string, float>()));
                break;
            case UndefinedSite.ValueRange:
                Assert.False(MechanicalValueDomain.TryRange(new MechanicalValue(undefinedSource, 0f, null), [], ParameterUnit.Watt, out _, out _));
                break;
            case UndefinedSite.SliderCompressionSource:
            {
                var entry = DeclaredPhysics.Of(new PartId("wound_spring"));
                entry = entry with { Mechanical = entry.Mechanical! with { Sliders =
                    [entry.Mechanical.Sliders[0] with { Compression = new MechanicalValue(undefinedSource, 0f, null) }] } };
                Assert.Contains(new BundleError(BundleErrorCode.UndefinedEnum, "wound_spring.Sliders[0].Compression.Source: undefined enum value"),
                    Check(entry));
                break;
            }
            case UndefinedSite.DriveTargetSpeedSource:
                Assert.Contains(new BundleError(BundleErrorCode.UndefinedEnum, "motor.Hinges[0].Drive.TargetSpeed.Source: undefined enum value"),
                    Check(UndefinedTargetSpeed()));
                break;
            case UndefinedSite.RatioSource:
            {
                var entry = DeclaredPhysics.Of(new PartId("wound_spring"));
                var transmission = Assert.Single(entry.Mechanical!.Transmissions!);
                entry = entry with { Mechanical = entry.Mechanical with { Transmissions =
                    [transmission with { Ratio = new MechanicalValue(undefinedSource, 0f, null) }] } };
                Assert.Contains(new BundleError(BundleErrorCode.OutOfRange, "wound_spring.Transmissions.Ratio"), Check(entry));
                break;
            }
            case UndefinedSite.RunControlSource:
            {
                var entry = UndefinedTargetSpeed();
                Assert.Empty(RunControlBindings.Lanes(entry, "g4"));
                Assert.False(RunControlBindings.IsBoundToNonLane(entry, "g4"));
                break;
            }
        }
    }

    private static BundleEntry MotorActuator(CoordinateKind kind)
    {
        var entry = DeclaredPhysics.Of(new PartId("motor"));
        return entry with { Presentation = entry.Presentation with { Bindings = entry.Presentation.Bindings
            .Select(binding => binding.Actuator is null ? binding : binding with { Actuator = new(kind, 0) }).ToArray() } };
    }

    private static BundleEntry UndeclaredFanInput()
    {
        var entry = DeclaredPhysics.Of(new PartId("fan"));
        return entry with { Mechanical = entry.Mechanical! with { AirflowSources = entry.Mechanical.AirflowSources
            .Select(source => source with { Inputs = [new UndeclaredAirflowInput(null) { Enable = null }] }).ToArray() } };
    }

    private static BundleEntry UndefinedTargetSpeed()
    {
        var entry = WithParameters(DeclaredPhysics.Of(new PartId("motor")), Real("g4", ParameterUnit.RadianPerSecond, 1f, 2f, 1f));
        var hinge = entry.Mechanical!.Hinges[0];
        return entry with { Mechanical = entry.Mechanical with { Hinges =
            [hinge with { Drive = hinge.Drive!.Value with { TargetSpeed = new MechanicalValue((MechanicalValueSource)9, 0f, "g4") } }] } };
    }

    /// <summary>The site throws exactly <see cref="ArgumentException"/>, the type every listed site threw at the baseline.</summary>
    private static void Refused(string message, Action action) =>
        Assert.Equal(message, Assert.Throws<ArgumentException>(action).Message);

    private static void Refused(string message, Func<object> action) => Refused(message, () => { _ = action(); });

    private static void CompileRefused(BundleEntry entry, string message, params IWorkshopInstance[] parts)
    {
        using var scope = DeclaredPhysics.Scoped([entry]);
        Refused(message, () => WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Free(parts), new(101, 206),
            new(7)));
    }

    // ---- Shared ------------------------------------------------------------------------------------------------------------------

    private static WorkshopGenericInstance Part(string id, ulong body, float x, float y) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new(id), new(body), x, y, 0, 0, 0, 0, 1);

    private static WorkshopConstruction Free(params IWorkshopInstance[] instances) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(instances));

    private static byte[] Admit(IPhysicsSceneDeclaration scene) =>
        PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));

    private static IReadOnlyList<BundleError> Check(BundleEntry entry) => BundleValidator.Validate([new(entry.Metadata.Id, entry)]);

    private static uint U32(byte[] world, int offset) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(world.AsSpan(offset));

    private static void WriteU32(byte[] world, int offset, uint value) =>
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(world.AsSpan(offset), value);
}
