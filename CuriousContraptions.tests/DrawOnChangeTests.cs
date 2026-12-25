using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>The page draws a picture only when the engine holds a change that no picture has shown yet. The headless display draws
/// nothing by itself, so these tests draw, and then ask the engine whether the next frame would.</summary>
public sealed partial class PalettePlacementTests
{
    public enum PictureChange
    {
        ZoomByButton, ZoomByWheel, CameraTurned, LookedAround, CameraReset, FrontView, PartChosen, OtherPartChosen, NothingChosen,
        ArrowsShown, SizeHandlesShown, PartDragged, ArrowDragged, RingDragged, SizeDragged, GhostMoved, Undone, Loaded, Run, Reset, MenuOpened,
        PointerOnAButton, LayerChanged
    }

    public static TheoryData<PictureChange> PictureChanges() => new(Enum.GetValues<PictureChange>());

    /// <summary>failure: the page draws the whole bench again and again while the player only looks at it.</summary>
    [Fact]
    public void ARestingBenchIsNotDrawnAgain() => OnADrawnBench((scene, _) =>
    {
        for (var frame = 0; frame < 10; frame++) Assert.False(Draws(scene), $"frame {frame} would draw an unchanged bench");
    });

    /// <summary>failure: a new part in hand has the whole bench drawn again in every frame, while the pointer stands still.</summary>
    [Fact]
    public void ARestingPartInHandIsNotDrawnAgain() => OnADrawnBench((scene, _) =>
    {
        Choose(scene, new("wall"));
        Hover(new(700, 500));
        Settle(scene);

        for (var frame = 0; frame < 10; frame++) Assert.False(Draws(scene), $"frame {frame} would draw an unchanged bench");
    });

    /// <summary>failure: the player does something and goes on looking at the old picture.</summary>
    [Theory]
    [MemberData(nameof(PictureChanges))]
    public void WhatThePlayerChangesIsDrawn(PictureChange change) => OnADrawnBench((scene, parts) =>
    {
        Prepare(scene, parts, change);
        Settle(scene);

        Do(scene, parts, change);

        Assert.True(Draws(scene), $"{change} was not drawn");
    });

    /// <summary>Held camera keys go on moving the picture; it rests again after they are let go. failure: the glide stops after one
    /// picture, or the page goes on drawing for ever.</summary>
    [Fact]
    public void AHeldCameraKeyIsDrawnUntilItIsLetGo() => OnADrawnBench((scene, _) =>
    {
        CameraKey(scene, Key.W, true);
        for (var frame = 0; frame < 3; frame++)
        {
            scene._Process(.016);
            Assert.True(RenderingServer.HasChanged(), $"frame {frame} of the glide was not drawn");
            RenderingServer.ForceDraw(false);
        }

        CameraKey(scene, Key.W, false);
        Settle(scene);
        Assert.False(Draws(scene));
    });

    /// <summary>failure: a new wire is not shown, an old one stays after it was taken away, or a wire stays behind when its part moves.</summary>
    [Fact]
    public void WiresAreDrawnWithTheirParts()
    {
        var (scene, _) = BenchScene(BothGateTests.Kind, PlacementAnswer.Applied);
        try
        {
            Assert.Empty(Cancel(scene));
            var wired = BothGateTests.Machine();
            Vector3[] Wires() => Descendants<Node3D>(scene).Single(node => node.Name == "WorkshopConnections").GetChildren()
                .OfType<MeshInstance3D>().Where(mesh => mesh.Visible).Select(mesh => mesh.GlobalPosition).ToArray();
            Install(scene, wired with { Connections = WorkshopConnections.Empty });
            Settle(scene);

            Install(scene, wired);
            Assert.True(Draws(scene), "a new wire is not drawn");
            var before = Wires();
            Assert.NotEmpty(before);
            Settle(scene);

            var battery = scene.World.Parts.Single(part => part.AuthoredId == wired.Connections[0].Source);
            battery.Position += Vector3.Up;
            Assert.True(Draws(scene), "a moved wire is not drawn");
            Assert.NotEqual(before, Wires());
            Settle(scene);

            Install(scene, wired with { Connections = WorkshopConnections.Empty });
            Assert.True(Draws(scene), "a wire that is gone is still shown");
            Assert.Empty(Wires());
        }
        finally { Release(scene); }
        Assert.Empty(godot.Errors.Drain());
    }

