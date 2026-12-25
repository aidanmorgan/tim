using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using System;

namespace CuriousContraptions;

/// <summary>Decides when the page says that a run is slow. It compares the ticks that arrive with the wall time that they take, second
/// by second, and changes its mind only after several seconds in a row that agree, so that the line does not flicker.</summary>
internal sealed class WorkshopSpeedWatch
{
    private const long Second = 1_000_000_000;
    // A frame of the slowest device can take over a second. A longer gap than this is a hidden tab or a device that slept.
    private const long LongestFrame = 5 * Second;
    private const int SecondsThatAgree = 3;
    // Between the two the line stays as it is.
    private const int SlowBelowPercent = 80, FullFromPercent = 90;
    private MonotonicNanoseconds _seen, _since;
    private SimulationTick? _from;
    private int _agreed;
    public bool Slow { get; private set; }

    /// <summary>One look at the run. Only a stretch in which it ran and the page looked on counts: any other phase, a run that began
    /// again, and a long time without a look (a hidden tab, a device that slept) start afresh.</summary>
    public bool Observe(WorkshopSimulationPhase phase, SimulationTick tick, PulseRate rate, MonotonicNanoseconds now)
    {
        if (phase != WorkshopSimulationPhase.Running || _from is not { } from || tick.Value < from.Value ||
            now.Value - _seen.Value >= LongestFrame)
        {
            (Slow, _agreed) = (false, 0);
            _from = phase == WorkshopSimulationPhase.Running ? tick : null;
            _seen = _since = now;
            return Slow;
        }
        _seen = now;
        var elapsed = now.Value - _since.Value;
        if (elapsed < Second) return Slow;
        var percent = (Int128)(tick.Value - from.Value) * rate.Denominator * Second * 100 / ((Int128)elapsed * rate.Numerator);
        var changes = Slow ? percent >= FullFromPercent : percent < SlowBelowPercent;
        _agreed = changes ? _agreed + 1 : 0;
        if (_agreed == SecondsThatAgree) (Slow, _agreed) = (!Slow, 0);
        (_from, _since) = (tick, now);
        return Slow;
    }
}
