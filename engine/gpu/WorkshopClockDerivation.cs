using System;
using System.Collections.Generic;

namespace CuriousContraptions.Gpu;

/// <summary>
/// The Simulation's continuous check of the clock master context (Story 9.4b, P10). The master stamps every reply in the
/// Simulation's native domain derived from the shared isolated time origin plus a correction this check maintains.
/// <list type="bullet">
/// <item>Evidence: an exchange pins the master reading to within half the width of the Simulation's own [before, after]
/// bracket plus the reading error <see cref="BoundNanoseconds"/>. How narrow a bracket is depends on how fast the device wakes
/// a waiting worker, so the width is measured and carried, never required. Only a bracket wider than
/// <see cref="MaximumBracketNanoseconds"/> is inconclusive; it is taken again or skipped.</item>
/// <item>Startup: of <see cref="StartupExchanges"/> exchanges, however many slower or unanswered ones come between them, the
/// narrowest that agree (at least <see cref="StartupAgreement"/>) derive the constant offset between the contexts' time origins
/// as the startup correction, whatever its size: an offset beyond
/// <see cref="WideStartupOffsetNanoseconds"/> is applied and recorded once as typed, counted ClockOffsetWide diagnostic
/// telemetry (each worker's time origin carries its own host-clock reference, so a host clock step widens it; D14 as
/// amended 19 Oct 2026). When too few of them agree, because a clock was set in between, the startup takes as many again.</item>
/// <item>Uncertainty: half of the range those exchanges admit is how far the installed correction may be off. Every clock reply
/// carries it with its epoch, and each requester adds it to the width of its mapping.</item>
/// <item>Running, every <see cref="CheckIntervalMilliseconds"/> between tick turns, up to <see cref="CheckExchangeLimit"/>
/// back-to-back exchanges until one is as narrow as the installed uncertainty (the first wakes a master context that slept since
/// the last check; each retried exchange is counted), all within one <see cref="ExchangeTimeoutMilliseconds"/> in total: the
/// narrowest is the check. A reading outside its bracket by more than the uncertainty proves an error of at least the excess.
/// Within <see cref="RederiveThresholdNanoseconds"/> the correction slews by at most
/// <see cref="SlewStepNanoseconds"/> per check under the same epoch, which requester mappings absorb inside their 500 ppm
/// drift budget; beyond it the correction steps to the bracket midpoint under a new epoch, with that exchange's uncertainty, and
/// every requester mapping recalibrates (counted telemetry). Unanswered and inconclusive checks are counted and never stop
/// anything.</item>
/// </list>
/// </summary>
public sealed class WorkshopClockDerivation : IClockDerivation
{
    public IWorkshopDiagnostics Diagnostics { get; }
    public WorkshopClockDerivation(IWorkshopDiagnostics? diagnostics = null) => Diagnostics = diagnostics ?? new WorkshopDiagnostics();
    /// <summary>The error of one comparison of two native readings: the share of the declared 100 us timestamp uncertainty that
    /// the native clock's 84.1255 us conservative error leaves, rounded down.</summary>
    public const long BoundNanoseconds = 15_800;
    public const int ExchangeTimeoutMilliseconds = 2;
    /// <summary>The widest exchange that is evidence: as long as an asker waits for its answer.</summary>
    public const long MaximumBracketNanoseconds = ExchangeTimeoutMilliseconds * 1_000_000L;
    /// <summary>The largest <see cref="Uncertainty"/>: that of the widest exchange.</summary>
    public const long MaximumUncertaintyNanoseconds = MaximumBracketNanoseconds / 2 + BoundNanoseconds;
    /// <summary>Exchanges a start takes. Several times the number that must agree, so that a few slow ones between them do not
    /// decide how wide the clock is for the whole session.</summary>
    public const int StartupExchanges = 64;
    public const int StartupAgreement = 16;
    public const int CheckIntervalMilliseconds = 100;
    /// <summary>Exchanges one running check may take until one is narrow; together they block for at most one
    /// <see cref="ExchangeTimeoutMilliseconds"/>.</summary>
    public const int CheckExchangeLimit = 4;
    /// <summary>5 us per 100 ms check is 50 ppm, a tenth of the 500 ppm drift every requester mapping already budgets.</summary>
    public const long SlewStepNanoseconds = 5_000;
    /// <summary>The declared 100 us timestamp uncertainty: a larger proven error is re-derived, not slewed.</summary>
    public const long RederiveThresholdNanoseconds = 100_000;
    /// <summary>The declared 100 us timestamp uncertainty: a startup offset beyond it is still derived and applied, and is
    /// recorded as a wide offset (<see cref="WideStartupOffsets"/>).</summary>
    public const long WideStartupOffsetNanoseconds = 100_000;
    public ulong WideStartupOffsets { get; private set; }
    public const int SummaryInterval = 100;

