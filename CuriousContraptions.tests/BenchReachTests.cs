using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>That a player can stand every part on the bench, and that nothing which ends or meets a wait for a place leaves the
/// Workshop stuck or silent.</summary>
public sealed partial class PalettePlacementTests
{
    public enum WayToTheBench { FrontClick, FrontDrag, HeightArrow, DownButton }

    /// <summary>Every part of the Free workshop can be stood on the bench by a click in the front view, by a drag down there, by its height arrow
    /// and by the button ↓: its lowest drawn point is on the bench top. A click in the front view at any height just above or below that top
    /// puts the part down. failure: a Weight stays 0.4 m above the bench and drops at Run, or a click on the bench does nothing.</summary>
    [Theory]
    [InlineData(WayToTheBench.FrontClick)]
    [InlineData(WayToTheBench.FrontDrag)]
    [InlineData(WayToTheBench.HeightArrow)]
    [InlineData(WayToTheBench.DownButton)]
    public async Task EveryPartCanBeStoodOnTheBench(WayToTheBench way)
    {
        var viewport = new SubViewport { Size = new(1440, 900), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied, viewport: viewport);
        try
        {
            Assert.Empty(Cancel(scene));
            if (way is WayToTheBench.FrontClick or WayToTheBench.FrontDrag) Action(scene, "Front view");
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var wrong = new List<string>();
            foreach (var id in scene.World.Registry.Definitions.Keys)
            {
                if (way == WayToTheBench.FrontClick)
                    foreach (var height in new[] { -.2f, -.3f, -.4f })
                    {
                        Choose(scene, id);
                        Assert.Empty(Click(scene, camera.UnprojectPosition(new(0f, height, 0f))));
                        if (scene.World.Parts.Count != 1) { wrong.Add($"{id}: a click at height {height} says {Status(scene)}"); Assert.Empty(Cancel(scene)); }
                        else Assert.Empty(Undo(scene));
                    }
                Choose(scene, id);
                if (way == WayToTheBench.FrontClick) Assert.Empty(Click(scene, camera.UnprojectPosition(new(0f, -.5f, 0f))));
                else await scene.Ask(_ => scene.PlaceAsync(id, new(new(0f, 3f, 0f), Quaternion.Identity, null, PlacementRefusal.None)));
                if (scene.World.Parts.Count != 1) { wrong.Add($"{id}: {Status(scene)}"); Assert.Empty(Cancel(scene)); continue; }
                if (way != WayToTheBench.FrontClick) Lower(scene.World.Parts[0], camera);
                // A bend's artwork dips 3 cm below its solid, and the Balloon's string is not solid.
                var gap = Assert.NotNull(PlacementShadows.ArtworkBounds(scene.World.Parts[0])).Position.Y - BenchMiddle.Y;
                if (gap > .05f || gap < -.07f && id != new PartId("balloon")) wrong.Add($"{id}: {gap:0.00} m from the bench at {scene.World.Parts[0].Position}");
                for (var step = 0; step < 12 && scene.World.Parts.Count > 0; step++) Assert.Empty(Undo(scene));
                Assert.Empty(scene.World.Parts);
                godot.Engine.Iteration(); // A frame, as on the page: without one the engine's queue of layout calls runs full.
            }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }

        void Lower(MachinePart part, Camera3D camera)
        {
            Assert.Empty(Select(scene, part));
            if (way == WayToTheBench.FrontDrag)
            {
                using var slide = new InputEventMouseMotion { Position = camera.UnprojectPosition(part.GlobalPosition + Vector3.Down * 5f) };
                Assert.Empty(Input(scene, slide));
                Assert.Empty(EndGesture(scene, false));
                return;
            }
            Assert.Empty(EndGesture(scene, false));
            if (way == WayToTheBench.DownButton)
            {
                for (var step = 0; step < 8; step++) Action(scene, "↓");
                return;
            }
            var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
            gizmo.Show(PartHandles.Move);
            gizmo.Follow(part, true, camera);
            var handle = gizmo.HandlePosition(1);
            Assert.Empty(Click(scene, camera.UnprojectPosition(handle)));
            Assert.Equal(1, gizmo.ActiveAxis);
            using (var pull = new InputEventMouseMotion { Position = camera.UnprojectPosition(handle + Vector3.Down * 5f) }) scene._Input(pull);
            Assert.Empty(EndGesture(scene, false));
        }
    }

