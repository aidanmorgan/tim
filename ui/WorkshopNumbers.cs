using Godot;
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

/// <summary>The numbers that a row can take, and its finest step.</summary>
public readonly record struct NumberRange(float Minimum, float Maximum, float Finest, bool WholeOnly = false);

/// <summary>The one control for a number: − and + for a finger or a mouse, and the number between them for typing. It shows every step at
/// once and says when a hold, a tap or the typing has ended with a new number.</summary>
public partial class NumberRow : HBoxContainer
{
    private readonly LineEdit _field;
    private readonly StepButton _less, _more;
    /// <summary>The number that the machine has, and the last one that this row has given or been given.</summary>
    private float _accepted, _last;

    /// <summary>A step has changed the number that is shown.</summary>
    public event Action? Stepped;
    /// <summary>The player has finished with a new number.</summary>
    public event Action? Ended;
    /// <summary>What was typed is no number. The row shows its number again.</summary>
    public event Action? Unreadable;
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
            VirtualKeyboardEnabled = false
        };
        (_less, _more) = (Step(" −", -1), Step(" +", 1));
        AddChild(_less);
        AddChild(_field);
        AddChild(_more);
        _field.TextSubmitted += _ => End();
        _field.FocusExited += () => Left?.Invoke();
        _field.GuiInput += input =>
        {
            // The engine reports a finger as a mouse with this device.
            if (Editable && input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } lift &&
                lift.Device == InputEvent.DeviceIdEmulation && new Rect2(Vector2.Zero, _field.Size).HasPoint(lift.Position)) Tapped?.Invoke();
        };

        StepButton Step(string sign, int direction)
        {
            var button = Workshop.Dressed(new StepButton(), sign, null);
            (button.CustomMinimumSize, button.FocusMode) = (new(44, 44), FocusModeEnum.None);
            button.Stepped += () =>
            {
                if (IsTyping) EndTyping();
                Value = NumberStep.Next(Value, direction, Range.Minimum, Range.Maximum, Range.Finest);
                _field.Text = Words(Value);
                Stepped?.Invoke();
            };
            button.LetGo += End;
            return button;
        }
    }

    public static NumberRow Of(string name, float value, NumberRange range)
    {
        var row = new NumberRow { Range = range };
        row._field.Name = name;
        row._less.SetMeta("action_label", name + " −");
        row._more.SetMeta("action_label", name + " +");
        row.Show(value);
        return row;
    }

    public NumberRange Range { get; private init; }
    /// <summary>The number the player has stepped to or finished typing.</summary>
    public float Value { get; private set; }
    public bool Editable
    {
        get => _field.Editable;
        set => (_field.Editable, _less.Disabled, _more.Disabled) = (value, !value, !value);
    }
    /// <summary>What stands in the field while it is typed.</summary>
    public string Typed
    {
        get => _field.Text;
        set => (_field.Text, _field.CaretColumn) = (value, value.Length);
    }
    public Rect2 NumberRect => _field.GetGlobalRect();
    public bool HasNumberAt(Vector2 at) => SwipeList.Contains(_field, at);
    private bool IsTyping => _field.Text != Words(Value);

    /// <summary>Ends a hold or the typing with the number that stands there.</summary>
    public void End()
    {
        _less.Drop();
        _more.Drop();
        EndTyping();
    }

    private void EndTyping()
    {
        if (IsTyping)
        {
            var readable = TryRead(_field.Text, out var typed);
            if (readable) Value = typed;
            _field.Text = Words(Value);
            if (!readable) { Unreadable?.Invoke(); return; }
        }
        if (Value == _last) return;
        _last = Value;
        Ended?.Invoke();
    }

    /// <summary>Forgets what the player is setting. The row is about to go.</summary>
    public void Drop()
    {
        _less.Drop();
        _more.Drop();
        Show(_accepted);
    }

    public void Show(float value)
    {
        Value = _last = _accepted = value;
        _field.Text = Words(value);
    }

    /// <summary>The machine has taken or refused <paramref name="sent"/> and now has <paramref name="accepted"/>. A number that the player
    /// has set or typed since stays.</summary>
    public void Answer(float sent, float accepted)
    {
        // The row may have gone while the change was on its way.
        if (!IsInstanceValid(this)) return;
        (_accepted, _last) = (accepted, accepted);
        if (Value == sent) Keep(accepted);
    }

    /// <summary>The machine has this number now. One that the player is setting stays.</summary>
    public void Refresh(float accepted)
    {
        var settled = Value == _accepted && Value == _last;
        _accepted = accepted;
        if (!settled) return;
        _last = accepted;
        Keep(accepted);
    }

    private void Keep(float value)
    {
        var typing = IsTyping;
        Value = value;
        if (!typing) _field.Text = Words(value);
    }

    /// <summary>A browser that shows another page never reports the lift. The change waits until every control has heard of it.</summary>
    public override void _Notification(int what)
    {
        if (what != NotificationWMWindowFocusOut) return;
        _less.Drop();
        _more.Drop();
        Callable.From(() => { if (IsInsideTree()) End(); }).CallDeferred();
    }

    private static string Words(float value) => value.ToString("R", CultureInfo.InvariantCulture);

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
    /// <summary>Changes that wait for the one on its way, so quick taps on a slow phone become one change.</summary>
    private readonly List<Func<Task>> _changes = new(4);
    private Task _sentChanges = Task.CompletedTask;
    private bool _sendsChanges;
    /// <summary>The last change, save, load or playback command, and whether it was carried out.</summary>
    private Task<bool> _command = Task.FromResult(true);
    /// <summary>One change from its start to the last word about it. What waits goes on only then, so that an Undo finds the change in its
    /// list and no older word covers a newer one.</summary>
    private sealed class ChangeTurn : IDisposable
    {
        private readonly TaskCompletionSource _over = new();
        public Task Over => _over.Task;
        public void Dispose() => _over.TrySetResult();
    }
    private ChangeTurn? _turn;
    private bool TurnTaken => _turn is { Over.IsCompleted: false };
    private ChangeTurn TakeTurn() => _turn = new();

    /// <summary>A number was refused since the player's last press.</summary>
    private bool _numberRefused;
    private NumberPad _numberPad = null!;
    private bool _pressing;
    private int _lifts;
    /// <summary>The number whose typing ends with the present press.</summary>
    private NumberRow? _leaving;

    private bool _changing;
    /// <summary>The machine can be changed, also while a change, a save or a load is on its way. What is chosen then waits for the
    /// answer.</summary>
    private bool InBuild => CanEdit || _changing;

    private NumberRow AddNumber(string name, float value, NumberRange range)
    {
        var row = NumberRow.Of(name, value, range);
        row.Unreadable += () => { _numberRefused = true; if (!_workshopUiRemoved) _status.Text = WorkshopRejectionWords.OutsideRange; };
        row.Tapped += () => _numberPad.Open(row);
        row.Left += () => { if (_pressing) _leaving = row; else row.End(); };
        return row;
    }

    private void Change(Func<Task> send)
    {
        if (_workshopUiRemoved) return;
        if (!_changes.Contains(send)) _changes.Add(send);
        if (!_sendsChanges) _sentChanges = SendChanges();
    }

    private async Task SendChanges()
    {
        _sendsChanges = true;
        while (_changes.Count > 0 && !_workshopUiRemoved)
        {
            try
            {
                while (!_command.IsCompleted || TurnTaken) await (_command.IsCompleted ? _turn!.Over : _command);
                var send = _changes[0];
                _changes.RemoveAt(0);
                await send();
            }
            catch (Exception error) { HandlerFailed(nameof(SendChanges), error); }
        }
        _sendsChanges = false;
    }

    private void EndNumbers()
    {
        _numberPad.Close();
        _layerDepth.End();
        EndSettings();
    }

    /// <summary>What everything that uses the machine does first: it ends what is being held or typed and waits until no change is on the
    /// way. False when a change was refused or cancelled, so that nothing goes on with another machine than the player has just seen.</summary>
    internal async Task<bool> NumbersSettled()
    {
        EndNumbers();
        while (!_sentChanges.IsCompleted || !_command.IsCompleted || TurnTaken)
        {
            if (!_sentChanges.IsCompleted) await _sentChanges;
            else if (_command.IsCompleted) await _turn!.Over;
            else if (!await _command) return false;
        }
        return !_numberRefused && !_workshopUiRemoved;
    }

    /// <summary>Settles the numbers and says whether the machine can be changed then. A press that has waited in vain is told why.</summary>
    private async Task<bool> ReadyToBuild()
    {
        var settled = NumbersSettled();
        var waited = !settled.IsCompleted;
        if (!await settled) return false;
        if (!CanEdit && waited) ShowBuildActionRefusal("Return to building first.");
        return CanEdit;
    }

    private void ShowBuildActionRefusal(string message)
    {
        if (World.WorkshopPhase != WorkshopSimulationPhase.Faulted) _status.Text = message;
    }

    /// <summary>Does <paramref name="work"/>, which changes the machine or prepares it, once the numbers are settled.</summary>
    private async void AfterNumbers(Action work)
    {
        try { await AfterNumbersAsync(work); }
        catch (Exception error) { HandlerFailed(nameof(AfterNumbers), error); }
    }
    private async Task AfterNumbersAsync(Action work) { if (await ReadyToBuild()) work(); }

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
            return;
        }
        _lifts++;
        if (_leaving is not { } left) return;
        _leaving = null;
        Callable.From(() =>
        {
            if (_workshopUiRemoved || !IsInstanceValid(left) || !left.IsInsideTree()) return;
            if (_numberPad.Row == left) _numberPad.Close();
            else left.End();
        }).CallDeferred();
    }
}
