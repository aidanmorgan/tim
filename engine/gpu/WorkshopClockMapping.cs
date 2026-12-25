using System;
using System.Collections.Immutable;
using System.Buffers.Binary;

namespace CuriousContraptions.Gpu;

[Flags]
internal enum ClockBookkeepingFlags : byte { None = 0, Pending = 1 }

/// <summary>
/// Browser-owned mapping of one native worker origin. External-clock arithmetic is integral.
/// Live payload: eight 24-byte slots plus 104-byte aligned owner fields = 296 bytes. Array/object
/// headers are additional resident memory. Raw diagnostic observations are returned, not retained.
/// </summary>
public sealed class WorkshopClockMapping : IClockMapping
{
    public const long StartupSpacing = 10_000_000;
    public const long RefreshSpacing = 250_000_000;
    public const long ProbeLifetime = 250_000_000;
    public const long MappingLifetime = 500_000_000;
    /// <summary>The widest interval a requester may map master time to. The picture is drawn at the lower end, so it is late by
    /// at most this much and never early. <see cref="WorkshopPoseHistory.Capacity"/> poses at the fastest cadence, 240 Hz, reach
    /// 25 ms back; the picture's own delay (<see cref="WorkshopPoseHistory.DelayNanoseconds"/>) takes 16.7 ms of them, and this
    /// fits in the 8.3 ms that are left.</summary>
    public const long MaximumMappedWidth = 8_000_000;
    public const int ProbeCapacity = 8;
    /// <summary>What two retained intervals can span: two exchanges as long as a probe lives, each with the endpoint and the
    /// derivation uncertainty of both its ends, and the 500 ppm drift of <see cref="ProbeCapacity"/> - 1 refreshes.</summary>
    public const long MaximumOffsetSpan = 2 * (ProbeLifetime + 4 * (long)TimestampUncertainty.Maximum +
        2 * WorkshopClockDerivation.MaximumUncertaintyNanoseconds) + 2 * (ProbeCapacity - 1) * (RefreshSpacing / 2_000);
    /// <summary>Eight 24-byte slots plus 104-byte aligned owner fields.</summary>
    public const int BookkeepingBytes = 296;
    public const long RecoveryLifetime = RefreshSpacing;
    public const int RecoveryProbeLimit = ProbeCapacity;
    private readonly WorkshopClockPeer _peer;
    private readonly ClockSlot[] _slots = new ClockSlot[ProbeCapacity];
    private long _anchor;
    private ulong _sequence;
    private long _lastRequester, _lastSent, _recoveryStarted;
    private long _renewalLapseAge;
    /// <summary>What master time is ahead of the requester's own clock, at least; empty until something has proved a bound. What the
    /// master stamps was sent before it is received, so everything received proves one, and the largest is nearest. It is kept until
    /// an exchange disproves it.</summary>
    private long? _ahead;
    // One budget for both bounded episodes (R3-F1): probes sent in the current recovery or renewal, at most
    // RecoveryProbeLimit, within RecoveryLifetime of _recoveryStarted.
    private byte _recoverySends;
    private ClockDerivationEpoch? _derivation;
    private byte _count, _next;
    private ClockBookkeepingFlags _flags;
    public ClockMappingState State { get; private set; } = ClockMappingState.Calibrating;
    public ulong DisplayEpoch { get; private set; } = 1;
    public RuntimeSessionId Session => _peer.Session;
    /// <summary>The peer this mapping owns; the wire's one reply path decodes against it (WorkshopClockWire.ReceiveEncoded).</summary>
    public WorkshopClockPeer Peer => _peer;
    public ClockGeneration Generation => _peer.Generation;
    public TimestampUncertainty EndpointUncertainty => _peer.Uncertainty;
    public int ValidProbeCount => _count;
    public bool IsQualified => State is ClockMappingState.Ready or ClockMappingState.Recovering;
    public ClockProbe? Pending => (_flags & ClockBookkeepingFlags.Pending) != 0
        ? new(Session, Generation, _peer.RequesterGeneration, _peer.RequesterRole, new(_sequence), new(_lastSent)) : null;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private readonly record struct ClockSlot(long Receipt, ulong Sequence, int LowerDelta, uint Width);

    public IWorkshopDiagnostics Diagnostics { get; }
    public WorkshopClockMapping(WorkshopClockPeer peer, IWorkshopDiagnostics? diagnostics = null)
    {
        Diagnostics = diagnostics ?? new WorkshopDiagnostics();
        peer.Validate(); _peer = peer;
    }

