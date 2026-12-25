using System.Numerics;
using System.Reflection;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL's committed performance fixtures (epics.md, story ENGINE-ROW-KERNEL, *Performance*): R1, R2 and R5 at
/// the story's sizes and the Solver Annex's fair moving scene, each built exactly as the story and the annex define it and admitted
/// through the production admission (<see cref="PhysicsGpuAbi.Admission"/>, via <see cref="LawScene"/>). Later performance stories reuse
/// them unchanged. Every value below is the definition's; a value the definition leaves open is named where it is chosen.</summary>
internal static class RowKernelPerformanceFixtures
{
    /// <summary>The fixtures' settle and measured windows: a 2 s settle, then 600 measured ticks (5 s at 120 Hz).</summary>
    public const int SettleTicks = 240;
    public const int MeasuredTicks = 600;

    /// <summary>R1's grid sides: 8 × 8, 16 × 16 and 32 × 32 boxes.</summary>
    public static readonly int[] RestingGridSides = [8, 16, 32];

    /// <summary>The one material of R1 and R2 (restitution 0, friction 0.5, rolling resistance 0). The bounce threshold, which a
    /// zero restitution never reads, is the workbench's 0.1 m/s.</summary>
    private static readonly LawMaterial PileMaterial = new(0f, .1f, .5f, 0f);

    /// <summary>The fair moving scene's one material (restitution 0, friction 0.1, rolling resistance 0; threshold as above).</summary>
    private static readonly LawMaterial FairMaterial = new(0f, .1f, .1f, 0f);

    /// <summary>R1: resting 1 kg boxes of side 0.2 m in one layer, <paramref name="side"/> × <paramref name="side"/>, 0.05 m apart
    /// (face to face, a 0.25 m pitch), centred on a static floor box whose top face is y = 0, each box resting on it.</summary>
    public static FixtureScene RestingGrid(int side)
    {
        var scene = new LawScene(bench: false);
        const float pitch = .25f;
        var extent = side * pitch * .5f + .5f;
        scene.StaticBox(new(0f, -.5f, 0f), new(extent, .5f, extent), material: PileMaterial);
        var bodies = new List<GpuBodyId>(side * side);
        for (var z = 0; z < side; z++)
            for (var x = 0; x < side; x++)
                bodies.Add(scene.Box(new((x - (side - 1) * .5f) * pitch, .1f, (z - (side - 1) * .5f) * pitch), new(.1f), 1f, PileMaterial));
        return new(scene.Admit().Scene, bodies);
    }

