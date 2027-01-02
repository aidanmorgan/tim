using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The tools for connections in the top row (visual-and-ux-design.md, "Connection Kinds"): one button for each kind, with its
/// picture, its word and its key.</summary>
internal partial class ConnectionToolBar : HBoxContainer
{
    private static readonly Color Ink = new("#293954"), Fill = new("#fff8e9"), Edge = SwitchedOff.Edge, Taken = new("#efffbd");
    private const int WordSize = 16, KeySize = 13;
    private const float Height = 48;
    // Made once: each press puts them on again.
    private readonly StyleBoxFlat _takenKey = Box(Colors.Transparent, Ink, 1, 4, 5), _freeKey = Box(Colors.Transparent, Edge, 1, 4, 5);
    private readonly StyleBoxFlat _taken = Box(Taken, Ink, 2, 10, 0), _free = Box(Fill, Edge, 1, 10, 0), _under = Box(new("#fff4d8"), Ink, 1, 10, 0);

    /// <summary>The number on the keyboard for the tool in this place.</summary>
    public static Key KeyOf(int place) => Key.Key1 + place;

    private sealed record Tool(WorkshopButton Button, KindPicture Picture, Label Word, PanelContainer Key, Label Number);
    private readonly Dictionary<WorkshopConnectionDomain, Tool> _tools = new(ConnectionKinds.InToolOrder.Length);
    private (ImmutableArray<WorkshopConnectionDomain>, WorkshopConnectionDomain?, bool, bool, bool)? _showing;

    public ConnectionToolBar(Action<WorkshopConnectionDomain> choose)
    {
        Name = "ConnectionTools";
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 8);
        foreach (var (domain, place) in ConnectionKinds.InToolOrder.Select((domain, place) => (domain, place)))
        {
            var kind = ConnectionKinds.Of(domain);
            var button = new WorkshopButton { Name = kind.Word + "Tool", FocusMode = FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.PointingHand };
            button.SetMeta("action_label", kind.Word);
            button.Words = new(kind.Word, "connect two parts with it; a second press puts it away");
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = AlignmentMode.Center };
            row.AddThemeConstantOverride("separation", 8);
            row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            button.AddChild(row);
            var picture = new KindPicture(kind);
            row.AddChild(picture);
            var word = Words(kind.Word, WordSize);
            row.AddChild(word);
            var frame = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
            var number = Words((place + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), KeySize);
            frame.AddChild(number);
            row.AddChild(frame);
            button.Pressed += () => choose(domain);
            _tools.Add(domain, new(button, picture, word, frame, number));
            AddChild(button);
        }
    }

    /// <summary>Shows these tools and no other. <paramref name="on"/> says whether they can be taken now.</summary>
    public void Show(ImmutableArray<WorkshopConnectionDomain> shown, WorkshopConnectionDomain? taken, bool on, bool words, bool keys)
    {
        if (_showing == (shown, taken, on, words, keys)) return;
        _showing = (shown, taken, on, words, keys);
        foreach (var (domain, tool) in _tools)
        {
            var (button, isTaken, ink) = (tool.Button, taken == domain, on ? Ink : SwitchedOff.Ink);
            button.Visible = shown.Contains(domain);
            button.Disabled = !on;
            (tool.Word.Visible, tool.Key.Visible) = (words, keys);
            tool.Picture.Ink = ink;
            tool.Word.AddThemeColorOverride("font_color", ink);
            tool.Number.AddThemeColorOverride("font_color", ink);
            tool.Key.AddThemeStyleboxOverride("panel", isTaken ? _takenKey : _freeKey);
            button.CustomMinimumSize = new(button.GetChild<Control>(0).GetCombinedMinimumSize().X + 20, Height);
            foreach (var state in new[] { "normal", "pressed", "disabled" }) button.AddThemeStyleboxOverride(state, isTaken ? _taken : _free);
            button.AddThemeStyleboxOverride("hover", isTaken ? _taken : _under);
        }
    }

    private static Label Words(string text, int size)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }

    private static StyleBoxFlat Box(Color fill, Color edge, int width, int corner, float sides)
    {
        var box = new StyleBoxFlat { BgColor = fill, BorderColor = edge, ContentMarginLeft = sides, ContentMarginRight = sides, ContentMarginTop = 0, ContentMarginBottom = 0 };
        box.SetBorderWidthAll(width);
        box.SetCornerRadiusAll(corner);
        return box;
    }

    /// <summary>The symbol of a kind's mark, as large as a picture in the parts list.</summary>
    private sealed partial class KindPicture : Control
    {
        private const float Side = 28, Larger = 1.35f, Stroke = 2.4f;
        private readonly ConnectionKind _kind;

        public KindPicture(ConnectionKind kind)
        {
            _kind = kind;
            CustomMinimumSize = new(Side, Side);
            SizeFlagsVertical = SizeFlags.ShrinkCenter;
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public Color Ink { get; set { if (field == value) return; field = value; QueueRedraw(); } }

        public override void _Draw()
        {
            foreach (var line in _kind.Symbol)
                DrawPolyline([.. line.Select(point => Size / 2 + point * Larger)], Ink, Stroke, true);
        }
    }
}