    /// <summary>A ball on its way beside another one at (-3, 0, 0), clicked there or let go there, with a search that takes many frames.</summary>
    private sealed record Wait(Workshop Scene, PlacementClient Client, SubViewport Viewport, MemoryStore Store)
    {
        public static readonly GpuBodyId Taken = new(1);
        /// <summary>Where the dragged ball stood before the drag.</summary>
        public Vector3 Start { get; init; }
        /// <summary>The ball that waits, once it is a part of the machine.</summary>
        public MachinePart? Ball => Scene.World.Parts.SingleOrDefault(part => part.AuthoredId != Taken);
        /// <summary>Lets the page draw until the ball has its place, or for a few frames where it will get none.</summary>
        public void Go(bool answers)
        {
            for (var frame = 0; frame < (answers ? 5000 : 5) && !(answers && Ball is { } ball && Opacity(ball) == 1f); frame++) Scene._Process(0);
        }
    }

    private Wait Waiting(bool drag)
    {
        var viewport = new SubViewport { Size = new(1440, 900), HandleInputLocally = true };
        godot.Tree.Root.AddChild(viewport);
        var (ball, store) = (new PartId("ball"), new MemoryStore());
        var (scene, client) = BenchScene(ball, PlacementAnswer.Applied, store, viewport);
        PlaceAt(scene, ball, new(-3f, BallStanding, 0f));
        if (drag) PlaceAt(scene, ball, new(0f, BallStanding, 0f));
        else Choose(scene, ball);
        var start = scene.World.Parts[^1].Position;
        scene._Process(0);
        godot.Engine.Iteration();
        var camera = Assert.Single(Descendants<Camera3D>(scene));
        var beside = camera.UnprojectPosition(new(-3f, BenchMiddle.Y, .4f));
        if (drag)
        {
            Assert.Empty(Cancel(scene));
            var grabbed = camera.UnprojectPosition(start);
            Assert.Empty(Click(scene, grabbed));
            scene.SearchTime = scene.FinishTime = TimeSpan.Zero; // One step in each frame.
            using var slide = new InputEventMouseMotion { Position = grabbed + beside - camera.UnprojectPosition(BenchMiddle) };
            Assert.Empty(Input(scene, slide));
            Assert.Empty(EndGesture(scene, false));
        }
        else
        {
            scene.SearchTime = scene.FinishTime = TimeSpan.Zero;
            Assert.Empty(Click(scene, beside));
        }
        return new(scene, client, viewport, store) { Start = start };
    }

    private static TheoryData<bool, T> ByClickAndByDrag<T>() where T : struct, Enum
    {
        var rows = new TheoryData<bool, T>();
        foreach (var drag in new[] { false, true })
            foreach (var value in Enum.GetValues<T>()) rows.Add(drag, value);
        return rows;
    }

    public enum EndOfWait { Answer, Escape, BackToBuilding, FrontView }
    public static TheoryData<bool, EndOfWait> EndsOfWaits => ByClickAndByDrag<EndOfWait>();