    /// <summary>R2: 256 bodies of 1 kg (85 spheres of radius 0.1 m, 85 boxes of side 0.2 m, 86 cylinders of radius 0.1 m and height
    /// 0.2 m, axis vertical) dropped from rest, unrotated, from a lattice of 4 layers of 8 × 8 sites 0.25 m apart (centres ±0.125 …
    /// ±0.875 m in x and z, 0.5, 0.75, 1.0 and 1.25 m above the bin floor) into a static bin: a 2 × 2 m floor whose top face is y = 0
    /// and four 1.0 m walls with inner faces at ±1.0 m. Sites run by layer (lowest first), then z, then x, each ascending; site i is a
    /// cylinder when i mod 3 = 0, a sphere when 1 and a box when 2. The bin's floor and side thickness, 0.1 m, is this fixture's
    /// choice; the definition fixes only their inner faces.</summary>
    public static FixtureScene MixedPile()
    {
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, -.05f, 0f), new(1.1f, .05f, 1.1f), material: PileMaterial);
        scene.StaticBox(new(1.05f, .5f, 0f), new(.05f, .5f, 1.1f), material: PileMaterial);
        scene.StaticBox(new(-1.05f, .5f, 0f), new(.05f, .5f, 1.1f), material: PileMaterial);
        scene.StaticBox(new(0f, .5f, 1.05f), new(1.1f, .5f, .05f), material: PileMaterial);
        scene.StaticBox(new(0f, .5f, -1.05f), new(1.1f, .5f, .05f), material: PileMaterial);
        var bodies = new List<GpuBodyId>(256);
        var site = 0;
        for (var layer = 0; layer < 4; layer++)
            for (var z = 0; z < 8; z++)
                for (var x = 0; x < 8; x++, site++)
                {
                    var at = new Vector3(-.875f + .25f * x, .5f + .25f * layer, -.875f + .25f * z);
                    bodies.Add((site % 3) switch
                    {
                        0 => scene.Cylinder(at, .1f, .1f, 1f, PileMaterial),
                        1 => scene.Sphere(at, .1f, 1f, PileMaterial, Vector3.Zero, Vector3.Zero, 0f, LawScene.Gravity),
                        _ => scene.Box(at, new(.1f), 1f, PileMaterial),
                    });
                }
        return new(scene.Admit().Scene, bodies);
    }

    /// <summary>R5: one revolute drive held at its grant-limited bound and one airflow source loading a hinged plate, at default
    /// gravity over a static floor whose top face is y = 0. The rotor, a 5 kg solid cylinder of radius 0.2 m and height 0.05 m, turns
    /// on a vertical-axis <c>Revolute</c> to static geometry with its centre 0.5 m above the floor; the hinge declares an axial damper
    /// (k = 0, c = 0.2 N·m·s/rad) and a velocity drive (torque cap 2 N·m, target 10 rad/s) fed by its own 10 W source. The plate, a
    /// 1 kg box of 0.5 × 0.5 × 0.02 m, hangs from a horizontal <c>Revolute</c> along its top edge 1.5 m above the floor and 3 m from the
    /// rotor; the airflow source (reach 1.0 m, terminal radius 0.25 m, flow speed 5 m/s, maximum force 2 N, maximum power 10 W,
    /// pressure scale 1), fed by its own 20 W source, sits 0.5 m in front of the plate's centre with its axis horizontal and normal to
    /// the plate, and the plate is its receiver. The sources' stores (10⁶ J) are this fixture's choice: neither empties in the run.</summary>
    public static FixtureScene DriveAndAirflow()
    {
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, -.5f, 0f), new(5f, .5f, 5f), material: PileMaterial);
        var vertical = new ConstraintFrame(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f));

        var rotorAnchor = scene.StaticSphere(new(0f, .5f, 0f), .05f, Quaternion.Identity, PileMaterial);
        var rotor = scene.Cylinder(new(0f, .5f, 0f), .2f, .025f, 5f, PileMaterial);
        scene.Own(rotor, rotorAnchor);
        var shaft = scene.Revolute(rotorAnchor, rotor, vertical, vertical, -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        scene.RevoluteDamping(shaft, .2f);
        scene.RevoluteDrive(shaft, 10f, 2f, 10f);
        var driveBattery = scene.StaticBox(new(-3f, .1f, 3f), new(.1f), material: PileMaterial);
        scene.Consumer(rotorAnchor, scene.LimitedSource(driveBattery, 1e6f, 10f), SupplyConsumer.Revolute(shaft));

        var plateAnchor = scene.StaticSphere(new(3f, 1.5f, 0f), .05f, Quaternion.Identity, PileMaterial);
        var plate = scene.Box(new(3f, 1.25f, 0f), new(.01f, .25f, .25f), 1f, PileMaterial);
        scene.Revolute(plateAnchor, plate, ConstraintFrame.Identity, new(new(0f, .25f, 0f), Quaternion.Identity), -MathF.PI / 2f,
            MathF.PI / 2f, 0f);
        var nozzle = scene.StaticBox(new(2.5f, 1.25f, 0f), new(.05f), material: PileMaterial);
        var airflowBattery = scene.StaticBox(new(-3f, .1f, -3f), new(.1f), material: PileMaterial);
        scene.ShapedElectricalAirflow(nozzle, scene.LimitedSource(airflowBattery, 1e6f, 20f), Vector3.UnitX, reach: 1f,
            outletRadius: .05f, terminalRadius: .25f, flowSpeed: 5f, maximumForce: 2f, maximumPower: 10f);
        scene.AirflowTarget(plate);
        return new(scene.Admit().Scene, [rotor, plate]);
    }

    /// <summary>The Solver Annex's fair moving scene: default gravity, one material (restitution 0, friction 0.1, rolling resistance 0),
    /// a static floor box of half-extents (12, 0.5, 12) m at (0, −0.5, 0) m and fourteen lanes, lane i with frame origin
    /// (0, 1, −6.5 + i) m rotated −0.12 rad about +z, each a static ramp box (6.5, 0.1, 0.3) m at the lane origin, two static side walls
    /// (6.5, 0.2, 0.02) m at lane-frame (0, 0.2, ±0.32) m and 15 dynamic bodies at rest (boxes 0.2 m cubes in the lane's rotation,
    /// spheres of radius 0.1 m): 210 bodies.</summary>
    public static FixtureScene FairMovingScene()
    {
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, -.5f, 0f), new(12f, .5f, 12f), material: FairMaterial);
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.12f);
        var bodies = new List<GpuBodyId>(210);
        for (var lane = 0; lane < 14; lane++)
        {
            var origin = new Vector3(0f, 1f, -6.5f + lane);
            Vector3 At(float u, float y, float w) => origin + Vector3.Transform(new Vector3(u, y, w), rotation);
            scene.StaticBox(origin, new(6.5f, .1f, .3f), rotation, FairMaterial);
            scene.StaticBox(At(0f, .2f, .32f), new(6.5f, .2f, .02f), rotation, FairMaterial);
            scene.StaticBox(At(0f, .2f, -.32f), new(6.5f, .2f, .02f), rotation, FairMaterial);
            void Box(float u, int level, float mass) =>
                bodies.Add(scene.Box(At(u, .2f + .2f * level, 0f), new(.1f), mass, FairMaterial, rotation));
            void Sphere(float u, float y, float mass) =>
                bodies.Add(scene.Sphere(At(u, y, 0f), .1f, mass, FairMaterial, Vector3.Zero, Vector3.Zero, 0f, LawScene.Gravity));
            Box(-5.6f, 0, 1f); Box(-5.6f, 1, 2f); Box(-5.6f, 2, 4f);
            Sphere(-5.1f, .2f, 2f);
            Sphere(-4.8f, .2f, 1f);
            Sphere(-4.5f, .5f + .1f * (lane % 4), 1f);
            Box(-4.2f, 0, 2f);
            Box(-3.6f, 0, 1f); Box(-3.6f, 1, 2f);
            Sphere(-3.1f, .2f, 1f);
            Box(-2.6f, 0, 4f);
            Sphere(-2.3f, .8f + .1f * (lane % 3), 2f);
            Sphere(-2.0f, .2f, 2f);
            Box(-1.6f, 0, 1f);
            Sphere(-1.1f, .2f, 1f);
        }
        return new(scene.Admit().Scene, bodies);
    }

    /// <summary>The fair moving scene's run: 480 ticks (4 s at 120 Hz), valid when at least 105 bodies move faster than 0.05 m/s at
    /// every tick from 0.5 s to 4 s.</summary>
    public const int FairTicks = 480;
    public const int FairValidFromTick = 60;
    public const int FairMovingBodies = 105;
    public const float FairMovingSpeed = .05f;

    /// <summary>R4 (ENGINE-SPATIAL-QUERIES E11): <paramref name="instances"/> instances, 4 m apart along x, of each counted capability on
    /// a static floor whose top face is y = 0: an airflow source on a static nozzle at (x_i, 1, −2) blowing along +x (the law harness's
    /// reach 5 m and terminal radius 1 m, store fed), and a finite-work chamber around a static frame at (x_i, 0.6, 2) (region radius
    /// 0.48 m, half-length 0.55 m, axis +y; the frame's collider 2 m below, its weightless 0.3 m ball payload inside), a guide on a
    /// static 0.1 m frame at (x_i, 1, −6) (local box ±0.5 m, any support height, 4 m/s²) and a compliant surface on a static 0.1 m frame
    /// at (x_i, 0.5, −10) (footprint ±0.5 m, rest 0.2 m above the frame, so its prism spans every height at that footprint), and a
    /// residence sensor on a static 0.05 m frame at (x_i, 1, −14) watching the instance's payload (its ±1 m centre-in-volume box
    /// around the frame, counted under <c>QueryUser.Residence</c>), and a passage aperture 0.5 m above a static 0.05 m frame at
    /// (x_i, 1, −18) facing +x (radius 0.3 m, rearm 0.1 m, counted under <c>QueryUser.Passage</c>). Then <paramref name="outsideBodies"/>
    /// weightless 0.1 m balls at rest in rows from z = 6 m, beside every volume and outside every cull box, each an airflow receiver
    /// (one centre sample). With <paramref name="insideBodies"/>, one weightless 0.05 m ball inside the first cone's box (also an
    /// airflow receiver), one inside the first chamber's box but outside its material region (at the box's corner, 0.59 m from the
    /// axis), one 0.2 m off the first guide's centre, one 0.5 m above the first bed, one 0.2 m above the first residence frame and one
    /// 0.2 m upstream of the first aperture, so each counted capability's box query gains one collider.</summary>
    public static FixtureScene CapabilityVolumes(int instances, int outsideBodies, bool insideBodies)
    {
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, -.5f, 0f), new(12f, .5f, 12f), material: PileMaterial);
        var bodies = new List<GpuBodyId>();
        for (var i = 0; i < instances; i++)
        {
            var x = 4f * i - 6f;
            var nozzle = scene.StaticBox(new(x, 1f, -2f), new(.05f), material: PileMaterial);
            scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, scene.EnergyStore(nozzle, 1e6f, 1e6f), default, default, 0, true));
            var frame = scene.StaticBox(new(x, .6f, 2f), new(.1f), material: PileMaterial, colliderOffset: new(0f, -2f, 0f));
            var payload = scene.Sphere(new(x, .6f, 2f), .3f, 1f, PileMaterial, Vector3.Zero, Vector3.Zero, 0f, 0f);
            scene.FiniteWork(frame, payload, 45f, 45f);
            bodies.Add(payload);
            var guideFrame = scene.StaticBox(new(x, 1f, -6f), new(.05f), material: PileMaterial);
            scene.Guide(guideFrame, new(-.5f), new(.5f), -16f, 0f, 4f);
            var bedFrame = scene.StaticBox(new(x, .5f, -10f), new(.05f), material: PileMaterial);
            scene.CompliantSurface(bedFrame, .5f, .5f, .2f, .3f, .1f, 300f, .12f);
            var sensorFrame = scene.StaticBox(new(x, 1f, -14f), new(.05f), material: PileMaterial);
            scene.Residence(sensorFrame, payload, Vector3.Zero);
            var passageFrame = scene.StaticBox(new(x, 1f, -18f), new(.05f), material: PileMaterial);
            scene.Passage(passageFrame, new(0f, .5f, 0f), Quaternion.Identity, .3f, .1f, 0f);
        }
        for (var k = 0; k < outsideBodies; k++)
        {
            var outside = scene.Sphere(new(-7f + .5f * (k % 28), .5f, 6f + .5f * (k / 28)), .1f, 1f, PileMaterial, Vector3.Zero, Vector3.Zero, 0f, 0f);
            scene.AirflowTarget(outside);
            bodies.Add(outside);
        }
        if (insideBodies)
        {
            var inCone = scene.Sphere(new(-4f, 1f, -2f), .05f, 1f, PileMaterial, Vector3.Zero, Vector3.Zero, 0f, 0f);
            scene.AirflowTarget(inCone);
            bodies.Add(inCone);
            bodies.Add(scene.Sphere(new(-6f + .42f, .6f, 2f + .42f), .05f, 1f, PileMaterial, Vector3.Zero, Vector3.Zero, 0f, 0f));
            bodies.Add(scene.Sphere(new(-5.8f, 1f, -6f), .05f, 1f, PileMaterial, Vector3.Zero, Vector3.Zero, 0f, 0f));
            bodies.Add(scene.Sphere(new(-6f, 1.2f, -10f), .05f, 1f, PileMaterial, Vector3.Zero, Vector3.Zero, 0f, 0f));
            bodies.Add(scene.Sphere(new(-6f, 1.2f, -14f), .05f, 1f, PileMaterial, Vector3.Zero, Vector3.Zero, 0f, 0f));
            bodies.Add(scene.Sphere(new(-6.2f, 1.5f, -18f), .05f, 1f, PileMaterial, Vector3.Zero, Vector3.Zero, 0f, 0f));
        }
        return new(scene.Admit().Scene, bodies);
    }

    /// <summary>R4's contact-row extension (ENGINE-CONTACT-OBSERVATIONS C5). A static floor whose top is y = 0 and a static 1 × 0.1 × 1 m
    /// plate on it owning one row of each kind: a trigger at 1 m/s, a store-less work at 1 m/s, a load row over its top face (loaded
    /// from 0.5 kg), an integrity observer of 1 N·s from 0.5 m/s and a touch row, each admitting every dynamic body. A 1 kg ball
    /// (restitution 0.5, as is the plate) falls 0.5 m onto the plate's centre and bounces; a second 1 kg, 0.1 m ball rests on the floor
    /// at x = 3 m, one contact a substep. Then <paramref name="unrelatedRows"/> static 0.1 m boxes in the air at y = 5 m, 0.3 m apart,
    /// each owning one row of each kind on colliders that never touch anything. With <paramref name="rowOnTheFloor"/>, the floor owns
    /// one more touch row, on a collider the resting ball touches.</summary>
    public static ContactRowsFixture ContactRows(int unrelatedRows, bool rowOnTheFloor)
    {
        var bouncy = new LawMaterial(.5f, .1f, .5f, 0f);
        var everyDynamic = new BodyTargetSet(BodyTargetKind.AllDynamic, default);
        var cooldown = ContactWorkDeclaration.MinimumCooldownPhysicalSteps;
        var scene = new LawScene(bench: false);
        var floor = scene.StaticBox(new(0f, -.5f, 0f), new(12f, .5f, 12f), material: PileMaterial);
        var plateHalf = new Vector3(.5f, .05f, .5f);
        var plate = scene.StaticBox(new(0f, plateHalf.Y, 0f), plateHalf, material: bouncy);
        void Rows(GpuBodyId owner, Vector3 half)
        {
            scene.Trigger(owner, everyDynamic, 1f);
            scene.StorelessContactWork(owner, everyDynamic, 1f, cooldown);
            scene.ContactLoad(owner, half, .5f);
            scene.IntegrityObserver(owner, 1f, .5f, IntegrityRepeat.EveryStrike);
            scene.ContactTouch(owner, everyDynamic);
        }
        Rows(plate, plateHalf);
        var ball = scene.Sphere(new(0f, 2f * plateHalf.Y + .1f + .5f, 0f), .1f, 1f, bouncy, Vector3.Zero, Vector3.Zero, 0f, LawScene.Gravity);
        scene.Sphere(new(3f, .1f, 0f), .1f, 1f, PileMaterial, Vector3.Zero, Vector3.Zero, 0f, LawScene.Gravity);
        if (rowOnTheFloor) scene.ContactTouch(floor, everyDynamic);
        for (var k = 0; k < unrelatedRows; k++)
            Rows(scene.StaticBox(new(-10f + .3f * (k % 32), 5f, -10f + .3f * (k / 32)), new(.1f), material: PileMaterial), new(.1f));
        return new(scene.Admit(), plate, ball);
    }
}

