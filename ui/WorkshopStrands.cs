using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>Laying a strand with a tool: the marks of its points, the strand in hand, and what a press does with both
/// (player-experience.md, rules 1, 2, 5 and 6).</summary>
public partial class Workshop
{
    /// <summary>Let go this near to where it began, a strand stays in hand.</summary>
    private const float StaysInHand = 10;
    /// <summary>A reason stands until the pointer has gone this far.</summary>
    private const float ReasonStays = BenchPoints.Apart;

    /// <summary>A point of the taken tool's kind. The only one of its part goes by the part's name.</summary>
    private readonly record struct ToolPoint(ConnectionEnd End, MachinePart Part, WorkshopPort Port, Vector2 At, bool Only)
    {
        public string Words => Only ? Part.Definition.Title : $"{Part.Definition.Title}: {Port.Presentation.Label}";
    }

    /// <summary>What the marks were placed for. The machines that were on the bench are counted, because comparing two takes long.</summary>
    /// <param name="Layer">The layer that the front view shows.</param>
    /// <param name="Kept">In the front view, the part where the strand in hand begins. Its points stay when the layer changes.</param>
    private readonly record struct MarksFor(WorkshopConnectionDomain Domain, int Machine, bool Changing, GpuBodyId? Named, float? Layer, GpuBodyId? Kept, BenchView View);
    /// <summary>What the marks were drawn for.</summary>
    private readonly record struct MarksSeen(MarksFor? Marks, BenchPage Page, ConnectionEnd? Held, int Judged, AimedPoint? Aimed, MarkedNames? Named);
    /// <summary>What a click at the pointer is for: a point with its mark. A mark for several points means none of them, and a point behind a
    /// panel has no mark.</summary>
    private readonly record struct AimedPoint(int? Mark, int? Point);
    /// <summary>What decides which mark or part lies under the pointer.</summary>
    private readonly record struct PointerFor(Vector2 At, MarksFor? Marks, BenchPage Page, bool Turns);
    /// <summary>What moves with the pointer was drawn for this. While it stays the same nothing is drawn again, because Godot takes every
    /// write for a change of the picture.</summary>
    private readonly record struct HandSeen(StrandInHand? Strand, WordsAtHand? Words);
    private readonly record struct StrandInHand(WorkshopConnectionDomain Domain, Vector2 From, Vector2 To);
    private readonly record struct WordsAtHand(string Words, Vector2 At, Vector2? Mark, Vector2 Page, bool Refused);
    /// <summary>Why something was not done, and where that stands on the page. It goes when the pointer has gone away from
    /// <paramref name="Pointer"/>.</summary>
    private readonly record struct Reason(string Words, Vector2 At, Vector2 Pointer);
    /// <summary>Where the player was at the last press: at a panel, on the bench, or at the keyboard.</summary>
    private enum AskedFrom { Panel, Bench, Keyboard }

    private readonly BenchDrawing _drawing = new() { Name = "ConnectionPoints" };
    /// <summary>The parts that the tool, or the strand in hand, has no use for.</summary>
    private readonly HashSet<MachinePart> _unused = [];
    private ImmutableArray<ToolPoint> _points = [];
    private ImmutableArray<SocketMark> _marks = [];
    private Vector2[] _markPlaces = [];
    /// <summary>In which direction from their marks the names stand that are on the page.</summary>
    private Dictionary<ConnectionEnd, int> _nameDirections = [];
    private (PointerFor For, TakenPlace Place) _underPointer;
    /// <summary>The view of the frame before. In another view the picture still moves.</summary>
    private BenchView _viewBefore;
    private (WorkshopInstances? Parts, int Count) _machine;
    private MarksFor? _marksFor;
    private MarksSeen _marksSeen;
    private HandSeen _handSeen;
    private BenchPage _benchPage = new(Vector2.Zero, []);
    private StrandOffers? _offers;
    private Vector2 _pointer;
    private Vector2? _strandBegan;
    private Reason? _reason;
    private AskedFrom _askedFrom;
    /// <summary>How much the status line had said with the last refusal.</summary>
    private int? _refusedSaid;
    /// <summary>Whether the status line still says the last refusal.</summary>
    private bool ShowsRefusal => _status.Said == _refusedSaid;

    /// <summary>For how long of each frame the points are judged.</summary>
    internal TimeSpan JudgingTime { get; set; } = TimeSpan.FromMilliseconds(8);

