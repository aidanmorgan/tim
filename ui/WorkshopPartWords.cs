using Godot;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The head of the part panel: the name of the part, and what it does in its own declared words (player-experience.md, "What a
/// part does"), or the kind of the chosen strand and its two ends.</summary>
public partial class Workshop
{
    private Label _detail = null!, _about = null!;

    private string TitleOf(PartId part) => World.Registry.Definitions[part].Title;
    private static string TitleOf(PuzzleId level) => level.IsAuthored ? PuzzleCatalogue.Presentation(level).Title : FreeWorkshopTitle;

    private void MakePartWords()
    {
        _detail = Paragraph("", 14, Navy, Vector2.Zero);
        _about = Paragraph("", 13, Muted, Vector2.Zero);
        (_detail.Name, _about.Name) = ("PartName", "PartWords");
        _partDockContents.AddChild(_detail);
        _partDockContents.AddChild(_about);
        MakeCut();
    }

    /// <summary>Names the chosen part or strand. With neither the name is that of the part in hand, over the button that puts it away.</summary>
    private void SayChosen() => (_detail.Text, _about.Text) =
        _strand is { } strand ? (ConnectionKinds.Of(strand.Whole.Domain).Title, Sockets.Connected(strand.Whole))
        : _selected is { } part ? (part.Definition.Title + (part.Locked ? " · fixed" : ""), part.Definition.Description)
        : (_tool is { } tool ? TitleOf(tool) : "", "");

    private void ShowPartWords()
    {
        var chosen = _selected is not null || _strand is not null;
        (_detail.Visible, _about.Visible) = (chosen || _preview is not null, chosen);
    }
}