/// <summary>One admitted fixture and the dynamic bodies it declares, in declaration order.</summary>
internal sealed record FixtureScene(IPhysicsSceneDeclaration Physics, IReadOnlyList<GpuBodyId> Bodies);

/// <summary>R4's contact-row fixture (<see cref="RowKernelPerformanceFixtures.ContactRows"/>): its admitted world, the plate owning the
/// observed rows and the bouncing ball.</summary>
internal sealed record ContactRowsFixture(LawWorld World, GpuBodyId Plate, GpuBodyId Ball);

/// <summary>Steps a fixture through the production device (the same path <c>RevoluteDriveTests</c>' rig takes), with every declared
/// source enabled: Admit, then Advance and Commit one tick at a time.</summary>
internal sealed class FixtureRun : IAsyncDisposable
{
    private static readonly WorkshopGpuProfile Profile = new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1));
    private readonly WorkshopGpuDevice _device;
    private readonly WorkshopCompiledScene _scene;
    private readonly ElectricalEnable[] _enables;
    private WorkshopRead _read;
    private ulong _sequence;

    private static readonly Lazy<bool> Installed = new(() =>
    {
        var entries = PartRegistry.Read(RuntimeTestServices.Bundle,
            File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "elements", "elements.bundle.json")));
        DeclaredPhysics.Install(RuntimeTestServices.Bundle, entries);
        DeclaredPorts.Install(ElementPortCatalogue.FromBundle(entries));
        return true;
    });

    private FixtureRun(FixtureScene fixture)
    {
        _ = Installed.Value;
        Fixture = fixture;
        _device = new WorkshopGpuDevice(new BrowserGpuTransport(new CuriousContraptions.Abstractions.EventRingPublication()),
            fixture.Physics.Document);
        var empty = CompiledSceneFixture.Compile(new(new(1), WorkshopCadenceSettings.Default(), WorkshopInstances.Empty));
        var owners = fixture.Physics.SupplyGraph.Nodes.ToArray().Select(node => node.Owner);
        _scene = new WorkshopCompiledScene(empty.Identity, empty.Revision, empty.Settings, fixture.Physics, empty.Activation, [], owners, []);
        _enables = Enumerable.Repeat(ElectricalEnable.Enabled, fixture.Physics.Electrical.Sources.Length).ToArray();
    }

    public FixtureScene Fixture { get; }

    public static async Task<FixtureRun> Admit(FixtureScene fixture)
    {
        var run = new FixtureRun(fixture);
        var candidate = await run._device.Admit(run._scene, new(1), Profile, new(++run._sequence));
        run._device.Commit(candidate.Sequence); run._device.Discard(candidate.Sequence);
        run._read = candidate.Read;
        return run;
    }

    /// <summary>Advances and commits one tick.</summary>
    public async Task Advance()
    {
        var candidate = await _device.Advance(_read, new(++_sequence),
            new WorkshopTickControls(_enables) { DriveTarget = TickControlComposition.For(_read.Electrical, _read.DriveTargets, []).DriveTarget });
        _device.Commit(candidate.Sequence); _device.Discard(candidate.Sequence);
        _read = candidate.Read;
    }

    /// <summary>The committed state of one body.</summary>
    public LawBody Body(GpuBodyId id) => LawState.Read(Fixture.Physics, _device.CommittedWorld.ToArray(), id);

    /// <summary>The solver kernel test interface's captured view of the next tick's first substep from the committed world and inputs
    /// (<see cref="RowCapture.Of"/>), so the Run is unchanged.</summary>
    public RowCapture Capture() => RowCapture.Of(_device.CommittedWorld.Span, _device.CommittedInputs, Fixture.Physics.DrivenSurfaces);

    /// <summary>The number of the fixture's bodies whose committed linear speed exceeds <paramref name="speed"/>.</summary>
    public int MovingFasterThan(float speed)
    {
        var world = _device.CommittedWorld.ToArray();
        return Fixture.Bodies.Count(id => LawState.Read(Fixture.Physics, world, id).Speed > speed);
    }

    public ValueTask DisposeAsync() => _device.DisposeAsync();
}

