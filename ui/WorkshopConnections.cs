using Godot;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

public partial class Workshop
{
    private VBoxContainer _connectionChoices = null!;
    private Node3D? _connectionArtwork;
    private readonly List<MeshInstance3D> _connectionSegments = new();
    private readonly List<ShownSegment> _shownSegments = new();
    private readonly List<MeshInstance3D> _connectionKnots = new();
    private readonly List<ShownKnot> _shownKnots = new();
    /// <summary>How a strand is drawn: the colour of its kind, seen through while the strand is pale, and its thickness.</summary>
    private readonly record struct StrandLook(Color Colour, float Radius);
    private readonly record struct ShownSegment(Vector3 Start, Vector3 End, StrandLook Look);
    private readonly record struct ShownKnot(Vector3 At, Color Colour);
    private readonly HashSet<(SimulationEpoch Epoch, RopeSpanId Span)> _queuedCuts = new();
    private readonly List<(RopeSpanId Rope, Button Cut, Label State)> _cutViews = new(4);

    /// <summary>A compact text button; a null action leaves it inert (a control shown without an action).</summary>
    private static WorkshopButton SignalButton(string label, Action? action)
    {
        var button = Button(label, action); button.Text = label; button.Icon = null;
        button.AddThemeFontSizeOverride("font_size", 14); return button;
    }
    private bool IsCut(RopeSpanId rope) =>
        Observed(rope, World.WorkshopRead.Presentation.Ropes) is { Integrity: RopeIntegrity.Cut };
    /// <summary>Each rope of the panel offers its cut. Once that is asked for, words say how far it is: only what can be pressed is a
    /// button.</summary>
    private void RefreshCuts()
    {
        foreach (var (rope, button, state) in _cutViews)
        {
            var cut = IsCut(rope);
            var asked = cut || _runWishes.HasCut(rope) || _queuedCuts.Contains((World.WorkshopRead.Epoch, rope));
            state.Text = cut ? "Rope cut" : StandsStill ? "Cut when the machine goes on" : "Cut in a moment";
            (button.Visible, state.Visible) = (!asked, asked);
        }
    }
    private void ClearConnectionChoices()
    {
        if (_connectionChoices is null) return;
        ClosePanel(); _partButtons.Clear(); RemoveOtherChoices();
    }
    private void RefreshConnectionChoices()
    {
        _drawnPanelForm = PanelForm;
        _cutViews.Clear();
        if (_connectionChoices is null) return;
        if (_selected is not { } part) { ClearConnectionChoices(); return; }
        if (!SettingsStay()) ClosePanel();
        RemoveOtherChoices();
        (_oldPartButtons, _partButtons) = (_partButtons, _oldPartButtons);
        if (_settings is { } open)
        {
            foreach (var refresh in open.Refreshes) refresh();
            RefreshRunControlObservation();
        }
        else AddConfigurationChoices(part);
        AddConnectionChoices(part);
        foreach (var gone in _oldPartButtons.Values) { _connectionChoices.RemoveChild(gone); gone.QueueFree(); }
        _oldPartButtons.Clear();
    }
    private void AddConnectionChoices(MachinePart part)
    {
        if (!Builds)
        {
            if (MachineTakesCommands)
                foreach (var link in World.Construction.Connections)
                {
                    if (link.Domain != WorkshopConnectionDomain.Rope || (link.Source != part.AuthoredId && link.Target != part.AuthoredId)) continue;
                    var (cut, state) = (SignalButton("Cut rope", () => ChangeConnection(link, false)), Text("", 14, Muted));
                    _connectionChoices.AddChild(cut);
                    _connectionChoices.AddChild(state);
                    _cutViews.Add((World.RopeOf(link).Span, cut, state));
                }
            RefreshCuts();
            return;
        }
        foreach (var link in World.Construction.Connections)
        {
            if (link.Source != part.AuthoredId && link.Target != part.AuthoredId) continue;
            ShowPartButton(new(part.PartId, part.AuthoredId, link),
                () => SignalButton(link.Source == part.AuthoredId ? ConnectionKinds.RemoveLabel(link.Domain, true, TitleOf(link.Target))
                    : ConnectionKinds.RemoveLabel(link.Domain, false, TitleOf(link.Source)), () => ChangeConnection(link, false)));
        }
    }
    private void ChangeConnection(WorkshopConnection link, bool add) => ChangeConnectionAsync(link, add);
    internal Task<bool> ChangeConnectionAsync(WorkshopConnection link, bool add) => !add && link.Domain == WorkshopConnectionDomain.Rope && MachineTakesCommands
        ? AskMachine(new(WorkshopCommandKind.CutRope, Rope: World.RopeOf(link).Span))
        : AskToBuild(() => ReconnectAsync(link, add), ofThisMachine: true);
    /// <summary>An accepted cut counts as queued until a read shows the rope cut. The answer counts also when a newer read came before it,
    /// as it nearly always does while the machine runs. True when the machine took it.</summary>
    private async Task<bool> SendCutAsync(RopeSpanId span)
    {
        var epoch = World.WorkshopRead.Epoch;
        try
        {
            var result = (await World.CutRope(span)).Result;
            if (result.Outcome == WorkshopCommandOutcome.Applied) { _queuedCuts.Add((epoch, span)); return true; }
            if (!_workshopUiRemoved && World.WorkshopRead.Epoch == epoch) TellRefusal(result);
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) SayNotDone(failure); }
        return false;
    }
    private async Task<bool> ReconnectAsync(WorkshopConnection link, bool add)
    {
        try
        {
            if (add && ConnectionDomains.TryGet(link.Domain, out var connection) && connection.CarriesLength)
            {
                link = RopeSections.Leg(World.Construction.Instances, link);
            }
            var previous = World.Construction;
            // The rope may have another length by now than when the button was made or it was measured alone.
            WorkshopConnection[] present = [.. previous.Connections.Where(row => row.Joins(link))];
            if (present.Length > 0 == add) return true; // A second tap on the same button.
            var next = previous with { Connections = add ? previous.Connections.With(link) : previous.Connections.Without(present[0]) };
            next.Validate(_core.Supply, _bundle);
            var said = add ? $"Connected: {TitleOf(link.Source)} to {TitleOf(link.Target)}."
                : $"Disconnected: {TitleOf(link.Source)} from {TitleOf(link.Target)}.";
            if (!await SubmitUndoableConstruction(previous, next, said)) return false;
            RefreshConnectionChoices(); RefreshConnectionArtwork(World.ShownRopes);
            return true;
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) Refuse(failure); return false; }
    }
    /// <summary>One end of a drawn connection: its part, and where its socket lies in the part.</summary>
    private readonly record struct DrawnEnd(MachinePart Part, Vector3 Socket, bool Guide)
    {
        public Vector3 InWorld => Part.ToGlobal(Socket);
    }
    private readonly record struct DrawnConnection(WorkshopConnection Link, DrawnEnd Source, DrawnEnd Target,
        (RopeSpanId Span, bool FromSource)? Rope);
    private DrawnConnection[] _drawnConnections = [];
    private WorkshopConnection[] _drawnBelts = [];
    private InstalledParts? _drawnConnectionsOf;

    /// <summary>The connections that are drawn from their ends. Their parts, sockets and rope spans change only when a construction is installed,
    /// as every edit, Undo and Load does, so only then are they looked up again. Where the parts stand is read for each picture.</summary>
    private DrawnConnection[] DrawnConnections()
    {
        if (_drawnConnectionsOf == World.InstalledParts) return _drawnConnections;
        var construction = World.Construction;
        var parts = World.Parts.ToDictionary(part => part.AuthoredId);
        var instances = construction.Instances.ToDictionary(instance => instance.Id);
        DrawnEnd End(GpuBodyId owner, PortId socket)
        {
            var local = World.Registry.Ports.LocalPosition((WorkshopGenericInstance)instances[owner], socket);
            return new(parts[owner], new(local.X, local.Y, local.Z), IsGuide(parts[owner].Definition.PartId, socket));
        }
        var drawn = new List<DrawnConnection>();
        foreach (var link in construction.Connections)
            if (link.Domain != WorkshopConnectionDomain.Mechanical) // Drawn from its wheels.
                drawn.Add(new(link, End(link.Source, link.Output), End(link.Target, link.Input),
                    link.Domain == WorkshopConnectionDomain.Rope ? World.RopeOf(link) : null));
        _drawnBelts = [.. MechanicalLinkCompiler.DrawnLinks(construction)];
        _drawnConnectionsOf = World.InstalledParts;
        return _drawnConnections = [.. drawn];
    }

    private static RopeSpanRead? Observed(RopeSpanId span, ReadOnlySpan<RopeSpanRead> ropes)
    {
        foreach (var rope in ropes)
            if (rope.Id == span) return rope;
        return null;
    }

    internal void RefreshConnectionArtwork(ReadOnlySpan<RopeSpanRead> ropes)
    {
        ReconcileQueuedCuts();
        RefreshCuts();
        if (_connectionArtwork is null)
        {
            _connectionArtwork = new Node3D { Name = "WorkshopConnections" };
            AddChild(_connectionArtwork);
        }
        var segmentCount = 0; var knotCount = 0;
        var atHand = ConnectionAtHand();
        foreach (var (link, source, target, rope) in DrawnConnections())
        {
            var look = StrandLookOf(link.Domain, atHand?.Joins(link));
            if (rope is not var (span, fromSource))
            {
                DrawConnectionSegment(_connectionArtwork, ref segmentCount, source.InWorld, target.InWorld, look, true);
                continue;
            }
            if (Observed(span, ropes) is not { } committed)
            {
                _status.Text = WorkshopUiFailure.Report(new WireFaultException(WireFaultReason.MissingField,
                    "Missing committed rope observation; rope artwork cannot be displayed."), Diagnostics);
                continue;
            }
            if (committed.Integrity == RopeIntegrity.Cut && committed.CutSpan == committed.Id) continue;
            var start = new Vector3(committed.AttachmentA.X, committed.AttachmentA.Y, committed.AttachmentA.Z);
            var end = new Vector3(committed.AttachmentB.X, committed.AttachmentB.Y, committed.AttachmentB.Z);
            var state = committed.State;
            var points = _core.Geometry.EvaluateRope(committed.AttachmentA, committed.AttachmentB, committed.MaximumLength, state);
            for (var i = 1; i < points.Length; i++)
                DrawConnectionSegment(_connectionArtwork, ref segmentCount, new(points[i - 1].X, points[i - 1].Y, points[i - 1].Z),
                    new(points[i].X, points[i].Y, points[i].Z), look, state != RopeState.Open || i % 2 == 1);
            var (startIsGuide, endIsGuide) = fromSource ? (source.Guide, target.Guide) : (target.Guide, source.Guide);
            if (!startIsGuide) DrawConnectionKnot(_connectionArtwork, ref knotCount, start, look);
            if (!endIsGuide) DrawConnectionKnot(_connectionArtwork, ref knotCount, end, look);
        }
        DrawMechanicalLinks(atHand, ref segmentCount, ref knotCount);
        for (var i = segmentCount; i < _connectionSegments.Count; i++) _connectionSegments[i].Visible = false;
        for (var i = knotCount; i < _connectionKnots.Count; i++) _connectionKnots[i].Visible = false;
    }
    private void DrawMechanicalLinks(WorkshopConnection? atHand, ref int segmentCount, ref int knotCount)
    {
        var artwork = _connectionArtwork ?? throw new InvalidOperationException("Connection artwork is absent.");
        int? meant = atHand is { } link ? Array.FindIndex(_drawnBelts, belt => belt.Joins(link)) : null; // Less than 0 for a row about no belt.
        foreach (var geometry in World.MechanicalFrames)
        {
            var look = StrandLookOf(WorkshopConnectionDomain.Mechanical,
                meant is { } belt ? belt >= 0 && geometry.Target.Value == MechanicalLinkGeometry.TargetBase + (ulong)belt : null);
            for (var index = 1; index < geometry.Points.Length; index++)
                DrawConnectionSegment(artwork, ref segmentCount, GeometryPoint(geometry.Points[index - 1]),
                    GeometryPoint(geometry.Points[index]), look, true);
            DrawConnectionKnot(artwork, ref knotCount, GeometryPoint(geometry.SourceMarker), look);
            DrawConnectionKnot(artwork, ref knotCount, GeometryPoint(geometry.TargetMarker), look);
        }
    }
    private Vector3 GeometryPoint(System.Numerics.Vector3 point) => World.ToGlobal(new(point.X, point.Y, point.Z));
    private void ReconcileQueuedCuts()
    {
        if (_queuedCuts.Count != 0)
        {
            var committed = World.WorkshopRead;
            var cutSpans = committed.Presentation.Ropes.ToArray().Where(row => row.Integrity == RopeIntegrity.Cut)
                .Select(row => row.Id).ToHashSet();
            if (_queuedCuts.RemoveWhere(pending => pending.Epoch == committed.Epoch && cutSpans.Contains(pending.Span)) != 0)
                _status.Text = "Rope cut.";
            _queuedCuts.RemoveWhere(pending => pending.Epoch != committed.Epoch);
        }
    }

    private static bool IsGuide(PartId partId, PortId socket)
    {
        foreach (var p in DeclaredPorts.Current.Of(partId))
            if (p.Id == socket && p.AttachmentRole == RopeAttachmentRole.Guide) return true;
        return false;
    }

    private void DrawConnectionSegment(Node3D parent, ref int segmentCount, Vector3 start, Vector3 end, StrandLook look, bool visible)
    {
        while (_connectionSegments.Count <= segmentCount)
        {
            _connectionSegments.Add(NewSegment(parent));
            _shownSegments.Add(default);
        }
        var index = segmentCount++;
        var node = _connectionSegments[index];
        var offset = end - start; var length = offset.Length();
        node.Visible = visible && length > 0f;
        var shown = new ShownSegment(start, end, look);
        if (_shownSegments[index] == shown) return;
        _shownSegments[index] = shown;
        node.Position = (start + end) * .5f;
        node.Quaternion = length > 0f ? new Quaternion(Vector3.Up, offset / length) : Quaternion.Identity;
        var mesh = (CylinderMesh)node.Mesh;
        mesh.TopRadius = look.Radius; mesh.BottomRadius = look.Radius; mesh.Height = Mathf.Max(length, .001f);
        Tint(node, look.Colour);
    }

    /// <summary>Gives a piece of the strand its colour, seen through where that is not solid.</summary>
    private static void Tint(MeshInstance3D node, Color colour)
    {
        var material = (StandardMaterial3D)node.MaterialOverride;
        material.AlbedoColor = colour;
        material.Transparency = colour.A < 1f ? BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass : BaseMaterial3D.TransparencyEnum.Disabled;
    }

    /// <summary>Without light and shadow a strand has the colour of its kind, as it had it in hand.</summary>
    private static MeshInstance3D NewSegment(Node3D parent)
    {
        var node = WorkshopArtwork.Cylinder(parent, 1f, 1f, Colors.White);
        ((StandardMaterial3D)node.MaterialOverride).ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return node;
    }

    private static readonly Color KnotColour = new("#f7cb52");

    private void DrawConnectionKnot(Node3D parent, ref int knotCount, Vector3 position, StrandLook strand)
    {
        while (_connectionKnots.Count <= knotCount)
        {
            _connectionKnots.Add(WorkshopArtwork.Sphere(parent, .08f, KnotColour));
            _shownKnots.Add(default);
        }
        var index = knotCount++;
        var node = _connectionKnots[index];
        node.Visible = true;
        var shown = new ShownKnot(position, KnotColour with { A = strand.Colour.A });
        if (_shownKnots[index] == shown) return;
        _shownKnots[index] = shown;
        node.Position = position;
        Tint(node, shown.Colour);
    }
}
