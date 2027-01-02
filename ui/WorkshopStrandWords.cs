using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Abstractions;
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
    /// <summary>Whether the last accepted change made a rope longer.</summary>
    private bool _ropeGrew;

    private StrandStarts Starts => _starts?.IsFor(World.Construction) == true ? _starts : _starts = new(_core.Supply, World.Construction);

    /// <summary>Goes on judging for this frame: the points that the strand in hand fits, or with none in hand those that can begin one. A strand
    /// that the machine checks fits nowhere else.</summary>
    private void JudgePoints(WorkshopConnectionDomain? taken)
    {
        if (_tools.Sent is not null) return;
        var before = (_offers, _offers?.Count, _starts, _starts?.Count);
        if (_tools.Hand is { } hand)
        {
            _offers = OffersFor(hand);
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
    /// because the change can make room for it, and the click is judged when that is done.</summary>
    private bool? MayBegin(ConnectionEnd end) => _line.IsEmpty ? Starts.Known(end)?.Begins : true;

    /// <summary>Begins a strand at the one of these points of a part that can begin one. The player chooses between several, and hears why
    /// there is none. True when one has begun.</summary>
    private bool BeginAt(IReadOnlyList<ToolPoint> points, ToolClick click, RopeKnot? knot)
    {
        var open = points.Where(point => Starts.Answer(point.End).Begins).ToArray();
        if (open.Length == 1) Begin(open[0].End, click, knot);
        else if (open.Length == 0) RefuseToBegin(points, click.Aim.At, click.Domain);
        else ShowNames(open[0].Part);
        return open.Length == 1;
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
                // The words for a full guide speak of the rope already.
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

    /// <summary>The words for a cause that lies with this end. A rope names the part that has no room, and a part that is set otherwise names the
    /// setting.</summary>
    private string WhyNot(WorkshopEditRejection cause, ConnectionEnd end)
    {
        if (cause == WorkshopEditRejection.RopeEndTaken) return $"{TitleOf(end.Part)} already has a rope running over it.";
        var why = ConnectionCauses.Text(cause);
        return cause == WorkshopEditRejection.InactivePort && PartNow(end.Part) is { } part ? $"{why} {HowToSwitchOn(part, end.Socket)}" : why;
    }

    /// <summary>What the player can do about a point that is switched off. A part of the puzzle keeps its settings.</summary>
    private string HowToSwitchOn(MachinePart part, PortId socket) => part.Locked ? WorkshopRejectionWords.FixedPart
        : World.Registry.Ports.Of(part.PartId).ToArray().Single(port => port.Id == socket).Availability is { } needed
            ? $"In its settings, {SettingWords(part.PartId, needed)}." : "";

    /// <summary>The setting and its value as the player reads them in the part's settings.</summary>
    private string SettingWords(PartId part, ChoicePredicate needed)
    {
        var setting = World.Registry.Definitions[part].Parameters.Single(row => new ParameterId(row.Key) == needed.Parameter);
        return $"set \"{setting.Label}\" to \"{setting.Options[needed.Option]}\"";
    }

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

    /// <summary>The parts that the player can still take from the list.</summary>
    private IEnumerable<PartId> LeftInTheList => _paletteRows.Select(row => row.Part).Where(part => !Remaining(part).Exhausted);

    /// <summary>The setting of a part on the bench that lets it take a strand from a point which is there and has room, or else the part of the
    /// list that goes best with such a point, and two parts of the list only when there is none.</summary>
    private string WorkOutWhatToPutDown(WorkshopConnectionDomain domain)
    {
        PartId[] list = [.. LeftInTheList];
        ConnectionSocket[] there = [.. _points.Where(point => Starts.Answer(point.End).Why is null).Select(point => new ConnectionSocket(InstanceOf(point.End.Part), point.Port))];
        var settable = World.Parts.Where(part => !part.Locked && InChosenLayer(part)).Select(part => InstanceOf(part.AuthoredId));
        if (LessonTools.BestSetting(World.Registry.Ports, domain, settable, World.Construction.Connections, there) is var (part, needed))
            return $" In the settings of {TitleOf(part)}, {SettingWords(part, needed)} first.";
        return LessonTools.BestPartner(World.Registry.Ports, domain, list, there) is { } partner ? $" Put down {TitleOf(partner)} first."
            : LessonTools.BestPair(World.Registry.Ports, domain, list) is var (gives, takes) ? $" Put down {TitleOf(gives)} and {TitleOf(takes)} first." : "";

        WorkshopGenericInstance InstanceOf(GpuBodyId id) => (WorkshopGenericInstance)World.Construction.Instances.Single(row => row.Id == id);
    }

    /// <summary>The line follows what is found out about the points, as long as it still says where a strand can start. When that is the same as
    /// before, nothing is said.</summary>
    private void SayWhereItStarts()
    {
        if (_tools.Held is null && _tools.Named is null && _status.Kind == LineKind.StrandStart && BuildStatus != _status.Text) SayWhatCanBeDone();
    }

    /// <summary>What the player can do with the strand in hand.</summary>
    private string HeldWords(StrandHand hand, WorkshopConnectionDomain domain) => RunsOver(hand)
        ? GoesOnWords(hand.End) : $"{ConnectionKinds.Of(domain).Word}: choose where it ends. {OnTheWayWords(hand.Start.Part, domain)}Escape puts it away.";

    /// <summary>Names a part that the strand can run over on its way: one on the bench that has no strand yet, or else one of the list.</summary>
    private string OnTheWayWords(GpuBodyId start, WorkshopConnectionDomain domain)
    {
        var here = World.Parts.Where(part => part.AuthoredId != start && InChosenLayer(part) && GuidesOf(part.PartId)
            .Any(guide => !World.Construction.Connections.Any(link => IsEndOf(link, new(part.AuthoredId, guide.Id))))).Select(part => part.PartId);
        PartId[] guides = [.. here.Concat(LeftInTheList.Where(part => GuidesOf(part).Any())).Take(1)];
        return guides is [var guide] ? $"It may run over {TitleOf(guide)} on the way. " : "";

        IEnumerable<WorkshopPort> GuidesOf(PartId part) =>
            World.Registry.Ports.Of(part).ToArray().Where(port => port.Domain == domain && port.AttachmentRole == RopeAttachmentRole.Guide);
    }

    private string GoesOnWords(ConnectionEnd held) => $"The rope runs over {TitleOf(held.Part)}. Choose where it goes on. Escape leaves the end loose.";

    /// <summary>The answer to a press on the point, or the part, where the strand in hand begins.</summary>
    private string WordsAtItsStart(StrandHand hand) => RunsOver(hand) ? GoesOnWords(hand.End)
        : "This is where it begins. Choose where it ends. Escape puts it away.";

    /// <summary>What has become of the strand without a leg that the player has put away.</summary>
    private string PutAwayWords(ConnectionEnd start, WorkshopConnectionDomain domain) => IsOpenEnd(start)
        ? LooseWords(LooseEndsOf(World.Construction.Connections.First(link => IsEndOf(link, start))), start) + ClickToGoOn(start)
        : $"The {ConnectionKinds.Of(domain).Strand} is put away. Choose where a new one starts.";

    private string ClickToGoOn(ConnectionEnd end) => $" Click {TitleOf(end.Part)} to go on.";

    private bool IsGuide(ConnectionEnd end) => IsGuide(World.Construction.Instances.Single(part => part.Id == end.Part).PartId, end.Socket);

    private static bool IsEndOf(WorkshopConnection link, ConnectionEnd end) =>
        new ConnectionEnd(link.Source, link.Output) == end || new ConnectionEnd(link.Target, link.Input) == end;

    /// <summary>The ends of the rope with this leg that lie at a guide, where nothing holds them.</summary>
    private ConnectionEnd[] LooseEndsOf(WorkshopConnection leg)
    {
        var rope = RopeWith(leg, World.Construction) ?? throw new InvalidOperationException("The rope is not on the bench.");
        return [.. new[] { rope.Attachments[0], rope.Attachments[^1] }.Select(end => new ConnectionEnd(end.Body, end.Socket)).Where(IsGuide)];
    }

    /// <summary>The rope with this leg, from end to end; null when this machine has no such leg.</summary>
    private RopeTopology.Route? RopeWith(WorkshopConnection leg, WorkshopConstruction machine)
    {
        var parts = machine.Instances.ToDictionary(part => part.Id, part => part.PartId);
        return RopeTopology.Compile(machine.Connections,end => World.Registry.Ports.Attachment(parts[end.Body], end.Socket))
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
