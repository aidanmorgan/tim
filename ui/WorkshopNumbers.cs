using Godot;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace CuriousContraptions;

/// <summary>The value one press of − or + leads to. A press changes a number by about a tenth of its size, in a round step (1, 2 or 5
/// and a power of ten), so few presses cross a range of 0.001 to 1000 as well as one of 0 to 1.</summary>
internal static class NumberStep
{
    /// <summary>The next round value above (<paramref name="direction"/> 1) or below (-1), kept within the bounds. No step is finer
    /// than <paramref name="finest"/>.</summary>
    public static float Next(float value, int direction, float minimum, float maximum, float finest)
    {
        // Near zero a tenth of the size is nothing; there a hundredth of the range is the step.
        var smallest = minimum > (maximum - minimum) * 1e-6f ? minimum : (maximum - minimum) / 10;
        var size = Mathf.Max(Mathf.Max(Mathf.Abs(value), smallest) / 10, finest);
        var power = Mathf.FloorToInt(MathF.Log10(size) + 1e-4f);
        var lead = size / MathF.Pow(10, power) + 1e-3f;
        var step = (lead >= 5 ? 5 : lead >= 2 ? 2 : 1) * MathF.Pow(10, power);
        var steps = value / step;
        var next = direction > 0 ? MathF.Floor(steps + 1e-3f) + 1 : MathF.Ceiling(steps - 1e-3f) - 1;
        return Mathf.Clamp(MathF.Round(next * step, Math.Clamp(-power, 0, 6)), minimum, maximum);
    }
}

/// <summary>The numbers that a row can take, its finest step, and what becomes of a number beyond the limits.</summary>
public readonly record struct NumberRange(float Minimum, float Maximum, float Finest, bool WholeOnly = false,
    ParameterEditorPolicy Beyond = ParameterEditorPolicy.Reject)
{
    public bool Takes(float value) => value >= Minimum && value <= Maximum && (!WholeOnly || value == MathF.Truncate(value));

    /// <summary>Whether the page has no use for this number. Where a limit takes the place of a number beyond it, that one is of use.</summary>
    public bool Refuses(float value) => !Takes(Beyond switch
    {
        ParameterEditorPolicy.Clamp => Math.Clamp(value, Minimum, Maximum),
        ParameterEditorPolicy.Reject => value,
        _ => throw new ArgumentOutOfRangeException(nameof(value), Beyond, null)
    });
}

/// <summary>What the page calls a number. The unit is empty for a plain number.</summary>
public readonly record struct NumberName(string Name, string Unit)
{
    public string Words => Unit.Length > 0 ? $"{Name} ({Unit})" : Name;

    /// <summary>Said of what cannot be read as a number, and of a number that is refused.</summary>
    public string Between(NumberRange range) =>
        $"{Name} must be {(range.WholeOnly ? "a whole number " : "")}between {Workshop.Limit(range.Minimum)} and {Workshop.Limit(range.Maximum)}{After}.";

    /// <summary>Said where a limit is taken for a number beyond it, and where − or + goes no further.</summary>
    public string Taken(bool most, float limit) => $"{Ends(most, limit)}, so it is set to that.";

    /// <summary>Said where the bench ends the number before its own limit does.</summary>
    public string Here(bool most, float limit) => $"{Ends(most, limit)} here, so that it stays on the bench.";

    private string Ends(bool most, float limit) => $"{Name} can be {(most ? "at most" : "no less than")} {Workshop.Limit(limit)}{After}";

    private string After => Unit.Length > 0 ? " " + Unit : "";
}

/// <summary>The one control for a number: − and + for a finger or a mouse, and the number between them for typing. It shows every step at
/// once and says when a hold, a tap or the typing has ended with a new number.</summary>
public partial class NumberRow : HBoxContainer
{
    private readonly LineEdit _field;
    private readonly StepButton _less, _more;
    /// <summary>The last number that this row has given or been given.</summary>
    private float _last;
    /// <summary>The player has typed since the typing last ended, perhaps the number that stood there.</summary>
    private bool _touched;
    /// <summary>The last press of the mouse on the number was the second of a double click.</summary>
    private bool _doubleClicked;
    /// <summary>The left button is down. A field that becomes active meanwhile was clicked.</summary>
    private bool _pressed;
    /// <summary>The last press came from a finger.</summary>
    private bool _byFinger;

