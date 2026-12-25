using CuriousContraptions.Abstractions;
using System;

namespace CuriousContraptions.Gpu;

/// <summary>
/// Sole browser physical history: seven complete canonical records. Rendered poses have no
/// authoritative tick or velocity; interpolation cannot become a simulation input.
/// </summary>
public sealed class WorkshopPoseHistory : IWorkshopPoseHistory
{
    public const int Capacity = 7;
    public const long DelayNanoseconds = 16_666_667;
    public const long StaleNanoseconds = 50_000_000;
    private readonly Entry[] _entries = new Entry[Capacity];
    private byte _count, _next;
    private sbyte _latest = -1, _terminal = -1;
    private ulong _version, _clockEpoch, _displayEpoch;
    private long _displayWall;
    private PhysicalTime _simulationTime;
    private bool _dirty, _retired, _displayTimingValid;
    private WorkshopSimulationPhase _phase;
    private WorkshopSchedule? _schedule;
    public PresentationQuality Quality { get; private set; } = PresentationQuality.AwaitingHistory;
    public int Count => _count;
    public WorkshopResponse? Latest => _latest < 0 ? null : _entries[_latest].Response;

    private readonly record struct Entry(WorkshopResponse Response, MappedCapture? Mapped);

    public IPoseHistoryPreparation PrepareInstall(WorkshopSchedule schedule, WorkshopResponse seed,
        MappedCapture? mapped, ulong clockEpoch)
    {
        schedule.Validate();
        if (_retired || (_schedule is { } old &&
            (schedule.MasterGeneration != old.MasterGeneration || schedule.MasterNativeOrigin != old.MasterNativeOrigin ||
             schedule.Revision.Value < old.Revision.Value || schedule.World.Epoch.Value <= old.World.Epoch.Value)))
            throw new ArgumentException("Stale or foreign presentation schedule.");
        if (seed.Read.Tick != schedule.World.AnchorTick || !MatchesPlayback(seed.Phase, schedule.World.Playback))
            throw new ArgumentException("Prepared endpoint does not match its projection anchor.");
        var boundary = schedule.World.Playback switch
        {
            WorldPlayback.Running => PresentationBoundary.Run,
            WorldPlayback.Completed => PresentationBoundary.Completed,
            _ => PresentationBoundary.Seed
        };
        return PrepareCore(seed, mapped, boundary, clockEpoch, schedule);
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

    private WorkshopSchedule Schedule => _schedule ?? throw new InvalidOperationException("Presentation schedule is not installed.");
    private uint Substeps => Schedule.Settings.PhysicalStepsPerCommit;
    private PhysicalTime TickTime(SimulationTick tick) => new(checked(tick.Value * Substeps));

    private sealed class Prepared : IPoseHistoryPreparation
    {
        internal readonly WorkshopPoseHistory Owner;
        internal readonly ulong Version, ClockEpoch;
        internal readonly WorkshopResponse Response;
        internal readonly MappedCapture? Mapped;
        internal readonly bool Reseed, ReplaceLatest, Terminal, Publish;
        internal readonly WorkshopSchedule? Installing;
        internal Prepared(WorkshopPoseHistory owner, ulong version, ulong clockEpoch,
            WorkshopResponse response, MappedCapture? mapped, bool reseed, bool replaceLatest, bool terminal, bool publish,
            WorkshopSchedule? installing)
        {
            Owner = owner; Version = version; ClockEpoch = clockEpoch; Response = response;
            Mapped = mapped; Reseed = reseed; ReplaceLatest = replaceLatest; Terminal = terminal;
            Publish = publish; Installing = installing;
        }
    }

    public IPoseHistoryPreparation Prepare(WorkshopResponse response, MappedCapture? mapped, ulong clockEpoch) =>
        PrepareCore(response, mapped, PresentationBoundary.Continuous, clockEpoch, null);

    private Prepared PrepareCore(WorkshopResponse response, MappedCapture? mapped, PresentationBoundary boundary,
        ulong clockEpoch, WorkshopSchedule? installing)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        if (!ClosedSet.IsDefined(boundary) || clockEpoch == 0 || _version == ulong.MaxValue)
            throw new ArgumentException("Invalid presentation ownership.");
        if (response.Read.Capture is not { } capture) throw new ArgumentException("Physical history requires a capture.");
        capture.Validate();
        var schedule = installing ?? Schedule;
        if (!schedule.Owns(response))
            throw new ArgumentException("Read belongs to another installed presentation schedule.");
        if (mapped is { } mapping && (mapping.BrowserInterval.Width < 0 ||
            mapping.BrowserInterval.Width > WorkshopClockMapping.MaximumMappedWidth ||
            mapping.BrowserInterval.Lower < 0 || (mapping.BrowserInterval.Lower + mapping.BrowserInterval.Upper) / 2 > long.MaxValue))
            throw new ArgumentException("Invalid mapped capture interval.");
        var reseed = boundary is PresentationBoundary.Seed or PresentationBoundary.Run or PresentationBoundary.Completed;
        var replace = false;
        ValidateHistoryContinuity(response, boundary, clockEpoch, ref mapped, ref reseed, ref replace);
        var repeated = installing is null && Latest is { } latest && latest.Phase == response.Phase &&
            latest.Read.Epoch == response.Read.Epoch && latest.Read.Tick == response.Read.Tick;
        var terminal = installing is not null || (repeated && _terminal == _latest);
        var publish = !repeated || Latest!.Value.Read.Revision != response.Read.Revision || Latest.Value.Result != response.Result;
        return new Prepared(this, _version, clockEpoch, response, mapped, reseed, replace, terminal, publish, installing);
    }

