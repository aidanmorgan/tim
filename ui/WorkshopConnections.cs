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
    private readonly List<MeshInstance3D> _connectionKnots = new();
    /// <summary>How much of its own look the strand that is drawn now keeps.</summary>
    private float _strandOpacity = 1f;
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
            state.Text = cut ? "Rope cut" : "Cut queued";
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
                () => SignalButton(ConnectionKinds.DisconnectLabel(link.Domain), () => ChangeConnection(link, false)));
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
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) _status.Text = failure; }
        return false;
    }
    private async Task<bool> ReconnectAsync(WorkshopConnection link, bool add)
    {
        try
        {
            if (add && ConnectionDomains.TryGet(link.Domain, out var connection) && connection.CarriesLength)
            {
                link = CuriousContraptions.Gpu.WorkshopConnections.MeasureRope(World.Construction.Instances, link.Source, link.Target, link.Output, link.Input);
            }
            if (World.Construction.Connections.Contains(link) == add) return true; // A second tap on the same button.
            var previous = World.Construction;
            var next = previous with { Connections = add ? previous.Connections.With(link) : previous.Connections.Without(link) };
            next.Validate(_core.Supply, _bundle);
            if (!await SubmitUndoableConstruction(previous, next)) return false;
            RefreshConnectionChoices(); RefreshConnectionArtwork(World.ShownRopes);
            _status.Text = add ? $"Connected: {TitleOf(link.Source)} to {TitleOf(link.Target)}."
                : $"Disconnected: {TitleOf(link.Source)} from {TitleOf(link.Target)}.";
            return true;
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) Refuse(failure); return false; }
    }
    private Vector3 SocketWorld(MachinePart part, PortId socket)
    {
        var instance = (WorkshopGenericInstance)World.Construction.Instances.Single(p => p.Id == part.AuthoredId);
        var position = World.Registry.Ports.LocalPosition(instance, socket);
        return part.ToGlobal(new(position.X, position.Y, position.Z));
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
        foreach (var node in _connectionSegments) node.Visible = false;
        foreach (var node in _connectionKnots) node.Visible = false;
        var segmentCount = 0; var knotCount = 0;
        foreach (var link in World.Construction.Connections)
        {
            if (link.Domain == WorkshopConnectionDomain.Mechanical) continue; // Drawn below from its wheels.
            var kind = ConnectionKinds.Of(link.Domain);
            _strandOpacity = StrandOpacity(link.Domain);
            if (link.Domain != WorkshopConnectionDomain.Rope)
            {
                var source = World.Parts.Single(part => part.AuthoredId == link.Source);
                var target = World.Parts.Single(part => part.AuthoredId == link.Target);
                DrawConnectionSegment(_connectionArtwork, ref segmentCount, SocketWorld(source, link.Output), SocketWorld(target, link.Input),
                    kind, true);
                continue;
            }
            var sourcePart = World.Parts.Single(part => part.AuthoredId == link.Source);
            var targetPart = World.Parts.Single(part => part.AuthoredId == link.Target);
            var isSourceGuide = IsGuide(sourcePart.Definition.PartId, link.Output);
            var isTargetGuide = IsGuide(targetPart.Definition.PartId, link.Input);
            var (span, fromSource) = World.RopeOf(link);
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
                    new(points[i].X, points[i].Y, points[i].Z), kind, state != RopeState.Open || i % 2 == 1);
            var (startIsGuide, endIsGuide) = fromSource ? (isSourceGuide, isTargetGuide) : (isTargetGuide, isSourceGuide);
            if (!startIsGuide) DrawConnectionKnot(_connectionArtwork, ref knotCount, start);
            if (!endIsGuide) DrawConnectionKnot(_connectionArtwork, ref knotCount, end);
        }
        DrawMechanicalLinks(ref segmentCount, ref knotCount);
        for (var i = segmentCount; i < _connectionSegments.Count; i++) _connectionSegments[i].Visible = false;
        for (var i = knotCount; i < _connectionKnots.Count; i++) _connectionKnots[i].Visible = false;

    }
    private void DrawMechanicalLinks(ref int segmentCount, ref int knotCount)
    {
        var artwork = _connectionArtwork ?? throw new InvalidOperationException("Connection artwork is absent.");
        _strandOpacity = StrandOpacity(WorkshopConnectionDomain.Mechanical);
        foreach (var geometry in World.MechanicalFrames)
        {
            for (var index = 1; index < geometry.Points.Length; index++)
                DrawConnectionSegment(artwork, ref segmentCount, GeometryPoint(geometry.Points[index - 1]),
                    GeometryPoint(geometry.Points[index]), ConnectionKinds.Of(WorkshopConnectionDomain.Mechanical), true);
            DrawConnectionKnot(artwork, ref knotCount, GeometryPoint(geometry.SourceMarker));
            DrawConnectionKnot(artwork, ref knotCount, GeometryPoint(geometry.TargetMarker));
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

    private void DrawConnectionSegment(Node3D parent, ref int segmentCount, Vector3 start, Vector3 end, in ConnectionKind kind, bool visible)
    {
        while (_connectionSegments.Count <= segmentCount) _connectionSegments.Add(NewSegment(parent));
        var node = _connectionSegments[segmentCount++];
        var offset = end - start; var length = offset.Length();
        node.Visible = visible && length > 0f;
        node.Position = (start + end) * .5f;
        node.Quaternion = length > 0f ? new Quaternion(Vector3.Up, offset / length) : Quaternion.Identity;
        var mesh = (CylinderMesh)node.Mesh;
        mesh.TopRadius = kind.StrandRadius; mesh.BottomRadius = kind.StrandRadius; mesh.Height = Mathf.Max(length, .001f);
        Tint(node, kind.Colour);
    }

    /// <summary>Gives a piece of the strand its colour, seen through while the strand is pale.</summary>
    private void Tint(MeshInstance3D node, Color colour)
    {
        var material = (StandardMaterial3D)node.MaterialOverride;
        material.AlbedoColor = colour with { A = _strandOpacity };
        material.Transparency = _strandOpacity < 1f ? BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass : BaseMaterial3D.TransparencyEnum.Disabled;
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

    private void DrawConnectionKnot(Node3D parent, ref int knotCount, Vector3 position)
    {
        while (_connectionKnots.Count <= knotCount) _connectionKnots.Add(WorkshopArtwork.Sphere(parent, .08f, KnotColour));
        var node = _connectionKnots[knotCount++]; node.Position = position; node.Visible = true;
        Tint(node, KnotColour);
    }
}
