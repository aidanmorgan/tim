using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>One chamber region as L4 reads it at substep start (Physics Core §5.5, finite-work actuator): its sampled phase
/// (<c>GeometryUnresolved</c>, <c>Empty</c>, <c>Ambiguous</c>, <c>Loading</c> or <c>Seated</c>; <c>Departing</c> is the region's
/// departure, kept by <see cref="ChamberDepartures"/>, never sampled), its single occupant (a dynamic body handle, read only in phase
/// <c>Loading</c> or <c>Seated</c>) and that occupant's centre of mass, its frame body (handle, whether dynamic, centre of mass), its
/// declared unit axis direction, and the occupant's axial speed J·v relative to the frame body.</summary>
internal readonly record struct ChamberSample(ChamberPhase Phase, uint Occupant, Vector3 OccupantCentre, uint Frame, bool FrameDynamic,
    Vector3 FrameCentre, Vector3 Axis, float AxialSpeed);

/// <summary>One release request of a substep (Physics Core §5.5, finite-work actuator): the actuator's handle and the request's
/// sequence within the substep (its row index), the actuator's region (an index into the substep's samples), its store's payer (the
/// store handle), its declared <c>TargetSpeed</c>, and its seated payload's exit sweep, padded by its <c>ExitPadding</c>.</summary>
internal readonly record struct FiniteWorkRequest(uint Actuator, int Sequence, int Region, int Store, float TargetSpeed,
    FiniteWorkClearance Clearance);

/// <summary>The admission of <c>FiniteWorkActuator</c> release requests (Physics Core §4 step 1 and §5.5, finite-work actuator;
/// Multi-Domain §1, drive ledger and TargetSpeed floor): decided and reserved at the head of L2S, on the substep-start samples and
/// before the airflow step, so a release's full shot is reserved before any continuous lane draws on its store (<see cref="Admit"/>);
/// each fired request's row joins L4's table once it is assembled (<see cref="AddRows"/>). Requests are taken in canonical order
/// (actuator handle, then sequence). Each request's typed
/// result is the first that applies: <c>Busy</c> (its region departing, or its occupant the payload of any region's departure or of a
/// request admitted earlier in the substep); <c>Obstructed</c> (phase <c>GeometryUnresolved</c>); <c>Empty</c>; <c>Ambiguous</c>;
/// <c>Unseated</c> (phase <c>Loading</c>); <c>Obstructed</c> (exit sweep blocked or unresolved); <c>Uncharged</c> (the store inert, or
/// the balance the ledger leaves after earlier admitted requests below a full store less its minimum payable work);
/// <c>NoResponse</c> (target below the floor); <c>SpeedLimited</c> (axial speed at or above the
/// target); otherwise <c>Fired</c>. A fired request reserves its full shot, starts its region's departure and adds its release row;
/// any other result reserves nothing, starts nothing and adds no row.</summary>
internal static class FiniteWorkAdmission
{
    /// <summary>The TargetSpeed floor, 2⁻⁶ m/s (Multi-Domain §1): a target below it, 0 included, acts as off.</summary>
    public const float TargetSpeedFloor = 1f / 64f;

    private const RowPasses Passes = RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick;

    /// <summary>A request's typed result from its facts, the first that applies in the precedence.</summary>
    public static FiniteWorkRequestResult Decide(bool busy, ChamberPhase phase, FiniteWorkClearance clearance, bool charged,
        bool noResponse, bool speedLimited)
    {
        if (busy) return FiniteWorkRequestResult.Busy;
        switch (phase)
        {
            case ChamberPhase.GeometryUnresolved: return FiniteWorkRequestResult.Obstructed;
            case ChamberPhase.Empty: return FiniteWorkRequestResult.Empty;
            case ChamberPhase.Ambiguous: return FiniteWorkRequestResult.Ambiguous;
            case ChamberPhase.Loading: return FiniteWorkRequestResult.Unseated;
            case ChamberPhase.Seated: break;
            default: throw new ArgumentException("A departure is the region's state, never a sampled phase.", nameof(phase));
        }
        if (clearance != FiniteWorkClearance.Clear) return FiniteWorkRequestResult.Obstructed;
        if (!charged) return FiniteWorkRequestResult.Uncharged;
        if (noResponse) return FiniteWorkRequestResult.NoResponse;
        return speedLimited ? FiniteWorkRequestResult.SpeedLimited : FiniteWorkRequestResult.Fired;
    }

