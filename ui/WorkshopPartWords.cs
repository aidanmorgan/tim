using Godot;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The head of the part panel: the name of the part, and what it does in its own declared words (player-experience.md, "What a
/// part does").</summary>
public partial class Workshop
{
    private Label _detail = null!, _about = null!;

    private string TitleOf(PartId part) => World.Registry.Definitions[part].Title;
    private static string TitleOf(PuzzleId level) => level.IsAuthored ? PuzzleCatalogue.Presentation(level).Title : FreeWorkshopTitle;

    private void MakePartWords()
    {
        _detail = Paragraph("", 14, Navy, Vector2.Zero);
        _about = Paragraph("", 13, Muted, Vector2.Zero);
        _about.Name = "PartWords";
        _partDockContents.AddChild(_detail);
        _partDockContents.AddChild(_about);
    }

    /// <summary>With no part selected the name is that of the part in hand, over the button that puts it away.</summary>
    private void SayPart(MachinePart? part)
    {
        var inHand = _tool is { } tool ? TitleOf(tool) : "";
        _detail.Text = part is null ? inHand : part.Definition.Title + (part.Locked ? " · fixed" : "");
        _about.Text = part?.Definition.Description ?? "";
    }

    private void ShowPartWords() =>
        (_detail.Visible, _about.Visible) = (_preview is not null || _selected is not null, _selected is not null);
}
