using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The strand under the pointer and the chosen one: what a click on the bench takes, how that is shown and named, and when it is let
/// go (player-experience.md, "Connections").</summary>
public partial class Workshop
{
    /// <summary>A strand that the player can choose.</summary>
    /// <param name="Whole">From end to end, as the page names it.</param>
    /// <param name="Legs">The connections that it is made of: several where a rope runs over guides.</param>
    internal sealed record ChosenStrand(WorkshopConnection Whole, ImmutableArray<WorkshopConnection> Legs)
    {
        public bool Has(WorkshopConnection link) => Legs.Any(link.Joins);
        /// <summary>A rope keeps its identity when it gets another length.</summary>
        public bool Equals(ChosenStrand? other) => other is not null && Legs.Length == other.Legs.Length && Legs.All(other.Has);
        public override int GetHashCode() => Legs.Length;
    }

    /// <summary>One thing that a click can choose: a strand or a part.</summary>
    private sealed record Choosable(ChosenStrand? Strand, MachinePart? Part);

    /// <summary>Where the player last chose something by a click, and in which picture. A further click there goes on to what lies behind.</summary>
    private readonly record struct LastClick(Vector2 At, BenchView View, InstalledParts Machine);
    /// <summary>What the bands were drawn for.</summary>
    private readonly record struct BandsFor(ChosenStrand? Pointed, ChosenStrand? Chosen, BenchView View, int Strands);

    private ChosenStrand? _strand, _pointedStrand;
    private LastClick? _lastClick;
    /// <summary>The view in which the strand under the pointer was last looked for.</summary>
    private BenchView _pointedIn;
    private BandsFor _bandsFor;
    private DrawnPieces _pieces = new(default, -1, [], []);

    /// <summary>The pieces of all drawn strands on the page, and the same ones on the bench.</summary>
    private sealed record DrawnPieces(BenchView View, int Strands, StrandPiece[] OnPage, ShownSegment[] OnBench);

    private DrawnPieces PiecesIn(BenchView view)
    {
        if (_pieces.View == view && _pieces.Strands == _strandChanges) return _pieces;
        ShownSegment[] bench = [.. _drawnStrands.SelectMany(strand => _shownSegments.Skip(strand.First).Take(strand.Count))];
        var numbers = _drawnStrands.SelectMany((strand, number) => Enumerable.Repeat(number, strand.Count));
        return _pieces = new(view, _strandChanges, [.. bench.Zip(numbers, (piece, number) => new StrandPiece(number, view.On(piece.Start), view.On(piece.End)))], bench);
    }

    /// <summary>The strand with this connection: while building a whole rope with all its legs, in a Run the leg alone.</summary>
    private ChosenStrand StrandOf(WorkshopConnection link) => _inRun ? new(link, [link]) : StrandOf(link, World.Construction);

    /// <summary>The strand with this connection on this machine, a rope with all its legs.</summary>
    private ChosenStrand StrandOf(WorkshopConnection link, WorkshopConstruction machine)
    {
        if (link.Domain != WorkshopConnectionDomain.Rope || RopeWith(link, machine) is not { Spans.Length: > 1 } rope) return new(link, [link]);
        var (from, to) = (rope.Attachments[0], rope.Attachments[^1]);
        return new(new(from.Body, from.Socket, to.Body, to.Socket, link.Domain), [.. rope.Spans]);
    }

    /// <summary>All that a click at this place can choose, in the order of further clicks: the strands, the nearest first, and then the part. With
    /// a tool taken that is only the strands of its kind.</summary>
    private List<Choosable> LiesAt(BenchAim aim)
    {
        var there = new List<Choosable>();
        var (part, pieces) = (PartAt(aim), PiecesIn(aim.View));
        foreach (var near in StrandPicking.Near(pieces.OnPage, aim.At, StrandPicking.Reach))
        {
            var link = _drawnStrands[near.Strand].Link;
            if ((ToolInUse is { } tool && link.Domain != tool) || (part is not null && !LiesUnder(near, aim)) || !IsSeenThere(near, aim)) continue;
            var strand = new Choosable(StrandOf(link), null);
            if (!there.Contains(strand)) there.Add(strand);
        }
        if (part is not null && ToolInUse is null) there.Add(new(null, part));
        return there;
    }

    /// <summary>Whether the aim is on the line of this strand, so that a click there does not mean the part behind it.</summary>
    private bool LiesUnder(StrandNear near, BenchAim aim) =>
        near.Distance <= PiecesIn(aim.View).OnBench[near.Piece].Look.Radius * aim.View.Scale + StrandPicking.ReachOverPart;