    /// <summary>Admits <paramref name="requests"/> (in canonical order) against the substep's <paramref name="regions"/>, writing each
    /// result to <paramref name="results"/>; a fired request reserves its full shot on its store payer
    /// (<see cref="BudgetResolver.ReserveShot"/>), written to <paramref name="shots"/> (J, 0 for a request that did not fire), and
    /// starts its region's departure.</summary>
    public static void Admit(LedgerPayers payers, ChamberDepartures departures, ReadOnlySpan<ChamberSample> regions,
        ReadOnlySpan<FiniteWorkRequest> requests, Span<FiniteWorkRequestResult> results, Span<float> shots)
    {
        if (results.Length != requests.Length || shots.Length != requests.Length)
            throw new ArgumentException("One result and one shot per request.");
        Span<uint> admitted = requests.Length <= 16 ? stackalloc uint[requests.Length] : new uint[requests.Length];
        var fired = 0;
        for (var i = 0; i < requests.Length; i++)
        {
            var request = requests[i];
            if (i > 0 && (requests[i - 1].Actuator, requests[i - 1].Sequence).CompareTo((request.Actuator, request.Sequence)) >= 0)
                throw new ArgumentException("Requests are taken in canonical order.", nameof(requests));
            var region = regions[request.Region];
            var occupied = region.Phase is ChamberPhase.Loading or ChamberPhase.Seated;
            var busy = departures.IsDeparting(request.Region) ||
                (occupied && (departures.IsPayload(region.Occupant) || admitted[..fired].Contains(region.Occupant)));
            // The full-charge test, after the reservations before the request (the chamber cue reads the same test).
            var charged = StorePayable.FullyCharged(BudgetResolver.Unreserved(payers, request.Store), payers.Capacity[request.Store]);
            var result = Decide(busy, region.Phase, request.Clearance, charged,
                request.TargetSpeed < TargetSpeedFloor, region.AxialSpeed >= request.TargetSpeed);
            results[i] = result;
            shots[i] = 0f;
            if (result != FiniteWorkRequestResult.Fired) continue;
            shots[i] = BudgetResolver.ReserveShot(payers, request.Store);
            departures.Begin(request.Region, region.Occupant);
            admitted[fired++] = region.Occupant;
        }
    }

    /// <summary>L4: adds each fired request's release row to the assembled <paramref name="table"/>, along the region's axis through the
    /// payload's centre of mass, its store payer and balance share its reserved <paramref name="shots"/> and its cap from that share
    /// (<see cref="BudgetResolver.CapShot"/>); the table is re-sorted when any row joins.</summary>
    public static void AddRows(RowTable table, ReadOnlySpan<ChamberSample> regions, ReadOnlySpan<FiniteWorkRequest> requests,
        ReadOnlySpan<FiniteWorkRequestResult> results, ReadOnlySpan<float> shots)
    {
        if (results.Length != requests.Length || shots.Length != requests.Length)
            throw new ArgumentException("One result and one shot per request.");
        var added = false;
        for (var i = 0; i < requests.Length; i++)
        {
            if (results[i] != FiniteWorkRequestResult.Fired) continue;
            var request = requests[i];
            var region = regions[request.Region];
            var r = table.Add(new(RowFamily.FiniteWorkActuatorRelease, RowSourceTable.Actuators, request.Actuator, 0, request.Sequence, 0),
                new(RowSourceTable.Actuators, request.Actuator, 0, request.Sequence, 0), RowSoftness.Rigid, RowBoundKind.BudgetResolved,
                Passes);
            table.AddEntry(region.Occupant, region.Axis, Vector3.Zero);
            if (region.FrameDynamic)
                table.AddEntry(region.Frame, -region.Axis, Vector3.Cross(region.OccupantCentre - region.FrameCentre, -region.Axis));
            table.TargetPush[r] = table.TargetRelax[r] = table.TargetPostBounce[r] = table.TargetKick[r] = request.TargetSpeed;
            table.Side[r] = BudgetSide.Release;
            table.StorePayer[r] = request.Store;
            BudgetResolver.CapShot(table, r, shots[i]);
            added = true;
        }
        if (added) table.Sort();
    }
}