    private long? _pending;
    private bool _pendingRederives;
    // Startup: the corrections the narrowest agreeing exchanges admit, [before - master - bound, after - master + bound]
    // intersected over the exchanges.
    private (long Lower, long Upper)? _admitted;
    private readonly List<(long Lower, long Upper)> _narrowest = new(StartupAgreement + StartupOutlierLimit + 1);
    /// <summary>Exchanges the qualifying correction may set aside as outliers among the narrowest: one jittered sample must not
    /// make the startup begin again.</summary>
    public const int StartupOutlierLimit = 4;
    public int StartupOutliers { get; private set; }
    private ClockDerivationOutcome _last = ClockDerivationOutcome.Consistent;
    public ClockDerivationEpoch Epoch { get; private set; }
    public long Correction { get; private set; }
    /// <summary>How far the correction may be off, in nanoseconds: the installed one, or the one that awaits installation.</summary>
    public long Uncertainty { get; private set; }
    /// <summary>Startup exchanges taken as evidence so far.</summary>
    public int Qualified { get; private set; }
    public int StartupAttempts { get; private set; }
    public int StartupInconclusive { get; private set; }
    public int StartupUnanswered { get; private set; }
    public ulong Checks { get; private set; }
    public ulong Slews { get; private set; }
    public ulong Rederivations { get; private set; }
    public ulong Inconclusive { get; private set; }
    public ulong Unanswered { get; private set; }
    public ulong CheckRetries { get; private set; }
    public bool IsQualified => Qualified == StartupExchanges;

    public static void Validate(ClockDerivationExchange exchange)
    {
        // The master's clock may read a time before this one began; that difference is what the derivation finds.
        if (exchange.Before < 0 || exchange.After < exchange.Before)
            throw new ArgumentException($"Invalid clock derivation exchange {exchange}.");
    }

    private static bool IsConclusive(ClockDerivationExchange exchange) => exchange.After - exchange.Before <= MaximumBracketNanoseconds;

    /// <summary>Whether a running check's exchange shows an error as small as the installed uncertainty can hide; a wider one
    /// is retried while the check has time.</summary>
    public bool IsNarrow(ClockDerivationExchange exchange)
    {
        Validate(exchange);
        return exchange.After - exchange.Before <= 2 * Uncertainty;
    }

    private void RequireEpoch(ClockDerivationExchange exchange)
    {
        if (_pending is not null) throw new InvalidOperationException("A derivation correction awaits its installation.");
        if (exchange.Epoch != Epoch)
            throw new InvalidOperationException($"Clock derivation exchange epoch {exchange.Epoch.Value} is not the installed epoch {Epoch.Value}.");
    }

