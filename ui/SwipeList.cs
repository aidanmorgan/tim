using Godot;
using System.Linq;

namespace CuriousContraptions;

/// <summary>A list that a finger scrolls, also over its controls. A press by a finger stays with the list until the finger has strayed or
/// lifted. Along the list it scrolls. Any other way it neither scrolls nor presses, unless it began on a slider, which then follows it.
/// A lift without straying is a tap, and only then does the control under the finger get its press; a tap on a list that still glides
/// only stops it. A control whose <see cref="Control.MouseBehaviorRecursive"/> is enabled keeps the finger from the start. A mouse, the
/// wheel and the scroll bar are not touched by this.</summary>
public partial class SwipeList : ScrollContainer
{
    /// <summary>How far a finger may stray and still tap: 7 CSS pixels on an upright phone, 11 on a sideways one.</summary>
    private const float TapReach = 24;

    private enum Finger { Away, Undecided, Scrolls, Ignored }

    private Finger _finger;
    private InputEventMouseButton? _press;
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
                (_press, _finger, _stoppedGlide) = (press, Finger.Away, _gliding);
                Contents.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Disabled;
                break;
            case InputEventMouseMotion motion when _finger != Finger.Away:
                Follow(motion);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } lift:
                Lift(lift);
                break;
        }
    }

    private void Follow(InputEventMouseMotion motion)
    {
        if (_finger == Finger.Undecided && _press is { } press)
        {
            var stray = GetGlobalTransformWithCanvas().AffineInverse().BasisXform(motion.Position - press.Position);
            if (stray.Length() >= TapReach)
            {
                _finger = Mathf.Abs(stray.Y) >= Mathf.Abs(stray.X) ? Finger.Scrolls : Finger.Ignored;
                if (_finger == Finger.Ignored && OnSlider(press.Position))
                {
                    HandOver(Lifted(press));
                    Contents.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Inherited;
                    HandOver(press);
                    _finger = Finger.Away;
                    return;
                }
            }
        }
        if (_finger != Finger.Scrolls) GetViewport().SetInputAsHandled();
    }

    private void Lift(InputEventMouseButton lift)
    {
        if (_press is not { } press) return;
        var (mine, taps) = (_finger != Finger.Away, _finger == Finger.Undecided && !_stoppedGlide && !lift.Canceled);
        (_press, _finger) = (null, Finger.Away);
        if (mine) HandOver(lift);
        Contents.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Inherited;
        if (taps)
        {
            HandOver(press);
            HandOver(Lifted(press));
        }
        if (mine) GetViewport().SetInputAsHandled();
    }

    private bool OnSlider(Vector2 at) => Contents.FindChildren("*", nameof(Slider), true, false).OfType<Slider>().Any(slider =>
        slider.IsVisibleInTree() && new Rect2(Vector2.Zero, slider.Size).HasPoint(slider.GetGlobalTransformWithCanvas().AffineInverse() * at));

    private static InputEventMouseButton Lifted(InputEventMouseButton press) => new()
    {
        Device = press.Device, ButtonIndex = press.ButtonIndex, Position = press.Position, GlobalPosition = press.GlobalPosition
    };

    /// <summary>Gives the event to the control that is under it now.</summary>
    private void HandOver(InputEventMouseButton @event)
    {
        _handingOver = true;
        try { GetViewport().PushInput(@event, true); }
        finally { _handingOver = false; }
    }
}
