using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What becomes of the strand in hand: it goes on over guides, it is laid as one change, or it is put away
/// (player-experience.md, "Connections").</summary>
public partial class Workshop
{
    /// <summary>The strand that the last press with the tool has finished.</summary>
    /// <param name="Changes">The state of the hand after that press.</param>
    /// <param name="Press">The number of that press.</param>
    private readonly record struct LastLaid(LaidStrand Strand, int Changes, int Press);

    private LastLaid? _lastLaid;
    /// <summary>How many presses the tools have had.</summary>
    private int _toolPresses;

    /// <summary>The strand that the press just before this one has finished.</summary>
    private LaidStrand? JustLaid => _lastLaid is { } last && last.Changes == _tools.Changes && last.Press + 1 == _toolPresses ? last.Strand : null;

    /// <summary>What this strand fits on the machine on the bench.</summary>
    private StrandOffers OffersFor(StrandHand hand) =>
        _offers?.IsFor(World.Construction, hand) == true ? _offers : new(_core.Supply, World.Construction, hand);

    /// <summary>The second point completes what the player asks for: the strand leaves the hand, and nothing done with the hand afterwards
    /// changes it. In its turn it goes on or is laid. If that is refused, the strand comes back to a hand that is free, and the page says why.</summary>
    private void AskToJoin(StrandHand hand, MachinePart part, Vector2 at, Func<ConnectionAdmission, ConnectionAnswer> question)
    {
        var (tool, end) = (_tools.Taken, part.AuthoredId);
        _tools.LetGo();
        var left = new LastLaid(new(), _tools.Changes, _toolPresses);
        _lastLaid = left;
        if (!_line.IsEmpty) _status.Text = "This is connected as soon as the last change is done.";
        AskToBuild(async () =>
        {
            if (!hand.Points.Select(point => point.Part).Append(end).All(IsThere)) { SayNotDone("This part is no longer there, so nothing was connected."); return false; }
            var offers = OffersFor(hand);
            var answer = question(offers.Admission);
            if ((offers.Refusal ?? answer.Refusal) is { } refusal) { Refuse(WhyRefused(refusal), at); return false; }
            if (answer.Connections.Length == 1) return await GoOnAsync(hand, answer.Connections[0], offers.Machine, left);
            if (TakeBack(hand, tool)) ShowNames(part);
            else SayNotDone($"{part.Definition.Title} has more than one point, so nothing was connected.");
            return false;
        }, () => TakeBack(hand, tool), ofThisMachine: true);

        bool IsThere(GpuBodyId id) => World.Construction.Instances.Any(instance => instance.Id == id);
    }

    /// <summary>Takes the strand in hand again if the player still has its tool and nothing else in hand.</summary>
    private bool TakeBack(StrandHand hand, WorkshopConnectionDomain? tool)
    {
        if (_tools.Taken != tool || _tools.Hand is not null) return false;
        _tools.Hold(hand);
        return true;
    }

    /// <summary>A rope that has reached a guide with both sides free goes on from there in the hand that laid it, and the machine hears nothing
    /// yet. Everything else is laid now, and so is that rope when the player has begun something else in the meantime.</summary>
    /// <param name="link">The connection from the end of the strand to the point that the player has pressed.</param>
    /// <param name="machine">The machine with what is laid of the strand so far.</param>
    /// <param name="left">What the press that asked for this has left.</param>
    private Task<bool> GoOnAsync(StrandHand hand, WorkshopConnection link, WorkshopConstruction machine, LastLaid left)
    {
        ConnectionEnd source = new(link.Source, link.Output), target = new(link.Target, link.Input);
        var reached = hand.End == source ? target : source;
        var laid = hand with { Legs = hand.Legs.Add(new(hand.End, reached)) };
        var isRope = link.Domain == WorkshopConnectionDomain.Rope;
        if (isRope && IsGuide(reached) && !machine.Connections.Any(other => IsEndOf(other, reached)) &&
            _tools.Changes == left.Changes && _line.Next is null && CanEdit)
        {
            _tools.Hold(laid);
            _status.Text = GoesOnWords(reached);
            return Task.FromResult(true);
        }
        if (isRope) left.Strand.Knot = reached;
        return LayAsync(laid, left.Strand);
    }

    /// <summary>Gives the machine all that is laid of the strand, as one change.</summary>
    /// <param name="left">What this strand leaves for the next one.</param>
    private async Task<bool> LayAsync(StrandHand laid, LaidStrand left)
    {
        if (!await JoinAsync(laid.Legs, laid.RowBegan)) return false;
        if (_workshopUiRemoved) return true;
        left.Before = _undo[^1].Revision;
        var last = laid.Legs[^1];
        var leg = World.Construction.Connections.First(link => IsEndOf(link, last.One) && IsEndOf(link, last.Other));
        if (leg.Domain != WorkshopConnectionDomain.Rope || LooseEndsOf(leg) is not { Length: > 0 } loose) return true;
        _status.Text += " " + LooseWords(loose, laid.End) + (loose.Contains(laid.End) ? ClickToGoOn(laid.End) : "");
        return true;
    }

    /// <summary>Puts the strand in hand away at the press of a command, before that command stands in the line: what is laid of the strand goes to
    /// the machine first, as a rope with a loose end. It is a step of Undo for itself, so that Undo takes back this rope and not a row before it.</summary>
    private void PutStrandDown()
    {
        var (hand, tool) = (_tools.Hand, _tools.Taken);
        _tools.LetGo();
        if (hand is null || hand.Legs.IsEmpty) return;
        AskToBuild(() => LayAsync(hand with { After = null }, new()), () => TakeBack(hand, tool), ofThisMachine: true);
    }

    /// <summary>Puts the strand in hand and the names away. False when there was neither.</summary>
    private bool PutStrandAway(WorkshopConnectionDomain domain)
    {
        if (_tools.Hand is null && _tools.Named is null) return false;
        _reason = null;
        if (_tools.Hand is { Legs.IsEmpty: false }) PutStrandDown();
        else
        {
            var words = _tools.Hand is { } hand ? PutAwayWords(hand.Start, domain) : null;
            _tools.LetGo();
            if (words is null) SayWhatCanBeDone();
            else _status.Text = words;
        }
        return true;
    }

    /// <summary>Whether the strand in hand is a rope that already lies over the guide where it goes on.</summary>
    private bool RunsOver(StrandHand hand) => !hand.Legs.IsEmpty || IsOpenEnd(hand.Start);

    /// <summary>Whether a rope on the bench ends loose at this point.</summary>
    private bool IsOpenEnd(ConnectionEnd end) => World.Construction.Connections.Any(link => IsEndOf(link, end)) && IsGuide(end);
}
