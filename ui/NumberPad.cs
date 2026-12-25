using Godot;
using System;
using System.Linq;

namespace CuriousContraptions;

/// <summary>The keys for a finger that types a number. The number itself shows what is typed, so the panel never covers it. The first key
/// replaces the number; Done, a press elsewhere and a closed panel end the typing.</summary>
public partial class NumberPad : PanelContainer
{
    public const float KeySize = 48;
    private const float Gap = 8;
    private const int Longest = 12;

    private readonly WorkshopButton _minus, _point;
    private NumberRow? _row;
    private bool _fresh;

    public NumberPad()
    {
        (Name, Visible) = ("NumberPad", false);
        var style = Workshop.Style(new("#fff8e9"), new("#c5bca8"));
        style.ContentMarginLeft = style.ContentMarginRight = style.ContentMarginTop = style.ContentMarginBottom = 8;
        AddThemeStyleboxOverride("panel", style);
        var rows = new VBoxContainer();
        AddChild(rows);
        Row(Digit(7), Digit(8), Digit(9), Key("Delete", text => text.Length > 0 ? text[..^1] : text));
        _minus = Key("−", text => text.StartsWith('-') ? text[1..] : "-" + text);
        Row(Digit(4), Digit(5), Digit(6), _minus);
        _point = Key(".", text => text.Contains('.') ? text : (text is "" or "-" ? text + "0" : text) + ".");
        Row(Digit(1), Digit(2), Digit(3), _point);
        var done = Dressed("Done", Close);
        done.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Row(Digit(0), done);

        void Row(params WorkshopButton[] keys)
        {
            var row = new HBoxContainer();
            foreach (var key in keys) row.AddChild(key);
            rows.AddChild(row);
        }
        WorkshopButton Digit(int digit) => Key(digit.ToString(System.Globalization.CultureInfo.InvariantCulture), text => text + digit);
        WorkshopButton Key(string label, Func<string, string> typed) => Dressed(label, () =>
        {
            if (_row is not { } row) return;
            var text = typed(_fresh ? "" : row.Typed);
            _fresh = false;
            if (text.Length <= Longest) row.Typed = text;
        });
    }

    private static WorkshopButton Dressed(string label, Action press)
    {
        var key = Workshop.Dressed(new WorkshopButton(), label, press);
        (key.Text, key.Icon, key.CustomMinimumSize, key.FocusMode) = (label, null, new(KeySize, KeySize), FocusModeEnum.None);
        key.AddThemeFontSizeOverride("font_size", label.Length > 1 ? 12 : 18);
        return key;
    }

    public void Open(NumberRow row)
    {
        if (row == _row) return;
        Close();
        (_row, _fresh, Visible) = (row, true, true);
        (_minus.Disabled, _point.Disabled) = (row.Range.Minimum >= 0, row.Range.WholeOnly);
        Follow();
    }

    /// <summary>Ends the typing.</summary>
    public void Close()
    {
        if (_row is not { } row) return;
        (_row, Visible) = (null, false);
        if (IsInstanceValid(row)) row.End();
    }

    /// <summary>The number that is being typed.</summary>
    public NumberRow? Row => _row;

    /// <summary>Whether a press there goes on with the typing: on the panel or on its number.</summary>
    public bool Keeps(Vector2 at) => _row is { } row && IsInstanceValid(row) && row.HasNumberAt(at) || SwipeList.Contains(this, at);

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut) Callable.From(Close).CallDeferred();
    }

    public override void _Process(double delta) => Follow();

    private void Follow()
    {
        if (_row is not { } row) return;
        if (!IsInstanceValid(row) || !row.IsVisibleInTree() || !row.Editable) { Close(); return; }
        Size = GetCombinedMinimumSize();
        var scale = GetCanvasLayerNode()?.Transform.Scale ?? Vector2.One;
        Position = Place(Size, row.NumberRect, GetViewport().GetVisibleRect().Size / scale);
    }

    /// <summary>Below the number, else above it, else beside it: the first place inside the page that leaves the number free.</summary>
    internal static Vector2 Place(Vector2 size, Rect2 number, Vector2 page)
    {
        var centred = number.GetCenter() - size / 2;
        Vector2[] places =
        [
            new(centred.X, number.End.Y + Gap), new(centred.X, number.Position.Y - Gap - size.Y),
            new(number.End.X + Gap, centred.Y), new(number.Position.X - Gap - size.X, centred.Y)
        ];
        var inside = places.Select(place => place.Clamp(Vector2.Zero, (page - size).Max(Vector2.Zero))).ToArray();
        var free = Array.FindIndex(inside, place => !new Rect2(place, size).Intersects(number));
        return inside[Math.Max(free, 0)];
    }
}
