using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What the player has in hand while something else is done, and what the page says about it (player-experience.md, rules 1, 2
/// and 6).</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>Two wires asked for one after the other behind a slow change are both made. failure: only the first is made, because the
    /// strand of the first is still in hand when the second begins.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoConnectionsAskedForAtOnceAreBothMade(bool emptyBenchBetween) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        Lay(scene, ("battery", -4, 3), ("motor", -1, 3), ("battery", 2, 3), ("motor", 5, 3));
        TakeTool(scene, "Power");
        var edit = AskForCapacity(scene, client);
        Press(scene, SocketAt(scene, 1, "Supply"));
        Press(scene, SocketAt(scene, 2, "PowerIn"));
        if (emptyBenchBetween) Press(scene, EmptyBench(scene));
        Press(scene, SocketAt(scene, 3, "Supply"));
        Press(scene, SocketAt(scene, 4, "PowerIn"));
        client.Complete();
        Ended(edit);
        Frame(scene);
        Assert.Equal([(1ul, 2ul), (3ul, 4ul)], scene.World.Construction.Connections.Select(link => (link.Source.Value, link.Target.Value)));
    }));

    public enum Change { Placed, Removed, Moved, Turned, Set, Atmosphere, Connected, Disconnected }

    /// <summary>After Undo the page says what was taken back. failure: it still says "Connected" when the wire is gone, or the player does
    /// not know which change was undone.</summary>
    [Theory]
    [InlineData(Change.Placed, "Undone: Battery placed.")]
    [InlineData(Change.Removed, "Undone: Battery removed.")]
    [InlineData(Change.Moved, "Undone: Battery moved.")]
    [InlineData(Change.Turned, "Undone: Battery turned.")]
    [InlineData(Change.Set, "Undone: Battery changed.")]
    [InlineData(Change.Atmosphere, "Undone: atmosphere changed.")]
    [InlineData(Change.Connected, "Undone: Battery connected to Electric motor.")]
    [InlineData(Change.Disconnected, "Undone: Battery disconnected from Electric motor.")]
    public void UndoSaysWhatItTookBack(Change change, string words) => OnPage(1366, 650, 1, (scene, _) =>
    {
        PlaceAt(scene, new("motor"), new(2, 3, 0));
        PlaceAt(scene, new("battery"), new(-2, 3, 0));
        Frame(scene);
        if (change is Change.Connected or Change.Disconnected)
        {
            TakeTool(scene, "Power");
            Press(scene, SocketAt(scene, 2, "Supply"));
            Press(scene, SocketAt(scene, 1, "PowerIn"));
            Assert.Single(scene.World.Construction.Connections);
            Strike(scene, Key.Escape, Key.Escape);
        }
        else if (change != Change.Placed) Press(scene, BodyAt(scene, 2));
        var before = scene.World.Construction;
        switch (change)
        {
            case Change.Removed: Strike(scene, Key.Delete, Key.Delete); break;
            case Change.Moved: Drag(scene, BodyAt(scene, 2), BodyAt(scene, 2) + new Vector2(60, 0)); break;
            case Change.Turned: Action(scene, "Turn 90°"); break;
            case Change.Set:
                var battery = (WorkshopGenericInstance)scene.World.Construction.Instances[1];
                Ended(scene.Ask(_ => scene.ApplyDeclaredParametersAsync(battery.Id,
                    new(new Dictionary<ParameterId, float>(battery.Parameters.ToDictionary()) { [new("capacity")] = 900f }))));
                break;
            case Change.Atmosphere: Ended(scene.ApplyAtmosphereAsync(AtmospherePreset.Vacuum)); break;
            case Change.Disconnected: Ended(scene.TakeStrandAway()); break;
        }
        Frame(scene);
        if (change is not (Change.Placed or Change.Connected)) Assert.NotEqual(before, scene.World.Construction);
        Strike(scene, Key.Z, Key.Z, control: true);
        Frame(scene);
        Assert.Equal(words, Status(scene));
    });

    /// <summary>A connection that the machine refuses stays in hand, also when the player has clicked on another part meanwhile: that click is not
    /// done, as everything behind a refusal. failure: the strand is gone and has to be begun again, or the next click connects the other part.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARefusedConnectionStaysInHand(bool anotherClicked) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        Lay(scene, ("battery", -4, 3), ("motor", 0, 3), ("battery", 4, 3));
        TakeTool(scene, "Power");
        Press(scene, SocketAt(scene, 1, "Supply"));
        client.Answer = PlacementAnswer.Rejected;
        client.HoldNextCompletion = true;
        Press(scene, SocketAt(scene, 2, "PowerIn"));
        if (anotherClicked) Press(scene, SocketAt(scene, 3, "Supply"));
        client.Complete();
        Frame(scene);
        Assert.Empty(scene.World.Construction.Connections);
        Assert.StartsWith(Refused, Status(scene), StringComparison.Ordinal);
        client.Answer = PlacementAnswer.Applied;
        Press(scene, SocketAt(scene, 2, "PowerIn"));
        Assert.Equal(1ul, Assert.Single(scene.World.Construction.Connections).Source.Value);
    }));

    /// <summary>A connection that is refused in its turn stops what was asked for behind it, and the page says both. failure: Undo behind it
    /// takes back an older change, or is given up without a word.</summary>
    [Fact]
    public void WhatWaitsBehindARefusedConnectionIsNotDoneAndSaysSo() => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        PlaceAt(scene, new("battery"), new(-2, 3, 0));
        PlaceAt(scene, new("motor"), new(2, 3, 0));
        Frame(scene);
        TakeTool(scene, "Power");
        Press(scene, SocketAt(scene, 1, "Supply"));
        client.Answer = PlacementAnswer.Rejected;
        client.HoldNextCompletion = true;
        Press(scene, SocketAt(scene, 2, "PowerIn"));
        Strike(scene, Key.Z, Key.Z, control: true);
        client.Answer = PlacementAnswer.Applied;
        client.Complete();
        Frame(scene);
        Assert.Equal(2, scene.World.Construction.Instances.Count);
        Assert.Equal(Refused + " What was still waiting is not done.", Status(scene));
    }));

    /// <summary>The keys of the tools and of the view belong to a number field until Escape leaves it, also after Enter. failure: a digit
    /// that is being typed takes a tool or a letter moves the view, or after Escape they do nothing until the player presses somewhere
    /// else.</summary>
    [Fact]
    public void TheKeysWorkAgainAfterANumberIsLeft() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", -2, 3), ("motor", 2, 3));
        Press(scene, BodyAt(scene, 1));
        OpenSettings(scene);
        Frame(scene);
        var field = Descendants<LineEdit>(Choices(scene)).First(field => field.IsVisibleInTree());
        Press(scene, Middle(field));
        Strike(scene, Key.Key2, Key.Key2);
        Assert.Null(ToolTaken(scene));
        Strike(scene, Key.Enter, Key.Enter);
        Frame(scene);
        var camera = Assert.Single(Descendants<Camera3D>(scene));
        var stood = camera.Position;
        HoldD();
        Assert.Equal(stood, camera.Position);
        Strike(scene, Key.Escape, Key.Escape);
        HoldD();
        Assert.NotEqual(stood, camera.Position);
        Strike(scene, Key.Key2, Key.Key2);
        Assert.Equal("Power", ToolTaken(scene));

        void HoldD()
        {
            using (var hold = new InputEventKey { Keycode = Key.D, PhysicalKeycode = Key.D, Pressed = true }) Send(hold);
            scene._Process(.1);
            using var free = new InputEventKey { Keycode = Key.D, PhysicalKeycode = Key.D, Pressed = false };
            Send(free);
        }
    });

    /// <summary>A strand that is let go over a panel stays in hand and connects nothing. failure: it is connected to a part under the panel
    /// that the player cannot see.</summary>
    [Fact]
    public void AStrandLetGoOverAPanelConnectsNothing() => OnPage(1366, 650, 1, (scene, _) =>
    {
        var panel = On(Named(scene, "PartsPanel"));
        var camera = Assert.Single(Descendants<Camera3D>(scene));
        for (var turn = 0; turn < 12; turn++) Wheel(scene, EmptyBench(scene), MouseButton.WheelUp);
        Vector3 PlaceAtPage(Vector2 at) => Assert.NotNull(new Plane(Vector3.Back, 0).IntersectsRay(camera.ProjectRayOrigin(at), camera.ProjectRayNormal(at)));
        var (shown, under) = (PlaceAtPage(new(panel.End.X + 300, panel.GetCenter().Y)), PlaceAtPage(panel.GetCenter()));
        Lay(scene, ("battery", shown.X, shown.Y), ("motor", under.X, under.Y));
        var hidden = BodyAt(scene, 2);
        Assert.True(panel.HasPoint(hidden), $"precondition: the part at {hidden} lies under the panel at {panel}");
        TakeTool(scene, "Power");
        var start = MarkAt(scene, "Power", SocketAt(scene, 1, "Supply")).At;
        Press(scene, start);
        Assert.NotNull(StrandEnd(scene, "Power"));
        Strike(scene, Key.Escape, Key.Escape);
        Drag(scene, start, hidden);
        Assert.Empty(scene.World.Construction.Connections);
        Assert.NotNull(StrandEnd(scene, "Power"));
    });

    /// <summary>A press on the part where the strand began says what to do, and so does one on its point. failure: nothing happens, and an
    /// older refusal still stands there.</summary>
    [Fact]
    public void APressWhereTheStrandBeganSaysWhatToDo() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", -3, 3), ("ball", 1, 3), ("motor", 4, 5));
        TakeTool(scene, "Power");
        var start = MarkAt(scene, "Power", SocketAt(scene, 1, "Supply")).At;
        foreach (var where in new[] { BetweenMarks(scene, "Power", 1), start })
        {
            Press(scene, start);
            Press(scene, BodyAt(scene, 2));
            Assert.Equal("This part has nothing to connect.", Status(scene));
            Press(scene, where);
            Assert.Equal("This is where it begins. Choose where it ends. Escape puts it away.", Status(scene));
            Assert.DoesNotContain("This part has nothing to connect.", Names(scene));
            Assert.NotNull(StrandEnd(scene, "Power"));
            Strike(scene, Key.Escape, Key.Escape);
        }
    });

    /// <summary>What uses the machine while a change is on its way puts away a strand without a second point, and is done after the change.
    /// failure: the strand stays in hand and is connected in another machine.</summary>
    [Theory]
    [InlineData(Interruption.Undo), InlineData(Interruption.Run), InlineData(Interruption.Remove), InlineData(Interruption.Save)]
    public void AStrandInHandGivesWayBehindAChange(Interruption interruption) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        scene.SaveStore = new MemoryStore();
        // Only parts that were put down can be saved.
        PlaceAt(scene, new("battery"), new(-2, 3, 0));
        PlaceAt(scene, new("motor"), new(2, 3, 0));
        var before = CapacityOf(scene);
        TakeTool(scene, "Power");
        Press(scene, SocketAt(scene, 1, "Supply"));
        var edit = AskForCapacity(scene, client);
        switch (interruption)
        {
            case Interruption.Undo: Strike(scene, Key.Z, Key.Z, control: true); break;
            case Interruption.Run: Press(scene, Middle(RunButton(scene))); break;
            case Interruption.Remove: Strike(scene, Key.Delete, Key.Delete); break;
            case Interruption.Save: Action(scene, "Save"); break;
        }
        client.Complete();
        Ended(edit);
        Frame(scene);
        Assert.Null(StrandEnd(scene, "Power"));
        Assert.Empty(scene.World.Construction.Connections);
        Assert.Equal(interruption == Interruption.Undo ? before : 900f, CapacityOf(scene));
        Assert.Equal(interruption == Interruption.Run ? WorkshopSimulationPhase.Running : WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
    }));
}
