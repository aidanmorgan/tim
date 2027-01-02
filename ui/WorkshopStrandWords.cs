using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>Where a strand can begin and what the page says about it, and how a rope goes on over a pulley
/// (player-experience.md, "Connections").</summary>
public partial class Workshop
{
    private const string NothingFitsYet = "Nothing on the bench fits here yet.";

    /// <summary>What the advice about parts to put down depends on.</summary>
    /// <param name="Points">What the points on the page were chosen for, without the view.</param>
    /// <param name="Starts">What is judged of the points of this machine. Another machine has another one.</param>
    /// <param name="List">The parts of the level's list, with how many there are of each.</param>
    private readonly record struct AdviceFor(MarksFor Points, StrandStarts Starts, IReadOnlyDictionary<PartId, PartAllowance>? List);

    private (AdviceFor For, string Words)? _advice;
    private StrandStarts? _starts;
    /// <summary>Rises whenever a point has been judged, so that the marks are drawn again.</summary>
    private int _judgements;
    /// <summary>The state of the status line when it last said where a strand can start; null when it last said something else that can be
    /// done.</summary>
    private int? _startSaid;
    /// <summary>Whether the last accepted change made a rope longer.</summary>
    private bool _ropeGrew;

    private StrandStarts Starts => _starts?.IsFor(World.Construction) == true ? _starts : _starts = new(_core.Supply, World.Construction);

    /// <summary>Goes on judging for this frame: the points that the strand in hand fits, or with none in hand those that can begin one.</summary>
    private void JudgePoints(WorkshopConnectionDomain? taken)
    {
        var before = (_offers, _offers?.Count, _starts, _starts?.Count);
        if (_tools.Held is { } held)
        {
            if (_offers?.IsFor(World.Construction, held) != true) _offers = new(_core.Supply, World.Construction, held);
            _offers.Judge(JudgingTime);
        }
        else
        {
            _offers = null;
            if (taken is null) _starts = null;
            else Starts.Judge(_points.Select(point => point.End), JudgingTime);
        }
        if (before != (_offers, _offers?.Count, _starts, _starts?.Count)) _judgements++;
    }

    private bool CannotBegin(ConnectionEnd end) => _starts?.Known(end) is { Begins: false };

    /// <summary>Whether a click may begin a strand at this point; null while that is not judged. While a change is under way each may begin,
    /// because the change can make room for it.</summary>
    private bool? MayBegin(ConnectionEnd end) => _line.IsEmpty ? Starts.Known(end)?.Begins : true;

    /// <summary>Begins a strand at the one of these points of a part that can begin one. The player chooses between several, and hears why
    /// there is none.</summary>
    private void BeginAt(IReadOnlyList<ToolPoint> points, Godot.Vector2 at, WorkshopConnectionDomain domain)
    {
        if (_line.IsEmpty)
            foreach (var point in points) Starts.Answer(point.End);
        var open = points.Where(point => MayBegin(point.End) == true).ToArray();
        if (open.Length == 1) Begin(open[0].End, at, domain);
        else if (open.Length > 1) ShowNames(open[0].Part);
        else RefuseToBegin(points, at, domain);
    }

    /// <summary>Says why no strand can begin at these points. Where a connection takes the room, that one is chosen, so that the player can take
    /// it away.</summary>
    private void RefuseToBegin(IReadOnlyList<ToolPoint> points, Godot.Vector2 at, WorkshopConnectionDomain domain)
    {
        foreach (var point in points)
        {
            if (Starts.Answer(point.End).Why is not { } cause) continue;
            var why = WhyNot(cause, point.End);
            if (IsTaken(cause) && World.Construction.Connections.Where(link => link.Domain == domain && IsEndOf(link, point.End)).ToArray() is [var there, ..])
            {
                ChooseStrand(StrandOf(there));
                // The words for a full rope end speak of the rope already.
                var it = cause == WorkshopEditRejection.RopeEndTaken ? "It": $"The {ConnectionKinds.Of(domain).Strand}";
                why += $" {it} is chosen now, and Remove takes it away.";
            }
            Refuse(why, at);
            return;
        }
        Refuse(NothingFitsYet, at);
    }

    /// <summary>Whether a point is refused because of the connection that it has already.</summary>
    private static bool IsTaken(WorkshopEditRejection cause) => cause is WorkshopEditRejection.AlreadyConnected or WorkshopEditRejection.RopeEndTaken or WorkshopEditRejection.PowerInputSupplied
        or WorkshopEditRejection.DriveInputTaken or WorkshopEditRejection.DriveOutputTaken or WorkshopEditRejection.LevelInputFollowsOneLevel
        or WorkshopEditRejection.LevelIntoPulsedInput;