    /// <summary>
    /// One startup exchange. Each admits the corrections that place its master reading within the bound of its bracket; the
    /// startup correction is the centre of what the narrowest agreeing ones admit, and half of that range is its uncertainty.
    /// The contexts' isolated time origins differ by a constant of a few tens of microseconds in Chrome (measured −27.5 to
    /// +7.6 µs), so the offset is derived, not assumed zero. The qualified correction awaits installation
    /// in the ring (<see cref="StartupCorrection"/>, then <see cref="Adopt"/> under the initial epoch) before any check.
    /// </summary>
    public ClockDerivationOutcome Qualify(ClockDerivationExchange exchange)
    {
        RequireEpoch(exchange);
        if (IsQualified) throw new InvalidOperationException("The clock derivation is already qualified.");
        Validate(exchange);
        // Validate the entire interval before attempts, retained evidence or counters change.
        var candidate = (Lower: checked((long)((Int128)exchange.Before - exchange.Master - BoundNanoseconds)),
            Upper: checked((long)((Int128)exchange.After - exchange.Master + BoundNanoseconds)));
        StartupAttempts++;
        if (!IsConclusive(exchange)) { StartupInconclusive++; return ClockDerivationOutcome.Inconclusive; }
        KeepNarrowest(candidate);
        if (Qualified + 1 == StartupExchanges)
        {
            var (covered, lower, upper) = MostAdmitted();
            if (covered < StartupAgreement)
            {
                // A clock was set in between: only what is asked from now on can agree.
                _narrowest.Clear(); Qualified = 0; StartupInconclusive++;
                return ClockDerivationOutcome.Inconclusive;
            }
            StartupOutliers = _narrowest.Count - covered;
            _admitted = (lower, upper);
            _pending = checked((long)(((Int128)lower + upper) / 2)); _pendingRederives = false;
            Uncertainty = Math.Max(BoundNanoseconds, HalfRoundedUp(upper - lower));
        }
        Qualified++;
        if (_pending is not { } correction) return ClockDerivationOutcome.Consistent;
        if (Int128.Abs(correction) > WideStartupOffsetNanoseconds) RecordWideOffset(correction);
        Report(ClockDerivationReport.Startup, ClockDerivationOutcome.Consistent, exchange);
        return ClockDerivationOutcome.Consistent;
    }

    private static long HalfRoundedUp(long width) => (width + 1) / 2;

    private void RecordWideOffset(long offset)
    {
        WideStartupOffsets++;
        Diagnostics.Capture(() => new ClockWideOffsetDiagnostic(offset, _admitted!.Value.Lower,
            _admitted!.Value.Upper, WideStartupOffsetNanoseconds, WideStartupOffsets));
    }

    private void KeepNarrowest((long Lower, long Upper) candidate)
    {
        var wider = _narrowest.FindIndex(kept => kept.Upper - kept.Lower > candidate.Upper - candidate.Lower);
        _narrowest.Insert(wider < 0 ? _narrowest.Count : wider, candidate);
        if (_narrowest.Count > StartupAgreement + StartupOutlierLimit) _narrowest.RemoveAt(_narrowest.Count - 1);
    }

    /// <summary>The range of corrections that the most of the narrowest exchanges admit together, and how many those are.</summary>
    private (int Covered, long Lower, long Upper) MostAdmitted()
    {
        var best = (Covered: 0, Lower: 0L, Upper: 0L);
        foreach (var (edge, _) in _narrowest)
        {
            var covered = 0;
            long lower = edge, upper = edge;
            foreach (var interval in _narrowest)
            {
                if (interval.Lower > edge || edge > interval.Upper) continue;
                if (covered++ == 0) { lower = interval.Lower; upper = interval.Upper; }
                else { lower = Math.Max(lower, interval.Lower); upper = Math.Min(upper, interval.Upper); }
            }
            if (covered > best.Covered) best = (covered, lower, upper);
        }
        return best;
    }

    /// <summary>The qualified startup correction the ring must install under the initial epoch.</summary>
    public long StartupCorrection => IsQualified && Checks == 0 && _pending is { } correction ? correction
        : throw new InvalidOperationException("No startup correction awaits installation.");

    /// <summary>A startup exchange the master has not answered yet. It is counted and never refuses the session: a slow start
    /// has no time limit, and a master that failed reports itself.</summary>
    public void QualificationMissed()
    {
        if (IsQualified) throw new InvalidOperationException("The clock derivation is already qualified.");
        StartupUnanswered++;
    }

