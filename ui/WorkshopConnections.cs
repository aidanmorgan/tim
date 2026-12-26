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
    private readonly List<ShownSegment> _shownSegments = new();
    private readonly List<MeshInstance3D> _connectionKnots = new();
    private readonly List<Vector3> _shownKnots = new();
    private readonly record struct ShownSegment(Vector3 Start, Vector3 End, Color Colour, float Width);
    private readonly HashSet<(SimulationEpoch Epoch, RopeSpanId Span)> _queuedCuts = new();
    private readonly List<(RopeSpanId Rope, Button Button)> _cutViews = new(4);

    /// <summary>A compact text button; a null action leaves it inert (a control shown without an action).</summary>
    private static WorkshopButton SignalButton(string label, Action? action)
    {
        var button = Button(label, action); button.Text = label; button.Icon = null;
        button.AutowrapMode = TextServer.AutowrapMode.WordSmart; // A long label takes a second line, never a wider parts panel.
        button.AddThemeFontSizeOverride("font_size", 12); return button;
    }
    private static WorkshopButton SocketButton(WorkshopPort port, Action action, string prefix = "")
    {
        var presentation = port.Presentation;
        var button = SignalButton(presentation.GlyphPath is null ? prefix + presentation.Label : "", action);
        button.TooltipText = presentation.Label;
        button.AccessibilityName = presentation.Label;
        if (presentation.GlyphPath is { } glyph)
        {
            button.Icon = WorkshopIcons.Element(glyph);
            button.IconAlignment = HorizontalAlignment.Center;
            button.AddThemeConstantOverride("icon_max_width", 28);
        }
        // The socket's package-local id: several sockets of one part may share a role (D8), the id tells them apart.
        button.SetMeta("socket", port.Id.Value);
        return button;
    }
    private bool IsCut(RopeSpanId rope) =>
        Observed(rope, World.WorkshopRead.Presentation.Ropes) is { Integrity: RopeIntegrity.Cut };
    /// <summary>Each cut button says how far its cut is, and takes no press once it is asked for.</summary>
    private void RefreshCuts()
    {
        foreach (var (rope, button) in _cutViews)
        {
            var cut = IsCut(rope);
            var queued = _runWishes.HasCut(rope) || _queuedCuts.Contains((World.WorkshopRead.Epoch, rope));
            button.Text = cut ? "Rope cut" : queued ? "Cut queued" : "Cut rope";
            button.Disabled = cut || queued;
        }
    }
    private void ClearConnectionChoices()
    {
        _runControlViews.Clear(); _cutViews.Clear();
        if (_connectionChoices is null) return;
        foreach (var child in _connectionChoices.GetChildren()) { _connectionChoices.RemoveChild(child); child.QueueFree(); }
    }
    private void RefreshConnectionChoices()
    {
        ClearConnectionChoices();
        _drawnPanelForm = PanelForm;
        if (_connectionChoices is null || _selected is not { } part) return;
        AddConfigurationChoices(part);
        if (!Builds)
        {
            if (MachineTakesCommands)
                foreach (var link in World.Construction.Connections)
                {
                    if (!ConnectionViewOf(link.Domain).RopeSpan || (link.Source != part.AuthoredId && link.Target != part.AuthoredId)) continue;
                    if (Observed(World.RopeOf(link).Span, World.WorkshopRead.Presentation.Ropes) is not { } rope) continue;
                    var button = SignalButton("Cut rope", () => ChangeConnection(link, false));
                    _cutViews.Add((rope.Id, button));
                    _connectionChoices.AddChild(button);
                }
            RefreshCuts();
            return;
        }
        foreach (var port in World.Registry.Ports.Of(part.PartId))
        {
            if (!port.IsAvailable((WorkshopGenericInstance)World.Construction.Instances.Single(p => p.Id == part.AuthoredId))) continue;
            if (!WorkshopPortDirections.StartsConnection(port.Direction)) continue;
            var owner = part.AuthoredId;
            var button = SocketButton(port, () =>
            {
                if (!TakesEdit()) return;
                EndGizmo(false); CancelPosePreview(); _tool = null; ClearPreview();
                _linkSource = (owner, port); ClearConnectionChoices();
                _status.Text = ConnectionPrompt(port.Domain);
            }, "Connect ");
            button.Disabled = !Builds; _connectionChoices.AddChild(button);
        }
        foreach (var link in World.Construction.Connections)
        {
            if (link.Source != part.AuthoredId && link.Target != part.AuthoredId) continue;
            var button = SignalButton(DisconnectLabel(link.Domain), () => ChangeConnection(link, false));
            button.Icon = null; button.Disabled = !Builds; _connectionChoices.AddChild(button);
        }
    }
    private void ChooseConnectionTarget(MachinePart? target)
    {
        if (!CanEdit || _linkSource is not { } source) return;
        ClearConnectionChoices();
        if (target is null || target.AuthoredId == source.Owner)
        { Refuse("Choose another part with a matching input socket."); return; }
        var choices = 0;
        foreach (var port in World.Registry.Ports.Of(target.PartId))
        {
            if (!port.IsAvailable((WorkshopGenericInstance)World.Construction.Instances.Single(p => p.Id == target.AuthoredId))) continue;
            if (!WorkshopPortDirections.EndsConnection(port.Direction) || port.Domain != source.Port.Domain) continue;
            var link = new WorkshopConnection(source.Owner, source.Port.Id, target.AuthoredId, port.Id, port.Domain);
            var button = SocketButton(port, () => ChangeConnection(link, true), source.Port.Presentation.Label + " to ");
            _connectionChoices.AddChild(button); choices++;
        }
        if (choices == 0) Refuse("These parts have no matching sockets. Choose another part.");
        else _status.Text = "Connect the selected sockets.";
    }
    private async void ChangeConnection(WorkshopConnection link, bool add)
    {
        try { await ChangeConnectionAsync(link, add); }
        catch (Exception error) { HandlerFailed(nameof(ChangeConnection), error); }
    }
    internal async Task ChangeConnectionAsync(WorkshopConnection link, bool add)
    {
        if (!add && ConnectionViewOf(link.Domain).RopeSpan && MachineTakesCommands)
        {
            await WishAsync(new(WorkshopCommandKind.CutRope, Rope: World.RopeOf(link).Span));
            return;
        }
        if (!TakesEdit()) return;
        try
        {
            if (add && ConnectionDomains.TryGet(link.Domain, out var connection) && connection.CarriesLength)
            {
                link = CuriousContraptions.Gpu.WorkshopConnections.MeasureRope(_core.Supply, World.Construction.Instances, link.Source, link.Target, link.Output, link.Input);
            }
            var previous = World.Construction;
            var next = previous with { Connections = add ? previous.Connections.With(link) : previous.Connections.Without(link) };
            next.Validate(_core.Supply, _bundle);
            if (!await SubmitUndoableConstruction(previous, next)) return;
            _linkSource = null; RefreshConnectionChoices(); RefreshConnectionArtwork(World.ShownRopes);
            var view = ConnectionViewOf(link.Domain);
            _status.Text = add ? view.Connected : view.Disconnected;
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) Refuse(failure); }
    }
    /// <summary>An accepted cut counts as queued until a read shows the rope cut. The answer counts also when a newer read came before it,
    /// as it nearly always does while the machine runs.</summary>
    private async Task SendCutAsync(RopeSpanId span)
    {
        var epoch = World.WorkshopRead.Epoch;
        try
        {
            var result = (await World.CutRope(span)).Result;
            if (result.Outcome == WorkshopCommandOutcome.Applied) _queuedCuts.Add((epoch, span));
            else if (!_workshopUiRemoved && World.WorkshopRead.Epoch == epoch) TellRefusal(result.Reason, "Rope cut refused: " + result.Reason);
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) _status.Text = failure; }
    }
    /// <summary>One end of a drawn connection: its part, and where its socket lies in the part.</summary>
    private readonly record struct DrawnEnd(MachinePart Part, Vector3 Socket, bool Guide)
    {
        public Vector3 InWorld => Part.ToGlobal(Socket);
    }
    private readonly record struct DrawnConnection(ConnectionView View, Color Colour, DrawnEnd Source, DrawnEnd Target,
        (RopeSpanId Span, bool FromSource)? Rope);
    private DrawnConnection[] _drawnConnections = [];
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
            if (ConnectionViewOf(link.Domain) is { Colour: { } colour } view)
                drawn.Add(new(view, new(colour), End(link.Source, link.Output), End(link.Target, link.Input), view.RopeSpan ? World.RopeOf(link) : null));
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
        foreach (var (view, colour, source, target, rope) in DrawnConnections())
        {
            if (rope is not var (span, fromSource))
            {
                DrawConnectionSegment(_connectionArtwork, ref segmentCount, source.InWorld, target.InWorld, colour, view.Width, true);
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
                    new(points[i].X, points[i].Y, points[i].Z), colour, view.Width, state != RopeState.Open || i % 2 == 1);
            var (startIsGuide, endIsGuide) = fromSource ? (source.Guide, target.Guide) : (target.Guide, source.Guide);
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
            [WorkshopConnectionDomain.Activation] = new("Click a part with an ActivationIn socket. Escape cancels.", "Disconnect signal",
                "Activation connected.", "Activation disconnected.", "#ffd899", .025f, RopeSpan: false),
            [WorkshopConnectionDomain.Electrical] = new("Click a part with a PowerIn socket. Escape cancels.", "Disconnect supply",
                "Supply connected.", "Supply disconnected.", "#293954", .035f, RopeSpan: false),
            [WorkshopConnectionDomain.Rope] = new("Click another Tie socket. Rope length is measured when connected. Escape cancels.",
                "Disconnect rope", "Rope connected.", "Rope disconnected.", "#d69c47", .025f, RopeSpan: true),
            [WorkshopConnectionDomain.Mechanical] = new("Click a part with a DriveIn socket. Escape cancels.", "Disconnect shaft",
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

    private void DrawConnectionSegment(Node3D parent, ref int segmentCount, Vector3 start, Vector3 end, Color colour, float width, bool visible)
    {
        while (_connectionSegments.Count <= segmentCount)
        {
            _connectionSegments.Add(WorkshopArtwork.Cylinder(parent, width, 1f, colour));
            _shownSegments.Add(default);
        }
        var index = segmentCount++;
        var node = _connectionSegments[index];
        var offset = end - start; var length = offset.Length();
        node.Visible = visible && length > 0f;
        var shown = new ShownSegment(start, end, colour, width);
        if (_shownSegments[index] == shown) return;
        _shownSegments[index] = shown;
        node.Position = (start + end) * .5f;
        node.Quaternion = length > 0f ? new Quaternion(Vector3.Up, offset / length) : Quaternion.Identity;
        var mesh = (CylinderMesh)node.Mesh;
        mesh.TopRadius = width; mesh.BottomRadius = width; mesh.Height = Mathf.Max(length, .001f);
        ((StandardMaterial3D)node.MaterialOverride).AlbedoColor = colour;
    }

    private void DrawConnectionKnot(Node3D parent, ref int knotCount, Vector3 position)
    {
        while (_connectionKnots.Count <= knotCount)
        {
            _connectionKnots.Add(WorkshopArtwork.Sphere(parent, .055f, new("#f7cb52")));
            _shownKnots.Add(Vector3.Zero);
        }
        var index = knotCount++;
        _connectionKnots[index].Visible = true;
        if (_shownKnots[index] == position) return;
        _shownKnots[index] = position;
        _connectionKnots[index].Position = position;
    }


}
