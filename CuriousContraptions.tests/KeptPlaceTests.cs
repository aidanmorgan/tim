using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>A press on the bench that waits its turn means what lay under the pointer when it was made (visual-and-ux-design.md, "The wait for
/// a place").</summary>
public sealed partial class PalettePlacementTests
{
    public enum MeanwhileOnThePage { Nothing, TurnedByAButton, TurnedByTheMouse, Zoomed, Moved, FrontView, AnotherDepth, MenuOpened }

    /// <summary>A new part lands where the player clicked, whatever he does with the view while the last change is checked. failure: he turns
    /// the view, and the part lands metres away.</summary>
    [Theory]
    [InlineData(MeanwhileOnThePage.Nothing, false)]
    [InlineData(MeanwhileOnThePage.TurnedByAButton, false)]
    [InlineData(MeanwhileOnThePage.TurnedByTheMouse, false)]
    [InlineData(MeanwhileOnThePage.Zoomed, false)]
    [InlineData(MeanwhileOnThePage.Moved, false)]
    [InlineData(MeanwhileOnThePage.FrontView, false)]
    [InlineData(MeanwhileOnThePage.Zoomed, true)]
    [InlineData(MeanwhileOnThePage.AnotherDepth, true)]
    public void APartLandsWhereTheWaitingClickWas(MeanwhileOnThePage meanwhile, bool front) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        if (front) Action(scene, "Front view");
        var edit = SlowChange(scene, client);
        Choose(scene, new("ball"));
        var clicked = front ? new Vector3(3, 3, 0) : new Vector3(3, BenchMiddle.Y, 2);
        Press(scene, OnBench(scene, clicked));
        Do(scene, meanwhile);
        client.Complete();
        Ended(edit);
        Frame(scene);
        var landed = Assert.Single(scene.World.Parts, part => part.PartId == new PartId("ball")).Position;
        var off = front ? landed - clicked : landed with { Y = clicked.Y } - clicked;
        Assert.True(off.Length() < .3f, $"clicked {clicked}, landed {landed}: {Status(scene)}");
    }));

    /// <summary>The part under a waiting click is the one that is chosen. failure: another part is chosen, or none, because the view was turned
    /// or a panel now lies there.</summary>
    [Theory]
    [InlineData(MeanwhileOnThePage.Nothing)]
    [InlineData(MeanwhileOnThePage.TurnedByAButton)]
    [InlineData(MeanwhileOnThePage.Zoomed)]
    [InlineData(MeanwhileOnThePage.Moved)]
    [InlineData(MeanwhileOnThePage.FrontView)]
    [InlineData(MeanwhileOnThePage.MenuOpened)]
    public void AWaitingClickChoosesThePartThatWasUnderIt(MeanwhileOnThePage meanwhile) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        PlaceAt(scene, new("battery"), new(5, 3, 2));
        Assert.Empty(Cancel(scene));
        Frame(scene);
        var battery = Assert.Single(scene.World.Parts);
        var edit = SlowChange(scene, client);
        Press(scene, OnBench(scene, battery.Position));
        Do(scene, meanwhile);
        client.Complete();
        Ended(edit);
        if (meanwhile == MeanwhileOnThePage.MenuOpened) Action(scene, "Menu");
        Frame(scene);
        Assert.True(HasSelected(scene), "nothing is chosen");
        Action(scene, "Remove");
        Assert.DoesNotContain(scene.World.Parts, part => part.PartId == battery.PartId);
    }));

    /// <summary>The reason why a waiting click was refused stands beside that click, also when the player has pressed a key since. failure: the
    /// player looks at the bench, and only the line at the lower edge says why no part came.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARefusedWaitingClickSaysWhyWhereItWas(bool keySince) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        var edit = SlowChange(scene, client);
        Choose(scene, new("ball"));
        var off = OnBench(scene, BenchMiddle with { X = 9.5f });
        Press(scene, off);
        if (keySince) Strike(scene, Key.Shift, Key.Shift);
        client.Complete();
        Ended(edit);
        Frame(scene);
        var words = Assert.Single(Drawing(scene).Paints.OfType<BenchWords>());
        Assert.Equal(Status(scene), words.Words);
        Assert.True(words.Place.Grow(60).HasPoint(off), $"the reason stands at {words.Place}, the click was at {off}");
    }));

    /// <summary>A change that has no answer yet.</summary>
    private static Task<bool> SlowChange(Workshop scene, PlacementClient client)
    {
        client.HoldNextCompletion = true;
        var edit = scene.Ask(_ => scene.PlaceAsync(new("domino"), new(new(-5, 6, 0), Quaternion.Identity, null, PlacementRefusal.None)));
        Assert.True(client.HasHeldCompletion);
        return edit;
    }

    private static Vector2 OnBench(Workshop scene, Vector3 place) => Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(place);

    private void Do(Workshop scene, MeanwhileOnThePage meanwhile)
    {
        var before = Camera(scene);
        switch (meanwhile)
        {
            case MeanwhileOnThePage.Nothing: return;
            case MeanwhileOnThePage.TurnedByAButton: Action(scene, "View ↷"); break;
            case MeanwhileOnThePage.TurnedByTheMouse:
                Mouse(EmptyBench(scene), MouseButton.Right, true);
                using (var turn = new InputEventMouseMotion { Position = EmptyBench(scene), Relative = new(200, 40), ButtonMask = MouseButtonMask.Right }) Send(turn);
                Mouse(EmptyBench(scene), MouseButton.Right, false);
                break;
            case MeanwhileOnThePage.Zoomed: for (var turns = 0; turns < 4; turns++) Wheel(scene, EmptyBench(scene), MouseButton.WheelUp); break;
            case MeanwhileOnThePage.Moved:
                HoldOrLift(true);
                for (var picture = 0; picture < 5; picture++) scene._Process(.1);
                HoldOrLift(false);
                break;
            case MeanwhileOnThePage.FrontView: Action(scene, "Front view"); break;
            case MeanwhileOnThePage.AnotherDepth:
                var depth = Assert.Single(Descendants<LineEdit>(scene), field => field.Name == "LayerDepth");
                depth.Text = "2";
                depth.EmitSignal(LineEdit.SignalName.TextSubmitted, "2");
                Assert.Equal("2", depth.Text);
                break;
            case MeanwhileOnThePage.MenuOpened: Action(scene, "Menu"); break;
            default: throw new ArgumentOutOfRangeException(nameof(meanwhile));
        }
        Frame(scene);
        Assert.Equal(meanwhile is MeanwhileOnThePage.AnotherDepth or MeanwhileOnThePage.MenuOpened, Camera(scene) == before);

        static void HoldOrLift(bool held)
        {
            using var key = new InputEventKey { PhysicalKeycode = Key.D, Keycode = Key.D, Pressed = held };
            Send(key);
        }
    }
}