    /// <summary>Whether no part hides this strand where it is nearest to the aim. What the player does not see there is neither marked nor
    /// taken, also over the free bench beside the part.</summary>
    private bool IsSeenThere(StrandNear near, BenchAim aim)
    {
        var (start, end, look) = PiecesIn(aim.View).OnBench[near.Piece];
        return look.InFront || !IsHidden(start.Lerp(end, near.Along) - aim.View.Forward * look.Radius, aim); // Its side towards the player.
    }

    /// <summary>The strand of another kind than the taken tool's that lies here over the free bench.</summary>
    private WorkshopConnection? OtherKindAt(BenchAim aim, WorkshopConnectionDomain domain)
    {
        foreach (var near in StrandPicking.Near(PiecesIn(aim.View).OnPage, aim.At, StrandPicking.Reach))
            if (_drawnStrands[near.Strand].Link is var link && link.Domain != domain && IsSeenThere(near, aim)) return link;
        return null;
    }

    /// <summary>The button is down on a strand in front of a part. Only what follows tells a click, which chooses the strand, from a drag of the
    /// part, and nothing is shown until then.</summary>
    private sealed record OpenPress(BenchAim Aim, MachinePart Part);
    private OpenPress? _openPress;

    private bool OpensPress(BenchAim aim)
    {
        if (PartAt(aim) is not { } part || TakenByClick(aim) is not { Strand: not null }) return false;
        _openPress = new(aim, part);
        return true;
    }

    /// <summary>Ends the open press: once the pointer has moved on it was for the part, and let go before that it was for the strand. Another
    /// press means that the browser lost the release.</summary>
    private void OpenPressHears(InputEvent input)
    {
        if (_openPress is not { } open || input is not InputEventMouse mouse) return;
        var button = input as InputEventMouseButton;
        var moved = mouse.Position.DistanceTo(open.Aim.At) >= PartDragThresholdPixels;
        if (!moved && button is not { ButtonIndex: MouseButton.Left }) return;
        _openPress = null;
        if (button is { Pressed: true } || !CanEdit || !World.Parts.Contains(open.Part)) return;
        if (!moved) { ChooseAt(open.Aim); return; }
        Select(open.Part);
        SayWhatCanBeDone();
        if (!open.Part.Locked) TakeHold(open.Part, open.Aim.At);
    }

    private Choosable? TakenByClick(BenchAim aim)
    {
        var chosen = IsAtLastClick(aim) && (_strand is not null || _selected is not null) ? new Choosable(_strand, _selected) : null;
        return StrandPicking.Next(LiesAt(aim), chosen);
    }

    private bool IsAtLastClick(BenchAim aim) => _lastClick is { } last && last.View == aim.View && last.Machine == World.InstalledParts &&
        last.At.DistanceTo(aim.At) < PartDragThresholdPixels;

    /// <summary>Chooses what this click takes, or lets go where nothing lies.</summary>
    private void ChooseAt(BenchAim aim)
    {
        var taken = TakenByClick(aim);
        if (taken?.Strand is { } strand) ChooseStrand(strand);
        else Select(taken?.Part);
        _lastClick = taken is null ? null : new(aim.At, aim.View, World.InstalledParts);
    }

    private void ChooseStrand(ChosenStrand strand)
    {
        Select(null);
        _strand = strand;
        _openingWords = null;
        SayChosen();
        _chosenInRun = _inRun;
        if (!_inRun) { SayWhatCanBeDone(); return; }
        TellOfStrandInRun(strand);
        _strandChosenAt = _status.Said;
        RefreshCut();
    }

    /// <summary>Whether the strand was chosen in a Run.</summary>
    private bool _chosenInRun;
    /// <summary>The state of the status line when a strand was last chosen in a Run. The line can tell of it again later.</summary>
    private int _strandChosenAt;

    /// <summary>Lets go of a strand that is there no more, or that was chosen before the Run began or ended.</summary>
    private void LetLostStrandGo()
    {
        if (_strand is not { } strand || (_chosenInRun == _inRun && strand.Legs.All(IsThere))) return;
        Select(null);
        if (!_inRun && _status.Kind == LineKind.ChosenStrand) SayWhatCanBeDone();

        bool IsThere(WorkshopConnection leg) => World.Construction.Connections.Any(leg.Joins) &&
            (!_inRun || _drawnStrands.Exists(drawn => drawn.Link.Joins(leg))); // A rope that is cut is not drawn.
    }