    /// <summary>The number that the machine has.</summary>
    public float Accepted
    {
        get;
        private set
        {
            if (field == value) return;
            field = value;
            Changed?.Invoke();
        }
    }

    /// <summary>The machine has another number now, whoever changed it.</summary>
    public event Action? Changed;

    /// <summary>A step has changed the number that is shown.</summary>
    public event Action? Stepped;
    /// <summary>− or + was pressed at a limit, and there is no new number.</summary>
    public event Action? AtLimit;
    /// <summary>The player has finished with a new number. <see cref="PastLimit"/> says whether − or + went on past its limit.</summary>
    public event Action? Ended;
    /// <summary>What was typed is no number, and the row shows its number again; or − or + was pressed on a text that is refused.</summary>
    public event Action? Unreadable;
    /// <summary>What was typed is a number, perhaps the one that the row had.</summary>
    public event Action? Read;
    /// <summary>The player has given up what was typed. The row shows its number again.</summary>
    public event Action? Dropped;
    /// <summary>A finger has tapped the number.</summary>
    public event Action? Tapped;
    /// <summary>The keyboard has gone to another control.</summary>
    public event Action? Left;

    public NumberRow()
    {
        AddThemeConstantOverride("separation", 4);
        _field = new LineEdit
        {
            CustomMinimumSize = new(72, 44), SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = HorizontalAlignment.Center,
            VirtualKeyboardEnabled = false, KeepEditingOnTextSubmit = true
        };
        Dress();
        (_less, _more) = (Step(" −", -1), Step(" +", 1));
        AddChild(_less);
        AddChild(_field);
        AddChild(_more);
        _field.TextSubmitted += _ => { _touched = true; End(); };
        _field.FocusExited += () => Left?.Invoke();
        _field.FocusEntered += () => { if (!_pressed) MarkForTyping(); };
        _field.GuiInput += input =>
        {
            if (input is InputEventKey { Pressed: true, Keycode: Key.Escape })
            {
                _field.AcceptEvent(); // The page would go a step back.
                DropTyping();
                _field.ReleaseFocus();
                return;
            }
            // A Mac sends the letter along with Ctrl or Command. The field would write it. Alt with Ctrl types on other keyboards.
            if (input is InputEventKey { AltPressed: false } key && (key.CtrlPressed || key.MetaPressed)) key.Unicode = 0;
            if (input is InputEventKey { Pressed: true } ofPage && Workshop.BelongsToThePage(ofPage))
            {
                GiveWayTo(ofPage);
                return;
            }
            if (input is InputEventKey { Keycode: Key.Space } run) run.Unicode = 0; // Space is Run, and no number has one.
            // The field reports a new text only at the end of the frame, when the typing may be over.
            _touched |= input is InputEventKey { Pressed: true, Unicode: not 0 };
            if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left } finger) return;
            if (!IsFinger(finger)) { MarkWhole(finger); return; }
            _field.AcceptEvent(); // The field would open the keyboard for it.
            if (Editable && !finger.Pressed && new Rect2(Vector2.Zero, _field.Size).HasPoint(finger.Position)) Tapped?.Invoke();
        };

        StepButton Step(string sign, int direction)
        {
            var button = Workshop.Dressed(new StepButton(), sign, null);
            (button.CustomMinimumSize, button.FocusMode) = (new(44, 44), FocusModeEnum.None);
            button.Stepped += () =>
            {
                _step = StepBy(direction);
                if (_step == StepOutcome.Refused) button.Drop();
            };
            button.LetGo += EndStep;
            return button;
        }
    }

    /// <summary>What a press of − or + has done.</summary>
    private enum StepOutcome : byte
    {
        /// <summary>It has changed the number, or there was none yet.</summary>
        Stepped,
        /// <summary>The number stands at its limit.</summary>
        AtLimit,
        /// <summary>What was typed is refused and still stands there.</summary>
        Refused
    }

    private StepOutcome _step;
    /// <summary>The way in which the last step found the number at its limit: 1 or -1. 0 when it found room, or a number was typed since.</summary>
    private int _pastLimit;

    /// <summary>What the page says of the limit that − or + went on past, as long as the number stands there.</summary>
    public string? PastLimit
    {
        get
        {
            if (_pastLimit == 0) return null;
            var limit = _pastLimit > 0 ? Range.Maximum : Range.Minimum;
            return Value == limit ? Called.Taken(_pastLimit > 0, limit) : null;
        }
    }

    private StepOutcome StepBy(int direction)
    {
        if (IsTyping)
        {
            if (!TryRead(_field.Text, out var typed) || Range.Refuses(typed))
            {
                TakeKeyboard();
                Unreadable?.Invoke();
                return StepOutcome.Refused;
            }
            EndTyping();
        }
        var from = Math.Clamp(Value, Range.Minimum, Range.Maximum);
        Value = NumberStep.Next(from, direction, Range.Minimum, Range.Maximum, Range.Finest);
        _field.Text = Words(Value);
        var atLimit = Value == from;
        _pastLimit = atLimit ? direction : 0;
        Stepped?.Invoke();
        return atLimit ? StepOutcome.AtLimit : StepOutcome.Stepped;
    }

    /// <summary>The press is over. A refused text goes on standing there, until the player types or leaves.</summary>
    private void EndStep()
    {
        if (_step == StepOutcome.Refused) return;
        var onlyAtLimit = _step == StepOutcome.AtLimit && Value == _last;
        _step = StepOutcome.Stepped;
        End();
        if (onlyAtLimit) AtLimit?.Invoke();
    }

    /// <summary>Makes the field ready for the next number, with all that stands there marked.</summary>
    public void TakeKeyboard()
    {
        if (!Editable || _byFinger) return;
        _field.FocusMode = FocusModeEnum.All;
        if (!_field.HasFocus()) _field.GrabFocus();
        MarkForTyping();
    }
    public bool HasKeyboard => _field.HasFocus();

    /// <summary>A double click marks the whole number. The field would take the point for the end of a word and mark only the digits on one
    /// side of it. It marks them at the press, so the rest follows at the lift.</summary>
    private void MarkWhole(InputEventMouseButton click)
    {
        if (click.Pressed) _doubleClicked = click.DoubleClick;
        else if (_doubleClicked) _field.SelectAll();
    }

    /// <summary>A key has led here: what is typed takes the place of the number.</summary>
    private void MarkForTyping()
    {
        if (!_field.IsEditing()) _field.Edit();
        _field.SelectAll();
    }

    /// <summary>Shows the number that holds. What was typed and not given is dropped.</summary>
    private void DropTyping()
    {
        var typed = IsTyping;
        _touched = false;
        _field.Text = Words(Value);
        if (typed) Dropped?.Invoke();
    }

    /// <summary>A key that belongs to the page has come. Undo drops what is typed and goes no further. Before any other the typed number is
    /// given, and then the page hears the key.</summary>
    private void GiveWayTo(InputEventKey key)
    {
        if (Workshop.IsUndoShortcut(key) && IsTyping)
        {
            _field.AcceptEvent();
            DropTyping();
        }
        else EndTyping();
        _field.SelectAll();
    }

    /// <summary>Writes another number into the field. Where the old one was marked the new one is, so what is typed takes its place.</summary>
    private void Write(float value)
    {
        var words = Words(value);
        if (_field.Text == words) return; // Writing the same again would take the mark away.
        var marked = _field.HasSelection();
        _field.Text = words;
        if (marked) _field.SelectAll();
    }

    /// <summary>The engine reports a finger as a mouse with this device.</summary>
    private static bool IsFinger(InputEventMouseButton press) => press.Device == InputEvent.DeviceIdEmulation;

    /// <summary>A field with the keyboard makes the browser type into an element of its own. A phone then opens its keyboard, and the
    /// canvas never hears that the page is hidden. So a finger does not give the field the keyboard. A press elsewhere takes it away, but the
    /// page does that (<see cref="LeaveFor"/>): it hears of the press after this row, and must know of it before the typing ends.</summary>
    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left } press) return;
        _pressed = press.Pressed;
        if (!press.Pressed) return;
        (_byFinger, _step) = (IsFinger(press), StepOutcome.Stepped);
        if (_field.HasFocus() && !HasNumberAt(press.Position)) return;
        _field.FocusMode = _byFinger || !Editable ? FocusModeEnum.None : FocusModeEnum.All;
    }

    /// <summary>Gives the keyboard back when the player presses elsewhere.</summary>
    public void LeaveFor(Vector2 press)
    {
        if (!HasNumberAt(press)) _field.ReleaseFocus();
    }

    /// <summary>The panel's keys type into this number: it shows where, without the keyboard.</summary>
    public bool TakesKeys
    {
        set
        {
            _field.CaretForceDisplayed = value;
            _field.AddThemeStyleboxOverride("normal", value ? _active : _quiet);
        }
    }

    /// <summary>What the page writes for the number, and the words that stand for it where the keys cover that.</summary>
    public (Control Label, string Words) Caption { get; init; }
    public Rect2 CaptionRect => Caption.Label.GetGlobalRect();

    private readonly StyleBoxFlat _quiet = Ground(new("#c5bca8"), 1), _active = Ground(new("#293954"), 3);

    private static StyleBoxFlat Ground(Color edge, int width)
    {
        var ground = Workshop.Style(new("#fff8e9"), edge);
        ground.SetBorderWidthAll(width);
        (ground.ContentMarginLeft, ground.ContentMarginRight, ground.ContentMarginTop, ground.ContentMarginBottom) = (6, 6, 4, 4);
        return ground;
    }

    private void Dress()
    {
        _field.AddThemeColorOverride("font_color", new("#293954"));
        _field.AddThemeColorOverride("font_selected_color", new("#293954"));
        _field.AddThemeColorOverride("caret_color", new("#293954"));
        _field.AddThemeConstantOverride("caret_width", 2);
        _field.AddThemeColorOverride("selection_color", new("#cbbd9b"));
        _field.AddThemeColorOverride("font_uneditable_color", SwitchedOff.Ink);
        _field.AddThemeStyleboxOverride("normal", _quiet);
        _field.AddThemeStyleboxOverride("read_only", _quiet);
        _field.AddThemeStyleboxOverride("focus", _active);
    }

    public static NumberRow Of(string name, float value, NumberRange range, Control label, NumberName called)
    {
        var caption = (Label: label, called.Words);
        var row = new NumberRow { Range = range, Caption = caption, Called = called };
        row._field.Name = name;
        row._less.SetMeta("action_label", name + " −");
        row._more.SetMeta("action_label", name + " +");
        (row._less.Words, row._more.Words) = (new(caption.Words, "make it smaller"), new(caption.Words, "make it larger"));
        row.Show(value);
        return row;
    }

    public NumberRange Range { get; private init; }
    /// <summary>What the page calls the number.</summary>
    private NumberName Called { get; init; }
    /// <summary>The number the player has stepped to or finished typing.</summary>
    public float Value { get; private set; }
    public bool Editable
    {
        get => _field.Editable;
        set
        {
            if (Editable == value) return;
            (_field.Editable, _less.Disabled, _more.Disabled) = (value, !value, !value);
            // A field that is off would keep the page's keys from it.
            _field.FocusMode = value ? FocusModeEnum.All : FocusModeEnum.None;
        }
    }
    /// <summary>What stands in the field while it is typed.</summary>
    public string Typed
    {
        get => _field.Text;
        set => (_field.Text, _field.CaretColumn, _touched) = (value, value.Length, true);
    }
    public Rect2 NumberRect => _field.GetGlobalRect();
    public bool HasNumberAt(Vector2 at) => SwipeList.Contains(_field, at);
    /// <summary>A text that is not given yet stands in the field.</summary>
    public bool IsTyping => _field.Text != Words(Value);

    /// <summary>Ends a hold or the typing with the number that stands there.</summary>
    public void End()
    {
        _less.Drop();
        _more.Drop();
        EndTyping();
    }

    private void EndTyping()
    {
        var touched = _touched || IsTyping;
        _touched = false;
        var readable = true;
        if (IsTyping)
        {
            _pastLimit = 0;
            readable = TryRead(_field.Text, out var typed);
            if (readable) Value = typed;
            _field.Text = Words(Value);
        }
        if (touched && _field.HasFocus()) _field.SelectAll(); // The next number takes its place.
        if (!readable) { Unreadable?.Invoke(); return; }
        if (touched) Read?.Invoke();
        if (Value == _last) return;
        _last = Value;
        Ended?.Invoke();
    }

    /// <summary>Forgets what the player is setting. The row is about to go.</summary>
    public void Drop()
    {
        _less.Drop();
        _more.Drop();
        Show(Accepted);
    }

    public void Show(float value)
    {
        Value = _last = Accepted = value;
        Write(value);
    }

    /// <summary>The machine has taken or refused <paramref name="sent"/> and now has <paramref name="accepted"/>. A number that the player
    /// has set or typed since stays.</summary>
    public void Answer(float sent, float accepted)
    {
        // The row may have gone while the change was on its way.
        if (!IsInstanceValid(this)) return;
        (Accepted, _last) = (accepted, accepted);
        if (Value == sent) Keep(accepted);
    }

    /// <summary>The machine has this number now. One that the player is setting stays.</summary>
    public void Refresh(float accepted)
    {
        var settled = Value == Accepted && Value == _last;
        Accepted = accepted;
        if (!settled) return;
        _last = accepted;
        Keep(accepted);
    }

    private void Keep(float value)
    {
        var typing = IsTyping;
        Value = value;
        if (!typing) Write(value);
    }

    /// <summary>A browser that shows another page never reports the lift. The change waits until every control has heard of it.</summary>
    public override void _Notification(int what)
    {
        if (what != NotificationWMWindowFocusOut) return;
        _less.Drop();
        _more.Drop();
        Callable.From(() => { if (IsInsideTree()) End(); }).CallDeferred();
    }

    /// <summary>A number as the player reads it: as it was given, or with two decimals where it has more than three.</summary>
    internal static string Words(float value)
    {
        var words = value.ToString("R", CultureInfo.InvariantCulture);
        var point = words.IndexOf('.');
        if (point < 0 || words.Length - point <= 4 || words.Contains('E')) return words;
        return value.ToString(MathF.Abs(value) >= .1f ? "0.##" : "G3", CultureInfo.InvariantCulture);
    }

    /// <summary>Reads a point and a comma alike.</summary>
    internal static bool TryRead(string text, out float value)
    {
        var read = float.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
        if (value == 0) value = 0; // "-0" is 0.
        return read;
    }
}

