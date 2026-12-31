using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>Which socket a strand takes or has taken (player-experience.md, rules 1.5, 1.6 and 2.7; PLAY-PARTS: P4 to P6).</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>P4. The page names the socket at each end whose part has others like it, and only there: when it is connected, in the rows of both
    /// panels, when it is taken off and when that is undone. failure: a wire at Strike reads like one at Power in, and the player takes the
    /// wrong one off.</summary>
    [Theory]
    [InlineData("battery", "Supply", "flipper", "StrikeIn", "Battery to Flipper, Strike", "Battery from Flipper, Strike",
        "Remove power to Flipper, Strike", "Remove power from Battery (Strike)")]
    [InlineData("battery", "Supply", "flipper", "PowerIn", "Battery to Flipper, Power in", "Battery from Flipper, Power in",
        "Remove power to Flipper, Power in", "Remove power from Battery (Power in)")]
    [InlineData("linear_pusher", "ExtendedOut", "flipper", "StrikeIn", "Linear pusher, Power when out, to Flipper, Strike",
        "Linear pusher, Power when out, from Flipper, Strike", "Remove power to Flipper, Strike (Power when out)",
        "Remove power from Linear pusher, Power when out (Strike)")]
    [InlineData("battery", "Supply", "motor", "PowerIn", "Battery to Electric motor", "Battery from Electric motor",
        "Remove power to Electric motor", "Remove power from Battery")] // Control: one socket of the kind on each side.
    public async Task TheWordsNameTheSocket(string giver, string output, string taker, string input, string joined, string parted, string giverRow, string takerRow)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        OnPageOf(() => BenchSceneWithClient(new("ball"), () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness))), 1366, 650, 1, scene =>
        {
            Lay(scene, (giver, -3, 3), (taker, 3, 2.5f));
            TakeTool(scene, "Power");
            Press(scene, StandsAt(scene, SocketAt(scene, 1, output)));
            Press(scene, StandsAt(scene, SocketAt(scene, 2, input)));
            Assert.Equal($"Connected: {joined}.", Status(scene));
            for (var step = 0; step < 2; step++) Strike(scene, Key.Escape, Key.Escape);

            Assert.Equal(giverRow, RemoveRow(scene, 1).Text);
            var row = RemoveRow(scene, 2);
            Assert.Equal(takerRow, row.Text);
            Assert.True(On(Named(scene, "PartSettings")).Grow(1).Encloses(On(row) with { Size = new(On(row).Size.X, 1) }), $"the row is wider than its panel: {On(row)}");
            row.EmitSignal(Button.SignalName.Pressed);
            Frame(scene);
            Assert.Equal($"Disconnected: {parted}.", Status(scene));
            Assert.Empty(Undo(scene));
            Frame(scene);
            Assert.Equal($"Undone: {parted.Replace(" from ", " disconnected from ", StringComparison.Ordinal)}.", Status(scene));
        });
    }

    /// <summary>P5. Between the two sockets of a Flipper the one that a click takes stands out from the other free one, and the click takes it.
    /// failure: both look the same under the pointer, and the player learns only afterwards which one has the wire.</summary>
    [Theory]
    [InlineData("PowerIn", "StrikeIn", "Power in")]
    [InlineData("StrikeIn", "PowerIn", "Strike")]
    public async Task TheSocketThatAClickTakesStandsOut(string aimed, string other, string name)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        OnPageOf(() => BenchSceneWithClient(new("ball"), () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness))), 1366, 650, 1, scene =>
        {
            Lay(scene, ("battery", -3, 3), ("flipper", 3, 2.5f));
            TakeTool(scene, "Power");
            Press(scene, StandsAt(scene, SocketAt(scene, 1, "Supply")));
            var (one, two) = (StandsAt(scene, SocketAt(scene, 2, aimed)), StandsAt(scene, SocketAt(scene, 2, other)));
            // Nearer to the one than to the other, and within reach of both.
            var between = one.Lerp(two, .4f);
            MoveTo(scene, between);
            Assert.True(RingAt(scene, one) > RingAt(scene, two) + 2, $"rings of {RingAt(scene, one)} and {RingAt(scene, two)}");
            Assert.Contains($"Flipper: {name}", Names(scene));
            Press(scene, between);
            Assert.Equal(new(aimed), Assert.Single(scene.World.Construction.Connections).Input);
        });
    }

    /// <summary>P5. On the body of a part, away from every mark, a click takes the one socket that fits, and that one stands out before it. Where
    /// several fit, the click takes none and none stands out. failure: the player clicks on the Flipper and a socket he was not shown has the wire.</summary>
    [Fact]
    public async Task ThePointThatAClickOnTheBodyTakesStandsOut()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        OnPageOf(() => BenchSceneWithClient(new("ball"), () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness))), 1366, 650, 1, scene =>
        {
            scene.JudgingTime = TimeSpan.FromMinutes(1);
            Lay(scene, ("battery", -4, 3), ("reload_shuttle", 1, 3));
            TakeTool(scene, "Power");
            var battery = BetweenMarks(scene, "Power", 1);
            MoveTo(scene, battery);
            AssertAimed(1, "Supply");
            Assert.Contains("Battery", Names(scene));
            Press(scene, battery); // It takes that socket: the strand is in hand.
            Assert.StartsWith("Power: choose where it ends.", Status(scene));

            MoveTo(scene, battery); // Where the strand begins, a click on the body takes nothing.
            Assert.Empty(AimedMarks(scene));
            var body = BetweenMarks(scene, "Power", 2);
            MoveTo(scene, body); // Three sockets fit.
            Assert.Empty(AimedMarks(scene));
            ConnectTo("PowerIn");
            ConnectTo("AdvanceIn");
            MoveTo(scene, body);
            AssertAimed(2, "ReturnedIn");
            Assert.Contains("Reload shuttle: Launcher back", Names(scene));
            Press(scene, body);
            Assert.Equal(["PowerIn", "AdvanceIn", "ReturnedIn"], scene.World.Construction.Connections.Select(link => link.Input.Value));

            void AssertAimed(ulong part, string socket) =>
                Assert.True(Assert.Single(AimedMarks(scene)).DistanceTo(StandsAt(scene, SocketAt(scene, part, socket))) < 1, $"the mark of {socket} stands out");

            // The strand in hand goes to this socket, and the next one begins at the Battery again.
            void ConnectTo(string socket)
            {
                Press(scene, StandsAt(scene, SocketAt(scene, 2, socket)));
                Press(scene, StandsAt(scene, SocketAt(scene, 1, "Supply")));
            }
        });
    }

    /// <summary>P5. With the names of a part shown, the name of the point under the pointer stands out too. failure: the player reads five names and
    /// does not see which belongs to the mark that he is about to press.</summary>
    [Fact]
    public void TheNameOfTheAimedPointStandsOut() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", -4, 3), ("reload_shuttle", 1, 3));
        TakeTool(scene, "Power");
        Press(scene, StandsAt(scene, SocketAt(scene, 1, "Supply")));
        Press(scene, BetweenMarks(scene, "Power", 2));
        MoveTo(scene, EmptyBench(scene));
        Assert.Empty(LitNames());
        MoveTo(scene, StandsAt(scene, SocketAt(scene, 2, "AdvanceIn")));
        Assert.Equal(["Reload shuttle: Send"], LitNames());

        string[] LitNames()
        {
            var paints = Drawing(scene).Paints;
            return [.. paints.OfType<BenchWords>().Where(words => paints.OfType<BenchFill>().Any(fill => fill.Colour == new Color("#efffbd") &&
                fill.Outline.Min(at => at.X) >= words.Place.Position.X - 1 && fill.Outline.Max(at => at.X) <= words.Place.End.X + 1 &&
                fill.Outline.Any(at => MathF.Abs(at.Y - words.Place.Position.Y) < 1))).Select(words => words.Words)];
        }
    });

    /// <summary>Where the mark of the socket at this place stands: on it, or at the end of the line from it.</summary>
    private static Vector2 StandsAt(Workshop scene, Vector2 socket) => Drawing(scene).Paints.OfType<BenchLine>()
        .Where(line => line.Colour == new Color("#293954") && line.Line.Length == 2 && line.Line[0].DistanceTo(socket) < 1).Select(line => line.Line[1])
        .DefaultIfEmpty(socket).Single();

    /// <summary>How far the bright ring of the mark here reaches, or nothing without a ring.</summary>
    private static float RingAt(Workshop scene, Vector2 mark) => Drawing(scene).Paints.OfType<BenchFill>()
        .Where(fill => fill.Colour == new Color("#efffbd") && (fill.Outline.Aggregate((a, b) => a + b) / fill.Outline.Length).DistanceTo(mark) < 1)
        .Select(fill => fill.Outline.Max(at => at.X) - mark.X).DefaultIfEmpty(0).Max();

    /// <summary>The places of the marks whose ring is wider than that of a mark which only fits.</summary>
    private static Vector2[] AimedMarks(Workshop scene) => [.. Marks(scene, "Power").Select(mark => mark.At).Where(mark => RingAt(scene, mark) > BenchPoints.MarkReach)];

    private Button RemoveRow(Workshop scene, ulong part)
    {
        Assert.Empty(Select(scene, PartOf(scene, part)));
        for (var frame = 0; frame < 2; frame++) Frame(scene);
        return Assert.Single(Descendants<Button>(Choices(scene)), button => button.Text.StartsWith("Remove ", StringComparison.Ordinal));
    }
}
