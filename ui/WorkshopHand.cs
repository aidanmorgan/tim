using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What a click with a tool does, and what becomes of the strand in hand: it goes on over guides, it is laid as one change, or it is put
/// away (player-experience.md, "Connections"). Each click stands in the page's line, and looks at the hand and the machine in its turn.</summary>
public partial class Workshop
{
    /// <summary>A click with a tool, as the player saw the bench then. Two clicks are never the same.</summary>
    /// <param name="Points">The points that it was on, or those of the part that it was on.</param>
    /// <param name="Body">The part that it was on beside the marks, and how that stood.</param>
    /// <param name="From">When a strand was dragged here: the press where the drag began.</param>
    private sealed class ToolClick(BenchAim aim, WorkshopConnectionDomain domain, BenchTarget target, ImmutableArray<PlacedPoint> points, PlacedPart? body, ToolClick? from)
    {
        public BenchAim Aim => aim;
        public WorkshopConnectionDomain Domain => domain;
        public BenchTarget Target => target;
        public ImmutableArray<PlacedPoint> Points => points;
        public PlacedPart? Body => body;
        public ToolClick? From => from;
        /// <summary>The part that it was on, by its body or by its points.</summary>
        public GpuBodyId Part => body?.Id ?? points[0].End.Part;

        public bool IsOn(ConnectionEnd end) => points.Any(point => point.End == end);
    }

    private readonly record struct PlacedPoint(ConnectionEnd End, Vector3 Place);
    private readonly record struct PlacedPart(GpuBodyId Id, Transform3D Pose);

    /// <summary>A point that has gone this far, in metres, is not where the player clicked it.</summary>
    private const float SamePlace = .001f;

    /// <summary>The press whose button is still down.</summary>
    private ToolClick? _toolDown;
    /// <summary>The press from which the strand in hand can be dragged.</summary>
    private ToolClick? _strandBegan;

    /// <summary>The clicks that are not done yet and that the page marks.</summary>
    private (ToolClick? Now, ToolClick? Next, ToolClick? Last) OpenClicks => (_line.UnderWay?.Click, _line.Next?.Click, _line.Last?.Click);

    private void PressWithTool(Vector2 at, WorkshopConnectionDomain domain) => AskToClick(_toolDown = ClickOn(at, domain, null));

    /// <summary>A strand that was dragged ends where the button is let go, if anything there can take it. Over a panel nothing can.</summary>
    private void ReleaseWithTool(Vector2 at)
    {
        if (_toolDown is not { } down) return;
        _toolDown = null;
        if (at.DistanceTo(down.Aim.At) <= StaysInHand || !BenchPageNow().IsFree(at)) return;
        if (_strandBegan != down && !_line.Waits(press => press.Click == down)) return;
        var click = ClickOn(at, down.Domain, down);
        if (click.Target != BenchTarget.Bench) AskToClick(click);
    }

    /// <summary>Notes what lies there on the page now.</summary>
    private ToolClick ClickOn(Vector2 at, WorkshopConnectionDomain domain, ToolClick? from)
    {
        var aim = AimAt(at);
        var taken = TakenAt(aim, _markPlaces);
        var points = taken.Target switch
        {
            BenchTarget.Bench => [],
            BenchTarget.Part => PointsOf(taken.Part!, domain, aim.View),
            BenchTarget.Point => _marks[taken.Index].Sockets.Select(socket => _points[socket]),
            _ => throw new ArgumentOutOfRangeException(nameof(at), taken.Target, null)
        };
        return new(aim, domain, taken.Target, [.. points.Select(point => new PlacedPoint(point.End, point.Place))],
            taken.Part is { } part ? new(part.AuthoredId, part.GlobalTransform) : null, from);
    }

    /// <summary>A click that has to wait shows at once that the page has it: what it was on is marked, and the line says what comes. Of a click on
    /// the free bench nothing comes while there is nothing to put away.</summary>
    private void AskToClick(ToolClick click)
    {
        var putsAway = _tools.Hand is not null || _tools.Named is not null || _strand is not null || _line.Unanswered.Any(press => press.Click is not null);
        AskToBuild(new Press(nameof(AskToClick), _ => ClickWithToolAsync(click), OfThisMachine: true, Click: click));
        if (!_line.Waits(press => press.Click == click) || (click.Target == BenchTarget.Bench && !putsAway)) return;
        var strand = ConnectionKinds.Of(click.Domain).Strand;
        _status.Say(click.Target == BenchTarget.Bench ? "This click counts as soon as the last change is done."
            : $"The {strand} goes on as soon as the last change is done.");
    }