/// <summary>The captured-view side of the solver kernel test interface (testing guidance, defined interfaces): one production tick
/// (<see cref="WorkshopPhysicsEngine.Advance"/>) of an engine of the capture's own, from a copy of a committed world and the inputs it
/// was stepped with, its carried row state (warm store, capture reactions, shaft allowances, committed <c>ContactWork</c>
/// occurrences) cold, so the Run that committed the world is unchanged. At the tick's substep <c>substep</c>, once L4 has assembled it
/// (<see cref="WorkshopPhysicsEngine.RowAssembled"/>), it copies the row and body tables, the source tables L4 read (L3's contact points,
/// the L2S row-source records, their consumers and the shaft inputs as lists of their own; the bodies, colliders, joints, transmissions
/// and spans are the engine's, which after the tick hold the tick's end) and L3's counters. <c>inspect</c> reads the engine's row
/// state at each substep's assembly; it copies what it reads and asserts nothing.</summary>
internal sealed class RowCapture
{
    public RowTable Table { get; } = new();
    public RowBodyTable Bodies { get; } = new();
    public RowSources Sources { get; private set; } = new();
    public int CandidatePairs { get; private set; }
    public int ContactsProduced { get; private set; }

    public static RowCapture Of(ReadOnlySpan<byte> committed, PhysicsTickInputs inputs,
        ReadOnlySpan<DrivenSurfaceDeclaration> surfaces = default, int substep = 0, Action<int, WorkshopPhysicsEngine>? inspect = null)
    {
        var capture = new RowCapture();
        var engine = new WorkshopPhysicsEngine(surfaces);
        var captured = false;
        engine.RowAssembled = (s, table, bodies) =>
        {
            if (s == substep) { capture.Copy(engine, table, bodies); captured = true; }
            inspect?.Invoke(s, engine);
        };
        var source = committed.ToArray();
        engine.Advance(source, new byte[source.Length], inputs, PhysicsInteractionSnapshot.Empty);
        if (!captured) throw new InvalidOperationException($"The tick has no substep {substep}.");
        return capture;
    }

