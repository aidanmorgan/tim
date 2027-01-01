using System.Text.RegularExpressions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>Finds a level in the list of lessons as a player does, by its name. A lesson has its number before it.</summary>
internal static partial class LevelList
{
    public static int Item(OptionButton picker, PuzzleId level)
    {
        var title = level.IsAuthored ? PuzzleCatalogue.Presentation(level).Title : Workshop.FreeWorkshopTitle;
        return Enumerable.Range(0, picker.ItemCount).Single(item => Number().Replace(picker.GetItemText(item), "") == title);
    }

    [GeneratedRegex(@"^\d+\. ")]
    private static partial Regex Number();
}