    /// <summary>The line tells of the Run again once the strand that it told of is let go.</summary>
    private void TellOfRunAgain()
    {
        if (_inRun && _strand is null && _status.Kind == LineKind.ChosenStrand) _status.Text = RunWords(World.WorkshopPhase);
    }

    /// <summary>Takes away what is chosen once it is its turn: the one way for the button and the keys, for a part as for a connection.</summary>
    private void DeleteSelected()
    {
        var atOnce = _line.IsEmpty && _tools.Hand is not { Legs.IsEmpty: false };
        // Clicks wait in the same line, so what is chosen at its turn is what was clicked before the press and not what was clicked after it.
        AskAfterStrand(ToBuild(new(nameof(DeleteSelected), _ => _strand is { } strand ? DeleteStrandAsync(strand) : DeletePartAsync(atOnce), OfThisMachine: true)));
    }

    /// <summary>The strand stays chosen until the machine has taken the change.</summary>
    private Task<bool> DeleteStrandAsync(ChosenStrand strand)
    {
        CancelPosePreview();
        return DisconnectAsync(strand);
    }

    private async Task<bool> DeletePartAsync(bool atOnce)
    {
        CancelPosePreview();
        if (_selected is not { Locked: false } part)
        {
            // Behind another press it may be gone already, as after a double tap.
            if (_selected is not null) Refuse(WorkshopRejectionWords.ChooseMovable);
            else if (atOnce) Refuse(WorkshopRejectionWords.ChooseToRemove);
            return true;
        }
        var (id, previous) = (part.AuthoredId, World.Construction);
        Select(null);
        return await SubmitUndoableConstruction(previous, previous.WithoutInstance(id));
    }

    /// <summary>"Power wire: Battery to Lamp".</summary>
    private string NameOf(ChosenStrand strand) => $"{ConnectionKinds.Of(strand.Whole.Domain).Title}: {Sockets.Connected(strand.Whole)}";

    private string ChosenWords(ChosenStrand strand) => $"{NameOf(strand)}. " + (!_inRun ? "Delete or Remove takes it away." : CutOfChosen().State switch
    {
        RopeCut.None => "Press Back to building to remove it.",
        RopeCut.Offered => "Press Cut rope to cut it.",
        RopeCut.Asked => StandsStill ? "It is cut when the machine goes on." : "It is cut in a moment.",
        RopeCut.Done => "It is cut. Press Back to building to bring it back.",
        var state => throw new ArgumentOutOfRangeException(nameof(strand), state, null)
    });

    /// <summary>How far the cut of the chosen rope is in a Run. A cut anywhere parts the whole rope, so all its legs have one answer.
    /// <see cref="None"/> is for a wire or a belt, and for a rope of a machine that takes nothing any more.</summary>
    private enum RopeCut { None, Offered, Asked, Done }

    private WorkshopButton _cutButton = null!;
    private Label _cutState = null!;

    /// <summary>The one button that a chosen rope has in a Run, and the words that take its place.</summary>
    private void MakeCut()
    {
        _cutButton = SignalButton("Cut rope", () => { if (CutOfChosen() is (RopeCut.Offered, { } rope)) AskMachine(new(WorkshopCommandKind.CutRope, Rope: rope)); });
        _cutState = Text("", 14, Muted);
        _partDockContents.AddChild(_cutButton);
        _partDockContents.AddChild(_cutState);
    }

    /// <summary>The one answer for the button, the words in its place and the status line.</summary>
    private (RopeCut State, RopeSpanId? Rope) CutOfChosen()
    {
        if (!_inRun || _strand is not { } strand || DrawnConnections().FirstOrDefault(drawn => strand.Has(drawn.Link)).Rope?.Span is not { } span) return (RopeCut.None, null);
        var read = World.WorkshopRead;
        if (Observed(span, read.Presentation.Ropes) is not { } chosen) return (RopeCut.None, span);
        if (chosen.Integrity == RopeIntegrity.Cut) return (RopeCut.Done, span);
        if (!MachineTakesCommands) return (RopeCut.None, span);
        foreach (var leg in read.Presentation.Ropes)
            if (leg.Route == chosen.Route && (_runWishes.HasCut(leg.Id) || _queuedCuts.Contains((read.Epoch, leg.Id)))) return (RopeCut.Asked, span);
        return (RopeCut.Offered, span);
    }

