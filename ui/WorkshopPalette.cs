using Godot;
using CuriousContraptions.Gpu;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CuriousContraptions;

/// <summary>The parts list. Its rows are built once for an inventory; after that only what a row shows changes.</summary>
public partial class Workshop
{
    private sealed record PaletteRow(PartId Part, Button Button, Label Name, Label Count);

    private readonly List<PaletteRow> _paletteRows = new(128);
    private IReadOnlyDictionary<PartId, PartAllowance>? _listedInventory;
    /// <summary>The phase in which the list was last brought up to date.</summary>
    private WorkshopSimulationPhase _listedPhase;

    private void RefreshPalette()
    {
        RefreshAtmosphere();
        if (!ReferenceEquals(_listedInventory, _inventory)) ListInventory();
        _listedPhase = World.WorkshopPhase;
        var builds = Builds;
        foreach (var row in _paletteRows) ShowRow(row, Remaining(row.Part), builds);
    }

    private void ListInventory()
    {
        foreach (var child in _palette.GetChildren()) { _palette.RemoveChild(child); child.QueueFree(); }
        _paletteRows.Clear();
        foreach (var group in _inventory.Keys.GroupBy(key => World.Registry.Definitions[key].Category).OrderBy(group => group.Key))
        {
            _palette.AddChild(Text(group.Key.ToString(), 13, Muted));
            foreach (var part in group)
            {
                var row = CreateRow(part);
                _paletteRows.Add(row);
                _palette.AddChild(row.Button);
            }
        }
        _listedInventory = _inventory;
    }

    private PaletteRow CreateRow(PartId part)
    {
        var definition = World.Registry.Definitions[part];
        var button = Button(definition.Title, () => AskToBuild(() => ChooseTool(part)), icon: WorkshopIcons.Element(definition.IconPath));
        button.Words = new(definition.Title, "", definition.Description);
        button.SetMeta("part_kind", definition.Id);
        button.CustomMinimumSize = new(0, 42);
        button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        button.IconAlignment = HorizontalAlignment.Left;
        button.AddThemeConstantOverride("icon_max_width", 28);
        foreach (var state in new[] { "normal", "hover", "pressed", "disabled" })
            if (button.GetThemeStylebox(state) is StyleBoxFlat box) box.ContentMarginLeft = 2;
        // Godot gives a pressed button the keyboard, also a grey one, and shows no outline for it. A mouse or a finger never leaves it here.
        button.GuiInput += input => { if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } && button.HasFocus()) button.ReleaseFocus(); };
        // The single button owns the whole row. Decorative labels ignore
        // mouse input so the name/count activate the same placement preview.
        var contents = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        button.AddChild(contents);
        contents.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        contents.OffsetLeft = 38;
        contents.OffsetRight = -4;
        var name = Text(definition.Title, 15, Navy);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        name.ClipText = true;
        name.MouseFilter = Control.MouseFilterEnum.Ignore;
        contents.AddChild(name);
        var count = Text("", 14, Muted);
        count.MouseFilter = Control.MouseFilterEnum.Ignore;
        contents.AddChild(count);
        return new(part, button, name, count);
    }

    private static void ShowRow(PaletteRow row, PartAllowance remaining, bool builds)
    {
        var count = remaining.Kind == PartAllowanceKind.Unlimited ? "∞" : remaining.Count.ToString(CultureInfo.CurrentCulture);
        if (row.Count.Text != count) row.Count.Text = count;
        var disabled = remaining.Exhausted || !builds;
        if (row.Button.Disabled == disabled) return;
        row.Button.Disabled = disabled;
        row.Name.AddThemeColorOverride("font_color", disabled ? SwitchedOff.Ink : Navy);
        row.Count.AddThemeColorOverride("font_color", disabled ? SwitchedOff.Ink : Muted);
    }

    /// <summary>A placed part takes the keyboard from the list, whichever row has it, so that Enter does not choose the part again.</summary>
    private void TakeKeyboardFromList()
    {
        foreach (var row in _paletteRows)
            if (row.Button.HasFocus()) row.Button.ReleaseFocus();
    }

    private PartAllowance Remaining(PartId id)
    {
        var allowance = _inventory.GetValueOrDefault(id, PartAllowance.None);
        return allowance.Kind == PartAllowanceKind.Unlimited ? allowance
            : allowance.Less(World.Parts.Count(part => !part.Locked && part.Definition.PartId == id));
    }
}
