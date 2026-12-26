using System.Runtime.ExceptionServices;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>
/// Story 9R.0c: the Free palette offers only parts with a constructible instance path, undelivered parts never reach it, and a
/// bench placement captures the part before it records undo, so an uncapturable part is one typed rejection and never a throw.
/// </summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed partial class PalettePlacementTests(NativeSceneFixture godot)
{

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GenericTimerEditorUsesSecondsAndCommitsOnlyValidStoppedValues(bool rearming)
    {
        var parameter = new ParameterId(rearming ? "hold_seconds" : "delay_seconds");
        var (scene, client) = BenchScene(rearming ? new PartId("hold_timer") : new PartId("delay"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var choices = Choices(scene);
            static IEnumerable<T> Nodes<T>(Node parent) where T : Node =>
                parent.GetChildren().SelectMany(child => new[] { child }.Concat(Nodes<Node>(child))).OfType<T>();
            void Press(string label) => Assert.Single(Nodes<Button>(choices), button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            Press("Configure");
            var input = Assert.Single(Nodes<LineEdit>(choices));
            Assert.Equal(parameter.Value, input.Name.ToString());
            Assert.Contains(Nodes<Label>(choices), label => label.Text == parameter.Value + " (0.1–12 s)");
            var before = scene.World.Construction;
            var commands = client.EditCount;
            var undos = scene.World.Construction;
            foreach (var invalid in new[] { "0", "13", "NaN", "Infinity" })
            {
                input.Text = invalid;
                Press("Apply parameters");
                Assert.Equal(before, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
            }
            Press("Cancel");
            Assert.Equal(before, scene.World.Construction);
            Press("Configure");
            input = Assert.Single(Nodes<LineEdit>(choices));
            input.Text = "0.1234567";
            Press("Apply parameters");
            var current = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Assert.True(F32Bits.Equal(.1234567f, current.Parameters[parameter]));
            AssertParameterUndo(scene, ref undos);
            var accepted = scene.World.Construction;
            commands = client.EditCount;
            var proposed = new InstanceParameterCollection([new(parameter, 12f)]);
            foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
            {
                Phase(scene, phase);
                Assert.Empty(Apply(scene, current.Id, proposed));
                Assert.Equal(accepted, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
            }
            Phase(scene, WorkshopSimulationPhase.Building);
            var locked = accepted with { Instances = new(current with { Locked = true }) };
            locked = Install(scene, locked);
            commands = client.EditCount;
            Assert.Empty(Apply(scene, current.Id, proposed));
            Assert.Equal(locked, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }
    // Story 11.1a (CAT-042): the generic editor labels the Motor's speed in rad/s and its torque in N·m, with their declared ranges.
    [Fact]
    public void TheMotorEditorLabelsSpeedInRadiansPerSecondAndTorqueInNewtonMetres()
    {
        var (scene, _) = BenchScene(new PartId("motor"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var choices = Choices(scene);
            static IEnumerable<T> Nodes<T>(Node parent) where T : Node =>
                parent.GetChildren().SelectMany(child => new[] { child }.Concat(Nodes<Node>(child))).OfType<T>();
            Assert.Single(Nodes<Button>(choices), button => button.Text == "Configure").EmitSignal(Button.SignalName.Pressed);

            var labels = Nodes<Label>(choices).Select(label => label.Text).ToArray();
            Assert.Contains("speed (0–20 rad/s)", labels);
            Assert.Contains("torque (0.1–100 N·m)", labels);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // C-Clock (9A.42, D3/D6): a clock placed from the palette takes the declared 1.0 s and is configured through the generic editor,
    // which shows the instance's own value (the record panel showed a part-side copy that nothing set) and applies the Clamp policy:
    // 13 applies as 12 and 0.05 as 0.1, each one Undo and one command; NaN, Infinity and text are refused with no change, no command
    // and no undo; Cancel changes nothing; an unchanged Apply adds no Undo. Undo restores 1.0. Running, Paused and a locked clock are
    // refused. A moved clock keeps its interval (CaptureInstance reads the committed instance); a new one starts from 1.0 s.
    [Fact]
    public void TheClockIntervalEditorShowsTheInstanceValueClampsIntoRangeAndAppliesAsOneUndo()
    {
        var parameter = new ParameterId("interval_seconds");
        var (scene, client) = BenchScene(new PartId("clock"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var placed = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Assert.Equal(BitConverter.SingleToUInt32Bits(1f), BitConverter.SingleToUInt32Bits(placed.Parameters[parameter]));
            var choices = Choices(scene);
            static IEnumerable<T> Nodes<T>(Node parent) where T : Node =>
                parent.GetChildren().SelectMany(child => new[] { child }.Concat(Nodes<Node>(child))).OfType<T>();
            void Press(string label) => Assert.Single(Nodes<Button>(choices), button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            LineEdit Configure()
            {
                Press("Configure");
                var field = Assert.Single(Nodes<LineEdit>(choices));
                Assert.Equal(parameter.Value, field.Name.ToString());
                Assert.Contains(Nodes<Label>(choices), label => label.Text == "interval_seconds (0.1–12 s)");
                return field;
            }
            var input = Configure();
            Assert.Equal("1", input.Text);
            var before = scene.World.Construction;
            var commands = client.EditCount;
            var undos = scene.World.Construction;
            foreach (var invalid in new[] { "NaN", "Infinity", "-Infinity", "two", "" })
            {
                input.Text = invalid;
                Press("Apply parameters");
                Assert.Equal(before, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
            }
            Press("Cancel");
            Assert.Equal(before, scene.World.Construction);
            foreach (var (text, value) in new[] { ("13", 12f), ("0.05", .1f), ("2.5", 2.5f) })
            {
                input = Configure();
                input.Text = text;
                Press("Apply parameters");
                var current = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
                Assert.Equal(BitConverter.SingleToUInt32Bits(value), BitConverter.SingleToUInt32Bits(current.Parameters[parameter]));
                Assert.Equal(++commands, client.EditCount);
                AssertParameterUndo(scene, ref undos);
                commands = client.EditCount;
            }
            // The editor shows the instance's value, and an unchanged Apply adds no Undo and sends no command.
            input = Configure();
            Assert.Equal("2.5", input.Text);
            Press("Apply parameters");
            Assert.Equal(commands, client.EditCount);

            // A move re-captures the committed instance and keeps its interval; a newly placed clock starts from the declared 1.0 s.
            var applied = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            var moved = Assert.IsType<WorkshopGenericInstance>(scene.World.CaptureInstance(new PartId("clock"), applied.Id, new Vector3(1, 3, 0), Quaternion.Identity));
            Assert.Equal(applied.Parameters, moved.Parameters);
            var fresh = Assert.IsType<WorkshopGenericInstance>(scene.World.CaptureInstance(new PartId("clock"), new GpuBodyId(99), new Vector3(1, 3, 0), Quaternion.Identity));
            Assert.Equal(BitConverter.SingleToUInt32Bits(1f), BitConverter.SingleToUInt32Bits(fresh.Parameters[parameter]));

            foreach (var _ in new[] { 1, 2, 3 }) Assert.Empty(Undo(scene));
            var restored = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Assert.Equal(BitConverter.SingleToUInt32Bits(1f), BitConverter.SingleToUInt32Bits(restored.Parameters[parameter]));

            var accepted = scene.World.Construction;
            commands = client.EditCount;
            var proposed = new InstanceParameterCollection([new(parameter, 4f)]);
            foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
            {
                Phase(scene, phase);
                Assert.Empty(Apply(scene, restored.Id, proposed));
                Assert.Equal(accepted, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
            }
            Phase(scene, WorkshopSimulationPhase.Building);
            var locked = accepted with { Instances = new(restored with { Locked = true }) };
            locked = Install(scene, locked);
            commands = client.EditCount;
            Assert.Empty(Apply(scene, restored.Id, proposed));
            Assert.Equal(locked, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }
    // C-Plate (9A.40, D4): a plate placed from the palette takes the declared 0.5 kg. The generic editor names minimum_mass in kg with
    // its declared range and applies the Reject policy: 0.09, 16.01, NaN, Infinity and text are refused with no change, no command and
    // no undo (never clamped); 0.1 and 16 are accepted bit for bit; each application is one Undo, and Undo restores 0.5. Running,
    // Paused and a locked plate are refused.
    [Fact]
    public void ThePlateMinimumMassEditorRefusesOutOfRangeWithoutClampAndAppliesAsOneUndo()
    {
        var parameter = new ParameterId("minimum_mass");
        var (scene, client) = BenchScene(new PartId("pressure_plate"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var placed = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Assert.Equal(BitConverter.SingleToUInt32Bits(.5f), BitConverter.SingleToUInt32Bits(placed.Parameters[parameter]));
            var choices = Choices(scene);
            static IEnumerable<T> Nodes<T>(Node parent) where T : Node =>
                parent.GetChildren().SelectMany(child => new[] { child }.Concat(Nodes<Node>(child))).OfType<T>();
            void Press(string label) => Assert.Single(Nodes<Button>(choices), button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            LineEdit Configure()
            {
                Press("Configure");
                var field = Assert.Single(Nodes<LineEdit>(choices));
                Assert.Equal(parameter.Value, field.Name.ToString());
                Assert.Contains(Nodes<Label>(choices), label => label.Text == "minimum_mass (0.1–16 kg)");
                return field;
            }
            var input = Configure();
            Assert.Equal("0.5", input.Text);
            var before = scene.World.Construction;
            var commands = client.EditCount;
            var undos = scene.World.Construction;
            foreach (var invalid in new[] { "0.09", "16.01", "NaN", "Infinity", "two" })
            {
                input.Text = invalid;
                Press("Apply parameters");
                Assert.Equal(before, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
            }
            Press("Cancel");
            Assert.Equal(before, scene.World.Construction);
            foreach (var (text, value) in new[] { ("16", 16f), ("0.1", .1f) })
            {
                input = Configure();
                input.Text = text;
                Press("Apply parameters");
                var current = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
                Assert.Equal(BitConverter.SingleToUInt32Bits(value), BitConverter.SingleToUInt32Bits(current.Parameters[parameter]));
                AssertParameterUndo(scene, ref undos);
            }
            Assert.Empty(Undo(scene));
            Assert.Empty(Undo(scene));
            var restored = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Assert.Equal(BitConverter.SingleToUInt32Bits(.5f), BitConverter.SingleToUInt32Bits(restored.Parameters[parameter]));

            var accepted = scene.World.Construction;
            commands = client.EditCount;
            var proposed = new InstanceParameterCollection([new(parameter, 2f)]);
            foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
            {
                Phase(scene, phase);
                Assert.Empty(Apply(scene, restored.Id, proposed));
                Assert.Equal(accepted, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
            }
            Phase(scene, WorkshopSimulationPhase.Building);
            var locked = accepted with { Instances = new(restored with { Locked = true }) };
            locked = Install(scene, locked);
            commands = client.EditCount;
            Assert.Empty(Apply(scene, restored.Id, proposed));
            Assert.Equal(locked, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // C-Memory (9A.41, D3): a counter placed from the palette takes the declared target 3 and is configured through the generic editor
    // (retro-verification #13: there was no editor). The editor names target_count with its declared whole range and applies the Reject
    // policy: 0, 10, 2.5, -1, NaN, Infinity and text are refused with no change, no command and no undo (never clamped or rounded); 1
    // and 9 are accepted, each one Undo and one command. Cancel changes nothing; an unchanged Apply adds no Undo; two Undos restore 3.
    // A move keeps the target and a newly placed counter starts from 3. Running, Paused and a locked counter are refused.
    [Fact]
    public void TheCounterTargetEditorAdmitsOneToNineRefusesTheRestAndAppliesAsOneUndo()
    {
        var parameter = new ParameterId("target_count");
        var (scene, client) = BenchScene(new PartId("counter"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var placed = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Assert.Equal(3f, placed.Parameters[parameter]);
            var choices = Choices(scene);
            static IEnumerable<T> Nodes<T>(Node parent) where T : Node =>
                parent.GetChildren().SelectMany(child => new[] { child }.Concat(Nodes<Node>(child))).OfType<T>();
            void Press(string label) => Assert.Single(Nodes<Button>(choices), button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            LineEdit Configure()
            {
                Press("Configure");
                var field = Assert.Single(Nodes<LineEdit>(choices));
                Assert.Equal(parameter.Value, field.Name.ToString());
                Assert.Contains(Nodes<Label>(choices), label => label.Text == "target_count (1–9 )");
                return field;
            }
            var input = Configure();
            Assert.Equal("3", input.Text);
            var before = scene.World.Construction;
            var commands = client.EditCount;
            var undos = scene.World.Construction;
            foreach (var invalid in new[] { "0", "10", "2.5", "-1", "NaN", "Infinity", "three" })
            {
                input.Text = invalid;
                Press("Apply parameters");
                Assert.Equal(before, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
            }
            Press("Cancel");
            Assert.Equal(before, scene.World.Construction);
            foreach (var (text, value) in new[] { ("9", 9f), ("1", 1f) })
            {
                input = Configure();
                input.Text = text;
                Press("Apply parameters");
                var current = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
                Assert.Equal(value, current.Parameters[parameter]);
                Assert.Equal(++commands, client.EditCount);
                AssertParameterUndo(scene, ref undos);
                commands = client.EditCount;
            }
            // The editor shows the instance's value, and an unchanged Apply adds no Undo and sends no command.
            input = Configure();
            Assert.Equal("1", input.Text);
            Press("Apply parameters");
            Assert.Equal(commands, client.EditCount);

            // A move re-captures the committed instance and keeps its target; a newly placed counter starts from the declared 3.
            var applied = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            var moved = Assert.IsType<WorkshopGenericInstance>(scene.World.CaptureInstance(new PartId("counter"), applied.Id, new Vector3(1, 3, 0), Quaternion.Identity));
            Assert.Equal(applied.Parameters, moved.Parameters);
            var fresh = Assert.IsType<WorkshopGenericInstance>(scene.World.CaptureInstance(new PartId("counter"), new GpuBodyId(99), new Vector3(1, 3, 0), Quaternion.Identity));
            Assert.Equal(3f, fresh.Parameters[parameter]);

            Assert.Empty(Undo(scene));
            Assert.Empty(Undo(scene));
            var restored = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Assert.Equal(3f, restored.Parameters[parameter]);

            var accepted = scene.World.Construction;
            commands = client.EditCount;
            var proposed = new InstanceParameterCollection([new(parameter, 5f)]);
            foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
            {
                Phase(scene, phase);
                Assert.Empty(Apply(scene, restored.Id, proposed));
                Assert.Equal(accepted, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
            }
            Phase(scene, WorkshopSimulationPhase.Building);
            var locked = accepted with { Instances = new(restored with { Locked = true }) };
            locked = Install(scene, locked);
            commands = client.EditCount;
            Assert.Empty(Apply(scene, restored.Id, proposed));
            Assert.Equal(locked, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // F.6 F-1, coordinator decision B1: the preview and the click share one composed pose. A Basketball dropped into a plate whose face
    // lies at the top of the bench would stand above the 9 m volume: the preview hides, and the click is refused with its own
    // message, no command, no undo and an unchanged construction. Control: the same ball on a plate at 8 m stands at
    // 8.42 m; the preview shows exactly the pose the click then places.
    [Theory]
    [InlineData(8.9f, false)]
    [InlineData(8f, true)]
    public void ThePreviewAndTheClickShareTheComposedPoseAndItsRefusal(float height, bool admitted)
    {
        var viewport = new SubViewport { Size = new(1440, 900), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var store = new MemoryStore();
        var (scene, client) = BenchScene(new PartId("ball"), PlacementAnswer.Applied, store, viewport);
        try
        {
            var plate = PlacedParts.Plate(new(1), 0, height, 0, .5f);
            store.Bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(new(new(2), WorkshopCadenceSettings.Default(), new(plate)), new(2)));
            Action(scene, "Load");
            Choose(scene, new PartId("ball"));
            var before = scene.World.Construction;
            var preview = Assert.Single(Descendants<MachinePart>(scene).Except(scene.World.Parts));
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            camera.Position += Vector3.Up * (height - 3);
            camera.LookAt(new Vector3(0, height, 0));
            var screen = camera.UnprojectPosition(new Vector3(0, height + .08f, 0)); // the plate's face
            using var pointer = new InputEventMouseMotion { Position = screen, GlobalPosition = screen };
            scene.GetViewport().PushInput(pointer, true);
            scene._Process(0);
            var shown = (preview.Visible, preview.Position);
            var commands = client.EditCount;
            Assert.Empty(Click(scene, screen));
            if (!admitted)
            {
                Assert.False(shown.Visible);
                Assert.Equal("Placement rejected: the part would reach outside the bench there.", Status(scene));
                Assert.Equal(before, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
                Assert.Empty(Undo(scene));
                Assert.Equal(commands, client.EditCount);
            }
            else
            {
                Assert.True(shown.Visible, $"screen={screen}; mouse={scene.GetViewport().GetMousePosition()}; hovered={scene.GetViewport().GuiGetHoveredControl()?.Name}; preview={shown.Position}; status={Status(scene)}");
                Assert.InRange(shown.Position.Y, height + .42f - .001f, height + .42f + .001f);
                var ball = Assert.Single(scene.World.Construction.Instances, instance => instance.PartId == new PartId("ball"));
                var placed = new Vector3((ball.Cell.X + ball.Local.X) / 16f, (ball.Cell.Y + ball.Local.Y) / 16f, (ball.Cell.Z + ball.Local.Z) / 16f);
                Assert.InRange(placed.DistanceTo(shown.Position), 0, .001f);
                Assert.Empty(Undo(scene));
                Assert.Equal(before.Instances, scene.World.Construction.Instances);
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    [Fact]
    public async Task ImpactContactConnectionChoicesPreserveDomainCancelAndOneUndo()
    {
        var (scene,client)=BenchScene(new PartId("switch"),PlacementAnswer.Applied);
        try
        {
            var construction=new WorkshopConstruction(new(2),WorkshopCadenceSettings.Default(),new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"),new(1),0,1,0,0,0,0,1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"),new(2),5,3,0,0,0,0,1),
                PlacedParts.Lamp(new(3),-3,2,0,0,0,0,1)));
            await scene.World.ReplaceConstruction(construction);
            var source=scene.World.Parts.Single(part=>part.AuthoredId.Value==1);
            var gate=scene.World.Parts.Single(part=>part.AuthoredId.Value==2);
            var lamp=scene.World.Parts.Single(part=>part.AuthoredId.Value==3);
            var choices=Choices(scene);
            IEnumerable<Button> Buttons()=>choices.GetChildren().OfType<Button>();
            void Press(string label)=>Assert.Single(Buttons(),button=>button.Text==label).EmitSignal(Button.SignalName.Pressed);
            void SelectSource()=>Assert.Empty(Select(scene,source));
            SelectSource();Assert.Contains(Buttons(),button=>button.Text=="Connect ActivationOut");Assert.Contains(Buttons(),button=>button.Text=="Connect Supply");var commands=client.EditCount;
            Press("Connect Supply");Assert.Empty(Target(scene,gate));
            Assert.Single(Buttons());Assert.Empty(Cancel(scene));
            Assert.Equal(commands,client.EditCount);Assert.Empty(scene.World.Construction.Connections);
            SelectSource();Press("Connect ActivationOut");Assert.Empty(Target(scene,gate));Assert.Empty(Buttons());
            Assert.Empty(Target(scene,lamp));Press("ActivationOut to ActivationIn");
            Assert.Equal(WorkshopConnectionDomain.Activation,Assert.Single(scene.World.Construction.Connections).Domain);
            Assert.Empty(Undo(scene));Assert.Empty(scene.World.Construction.Connections);
            SelectSource();Press("Connect Supply");Assert.Empty(Target(scene,gate));Press("Supply to PowerIn");
            var link=Assert.Single(scene.World.Construction.Connections);Assert.Equal(WorkshopConnectionDomain.Electrical,link.Domain);Assert.Equal(gate.AuthoredId,link.Target);
            Assert.Empty(Undo(scene));Assert.Empty(scene.World.Construction.Connections);
            Assert.Empty(godot.Errors.Drain());
        }
        finally {Release(scene);}
    }

    [Fact]
    public void PusherEditorRefusesInvalidValuesAtomicallyAndAcceptsEveryEndpoint()
    {
        var (scene, client) = BenchScene(new PartId("linear_pusher"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var choices = Choices(scene);
            void Press(string label) => Assert.Single(Descendants<Button>(choices), b => b.Text == label).EmitSignal(Button.SignalName.Pressed);
            void Edit(string key, string text)
            {
                Press("Configure");
                Assert.Equal(4, Descendants<LineEdit>(choices).Count());
                Assert.Single(Descendants<LineEdit>(choices), field => field.Name == key).Text = text;
                Press("Apply parameters");
            }
            foreach (var (key, text) in new[] { ("stroke", "0"), ("stroke", "4"), ("speed", "NaN"), ("speed", "5"),
                ("acceleration", "0"), ("acceleration", "31"), ("force", "0"), ("force", "Infinity") })
            {
                var before = scene.World.Construction; var commands = client.EditCount;
                Edit(key, text);
                Assert.Equal(before, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
                Press("Cancel");
            }
            var undo = scene.World.Construction;
            foreach (var (key, text, value) in new[] { ("stroke", "0.25", .25f), ("stroke", "3", 3f), ("speed", "0.25", .25f),
                ("speed", "4", 4f), ("acceleration", "1", 1f), ("acceleration", "30", 30f), ("force", "1", 1f), ("force", "100", 100f) })
            {
                Edit(key, text);
                Assert.Equal(value, Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances)).Parameters[new(key)]);
                AssertParameterUndo(scene, ref undo);
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DirectionalSocketChoicesDeclareDistinctArtworkAndConnectTheirExactPorts(bool unfamiliar)
    {
        var (scene, client) = BenchScene(new PartId("linear_pusher"), PlacementAnswer.Applied);
        var source = TestBundle.Entry(new("linear_pusher"));
        var names = new Dictionary<PortId, PortId>
        {
            [new("ExtendIn")] = new("alpha"), [new("RetractIn")] = new("beta"),
            [new("ExtendedOut")] = new("omega"), [new("RetractedOut")] = new("sigma"), [new PortId("PowerIn")] = new("feed")
        };
        var kind = unfamiliar ? new PartId("unfamiliar_socket_choices") : new PartId("linear_pusher");
        var entry = unfamiliar ? source with
        {
            Metadata = source.Metadata with { Id = kind.Value, PaletteOrder = 1001 },
            Ports = source.Ports.Select(port => port with { Id = names[port.Id] }).Reverse().ToArray(),
            Electrical = source.Electrical! with { SupplyGraph = source.Electrical.SupplyGraph! with
                { Ports = source.Electrical.SupplyGraph.Ports.Select(binding => binding with { Port = names[binding.Port] }).ToArray() } }
        } : source;
        using var declared = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend(unfamiliar ? [(kind, entry.Ports)] : []));
        try
        {
            if (unfamiliar) scene.World.Registry.Load(BundleSchema.WriteEntries([.. TestBundle.Entries, entry]));
            var machine = LinearPusherTests.Machine(true, false, false) with { Connections = WorkshopConnections.Empty };
            var original = Assert.IsType<WorkshopGenericInstance>(machine.Instances[0]);
            machine = machine with { Instances = new(machine.Instances.Select(part => part.Id == original.Id ? original with { PartId = kind } : part).ToArray()) };
            await scene.World.ReplaceConstruction(machine);
            var pusher = scene.World.Parts.Single(part => part.AuthoredId.Value == 1);
            var battery = scene.World.Parts.Single(part => part.AuthoredId.Value == 2);
            var gate = scene.World.Parts.Single(part => part.AuthoredId.Value == 5);
            IEnumerable<Button> Buttons() => Choices(scene).GetChildren().OfType<Button>();
            Button Choice(string label) => Assert.Single(Buttons(), button => button.TooltipText == label);
            void ChooseInput()
            {
                Assert.Empty(Select(scene, battery));
                Choice("Supply").EmitSignal(Button.SignalName.Pressed);
                Assert.Empty(Target(scene, pusher));
            }
            ChooseInput();
            Assert.Equal(3, Buttons().Count());
            Assert.All(Buttons(), button => { Assert.NotNull(button.Icon); Assert.Equal(button.TooltipText, button.AccessibilityName); });
            Assert.NotSame(Choice("Extend").Icon, Choice("Retract").Icon);
            var edits = client.EditCount;
            Assert.Empty(Cancel(scene));
            Assert.Equal(edits, client.EditCount);
            foreach (var (label, id) in new[] { ("Extend", "ExtendIn"), ("Retract", "RetractIn"), ("PowerIn", "PowerIn") })
            {
                ChooseInput(); Choice(label).EmitSignal(Button.SignalName.Pressed);
                Assert.Equal(unfamiliar ? names[new(id)] : new PortId(id), Assert.Single(scene.World.Construction.Connections).Input);
                Assert.Empty(Undo(scene));
                Assert.Empty(scene.World.Construction.Connections);
            }
            foreach (var (label, id) in new[] { ("Extended", "ExtendedOut"), ("Retracted", "RetractedOut") })
            {
                Assert.Empty(Select(scene, pusher));
                Assert.NotNull(Choice(label).Icon);
                Assert.Equal(label, Choice(label).AccessibilityName);
                Assert.NotSame(Choice("Extended").Icon, Choice("Retracted").Icon);
                Choice(label).EmitSignal(Button.SignalName.Pressed);
                Assert.Empty(Target(scene, gate)); Choice("PowerIn").EmitSignal(Button.SignalName.Pressed);
                Assert.Equal(unfamiliar ? names[new(id)] : new PortId(id), Assert.Single(scene.World.Construction.Connections).Output);
                Assert.Empty(Undo(scene));
                Assert.Empty(scene.World.Construction.Connections);
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Fact]
    public async Task BothGateChooserRequiresAnExplicitSocketAndCancelDoesNotEdit()
    {
        var (scene,client)=BenchScene(BothGateTests.Kind,PlacementAnswer.Applied);
        try
        {
            var construction=BothGateTests.Machine() with {Connections=WorkshopConnections.Empty};
            await scene.World.ReplaceConstruction(construction);
            var source=scene.World.Parts.Single(part=>part.AuthoredId.Value==1);
            var gate=scene.World.Parts.Single(part=>part.AuthoredId.Value==4);
            var choices=Choices(scene);
            IEnumerable<Button> Buttons()=>choices.GetChildren().OfType<Button>();
            void Choose()
            {
                Assert.Empty(Select(scene,source));
                Assert.Single(Buttons(),button=>button.Text=="Connect Supply").EmitSignal(Button.SignalName.Pressed);
                Assert.Empty(Target(scene,gate));
            }
            var commands=client.EditCount;
            Choose();
            Assert.Equal(3,Buttons().Count());
            Assert.All(Buttons(),button=>Assert.NotNull(button.Icon));
            Assert.Empty(scene.World.Construction.Connections);
            Assert.Empty(Cancel(scene));
            Assert.Equal(commands,client.EditCount);

            foreach(var expectedId in new[]{GatePorts.First,GatePorts.Second,new PortId("PowerIn")})
            {
                Choose();
                Assert.Single(Buttons(),button=>button.GetMeta("socket").AsString()==expectedId.Value).EmitSignal(Button.SignalName.Pressed);
                var link=Assert.Single(scene.World.Construction.Connections);
                Assert.Equal(expectedId,link.Input);
                Assert.Equal(WorkshopConnectionDomain.Electrical,link.Domain);

                var saved=new WorkshopSavedConstruction(scene.World.Construction,new(6));
                Assert.Equal(saved,WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved)));
                Assert.Empty(Undo(scene));
                Assert.Empty(scene.World.Construction.Connections);
            }
            var editsAfterChoice = client.EditCount;
            Assert.Empty(Undo(scene));
            Assert.Equal(editsAfterChoice, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally {Release(scene);}
    }

    /// <summary>CAT-024 through the real chooser: every Not both gate socket needs an explicit choice, and a wire that would close a
    /// loop through the gate, even through an open switch, is refused on the bottom status line with no command and no Undo.</summary>
    [Theory]
    [InlineData(ElectricalNandTests.FeedbackLoop.NandToNand)]
    [InlineData(ElectricalNandTests.FeedbackLoop.ThroughOr)]
    [InlineData(ElectricalNandTests.FeedbackLoop.ThroughOpenSwitch)]
    public async Task NotBothGateChooserRefusesALoopClosingWireOnTheStatusLine(ElectricalNandTests.FeedbackLoop loop)
    {
        var (scene,client)=BenchScene(ElectricalNandTests.Kind,PlacementAnswer.Applied);
        try
        {
            var (open,closing,ids)=ElectricalNandTests.LoopCase(loop);
            await scene.World.ReplaceConstruction(open);
            var choices=Choices(scene);
            IEnumerable<Button> Buttons()=>choices.GetChildren().OfType<Button>();
            MachinePart Part(GpuBodyId id)=>scene.World.Parts.Single(part=>part.AuthoredId==id);
            Assert.Empty(Select(scene,Part(closing.Source)));
            Assert.Single(Buttons(),button=>button.Text=="Connect Supply").EmitSignal(Button.SignalName.Pressed);
            Assert.Empty(Target(scene,Part(closing.Target)));
            Assert.Equal(3,Buttons().Count()); // first, second and bottom supply: no default socket
            Assert.All(Buttons(),button=>Assert.NotNull(button.Icon));
            var commands=client.EditCount;
            Assert.Single(Buttons(),button=>button.GetMeta("socket").AsString()==closing.Input.Value).EmitSignal(Button.SignalName.Pressed);
            Assert.Equal(open,scene.World.Construction);
            Assert.Equal(commands,client.EditCount);

            var status=Assert.Single(Descendants<Label>(scene), label => label.Name == "WorkshopStatus").Text;
            Assert.Contains("parts "+ids+".",status,StringComparison.Ordinal);
            Assert.StartsWith("Break the wire loop",status,StringComparison.Ordinal);
            var editsAfterChoice = client.EditCount;
            Assert.Empty(Undo(scene));
            Assert.Equal(editsAfterChoice, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally {Release(scene);}
    }

    /// <summary>CAT-025 through the real chooser: every Neither gate socket needs an explicit choice, and a wire that would close a
    /// loop through the gate (every CAT-025 loop case, including through an open switch and into the bottom supply) is refused on
    /// the bottom status line with no command and no Undo.</summary>
    [Theory]
    [InlineData(ElectricalNorTests.FeedbackLoop.NorToNor)]
    [InlineData(ElectricalNorTests.FeedbackLoop.ThroughBothGate)]
    [InlineData(ElectricalNorTests.FeedbackLoop.ThroughOr)]
    [InlineData(ElectricalNorTests.FeedbackLoop.MixedWithNand)]
    [InlineData(ElectricalNorTests.FeedbackLoop.ThroughOpenSwitch)]
    [InlineData(ElectricalNorTests.FeedbackLoop.EnteringPowerIn)]
    public async Task NeitherGateChooserRefusesALoopClosingWireOnTheStatusLine(ElectricalNorTests.FeedbackLoop loop)
    {
        var (scene,client)=BenchScene(ElectricalNorTests.Kind,PlacementAnswer.Applied);
        try
        {
            var (open,closing,ids)=ElectricalNorTests.LoopCase(loop);
            await scene.World.ReplaceConstruction(open);
            var choices=Choices(scene);
            IEnumerable<Button> Buttons()=>choices.GetChildren().OfType<Button>();
            MachinePart Part(GpuBodyId id)=>scene.World.Parts.Single(part=>part.AuthoredId==id);
            Assert.Empty(Select(scene,Part(closing.Source)));
            Assert.Single(Buttons(),button=>button.Text=="Connect Supply").EmitSignal(Button.SignalName.Pressed);
            Assert.Empty(Target(scene,Part(closing.Target)));
            Assert.Equal(3,Buttons().Count()); // first, second and bottom supply: no default socket
            Assert.All(Buttons(),button=>Assert.NotNull(button.Icon));
            var commands=client.EditCount;
            Assert.Single(Buttons(),button=>button.GetMeta("socket").AsString()==closing.Input.Value).EmitSignal(Button.SignalName.Pressed);
            Assert.Equal(open,scene.World.Construction);
            Assert.Equal(commands,client.EditCount);

            var status=Assert.Single(Descendants<Label>(scene), label => label.Name == "WorkshopStatus").Text;
            Assert.Contains("parts "+ids+".",status,StringComparison.Ordinal);
            Assert.StartsWith("Break the wire loop",status,StringComparison.Ordinal);
            var editsAfterChoice = client.EditCount;
            Assert.Empty(Undo(scene));
            Assert.Equal(editsAfterChoice, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally {Release(scene);}
    }

    /// <summary>CAT-026 through the real chooser: a wire closing a pure Either-gate loop is admitted with one Undo entry, and a wire
    /// closing a loop with a Not both, Neither or Exactly one gate in it is refused on the bottom status line with no command and no
    /// Undo.</summary>
    [Theory]
    [InlineData(ElectricalOrTests.FeedbackLoop.OrToOr)]
    [InlineData(ElectricalOrTests.FeedbackLoop.WithNand)]
    [InlineData(ElectricalOrTests.FeedbackLoop.WithNor)]
    [InlineData(ElectricalOrTests.FeedbackLoop.WithXor)]
    [InlineData(ElectricalOrTests.FeedbackLoop.ThroughOpenSwitch)]
    [InlineData(ElectricalOrTests.FeedbackLoop.EnteringPowerIn)]
    public async Task EitherGateChooserAdmitsAnOrLoopAndRefusesAMixedOne(ElectricalOrTests.FeedbackLoop loop)
    {
        var (scene,client)=BenchScene(ElectricalOrTests.Kind,PlacementAnswer.Applied);
        try
        {
            var (open,closing,ids)=ElectricalOrTests.LoopCase(loop);
            await scene.World.ReplaceConstruction(open);
            var choices=Choices(scene);
            IEnumerable<Button> Buttons()=>choices.GetChildren().OfType<Button>();
            MachinePart Part(GpuBodyId id)=>scene.World.Parts.Single(part=>part.AuthoredId==id);
            Assert.Empty(Select(scene,Part(closing.Source)));
            Assert.Single(Buttons(),button=>button.Text=="Connect Supply").EmitSignal(Button.SignalName.Pressed);
            Assert.Empty(Target(scene,Part(closing.Target)));
            Assert.Equal(3,Buttons().Count()); // first, second and bottom supply: no default socket
            Assert.All(Buttons(),button=>Assert.NotNull(button.Icon));
            var commands=client.EditCount;
            Assert.Single(Buttons(),button=>button.GetMeta("socket").AsString()==closing.Input.Value).EmitSignal(Button.SignalName.Pressed);
            if(ids is null)
            {
                Assert.Contains(closing,scene.World.Construction.Connections);
                Assert.Equal(open.Connections.Count+1,scene.World.Construction.Connections.Count);

                Assert.Empty(Undo(scene));
                Assert.Equal(open.Connections,scene.World.Construction.Connections);
            }
            else
            {
                Assert.Equal(open,scene.World.Construction);
                Assert.Equal(commands,client.EditCount);

                var status=Assert.Single(Descendants<Label>(scene), label => label.Name == "WorkshopStatus").Text;
                Assert.Contains("parts "+ids+".",status,StringComparison.Ordinal);
                Assert.StartsWith("Break the wire loop",status,StringComparison.Ordinal);
            }
            var editsAfterChoice = client.EditCount;
            Assert.Empty(Undo(scene));
            Assert.Equal(editsAfterChoice, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally {Release(scene);}
    }

    /// <summary>CAT-027 through the real chooser: every wire closing a loop through an Exactly one gate is refused on the bottom
    /// status line with no command and no Undo; an Or loop feeding the gate off the cycle is admitted with one Undo entry.</summary>
    [Theory]
    [InlineData(ElectricalXorTests.FeedbackLoop.XorToXor)]
    [InlineData(ElectricalXorTests.FeedbackLoop.WithOr)]
    [InlineData(ElectricalXorTests.FeedbackLoop.WithNand)]
    [InlineData(ElectricalXorTests.FeedbackLoop.ThroughOpenSwitch)]
    [InlineData(ElectricalXorTests.FeedbackLoop.EnteringPowerIn)]
    [InlineData(ElectricalXorTests.FeedbackLoop.OrLoopFeedingXor)]
    public async Task ExactlyOneGateChooserRefusesALoopThroughTheGateAndAdmitsAnOrLoopBeside(ElectricalXorTests.FeedbackLoop loop)
    {
        var (scene,client)=BenchScene(ElectricalXorTests.Kind,PlacementAnswer.Applied);
        try
        {
            var (open,closing,ids)=ElectricalXorTests.LoopCase(loop);
            await scene.World.ReplaceConstruction(open);
            var choices=Choices(scene);
            IEnumerable<Button> Buttons()=>choices.GetChildren().OfType<Button>();
            MachinePart Part(GpuBodyId id)=>scene.World.Parts.Single(part=>part.AuthoredId==id);
            Assert.Empty(Select(scene,Part(closing.Source)));
            Assert.Single(Buttons(),button=>button.Text=="Connect Supply").EmitSignal(Button.SignalName.Pressed);
            Assert.Empty(Target(scene,Part(closing.Target)));
            Assert.Equal(3,Buttons().Count()); // first, second and bottom supply: no default socket
            Assert.All(Buttons(),button=>Assert.NotNull(button.Icon));
            var commands=client.EditCount;
            Assert.Single(Buttons(),button=>button.GetMeta("socket").AsString()==closing.Input.Value).EmitSignal(Button.SignalName.Pressed);
            if(ids is null)
            {
                Assert.Contains(closing,scene.World.Construction.Connections);
                Assert.Equal(open.Connections.Count+1,scene.World.Construction.Connections.Count);

                Assert.Empty(Undo(scene));
                Assert.Equal(open.Connections,scene.World.Construction.Connections);
            }
            else
            {
                Assert.Equal(open,scene.World.Construction);
                Assert.Equal(commands,client.EditCount);

                var status=Assert.Single(Descendants<Label>(scene), label => label.Name == "WorkshopStatus").Text;
                Assert.Contains("parts "+ids+".",status,StringComparison.Ordinal);
                Assert.StartsWith("Break the wire loop",status,StringComparison.Ordinal);
            }
            var editsAfterChoice = client.EditCount;
            Assert.Empty(Undo(scene));
            Assert.Equal(editsAfterChoice, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally {Release(scene);}
    }

    private static readonly Vector3 BenchPoint = new(0, 1, 0);

    private static MachineWorld DiscoveredWorld()
    {
        var world = RuntimeTestServices.CreateWorld();
        world.Registry.Load();
        return world;
    }

    [Fact]
    public void EveryFreePalettePartCapturesSizesAndDecodesFromTheSaveAndTheWorkerWire()
    {
        Assert.NotNull(godot.Tree);
        var world = DiscoveredWorld();
        try
        {
            // The list comes from the palette the player sees, never from a hand-written copy.
            var palette = world.Registry.Free.Keys.ToArray();
            Assert.Equal(world.Registry.Definitions.Keys.OrderBy(id => id), palette.OrderBy(id => id));
            var body = 1u;
            foreach (var id in palette)
            {
                var instance = world.CaptureInstance(id, new(body++), BenchPoint, Quaternion.Identity);
                Assert.Equal(id, instance.PartId);
                // A capture payload's configuration is captured from its declaration, including every adjustable material field.
                if (DeclaredPhysics.Of(id).Mechanical?.TargetClasses.Contains(new TargetClassId("capture-payload")) == true)
                {
                    var parameters = Assert.IsType<WorkshopGenericInstance>(instance).Parameters;
                    var declared = TestBundle.Entry(id).Metadata.Parameters;
                    Assert.Equal(declared.Count, parameters.Count);
                    foreach (var parameter in declared) Assert.Equal(parameter.Default, parameters[new(parameter.Key)]);
                }
                new WorkshopInstances(instance).Validate(RuntimeTestServices.Bundle);
                var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(instance));
                var saved = new WorkshopSavedConstruction(construction, new(body));
                var bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved);
                var decoded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,bytes);
                Assert.Equal(id, Assert.Single(decoded.Construction.Instances).PartId);
                Assert.Equal(saved, decoded);
                // The bench placement reaches the Simulation worker as a Construct command on the binary wire.
                var command = new WorkshopCommand(new(1), WorkshopCommandKind.Construct, new(1), new(1), CompiledSceneFixture.Compile(construction),
                    Session: new(1, 1), Cadence: new(1), Projection: new(1));
                var wire = WorkshopWireFlatBuffers.EncodeCommand(command);
                var received = WorkshopWireFlatBuffers.DecodeCommand(wire).Scene;
                Assert.Equal(instance.Id, Assert.Single(received!.Owners));
                Assert.Equal(command.Sequence, WorkshopWireFlatBuffers.DecodeCommand(wire).Sequence);
            }
        }
        finally { world.Free(); }
    }

    [Fact]
    public void UndeliveredPartsHaveNoPackageNoInstancePathAndNeverReachTheRegistryOrPalette()
    {
        var world = DiscoveredWorld();
        try
        {
            foreach (var part in new PartId[] { new("unregistered_payload") })
            {
                var id = part;
                // No declaration is shipped for this identity; unknown input is refused before placement.
                Assert.DoesNotContain(PartRegistry.Read(RuntimeTestServices.Bundle, Godot.FileAccess.GetFileAsString(PartRegistry.BundlePath)),
                    entry => entry.Metadata.Id == id.Value);
                EditRefusal.Is(WorkshopEditRejection.UnsupportedPart, () => world.CaptureInstance(id, new(1), BenchPoint, Quaternion.Identity));
                Assert.False(world.Registry.Definitions.ContainsKey(id), $"{id} must not be registered.");
                Assert.False(world.Registry.Free.ContainsKey(id), $"{id} must not be offered by the Free palette.");
            }
        }
        finally { world.Free(); }
    }

    [Theory]
    [InlineData("unregistered_shape")]
    [InlineData("unregistered_payload")]
    [InlineData("no-such-part")]
    public void BenchPlacementOfAnUncapturablePartIsOneTypedRejectionWithoutUndo(string external)
    {
        var world = DiscoveredWorld();
        try
        {
            var before = world.Construction;
            var refusal = EditRefusal.Is(WorkshopEditRejection.UnsupportedPart, () =>
                WorkshopBenchPlacement.Propose(world, new PartId(external), new(7), BenchPoint, Quaternion.Identity, null));
            Assert.Equal($"Unsupported instance part id '{external}'.", refusal.Message);
            Assert.Empty(godot.Errors.Drain());
            Assert.DoesNotContain(world.Diagnostics.Snapshot(), entry => entry is WorkshopFaultDiagnostic { Site: FaultSite.UiHandler });
            Assert.Equal(before, world.Construction);
        }
        finally { world.Free(); }
    }

    /// <summary>A desktop's window and a phone's, held upright and sideways. Defects excluded: a line that shrinks with the rest of the interface to letters that nobody can read; one
    /// whose letters are blurred, because they are drawn small and then enlarged; one that lies across the parts list, the main actions
    /// or the status line; one that is in its place only in the second picture; and one that stands after a Pause.</summary>
    [Theory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    [InlineData(1366, 650)]
    [InlineData(1440, 900)]
    public void TheSlowLineIsReadableCoversNothingAndGoesWithAPause(int width, int height)
    {
        var root = godot.Tree.Root;
        var before = root.Size;
        root.Size = new(width, height);
        var (scene, client) = BenchScene(new PartId("ramp"), PlacementAnswer.Applied);
        try
        {
            var now = 1_000_000_000L;
            scene.FrameClock = () => new(now);
            Assert.Empty(ClickBench(scene));
            var list = Assert.Single(Descendants<PanelContainer>(scene), panel => panel.IsAncestorOf(Named(scene, "PartsScroll")));
            Phase(scene, WorkshopSimulationPhase.Running);
            var line = Assert.IsAssignableFrom<Label>(Named(scene, "WorkshopSlowRun"));
            Rect2? first = null;
            for (var tick = 1UL; tick <= 60; tick++)
            {
                See(tick);
                if (first is not null || !line.Visible) continue;
                // What the engine still lays out before it draws this picture; the page has no other frame before it.
                godot.Engine.Iteration();
                first = Drawn(line);
            }
            Frame(scene);
            Assert.True(line.Visible);
            Assert.Equal(Drawn(line), first);

            // The design's 12 px, in pixels of the page. A letter is drawn at its font size, so nothing may enlarge it afterwards.
            var page = root.GetStretchTransform().Scale.Y;
            Assert.InRange(line.GetThemeFontSize("font_size") * line.GetGlobalTransformWithCanvas().Scale.Y * page, 11.5f, 12.5f);
            var status = Assert.IsAssignableFrom<Label>(Named(scene, "WorkshopStatus"));
            Assert.Equal(status.GetGlobalTransformWithCanvas().Scale, line.GetGlobalTransformWithCanvas().Scale);

            var drawn = Drawn(line);
            Assert.True(root.GetVisibleRect().Encloses(drawn), $"the line leaves the page: {drawn}");
            var run = Named(scene, WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Run)).GetParent<Control>();
            foreach (var read in new[] { list, run, status })
                Assert.False(Drawn(read).Intersects(drawn), $"the line {drawn} lies across {read.Name} {Drawn(read)}");
            Phase(scene, WorkshopSimulationPhase.Paused);
            now += 16_666_667;
            scene._Process(0);
            Assert.False(line.Visible);
            Assert.Empty(godot.Errors.Drain());

            // A tick every 100 ms, a twelfth of the speed.
            void See(ulong tick)
            {
                now += 100_000_000;
                client.NextRead = client.LastAcknowledgement with
                {
                    Sequence = default, Kind = WorkshopResponseKind.Read, Publication = new(tick),
                    Read = client.LastAcknowledgement.Read with { Tick = new(tick), PhysicalRevision = new(tick) }
                };
                scene.World._Process(0);
                scene._Process(0);
            }
            static Rect2 Drawn(Control control) => control.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, control.Size);
        }
        finally
        {
            Release(scene);
            root.Size = before;
            godot.Engine.Iteration();
        }
    }

    [Fact]
    public async Task ABenchPlacementDefectIsNotARejectionAndReachesTheHandlerBoundary()
    {
        // The pose claims to be valid but its position is outside canonical world bounds.
        var latch = new PartId("latch");
        var malformed = new ComposedPlacement(new(100, 0, 0), Quaternion.Identity, null, PlacementRefusal.None);
        var store = new MemoryStore();
        var (scene, client) = BenchScene(latch, PlacementAnswer.Applied, store);
        try
        {
            var initial = scene.World.Construction;
            var initialSends = client.Commands.Count;
            Assert.Empty(ClickBench(scene));
            Assert.Equal(WorkshopCommandKind.Construct, Assert.Single(client.Commands.Skip(initialSends)).Kind);
            var incumbent = Assert.Single(scene.World.Parts);
            Assert.Equal(latch, incumbent.PartId);
            Assert.True(incumbent.IsVisibleInTree());
            var art = incumbent.Transform;

            var next = await SaveNextBodyId();
            var rocker = incumbent.GetNode<MeshInstance3D>("Visual/Rocker");
            Assert.NotNull(rocker.Mesh);
            Assert.True(rocker.IsVisibleInTree());
            // The failed edit must leave the existing displayed rocker pose intact.
            var rockerPose = rocker.GlobalTransform;
            var before = scene.World.Construction;
            var commands = client.EditCount;
            var sent = client.Commands.Count;
            var status = VisibleStatus(scene);
            var faults = scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>().ToArray();
            var original = Assert.Throws<ArgumentOutOfRangeException>(() =>
                WorkshopBenchPlacement.Propose(scene.World, latch, new(7), malformed.Position, malformed.Rotation, null));
            Assert.Equal("metres", original.ParamName);

            var escaped = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => scene.PlaceAsync(latch, malformed));
            Assert.Equal(original.ParamName, escaped.ParamName);
            Assert.Equal(original.Message, escaped.Message);
            Assert.Equal(status, VisibleStatus(scene));
            Assert.Equal(faults, scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>());
            Assert.Equal(before, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Assert.Equal(sent, client.Commands.Count);
            Assert.Same(incumbent, Assert.Single(scene.World.Parts));
            Assert.True(incumbent.IsVisibleInTree());
            Assert.Equal(art, incumbent.Transform);
            Assert.Same(rocker, incumbent.GetNode<MeshInstance3D>("Visual/Rocker"));
            Assert.NotNull(rocker.Mesh);
            Assert.True(rocker.IsVisibleInTree());
            Assert.Equal(rockerPose, rocker.GlobalTransform);
            Assert.Equal(next, await SaveNextBodyId());

            sent = client.Commands.Count;
            await scene.UndoAsync();
            Assert.Equal(WorkshopCommandKind.Construct, Assert.Single(client.Commands.Skip(sent)).Kind);
            var restored = scene.World.Construction;
            Assert.Equal(initial with { Revision = restored.Revision }, restored);
            Assert.Empty(scene.World.Parts);
            Assert.Equal(commands + 1, client.EditCount);

            sent = client.Commands.Count;
            await scene.UndoAsync();
            Assert.Equal(restored, scene.World.Construction);
            Assert.Equal(commands + 1, client.EditCount);
            Assert.Equal(sent, client.Commands.Count);
            Assert.Empty(godot.Errors.Drain());

            async Task<GpuBodyId> SaveNextBodyId()
            {
                var priorSends = client.Commands.Count;
                store.Bytes = [];
                await SettleEditor(() => ObserveEditorCompletion(() => Action(scene, "Save")));
                Assert.Equal(WorkshopCommandKind.Save, Assert.Single(client.Commands.Skip(priorSends)).Kind);
                Assert.Equal("Construction saved in this browser.", VisibleStatus(scene));
                var savedWorld = scene.World;
                return WorkshopSaveCodec.Decode(savedWorld.Core.Codecs.Commands, savedWorld.Core.Supply, savedWorld.Bundle,
                    savedWorld.Registry.Elements, store.Bytes).NextBodyId;
            }
        }
        finally { Release(scene); }
        var world = RuntimeTestServices.CreateWorld();
        try
        {
            // Control: with no discovered registry a payload is a generic instance the declared rule refuses (UnsupportedPart).
            EditRefusal.Is(WorkshopEditRejection.UnsupportedPart, () =>
                WorkshopBenchPlacement.Propose(world, new PartId("ball"), new(7), BenchPoint, Quaternion.Identity, null));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { world.Free(); }
    }

    [Fact]
    public void BenchPlacementOfAPalettePartOnlyProposesConstruction()
    {
        var world = DiscoveredWorld();
        try
        {
            var before = world.Construction;
            var placement = WorkshopBenchPlacement.Propose(world, new PartId("ramp"), new(7), BenchPoint, Quaternion.Identity,
                null);
            Assert.Equal(new PartId("ramp"), Assert.Single(placement.Instances, i => i.Id == new GpuBodyId(7)).PartId);
            Assert.Equal(before, world.Construction); // proposing never commits; the worker admits the construction
        }
        finally { world.Free(); }
    }

    [Fact]
    public async Task IdentityExhaustionRefusesTheProposalWithoutUndoAndWideIdentitySucceeds()
    {
        var basket = new PartId("basket");
        var store = new MemoryStore();
        var (scene, client) = BenchScene(basket, PlacementAnswer.Applied, store);
        try
        {
            var world = scene.World;
            var lesson = PuzzleCatalogue.Create(world.Core.Supply, world.Bundle, new PuzzleId("ready_to_rebound"), new(1),
                world.Construction.Settings, new(1), new(.5f));
            // A non-maximal next body ID passes the editor's own ID gate but overflows compiled identity space.
            var next = new GpuBodyId(ulong.MaxValue - 1);
            store.Bytes = WorkshopSaveCodec.Encode(world.Core.Supply, world.Bundle, new(lesson, next));
            await SettleEditor(() => ObserveEditorCompletion(() => Action(scene, "Load")));
            var loaded = world.Construction;
            Assert.Equal(lesson.Puzzle, loaded.Puzzle);
            Assert.Equal(AtmospherePreset.Standard, loaded.Atmosphere);
            Action(scene, "Menu");
            var atmosphere = Assert.Single(Descendants<OptionButton>(scene), button => button.Name == "Atmosphere");
            Assert.True(atmosphere.IsVisibleInTree());
            Assert.False(atmosphere.Disabled);
            var beforeAtmosphere = client.Commands.Count;
            await SettleEditor(() => ObserveEditorCompletion(() => SelectVacuum(scene)));
            Assert.Equal(WorkshopCommandKind.Construct, Assert.Single(client.Commands.Skip(beforeAtmosphere)).Kind);
            var before = world.Construction;
            Assert.Equal(loaded with { Revision = before.Revision, Atmosphere = AtmospherePreset.Vacuum }, before);
            Assert.Equal("Atmosphere updated.", VisibleStatus(scene));
            Assert.Equal((int)AtmospherePreset.Vacuum, atmosphere.GetSelectedId());
            var springboard = Assert.Single(world.Parts, part => part.PartId == new PartId("spring"));
            Assert.True(springboard.IsVisibleInTree());
            var art = springboard.Transform;
            var plate = springboard.GetNode<Node3D>("Visual/Plate");
            var plateMesh = springboard.GetNode<MeshInstance3D>(BoardMesh);
            Assert.NotNull(plateMesh.Mesh);
            Assert.True(plateMesh.IsVisibleInTree());
            // The refused placement must preserve the installed physical child and its displayed surface.
            var plateArt = (plate.GlobalTransform, plateMesh.GlobalTransform);
            var requests = client.EditCount;
            var faults = scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>().ToArray();

            var refused = EditRefusal.Is(WorkshopEditRejection.IdentityExhausted, () =>
                WorkshopBenchPlacement.Propose(world, basket, next, BenchPoint, Quaternion.Identity, null));
            Assert.Equal("The authored identities leave no space for the compiled scene.", refused.Message);
            Assert.Equal(before, world.Construction);
            Assert.Equal(faults, scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>());

            var pose = new ComposedPlacement(BenchPoint, Quaternion.Identity, null, PlacementRefusal.None);
            await scene.PlaceAsync(basket, pose with { Refusal = PlacementRefusal.OutsideBench });
            Assert.Equal("Placement rejected: the part would reach outside the bench there.", VisibleStatus(scene));
            Assert.Equal(faults, scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>());

            // If the first refusal consumes the ID, the next attempt stops at the editor's distinct exhaustion message.
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var sent = client.Commands.Count;
                await scene.PlaceAsync(basket, pose);
                Assert.Equal($"Placement rejected: {refused.Message}", VisibleStatus(scene));
                var reported = Assert.Single(scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>().Skip(faults.Length + attempt));
                Assert.Equal(WorkshopFaultKind.Rejection, reported.Kind);
                Assert.Equal(FaultSite.UiHandler, reported.Site);
                Assert.Equal(typeof(WorkshopEditRejectedException).FullName, reported.ExceptionType);
                Assert.Contains(refused.Message, reported.Detail);
                Assert.Equal(before, world.Construction);
                Assert.Equal(requests, client.EditCount);
                Assert.Equal(sent, client.Commands.Count);
                Assert.True(atmosphere.IsVisibleInTree());
                Assert.False(atmosphere.Disabled);
                Assert.Equal((int)AtmospherePreset.Vacuum, atmosphere.GetSelectedId());
                Assert.Same(springboard, Assert.Single(world.Parts, part => part.PartId == new PartId("spring")));
                Assert.True(springboard.IsVisibleInTree());
                Assert.Equal(art, springboard.Transform);
                Assert.Same(plate, springboard.GetNode<Node3D>("Visual/Plate"));
                Assert.Same(plateMesh, springboard.GetNode<MeshInstance3D>(BoardMesh));
                Assert.NotNull(plateMesh.Mesh);
                Assert.True(plateMesh.IsVisibleInTree());
                Assert.Equal(plateArt, (plate.GlobalTransform, plateMesh.GlobalTransform));

                store.Bytes = [];
                await SettleEditor(() => ObserveEditorCompletion(() => Action(scene, "Save")));
                Assert.Equal(WorkshopCommandKind.Save, Assert.Single(client.Commands.Skip(sent)).Kind);
                Assert.Equal("Construction saved in this browser.", VisibleStatus(scene));
                var saved = WorkshopSaveCodec.Decode(world.Core.Codecs.Commands, world.Core.Supply, world.Bundle,
                    world.Registry.Elements, store.Bytes);
                Assert.Equal(next, saved.NextBodyId);
            }
            var beforeUndo = client.Commands.Count;
            await scene.UndoAsync();
            Assert.Equal(WorkshopCommandKind.Construct, Assert.Single(client.Commands.Skip(beforeUndo)).Kind);
            var restored = world.Construction;
            Assert.Equal(loaded with { Revision = restored.Revision }, restored);
            Assert.Equal((int)AtmospherePreset.Standard, atmosphere.GetSelectedId());
            Assert.Equal(requests + 1, client.EditCount);

            beforeUndo = client.Commands.Count;
            await scene.UndoAsync();
            Assert.Equal(restored, world.Construction);
            Assert.Equal(requests + 1, client.EditCount);
            Assert.Equal(beforeUndo, client.Commands.Count);

            // Control: a wide representable identity is admitted, with the precise authored goal.
            var composed = WorkshopBenchPlacement.Propose(world, basket, new(1UL << 32), BenchPoint, Quaternion.Identity, null);
            Assert.Equal(new GpuBodyId(1UL << 32), composed.Puzzle.Goal.Target);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }


    private (Workshop Scene, PlacementClient Client) BenchScene(PartId tool, PlacementAnswer answer = PlacementAnswer.Pending, IWorkshopSaveStore? store = null, SubViewport? viewport = null)
    {
        var client = new PlacementClient(answer);
        return (BenchSceneWithClient(tool, () => Task.FromResult<IWorkshopClient>(client), store, viewport), client);
    }

    private Workshop BenchSceneWithClient(PartId tool, Func<Task<IWorkshopClient>> createClient,
        IWorkshopSaveStore? store = null, SubViewport? viewport = null)
    {
        var scene = new Workshop { Name = "Workshop" };
        scene.StartObservation = _ => Task.CompletedTask; // Explicit native stand-in for browser registration.
        scene.ClientFactory = createClient;
        scene.SearchTime = scene.FinishTime = TimeSpan.MaxValue; // How far a search gets in one frame never depends on the machine that runs the test.
        scene.SearchClock = new SearchClock(); // Nor does the time that a part waits for its place.
        if (store is not null) scene.SaveStore = store;
        if (viewport is null) godot.Tree.Root.AddChild(scene);
        else viewport.AddChild(scene);
        scene.Startup.GetAwaiter().GetResult();
        scene.SetProcess(false);
        // Orbit mode places on the horizontal bench, through the same mouse input as a player.
        using var orbit = new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true };
        scene._UnhandledInput(orbit);
        orbit.Pressed = false;
        scene._UnhandledInput(orbit);
        Choose(scene, tool);
        return scene;
    }

    /// <summary>The middle of the bench top.</summary>
    private static readonly Vector3 BenchMiddle = new(0f, -.46f, 0f);

    /// <summary>Clicks the bench and returns every exception that escaped the async void handler. An escaping exception is posted
    /// to the captured synchronization context: natively Godot's logs it, but in the browser there is none and the thread pool
    /// terminates the .NET runtime (Story 9R.0c F1), so the click runs under a context that records instead.</summary>
    private static List<Exception> ClickBench(Workshop scene)
    {
        return Click(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(BenchMiddle));
    }

    private static VBoxContainer Choices(Workshop scene) =>
        Assert.Single(Descendants<VBoxContainer>(scene), panel => panel.Name == "ConnectionChoices");
    private static Button PaletteButton(Workshop scene, PartId part) =>
        Assert.Single(Descendants<Button>(scene), button =>
            button.HasMeta("part_kind") && button.GetMeta("part_kind").AsString() == part.Value);
    private static void Choose(Workshop scene, PartId part) =>
        PaletteButton(scene, part).EmitSignal(Button.SignalName.Pressed);
    private static List<Exception> Input(Workshop scene, InputEvent input)
    {
        var recorder = new EscapeRecorder();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(recorder);
        try { scene._UnhandledInput(input); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        return recorder.Escaped;
    }
    private static List<Exception> Click(Workshop scene, Vector2 screen)
    {
        using var input = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = screen };
        return Input(scene, input);
    }
    private static List<Exception> Undo(Workshop scene)
    {
        using var input = new InputEventKey { Keycode = Key.Z, CtrlPressed = true, Pressed = true };
        return Input(scene, input);
    }
    private static List<Exception> Cancel(Workshop scene)
    {
        using var input = new InputEventKey { Keycode = Key.Escape, Pressed = true };
        return Input(scene, input);
    }
    private static List<Exception> Select(Workshop scene, MachinePart part)
    {
        Assert.Empty(Cancel(scene));
        return Click(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(part.GlobalPosition));
    }
    private static List<Exception> Target(Workshop scene, MachinePart part) =>
        Click(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(part.GlobalPosition));
    private static List<Exception> Apply(Workshop scene, GpuBodyId owner, InstanceParameterCollection parameters)
    {
        scene.ApplyDeclaredParametersAsync(owner, parameters).GetAwaiter().GetResult();
        return [];
    }
    private static List<Exception> EndGesture(Workshop scene, bool cancel)
    {
        using InputEvent input = cancel
            ? new InputEventKey { Keycode = Key.Escape, Pressed = true }
            : new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false };
        scene._Input(input);
        return [];
    }
    private static WorkshopConstruction Install(Workshop scene, WorkshopConstruction construction)
    {
        var completion = scene.World.ReplaceConstruction(construction).GetAwaiter().GetResult();
        Assert.Equal(WorkshopCommandOutcome.Applied, completion.Result.Outcome);
        scene._Process(0);
        return scene.World.Construction;
    }
    /// <summary>Presses the button that leads to the phase, as the player does.</summary>
    private static void Phase(Workshop scene, WorkshopSimulationPhase phase)
    {
        switch (phase)
        {
            case WorkshopSimulationPhase.Running: RunButton(scene).EmitSignal(Button.SignalName.Pressed); break;
            case WorkshopSimulationPhase.Paused: Action(scene, "Pause"); break;
            case WorkshopSimulationPhase.Building: Action(scene, "↶ Reset"); break;
            default: throw new ArgumentOutOfRangeException(nameof(phase));
        }
        scene._Process(0);
        Assert.Equal(phase, scene.World.WorkshopPhase);
    }


    [Fact]
    public async Task TravelParameterEditsPreserveRevisionAndUndoWhenRejected()
    {
        var (scene, client) = BenchScene(new("motor"), PlacementAnswer.Applied);
        try
        {
            var motor = scene.World.Registry.Physics.Single(entry => entry.Metadata.Id == "motor");
            var collider = motor.Colliders.Select((row, index) => (row, index)).First(item =>
                item.row.ShapeKind == CuriousContraptions.Abstractions.ColliderShapeKind.Box &&
                item.row.Rotation == System.Numerics.Quaternion.Identity).index;
            var changed = motor with
            {
                Metadata = motor.Metadata with { Parameters = motor.Metadata.Parameters.Append(
                    new ParameterDescriptor("travel", ParameterUnit.MetrePerRadian, ParameterKind.Real, .1f, .3f, .2f, [],
                        EditorPolicy: ParameterEditorPolicy.Reject)).ToArray() },
                Mechanical = motor.Mechanical! with { DrivenSurfaces =
                    [new(new(1), new(0), new(collider), CuriousContraptions.Abstractions.Mechanical.BoxFace.PositiveY,
                        new(CoordinateKind.Revolute, 0), System.Numerics.Vector3.UnitX,
                        CuriousContraptions.Abstractions.Mechanical.MechanicalValue.FromParameter("travel"))] }
            };
            scene.World.Registry.Load(CuriousContraptions.Bundle.BundleSchema.WriteEntries(
                scene.World.Registry.Physics.Select(entry => entry.Metadata.Id == "motor" ? changed : entry).ToArray()));
            using var physics = DeclaredPhysics.Scoped([changed]);
            using var ports = DeclaredPorts.Scoped(scene.World.Registry.Ports);
            Assert.Empty(ClickBench(scene));
            var placed = scene.World.Construction;
            var instance = (WorkshopGenericInstance)Assert.Single(placed.Instances);
            var values = instance.Parameters.ToDictionary(); values[new("travel")] = .3f;
            await scene.ApplyDeclaredParametersAsync(instance.Id, new(values));
            var edited = scene.World.Construction;
            Assert.Equal(.3f, Assert.Single(CompiledSceneFixture.Compile(edited).Physics.DrivenSurfaces.ToArray()).TravelPerRadian);
            foreach (var invalid in new[] { .4f, float.NaN })
            {
                values[new("travel")] = invalid;
                await scene.ApplyDeclaredParametersAsync(instance.Id, new(values));
                Assert.Equal(edited, scene.World.Construction);
                Assert.Equal(edited.Revision, scene.World.Construction.Revision);
            }
            var refusals = scene.Diagnostics.Snapshot().OfType<WorkshopFaultDiagnostic>().ToArray();
            Assert.Equal(2, refusals.Length);
            Assert.All(refusals, failure => Assert.Equal(WorkshopFaultKind.Rejection, failure.Kind));
            Assert.Empty(Undo(scene));
            Assert.Equal(placed.Instances, scene.World.Construction.Instances);
            Assert.Equal(.2f, Assert.Single(CompiledSceneFixture.Compile(scene.World.Construction).Physics.DrivenSurfaces.ToArray()).TravelPerRadian);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    public enum WallApply
    {
        Changed, InvocationFailure, Unchanged, HeldCheckAndInvocationFailures, UnchangedWithInvocationFailure, UnchangedThenRelease
    }

    [Theory]
    [InlineData(WallApply.Changed)]
    [InlineData(WallApply.InvocationFailure)]
    [InlineData(WallApply.Unchanged)]
    [InlineData(WallApply.HeldCheckAndInvocationFailures)]
    [InlineData(WallApply.UnchangedWithInvocationFailure)]
    [InlineData(WallApply.UnchangedThenRelease)]
    public async Task ApplyParametersDuringResizeRetainsAcceptedWallGeometry(WallApply applyMode)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var id = new PartId("wall");
        var scene = BenchSceneWithClient(id, () => Task.FromResult<IWorkshopClient>(transport.Client));
        scene.World.SetProcess(false);
        try
        {
            const float faceClearance = .01f;
            var centre = new Vector3(0f, 3f, 0f);
            var quarterTurn = new Quaternion(Vector3.Up, Mathf.Pi / 2f);
            await scene.PlaceAsync(id, new(centre, quarterTurn, null, PlacementRefusal.None));
            var part = Assert.Single(scene.World.Parts);
            var mesh = part.GetNode<MeshInstance3D>("Visual/Visual_Body");
            var prior = scene.World.Construction;
            var authoredRotation = Assert.Single(prior.Instances).Rotation;
            Assert.NotEqual(CanonicalRotation.Identity, authoredRotation);
            var requests = transport.SentCommands;
            var acknowledgements = transport.CompletedAcknowledgements.Count;
            CheckWall(3f);
            CheckWorkerCollider(3f);

            var unchanged = applyMode is WallApply.Unchanged or WallApply.UnchangedWithInvocationFailure or WallApply.UnchangedThenRelease;
            var apply = EditParameter(scene, "width", unchanged ? "3" : "4");
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
            scene._Process(0);
            var resizeMode = ActionButton(scene, "Resize mode");
            Assert.True(resizeMode.IsVisibleInTree());
            Assert.False(resizeMode.Disabled);
            resizeMode.EmitSignal(Button.SignalName.Pressed);
            scene._Process(0);
            var start = VisibleResizeSquareCentre();
            Assert.Empty(Click(scene, start));
            Assert.Equal(0, gizmo.ActiveAxis);
            // The placed quarter turn sends local +X along world -Z. Moving each face .25 m adds .5 m.
            var drag = camera.UnprojectPosition(centre + Vector3.Forward * .25f) - camera.UnprojectPosition(centre);
            using var motion = new InputEventMouseMotion { Position = start + drag };
            scene._Input(motion);
            Assert.Equal(0, gizmo.ActiveAxis);
            var previewWidth = part.Dimensions.X;
            // The allowance is half the thinnest stock Wall (.12 m) to limit visible under-travel of either face.
            // A world-X drag projection from this camera would lose more than that on each face.
            const float resizeFaceAllowance = .06f;
            Assert.InRange(MathF.Abs(previewWidth - 3.5f) * .5f, 0f, resizeFaceAllowance);
            CheckWall(previewWidth);
            var previewBounds = WallBounds();

            var invocationFailure = applyMode is WallApply.InvocationFailure or WallApply.HeldCheckAndInvocationFailures or WallApply.UnchangedWithInvocationFailure
                ? new InvalidOperationException("Wall Apply fixture failed after signal launch.") : null;
            const string heldCheckFailure = "Wall fixture held check failed after observing terminal ingress.";
            EditorOperation? observed = null;
            var observedHold = false;
            if (unchanged)
            {
                var status = VisibleStatus(scene);
                var diagnostics = scene.Diagnostics.Snapshot();
                var missing = await Assert.ThrowsAsync<Xunit.Sdk.FailException>(ApplyWithHold);
                Assert.Contains("The editor completed before the expected held command reached terminal ingress.", missing.Message);
                CheckSettledEditor();
                scene._Process(0);
                Assert.False(observedHold);
                Assert.Equal(requests, transport.SentCommands);
                Assert.Equal(acknowledgements, transport.CompletedAcknowledgements.Count);
                Assert.Equal(prior, scene.World.Construction);
                CheckWorkerCollider(3f);
                Assert.Equal(status, VisibleStatus(scene));
                Assert.Equal(diagnostics, scene.Diagnostics.Snapshot());
                Assert.Same(part, Assert.Single(scene.World.Parts));
                Assert.True(mesh.IsVisibleInTree());
                Assert.True(gizmo.IsVisibleInTree());
                Assert.True(gizmo.Dragging);
                Assert.Equal(previewWidth, part.Dimensions.X);
                CheckBounds(WallBounds(), previewBounds);
                CheckFacing(previewWidth);
                Assert.Equal(0, gizmo.ActiveAxis);
                VisibleResizeSquareCentre();
                var configure = Assert.Single(Descendants<Button>(Choices(scene)), button => button.Text == "Configure");
                Assert.True(configure.IsVisibleInTree());
                Assert.False(configure.Disabled);
                Assert.DoesNotContain(Descendants<Button>(Choices(scene)), button => button.Text == "Apply parameters");

                var releaseResize = applyMode == WallApply.UnchangedThenRelease;
                if (releaseResize)
                {
                    await SettleEditor(() => ObserveEditorCompletion(() => Assert.Empty(EndGesture(scene, false))));
                    Assert.False(gizmo.Dragging);
                    Assert.Equal(requests + 1, transport.SentCommands);
                    Assert.Equal(acknowledgements + 1, transport.CompletedAcknowledgements.Count);
                    var installed = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
                    Assert.Equal(previewWidth, installed.Parameters[new("width")]);
                    CheckWall(previewWidth);
                    CheckBounds(WallBounds(), previewBounds);
                    CheckWorkerCollider(previewWidth);
                    await scene.UndoAsync();
                    Assert.Equal(prior.Instances, scene.World.Construction.Instances);
                }
                else
                {
                    Assert.Empty(EndGesture(scene, true));
                    Assert.False(gizmo.Dragging);
                    CheckWall(3f);
                    Assert.Empty(EndGesture(scene, false));
                    Assert.Equal(requests, transport.SentCommands);
                }

                CheckWall(3f);
                CheckWorkerCollider(3f);
                await scene.UndoAsync();
                Assert.Empty(scene.World.Parts);
                Assert.Equal(requests + (releaseResize ? 3 : 1), transport.SentCommands);
                Assert.Empty(godot.Errors.Drain());
                return;
            }

            if (applyMode == WallApply.HeldCheckAndInvocationFailures)
            {
                var heldFailure = await Assert.ThrowsAsync<Xunit.Sdk.FailException>(ApplyWithHold);
                Assert.Contains(heldCheckFailure, heldFailure.Message);
            }
            else if (invocationFailure is null) await ApplyWithHold();
            else Assert.Same(invocationFailure, await Assert.ThrowsAsync<InvalidOperationException>(ApplyWithHold));

            Assert.True(observedHold, "The worker acknowledgement must arrive while the native handler is pending.");
            CheckSettledEditor();
            Assert.Equal(acknowledgements + 1, transport.CompletedAcknowledgements.Count);
            Assert.Equal("Parameters updated.", VisibleStatus(scene));
            Assert.Same(part, Assert.Single(scene.World.Parts));
            CheckWall(4f);
            Assert.Empty(EndGesture(scene, true));
            Assert.Empty(EndGesture(scene, false));
            PressKey(scene, Key.Escape);
            CheckWall(4f);
            CheckWorkerCollider(4f);
            Assert.Equal(requests + 1, transport.SentCommands);
            await scene.UndoAsync();
            Assert.Equal(prior.Instances, scene.World.Construction.Instances);
            CheckWall(3f);
            CheckWorkerCollider(3f);
            await scene.UndoAsync();
            Assert.Empty(scene.World.Parts);
            Assert.Equal(requests + 3, transport.SentCommands);
            Assert.Empty(godot.Errors.Drain());

            Task ApplyWithHold() => HoldNativeEditorAcknowledgement(transport,
                () =>
                {
                    scene._Process(0);
                    Assert.True(gizmo.Dragging);
                    Assert.True(apply.IsVisibleInTree());
                    Assert.False(apply.Disabled);
                    return observed = ObserveEditorCompletion(() =>
                    {
                        apply.EmitSignal(Button.SignalName.Pressed);
                        if (invocationFailure is not null) throw invocationFailure;
                    });
                }, () =>
                {
                    Assert.Equal(requests + 1, transport.SentCommands);
                    Assert.Equal(acknowledgements, transport.CompletedAcknowledgements.Count);
                    Assert.Equal(WorkshopSimulationPhase.Admitting, scene.World.WorkshopPhase);
                    Assert.Equal(prior, scene.World.Construction);
                    Assert.False(PaletteButton(scene, id).Disabled); // It stays on, and says that the last change is still being checked.
                    Assert.False(Assert.Single(Descendants<RotationGizmo>(scene)).Dragging);
                    CheckWall(3f);
                    CheckWorkerCollider(4f);
                    observedHold = true;
                    if (applyMode == WallApply.HeldCheckAndInvocationFailures) Assert.Fail(heldCheckFailure);
                });

            void CheckSettledEditor()
            {
                Assert.Null(transport.BeforeTerminalIngress);
                Assert.NotNull(observed);
                Assert.True(observed.HandlerStarted);
                Assert.Equal(TaskStatus.RanToCompletion, observed.RetirementStatus);
                Assert.Same(invocationFailure, observed.InvocationFailure?.SourceException);
            }

            Aabb WallBounds() => mesh.GlobalTransform * mesh.GetAabb();

            void CheckWall(float width)
            {
                Assert.Equal(width, part.Dimensions.X);
                Assert.Equal(authoredRotation, Assert.Single(scene.World.Construction.Instances).Rotation);
                CheckBounds(WallBounds(), ExpectedWallBounds(width));
                CheckFacing(width);
            }

            Aabb ExpectedWallBounds(float width)
            {
                // The authored quarter turn puts the width along world Z and leaves the height upright.
                var size = new Vector3(.25f, 2f, width);
                return new(centre - size * .5f, size);
            }

            void CheckFacing(float width)
            {
                // Signed axes detect a half-turn hidden by the symmetric bounds. Compare the
                // direction error at the farther horizontal or vertical edge using the face clearance.
                var reach = MathF.Max(width * .5f, 1f);
                var basis = part.GlobalBasis;
                Assert.InRange(basis.X.Normalized().DistanceTo(Vector3.Forward) * reach, 0f, faceClearance);
                Assert.InRange(basis.Y.Normalized().DistanceTo(Vector3.Up) * reach, 0f, faceClearance);
                Assert.InRange(basis.Z.Normalized().DistanceTo(Vector3.Right) * reach, 0f, faceClearance);
            }

            Vector2 VisibleResizeSquareCentre()
            {
                var pick = camera.UnprojectPosition(gizmo.HandlePosition(0));
                var squares = Descendants<MeshInstance3D>(gizmo)
                    .Where(mesh => mesh.Mesh is BoxMesh && mesh.IsVisibleInTree())
                    .Select(mesh => (World: mesh.GlobalPosition, Screen: camera.UnprojectPosition(mesh.GlobalPosition)))
                    .ToArray();
                Assert.NotEmpty(squares);
                var square = squares.MinBy(candidate => candidate.Screen.DistanceSquaredTo(pick));
                Assert.True(square.Screen.DistanceTo(pick) < 18f, "The drawn width square must be in the native pick target.");
                // Pick areas may overlap. Centers at the same whole-pixel pointer position are ambiguous.
                var click = square.Screen.Round();
                Assert.Single(squares, candidate => candidate.Screen.Round() == click);
                Assert.True((square.World - centre).Dot(Vector3.Forward) > 0f,
                    "The drawn width square must be on the Wall's positive local X side.");
                return square.Screen;
            }

            static Basis RotationBasis(CanonicalRotation rotation) =>
                new(new Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W));

            static Vector3 MetresVector(MetreVector value) => new(value.X, value.Y, value.Z);

            void CheckBounds(Aabb actual, Aabb expected)
            {
                // Keep each occupied corner within 1 cm of the intended faces, less than one tenth
                // of the 12 cm minimum Wall thickness. A larger offset would visibly separate art from the collider.
                Assert.InRange(actual.Position.DistanceTo(expected.Position), 0f, faceClearance);
                Assert.InRange(actual.End.DistanceTo(expected.End), 0f, faceClearance);
            }

            void CheckWorkerCollider(float width)
            {
                var physics = transport.InstalledScene.Physics;
                var collider = Assert.Single(physics.Colliders.ToArray(), row => row.Body == part.AuthoredId);
                Assert.Equal(CuriousContraptions.Abstractions.ColliderShapeKind.Box, collider.Shape);
                Assert.Equal(width / 2f, collider.HalfExtents.X);

                var body = Assert.Single(physics.Bodies.ToArray(), row => row.Id == collider.Body);
                var bodyPosition = new Vector3(body.Cell.X + body.Local.X, body.Cell.Y + body.Local.Y,
                    body.Cell.Z + body.Local.Z) * MathF.ScaleB(1f, (int)CellScale.Metres);
                var bodyPose = new Transform3D(RotationBasis(body.Rotation), bodyPosition);
                var boxPose = new Transform3D(RotationBasis(collider.Pose.Rotation), MetresVector(collider.Pose.Translation));
                var halfExtents = MetresVector(collider.HalfExtents);
                CheckBounds(bodyPose * boxPose * new Aabb(-halfExtents, halfExtents * 2f), ExpectedWallBounds(width));
            }
        }
        finally { Release(scene); }
    }

    private static Button EditParameter(Workshop scene, string key, string value)
    {
        Assert.Single(Descendants<Button>(Choices(scene)), button => button.Text == "Configure")
            .EmitSignal(Button.SignalName.Pressed);
        var field = Assert.Single(Descendants<LineEdit>(Choices(scene)), input => input.Name == key);
        field.GrabFocus();
        Assert.Same(field, scene.GetViewport().GuiGetFocusOwner());
        field.Text = value;
        return Assert.Single(Descendants<Button>(Choices(scene)), button => button.Text == "Apply parameters");
    }

    [Fact]
    public void NativeParameterRefusalAtUndoCapacityPreservesOldestAndNewestChanges()
    {
        var id = new PartId("pulley");
        var (scene, client) = BenchScene(id, PlacementAnswer.Applied);
        try
        {
            const string key = "tint";
            const string meshPath = "Visual/Wheel/Visual_WheelBody";
            var pulley = scene.World.Registry.Physics.Single(entry => entry.Metadata.Id == id.Value);
            var changed = pulley with
            {
                Metadata = pulley.Metadata with { Parameters = [new(key, ParameterUnit.None, ParameterKind.Real, 0f, 2f, .25f, [])] },
                Presentation = pulley.Presentation with
                {
                    Parameters = [new(meshPath, PresentationProperty.AlbedoRed, key, 1f, 0f)]
                }
            };
            scene.World.Registry.Load(RuntimeTestServices.Bundle.WriteEntries(
                scene.World.Registry.Physics.Select(entry => entry.Metadata.Id == id.Value ? changed : entry).ToArray()));
            using var scope = DeclaredPhysics.Scoped([changed]);
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var mesh = part.GetNode<MeshInstance3D>(meshPath);
            var material = Assert.IsType<StandardMaterial3D>(mesh.MaterialOverride);
            var installedTransform = part.Transform;

            for (var edit = 1; edit <= 39; edit++)
                Assert.Empty(Apply(scene, part.AuthoredId, new([new(new(key), .25f + edit / 128f)])));
            const float latest = .25f + 39f / 128f;
            const float beforeLatest = .25f + 38f / 128f;
            var previous = scene.World.Construction;
            Assert.Equal(latest, material.AlbedoColor.R);
            var requests = client.EditCount;
            var phaseLabel = Assert.Single(Descendants<Label>(scene), label => label.Name == "WorkshopState");
            void Press(string label) => Assert.Single(Descendants<Button>(Choices(scene)), button => button.Text == label)
                .EmitSignal(Button.SignalName.Pressed);
            void Submit(string text)
            {
                Press("Configure");
                Assert.Single(Descendants<LineEdit>(Choices(scene)), field => field.Name == key).Text = text;
                Press("Apply parameters");
            }
            Submit("2");
            Assert.Equal("Placement rejected: InvalidConstruction", VisibleStatus(scene));
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.False(PaletteButton(scene, id).Disabled);
            Assert.Equal("BUILD MODE", phaseLabel.Text);
            Assert.Equal(requests, client.EditCount);
            Assert.Equal(previous.Revision, scene.World.Construction.Revision);
            Assert.Equal(previous.Instances, scene.World.Construction.Instances);
            Assert.Equal(installedTransform, part.Transform);
            Assert.Same(material, mesh.MaterialOverride);
            Assert.Equal(latest, material.AlbedoColor.R);

            Assert.Empty(Undo(scene));
            Assert.Equal(beforeLatest, material.AlbedoColor.R);
            Assert.Empty(Select(scene, part));
            var requestsBeforeRetry = client.EditCount;
            Submit("0.875");
            Assert.Equal("Parameters updated.", VisibleStatus(scene));
            Assert.False(PaletteButton(scene, id).Disabled);
            Assert.Equal("BUILD MODE", phaseLabel.Text);
            Assert.Equal(requestsBeforeRetry + 1, client.EditCount);
            Assert.Equal(.875f, material.AlbedoColor.R);
            Assert.Empty(Undo(scene));
            Assert.Equal(beforeLatest, material.AlbedoColor.R);
            for (var edit = 0; edit < 39; edit++)
                Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Construction.Instances);
            Assert.Empty(scene.World.Parts);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    public static TheoryData<PartId, ParameterId, string, string[]> ParameterUndoCases() => new()
    {
        { new PartId("delay"), new("delay_seconds"), "2.5", ["0", "13", "NaN", "Infinity"] },
        { new("hold_timer"), new("hold_seconds"), "2.5", ["0", "13", "NaN", "Infinity"] },
        { new PartId("clock"), new("interval_seconds"), "2.5", ["NaN", "Infinity", "-Infinity", "two", ""] },
        { new PartId("pressure_plate"), new("minimum_mass"), "2.5", ["0.09", "16.01", "NaN", "Infinity", "two"] },
        { new PartId("counter"), new("target_count"), "4", ["0", "10", "2.5", "-1", "NaN", "Infinity", "three"] },
        { new PartId("wall"), new("width"), "4", ["0", "NaN"] },
        { new PartId("switch"), new("trigger_threshold"), "2", ["NaN"] },
        { new PartId("bumper"), new("strength"), "12", ["NaN"] },
        { WeightTests.Weight, new("mass"), "6.5", ["NaN", "Infinity", "-Infinity", "heavy", ""] },
        { new PartId("battery"), new("capacity"), "900", ["NaN"] },
        { new PartId("battery"), new("power_limit"), "90", ["NaN"] },
        { new PartId("battery"), new("initial_charge"), "0.5", ["NaN"] },
        { new PartId("spring"), new("stiffness"), "500", ["119", "1201", "NaN"] },
        { new PartId("spring"), new("damping"), "1", ["-0.1", "8.1", "NaN"] },
        { new PartId("spring"), new("initial_compression"), "0.1", ["-0.01", "0.21", "NaN"] },
        { new PartId("ramp"), new("length"), "1.234567", ["0.1", "4.5", "NaN"] }
    };

    [Theory]
    [MemberData(nameof(ParameterUndoCases))]
    public void RejectedAndUnchangedParameterSubmissionsPreserveThePreviousRealUndo(
        PartId part, ParameterId parameter, string acceptedText, string[] rejectedTexts)
    {
        var (scene, client) = BenchScene(part, PlacementAnswer.Applied);
        try
        {
            var empty = scene.World.Construction;
            Assert.Empty(ClickBench(scene));
            var placed = scene.World.Construction;
            void Press(string label) => Assert.Single(Descendants<Button>(Choices(scene)),
                button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            void SubmitWithoutEdit()
            {
                var before = scene.World.Construction;
                var commands = client.EditCount;
                foreach (var text in rejectedTexts)
                {
                    Press("Configure");
                    Assert.Single(Descendants<LineEdit>(Choices(scene)), field => field.Name == parameter.Value).Text = text;
                    Press("Apply parameters");
                    Assert.Equal(before, scene.World.Construction);
                    Assert.Equal(commands, client.EditCount);
                    Press("Cancel");
                }
                Press("Configure");
                Press("Apply parameters"); // Unchanged values must not add an Undo entry either.
                Assert.Equal(before, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
            }
            SubmitWithoutEdit();
            Press("Configure");
            Assert.Single(Descendants<LineEdit>(Choices(scene)), field => field.Name == parameter.Value).Text = acceptedText;
            Press("Apply parameters");
            Assert.NotEqual(placed.Instances, scene.World.Construction.Instances);
            SubmitWithoutEdit();
            Assert.Empty(Undo(scene));
            Assert.Equal(placed.Instances, scene.World.Construction.Instances);
            Assert.Equal(placed.Connections, scene.World.Construction.Connections);
            Assert.Empty(Undo(scene));
            Assert.Equal(empty.Instances, scene.World.Construction.Instances);
            Assert.Equal(empty.Connections, scene.World.Construction.Connections);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // An edit's observable Undo result, then reapply the admitted parameters for the next scenario.
    private static void AssertParameterUndo(Workshop scene, ref WorkshopConstruction prior)
    {
        var edited = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
        Assert.Empty(Undo(scene));
        Assert.Equal(prior.Instances, scene.World.Construction.Instances);
        Assert.Equal(prior.Connections, scene.World.Construction.Connections);
        Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
        Assert.Empty(Apply(scene, edited.Id, edited.Parameters));
        Assert.Equal(edited, Assert.Single(scene.World.Construction.Instances));
        prior = scene.World.Construction;
    }

    private static Label StatusLabel(Workshop scene) =>
        Assert.Single(Descendants<Label>(scene), label => label.Name == "WorkshopStatus");
    private static string Status(Workshop scene) => StatusLabel(scene).Text;
    private static string VisibleStatus(Workshop scene)
    {
        var status = StatusLabel(scene);
        Assert.True(status.IsVisibleInTree());
        return status.Text;
    }
    private static Button ActionButton(Workshop scene, string label) =>
        Assert.Single(Descendants<Button>(scene), button => button.HasMeta("action_label") &&
            button.GetMeta("action_label").AsString() == label);
    private static void Action(Workshop scene, string label) =>
        ActionButton(scene, label).EmitSignal(Button.SignalName.Pressed);
    private sealed class MemoryStore : IWorkshopSaveStore
    {
        public byte[] Bytes { get; set; } = [];
        public Task? SaveReady { get; set; }
        public Task? LoadReady { get; set; }

        public async Task Save(byte[] bytes)
        {
            await (SaveReady ?? Task.CompletedTask);
            Bytes = bytes;
        }

        public async Task<string> Load(int expectedBytes)
        {
            await (LoadReady ?? Task.CompletedTask);
            return Convert.ToBase64String(Bytes);
        }
    }

    private sealed record EditorOperation(Task Completion, ExceptionDispatchInfo? InvocationFailure = null, bool HandlerStarted = false)
    {
        public TaskStatus? RetirementStatus { get; set; }
    }

    private static EditorOperation ObserveEditorCompletion(Action invoke)
    {
        var previous = SynchronizationContext.Current;
        var observer = new EditorCompletion(previous);
        var invocation = new EscapeRecorder();
        SynchronizationContext.SetSynchronizationContext(observer);
        try { invocation.Post(_ => invoke(), null); }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
            observer.Finish();
        }
        if (invocation.Escaped.SingleOrDefault() is { } error)
            return new(observer.Completed, ExceptionDispatchInfo.Capture(error), observer.Started);
        Assert.True(observer.Started, "The editor action did not invoke its asynchronous handler.");
        return new(observer.Completed, HandlerStarted: observer.Started);
    }

    private static readonly TimeSpan EditorDeadline = TimeSpan.FromSeconds(5);

    private static Task WaitForEditorSettlement(Task operation) =>
        operation.WaitAsync(EditorDeadline, TestContext.Current.CancellationToken);

    private static async Task SettleEditor(Func<EditorOperation> invoke, Action? release = null,
        Func<Task, Task>? checkHeld = null)
    {
        EditorOperation? editor = null;
        try
        {
            try
            {
                editor = invoke();
                if (checkHeld is not null) await checkHeld(editor.Completion);
            }
            finally { release?.Invoke(); }
            await WaitForEditorSettlement(editor.Completion);
            editor.InvocationFailure?.Throw();
        }
        finally
        {
            // Own the callback until it retires or the cleanup window ends, even if the test is canceled.
            // Settlement here must preserve the original invocation, assertion, or cancellation failure.
            if (editor is not null)
            {
                var retirement = editor.Completion.WaitAsync(EditorDeadline);
                await retirement.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                editor.RetirementStatus = retirement.Status;
            }
        }
    }

    private sealed class EditorCompletion(SynchronizationContext? dispatch) : SynchronizationContext
    {
        private readonly EscapeRecorder _errors = new();
        private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        // Count the invocation, its async operations and forwarded callbacks through their actual execution.
        private int _pending = 1;
        public bool Started { get; private set; }
        public Task Completed => _completed.Task;

        public override void OperationStarted()
        {
            Started = true;
            Interlocked.Increment(ref _pending);
        }

        public override void OperationCompleted() => Finish();

        public override void Post(SendOrPostCallback callback, object? state)
        {
            Interlocked.Increment(ref _pending);
            if (dispatch is null) Run(state);
            else dispatch.Post(Run, state);

            void Run(object? value)
            {
                _errors.Post(callback, value);
                Finish();
            }
        }

        public void Finish()
        {
            if (Interlocked.Decrement(ref _pending) != 0) return;
            if (_errors.Escaped.Count == 0) _completed.TrySetResult();
            else _completed.TrySetException(_errors.Escaped);
        }
    }

    private sealed class EscapeRecorder : SynchronizationContext
    {
        public List<Exception> Escaped { get; } = [];

        public override void Post(SendOrPostCallback callback, object? state)
        {
            try { callback(state); }
            catch (Exception escaped)
            {
                lock (Escaped) Escaped.Add(escaped);
            }
        }
    }

    private static async Task HoldNativeEditorAcknowledgement(WorkshopActivationAnimationTests.NativeClient transport,
        Func<EditorOperation> invoke, Action checkHeld)
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.BeforeTerminalIngress = _ =>
        {
            arrived.TrySetResult();
            return release.Task;
        };
        await SettleEditor(invoke, release: () =>
        {
            transport.BeforeTerminalIngress = null;
            release.TrySetResult();
        }, checkHeld: async editor =>
        {
            await WaitForEditorSettlement(Task.WhenAny(editor, arrived.Task));
            if (editor.IsCompleted)
            {
                await editor;
                Assert.Fail(arrived.Task.IsCompletedSuccessfully
                    ? "The editor completed while its terminal acknowledgement was held."
                    : "The editor completed before the expected held command reached terminal ingress.");
            }
            checkHeld();
        });
    }

    private void Release(Workshop scene)
    {
        scene.Free();
        godot.Engine.Iteration();
    }

    [Fact]
    public void PuzzleSelectionReservesIdentityBeforeSubmittingOrChangingUndo()
    {
        var id = new PuzzleId("first_principles");
        var count = (ulong)PuzzleCatalogue.Definition(id).Placements.Length;
        var exhausted = new GpuBodyId(ulong.MaxValue - count + 1);
        var store = new MemoryStore();
        var (scene, client) = BenchScene(new PartId("ramp"), PlacementAnswer.Applied, store);
        try
        {
            store.Bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(scene.World.Construction, exhausted));
            Action(scene, "Load");
            var before = scene.World.Construction;
            var commands = client.EditCount;
            var picker = Assert.Single(Descendants<OptionButton>(scene),
                node => node.Name == WorkshopUiControlBoundary.NodeName(WorkshopUiControl.LevelPicker));
            var index = Enumerable.Range(0, picker.ItemCount).Single(i => picker.GetItemText(i) == PuzzleCatalogue.Presentation(id).Title);
            picker.EmitSignal(OptionButton.SignalName.ItemSelected, index);
            Assert.Equal(before, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Assert.Equal("Puzzle identities are exhausted.", Status(scene));
            Assert.Empty(Undo(scene));
            Assert.Equal(commands, client.EditCount);
            Action(scene, "Save");
            Assert.Equal(exhausted, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, store.Bytes).NextBodyId);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Fact]
    public void UndeliveredPartsCannotBeSelectedFromTheActualPalette()
    {
        var (scene, client) = BenchScene(new PartId("ramp"), PlacementAnswer.Applied);
        try
        {
            var buttons = Descendants<Button>(scene).Where(button => button.HasMeta("part_kind")).ToArray();
            var expected = TestBundle.Packages.OrderBy(package => package.Declaration.Metadata.Category)
                .ThenBy(package => package.Declaration.Metadata.PaletteOrder).Select(package => package.Declaration.Metadata.Id);
            Assert.Equal(expected, buttons.Select(button => button.GetMeta("part_kind").AsString()));
            foreach (var part in new PartId[] { new("unregistered_payload"), new("unregistered_shape") })
                Assert.DoesNotContain(buttons, button => button.GetMeta("part_kind").AsString() == part.Value);
            Assert.Empty(client.Commands);
            Assert.Empty(scene.World.Construction.Instances);
            Assert.Empty(ClickBench(scene));
            Assert.Equal(new PartId("ramp"), Assert.Single(scene.World.Construction.Instances).PartId);
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Construction.Instances);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Fact]
    public void ClickingTheBenchWithAPalettePartWaitsForAdmissionAndUndoRestoresItsConstruction()
    {
        var (scene, client) = BenchScene(new PartId("ramp"));
        try
        {
            var before = scene.World.Construction;
            Assert.Empty(ClickBench(scene));
            var command = Assert.Single(client.Commands);
            Assert.Equal(WorkshopCommandKind.Construct, command.Kind);
            Assert.Equal(new PartId("ramp"), Assert.Single(Assert.NotNull(command.Construction).Instances).PartId);
            Assert.Equal(before, scene.World.Construction);
            Assert.Empty(Undo(scene));
            Assert.Single(client.Commands);
            client.Complete();
            Assert.Equal(new PartId("ramp"), Assert.Single(scene.World.Construction.Instances).PartId);
            client.Answer = PlacementAnswer.Applied;
            Assert.Empty(Undo(scene));
            Assert.Equal(before.Instances, scene.World.Construction.Instances);
            var commands = client.EditCount;
            Assert.Empty(Undo(scene));
            Assert.Equal(commands, client.EditCount);
        }
        finally { Release(scene); }
    }

    [Fact]
    public void RemovingTheSceneDuringAdmissionRetiresItsPresentationWithoutEscaping()
    {
        var (scene, client) = BenchScene(new PartId("ramp"));
        try
        {
            Assert.Empty(ClickBench(scene));
            godot.Tree.Root.RemoveChild(scene);
            client.Complete();
            Assert.Empty(godot.Errors.Drain());
            Assert.Single(client.Commands);
        }
        finally { Release(scene); }
        var (fresh, _) = BenchScene(new PartId("ramp"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(fresh));
            Assert.Equal(new PartId("ramp"), Assert.Single(fresh.World.Construction.Instances).PartId);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(fresh); }
    }

    [Fact]
    public async Task FreedWorkshopReleasesOnlyItsDetachedHeldConstructCandidates()
    {
        var id = new PartId("ramp");
        var (scene, client) = BenchScene(id, PlacementAnswer.Applied);
        var freed = false;
        Task<WorkshopCompletion>? pending = null;
        using var roots = new PackedRootObservation();
        try
        {
            roots.Install(scene, id);
            Assert.Empty(ClickBench(scene));
            var incumbent = Assert.Single(scene.World.Parts);
            var prior = scene.World.Construction;
            var left = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(91), -4f, 3f, 0f, 0f, 0f, 0f, 1f);
            var right = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(92), 4f, 3f, 0f, 0f, 0f, 0f, 1f);
            var proposed = prior with { Instances = new(Assert.Single(prior.Instances), left, right) };
            client.HoldNextCompletion = true;
            pending = scene.World.ReplaceConstruction(proposed);
            Assert.False(pending.IsCompleted);
            Assert.Same(incumbent, Assert.Single(scene.World.Parts));

            var candidates = roots.Detached();
            Assert.Equal(new[] { left.Id, right.Id }, candidates.Select(part => part.AuthoredId).OrderBy(id => id.Value));
            scene.Free();
            freed = true;
            Assert.False(GodotObject.IsInstanceValid(incumbent));
            Assert.All(candidates, part => Assert.True(GodotObject.IsInstanceValid(part)));

            client.Complete();
            var settled = await pending;
            Assert.False(settled.Applicable);
            Assert.Equal(WorkshopCommandOutcome.Applied, settled.Result.Outcome);
            Assert.All(candidates, part => Assert.False(GodotObject.IsInstanceValid(part)));
            Assert.Empty(godot.Errors.Drain());
        }
        finally
        {
            if (!freed) Release(scene);
            if (pending is { IsCompleted: false }) { client.Complete(); await pending; }
        }
    }

    [Fact]
    public async Task LaterConstructStageRefusalReleasesFreshPackedNodes()
    {
        var ramp = new PartId("ramp");
        var spring = new PartId("spring");
        var key = new ParameterId("initial_compression");
        var (scene, client) = BenchScene(ramp, PlacementAnswer.Applied);
        using var roots = new PackedRootObservation();
        try
        {
            var original = scene.World.Registry.Physics.Single(entry => entry.Metadata.Id == spring.Value);
            var (entry, _) = JointSpanFixture(original, InstalledSpanJoint.SpringboardSlider, key, 3e-40f);
            InstallSpanEntry(scene, entry);
            roots.Install(scene, ramp);
            roots.Install(scene, spring);
            using var scope = DeclaredPhysics.Scoped([entry]);
            Assert.Empty(ClickBench(scene));
            var incumbent = Assert.Single(scene.World.Parts);
            var before = scene.World.Construction;
            (GpuBodyId Id, MachinePart Node)[] duringStaging = [];
            client.NativePreparationFinished = () => duringStaging = roots.Detached().Select(part => (part.AuthoredId, part)).ToArray();
            var fresh = WorkshopInput.Generic(RuntimeTestServices.Bundle, ramp, new(91), -4f, 3f, 0f, 0f, 0f, 0f, 1f);
            var values = new InstanceParameterCollection(InstanceParameterCollection.Defaults(spring).Select(pair =>
                pair.Key == key ? KeyValuePair.Create(key, .15f) : pair));
            var invalid = WorkshopInput.Generic(RuntimeTestServices.Bundle, spring, new(92), 4f, 3f, 0f, 0f, 0f, 0f, 1f, values);

            var refused = await scene.World.ReplaceConstruction(before with { Instances = new(Assert.Single(before.Instances), fresh, invalid) });
            Assert.True(refused.Applicable);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.InvalidConstruction), refused.Result);
            Assert.Equal(new[] { fresh.Id, invalid.Id }, duringStaging.Select(part => part.Id).OrderBy(id => id.Value));
            Assert.All(duringStaging, part => Assert.False(GodotObject.IsInstanceValid(part.Node)));
            Assert.Equal(1, client.EditCount);
            Assert.Equal(before, scene.World.Construction);
            Assert.Same(incumbent, Assert.Single(scene.World.Parts));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    private sealed class PackedRootObservation : IDisposable
    {
        private static readonly StringName ParentedArt = "parented_art";
        private readonly string _key = "S6cPackedRoot" + Guid.NewGuid().ToString("N");
        private readonly GodotObject _nativeObserver = new();
        private readonly HashSet<MachinePart> _observed = [];

        public PackedRootObservation()
        {
            _nativeObserver.AddUserSignal(ParentedArt);
            _nativeObserver.Connect(ParentedArt, Callable.From(() =>
            {
                if (_nativeObserver.GetMeta("parent").AsGodotObject() is MachinePart part) _observed.Add(part);
            }));
            Engine.RegisterSingleton(_key, _nativeObserver);
        }

        public void Install(Workshop workshop, PartId id)
        {
            // Instrument the test's private packed resource after normal script-free catalogue admission.
            var admitted = workshop.World.Registry.Definitions[id].Scene!;
            var artwork = admitted.Instantiate<Node3D>();
            using var script = new GDScript { SourceCode = $$"""
                extends Node
                func _notification(what: int) -> void:
                    if what == NOTIFICATION_PARENTED and Engine.has_singleton("{{_key}}"):
                        var observer: Object = Engine.get_singleton("{{_key}}")
                        observer.set_meta("parent", get_parent())
                        observer.emit_signal("parented_art")
                """ };
            try
            {
                Assert.Equal(Error.Ok, script.Reload());
                var marker = new Node { Name = "RootLifetimeProbe" };
                marker.SetScript(script);
                artwork.AddChild(marker);
                marker.Owner = artwork;
                Assert.Equal(Error.Ok, admitted.Pack(artwork));
            }
            finally { artwork.Free(); }
        }

        public MachinePart[] Detached() => _observed.Where(part =>
            GodotObject.IsInstanceValid(part) && part.GetParent() is null).ToArray();

        public void Dispose()
        {
            Engine.UnregisterSingleton(_key);
            _nativeObserver.Free();
            _nativeObserver.Dispose();
        }
    }

    public enum ActiveSelectedPreview { Slide, Lift, GizmoMove, GizmoRotate, GizmoResize }

    [Theory]
    [InlineData(ActiveSelectedPreview.Slide, false)]
    [InlineData(ActiveSelectedPreview.Slide, true)]
    [InlineData(ActiveSelectedPreview.Lift, false)]
    [InlineData(ActiveSelectedPreview.Lift, true)]
    [InlineData(ActiveSelectedPreview.GizmoMove, false)]
    [InlineData(ActiveSelectedPreview.GizmoRotate, true)]
    public async Task KeyboardUndoOrDeleteCancelsOwnedPointerPreviewBeforeHeldRefusal(ActiveSelectedPreview gesture, bool delete)
    {
        var board = new PartId("spring");
        var ramp = new PartId("ramp");
        var (scene, client) = BenchScene(board, PlacementAnswer.Applied);
        try
        {
            var entry = InstallOffsetBoard(scene);
            using var scope = DeclaredPhysics.Scoped([entry]);
            await scene.PlaceAsync(board, new(new(-2f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None));
            var boardOnly = scene.World.Construction;
            await scene.PlaceAsync(ramp, new(new(3f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None));
            var previous = scene.World.Construction;
            var (part, child, span) = PresentOffsetBoard(scene, client, entry);
            var art = (part.Transform, child.Transform, span.Transform);
            var requests = client.EditCount;
            Assert.Empty(Select(scene, part));
            BeginSelectedLift(scene);
            Assert.Empty(Cancel(scene)); // Escape while the lift has no displacement.
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(art, (part.Transform, child.Transform, span.Transform));
            Assert.Equal(requests, client.EditCount);

            var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
            if (gesture is ActiveSelectedPreview.GizmoMove or ActiveSelectedPreview.GizmoRotate)
            {
                DragSelectedPreview(scene, part, gesture);
                Assert.True(gizmo.Dragging);
                using (var escape = new InputEventKey { Keycode = Key.Escape, Pressed = true })
                    scene._Input(escape);
                Assert.False(gizmo.Dragging);
                Assert.Empty(EndGesture(scene, false));
                Assert.Equal(art, (part.Transform, child.Transform, span.Transform));
                Assert.Equal(requests, client.EditCount);
            }
            DragSelectedPreview(scene, part, gesture);

            client.Answer = PlacementAnswer.Rejected;
            client.HoldNextCompletion = true;
            Interrupt();
            Assert.True(client.HasHeldCompletion);
            Assert.Equal(requests + 1, client.EditCount);
            var proposal = Assert.IsType<WorkshopConstruction>(client.Commands[^1].Construction);
            Assert.Equal(WorkshopSimulationPhase.Admitting, scene.World.WorkshopPhase);
            Assert.Equal(delete ? ramp : board, Assert.Single(proposal.Instances).PartId);
            Assert.Equal(previous, scene.World.Construction);
            Assert.Equal(art, (part.Transform, child.Transform, span.Transform));
            Assert.False(gizmo.Dragging);
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(requests + 1, client.EditCount);
            client.Complete();
            Assert.Equal("Placement rejected: InvalidConstruction", VisibleStatus(scene));
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.Equal(previous, scene.World.Construction);
            Assert.Equal(art, (part.Transform, child.Transform, span.Transform));

            client.Answer = PlacementAnswer.Applied;
            if (delete) Assert.Empty(Select(scene, part));
            Interrupt();
            Assert.Equal(requests + 2, client.EditCount);
            Assert.Equal(delete ? ramp : board, Assert.Single(scene.World.Parts).PartId);
            if (delete)
            {
                Assert.Empty(Undo(scene));
                Assert.Equal(previous.Instances, scene.World.Construction.Instances);
                Assert.Empty(Undo(scene));
            }
            Assert.Equal(boardOnly.Instances, scene.World.Construction.Instances);
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Parts);
            Assert.Empty(godot.Errors.Drain());

            void Interrupt()
            {
                Assert.IsNotType<LineEdit>(scene.GetViewport().GuiGetFocusOwner());
                var meta = gesture == ActiveSelectedPreview.GizmoMove;
                var keycode = delete ? (gesture == ActiveSelectedPreview.GizmoRotate ? Key.Backspace : Key.Delete) : Key.Z;
                PressKey(scene, keycode, control: !delete && !meta, meta: meta);
            }
        }
        finally
        {
            if (client.HasHeldCompletion) client.Complete();
            Release(scene);
        }
    }

    [Fact]
    public async Task ReleasedSlideRestoresCommittedArtOnProposalErrorAndHeldRefusal()
    {
        var id = new PartId("spring");
        var (scene, client) = BenchScene(id, PlacementAnswer.Applied);
        try
        {
            var entry = InstallOffsetBoard(scene);
            using var scope = DeclaredPhysics.Scoped([entry]);
            await scene.PlaceAsync(id, new(new(-2f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None));
            var (part, child, span) = PresentOffsetBoard(scene, client, entry);
            var before = scene.World.Construction;
            var authority = scene.World.WorkshopRead.Revision;
            var art = (part.Transform, child.Transform, span.Transform);
            var requests = client.EditCount;

            Slide();
            Assert.Empty(Cancel(scene));
            Assert.Empty(EndGesture(scene, false));
            CheckIncumbent();
            Assert.Equal(requests, client.EditCount);

            Slide();
            // The pointer normally clamps this coordinate. Inject a noncanonical final preview at the proposal boundary.
            part.Position = new(65f, part.Position.Y, part.Position.Z);
            Assert.Empty(EndGesture(scene, false));
            CheckIncumbent();
            Assert.Equal(requests, client.EditCount);
            var fault = Assert.IsType<WorkshopFaultDiagnostic>(Assert.Single(scene.Diagnostics.Snapshot()));
            Assert.Equal(FaultSite.UiHandler, fault.Site);
            Assert.Contains("metres", fault.Detail, StringComparison.Ordinal);
            Assert.Contains("ArgumentOutOfRangeException", VisibleStatus(scene), StringComparison.Ordinal);

            HoldRelease(PlacementAnswer.Rejected);
            client.Complete();
            CheckIncumbent();
            Assert.Equal(requests + 1, client.EditCount);
            Assert.Equal("Placement rejected: InvalidConstruction", VisibleStatus(scene));

            var requested = HoldRelease(PlacementAnswer.Applied);
            client.Complete();
            Assert.Equal(requests + 2, client.EditCount);
            Assert.InRange(part.Position.DistanceTo(requested), 0f, .025f);
            Assert.Empty(Undo(scene));
            Assert.Equal(before.Instances, scene.World.Construction.Instances);
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Parts);
            Assert.Equal(requests + 4, client.EditCount);
            Assert.Empty(godot.Errors.Drain());

            void Slide() => DragSelectedPreview(scene, part, ActiveSelectedPreview.Slide);

            void CheckIncumbent()
            {
                Assert.Equal(before, scene.World.Construction);
                Assert.Equal(authority, scene.World.WorkshopRead.Revision);
                Assert.Equal(art, (part.Transform, child.Transform, span.Transform));
            }

            Vector3 HoldRelease(PlacementAnswer answer)
            {
                Slide();
                var moved = part.Position;
                client.Answer = answer;
                client.HoldNextCompletion = true;
                Assert.Empty(EndGesture(scene, false));
                Assert.True(client.HasHeldCompletion);
                Assert.Equal(WorkshopSimulationPhase.Admitting, scene.World.WorkshopPhase);
                CheckIncumbent();
                var candidate = Assert.IsType<WorkshopConstruction>(client.Commands[^1].Construction);
                var placed = Assert.Single(candidate.Instances);
                Assert.Equal(part.AuthoredId, placed.Id);
                // The existing 2.5 cm slide allowance distinguishes the moved axis and docking clearance.
                Assert.InRange(AuthoredPosition(placed).DistanceTo(moved), 0f, .025f);
                return moved;
            }
        }
        finally
        {
            if (client.HasHeldCompletion) client.Complete();
            Release(scene);
        }
    }

    [Fact]
    public void UndoWithEmptyLoadedHistoryCancelsActiveSlide()
    {
        var id = new PartId("spring");
        var store = new MemoryStore();
        var (scene, client) = BenchScene(id, PlacementAnswer.Applied, store);
        try
        {
            var entry = InstallOffsetBoard(scene);
            using var scope = DeclaredPhysics.Scoped([entry]);
            var placed = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(1), -2f, 3f, 0f, 0f, 0f, 0f, 1f);
            store.Bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
                new(new(new(2), WorkshopCadenceSettings.Default(), new(placed)), new(2)));
            Action(scene, "Load");
            Assert.Equal("Construction loaded. Ready to run.", VisibleStatus(scene));
            var (part, child, span) = PresentOffsetBoard(scene, client, entry);
            var art = (part.Transform, child.Transform, span.Transform);
            var immutable = scene.World.Construction;
            var requests = client.EditCount;

            DragSelectedPreview(scene, part, ActiveSelectedPreview.Slide);
            PressKey(scene, Key.Z, meta: true);
            Assert.Equal(art, (part.Transform, child.Transform, span.Transform));
            Assert.Equal(requests, client.EditCount);
            Assert.Empty(EndGesture(scene, false));
            PressKey(scene, Key.Escape);
            Assert.Equal(requests, client.EditCount);
            Assert.Equal(immutable, scene.World.Construction);
            Assert.Equal(art, (part.Transform, child.Transform, span.Transform));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // ENGINE-CAPABILITY-INSTANCES Q8: the Load button refuses a stored save whose inventory rows differ from its catalogue's (wall × 2
    // against the catalogue's wall × 1). Nothing reaches the authority and the bench keeps its construction; the same lesson with
    // its catalogue's rows then loads through the same button.
    [Fact]
    public void ALoadWhoseInventoryDiffersFromItsCatalogueIsRefusedAndLeavesTheBenchUnchanged()
    {
        var store = new MemoryStore();
        var (scene, client) = BenchScene(PuzzleInventoryTests.Ramp, PlacementAnswer.Applied, store);
        try
        {
            using var catalogue = PuzzleCatalogue.Scoped(PuzzleInventoryTests.TwoRowCatalogue());
            var lesson = PuzzleInventoryTests.Create(revision: 2);
            var prior = scene.World.Construction;
            var requests = client.EditCount;
            store.Bytes = SaveFixture.Forged(lesson with { Puzzle = lesson.Puzzle with { Inventory = new([new(PuzzleInventoryTests.Ramp, 2),
                new(PuzzleInventoryTests.Wall, 2)]) } }, 5000);
            Action(scene, "Load");
            Assert.Equal("Load rejected; construction unchanged. Authored puzzle settings changed.", VisibleStatus(scene));
            Assert.Equal(prior, scene.World.Construction);
            Assert.Equal(requests, client.EditCount);

            store.Bytes = SaveFixture.Forged(lesson, 5000);
            Action(scene, "Load");
            Assert.Equal("Construction loaded. Ready to run.", VisibleStatus(scene));
            Assert.Equal(lesson.Puzzle.Inventory, scene.World.Construction.Puzzle.Inventory);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Theory]
    [InlineData(ActiveSelectedPreview.Slide, Key.Pageup, .5f)]
    [InlineData(ActiveSelectedPreview.Lift, Key.Pagedown, -.5f)]
    [InlineData(ActiveSelectedPreview.GizmoMove, Key.Pageup, .5f)]
    [InlineData(ActiveSelectedPreview.GizmoRotate, Key.Pagedown, -.5f)]
    [InlineData(ActiveSelectedPreview.GizmoResize, Key.Pageup, .5f)]
    [InlineData(ActiveSelectedPreview.GizmoResize, Key.Pagedown, -.5f)]
    public Task DepthShortcutStartsFromUnpreviewedPose(ActiveSelectedPreview gesture, Key key, float depth) =>
        ExerciseOverlappingPoseEdit(gesture, scene => PressKey(scene, key), new(0f, 0f, depth), Basis.Identity);

    public enum StandalonePoseButton { Turn, Layer, Lift }

    [Theory]
    [InlineData(StandalonePoseButton.Turn)]
    [InlineData(StandalonePoseButton.Layer)]
    [InlineData(StandalonePoseButton.Lift)]
    public Task SelectedPoseButtonStartsFromUnpreviewedPose(StandalonePoseButton button) => button switch
    {
        StandalonePoseButton.Turn => ExerciseOverlappingPoseEdit(ActiveSelectedPreview.Lift,
            scene => Action(scene, "Turn 90°"), Vector3.Zero, new(Vector3.Back, Vector3.Up, Vector3.Left)),
        StandalonePoseButton.Layer => ExerciseOverlappingPoseEdit(ActiveSelectedPreview.Slide, MoveToLayer, Vector3.Back, Basis.Identity),
        StandalonePoseButton.Lift => ExerciseOverlappingPoseEdit(ActiveSelectedPreview.Slide,
            scene => Action(scene, "↑"), Vector3.Up * .5f, Basis.Identity),
        _ => throw new ArgumentOutOfRangeException(nameof(button))
    };

    private static void MoveToLayer(Workshop scene)
    {
        Assert.Single(Descendants<SpinBox>(scene), field => field.Name == "LayerDepth").Value = 1f;
        Action(scene, "Move selected here");
    }

    private async Task ExerciseOverlappingPoseEdit(ActiveSelectedPreview gesture, Action<Workshop> edit, Vector3 delta, Basis rotation)
    {
        var id = new PartId("spring");
        var (scene, client) = BenchScene(id, PlacementAnswer.Applied);
        try
        {
            var entry = gesture == ActiveSelectedPreview.GizmoResize ? InstallResizableOffsetBoard(scene) : InstallOffsetBoard(scene);
            using var scope = DeclaredPhysics.Scoped([entry]);
            await scene.PlaceAsync(id, new(new(-2f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None));
            var (part, child, span) = PresentOffsetBoard(scene, client, entry);
            var art = (Root: part.Transform, Child: child.Transform, Span: span.Transform, part.Dimensions);
            var initial = scene.World.Construction;
            var authority = scene.World.WorkshopRead.Revision;
            var expected = art.Root.Origin + delta;
            var requests = client.EditCount;

            HoldEdit(PlacementAnswer.Rejected, requests + 1);
            client.Complete();
            Assert.Equal("Placement rejected: InvalidConstruction", VisibleStatus(scene));
            Assert.Equal(initial, scene.World.Construction);
            Assert.Equal(art, (part.Transform, child.Transform, span.Transform, part.Dimensions));

            HoldEdit(PlacementAnswer.Applied, requests + 2);
            client.Complete();
            CheckPose(part.Transform);
            Assert.Empty(Undo(scene));
            Assert.Equal(initial.Instances, scene.World.Construction.Instances);
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Parts);
            Assert.Equal(requests + 4, client.EditCount);
            Assert.Empty(godot.Errors.Drain());

            void HoldEdit(PlacementAnswer answer, int requested)
            {
                DragSelectedPreview(scene, part, gesture);
                client.Answer = answer;
                client.HoldNextCompletion = true;
                edit(scene);
                Assert.True(client.HasHeldCompletion);
                Assert.Equal(requested, client.EditCount);
                Assert.Equal(WorkshopSimulationPhase.Admitting, scene.World.WorkshopPhase);
                var proposed = Assert.Single(Assert.IsType<WorkshopConstruction>(client.Commands[^1].Construction).Instances);
                var q = proposed.Rotation;
                CheckPose(new(new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)), AuthoredPosition(proposed)));
                if (gesture == ActiveSelectedPreview.GizmoResize)
                    Assert.Equal(1f, Assert.IsType<WorkshopGenericInstance>(proposed).Parameters[new(BoardWidth)]);
                PressKey(scene, Key.Escape);
                Assert.Empty(EndGesture(scene, false));
                Assert.Equal(requested, client.EditCount);
                Assert.Equal(authority, scene.World.WorkshopRead.Revision);
                Assert.Equal(initial, scene.World.Construction);
                Assert.Equal(art, (part.Transform, child.Transform, span.Transform, part.Dimensions));
            }

            void CheckPose(Transform3D pose)
            {
                // Millimetre-scale root and axis checks distinguish the one requested edit from the aborted preview.
                Assert.InRange(pose.Origin.DistanceTo(expected), 0f, .001f);
                Assert.InRange(pose.Basis.X.DistanceTo(rotation.X), 0f, .001f);
                Assert.InRange(pose.Basis.Y.DistanceTo(rotation.Y), 0f, .001f);
            }
        }
        finally
        {
            if (client.HasHeldCompletion) client.Complete();
            Release(scene);
        }
    }

    private static Vector3 AuthoredPosition(IWorkshopInstance instance) =>
        new((instance.Cell.X + instance.Local.X) / 16f, (instance.Cell.Y + instance.Local.Y) / 16f, (instance.Cell.Z + instance.Local.Z) / 16f);

    private static void PressKey(Workshop scene, Key code, bool control = false, bool meta = false)
    {
        using var key = new InputEventKey { Keycode = code, CtrlPressed = control, MetaPressed = meta, Pressed = true };
        Assert.Empty(Input(scene, key));
    }

    private static void BeginSelectedLift(Workshop scene)
    {
        using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true };
        ActionButton(scene, "↕ Lift").EmitSignal(Control.SignalName.GuiInput, press);
    }

    private static void DragSelectedPreview(Workshop scene, MachinePart part, ActiveSelectedPreview gesture)
    {
        Assert.Empty(Select(scene, part));
        var camera = Assert.Single(Descendants<Camera3D>(scene));
        var start = part.Transform;
        switch (gesture)
        {
            case ActiveSelectedPreview.Slide:
                using (var motion = new InputEventMouseMotion { Position = camera.UnprojectPosition(part.GlobalPosition + Vector3.Right) })
                    Assert.Empty(Input(scene, motion));
                break;
            case ActiveSelectedPreview.Lift:
                BeginSelectedLift(scene);
                var rise = camera.UnprojectPosition(part.GlobalPosition + Vector3.Up) - camera.UnprojectPosition(part.GlobalPosition);
                using (var motion = new InputEventMouseMotion { Position = scene.GetViewport().GetMousePosition() + rise })
                    scene._Input(motion);
                break;
            case ActiveSelectedPreview.GizmoMove:
            case ActiveSelectedPreview.GizmoRotate:
                DragSelectedGizmo(scene, part, camera, gesture == ActiveSelectedPreview.GizmoMove);
                break;
            case ActiveSelectedPreview.GizmoResize:
                DragResizeX(scene, part, .25f);
                Assert.InRange(part.Dimensions.X, 1.47f, 1.53f);
                return;
        }

        if (gesture == ActiveSelectedPreview.GizmoRotate)
            Assert.True(part.Basis.X.DistanceTo(start.Basis.X) > .2f);
        else
            Assert.True(part.Position.DistanceTo(start.Origin) > .5f);
    }

    private static void DragSelectedGizmo(Workshop scene, MachinePart part, Camera3D camera, bool move, bool snap = false)
    {
        var centre = part.GlobalPosition;
        var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
        var originalCamera = camera.GlobalTransform;
        gizmo.SetMoveMode(move);
        try
        {
            if (!move)
            {
                camera.GlobalPosition = centre + Vector3.Up * 8f;
                camera.LookAt(centre, Vector3.Back);
            }
            gizmo.Follow(part, true, camera);
            var axis = move ? 0 : 1;
            var handle = gizmo.HandlePosition(axis);
            Assert.Empty(Click(scene, camera.UnprojectPosition(handle)));
            Assert.Equal(axis, gizmo.ActiveAxis);
            var end = move ? handle + Vector3.Right : centre + new Quaternion(Vector3.Up, .45f) * (handle - centre);
            using var motion = new InputEventMouseMotion { Position = camera.UnprojectPosition(end), ShiftPressed = snap };
            scene._Input(motion);
        }
        finally { camera.GlobalTransform = originalCamera; }
    }

    private const string BoardWidth = "preview_width";
    private const string BoardMesh = "Visual/Plate/Visual_Plate";

    private static BundleEntry OffsetBoard(Workshop scene)
    {
        var stock = scene.World.Registry.Physics.Single(entry => entry.Metadata.Id == "spring");
        var body = Assert.Single(stock.Presentation.Bodies) with { RestOffset = new(0f, .125f, 0f) };
        return stock with { Presentation = stock.Presentation with { Bodies = [body] } };
    }

    private static BundleEntry InstallOffsetBoard(Workshop scene)
    {
        var entry = OffsetBoard(scene);
        InstallSpanEntry(scene, entry);
        return entry;
    }

    private static BundleEntry InstallResizableOffsetBoard(Workshop scene, bool collapseAtEntry = false)
    {
        var stock = OffsetBoard(scene);
        if (collapseAtEntry)
        {
            var mechanical = stock.Mechanical!;
            var slider = Assert.Single(mechanical.Sliders);
            // Binary-exact .125 m compiled pose plus the .125 m authored offset coincides at .25 m.
            var baseFrame = slider.BaseFrame with { Position = new(0f, .125f, 0f) };
            var span = Assert.Single(stock.Presentation.Spans) with { MovingAnchor = default, FixedAnchor = new(0f, .25f, 0f) };
            stock = stock with
            {
                Mechanical = mechanical with { Sliders = [slider with { BaseFrame = baseFrame }] },
                Presentation = stock.Presentation with { Spans = [span] }
            };
        }
        var entry = stock with
        {
            Metadata = stock.Metadata with { Parameters = [.. stock.Metadata.Parameters,
                new(BoardWidth, ParameterUnit.Metre, ParameterKind.Real, .5f, 2.5f, 1f, [])] },
            Presentation = stock.Presentation with
            {
                ResizeAxes = PresentationAxes.X,
                Sizing = new(System.Numerics.Vector3.One, System.Numerics.Vector3.Zero,
                    new(stock.Presentation.PickRadius, 0f, 0f), [new(BoardWidth, PresentationAxes.X)]),
                Parameters = [new(BoardMesh, PresentationProperty.ScaleX, BoardWidth, 1f, 0f)]
            }
        };
        InstallSpanEntry(scene, entry);
        return entry;
    }

    private static (MachinePart Part, Node3D Child, Node3D Span) PresentOffsetBoard(Workshop scene, PlacementClient client, BundleEntry entry)
    {
        var part = Assert.Single(scene.World.Parts, candidate => candidate.PartId == new PartId("spring"));
        var child = part.GetNode<Node3D>(Assert.Single(entry.Presentation.Bodies).Node);
        var span = part.GetNode<Node3D>(Assert.Single(entry.Presentation.Spans).SpanNode);
        var authored = (Child: child.Position.Y, Span: span.Position.Y);
        PresentInstalledFrame(scene, client);
        // Plate drops 12.5 cm to its committed position and the matching midpoint drops half as much.
        Assert.InRange(MathF.Abs(authored.Child - child.Position.Y - .125f), 0f, .001f);
        Assert.InRange(MathF.Abs(authored.Span - span.Position.Y - .0625f), 0f, .001f);
        return (part, child, span);
    }

    private static void PresentInstalledFrame(Workshop scene, PlacementClient client)
    {
        var bodies = client.LastAcknowledgement.Read.Bodies;
        var samples = Enumerable.Range(0, bodies.Count).Select(index =>
        {
            var row = bodies[index];
            return new PresentedBody(row.Body.Id, row.Body.Cell, row.Body.Local, row.Rotation);
        }).ToArray();
        client.NextPresent = new(client.LastAcknowledgement.Read.Epoch, new(samples), default);
        scene.World._Process(0);
    }

    [Fact]
    public void AnUndoTransportFaultIsCaughtLoggedOnceAndShown()
    {
        var (scene, client) = BenchScene(new PartId("spring"), PlacementAnswer.Applied);
        try
        {
            var entry = InstallOffsetBoard(scene);
            using var scope = DeclaredPhysics.Scoped([entry]);
            Assert.Empty(ClickBench(scene));
            var accepted = scene.World.Construction;
            var (part, child, span) = PresentOffsetBoard(scene, client, entry);
            var art = (part.Transform, child.Transform, span.Transform);
            client.NextFailure = new InvalidOperationException("worker disconnected");
            Assert.Empty(Undo(scene));
            var diagnostic = Assert.IsType<WorkshopFaultDiagnostic>(Assert.Single(scene.Diagnostics.Snapshot()));
            Assert.Equal(FaultSite.UiHandler, diagnostic.Site);
            Assert.Equal(WorkshopFaultKind.Fault, diagnostic.Kind);
            Assert.Contains("worker disconnected", diagnostic.Detail, StringComparison.Ordinal);
            Assert.Contains("worker disconnected", Status(scene), StringComparison.Ordinal);
            Assert.Equal(art, (part.Transform, child.Transform, span.Transform));
            Assert.Empty(godot.Errors.Drain());
            Assert.Equal(accepted, scene.World.Construction);
        }
        finally { Release(scene); }
    }

    [Fact]
    public void ARefusedPlacementLeavesNoUndoAndKeepsItsIdentity()
    {
        var (scene, client) = BenchScene(new PartId("ramp"), PlacementAnswer.Rejected);
        try
        {
            Assert.Empty(ClickBench(scene));
            Assert.Single(client.Commands);
            Assert.StartsWith("Placement rejected: ", Status(scene), StringComparison.Ordinal);
            Assert.Empty(Undo(scene));
            Assert.Single(client.Commands);
            client.Answer = PlacementAnswer.Applied;
            Assert.Empty(ClickBench(scene));
            Assert.Equal(new GpuBodyId(1), Assert.Single(scene.World.Construction.Instances).Id);
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Construction.Instances);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Fact]
    public void GenericWallEditorUsesDeclaredFieldsAndRejectsInvalidOrDisallowedEditsAtomically()
    {
        var (scene, client) = BenchScene(new PartId("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var choices = Choices(scene);
            static IEnumerable<T> Nodes<T>(Node parent) where T : Node =>
                parent.GetChildren().SelectMany(child => new[] { child }.Concat(Nodes<Node>(child))).OfType<T>();
            void Press(string label) => Assert.Single(Nodes<Button>(choices), button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            Press("Configure");
            var fields = Nodes<LineEdit>(choices).ToDictionary(field => new ParameterId(field.Name.ToString()));
            Assert.Equal(new[] { new ParameterId("height"), new("thickness"), new("width") }, fields.Keys.Order());
            Assert.Contains(Nodes<Label>(choices), label => label.Text == "width (0.4–8 m)");
            Assert.Contains(Nodes<Label>(choices), label => label.Text == "height (0.4–6 m)");
            Assert.Contains(Nodes<Label>(choices), label => label.Text == "thickness (0.12–2 m)");
            var before = scene.World.Construction;
            var commands = client.EditCount;
            var undos = scene.World.Construction;
            fields[new("width")].Text = "0";
            Press("Apply parameters");
            Assert.Equal(before, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Assert.Equal(new Vector3(3, 2, .25f), part.Dimensions);
            fields[new("width")].Text = "NaN";
            Press("Apply parameters");
            Assert.Equal(before, scene.World.Construction);
            Press("Cancel");
            Assert.Equal(before, scene.World.Construction);
            Press("Configure");
            fields = Nodes<LineEdit>(choices).ToDictionary(field => new ParameterId(field.Name.ToString()));
            fields[new("width")].Text = "3.1234567";
            Press("Apply parameters");
            var current = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Assert.Equal(3.1234567f, current.Parameters[new("width")]);
            Assert.Equal(3.1234567f, part.Dimensions.X);
            AssertParameterUndo(scene, ref undos);
            var accepted = scene.World.Construction;
            commands = client.EditCount;
            foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
            {
                Phase(scene, phase);
                Assert.Empty(Apply(scene, current.Id, WallFixture.Maximum));
                Assert.Equal(accepted, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
            }
            Phase(scene, WorkshopSimulationPhase.Building);
            var locked = accepted with { Instances = new(current with { Locked = true }) };
            locked = Install(scene, locked);
            commands = client.EditCount;
            Assert.Empty(Apply(scene, current.Id, WallFixture.Maximum));
            Assert.Equal(locked, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Fact]
    public void GenericImpactEditorClampsOnlyDeclaredFiniteInputAndPreservesEditGuards()
    {
        var (scene, client) = BenchScene(new PartId("switch"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var choices = Choices(scene);
            static IEnumerable<T> Nodes<T>(Node parent) where T : Node =>
                parent.GetChildren().SelectMany(child => new[] { child }.Concat(Nodes<Node>(child))).OfType<T>();
            void Press(string label) => Assert.Single(Nodes<Button>(choices), button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            WorkshopGenericInstance Current() => Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            var key = new ParameterId("trigger_threshold");
            var initial = scene.World.Construction;
            var undo = scene.World.Construction;
            Press("Configure");
            Assert.Contains(Nodes<Label>(choices), label => label.Text == "trigger_threshold (0–64 m/s)");
            var field = Assert.Single(Nodes<LineEdit>(choices));
            Assert.Equal(key, new ParameterId(field.Name.ToString()));
            field.Text = "1.234567";
            Press("Cancel");
            Assert.Equal(initial, scene.World.Construction);
            foreach (var (text, expected) in new[] { ("-1", 0f), ("65", 64f), ("1.234567", 1.234567f) })
            {
                Press("Configure");
                Assert.Single(Nodes<LineEdit>(choices)).Text = text;
                Press("Apply parameters");
                Assert.Equal(expected, Current().Parameters[key]);
                AssertParameterUndo(scene, ref undo);
            }
            var accepted = scene.World.Construction;
            var commands = client.EditCount;
            Press("Configure");
            Assert.Single(Nodes<LineEdit>(choices)).Text = "NaN";
            Press("Apply parameters");
            Assert.Equal(accepted, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Press("Cancel");
            var values = new InstanceParameterCollection([new(key, 2f)]);
            foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
            {
                Phase(scene, phase);
                Assert.Empty(Apply(scene, Current().Id, values));
                Assert.Equal(accepted, scene.World.Construction);
            }
            Phase(scene, WorkshopSimulationPhase.Building);
            var locked = accepted with { Instances = new(Current() with { Locked = true }) };
            locked = Install(scene, locked);
            commands = client.EditCount;
            Assert.Empty(Apply(scene, Current().Id, values));
            Assert.Equal(locked, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // C-Lamp+Detector (9A.36/9A.37) and 9A.32: the Signal lamp, the Ball detector and the Domino placed through the drawer are their
    // packages' generic instances with no parameters, so selecting one offers no Configure panel (control: the Impact switch editor above offers one)
    // and the declared-parameter path refuses any value. A rotate and a move gesture each record one Undo, keep the generic
    // instance and are undone by one Undo. Running, Paused and a locked part refuse an edit and send nothing.
    [Theory]
    [InlineData("lamp")]
    [InlineData("ball_detector")]
    [InlineData("domino")]
    public void ZeroParameterSignalPartsArePlacedGenericWithoutAPanelAndEditAsOneUndoPerGesture(string id)
    {
        var kind = new PartId(id);
        var (scene, client) = BenchScene(kind, PlacementAnswer.Applied);
        try
        {
            WorkshopGenericInstance Current() => Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Assert.Empty(ClickBench(scene));
            Assert.Equal((kind, 0), (Current().PartId, Current().Parameters.Count));
            var choices = Choices(scene);
            static IEnumerable<T> Nodes<T>(Node parent) where T : Node =>
                parent.GetChildren().SelectMany(child => new[] { child }.Concat(Nodes<Node>(child))).OfType<T>();
            Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
            Assert.DoesNotContain(Nodes<Button>(choices), button => button.Text == "Configure");
            var placed = scene.World.Construction;
            var commands = client.EditCount;
            Assert.Empty(Apply(scene, Current().Id,
                new InstanceParameterCollection([new(new ParameterId("radius"), .5f)])));
            Assert.Equal((placed, commands), (scene.World.Construction, client.EditCount));

            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
            foreach (var (move, axis) in new[] { (false, 2), (true, 0) })
            {
                var part = Assert.Single(scene.World.Parts);
                Assert.Empty(Select(scene, part));
                gizmo.SetMoveMode(move);
                gizmo.Follow(part, true, camera);
                var before = scene.World.Construction;
                var handle = camera.UnprojectPosition(gizmo.HandlePosition(axis));
                Assert.Empty(Click(scene, handle));
                Assert.True(gizmo.Dragging, move ? "move" : "rotate");
                var along = camera.UnprojectPosition(part.GlobalPosition + Vector3.Right) - camera.UnprojectPosition(part.GlobalPosition);
                Assert.True(gizmo.Drag(camera, handle + (move ? along * .5f : new Vector2(90, 90)), move));
                Assert.Empty(EndGesture(scene, false));
                Assert.NotEqual(before.Instances, scene.World.Construction.Instances);
                Assert.Equal((kind, 0, before.Instances[0].Id), (Current().PartId, Current().Parameters.Count, Current().Id));
                Assert.Empty(Undo(scene));
                Assert.Equal(before.Instances, scene.World.Construction.Instances);
            }

            var accepted = scene.World.Construction;
            commands = client.EditCount;
            foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
            {
                Phase(scene, phase);
                Assert.Empty(Apply(scene, Current().Id, InstanceParameterCollection.Empty));
                Assert.Equal(accepted, scene.World.Construction);
            }
            Phase(scene, WorkshopSimulationPhase.Building);
            var locked = accepted with { Instances = new(Current() with { Locked = true }) };
            locked = Install(scene, locked);
            commands = client.EditCount;
            Assert.Empty(Apply(scene, Current().Id, InstanceParameterCollection.Empty));
            Assert.Equal((locked, commands), (scene.World.Construction, client.EditCount));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // The detector placed beside a free pipe mouth snaps onto it (CAT-002 / CAT-048 typed mouths): its start mouth joins the pipe's
    // end mouth 1.89 m from the pipe's centre, so the 0.28 m collar centres 0.05 m short of the clicked point, as one placement with
    // one Undo.
    [Fact]
    public void ADetectorPlacedBesideAPipeMouthSnapsOntoItAsOneUndo()
    {
        var store = new MemoryStore();
        var (scene, _) = BenchScene(new PartId("ball_detector"), PlacementAnswer.Applied, store);
        try
        {
            const float height = 3f;
            var pipe = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"),new(1), -2.22f, height, 0, 0, 0, 0, 1);
            store.Bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(new(new(2), WorkshopCadenceSettings.Default(), new(pipe)), new(2)));
            Action(scene, "Load");
            Choose(scene, new PartId("ball_detector"));
            HoldNearPipe(scene);
            Assert.Empty(ClickBench(scene));
            var detector = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances, instance => instance.PartId == new PartId("ball_detector")));
            var x = (detector.Cell.X + (double)detector.Local.X) / 16;
            var y = (detector.Cell.Y + (double)detector.Local.Y) / 16;
            Assert.InRange(x, -.051, -.049);
            Assert.InRange(y, height - .001, height + .001);
            Assert.Empty(detector.Parameters);
            Assert.Empty(Undo(scene));
            Assert.Equal(pipe, Assert.Single(scene.World.Construction.Instances));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // C-Bumper+Spring (9A.33): the Bumper placed through the drawer is a generic instance at its declared 8 m/s, and the generic editor
    // replaces its panel. Its strength is the declared Clamp policy: a finite out-of-range value clamps into 0–20 m/s (as the former
    // SpinBox did), NaN refuses atomically, Cancel changes nothing, one Apply records one Undo, and Running/Paused/locked guard it.
    [Fact]
    public void GenericBumperEditorClampsAFiniteStrengthAndRefusesNaNAtomically()
    {
        var (scene, client) = BenchScene(new PartId("bumper"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var choices = Choices(scene);
            static IEnumerable<T> Nodes<T>(Node parent) where T : Node =>
                parent.GetChildren().SelectMany(child => new[] { child }.Concat(Nodes<Node>(child))).OfType<T>();
            void Press(string label) => Assert.Single(Nodes<Button>(choices), button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            WorkshopGenericInstance Current() => Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            var key = new ParameterId("strength");
            Assert.Equal((new PartId("bumper"), 8f), (Current().PartId, Current().Parameters[key]));
            var initial = scene.World.Construction;
            var undo = scene.World.Construction;
            Press("Configure");
            Assert.Contains(Nodes<Label>(choices), label => label.Text == "strength (0–20 m/s)");
            Assert.Equal(key, new ParameterId(Assert.Single(Nodes<LineEdit>(choices)).Name.ToString()));
            Assert.Single(Nodes<LineEdit>(choices)).Text = "12";
            Press("Cancel");
            Assert.Equal(initial, scene.World.Construction);
            foreach (var (text, expected) in new[] { ("-1", 0f), ("25", 20f), ("12.345678", 12.345678f), ("0", 0f), ("20", 20f) })
            {
                Press("Configure");
                Assert.Single(Nodes<LineEdit>(choices)).Text = text;
                Press("Apply parameters");
                Assert.Equal(expected, Current().Parameters[key]);
                AssertParameterUndo(scene, ref undo);
                // The store the shared compiler builds is the edited strength's launch balance 1 kg·s·s (CAT-015 §8).
                Assert.Equal(1f * expected * expected,
                    Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, scene.World.Construction, new(1, 2)).EnergyStores.ToArray()).InitialEnergy.Value);
            }
            var accepted = scene.World.Construction;
            var commands = client.EditCount;
            Press("Configure");
            Assert.Single(Nodes<LineEdit>(choices)).Text = "NaN";
            Press("Apply parameters");
            Assert.Equal(accepted, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Press("Cancel");
            var values = new InstanceParameterCollection([new(key, 4f)]);
            foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
            {
                Phase(scene, phase);
                Assert.Empty(Apply(scene, Current().Id, values));
                Assert.Equal(accepted, scene.World.Construction);
            }
            Phase(scene, WorkshopSimulationPhase.Building);
            var locked = accepted with { Instances = new(Current() with { Locked = true }) };
            locked = Install(scene, locked);
            commands = client.EditCount;
            Assert.Empty(Apply(scene, Current().Id, values));
            Assert.Equal(locked, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // Story 10.2a (D4): the Weight placed through the drawer is a generic instance at its declared 4 kg, and the generic editor names
    // mass in kg with its declared range. A finite out-of-range entry clamps into 0.25–8 kg (the Clamp policy) and applies as one Undo,
    // and the compiled body takes the mass; NaN, ±Infinity and text are refused with no change, no command and no Undo. Behind the
    // field, the same editor operation applies the declared Clamp policy; non-finite, missing and unknown mass values refuse
    // atomically. Serialization and domain admission remain strict (WeightTests covers those separate boundaries).
    [Fact]
    public async Task TheWeightMassEditorClampsFiniteEntriesAndRefusesMalformedParameters()
    {
        var key = new ParameterId("mass");
        var (scene, client) = BenchScene(WeightTests.Weight, PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var choices = Choices(scene);
            static IEnumerable<T> Nodes<T>(Node parent) where T : Node =>
                parent.GetChildren().SelectMany(child => new[] { child }.Concat(Nodes<Node>(child))).OfType<T>();
            void Press(string label) => Assert.Single(Nodes<Button>(choices), button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            WorkshopGenericInstance Current() => Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Assert.Equal((WeightTests.Weight, 4f), (Current().PartId, Current().Parameters[key]));
            var undo = scene.World.Construction;
            Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
            Press("Configure");
            Assert.Contains(Nodes<Label>(choices), label => label.Text == "mass (0.25–8 kg)");
            var field = Assert.Single(Nodes<LineEdit>(choices));
            Assert.Equal((key.Value, "4"), (field.Name.ToString(), field.Text));
            Press("Cancel");
            foreach (var (text, expected) in new[] { ("0.249", .25f), ("8.01", 8f), ("0", .25f), ("6.5", 6.5f), ("-1", .25f), ("8", 8f), ("0.25", .25f) })
            {
                Press("Configure");
                Assert.Single(Nodes<LineEdit>(choices)).Text = text;
                Press("Apply parameters");
                Assert.Equal(BitConverter.SingleToUInt32Bits(expected), BitConverter.SingleToUInt32Bits(Current().Parameters[key]));
                AssertParameterUndo(scene, ref undo);
                Assert.Equal(new Kilograms(expected),Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, scene.World.Construction, new(1, 2))
                    .Bodies.ToArray(), body => body.Id == Current().Id).Mass);
            }
            foreach (var (value, expected) in new[] { (.249f, .25f), (8.01f, 8f), (0f, .25f), (-1f, .25f) })
            {
                var previous = Current().Parameters[key];
                await scene.ApplyDeclaredParametersAsync(Current().Id, new([new(key, value)]));
                Assert.Equal(expected, Current().Parameters[key]);
                if (previous != expected) AssertParameterUndo(scene, ref undo);
            }
            var accepted = scene.World.Construction;
            var commands = client.EditCount;
            foreach (var text in new[] { "NaN", "Infinity", "-Infinity", "two" })
            {
                Press("Configure");
                Assert.Single(Nodes<LineEdit>(choices)).Text = text;
                Press("Apply parameters");
                Assert.Equal((accepted, commands), (scene.World.Construction, client.EditCount));
                Press("Cancel");
            }
            var unknown = new ParameterId("radius");
            foreach (var values in new InstanceParameterCollection[]
            {
                new([new(key, float.NaN)]),
                new([new(key, float.PositiveInfinity)]), new([new(key, float.NegativeInfinity)]), new([]), new([new(unknown, 4f)]),
                new([new(key, 4f), new(unknown, .3f)])
            })
            {
                Assert.Empty(Apply(scene, Current().Id, values));
                Assert.Equal((accepted, commands), (scene.World.Construction, client.EditCount));
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    private static IEnumerable<T> Descendants<T>(Node parent) where T : Node =>
        parent.GetChildren().SelectMany(child => new[] { child }.Concat(Descendants<Node>(child))).OfType<T>();
    private static void Refresh(Workshop scene) => Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));

    // Story 9A.39: the Battery placed through the drawer is a generic instance at its package defaults (3600 J, 120 W, full, Enabled;
    // owner decision 10 Oct 2026) and the generic editor replaces its panel. Capacity, power limit and initial charge are Clamp fields,
    // as the former SpinBoxes were; NaN refuses atomically; the enable state is an option list of its declared names; Cancel changes
    // nothing and one Apply records one Undo. The compiled store is the edited values.
    [Fact]
    public void GenericBatteryEditorClampsItsStoreAndPicksTheEnableStateFromItsOptions()
    {
        var (scene, client) = BenchScene(new PartId("battery"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var choices = Choices(scene);
            void Press(string label) => Assert.Single(Descendants<Button>(choices), button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            WorkshopGenericInstance Current() => Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Dictionary<string, LineEdit> Fields() => Descendants<LineEdit>(choices).ToDictionary(field => field.Name.ToString());
            OptionButton Enable() => Assert.Single(Descendants<OptionButton>(choices));
            float Value(string key) => Current().Parameters[new(key)];
            Assert.Equal((new PartId("battery"), 3600f, 120f, 1f, 1f), (Current().PartId, Value("capacity"), Value("power_limit"), Value("initial_charge"), Value("enabled")));
            var initial = scene.World.Construction;
            var undo = scene.World.Construction;
            Press("Configure");
            Assert.Equal(["capacity", "initial_charge", "power_limit"], Fields().Keys.Order(StringComparer.Ordinal));
            Assert.Contains(Descendants<Label>(choices), label => label.Text == "capacity (60–14400 J)");
            Assert.Contains(Descendants<Label>(choices), label => label.Text == "power_limit (10–480 W)");
            Assert.Equal(("enabled", 2, "Disabled", "Enabled", 1), (Enable().Name.ToString(), Enable().ItemCount, Enable().GetItemText(0), Enable().GetItemText(1), Enable().Selected));
            Fields()["capacity"].Text = "100"; Enable().Select(0);
            Press("Cancel");
            Assert.Equal(initial, scene.World.Construction);
            foreach (var (capacity, power, charge, enabled, expected) in new[]
            {
                ("50", "500", "0.5", 0, (60f, 480f, .5f, 0f)), ("20000", "5", "-1", 1, (14400f, 10f, 0f, 1f)),
                ("1234.5678", "77.25", "0.625", 0, (1234.5678f, 77.25f, .625f, 0f))
            })
            {
                Press("Configure");
                Fields()["capacity"].Text = capacity; Fields()["power_limit"].Text = power; Fields()["initial_charge"].Text = charge;
                Enable().Select(enabled);
                Press("Apply parameters");
                Assert.Equal(expected, (Value("capacity"), Value("power_limit"), Value("initial_charge"), Value("enabled")));
                AssertParameterUndo(scene, ref undo);
                var source = Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, scene.World.Construction, new(1, 2)).Electrical.Sources.ToArray());
                Assert.Equal((expected.Item1, expected.Item2, expected.Item3, expected.Item4 == 1f ? ElectricalEnable.Enabled : ElectricalEnable.Disabled),
                    (source.Capacity.Value, source.MaximumPower.Value, source.InitialFraction, source.Enabled));
            }
            var accepted = scene.World.Construction;
            var commands = client.EditCount;
            Press("Configure");
            Fields()["capacity"].Text = "NaN";
            Press("Apply parameters");
            Assert.Equal(accepted, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Press("Cancel");
            // The build edit is refused while Running or Paused and on a locked source: no command, no Undo, no change.
            var values = new InstanceParameterCollection([new(new("capacity"), 900f), new(new("power_limit"), 90f),
                new(new("initial_charge"), .9f), new(new("enabled"), 1f)]);
            foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
            {
                Phase(scene, phase);
                Assert.Empty(Apply(scene, Current().Id, values));
                Assert.Equal(accepted, scene.World.Construction);
            }
            Phase(scene, WorkshopSimulationPhase.Building);
            var locked = accepted with { Instances = new(Current() with { Locked = true }) };
            locked = Install(scene, locked);
            commands = client.EditCount;
            Assert.Empty(Apply(scene, Current().Id, values));
            Assert.Equal(locked, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // Story 9A.39: while Running or Paused the panel offers exactly what the package declares run-editable: one supply toggle for the
    // store's enable state (not the build editor). A click is a typed ConfigureRunControl command for the next physics step; it shows as
    // queued, a second click reverses it, and it never edits the construction or records an Undo. A locked source's toggle is disabled.
    [Fact]
    public void TheRunControlToggleSendsTypedControlsWithoutEditingAndAppearsOnlyForADeclaredRunControl()
    {
        var (scene, client) = BenchScene(new PartId("battery"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var choices = Choices(scene);
            Button Single(string label) => Assert.Single(Descendants<Button>(choices), button => button.Text == label);
            var owner = Assert.Single(scene.World.Construction.Instances).Id;
            var authored = scene.World.Construction;
            Assert.Contains(Descendants<Button>(choices), button => button.Text == "Configure");
            foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
            {
                client.Phase = phase;
                Phase(scene, phase);
                Refresh(scene);
                Assert.DoesNotContain(Descendants<Button>(choices), button => button.Text == "Configure");
                Single(phase == WorkshopSimulationPhase.Running ? "Disable supply" : "Disable supply (queued)").EmitSignal(Button.SignalName.Pressed);
                Assert.False(Single("Enable supply (queued)").Disabled);
                Single("Enable supply (queued)").EmitSignal(Button.SignalName.Pressed);
                Single("Disable supply (queued)");
                Assert.Equal("Supply change accepted for the next physics step.", Assert.Single(Descendants<Label>(scene), label => label.Name == "WorkshopStatus").Text);
                Assert.Equal(authored, scene.World.Construction);
            }
            var control = Assert.Single(client.RunControls).Id;
            Assert.Equal([new(owner, control, RunControlValue.Of(ElectricalEnable.Disabled)), new(owner, control, RunControlValue.Of(ElectricalEnable.Enabled)),
                new(owner, control, RunControlValue.Of(ElectricalEnable.Disabled)), new(owner, control, RunControlValue.Of(ElectricalEnable.Enabled))], client.Controls);
            Assert.All(client.Commands, command => Assert.True(command.Kind != WorkshopCommandKind.ConfigureRunControl || command.Construction is null));
            // Reset retires the queued intent: the toggle again shows the committed (here authored) state.
            Action(scene, "↶ Reset");
            Phase(scene, WorkshopSimulationPhase.Running);
            Refresh(scene);
            Single("Disable supply");
            // A locked source keeps its toggle, disabled.
            Phase(scene, WorkshopSimulationPhase.Building);
            Install(scene, authored with { Instances = new(Assert.IsType<WorkshopGenericInstance>(Assert.Single(authored.Instances)) with { Locked = true }) });
            Phase(scene, WorkshopSimulationPhase.Running);
            Refresh(scene);
            Assert.True(Single("Disable supply").Disabled);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
        // Control: a part whose package declares no run-time control (the Bumper) offers no supply toggle while Running, only its
        // disabled build editor.
        var (bumper, _) = BenchScene(new PartId("bumper"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(bumper));
            Phase(bumper, WorkshopSimulationPhase.Running);
            Refresh(bumper);
            var buttons = Descendants<Button>(Choices(bumper)).ToArray();
            Assert.True(Assert.Single(buttons, button => button.Text == "Configure").Disabled);
            Assert.DoesNotContain(buttons, button => button.Text.Contains("supply", StringComparison.Ordinal));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(bumper); }
    }

    // engine-revolute-drive-target: a Scalar run control (the Motor's speed) renders while Running as a label (parameter, units and
    // committed value), a field named after the parameter and a Set button, never the build editor. Text, NaN and infinity are refused as
    // the build editor refuses them, and −1 and 20.001 as the parameter's typed OutOfRange edit rejection (its policy is Reject); none
    // sends a command. The per-frame refresh never overwrites the typed field. 12 sends one typed scalar control for the next physics
    // step, shown as queued, with no construction edit; a refused answer says so. A locked Motor shows its committed value with a disabled
    // Set button and no field.
    [Fact]
    public void TheNumericRunControlSendsATypedScalarAndRefusesInvalidInputBeforeSending()
    {
        var (scene, client) = BenchScene(new PartId("motor"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var choices = Choices(scene);
            var owner = Assert.Single(scene.World.Construction.Instances).Id;
            var authored = scene.World.Construction;
            LineEdit Field() => Assert.Single(Descendants<LineEdit>(choices), field => field.Name == "speed");
            Label Value() => Assert.Single(Descendants<Label>(choices), label => label.Text.StartsWith("speed:", StringComparison.Ordinal));
            Button Set() => Assert.Single(Descendants<Button>(choices), button => button.Text == "Set speed");
            string Status() => Assert.Single(Descendants<Label>(scene), label => label.Name == "WorkshopStatus").Text;
            client.Phase = WorkshopSimulationPhase.Running;
            Phase(scene, WorkshopSimulationPhase.Running);
            Refresh(scene);
            Assert.DoesNotContain(Descendants<Button>(choices), button => button.Text == "Configure");
            Assert.Equal(("speed: 6 rad/s", "6"), (Value().Text, Field().Text));
            foreach (var (text, status) in new[]
            {
                ("-1", "speed must be between 0 and 20 rad/s."), ("20.001", "speed must be between 0 and 20 rad/s."),
                ("fast", "Enter valid parameter values."), ("NaN", "Enter valid parameter values."), ("Infinity", "Enter valid parameter values."),
            })
            {
                Field().Text = text;
                Set().EmitSignal(Button.SignalName.Pressed);
                Assert.Equal(status, Status());
                Assert.Empty(client.Controls);
                Assert.Equal(authored, scene.World.Construction);
            }
            Field().Text = "12";
            scene._Process(0);
            Assert.Equal("12", Field().Text);
            Set().EmitSignal(Button.SignalName.Pressed);
            var row = Assert.Single(client.RunControls);
            Assert.Equal([new WorkshopRunControl(owner, row.Id, RunControlValue.Of(12f))], client.Controls);
            Assert.Equal("speed change accepted for the next physics step.", Status());
            Assert.Equal("speed: 6 rad/s (queued)", Value().Text);
            Assert.Equal(authored, scene.World.Construction);
            // The rebuilt panel's field shows the queued value, so a second Set resends it rather than the old committed speed.
            Assert.Equal("12", Field().Text);
            Set().EmitSignal(Button.SignalName.Pressed);
            Assert.Equal([new WorkshopRunControl(owner, row.Id, RunControlValue.Of(12f)), new WorkshopRunControl(owner, row.Id, RunControlValue.Of(12f))],
                client.Controls);
            Assert.All(client.Commands, command => Assert.True(command.Kind != WorkshopCommandKind.ConfigureRunControl || command.Construction is null));
            client.Answer = PlacementAnswer.Rejected;
            Field().Text = "8";
            Set().EmitSignal(Button.SignalName.Pressed);
            Assert.Equal("speed change was not applied.", Status());
            client.Answer = PlacementAnswer.Applied;
            // A locked Motor compiles no row: its committed value shows with a disabled Set button and no field.
            Phase(scene, WorkshopSimulationPhase.Building);
            Install(scene, authored with { Instances = new(Assert.IsType<WorkshopGenericInstance>(Assert.Single(authored.Instances)) with { Locked = true }) });
            Phase(scene, WorkshopSimulationPhase.Running);
            Refresh(scene);
            Assert.Empty(Descendants<LineEdit>(choices));
            Assert.Equal("speed: 6 rad/s", Value().Text);
            Assert.True(Set().Disabled);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // Story 9A.39 D3: every Choice parameter renders as an option list of its declared names, the Receiver's capture participation too;
    // picking an option applies its index as one Undo, and Cancel changes nothing.
    [Fact]
    public void FanEditorQualifiesItsSelfContainedSwitchAndRejectsInvalidForce()
    {
        var (scene, client) = BenchScene(new PartId("fan"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var choices = Choices(scene);
            void Press(string text) => Assert.Single(Descendants<Button>(choices), b => b.Text == text).EmitSignal(Button.SignalName.Pressed);
            for (var mode = 0; mode < 3; mode++)
            {
                Press("Configure");
                var supply = Assert.Single(Descendants<OptionButton>(choices), x => x.Name == "supply");
                supply.Select(mode);
                Press("Apply parameters");
                Press("Configure");
                var powered = Assert.Single(Descendants<OptionButton>(choices), x => x.Name == "powered");
                Assert.Equal(2, powered.ItemCount);
                Assert.Equal("Self-contained: Off", powered.GetItemText(0));
                Assert.Equal("Self-contained: On", powered.GetItemText(1));
                Assert.Equal(mode, Assert.Single(Descendants<OptionButton>(choices), x => x.Name == "supply").Selected);
                var prior = scene.World.Construction;
                var force = Assert.Single(Descendants<LineEdit>(choices), x => x.Name == "force");
                force.Text = "10";
                Press("Apply parameters");
                Assert.Equal("Parameters updated.", Status(scene));
                var before = scene.World.Construction;
                var edits = client.EditCount;
                Press("Configure");
                force = Assert.Single(Descendants<LineEdit>(choices), x => x.Name == "force");
                force.Text = "-1";
                Press("Apply parameters");
                Assert.Equal(before, scene.World.Construction);
                Assert.Equal(edits, client.EditCount);
                Assert.Equal("Invalid declared parameter value.", Status(scene));
                var refusal = Assert.IsType<WorkshopFaultDiagnostic>(scene.Diagnostics.Snapshot().Last());
                Assert.Equal(WorkshopFaultKind.Rejection, refusal.Kind);
                Assert.Equal(typeof(WorkshopEditRejectedException).ToString(), refusal.ExceptionType);
                Assert.Contains("Invalid declared parameter value.", refusal.Detail, StringComparison.Ordinal);
                Press("Cancel");
                Assert.Empty(Undo(scene));
                Assert.Equal(prior.Instances, scene.World.Construction.Instances);
                Assert.Equal(prior.Connections, scene.World.Construction.Connections);
                Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
                Press("Configure");
                Assert.Single(Descendants<LineEdit>(choices), x => x.Name == "force").Text = "11";
                Press("Apply parameters");
                Assert.Equal("Parameters updated.", Status(scene));
                Assert.Equal(11f, Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances)).Parameters[new("force")]);
                Assert.Empty(Undo(scene));
                Assert.Equal(prior.Instances, scene.World.Construction.Instances);
                Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Fact]
    public void AChoiceParameterIsPickedFromItsDeclaredOptions()
    {
        var (scene, _) = BenchScene(new PartId("basket"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var choices = Choices(scene);
            void Press(string label) => Assert.Single(Descendants<Button>(choices), button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            WorkshopGenericInstance Current() => Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            var key = new ParameterId("capture_participation");
            Assert.Equal(1f, Current().Parameters[key]);
            var undo = scene.World.Construction;
            Press("Configure");
            var option = Assert.Single(Descendants<OptionButton>(choices));
            Assert.Equal((key.Value, Enum.GetNames<SensorParticipation>().Length), (option.Name.ToString(), option.ItemCount));
            Assert.Equal(Enum.GetNames<SensorParticipation>(), Enumerable.Range(0, option.ItemCount).Select(option.GetItemText));
            Assert.DoesNotContain(Descendants<LineEdit>(choices), field => field.Name.ToString() == key.Value);
            option.Select(0);
            Press("Cancel");
            Assert.Equal(1f, Current().Parameters[key]);
            Press("Configure");
            Assert.Single(Descendants<OptionButton>(choices)).Select(0);
            Press("Apply parameters");
            Assert.Equal(0f, Current().Parameters[key]);
            AssertParameterUndo(scene, ref undo);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // C-Bumper+Spring (9A.34): the Springboard placed through the drawer is a generic instance at its declared 400 N/m, 0.2 N·s/m and
    // zero preload, edited through the generic editor. Its parameters keep the Reject policy (CAT-062 fact 7): every value just outside
    // its range, and NaN, is refused atomically (no command, no Undo, no change); the endpoints are accepted, one Undo each.
    [Fact]
    public void GenericSpringboardEditorRefusesOutOfRangeValuesAtomicallyAndAcceptsEndpoints()
    {
        var (scene, client) = BenchScene(new PartId("spring"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var choices = Choices(scene);
            static IEnumerable<T> Nodes<T>(Node parent) where T : Node =>
                parent.GetChildren().SelectMany(child => new[] { child }.Concat(Nodes<Node>(child))).OfType<T>();
            void Press(string label) => Assert.Single(Nodes<Button>(choices), button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            WorkshopGenericInstance Current() => Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            ParameterId k = new("stiffness"), c = new("damping"), q = new("initial_compression");
            Assert.Equal((new PartId("spring"), 400f, .2f, 0f), (Current().PartId, Current().Parameters[k], Current().Parameters[c], Current().Parameters[q]));
            void Edit(ParameterId key, string text)
            {
                Press("Configure");
                Assert.Equal(3, Nodes<LineEdit>(choices).Count());
                Assert.Single(Nodes<LineEdit>(choices), field => new ParameterId(field.Name.ToString()) == key).Text = text;
                Press("Apply parameters");
            }
            Press("Configure");
            foreach (var label in new[] { "stiffness (120–1200 N/m)", "damping (0–8 N·s/m)", "initial_compression (0–0.2 m)" })
                Assert.Contains(Nodes<Label>(choices), row => row.Text == label);
            Press("Cancel");
            var undo = scene.World.Construction;
            foreach (var (key, text) in new[] { (k, "119"), (k, "1201"), (c, "-0.1"), (c, "8.1"), (q, "-0.01"), (q, "0.21"), (q, "NaN") })
            {
                var before = scene.World.Construction;
                var commands = client.EditCount;
                Edit(key, text);
                Assert.Equal(before, scene.World.Construction);
                Assert.Equal(commands, client.EditCount);
                Press("Cancel");
            }
            foreach (var (key, text, expected) in new[] { (k, "120", 120f), (k, "1200", 1200f), (c, "0", 0f), (c, "8", 8f), (q, "0.2", .2f), (q, "0", 0f) })
            {
                Edit(key, text);
                Assert.Equal(expected, Current().Parameters[key]);
                AssertParameterUndo(scene, ref undo);
            }
            var accepted = scene.World.Construction;
            var values = new InstanceParameterCollection([new(k, 500f), new(c, 1f), new(q, .1f)]);
            foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
            {
                Phase(scene, phase);
                Assert.Empty(Apply(scene, Current().Id, values));
                Assert.Equal(accepted, scene.World.Construction);
            }
            Phase(scene, WorkshopSimulationPhase.Building);
            var locked = accepted with { Instances = new(Current() with { Locked = true }) };
            locked = Install(scene, locked);
            Assert.Empty(Apply(scene, Current().Id, values));
            Assert.Equal(locked, scene.World.Construction);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    // Spec 6.5 / 9R.8 decision: the distinct charged Spring Forward construction solves with its preload set through the generic editor.
    // The editor changes preload, then a real move gesture aligns the initial plate with the matched zero control.
    // Both start with the same payload clearance; only the charged construction supplies stored spring energy.
    [Fact]
    public async Task TheChargedSpringForwardRouteSolvesWithItsPreloadSetThroughTheGenericEditor()
    {
        var (scene, _) = BenchScene(new PartId("spring"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(Cancel(scene)); // A whole bench is installed with empty hands.
            var zero = LaunchLessonSolveTests.Bench(LaunchLessonSolveTests.Route.SpringZero);
            zero = Install(scene, zero);
            var board = (WorkshopGenericInstance)zero.Instances.Single(instance => instance.PartId == new PartId("spring"));
            var values = new InstanceParameterCollection([new(new("stiffness"), 400f), new(new("damping"), .2f), new(new("initial_compression"), .2f)]);
            Assert.Empty(Apply(scene, board.Id, values));
            var edited = scene.World.Construction;
            Assert.Equal(values, ((WorkshopGenericInstance)edited.Instances.Single(instance => instance.Id == board.Id)).Parameters);

            Assert.Equal(board with { Parameters = values }, edited.Instances.Single(instance => instance.Id == board.Id)); // only the preload
            Assert.Equal(zero.Instances.Where(instance => instance.Id != board.Id), edited.Instances.Where(instance => instance.Id != board.Id));
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
            foreach (var axis in new[] { 0, 1 })
            {
                var part = scene.World.Parts.Single(part => part.AuthoredId == board.Id);
                Assert.Empty(Select(scene, part));
                gizmo.SetMoveMode(true);
                gizmo.Follow(part, true, camera);
                var handle = camera.UnprojectPosition(gizmo.HandlePosition(axis));
                Assert.Empty(Click(scene, handle));
                Assert.True(gizmo.Dragging);
                Assert.Equal(axis, gizmo.ActiveAxis);
                var direction = axis == 0 ? Vector3.Right : Vector3.Up;
                var along = camera.UnprojectPosition(part.GlobalPosition + direction) - camera.UnprojectPosition(part.GlobalPosition);
                Assert.True(gizmo.Drag(camera, handle + along * (.2f / MathF.Sqrt(2)), snap: false));
                Assert.Empty(EndGesture(scene, false));
            }
            edited = scene.World.Construction;
            Assert.Equal(values, ((WorkshopGenericInstance)edited.Instances.Single(instance => instance.Id == board.Id)).Parameters);
            Assert.Equal(zero.Puzzle, edited.Puzzle);
            Assert.Equal(zero.Instances.Where(instance => instance.Id != board.Id), edited.Instances.Where(instance => instance.Id != board.Id));
            // The fresh native simulation starts at revision2; preserve the final authored editor/gesture construction.
            var charged = edited with { Revision = zero.Revision };
            Assert.Empty(godot.Errors.Drain());
            var (built, run, reset, installed) = await WorkshopIntegrationHarness.ObserveReset(charged, 1200);
            var chargedRelative = LaunchLessonSolveTests.AssertSpringLoading(charged, built);
            NoFixedCapacityTests.AssertSameState(built, reset, "editor-charged Reset");
            Assert.True(LaunchLessonSolveTests.Solved(charged, run, installed), "the editor-charged board solves Spring Forward");
            var (zeroBuilt, control, _, zeroScene) = await WorkshopIntegrationHarness.ObserveReset(zero, 1200);
            var zeroRelative = LaunchLessonSolveTests.AssertSpringLoading(zero, zeroBuilt);
            Assert.InRange(System.Numerics.Vector3.Distance(chargedRelative, zeroRelative),
                0f, LaunchLessonSolveTests.SpringPlacementAllowance);
            Assert.False(LaunchLessonSolveTests.Solved(zero, control, zeroScene), "the same board at zero preload does not");
        }
        finally { Release(scene); }
    }

    [Theory]
    [InlineData(WorkshopRejection.InvalidConstruction)]
    [InlineData(WorkshopRejection.InvalidRead)]
    [InlineData(WorkshopRejection.IdentityExhausted)]
    public void PuzzleSelectionRetainsActualConstructSettlement(WorkshopRejection reason)
    {
        var id = new PartId("wall");
        var (scene, client) = BenchScene(id, PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            scene._Process(0);
            var part = Assert.Single(scene.World.Parts);
            var previous = scene.World.Construction;
            var artwork = part.Transform;
            var picker = Assert.Single(Descendants<OptionButton>(scene),
                node => node.Name == WorkshopUiControlBoundary.NodeName(WorkshopUiControl.LevelPicker));
            var layer = Assert.Single(Descendants<OptionButton>(scene), node => node.Name == "LayerPicker");
            var depth = Assert.Single(Descendants<SpinBox>(scene), node => node.Name == "LayerDepth");
            var run = Assert.Single(Descendants<Button>(scene), node => node.Name == WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Run));
            var installed = picker.Selected;
            var lesson = Enumerable.Range(0, picker.ItemCount).Single(i =>
                picker.GetItemText(i) == PuzzleCatalogue.Presentation(new("first_principles")).Title);
            var requests = client.EditCount;
            var stopped = reason != WorkshopRejection.InvalidConstruction;
            var resettable = reason != WorkshopRejection.IdentityExhausted;
            client.Answer = reason switch
            {
                WorkshopRejection.InvalidConstruction => PlacementAnswer.Rejected,
                WorkshopRejection.IdentityExhausted => PlacementAnswer.Exhausted,
                _ => PlacementAnswer.Faulted
            };
            picker.Select(lesson);
            picker.EmitSignal(OptionButton.SignalName.ItemSelected, lesson);
            var message = reason switch
            {
                WorkshopRejection.InvalidConstruction => "Placement rejected: InvalidConstruction",
                WorkshopRejection.IdentityExhausted => "The machine stopped because of a fault in the game. Reload to continue.",
                _ => "The machine stopped because of a fault in the game. Reset to try again."
            };
            Assert.Equal(message, VisibleStatus(scene));
            Assert.Equal(stopped ? WorkshopSimulationPhase.Faulted : WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.Equal(requests + 1, client.EditCount);
            Assert.Equal(installed, picker.Selected);
            Assert.Equal((stopped, stopped, !stopped, stopped, !resettable),
                (picker.Disabled, layer.Disabled, depth.Editable, ActionButton(scene, "Move selected here").Disabled, run.Disabled));
            var palette = PaletteButton(scene, id);
            Assert.True(palette.IsVisibleInTree());
            Assert.Equal(stopped, palette.Disabled);
            Assert.Equal(previous, scene.World.Construction);
            Assert.Equal(artwork, part.Transform);
            if (stopped)
            {
                Assert.Empty(Cancel(scene));
                picker.EmitSignal(OptionButton.SignalName.ItemSelected, lesson);
                Action(scene, "Move selected here");
                scene._Process(0);
                Assert.Equal(installed, picker.Selected);
                Assert.Equal(message, VisibleStatus(scene));
                Assert.Equal(requests + 1, client.EditCount);
                client.Answer = PlacementAnswer.Applied;
                run.EmitSignal(Button.SignalName.Pressed);
                Action(scene, "↶ Reset");
                Assert.Equal(resettable ? WorkshopSimulationPhase.Building : WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
                Assert.Equal(resettable ? 2 : 0, client.Commands.Count(command => command.Kind == WorkshopCommandKind.Reset));
                if (resettable) Assert.Equal((false, false, true), (picker.Disabled, layer.Disabled, depth.Editable));
                else Assert.Equal(message, VisibleStatus(scene));
            }
            else
            {
                client.Answer = PlacementAnswer.Applied;
                Assert.Empty(Undo(scene));
                Assert.Empty(scene.World.Parts);
                Assert.Equal(requests + 2, client.EditCount);
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    public enum InstalledSpanJoint { SpringboardSlider, WoundSlider, WoundHinge }

    [Theory]
    [InlineData(InstalledSpanJoint.SpringboardSlider)]
    [InlineData(InstalledSpanJoint.WoundSlider)]
    [InlineData(InstalledSpanJoint.WoundHinge)]
    public async Task InstalledJointSpanRejectsUnrepresentableOverridesBeforeConstruct(InstalledSpanJoint joint)
    {
        var id = new PartId(joint == InstalledSpanJoint.SpringboardSlider ? "spring" : "wound_spring");
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var scene = BenchSceneWithClient(id, () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness)));
        try
        {
            const float rest = 3e-40f;
            var key = new ParameterId(joint == InstalledSpanJoint.WoundHinge ? "initial_angle" : "initial_compression");
            var definition = scene.World.Registry.Definitions[id];
            var entry = scene.World.Registry.Physics.Single(entry => entry.Metadata.Id == id.Value);
            var (changed, endpoint) = JointSpanFixture(entry, joint, key, rest);
            var ready = joint == InstalledSpanJoint.WoundHinge ? 8f : .03125f;
            var overflow = joint == InstalledSpanJoint.WoundHinge ? 90f : .15f;
            var invalidDefault = changed with { Metadata = changed.Metadata with { Parameters = changed.Metadata.Parameters
                .Select(parameter => parameter.Key == key.Value ? parameter with { Default = overflow } : parameter).ToArray() } };
            var error = Assert.Throws<System.IO.InvalidDataException>(() => InstallSpanEntry(scene, invalidDefault));
            Assert.Contains("Unrepresentable native physical span.", error.Message, StringComparison.Ordinal);
            Assert.Same(definition, scene.World.Registry.Definitions[id]);
            InstallSpanEntry(scene, changed);
            using var scope = DeclaredPhysics.Scoped([changed]);
            var placement = RuntimeTestServices.Placement.Compose(scene.World.Registry.Definitions, scene.World.Construction.Instances,
                new(id, default, false), new(0f, 3f, 0f), Quaternion.Identity);
            await scene.PlaceAsync(id, placement);
            var part = Assert.Single(scene.World.Parts);
            var span = Assert.Single(changed.Presentation.Spans);
            var moving = part.GetNode<Node3D>(span.MovingNode);
            var output = part.GetNode<Node3D>(span.SpanNode);
            Assert.Equal(endpoint, output.Position);
            Assert.Equal(Vector3.Zero, output.Basis.Y);
            var authored = scene.World.Construction;
            var instance = Assert.IsType<WorkshopGenericInstance>(Assert.Single(authored.Instances));
            InstanceParameterCollection Values(float value) =>
                new(instance.Parameters.Select(pair => pair.Key == key ? KeyValuePair.Create(key, value) : pair));

            var firstEdit = harness.Command(WorkshopCommandKind.Run).Sequence;
            Assert.Throws<ArgumentException>(() => harness.Command(WorkshopCommandKind.Construct));
            Assert.Throws<ArgumentException>(() => harness.Command(WorkshopCommandKind.ConfigureCadence,
                settings: scene.World.Construction.Settings, beforeConstruct: _ => throw new InvalidOperationException("Unexpected native callback.")));
            await scene.ApplyDeclaredParametersAsync(part.AuthoredId, Values(ready));
            Assert.Equal(firstEdit, harness.Latest.Sequence);
            var incumbent = scene.World.Construction;
            Assert.Equal(ready, Assert.IsType<WorkshopGenericInstance>(Assert.Single(incumbent.Instances)).Parameters[key]);
            var movingAnchor = new Vector3(span.MovingAnchor.X, span.MovingAnchor.Y, span.MovingAnchor.Z);
            var placedEnd = moving.Transform * movingAnchor;
            // The finite control moves the native endpoint by the installed joint displacement. The midpoint follows half that.
            Assert.InRange(endpoint.DistanceTo(placedEnd), .03f, .045f);
            Assert.InRange(output.Position.DistanceTo((endpoint + placedEnd) * .5f), 0f, .001f);
            Assert.True(output.Basis.IsFinite());
            var scaledAxis = output.Basis.Y / 1e38f;
            Assert.InRange(scaledAxis.Length(), 1f, 1.5f);
            Assert.InRange(scaledAxis.Normalized().DistanceTo((placedEnd - endpoint).Normalized()), 0f, .001f);
            var artwork = (part.Transform, moving.Transform, output.Transform);

            var read = harness.Committed;
            var compiled = harness.Simulation.Scene;
            var priorReceipt = harness.Latest.Sequence;
            var retrySequence = harness.Command(WorkshopCommandKind.Run).Sequence;
            if (joint == InstalledSpanJoint.WoundHinge)
            {
                // A quarter-metre pivot at 10 degrees gives about 4.4 cm travel. The authored span fits,
                // but removing its 6.25 cm visual offset pushes the same signed motion beyond the finite scale.
                var angle = 10f * (MathF.PI / 180f);
                var dx = .25f * (1f - MathF.Cos(angle));
                var dy = .25f * MathF.Sin(angle);
                Assert.True(float.IsFinite(new Vector2(dx, dy).Length() / rest));
                Assert.True(float.IsPositiveInfinity(new Vector2(dx, dy + .0625f).Length() / rest));
                await scene.ApplyDeclaredParametersAsync(part.AuthoredId, Values(10f));
                Assert.Equal("Placement rejected: InvalidConstruction", VisibleStatus(scene));
                Assert.Equal(priorReceipt, harness.Latest.Sequence);
                Assert.Equal(artwork, (part.Transform, moving.Transform, output.Transform));
            }
            var bad = incumbent.WithInstance(RuntimeTestServices.Bundle, instance with { Parameters = Values(overflow) });
            var refusal = await scene.World.ReplaceConstruction(bad);
            Assert.True(refusal.Applicable);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.InvalidConstruction), refusal.Result);
            Assert.Equal(priorReceipt, harness.Latest.Sequence);
            Assert.Equal(read.Revision, harness.Committed.Revision);
            Assert.Equal(read.Epoch, harness.Committed.Epoch);
            Assert.Same(compiled, harness.Simulation.Scene);
            Assert.Equal(incumbent, scene.World.Construction);
            Assert.Equal(artwork, (part.Transform, moving.Transform, output.Transform));

            await scene.ApplyDeclaredParametersAsync(part.AuthoredId, Values(overflow));
            Assert.Equal("Placement rejected: InvalidConstruction", VisibleStatus(scene));
            Assert.Equal(priorReceipt, harness.Latest.Sequence);
            Assert.Equal(retrySequence, harness.Command(WorkshopCommandKind.Run).Sequence);
            Assert.Equal(incumbent, scene.World.Construction);
            Assert.Equal(artwork, (part.Transform, moving.Transform, output.Transform));

            var retry = ready * .5f;
            await scene.ApplyDeclaredParametersAsync(part.AuthoredId, Values(retry));
            Assert.Equal(retrySequence, harness.Latest.Sequence);
            Assert.Equal(harness.Construction, scene.World.Construction);
            Assert.Equal(retry, Assert.IsType<WorkshopGenericInstance>(Assert.Single(harness.Construction.Instances)).Parameters[key]);
            Assert.Same(part, Assert.Single(scene.World.Parts));
            Assert.NotEqual(artwork.Item3, output.Transform);
            await scene.UndoAsync();
            Assert.Equal(incumbent.Instances, scene.World.Construction.Instances);
            Assert.Equal(artwork, (part.Transform, moving.Transform, output.Transform));
            await scene.UndoAsync();
            Assert.Equal(authored.Instances, scene.World.Construction.Instances);
            Assert.Equal(Vector3.Zero, output.Basis.Y);
            await scene.UndoAsync();
            Assert.Empty(scene.World.Parts);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Fact]
    public async Task BrowserNativeSpanRefusalLeavesPinnedCodecCommandAndSequenceAvailable()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var id = new PartId("spring");
        var scene = BenchSceneWithClient(id, () => Task.FromResult<IWorkshopClient>(transport.Client));
        try
        {
            var original = scene.World.Registry.Physics.Single(entry => entry.Metadata.Id == id.Value);
            var (entry, _) = JointSpanFixture(original, InstalledSpanJoint.SpringboardSlider, new("initial_compression"), 3e-40f);
            InstallSpanEntry(scene, entry);
            using var scope = DeclaredPhysics.Scoped([entry]);
            await scene.PlaceAsync(id, new(new(0f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None));
            var prior = scene.World.Construction;
            var part = Assert.Single(scene.World.Parts);
            var instance = Assert.IsType<WorkshopGenericInstance>(Assert.Single(prior.Instances));
            var declaration = Assert.Single(entry.Presentation.Spans);
            var end = part.GetNode<Node3D>(declaration.MovingNode);
            var output = part.GetNode<Node3D>(declaration.SpanNode);
            var art = (end.Transform, output.Transform);
            var read = transport.Committed;
            var receipts = transport.Client.Observation.Receipts(transport.Client.Observation.Session, default).Value!;
            var preceding = receipts[^1].Sequence;
            var sends = transport.SentCommands;
            var wireObserved = false;
            const float allowed = .03125f;
            transport.RewriteNextDispatch = command =>
            {
                wireObserved = true;
                Assert.Equal(WorkshopCommandKind.Construct, command.Kind);
                Assert.Equal(new CommandSequence(preceding.Value + 1), command.Sequence);
                Assert.Equal(read.Epoch, command.Epoch);
                Assert.Equal(read.Revision, command.Revision);
                var compiled = Assert.IsAssignableFrom<ICompiledScene>(command.Scene);
                Assert.Equal(command.Sequence.Value, compiled.Identity.Value);
                var childId = prior.Instances.Identities.Body(instance.Id, new(1));
                var child = compiled.Physics.Bodies.ToArray().Single(row => row.Id == childId);
                Assert.Equal(instance.Id, child.Owner);
                Assert.Equal(3.09375f, (child.Cell.Y + child.Local.Y) / 16f); // Root 3 m, anchor .125 m, compression .03125 m.
                return command;
            };

            await Assert.ThrowsAsync<ArgumentException>(() => transport.Client.Execute(
                WorkshopCommandKind.Reset, beforeConstruct: _ => throw new InvalidOperationException("Unexpected native callback.")));
            InstanceParameterCollection Values(float value) => new(instance.Parameters.Select(pair =>
                pair.Key == new ParameterId("initial_compression") ? KeyValuePair.Create(pair.Key, value) : pair));
            // The reliable queue has two places. Three local refusals followed by a send detect any leaked charge.
            for (var attempt = 0; attempt < 3; attempt++)
            {
                await scene.ApplyDeclaredParametersAsync(instance.Id, Values(.15f));
                Assert.Equal("Placement rejected: InvalidConstruction", VisibleStatus(scene));
            }
            Assert.False(wireObserved);
            Assert.Equal(sends, transport.SentCommands);
            Assert.Null(transport.Client.Pending);
            Assert.Equal(read.Revision, transport.Committed.Revision);
            Assert.Equal(read.Epoch, transport.Committed.Epoch);
            Assert.Equal(prior, scene.World.Construction);
            Assert.Equal(art, (end.Transform, output.Transform));

            await scene.ApplyDeclaredParametersAsync(instance.Id, Values(allowed));
            Assert.True(wireObserved);
            Assert.Equal(sends + 1, transport.SentCommands);
            Assert.Equal(allowed, Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances))
                .Parameters[new("initial_compression")]);
            Assert.NotEqual(art, (end.Transform, output.Transform));
            await scene.UndoAsync();
            Assert.Equal(prior.Instances, scene.World.Construction.Instances);
            Assert.Equal(art.Item1, end.Transform);
            Assert.Equal(art.Item2.Origin, output.Position);
            Assert.Equal(Vector3.Zero, output.Basis.Y);
            await scene.UndoAsync();
            Assert.Empty(scene.World.Parts);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Fact]
    public async Task BrowserRefusesMisplacedConstructPreparationBeforeDispatchingCadence()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var settings = client.Settings with { Presentation = PresentationCadence.Hz30, PresentationRate = new(30, 1) };
        var prior = transport.Committed;
        var sequence = client.Observation.Receipts(client.Observation.Session, default).Value![^1].Sequence;
        var sends = transport.SentCommands;
        var callbackCalled = false;
        void Prepare(ICompiledScene _) => callbackCalled = true;

        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.ConfigureCadence,
            settings: settings, beforeConstruct: Prepare));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Construct));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Execute(WorkshopCommandKind.Construct, beforeConstruct: Prepare));
        Assert.False(callbackCalled);
        Assert.Equal(sends, transport.SentCommands);
        Assert.Equal(prior.Revision, transport.Committed.Revision);
        Assert.Null(client.Pending);

        transport.RewriteNextDispatch = command =>
        {
            Assert.Equal(WorkshopCommandKind.ConfigureCadence, command.Kind);
            Assert.Equal(new CommandSequence(sequence.Value + 1), command.Sequence);
            Assert.Equal(prior.Revision, command.Revision);
            return command;
        };
        var accepted = await client.Execute(WorkshopCommandKind.ConfigureCadence, settings: settings);
        Assert.True(accepted.Applicable);
        Assert.Equal(WorkshopCommandOutcome.Applied, accepted.Response.Result.Outcome);
        Assert.Equal(sends + 1, transport.SentCommands);
        Assert.Equal(settings, client.Settings);
    }

    [Fact]
    public async Task CanonicalChildPositionRefusalKeepsBuildingAuthorityArtAndUndo()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var board = new PartId("spring");
        var spring = new PartId("wound_spring");
        var scene = BenchSceneWithClient(board, () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness)));
        try
        {
            const float offset = .125f;
            var original = scene.World.Registry.Physics.Single(element => element.Metadata.Id == board.Value);
            var body = Assert.Single(original.Presentation.Bodies) with { RestOffset = new(0f, offset, 0f) };
            var entry = original with { Presentation = original.Presentation with { Bodies = [body] } };
            InstallSpanEntry(scene, entry);
            using var scope = DeclaredPhysics.Scoped([entry]);
            await scene.PlaceAsync(board, new(new(-4f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None));
            var part = Assert.Single(scene.World.Parts);
            var child = part.GetNode<Node3D>(body.Node);
            var span = part.GetNode<Node3D>(Assert.Single(entry.Presentation.Spans).SpanNode);
            var restY = (Child: child.Position.Y, Span: span.Position.Y);
            scene.World._Process(0);
            // The committed plate omits the authored 12.5 cm offset. The coil follows half the plate travel.
            Assert.InRange(MathF.Abs(restY.Child - child.Position.Y - offset), 0f, .001f);
            Assert.InRange(MathF.Abs(restY.Span - span.Position.Y - offset / 2f), 0f, .001f);
            var before = scene.World.Construction;
            var read = harness.Committed;
            var next = harness.Command(WorkshopCommandKind.Run).Sequence;
            var art = (part.Transform, child.Transform, span.Transform);
            var badRoot = new Vector3(0f, 64f, 0f);
            var stock = scene.World.Registry.Physics.Single(element => element.Metadata.Id == spring.Value);
            var lift = stock.Mechanical!.Sliders[0].BaseFrame.Position.Y;
            var validRoot = new Vector3(0f, 64f - lift, 0f);
            Assert.Equal(CanonicalBody.MaximumCell, WorkshopInput.Position(badRoot.Y).Cell);
            Assert.True(badRoot.Y + lift > 64f);

            await scene.PlaceAsync(spring, new(badRoot, Quaternion.Identity, null, PlacementRefusal.None));
            Assert.Equal("Placement rejected: InvalidConstruction", VisibleStatus(scene));
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.Equal(WorkshopRejection.None, scene.World.AuthorityFault);
            Assert.Equal(next, harness.Command(WorkshopCommandKind.Run).Sequence);
            Assert.Equal(read.Revision, harness.Committed.Revision);
            Assert.Equal(read.Epoch, harness.Committed.Epoch);
            Assert.Equal(before, scene.World.Construction);
            Assert.Same(part, Assert.Single(scene.World.Parts));
            Assert.Equal(art, (part.Transform, child.Transform, span.Transform));

            await scene.PlaceAsync(spring, new(validRoot, Quaternion.Identity, null, PlacementRefusal.None));
            Assert.Equal(next, harness.Latest.Sequence);
            var installed = Assert.Single(scene.World.Parts, candidate => candidate.PartId == spring);
            Assert.Equal(validRoot, installed.Position);
            var movingId = scene.World.Construction.Instances.Identities.Body(installed.AuthoredId, new(1));
            var boundary = Assert.Single(harness.Simulation.Scene.Physics.Bodies.ToArray(), row => row.Id == movingId);
            Assert.Equal((CanonicalBody.MaximumCell, 0f), (boundary.Cell.Y, boundary.Local.Y));
            Assert.Same(part, Assert.Single(scene.World.Parts, candidate => candidate.PartId == board));
            await scene.UndoAsync();
            Assert.Equal(before.Instances, scene.World.Construction.Instances);
            Assert.Same(part, Assert.Single(scene.World.Parts));
            await scene.UndoAsync();
            Assert.Empty(scene.World.Parts);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Fact]
    public void InstalledDefaultSpanNeverPublishesItsUncompressedIntermediate()
    {
        var id = new PartId("spring");
        var (scene, client) = BenchScene(id, PlacementAnswer.Applied);
        try
        {
            const float rest = 3e-40f;
            const float compression = .15625f;
            Assert.True(float.IsPositiveInfinity(compression / rest));
            var original = scene.World.Registry.Physics.Single(entry => entry.Metadata.Id == id.Value);
            var (entry, end) = JointSpanFixture(original,
                InstalledSpanJoint.SpringboardSlider, new("initial_compression"), rest, compression);
            InstallSpanEntry(scene, entry);
            using var scope = DeclaredPhysics.Scoped([entry]);
            Choose(scene, id);
            Assert.Empty(ClickBench(scene));
            Assert.Equal(1, client.EditCount);
            var part = Assert.Single(scene.World.Parts);
            var span = Assert.Single(entry.Presentation.Spans);
            var output = part.GetNode<Node3D>(span.SpanNode);
            Assert.Equal((end, Vector3.Zero), (output.Position, output.Basis.Y));
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Parts);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    private static void InstallSpanEntry(Workshop scene, BundleEntry entry) =>
        scene.World.Registry.Load(RuntimeTestServices.Bundle.WriteEntries(scene.World.Registry.Physics
            .Select(part => part.Metadata.Id == entry.Metadata.Id ? entry : part).ToArray()));

    private static (BundleEntry Entry, Vector3 Endpoint) JointSpanFixture(BundleEntry entry,
        InstalledSpanJoint joint, ParameterId parameter, float rest, float defaultCompression = 0f)
    {
        var hinge = joint == InstalledSpanJoint.WoundHinge;
        var declaration = entry.Presentation;
        var body = declaration.Bodies[hinge ? 1 : 0] with { RestOffset = new(0f, .0625f, 0f) };
        var span = Assert.Single(declaration.Spans);
        var anchor = hinge ? Vector3.Zero : new Vector3(0f, -.3125f, 0f);
        // Binary-exact fixture anchors give genuine coincidence in both the neutral and 3 m placed root frames.
        var basePoint = joint switch
        {
            InstalledSpanJoint.SpringboardSlider => new Vector3(0f, .125f, 0f),
            InstalledSpanJoint.WoundSlider => new Vector3(0f, .875f, 0f),
            _ => new Vector3(-.625f, -.5f, .5f)
        };
        var movingPoint = hinge ? new Vector3(.25f, 0f, 0f) : Vector3.Zero;
        var endpoint = basePoint - movingPoint + Vector3.Up * (.0625f - defaultCompression) + anchor;
        var mechanical = entry.Mechanical!;
        var metadata = entry.Metadata;
        if (joint != InstalledSpanJoint.SpringboardSlider)
            metadata = metadata with { Parameters = [.. metadata.Parameters,
                new(parameter.Value, hinge ? ParameterUnit.None : ParameterUnit.Metre, ParameterKind.Real, 0f, hinge ? 90f : .2f, 0f, [])] };
        if (defaultCompression != 0f)
            metadata = metadata with { Parameters = metadata.Parameters.Select(descriptor => descriptor.Key == parameter.Value
                ? descriptor with { Default = defaultCompression } : descriptor).ToArray() };
        var input = MechanicalValue.FromParameter(parameter.Value);
        var baseFrame = new System.Numerics.Vector3(basePoint.X, basePoint.Y, basePoint.Z);
        mechanical = hinge
            ? mechanical with { Hinges = [mechanical.Hinges[0] with
                {
                    BaseFrame = mechanical.Hinges[0].BaseFrame with { Position = baseFrame },
                    MovingFrame = mechanical.Hinges[0].MovingFrame with { Position = new(.25f, 0f, 0f) },
                    InitialAngle = input
                }] }
            : mechanical with { Sliders = [mechanical.Sliders[0] with
                { BaseFrame = mechanical.Sliders[0].BaseFrame with { Position = baseFrame }, Compression = input }] };
        var bodies = declaration.Bodies.Select(item => item.Body == body.Body ? body : item).ToArray();
        var changed = entry with { Metadata = metadata, Mechanical = mechanical, Presentation = declaration with
        {
            Bodies = bodies,
            Spans = [span with { MovingNode = body.Node, MovingAnchor = new(anchor.X, anchor.Y, anchor.Z),
                FixedAnchor = new(endpoint.X, endpoint.Y, endpoint.Z), RestLength = rest }]
        } };
        return (changed, endpoint);
    }

    [Fact]
    public void CancelledAndRefusedResizeAtUndoCapacityPreserveOldestAndNewestEntries()
    {
        var id = new PartId("wall");
        var (scene, client) = BenchScene(id, PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            for (var edit = 1; edit <= 39; edit++)
                Assert.Empty(Apply(scene, part.AuthoredId, new(
                    [new(new("width"), 3f + edit / 16f), new(new("height"), 2f), new(new("thickness"), .25f)])));
            var previous = scene.World.Construction;
            var requests = client.EditCount;
            var startingDimensions = part.Dimensions;
            Assert.Equal(5.4375f, startingDimensions.X);

            DragResizeX(scene, part, .5f);
            Assert.InRange(part.Dimensions.X, 6.42f, 6.46f);
            Assert.Empty(EndGesture(scene, true));
            Assert.Equal(previous, scene.World.Construction);
            Assert.Equal(startingDimensions, part.Dimensions);
            Assert.Equal(requests, client.EditCount);

            client.Answer = PlacementAnswer.Rejected;
            DragResizeX(scene, part, .5f);
            Assert.InRange(part.Dimensions.X, 6.42f, 6.46f);
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal("Placement rejected: InvalidConstruction", VisibleStatus(scene));
            Assert.Equal(previous, scene.World.Construction);
            Assert.Equal(startingDimensions, part.Dimensions);
            Assert.Equal((WorkshopSimulationPhase.Building, WorkshopTransportState.Ready, requests + 1),
                (scene.World.WorkshopPhase, scene.World.TransportState, client.EditCount));

            client.Answer = PlacementAnswer.Applied;
            Assert.Empty(Undo(scene));
            Assert.Equal(5.375f, part.Dimensions.X);
            var newest = scene.World.Construction;
            Assert.Empty(Select(scene, part));
            DragResizeX(scene, part, .5f);
            Assert.Empty(EndGesture(scene, false));
            Assert.InRange(part.Dimensions.X, 6.35f, 6.40f);
            Assert.NotEqual(newest.Instances, scene.World.Construction.Instances);
            Assert.Empty(Undo(scene));
            Assert.Equal(newest.Instances, scene.World.Construction.Instances);
            Assert.Equal(5.375f, part.Dimensions.X);
            for (var edit = 0; edit < 39; edit++)
                Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Construction.Instances);
            Assert.Empty(scene.World.Parts);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Fact]
    public void NativeWoundSpringResizeMovesStaticSpanInputAndEscapeRestoresIt()
    {
        var id = new PartId("wound_spring");
        var (scene, client) = BenchScene(id, PlacementAnswer.Applied);
        try
        {
            var original = scene.World.Registry.Physics.Single(entry => entry.Metadata.Id == id.Value);
            var declaration = original.Presentation;
            var span = Assert.Single(declaration.Spans) with { MovingNode = "Visual/Mark0" };
            var parameters = declaration.Parameters.Select(parameter => parameter.Node == span.MovingNode
                ? parameter with { Multiplier = 1f, Offset = 0f } : parameter).ToArray();
            var changed = original with { Presentation = declaration with
            {
                Spans = [span], Parameters = parameters, ResizeAxes = PresentationAxes.X,
                Sizing = new(new(.8f, 1f, 1f), System.Numerics.Vector3.Zero, new(declaration.PickRadius, 0f, 0f),
                    [new("stroke", PresentationAxes.X)])
            } };
            scene.World.Registry.Load(RuntimeTestServices.Bundle.WriteEntries(
                scene.World.Registry.Physics.Select(entry => entry.Metadata.Id == id.Value ? changed : entry).ToArray()));
            using var scope = DeclaredPhysics.Scoped([changed]);
            Choose(scene, id);
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var marker = part.GetNode<Node3D>(span.MovingNode);
            var coil = part.GetNode<Node3D>(span.SpanNode);
            var head = part.GetNode<Node3D>(declaration.Bodies[0].Node);
            var before = scene.World.Construction;
            var requests = client.EditCount;
            var initialMidpoint = coil.Position;
            var initialHead = head.Transform;
            Assert.Equal(.8f, marker.Position.Y);

            DragResizeX(scene, part, -.25f);
            // The projected drag moves the marker .5 m and the midpoint half as far. A centimetre covers pointer rounding.
            Assert.InRange(marker.Position.Y, .29f, .31f);
            Assert.InRange(coil.Position.DistanceTo(initialMidpoint - Vector3.Up * .25f), 0f, .01f);
            Assert.Equal(initialHead, head.Transform);
            Assert.Equal(before, scene.World.Construction);
            Assert.Equal(requests, client.EditCount);

            Assert.Empty(EndGesture(scene, true));
            Assert.Equal(.8f, marker.Position.Y);
            Assert.InRange(coil.Position.DistanceTo(initialMidpoint), 0f, .001f);
            Assert.Equal(initialHead, head.Transform);
            Assert.Equal(before, scene.World.Construction);
            Assert.Equal(requests, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task LatestBuildingFrameOwnsSpringboardSpanThroughResize(bool release, bool collapseAtEntry)
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var id = new PartId("spring");
        var scene = BenchSceneWithClient(id, () => Task.FromResult<IWorkshopClient>(transport.Client));
        scene.World.SetProcess(false);
        try
        {
            var entry = InstallResizableOffsetBoard(scene, collapseAtEntry);
            using var scope = DeclaredPhysics.Scoped([entry]);
            var originalSends = transport.SentCommands;
            await HoldNativeEditorAcknowledgement(transport,
                () => new(scene.PlaceAsync(id, new(new(0f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None))), () =>
                {
                    Assert.Empty(scene.World.Parts);
                    Assert.Equal(WorkshopSimulationPhase.Admitting, scene.World.WorkshopPhase);
                });
            Assert.Equal(originalSends + 1, transport.SentCommands);
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);

            var part = Assert.Single(scene.World.Parts);
            var prior = scene.World.Construction;
            var span = Assert.Single(entry.Presentation.Spans);
            var plate = part.GetNode<Node3D>(span.MovingNode);
            var coil = part.GetNode<Node3D>(span.SpanNode);
            var mesh = part.GetNode<Node3D>(BoardMesh);
            CheckSpan(authored: true);
            var start = DragResizeX(scene, part, .25f);
            Assert.InRange(part.Dimensions.X, 1.47f, 1.53f);

            PresentBrowserTerminal(scene, transport);
            // The first selected terminal pose drops the plate 12.5 cm and its midpoint 6.25 cm.
            CheckSpan(authored: false);
            var current = (plate.Transform, coil.Transform);
            Assert.Equal(prior, scene.World.Construction);
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);

            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var along = camera.UnprojectPosition(part.GlobalPosition + part.GlobalBasis.X) - camera.UnprojectPosition(part.GlobalPosition);
            using (var more = new InputEventMouseMotion { Position = start + along * .375f })
                scene._Input(more);
            var width = part.Dimensions.X;
            Assert.InRange(width, 1.72f, 1.78f);
            Assert.InRange(MathF.Abs(mesh.Scale.X - width), 0f, .001f);
            CheckSpan(authored: false);

            if (release)
            {
                await HoldNativeEditorAcknowledgement(transport,
                    () => ObserveEditorCompletion(() => Assert.Empty(EndGesture(scene, false))), () =>
                    {
                        Assert.Equal(originalSends + 2, transport.SentCommands);
                        CheckIncumbent();
                    });
                Assert.Equal(width, part.Dimensions.X);
                Assert.InRange(MathF.Abs(mesh.Scale.X - width), 0f, .001f);
                CheckSpan(authored: true);
                var installed = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
                Assert.Equal(width, installed.Parameters[new(BoardWidth)]);
                Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
                await scene.UndoAsync();
                Assert.Equal(prior.Instances, scene.World.Construction.Instances);
            }
            else
            {
                Assert.Empty(EndGesture(scene, true));
                Assert.Empty(EndGesture(scene, false));
                CheckIncumbent();
                Assert.Equal(originalSends + 1, transport.SentCommands);
            }
            Assert.Equal(1f, part.Dimensions.X);
            await scene.UndoAsync();
            Assert.Empty(scene.World.Parts);
            Assert.Equal(originalSends + (release ? 4 : 2), transport.SentCommands);
            Assert.Empty(godot.Errors.Drain());

            void CheckIncumbent()
            {
                Assert.Equal(prior, scene.World.Construction);
                Assert.Equal(1f, part.Dimensions.X);
                Assert.Equal(1f, mesh.Scale.X);
                Assert.Equal(current, (plate.Transform, coil.Transform));
            }

            void CheckSpan(bool authored)
            {
                if (!collapseAtEntry)
                {
                    CheckBoardSpan(plate, coil, authored ? .265f : .14f);
                    return;
                }
                // The fixed anchor is .25 m, so the new .125 m endpoint opens down and places the midpoint at .1875 m.
                var expectedPlate = authored ? .25f : .125f;
                Assert.InRange(plate.Position.DistanceTo(Vector3.Up * expectedPlate), 0f, .001f);
                Assert.InRange(coil.Position.DistanceTo(Vector3.Up * (authored ? .25f : .1875f)), 0f, .001f);
                if (authored) Assert.Equal(Vector3.Zero, coil.Basis.Y);
                else Assert.InRange(coil.Basis.Y.DistanceTo(Vector3.Down * (.125f / .365f)), 0f, .003f);
            }
        }
        finally { Release(scene); }
    }

    private void PresentBrowserTerminal(Workshop scene, WorkshopActivationAnimationTests.NativeClient transport)
    {
        var period = WorkshopPulse.Deadline(transport.Schedule.Settings.PresentationRate, new(1));
        transport.AdvanceBrowserClockTo(new(transport.BrowserNow().Value + period.Value));
        // A schedule installed during this display frame admits the next Godot frame.
        godot.Engine.Iteration();
        scene.World._Process(0);
    }

    [Fact]
    public async Task HeldEmptyLoadCancelsResizeAndKeepsUndo()
    {
        var id = new PartId("spring");
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new MemoryStore { LoadReady = ready.Task };
        var (scene, client) = BenchScene(id, PlacementAnswer.Applied, store);
        try
        {
            var entry = InstallResizableOffsetBoard(scene);
            using var scope = DeclaredPhysics.Scoped([entry]);
            await scene.PlaceAsync(id, new(new(0f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None));
            var (part, plate, coil) = PresentOffsetBoard(scene, client, entry);
            var mesh = part.GetNode<Node3D>(BoardMesh);
            var prior = scene.World.Construction;
            var art = (part.Transform, plate.Transform, coil.Transform, part.Dimensions, mesh.Scale);
            var requests = client.EditCount;
            DragResizeX(scene, part, .25f);
            Assert.InRange(part.Dimensions.X, 1.47f, 1.53f);

            await SettleEditor(() => ObserveEditorCompletion(() => Action(scene, "Load")),
                release: () => ready.TrySetResult(), checkHeld: async loaded =>
                {
                    Assert.False(loaded.IsCompleted);
                    Assert.False(PaletteButton(scene, id).Disabled); // It stays on, and says that the last change is still being checked.
                    Assert.False(Assert.Single(Descendants<RotationGizmo>(scene)).Dragging);
                    Assert.Equal(art, (part.Transform, plate.Transform, coil.Transform, part.Dimensions, mesh.Scale));
                    Assert.Empty(EndGesture(scene, false));
                    PressKey(scene, Key.Escape);
                    await scene.UndoAsync();
                    Assert.Equal(requests, client.EditCount);
                    Assert.Equal(prior, scene.World.Construction);
                });
            Assert.Equal("No construction has been saved in this browser.", VisibleStatus(scene));
            Assert.False(PaletteButton(scene, id).Disabled);
            Assert.Equal(art, (part.Transform, plate.Transform, coil.Transform, part.Dimensions, mesh.Scale));
            Assert.Equal(requests, client.EditCount);
            await scene.UndoAsync();
            Assert.Empty(scene.World.Parts);
            Assert.Equal(requests + 1, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Fact]
    public async Task LoadDuringResizeRetainsNewParametersAndSpanOnReusedPart()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var id = new PartId("spring");
        var store = new MemoryStore();
        var scene = BenchSceneWithClient(id, () => Task.FromResult<IWorkshopClient>(transport.Client), store);
        scene.World.SetProcess(false);
        try
        {
            var entry = InstallResizableOffsetBoard(scene);
            using var scope = DeclaredPhysics.Scoped([entry]);
            await scene.PlaceAsync(id, new(new(0f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None));
            var part = Assert.Single(scene.World.Parts);
            var span = Assert.Single(entry.Presentation.Spans);
            var plate = part.GetNode<Node3D>(span.MovingNode);
            var coil = part.GetNode<Node3D>(span.SpanNode);
            PresentBrowserTerminal(scene, transport);
            CheckBoardSpan(plate, coil, .14f);
            var prior = scene.World.Construction;
            var authority = transport.Committed.Revision;
            var original = Assert.IsType<WorkshopGenericInstance>(Assert.Single(prior.Instances));
            var parameters = original.Parameters.ToDictionary();
            parameters[new(BoardWidth)] = 1.75f;
            parameters[new("initial_compression")] = .0625f;
            var saved = prior.WithInstance(RuntimeTestServices.Bundle, original with { Parameters = new(parameters) });
            store.Bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(saved, new(2)));

            var requests = transport.SentCommands;
            DragResizeX(scene, part, .125f);
            Assert.InRange(part.Dimensions.X, 1.22f, 1.28f);
            await HoldNativeEditorAcknowledgement(transport,
                () => ObserveEditorCompletion(() => Action(scene, "Load")), () =>
                {
                    Assert.Equal(requests + 1, transport.SentCommands);
                    Assert.Equal(prior, scene.World.Construction);
                    Assert.Equal(1f, part.Dimensions.X);
                    CheckBoardSpan(plate, coil, .14f);
                });
            Assert.Equal("Construction loaded. Ready to run.", VisibleStatus(scene));
            Assert.True(transport.Committed.Revision.Value > authority.Value);
            Assert.Same(part, Assert.Single(scene.World.Parts));
            Assert.Equal(saved.Instances, scene.World.Construction.Instances);
            CheckNewWidth();
            CheckBoardSpan(plate, coil, .2025f);
            Assert.Empty(EndGesture(scene, false));
            PressKey(scene, Key.Escape);
            CheckNewWidth();
            PresentBrowserTerminal(scene, transport);
            CheckBoardSpan(plate, coil, .0775f);
            await scene.UndoAsync();
            Assert.Equal(requests + 1, transport.SentCommands);
            Assert.Equal(saved.Instances, scene.World.Construction.Instances);
            Assert.Empty(godot.Errors.Drain());

            void CheckNewWidth()
            {
                Assert.Equal(1.75f, part.Dimensions.X);
                Assert.Equal(1.75f, part.GetNode<Node3D>(BoardMesh).Scale.X);
            }
        }
        finally { Release(scene); }
    }

    [Fact]
    public async Task SpringboardResetRestoresSpanAfterCommittedImpact()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var id = new PartId("spring");
        var scene = BenchSceneWithClient(id, () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness)));
        scene.World.SetProcess(false);
        try
        {
            var entry = InstallOffsetBoard(scene);
            using var scope = DeclaredPhysics.Scoped([entry]);
            var board = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(1), 0f, 3f, 0f, 0f, 0f, 0f, 1f);
            var ball = TennisBallTests.Ball(id: 2, y: 4f, mass: 1.5f);
            var construction = Install(scene, TennisBallTests.Scene(board, ball));
            var part = Assert.Single(scene.World.Parts, candidate => candidate.AuthoredId == board.Id);
            var span = Assert.Single(entry.Presentation.Spans);
            var plate = part.GetNode<Node3D>(span.MovingNode);
            var coil = part.GetNode<Node3D>(span.SpanNode);
            CheckBoardSpan(plate, coil, .265f);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await scene.World.RunWorkshop()).Result.Outcome);
            // A one-second stall guard permits contact and at least 2.5 cm of visible compression from the settled .14 m pose.
            for (var batch = 0; batch < 40 && plate.Position.Y > .115f; batch++)
            {
                await harness.Advance(3);
                scene.World._Process(0);
            }
            Assert.True(plate.Position.Y <= .115f);
            Assert.True(harness.Committed.Tick.Value > 0);
            CheckBoardSpan(plate, coil, plate.Position.Y);

            var reset = await scene.World.ResetWorkshop();
            Assert.True(reset.Applicable);
            Assert.Equal(WorkshopCommandOutcome.Applied, reset.Result.Outcome);
            Assert.Equal(construction, scene.World.Construction);
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            CheckBoardSpan(plate, coil, .265f);
            scene.World._Process(0);
            CheckBoardSpan(plate, coil, .14f);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    private static void CheckBoardSpan(Node3D plate, Node3D coil, float expectedPlate)
    {
        // The stock anchors are 7.5 cm below the plate and 30 cm below the part origin, with a 36.5 cm rest length.
        Assert.InRange(MathF.Abs(plate.Position.Y - expectedPlate), 0f, .001f);
        Assert.InRange(coil.Position.DistanceTo(new(0f, (expectedPlate - .075f - .3f) / 2f, 0f)), 0f, .001f);
        Assert.InRange(coil.Basis.Y.DistanceTo(new(0f, (expectedPlate - .075f + .3f) / .365f, 0f)), 0f, .003f);
    }

    [Fact]
    public async Task ApplyParametersDuringResizeCollapsesSpringOnCommittedAxes()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var id = new PartId("wound_spring");
        var scene = BenchSceneWithClient(id, () => Task.FromResult<IWorkshopClient>(transport.Client));
        scene.World.SetProcess(false);
        try
        {
            var entry = CollapsedResizeEntry(scene, id);
            var span = Assert.Single(entry.Presentation.Spans);
            var anchor = new Vector3(.8f, .25f, .4f);
            entry = entry with { Presentation = entry.Presentation with
            {
                Spans = [span with { FixedAnchor = new(anchor.X, anchor.Y, anchor.Z) }],
                Parameters = [.. entry.Presentation.Parameters,
                    new(span.MovingNode, PresentationProperty.LocalY, "winding_lead", 4f, 0f),
                    new(span.MovingNode, PresentationProperty.LocalZ, "stroke", .5f, 0f)]
            } };
            InstallSpanEntry(scene, entry);
            using var scope = DeclaredPhysics.Scoped([entry]);
            await scene.PlaceAsync(id, new(new(-2f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None), new(.6f, 1f, 1f));
            var part = Assert.Single(scene.World.Parts);
            var coil = part.GetNode<Node3D>(span.SpanNode);
            var marker = part.GetNode<MeshInstance3D>(span.MovingNode);
            var turn = coil.GetNode<MeshInstance3D>("Turn0");
            var prior = scene.World.Construction;
            var requests = transport.SentCommands;
            // A half-mark endpoint error starts to miss the attachment cue. A half-tube midpoint or
            // directed-length error separates the visible coil from its expected attachment by that clearance.
            var endpointClearance = marker.GetAabb().Size.Y * .5f;
            var coilClearance = CoilTubeRadius(turn) * .5f;
            var committedDelta = new Vector3(-.2f, .15f, -.1f);
            Assert.Equal(.6f, part.Dimensions.X);
            CheckOpen(committedDelta);
            var committedAxes = coil.Basis;
            CheckDistinctAxes(committedAxes, Basis.Identity);

            var apply = EditParameter(scene, "winding_lead", "0.0625");
            Assert.Single(Descendants<LineEdit>(Choices(scene)), input => input.Name == "stroke").Text = "0.8";
            DragResizeX(scene, part, -.175f);
            Assert.True(part.Dimensions.X < .6f, "Dragging inward must shrink the committed stroke.");
            var strokeDelta = part.Dimensions.X - .8f;
            CheckOpen(new(strokeDelta, .15f, strokeDelta * .5f));
            CheckDistinctAxes(coil.Basis, committedAxes);

            await HoldNativeEditorAcknowledgement(transport,
                () => ObserveEditorCompletion(() => apply.EmitSignal(Button.SignalName.Pressed)), () =>
                {
                    Assert.Equal(requests + 1, transport.SentCommands);
                    Assert.Equal(prior, scene.World.Construction);
                    Assert.Equal(.6f, part.Dimensions.X);
                    CheckOpen(committedDelta);
                    CheckCoilTransverseAxes(committedAxes, coil.Basis, turn);
                });

            Assert.Equal("Parameters updated.", VisibleStatus(scene));
            Assert.Same(part, Assert.Single(scene.World.Parts));
            Assert.Equal(.8f, part.Dimensions.X);
            Assert.Equal(.0625f, Assert.IsType<WorkshopGenericInstance>(
                Assert.Single(scene.World.Construction.Instances)).Parameters[new("winding_lead")]);
            CheckCollapsed(committedAxes);
            Assert.Empty(EndGesture(scene, false));
            PressKey(scene, Key.Escape);
            Assert.Equal(requests + 1, transport.SentCommands);
            CheckCollapsed(committedAxes);

            Assert.Empty(Select(scene, part));
            var reopen = EditParameter(scene, "stroke", "0.55");
            var collapsed = scene.World.Construction;
            await SettleEditor(() => ObserveEditorCompletion(() => reopen.EmitSignal(Button.SignalName.Pressed)));
            Assert.Equal("Parameters updated.", VisibleStatus(scene));
            Assert.Equal(.55f, part.Dimensions.X);
            var reopenedDelta = new Vector3(-.25f, 0f, -.125f);
            CheckOpen(reopenedDelta);
            CheckReopenedAxes(reopenedDelta.Normalized());
            var reopenedAxes = coil.Basis;
            await scene.UndoAsync();
            Assert.Equal(collapsed.Instances, scene.World.Construction.Instances);
            Assert.Equal(.8f, part.Dimensions.X);
            CheckCollapsed(reopenedAxes);
            await scene.UndoAsync();
            Assert.Equal(prior.Instances, scene.World.Construction.Instances);
            CheckOpen(committedDelta);
            CheckCoilTransverseAxes(committedAxes, coil.Basis, turn);
            await scene.UndoAsync();
            Assert.Empty(scene.World.Parts);
            Assert.Equal(requests + 5, transport.SentCommands);
            Assert.Empty(godot.Errors.Drain());

            void CheckCollapsed(Basis expected)
            {
                Assert.True(turn.IsVisibleInTree());
                Assert.True(marker.IsVisibleInTree());
                Assert.InRange(marker.Position.DistanceTo(anchor), 0f, endpointClearance);
                Assert.InRange(coil.Position.DistanceTo(anchor), 0f, coilClearance);
                Assert.Equal(Vector3.Zero, coil.Basis.Y);
                CheckCoilTransverseAxes(expected, coil.Basis, turn);
            }

            void CheckDistinctAxes(Basis first, Basis second)
            {
                // Each alternate frame shifts a point on the visible turn by more than one tube radius.
                var radius = CoilTurnRadius(turn);
                Assert.True(first.X.DistanceTo(second.X) * radius > CoilTubeRadius(turn));
                Assert.True(first.Z.DistanceTo(second.Z) * radius > CoilTubeRadius(turn));
            }

            void CheckReopenedAxes(Vector3 direction)
            {
                // From authored up to this horizontal direction, minimum rotation is a quarter turn
                // around their cross product. A twist would move the visible tube beyond its clearance.
                var axis = Vector3.Up.Cross(direction);
                CheckCoilTransverseAxes(new(QuarterTurn(Vector3.Right), direction, QuarterTurn(Vector3.Back)), coil.Basis, turn);

                Vector3 QuarterTurn(Vector3 vector) => axis.Cross(vector) + axis * axis.Dot(vector);
            }

            void CheckOpen(Vector3 delta)
            {
                // The first turn must stay visible on the near end of the signed axis with a right-handed basis.
                Assert.True(turn.IsVisibleInTree());
                Assert.True(marker.IsVisibleInTree());
                Assert.InRange(marker.Position.DistanceTo(anchor + delta), 0f, endpointClearance);
                Assert.InRange(coil.Position.DistanceTo(anchor + delta * .5f), 0f, coilClearance);
                Assert.InRange((coil.Basis.Y * span.RestLength).DistanceTo(delta), 0f, coilClearance);
                Assert.True(coil.Basis.Determinant() > 0f);
                Assert.True((turn.GlobalPosition - coil.GlobalPosition).Dot(delta.Normalized()) < 0f);
            }
        }
        finally { Release(scene); }
    }

    private static float CoilTurnRadius(MeshInstance3D turn) => new Vector2(turn.Position.X, turn.Position.Z).Length();

    private static float CoilTubeRadius(MeshInstance3D turn) => Assert.IsType<CylinderMesh>(turn.Mesh).TopRadius;

    private static void CheckCoilTransverseAxes(Basis expected, Basis actual, MeshInstance3D turn)
    {
        // At the visible turn radius, permit displacement of at most half the authored tube radius.
        // Mirroring a turn or carrying the abandoned diagonal preview moves its rim well beyond that clearance.
        var radius = CoilTurnRadius(turn);
        var clearance = CoilTubeRadius(turn) * .5f;
        Assert.InRange(expected.X.Normalized().DistanceTo(actual.X) * radius, 0f, clearance);
        Assert.InRange(expected.Z.Normalized().DistanceTo(actual.Z) * radius, 0f, clearance);
    }

    [Fact]
    public async Task ReleasedResizeRestoresPublishedCollapsedSpanBeforeRefusalAndAcceptance()
    {
        var id = new PartId("wound_spring");
        var (scene, client) = BenchScene(id, PlacementAnswer.Applied);
        try
        {
            var entry = CollapsedResizeEntry(scene, id);
            InstallSpanEntry(scene, entry);
            using var scope = DeclaredPhysics.Scoped([entry]);
            await scene.PlaceAsync(id, new(new(-2f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None));
            var part = Assert.Single(scene.World.Parts);
            var original = scene.World.Construction;
            var authored = Assert.IsType<WorkshopGenericInstance>(Assert.Single(original.Instances));
            var lead = new ParameterId("winding_lead");
            var values = new InstanceParameterCollection(authored.Parameters.Select(pair =>
                pair.Key == lead ? KeyValuePair.Create(lead, .125f) : pair));
            Assert.Empty(Apply(scene, part.AuthoredId, values));
            var prior = scene.World.Construction;
            var declaration = Assert.Single(entry.Presentation.Spans);
            var head = part.GetNode<Node3D>(entry.Presentation.Bodies[0].Node);
            var input = part.GetNode<Node3D>(declaration.MovingNode);
            var coil = part.GetNode<Node3D>(declaration.SpanNode);
            var authoredY = head.Position.Y;
            PresentInstalledFrame(scene, client);
            Assert.InRange(MathF.Abs(authoredY - head.Position.Y - .125f), 0f, .001f);
            var art = (Root: part.Transform, Head: head.Transform, Input: input.Transform, Coil: coil.Transform,
                Size: part.Dimensions, Radius: part.PickRadius);
            Assert.Equal(input.Position, coil.Position);
            Assert.Equal(Vector3.Zero, coil.Basis.Y);
            var requests = client.EditCount;
            var authority = scene.World.WorkshopRead.Revision;

            Open();
            Assert.Empty(EndGesture(scene, true));
            CheckIncumbent();
            Assert.Equal(requests, client.EditCount);

            var start = Open();
            using (var returned = new InputEventMouseMotion { Position = start })
                scene._Input(returned);
            Assert.Equal(art.Size, part.Dimensions);
            Assert.Empty(EndGesture(scene, false));
            CheckIncumbent();
            Assert.Equal(requests, client.EditCount);

            HoldOpen(PlacementAnswer.Rejected, requests + 1);
            client.Complete();
            CheckIncumbent();
            Assert.Equal("Placement rejected: InvalidConstruction", VisibleStatus(scene));

            var requested = HoldOpen(PlacementAnswer.Applied, requests + 2);
            client.Complete();
            Assert.Equal(requested, part.Dimensions.X);
            Assert.InRange(MathF.Abs(input.Position.X - requested), 0f, .001f);
            var committed = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Assert.Equal(.125f, committed.Parameters[lead]);
            var opened = coil.Transform;
            Assert.True(opened.Basis.Y.Length() > .2f);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await scene.World.RunWorkshop()).Result.Outcome);
            var reset = await scene.World.ResetWorkshop();
            Assert.True(reset.Applicable);
            Assert.Equal(WorkshopCommandOutcome.Applied, reset.Result.Outcome);
            Assert.Equal(opened, coil.Transform);

            Assert.Empty(Undo(scene));
            Assert.Equal(prior.Instances, scene.World.Construction.Instances);
            Assert.Equal(art.Size, part.Dimensions);
            Assert.Equal(art.Input.Origin, coil.Position);
            Assert.Equal(Vector3.Zero, coil.Basis.Y);
            CheckCoilTransverseAxes(opened.Basis, coil.Basis, coil.GetNode<MeshInstance3D>("Turn0"));
            Assert.Empty(Undo(scene));
            Assert.Equal(original.Instances, scene.World.Construction.Instances);
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Parts);
            Assert.Equal(requests + 5, client.EditCount);
            Assert.Empty(godot.Errors.Drain());

            Vector2 Open()
            {
                Assert.Empty(Select(scene, part));
                var screen = DragResizeX(scene, part, -.2f);
                Assert.InRange(part.Dimensions.X, .37f, .43f);
                var end = input.Position;
                Assert.InRange(coil.Position.DistanceTo((end + art.Input.Origin) * .5f), 0f, .001f);
                Assert.True(coil.Basis.X.DistanceTo(art.Coil.Basis.X) > .5f);
                return screen;
            }

            float HoldOpen(PlacementAnswer answer, int expectedRequests)
            {
                Open();
                var width = part.Dimensions.X;
                client.Answer = answer;
                client.HoldNextCompletion = true;
                Assert.Empty(EndGesture(scene, false));
                Assert.True(client.HasHeldCompletion);
                Assert.Equal(expectedRequests, client.EditCount);
                Assert.Equal(WorkshopSimulationPhase.Admitting, scene.World.WorkshopPhase);
                CheckIncumbent();
                var candidate = Assert.IsType<WorkshopConstruction>(client.Commands[^1].Construction);
                var instance = Assert.IsType<WorkshopGenericInstance>(Assert.Single(candidate.Instances));
                Assert.Equal(width, instance.Parameters[new("stroke")]);
                Assert.Equal(.125f, instance.Parameters[lead]);
                return width;
            }

            void CheckIncumbent()
            {
                Assert.Equal(prior, scene.World.Construction);
                Assert.Equal(authority, scene.World.WorkshopRead.Revision);
                Assert.Equal(art, (part.Transform, head.Transform, input.Transform, coil.Transform, part.Dimensions, part.PickRadius));
            }
        }
        finally
        {
            if (client.HasHeldCompletion) client.Complete();
            Release(scene);
        }
    }

    private static BundleEntry CollapsedResizeEntry(Workshop scene, PartId id)
    {
        var original = scene.World.Registry.Physics.Single(entry => entry.Metadata.Id == id.Value);
        var declaration = original.Presentation;
        const string inputPath = "Visual/Mark0";
        var artwork = scene.World.Registry.Definitions[id].Scene!.Instantiate<Node3D>();
        Vector3 marker;
        try { marker = artwork.GetNode<Node3D>(inputPath).Position; }
        finally { artwork.Free(); }
        var span = Assert.Single(declaration.Spans) with
        {
            MovingNode = inputPath, MovingAnchor = default, FixedAnchor = new(.8f, marker.Y, marker.Z)
        };
        var parameters = declaration.Parameters.Select(parameter => parameter.Node == inputPath
            ? parameter with { Property = PresentationProperty.LocalX, Multiplier = 1f, Offset = 0f } : parameter).ToArray();
        var bodies = declaration.Bodies.Select((body, index) => index == 0
            ? body with { RestOffset = new(0f, .125f, 0f) } : body).ToArray();
        return original with { Presentation = declaration with
        {
            Bodies = bodies, Spans = [span], Parameters = parameters, ResizeAxes = PresentationAxes.X,
            Sizing = new(new(.8f, 1f, 1f), System.Numerics.Vector3.Zero, new(declaration.PickRadius, 0f, 0f),
                [new("stroke", PresentationAxes.X)])
        } };
    }

    [Fact]
    public async Task ReleasedSnappedRotationCommitsSignedAxisAfterHeldGesture()
    {
        var id = new PartId("spring");
        var (scene, client) = BenchScene(id, PlacementAnswer.Applied);
        try
        {
            var entry = InstallOffsetBoard(scene);
            using var scope = DeclaredPhysics.Scoped([entry]);
            await scene.PlaceAsync(id, new(new(-2f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None));
            var (part, child, span) = PresentOffsetBoard(scene, client, entry);
            var original = scene.World.Construction;
            var art = (part.Transform, child.Transform, span.Transform);
            var requests = client.EditCount;
            Assert.Empty(Select(scene, part));
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            DragSelectedGizmo(scene, part, camera, move: false, snap: true);
            CheckSignedAxes();
            client.HoldNextCompletion = true;
            Assert.Empty(EndGesture(scene, false));
            Assert.True(client.HasHeldCompletion);
            Assert.Equal(requests + 1, client.EditCount);
            Assert.Equal(original, scene.World.Construction);
            Assert.Equal(art, (part.Transform, child.Transform, span.Transform));
            client.Complete();
            CheckSignedAxes();
            Assert.Equal(art.Item1.Origin, part.Position);
            Assert.Empty(Undo(scene));
            Assert.Equal(original.Instances, scene.World.Construction.Instances);
            Assert.Equal(art.Item1, part.Transform);
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Parts);
            Assert.Empty(godot.Errors.Drain());

            void CheckSignedAxes()
            {
                // A +30 degree world-Y snap moves right toward -Z and forward toward +X.
                const float cosine30 = .8660254f;
                Assert.InRange(part.Basis.X.DistanceTo(new(cosine30, 0f, -.5f)), 0f, .001f);
                Assert.InRange(part.Basis.Y.DistanceTo(Vector3.Up), 0f, .001f);
                Assert.InRange(part.Basis.Z.DistanceTo(new(.5f, 0f, cosine30)), 0f, .001f);
            }
        }
        finally
        {
            if (client.HasHeldCompletion) client.Complete();
            Release(scene);
        }
    }

    private static Vector2 DragResizeX(Workshop scene, MachinePart part, float metres)
    {
        var camera = Assert.Single(Descendants<Camera3D>(scene));
        var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
        Action(scene, "Resize mode");
        gizmo.Follow(part, true, camera);
        var start = camera.UnprojectPosition(gizmo.HandlePosition(0));
        Assert.Empty(Click(scene, start));
        Assert.True(gizmo.Dragging);
        var along = camera.UnprojectPosition(part.GlobalPosition + part.GlobalBasis.X) - camera.UnprojectPosition(part.GlobalPosition);
        using var motion = new InputEventMouseMotion { Position = start + along * metres };
        scene._Input(motion);
        Assert.True(gizmo.Dragging);
        return start;
    }

    public enum SelectedPoseGesture { Rotate, Depth, Layer, Slide, LiftStep, LiftDrag }

    [Theory]
    [InlineData(SelectedPoseGesture.Rotate)]
    [InlineData(SelectedPoseGesture.Depth)]
    [InlineData(SelectedPoseGesture.Layer)]
    [InlineData(SelectedPoseGesture.Slide)]
    [InlineData(SelectedPoseGesture.LiftStep)]
    [InlineData(SelectedPoseGesture.LiftDrag)]
    public void SelectedPoseGestureCommitsOneUndo(SelectedPoseGesture gesture)
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var previous = scene.World.Construction;
            var initialPosition = part.Position;
            var initialRotation = part.Quaternion;
            var requests = client.EditCount;
            var expectedDelta = PerformSelectedPoseGesture(scene, part, gesture);
            if (gesture == SelectedPoseGesture.Rotate)
            {
                var initial = new Basis(initialRotation);
                var actual = new Basis(part.Quaternion);
                // A negative world-Y quarter turn sends the right axis towards +Z and leaves up fixed.
                Assert.InRange(actual.X.DistanceTo(new Vector3(-initial.X.Z, initial.X.Y, initial.X.X)), 0f, .001f);
                Assert.InRange(actual.Y.DistanceTo(new Vector3(-initial.Y.Z, initial.Y.Y, initial.Y.X)), 0f, .001f);
            }
            else
                Assert.InRange(part.Position.DistanceTo(initialPosition + expectedDelta), 0f, .025f); // Distinguish the moved axis and dock.

            Assert.Equal(requests + 1, client.EditCount);
            Assert.Empty(Undo(scene));
            Assert.Equal(previous.Instances, scene.World.Construction.Instances);
            Assert.Equal(initialPosition, part.Position);
            Assert.Equal(initialRotation, part.Quaternion);
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Parts);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    private static Vector3 PerformSelectedPoseGesture(Workshop scene, MachinePart part, SelectedPoseGesture gesture)
    {
        switch (gesture)
        {
            case SelectedPoseGesture.Rotate:
                Action(scene, "Turn 90°");
                return Vector3.Zero;
            case SelectedPoseGesture.Depth:
                using (var key = new InputEventKey { Pressed = true, Keycode = Key.Pageup })
                    Assert.Empty(Input(scene, key));
                return Vector3.Back * .5f;
            case SelectedPoseGesture.Layer:
                Assert.Single(Descendants<SpinBox>(scene), field => field.Name == "LayerDepth").Value = 1f;
                Action(scene, "Move selected here");
                return Vector3.Back;
            case SelectedPoseGesture.Slide:
                var camera = Assert.Single(Descendants<Camera3D>(scene));
                Assert.Empty(Click(scene, camera.UnprojectPosition(part.GlobalPosition)));
                using (var motion = new InputEventMouseMotion { Position = camera.UnprojectPosition(part.GlobalPosition + Vector3.Right * .8f) })
                    Assert.Empty(Input(scene, motion));
                Assert.Empty(EndGesture(scene, false));
                return Vector3.Right * .8f;
            case SelectedPoseGesture.LiftStep:
                Action(scene, "↑");
                return Vector3.Up * .5f;
            case SelectedPoseGesture.LiftDrag:
                using (var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true })
                    ActionButton(scene, "↕ Lift").EmitSignal(Control.SignalName.GuiInput, press);
                var view = Assert.Single(Descendants<Camera3D>(scene));
                var rise = view.UnprojectPosition(part.GlobalPosition + Vector3.Up) - view.UnprojectPosition(part.GlobalPosition);
                using (var lift = new InputEventMouseMotion { Position = scene.GetViewport().GetMousePosition() + rise * .75f })
                    scene._Input(lift);
                Assert.Empty(EndGesture(scene, false));
                return Vector3.Up * .75f;
            default:
                throw new ArgumentOutOfRangeException(nameof(gesture));
        }
    }

    [Fact]
    public void LocalRevisionLimitReturnsTypedApplicableRefusalForLiveAuthority()
    {
        Assert.Null(MachineWorld.ConstructionRevisionRefusal(new(ulong.MaxValue - 1), retired: false));
        var revision = new ConstructionRevision(ulong.MaxValue);
        var result = new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted);
        Assert.Equal(new WorkshopCompletion(result, true), MachineWorld.ConstructionRevisionRefusal(revision, retired: false));
        Assert.Equal(new WorkshopCompletion(result, false), MachineWorld.ConstructionRevisionRefusal(revision, retired: true));
    }

    [Theory]
    [InlineData(WorkshopCommandKind.Run)]
    [InlineData(WorkshopCommandKind.Pause)]
    [InlineData(WorkshopCommandKind.Resume)]
    public void CanonicalExhaustedAuthorityReceiptDisablesRecovery(WorkshopCommandKind kind)
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            Action(scene, "Menu");
            if (kind is WorkshopCommandKind.Pause or WorkshopCommandKind.Resume) Phase(scene, WorkshopSimulationPhase.Running);
            if (kind == WorkshopCommandKind.Resume) Phase(scene, WorkshopSimulationPhase.Paused);
            var previous = scene.World.Construction;
            var requests = client.Commands.Count;
            Assert.Equal(WorkshopCommandResultRules.AuthorityCommandPhase(kind), scene.World.WorkshopPhase);
            client.Revision = new(ulong.MaxValue);
            switch (kind)
            {
                case WorkshopCommandKind.Run: RunButton(scene).EmitSignal(Button.SignalName.Pressed); break;
                case WorkshopCommandKind.Pause: Action(scene, "Pause"); break;
                case WorkshopCommandKind.Resume: Action(scene, "Resume"); break;
            }
            Assert.Equal(kind, Assert.Single(client.Commands.Skip(requests)).Kind);
            var response = client.LastAcknowledgement;
            Assert.Equal(WorkshopResponseKind.Acknowledgement, response.Kind);
            Assert.Equal(WorkshopSimulationPhase.Faulted, response.Phase);
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted), response.Result);
            Assert.Equal(new AuthorityRevision(ulong.MaxValue), response.Read.Revision);
            Assert.Equal(previous, scene.World.Construction);
            AssertTerminalRecovery(scene, client);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Theory]
    [InlineData(WorkshopRejection.IdentityExhausted)]
    [InlineData(WorkshopRejection.InvalidRead)]
    public void AutonomousFaultReachesEditorThroughPhysicalPublication(WorkshopRejection reason)
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            Action(scene, "Menu");
            if (reason == WorkshopRejection.IdentityExhausted) client.Revision = new(ulong.MaxValue - 1);
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
            var running = client.LastAcknowledgement.Read;
            Assert.Equal(client.Revision, running.Revision);
            if (reason == WorkshopRejection.IdentityExhausted) Assert.Equal(ulong.MaxValue, running.Revision.Value);
            var requests = client.Commands.Count;
            var response = client.LastAcknowledgement with
            {
                Sequence = default, Kind = WorkshopResponseKind.Read, Publication = new(1),
                Phase = WorkshopSimulationPhase.Faulted, Result = new(WorkshopCommandOutcome.Faulted, reason)
            };
            client.NextRead = WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(response));
            scene.World._Process(0);
            scene._Process(0);
            Assert.Null(client.NextRead);
            Assert.Equal(running.Revision, scene.World.WorkshopRead.Revision);
            Assert.Equal(running.Tick, scene.World.WorkshopRead.Tick);
            Assert.Equal(WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
            Assert.Equal(reason, scene.World.AuthorityFault);
            Assert.Equal(requests, client.Commands.Count);
            if (reason == WorkshopRejection.IdentityExhausted) AssertTerminalRecovery(scene, client);
            else
            {
                Assert.Equal("The machine stopped because of a fault in the game. Reset to try again.", VisibleStatus(scene));
                Assert.False(RunButton(scene).Disabled);
                var reset = ActionButton(scene, "↶ Reset");
                Assert.True(reset.IsVisibleInTree());
                Assert.False(reset.Disabled);
                reset.EmitSignal(Button.SignalName.Pressed);
                Assert.Equal(WorkshopCommandKind.Reset, Assert.Single(client.Commands.Skip(requests)).Kind);
                Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
                Assert.Equal(WorkshopRejection.None, scene.World.AuthorityFault);
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    private static void AssertTerminalRecovery(Workshop scene, PlacementClient client)
    {
        const string recovery = "The machine stopped because of a fault in the game. Reload to continue.";
        Assert.Equal(WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
        Assert.Equal(WorkshopRejection.IdentityExhausted, scene.World.AuthorityFault);
        Assert.Equal(recovery, VisibleStatus(scene));
        var requests = client.Commands.Count;
        var play = RunButton(scene);
        Assert.True(play.IsVisibleInTree());
        Assert.True(play.Disabled);
        play.EmitSignal(Button.SignalName.Pressed);
        foreach (var label in new[] { "↶ Reset", "Pause", "Resume", "Step" })
        {
            var button = ActionButton(scene, label);
            Assert.True(button.IsVisibleInTree());
            Assert.True(button.Disabled);
            button.EmitSignal(Button.SignalName.Pressed);
            Assert.Equal(recovery, VisibleStatus(scene));
        }
        Action(scene, "Save");
        Assert.Equal(recovery, VisibleStatus(scene));
        Action(scene, "Load");
        Assert.Equal(recovery, VisibleStatus(scene));
        Assert.Equal(requests, client.Commands.Count);
    }

    [Fact]
    public void ExhaustedResetKeepsVisibleReloadGuidanceAcrossSaveAndLoad()
    {
        var store = new MemoryStore();
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied, store);
        try
        {
            Assert.Empty(ClickBench(scene));
            var previous = scene.World.Construction;
            client.Answer = PlacementAnswer.Faulted;
            Action(scene, "Turn 90°");
            Assert.Equal("The machine stopped because of a fault in the game. Reset to try again.", VisibleStatus(scene));
            Action(scene, "Menu");
            var reset = ActionButton(scene, "↶ Reset");
            Assert.True(reset.IsVisibleInTree());
            Assert.False(reset.Disabled);
            client.Answer = PlacementAnswer.Exhausted;
            reset.EmitSignal(Button.SignalName.Pressed);
            const string recovery = "The machine stopped because of a fault in the game. Reload to continue.";
            Assert.Equal(WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
            Assert.Equal(WorkshopRejection.IdentityExhausted, scene.World.AuthorityFault);
            Assert.Equal(recovery, VisibleStatus(scene));
            Assert.True(reset.IsVisibleInTree());
            Assert.True(reset.Disabled);
            Assert.True(RunButton(scene).Disabled);
            Assert.Equal(previous, scene.World.Construction);
            Assert.Single(client.Commands, command => command.Kind == WorkshopCommandKind.Reset);
            var requests = client.Commands.Count;
            Action(scene, "Save");
            Assert.Equal(recovery, VisibleStatus(scene));
            Action(scene, "Load");
            Assert.Equal(recovery, VisibleStatus(scene));
            reset.EmitSignal(Button.SignalName.Pressed);
            Assert.Equal(requests, client.Commands.Count);
            Assert.Empty(store.Bytes);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    public enum PendingEditorCommand { AcceptedPuzzle, RefusedPuzzle, Run, Reset, Save, Load }

    [Theory]
    [InlineData(PendingEditorCommand.AcceptedPuzzle)]
    [InlineData(PendingEditorCommand.RefusedPuzzle)]
    [InlineData(PendingEditorCommand.Run)]
    [InlineData(PendingEditorCommand.Reset)]
    [InlineData(PendingEditorCommand.Save)]
    [InlineData(PendingEditorCommand.Load)]
    public void LevelAndLayerControlsAnswerDuringAWaitAndAreOffDuringARun(PendingEditorCommand command)
    {
        var storageReady = new TaskCompletionSource();
        var store = new MemoryStore();
        if (command == PendingEditorCommand.Save) store.SaveReady = storageReady.Task;
        if (command == PendingEditorCommand.Load) store.LoadReady = storageReady.Task;
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied, store);
        try
        {
            Assert.Empty(ClickBench(scene));
            var previous = scene.World.Construction;
            var selected = Assert.Single(scene.World.Parts);
            Action(scene, "Menu");
            Action(scene, "Fine rotate");
            var picker = Assert.Single(Descendants<OptionButton>(scene),
                node => node.Name == WorkshopUiControlBoundary.NodeName(WorkshopUiControl.LevelPicker));
            var layer = Assert.Single(Descendants<OptionButton>(scene), node => node.Name == "LayerPicker");
            var depth = Assert.Single(Descendants<SpinBox>(scene), node => node.Name == "LayerDepth");
            var move = ActionButton(scene, "Move selected here");
            Assert.True(picker.IsVisibleInTree() && layer.IsVisibleInTree() && depth.IsVisibleInTree());
            Assert.Equal((false, false, true, false), (picker.Disabled, layer.Disabled, depth.Editable, move.Disabled));
            var lesson = new PuzzleId("first_principles");
            var installed = picker.Selected;
            var index = Enumerable.Range(0, picker.ItemCount).Single(i => picker.GetItemText(i) == PuzzleCatalogue.Presentation(lesson).Title);
            var requests = client.Commands.Count;
            client.Answer = command == PendingEditorCommand.RefusedPuzzle ? PlacementAnswer.Rejected : PlacementAnswer.Applied;
            var waitsOnStorage = command is PendingEditorCommand.Save or PendingEditorCommand.Load;
            client.HoldNextCompletion = !waitsOnStorage;
            switch (command)
            {
                case PendingEditorCommand.Run: RunButton(scene).EmitSignal(Button.SignalName.Pressed); break;
                case PendingEditorCommand.Reset: Action(scene, "↶ Reset"); break;
                case PendingEditorCommand.Save: Action(scene, "Save"); break;
                case PendingEditorCommand.Load: Action(scene, "Load"); break;
                default:
                    picker.Select(index);
                    picker.EmitSignal(OptionButton.SignalName.ItemSelected, index);
                    break;
            }
            Assert.Equal(requests + (waitsOnStorage ? 0 : 1), client.Commands.Count);
            scene._Process(0);
            var runs = command == PendingEditorCommand.Run;
            Assert.Equal((runs, runs, !runs, runs), (picker.Disabled, layer.Disabled, depth.Editable, move.Disabled));
            Assert.False(RunButton(scene).Disabled);
            if (!runs)
            {
                var shown = depth.Value;
                depth.Value = shown + 1;
                Assert.Contains("still being checked", VisibleStatus(scene), StringComparison.Ordinal);
                Assert.Equal(shown, depth.Value);
            }
            Assert.Equal(requests + (waitsOnStorage ? 0 : 1), client.Commands.Count);
            Assert.Equal(previous, scene.World.Construction);
            if (waitsOnStorage) storageReady.SetResult();
            else client.Complete();
            if (command == PendingEditorCommand.Run)
            {
                Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
                Assert.Equal((true, true, false, true), (picker.Disabled, layer.Disabled, depth.Editable, move.Disabled));
                RunButton(scene).EmitSignal(Button.SignalName.Pressed);
                Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            }
            else if (command == PendingEditorCommand.AcceptedPuzzle)
            {
                Assert.Equal(lesson, scene.World.Construction.Puzzle.Id);
                Assert.Equal(index, picker.Selected);
                Assert.False(GodotObject.IsInstanceValid(selected));
                Assert.DoesNotContain(scene.Diagnostics.Snapshot(), entry => entry is WorkshopFaultDiagnostic { Site: FaultSite.UiHandler });
            }
            else
            {
                Assert.Equal(installed, picker.Selected);
                Assert.Equal(previous, scene.World.Construction);
                switch (command)
                {
                    case PendingEditorCommand.RefusedPuzzle:
                        Assert.Equal("Placement rejected: InvalidConstruction", VisibleStatus(scene));
                        break;
                    case PendingEditorCommand.Save:
                        Assert.Equal(WorkshopCommandKind.Save, Assert.Single(client.Commands.Skip(requests)).Kind);
                        Assert.NotEmpty(store.Bytes);
                        break;
                    case PendingEditorCommand.Load:
                        Assert.Equal("No construction has been saved in this browser.", VisibleStatus(scene));
                        Assert.Equal(requests, client.Commands.Count);
                        break;
                    case PendingEditorCommand.Reset:
                        Assert.Equal(WorkshopCommandKind.Reset, Assert.Single(client.Commands.Skip(requests)).Kind);
                        Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
                        break;
                }
            }
            Assert.Equal((false, false, true, false), (picker.Disabled, layer.Disabled, depth.Editable, move.Disabled));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    private static Button RunButton(Workshop scene) => Assert.Single(Descendants<Button>(scene),
        button => button.Name == WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Run));

    public enum RunPreviewGesture { Slide, Lift, Gizmo }

    [Theory]
    [InlineData(RunPreviewGesture.Slide)]
    [InlineData(RunPreviewGesture.Lift)]
    [InlineData(RunPreviewGesture.Gizmo)]
    public void RunCancelsNativeEditPreviewBeforeItsOnlyCommand(RunPreviewGesture gesture)
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var previous = scene.World.Construction;
            var artwork = (part.Transform, part.Dimensions);
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            switch (gesture)
            {
                case RunPreviewGesture.Slide:
                    Assert.Empty(Select(scene, part));
                    using (var slide = new InputEventMouseMotion { Position = camera.UnprojectPosition(part.GlobalPosition + Vector3.Right) })
                        Assert.Empty(Input(scene, slide));
                    break;
                case RunPreviewGesture.Lift:
                    using (var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true })
                        ActionButton(scene, "↕ Lift").EmitSignal(Control.SignalName.GuiInput, press);
                    var rise = camera.UnprojectPosition(part.GlobalPosition + Vector3.Up) - camera.UnprojectPosition(part.GlobalPosition);
                    using (var lift = new InputEventMouseMotion { Position = scene.GetViewport().GetMousePosition() + rise })
                        scene._Input(lift);
                    break;
                case RunPreviewGesture.Gizmo:
                    DragResizeX(scene, part, .5f);
                    break;
            }
            Assert.NotEqual(artwork, (part.Transform, part.Dimensions));
            var requests = client.Commands.Count;
            client.HoldNextCompletion = true;
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Assert.Equal(WorkshopCommandKind.Run, Assert.Single(client.Commands.Skip(requests)).Kind);
            Assert.Equal(WorkshopSimulationPhase.Starting, scene.World.WorkshopPhase);
            Assert.Equal(previous, scene.World.Construction);
            Assert.Equal(artwork, (part.Transform, part.Dimensions));
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(requests + 1, client.Commands.Count);
            client.Complete();
            Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
            Assert.Equal(artwork, (part.Transform, part.Dimensions));
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Parts);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Fact]
    public void ReturnedOffGridSlideAndLiftClearSnapWithoutDocking()
    {
        var detector = new PartId("ball_detector");
        var pipe = new PartId("pipe");
        var (scene, client) = BenchScene(detector, PlacementAnswer.Applied);
        try
        {
            var definitions = scene.World.Registry.Definitions;
            var inlet = TubeMouths.Of(definitions[detector], TubeMouths.Start).Position;
            var outlet = TubeMouths.Of(definitions[pipe], TubeMouths.End).Position;
            var joined = new Vector3(.057f, 3f, 0f);
            var tube = joined + inlet - outlet;
            var source = WorkshopInput.Generic(RuntimeTestServices.Bundle, pipe, new(90), tube.X, tube.Y, tube.Z, 0f, 0f, 0f, 1f);
            var receiver = WorkshopInput.Generic(RuntimeTestServices.Bundle, detector, new(91), .23f, 3f, 0f, 0f, 0f, 0f, 1f);
            var installed = Install(scene, scene.World.Construction with { Instances = new(source, receiver) });
            var part = scene.World.Parts.Single(part => part.PartId == detector);
            var original = part.Transform;
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var initialPointer = camera.UnprojectPosition(part.GlobalPosition);
            var movedPointer = camera.UnprojectPosition(new Vector3(0f, 3f, 0f));
            var count = client.EditCount;
            void SlideTo(Vector2 point)
            {
                using var motion = new InputEventMouseMotion { Position = point };
                Assert.Empty(Input(scene, motion));
                scene._Process(0);
            }
            Assert.Empty(Select(scene, part));
            SlideTo(movedPointer);
            var marker = Assert.Single(Descendants<MeshInstance3D>(scene), mesh => mesh.Name == "SnapSocketMarker");
            Assert.True(marker.Visible);
            SlideTo(initialPointer);
            Assert.False(marker.Visible);
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(count, client.EditCount);
            Assert.Equal(original, part.Transform);

            using (var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true })
                ActionButton(scene, "↕ Lift").EmitSignal(Control.SignalName.GuiInput, press);
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(count, client.EditCount);
            Assert.Equal(installed, scene.World.Construction);
            Assert.Equal(original, part.Transform);

            // Lift onto the actual mouth height before returning to the authored, off-grid start.
            using (var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true })
                ActionButton(scene, "↕ Lift").EmitSignal(Control.SignalName.GuiInput, press);
            var liftStart = scene.GetViewport().GetMousePosition();
            var rise = camera.UnprojectPosition(part.GlobalPosition + Vector3.Up) - initialPointer;
            using (var lift = new InputEventMouseMotion { Position = liftStart + rise * .08f })
                scene._Input(lift);
            scene._Process(0);
            Assert.True(marker.Visible);
            Assert.True(part.Position.Y > original.Origin.Y);
            Assert.Equal(count, client.EditCount);
            using (var returned = new InputEventMouseMotion { Position = liftStart })
                scene._Input(returned);
            scene._Process(0);
            Assert.False(marker.Visible);
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(count, client.EditCount);
            Assert.Equal(original, part.Transform);

            Assert.Empty(Select(scene, part));
            SlideTo(movedPointer);
            Assert.True(marker.Visible);
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(count + 1, client.EditCount);
            // A millimetre detects the difference between the actual non-grid mouth and the grid-only candidate.
            Assert.InRange(part.Position.DistanceTo(joined), 0f, .001f);
            Assert.Empty(Undo(scene));
            Assert.Equal(installed.Instances, scene.World.Construction.Instances);
            Assert.Equal(original, part.Transform);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    public enum CappedEditorAction { Place, Delete, Connect, Atmosphere }

    [Theory]
    [InlineData(CappedEditorAction.Place)]
    [InlineData(CappedEditorAction.Delete)]
    [InlineData(CappedEditorAction.Connect)]
    [InlineData(CappedEditorAction.Atmosphere)]
    public void RefusedUndoableEditAtCapacityPreservesBothHistoryEnds(CappedEditorAction action)
    {
        var wall = new PartId("wall");
        var (scene, client) = BenchScene(wall, PlacementAnswer.Applied);
        try
        {
            var source = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("battery"), new(90), -4f, 3f, 0f, 0f, 0f, 0f, 1f);
            var receiver = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("cannon"), new(91), 4f, 3f, 0f, 0f, 0f, 0f, 1f);
            var seed = Install(scene, scene.World.Construction with { Instances = new(source, receiver) });
            Assert.Empty(ClickBench(scene));
            var incumbent = scene.World.Parts.Single(part => part.PartId == wall);
            for (var edit = 1; edit <= 39; edit++)
                Assert.Empty(Apply(scene, incumbent.AuthoredId, new(
                    [new(new("width"), 3f + edit / 16f), new(new("height"), 2f), new(new("thickness"), .25f)])));
            var previous = scene.World.Construction;
            var art = (incumbent.Transform, incumbent.Dimensions);
            Assert.Equal(5.4375f, incumbent.Dimensions.X);
            var requests = client.EditCount;
            client.Answer = PlacementAnswer.Rejected;
            InvokeUndoableEdit(scene, action, incumbent, source.Id, receiver.Id);
            Assert.Equal(requests + 1, client.EditCount);
            Assert.Equal("Placement rejected: InvalidConstruction", VisibleStatus(scene));
            Assert.Equal(previous, scene.World.Construction);
            Assert.Equal(art, (incumbent.Transform, incumbent.Dimensions));
            Assert.Equal((WorkshopSimulationPhase.Building, WorkshopTransportState.Ready),
                (scene.World.WorkshopPhase, scene.World.TransportState));
            var refused = Assert.IsType<WorkshopConstruction>(client.Commands[^1].Construction);

            client.Answer = PlacementAnswer.Applied;
            Assert.Empty(Undo(scene));
            Assert.Equal(5.375f, incumbent.Dimensions.X);
            for (var index = 0; index < 39; index++) Assert.Empty(Undo(scene));
            Assert.Equal(seed.Instances, scene.World.Construction.Instances);

            // Restore the same starting scene through native authority, without recording an editor action.
            Install(scene, previous);
            var beforeRetry = client.EditCount;
            incumbent = scene.World.Parts.Single(part => part.PartId == wall);
            InvokeUndoableEdit(scene, action, incumbent, source.Id, receiver.Id);
            Assert.Equal(beforeRetry + 1, client.EditCount);
            var accepted = scene.World.Construction;
            Assert.Equal((refused.Instances, refused.Connections, refused.Atmosphere),
                (accepted.Instances, accepted.Connections, accepted.Atmosphere));
            Assert.NotEqual((previous.Instances, previous.Connections, previous.Atmosphere),
                (accepted.Instances, accepted.Connections, accepted.Atmosphere));
            Assert.Empty(Undo(scene));
            Assert.Equal((previous.Instances, previous.Connections, previous.Atmosphere),
                (scene.World.Construction.Instances, scene.World.Construction.Connections, scene.World.Construction.Atmosphere));
            Assert.Empty(Undo(scene));
            Assert.Equal(beforeRetry + 2, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    private static void InvokeUndoableEdit(Workshop scene, CappedEditorAction action, MachinePart wall, GpuBodyId source, GpuBodyId receiver)
    {
        switch (action)
        {
            case CappedEditorAction.Place:
                Choose(scene, new("rope_anchor"));
                var camera = Assert.Single(Descendants<Camera3D>(scene));
                Assert.Empty(Click(scene, camera.UnprojectPosition(BenchMiddle with { X = -5.8f })));
                break;
            case CappedEditorAction.Delete:
                Assert.Empty(Select(scene, wall));
                Action(scene, "Remove");
                break;
            case CappedEditorAction.Connect:
                var battery = scene.World.Parts.Single(part => part.AuthoredId == source);
                var cannon = scene.World.Parts.Single(part => part.AuthoredId == receiver);
                Assert.Empty(Select(scene, battery));
                Assert.Single(Descendants<Button>(Choices(scene)), button =>
                    button.HasMeta("socket") && button.GetMeta("socket").AsString() == new PortId("Supply").Value)
                    .EmitSignal(Button.SignalName.Pressed);
                Assert.Empty(Target(scene, cannon));
                Assert.Single(Descendants<Button>(Choices(scene)), button => button.HasMeta("socket"))
                    .EmitSignal(Button.SignalName.Pressed);
                break;
            case CappedEditorAction.Atmosphere:
                SelectVacuum(scene);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action));
        }
    }

    private static void SelectVacuum(Workshop scene)
    {
        var picker = Assert.Single(Descendants<OptionButton>(scene), node => node.Name == "Atmosphere");
        picker.EmitSignal(OptionButton.SignalName.ItemSelected, picker.GetItemIndex((int)AtmospherePreset.Vacuum));
    }

    [Fact]
    public void PendingAtmosphereHidesNonGridTubePreviewUntilCanonicalClickIsAvailable()
    {
        var viewport = new SubViewport { Size = new(1440, 900), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var detector = new PartId("ball_detector");
        var pipe = new PartId("pipe");
        var (scene, client) = BenchScene(detector, PlacementAnswer.Applied, viewport: viewport);
        try
        {
            var definitions = scene.World.Registry.Definitions;
            var start = TubeMouths.Of(definitions[detector], TubeMouths.Start).Position;
            var end = TubeMouths.Of(definitions[pipe], TubeMouths.End).Position;
            var expected = new Vector3(.057f, 3f, 0f);
            var socket = expected + start - end;
            var source = WorkshopInput.Generic(RuntimeTestServices.Bundle, pipe, new(90), socket.X, socket.Y, socket.Z, 0f, 0f, 0f, 1f);
            Install(scene, scene.World.Construction with { Instances = new(source) });
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            HoldNearPipe(scene);
            var screen = camera.UnprojectPosition(expected with { X = expected.X + .13f, Y = BenchMiddle.Y });
            using var pointer = new InputEventMouseMotion { Position = screen, GlobalPosition = screen };
            viewport.PushInput(pointer, true);
            scene._Process(0);
            var preview = Assert.Single(Descendants<MachinePart>(scene).Except(scene.World.Parts));
            var marker = Assert.Single(Descendants<MeshInstance3D>(scene), mesh => mesh.Name == "SnapSocketMarker");
            var withGhost = DashEnds(scene).Length;
            Assert.True(preview.Visible && marker.Visible);
            Assert.InRange(preview.Position.DistanceTo(expected), 0f, .001f);
            var requests = client.EditCount;
            client.Answer = PlacementAnswer.Pending;
            SelectVacuum(scene);
            Assert.Equal(requests + 1, client.EditCount);
            scene._Process(0);
            Assert.False(preview.Visible || marker.Visible);
            Assert.True(DashEnds(scene).Length < withGhost, "the hidden ghost keeps its outline");
            Assert.Empty(Click(scene, screen));
            Assert.Equal(requests + 1, client.EditCount);

            client.Complete();
            client.Answer = PlacementAnswer.Applied;
            scene._Process(0);
            Assert.True(preview.Visible && marker.Visible);
            var pose = preview.Transform;
            Assert.InRange(pose.Origin.DistanceTo(expected), 0f, .001f);
            Assert.Equal(withGhost, DashEnds(scene).Length);
            Assert.Empty(Click(scene, screen));
            var placed = scene.World.Parts.Single(part => part.PartId == detector);
            Assert.InRange(placed.Position.DistanceTo(pose.Origin), 0f, .001f);
            Assert.InRange(placed.Basis.X.DistanceTo(pose.Basis.X), 0f, .001f);
            Assert.Equal(requests + 2, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    [Fact]
    public void UnresolvedWorldYRingSampleDropsDisplacementBeforeResuming()
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var initial = part.Transform;
            var centre = part.GlobalPosition;
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
            camera.Projection = Camera3D.ProjectionType.Orthogonal;
            camera.Size = 9f;
            gizmo.SetMoveMode(false);
            // The initial world-Y handle is the radius. Looking along its perpendicular makes its tangent disappear.
            var radial = (gizmo.HandlePosition(1) - gizmo.GlobalPosition).Normalized();
            var tangent = Vector3.Up.Cross(radial);
            camera.GlobalPosition = centre + tangent * 8f;
            camera.LookAt(centre, Vector3.Up);
            gizmo.Follow(part, true, camera);
            var at = camera.UnprojectPosition(gizmo.HandlePosition(1));
            Assert.Empty(Click(scene, at));
            Assert.Equal(1, gizmo.ActiveAxis);
            var dropped = at + new Vector2(180f, 30f);
            using (var move = new InputEventMouseMotion { Position = dropped }) scene._Input(move);
            Assert.Equal(initial, part.Transform);

            camera.GlobalPosition = centre + Vector3.Up * 8f;
            camera.LookAt(centre, Vector3.Back);
            var plane = new Plane(Vector3.Up, centre.Y);
            var anchorPoint = plane.IntersectsRay(camera.ProjectRayOrigin(dropped), camera.ProjectRayNormal(dropped))!.Value;
            var resumed = new Quaternion(Vector3.Up, .35f);
            var point = centre + resumed * (anchorPoint - centre);
            using (var move = new InputEventMouseMotion { Position = camera.UnprojectPosition(point) }) scene._Input(move);
            // The right/forward axes discriminate sign and world-Y from the other two rotation axes.
            Assert.InRange(part.Basis.X.DistanceTo(resumed * initial.Basis.X), 0f, .002f);
            Assert.InRange(part.Basis.Z.DistanceTo(resumed * initial.Basis.Z), 0f, .002f);
            var requests = client.EditCount;
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(requests + 1, client.EditCount);
            Assert.Empty(Undo(scene));
            Assert.Equal(initial, part.Transform);
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Parts);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    public enum IdlePointerGesture { GizmoClick, LiftClick, ClampedResize, CancelSlide, CancelLift }

    [Theory]
    [InlineData(IdlePointerGesture.GizmoClick)]
    [InlineData(IdlePointerGesture.LiftClick)]
    [InlineData(IdlePointerGesture.ClampedResize)]
    [InlineData(IdlePointerGesture.CancelSlide)]
    [InlineData(IdlePointerGesture.CancelLift)]
    public void UnchangedAndCancelledGesturesDoNotDispatchOrConsumeUndo(IdlePointerGesture gesture)
    {
        var (scene, client) = BenchScene(new("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var clamped = gesture == IdlePointerGesture.ClampedResize;
            if (clamped)
                Assert.Empty(Apply(scene, part.AuthoredId, new([new(new("width"), 8f), new(new("height"), 2f), new(new("thickness"), .25f)])));
            var canonical = scene.World.Construction;
            var artwork = (part.Transform, part.Dimensions);
            var edits = client.EditCount;
            ExerciseIdleGesture(scene, part, gesture);
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal((canonical, edits), (scene.World.Construction, client.EditCount));
            Assert.Equal(artwork, (part.Transform, part.Dimensions));
            if (clamped)
            {
                Assert.Empty(Undo(scene));
                Assert.Equal(3f, part.Dimensions.X);
            }
            Assert.Empty(Undo(scene));
            Assert.Empty(scene.World.Parts);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    private static void ExerciseIdleGesture(Workshop scene, MachinePart part, IdlePointerGesture gesture)
    {
        var camera = Assert.Single(Descendants<Camera3D>(scene));
        switch (gesture)
        {
            case IdlePointerGesture.GizmoClick:
                var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
                gizmo.Follow(part, true, camera);
                Assert.Empty(Click(scene, camera.UnprojectPosition(gizmo.HandlePosition(0))));
                Assert.True(gizmo.Dragging);
                break;
            case IdlePointerGesture.ClampedResize:
                DragResizeX(scene, part, 1f);
                Assert.Equal(8f, part.Dimensions.X);
                break;
            case IdlePointerGesture.CancelSlide:
                var before = part.Position;
                Assert.Empty(Click(scene, camera.UnprojectPosition(part.GlobalPosition)));
                using (var slide = new InputEventMouseMotion { Position = camera.UnprojectPosition(part.GlobalPosition + Vector3.Right) })
                    Assert.Empty(Input(scene, slide));
                Assert.True(part.Position.DistanceTo(before) > .5f);
                Assert.Empty(Cancel(scene));
                break;
            case IdlePointerGesture.LiftClick:
            case IdlePointerGesture.CancelLift:
                using (var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true })
                    ActionButton(scene, "↕ Lift").EmitSignal(Control.SignalName.GuiInput, press);
                if (gesture == IdlePointerGesture.CancelLift)
                {
                    var originalY = part.Position.Y;
                    var rise = camera.UnprojectPosition(part.GlobalPosition + Vector3.Up) - camera.UnprojectPosition(part.GlobalPosition);
                    using var lift = new InputEventMouseMotion { Position = scene.GetViewport().GetMousePosition() + rise };
                    scene._Input(lift);
                    Assert.True(part.Position.Y > originalY + .5f);
                    Assert.Empty(Cancel(scene));
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(gesture));
        }
    }

    [Fact]
    public void GenericWallResizeUsesLocalAxesClampsCancelsAndRecordsOneUndoPerGesture()
    {
        var (scene, _) = BenchScene(new PartId("wall"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var original = scene.World.Construction;
            var originalDimensions = part.Dimensions;
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
            gizmo.SetResizeMode();
            gizmo.Follow(part, true, camera);
            for (var axis = 0; axis < 3; axis++)
            {
                var handle = camera.UnprojectPosition(gizmo.HandlePosition(axis));
                Assert.Empty(Click(scene, handle));
                Assert.True(gizmo.Dragging);

                var direction = camera.UnprojectPosition(part.GlobalPosition + part.GlobalBasis[axis]) -
                    camera.UnprojectPosition(part.GlobalPosition);
                Assert.True(gizmo.Drag(camera, handle + direction * 100, true));
                var maximum = new Vector3(8, 6, 2);
                Assert.Equal(maximum[axis], part.Dimensions[axis]);
                Assert.Empty(EndGesture(scene, true));
                Assert.Equal(originalDimensions, part.Dimensions);
                Assert.Equal(original, scene.World.Construction);

            }
            var at = camera.UnprojectPosition(gizmo.HandlePosition(0));
            Assert.Empty(Click(scene, at));
            var projected = camera.UnprojectPosition(part.GlobalPosition + part.GlobalBasis.X) - camera.UnprojectPosition(part.GlobalPosition);
            Assert.True(gizmo.Drag(camera, at + projected * .5f, true));
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(4f, Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances)).Parameters[new("width")]);

            Assert.Empty(Undo(scene));
            Assert.Equal(original.Instances, scene.World.Construction.Instances);
            Assert.Equal(originalDimensions, Assert.Single(scene.World.Parts).Dimensions);
        }
        finally { Release(scene); }
    }


    [Fact]
    public void GenericRampResizeClampsBothHorizontalAxesWithoutEndingGestureAndSupportsCancelUndo()
    {
        var (scene, _) = BenchScene(new PartId("ramp"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var original = scene.World.Construction;
            var dimensions = part.Dimensions;
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
            gizmo.SetResizeMode(); gizmo.Follow(part, true, camera);
            foreach (var axis in new[] { 0, 2 })
            {
                var handle = camera.UnprojectPosition(gizmo.HandlePosition(axis));
                Assert.Empty(Click(scene, handle));
                Assert.True(gizmo.Dragging);
                var direction = camera.UnprojectPosition(part.GlobalPosition + part.GlobalBasis[axis]) -
                    camera.UnprojectPosition(part.GlobalPosition);
                Assert.True(gizmo.Drag(camera, handle + direction * 100, true));
                Assert.Equal(4f, part.Dimensions[axis]);
                Assert.True(gizmo.Dragging);
                Assert.True(gizmo.Drag(camera, handle - direction * 100, true));
                Assert.Equal(.125f, part.Dimensions[axis]);
                Assert.True(gizmo.Dragging);

                Assert.Empty(EndGesture(scene, true));
                Assert.Equal(original, scene.World.Construction);
                Assert.Equal(dimensions, part.Dimensions);

            }
            var at = camera.UnprojectPosition(gizmo.HandlePosition(0));
            Assert.Empty(Click(scene, at));
            var projected = camera.UnprojectPosition(part.GlobalPosition + part.GlobalBasis.X) - camera.UnprojectPosition(part.GlobalPosition);
            Assert.True(gizmo.Drag(camera, at + projected * .5f, true));
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(4f, Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances)).Parameters[new("length")]);

            Assert.Empty(Undo(scene));
            Assert.Equal(original.Instances, scene.World.Construction.Instances);
            Assert.Equal(dimensions, Assert.Single(scene.World.Parts).Dimensions);
        }
        finally { Release(scene); }
    }

    [Fact]
    public void GenericRampEditorKeepsExactNonHalfLengthAndRefusesOutOfRangeSubmissionsAtomically()
    {
        var (scene, client) = BenchScene(new PartId("ramp"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var part = Assert.Single(scene.World.Parts);
            var choices = Choices(scene);
            static IEnumerable<T> Nodes<T>(Node parent) where T : Node =>
                parent.GetChildren().SelectMany(child => new[] { child }.Concat(Nodes<Node>(child))).OfType<T>();
            void Press(string label) => Assert.Single(Nodes<Button>(choices), button => button.Text == label).EmitSignal(Button.SignalName.Pressed);
            Dictionary<ParameterId, LineEdit> Fields() => Nodes<LineEdit>(choices).ToDictionary(field => new ParameterId(field.Name.ToString()));
            var before = scene.World.Construction;
            var dimensions = part.Dimensions;
            var commands = client.EditCount;
            var undos = scene.World.Construction;
            Press("Configure");
            Assert.Equal(new[] { new ParameterId("length"), new("width") }, Fields().Keys.Order());
            foreach (var text in new[] { "0.1", "4.5", "NaN" })
            {
                Fields()[new("length")].Text = text;
                Press("Apply parameters");
                Assert.Equal(before, scene.World.Construction);
                Assert.Equal(dimensions, part.Dimensions);
                Assert.Equal(commands, client.EditCount);
            }
            Press("Cancel");
            Press("Configure");
            Fields()[new("length")].Text = "1.234567";
            Press("Apply parameters");
            Assert.True(TestPrecision.NeedsMoreThanElevenSignificantBits(1.234567f));
            var current = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            Assert.Equal(1.234567f, current.Parameters[new("length")]);
            Assert.Equal(1.234567f, part.Dimensions.X);
            AssertParameterUndo(scene, ref undos);
            var accepted = scene.World.Construction;
            commands = client.EditCount;
            Assert.Empty(Apply(scene, current.Id,
                new InstanceParameterCollection([new(new("length"), 4.5f), new(new("width"), 1.3f)])));
            Assert.Equal(accepted, scene.World.Construction);
            Assert.Equal(commands, client.EditCount);
            Assert.Equal(1.234567f, part.Dimensions.X);
            // A typed OutOfRange edit rejection at the editor boundary, not a logged unexpected fault.
            Assert.Equal("Invalid declared parameter value.", Assert.Single(Descendants<Label>(scene), label => label.Name == "WorkshopStatus").Text);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }


    [Fact]
    public void AtmospherePickerEditsOnlyBuildStateAndUndoRestoresTheExplicitPreset()
    {
        var (scene, client) = BenchScene(new("balloon"), PlacementAnswer.Applied);
        try
        {
            var picker = Assert.Single(Descendants<OptionButton>(scene), node => node.Name == "Atmosphere");
            Assert.Equal((int)AtmospherePreset.Standard, picker.GetSelectedId());
            picker.EmitSignal(OptionButton.SignalName.ItemSelected, picker.GetItemIndex((int)AtmospherePreset.Vacuum));
            Assert.Equal(AtmospherePreset.Vacuum, scene.World.Construction.Atmosphere);
            Assert.Equal((int)AtmospherePreset.Vacuum, picker.GetSelectedId());
            Assert.Empty(Undo(scene));
            Assert.Equal(AtmospherePreset.Standard, scene.World.Construction.Atmosphere);
            var count = client.EditCount;
            foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
            {
                Phase(scene, phase);
                picker.EmitSignal(OptionButton.SignalName.ItemSelected, picker.GetItemIndex((int)AtmospherePreset.Vacuum));
                Assert.Equal(count, client.EditCount);
                Assert.Equal(AtmospherePreset.Standard, scene.World.Construction.Atmosphere);
                Assert.True(picker.Disabled);
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AtmospherePickerReportsRefusalsAndFaultsWithoutEscapingOrChangingInstalledState(bool fault)
    {
        var (scene, client) = BenchScene(new("balloon"), PlacementAnswer.Applied);
        try
        {
            var before = scene.World.Construction;
            // The edit client is faked: it answers the Vacuum edit with the refusal Construct's admission gives when the vacuum envelope
            // reaches a moving part (its player text), so this test covers the picker's handling, not the admission rule.
            const string refused = "A part would start inside a moving part or a hollow wall. Move it clear.";
            client.NextFailure = fault ? new InvalidOperationException("atmosphere transport defect") :
                new WorkshopEditRejectedException(WorkshopEditRejection.InitialOverlap, refused);
            var picker = Assert.Single(Descendants<OptionButton>(scene), node => node.Name == "Atmosphere");
            var recorder = new EscapeRecorder();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(recorder);
            try { picker.EmitSignal(OptionButton.SignalName.ItemSelected, picker.GetItemIndex((int)AtmospherePreset.Vacuum)); }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
            Assert.Empty(recorder.Escaped);
            Assert.Equal(before, scene.World.Construction);
            Assert.Equal((int)AtmospherePreset.Standard, picker.GetSelectedId());
            var diagnostic = Assert.IsType<WorkshopFaultDiagnostic>(Assert.Single(scene.Diagnostics.Snapshot()));
            Assert.Equal(fault ? WorkshopFaultKind.Fault : WorkshopFaultKind.Rejection, diagnostic.Kind);
            Assert.Contains(fault ? "atmosphere transport defect" : refused, Status(scene), StringComparison.Ordinal);
            var commands = client.EditCount;
            Assert.Empty(Undo(scene));
            Assert.Equal(commands, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>The snap marker rings the opening it marks, at the narrowest and the widest shipped bore: a Ball detector dragged to a
    /// Clear pipe's 0.65 m mouth, and a Funnel dragged inlet to inlet against another's 1.3 m one. failure: one fixed ring (0.81 m
    /// inside, the former marker) → inside the Funnel's opening, and no wider than the pipe's.</summary>
    [Fact]
    public void TheSnapMarkerRingsTheOpeningItMarks()
    {
        var (narrowBore, narrow) = SnapMarker(new("ball_detector"), new("pipe"), TubeMouths.End, Quaternion.Identity);
        var (wideBore, wide) = SnapMarker(new("funnel"), new("funnel"), TubeMouths.Start, new(0f, 1f, 0f, 0f));
        Assert.True(wideBore > narrowBore, $"bores {narrowBore} and {wideBore}");
        Assert.InRange(narrow.Inner, narrowBore, float.PositiveInfinity);
        Assert.InRange(wide.Inner, wideBore, float.PositiveInfinity);
        Assert.InRange(wide.Outer, narrow.Outer + .1f, float.PositiveInfinity);
    }

    /// <summary>Drags <paramref name="moved"/> until its <c>start</c> mouth snaps to <paramref name="target"/>'s
    /// <paramref name="socket"/>, which <paramref name="turn"/> faces along +X: the target's bore and the marker's radii.</summary>
    private (float Bore, (float Inner, float Outer) Ring) SnapMarker(PartId moved, PartId target, LocalSnapSocketId socket, Quaternion turn)
    {
        var (scene, _) = BenchScene(moved, PlacementAnswer.Applied);
        try
        {
            var definitions = scene.World.Registry.Definitions;
            var opening = TubeMouths.Of(definitions[target], socket);
            var at = new Vector3(.057f, 3f, 0f) + TubeMouths.Of(definitions[moved], TubeMouths.Start).Position - turn * opening.Position;
            Install(scene, scene.World.Construction with
            {
                Instances = new(WorkshopInput.Generic(RuntimeTestServices.Bundle, target, new(90), at.X, at.Y, at.Z, turn.X, turn.Y, turn.Z, turn.W),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, moved, new(91), .23f, 3f, 0f, 0f, 0f, 0f, 1f))
            });
            var part = scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(91));
            Assert.Empty(Select(scene, part));
            using var motion = new InputEventMouseMotion
            { Position = Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(new Vector3(0f, 3f, 0f)) };
            Assert.Empty(Input(scene, motion));
            scene._Process(0);
            var marker = Assert.Single(Descendants<MeshInstance3D>(scene), mesh => mesh.Name == "SnapSocketMarker");
            Assert.True(marker.Visible);
            var ring = Assert.IsType<TorusMesh>(marker.Mesh);
            return (opening.BoreRadius, (ring.InnerRadius, ring.OuterRadius));
        }
        finally { Release(scene); }
    }

    /// <summary>A Ramp made 0.1 m longer: its selection ring grows by the ring's own thickness, so the new inner radius is the old outer
    /// one. failure: radii set one after the other → the engine reports "Inner radius and outer radius cannot be the same.".</summary>
    [Fact]
    public void TheSelectionRingFollowsAResizedPartWithoutAnEngineError()
    {
        var (scene, _) = BenchScene(new("ramp"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            godot.Engine.Iteration();
            var placed = Assert.IsType<WorkshopGenericInstance>(Assert.Single(scene.World.Construction.Instances));
            var ring = Assert.Single(Descendants<MeshInstance3D>(scene), mesh => mesh.GetParent() is MachinePart && mesh.Mesh is TorusMesh);
            var before = ((TorusMesh)ring.Mesh).OuterRadius;
            Assert.Empty(godot.Errors.Drain());
            var length = new ParameterId("length");
            Assert.Empty(Apply(scene, placed.Id, new(placed.Parameters.Select(pair => pair.Key == length ? KeyValuePair.Create(length, pair.Value + .1f) : pair))));
            godot.Engine.Iteration();
            Assert.True(((TorusMesh)ring.Mesh).OuterRadius > before);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A click beyond the bench's end places nothing and says so beside the pointer, until the player's next press. failure: the
    /// click does nothing and says nothing, or the words stay over the bench.</summary>
    [Fact]
    public void AClickBeyondTheBenchSaysWhyNothingWasPlacedUntilTheNextPress()
    {
        var (scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied);
        try
        {
            var notice = Assert.Single(Descendants<PanelContainer>(scene), panel => panel.Name == "Refusal");
            Assert.False(notice.Visible);
            Assert.Empty(Click(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(BenchMiddle with { X = 9f })));
            Assert.Empty(scene.World.Construction.Instances);
            Assert.Equal(0, client.EditCount);
            Assert.True(notice.Visible);
            var words = Assert.Single(Descendants<Label>(notice)).Text;
            Assert.Equal(WorkshopBenchPlacement.RefusalMessage(PlacementRefusal.OutsideBench), words);
            Assert.Equal(words, VisibleStatus(scene));
            using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true };
            scene._Input(press);
            Assert.False(notice.Visible);
        }
        finally { Release(scene); }
    }

    /// <summary>Holds a new detector 2.5 m above the bench: to within reach (0.45 m) of a pipe mouth at y 3.</summary>
    private static void HoldNearPipe(Workshop scene)
    {
        for (var step = 0; step < 5; step++) Action(scene, "↑");
    }

    /// <summary>A Basketball's centre when it stands on the bench: its 0.34 m radius above the top at y -0.46.</summary>
    private const float BallStanding = -.12f;
    /// <summary>How far from the pointer a small part may stand (m): half a step of the 0.1 m grid across its diagonal, or the last grid
    /// place inside two edges.</summary>
    private const float GridMiss = .09f;

    /// <summary>In the angled view a click anywhere on the bench top puts a Basketball down there, standing: at 135 places, from the
    /// opening camera and after turning it. Near an edge the ball moves inside by at most its radius. failure: the pointer is taken to
    /// a plane in the air, so that most clicks are refused as outside the bench or land metres away.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryPlaceOnTheBenchTopTakesThePartUnderThePointer(bool turned)
    {
        var ball = new PartId("ball");
        var (scene, _) = BenchScene(ball, PlacementAnswer.Applied);
        try
        {
            if (turned) Action(scene, "View ↷");
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var wrong = new List<string>();
            for (var x = -7; x <= 7; x++)
                for (var z = -4; z <= 4; z++)
                {
                    Choose(scene, ball);
                    var pointed = new Vector3(x, BenchMiddle.Y, z);
                    Assert.Empty(Click(scene, camera.UnprojectPosition(pointed)));
                    if (scene.World.Parts.Count != 1) { wrong.Add($"{pointed}: {Status(scene)}"); continue; }
                    var stands = new Vector3(Mathf.Clamp(x, -6.66f, 6.66f), BallStanding, Mathf.Clamp(z, -3.66f, 3.66f));
                    var at = scene.World.Parts[0].Position;
                    if (at.DistanceTo(stands) > GridMiss || MathF.Abs(at.Y - BallStanding) > .002f) wrong.Add($"{pointed}: at {at}");
                    Assert.Empty(Undo(scene));
                }
            Assert.Empty(wrong);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>Every part of the Free workshop stands on the bench's middle, and on a Conveyor's belt, when the player points there:
    /// it touches that surface, at the pointer, and its lowest drawn point is not above it. failure: a part is
    /// refused at a free place, floats, or looks as if it stands on the belt while it hangs in front of it.</summary>
    [Fact]
    public void EveryPartStandsWhereThePlayerPoints()
    {
        var conveyor = new PartId("conveyor");
        var (scene, _) = BenchScene(conveyor, PlacementAnswer.Applied);
        try
        {
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            Assert.Empty(ClickBench(scene));
            var belt = Assert.Single(scene.World.Parts);
            var top = belt.Position with { Y = Drawn(belt).End.Y };
            Assert.Empty(Undo(scene));
            var wrong = new List<string>();
            foreach (var onBelt in new[] { false, true })
            {
                if (onBelt) { Choose(scene, conveyor); Assert.Empty(ClickBench(scene)); }
                foreach (var id in scene.World.Registry.Definitions.Keys)
                {
                    var before = scene.World.Parts.Select(part => part.AuthoredId).ToHashSet();
                    Choose(scene, id);
                    Assert.Empty(Click(scene, camera.UnprojectPosition(onBelt ? top : BenchMiddle)));
                    if (scene.World.Parts.SingleOrDefault(part => !before.Contains(part.AuthoredId)) is not { } part)
                    { wrong.Add($"{id}, belt {onBelt}: {Status(scene)}"); Assert.Empty(Cancel(scene)); continue; }
                    // The belt lies 3 cm below the Conveyor's highest drawn point, and a bend's artwork dips 3 cm below its solid. The
                    // Balloon's string is not solid and hangs below it. On the belt a wide part's feet or collars may hang beside it.
                    var gap = Drawn(part).Position.Y - (onBelt ? top.Y : BenchMiddle.Y);
                    if (gap > .05f || gap < -.07f && !onBelt && id != new PartId("balloon")) wrong.Add($"{id}, belt {onBelt}: {gap} m from the surface");
                    var (below, raised) = scene.World.Placement.Held(scene.World.Construction.Instances, new(id, part.AuthoredId, false), part.Position, part.Quaternion);
                    if (raised != 0f || (below.Owner != default) != onBelt) wrong.Add($"{id}, belt {onBelt}: held {raised} m over {below.Owner}");
                    if (new Vector2(part.Position.X, part.Position.Z).Length() > GridMiss) wrong.Add($"{id}, belt {onBelt}: at {part.Position}");
                    Assert.Empty(Undo(scene));
                }
            }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
            Assert.Empty(godot.Errors.Drain());

            static Aabb Drawn(MachinePart part) => Assert.NotNull(PlacementShadows.ArtworkBounds(part));
        }
        finally { Release(scene); }
    }

    /// <summary>A dragged Basketball follows the rule of a new one: slid across the bench it stays standing, and over a block it stands on
    /// the block's top. failure: it keeps its old height, so it is inside the block or in the air beside it.</summary>
    [Fact]
    public void ADraggedPartStandsOnWhatLiesUnderThePointer()
    {
        var ball = new PartId("ball");
        var viewport = new SubViewport { Size = new(1440, 900) };
        godot.Tree.Root.AddChild(viewport);
        var (scene, client) = BenchScene(ball, PlacementAnswer.Applied, viewport: viewport);
        try
        {
            const float top = 1.54f;
            var block = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(50), 3f, (top - .46f) / 2f, 0, 0, 0, 0, 1,
                WallFixture.Values(2f, top + .46f, 2f));
            Install(scene, scene.World.Construction with { Instances = new(block) });
            Assert.Empty(ClickBench(scene));
            var part = scene.World.Parts.Single(part => part.PartId == ball);
            var edits = client.EditCount;
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            foreach (var (under, height) in new[] { (new Vector3(3f, top, 0f), top + .34f), (new Vector3(-2f, BenchMiddle.Y, 1f), BallStanding) })
            {
                Assert.Empty(Select(scene, part));
                var foot = part.Position with { Y = part.Position.Y - .34f };
                var to = camera.UnprojectPosition(part.GlobalPosition) + camera.UnprojectPosition(under) - camera.UnprojectPosition(foot);
                using (var motion = new InputEventMouseMotion { Position = to }) Assert.Empty(Input(scene, motion));
                Assert.Empty(EndGesture(scene, false));
                Assert.InRange(part.Position.DistanceTo(under with { Y = height }), 0f, .01f);
            }
            Assert.Equal(edits + 2, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>A Basketball whose foot is hidden behind a block, seen by the player, moves with a small drag and no further; once the
    /// pointer has left the block, the block's top is a place like any other. failure: the ball jumps onto the block, 0.9 m away, at
    /// the first movement, or can never be put on the block.</summary>
    [Fact]
    public void ASmallDragOfAPartBehindABlockDoesNotJump()
    {
        var ball = new PartId("ball");
        var viewport = new SubViewport { Size = new(1440, 900) };
        godot.Tree.Root.AddChild(viewport);
        var (scene, _) = BenchScene(ball, PlacementAnswer.Applied, viewport: viewport);
        try
        {
            const float top = .54f;
            var block = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(50), .4f, (top - .46f) / 2f, -.3f, 0, 0, 0, 1,
                WallFixture.Values(1f, top + .46f, .4f));
            var behind = WorkshopInput.Generic(RuntimeTestServices.Bundle, ball, new(51), 0f, BallStanding, -1f, 0, 0, 0, 1);
            Install(scene, scene.World.Construction with { Instances = new(block, behind) });
            var part = scene.World.Parts.Single(part => part.PartId == ball);
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            Assert.Empty(Select(scene, part));
            var grabbed = camera.UnprojectPosition(part.GlobalPosition);
            var foot = camera.UnprojectPosition(part.Position with { Y = BenchMiddle.Y });
            void MoveTo(Vector2 screen)
            {
                using var motion = new InputEventMouseMotion { Position = screen };
                Assert.Empty(Input(scene, motion));
            }

            MoveTo(grabbed + new Vector2(8f, 0f)); // 8 pixels are 0.15 m at this distance.
            Assert.InRange(part.Position.DistanceTo(new(0f, BallStanding, -1f)), 0f, .3f);
            MoveTo(grabbed + camera.UnprojectPosition(new(-3f, BenchMiddle.Y, 1f)) - foot);
            Assert.InRange(part.Position.DistanceTo(new(-3f, BallStanding, 1f)), 0f, .01f);
            MoveTo(grabbed + camera.UnprojectPosition(new(.4f, top, -.3f)) - foot);
            Assert.InRange(part.Position.DistanceTo(new(.4f, top + .34f, -.3f)), 0f, .01f);
            Assert.Empty(EndGesture(scene, true));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>A click on the drawn plate of a Springboard, its moving piece, stands the Basketball on that plate, and the game takes
    /// it. failure: the pointer passes through the plate and the ball lands on the bench 1.2 m behind it, or inside the plate.</summary>
    [Fact]
    public void AClickOnASpringboardsPlateStandsTheBallOnIt()
    {
        var (scene, _) = BenchScene(new("spring"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var drawn = Assert.NotNull(PlacementShadows.ArtworkBounds(Assert.Single(scene.World.Parts)));
            var plate = drawn.GetCenter() with { Y = drawn.End.Y };
            Choose(scene, new("ball"));
            Assert.Empty(Click(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(plate)));
            var ball = scene.World.Parts.Single(part => part.PartId == new PartId("ball"));
            Assert.InRange(ball.Position.DistanceTo(plate + Vector3.Up * .34f), 0f, GridMiss + .05f);
            Assert.NotNull(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, scene.World.Construction, new(1, 2)));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A click on a placed part while its last change is still being checked says so. failure: the click does nothing and says
    /// nothing, as if the part could not be selected.</summary>
    [Fact]
    public void AClickOnAPartDuringACheckSaysToWait()
    {
        var (scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var ball = Assert.Single(scene.World.Parts);
            Assert.Empty(Select(scene, ball));
            Assert.Empty(EndGesture(scene, false));
            client.Answer = PlacementAnswer.Pending;
            Action(scene, "↑");
            Assert.Empty(Click(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(ball.GlobalPosition)));
            var notice = Assert.Single(Descendants<PanelContainer>(scene), panel => panel.Name == "Refusal");
            Assert.True(notice.Visible);
            Assert.Contains("still being checked", Assert.Single(Descendants<Label>(notice)).Text, StringComparison.Ordinal);
        }
        finally { Release(scene); }
    }

    /// <summary>A finger does not move over the screen before it taps. On a phone (412 x 915) a tap on the bench puts the part down there,
    /// a tap beside the bench says why in words that fit the screen, and a finger drags a placed part like a pointer.
    /// failure: the page waits for a movement first, or the words are cut off.</summary>
    [Fact]
    public void AFingerBuildsWithoutMovingBeforeItTaps()
    {
        var viewport = new SubViewport { Size = new(412, 915), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied, viewport: viewport);
        try
        {
            godot.Engine.Iteration();
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            void Touch(Vector2 at, bool down)
            {
                using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at };
                viewport.PushInput(press, true);
            }

            var spot = new Vector3(2f, BenchMiddle.Y, 1f);
            Touch(camera.UnprojectPosition(spot), true);
            Touch(camera.UnprojectPosition(spot), false);
            var ball = Assert.Single(scene.World.Parts);
            Assert.InRange(ball.Position.DistanceTo(spot with { Y = BallStanding }), 0f, .01f);

            Choose(scene, ball.PartId);
            Touch(new(400f, 600f), true);
            Touch(new(400f, 600f), false);
            godot.Engine.Iteration();
            Assert.Single(scene.World.Parts);
            var notice = Assert.Single(Descendants<PanelContainer>(scene), panel => panel.Name == "Refusal");
            Assert.True(notice.IsVisibleInTree());
            var drawn = notice.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, notice.Size);
            Assert.True(new Rect2(0f, 0f, 412f, 915f).Encloses(drawn), $"{drawn}");
            Assert.Empty(Cancel(scene));

            var from = camera.UnprojectPosition(ball.Position);
            var across = camera.UnprojectPosition(new Vector3(-2f, BenchMiddle.Y, 1f)) - camera.UnprojectPosition(spot);
            Touch(from, true);
            using (var slide = new InputEventMouseMotion { Position = from + across, GlobalPosition = from + across }) viewport.PushInput(slide, true);
            Touch(from + across, false);
            Assert.InRange(ball.Position.DistanceTo(new(-2f, BallStanding, 1f)), 0f, .01f);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>A block 0.4 m high stands before a Basketball, and its top is 0.2 m from the ball's foot in the picture. A drag that short
    /// nudges the ball on the bench; once the drag has gone further, the pointer decides, and coming back puts the ball onto the block,
    /// with the mouse on a desktop and with a finger on a phone. failure: a nudge throws the ball onto the block, the place changes to
    /// and fro at the limit, or the block can never be reached.</summary>
    [Theory]
    [InlineData(1440, 900, true)]
    [InlineData(412, 258, false)]
    public void ADragNudgesUntilItHasLeftTheFootAndThenThePointerDecides(int width, int height, bool mouse)
    {
        // As on the page, the game's picture is 1440 wide and drawn into the width there is.
        var viewport = new SubViewport { Size = new(width, height), Size2DOverride = new(1440, 900), Size2DOverrideStretch = true, HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var ball = new PartId("ball");
        var (scene, _) = BenchScene(ball, PlacementAnswer.Applied, viewport: viewport);
        try
        {
            var block = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(50), .4f, -.26f, 1.15f, 0, 0, 0, 1,
                WallFixture.Values(1.6f, .4f, .8f));
            var before = WorkshopInput.Generic(RuntimeTestServices.Bundle, ball, new(51), 0f, BallStanding, 0f, 0, 0, 0, 1);
            Install(scene, scene.World.Construction with { Instances = new(block, before) });
            godot.Engine.Iteration();
            var part = scene.World.Parts.Single(part => part.PartId == ball);
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var (grabbed, foot) = (camera.UnprojectPosition(part.Position), camera.UnprojectPosition(BenchMiddle));
            void Press(Vector2 at, bool down)
            {
                using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at };
                viewport.PushInput(press, true);
            }
            void MoveTo(Vector3 pointed)
            {
                var at = grabbed + camera.UnprojectPosition(pointed) - foot;
                using var slide = new InputEventMouseMotion { Position = at, GlobalPosition = at };
                viewport.PushInput(slide, true);
            }

            var (onBlock, standing) = (new Vector3(.4f, -.06f, .9f), new Vector3(.4f, -.06f + .34f, .9f));
            Assert.Empty(Cancel(scene)); // The scene starts with a new part in hand.
            if (mouse) MoveTo(BenchMiddle); // A finger is not over the screen before it touches.
            Press(grabbed, true);
            MoveTo(onBlock);
            Assert.InRange(part.Position.Y, BallStanding - .002f, BallStanding + .002f);
            Assert.InRange(part.Position.DistanceTo(new(0f, BallStanding, 0f)), 0f, .6f);
            MoveTo(new(-3f, BenchMiddle.Y, 1f));
            Assert.InRange(part.Position.DistanceTo(new(-3f, BallStanding, 1f)), 0f, .01f);
            MoveTo(onBlock);
            Assert.InRange(part.Position.DistanceTo(standing), 0f, .01f);
            Press(grabbed + camera.UnprojectPosition(onBlock) - foot, false);
            Assert.InRange(part.Position.DistanceTo(standing), 0f, .01f);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>A ball on a Wall, dragged by pixels of the page: up to 23.9 of them nudge it to the place on the Wall nearest to the pointer,
    /// whichever way, also zoomed out and where the page is drawn as small as on a phone and the same way covers a much longer one on
    /// the bench. 60 of them take it off, and back at the press it is back. failure: a finger's tremble throws the ball 2 m down, or it
    /// slides along the Wall and jumps back to its start.</summary>
    [Theory]
    [InlineData(1440, 900, .25f, 0)]
    [InlineData(1440, 900, 2f, 10)]
    [InlineData(412, 258, .25f, 0)]
    [InlineData(412, 258, 2f, 10)]
    public void ANudgeInPagePixelsLeavesABallOnItsWall(int width, int height, float depth, int zoomedOut)
    {
        var viewport = new SubViewport { Size = new(width, height), Size2DOverride = new(1440, 900), Size2DOverrideStretch = true, HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var ball = new PartId("ball");
        var (scene, _) = BenchScene(ball, PlacementAnswer.Applied, viewport: viewport);
        try
        {
            const float top = 2f;
            var wall = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(50), 0f, 1f, 0f, 0, 0, 0, 1, WallFixture.Values(3f, 2f, depth));
            var standing = new Vector3(0f, top + .34f, 0f);
            var before = WorkshopInput.Generic(RuntimeTestServices.Bundle, ball, new(51), standing.X, standing.Y, standing.Z, 0, 0, 0, 1);
            Install(scene, scene.World.Construction with { Instances = new(wall, before) });
            godot.Engine.Iteration();
            Assert.Empty(Cancel(scene));
            var part = scene.World.Parts.Single(part => part.PartId == ball);
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            for (var turn = 0; turn < zoomedOut; turn++)
            {
                using var wheel = new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = true, Position = new(720, 450), GlobalPosition = new(720, 450) };
                viewport.PushInput(wheel, true);
            }
            var (grabbed, foot) = (camera.UnprojectPosition(standing), camera.UnprojectPosition(new(0f, top, 0f)));
            void Press(Vector2 at, bool down)
            {
                using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at };
                viewport.PushInput(press, true);
            }
            // The way is in pixels of the page, the game's own picture is always 1440 wide.
            void MoveBy(Vector2 way)
            {
                var at = grabbed + way * (1440f / width);
                using var slide = new InputEventMouseMotion { Position = at, GlobalPosition = at };
                viewport.PushInput(slide, true);
            }

            Press(grabbed, true);
            foreach (var way in new Vector2[] { new(0, -1), new(0, 1), new(-1, 0), new(1, 0), new(.7f, .7f), new(-.7f, -.7f) })
                foreach (var pixels in new[] { 8f, 13f, 18f, 23f, 23.9f })
                {
                    MoveBy(way * pixels);
                    // The camera draws the ball's foot as near to the pointer as any point of the Wall's top, to within the grid's diagonal.
                    var at = foot + way * pixels * (1440f / width);
                    float Away(Vector3 point) => camera.UnprojectPosition(point).DistanceTo(at);
                    var nearest = (from x in Enumerable.Range(-30, 61)
                                   from z in Enumerable.Range(-10, 21)
                                   select Away(new(x * .05f, top, z * .05f * depth))).Min();
                    var metre = foot.DistanceTo(camera.UnprojectPosition(new Vector3(0f, top, 0f) + camera.GlobalBasis.X));
                    Assert.InRange(part.Position.Y, standing.Y - .002f, standing.Y + .002f);
                    Assert.InRange(MathF.Abs(part.Position.X), 0f, 1.501f);
                    Assert.InRange(MathF.Abs(part.Position.Z), 0f, depth / 2f + .001f);
                    Assert.InRange(Away(part.Position with { Y = top }), 0f, nearest + .15f * metre);
                }
            MoveBy(new(0, 60));
            Assert.InRange(part.Position.Y, BallStanding - .002f, BallStanding + .002f);
            // Back within the few pixels that begin a drag, the part is back.
            MoveBy(new Vector2(3f, 4f) * (width / 1440f));
            Assert.Equal(standing, part.Position);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>While the search for a free place goes on over several frames, the preview stays where it was, and it goes away only when the
    /// search has found no room. A click does not wait for the frames: it says at once that there is no room. failure: the preview
    /// flickers away at every movement among parts, or a click on a full place does nothing.</summary>
    [Fact]
    public void APreviewStaysUntilTheSearchForAPlaceIsOver()
    {
        var viewport = new SubViewport { Size = new(1440, 900), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied, viewport: viewport);
        try
        {
            // The upper block leaves a rim 0.1 m wide on the lower one: no room for a ball there.
            var lower = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(50), 3f, .04f, 0f, 0, 0, 0, 1, WallFixture.Values(1.2f, 1f, 1.2f));
            var upper = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(51), 3f, 1.04f, 0f, 0, 0, 0, 1, WallFixture.Values(1f, 1f, 1f));
            Install(scene, scene.World.Construction with { Instances = new(lower, upper) });
            godot.Engine.Iteration();
            scene.SearchTime = TimeSpan.Zero; // One step in each frame.
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var rim = camera.UnprojectPosition(new(3f, .54f, .55f));
            void PointAt(Vector2 at, int frames = 1)
            {
                using var pointer = new InputEventMouseMotion { Position = at, GlobalPosition = at };
                viewport.PushInput(pointer, true);
                for (var frame = 0; frame < frames; frame++) scene._Process(0);
            }

            PointAt(camera.UnprojectPosition(BenchMiddle), frames: 5);
            var preview = Assert.Single(Descendants<MachinePart>(scene).Except(scene.World.Parts));
            Assert.True(preview.Visible);
            PointAt(rim);
            Assert.True(preview.Visible);
            Assert.InRange(preview.Position.DistanceTo(new(0f, BallStanding, 0f)), 0f, .002f);
            for (var frame = 0; frame < 5000 && preview.Visible; frame++) scene._Process(0);
            Assert.False(preview.Visible);

            PointAt(camera.UnprojectPosition(BenchMiddle), frames: 5);
            PointAt(rim);
            Assert.True(preview.Visible);
            Assert.Empty(Click(scene, rim));
            Assert.Equal("There is no room for this part here. Point at a free place, or move something first.", VisibleStatus(scene));
            Assert.Equal(2, scene.World.Parts.Count);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>A dragged ball stays at its last place while the search for a free one goes on, and the frames go on with it while the pointer
    /// rests. A release does not wait for them: the ball goes to the same place. failure: a quick drag to a place beside another part
    /// leaves the part behind, or a resting pointer never gets its answer.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADragEndsAtThePlaceTheSearchFinds(bool rests)
    {
        var viewport = new SubViewport { Size = new(1440, 900), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var ball = new PartId("ball");
        var (scene, _) = BenchScene(ball, PlacementAnswer.Applied, viewport: viewport);
        try
        {
            var standing = new Vector3(-3f, BallStanding, 0f);
            Install(scene, scene.World.Construction with
            {
                Instances = new(WorkshopInput.Generic(RuntimeTestServices.Bundle, ball, new(50), standing.X, standing.Y, standing.Z, 0, 0, 0, 1),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, ball, new(51), 0f, BallStanding, 0f, 0, 0, 0, 1))
            });
            godot.Engine.Iteration();
            scene.SearchTime = TimeSpan.Zero; // One step in each frame.
            Assert.Empty(Cancel(scene));
            var part = scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(51));
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var grabbed = camera.UnprojectPosition(part.Position);
            // The bench 0.4 m before the other ball: the two would overlap there.
            var at = grabbed + camera.UnprojectPosition(new(-3f, BenchMiddle.Y, .4f)) - camera.UnprojectPosition(BenchMiddle);
            void Button(Vector2 screen, bool down)
            {
                using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = screen, GlobalPosition = screen };
                viewport.PushInput(press, true);
            }

            Button(grabbed, true);
            using (var slide = new InputEventMouseMotion { Position = at, GlobalPosition = at }) viewport.PushInput(slide, true);
            Assert.InRange(part.Position.DistanceTo(new(0f, BallStanding, 0f)), 0f, .002f);
            if (rests)
            {
                for (var frame = 0; frame < 5000 && part.Position.X > -1f; frame++) scene._Process(0);
                Assert.InRange(part.Position.DistanceTo(standing), .67f, 1.2f);
            }
            Button(at, false);
            Assert.InRange(part.Position.DistanceTo(standing), .67f, 1.2f);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>The pointer moves on every frame along places that another ball takes, where one search takes many frames. The part in hand still
    /// gets places that are free, and where they stay away it goes with the pointer, paler, so it never stands still for more than about
    /// 0.25 s. At rest it is where a click or a release puts it, and no longer pale. failure: the part stands still for as long as the mouse
    /// moves, or a place that nobody judged looks like a good one.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APartInHandFollowsAPointerThatKeepsMoving(bool drag)
    {
        var viewport = new SubViewport { Size = new(1440, 900), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var ball = new PartId("ball");
        var (scene, _) = BenchScene(ball, PlacementAnswer.Applied, viewport: viewport);
        try
        {
            var taken = new Vector3(-3f, BallStanding, 0f);
            WorkshopGenericInstance Ball(ulong id, Vector3 at) => WorkshopInput.Generic(RuntimeTestServices.Bundle, ball, new(id), at.X, at.Y, at.Z, 0, 0, 0, 1);
            var start = new Vector3(0f, BallStanding, 0f);
            Install(scene, scene.World.Construction with { Instances = drag ? new(Ball(50, taken), Ball(51, start)) : new(Ball(50, taken)) });
            godot.Engine.Iteration();
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var middle = camera.UnprojectPosition(BenchMiddle);
            var grabbed = drag ? camera.UnprojectPosition(start) : middle;
            Vector2 On(float x, float z) => grabbed + camera.UnprojectPosition(new(x, BenchMiddle.Y, z)) - middle;
            var clock = new SearchClock();
            scene.SearchClock = clock;
            void MoveTo(Vector2 at, double seconds)
            {
                using var slide = new InputEventMouseMotion { Position = at, GlobalPosition = at };
                viewport.PushInput(slide, true);
                clock.Wait(seconds);
                scene._Process(seconds);
            }
            void Button(Vector2 at, bool down)
            {
                using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at };
                viewport.PushInput(press, true);
            }
            if (drag)
            {
                Assert.Empty(Cancel(scene));
                Button(grabbed, true);
            }
            else MoveTo(middle, 0);
            var part = drag ? scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(51))
                : Assert.Single(Descendants<MachinePart>(scene).Except(scene.World.Parts));
            var judged = Opacity(part);

            scene.SearchTime = TimeSpan.Zero; // One step in each frame.
            const float frame = 1f / 60f;
            var (last, still, longest, pale) = (part.Position, 0f, 0f, 0);
            for (var step = 0; step < 600; step++)
            {
                MoveTo(On(-3f + .4f * MathF.Sin(step * .15f), .4f), frame);
                still = part.Position.DistanceTo(last) < .01f ? still + frame : 0f;
                (last, longest) = (part.Position, MathF.Max(longest, still));
                if (Opacity(part) < judged) pale++;
                else Assert.True(part.Position.DistanceTo(taken) > .67f, $"step {step}: {part.Position} looks free");
            }
            Assert.InRange(longest, 0f, .25f);
            Assert.True(pale > 0, "no search took long");

            var rest = On(-3f, .4f);
            for (var step = 0; step < 5000 && (step == 0 || Opacity(part) < judged); step++) MoveTo(rest, frame);
            Assert.Equal(judged, Opacity(part));
            var shown = part.Position;
            Assert.InRange(shown.DistanceTo(taken), .67f, 1.2f);
            if (drag) Button(rest, false);
            else Assert.Empty(Click(scene, rest));
            Assert.InRange(scene.World.Parts.Single(placed => placed.AuthoredId != new GpuBodyId(50)).Position.DistanceTo(shown), 0f, .002f);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>A dragged ball stands at a free place on its way, then goes with the pointer before its place there is judged. When the drag is given
    /// up, or there is no room at the pointer, it goes back to where the drag began and has its own look again. It goes with the pointer after
    /// the same time on a page with two frames a second. A ball let go before that time is over stands pale at the pointer after the release, and
    /// goes back too. failure: the ball stays inside another part or lands at a place on the way that the player no longer sees, or on a slow
    /// page it stands still for a second.</summary>
    [Theory]
    [InlineData(true, false, .5f)]
    [InlineData(false, false, 1f / 60f)]
    [InlineData(false, true, 1f / 60f)]
    public void AnUnjudgedDragLeavesNothingBehind(bool givenUp, bool quick, float frame)
    {
        var viewport = new SubViewport { Size = new(1440, 900), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied, viewport: viewport);
        try
        {
            // The upper block leaves a rim 0.1 m wide on the lower one: no room for a ball there.
            var start = new Vector3(0f, BallStanding, 0f);
            var lower = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(50), 3f, .04f, 0f, 0, 0, 0, 1, WallFixture.Values(1.2f, 1f, 1.2f));
            var upper = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(51), 3f, 1.04f, 0f, 0, 0, 0, 1, WallFixture.Values(1f, 1f, 1f));
            Install(scene, scene.World.Construction with
            {
                Instances = new(lower, upper, WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(52), start.X, start.Y, start.Z, 0, 0, 0, 1))
            });
            godot.Engine.Iteration();
            Assert.Empty(Cancel(scene));
            var part = scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(52));
            var own = Opacity(part);
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var grabbed = camera.UnprojectPosition(start);
            var rim = grabbed + camera.UnprojectPosition(new(3f, .54f, .55f)) - camera.UnprojectPosition(BenchMiddle);
            using (var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = grabbed, GlobalPosition = grabbed })
                viewport.PushInput(press, true);
            var free = grabbed + camera.UnprojectPosition(new(-3f, BenchMiddle.Y, 1f)) - camera.UnprojectPosition(BenchMiddle);
            using (var slide = new InputEventMouseMotion { Position = free, GlobalPosition = free }) viewport.PushInput(slide, true);
            Assert.InRange(part.Position.DistanceTo(new(-3f, BallStanding, 1f)), 0f, GridMiss);
            scene.SearchTime = TimeSpan.Zero; // One step in each frame.
            var clock = new SearchClock();
            scene.SearchClock = clock;
            using (var slide = new InputEventMouseMotion { Position = rim, GlobalPosition = rim }) viewport.PushInput(slide, true);
            var waited = 0f;
            for (; !quick && waited < 2f && Opacity(part) == own; waited += frame)
            {
                clock.Wait(frame);
                scene._Process(frame);
            }
            Assert.InRange(waited, 0f, .25f + frame);
            void LetGo()
            {
                using var release = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = rim, GlobalPosition = rim };
                viewport.PushInput(release, true);
            }
            if (quick)
            {
                scene.FinishTime = TimeSpan.Zero;
                LetGo();
            }
            Assert.True(Opacity(part) < own && part.Position.X > 2f, $"{part.Position}");

            if (givenUp) Assert.Empty(Cancel(scene));
            else
            {
                if (!quick) LetGo();
                for (var step = 0; step < 5000 && Opacity(part) < own; step++) scene._Process(frame);
                Assert.Equal("There is no room for this part here. Point at a free place, or move something first.", VisibleStatus(scene));
            }
            Assert.InRange(part.Position.DistanceTo(start), 0f, .002f);
            Assert.Equal(own, Opacity(part));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>The pointer goes to a taken place, where the search takes a while, then off the bench, or for a dragged part back to where it was
    /// pressed, and then to another taken place. From then on only a place at the last one is shown. failure: the part jumps to where the
    /// pointer was before it left.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnOlderPlaceIsNeverShownAfterANewerOne(bool drag)
    {
        var viewport = new SubViewport { Size = new(1440, 900), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var ball = new PartId("ball");
        var (scene, _) = BenchScene(ball, PlacementAnswer.Applied, viewport: viewport);
        try
        {
            WorkshopGenericInstance Ball(ulong id, float x) => WorkshopInput.Generic(RuntimeTestServices.Bundle, ball, new(id), x, BallStanding, 0f, 0, 0, 0, 1);
            Install(scene, scene.World.Construction with { Instances = new(Ball(50, -3f), Ball(51, 3f), Ball(52, 0f)) });
            godot.Engine.Iteration();
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            Vector2 On(float x, float z) => camera.UnprojectPosition(new(x, BenchMiddle.Y, z));
            void MoveTo(Vector2 at)
            {
                using var slide = new InputEventMouseMotion { Position = at, GlobalPosition = at };
                viewport.PushInput(slide, true);
                scene._Process(0);
            }
            if (drag)
            {
                Assert.Empty(Cancel(scene));
                using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = On(0f, 0f), GlobalPosition = On(0f, 0f) };
                viewport.PushInput(press, true);
            }
            var part = drag ? scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(52))
                : Assert.Single(Descendants<MachinePart>(scene).Except(scene.World.Parts));

            scene.SearchTime = TimeSpan.Zero; // One step in each frame.
            MoveTo(On(-3f, .4f));
            MoveTo(drag ? On(0f, 0f) : On(9.5f, 0f));
            MoveTo(On(3f, .4f));
            for (var frame = 0; frame < 5000 && !(part.Visible && part.Position.X > 1f); frame++)
            {
                Assert.True(!part.Visible || part.Position.X > -1f, $"frame {frame}: {part.Position}");
                scene._Process(0);
            }
            Assert.InRange(part.Position.DistanceTo(new(3f, BallStanding, 0f)), .67f, 1.2f);
            Assert.Empty(EndGesture(scene, true));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>The height control holds a new part above the pointer's place, and a click puts it there. failure: the preview does not
    /// show the height, or the click ignores it.</summary>
    [Fact]
    public void TheHeightControlHoldsANewPartAboveThePointersPlace()
    {
        var viewport = new SubViewport { Size = new(1440, 900), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied, viewport: viewport);
        try
        {
            var screen = Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(BenchMiddle);
            using var pointer = new InputEventMouseMotion { Position = screen, GlobalPosition = screen };
            viewport.PushInput(pointer, true);
            scene._Process(0);
            var preview = Assert.Single(Descendants<MachinePart>(scene).Except(scene.World.Parts));
            Assert.InRange(preview.Position.DistanceTo(new(0f, BallStanding, 0f)), 0f, .002f);
            for (var step = 0; step < 3; step++) Action(scene, "↑");
            // Three steps of 0.5 m, then up to the next 0.1 m grid height.
            Assert.InRange(preview.Position.Y, BallStanding + 1.5f, BallStanding + 1.5f + .1f);
            var shown = preview.Position;
            Assert.Empty(Click(scene, screen));
            Assert.InRange(Assert.Single(scene.World.Parts).Position.DistanceTo(shown), 0f, .001f);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>A detector moved by its arrow to within reach of a pipe's mouth joins it, as one that is slid there does. failure: the
    /// arrow leaves it beside the mouth, so the ball misses the pipe.</summary>
    [Fact]
    public void ADetectorMovedByItsArrowJoinsThePipe()
    {
        var (detector, pipe) = (new PartId("ball_detector"), new PartId("pipe"));
        var (scene, client) = BenchScene(detector, PlacementAnswer.Applied);
        try
        {
            var definitions = scene.World.Registry.Definitions;
            var joined = new Vector3(0f, 3f, 0f);
            var tube = joined + TubeMouths.Of(definitions[detector], TubeMouths.Start).Position - TubeMouths.Of(definitions[pipe], TubeMouths.End).Position;
            Install(scene, scene.World.Construction with { Instances = new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, pipe, new(90), tube.X, tube.Y, tube.Z, 0, 0, 0, 1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, detector, new(91), -.8f, 3f, 0f, 0, 0, 0, 1)) });
            var part = scene.World.Parts.Single(part => part.PartId == detector);
            var edits = client.EditCount;
            Assert.Empty(Select(scene, part));
            // One metre along x: to 0.2 m past the joined place.
            DragSelectedGizmo(scene, part, Assert.Single(Descendants<Camera3D>(scene)), move: true);
            Assert.InRange(part.Position.X, .15f, .25f);
            Assert.Empty(EndGesture(scene, false));
            Assert.Equal(edits + 1, client.EditCount);
            Assert.InRange(part.Position.DistanceTo(joined), 0f, .001f);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>The Free workshop opens on the whole bench top, clear of the parts panel, the level picker and the Run button, in a wide
    /// and in a narrow window; Reset camera returns there. failure: a part of the bench a new player should build on is out of sight or
    /// under a panel.</summary>
    [Theory]
    [InlineData(1440, 900)]
    [InlineData(1920, 1080)]
    [InlineData(1024, 768)]
    public void TheOpeningViewShowsTheWholeBenchClearOfThePanels(int width, int height)
    {
        var viewport = new SubViewport { Size = new(width, height), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied, viewport: viewport);
        try
        {
            godot.Engine.Iteration();
            scene._Process(0);
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            Vector2[] Corners() => [.. from x in new[] { -8.4f, 8.4f } from z in new[] { -4.9f, 4.9f }
                select camera.UnprojectPosition(new Vector3(x, BenchMiddle.Y, z))];
            var opening = Corners();
            var panel = Assert.Single(Descendants<PanelContainer>(scene), panel => panel.IsAncestorOf(Choices(scene)));
            var picker = Assert.Single(Descendants<OptionButton>(scene),
                node => node.Name == WorkshopUiControlBoundary.NodeName(WorkshopUiControl.LevelPicker));
            var run = ActionButton(scene, "↺ Undo").GetParent<Control>();
            Rect2 Drawn(Control control) => control.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, control.Size);
            foreach (var corner in opening)
            {
                Assert.InRange(corner.X, Drawn(panel).End.X, width);
                Assert.InRange(corner.Y, Drawn(picker).End.Y, Drawn(run).Position.Y);
            }
            Action(scene, "View ↷");
            Action(scene, "Zoom +");
            Assert.True(Corners()[0].DistanceTo(opening[0]) > 50f);
            Action(scene, "Reset camera");
            Assert.All(Corners().Zip(opening), pair => Assert.InRange(pair.First.DistanceTo(pair.Second), 0f, .5f));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>A change of level starts at depth 0. failure: the depth chosen in the last level stays, and the first part of the next
    /// one is put down out of the machine's plane.</summary>
    [Fact]
    public void AChangeOfLevelStartsAtDepthZero()
    {
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied);
        try
        {
            var depth = Assert.Single(Descendants<SpinBox>(scene), field => field.Name == "LayerDepth");
            depth.Value = 2f;
            var picker = Assert.Single(Descendants<OptionButton>(scene),
                node => node.Name == WorkshopUiControlBoundary.NodeName(WorkshopUiControl.LevelPicker));
            var title = PuzzleCatalogue.Presentation(new("first_principles")).Title;
            picker.EmitSignal(OptionButton.SignalName.ItemSelected, Enumerable.Range(0, picker.ItemCount).Single(i => picker.GetItemText(i) == title));
            Assert.Equal(new PuzzleId("first_principles"), scene.World.Construction.Puzzle.Id);
            Assert.InRange(depth.Value, -.05, .05); // Within half a grid step: what a player reads as 0.
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>The parts panel keeps one width for every part, with its settings shown and after they are put away. failure: a long
    /// setting's name beside its field widens the panel, and it stays wide over the bench's left side.</summary>
    [Fact]
    public void ThePartsPanelKeepsOneWidthWhateverSettingsItShows()
    {
        var (scene, _) = BenchScene(new("ball"), PlacementAnswer.Applied);
        try
        {
            var panel = Assert.Single(Descendants<PanelContainer>(scene), panel => panel.IsAncestorOf(Choices(scene)));
            float Width()
            {
                godot.Engine.Iteration();
                scene._Process(0);
                return panel.Size.X;
            }
            Assert.Empty(Cancel(scene));
            var width = Width();
            var wider = new List<string>();
            var configured = 0;
            foreach (var part in scene.World.Registry.Definitions.Keys)
            {
                Choose(scene, part);
                Assert.Empty(ClickBench(scene));
                if (Width() != width) wider.Add($"{part}: selected");
                if (Descendants<Button>(Choices(scene)).SingleOrDefault(button => button.Text == "Configure") is { } configure)
                {
                    configured++;
                    configure.EmitSignal(Button.SignalName.Pressed);
                    if (Width() != width) wider.Add($"{part}: settings");
                }
                Assert.Empty(Cancel(scene));
                if (Width() != width) wider.Add($"{part}: put away");
                Assert.Empty(Undo(scene));
            }
            Assert.True(configured > 0);
            Assert.True(wider.Count == 0, $"wider than {width}: {string.Join(", ", wider)}");
        }
        finally { Release(scene); }
    }

    private enum PlacementAnswer { Pending, Applied, Rejected, Faulted, Exhausted }

    /// <summary>Records each native command and returns the configured terminal depending on its settlement.</summary>
    private sealed class PlacementClient(PlacementAnswer answer) : IWorkshopClient
    {
        public PlacementAnswer Answer { get; set; } = answer;
        public Exception? NextFailure { get; set; }
        public bool HoldNextCompletion { get; set; }
        public bool HasHeldCompletion => _held is not null;
        public Action? NativePreparationFinished { get; set; }
        private TaskCompletionSource<WorkshopDelivery>? _held;
        private WorkshopDelivery _heldDelivery;
        private WorkshopConstruction? _construction;
        private ICompiledScene _compiled = CompiledSceneFixture.EmptyWorkshop;
        /// <summary>Delivers the held answer. One that is not applicable was overtaken by a later read, and the page waits for that read.</summary>
        public void Complete(bool applicable = true)
        {
            var held = _held ?? throw new InvalidOperationException("No held delivery.");
            _held = null;
            held.SetResult(_heldDelivery with { Applicable = applicable });
        }
        public List<(WorkshopCommandKind Kind, WorkshopConstruction? Construction)> Commands { get; } = [];
        public int EditCount => Commands.Count(command => command.Kind == WorkshopCommandKind.Construct);
        /// <summary>Each run-time control the scene sent, in order.</summary>
        public List<WorkshopRunControl> Controls { get; } = [];
        /// <summary>The run-control table the shared compiler builds for the admitted construction.</summary>
        public System.Collections.Immutable.ImmutableArray<RunControlRow> RunControls =>
            _compiled.RunControls;
        /// <summary>The phase every answer reports (a Building workshop unless a test runs one).</summary>
        public WorkshopSimulationPhase Phase { get; set; } = WorkshopSimulationPhase.Building;
        public WorkshopCadenceSettings Settings => WorkshopCadenceSettings.Default();
        public SimulationEpoch Epoch => new(1);
        public AuthorityRevision Revision { get; set; }
        public IPhysicsSceneDeclaration InstalledPhysics => _compiled.Physics;
        public WorkshopResponse LastAcknowledgement { get; private set; }
        public WorkshopResponse? NextRead { get; set; }
        public WorkshopPresentationSample? NextPresent { get; set; }
        public WorkshopCommandIdentity? Pending => null;
        public WorkshopTransportState TransportState { get; set; } = WorkshopTransportState.Ready;
        public void ControlUi(WorkshopUiTarget target, AnimationControlKind kind, bool visible) { }
        public bool TryUiFrame(WorkshopPresentationSample physical, WorkshopUiTarget target, out AnimationOpacity opacity) { opacity = default; return false; }
        public System.Collections.Generic.IReadOnlyList<CuriousContraptions.Abstractions.MechanicalLinkGeometry> MechanicalFrames(WorkshopPresentationSample physical) => [];
        public void SetDeclaredVisible(GpuBodyId owner, bool visible) { }
        public bool TryDeclaredFrame(WorkshopPresentationSample physical, GpuBodyId owner, out System.Collections.Generic.IReadOnlyList<DeclaredPresentationSample> samples) { samples = System.Array.Empty<DeclaredPresentationSample>(); return false; }
        public System.Collections.Generic.IReadOnlyList<DeclaredPresentationSample> FirstCommittedSamples(GpuBodyId owner) => System.Array.Empty<DeclaredPresentationSample>();
        public bool TryRead(out WorkshopResponse response)
        {
            if (NextRead is not { } publication) { response = default; return false; }
            NextRead = null;
            response = publication;
            Phase = publication.Phase;
            return true;
        }
        public bool TryPresent(ulong frame, out WorkshopPresentationSample sample)
        {
            var next = NextPresent;
            NextPresent = null;
            sample = next.GetValueOrDefault();
            return next.HasValue;
        }
        public Task<WorkshopDelivery> Execute(WorkshopCommandKind kind, WorkshopConstruction? construction = null,
            WorkshopCommandIdentity? target = null, WorkshopCadenceSettings? settings = null, WorkshopRunControl? runControl = null, RopeSpanId? cut = null, Action<ICompiledScene>? beforeConstruct = null)
        {
            WorkshopNativePreparation.Validate(kind, construction, beforeConstruct);
            var compiled = construction is { } proposed
                ? WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, proposed,
                    new(1, 1), new((ulong)Commands.Count + 1)) : null;
            try { WorkshopNativePreparation.Stage(compiled, beforeConstruct); }
            finally { if (beforeConstruct is not null) NativePreparationFinished?.Invoke(); }
            var predecessor = Phase;
            Phase = kind switch
            {
                WorkshopCommandKind.Run or WorkshopCommandKind.Resume => WorkshopSimulationPhase.Running,
                WorkshopCommandKind.Pause => WorkshopSimulationPhase.Paused,
                WorkshopCommandKind.Reset when Answer == PlacementAnswer.Exhausted => WorkshopSimulationPhase.Faulted,
                WorkshopCommandKind.Reset => WorkshopSimulationPhase.Building,
                WorkshopCommandKind.Construct when Answer is PlacementAnswer.Faulted or PlacementAnswer.Exhausted => WorkshopSimulationPhase.Faulted,
                _ => Phase
            };
            Commands.Add((kind, construction));
            if (runControl is { } control) Controls.Add(control);
            if (NextFailure is { } failure) { NextFailure = null; throw failure; }
            var result = Answer switch
            {
                PlacementAnswer.Rejected => new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.InvalidConstruction),
                PlacementAnswer.Faulted when kind == WorkshopCommandKind.Construct => new(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead),
                PlacementAnswer.Exhausted when kind is WorkshopCommandKind.Construct or WorkshopCommandKind.Reset =>
                    new(WorkshopCommandOutcome.Faulted, WorkshopRejection.IdentityExhausted),
                _ => new(WorkshopCommandOutcome.Applied, WorkshopRejection.None)
            };
            if (Answer == PlacementAnswer.Exhausted) Revision = new(ulong.MaxValue);
            if (WorkshopCommandResultRules.AuthorityCommandPhase(kind) == predecessor && Revision.Value >= ulong.MaxValue - 1)
            {
                var terminal = WorkshopSimulation.StageRevisionCommand(kind, predecessor, Revision, busy: false,
                    operationAvailable: true, out var fault, out var next);
                if (terminal is { } refused) result = refused.Result;
                else Revision = next;
                if (fault is { } stopped) Phase = stopped.Phase;
            }
            if (construction is { } candidate && result.Outcome == WorkshopCommandOutcome.Applied)
            {
                _construction = candidate;
                _compiled = compiled!;
            }
            // The answer carries the same admitted scene's dynamic bodies and committed source enables.
            var admission = _construction is { } authored
                ? PhysicsGpuAbi.Admission(_compiled.Physics, Epoch, new(authored.Settings.Simulation, authored.Settings.Physical, new(1)))
                : null;
            var bodies=admission is null ? default : PhysicsGpuAbi.ReadDynamicBodies(admission);
            var response = new WorkshopResponse(new((ulong)Commands.Count), WorkshopResponseKind.Acknowledgement, result,
                Phase, new WorkshopRead(Epoch, new(0), new(0), bodies, Revision,
                    Electrical: admission is null ? default : PhysicsGpuAbi.ReadElectrical(admission),
                    DriveTargets: admission is null ? default : PhysicsGpuAbi.ReadDriveTargets(admission)),
                Session: new(1, 1), Cadence: new(1), Projection: new(1));
            LastAcknowledgement = response;
            var delivery = new WorkshopDelivery(response, true);
            if (Answer == PlacementAnswer.Pending || HoldNextCompletion)
            {
                HoldNextCompletion = false;
                _heldDelivery = delivery;
                _held = new();
                return _held.Task;
            }
            return Task.FromResult(delivery);
        }
        public Task<WorkshopDelivery> CancelPending() => throw new InvalidOperationException("No command is pending in this fixture.");
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