public partial class Workshop
{
    /// <summary>A number was refused since the player's last press.</summary>
    private bool _numberRefused;
    private NumberPad _numberPad = null!;
    private bool _pressing;
    private int _lifts;
    /// <summary>The number whose typing ends with the present press.</summary>
    private NumberRow? _leaving;

    private NumberRow AddNumber(string name, float value, NumberRange range, Control label, NumberName words)
    {
        var row = NumberRow.Of(name, value, range, label, words);
        row.Unreadable += () => { _numberRefused = true; SayOfATypedNumber(new(words.Between(range), row, UntilTyped: true)); };
        row.Read += () => { if (_numberWords is { UntilTyped: true }) TakeBackWordsOf(row); };
        row.Dropped += () => _status.Say("The typed number is not taken."); // It confirms what the player did, and holds no news back.
        // Words about a limit that − or + went on past hold on when the machine takes that limit.
        row.Changed += () => { if (row.PastLimit is null || row.Accepted != row.Value) TakeBackWordsOf(row); };
        row.Tapped += () => _numberPad.Open(row);
        row.Left += () => { if (_pressing) _leaving = row; else row.End(); };
        return row;
    }

    /// <summary>Says the limit that − or + went on past, for a number that no part is built with: of a Run, or the working depth. A setting has
    /// its limit said by its change, with the other news of that (<see cref="ApplyDeclaredParametersAsync"/>).</summary>
    private void SayPastLimit(NumberRow row)
    {
        if (row.PastLimit is { } limit) SayOfATypedNumber(new(limit, row, UntilTyped: false));
    }

