using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>Where a strand can begin and what the page says about it, how a rope goes on over a pulley, and which strand a row of the panel
/// means (player-experience.md, "Connections").</summary>
public partial class Workshop
{
    private const string NothingFitsYet = "Nothing on the bench fits here yet.";

    private StrandStarts? _starts;
    /// <summary>Rises whenever a point has been judged, so that the marks are drawn again.</summary>
    private int _judgements;
    /// <summary>What the line last said about where a strand can start.</summary>
    private string? _startWords;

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

    /// <summary>Begins a strand at the one of these points of a part that can begin one. The player chooses between several, and hears why
    /// there is none. While a change is under way each may begin, because the change can make room for it.</summary>
    private void BeginAt(IReadOnlyList<ToolPoint> points, Godot.Vector2 at, WorkshopConnectionDomain domain)
    {
        var open = points.Where(point => !_line.IsEmpty || Starts.Answer(point.End).Begins).ToArray();
        if (open.Length == 1) Begin(open[0].End, at, domain);
        else if (open.Length > 1) ShowNames(open[0].Part);
        else Refuse(points.Select(WhyItCannotBegin).FirstOrDefault(why => why is not null) ?? NothingFitsYet, at);
    }

    private string? WhyItCannotBegin(ToolPoint point) => Starts.Answer(point.End).Why is not { } why ? null
        : point.Port.Domain == WorkshopConnectionDomain.Rope ? RopeIsFull(point.End) : ConnectionCauses.Text(why.Cause);

    private string RopeIsFull(ConnectionEnd end) => TitleOf(end.Part) + (IsGuide(end) ? " already has a rope running over it." : " already has a rope.");

    /// <summary>Why two points are not connected. A rope names the part that has no room.</summary>
    private string WhyRefused(ConnectionRefusal refusal) => refusal.Cause == WorkshopEditRejection.RopeEndTaken
        ? RopeIsFull(refusal.Fault == ConnectionFault.First ? refusal.First : refusal.Second) : ConnectionCauses.Text(refusal.Cause);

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
        var advice = LessonTools.FirstPair(World.Registry.Ports, domain, _paletteRows.Select(row => row.Part).Where(part => !Remaining(part).Exhausted)) is var (one, other)
            ? $" Put down {World.Registry.Definitions[one].Title} or {World.Registry.Definitions[other].Title} first." : "";
        return $"Nothing {(_buildView ? "at this depth" : "here")} can be joined by a {strand} yet.{advice}";
    }

    /// <summary>The line follows what is found out about the points, as long as it still says where a strand can start.</summary>
    private void SayWhereItStarts(WorkshopConnectionDomain domain)
    {
        if (_tools.Held is not null || _tools.Named is not null) return;
        var words = StartWords(domain);
        if (_status.Text == _startWords || _status.Text == AskForStart(domain)) _status.Text = words;
        _startWords = words;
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
        ? $"The rope ends loose at {TitleOf(held.Part)}. Click {TitleOf(held.Part)} to go on."
        : $"The {ConnectionKinds.Of(domain).Strand} is put away. Choose where a new one starts.";

    /// <summary>Puts the strand in hand and the names away. False when there was neither.</summary>
    private bool PutStrandAway(WorkshopConnectionDomain domain)
    {
        if (_tools.Held is null && _tools.Named is null) return false;
        var words = _tools.Held is { } held ? PutAwayWords(held, domain) : null;
        _tools.LetGo();
        _reason = null;
        _status.Text = words ?? StartWords(domain);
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
        if (!await ReconnectAsync(link, true)) return false;
        if (link.Domain != WorkshopConnectionDomain.Rope || _workshopUiRemoved) return true;
        ConnectionEnd source = new(link.Source, link.Output), target = new(link.Target, link.Input);
        var reached = held == source ? target : source;
        var loose = LooseEndsOf(link);
        if (loose.Contains(reached) && _tools.Changes == handAsLeft && _line.Next is null && CanEdit)
        {
            _tools.Hold(reached);
            _status.Text = _status.Text == RopeGrew ? $"{RopeGrew} {BuildStatus}" : BuildStatus;
        }
        else _status.Text += LooseWords(loose, reached);
        return true;
    }

    /// <summary>The ends of the rope with this leg that lie at a guide, where nothing holds them.</summary>
    private ConnectionEnd[] LooseEndsOf(WorkshopConnection leg)
    {
        var parts = World.Construction.Instances.ToDictionary(part => part.Id, part => part.PartId);
        var rope = RopeTopology.Compile(World.Construction.Connections, end => World.Registry.Ports.Attachment(parts[end.Body], end.Socket))
            .Single(route => route.Spans.Any(span => span.Joins(leg)));
        return [.. new[] { rope.Attachments[0], rope.Attachments[^1] }.Select(end => new ConnectionEnd(end.Body, end.Socket)).Where(IsGuide)];
    }

    private string LooseWords(ConnectionEnd[] loose, ConnectionEnd reached) => loose switch
    {
        [] => "",
        [var only] => only == reached ? $" The rope ends loose at {TitleOf(only.Part)}." : $" The other end is still loose at {TitleOf(only.Part)}.",
        _ => " Both ends are still loose."
    };

    /// <summary>The connection that the row at hand takes away: the row under the pointer or the one that the keyboard has reached.</summary>
    private WorkshopConnection? ConnectionAtHand()
    {
        if (!Builds || _partButtons.Count == 0 || ButtonAtHand() is not { } button) return null;
        foreach (var (use, row) in _partButtons) if (row == button) return use.Connection;
        return null;
    }

    /// <summary>How a strand is drawn.</summary>
    /// <param name="meant">Whether a row of the panel means this strand, which then alone has its strength. Null while no row is at hand.</param>
    private StrandLook StrandLookOf(WorkshopConnectionDomain domain, bool? meant)
    {
        var kind = ConnectionKinds.Of(domain);
        return new(kind.Colour with { A = meant is { } it ? it ? 1f : UnusedOpacity : StrandOpacity(domain) }, kind.StrandRadius);
    }
}
