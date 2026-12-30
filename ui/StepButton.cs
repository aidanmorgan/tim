using Godot;
using System;

namespace CuriousContraptions;

/// <summary>− or + beside a number. Pressed and let go it steps once. Held it steps on, until it is let go, can no longer be pressed or
/// leaves the page. A mouse and a key hold it as any button; for a finger on a list the list says when.</summary>
public partial class StepButton : WorkshopButton
{
    /// <summary>How long the button is held before it steps on, in seconds.</summary>
    private const float RestTime = .4f;
    /// <summary>The time from one step to the next, in seconds.</summary>
    private const float StepTime = .1f;
    /// <summary>The most that one frame adds to the time, in seconds.</summary>
    private const float LongestFrame = .1f;

    private float? _rested;

    public event Action? Stepped;
    /// <summary>The hold or the single press is over.</summary>
    public event Action? LetGo;

    public bool Held { get; private set; }
    /// <summary>Whether the present hold, or else the last one, has stepped.</summary>
    public bool HasStepped { get; private set; }

    public StepButton()
    {
        ButtonDown += Hold;
        ButtonUp += Release;
        TreeExiting += Drop;
        Pressed += () =>
        {
            if (HasStepped) return;
            Stepped?.Invoke();
            LetGo?.Invoke();
        };
    }

    public void Hold() => (Held, HasStepped, _rested) = (true, false, null);

    public void Release()
    {
        if (!Held) return;
        Held = false;
        LetGo?.Invoke();
    }

    /// <summary>Stops the hold without a word.</summary>
    public void Drop() => Held = false;

    public override void _Process(double delta) => Rest((float)delta);

    private void Rest(float delta)
    {
        if (!Held) return;
        if (Disabled || !IsVisibleInTree()) { Release(); return; }
        // The first frame holds time from before the touch, and in one slow frame the finger may have moved unseen, so the first counts
        // nothing and every other only a little.
        _rested = _rested is { } rested ? rested + Mathf.Min(delta, LongestFrame) : 0;
        if (_rested < RestTime) return;
        _rested -= StepTime;
        HasStepped = true;
        Stepped?.Invoke();
    }
}
