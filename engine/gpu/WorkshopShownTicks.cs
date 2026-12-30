using System;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>What the page shows (ENGINE-ONE-TICK): its own place in the run, and the two committed ticks around it, from which everything
/// of a frame is taken. The place moves only by the time between the page's own frames; a rendered pose never flows back.</summary>
public sealed class WorkshopShownTicks : IWorkshopShownTicks
{
    /// <summary>A place whose tick was overwritten while it was being read moves forward and is read again, at most this often a frame.</summary>
    private const int Attempts = 3;
    private readonly WorkshopPlayhead _playhead = new();
    private WorkshopSchedule? _schedule;
    private WorkshopResponse? _earlier, _later;
    /// <summary>The answer or message at which the machine stands, or will stand once the ticks before it are shown.</summary>
    private WorkshopResponse? _end;
    private bool _untaken, _undrawn;

    public WorkshopResponse? Reached => _end is not null && _playhead.AtEnd ? _end : _earlier;

    /// <summary>An installation: the picture stands on its endpoint at once. Only the end of a Run, a Pause and a Step lie ahead of the
    /// picture: it goes on to them.</summary>
    public void Install(WorkshopSchedule schedule, WorkshopResponse endpoint)
    {
        schedule.Validate();
        if (endpoint.Read.Tick != schedule.World.AnchorTick || !MatchesPlayback(endpoint.Phase, schedule.World.Playback))
            throw new ArgumentException("Prepared endpoint does not match its projection anchor.");
        var ahead = schedule.World.Playback is WorldPlayback.Paused or WorldPlayback.Completed &&
            _earlier is { } shown && shown.Read.Epoch == endpoint.Read.Epoch && _playhead.Place.Tick < endpoint.Read.Tick.Value;
        _schedule = schedule;
        if (ahead) { EndAt(endpoint); return; }
        _playhead.Stand(endpoint.Read.Tick, schedule.Settings.SimulationRate);
        _earlier = _later = endpoint;
        _end = null;
        if (schedule.World.Playback != WorldPlayback.Running) EndAt(endpoint);
        _untaken = _undrawn = true;
    }

    public void EndAt(WorkshopResponse message)
    {
        _untaken |= _end is not { } end || end.Phase != message.Phase || end.Result != message.Result || end.Read.Revision != message.Read.Revision;
        _end = message;
        _playhead.EndAt(message.Read.Tick);
    }

    public bool TryTake(out WorkshopResponse response)
    {
        if (!_untaken || Reached is not { } reached) { response = default; return false; }
        (_untaken, response) = (false, reached);
        return true;
    }

    public bool TryPresent(float seconds, ITickSource ticks, out WorkshopPresentationSample sample)
    {
        sample = default;
        if (_schedule is not { } schedule || _earlier is not { } standing) return false;
        var world = standing.Read.Epoch;
        var before = _playhead.Place;
        var wasAtEnd = _playhead.AtEnd;
        _playhead.Advance(seconds, _end?.Read.Tick ?? ticks.Newest(world) ?? _playhead.Newest);
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var (tick, part) = _playhead.Place;
            // The later tick is read first: it moves the page's place in the Run, so of the earlier one only the states are read. In an
            // earlier frame that one may have been the later: then the page has it already.
            var held = Held(_earlier, tick) ?? Held(_later, tick) ?? Held(_end, tick);
            var later = part == 0f ? null : Held(_later, tick + 1) ?? Held(_end, tick + 1) ?? ticks.Read(world, new(tick + 1), TickContent.Whole);
            _later = later ?? _later;
            if ((part == 0f || later is not null) && (held ?? ticks.Read(world, new(tick), TickContent.States)) is { } earlier)
            {
                _untaken |= earlier.Read.Tick != standing.Read.Tick || _playhead.AtEnd && !wasAtEnd;
                _earlier = earlier;
                // Nothing is drawn again for a place that is drawn already.
                if (!_undrawn && _playhead.Place == before) return false;
                _undrawn = false;
                sample = Sample(earlier.Read, (later ?? earlier).Read, part, schedule.Settings.PhysicalStepsPerCommit);
                return true;
            }
            _playhead.Skip();
        }
        return false;
    }

    private static WorkshopResponse? Held(WorkshopResponse? response, ulong tick) => response?.Read.Tick.Value == tick ? response : null;

    private static WorkshopPresentationSample Sample(WorkshopRead earlier, WorkshopRead later, float part, uint steps)
    {
        var place = part * steps;
        var step = MathF.Floor(place);
        // A phase is counted from the nearer step.
        if (place - step >= .5f) step++;
        var moment = new PhysicalTime(checked(earlier.Tick.Value * steps + (ulong)step), (place - step) * PhysicalTime.UnitsPerOrdinal);
        return new(earlier.Epoch, Bodies(earlier, later, moment, part), moment, earlier.Captures, earlier.Activations, earlier.Timers,
            earlier.IntegrityObservers, earlier.Presentation, later.Presentation, part);
    }

    /// <summary>The bodies at a moment between two neighbouring ticks, by the motion that the later one carries.</summary>
    private static PresentedBodySet Bodies(WorkshopRead earlier, WorkshopRead later, PhysicalTime moment, float part)
    {
        var poses = new PresentedBody[earlier.Bodies.Count];
        if (part == 0f || poses.Length == 0)
        {
            for (var i = 0; i < poses.Length; i++)
            {
                var value = earlier.Bodies[i];
                poses[i] = new(value.Body.Id, value.Body.Cell, value.Body.Local, value.Rotation);
            }
            return new(poses);
        }
        var motion = later.Motion ?? throw new ArgumentException("A tick of a run carries the motion that led to it.");
        for (var i = 0; i < poses.Length; i++)
            if (!motion.TrySample(i, earlier.Bodies[i].Body.Id, moment, out poses[i]))
                throw new ArgumentException("The motion of a tick covers every body and moment of it.");
        return new(poses);
    }

    public static bool MatchesPlayback(WorkshopSimulationPhase phase, WorldPlayback playback) => playback switch
    {
        WorldPlayback.Building => phase == WorkshopSimulationPhase.Building,
        WorldPlayback.Running => phase == WorkshopSimulationPhase.Running,
        WorldPlayback.Paused => phase == WorkshopSimulationPhase.Paused,
        WorldPlayback.Completed => phase == WorkshopSimulationPhase.Completed,
        WorldPlayback.Faulted => phase == WorkshopSimulationPhase.Faulted,
        _ => false
    };
}