    /// <summary>However the wait of a click or a release ends, the player can go on: the parts and the depths are there to choose, and the next
    /// part goes on the bench. "Back to building", after a Run that waits for the ball, gives the ball up as Escape does. failure: the parts
    /// stay grey, or the ball lands or the machine starts although the player has given it up.</summary>
    [Theory]
    [MemberData(nameof(EndsOfWaits))]
    public void ThePlayerCanGoOnHoweverAWaitEnds(bool drag, EndOfWait end) => InTurn(() =>
    {
        var wait = Waiting(drag);
        var scene = wait.Scene;
        try
        {
            scene._Process(0);
            if (end == EndOfWait.Escape) Assert.Empty(Cancel(scene));
            if (end == EndOfWait.BackToBuilding)
                for (var press = 0; press < 2; press++) RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            if (end == EndOfWait.FrontView) Action(scene, "Front view");
            var answers = end is EndOfWait.Answer or EndOfWait.FrontView;
            wait.Go(answers);
            if (answers) Assert.InRange(Assert.IsAssignableFrom<MachinePart>(wait.Ball).Position.DistanceTo(new(-3f, BallStanding, 0f)), .67f, 1.2f);
            else if (drag) Assert.InRange(Assert.IsAssignableFrom<MachinePart>(wait.Ball).Position.DistanceTo(wait.Start), 0f, .002f);
            else Assert.Null(wait.Ball);
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);

            var domino = new PartId("domino");
            Assert.False(PaletteButton(scene, domino).Disabled);
            Assert.True(DepthRow(scene).Editable);
            Assert.False(RunButton(scene).Disabled);
            scene.SearchTime = scene.FinishTime = TimeSpan.MaxValue;
            Action(scene, "3D view");
            Choose(scene, domino);
            Assert.Empty(Click(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(new(3f, BenchMiddle.Y, 0f))));
            Assert.Single(scene.World.Parts, part => part.PartId == domino);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); wait.Viewport.Free(); }
    });

    public enum AskedInAWait { Save, Load, Undo, Run, Remove, Part, Depth, Turn, Lift }
    public static TheoryData<bool, AskedInAWait> AskedInWaits => ByClickAndByDrag<AskedInAWait>();

    /// <summary>What the player asks for while a click or a release still looks for its place waits for the ball and is then done. When the
    /// search takes long, the page says so by itself. failure: the player has to ask again, the ball is lost, or the page says nothing.</summary>
    [Theory]
    [MemberData(nameof(AskedInWaits))]
    public void WhatIsAskedDuringAWaitIsDoneOnceTheBallHasItsPlace(bool drag, AskedInAWait asked) => InTurn(() =>
    {
        const string StillChecked = "still being checked";
        var wait = Waiting(drag);
        var scene = wait.Scene;
        try
        {
            var clock = new SearchClock();
            scene.SearchClock = clock;
            var commands = wait.Client.Commands.Count;
            switch (asked)
            {
                case AskedInAWait.Save: Action(scene, "Save"); break;
                case AskedInAWait.Load: Action(scene, "Load"); break;
                case AskedInAWait.Undo: Assert.Empty(Undo(scene)); break;
                case AskedInAWait.Run: PressKey(scene, Key.Space); break;
                case AskedInAWait.Remove: PressKey(scene, Key.Delete); break;
                case AskedInAWait.Part: Choose(scene, new("domino")); break;
                case AskedInAWait.Depth: TypeDepth(scene, "1"); break;
                case AskedInAWait.Turn: Action(scene, "Turn 90°"); break;
                case AskedInAWait.Lift: Action(scene, "↑"); break;
                default: throw new ArgumentOutOfRangeException(nameof(asked));
            }
            scene._Process(0);
            Assert.DoesNotContain(StillChecked, VisibleStatus(scene), StringComparison.Ordinal);
            clock.Wait(1.5);
            scene._Process(0);
            Assert.Contains(StillChecked, VisibleStatus(scene), StringComparison.Ordinal);
            Assert.Equal(commands, wait.Client.Commands.Count);
            Assert.Empty(wait.Store.Bytes);

            for (var frame = 0; frame < 5000 && !Done(); frame++) scene._Process(0);
            Assert.True(Done(), "the press was lost: " + Status(scene));
            Assert.Equal(WorkshopCommandKind.Construct, wait.Client.Commands[commands].Kind);
            if (asked != AskedInAWait.Undo && wait.Ball is { } put)
                Assert.InRange((put.Position - new Vector3(-3f, put.Position.Y, 0f)).Length(), .6f, 1.2f);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); wait.Viewport.Free(); }

        bool Done() => asked switch
        {
            AskedInAWait.Save => wait.Store.Bytes.Length > 0 && wait.Ball is not null,
            AskedInAWait.Load => Named(scene, "SavesPanel").Visible && wait.Ball is not null,
            AskedInAWait.Undo => wait.Client.Commands.Count > 1 && (drag ? wait.Ball?.Position.DistanceTo(wait.Start) < .002f && Opacity(wait.Ball) == 1f : wait.Ball is null) &&
                Status(scene).StartsWith("Undone", StringComparison.Ordinal),
            AskedInAWait.Run => scene.World.WorkshopPhase == WorkshopSimulationPhase.Running,
            AskedInAWait.Remove => wait.Ball is null && wait.Client.Commands.Count >= 2,
            AskedInAWait.Part => Status(scene) == "Choose a place on the bench.",
            // A part that has just been put down sets the depth in use.
            AskedInAWait.Depth => wait.Ball is { } ball && Opacity(ball) == 1f && Math.Abs(DepthRow(scene).Value - ball.Position.Z) < .06f,
            AskedInAWait.Turn => wait.Ball is { } ball && !ball.Basis.IsEqualApprox(Basis.Identity),
            AskedInAWait.Lift => wait.Ball?.Position.Y > BallStanding + .4f,
            _ => throw new ArgumentOutOfRangeException(nameof(asked))
        };
    });

    public enum ClickedControl { Run, Part, Undo }
    public static TheoryData<bool, bool, ClickedControl> ClicksInWaits
    {
        get
        {
            var rows = new TheoryData<bool, bool, ClickedControl>();
            foreach (var drag in new[] { false, true })
                foreach (var answerPending in new[] { false, true })
                    foreach (var control in Enum.GetValues<ClickedControl>()) rows.Add(drag, answerPending, control);
            return rows;
        }
    }

    /// <summary>One mouse click on a control that needs a settled bench is enough while the last change is on its way, both while the game looks
    /// for its place and while the machine checks it: it is done after the change. A control that has another reason to be off stays off.
    /// failure: the button is off for that moment, and the click is lost.</summary>
    [Theory]
    [MemberData(nameof(ClicksInWaits))]
    public void AMouseClickDuringAWaitIsDoneAfterIt(bool drag, bool answerPending, ClickedControl clicked) => InTurn(() =>
    {
        var wait = Waiting(drag);
        var (scene, client, viewport) = (wait.Scene, wait.Client, wait.Viewport);
        try
        {
            var edits = client.Commands.Count;
            if (answerPending)
            {
                client.HoldNextCompletion = true;
                for (var frame = 0; frame < 5000 && !client.HasHeldCompletion; frame++) scene._Process(0);
            }
            scene._Process(0); // The machine's buttons follow it in the next frame.
            Assert.Equal(answerPending, client.HasHeldCompletion);
            Assert.True(ActionButton(scene, "Pause").Disabled);
            var asked = client.Commands.Count;

            godot.Engine.Iteration(); // The rows get their places.
            MouseClick(viewport, clicked switch
            {
                ClickedControl.Run => RunButton(scene),
                ClickedControl.Part => Descendants<Button>(scene).First(button => button.HasMeta("part_kind")),
                ClickedControl.Undo => ActionButton(scene, "↺ Undo"),
                _ => throw new ArgumentOutOfRangeException(nameof(clicked))
            });
            Assert.Equal(asked, client.Commands.Count);

            if (answerPending) client.Complete();
            for (var frame = 0; frame < 5000 && !Done(); frame++) scene._Process(0);
            Assert.True(Done(), "the click was lost: " + Status(scene));
            Assert.Equal(clicked switch
            {
                ClickedControl.Run => [WorkshopCommandKind.Construct, WorkshopCommandKind.Run],
                ClickedControl.Undo => [WorkshopCommandKind.Construct, WorkshopCommandKind.Construct],
                _ => new[] { WorkshopCommandKind.Construct }
            }, client.Commands.Skip(edits).Select(command => command.Kind));
            Assert.Empty(godot.Errors.Drain());

            bool Done() => clicked == ClickedControl.Part ? client.Commands.Count == edits + 1 && HasChosen(scene)
                : client.Commands.Count == edits + 2;
        }
        finally { Release(scene); viewport.Free(); }
    });

    /// <summary>The mouse goes down on a row before the machine has answered and up after it, on a slow page a common click. It counts, and the
    /// list keeps its rows, all of them on, from the change to its answer. failure: the answer builds the list anew or the wait turns the row
    /// grey, and the click is lost without a word.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClickOnARowThatSpansTheAnswerCounts(bool drag)
    {
        var wait = Waiting(drag);
        var (scene, client, viewport) = (wait.Scene, wait.Client, wait.Viewport);
        try
        {
            var rows = PaletteRows(scene);
            client.HoldNextCompletion = true;
            for (var frame = 0; frame < 5000 && !client.HasHeldCompletion; frame++) scene._Process(0);
            Assert.True(client.HasHeldCompletion);
            godot.Engine.Iteration();
            scene._Process(0);
            Assert.All(rows, row => Assert.False(row.Disabled));

            MouseClick(viewport, rows[0], held: () =>
            {
                client.Complete();
                wait.Go(answers: true);
                godot.Engine.Iteration();
            });
            Assert.NotNull(wait.Ball);
            Assert.Equal(rows, PaletteRows(scene));
            Assert.Equal("Choose a place on the bench.", VisibleStatus(scene));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>Clicks a control with the mouse, as a player does: a control that is off or covered takes no click.</summary>
    /// <param name="held">What happens while the button of the mouse is down.</param>
    private static void MouseClick(SubViewport viewport, Control control, Action? held = null)
    {
        var at = Middle(control);
        using (var move = new InputEventMouseMotion { Position = at, GlobalPosition = at }) viewport.PushInput(move, true);
        Assert.Same(control, viewport.GuiGetHoveredControl());
        foreach (var down in new[] { true, false })
        {
            if (!down) held?.Invoke();
            using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at };
            viewport.PushInput(press, true);
        }
    }

    /// <summary>While the game looks for the place of a click or a release, the player turns the view, or takes the other handles of the released
    /// ball. That happens, and the ball still gets the place of the click or the release. failure: the released ball goes back to its start
    /// without a word.</summary>
    [Theory]
    [InlineData(false, "View ↷")]
    [InlineData(true, "View ↷")]
    [InlineData(true, "Move mode")]
    public void AnotherViewOrHandleDoesNotCostTheWaitingPart(bool drag, string label)
    {
        var wait = Waiting(drag);
        var (scene, viewport) = (wait.Scene, wait.Viewport);
        try
        {
            var (camera, gizmo) = (Assert.Single(Descendants<Camera3D>(scene)), Assert.Single(Descendants<RotationGizmo>(scene)));
            var button = ActionButton(scene, label);
            scene._Process(0);
            if (!button.IsVisibleInTree()) Action(scene, "Menu");
            scene._Process(0);
            godot.Engine.Iteration();
            var (from, handles, commands) = (camera.GlobalPosition, gizmo.Shown, wait.Client.Commands.Count);

            MouseClick(viewport, button);
            Assert.True(camera.GlobalPosition.DistanceTo(from) > 1f || gizmo.Shown != handles, "the button did nothing");
            Assert.Equal(commands, wait.Client.Commands.Count);

            wait.Go(answers: true);
            Assert.InRange(Assert.IsAssignableFrom<MachinePart>(wait.Ball).Position.DistanceTo(new(-3f, BallStanding, 0f)), .67f, 1.2f);
            Assert.Equal(commands + 1, wait.Client.Commands.Count);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); viewport.Free(); }
    }

    /// <summary>The first press, beside the part and its arrows, lets go of the part. The second comes before the next frame, where a turn ring
    /// of that part would be. failure: the second press reports "Something went wrong" or turns the part that is no longer chosen.</summary>
    [Fact]
    public void ASecondPressInTheSameFrameTakesNoHandleThatIsGone()
    {
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied);
        try
        {
            var (camera, gizmo) = (Assert.Single(Descendants<Camera3D>(scene)), Assert.Single(Descendants<RotationGizmo>(scene)));
            Assert.Empty(Click(scene, camera.UnprojectPosition(BenchMiddle)));
            var ball = Assert.Single(scene.World.Parts);
            ShowHandles(PartHandles.Move);
            var reach = gizmo.HandlePosition(0).DistanceTo(ball.GlobalPosition);
            var onARing = camera.UnprojectPosition(ball.GlobalPosition + new Vector3(1f, 1f, 0f).Normalized() * reach);

            Press();
            Assert.Equal(PartHandles.None, gizmo.Shown); // setup precondition: the first press let go of the ball
            var said = Status(scene);
            Press();
            Assert.False(gizmo.Dragging);
            Assert.Equal(said, Status(scene));

            ShowHandles(PartHandles.Turn); // Control: the same press with the rings shown takes one.
            Assert.Empty(Click(scene, onARing));
            Assert.True(gizmo.Dragging);
            Assert.Empty(EndGesture(scene, true));
            Assert.Empty(godot.Errors.Drain());

            void ShowHandles(PartHandles handles)
            {
                Assert.Empty(Select(scene, ball));
                Assert.Empty(EndGesture(scene, false));
                gizmo.Show(handles);
                gizmo.Follow(ball, true, camera);
            }
            void Press()
            {
                Assert.Empty(Click(scene, onARing));
                Assert.Empty(EndGesture(scene, false));
            }
        }
        finally { Release(scene); }
    }

    public enum WayToADepth { Place, Drag, EscapedDrag, Arrow, RefusedKey, Undo, UndoneSlide, UndoneDelete }

    /// <summary>The depth in use is that of the part that the player has just put down, or that Undo has put back. failure: the player moves a
    /// ball in the angled view, takes the front view, and the ball is pale there and no click takes it.</summary>
    [Theory]
    [InlineData(WayToADepth.Place)]
    [InlineData(WayToADepth.Drag)]
    [InlineData(WayToADepth.EscapedDrag)]
    [InlineData(WayToADepth.Arrow)]
    [InlineData(WayToADepth.RefusedKey)]
    [InlineData(WayToADepth.Undo)]
    [InlineData(WayToADepth.UndoneSlide)]
    [InlineData(WayToADepth.UndoneDelete)]
    public void ThePartJustPutDownCanBeTakenInTheFrontView(WayToADepth way)
    {
        const float Aside = 1.5f; // Metres along the bench's depth, far outside the part of it that the front view shows solid.
        var (scene, client) = BenchScene(new PartId("ball"), PlacementAnswer.Applied);
        try
        {
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var gizmo = Assert.Single(Descendants<RotationGizmo>(scene));
            Assert.Empty(Click(scene, camera.UnprojectPosition(BenchMiddle + (way is WayToADepth.Place or WayToADepth.UndoneSlide ? Vector3.Back * Aside : Vector3.Zero))));
            MachinePart Placed(PartId kind) => Assert.Single(scene.World.Parts, part => part.PartId == kind);
            MachinePart Ball() => Placed(new("ball"));
            var depth = way switch
            {
                WayToADepth.Place or WayToADepth.Drag or WayToADepth.EscapedDrag or WayToADepth.Arrow or WayToADepth.UndoneSlide => Aside,
                _ => 0f
            };
            switch (way)
            {
                case WayToADepth.Drag or WayToADepth.EscapedDrag or WayToADepth.Undo:
                    Assert.Empty(Select(scene, Ball()));
                    using (var slide = new InputEventMouseMotion { Position = camera.UnprojectPosition(Ball().GlobalPosition + Vector3.Back * Aside) })
                        Assert.Empty(Input(scene, slide));
                    client.HoldNextCompletion = way == WayToADepth.EscapedDrag;
                    Assert.Empty(EndGesture(scene, false));
                    if (way == WayToADepth.EscapedDrag)
                    {
                        Assert.Empty(Cancel(scene));
                        client.Complete();
                    }
                    if (way != WayToADepth.Undo) break;
                    Assert.InRange(Ball().Position.Z, Aside - .2f, Aside + .2f);
                    Action(scene, "↺ Undo");
                    break;
                case WayToADepth.Arrow:
                    gizmo.Show(PartHandles.Move);
                    gizmo.Follow(Ball(), true, camera);
                    var handle = gizmo.HandlePosition(2);
                    Assert.Empty(Click(scene, camera.UnprojectPosition(handle)));
                    Assert.Equal(2, gizmo.ActiveAxis);
                    using (var pull = new InputEventMouseMotion { Position = camera.UnprojectPosition(handle + Vector3.Back * Aside) }) scene._Input(pull);
                    Assert.Empty(EndGesture(scene, false));
                    break;
                case WayToADepth.RefusedKey:
                    client.Answer = PlacementAnswer.Rejected;
                    using (var key = new InputEventKey { Pressed = true, Keycode = Key.Pageup }) Assert.Empty(Input(scene, key));
                    break;
                case WayToADepth.UndoneSlide:
                    var domino = new PartId("domino");
                    Choose(scene, domino);
                    Assert.Empty(Click(scene, camera.UnprojectPosition(BenchMiddle + Vector3.Left * 2f)));
                    Assert.Empty(Select(scene, Ball()));
                    using (var slide = new InputEventMouseMotion { Position = camera.UnprojectPosition(Ball().GlobalPosition + Vector3.Right * Aside) })
                        Assert.Empty(Input(scene, slide));
                    Assert.Empty(EndGesture(scene, false));
                    Assert.Empty(Select(scene, Placed(domino)));
                    Assert.InRange(DepthRow(scene).Value, -.2f, .2f);
                    Action(scene, "↺ Undo");
                    break;
                case WayToADepth.UndoneDelete:
                    using (var key = new InputEventKey { Pressed = true, Keycode = Key.Delete }) Assert.Empty(Input(scene, key));
                    Assert.Empty(scene.World.Parts);
                    TypeDepth(scene, "1.5");
                    Action(scene, "↺ Undo");
                    break;
            }
            Assert.InRange(Ball().Position.Z, depth - .2f, depth + .2f);

            Assert.Empty(Cancel(scene));
            Action(scene, "Front view");
            scene._Process(0);
            Assert.False(HasSelected(scene));
            Assert.Equal(1f, Opacity(Ball()));
            Assert.Empty(Click(scene, camera.UnprojectPosition(Ball().GlobalPosition)));
            scene._Process(0);
            Assert.True(HasSelected(scene), "the click did not take the ball");
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A turn or a lift leaves the chosen part at its depth, so the depth the player has picked for it stays. failure: the player picks
    /// a depth, turns the ball first, and "Move selected here" then does nothing, without a word.</summary>
    [Theory]
    [InlineData("Turn 90°")]
    [InlineData("↑")]
    public void ADepthPickedForThePartOutlastsATurnOrALift(string pressed) => ChosenBall(scene =>
    {
        const float Picked = 2f;
        TypeDepth(scene, "2");
        var before = scene.World.Construction;
        Action(scene, pressed);
        Assert.NotEqual(before, scene.World.Construction);
        Action(scene, "Move selected here");
        Assert.InRange(Assert.Single(scene.World.Parts).Position.Z, Picked - .01f, Picked + .01f);
    });

    /// <summary>failure: "Move selected here" does nothing without a word, because the part is at that depth already.</summary>
    [Fact]
    public void MovingAPartToTheDepthItHasSaysSo() => ChosenBall(scene =>
    {
        var before = scene.World.Construction;
        Action(scene, "Move selected here");
        Assert.Equal(before, scene.World.Construction);
        Assert.Contains("already at this depth", VisibleStatus(scene), StringComparison.Ordinal);
    });

    /// <summary>A refusal stands on the status line while the next change is being checked, and goes when that change is accepted. failure: the
    /// line still says "The part is already at this depth" after Page Up has moved the part, or it is empty before the machine has answered.</summary>
    [Fact]
    public void ARefusalStandsUntilAChangeIsAccepted() => ChosenBall((scene, client) =>
    {
        const string Refusal = "already at this depth";
        var before = scene.World.Construction;
        Action(scene, "Move selected here");
        client.HoldNextCompletion = true;
        using (var key = new InputEventKey { Pressed = true, Keycode = Key.Pageup }) Assert.Empty(Input(scene, key));
        Assert.Contains(Refusal, VisibleStatus(scene), StringComparison.Ordinal);

        client.Complete();
        Assert.NotEqual(before, scene.World.Construction);
        Assert.DoesNotContain(Refusal, VisibleStatus(scene), StringComparison.Ordinal);
    });

    /// <summary>With a part in hand a click beyond the bench is refused, and an Undo takes another part away. The line says what Undo took back,
    /// and the part is still in hand. failure: the refusal stays, or the next click places nothing.</summary>
    [Fact]
    public void AfterAnAcceptedUndoThePartInHandIsStillToBePlaced() => ChosenBall(scene =>
    {
        Choose(scene, new PartId("ball"));
        var inHand = VisibleStatus(scene);
        Assert.Empty(Click(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(BenchMiddle with { X = 9f })));
        Assert.NotEqual(inHand, VisibleStatus(scene));
        Assert.Empty(Undo(scene));
        Assert.Empty(scene.World.Construction.Instances);
        Assert.Equal("Undone: Basketball placed.", VisibleStatus(scene));
        Assert.Empty(ClickBench(scene));
        Assert.Single(scene.World.Construction.Instances);
    });

    /// <summary>failure: nothing is in hand or selected, and after an accepted Undo the line still names the earlier refusal.</summary>
    [Fact]
    public void AfterAnAcceptedUndoWithNothingInHandTheRefusalIsGone() => ChosenBall(scene =>
    {
        Assert.Empty(Cancel(scene));
        Action(scene, "Turn 90°");
        var refusal = VisibleStatus(scene);
        Assert.Equal("Choose a part that can be moved first.", refusal);
        Assert.Empty(Undo(scene));
        Assert.Empty(scene.World.Construction.Instances);
        Assert.Equal("Undone: Basketball placed.", VisibleStatus(scene));
    });

    /// <summary>failure: a change that the machine refuses clears the line as an accepted one does, and the player is not told why nothing moved.</summary>
    [Fact]
    public void ARefusedChangeSaysSoInPlaceOfAnEarlierRefusal() => ChosenBall((scene, client) =>
    {
        var before = scene.World.Construction;
        Action(scene, "Move selected here");
        client.Answer = PlacementAnswer.Rejected;
        using (var key = new InputEventKey { Pressed = true, Keycode = Key.Pageup }) Assert.Empty(Input(scene, key));
        Assert.Equal(before, scene.World.Construction);
        Assert.Equal(Refused, VisibleStatus(scene));
    });

    private void ChosenBall(Action<Workshop> play) => ChosenBall((scene, _) => play(scene));

    /// <summary>Plays with a ball that has just been put down and is selected.</summary>
    private void ChosenBall(Action<Workshop, PlacementClient> play)
    {
        var (scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            play(scene, client);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>The simulation has stopped in an edit, and the way back to building takes long. The page says that it is still going there, and
    /// arrives. failure: the page tells the player to press a button that does nothing now.</summary>
    [Fact]
    public void AnOverdueWayBackFromAStoppedMachineIsNamed()
    {
        var (scene, client) = BenchScene(new PartId("ball"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            client.Answer = PlacementAnswer.Faulted;
            Action(scene, "Turn 90°");
            Assert.Equal(WorkshopSimulationPhase.Faulted, scene.World.WorkshopPhase);
            client.Answer = PlacementAnswer.Applied;
            client.HoldNextCompletion = true;
            Action(scene, "↶ Reset");
            client.TransportState = WorkshopTransportState.TimedOut;
            scene._Process(0);
            Assert.Equal("Going back to building takes longer than usual.", VisibleStatus(scene));

            client.TransportState = WorkshopTransportState.Ready;
            client.Complete();
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A ball still in hand is lifted twice by half a metre with the lift button and put down a metre above its place on the bench, also
    /// when the browser lost the first release. failure: the press that begins a lift gives up the ball in hand or its height.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APartInHandKeepsItsLiftAtTheNextPress(bool lost)
    {
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied);
        try
        {
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            using (var over = new InputEventMouseMotion { Position = camera.UnprojectPosition(BenchMiddle) }) Assert.Empty(Input(scene, over));
            scene._Process(0);
            var rise = camera.UnprojectPosition(Vector3.Up) - camera.UnprojectPosition(Vector3.Zero);
            for (var lift = 0; lift < 2; lift++)
            {
                using (var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true }) scene._Input(press);
                BeginSelectedLift(scene);
                using (var up = new InputEventMouseMotion { Position = scene.GetViewport().GetMousePosition() + rise * .5f }) scene._Input(up);
                if (!lost || lift == 1) Assert.Empty(EndGesture(scene, false));
            }
            Assert.Empty(ClickBench(scene));
            var ball = Assert.Single(scene.World.Parts);
            Assert.InRange(ball.Position.Y - BallStanding, .95f, 1.15f); // The height goes up to the next 0.1 m of the grid.
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A browser may never tell of a release, as when the window loses the focus. The ball that the player held, by itself, by the lift
    /// button or by a handle, goes back to its start then, also when only the next press shows it. failure: the ball stays shown at a place
    /// where the machine does not have it, and follows the pointer without a pressed button.</summary>
    [Theory]
    [InlineData(ActiveSelectedPreview.Slide, true)]
    [InlineData(ActiveSelectedPreview.Slide, false)]
    [InlineData(ActiveSelectedPreview.Lift, true)]
    [InlineData(ActiveSelectedPreview.Lift, false)]
    [InlineData(ActiveSelectedPreview.GizmoMove, true)]
    [InlineData(ActiveSelectedPreview.GizmoMove, false)]
    public void AHoldWhoseReleaseIsLostIsGivenUp(ActiveSelectedPreview hold, bool focus)
    {
        var (scene, client) = BenchScene(new PartId("ball"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            var ball = Assert.Single(scene.World.Parts);
            var (start, edits) = (ball.Position, client.EditCount);
            DragSelectedPreview(scene, ball, hold);

            if (focus) scene.GetWindow().EmitSignal(Window.SignalName.FocusExited);
            else
            {
                using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true };
                scene._Input(press);
            }
            Assert.InRange(ball.Position.DistanceTo(start), 0f, .002f);
            using (var move = new InputEventMouseMotion { Position = new(500f, 300f) })
            {
                scene._Input(move);
                Assert.Empty(Input(scene, move));
            }
            Assert.Empty(EndGesture(scene, false));
            Assert.InRange(ball.Position.DistanceTo(start), 0f, .002f);
            Assert.Equal(edits, client.EditCount);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }
}