    /// <summary>One running check. On Slewed or Rederived, <paramref name="correction"/> is the correction the master must
    /// use from now on; the caller installs it in the ring with <see cref="Uncertainty"/> (a new epoch exactly when Rederived)
    /// and calls <see cref="Adopt"/> with the epoch it was installed under.</summary>
    public ClockDerivationOutcome Check(ClockDerivationExchange exchange, out long correction)
    {
        if (!IsQualified) throw new InvalidOperationException("The clock derivation is not qualified.");
        RequireEpoch(exchange);
        Validate(exchange);
        correction = Correction;
        if (!IsConclusive(exchange))
        {
            var nextChecks = checked(Checks + 1); var nextInconclusive = checked(Inconclusive + 1);
            Checks = nextChecks; Inconclusive = nextInconclusive;
            return Settle(ClockDerivationOutcome.Inconclusive, exchange);
        }
        // The least error this exchange proves: how far the reading lies outside its bracket beyond the carried uncertainty.
        var early = (Int128)exchange.Before - Uncertainty - exchange.Master;
        var late = (Int128)exchange.Master - exchange.After - Uncertainty;
        if (early <= 0 && late <= 0) { Checks = checked(Checks + 1); return Settle(ClockDerivationOutcome.Consistent, exchange); }
        var error = early > 0 ? early : -late;
        var rederives = Int128.Abs(error) > RederiveThresholdNanoseconds;
        if (rederives && Epoch.Value == uint.MaxValue) throw new InvalidOperationException("Clock derivation epoch exhausted.");
        correction = checked((long)(Correction + (rederives ? ((Int128)exchange.Before + exchange.After) / 2 - exchange.Master
            : Int128.Clamp(error, -SlewStepNanoseconds, SlewStepNanoseconds))));
        var checks = checked(Checks + 1);
        if (rederives) _ = checked(Rederivations + 1); else _ = checked(Slews + 1);
        Checks = checks;
        _pendingRederives = rederives;
        _pending = correction;
        if (rederives) { Rederivations++; Uncertainty = HalfRoundedUp(exchange.After - exchange.Before) + BoundNanoseconds; }
        else Slews++;
        return Settle(rederives ? ClockDerivationOutcome.Rederived : ClockDerivationOutcome.Slewed, exchange);
    }

    public void Adopt(ClockDerivationEpoch epoch)
    {
        var expected = _pendingRederives ? Epoch.Value + 1 : Epoch.Value;
        if (_pending is not { } correction || epoch.Value != expected)
            throw new InvalidOperationException($"Clock derivation epoch {epoch.Value} is not the pending correction's epoch {expected}.");
        Epoch = epoch; Correction = correction; _pending = null; _pendingRederives = false;
    }

    /// <summary>A running check's wide exchange that is followed by another exchange of the same check.</summary>
    public void Retried()
    {
        if (!IsQualified) throw new InvalidOperationException("The clock derivation is not qualified.");
        CheckRetries = checked(CheckRetries + 1);
    }

    public void Missed()
    {
        if (!IsQualified) throw new InvalidOperationException("The clock derivation is not qualified.");
        var checks = checked(Checks + 1); var unanswered = checked(Unanswered + 1);
        Checks = checks; Unanswered = unanswered;
        Settle(ClockDerivationOutcome.Unanswered, null);
    }

    // Typed, counted telemetry: every re-derivation, the first slew, inconclusive or unanswered check of a run, and a
    // summary of every counter at qualification and every SummaryInterval checks.
    private ClockDerivationOutcome Settle(ClockDerivationOutcome outcome, ClockDerivationExchange? exchange)
    {
        var report = outcome == ClockDerivationOutcome.Rederived || (outcome != ClockDerivationOutcome.Consistent && _last != outcome);
        _last = outcome;
        if (report) Report(ClockDerivationReport.Check, outcome, exchange);
        if (Checks % SummaryInterval == 0) Report(ClockDerivationReport.Summary, outcome, null);
        return outcome;
    }

    private void Report(ClockDerivationReport report, ClockDerivationOutcome outcome, ClockDerivationExchange? exchange) =>
        Diagnostics.Capture(() => new ClockDerivationDiagnostic(report, outcome, Epoch, Correction, _pending,
            report == ClockDerivationReport.Startup ? _admitted!.Value.Lower : null,
            report == ClockDerivationReport.Startup ? _admitted!.Value.Upper : null, exchange,
            Qualified, StartupAttempts, StartupOutliers, StartupInconclusive, StartupUnanswered,
            Checks, Slews, Rederivations, Inconclusive, Unanswered, CheckRetries));
}