    /// <summary>Does what a click is for, in its turn. False when it is refused, or when it asks the player which point he means: what waits behind
    /// it was asked for before he could know.</summary>
    private async Task<bool> ClickWithToolAsync(ToolClick click)
    {
        if (click.From is { } from && (_strandBegan != from || _tools.Hand is null)) return true;
        _strandBegan = null;
        if (WhyOutOfDate(click) is { } why)
        {
            _tools.NextClick(); // A press elsewhere ends a row of ropes, also when nothing comes of it.
            Refuse(why, click.Aim.At);
            return false;
        }
        if (click.Target != BenchTarget.Point && _tools.Held is null && TakenByClick(click.Aim) is not null)
        {
            _tools.LetGo();
            ChooseAt(click.Aim);
            return true;
        }
        if (_strand is not null)
        {
            Select(null);
            SayWhatCanBeDone();
        }
        if (click.Target == BenchTarget.Bench) return await ClickBenchAsync(click);
        var knot = _tools.NextClick();
        return _tools.Hand is { } hand ? await GoOnAsync(hand, click) : BeginWith(click, knot);
    }

    /// <summary>Why what was clicked is not there any more as the player saw it; null when it is.</summary>
    private string? WhyOutOfDate(ToolClick click)
    {
        if (click.Domain != _tools.Taken) return "The tool has changed since this click, so nothing was connected.";
        if (click.Body is { } body)
            return PartNow(body.Id) is not { } part ? PartHasGone
                : part.GlobalPosition.DistanceTo(body.Pose.Origin) <= SamePlace && part.GlobalBasis.IsEqualApprox(body.Pose.Basis) ? null : HasMoved(part);
        foreach (var point in click.Points)
        {
            if (PartNow(point.End.Part) is not { } part) return PartHasGone;
            if (PointsOf(part, click.Domain, click.Aim.View).Where(there => there.End == point.End).ToArray() is not [var now])
                return WhyNot(WorkshopEditRejection.InactivePort, point.End);
            if (now.Place.DistanceTo(point.Place) > SamePlace) return HasMoved(part);
        }
        return null;
    }

    private const string PartHasGone = "This part is no longer there, so nothing was connected.";
    private static string HasMoved(MachinePart part) => $"{part.Definition.Title} is not where it was at the click, so nothing was connected.";
    private MachinePart? PartNow(GpuBodyId id) => World.Parts.FirstOrDefault(part => part.AuthoredId == id);

    /// <summary>A click on the free bench puts the strand in hand away. With nothing in hand it can be meant for a strand of another kind.</summary>
    private Task<bool> ClickBenchAsync(ToolClick click)
    {
        if (_tools.Hand is not null || _tools.Named is not null) return PutAwayAsync(click.Domain);
        _tools.LetGo();
        if (OtherKindAt(click.Aim, click.Domain) is not { } other) return Task.FromResult(true);
        Refuse(ConnectionKinds.OtherKind(other.Domain, click.Domain), click.Aim.At);
        return Task.FromResult(false);
    }

    private bool BeginWith(ToolClick click, RopeKnot? knot)
    {
        var part = PartNow(click.Part)!;
        ToolPoint[] points = [.. PointsOf(part, click.Domain, click.Aim.View).Where(point => click.Body is not null || click.IsOn(point.End))];
        if (points.Length > 0) return BeginAt(points, click, knot);
        Refuse(WhyNone(part, click.Domain), click.Aim.At);
        return false;
    }

    private void Begin(ConnectionEnd start, ToolClick click, RopeKnot? knot)
    {
        var hand = new StrandHand(start, [], knot is { } tied && tied.At == start ? tied.Before : null);
        _tools.Hold(hand);
        _strandBegan = click;
        _status.Say(HeldWords(hand, click.Domain));
    }

    /// <summary>What this strand fits on the machine on the bench.</summary>
    private StrandOffers OffersFor(StrandHand hand) =>
        _offers?.IsFor(World.Construction, hand) == true ? _offers : new(_core.Supply, World.Construction, hand);

    /// <summary>The strand in hand goes on to what was clicked, or the player hears what stands in the way.</summary>
    private Task<bool> GoOnAsync(StrandHand hand, ToolClick click)
    {
        if (IsWhereItBegins(hand, click))
        {
            if (click.From is null) _strandBegan = click; // From here it can be dragged as well as clicked on.
            _status.Say(WordsAtItsStart(hand));
            return Task.FromResult(true);
        }
        var offers = OffersFor(hand);
        ConnectionAnswer? asked = click.Body is { } body ? offers.Admission.Drop(hand.End, body.Id)
            : click.Points is [var only] ? offers.Admission.Ask(new ConnectionPair(hand.End, only.End)) : null;
        if (asked?.Refusal is { } refusal)
        {
            Refuse(WhyRefused(refusal), click.Aim.At);
            return Task.FromResult(false);
        }
        if (asked?.Connections is [var link]) return HoldOrLayAsync(hand, link, offers.Machine);
        ShowNames(PartNow(click.Part)!);
        return Task.FromResult(false);
    }