    /// <summary>What the line says of the number in one row: that it is set to a limit, or, with <paramref name="UntilTyped"/>, what it must
    /// be. Both hold until the machine has another number there or the row goes, and the second only until a number is typed there that can be
    /// read.</summary>
    private sealed record NumberWords(string Words, NumberRow? Row, bool UntilTyped)
    {
        /// <summary>The sentence that says them on the line.</summary>
        public LineSentence? Sentence { get; set; }
    }

    /// <summary>The last words about a number, as long as they hold.</summary>
    private NumberWords? _numberWords;

    /// <summary>The one place that says something of a number's limits. It stands on the line alone: the number has no place on the bench.</summary>
    private void SayOfANumber(NumberWords words)
    {
        if (_workshopUiRemoved) return;
        _numberWords = words;
        SayNotDone(words.Words);
        words.Sentence = _status.Sentence;
    }

    /// <summary>Adds to a refusal that what waited is not done. Behind words about a number it goes with them.</summary>
    private void SayWaitingDropped()
    {
        var ofNumber = _numberWords?.Sentence == _status.Sentence ? _numberWords : null;
        ShowBuildActionRefusal($"{_status.Text} {WaitingDropped}");
        ofNumber?.Sentence = _status.Sentence;
    }

    /// <summary>Says it at the typing, and if it still holds again when what is under way then has written its own words.</summary>
    private void SayOfATypedNumber(NumberWords words)
    {
        SayOfANumber(words);
        if (_workshopUiRemoved || _line.IsEmpty) return;
        Join(new(nameof(SayOfATypedNumber), () =>
        {
            if (ReferenceEquals(words, _numberWords) && words.Sentence is { } said) _status.PutBack(said);
            return Task.FromResult(true);
        }, OnlyWords: true));
    }

