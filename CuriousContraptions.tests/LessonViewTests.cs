using System.Text.Json.Nodes;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>A lesson may name the angle from which it opens, where the usual one hides something (visual-and-ux-design.md, "Camera and
/// light").</summary>
public sealed class LessonViewTests
{
    [Fact]
    public void ALessonOpensFromItsOwnAngle()
    {
        var view = Read(new() { ["azimuth"] = -.9, ["elevation"] = .8 }).View;
        Assert.Equal((-.9f, .8f), (view.Azimuth, view.Elevation));
    }

    /// <summary>failure: a lesson opens flat, upside down or from an angle that the player cannot turn back to.</summary>
    [Theory]
    [InlineData(0, .5)]
    [InlineData(4, .5)]
    [InlineData(.6, 0)]
    [InlineData(.6, 1.5)]
    [InlineData(.6, -.5)]
    public void AnAngleThatIsNotOverTheBenchFromTheSideIsRefused(double azimuth, double elevation) =>
        Assert.Contains("view", Assert.Throws<InvalidDataException>(() => Read(new() { ["azimuth"] = azimuth, ["elevation"] = elevation })).Message,
            StringComparison.Ordinal);

    [Fact]
    public void AnAngleWithHalfOfItsNumbersIsRefused() =>
        Assert.Contains("presentation.view", Assert.Throws<InvalidDataException>(() => Read(new() { ["azimuth"] = .6 })).Message, StringComparison.Ordinal);

    private static PuzzlePresentation Read(JsonObject view)
    {
        var content = JsonNode.Parse(File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json")))!.AsArray();
        var lesson = content.Single(item => item!["id"]!.GetValue<string>() == "first_principles")!.DeepClone();
        lesson["presentation"]!["view"] = view;
        return Assert.Single(PuzzleCatalogue.ReadDefinitions(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new JsonArray(lesson).ToJsonString()))
            .Value.Presentation;
    }
}
