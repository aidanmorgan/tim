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
    private (GpuBodyId Owner, WorkshopPort Port)? _linkSource;
    private Node3D? _connectionArtwork;
    private readonly List<MeshInstance3D> _connectionSegments = new();
    private readonly List<MeshInstance3D> _connectionKnots = new();
    /// <summary>What lies over the strand that is drawn now, while another kind's tool is taken.</summary>
    private Material? _strandVeil;
    private readonly HashSet<(SimulationEpoch Epoch, RopeSpanId Span)> _queuedCuts = new();

    /// <summary>A compact text button; a null action leaves it inert (a control shown without an action).</summary>
    private static WorkshopButton SignalButton(string label, Action? action)
    {
        var button = Button(label, action); button.Text = label; button.Icon = null;
        button.AddThemeFontSizeOverride("font_size", 13); return button;
    }
    /// <summary>A button for one socket: the words of what it does, beside the socket's picture where it has one.</summary>
    private static WorkshopButton SocketButton(WorkshopPort port, Action action, string words)
    {
        var button = SignalButton(words, action);
        // Long words take a second line and leave the panel as wide as it is.
        button.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        if (port.Presentation.GlyphPath is { } glyph)
        {
            button.Icon = WorkshopIcons.Element(glyph);
            button.IconAlignment = HorizontalAlignment.Left;
            button.AddThemeConstantOverride("icon_max_width", 28);
        }
        // The socket's package-local id: several sockets of one part may share a role (D8), the id tells them apart.
        button.SetMeta("socket", port.Id.Value);
        return button;
    }
    private void ClearConnectionChoices()
    {
        if (_connectionChoices is null) return;
        ClosePanel(); _partButtons.Clear(); RemoveOtherChoices();
    }
    private void RefreshConnectionChoices()
    {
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
        if (!InBuild)
        {
            if (World.WorkshopPhase is WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused)
                foreach (var rope in World.WorkshopRead.Presentation.Ropes)
                {
                    if (rope.BodyA != part.AuthoredId && rope.BodyB != part.AuthoredId) continue;
                    var span = rope.Id;
                    var queued = _queuedCuts.Contains((World.WorkshopRead.Epoch, span));
                    var button = SignalButton(queued ? "Cut queued" : rope.Integrity == RopeIntegrity.Cut ? "Rope cut" : "Cut rope",
                        () => ChangeConnection(World.Construction.Connections.Single(link => ConnectionViewOf(link.Domain).RopeSpan &&
                            ((link.Source == rope.BodyA && link.Target == rope.BodyB) || (link.Source == rope.BodyB && link.Target == rope.BodyA))), false));
                    button.Disabled = queued || rope.Integrity == RopeIntegrity.Cut;
                    _connectionChoices.AddChild(button);
                }
            return;
        }
        foreach (var port in World.Registry.Ports.Of(part.PartId))
        {
            if (!port.IsAvailable((WorkshopGenericInstance)World.Construction.Instances.Single(p => p.Id == part.AuthoredId))) continue;
            if (!WorkshopPortDirections.StartsConnection(port.Direction)) continue;
            var owner = part.AuthoredId;
            ShowPartButton(new(part.PartId, owner, port.Id, null), () => SocketButton(port, () => AskToBuild(() =>
            {
                if (_selected?.AuthoredId != owner) { _status.Text = WorkshopRejectionWords.ChangedMeanwhile; return; }
                EndGizmo(false); _tool = null; ClearPreview(); _dragging = _lifting = false;
                _linkSource = (owner, port); ClearConnectionChoices();
                _status.Text = ConnectionPrompt(port.Domain);
            }, ofThisMachine: true), "Connect " + port.Presentation.Label));
        }
        foreach (var link in World.Construction.Connections)
        {
            if (link.Source != part.AuthoredId && link.Target != part.AuthoredId) continue;
            ShowPartButton(new(part.PartId, part.AuthoredId, null, link),
                () => SignalButton(DisconnectLabel(link.Domain), () => ChangeConnection(link, false)));
        }
    }
    private void ChooseConnectionTarget(MachinePart? target)
    {
        if (!CanEdit || _linkSource is not { } source) return;
        ClearConnectionChoices();
        if (target is null || target.AuthoredId == source.Owner)
        { _status.Text = "Choose another part."; return; }
        var choices = 0;
        foreach (var port in World.Registry.Ports.Of(target.PartId))
        {
            if (!port.IsAvailable((WorkshopGenericInstance)World.Construction.Instances.Single(p => p.Id == target.AuthoredId))) continue;
            if (!WorkshopPortDirections.EndsConnection(port.Direction) || port.Domain != source.Port.Domain) continue;
            var link = new WorkshopConnection(source.Owner, source.Port.Id, target.AuthoredId, port.Id, port.Domain);
            var button = SocketButton(port, () => ChangeConnection(link, true), source.Port.Presentation.Label + " to " + port.Presentation.Label);
            _connectionChoices.AddChild(button); choices++;
        }
        _status.Text = choices == 0 ? "These parts do not fit together. Choose another part."
            : "Choose what to connect.";
    }
    private void ChangeConnection(WorkshopConnection link, bool add) => ChangeConnectionAsync(link, add);
    internal Task<bool> ChangeConnectionAsync(WorkshopConnection link, bool add) => !add && ConnectionViewOf(link.Domain).RopeSpan &&
        World.WorkshopPhase is WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused
            ? Ask(_ => CutAsync(link)) : AskToBuild(() => ReconnectAsync(link, add), ofThisMachine: true);
    private async Task<bool> CutAsync(WorkshopConnection link)
    {
        if (World.WorkshopPhase is not (WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused)) return true;
        var span = World.WorkshopRead.Presentation.Ropes.ToArray().Single(rope =>
            (rope.BodyA == link.Source && rope.BodyB == link.Target) || (rope.BodyA == link.Target && rope.BodyB == link.Source)).Id;
        var epoch = World.WorkshopRead.Epoch;
        var completion = await World.CutRope(span);
        if (_workshopUiRemoved || !completion.Applicable) return false;
        var taken = completion.Result.Outcome == WorkshopCommandOutcome.Applied;
        if (taken) _queuedCuts.Add((epoch, span));
        _status.Text = taken ? "Cut queued. It takes effect on the next physical step." : WorkshopRejectionWords.Of(completion.Result);
        RefreshConnectionChoices();
        return taken;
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
            _linkSource = null; RefreshConnectionChoices(); RefreshConnectionArtwork(World.WorkshopRead.Presentation.Ropes);
            var view = ConnectionViewOf(link.Domain);
            _status.Text = add ? view.Connected : view.Disconnected;
            return true;
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) _status.Text = failure; return false; }
    }
    private Vector3 SocketWorld(MachinePart part, PortId socket)
    {
        var instance = (WorkshopGenericInstance)World.Construction.Instances.Single(p => p.Id == part.AuthoredId);
        var position = World.Registry.Ports.LocalPosition(instance, socket);
        return part.ToGlobal(new(position.X, position.Y, position.Z));
    }

    internal void RefreshConnectionArtwork(ReadOnlySpan<RopeSpanRead> ropes)
    {
        ReconcileQueuedCuts();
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
            var view = ConnectionViewOf(link.Domain);
            if (view.Colour is not { } colour) continue;
            _strandVeil = Veil.Over(FadesStrand(link.Domain));
            if (!view.RopeSpan)
            {
                var source = World.Parts.Single(part => part.AuthoredId == link.Source);
                var target = World.Parts.Single(part => part.AuthoredId == link.Target);
                DrawConnectionSegment(_connectionArtwork, ref segmentCount, SocketWorld(source, link.Output), SocketWorld(target, link.Input),
                    new(colour), view.Width, true);
                continue;
            }
            var sourcePart = World.Parts.Single(part => part.AuthoredId == link.Source);
            var targetPart = World.Parts.Single(part => part.AuthoredId == link.Target);
            var isSourceGuide = IsGuide(sourcePart.Definition.PartId, link.Output);
            var isTargetGuide = IsGuide(targetPart.Definition.PartId, link.Input);
            RopeSpanRead? observed = null;
            foreach (var rope in ropes)
                if ((rope.BodyA == link.Source && rope.BodyB == link.Target) ||
                    (rope.BodyA == link.Target && rope.BodyB == link.Source)) { observed = rope; break; }
            if (observed is not { } committed)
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
                    new(points[i].X, points[i].Y, points[i].Z), new(colour), view.Width, state != RopeState.Open || i % 2 == 1);
            var startIsGuide = committed.BodyA == link.Source ? isSourceGuide : isTargetGuide;
            var endIsGuide = committed.BodyB == link.Target ? isTargetGuide : isSourceGuide;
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
        _strandVeil = Veil.Over(FadesStrand(WorkshopConnectionDomain.Mechanical));
        foreach (var geometry in World.MechanicalFrames)
        {
            for (var index = 1; index < geometry.Points.Length; index++)
                DrawConnectionSegment(artwork, ref segmentCount, GeometryPoint(geometry.Points[index - 1]),
                    GeometryPoint(geometry.Points[index]), new("#293954"), .025f, true);
            DrawConnectionKnot(artwork, ref knotCount, GeometryPoint(geometry.SourceMarker));
            DrawConnectionKnot(artwork, ref knotCount, GeometryPoint(geometry.TargetMarker));
        }
    }
    /// <summary>How the Workshop talks about and draws one connection domain: its prompt, disconnect label, connected and disconnected
    /// status, and the colour and width of its drawn link. A null colour is not drawn from the link (shafts are drawn from their
    /// mechanical frames); a rope is drawn along its committed span.</summary>
    internal sealed record ConnectionView(string Prompt, string Disconnect, string Connected, string Disconnected, string? Colour,
        float Width, bool RopeSpan);

    private static readonly System.Collections.Frozen.FrozenDictionary<WorkshopConnectionDomain, ConnectionView> ConnectionViews =
        System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new Dictionary<WorkshopConnectionDomain, ConnectionView>
        {
            [WorkshopConnectionDomain.Activation] = new("Choose a part that takes a signal.", "Disconnect signal",
                "Activation connected.", "Activation disconnected.", "#ffd899", .025f, RopeSpan: false),
            [WorkshopConnectionDomain.Electrical] = new("Choose a part that takes power.", "Disconnect supply",
                "Supply connected.", "Supply disconnected.", "#293954", .035f, RopeSpan: false),
            [WorkshopConnectionDomain.Rope] = new("Choose the part for the other end.",
                "Disconnect rope", "Rope connected.", "Rope disconnected.", "#d69c47", .025f, RopeSpan: true),
            [WorkshopConnectionDomain.Mechanical] = new("Choose a part that can be turned.", "Disconnect shaft",
                "Shaft connected.", "Shaft disconnected.", null, 0f, RopeSpan: false),
        });

    internal static ConnectionView ConnectionViewOf(WorkshopConnectionDomain domain) =>
        ConnectionViews.TryGetValue(domain, out var view) ? view : throw new ArgumentOutOfRangeException(nameof(domain));
    internal static string ConnectionPrompt(WorkshopConnectionDomain domain) => ConnectionViewOf(domain).Prompt;
    internal static string DisconnectLabel(WorkshopConnectionDomain domain) => ConnectionViewOf(domain).Disconnect;
    private Vector3 GeometryPoint(System.Numerics.Vector3 point) => World.ToGlobal(new(point.X, point.Y, point.Z));
    private void ReconcileQueuedCuts()
    {
        if (_queuedCuts.Count != 0)
        {
            var committed = World.WorkshopRead;
            var cutSpans = committed.Presentation.Ropes.ToArray().Where(row => row.Integrity == RopeIntegrity.Cut)
                .Select(row => row.Id).ToHashSet();
            if (_queuedCuts.RemoveWhere(pending => pending.Epoch != committed.Epoch || cutSpans.Contains(pending.Span)) != 0)
                RefreshConnectionChoices();
        }
    }

    private static bool IsGuide(PartId partId, PortId socket)
    {
        foreach (var p in DeclaredPorts.Current.Of(partId))
            if (p.Id == socket && p.AttachmentRole == RopeAttachmentRole.Guide) return true;
        return false;
    }

    private void DrawConnectionSegment(Node3D parent, ref int segmentCount, Vector3 start, Vector3 end, Color colour, float width, bool visible)
    {
        while (_connectionSegments.Count <= segmentCount)
            _connectionSegments.Add(WorkshopArtwork.Cylinder(parent, width, 1f, colour));
        var node = _connectionSegments[segmentCount++];
        var offset = end - start; var length = offset.Length();
        node.Visible = visible && length > 0f;
        node.MaterialOverlay = _strandVeil;
        node.Position = (start + end) * .5f;
        node.Quaternion = length > 0f ? new Quaternion(Vector3.Up, offset / length) : Quaternion.Identity;
        var mesh = (CylinderMesh)node.Mesh;
        mesh.TopRadius = width; mesh.BottomRadius = width; mesh.Height = Mathf.Max(length, .001f);
        ((StandardMaterial3D)node.MaterialOverride).AlbedoColor = colour;
    }

    private void DrawConnectionKnot(Node3D parent, ref int knotCount, Vector3 position)
    {
        while (_connectionKnots.Count <= knotCount)
            _connectionKnots.Add(WorkshopArtwork.Sphere(parent, .055f, new("#f7cb52")));
        var node = _connectionKnots[knotCount++]; node.Position = position; node.Visible = true;
        node.MaterialOverlay = _strandVeil;
    }


}
