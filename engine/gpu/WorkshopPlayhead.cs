using System;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>The page's own place in the run, in ticks (ENGINE-ONE-TICK). Ticks arrive in uneven groups; the playhead follows them a little
/// behind, evenly, at the speed at which the machine really runs. The time between the page's own frames is the only time in it.</summary>
public sealed class WorkshopPlayhead
{
    /// <summary>The span over which the machine's speed is measured.</summary>
    private const float SpeedSeconds = .5f;
    private const int SpeedArrivals = 4;
    /// <summary>A wait this many times longer than the next longest is a stall, not the machine's speed.</summary>
    private const float StallRatio = 3f;
    /// <summary>How slowly a wait that no longer occurs is forgotten.</summary>
    private const float ForgetSeconds = 2f;
    /// <summary>The largest distance aimed at, and the one at which the playhead jumps.</summary>
    private const float MostWaitSeconds = .1f, JumpSeconds = .2f;
    /// <summary>How much faster or slower the playhead goes to correct its distance: too little to see.</summary>
    private const float Correction = .1f;
    /// <summary>The longest time in which the last ticks are shown once no more will come: a press on Pause is seen to work.</summary>
    private const float EndSeconds = .3f;

    private readonly record struct Arrival(float Waited, ulong Ticks);
    private readonly Queue<Arrival> _arrivals = new();
    private float _rate;
    private ulong _newest, _tick;
    private float _part, _sinceArrival, _wait, _endRate;
    private bool _arrived, _moving, _ending;

    /// <summary>The tick that the playhead has reached, and the part of the way from there to the next one, below 1.</summary>
    public (ulong Tick, float Part) Place => (_tick, _part);
    /// <summary>The newest tick that the playhead knows of.</summary>
    public SimulationTick Newest => new(_newest);
    /// <summary>No tick is left to be shown.</summary>
    public bool AtEnd => _ending && _tick == _newest;
    /// <summary>The machine's speed as a part of real time, or nothing while only one arrival is known.</summary>
    public float? Speed { get; private set; }

    /// <summary>Stands on a tick: a new world, a Resume, or the tick at which a machine stands.</summary>
    public void Stand(SimulationTick tick, PulseRate rate)
    {
        rate.Validate();
        _rate = (float)rate.Numerator / rate.Denominator;
        _newest = _tick = tick.Value;
        _part = _sinceArrival = _wait = _endRate = 0f;
        _arrived = _moving = _ending = false;
        _arrivals.Clear();
        Speed = null;
    }

    /// <summary>No tick comes after this one. The playhead goes on to it and stands there.</summary>
    public void EndAt(SimulationTick tick)
    {
        _newest = Math.Max(_newest, tick.Value);
        _ending = true;
        // At the machine's own speed, or as much faster as the last ticks of a slow machine need.
        _endRate = MathF.Max(_endRate, MathF.Max(_rate * (Speed ?? 1f), Behind / EndSeconds));
    }

    /// <summary>One frame of the page, this long after the one before it, with the newest tick that has arrived.</summary>
    public void Advance(float seconds, SimulationTick newest)
    {
        if (!float.IsFinite(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (_ending) { Move(seconds * _endRate); return; }
        Observe(seconds, newest.Value);
        var speed = Speed ?? 0f;
        var aim = Aim(speed);
        if (!_moving)
        {
            if (Speed is null || Behind < aim) return;
            _moving = true;
        }
        var step = seconds * _rate * speed;
        Move(step * (1f + Correction * Math.Clamp(Behind - step - aim, -1f, 1f)));
        if (Behind > JumpSeconds * _rate) JumpBehind(aim);
    }

    /// <summary>The ring no longer holds the place of the playhead: it goes to the distance aimed at, behind the newest tick.</summary>
    public void Skip() => JumpBehind(Aim(Speed ?? 0f));

    private float Aim(float speed) => Math.Clamp(speed * _wait * _rate + .5f, 1f, MostWaitSeconds * _rate);
    private float Behind => _newest - _tick - _part;

    private void Observe(float seconds, ulong newest)
    {
        _sinceArrival += seconds;
        // An older number is no news: the tick of a Step comes with its answer and is not in the ring.
        if (newest > _newest)
        {
            // The time to the first tick is the machine's start, not its speed.
            if (_arrived) Count(new(_sinceArrival, newest - _newest));
            _arrived = true;
            _newest = newest;
            _sinceArrival = 0f;
        }
        if (!_arrived) return;
        var longest = _sinceArrival;
        foreach (var arrival in _arrivals) longest = MathF.Max(longest, arrival.Waited);
        _wait = longest >= _wait ? MathF.Max(longest, seconds)
            : _wait + (longest - _wait) * (1f - MathF.Exp(-seconds / ForgetSeconds));
        // No more than the largest distance aimed at needs. Else a page that was hidden for a minute keeps that distance for many seconds.
        _wait = MathF.Min(_wait, MostWaitSeconds / (Speed ?? 1f));
    }

    private void Count(Arrival arrival)
    {
        _arrivals.Enqueue(arrival);
        var span = 0f;
        foreach (var counted in _arrivals) span += counted.Waited;
        while (_arrivals.Count > SpeedArrivals && span - _arrivals.Peek().Waited >= SpeedSeconds) span -= _arrivals.Dequeue().Waited;

        Arrival longest = default;
        var next = 0f;
        ulong ticks = 0;
        foreach (var counted in _arrivals)
        {
            ticks += counted.Ticks;
            if (counted.Waited > longest.Waited) (next, longest) = (longest.Waited, counted);
            else next = MathF.Max(next, counted.Waited);
        }
        if (_arrivals.Count > 1 && longest.Waited > StallRatio * next) (span, ticks) = (span - longest.Waited, ticks - longest.Ticks);
        Speed = span > 0f ? MathF.Min(1f, ticks / (span * _rate)) : Speed;
    }

    /// <summary>Never past the newest tick: nothing is drawn that was not computed.</summary>
    private void Move(float ticks)
    {
        var part = _part + ticks;
        var whole = MathF.Floor(part);
        if (whole >= _newest - _tick) { _tick = _newest; _part = 0f; return; }
        _tick += (ulong)whole;
        _part = part - whole;
    }

    private void JumpBehind(float distance)
    {
        if (Behind <= distance) return;
        var whole = MathF.Ceiling(distance);
        (_tick, _part) = (_newest - (ulong)whole, whole - distance);
    }
}