    private void RefreshStrands()
    {
        var taken = ToolInUse;
        if (_tools.Held is { } start && !World.Parts.Any(part => part.AuthoredId == start.Part)) _tools.LetGo();
        if (_reason is { } reason && _pointer.DistanceTo(reason.Pointer) > ReasonStays) _reason = null;
        PlaceMarks(taken);
        JudgePoints(taken);
        var view = BenchView.Of(_camera);
        var turns = _orbiting || view != _viewBefore;
        _viewBefore = view;
        var aimed = taken is not null && GetViewport().GuiGetHoveredControl() is null ? AimedNow(turns) : null;
        FollowMarkedParts();
        var seen = new MarksSeen(_marksFor, _benchPage, _tools.Held, _judgements, aimed, _markedNames);
        if (seen != _marksSeen)
        {
            _marksSeen = seen;
            PaintMarks(aimed?.Mark);
            FadeParts(taken);
            if (taken is not null) SayWhereItStarts();
        }
        PaintHand(aimed);
    }

    /// <summary>What a click takes now, by the rule of the click itself: the mark under the pointer, or the point that a part takes there. While
    /// the view turns only the marks count: each picture of it would need the outlines of all parts again.</summary>
    private AimedPoint? AimedNow(bool turns)
    {
        var pointer = new PointerFor(_pointer, _marksFor, _benchPage, turns);
        if (_underPointer.For != pointer) _underPointer = (pointer, turns ? MarkAt(_pointer, _markPlaces) ?? default : TakenAt(AimAt(_pointer), _markPlaces));
        var place = _underPointer.Place;
        if (place.Target == BenchTarget.Point) return new(place.Index, _marks[place.Index].Sockets is [var only] ? only : null);
        if (_pointedStrand is not null || place.Part is not { } part || PointTakenOn(part) is not { } point) return null;
        var mark = _marks.Select((row, index) => (row, index)).Where(row => row.row.Sockets.Contains(point)).Select(row => (int?)row.index).FirstOrDefault();
        return new(mark, point);
    }

    /// <summary>The one point of this part that a click on its body takes. None where several fit, and none while one is not judged yet.</summary>
    private int? PointTakenOn(MachinePart part)
    {
        if (_tools.Held?.Part == part.AuthoredId) return null;
        int? taken = null;
        for (var i = 0; i < _points.Length; i++)
        {
            if (_points[i].End.Part != part.AuthoredId) continue;
            var fits = _tools.Held is not null ? _offers?.Fits(_points[i].End) : MayBegin(_points[i].End);
            if (fits is null || (fits == true && taken is not null)) return null;
            if (fits == true) taken = i;
        }
        return taken;
    }

    private void PlaceMarks(WorkshopConnectionDomain? taken)
    {
        if (taken is not { } domain)
        {
            (_marksFor, _points, _marks, _markPlaces) = (null, [], [], []);
            return;
        }
        if (!ReferenceEquals(_machine.Parts, World.Construction.Instances)) _machine = (World.Construction.Instances, _machine.Count + 1);
        var wanted = new MarksFor(domain, _machine.Count, Checks, _tools.Named, _buildView ? (float)_depth.Value : null,
            _buildView ? _tools.Held?.Part : null, BenchView.Of(_camera));
        var page = BenchPageNow();
        var samePage = page.IsSameAs(_benchPage);
        if (samePage && _marksFor == wanted) return;
        if (!samePage) _benchPage = page;
        _marksFor = wanted;
        _points = [.. World.Parts.Where(part => InChosenLayer(part) || part.AuthoredId == wanted.Kept).SelectMany(part => PointsOf(part, domain, wanted.View))];
        var parts = _points.Select(point => point.End.Part).Distinct().Select((part, place) => (part, place)).ToDictionary(row => row.part, row => row.place);
        int? spread = _tools.Named is { } named && parts.TryGetValue(named, out var chosen) ? chosen : null;
        _marks = SocketMarks.Place(_benchPage, _points.Select(point => new SocketSpot(parts[point.End.Part], point.At)).ToArray(), spread);
        _markPlaces = [.. _marks.Select(mark => mark.At)];
    }