    private void ValidateHistoryContinuity(WorkshopResponse response, PresentationBoundary boundary, ulong clockEpoch,
        ref MappedCapture? mapped, ref bool reseed, ref bool replace)
    {
        if (_latest >= 0)
        {
            var previous = _entries[_latest];
            if (response.Session != previous.Response.Session || response.Read.Epoch.Value < previous.Response.Read.Epoch.Value)
                throw new ArgumentException("History belongs to another or retired session.");
            if (response.Read.Epoch != previous.Response.Read.Epoch) reseed = true;
            var repeated = response.Read.Epoch == previous.Response.Read.Epoch && response.Read.Tick == previous.Response.Read.Tick;
            if (repeated && boundary is PresentationBoundary.Continuous or PresentationBoundary.Completed)
            {
                if (!SameTimedEndpoint(response.Read, previous.Response.Read))
                    throw new ArgumentException("A repeated physical endpoint cannot be restamped or changed.");
                if (_clockEpoch == clockEpoch) mapped = previous.Mapped;
            }
            if (!reseed)
            {
                if (response.Read.Tick.Value < previous.Response.Read.Tick.Value ||
                    response.Read.Revision.Value < previous.Response.Read.Revision.Value ||
                    response.Read.PhysicalRevision.Value < previous.Response.Read.PhysicalRevision.Value ||
                    response.Lost.Nanoseconds < previous.Response.Lost.Nanoseconds)
                    throw new ArgumentException("Physical history cannot regress.");
                if (response.Read.Bodies.Count != previous.Response.Read.Bodies.Count)
                    throw new ArgumentException("Body population change requires a committed discontinuity.");
                for (var bodyIndex = 0; bodyIndex < response.Read.Bodies.Count; bodyIndex++)
                    if (response.Read.Bodies[bodyIndex].Body.Id != previous.Response.Read.Bodies[bodyIndex].Body.Id)
                        throw new ArgumentException("Body identity change requires a committed discontinuity.");
                replace = repeated;
            }
        }
    }

    public void Commit(IPoseHistoryPreparation candidate)
    {
        if (candidate is not Prepared prepared || !ReferenceEquals(prepared.Owner, this) || prepared.Version != _version || _retired)
            throw new InvalidOperationException("Prepared history no longer owns this recipient.");
        // Schedule and its matching seed cross one stamped, synchronous commit boundary.
        if (prepared.Installing is { } installed) _schedule = installed;
        if (prepared.Reseed)
        {
            Array.Clear(_entries); _count = _next = 0; _latest = _terminal = -1;
            _simulationTime = TickTime(prepared.Response.Read.Tick);
        }
        if (_clockEpoch != prepared.ClockEpoch)
        {
            // The clock that mapped the held captures is gone. Their poses are as good as before.
            for (var i = 0; i < Capacity; i++) _entries[i] = _entries[i] with { Mapped = null };
            _displayTimingValid = false; _displayEpoch = 0;
        }
        int index = prepared.ReplaceLatest && _latest >= 0 ? _latest : _next;
        if (_terminal == index) _terminal = -1;
        _entries[index] = new(prepared.Response, prepared.Mapped);
        if (!prepared.ReplaceLatest)
        {
            _next = checked((byte)((index + 1) % Capacity));
            _count = checked((byte)Math.Min(_count + 1, Capacity));
        }
        _latest = checked((sbyte)index);
        if (prepared.Terminal) _terminal = checked((sbyte)index);
        _clockEpoch = prepared.ClockEpoch; _phase = prepared.Response.Phase;
        _version++; _dirty |= prepared.Publish;
    }

    public bool TryTakeLatest(out WorkshopResponse response)
    {
        if (!_dirty || _latest < 0) { response = default; return false; }
        response = _entries[_latest].Response; _dirty = false; return true;
    }

