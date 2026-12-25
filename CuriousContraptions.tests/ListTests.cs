using Godot;

namespace CuriousContraptions.Tests;

/// <summary>Every list of choices has one light look, and what can be used differs from what is switched off (visual-and-ux-design.md,
/// "Lists").</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>The words of every list on the page can be read, closed, under the pointer and opened. failure: a dark block with pale
    /// words among light panels, or a list that somebody adds without the look.</summary>
    [Fact]
    public void EveryListCanBeReadClosedAndOpened() => OnPage(1366, 650, 1, (scene, _) => Lists(scene, lists =>
    {
        var page = PageColour(scene);
        Assert.All(lists, list =>
        {
            var under = GroundUnder(list, page);
            foreach (var (box, words) in new[] { ("normal", "font_color"), ("hover", "font_hover_color"), ("pressed", "font_pressed_color"), ("hover_pressed", "font_hover_pressed_color") })
                Readable($"{list.Name} {box}", under.Blend(Fill(list.GetThemeStylebox(box))), list.GetThemeColor(words));
            var choices = list.GetPopup();
            var sheet = page.Blend(Fill(choices.GetThemeStylebox("panel")));
            Readable($"{list.Name} opened", sheet, choices.GetThemeColor("font_color"));
            var marked = sheet.Blend(Fill(choices.GetThemeStylebox("hover")));
            Readable($"{list.Name} marked", marked, choices.GetThemeColor("font_hover_color"));
            Assert.True(Contrast(marked, sheet) >= 1.5f, $"{list.Name}: the row under the pointer, {marked}, does not stand out from {sheet}");
        });
    }));

    /// <summary>A list that can be used has an edge that is seen (3 to 1 with what lies behind it) and one that is switched off has not half
    /// of it. failure: the player takes a usable list for a switched-off one, as the dark Atmosphere list was.</summary>
    [Fact]
    public void AUsableListDiffersFromASwitchedOffOne() => OnPage(1366, 650, 1, (scene, _) => Lists(scene, lists =>
    {
        var page = PageColour(scene);
        Assert.All(lists.Where(list => list.Name != "LevelPicker"), list =>
        {
            var under = GroundUnder(list, page);
            var (on, off) = (Assert.IsType<StyleBoxFlat>(list.GetThemeStylebox("normal")), Assert.IsType<StyleBoxFlat>(list.GetThemeStylebox("disabled")));
            var (seen, faint) = (Contrast(on.BorderColor, under), Contrast(off.BorderColor, under));
            Assert.True(seen >= 3 && seen >= 2 * faint, $"{list.Name}: edge {seen} when it can be used, {faint} when it is switched off");
            Assert.NotEqual(on.BgColor, off.BgColor);
            Assert.NotEqual(list.GetThemeColor("font_color"), list.GetThemeColor("font_disabled_color"));
        });
    }));

    /// <summary>No word of the help in the Menu stands alone on a line. failure: the last word hangs under the sentence.</summary>
    [Theory]
    [InlineData(1280, 720), InlineData(1366, 650), InlineData(1920, 1080)]
    public void NoWordOfTheHelpStandsAlone(int width, int height) => OnPage(width, height, 1, (scene, _) =>
    {
        Action(scene, "Menu");
        Frame(scene);
        NoWordAlone("WASD");
        Action(scene, "Front view");
        Frame(scene);
        NoWordAlone("Front view");
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        Frame(scene);
        NoWordAlone("Watch");

        void NoWordAlone(string part)
        {
            var help = Assert.Single(Descendants<Label>(scene), label => label.IsVisibleInTree() && label.Text.Contains(part, StringComparison.Ordinal));
            var lines = Enumerable.Range(0, help.Text.Length).GroupBy(at => help.GetCharacterBounds(at).Position.Y, at => help.Text[at])
                .Select(line => string.Concat(line).Trim()).Where(line => line.Length > 0).ToArray();
            Assert.Equal(help.GetLineCount(), lines.Length);
            Assert.All(lines, line => Assert.Contains(' ', line));
        }
    });

    /// <summary>All lists of the page, with the Menu open and the settings of a part that has a choice.</summary>
    private void Lists(Workshop scene, Action<OptionButton[]> judge)
    {
        PlaceAt(scene, new("fan"), new(0, 3, 0));
        Frame(scene);
        Press(scene, BodyAt(scene, 1));
        OpenSettings(scene);
        Action(scene, "Menu");
        Action(scene, "Fine rotate");
        Frame(scene);
        var lists = Descendants<OptionButton>(scene).ToArray();
        Assert.Superset(new HashSet<string> { "LevelPicker", "Atmosphere", "LayerPicker" }, lists.Select(list => list.Name.ToString()).ToHashSet());
        Assert.NotEmpty(Descendants<OptionButton>(Choices(scene)));
        judge(lists);
    }

    private static Color PageColour(Workshop scene) => Assert.Single(Descendants<WorldEnvironment>(scene)).Environment.BackgroundColor;
    private static Color Fill(StyleBox box) => Assert.IsType<StyleBoxFlat>(box).BgColor;

    private static void Readable(string what, Color ground, Color words)
    {
        var ink = ground.Blend(words);
        Assert.True(Contrast(ink, ground) >= 4.5f, $"{what}: {ink} on {ground}");
    }

    private static float Contrast(Color one, Color other)
    {
        var (first, second) = (one.SrgbToLinear().Luminance + .05f, other.SrgbToLinear().Luminance + .05f);
        return Mathf.Max(first, second) / Mathf.Min(first, second);
    }
}