    /// <summary>A copy of the substep a Run's own <see cref="WorkshopPhysicsEngine.RowAssembled"/> hook hands over, taken while the Run
    /// proceeds unchanged, so a test can replay a Run's substeps in order through the passes (the solver kernel test interface).</summary>
    public static RowCapture From(WorkshopPhysicsEngine engine, RowTable table, RowBodyTable bodies)
    {
        var capture = new RowCapture();
        capture.Copy(engine, table, bodies);
        return capture;
    }

    /// <summary>A copy of this capture's row and body tables, its sources shared, for a test that replaces one input of the view.</summary>
    public RowCapture CopyTables()
    {
        var copy = new RowCapture { Sources = Sources, CandidatePairs = CandidatePairs, ContactsProduced = ContactsProduced };
        Columns(Table, copy.Table);
        Columns(Bodies, copy.Bodies);
        return copy;
    }

    private void Copy(WorkshopPhysicsEngine engine, RowTable table, RowBodyTable bodies)
    {
        Columns(table, Table);
        Columns(bodies, Bodies);
        var s = engine.CapturedSources;
        Sources = new()
        {
            BodySlots = s.BodySlots, DynamicBodies = s.DynamicBodies, Colliders = s.Colliders, Contacts = s.Contacts.ToList(),
            Surfaces = s.Surfaces, Prismatics = s.Prismatics, Revolutes = s.Revolutes, Transmissions = s.Transmissions, Spans = s.Spans,
            RowSourceRecords = s.RowSourceRecords.ToList(), RowSourceConsumers = s.RowSourceConsumers.ToList(), ContactWorks = s.ContactWorks,
            ShaftInputs = s.ShaftInputs.ToList(),
        };
        (CandidatePairs, ContactsProduced) = (engine.CapturedCandidatePairs, engine.CapturedContactsProduced);
    }