    public bool TryPresent(MonotonicNanoseconds now, MasterTimeNanoseconds selectedMaster, IClockMapping clock, out WorkshopPresentationSample sample)
    {
        var selected = TrySelect(now, selectedMaster, clock, out sample, out var before, out var after);
        var latest = _latest < 0 ? (Entry?)null : _entries[_latest];
        sample = sample with
        {
            DisplayWall = selected ? sample.DisplayWall : _displayTimingValid ? new(_displayWall) : null,
            SimulationTime = new(_simulationTime), Quality = Quality,
            Evidence = new(now, _clockEpoch, _displayEpoch, latest?.Response.Read.Epoch ?? default,
                Endpoint(latest), Endpoint(before), Endpoint(after))
        };
        return selected;
    }

    private static PresentationEndpoint? Endpoint(Entry? entry) => entry is { } value &&
        value.Response.Read.Capture is { } capture ? new(value.Response.Read.Tick, capture, value.Mapped) : null;

    private bool TrySelect(MonotonicNanoseconds now, MasterTimeNanoseconds selectedMaster, IClockMapping clock,
        out WorkshopPresentationSample sample, out Entry? selectedBefore, out Entry? selectedAfter)
    {
        sample = default; selectedBefore = selectedAfter = null;
        if (_retired) { Quality = PresentationQuality.Retired; return false; }
        clock.Observe(now);
        if (_phase == WorkshopSimulationPhase.Faulted)
        { Quality = PresentationQuality.Faulted; _terminal = -1; return false; }
        if (_terminal >= 0)
        {
            var entry = _entries[_terminal];
            var endpoint = entry.Response.Read;
            if (_clockEpoch != clock.DisplayEpoch)
            {
                var mappedNow = clock.TryMap(endpoint.Capture!.Value, now, out var remapped) ? remapped : (MappedCapture?)null;
                entry = entry with { Mapped = mappedNow };
            }
            var wall = entry.Mapped is { } mapped ? new MonotonicNanoseconds(Math.Max(_displayWall, mapped.BrowserInterval.Midpoint)) : (MonotonicNanoseconds?)null;
            _terminal = -1;
            selectedBefore = selectedAfter = entry;
            _displayTimingValid = wall is not null;
            _displayEpoch = _displayTimingValid ? clock.DisplayEpoch : 0;
            _simulationTime = TickTime(endpoint.Tick);
            Quality = PresentationQuality.Terminal;
            if (wall is { } mappedWall) _displayWall = mappedWall.Value;
            sample = new(Pose(endpoint), wall, new(_simulationTime), Quality, Captures: endpoint.Captures, FeedbackCapture: endpoint.Capture, Activations: endpoint.Activations, Timers: endpoint.Timers, IntegrityObservers: endpoint.IntegrityObservers,
                Presentation: endpoint.Presentation);
            return true;
        }
        if (_phase != WorkshopSimulationPhase.Running) return false;
        selectedMaster.Validate();
        var requestedMaster = selectedMaster.Value - DelayNanoseconds;
        if (requestedMaster < Schedule.World.AnchorMaster.Value)
        { Quality = PresentationQuality.AwaitingHistory; return false; }
        var newest = _entries[_latest].Response;
        var requestedTime = Schedule.World.ShownTime(Schedule.Settings, newest.Read.Tick, newest.Lost,
            PhysicalTime.FromNanoseconds(requestedMaster));
        // A run that has just lost time is due a little less than it has already shown: that stays.
        if (requestedTime < _simulationTime) requestedTime = _simulationTime;
        // A page that draws seldom may hold later ticks only: it shows the first of them.
        var oldest = TickTime(_entries[(_next + Capacity - _count) % Capacity].Response.Read.Tick);
        if (requestedTime < oldest) requestedTime = oldest;
        var (first, last) = Bracket(requestedTime);
        // While the page is busy the worker sends it only the newest read. The motion between two reads that are further apart than a
        // tick is not known here, so the later one is shown.
        if (last.Response.Read.Tick.Value > first.Response.Read.Tick.Value + 1) (first, requestedTime) = (last, TickTime(last.Response.Read.Tick));
        if (!TrySampleWorld(first.Response.Read, last.Response.Read, requestedTime, Substeps, out var body))
        { Quality = PresentationQuality.AwaitingHistory; return false; }
        selectedBefore = first; selectedAfter = last;
        _simulationTime = requestedTime;
        _displayTimingValid = first.Mapped is not null && last.Mapped is not null;
        _displayEpoch = _displayTimingValid ? _clockEpoch : 0;
        if (first.Mapped is { } from && last.Mapped is { } to)
        {
            var (a, b) = (from.BrowserInterval.Midpoint, to.BrowserInterval.Midpoint);
            var fraction = first.Response.Read.Tick == last.Response.Read.Tick ? 0f :
                requestedTime.SecondsSince(TickTime(first.Response.Read.Tick)) /
                TickTime(last.Response.Read.Tick).SecondsSince(TickTime(first.Response.Read.Tick));
            // The captures are mapped with an error, so their order may differ a little from the order of the ticks. This time is only
            // reported; the ticks decide what is shown.
            _displayWall = Math.Max(_displayWall, checked(a + (long)((b - a) * fraction)));
        }
        Quality = !clock.IsQualified ? PresentationQuality.ClockInvalid :
            LatestAge(now) > StaleNanoseconds ? PresentationQuality.Stale : PresentationQuality.Interpolated;
        sample = new(body, _displayTimingValid ? new MonotonicNanoseconds(_displayWall) : null, new(requestedTime), Quality, Captures: first.Response.Read.Captures,
            FeedbackCapture: first.Response.Read.Capture, Activations: first.Response.Read.Activations, Timers: first.Response.Read.Timers, IntegrityObservers: first.Response.Read.IntegrityObservers,
            Presentation: first.Response.Read.Presentation, Following: last.Response.Read.Presentation,
            Part: first.Response.Read.Tick == last.Response.Read.Tick ? 0f :
                requestedTime.SecondsSince(TickTime(first.Response.Read.Tick)) /
                TickTime(last.Response.Read.Tick).SecondsSince(TickTime(first.Response.Read.Tick)));
        return true;
    }