    /// <summary>Why two points are not connected.</summary>
    private string WhyRefused(ConnectionRefusal refusal) => WhyNot(refusal.Cause, refusal.Fault == ConnectionFault.First ? refusal.First : refusal.Second);

    /// <summary>The names of the ends of the connections on the bench.</summary>
    private SocketWords Sockets => new(World.Registry.Ports, TitleOf, World.Construction.Instances);

    /// <summary>The words for a cause that lies with this end. A rope names the part that has no room.</summary>
    private string WhyNot(WorkshopEditRejection cause, ConnectionEnd end) => cause != WorkshopEditRejection.RopeEndTaken ? ConnectionCauses.Text(cause)
        : TitleOf(end.Part) + (IsGuide(end) ? " already has a rope running over it." : " already has a rope.");

    /// <summary>What a taken tool asks for, or that it has nothing to do here.</summary>
    private string StartWords(WorkshopConnectionDomain domain) => NothingToStart(domain) ?? AskForStart(domain);

    private static string AskForStart(WorkshopConnectionDomain domain) =>
        $"{ConnectionKinds.Of(domain).Word}: choose where it starts. Escape leaves the tool.";

    /// <summary>The words for a tool with nothing to do: all its points are judged and none can begin a strand. Null while that is not so.</summary>
    private string? NothingToStart(WorkshopConnectionDomain domain)
    {
        if (_marksFor?.Domain != domain || _starts?.IsFor(World.Construction) != true || !_points.All(point => CannotBegin(point.End))) return null;
        var strand = ConnectionKinds.Of(domain).Strand;
        if (World.Construction.Connections.Any(link => link.Domain == domain && _points.Any(point => IsEndOf(link, point.End))))
            return $"Every {strand} that fits {(_buildView ? "at this depth" : "here")} is laid.";
        return $"Nothing {(_buildView ? "at this depth" : "here")} can be joined by a {strand} yet.{WhatToPutDown(domain)}";
    }

    /// <summary>The advice for this tool on this machine. It goes through every pair of the list, so it is kept until something that it depends on
    /// is another: the view is not among that.</summary>
    private string WhatToPutDown(WorkshopConnectionDomain domain)
    {
        var asked = new AdviceFor(_marksFor!.Value with { View = default }, Starts, _listedInventory);
        if (_advice is not { } known || known.For != asked) _advice = known = (asked, WorkOutWhatToPutDown(domain));
        return known.Words;
    }

    /// <summary>The part of the list that goes best with a point which is there and has room, and two parts of the list only when there is none.</summary>
    private string WorkOutWhatToPutDown(WorkshopConnectionDomain domain)
    {
        PartId[] list = [.. _paletteRows.Select(row => row.Part).Where(part => !Remaining(part).Exhausted)];
        ConnectionSocket[] there = [.. _points.Where(point => Starts.Answer(point.End).Why is null).Select(point =>
            new ConnectionSocket((WorkshopGenericInstance)World.Construction.Instances.Single(part => part.Id == point.End.Part), point.Port))];
        return LessonTools.BestPartner(World.Registry.Ports, domain, list, there) is { } partner ? $" Put down {TitleOf(partner)} first."
            : LessonTools.BestPair(World.Registry.Ports, domain, list) is var (gives, takes) ? $" Put down {TitleOf(gives)} and {TitleOf(takes)} first." : "";
    }

    /// <summary>The line follows what is found out about the points, as long as it still says where a strand can start. When that is the same as
    /// before, nothing is said.</summary>
    private void SayWhereItStarts()
    {
        if (_tools.Held is null && _tools.Named is null && _startSaid == _status.Said && BuildStatus != _status.Text) SayWhatCanBeDone();
    }

    /// <summary>What the player can do with the strand in hand.</summary>
    private string HeldWords(ConnectionEnd held, WorkshopConnectionDomain domain) => RunsOver(held)
        ? GoesOnWords(held) : $"{ConnectionKinds.Of(domain).Word}: choose where it ends. Escape puts it away.";

    private string GoesOnWords(ConnectionEnd held) => $"The rope runs over {TitleOf(held.Part)}. Choose where it goes on. Escape leaves the end loose.";

    /// <summary>The answer to a press on the point, or the part, where the strand in hand begins.</summary>
    private string WordsAtItsStart(ConnectionEnd held) => RunsOver(held) ? GoesOnWords(held)
        : "This is where it begins. Choose where it ends. Escape puts it away.";