    /// <summary>Copies every column (public instance field) of a table, each array cloned, so the copy keeps the substep's values once
    /// the engine reuses its table.</summary>
    private static void Columns<T>(T from, T to) where T : class
    {
        foreach (var field in typeof(T).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            var value = field.GetValue(from);
            field.SetValue(to, value is Array array ? array.Clone() : value);
        }
    }
}

internal sealed partial class LawScene
{
    /// <summary>Sets a declared revolute's axial damping (k stays as declared).</summary>
    public void RevoluteDamping(RevoluteConstraintId coordinate, float damping)
    {
        var index = _revolutes.FindIndex(joint => joint.Id == coordinate);
        _revolutes[index] = _revolutes[index] with { Damping = damping };
    }

    /// <summary>An electrically fed airflow source on <paramref name="frame"/> at its origin with every cone and work value declared.</summary>
    public AirflowSourceId ShapedElectricalAirflow(GpuBodyId frame, ElectricalSourceDeclaration supply, Vector3 axis, float reach,
        float outletRadius, float terminalRadius, float flowSpeed, float maximumForce, float maximumPower, float pressure = 1f)
    {
        var consumer = new SupplyNodeId(_next++);
        var id = new AirflowSourceId(_next++);
        _airflowSources.Add(new(id, frame, frame, Vector3.Zero, axis, reach, outletRadius, terminalRadius, flowSpeed, maximumForce, maximumPower,
            pressure, [ColliderOf(frame)], new(ContinuousWorkInputKind.Electrical, default, consumer, default, 0, true)));
        _supplyNodes.Add(new(consumer, frame, SupplyNodeKind.Consumer, ContinuousWork: [id]));
        var provider = _supplyNodes.Single(node => node.Source == supply.Id).Id;
        _supplyEdges.Add(new(provider, consumer, CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn));
        return id;
    }
}