    /// <summary>Ends the words about the number in this row, and takes them off the line if nothing newer was said.</summary>
    private void TakeBackWordsOf(NumberRow row)
    {
        if (_numberWords is not { } told || told.Row != row) return;
        _numberWords = null;
        _status.Forget(told.Sentence);
        if (!_workshopUiRemoved && told.Sentence == _status.Sentence) SayWhereThingsStand();
    }

    /// <summary>Ends every number that is being held, typed or dragged, which puts it in the line.</summary>
    private void EndNumbers()
    {
        _numberPad.Close();
        _layerDepth.End();
        EndSettings();
        if (_sliding) AskPrecision();
    }

    /// <summary>A press, a lift or a key, before any control hears of it. A press elsewhere ends the typing only after the lift, because
    /// the change may rebuild a list and take the button away from under the finger.</summary>
    private void NumbersHear(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true }) _numberRefused = false;
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse) return;
        _pressing = mouse.Pressed;
        if (mouse.Pressed)
        {
            _numberRefused = false;
            if (_numberPad.Row is { } typed && !_numberPad.Keeps(mouse.Position)) _leaving = typed;
            if (GetViewport().GuiGetFocusOwner()?.GetParent() is NumberRow withKeyboard) withKeyboard.LeaveFor(mouse.Position);
            return;
        }
        _lifts++;
        if (_leaving is not { } left) return;
        _leaving = null;
        Callable.From(() =>
        {
            if (_workshopUiRemoved || !IsInstanceValid(left) || !left.IsInsideTree()) return;
            if (_numberPad.Row == left) _numberPad.Close();
            else if (!left.HasKeyboard) left.End(); // − or + has given a refused text back to the player.
        }).CallDeferred();
    }
}