    private void OnADrawnBench(Action<Workshop, (MachinePart Wall, MachinePart Ball)> play)
    {
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied, new MemoryStore());
        try
        {
            Assert.Empty(Cancel(scene));
            Install(scene, scene.World.Construction with
            {
                Instances = new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(90), -2f, 3f, 0f, 0f, 0f, 0f, 1f),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(91), 2f, 3f, 0f, 0f, 0f, 0f, 1f))
            });
            Settle(scene);
            play(scene, (scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(90)),
                scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(91))));
        }
        finally { Release(scene); }
        Assert.Empty(godot.Errors.Drain());
    }

    /// <summary>Whether the next frame of the page would draw a picture.</summary>
    private bool Draws(Workshop scene) { Frame(scene); return RenderingServer.HasChanged(); }

    /// <summary>Draws until nothing is left to draw: lists are laid out and fades end over a few frames.</summary>
    private void Settle(Workshop scene)
    {
        for (var frame = 0; frame < 30; frame++)
        {
            if (!Draws(scene)) return;
            RenderingServer.ForceDraw(false);
        }
        Assert.Fail("The bench does not come to rest.");
    }

    /// <summary>What must be on the screen before the player makes the change.</summary>
    private void Prepare(Workshop scene, (MachinePart Wall, MachinePart Ball) parts, PictureChange change)
    {
        switch (change)
        {
            case PictureChange.OtherPartChosen or PictureChange.NothingChosen or PictureChange.ArrowsShown or PictureChange.SizeHandlesShown or PictureChange.SizeDragged:
                Assert.Empty(Select(scene, parts.Wall)); break;
            case PictureChange.CameraReset: Action(scene, "Zoom +"); break;
            case PictureChange.GhostMoved: Choose(scene, new("wall")); break;
            case PictureChange.Undone: Assert.Empty(Select(scene, parts.Wall)); Action(scene, "Turn 90°"); break;
            case PictureChange.Loaded: Action(scene, "Save"); Assert.Empty(Select(scene, parts.Wall)); Action(scene, "Remove"); break;
            case PictureChange.Reset: Phase(scene, WorkshopSimulationPhase.Running); break;
            case PictureChange.LayerChanged: Action(scene, "Front view"); break;
            case PictureChange.PointerOnAButton: Hover(new(1300, 500)); break;
        }
    }

    private void Do(Workshop scene, (MachinePart Wall, MachinePart Ball) parts, PictureChange change)
    {
        switch (change)
        {
            case PictureChange.ZoomByButton: Action(scene, "Zoom +"); break;
            case PictureChange.ZoomByWheel:
                using (var wheel = new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = new(640, 400) }) Assert.Empty(Input(scene, wheel));
                break;
            case PictureChange.CameraTurned: Action(scene, "View ↷"); break;
            case PictureChange.LookedAround:
                using (var press = new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true }) Assert.Empty(Input(scene, press));
                using (var look = new InputEventMouseMotion { Relative = new(40, 0) }) Assert.Empty(Input(scene, look));
                break;
            case PictureChange.CameraReset: Action(scene, "Reset camera"); break;
            case PictureChange.FrontView: Action(scene, "Front view"); break;
            case PictureChange.PartChosen: Assert.Empty(Select(scene, parts.Wall)); break;
            case PictureChange.OtherPartChosen: Assert.Empty(Select(scene, parts.Ball)); break;
            case PictureChange.NothingChosen: Assert.Empty(Cancel(scene)); break;
            case PictureChange.ArrowsShown: Action(scene, "Move mode"); break;
            case PictureChange.SizeHandlesShown: Action(scene, "Resize mode"); break;
            case PictureChange.PartDragged: DragSelectedPreview(scene, parts.Ball, ActiveSelectedPreview.Slide); break;
            case PictureChange.ArrowDragged: DragSelectedPreview(scene, parts.Ball, ActiveSelectedPreview.GizmoMove); break;
            case PictureChange.RingDragged: DragSelectedPreview(scene, parts.Wall, ActiveSelectedPreview.GizmoRotate); break;
            case PictureChange.SizeDragged: DragResizeX(scene, parts.Wall, .25f); break;
            case PictureChange.GhostMoved: Hover(new(700, 500)); break;
            case PictureChange.Undone: Assert.Empty(Undo(scene)); break;
            case PictureChange.Loaded: Action(scene, "Load"); break;
            case PictureChange.Run: Phase(scene, WorkshopSimulationPhase.Running); break;
            case PictureChange.Reset: Phase(scene, WorkshopSimulationPhase.Building); break;
            case PictureChange.MenuOpened: Assert.IsAssignableFrom<Button>(Named(scene, WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Menu))).EmitSignal(BaseButton.SignalName.Pressed); break;
            case PictureChange.PointerOnAButton: Hover(Middle(PaletteButton(scene, new("ball")))); break;
            case PictureChange.LayerChanged: Assert.IsType<SpinBox>(Named(scene, "LayerDepth")).Value = 2; break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }
    }

    private static void CameraKey(Workshop scene, Key code, bool pressed)
    {
        using var key = new InputEventKey { Keycode = code, Pressed = pressed };
        Assert.Empty(Input(scene, key));
    }

    /// <summary>Moves the mouse where the browser does, at the engine's input, in window pixels.</summary>
    private void Hover(Vector2 at)
    {
        var place = godot.Tree.Root.GetFinalTransform() * at;
        using var move = new InputEventMouseMotion { Position = place, GlobalPosition = place };
        Send(move);
    }
}
