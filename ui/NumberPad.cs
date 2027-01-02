using Godot;
using System;
using System.Linq;

namespace CuriousContraptions;

/// <summary>The keys for a finger that types a number. The number itself shows what is typed, so the panel never covers it; where it has to
/// cover the number's name, it says the name itself. The first key replaces the number; Done, a press elsewhere and a closed panel end the
/// typing.</summary>
public partial class NumberPad : PanelContainer
{
    // The least size of a key for a finger. With larger keys or a wider edge the panel finds no place beside a number in the middle of
    // the smallest phone's page (267 × 473 units).
    private const float KeySize = 44, Edge = 6;
    private const float Gap = 8;
    private const int Longest = 12;

    private readonly WorkshopButton _minus, _point;
    private readonly Label _name = new()
        { ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, HorizontalAlignment = HorizontalAlignment.Center };
    private Vector2 _plain, _named;
    private NumberRow? _row;
    private bool _fresh;

    public NumberPad()
    {
        (Name, Visible) = ("NumberPad", false);
        using var style = Workshop.Style(new("#fff8e9"), new("#c5bca8"));
        style.ContentMarginLeft = style.ContentMarginRight = style.ContentMarginTop = style.ContentMarginBottom = Edge;
        AddThemeStyleboxOverride("panel", style);
        var rows = new VBoxContainer();
        AddChild(rows);
        _name.AddThemeFontSizeOverride("font_size", 13);
        _name.AddThemeColorOverride("font_color", new("#25344b"));
        rows.AddChild(_name);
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
        // The words must not make a key larger than that.
        foreach (var state in new[] { "normal", "hover", "pressed", "disabled" }) ((StyleBoxFlat)key.GetThemeStylebox(state)).SetContentMarginAll(2);
        return key;
    }

    public void Open(NumberRow row)
    {
        if (row == _row) return;
        Close();
        (_row, _fresh, Visible, row.TakesKeys) = (row, true, true, true);
        (_minus.Visible, _point.Visible, _name.Text) = (row.Range.Minimum < 0, !row.Range.WholeOnly, row.Caption.Words);
        _name.Visible = true;
        _named = GetCombinedMinimumSize();
        _name.Visible = false;
        _plain = GetCombinedMinimumSize();
        Follow();
    }

    /// <summary>Ends the typing.</summary>
    public void Close()
    {
        if (_row is not { } row) return;
        (_row, Visible) = (null, false);
        if (!IsInstanceValid(row)) return;
        row.TakesKeys = false;
        row.End();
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
        var scale = GetCanvasLayerNode()?.Transform.Scale ?? Vector2.One;
        (Position, _name.Visible) = Place(_plain, _named, row.NumberRect, row.CaptionRect, GetViewport().GetVisibleRect().Size / scale);
        Size = _name.Visible ? _named : _plain;
    }

    /// <summary>Where the panel leaves the number and its name free, or else the number alone; then the panel says the name.</summary>
    internal static (Vector2 At, bool SaysName) Place(Vector2 plain, Vector2 named, Rect2 number, Rect2 name, Vector2 page) =>
        Beside(plain, number.Merge(name), page) is { } clear ? (clear, false)
            : (Beside(named, number, page) ?? Inside(number.GetCenter() - named / 2, named, page), true);

    /// <summary>Below, else above, else beside: the first place inside the page that leaves <paramref name="shown"/> free.</summary>
    private static Vector2? Beside(Vector2 size, Rect2 shown, Vector2 page)
    {
        var centred = shown.GetCenter() - size / 2;
        foreach (var place in (ReadOnlySpan<Vector2>)
        [
            new(centred.X, shown.End.Y + Gap), new(centred.X, shown.Position.Y - Gap - size.Y),
            new(shown.End.X + Gap, centred.Y), new(shown.Position.X - Gap - size.X, centred.Y)
        ])
            if (Inside(place, size, page) is var at && !new Rect2(at, size).Intersects(shown)) return at;
        return null;
    }

    private static Vector2 Inside(Vector2 place, Vector2 size, Vector2 page) => place.Clamp(Vector2.Zero, (page - size).Max(Vector2.Zero));
}