    /// <summary>The held records on both sides of a time that lies between the oldest and the newest of them.</summary>
    private (Entry Before, Entry After) Bracket(PhysicalTime requestedTime)
    {
        Entry before = default, after = default;
        for (var age = 0; age < _count; age++)
        {
            var item = _entries[(_latest + Capacity - age) % Capacity];
            var time = TickTime(item.Response.Read.Tick);
            if (time >= requestedTime) after = item;
            if (time <= requestedTime) { before = item; break; }
        }
        return (before, after);
    }

    public long LatestAge(MonotonicNanoseconds now)
    {
        if (_latest < 0 || _entries[_latest].Mapped is not { } mapped) return long.MaxValue;
        var age = (Int128)now.Value - mapped.BrowserInterval.Lower;
        return age > long.MaxValue ? long.MaxValue : (long)Int128.Max(0, age);
    }

    private static PresentedBodySet Pose(WorkshopRead read)
    {
        // Exactly the committed population (Story 9R.5b: no presentation body capacity).
        var poses = new PresentedBody[read.Bodies.Count];
        for (var i = 0; i < read.Bodies.Count; i++)
        {
            var value = read.Bodies[i];
            poses[i] = new(value.Body.Id, value.Body.Cell, value.Body.Local, value.Rotation);
        }
        return new(poses);
    }

    public static bool TrySampleWorld(WorkshopRead from, WorkshopRead to, PhysicalTime requestedTime, uint substeps, out PresentedBodySet poses)
    {
        if (substeps is not (2 or 4 or 8) ||
            requestedTime < new PhysicalTime(checked(from.Tick.Value * substeps)) ||
            requestedTime > new PhysicalTime(checked(to.Tick.Value * substeps)) ||
            from.Epoch != to.Epoch || from.Bodies.Count != to.Bodies.Count)
            throw new ArgumentException("Invalid committed motion selection.");
        for (var i = 0; i < from.Bodies.Count; i++)
            if (from.Bodies[i].Body.Id != to.Bodies[i].Body.Id)
                throw new ArgumentException("Motion body identity changed.");
        if (requestedTime == new PhysicalTime(checked(from.Tick.Value * substeps))) { poses = Pose(from); return true; }
        if (requestedTime == new PhysicalTime(checked(to.Tick.Value * substeps))) { poses = Pose(to); return true; }
        poses = default;
        if (to.Tick.Value != from.Tick.Value + 1) return false;
        if (from.Bodies.Count == 0) return true;
        if (to.Motion is not { } motion) return false;
        var values = new PresentedBody[to.Bodies.Count];
        for (var i = 0; i < to.Bodies.Count; i++)
            if (!motion.TrySample(to.Bodies[i].Body.Id, requestedTime, out values[i]))
                return false;
        poses = new(values); return true;
    }
    internal static bool SameTimedEndpoint(WorkshopRead current, WorkshopRead previous) =>
        current.Capture == previous.Capture && WorkshopRead.SamePhysicalContent(current, previous);

    public void Retire()
    {
        Array.Clear(_entries); _count = _next = 0; _latest = _terminal = -1; _dirty = false; _retired = true;
        Quality = PresentationQuality.Retired;
    }
}
