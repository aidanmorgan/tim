using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using Godot;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;

namespace CuriousContraptions.Tests;

/// <summary>What the lamp of a drive says: it stands, it moves, or something stops it.</summary>
internal enum LampColour { Slate, Cyan, Ochre }

/// <summary>A small wired machine on the production Run, read in world metres. Parts are placed by package id with their declared
/// defaults; a part's body 0 is its base, and its moving bodies follow in package order. It holds no expectation of its own.</summary>
internal sealed class Machine : IAsyncDisposable
{
    public const int Hz = 120;
    public static float Bench => WorkshopConstruction.WorkbenchSurface.Value;

    private readonly Dictionary<GpuBodyId, float> _paid = [];
    private WorkshopIntegrationHarness? _run;
    public WorkshopIntegrationHarness Run => _run ?? throw new InvalidOperationException("The machine has not started.");

    public static WorkshopGenericInstance Part(string part, ulong id, Vector3 at, Quaternion? turn = null, params (string Key, float Value)[] set)
    {
        var q = turn ?? Quaternion.Identity;
        var values = InstanceParameterCollection.Defaults(new PartId(part)).ToDictionary(p => p.Key, p => p.Value);
        foreach (var (key, value) in set) values[new ParameterId(key)] = value;
        return WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(part), new(id), at.X, at.Y, at.Z, q.X, q.Y, q.Z, q.W, new(values));
    }

    public static Quaternion Turn(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180f);

    /// <summary>A Ramp that falls towards +X and whose rolling surface ends at <paramref name="end"/>.</summary>
    public static WorkshopGenericInstance Slope(ulong id, Vector3 end, float degrees, float length)
    {
        var turn = Turn(Vector3.UnitZ, -degrees);
        return Part("ramp", id, end + Vector3.Transform(new(-length / 2, -.09f, 0), turn), turn, ("length", length));
    }

    /// <summary>The centre of a ball of a given radius that rests on such a slope, <paramref name="back"/> metres before its end.</summary>
    public static Vector3 OnSlope(Vector3 end, float degrees, float back, float radius) =>
        end + Vector3.Transform(new(-back, radius + .001f, 0), Turn(Vector3.UnitZ, -degrees));

    public static WorkshopConnection Feed(ulong from, ulong to, string output = "Supply", string input = "PowerIn") =>
        new(new(from), new PortId(output), new(to), new PortId(input), WorkshopConnectionDomain.Electrical);

    public static WorkshopConnection Signal(ulong from, ulong to, string output = "ActivationOut", string input = "ActivationIn") =>
        new(new(from), new PortId(output), new(to), new PortId(input), WorkshopConnectionDomain.Activation);

    public static WorkshopConnection Shaft(ulong from, ulong to) =>
        new(new(from), new PortId("Drive"), new(to), new PortId("DriveIn"), WorkshopConnectionDomain.Mechanical);

    /// <summary>An Impact switch and the ball that falls 2 m onto it, which activates it once about half a second into the Run.</summary>
    public static IWorkshopInstance[] Struck(ulong ball, ulong trigger, Vector3 at) => [Part("ball", ball, at + new Vector3(0, 2, 0)), Part("switch", trigger, at)];

    public static WorkshopConstruction Scene(IWorkshopInstance[] parts, params WorkshopConnection[] wires) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(parts), Connections: new(wires));

    public static async Task<Machine> Start(IWorkshopInstance[] parts, params WorkshopConnection[] wires) => await Start(Scene(parts, wires));

    public static async Task<Machine> Start(WorkshopConstruction construction)
    {
        var machine = new Machine();
        try
        {
            machine._run = await WorkshopIntegrationHarness.Running(construction);
            return machine;
        }
        catch
        {
            await machine.DisposeAsync();
            throw;
        }
    }

    /// <summary>The construction after a save and a load through the save codec.</summary>
    public static WorkshopConstruction Reloaded(WorkshopConstruction construction) => WorkshopSaveCodec.Decode(
        RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,
        WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
            new(construction, new(construction.Instances.Max(i => i.Id.Value) + 1)))).Construction;

    /// <summary>A value outside its declared range is refused when the part is placed, when it is loaded from a save and when it arrives as
    /// a command.</summary>
    public static void RefusesValue(string part, string key, float value)
    {
        var values = InstanceParameterCollection.Defaults(new PartId(part)).Select(p => (p.Key.Value, p.Key.Value == key ? value : p.Value)).ToArray();
        Assert.ThrowsAny<ArgumentException>(() => Part(part, 1, new(0, 3, 0), null, (key, value)));
        var bytes = PayloadInstanceTests.GenericSave(part, values);
        SaveFixture.Refused(WorkshopSaveRejection.OutOfRange, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands,
            RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, bytes));
        var record = WorkshopSaveCodec.Open(RuntimeTestServices.Core.Codecs.Commands, bytes).Construction!.Value.Instances(0)!.Value;
        Assert.Equal(WireFaultReason.OutOfRange,
            Assert.Throws<WireFaultException>(() => WorkshopAuthoringFlatBuffers.MapInstance(record)).Reason);
    }

    /// <summary>A connection the ports do not admit is refused before anything is built.</summary>
    public static void RefusesConnection(IWorkshopInstance[] parts, WorkshopConnection wire) =>
        Assert.ThrowsAny<ArgumentException>(() => new WorkshopConnections(wire).Validate(RuntimeTestServices.Core.Supply, new(parts)));

    private GpuBodyId Body(ulong part, int body)
    {
        if (body == 0) return new(part);
        var ids = Run.Construction.Instances.Identities[new(part)];
        return body <= ids.Sliders.Length ? ids.Sliders[body - 1].Body : ids.Hinges[body - 1 - ids.Sliders.Length].Body;
    }

    private PhysicsBodyRead Read(ulong part, int body)
    {
        Assert.True(Run.Committed.Bodies.TryGet(Body(part, body), out var read), $"part {part} body {body} is not in the committed world");
        return read;
    }

    public Vector3 At(ulong part, int body = 0)
    {
        var b = Read(part, body).Body;
        return new((b.Cell.X + b.Local.X) / 16f, (b.Cell.Y + b.Local.Y) / 16f, (b.Cell.Z + b.Local.Z) / 16f);
    }

    public Vector3 Velocity(ulong part, int body = 0)
    {
        var v = Read(part, body).Body.Velocity;
        return new(v.X, v.Y, v.Z);
    }

    public Vector3 Spin(ulong part, int body = 0)
    {
        var w = Read(part, body).AngularVelocity;
        return new(w.X, w.Y, w.Z);
    }

    public Quaternion Facing(ulong part, int body = 0)
    {
        var q = Read(part, body).Rotation;
        return new(q.X, q.Y, q.Z, q.W);
    }

    /// <summary>The committed row of a part's one joint: its coordinate, speed and whether its drive is supplied.</summary>
    public ActuatorDriveRead Joint(ulong part) => Assert.Single(Run.Committed.Presentation.Actuators.ToArray(), row => row.Owner == new GpuBodyId(part));

    /// <summary>What a part's one powered slider is doing.</summary>
    public PrismaticDrivePhase Phase(ulong part) =>
        Assert.Single(Run.Committed.Presentation.Actuators.ToArray(), row => row.Owner == new GpuBodyId(part) && row.Motor.HasValue).Motor!.Value.Phase;

    /// <summary>Whether a part's lamp shows its lit gold and not its dark slate. Red tells them apart: .97 lit, .33 dark.</summary>
    public bool Lit(ulong part, string lamp) => Channel(part, lamp, PresentationProperty.AlbedoRed) > .65f;

    /// <summary>Which of the three colours of a drive's lamp a part's lamp shows. Red tells ochre (.91) from the others (.33 and .4), blue tells cyan
    /// (.79) from slate (.45).</summary>
    public LampColour Lamp(ulong part, string lamp) => Lit(part, lamp) ? LampColour.Ochre : Channel(part, lamp, PresentationProperty.AlbedoBlue) > .62f ? LampColour.Cyan : LampColour.Slate;

    private float Channel(ulong part, string lamp, PresentationProperty colour)
    {
        var bindings = DeclaredPhysics.Of(Run.Construction.Instances.Single(i => i.Id.Value == part).PartId).Presentation.Bindings;
        var channel = Enumerable.Range(0, bindings.Count).Single(i => bindings[i].Node == lamp && bindings[i].Property == colour);
        return Assert.Single(Run.CommittedChannels(), sample => sample.Owner == new GpuBodyId(part) && sample.Binding == channel).Value.ColourChannel.Value;
    }

    /// <summary>The compiled numbers of the one slider of a part with its default settings: its limits, its spring, the frame it stands on (the
    /// moving body has the same turn at its own origin unless another is given), and that its two bodies pass through each other.</summary>
    public static void AssertSlider(string part, float lower, float upper, float stiffness, float damping, Vector3 frame, Quaternion turn, Quaternion? sliderTurn = null)
    {
        var joint = Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Scene([Part(part, 1, new(0, 3, 0))]), new(1, 2)).Prismatics.ToArray());
        Assert.Equal((lower, upper, stiffness, damping), (joint.Lower, joint.Upper, joint.Stiffness, joint.Damping));
        Assert.Equal((frame, turn, Vector3.Zero, sliderTurn ?? turn), (joint.FrameA.Position, joint.FrameA.Rotation, joint.FrameB.Position, joint.FrameB.Rotation));
        Assert.Equal(ConnectedCollision.Disabled, joint.Collision);
    }

    /// <summary>The committed row of a part's one electrical source.</summary>
    public ElectricalSourceRead Source(ulong part)
    {
        var sources = Run.Committed.Electrical;
        return Assert.Single(Enumerable.Range(0, sources.Count).Select(i => sources[i]), source => source.Owner == new GpuBodyId(part));
    }

    /// <summary>The energy (J) a part's source has paid out on the ticks advanced so far.</summary>
    public float Paid(ulong part) => _paid.GetValueOrDefault(new(part));

    public async Task Enable(ulong part, bool on) => await Run.Require(WorkshopCommandKind.ConfigureRunControl, runControl: Run.RunControl(new(part),
        RunControlLane.SourceEnable, RunControlValue.Of(on ? ElectricalEnable.Enabled : ElectricalEnable.Disabled)));

    public async Task Advance(int ticks, Action? each = null)
    {
        for (var tick = 0; tick < ticks; tick++)
        {
            await Run.Advance(1);
            var sources = Run.Committed.Electrical;
            for (var i = 0; i < sources.Count; i++)
                _paid[sources[i].Owner] = _paid.GetValueOrDefault(sources[i].Owner) + sources[i].Debit.Value;
            each?.Invoke();
        }
    }

    /// <summary>Advances up to <paramref name="ticks"/> ticks and stops after the first one <paramref name="until"/> accepts; false when none
    /// was accepted.</summary>
    public async Task<bool> Until(int ticks, Func<bool> until)
    {
        for (var tick = 0; tick < ticks; tick++)
        {
            await Advance(1);
            if (until()) return true;
        }
        return false;
    }

    /// <summary>The part loads with its icon and its scene, and each named marking is printed on its face (a point of the face and its outward
    /// normal, in the part's own space): it lies on the face to half a millimetre outside it, the print bound of the visual guide, and its
    /// front can be seen. A proud, buried or reversed marking each fail.</summary>
    public static void AssertPrinted(NativeSceneFixture godot, string part, params (string Path, Vector3 Face, Vector3 Normal)[] prints)
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var node = registry.Create(new PartId(part));
        try
        {
            godot.Tree.Root.AddChild(node);
            node.EnsureConstructed();
            Assert.NotNull(WorkshopIcons.Element(node.Definition.IconPath));
            foreach (var (path, face, normal) in prints)
            {
                var mark = node.GetNode<MeshInstance3D>(path);
                var toPart = node.GlobalTransform.AffineInverse() * mark.GlobalTransform;
                var corners = mark.Mesh!.GetFaces().Select(v => toPart * v).Select(v => new Vector3(v.X, v.Y, v.Z)).ToArray();
                // Ten micrometres covers transform rounding at metre scale.
                Assert.All(corners, v => Assert.InRange(Vector3.Dot(v - face, normal), -.00001f, .0005f + .00001f));
                var seen = 0f;
                for (var i = 0; i < corners.Length; i += 3) // Godot's front faces wind clockwise
                    seen += MathF.Max(0, Vector3.Dot(Vector3.Cross(corners[i + 2] - corners[i], corners[i + 1] - corners[i]), normal) / 2);
                Assert.True(seen > .001f, $"{path} shows {seen} m² of its face"); // 0.03 m square: smaller cannot be made out
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { node.GetParent()?.RemoveChild(node); node.Free(); }
    }

    public ValueTask DisposeAsync() => _run?.DisposeAsync() ?? ValueTask.CompletedTask;
}
