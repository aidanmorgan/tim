using Godot;

namespace CuriousContraptions.Tests;

/// <summary>Which drawn strands lie at a place of the page, and which of them the next click there takes (player-experience.md, rules 2 to 5;
/// PLAY-STRANDS R1, R6 and R7). Everything here is worked out from places on the page alone.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class StrandPickingTests
{
    private static StrandPiece[] Line(int strand, params Vector2[] corners) =>
        [.. corners.Skip(1).Select((to, i) => new StrandPiece(strand, corners[i], to))];

    private static int[] StrandsAt(StrandPiece[] pieces, Vector2 at, float reach) => [.. StrandPicking.Near(pieces, at, reach).Select(row => row.Strand)];

    /// <summary>A strand is found at its middle, at its end and where it sags, and only as far away as the reach. failure: a thin wire or the
    /// belly of a slack rope cannot be hit, or a press on the empty bench takes the strand that is nearest on the whole page.</summary>
    [Theory]
    [InlineData(200, 120, true)] // 20 under the level piece.
    [InlineData(200, 140, false)]
    [InlineData(85, 100, true)] // 15 beyond the end.
    [InlineData(60, 100, false)] // 40 beyond the end, on the same line.
    [InlineData(400, 190, true)] // 10 over the lowest place of the sag.
    [InlineData(400, 100, false)] // On the straight way between the two ends, 100 over the sag.
    public void AStrandIsFoundWithinTheReachOfItsDrawnLine(float x, float y, bool found) =>
        Assert.Equal(found ? [7] : [], StrandsAt(Line(7, new(100, 100), new(300, 100), new(400, 200), new(500, 100)), new(x, y), 22));

    /// <summary>Of the strands at one place the nearest comes first, each comes once, and the place on it is told. failure: a click takes a
    /// strand further from the pointer, or the next click takes the same strand again because it has several pieces there.</summary>
    [Fact]
    public void TheNearestStrandComesFirstAndEachOnce()
    {
        StrandPiece[] pieces = [.. Line(0, new(0, 110), new(100, 110), new(200, 110)), .. Line(1, new(0, 104), new(200, 104)), .. Line(2, new(0, 300), new(200, 300))];

        var there = StrandPicking.Near(pieces, new(100, 100), 22);

        Assert.Equal([1, 0], there.Select(row => row.Strand));
        Assert.Equal((2, .5f, 4f), (there[0].Piece, there[0].Along, there[0].Distance));
    }

    /// <summary>Clicks on one place go through all that lies there and begin again. failure: of two crossing strands one can never be chosen,
    /// or a part under a strand is out of reach.</summary>
    [Fact]
    public void FurtherClicksGoThroughAllThatLiesThere()
    {
        string[] there = ["near", "far", "part"];

        Assert.Equal("near", StrandPicking.Next(there, null));
        Assert.Equal("far", StrandPicking.Next(there, "near"));
        Assert.Equal("part", StrandPicking.Next(there, "far"));
        Assert.Equal("near", StrandPicking.Next(there, "part"));
        Assert.Equal("near", StrandPicking.Next(there, "elsewhere"));
        Assert.Null(StrandPicking.Next<string>([], "near"));
    }
}