    private void ValidateNow(MonotonicNanoseconds now)
    {
        now.Validate();
        if (State is ClockMappingState.Retired || now.Value < _lastRequester)
            throw new InvalidOperationException("Native browser clock retired or reversed.");
    }

    public ClockProbe? BeginProbe(MonotonicNanoseconds now)
    {
        Observe(now);
        if (State is ClockMappingState.Recovering or ClockMappingState.Renewing && _recoverySends == RecoveryProbeLimit) return null;
        if (Pending is { } pending && (Int128)now.Value - pending.RequesterSent.Value < ProbeLifetime) return null;
        var spacing = State switch
        {
            ClockMappingState.Ready => RefreshSpacing,
            ClockMappingState.Renewing => 0, // the renewing exchange is taken at once
            _ => StartupSpacing,
        };
        if (_sequence != 0 && (Int128)now.Value - _lastSent < spacing) return null;
        if (_sequence == ulong.MaxValue) throw new InvalidOperationException("Clock probe sequence exhausted.");
        var probe = new ClockProbe(Session, Generation, _peer.RequesterGeneration, _peer.RequesterRole, new(_sequence + 1), now);
        _sequence++; _flags |= ClockBookkeepingFlags.Pending; _lastSent = now.Value;
        if (State is ClockMappingState.Recovering or ClockMappingState.Renewing) _recoverySends++;
        _lastRequester = now.Value;
        return probe;
    }

    public ClockObservation Receive(ClockReply reply)
    {
        // The receipt is the moment the answer was seen. The requester may have read its clock since, before this turn delivers it.
        reply.RequesterReceived.Validate();
        if (State is ClockMappingState.Retired) throw new InvalidOperationException("Native browser clock retired.");
        RequireRecoveryTime(reply.RequesterReceived, reply);
        // Only the pending probe's own answer may say anything about the master derivation: classify first, so a stale or
        // foreign reply can neither move the epoch nor discard the calibration (Story 9.4b review, blind hunter 8).
        var outcome = Classify(reply);
        // A reply stamped under a newer master derivation cannot be mapped together with intervals from the old one;
        // with no retained slot there is nothing to discard and no recalibration to report (edge-case E3).
        AcceptDerivation(reply, outcome);
        var answered = outcome == ClockProbeOutcome.Accepted;
        var interval = answered ? Offset(reply, EndpointUncertainty) : default;
        // Renewing (R2-F1, R3-F1): an exchange concludes the renewal only when it alone qualifies the mapping through the
        // refresh horizon, the width bound that ends ordinary recovery. A wider one cannot see a clock move smaller than
        // its own width, so it is inconclusive: not retained, consumers keep holding, the renewal keeps probing within
        // ordinary recovery's budget, and exhausting that budget recalibrates. A concluding exchange renews when its
        // interval overlaps the old mapping's, widened by the drift allowance for the old interval's age; otherwise the
        // lapse recalibrates.
        var renewing = State == ClockMappingState.Renewing && outcome == ClockProbeOutcome.Accepted;
        if (renewing && !QualifiesThroughRefresh(interval)) outcome = ClockProbeOutcome.Inconclusive;
        var retained = default(ClockInterval);
        // R4-F1: the old side is bounded too. Its narrowest retained interval, drift-widened to now, must itself fit the
        // mapped width, or a long stall would widen it until it swallowed a real move; past that the lapse recalibrates.
        var vouched = renewing && outcome == ClockProbeOutcome.Accepted && TryRetained(reply.RequesterReceived, out retained);
        // A stall past that bound is its own cause, distinct from a concluding exchange that disagrees (MappingLifetime).
        var stalledPastWidth = vouched && !WithinMappedWidth(retained);
        var renewed = vouched && !stalledPastWidth && interval.Overlaps(retained);
        var exhausted = outcome == ClockProbeOutcome.Inconclusive && _recoverySends == RecoveryProbeLimit;
        var expired = !renewed && outcome != ClockProbeOutcome.Inconclusive && _count != 0 &&
            (Int128)reply.RequesterReceived.Value - NewestReceipt() > MappingLifetime;
        outcome = ClassifyRetainedOverlap(reply, interval, outcome, expired);

        Span<ClockSlot> candidate = stackalloc ClockSlot[ProbeCapacity];
        candidate.Clear();
        var candidateCount = expired ? 0 : _count;
        var candidateNext = expired ? 0 : _next;
        var candidateAnchor = _anchor;
        PrepareClockSlots(reply, interval, candidate, ref outcome, ref candidateAnchor, ref candidateCount, ref candidateNext);
        var suspect = outcome is ClockProbeOutcome.Disjoint or ClockProbeOutcome.ProfileRange;
        if ((expired || suspect || exhausted) && DisplayEpoch == ulong.MaxValue)
            throw new InvalidOperationException("Display epoch exhausted.");

        CommitClockSlots(reply, outcome, interval, candidate, candidateAnchor, candidateCount, candidateNext,
            expired, suspect, exhausted, stalledPastWidth, renewed, retained);
        if (answered) TestBound(interval);
        UpdateAvailability(reply.RequesterReceived, outcome == ClockProbeOutcome.Accepted ? interval : null, reply);
        return new(reply, outcome, interval);
    }

