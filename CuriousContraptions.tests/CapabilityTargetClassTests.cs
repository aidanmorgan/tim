using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using Google.FlatBuffers;
using Xunit;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-CAPABILITY-INSTANCES Q11 (D13): a selector names target classes the parts declare; the compiler interns a scene's
/// classes into masks sized to that scene, with no class ceiling. The Receiver's capture runs on the production engine; the class
/// boundary cases read both membership paths, the compiled declaration's and the admitted world's, which must agree.</summary>
public sealed class CapabilityTargetClassTests
{
    private static readonly GpuBodyId Basket = new(1);
    private static readonly Vector3 BasketAt = new(0f, 1f, 0f);

    /// <summary>The scene with <paramref name="body"/> at rest at <paramref name="position"/>, weightless and drag-free, and no ambient
    /// load (a buoyant part stays where it is placed), so only the sensor decides what is captured.</summary>
    private static LawWorld AtRest(IPhysicsSceneDeclaration compiled, GpuBodyId body, Vector3 position)
    {
        RigidBodyDeclaration Rest(RigidBodyDeclaration row)
        {
            if (row.Id != body) return row;
            var x = WorkshopInput.Position(position.X); var y = WorkshopInput.Position(position.Y); var z = WorkshopInput.Position(position.Z);
            return row with
            {
                Cell = new(x.Cell, y.Cell, z.Cell), Local = new(x.Local, y.Local, z.Local),
                Velocity = default, Gravity = default, LinearDrag = new(0f)
            };
        }
        var scene = new PhysicsSceneDeclaration(compiled.Document, compiled.NextIdentity, compiled.Bodies.ToArray().Select(Rest).ToArray(),
            compiled.Colliders, compiled.Materials, compiled.Sensors, compiled.Guides, targetClassCount: compiled.TargetClassCount);
        return new(scene, PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1))),
            SimulationCadence.Hz120);
    }

    /// <summary>Q11 Receiver. Each part rests at the Receiver's volume centre for 0.75 s, twice its default 0.35 s dwell. Expected:
    /// every catalogue ball (Ball, Bowling ball, Tennis ball, Baseball, Balloon) carries <c>capture-payload</c> and is captured; the
    /// Weight declares no class and is not, although it rests in the same volume. A Ball parked outside the volume keeps the class in
    /// every scene, so the Weight is refused for lacking the class, not for an empty class table. Failure: the class selector admits
    /// every dynamic body (the Weight latches), or a ball's declared class does not reach its world body (that ball is never captured).</summary>
    [Theory]
    [InlineData("ball", true)]
    [InlineData("bowling", true)]
    [InlineData("tennis", true)]
    [InlineData("baseball", true)]
    [InlineData("balloon", true)]
    [InlineData("weight", false)]
    public void TheReceiverCapturesTheCapturePayloadClassAndNotAClasslessWeight(string part, bool captured)
    {
        var payload = new GpuBodyId(2);
        var centre = BasketAt + new Vector3(0f, .025f, 0f);
        var instances = new WorkshopInstances(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), Basket, BasketAt.X, BasketAt.Y, BasketAt.Z, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(part), payload, centre.X, centre.Y + 2f, centre.Z, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(3), 4f, 3f, 0f, 0, 0, 0, 1));
        var compiled = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            new(new(1), WorkshopCadenceSettings.Default(), instances), new(1, 2));
        Assert.Equal(1, compiled.TargetClassCount); // setup precondition: the scene interns capture-payload whatever the part
        var sensor = instances.Identities[Basket].ResidenceSensors[new(1)];

        var end = AtRest(compiled, payload, centre).Step(90);

        Assert.Equal(captured ? CaptureLatchPhase.Latched : CaptureLatchPhase.Clear, end.Interactions.Capture(new(sensor, payload)).Latch.Phase);
    }

    private static BundleEntry Payload(string id, int order, params string[] classes)
    {
        var source = TestBundle.Entry(new PartId("ball"));
        return source with
        {
            Metadata = source.Metadata with { Id = id, PaletteOrder = order },
            Mechanical = source.Mechanical! with { TargetClasses = [.. classes.Select(name => new TargetClassId(name))] }
        };
    }

    private static BundleEntry Selecting(string id, int order, params string[] classes)
    {
        var source = TestBundle.Entry(new PartId("basket"));
        var sensor = source.Mechanical!.ResidenceSensors.Single() with
        {
            Target = TargetSelector.OfClasses([.. classes.Select(name => new TargetClassId(name))])
        };
        return source with
        {
            Metadata = source.Metadata with { Id = id, PaletteOrder = order },
            Mechanical = source.Mechanical with { ResidenceSensors = [sensor], PlanarGuides = [] }
        };
    }

    /// <summary>The compiled scene of the listed parts (each placed 3 m apart along x at its own body id) and the admitted world, with
    /// the fixture entries installed.</summary>
    private sealed class ClassScene : IDisposable
    {
        private readonly IDisposable _physics, _ports;
        private readonly Dictionary<ulong, Vector3> _placed = [];

        public ClassScene(BundleEntry[] entries, params (string Part, ulong Body)[] parts)
        {
            Assert.Empty(BundleValidator.Validate([.. entries.Select(entry => new NamedEntry(entry.Metadata.Id, entry))]));
            _physics = DeclaredPhysics.Scoped(entries);
            _ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([.. entries.Select(entry => (new PartId(entry.Metadata.Id), entry.Ports))]));
            for (var i = 0; i < parts.Length; i++) _placed[parts[i].Body] = new(3f * i, 1f, 0f);
            Instances = new([.. parts.Select((row, i) =>
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(row.Part), new(row.Body), 3f * i, 1f, 0f, 0, 0, 0, 1))]);
            Scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
                new(new(1), WorkshopCadenceSettings.Default(), Instances), new(1, 2));
            World = PhysicsGpuAbi.Admission(Scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        }

        public WorkshopInstances Instances { get; }
        public IPhysicsSceneDeclaration Scene { get; }
        public byte[] World { get; }

        /// <summary>The target set of the sensor <paramref name="owner"/>'s package declares.</summary>
        public BodyTargetSet Targets(ulong owner) => Scene.Sensors.ToArray().Single(row => row.Frame == new GpuBodyId(owner)).Targets;

        /// <summary>Whether <paramref name="owner"/>'s sensor admits <paramref name="body"/>: the compiled declaration's membership, after
        /// checking the admitted world's dispatch (the engine's one rule) agrees with it.</summary>
        public bool Admits(ulong owner, ulong body)
        {
            var targets = Targets(owner);
            var id = new GpuBodyId(body);
            var layout = PhysicsGpuAbi.Layout(World);
            var argument = (uint)Scene.TargetClassSets.IndexOf(targets.Classes);
            var byWorld = PhysicsGpuAbi.MatchesTarget(World, in layout, (uint)targets.Kind, argument, (uint)Scene.Layout.GetBodySlot(id));
            var byDeclaration = targets.Contains(id, Instances.Identities.BodyClasses(id));
            Assert.Equal(byDeclaration, byWorld);
            return byWorld;
        }

        /// <summary>The capture latch of <paramref name="owner"/>'s Receiver for <paramref name="body"/> after the body rests at the
        /// Receiver's volume centre, weightless, for 0.75 s (twice the default dwell), on the production engine.</summary>
        public CaptureLatchPhase LatchAfterResting(ulong owner, ulong body)
        {
            var sensor = Instances.Identities[new GpuBodyId(owner)].ResidenceSensors[new(1)];
            var end = AtRest(Scene, new(body), _placed[owner] + new Vector3(0f, .025f, 0f)).Step(90);
            return end.Interactions.Capture(new(sensor, new(body))).Latch.Phase;
        }

        public void Dispose()
        {
            _ports.Dispose();
            _physics.Dispose();
        }
    }

    /// <summary>Q11 two classes. A selector over class-a and class-b, with a part of each and a class-c part. Expected: it admits both
    /// named classes and not the third. Failure: a multi-class selector keeps only its first (or last) class.</summary>
    [Fact]
    public void ASelectorOverTwoClassesAdmitsBothAndNoOther()
    {
        BundleEntry[] entries =
        [
            Payload("class_a_ball", 960, "class-a"), Payload("class_b_ball", 961, "class-b"), Payload("class_c_ball", 962, "class-c"),
            Selecting("class_ab_basket", 963, "class-a", "class-b")
        ];
        using var scene = new ClassScene(entries, ("class_a_ball", 2), ("class_b_ball", 3), ("class_c_ball", 4), ("class_ab_basket", 1));

        Assert.Equal([true, true, false], new ulong[] { 2, 3, 4 }.Select(body => scene.Admits(1, body)));
    }

    /// <summary>Q11 boundary. Forty classes, class-00 to class-39 (zero-padded, so ordinal order puts class-37 at bit 37, past the
    /// first 32-bit word): one part declares the 39 others and a second only class-37; one Receiver selects class-37 and another
    /// class-36. Expected: the scene compiles with all 40 classes in two-word masks; the class-37 part is admitted only by the selector
    /// naming it, and the 39-class part only by the other; on the production engine, each part resting in each Receiver's volume is
    /// captured exactly where it is admitted (the class-36 Receiver's capture of the 39-class part is the control that it captures at
    /// all). Failure: a one-word ceiling (class-37 truncated,
    /// refused or aliased onto bit 5), or a set or body mask read from the wrong word (a one-word stride in the engine's region read).</summary>
    [Fact]
    public void AFortyClassSceneAdmitsTheClassPastTheFirstWordOnlyThroughASelectorNamingIt()
    {
        using var scene = FortyClassScene();

        Assert.Equal(40, scene.Scene.TargetClassCount);
        Assert.Equal(2, scene.Targets(1).Classes.Words.Length); // 40 classes need a second 32-bit word: bits 32–39
        Assert.Equal((true, false), (scene.Admits(1, 3), scene.Admits(4, 3)));
        Assert.Equal((false, true), (scene.Admits(1, 2), scene.Admits(4, 2)));
        Assert.Equal((CaptureLatchPhase.Latched, CaptureLatchPhase.Clear, CaptureLatchPhase.Clear, CaptureLatchPhase.Latched),
            (scene.LatchAfterResting(1, 3), scene.LatchAfterResting(4, 3), scene.LatchAfterResting(1, 2), scene.LatchAfterResting(4, 2)));
    }

    /// <summary>The forty-class scene: the 39-class Ball (body 2), the class-37 Ball (3), the class-37 Receiver (1) and the class-36
    /// Receiver (4).</summary>
    private static ClassScene FortyClassScene()
    {
        var names = Enumerable.Range(0, 40).Select(i => $"class-{i:00}").ToArray();
        BundleEntry[] entries =
        [
            Payload("many_class_ball", 970, [.. names.Where(name => name != "class-37")]), Payload("class_37_ball", 971, "class-37"),
            Selecting("class_37_basket", 972, "class-37"), Selecting("class_36_basket", 973, "class-36")
        ];
        return new ClassScene(entries, ("many_class_ball", 2), ("class_37_ball", 3), ("class_37_basket", 1), ("class_36_basket", 4));
    }

    /// <summary>Q11 forty classes across the wire. The forty-class scene is installed and its compiled scene round-trips the worker
    /// installation encoding. Expected: the decoded scene keeps all 40 classes; the class-37 Ball's mask is empty in the first word
    /// and set in the second (its one class is above bit 31), while the 39-class Ball's first word is set (control); and the decoded
    /// selectors admit exactly as compiled: the class-37 Ball only through the class-37 Receiver, the 39-class Ball only through the
    /// class-36 one. Failure: the wire carries one word per mask (class-37 lost or aliased onto bit 5) or drops the class count.</summary>
    [Fact]
    public void AFortyClassCompiledSceneKeepsItsSecondWordAcrossTheWire()
    {
        using var scene = FortyClassScene();
        var compiled = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            new(new(1), WorkshopCadenceSettings.Default(), scene.Instances), new(1, 2), new(1));
        var builder = new FlatBufferBuilder(1024);
        builder.Finish(WorkshopWireFlatBuffers.EncodeCompiledScene(builder, compiled).Value);
        var decoded = WorkshopWireFlatBuffers.DecodeCompiledScene(
            CuriousContraptions.Wire.CompiledSceneRecord.GetRootAsCompiledSceneRecord(new ByteBuffer(builder.SizedByteArray()))).Physics;

        Assert.Equal(40, decoded.TargetClassCount);
        var bodies = decoded.Bodies.ToArray().ToDictionary(row => row.Id.Value);
        Assert.Equal((0u, true), (bodies[3].Classes.Words[0], bodies[3].Classes.Words[1] != 0u));
        Assert.NotEqual(0u, bodies[2].Classes.Words[0]);
        bool Admits(ulong owner, ulong body) => decoded.Sensors.ToArray().Single(row => row.Frame == new GpuBodyId(owner)).Targets
            .Contains(new(body), bodies[body].Classes);
        Assert.Equal((true, false), (Admits(1, 3), Admits(4, 3)));
        Assert.Equal((false, true), (Admits(1, 2), Admits(4, 2)));
    }
}
