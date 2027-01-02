using Godot;
using System.Linq;

namespace CuriousContraptions;

/// <summary>A list that a finger scrolls, also over its controls. A press by a finger stays with the list until the finger has strayed or
/// lifted. Along the list it scrolls. Any other way it neither scrolls nor presses, unless it landed on a slider, which then follows it.
/// A lift without straying is a tap, and only then does the control where the finger landed get its press, if it still stands there; a tap
/// on a list that still glides only stops it. A <see cref="StepButton"/> hears at once that the finger rests on it, and once it has stepped
/// the finger is its own until the lift. A control whose <see cref="Control.MouseBehaviorRecursive"/> is enabled keeps the finger from the
/// start. A mouse, the wheel and the scroll bar are not touched by this.</summary>
public partial class SwipeList : ScrollContainer
{
    /// <summary>How far a finger may stray and still tap: 7 CSS pixels on an upright phone, 11 on a sideways one.</summary>
    private const float TapReach = 24;

    private enum Finger { Away, Undecided, Scrolls, Ignored }

    private Finger _finger;
    private InputEventMouseButton? _press;
    private Control? _landedOn;
    private bool _gliding, _stoppedGlide, _handingOver;

    private Control Contents => GetChild<Control>(0);
    /// <summary>The step button where the finger landed, while it exists.</summary>
    private StepButton? Steps => _landedOn is StepButton button && IsInstanceValid(button) ? button : null;
    /// <summary>The finger is on this list, and it has neither strayed nor stepped a number.</summary>
    private bool MayTap => _finger == Finger.Undecided && Steps is not { HasStepped: true };

    public override void _Ready()
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        ScrollStarted += () => _gliding = true;
        ScrollEnded += () => _gliding = false;
    }

    /// <summary>Only the topmost control gets the press here, so a finger on a panel over the list is not the list's.</summary>
    public override void _GuiInput(InputEvent @event)
    {
        if (_handingOver || _press is null || @event is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) return;
        _finger = Finger.Undecided;
        Steps?.Hold();
        if (_stoppedGlide) Steps?.Release(); // The finger only stops the list.
    }

    public override void _Input(InputEvent @event)
    {
        // The engine reports a finger as a mouse with this device.
        if (_handingOver || @event.Device != InputEvent.DeviceIdEmulation) return;
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                (_press, _landedOn) = (press, At(Contents, press.Position));
                (_finger, _stoppedGlide) = (Finger.Away, _gliding);
                Contents.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Disabled;
                break;
            case InputEventMouseMotion motion when _finger != Finger.Away:
                Follow(motion);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } lift:
                Lift(lift);
                break;
            default: break; // No other event is part of a swipe.
        }
    }

    private void Follow(InputEventMouseMotion motion)
    {
        if (MayTap && _press is { } press)
        {
            var stray = GetGlobalTransformWithCanvas().AffineInverse().BasisXform(motion.Position - press.Position);
            if (stray.Length() >= TapReach)
            {
                _finger = Mathf.Abs(stray.Y) >= Mathf.Abs(stray.X) ? Finger.Scrolls : Finger.Ignored;
                Steps?.Release();
                if (_finger == Finger.Ignored && _landedOn is Slider && StillThere(press.Position))
                {
                    // The slider has the finger from here until it lifts.
                    using var lifted = Lifted(press);
                    HandOver(lifted);
                    Contents.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Inherited;
                    HandOver(press);
                    _finger = Finger.Away;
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
        var taps = MayTap && !_stoppedGlide && !lift.Canceled && StillThere(press.Position) && Contains(this, lift.Position);
        Steps?.Release();
        (_finger, _press) = (Finger.Away, null);
        if (mine) HandOver(lift);
        Contents.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Inherited;
        if (taps)
        {
            HandOver(press);
            using var lifted = Lifted(press); // Made after the press was handed over: reading the press here holds it until then.
            HandOver(lifted);
        }
        if (mine) GetViewport().SetInputAsHandled();
        _landedOn = null;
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

    internal static bool Contains(Control control, Vector2 at) =>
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