    /// <summary>The points of this kind that a part has switched on now.</summary>
    private IEnumerable<ToolPoint> PointsOf(MachinePart part, WorkshopConnectionDomain domain, BenchView view)
    {
        if (World.Construction.Instances.FirstOrDefault(row => row.Id == part.AuthoredId) is not WorkshopGenericInstance instance) return [];
        var ports = World.Registry.Ports.Of(part.PartId).ToArray().Where(port => port.Domain == domain && port.IsAvailable(instance)).ToArray();
        return ports.Select(port =>
        {
            var place = World.Registry.Ports.LocalPosition(instance, port.Id);
            return new ToolPoint(new(part.AuthoredId, port.Id), part, port, view.On(part.ToGlobal(new(place.X, place.Y, place.Z))), ports.Length == 1);
        });
    }

    private void PaintMarks(int? hovered)
    {
        var picture = new BenchPicture();
        if (_marksFor is { } shown)
        {
            var kind = ConnectionKinds.Of(shown.Domain);
            for (var i = 0; i < _marks.Length; i++)
            {
                var mark = _marks[i];
                var look = LookOf(mark, i == hovered);
                foreach (var socket in mark.Sockets) if (_points[socket].At != mark.At) picture.Lead(_points[socket].At, mark.At);
                if (mark.Sockets.Length == 1) picture.Mark(kind, _points[mark.Sockets[0]].Port.Direction, mark.At, look);
                else picture.Group(kind, mark.At, mark.Sockets.Length, look);
            }
            PaintPointNames(picture, shown.Named, hovered);
        }
        else _nameDirections = [];
        if (_markedNames is { } names) PaintMarkedNames(picture, names);
        _drawing.Paint(picture);
    }

    /// <summary>The names of the points of the part that the player has pointed at.</summary>
    private void PaintPointNames(BenchPicture picture, GpuBodyId? part, int? hovered)
    {
        var named = Enumerable.Range(0, _marks.Length).Where(i => _marks[i].Sockets.Length == 1 && EndOf(i).Part == part)
            .Select(i => (Mark: i, _points[_marks[i].Sockets[0]].Words)).ToArray();
        var places = SocketMarks.Names(_benchPage, _marks, named.Select(name => new NameWish(name.Mark, BenchDrawing.NameBox(name.Words, _benchPage.Size.X),
            _nameDirections.TryGetValue(EndOf(name.Mark), out var kept) ? kept : null)).ToArray());
        _nameDirections = named.Zip(places).ToDictionary(row => EndOf(row.First.Mark), row => row.Second.Direction);
        for (var i = 0; i < named.Length; i++)
        {
            var (mark, words) = named[i];
            if (places[i].Lead is { } lead) picture.Lead(lead, _marks[mark].At);
            picture.Label(places[i].Place, words, mark == hovered && LookOf(_marks[mark], true) == MarkLook.Aimed);
        }

        ConnectionEnd EndOf(int mark) => _points[_marks[mark].Sockets[0]].End;
    }

    /// <summary>With a strand in hand the points that fit are lit and the others faint; one that is not judged yet is neither. With nothing
    /// in hand a point that cannot begin a strand is faint. The one that a click takes now stands out from all.</summary>
    private MarkLook LookOf(SocketMark mark, bool hovered)
    {
        if (_offers is null)
            return mark.Sockets.All(socket => CannotBegin(_points[socket].End)) ? MarkLook.Faint : hovered ? MarkLook.Aimed : MarkLook.Plain;
        var (fits, open) = (false, false);
        foreach (var socket in mark.Sockets)
        {
            var end = _points[socket].End;
            fits |= _offers.Fits(end) == true;
            open |= _offers.Fits(end) is null || end == _tools.Held;
        }
        if (fits) return hovered ? MarkLook.Aimed : MarkLook.Lit;
        return open ? MarkLook.Plain : MarkLook.Faint;
    }

    /// <summary>Every part fades that the tool, or the strand in hand, has no use for.</summary>
    private void FadeParts(WorkshopConnectionDomain? taken)
    {
        var used = new HashSet<GpuBodyId>();
        foreach (var point in _points)
            if (_offers is null || _offers.Fits(point.End) != false || point.End.Part == _tools.Held?.Part) used.Add(point.End.Part);
        _unused.Clear();
        if (taken is not null) _unused.UnionWith(World.Parts.Where(part => !used.Contains(part.AuthoredId)));
        foreach (var part in World.Parts) part.SetOpacity(OpacityOf(part));
    }