    private ClockProbeOutcome ClassifyRetainedOverlap(ClockReply reply, ClockInterval interval, ClockProbeOutcome outcome, bool expired)
    {
        if (!expired && outcome == ClockProbeOutcome.Accepted && _count != 0 &&
            TryBest(reply.RequesterReceived, null, out var old, out _) && !interval.Overlaps(old))
            outcome = ClockProbeOutcome.Disjoint;

        return outcome;
    }

    private void AcceptDerivation(ClockReply reply, ClockProbeOutcome outcome)
    {
        if (outcome == ClockProbeOutcome.Accepted && _derivation is { } installed && reply.Derivation != installed)
        {
            if (reply.Derivation.Value < installed.Value)
                throw new ArgumentException($"Clock reply derivation epoch reversed from {installed.Value} to {reply.Derivation.Value}.");
            if (_count != 0) Recalibrate(ClockRecalibrationCause.MasterRederived, reply.RequesterReceived, reply, ClockMappingState.Expired);
        }
        if (outcome == ClockProbeOutcome.Accepted) _derivation = reply.Derivation;
    }

    private void PrepareClockSlots(ClockReply reply, ClockInterval interval, Span<ClockSlot> candidate,
        ref ClockProbeOutcome outcome, ref long candidateAnchor, ref int candidateCount, ref int candidateNext)
    {
        if (outcome == ClockProbeOutcome.Accepted)
        {
            // The interval midpoint lies within I64 for validated nonnegative I64 endpoints.
            candidateAnchor = interval.Midpoint;
            var lower = interval.Lower; var upper = interval.Upper;
            for (var i = 0; i < candidateCount; i++)
            {
                if (candidateCount == ProbeCapacity && i == candidateNext) continue;
                var prior = Interval(_slots[i]);
                lower = Int128.Min(lower, prior.Lower); upper = Int128.Max(upper, prior.Upper);
            }
            if (upper - lower > MaximumOffsetSpan) outcome = ClockProbeOutcome.ProfileRange;
            else
            {
                for (var i = 0; i < candidateCount; i++)
                {
                    if (candidateCount == ProbeCapacity && i == candidateNext) continue;
                    var slot = _slots[i]; var prior = Interval(slot);
                    candidate[i] = new(slot.Receipt, slot.Sequence,
                        checked((int)(prior.Lower - candidateAnchor)), slot.Width);
                }
                candidate[candidateNext] = new(reply.RequesterReceived.Value, reply.Probe.Sequence.Value,
                    checked((int)(interval.Lower - candidateAnchor)), checked((uint)interval.Width));
                candidateNext = (candidateNext + 1) % ProbeCapacity;
                candidateCount = Math.Min(candidateCount + 1, ProbeCapacity);
            }
        }
    }