    /// <summary>What has become of the strand that the player has put away.</summary>
    private string PutAwayWords(ConnectionEnd held, WorkshopConnectionDomain domain) => RunsOver(held)
        ? $"{LooseWords(LooseEndsOf(World.Construction.Connections.First(link => IsEndOf(link, held))), held)} Click {TitleOf(held.Part)} to go on."
        : $"The {ConnectionKinds.Of(domain).Strand} is put away. Choose where a new one starts.";

    /// <summary>Puts the strand in hand and the names away. False when there was neither.</summary>
    private bool PutStrandAway(WorkshopConnectionDomain domain)
    {
        if (_tools.Held is null && _tools.Named is null) return false;
        var words = _tools.Held is { } held ? PutAwayWords(held, domain) : null;
        _tools.LetGo();
        _reason = null;
        if (words is null) SayWhatCanBeDone();
        else _status.Text = words;
        return true;
    }

    /// <summary>Whether the strand in hand is a rope that already lies over the guide where it goes on.</summary>
    private bool RunsOver(ConnectionEnd held) => World.Construction.Connections.Any(link => IsEndOf(link, held)) && IsGuide(held);

    private bool IsGuide(ConnectionEnd end) => IsGuide(World.Construction.Instances.Single(part => part.Id == end.Part).PartId, end.Socket);

    private static bool IsEndOf(WorkshopConnection link, ConnectionEnd end) =>
        new ConnectionEnd(link.Source, link.Output) == end || new ConnectionEnd(link.Target, link.Input) == end;

    /// <summary>Connects the two points. A rope that has reached a guide with a free side goes on from there in the hand that laid it, unless
    /// the player has begun something else in the meantime.</summary>
    /// <param name="handAsLeft">The state of the hand after the press that asked for this.</param>
    private async Task<bool> LayAsync(ConnectionEnd held, WorkshopConnection link, int handAsLeft)
    {
        _ropeGrew = false;
        if (!await ConnectAsync(link)) return false;
        if (link.Domain != WorkshopConnectionDomain.Rope || _workshopUiRemoved) return true;
        ConnectionEnd source = new(link.Source, link.Output), target = new(link.Target, link.Input);
        var reached = held == source ? target : source;
        var loose = LooseEndsOf(link);
        if (loose.Contains(reached) && _tools.Changes == handAsLeft && _line.Next is null && CanEdit)
        {
            _tools.Hold(reached);
            _status.Text = _ropeGrew ? $"{RopeGrew} {BuildStatus}" : BuildStatus;
        }
        else if (loose.Length > 0) _status.Text += " " + LooseWords(loose, reached);
        return true;
    }

    /// <summary>The ends of the rope with this leg that lie at a guide, where nothing holds them.</summary>
    private ConnectionEnd[] LooseEndsOf(WorkshopConnection leg)
    {
        var rope = RopeWith(leg) ?? throw new InvalidOperationException("The rope is not on the bench.");
        return [.. new[] { rope.Attachments[0], rope.Attachments[^1] }.Select(end => new ConnectionEnd(end.Body, end.Socket)).Where(IsGuide)];
    }

    /// <summary>The rope with this leg, from end to end; null when the machine on the bench has no such leg.</summary>
    private RopeTopology.Route? RopeWith(WorkshopConnection leg)
    {
        var parts = World.Construction.Instances.ToDictionary(part => part.Id, part => part.PartId);
        return RopeTopology.Compile(World.Construction.Connections, end => World.Registry.Ports.Attachment(parts[end.Body], end.Socket))
            .SingleOrDefault(route => route.Spans.Any(span => span.Joins(leg)));
    }

    /// <summary>The words for a rope with one loose end or two, told from the end that the player has just <paramref name="reached"/>.</summary>
    private string LooseWords(ConnectionEnd[] loose, ConnectionEnd reached) => loose is not [var only] ? "Both ends are still loose."
        : only == reached ? $"The rope ends loose at {TitleOf(only.Part)}." : $"The other end is still loose at {TitleOf(only.Part)}.";

    /// <summary>How a strand is drawn: while a tool is taken those of its kind stand in front of the parts, as its points do, and the others are
    /// pale.</summary>
    private StrandLook StrandLookOf(WorkshopConnectionDomain domain)
    {
        var (kind, tool) = (ConnectionKinds.Of(domain), ToolInUse);
        return new(kind.Colour with { A = tool is null || tool == domain ? 1f : UnusedOpacity }, kind.StrandRadius, tool == domain);
    }
}