    /// <summary>The strand to the pointer or to the point it has snapped to, and the words there.</summary>
    private void PaintHand(AimedPoint? aimed)
    {
        // On the body of a part the mark that a click takes can be far away. The strand stays with the pointer then.
        SocketMark? mark = aimed?.Mark is { } index ? _marks[index] : null;
        StrandInHand? strand = _marksFor is { } shown && _tools.Held is { } held && StartOf(held) is { } from
            ? new(shown.Domain, from, mark is { } fitting && _pointer.DistanceTo(fitting.At) <= BenchPoints.Reach && LookOf(fitting, true) == MarkLook.Aimed
                ? fitting.At : _pointer) : null;
        var words = _reason is { } reason ? reason.Words
            : aimed?.Point is { } only && _points[only].End.Part != _tools.Named ? _points[only].Words : "";
        var seen = new HandSeen(strand, words.Length > 0 ? new(words, _reason?.At ?? _pointer, mark?.At, Layout.Page, _reason is not null) : null);
        if (seen == _handSeen) return;
        _handSeen = seen;
        var hand = new HandPicture();
        if (strand is { } laid) hand.Strand(ConnectionKinds.Of(laid.Domain), laid.From, laid.To);
        if (seen.Words is { } at)
            hand.AtFinger(BenchPoints.AtFinger(at.Page, at.At, at.Mark, BenchDrawing.NameBox(at.Words, at.Page.X)), at.Words, at.Refused);
        _drawing.Hold(hand);
    }

    /// <summary>Where the strand in hand begins on the page: at the mark of its point, or at the socket where that has no mark.</summary>
    private Vector2? StartOf(ConnectionEnd held)
    {
        foreach (var mark in _marks) if (mark.Sockets.Any(socket => _points[socket].End == held)) return mark.At;
        foreach (var point in _points) if (point.End == held) return point.At;
        return null;
    }

    private void PressWithTool(Vector2 at, WorkshopConnectionDomain domain)
    {
        _strandBegan = null;
        var aim = AimAt(at);
        var press = TakenAt(aim, _markPlaces);
        if (press.Target != BenchTarget.Point && _tools.Held is null && TakenByClick(aim) is not null)
        {
            _tools.LetGo();
            ChooseAt(aim);
            return;
        }
        if (_strand is not null)
        {
            Select(null);
            SayWhatCanBeDone();
        }
        if (press.Target == BenchTarget.Bench) PressBenchWithTool(aim, domain);
        else if (_tools.Held is { } held)
        {
            if (IsWhereItBegins(held, press)) _strandBegan = at; // From here it can be dragged as well as clicked on.
            Join(held, press, at);
        }
        else if (press.Target == BenchTarget.Point) BeginAt([.. _marks[press.Index].Sockets.Select(socket => _points[socket])], at, domain);
        else
        {
            var points = PointsOf(press.Part!, domain, BenchView.Of(_camera)).ToArray();
            if (points.Length > 0) BeginAt(points, at, domain);
            else Refuse(WhyNone(press.Part!, domain), at);
        }
    }

    /// <summary>A press on the free bench puts the strand in hand away. With nothing in hand it can be meant for a strand of another kind.</summary>
    private void PressBenchWithTool(BenchAim aim, WorkshopConnectionDomain domain)
    {
        if (!PutStrandAway(domain) && OtherKindAt(aim, domain) is { } other) Refuse(ConnectionKinds.OtherKind(other.Domain, domain), aim.At);
    }

    private void Begin(ConnectionEnd start, Vector2 at, WorkshopConnectionDomain domain)
    {
        _tools.Hold(start);
        _strandBegan = at;
        _status.Text = HeldWords(start, domain);
    }

    /// <summary>A strand that was dragged ends where the button is let go, if anything there can take it. Over a panel nothing can.</summary>
    private void ReleaseWithTool(Vector2 at)
    {
        if (_strandBegan is not { } began) return;
        _strandBegan = null;
        if (_tools.Held is not { } held || at.DistanceTo(began) <= StaysInHand || !BenchPageNow().IsFree(at)) return;
        var press = TakenAt(AimAt(at), _markPlaces);
        if (press.Target != BenchTarget.Bench) Join(held, press, at);
    }

