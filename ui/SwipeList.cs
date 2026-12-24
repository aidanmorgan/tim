using Godot;
using System.Linq;

namespace CuriousContraptions;

/// <summary>A list that a finger scrolls, also over its controls. A press by a finger stays with the list until the finger has strayed or
/// lifted. Along the list it scrolls. Any other way it neither scrolls nor presses, unless it landed on a slider, which then follows it.
/// A lift without straying is a tap, and only then does the control where the finger landed get its press, if it still stands there; a tap
/// on a list that still glides only stops it. The arrows of a number field, which step on while they are held, get their press when the
/// finger has rested. A control whose <see cref="Control.MouseBehaviorRecursive"/> is enabled keeps the finger from the start. A mouse,
/// the wheel and the scroll bar are not touched by this.</summary>
public partial class SwipeList : ScrollContainer
{
    /// <summary>How far a finger may stray and still tap: 7 CSS pixels on an upright phone, 11 on a sideways one.</summary>
    private const float TapReach = 24;
    /// <summary>How long a finger rests on an arrow before the arrow is held, in seconds.</summary>
    private const float RestTime = .4f;
    /// <summary>The most that one frame adds to the rest, in seconds.</summary>
    private const float LongestFrame = .1f;

    private enum Finger { Away, Undecided, Scrolls, Ignored }

    private Finger _finger;
    private InputEventMouseButton? _press;
    private Control? _landedOn;
    private SpinBox? _held;
    private float? _rested;
    private bool _gliding, _stoppedGlide, _handingOver;

    private Control Contents => GetChild<Control>(0);

    public override void _Ready()
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        ScrollStarted += () => _gliding = true;
        ScrollEnded += () => _gliding = false;
    }

    /// <summary>Only the topmost control gets the press here, so a finger on a panel over the list is not the list's.</summary>
    public override void _GuiInput(InputEvent @event)
    {
        if (!_handingOver && _press is not null && @event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            _finger = Finger.Undecided;
    }

    public override void _Input(InputEvent @event)
    {
        // The engine reports a finger as a mouse with this device.
        if (_handingOver || @event.Device != InputEvent.DeviceIdEmulation) return;
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                (_press, _landedOn, _held, _rested) = (press, At(Contents, press.Position), null, null);
                (_finger, _stoppedGlide) = (Finger.Away, _gliding);
                Contents.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Disabled;
                break;
            case InputEventMouseMotion when _held is not null:
                // No finger lies still, and the field would take the movement for a drag of its own and stop stepping.
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseMotion motion when _finger != Finger.Away:
                Follow(motion);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } lift:
                Lift(lift);
                break;
        }
    }

    public override void _Process(double delta) => Rest((float)delta);

    /// <summary>Holds an arrow under a finger that has rested, and lets go of it when its field can no longer be set.</summary>
    private void Rest(float delta)
    {
        if (_press is not { } press) return;
        if (_held is { } held)
        {
            var stands = IsInstanceValid(held);
            if (stands && held.IsVisibleInTree() && held.Editable) return;
            // The field has closed or takes no more, for example because the machine runs. Its own timer would step on until the lift.
            if (stands) foreach (var timer in held.GetChildren(true).OfType<Timer>()) timer.Stop();
            (_held, _finger) = (null, Finger.Ignored);
        }
        else if (_finger == Finger.Undecided && !_stoppedGlide && Rested(delta) >= RestTime &&
            _landedOn is SpinBox { Editable: true } arrows && StillThere(press.Position))
        {
            Give(press);
            _held = arrows;
        }
    }

    /// <summary>How long the finger has rested. The first frame after the touch holds time from before it, and in one slow frame the finger
    /// may have moved unseen, so the first counts nothing and every other only a little.</summary>
    private float Rested(float delta)
    {
        _rested = _rested is { } rested ? rested + Mathf.Min(delta, LongestFrame) : 0;
        return _rested.Value;
    }

    private void Follow(InputEventMouseMotion motion)
    {
        if (_finger == Finger.Undecided && _press is { } press)
        {
            var stray = GetGlobalTransformWithCanvas().AffineInverse().BasisXform(motion.Position - press.Position);
            if (stray.Length() >= TapReach)
            {
                _finger = Mathf.Abs(stray.Y) >= Mathf.Abs(stray.X) ? Finger.Scrolls : Finger.Ignored;
                if (_finger == Finger.Ignored && _landedOn is Slider && StillThere(press.Position))
                {
                    Give(press);
                    HandOver(motion);
                }
            }
        }
        if (_finger != Finger.Scrolls) GetViewport().SetInputAsHandled();
    }

    private void Lift(InputEventMouseButton lift)
    {
        if (_press is not { } press) return;
        var mine = _finger != Finger.Away;
        var taps = _finger == Finger.Undecided && !_stoppedGlide && !lift.Canceled && StillThere(press.Position) && Contains(this, lift.Position);
        (_finger, _press, _held) = (Finger.Away, null, null);
        if (mine) HandOver(lift);
        Contents.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Inherited;
        if (taps)
        {
            HandOver(press);
            HandOver(Lifted(press));
        }
        if (mine) GetViewport().SetInputAsHandled();
        _landedOn = null;
    }

    /// <summary>Lets go of the finger, and gives it to the control where it landed until it lifts.</summary>
    private void Give(InputEventMouseButton press)
    {
        HandOver(Lifted(press));
        Contents.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Inherited;
        HandOver(press);
        _finger = Finger.Away;
    }

    /// <summary>Whether the list is still shown with the same control where the finger landed.</summary>
    private bool StillThere(Vector2 at) => IsVisibleInTree() && _landedOn is not null && At(Contents, at) == _landedOn;

    /// <summary>The control that a press there would reach.</summary>
    private static Control? At(Control control, Vector2 at)
    {
        if (!control.Visible || !Contains(control, at)) return null;
        return control.GetChildren(true).OfType<Control>().Reverse().Select(child => At(child, at)).FirstOrDefault(hit => hit is not null) ??
            (control.MouseFilter == MouseFilterEnum.Ignore ? null : control);
    }

    private static bool Contains(Control control, Vector2 at) =>
        new Rect2(Vector2.Zero, control.Size).HasPoint(control.GetGlobalTransformWithCanvas().AffineInverse() * at);

    private static InputEventMouseButton Lifted(InputEventMouseButton press) => new()
    {
        Device = press.Device, ButtonIndex = press.ButtonIndex, Position = press.Position, GlobalPosition = press.GlobalPosition
    };

    /// <summary>Gives the event to the control that is under it now.</summary>
    private void HandOver(InputEvent @event)
    {
        _handingOver = true;
        try { GetViewport().PushInput(@event, true); }
        finally { _handingOver = false; }
    }
}
