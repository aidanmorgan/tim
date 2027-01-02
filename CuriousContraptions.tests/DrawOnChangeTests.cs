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
        PointerOnAButton, PointerOffAButton, LayerChanged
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

    public enum RestingMoment
    {
        NoToolTaken, ToolTaken, PointerOnAPoint, StrandInHand, StrandAtAPoint, Refused, MenuOpen, LessonOpen, FrontView, FrontViewWithATool,
        PartWithNumbers, ButtonWords, WordsOfAnOffButton, NumberField, ToolAndMenu, NamesOfPoints, WireUndone, Paused
    }

    public static TheoryData<RestingMoment> RestingMoments() => new(Enum.GetValues<RestingMoment>());

    /// <summary>A page with a wire on the bench, after the player did one thing and while the pointer stands still. The change is drawn, and so
    /// is the next move of a strand in hand. failure: a tool, a strand in hand, words beside the pointer, an open panel or a number that is
    /// typed has the whole bench drawn again in every frame.</summary>
    [Theory]
    [MemberData(nameof(RestingMoments))]
    public void ARestingPageIsNotDrawnAgain(RestingMoment moment) => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", -4, 3), ("motor", 0, 3), ("weight", 4, 3), ("rope_anchor", 4, 6));
        Ended(scene.LayStrand(new(new(1), new("Supply"), new(2), new("PowerIn"), WorkshopConnectionDomain.Electrical)));
        MoveTo(scene, EmptyBench(scene));
        Settle(scene);
        if (moment is RestingMoment.ToolTaken or RestingMoment.PointerOnAPoint or RestingMoment.StrandInHand or RestingMoment.StrandAtAPoint
            or RestingMoment.Refused) TakeTool(scene, "Rope");
        var (weight, anchor) = (SocketAt(scene, 3, "Tie"), SocketAt(scene, 4, "Tie"));
        switch (moment)
        {
            case RestingMoment.NoToolTaken or RestingMoment.ToolTaken: break;
            case RestingMoment.PointerOnAPoint: MoveTo(scene, weight); break;
            case RestingMoment.StrandInHand: Press(scene, weight); MoveTo(scene, EmptyBench(scene)); break;
            case RestingMoment.StrandAtAPoint: Press(scene, weight); MoveTo(scene, anchor); break;
            case RestingMoment.Refused: Press(scene, BodyAt(scene, 1)); break;
            case RestingMoment.MenuOpen: Action(scene, "Menu"); break;
            case RestingMoment.LessonOpen: Open(scene, PuzzleCatalogue.Playable[0]); break;
            case RestingMoment.FrontView: Action(scene, "Front view"); TypeDepth(scene, "2"); break;
            case RestingMoment.FrontViewWithATool: Action(scene, "Front view"); TakeTool(scene, "Power"); break;
            case RestingMoment.PartWithNumbers: Assert.Empty(Select(scene, PartOf(scene, 1))); break;
            case RestingMoment.ButtonWords: MoveTo(scene, Middle(ActionButton(scene, "Menu"))); break;
            case RestingMoment.WordsOfAnOffButton:
                Action(scene, "Menu"); Frame(scene);
                var off = ActionButton(scene, "Pause");
                Assert.True(off.Disabled);
                MoveTo(scene, Middle(off)); break;
            case RestingMoment.NumberField:
                Action(scene, "Menu"); Action(scene, "Fine rotate"); Frame(scene);
                var field = Assert.IsType<LineEdit>(Named(scene, "LayerDepth"));
                field.GrabFocus(); field.Text = "1"; // It can stand below the visible part of the list, where no click reaches it.
                Assert.True(field.HasFocus()); break;
            case RestingMoment.ToolAndMenu: TakeTool(scene, "Belt"); Action(scene, "Menu"); break;
            case RestingMoment.NamesOfPoints: TakeTool(scene, "Power"); Press(scene, BodyAt(scene, 2)); break;
            case RestingMoment.WireUndone: Assert.Empty(Undo(scene)); break;
            case RestingMoment.Paused: Phase(scene, WorkshopSimulationPhase.Running); Phase(scene, WorkshopSimulationPhase.Paused); break;
            default: throw new ArgumentOutOfRangeException(nameof(moment));
        }
        Assert.Equal(moment != RestingMoment.NoToolTaken, Draws(scene));
        Settle(scene);

        for (var frame = 0; frame < 10; frame++) Assert.False(Draws(scene), $"frame {frame} would draw an unchanged bench");

        if (moment is not (RestingMoment.StrandInHand or RestingMoment.StrandAtAPoint)) return;
        var next = EmptyBench(scene) + new Vector2(60, -20);
        Hover(next);
        Assert.True(Draws(scene), "the moved strand was not drawn");
        Assert.InRange(Assert.IsType<Vector2>(StrandEnd(scene, "Rope")).DistanceTo(next), 0f, 1f);
    });

    /// <summary>A rope and a belt that hang on the bench of the real machine. They go pale for the tool of another kind and are solid again
    /// after it. failure: they have the bench drawn again in every frame, or they stay as they were drawn before.</summary>
    [Fact]
    public async Task RestingStrandsAreDrawnOnlyWhenTheyGoPaleOrSolid()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        OnPageOf(() => BenchSceneWithClient(new("ball"), () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness))), 1366, 650, 1, scene =>
        {
            Lay(scene, ("rope_anchor", 4, 6), ("weight", 4, 3), ("motor", -4, 3), ("conveyor", 0, 3));
            Ended(scene.LayStrand(new(new(1), new("Tie"), new(2), new("Tie"), WorkshopConnectionDomain.Rope)));
            Ended(scene.LayStrand(new(new(3), new("Drive"), new(4), new("DriveIn"), WorkshopConnectionDomain.Mechanical)));
            Assert.Equal(2, scene.World.Construction.Connections.Count);
            Rests(solid: true);
            TakeTool(scene, "Power");
            Rests(solid: false);
            Strike(scene, Key.Escape, Key.Escape);
            Rests(solid: true);

            void Rests(bool solid)
            {
                Settle(scene);
                for (var frame = 0; frame < 10; frame++) Assert.False(Draws(scene), $"frame {frame} would draw unchanged strands");
                var pieces = Descendants<Node3D>(scene).Single(node => node.Name == "WorkshopConnections").GetChildren().OfType<MeshInstance3D>()
                    .Where(piece => piece.Visible).Select(piece => Assert.IsType<StandardMaterial3D>(piece.MaterialOverride).AlbedoColor.A).ToArray();
                Assert.NotEmpty(pieces);
                Assert.All(pieces, alpha => Assert.Equal(solid, alpha == 1f));
            }
        });
    }

    /// <summary>The points are judged one in a frame here, and those that cannot begin turn faint one after the other. failure: a point stays plain
    /// on the screen after its judgement, or judged points have the bench drawn for ever.</summary>
    [Fact]
    public void APointThatCannotBeginIsDrawnWhenItTurnsFaint() => OnPage(1366, 650, 1, (scene, _) =>
    {
        scene.JudgingTime = TimeSpan.Zero;
        Lay(scene, ("battery", -4, 3), ("battery", 0, 3), ("battery", 4, 3));
        TakeTool(scene, "Power");
        var before = Faint();
        for (var frame = 0; frame < 50 && before < 3; frame++)
        {
            RenderingServer.ForceDraw(false);
            var drawn = Draws(scene);
            if (Faint() != before) Assert.True(drawn, $"the point was not drawn in frame {frame}");
            before = Faint();
        }
        Assert.Equal(3, before);
        Settle(scene);
        for (var frame = 0; frame < 10; frame++) Assert.False(Draws(scene), $"frame {frame} would draw judged points again");

        int Faint() => Marks(scene, "Power").Count(mark => mark.Faint);
    });

    /// <summary>failure: the player points at a rope or chooses it and sees no mark, or the bench is drawn for as long as the mark is there.</summary>
    [Fact]
    public Task APointedAndAChosenStrandAreDrawnOnce() => OnTheRealMachine(scene =>
    {
        LayRope(scene, RopeBench.AnchorToWeight);
        Hover(EmptyBench(scene)); // Where the rope was laid the pointer is still on it.
        Settle(scene);
        Assert.Empty(Bands(scene));
        var places = StrandPlaces(scene, above: 0);
        var middle = OnPage(scene, places[places.Length / 2]);

        Hover(middle);
        Assert.True(Draws(scene), "the strand under the pointer was not marked");
        Rests();
        Assert.Empty(Click(scene, middle));
        Assert.True(Draws(scene), "the chosen strand was not marked");
        Rests();

        void Rests()
        {
            Settle(scene);
            for (var frame = 0; frame < 10; frame++) Assert.False(Draws(scene), $"frame {frame} would draw unchanged strands");
        }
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

    public enum HandleChange { OtherPartChosen, ZoomedOut, ArrowsShown, SizeHandlesShown, ArrowDragged, RingDragged, SizeDragged, Resized }

    /// <summary>The handles are drawn where a click takes hold of them, and the one that is held is the largest. failure: the page takes changed
    /// handles for equal ones, and they stay at the part chosen before, or at its old size.</summary>
    [Theory]
    [InlineData(HandleChange.OtherPartChosen)]
    [InlineData(HandleChange.ZoomedOut)]
    [InlineData(HandleChange.ArrowsShown)]
    [InlineData(HandleChange.SizeHandlesShown)]
    [InlineData(HandleChange.ArrowDragged)]
    [InlineData(HandleChange.RingDragged)]
    [InlineData(HandleChange.SizeDragged)]
    [InlineData(HandleChange.Resized)]
    public void TheHandlesAreDrawnWhereAClickTakesHoldOfThem(HandleChange change) => OnADrawnBench((scene, parts) =>
    {
        var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
        // The handles of a small part grow with the distance, so that they can still be taken hold of.
        Assert.Empty(Select(scene, change is HandleChange.ZoomedOut ? parts.Ball : parts.Wall));
        Action(scene, change is HandleChange.Resized ? "Resize mode" : "Rotate mode");
        Settle(scene);
        var before = DrawnHandles(gizmo);
        Assert.NotEmpty(before);

        switch (change)
        {
            case HandleChange.OtherPartChosen: Assert.Empty(Select(scene, parts.Ball)); Action(scene, "Rotate mode"); break;
            case HandleChange.ZoomedOut: for (var step = 0; step < 8; step++) Action(scene, "Zoom −"); break;
            case HandleChange.ArrowsShown: Action(scene, "Move mode"); break;
            case HandleChange.SizeHandlesShown: Action(scene, "Resize mode"); break;
            case HandleChange.ArrowDragged: DragSelectedPreview(scene, parts.Wall, ActiveSelectedPreview.GizmoMove); break;
            case HandleChange.RingDragged: DragSelectedPreview(scene, parts.Wall, ActiveSelectedPreview.GizmoRotate); break;
            case HandleChange.SizeDragged: DragResizeX(scene, parts.Wall, .25f); break;
            case HandleChange.Resized: DragResizeX(scene, parts.Wall, .5f); Assert.Empty(EndGesture(scene, false)); break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }

        Assert.True(Draws(scene), $"{change} was not drawn");
        var drawn = DrawnHandles(gizmo);
        Assert.NotEqual(before.Select(handle => handle.GlobalPosition), drawn.Select(handle => handle.GlobalPosition));
        var axes = Enumerable.Range(0, 3).Where(gizmo.AxisEnabled).ToArray();
        Assert.Equal(axes.Length, drawn.Length);
        Assert.All(axes.Zip(drawn), pair => Assert.InRange(pair.Second.GlobalPosition.DistanceTo(gizmo.HandlePosition(pair.First)), 0f, .001f));
        var largest = drawn.Max(handle => handle.Scale.X);
        if (gizmo.Dragging) Assert.Equal(gizmo.ActiveAxis, axes[Array.IndexOf(drawn, Assert.Single(drawn, handle => handle.Scale.X == largest))]);
        else Assert.All(drawn, handle => Assert.Equal(largest, handle.Scale.X));
    });

    /// <summary>What a player takes for the handles: the balls on the rings, the tips of the arrows, or the blocks that change the size.</summary>
    private static (Vector3 GlobalPosition, Vector3 Scale)[] DrawnHandles(RotationGizmo gizmo) => [.. gizmo.GetChildren().OfType<MeshInstance3D>()
        .Where(mesh => mesh.IsVisibleInTree() && mesh.Mesh is SphereMesh or BoxMesh or CylinderMesh { TopRadius: 0 })
        .Select(mesh => (mesh.GlobalPosition, mesh.Scale))];

    /// <summary>The tips of the arrows say what a drag does: a cone moves the part, a block stretches it. failure: after Resize the arrows that
    /// move the part keep their blocks, or the arrows that stretch it are cones.</summary>
    [Fact]
    public void TheArrowsHaveConesToMoveAndBlocksToResize() => OnADrawnBench((scene, parts) =>
    {
        var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
        Assert.Empty(Select(scene, parts.Wall));
        Action(scene, "Rotate mode");

        Assert.Equal((typeof(CylinderMesh), typeof(BoxMesh), typeof(CylinderMesh)), (TipsAfter("Move mode"), TipsAfter("Resize mode"), TipsAfter("Move mode")));

        Type TipsAfter(string mode)
        {
            Action(scene, mode);
            Settle(scene);
            return Assert.Single(gizmo.GetChildren().OfType<MeshInstance3D>()
                .Where(mesh => mesh.IsVisibleInTree() && mesh.Mesh is BoxMesh or CylinderMesh { TopRadius: 0 }).Select(mesh => mesh.Mesh.GetType()).Distinct());
        }
    });

    /// <summary>A detector is pulled along between two pipes. failure: the gold ring stays at the mouth of the first pipe, or stays when no mouth
    /// is near.</summary>
    [Fact]
    public void TheSnapMarkerIsDrawnAtTheMouthThatIsNearNow()
    {
        var (detector, pipe) = (new PartId("ball_detector"), new PartId("pipe"));
        var (scene, _) = BenchScene(detector, PlacementAnswer.Applied);
        try
        {
            var definitions = scene.World.Registry.Definitions;
            const float height = 3f, left = -1.5f, right = 1.5f;
            var leftMouth = new Vector3(left, height, 0f) + TubeMouths.Of(definitions[detector], TubeMouths.Start).Position;
            var rightMouth = new Vector3(right, height, 0f) + TubeMouths.Of(definitions[detector], TubeMouths.End).Position;
            var leftPipe = leftMouth - TubeMouths.Of(definitions[pipe], TubeMouths.End).Position;
            var rightPipe = rightMouth - TubeMouths.Of(definitions[pipe], TubeMouths.Start).Position;
            WorkshopGenericInstance At(PartId part, ulong id, Vector3 at) => WorkshopInput.Generic(RuntimeTestServices.Bundle, part, new(id), at.X, at.Y, at.Z, 0, 0, 0, 1);
            Assert.Empty(Cancel(scene));
            Install(scene, scene.World.Construction with { Instances = new(At(pipe, 90, leftPipe), At(pipe, 91, rightPipe), At(detector, 92, new(0f, height, 0f))) });
            Assert.Empty(Select(scene, scene.World.Parts.Single(part => part.PartId == detector)));
            Action(scene, "Move mode");
            Settle(scene);
            var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var arrow = gizmo.HandlePosition(0);
            Assert.Empty(Click(scene, camera.UnprojectPosition(arrow)));

            Assert.InRange(MarkerAfterPullingTo(left + .2f).DistanceTo(leftMouth), 0f, .001f);
            Assert.InRange(MarkerAfterPullingTo(right - .2f).DistanceTo(rightMouth), 0f, .001f);
            _ = MarkerAfterPullingTo(0f, shown: false);

            Vector3 MarkerAfterPullingTo(float x, bool shown = true)
            {
                using var pull = new InputEventMouseMotion { Position = camera.UnprojectPosition(arrow + Vector3.Right * x) };
                scene._Input(pull);
                Assert.True(Draws(scene), $"the marker at {x} was not drawn");
                RenderingServer.ForceDraw(false);
                var marker = Assert.Single(Descendants<MeshInstance3D>(scene), mesh => mesh.Name == "SnapSocketMarker");
                Assert.Equal(shown, marker.IsVisibleInTree());
                return marker.GlobalPosition;
            }
        }
        finally { Release(scene); }
        Assert.Empty(godot.Errors.Drain());
    }

    /// <summary>The ghost of a new part goes from the picture when the pointer leaves the bench. failure: it stays where nothing can be put.</summary>
    [Fact]
    public void AGhostThatLeavesTheBenchIsNoLongerDrawn() => OnADrawnBench((scene, _) =>
    {
        Choose(scene, new("wall"));
        Hover(new(700, 500));
        Settle(scene);
        var ghost = Assert.Single(Descendants<MachinePart>(scene).Except(scene.World.Parts));
        Assert.True(ghost.IsVisibleInTree(), "precondition: the ghost is over the bench");

        Hover(Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(BenchMiddle with { X = 9f }));
        Assert.True(Draws(scene), "the ghost's going was not drawn");
        Assert.False(ghost.IsVisibleInTree());
    });

    /// <summary>A flung list is drawn in every frame in which it moved, and rests. failure: the list hangs in its glide and then jumps, or the
    /// page draws for ever.</summary>
    [Fact]
    public void AGlidingListIsDrawnUntilItRests() => InWindow(new(915, 412), scene =>
    {
        scene.CancelTool();
        Settle(scene);
        var list = Assert.IsAssignableFrom<ScrollContainer>(Named(scene, "PartsScroll"));
        var from = Middle(MiddleButton(list));
        Swipe(scene, from, from + new Vector2(0, -100), flung: true);

        var glided = 0;
        for (var still = 0; still < 30;)
        {
            var before = list.ScrollVertical;
            RenderingServer.ForceDraw(false);
            godot.Engine.Iteration();
            var moved = list.ScrollVertical != before;
            if (moved) Assert.True(RenderingServer.HasChanged(), $"the list at {list.ScrollVertical} was not drawn");
            (glided, still) = moved ? (glided + 1, 0) : (glided, still + 1);
        }
        Assert.True(glided > 1, "precondition: the list glides on after the finger");
        Settle(scene);
    });

    /// <summary>Every animated property that a delivered part declares is drawn when its value changes, and not when it is the same. failure: a lamp
    /// or a spring stays as it was, or a part at rest has the bench drawn for ever.</summary>
    [Fact]
    public void AnAnimatedValueIsDrawnWhenItChanges() => OnADrawnBench((scene, _) =>
    {
        var seen = new HashSet<PresentationProperty>();
        foreach (var (id, definition) in scene.World.Registry.Definitions)
        {
            var bindings = definition.Presentation.Bindings;
            var wanted = Enumerable.Range(0, bindings.Count).Where(index => bindings[index].From != bindings[index].To && seen.Add(bindings[index].Property)).ToArray();
            if (wanted.Length == 0) continue;
            var part = scene.World.Registry.Create(id);
            scene.AddChild(part);
            part.PreparePreview();
            foreach (var index in wanted)
            {
                // What another value hides is not on the screen, whatever it does.
                for (var other = 0; other < bindings.Count; other++) if (bindings[other].Property == PresentationProperty.Visible) Give(other, 1f);
                Give(index, bindings[index].From);
                Settle(scene);
                Give(index, bindings[index].To);
                Assert.True(Draws(scene), $"{bindings[index].Property} of {id} was not drawn");
                Settle(scene);
                Give(index, bindings[index].To);
                Assert.False(Draws(scene), $"an equal {bindings[index].Property} of {id} was drawn again");
            }
            part.Free();
            Settle(scene);
            void Give(int index, float value) => part.ApplyDeclaredProperty(index, WorkshopDeclaredPresentation.Value(bindings[index].Property, value));
        }
        Assert.NotEmpty(seen);
    });

    /// <summary>A part that was let go stands at its start while the worker checks its new place, and then where the answer puts it: at the new
    /// place, or still at the start. failure: the bench goes on showing the part where it no longer is.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APartLetGoIsDrawnWhereTheCheckPutsIt(bool accepted) => OnADrawnBench((scene, client, parts) =>
    {
        var start = parts.Ball.Position;
        DragSelectedPreview(scene, parts.Ball, ActiveSelectedPreview.Slide);
        Settle(scene);
        var dropped = parts.Ball.Position;
        client.Answer = accepted ? PlacementAnswer.Applied : PlacementAnswer.Rejected;
        client.HoldNextCompletion = true;

        Assert.Empty(EndGesture(scene, false));
        Assert.True(client.HasHeldCompletion, "precondition: the change is being checked");
        Assert.True(Draws(scene), "the part's return to its start was not drawn");
        Assert.InRange(parts.Ball.Position.DistanceTo(start), 0f, .001f);
        Settle(scene);

        client.Complete();
        Assert.True(Draws(scene), "the answer was not drawn");
        var ball = scene.World.Parts.Single(part => part.AuthoredId == parts.Ball.AuthoredId);
        // The worker's grid moves an accepted place by 2.5 cm at most.
        Assert.InRange(ball.Position.DistanceTo(accepted ? dropped : start), 0f, .025f);
    });

    /// <summary>A ball let go beside another one, where the search for its place takes many frames: it is drawn in the frame in which it gets its place.
    /// failure: the pale ball stays on the screen until the player moves the pointer.</summary>
    [Fact]
    public void APartLetGoIsDrawnWhenItsPlaceIsFound()
    {
        var wait = Waiting(drag: true);
        try
        {
            var ball = Assert.IsAssignableFrom<MachinePart>(wait.Ball);
            (Transform3D, float) Shown() => (ball.GlobalTransform, Opacity(ball));
            Assert.True(Opacity(ball) < 1f, "precondition: the ball waits for its place");
            var frames = 0;
            for (var before = Shown(); Opacity(ball) < 1f && frames < 5000; frames++)
            {
                RenderingServer.ForceDraw(false);
                wait.Scene._Process(0);
                if (Shown() != before) Assert.True(RenderingServer.HasChanged(), $"the ball was not drawn in frame {frames}");
                before = Shown();
            }
            Assert.True(frames > 1, "precondition: the search takes more than one frame");
            Assert.Equal(1f, Opacity(ball));
        }
        finally { Release(wait.Scene); wait.Viewport.Free(); }
        Assert.Empty(godot.Errors.Drain());
    }

    private void OnADrawnBench(Action<Workshop, (MachinePart Wall, MachinePart Ball)> play) => OnADrawnBench((scene, _, parts) => play(scene, parts));

    private void OnADrawnBench(Action<Workshop, PlacementClient, (MachinePart Wall, MachinePart Ball)> play)
    {
        var (scene, client) = BenchScene(new PartId("ball"), PlacementAnswer.Applied, new MemoryStore());
        try
        {
            Assert.Empty(Cancel(scene));
            Install(scene, scene.World.Construction with
            {
                Instances = new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(90), -2f, 3f, 0f, 0f, 0f, 0f, 1f),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(91), 2f, 3f, 0f, 0f, 0f, 0f, 1f))
            });
            Settle(scene);
            play(scene, client, (scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(90)),
                scene.World.Parts.Single(part => part.AuthoredId == new GpuBodyId(91))));
        }
        finally { Release(scene); }
        Assert.Empty(godot.Errors.Drain());
    }

    /// <summary>Whether the next frame of the page would draw a picture.</summary>
    private bool Draws(Workshop scene) { Frame(scene); return RenderingServer.HasChanged(); }

    /// <summary>Destroys what is no longer used. The engine counts the end of a material as a change of the picture, and the garbage collector
    /// brings it at any time: without this, a collection after the last picture would look like a change that the test made.
    /// The second round takes what only the first one let go.</summary>
    private static void CollectUnused()
    {
        for (var round = 0; round < 2; round++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }

    /// <summary>Draws until nothing is left to draw: lists are laid out and fades end over a few frames.</summary>
    private void Settle(Workshop scene)
    {
        CollectUnused();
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
            // An earlier test can have left the pointer where this one moves it to.
            case PictureChange.GhostMoved: Choose(scene, new("wall")); Hover(new(600, 450)); break;
            case PictureChange.Undone: Assert.Empty(Select(scene, parts.Wall)); Action(scene, "Turn 90°"); break;
            case PictureChange.Loaded:
                // Only a part that was put down can be saved: the page has given out its number.
                Install(scene, scene.World.Construction with { Instances = new() });
                PlaceAt(scene, new("wall"), new(-2, 3, 0));
                Action(scene, "Save");
                Frame(scene);
                Assert.Equal(SavedWords, Status(scene));
                Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
                Action(scene, "Remove");
                break;
            case PictureChange.Reset: Phase(scene, WorkshopSimulationPhase.Running); break;
            case PictureChange.LayerChanged: Action(scene, "Front view"); break;
            case PictureChange.PointerOnAButton: Hover(new(1300, 500)); break;
            case PictureChange.PointerOffAButton: Hover(Middle(PaletteButton(scene, new("ball")))); break;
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
            case PictureChange.Loaded: LoadFirst(scene); break;
            case PictureChange.Run: Phase(scene, WorkshopSimulationPhase.Running); break;
            case PictureChange.Reset: Phase(scene, WorkshopSimulationPhase.Building); break;
            case PictureChange.MenuOpened: Assert.IsAssignableFrom<Button>(Named(scene, WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Menu))).EmitSignal(BaseButton.SignalName.Pressed); break;
            case PictureChange.PointerOnAButton: Hover(Middle(PaletteButton(scene, new("ball")))); break;
            case PictureChange.PointerOffAButton: Hover(new(1300, 500)); break;
            case PictureChange.LayerChanged: TypeDepth(scene, "2"); break;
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
