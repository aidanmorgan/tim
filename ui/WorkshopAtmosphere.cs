using System;
using System.Threading.Tasks;
using Godot;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

public partial class Workshop
{
    private OptionButton? _atmosphere;
    private Label? _atmosphereTitle;

    private void AddAtmosphereControl(VBoxContainer parent)
    {
        parent.AddChild(_atmosphereTitle = Text("Atmosphere", 14));
        var choices = ListLook.Dress(new OptionButton { Name = "Atmosphere", CustomMinimumSize = new(180, 36) });
        choices.AddItem("Standard", (int)AtmospherePreset.Standard);
        choices.AddItem("Vacuum", (int)AtmospherePreset.Vacuum);
        choices.ItemSelected += index => ApplyAtmosphere((AtmospherePreset)choices.GetItemId((int)index));
        parent.AddChild(choices);
        _atmosphere = choices;
        choices.Select((int)AtmospherePreset.Standard);
        choices.Disabled = true;
    }

    private void RefreshAtmosphere()
    {
        if (_atmosphere is not { } choices || _atmosphereTitle is not { } title) return;
        choices.Visible = title.Visible = PuzzleCatalogue.AllowsAtmosphere(World.Construction.Puzzle);
        choices.Disabled = !Builds;
        choices.Select(choices.GetItemIndex((int)World.Construction.Atmosphere));
    }

    private void ApplyAtmosphere(AtmospherePreset selected) => Keep(ApplyAtmosphereAsync(selected));

    internal Task<bool> ApplyAtmosphereAsync(AtmospherePreset selected) => AskToBuildAsync(() => SetAtmosphereAsync(selected), RefreshAtmosphere);

    private async Task<bool> SetAtmosphereAsync(AtmospherePreset selected)
    {
        try
        {
            _ = AtmosphereBoundary.For(selected);
            if (selected == World.Construction.Atmosphere) return true;
            var previous = World.Construction;
            var proposed = previous with { Atmosphere = selected };
            proposed.Validate(_core.Supply, _bundle);
            return await SubmitUndoableConstruction(previous, proposed, "Atmosphere updated.");
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics);
            if (!_workshopUiRemoved) SayNotDone(failure);
            return false;
        }
        finally { if (!_workshopUiRemoved) RefreshAtmosphere(); }
    }
}