    private void CommitClockSlots(ClockReply reply, ClockProbeOutcome outcome, ClockInterval interval,
        ReadOnlySpan<ClockSlot> candidate, long candidateAnchor, int candidateCount, int candidateNext,
        bool expired, bool suspect, bool exhausted, bool stalledPastWidth, bool renewed, ClockInterval retained)
    {
        // All checked arithmetic and the entire replacement layout have passed before mutation.
        _lastRequester = Math.Max(_lastRequester, reply.RequesterReceived.Value);
        if (Pending == reply.Probe) _flags &= ~ClockBookkeepingFlags.Pending;
        if (expired || suspect)
            Recalibrate(suspect ? outcome == ClockProbeOutcome.Disjoint ? ClockRecalibrationCause.Disjoint : ClockRecalibrationCause.ProfileRange
                    : stalledPastWidth ? ClockRecalibrationCause.StallPastMappedWidth : ClockRecalibrationCause.MappingLifetime,
                reply.RequesterReceived, reply, suspect ? ClockMappingState.Suspect : ClockMappingState.Expired);
        else if (exhausted)
            Recalibrate(ClockRecalibrationCause.ProbeLimit, reply.RequesterReceived, reply, ClockMappingState.Expired);
        if (renewed && outcome == ClockProbeOutcome.Accepted) RecordLateRenewal(reply, retained, interval);
        if (outcome == ClockProbeOutcome.Accepted)
        {
            candidate.CopyTo(_slots);
            _anchor = candidateAnchor; _count = checked((byte)candidateCount); _next = checked((byte)candidateNext);
            // A concluded renewal resumes Ready: its concluding exchange alone covers the refresh horizon (one path).
            if (renewed) { State = ClockMappingState.Ready; ClearRecovery(); }
            else if (_count == ProbeCapacity && !IsQualified && HasOffsetBudget(reply.RequesterReceived, 0))
                State = ClockMappingState.Ready;
        }
    }

    private ClockProbeOutcome Classify(ClockReply reply)
    {
        if (Pending is not { } pending || reply.Probe != pending || reply.Probe.Session != Session ||
            reply.Probe.Generation != Generation || reply.Probe.Sequence.Value == 0)
            return ClockProbeOutcome.WrongIdentity;
        if (reply.MasterReceived.Value < _peer.MasterOrigin.Value || reply.MasterSent.Value < reply.MasterReceived.Value ||
            reply.RequesterReceived.Value < reply.Probe.RequesterSent.Value) return ClockProbeOutcome.Reversed;
        if ((Int128)reply.RequesterReceived.Value - reply.Probe.RequesterSent.Value > ProbeLifetime)
            return ClockProbeOutcome.Expired;
        if ((Int128)reply.RequesterReceived.Value - reply.Probe.RequesterSent.Value -
            ((Int128)reply.MasterSent.Value - reply.MasterReceived.Value) < 0) return ClockProbeOutcome.NegativeRoundTrip;
        return ClockProbeOutcome.Accepted;
    }

    /// <summary>The offsets one reply admits. Its endpoints carry their timestamp uncertainty, and the master's stamps also what
    /// their derivation may be off by.</summary>
    public static ClockInterval Offset(ClockReply reply, TimestampUncertainty uncertainty)
    {
        uncertainty.Validate();
        var error = 2 * (Int128)uncertainty.Value + reply.DerivationUncertainty;
        return new((Int128)reply.MasterSent.Value - reply.RequesterReceived.Value - error,
            (Int128)reply.MasterReceived.Value - reply.Probe.RequesterSent.Value + error);
    }

    public static ClockInterval Expand(ClockInterval interval, long elapsed)
    {
        if (elapsed < 0 || interval.Width < 0) throw new ArgumentException("Invalid offset interval age.");
        // Ceiling preserves the complete 500 ppm drift interval in integral nanoseconds.
        var drift = ((Int128)elapsed * 500 + 999_999) / 1_000_000;
        return new(interval.Lower - drift, interval.Upper + drift);
    }

    private ClockInterval Interval(ClockSlot slot) =>
        new((Int128)_anchor + slot.LowerDelta, (Int128)_anchor + slot.LowerDelta + slot.Width);

    private long NewestReceipt()
    {
        long newest = 0;
        for (var i = 0; i < _count; i++) newest = Math.Max(newest, _slots[i].Receipt);
        return newest;
    }

    private bool TryBest(MonotonicNanoseconds now, WorkshopClockStamp? capture,
        out ClockInterval best, out ClockSlot selected)
    {
        best = default; selected = default; var found = false;
        for (var i = 0; i < _count; i++)
        {
            var item = _slots[i];
            var age = (Int128)now.Value - item.Receipt;
            if (age < 0 || age > MappingLifetime) continue;
            var expanded = Expand(Interval(item), (long)age);
            if (capture is { } stamp)
            {
                var earliest = (Int128)stamp.Time.Value - stamp.Uncertainty.Value - expanded.Upper;
                // Older unmapped captures cannot borrow a newer calibration's zero-age uncertainty.
                if (earliest < item.Receipt) continue;
            }
            if (!found || expanded.Width < best.Width || (expanded.Width == best.Width &&
                item.Sequence > selected.Sequence))
            { found = true; best = expanded; selected = item; }
        }
        return found;
    }