    /// <summary>Whether this is the point, or the part, from which the strand in hand goes on. On that part only another point takes the
    /// strand.</summary>
    private static bool IsWhereItBegins(StrandHand hand, ToolClick click) =>
        click.Body is { } body ? body.Id == hand.End.Part : click.Points is [var only] && only.End == hand.End;

    /// <summary>A rope that has reached a guide with both sides free goes on from there, and the machine hears nothing yet. Everything else is
    /// laid now.</summary>
    /// <param name="link">The connection from the end of the strand to the point that the player has clicked.</param>
    /// <param name="machine">The machine with what is laid of the strand so far.</param>
    private Task<bool> HoldOrLayAsync(StrandHand hand, WorkshopConnection link, WorkshopConstruction machine)
    {
        ConnectionEnd source = new(link.Source, link.Output), target = new(link.Target, link.Input);
        var reached = hand.End == source ? target : source;
        var laid = hand with { Legs = hand.Legs.Add(new(hand.End, reached)) };
        var isRope = link.Domain == WorkshopConnectionDomain.Rope;
        if (!isRope || !IsGuide(reached) || machine.Connections.Any(other => IsEndOf(other, reached))) return LayAsync(laid, isRope ? reached : null);
        _tools.Hold(laid);
        _status.Tell(GoesOnWords(reached));
        return Task.FromResult(true);
    }

    /// <summary>Gives the machine all that is laid of the strand, as one change. The hand keeps what it had until the machine has answered, so a
    /// refusal leaves the strand as it was.</summary>
    /// <param name="knot">Where the next rope can go on in the same step of Undo.</param>
    private async Task<bool> LayAsync(StrandHand laid, ConnectionEnd? knot)
    {
        var accepted = false;
        _tools.Send(laid);
        try { accepted = await JoinAsync(laid.Legs, laid.RowBegan); }
        finally { _tools.Answered(accepted, accepted && knot is { } at ? new(at, _undo[^1].Revision) : null); }
        if (!accepted || _workshopUiRemoved) return accepted;
        var last = laid.Legs[^1];
        var leg = World.Construction.Connections.First(link => IsEndOf(link, last.One) && IsEndOf(link, last.Other));
        if (leg.Domain == WorkshopConnectionDomain.Rope && LooseEndsOf(leg) is { Length: > 0 } loose)
            _status.Tell($"{_status.Text} {LooseWords(loose, laid.End)}{(loose.Contains(laid.End) ? ClickToGoOn(laid.End) : "")}");
        else if (knot is { } end && NextClickBeginsAt(end))
            _status.Tell($"{_status.Text} Click {TitleOf(end.Part)} again to go on from there.");
        return true;
    }

    /// <summary>Whether a click on the part begins a strand at this end, and does not ask the player which point he means.</summary>
    private bool NextClickBeginsAt(ConnectionEnd end) => PartNow(end.Part) is { } part && _tools.Taken is { } domain
        && PointsOf(part, domain, BenchView.Of(_camera)).Where(point => Starts.Answer(point.End).Begins).ToArray() is [var only] && only.End == end;

    /// <summary>What is laid of the strand goes to the machine, as a rope with a loose end. It is a step of Undo for itself, so that Undo takes back
    /// this rope and not a row before it.</summary>
    private Task<bool> PutDownAsync()
    {
        if (_tools.Hand is { Legs.IsEmpty: false } hand) return LayAsync(hand with { RowBegan = null }, null);
        _tools.LetGo();
        return Task.FromResult(true);
    }

    /// <summary>Puts the strand in hand or the names away. What the machine has just refused is not sent again.</summary>
    private Task<bool> PutAwayAsync(WorkshopConnectionDomain domain)
    {
        _reason = null;
        if (_tools.Hand is not { } hand)
        {
            _tools.LetGo();
            SayWhatCanBeDone();
            return Task.FromResult(true);
        }
        if (!hand.Legs.IsEmpty && !_tools.Refused) return PutDownAsync();
        var words = hand.Legs.IsEmpty ? PutAwayWords(hand.Start, domain)
            : $"The {ConnectionKinds.Of(domain).Strand} is put away and nothing of it is laid. Choose where a new one starts.";
        _tools.LetGo();
        _status.Say(words);
        return Task.FromResult(true);
    }

    /// <summary>Whether the strand in hand is a rope that already lies over the guide where it goes on.</summary>
    private bool RunsOver(StrandHand hand) => !hand.Legs.IsEmpty || IsOpenEnd(hand.Start);

    /// <summary>Whether a rope on the bench ends loose at this point.</summary>
    private bool IsOpenEnd(ConnectionEnd end) => World.Construction.Connections.Any(link => IsEndOf(link, end)) && IsGuide(end);
}