/// <summary>Each chamber region's departure (Physics Core §5.5, finite-work actuator): an admitted request sets its region
/// <c>Departing</c> at once, and the departure belongs to the region, so every actuator sharing it observes it. It ends when the
/// payload's centre of mass leaves the region, when the payload is removed or deactivated, or when the payload has stopped inside
/// it, below <see cref="StoppedSpeed"/> and <see cref="StoppedSpin"/> relative to the frame body for <see cref="StoppedSeconds"/>,
/// counted from the substep the release fires, so standing still before the shot does not count. That is the chamber's own test of a
/// shot that failed to leave, not the rest rule: the chamber may move with its frame, and nothing is frozen by it. Reset admits a
/// fresh engine, which starts with no departure.</summary>
internal sealed class ChamberDepartures
{
    /// <summary>The speeds (m/s, rad/s) below which, and the time (s) for which, a payload has stopped in its chamber (Physics Core §5.5,
    /// finite-work actuator).</summary>
    private const float StoppedSpeed = .01f, StoppedSpin = .02f, StoppedSeconds = .5f;

    private readonly Dictionary<int, (uint Payload, int RestSubsteps)> _regions = [];
    private readonly Dictionary<int, (uint Payload, int RestSubsteps)> _kept = [];

    /// <summary>Whether region <paramref name="region"/> is departing.</summary>
    public bool IsDeparting(int region) => _regions.ContainsKey(region);

    /// <summary>Whether <paramref name="body"/> is the payload of any region's departure.</summary>
    public bool IsPayload(uint body)
    {
        foreach (var (payload, _) in _regions.Values)
            if (payload == body) return true;
        return false;
    }

    /// <summary>Region <paramref name="region"/>'s departing payload, when it is departing.</summary>
    public bool TryPayload(int region, out uint payload)
    {
        var departing = _regions.TryGetValue(region, out var departure);
        payload = departure.Payload;
        return departing;
    }

    /// <summary>Starts region <paramref name="region"/>'s departure of <paramref name="payload"/> as its request is admitted.</summary>
    public void Begin(int region, uint payload) => _regions[region] = (payload, 0);

    /// <summary>Samples a departing region at substep start: its payload's presence (not removed or deactivated), whether its centre of
    /// mass is inside the region, and its speed and spin relative to the frame body, over a substep of <paramref name="step"/> s.</summary>
    public void Sample(int region, bool present, bool centreInside, float relativeSpeed, float relativeSpin, float step)
    {
        if (!_regions.TryGetValue(region, out var departure)) return;
        if (!present || !centreInside) { _regions.Remove(region); return; }
        var rest = relativeSpeed < StoppedSpeed && relativeSpin < StoppedSpin ? departure.RestSubsteps + 1 : 0;
        if (rest >= (int)MathF.Round(StoppedSeconds / step)) { _regions.Remove(region); return; }
        _regions[region] = (departure.Payload, rest);
    }

    /// <summary>Keeps the departures the committed tick ended with: a later <see cref="Discard"/> returns to them.</summary>
    public void Keep()
    {
        _kept.Clear();
        foreach (var (region, departure) in _regions) _kept[region] = departure;
    }

    /// <summary>Rolls the departures back to the last kept tick, leaving nothing of a discarded candidate.</summary>
    public void Discard()
    {
        _regions.Clear();
        foreach (var (region, departure) in _kept) _regions[region] = departure;
    }
}