    public bool TryMap(WorkshopClockStamp capture, MonotonicNanoseconds now, out MappedCapture mapped)
    {
        capture.Validate(); mapped = default;
        if (capture.Domain != WorkshopClockDomain.SimulationMonotonic || capture.Generation != Generation)
            throw new ArgumentException("Sample belongs to another native clock.");
        Observe(now);
        if (!IsQualified || !TryBest(now, capture, out var offset, out var selected)) return false;
        var interval = new ClockInterval(
            (Int128)capture.Time.Value - capture.Uncertainty.Value - offset.Upper,
            (Int128)capture.Time.Value + capture.Uncertainty.Value - offset.Lower);
        if (interval.Width > MaximumMappedWidth || interval.Lower < 0 || interval.Lower > now.Value ||
            (interval.Lower + interval.Upper) / 2 > long.MaxValue) return false;
        mapped = new(interval, now, new(selected.Sequence));
        return true;
    }

    /// <summary>Current master interval, including requester capture uncertainty; authorize pulses only from Lower.</summary>
    public bool TryMasterNow(MonotonicNanoseconds now, out ClockInterval masterInterval)
    {
        Observe(now); masterInterval = default;
        if (!IsQualified || !TryBest(now, null, out var offset, out _)) return false;
        var candidate = new ClockInterval(
            (Int128)now.Value - EndpointUncertainty.Value + offset.Lower - _peer.MasterOrigin.Value,
            (Int128)now.Value + EndpointUncertainty.Value + offset.Upper - _peer.MasterOrigin.Value);
        if (candidate.Lower < 0 || candidate.Upper > long.MaxValue || candidate.Width > MaximumMappedWidth) return false;
        masterInterval = candidate;
        return true;
    }

    public void Prove(MasterTimeNanoseconds reached, MonotonicNanoseconds received) =>
        Raise((Int128)reached.Value - received.Value);

    public void Prove(WorkshopClockStamp sent, MonotonicNanoseconds received)
    {
        sent.Validate();
        if (sent.Domain != WorkshopClockDomain.SimulationMonotonic || sent.Generation != Generation)
            throw new ArgumentException("Stamp belongs to another native clock.");
        Raise((Int128)sent.Time.Value - sent.Uncertainty.Value - _peer.MasterOrigin.Value - received.Value);
    }

    private void Raise(Int128 ahead)
    {
        var bound = checked((long)ahead);
        _ahead = _ahead is { } known ? Math.Max(known, bound) : bound;
    }

    /// <summary>Holds the bound against one answered exchange: a bound above all that the exchange admits comes from a clock that has
    /// since been set back or has drifted, and gives way to it.</summary>
    private void TestBound(ClockInterval offset)
    {
        var upper = offset.Upper - _peer.MasterOrigin.Value + EndpointUncertainty.Value;
        if (_ahead is { } known && known > upper) _ahead = null;
        Raise(offset.Lower - _peer.MasterOrigin.Value - EndpointUncertainty.Value);
    }

    /// <summary>The later of two moments that master time has reached: the early end of the mapped time, and the requester's own clock
    /// plus the proven bound. A requester too slow for the clock's own exchanges has the second alone.</summary>
    public MasterTimeNanoseconds Reached(MonotonicNanoseconds now)
    {
        var mapped = TryMasterNow(now, out var master);
        var ahead = _ahead ?? throw new InvalidOperationException("Nothing has proved a master time yet.");
        var reached = Math.Max(0, checked(now.Value + ahead));
        return new(mapped ? Math.Max(reached, checked((long)master.Lower)) : reached);
    }

    /// <summary>The one mapped-width bound: a drift-widened interval plus twice the maximum admitted sample uncertainty
    /// fits <see cref="MaximumMappedWidth"/>. Every slot used for mapping, the old mapping a renewal is checked against
    /// (R4-F1) and every qualifying exchange are held to it.</summary>
    private static bool WithinMappedWidth(ClockInterval widened) =>
        widened.Width + 2 * TimestampUncertainty.Maximum <= MaximumMappedWidth;

    /// <summary>An accepted interval qualifies the mapping when, drift-widened over the refresh horizon, it is within the
    /// mapped width (R3-F1): it ends ordinary recovery and is the only exchange that can conclude a renewal.</summary>
    private static bool QualifiesThroughRefresh(ClockInterval fresh) =>
        WithinMappedWidth(Expand(fresh, RefreshSpacing));

