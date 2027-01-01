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
    private Node3D? _connectionArtwork;
    private readonly List<MeshInstance3D> _connectionSegments = new();
    private readonly List<ShownSegment> _shownSegments = new();
    private readonly List<MeshInstance3D> _connectionKnots = new();
    private readonly List<ShownKnot> _shownKnots = new();
    /// <summary>How a strand is drawn: the colour of its kind, seen through while the strand is pale, and its thickness.</summary>
    /// <param name="InFront">Whether it is drawn in front of the parts.</param>
    private readonly record struct StrandLook(Color Colour, float Radius, bool InFront);
    private readonly record struct ShownSegment(Vector3 Start, Vector3 End, StrandLook Look);
    private readonly record struct ShownKnot(Vector3 At, Color Colour, bool InFront);
    private readonly HashSet<(SimulationEpoch Epoch, RopeSpanId Span)> _queuedCuts = new();

    /// <summary>A compact text button; a null action leaves it inert (a control shown without an action).</summary>
    private static WorkshopButton SignalButton(string label, Action? action)
    {
        var button = Button(label, action); button.Text = label; button.Icon = null;
        button.AddThemeFontSizeOverride("font_size", 14); return button;
    }
    private bool IsCut(RopeSpanId rope) =>
        Observed(rope, World.WorkshopRead.Presentation.Ropes) is { Integrity: RopeIntegrity.Cut };
    private void ChangeConnection(WorkshopConnection link, bool add) => ChangeConnectionAsync(link, add);
    internal Task<bool> ChangeConnectionAsync(WorkshopConnection link, bool add) => !add && link.Domain == WorkshopConnectionDomain.Rope && MachineTakesCommands
        ? AskMachine(new(WorkshopCommandKind.CutRope, Rope: World.RopeOf(link).Span))
        : AskToBuild(() => add ? ConnectAsync(link) : DisconnectAsync(new(link, [link])), ofThisMachine: true);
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
    private Task<bool> ConnectAsync(WorkshopConnection link) => ReconnectAsync(present =>
    {
        if (present.Any(link.Joins)) return null;
        var laid = ConnectionDomains.TryGet(link.Domain, out var connection) && connection.CarriesLength
            ? RopeSections.Leg(World.Construction.Instances, link) : link;
        return (present.With(laid), $"Connected: {Sockets.Connected(laid)}.");
    });
    /// <summary>Takes the strand away in one change, a rope with all its legs. One that is gone already is left at that.</summary>
    private Task<bool> DisconnectAsync(ChosenStrand strand) => ReconnectAsync(present =>
        new WorkshopConnections([.. present.Where(row => !strand.Has(row))]) is var left && left.Count == present.Count ? null
            : (left, $"Disconnected: {Sockets.Disconnected(strand.Whole)}."));
    /// <param name="change">The connections that are to be there and the words for it; null when nothing is to be done.</param>
    private async Task<bool> ReconnectAsync(Func<WorkshopConnections, (WorkshopConnections Next, string Said)?> change)
    {
        try
        {
            var previous = World.Construction;
            if (change(previous.Connections) is not var (connections, said)) return true;
            var next = previous with { Connections = connections };
            next.Validate(_core.Supply, _bundle);
            if (!await SubmitUndoableConstruction(previous, next, said)) return false;
            RefreshSettingsList(); RefreshConnectionArtwork(World.ShownRopes);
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
        if (_connectionArtwork is null)
        {
            _connectionArtwork = new Node3D { Name = "WorkshopConnections" };
            AddChild(_connectionArtwork);
        }
        var segmentCount = 0; var knotCount = 0; var strandCount = 0;
        foreach (var (link, source, target, rope) in DrawnConnections())
        {
            var look = StrandLookOf(link.Domain);
            var first = segmentCount;
            if (rope is not var (span, fromSource))
            {
                DrawConnectionSegment(_connectionArtwork, ref segmentCount, source.InWorld, target.InWorld, look, true);
                NoteStrand(ref strandCount, new(link, first, 1, source.InWorld, target.InWorld));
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
            var points = _core.Geometry.DrawRope(committed);
            for (var i = 1; i < points.Length; i++)
                DrawConnectionSegment(_connectionArtwork, ref segmentCount, new(points[i - 1].X, points[i - 1].Y, points[i - 1].Z),
                    new(points[i].X, points[i].Y, points[i].Z), look, state != RopeState.Open || i % 2 == 1);
            var (startIsGuide, endIsGuide) = fromSource ? (source.Guide, target.Guide) : (target.Guide, source.Guide);
            if (!startIsGuide) DrawConnectionKnot(_connectionArtwork, ref knotCount, start, look);
            if (!endIsGuide) DrawConnectionKnot(_connectionArtwork, ref knotCount, end, look);
            NoteStrand(ref strandCount, new(link, first, segmentCount - first, fromSource ? start : end, fromSource ? end : start));
        }
        DrawMechanicalLinks(ref segmentCount, ref knotCount, ref strandCount);
        ForgetStrandsFrom(strandCount);
        for (var i = segmentCount; i < _connectionSegments.Count; i++) _connectionSegments[i].Visible = false;
        for (var i = knotCount; i < _connectionKnots.Count; i++) _connectionKnots[i].Visible = false;
    }
    private void DrawMechanicalLinks(ref int segmentCount, ref int knotCount, ref int strandCount)
    {
        var artwork = _connectionArtwork ?? throw new InvalidOperationException("Connection artwork is absent.");
        var look = StrandLookOf(WorkshopConnectionDomain.Mechanical);
        foreach (var geometry in World.MechanicalFrames)
        {
            var first = segmentCount;
            for (var index = 1; index < geometry.Points.Length; index++)
                DrawConnectionSegment(artwork, ref segmentCount, GeometryPoint(geometry.Points[index - 1]),
                    GeometryPoint(geometry.Points[index]), look, true);
            var (source, target) = (GeometryPoint(geometry.SourceMarker), GeometryPoint(geometry.TargetMarker));
            DrawConnectionKnot(artwork, ref knotCount, source, look);
            DrawConnectionKnot(artwork, ref knotCount, target, look);
            // While another machine is put on the bench, a belt of the old one may still be drawn. It stands for no connection then.
            if (geometry.Target.Value - MechanicalLinkGeometry.TargetBase is var drawn && drawn < (ulong)_drawnBelts.Length)
                NoteStrand(ref strandCount, new(_drawnBelts[(int)drawn], first, segmentCount - first, source, target));
        }
    }

    /// <summary>A connection as it is drawn now: its pieces, one behind the other among all drawn ones, and where its two ends are. What is
    /// drawn is what a click takes.</summary>
    private readonly record struct DrawnStrand(WorkshopConnection Link, int First, int Count, Vector3 Source, Vector3 Target);
    private readonly List<DrawnStrand> _drawnStrands = new();
    /// <summary>Rises whenever a strand is drawn in another way than before.</summary>
    private int _strandChanges;

    private void NoteStrand(ref int strandCount, DrawnStrand strand)
    {
        var index = strandCount++;
        if (index == _drawnStrands.Count) _drawnStrands.Add(strand);
        else if (_drawnStrands[index] == strand) return;
        else _drawnStrands[index] = strand;
        _strandChanges++;
    }
    private void ForgetStrandsFrom(int count)
    {
        if (count == _drawnStrands.Count) return;
        _drawnStrands.RemoveRange(count, _drawnStrands.Count - count);
        _strandChanges++;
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
        _strandChanges++;
        node.Position = (start + end) * .5f;
        node.Quaternion = length > 0f ? new Quaternion(Vector3.Up, offset / length) : Quaternion.Identity;
        var mesh = (CylinderMesh)node.Mesh;
        mesh.TopRadius = look.Radius; mesh.BottomRadius = look.Radius; mesh.Height = Mathf.Max(length, .001f);
        Tint(node, look.Colour, look.InFront);
    }

    /// <summary>Gives a piece of the strand its colour, seen through where that is not solid. What is drawn in front of the parts comes after
    /// them, as all that is seen through does, and asks for no depth.</summary>
    private static void Tint(MeshInstance3D node, Color colour, bool inFront)
    {
        var material = (StandardMaterial3D)node.MaterialOverride;
        material.AlbedoColor = colour;
        material.NoDepthTest = inFront;
        material.RenderPriority = inFront ? 1 : 0;
        material.Transparency = inFront ? BaseMaterial3D.TransparencyEnum.Alpha
            : colour.A < 1f ? BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass : BaseMaterial3D.TransparencyEnum.Disabled;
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
        var shown = new ShownKnot(position, KnotColour with { A = strand.Colour.A }, strand.InFront);
        if (_shownKnots[index] == shown) return;
        _shownKnots[index] = shown;
        node.Position = position;
        Tint(node, shown.Colour, shown.InFront);
    }
}