    /// <summary>Whether this is the point, or the part, where the strand in hand begins. On that part only another point takes the strand.</summary>
    private bool IsWhereItBegins(ConnectionEnd held, TakenPlace press) => press.Part is { } part ? part.AuthoredId == held.Part
        : _marks[press.Index].Sockets is [var only] && _points[only].End == held;

    private void Join(ConnectionEnd held, TakenPlace press, Vector2 at)
    {
        if (IsWhereItBegins(held, press)) _status.Text = WordsAtItsStart(held);
        else if (press.Part is { } part) AskToJoin(held, part, at, machine => machine.Drop(held, part.AuthoredId));
        else
        {
            var sockets = _marks[press.Index].Sockets;
            var point = _points[sockets[0]];
            if (sockets.Length > 1) ShowNames(point.Part);
            else AskToJoin(held, point.Part, at, machine => machine.Ask(new ConnectionPair(held, point.End)));
        }
    }

    /// <summary>The second point completes what the player asks for: the strand leaves the hand, and nothing done with the hand afterwards
    /// changes it. In its turn it is connected. If that is refused, the strand comes back to a hand that is free, and the page says why.</summary>
    private void AskToJoin(ConnectionEnd held, MachinePart part, Vector2 at, Func<ConnectionAdmission, ConnectionAnswer> question)
    {
        var (tool, end) = (_tools.Taken, part.AuthoredId);
        _tools.LetGo();
        var handAsLeft = _tools.Changes;
        if (!_line.IsEmpty) _status.Text = "This is connected as soon as the last change is done.";
        AskToBuild(async () =>
        {
            if (!IsThere(held.Part) || !IsThere(end)) { SayNotDone("This part is no longer there, so nothing was connected."); return false; }
            var answer = question(ConnectionAdmission.Prepare(_core.Supply, World.Construction));
            if (answer.Refusal is { } refusal) { Refuse(WhyRefused(refusal), at); return false; }
            if (answer.Connections.Length == 1) return await LayAsync(held, answer.Connections[0], handAsLeft);
            if (TakeBack()) ShowNames(part);
            else SayNotDone($"{part.Definition.Title} has more than one point, so nothing was connected.");
            return false;
        }, () => TakeBack(), ofThisMachine: true);

        bool IsThere(GpuBodyId id) => World.Construction.Instances.Any(instance => instance.Id == id);
        bool TakeBack()
        {
            if (_tools.Taken != tool || _tools.Held is not null) return false;
            _tools.Hold(held);
            return true;
        }
    }

    private string TitleOf(GpuBodyId part) => World.Parts.Single(row => row.AuthoredId == part).Definition.Title;

    private void ShowNames(MachinePart part)
    {
        _tools.Name(part.AuthoredId);
        _status.Text = $"{part.Definition.Title} has more than one point. Choose one.";
    }

    /// <summary>A press or a key puts the last reason away, and says where the player looks for the next one.</summary>
    private void HearWhereAsked(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true }) _askedFrom = AskedFrom.Keyboard;
        else if (input is InputEventMouseButton { Pressed: true } press)
            _askedFrom = BenchPageNow().IsFree(press.Position) ? AskedFrom.Bench : AskedFrom.Panel;
        else return;
        _reason = null;
    }

    /// <summary>Says why something is not done: on the status line, and on the bench where the player asked for it. That is where the pointer was then, or
    /// beside the selected part after a key. A strand stays in hand, so that the player can go on to another part.</summary>
    private void Refuse(string why, Vector2? at = null)
    {
        SayNotDone(why);
        var (from, pointer) = _line.UnderWay?.Asked ?? (_askedFrom, _pointer);
        var place = at ?? from switch
        {
            AskedFrom.Bench => pointer,
            AskedFrom.Keyboard when _selected is { } part => _camera.UnprojectPosition(part.GlobalPosition),
            _ => null
        };
        _reason = place is { } there ? new(why, there, _pointer) : null;
    }

    private string WhyNone(MachinePart part, WorkshopConnectionDomain domain)
    {
        var ports = World.Registry.Ports.Of(part.PartId).ToArray();
        return ConnectionCauses.Text(ports.Length == 0 ? WorkshopEditRejection.PartHasNoSocket
            : ports.Any(port => port.Domain == domain) ? WorkshopEditRejection.InactivePort : WorkshopEditRejection.SocketKindDiffers);
    }
}