    private bool HasOffsetBudget(MonotonicNanoseconds now, long horizon)
    {
        for (var i = 0; i < _count; i++)
        {
            var slot = _slots[i];
            var age = (Int128)now.Value + horizon - slot.Receipt;
            if (age < 0 || age > MappingLifetime) continue;
            if (WithinMappedWidth(Expand(Interval(slot), (long)age))) return true;
        }
        return false;
    }

    private void ClearRecovery() { _recoveryStarted = 0; _recoverySends = 0; }

    /// <summary>
    /// Every loss of the retained calibration recalibrates and continues (docs/design/physics-core-and-soa.md game-grade envelope:
    /// numerical residuals clamp or continue, never terminate the tick): a recovery episode that cannot re-qualify, a
    /// lapsed mapping lifetime (except a stalled requester's lapse renewed by a consistent exchange, D23), a disjoint or
    /// out-of-profile interval and a master re-derivation. Every retained slot is
    /// discarded, the display epoch advances so no capture is mapped across the gap, and startup calibration requalifies
    /// it. Nothing is widened, extrapolated or retried into the old episode. Each recalibration is a counted, typed
    /// telemetry occurrence (ClockRecalibrated diagnostic), which every Chrome suite fails on.
    /// </summary>
    private void Recalibrate(ClockRecalibrationCause cause, MonotonicNanoseconds now, ClockReply? reply,
        ClockMappingState next)
    {
        if (DisplayEpoch == ulong.MaxValue) throw new InvalidOperationException("Display epoch exhausted.");
        Diagnostics.Capture(() => DescribeRecalibration(cause, now, reply));
        _count = _next = 0; DisplayEpoch++;
        State = next;
        ClearRecovery();
        Recalibrations++;
        LastRecalibration = new(_peer.RequesterRole, cause, Recalibrations, DisplayEpoch, now);
    }

    /// <summary>Recalibrations of this mapping so far: the typed telemetry count the browser suites read.</summary>
    public ulong Recalibrations { get; private set; }
    public ClockRecalibration? LastRecalibration { get; private set; }

    /// <summary>Replies the wire decoder rejected (<see cref="ClockProbeOutcome.Malformed"/>), counted.</summary>
    public ulong MalformedReplies { get; private set; }

