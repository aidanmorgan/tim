using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What is asked for while building and what is asked of a running machine keep one order, and the player reads the answer where he
/// looks (player-experience.md, rules 1, 2 and 6).</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>Run and Pause, pressed while a change is still being checked, wait for it. "Back to building" takes both away again. failure:
    /// Pause reaches the machine before the Run, a refused change starts the machine, or the machine starts after the way back.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void RunAndPauseWaitForTheChangeBeforeThem(bool refused, bool back) => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("wall"), refused ? PlacementAnswer.Rejected : PlacementAnswer.Applied);
        try
        {
            client.HoldNextCompletion = true;
            Assert.Empty(ClickBench(scene));
            client.Answer = PlacementAnswer.Applied;
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Assert.False(ActionButton(scene, "Pause").Disabled);
            Action(scene, "Pause");
            if (back) RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Assert.Equal([WorkshopCommandKind.Construct], client.Commands.Select(command => command.Kind));

            client.Complete();
            Frame(scene);
            var runs = !refused && !back;
            Assert.Equal(runs ? WorkshopSimulationPhase.Paused : WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.Equal(runs ? [WorkshopCommandKind.Construct, WorkshopCommandKind.Run, WorkshopCommandKind.Pause] : new[] { WorkshopCommandKind.Construct },
                client.Commands.Select(command => command.Kind));
            Assert.Equal(refused ? 0 : 1, scene.World.Parts.Count);
            if (runs) return;
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    });

    /// <summary>A speed that is still being typed counts before the Pause that ends it. failure: the machine pauses with the old speed, and the
    /// number is lost.</summary>
    [Fact]
    public void ATypedSpeedGoesBeforeThePauseThatEndsIt() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("motor"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Refresh(scene);
            var asked = client.Commands.Count;
            RowOf(scene, "speed").Typed = "9";
            Action(scene, "Pause");
            Assert.Equal([WorkshopCommandKind.ConfigureRunControl, WorkshopCommandKind.Pause], client.Commands.Skip(asked).Select(command => command.Kind));
            Assert.Equal(9f, Assert.Single(client.Controls).Value.Scalar);
            Assert.Equal(WorkshopSimulationPhase.Paused, scene.World.WorkshopPhase);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    });

    /// <summary>A refused Pause says why until the player goes back to building. failure: the old refusal stands over the words of building
    /// for good.</summary>
    [Fact]
    public void ARefusalOfTheRunEndsWithTheRun()
    {
        var (scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied);
        try
        {
            scene.CancelTool();
            Frame(scene);
            var resting = Status(scene);
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            client.Answer = PlacementAnswer.Rejected;
            Action(scene, "Pause");
            Assert.Equal(Refused, Status(scene));
            client.Answer = PlacementAnswer.Applied;
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            Frame(scene);
            Assert.Equal((WorkshopSimulationPhase.Building, resting), (scene.World.WorkshopPhase, Status(scene)));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A second press on the way back, while the first has long had no answer, cancels nothing. failure: the page asks the machine to
    /// give up the very way back, and the player reads a refusal.</summary>
    [Fact]
    public void ASecondPressOnAnOverdueWayBackDoesNotCancelIt()
    {
        var (scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied);
        try
        {
            scene.CancelTool();
            Frame(scene);
            var resting = Status(scene);
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            client.HoldNextCompletion = client.HoldNextCancel = true;
            Action(scene, "↶ Reset");
            client.TransportState = WorkshopTransportState.TimedOut;
            Frame(scene);
            Action(scene, "↶ Reset");
            Assert.False(client.HasHeldCancel, "the way back is cancelled");
            client.TransportState = WorkshopTransportState.Ready;
            client.Complete();
            Frame(scene);
            Assert.Equal((WorkshopSimulationPhase.Building, resting), (scene.World.WorkshopPhase, Status(scene)));
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>After a key the reason stands beside the selected part and not at the pointer, which lies elsewhere; after a button of a panel it
    /// stands on the status line alone. The next press puts it away. failure: the player looks at the part and reads nothing, or words lie
    /// over the bench where he did not ask.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARefusalStandsWhereThePlayerAsked(bool byKey) => OnPage(1366, 650, 1, (scene, client) =>
    {
        Choose(scene, new("ball"));
        Press(scene, BenchPlace(scene));
        var ball = Assert.Single(scene.World.Parts);
        client.Answer = PlacementAnswer.Rejected;
        if (byKey)
        {
            MoveTo(scene, EmptyBench(scene));
            Strike(scene, Key.Pageup, Key.Pageup);
        }
        else Press(scene, Middle(ActionButton(scene, "Remove")));
        Assert.Equal(Refused, Status(scene));
        var shown = Drawing(scene).Paints.OfType<BenchWords>().Where(words => words.Words == Refused).Select(words => words.Place.GetCenter()).ToArray();
        if (!byKey) { Assert.Empty(shown); return; }
        var (words, part) = (Assert.Single(shown), BodyAt(scene, ball.AuthoredId.Value));
        Assert.True(words.DistanceTo(part) < words.DistanceTo(EmptyBench(scene)), $"{words} is not beside the ball at {part}");
        Press(scene, EmptyBench(scene));
        Assert.DoesNotContain(Refused, Names(scene));
    });

    /// <summary>A part at another depth that is also of no use to the tool in hand is as pale as the stronger reason makes it, and each reason
    /// ends by itself. failure: the tool makes a far part look nearer, or leaving it makes the part solid.</summary>
    [Fact]
    public void APartThatIsPaleForTwoReasonsKeepsBoth() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", -2, 0), ("ramp", 2, 0));
        float Shown() { Frame(scene); return Opacity(PartOf(scene, 2)); }
        Action(scene, "Front view");
        Assert.Equal(1f, Shown());
        TypeDepth(scene, "2");
        var far = Shown();
        TakeTool(scene, "Power");
        var both = Shown();
        TypeDepth(scene, "0");
        var unused = Shown();
        Assert.True(far < 1f && unused < 1f, $"{far} {unused}");
        Assert.True(both <= far && both <= unused, $"{both} beside {far} and {unused}");
        TypeDepth(scene, "2");
        ActionButton(scene, "Power").EmitSignal(Button.SignalName.Pressed);
        Frame(scene);
        Assert.Null(ToolTaken(scene));
        Assert.Equal(far, Shown());
    });

    /// <summary>The caret of a number is at least one pixel wide in every window. failure: the player types and does not see where.</summary>
    [Theory]
    [InlineData(1093, 520)]
    [InlineData(1280, 720)]
    [InlineData(1366, 650)]
    [InlineData(1440, 900)]
    [InlineData(1920, 1080)]
    public void TheCaretOfANumberCanBeSeen(int width, int height) => OnPage(width, height, 1, (scene, _) =>
    {
        Action(scene, "Menu");
        Frame(scene);
        var field = Assert.Single(Descendants<LineEdit>(scene), field => field.Name == "LayerDepth");
        var pixels = field.GetThemeConstant("caret_width") * field.GetGlobalTransformWithCanvas().Scale.X * godot.Tree.Root.GetFinalTransform().Scale.X;
        Assert.True(pixels >= 1f, $"the caret is {pixels} pixels wide");
    });
}