    /// <summary>The chosen rope offers its cut. Once that is asked for, words say how far it is: only what can be pressed is a button.</summary>
    private void RefreshCut()
    {
        var state = CutOfChosen().State;
        var words = state switch
        {
            RopeCut.None or RopeCut.Offered => "",
            RopeCut.Asked => StandsStill ? "Cut when the machine goes on" : "Cut in a moment",
            RopeCut.Done => "Rope cut",
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null)
        };
        if (_cutState.Text != words) _cutState.Text = words;
        (_cutButton.Visible, _cutState.Visible) = (state == RopeCut.Offered, words.Length > 0);
        var cut = (state, StandsStill);
        if (_status.Kind == LineKind.Waiting) return; // The words of the strand can come back from under it.
        if (cut != _cutTold && _inRun && _strand is { } strand && _status.Kind == LineKind.ChosenStrand) TellOfStrandInRun(strand);
        _cutTold = cut;
    }

    /// <summary>The state of the cut that the panel and the line last told of.</summary>
    private (RopeCut State, bool StandsStill) _cutTold;

    private void TellOfStrandInRun(ChosenStrand strand) => _status.Say(ChosenWords(strand), LineKind.ChosenStrand);

    /// <summary>Follows in each frame the strand under the pointer and the chosen one, before the hint line speaks of them.</summary>
    private void RefreshChosenStrand()
    {
        LetLostStrandGo();
        TellOfRunAgain();
        RefreshCut();
        var view = BenchView.Of(_camera);
        PointAtStrand(view);
        var bands = new BandsFor(_pointedStrand, _strand, view, _strandChanges);
        if (bands == _bandsFor) return;
        _bandsFor = bands;
        var picture = new StrandPicture();
        if (_pointedStrand is { } pointed && !pointed.Equals(_strand)) Band(picture, pointed, view, chosen: false);
        if (_strand is { } marked) Band(picture, marked, view, chosen: true);
        _drawing.Band(picture);
    }

    /// <summary>Finds in each frame what a click at the pointer would take, by the rule of the click itself: under a resting pointer a part can
    /// come in front of the strand or go away. Most frames end at the first look, for strands near the pointer.</summary>
    private void PointAtStrand(BenchView view)
    {
        // While the view turns nothing is marked: each picture of it would need the outlines of all parts again.
        var turns = view != _pointedIn;
        _pointedIn = view;
        _pointedStrand = null;
        if (turns || !TakesPointer || StrandPicking.Near(PiecesIn(view).OnPage, _pointer, StrandPicking.Reach).IsEmpty ||
            MarkAt(_pointer, _markPlaces) is not null || _rotationGizmo.HasHandleAt(_camera, _pointer)) return;
        _pointedStrand = TakenByClick(AimAt(_pointer))?.Strand;
    }

    /// <summary>Whether a click at the pointer would choose something: no panel is there, and the player holds nothing.</summary>
    private bool TakesPointer => _tool is null && _tools.Held is null && !_orbiting && !_dragging && !_lifting && _finishing is null &&
        !_rotationGizmo.Dragging && GetViewport().GuiGetHoveredControl() is null;

    /// <summary>The strand that the hint line tells of. Right after a click the line says what the click has done.</summary>
    private ChosenStrand? SpokenStrand => _pointedStrand is { } strand && !strand.Equals(_strand) && !(_lastClick is { } last &&
        last.At.DistanceTo(_pointer) < PartDragThresholdPixels) ? strand : null;

    private void Band(StrandPicture picture, ChosenStrand strand, BenchView view, bool chosen)
    {
        var kind = ConnectionKinds.Of(strand.Whole.Domain);
        var pieces = PiecesIn(view).OnPage;
        var place = 0;
        var ends = new List<Vector2>();
        foreach (var drawn in _drawnStrands)
        {
            if (strand.Has(drawn.Link))
            {
                picture.Band(pieces.AsSpan(place, drawn.Count), kind.Colour, 2 * kind.StrandRadius * view.Scale, chosen);
                if (IsEnd(drawn.Link.Source, drawn.Link.Output)) ends.Add(view.On(drawn.Source));
                if (IsEnd(drawn.Link.Target, drawn.Link.Input)) ends.Add(view.On(drawn.Target));
            }
            place += drawn.Count;
        }
        if (chosen) foreach (var end in ends) picture.Ring(end);

        bool IsEnd(GpuBodyId part, PortId socket) => IsEndOf(strand.Whole, new(part, socket));
    }
}