    /// <summary>
    /// A reply the wire decoder rejected (WorkshopClockWire.DecodeReply) is never applied and never silently dropped
    /// (Murdoch-2, Story 9.4b): it is a counted, typed <see cref="ClockProbeOutcome.Malformed"/> occurrence
    /// (ClockReplyRejected diagnostic), which every Chrome suite fails on. The outstanding probe is left to expire, so
    /// the mapping recovers or recalibrates on its ordinary path. Only the wire's one reply path calls it.
    /// </summary>
    public void RejectMalformedReply(int length, MonotonicNanoseconds received, string detail)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentException.ThrowIfNullOrEmpty(detail);
        received.Validate();
        if (MalformedReplies == ulong.MaxValue) throw new InvalidOperationException("Malformed reply count exhausted.");
        MalformedReplies++;
        Diagnostics.Capture(() => new ClockReplyRejectedDiagnostic(_peer.RequesterRole, MalformedReplies, length, received, detail));
    }

    private ClockRecalibrationDiagnostic DescribeRecalibration(ClockRecalibrationCause cause, MonotonicNanoseconds now, ClockReply? reply)
    {
        var slots = ImmutableArray.CreateBuilder<ClockSlotDiagnostic>(_count);
        for (var i = 0; i < _count; i++)
        {
            var slot = _slots[i];
            slots.Add(new(new(slot.Receipt), new(slot.Sequence), Interval(slot)));
        }
        return new(_peer, cause, Recalibrations + 1, State, _derivation, DisplayEpoch, now,
            new(_recoveryStarted), _recoverySends, Pending, reply, slots.MoveToImmutable());
    }

    private void RequireRecoveryTime(MonotonicNanoseconds now, ClockReply? reply = null)
    {
        // The reply at the exact endpoint may settle; one nanosecond later cannot.
        if (State is ClockMappingState.Recovering or ClockMappingState.Renewing && (Int128)now.Value - _recoveryStarted > RecoveryLifetime)
            Recalibrate(ClockRecalibrationCause.Elapsed, now, reply, ClockMappingState.Expired);
    }

    private void UpdateAvailability(MonotonicNanoseconds now, ClockInterval? acceptedInterval = null, ClockReply? reply = null)
    {
        if (!IsQualified) return;
        var covered = HasOffsetBudget(now, RefreshSpacing);
        if (State == ClockMappingState.Ready && !covered)
        {
            State = ClockMappingState.Recovering;
            _recoveryStarted = now.Value; _recoverySends = 0;
        }
        else if (State == ClockMappingState.Recovering && acceptedInterval is { } fresh && covered && QualifiesThroughRefresh(fresh))
        {
            State = ClockMappingState.Ready;
            ClearRecovery();
        }
        if (State == ClockMappingState.Recovering && _recoverySends == RecoveryProbeLimit && Pending is null)
            Recalibrate(ClockRecalibrationCause.ProbeLimit, now, reply, ClockMappingState.Expired);
    }

    public void Observe(MonotonicNanoseconds now)
    {
        ValidateNow(now);
        RequireRecoveryTime(now);
        // A renewal's retained slots are past their lifetime by definition; its time bound is RequireRecoveryTime's.
        if (State != ClockMappingState.Renewing && _count != 0 && (Int128)now.Value - NewestReceipt() > MappingLifetime)
        {
            if (LapsedWhileStalled()) BeginRenewal(now);
            else Recalibrate(ClockRecalibrationCause.MappingLifetime, now, null, ClockMappingState.Expired);
        }
        _lastRequester = now.Value;
        UpdateAvailability(now);
    }

    /// <summary>
    /// The one lapse that is renewed and checked rather than recalibrated (R2-F1): the requester's own event loop did not
    /// run. No probe is outstanding, and the requester last ran before its next probe fell due, which was itself before
    /// the mapping's lifetime ended, so a requester that was running would have refreshed the mapping in time. A lapse
    /// with a probe outstanding (the master or the reply path failed) or of a requester that kept running is not covered.
    /// </summary>
    private bool LapsedWhileStalled()
    {
        if (State is not (ClockMappingState.Ready or ClockMappingState.Recovering) || Pending is not null) return false;
        var due = (Int128)_lastSent + (State == ClockMappingState.Ready ? RefreshSpacing : StartupSpacing);
        return due < (Int128)NewestReceipt() + MappingLifetime && _lastRequester < due;
    }

    private void BeginRenewal(MonotonicNanoseconds now)
    {
        _renewalLapseAge = checked((long)((Int128)now.Value - NewestReceipt()));
        State = ClockMappingState.Renewing;
        ClearRecovery();
        _recoveryStarted = now.Value; // the renewal's budget runs from the lapse, as recovery's runs from its start
    }

    /// <summary>The old mapping at <paramref name="now"/>: its narrowest retained interval widened by the 500 ppm drift
    /// allowance for its age, the lifetime aside (every retained slot is past it while renewing).</summary>
    private bool TryRetained(MonotonicNanoseconds now, out ClockInterval best)
    {
        best = default; var found = false;
        for (var i = 0; i < _count; i++)
        {
            var age = (Int128)now.Value - _slots[i].Receipt;
            if (age < 0) continue;
            var expanded = Expand(Interval(_slots[i]), (long)age);
            if (!found || expanded.Width < best.Width) { found = true; best = expanded; }
        }
        return found;
    }

    /// <summary>Lapses of a stalled requester renewed by a consistent fresh exchange: counted, typed
    /// ClockRenewedLate diagnostic telemetry the Chrome suites report but do not fail on. Not a recalibration: the
    /// derivation, display epoch and retained calibration are kept.</summary>
    public ulong LateRenewals { get; private set; }

    private void RecordLateRenewal(ClockReply reply, ClockInterval retained, ClockInterval fresh)
    {
        if (LateRenewals == ulong.MaxValue) throw new InvalidOperationException("Late renewal count exhausted.");
        LateRenewals++;
        Diagnostics.Capture(() => new ClockLateRenewalDiagnostic(_peer.RequesterRole, LateRenewals, _renewalLapseAge,
            _recoverySends, reply.RequesterReceived, retained, fresh, _derivation, DisplayEpoch));
    }

    public void Retire()
    {
        _flags = ClockBookkeepingFlags.None; _count = _next = 0; State = ClockMappingState.Retired;
        ClearRecovery();
    }
}
