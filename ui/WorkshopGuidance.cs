using Godot;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CuriousContraptions;

public partial class Workshop
{
    private MachinePart? _preview;
    private Window? _cameraFocusWindow;
    private static CanonicalRotation CaptureEditorRotation(Quaternion input)
    {
        var q = input.Normalized();
        var value = CanonicalRotation.Normalize(q.X, q.Y, q.Z, q.W);
        value.Validate();
        return value;
    }

    private CanonicalRotation _previewOrientation = CanonicalRotation.Identity;
    private Vector3 _grabOffset;
    private Vector2 _grabScreen;
    private Node3D _workGrid = null!;
    private OptionButton _layers = null!;
    private NumberRow _layerDepth = null!;
    private Label _buildHelp = null!;
    private bool _buildView, _lifting;
    /// <summary>How far above its standing place the chosen part is held by the height control.</summary>
    private Metres _placementRise;
    private Metres _liftStartRise, _grabRise;
    /// <summary>Where the pointer last was over the bench: the preview stays there while the pointer is over the menu.</summary>
    private Vector2? _previewScreen;
    /// <summary>The search for the place of the new part or of the dragged one, whichever follows the pointer.</summary>
    private readonly PlaceSearch _search = new();
    private Vector2 _liftStartMouse, _liftScreenAxis;
    private Control _partTools = null!;
    private PlacementShadows _placementShadows = null!;
    private RotationGizmo _rotationGizmo = null!;
    private Button _moveModeButton = null!, _rotateModeButton = null!, _resizeModeButton = null!;

    private void MakeGuidance()
    {
        _workGrid = new Node3D { Name = "ActiveLayerGrid" };
        AddChild(_workGrid);
        _placementShadows = new PlacementShadows();
        AddChild(_placementShadows);
        _rotationGizmo = new RotationGizmo();
        AddChild(_rotationGizmo);
        _optionsContents.AddChild(Text("Camera", 14));
        var views = new HBoxContainer();
        views.AddChild(Button("↶ View", () => OrbitQuarter(-1)));
        views.AddChild(Button("View ↷", () => OrbitQuarter(1)));
        _optionsContents.AddChild(views);
        var zoom = new HBoxContainer();
        zoom.AddChild(Button("Zoom +", () => { _zoom = Mathf.Max(8, _zoom - 1); UpdateCamera(); }));
        zoom.AddChild(Button("Zoom −", () => { _zoom = Mathf.Min(22, _zoom + 1); UpdateCamera(); }));
        _optionsContents.AddChild(zoom);
        _optionsContents.AddChild(Button("Reset camera", () => SetBuildView(false)));
        _buildHelp = Paragraph("Right-drag to look around. Scroll to zoom.", 13, Muted, new(330, 32));
        _optionsContents.AddChild(_buildHelp);
        var advanced = new VBoxContainer { Visible = false };
        _optionsContents.AddChild(Button("Fine rotate", () => advanced.Visible = !advanced.Visible));
        _optionsContents.AddChild(advanced);
        AddRotationRow(advanced, "Tip", Vector3.Right);
        AddRotationRow(advanced, "Turn", Vector3.Up);
        AddRotationRow(advanced, "Tilt", Vector3.Back);
        var quick = new HBoxContainer();
        quick.AddChild(Button("↶ Tilt", () => AskToBuild(() => Rotate(new(0, 0, 5)))));
        quick.AddChild(Button("Tilt ↷", () => AskToBuild(() => Rotate(new(0, 0, -5)))));
        quick.AddChild(Button("Turn 90°", () => AskToBuild(() => Rotate(new(0, -90, 0)))));
        advanced.AddChild(quick);
        var height = new HBoxContainer();
        height.AddChild(Text("Height", 14));
        height.AddChild(Button("↑", () => AskToBuild(() => LiftStep(.5f))));
        height.AddChild(Button("↓", () => AskToBuild(() => LiftStep(-.5f))));
        advanced.AddChild(height);
        var modes = new HBoxContainer();
        modes.AddChild(Button("Front view", () => SetBuildView(true)));
        modes.AddChild(Button("3D view", () => SetBuildView(false)));
        advanced.AddChild(modes);
        _layers = ListLook.Dress(new OptionButton { Name = "LayerPicker", CustomMinimumSize = new(190, 36) });
        _layers.ItemSelected += index => PickLayer(_layers.GetItemMetadata((int)index).AsSingle());
        advanced.AddChild(_layers);
        var (row, depth) = (new HBoxContainer(), Text("Depth", 14));
        row.AddChild(depth);
        _layerDepth = AddNumber("LayerDepth", 0, new(-4, 4, .1f), depth, "Depth (m)");
        _layerDepth.Stepped += TakeLayerDepth;
        _layerDepth.Ended += TakeLayerDepth;
        row.AddChild(_layerDepth);
        advanced.AddChild(row);
        _moveToLayer = Button("Move selected here", () => AskToBuild(MoveSelectedToLayer));
        advanced.AddChild(_moveToLayer);

        var contextual = new VBoxContainer();
        _partDockContents.AddChild(contextual);
        _partTools = contextual;
        _partTools.Name = "PartTools";
        _partTools.Visible = false;
        var actions = new GridContainer { Columns = 2 };
        _moveModeButton = HandlesButton("Move mode", PartHandles.Move);
        _rotateModeButton = HandlesButton("Rotate mode", PartHandles.Turn);
        actions.AddChild(_moveModeButton);
        actions.AddChild(_rotateModeButton);
        _resizeModeButton = HandlesButton("Resize mode", PartHandles.Resize);
        _resizeModeButton.Visible = false;
        actions.AddChild(_resizeModeButton);
        var lift = Button("↕ Lift", () => { });
        lift.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) return;
            var (screen, atOnce) = (GetViewport().GetMousePosition(), true);
            AskToBuild(() => { if (atOnce) BeginLift(screen); else SayNotDone(WorkshopRejectionWords.StillWorking); });
            atOnce = false;
        };
        advanced.AddChild(lift);
        _removeButton = Button("Remove", DeleteSelected);
        WorkshopIcons.ApplyWithWord(_removeButton, "Remove");
        actions.AddChild(_removeButton);
        contextual.AddChild(actions);
        lift.MouseBehaviorRecursive = Control.MouseBehaviorRecursiveEnum.Enabled; // A drag on this button lifts the part and never scrolls.
        _numberPad = new NumberPad();
        _canvas.AddChild(_numberPad); // Last, so that it stands over every panel.
    }

    /// <summary>Move, Turn or Resize: pressed once it shows its handles, pressed again it hides them.</summary>
    private WorkshopButton HandlesButton(string action, PartHandles handles)
    {
        var button = Button(action, () => ShowHandles(_rotationGizmo.Shown == handles ? PartHandles.None : handles));
        WorkshopIcons.ApplyWithWord(button, action);
        button.ToggleMode = true;
        return button;
    }

    private void ShowHandles(PartHandles handles)
    {
        CancelPosePreview();
        EndGizmo(true);
        _rotationGizmo.Show(handles);
        RefreshToolVisibility();
    }

    private void AddRotationRow(VBoxContainer parent, string title, Vector3 axis)
    {
        var row = new HBoxContainer();
        var label = Text(title, 14);
        label.CustomMinimumSize = new(55, 0);

        row.AddChild(label);
        var decrease = Button(title + " −", () => AskToBuild(() => Rotate(axis * -5)));
        var increase = Button(title + " +", () => AskToBuild(() => Rotate(axis * 5)));
        row.AddChild(decrease);
        row.AddChild(increase);
        parent.AddChild(row);
    }

    private void SetBuildView(bool build)
    {
        CancelPosePreview();
        _buildView = build;
        _cameraPan = Vector3.Zero;
        ClearCameraMotion();
        _orbiting = false;
        OpenView(front: build);
        RefreshLayerAppearance();
    }

    // Selecting a layer never silently moves the selected part.
    private void TakeLayerDepth()
    {
        PickLayer(_layerDepth.Value);
        _layerDepth.Show((float)_depth.Value);
    }

    /// <summary>How often the player has picked a depth. That counts at once, so a press that already waits is not meant for it.</summary>
    private int _layerPicks;
    private void PickLayer(float depth)
    {
        _layerPicks++;
        SetLayer(depth);
    }

    private void SetLayer(float depth)
    {
        if (!Builds) return;
        _depth = new(Mathf.Clamp(depth, -4f, 4f));
        _depthText.Text = "Drag to slide · Lift for height";
        _workGrid.Position = new(0, 0, (float)_depth.Value - .03f);
        _layerDepth.Show((float)_depth.Value);
        RefreshLayers();
        RefreshLayerAppearance();
    }

    private WorkshopButton _moveToLayer = null!;

    private void RefreshLayers()
    {
        if (_layers == null) return;
        var editable = Builds;
        _picker.Disabled = _layers.Disabled = _moveToLayer.Disabled = !editable;
        _layerDepth.Editable = editable;
        _layers.Clear();
        var depths = World.Parts.Select(p => Mathf.Snapped(p.Position.Z, .1f)).Append(0).Append((float)_depth.Value)
            .Distinct().OrderBy(z => z).ToArray();
        for (var i = 0; i < depths.Length; i++)
        {
            var depth = depths[i];
            var count = World.Parts.Count(p => Mathf.Abs(p.Position.Z - depth) < .05f);
            var location = depth < -.05f ? "Back" : depth > .05f ? "Front" : "Middle";
            _layers.AddItem($"{location} {depth:+0.0;-0.0;0.0} m · {count} parts");
            _layers.SetItemMetadata(i, depth);
            if (Mathf.Abs(depth - (float)_depth.Value) < .05f) _layers.Select(i);
        }
    }

    private async Task<bool> MoveSelectedToLayer()
    {
        if (!CanEdit) return true;
        if (_selected is not { Locked: false } part)
        { Refuse("Select a movable part, choose a layer, then move it here."); return true; }
        CancelPosePreview();
        if (Mathf.IsEqualApprox(part.Position.Z, (float)_depth.Value)) { Refuse("The part is already at this depth. Choose another depth first."); return true; }
        var moved = CommitSelectedPosition(part, part.Position with { Z = (float)_depth.Value });
        RefreshLayers();
        RefreshLayerAppearance();
        return await moved;
    }

    private void RefreshLayerAppearance()
    {
        if (_workGrid == null) return;
        _workGrid.Visible = false;
        _buildHelp.Text = _inRun ? "Watch your machine work" :
            _buildView ? "Front view · drag up/down or sideways" : "Drag to slide a part · WASD and Q/E move the view";
        foreach (var part in World.Parts)
        {
            part.SetOpacity(OpacityOf(part));
            part.SetSelected(part == _selected);
        }
    }

    /// <summary>A new part in hand is seen through; one that goes with the pointer before its place is judged is much paler. In the front
    /// view the parts at other depths are pale, and with a tool those that it has no use for.</summary>
    private const float PreviewOpacity = .5f, UnjudgedOpacity = .2f, OtherDepthOpacity = .25f, UnusedOpacity = 1 / 3f;

    /// <summary>How much of its own look a part keeps. With more than one reason to be pale the palest counts.</summary>
    private float OpacityOf(MachinePart part)
    {
        var opacity = part == _selected && _search.Unjudged is not null ? UnjudgedOpacity : 1f;
        if (!InChosenLayer(part)) opacity = Mathf.Min(opacity, OtherDepthOpacity);
        return _unused.Contains(part) ? Mathf.Min(opacity, UnusedOpacity) : opacity;
    }

    private void CreatePreview(PartId id)
    {
        _preview = World.Registry.Create(id);
        _preview.PreparePreview();
        _preview.Position = new(0, 2, (float)_depth.Value);
        AddChild(_preview); // Deliberately not a World part: no inventory or physics effects.
        _preview.SetOpacity(PreviewOpacity);
        _preview.Visible = false;
    }

    private Quaternion PreviewRotation() =>
        new(_previewOrientation.X, _previewOrientation.Y, _previewOrientation.Z, _previewOrientation.W);

    /// <summary>The place of a new part where no search is needed: in the front view its centre is at the pointer on the chosen depth, and
    /// off the bench there is none.</summary>
    private ComposedPlacement PointerPlacement(SnapMover mover, BenchAim aim) =>
        aim.Layer is { } depth && aim.On(depth) is { } at
            ? World.Placement.Compose(World.Registry.Definitions, World.Construction.Instances, mover, at, PreviewRotation())
            : new(default, PreviewRotation(), null, PlacementRefusal.OutsideBench);

    private SnapMover NewMover(PartId part) => new(part, _nextId, false, World.CaptureParameters(part, _nextId, _preview?.Dimensions));

    /// <summary>What of the bench, or of a part on it, the pointer is on in the angled view.</summary>
    private PointedSurface? BenchUnder(SnapMover mover, BenchAim aim) =>
        aim.Layer is null && SurfaceUnder(mover, aim) is { } pointed && Workbench.Over(pointed.Point) ? pointed : null;

    /// <summary>The place a click asks for (Story 9R.6, F.6 F-1): in the angled view the part stands on what lies under the pointer, or is held
    /// above it by the height control. A long search goes on over the next frames. Null when the click is given up meanwhile.</summary>
    private async Task<ComposedPlacement?> ClickedPlace(PartId tool, BenchAim aim)
    {
        var mover = NewMover(tool);
        if (BenchUnder(mover, aim) is not { } pointed) return PointerPlacement(mover, aim);
        _search.PointAt(pointed);
        _search.Finish();
        var place = SearchPreview(mover);
        if (place is null) await FinishSearch(() => (place = SearchPreview(mover)) is not null);
        return place;
    }

    /// <summary>A click or a release that still looks for its place: what goes on with that in the next frame, and who waits for the end.
    /// Until then the part stands pale where the pointer was, and the bench takes no other change.</summary>
    private (Func<bool> Look, TaskCompletionSource<bool> Answer)? _finishing;

    /// <summary>Looks once in every frame until <paramref name="look"/> is true. False when it is given up.</summary>
    private Task<bool> FinishSearch(Func<bool> look)
    {
        var answer = new TaskCompletionSource<bool>();
        _finishing = (look, answer);
        return answer.Task;
    }

    private void EndFinishing(bool found)
    {
        if (_finishing is not { } finishing) return;
        _finishing = null;
        finishing.Answer.SetResult(found);
    }

    private PointedSurface? SurfaceUnder(SnapMover mover, BenchAim aim, GrabbedFoot? grabbed = null) =>
        World.Placement.Under(World.Construction.Instances, mover.Body, aim.Origin, aim.Direction, grabbed,
            far: grabbed is not null && PagePixels(aim.At - _grabScreen - _dragPressScreen) >= LargestNudgePixels);

    /// <summary>A drag shorter than this, in pixels of the page, only nudges a part, by mouse and by finger alike.</summary>
    private const float LargestNudgePixels = 24f;

    /// <summary>The length on the page of a way in the game's picture, which the window scales to its own size: on a phone 24 pixels are
    /// a much longer way in the picture than on a desktop.</summary>
    private float PagePixels(Vector2 way) =>
        GetViewport().GetFinalTransform().BasisXform(way).Length() / DisplayServer.ScreenGetScale();

    /// <summary>Where the grabbed part stood, and what hid that place: the drag looks through it until the pointer leaves it.</summary>
    private GrabbedFoot? _grabbedFoot;

    private SnapMover Mover(MachinePart part) => new(part.PartId, part.AuthoredId, part.Locked,
        World.CaptureParameters(part.PartId, part.AuthoredId, part.Dimensions));

    /// <summary>The lowest height a part may be moved to: standing on the bench top, or where it already is.</summary>
    private float Lowest(MachinePart part) => Mathf.Min(part.Position.Y, World.Placement.Footing(Mover(part), part.Quaternion));

    private void GrabSelected(MachinePart part, Vector2 screen)
    {
        _pointerStart = part.Transform;
        _grabOffset = WorkPoint(screen, part.Position.Z) is { } grabbed ? part.Position - grabbed : Vector3.Zero;
        var (below, raised) = World.Placement.Held(World.Construction.Instances, Mover(part), part.Position, part.Quaternion);
        (_grabScreen, _grabRise) = (_camera.UnprojectPosition(below.Point) - screen, new(raised));
        _grabbedFoot = World.Placement.Grab(World.Construction.Instances, part.AuthoredId, _camera.ProjectRayOrigin(screen + _grabScreen), below);
    }

    /// <summary>The last place of a dragged part that the search gave, while the part goes with the pointer unjudged.</summary>
    private Transform3D _judgedDrag;

    /// <summary>Ends the search for a dragged part's place, and the pale look that goes with it.</summary>
    private void StopSearch()
    {
        var unjudged = _search.Unjudged is not null;
        _search.Stop();
        if (unjudged) RefreshLayerAppearance();
    }

    /// <summary>A dragged part follows the placing rule of the view: a new part put down at the pointer goes to the same place.</summary>
    private void DragSelected(MachinePart part, Vector2 screen)
    {
        if (_buildView)
        {
            StopSearch();
            if (WorkPoint(screen, _pointerStart.Origin.Z) is not { } point) return;
            var at = (point + _grabOffset).Clamp(new Vector3(-7, float.MinValue, -4), new Vector3(7, 9, 4));
            part.Position = World.Placement.OnGrid(Mover(part), at, part.Quaternion) with { Z = _pointerStart.Origin.Z };
            return;
        }
        if (SurfaceUnder(Mover(part), AimAt(screen + _grabScreen), _grabbedFoot) is not { } pointed) return;
        _search.PointAt(pointed);
        FollowPointer(part);
    }

    /// <summary>Goes on with the search for the dragged part's place. Until its answer the part stays at its last place, or, when that takes
    /// long, goes with the pointer unjudged.</summary>
    private ComposedPlacement? FollowPointer(MachinePart part)
    {
        var (mover, rotation, raised) = (Mover(part), _pointerStart.Basis.GetRotationQuaternion(), (float)_grabRise.Value);
        var wasUnjudged = _search.Unjudged is not null;
        if (!wasUnjudged) _judgedDrag = part.Transform;
        var found = SearchPlace(mover, raised, rotation);
        if (_search.Unjudged is { } aim)
            part.Transform = _pointerStart with { Origin = World.Placement.Aim(World.Construction.Instances, mover, aim, raised, rotation) };
        if (wasUnjudged != _search.Unjudged is not null) RefreshLayerAppearance();
        if (found is not { } pose) return null;
        // A part with no room here goes back to its last place and says why until the pointer finds one.
        part.Transform = _judgedDrag;
        _reason = null;
        if (pose.Refusal != PlacementRefusal.None) { Refuse(WorkshopBenchPlacement.RefusalMessage(pose.Refusal)); return pose; }
        part.Transform = pose.Snap is null ? _pointerStart with { Origin = pose.Position } : new(new Basis(pose.Rotation), pose.Position);
        return pose;
    }

    /// <summary>The snap a moved part would take on release (D4): never for a locked part, and only in idle construction.</summary>
    private SnapJoin? MoveSnap(MachinePart part) => CanEdit
        ? SnapSockets.Find(World.Registry.Definitions, World.Construction.Instances, Mover(part), part.Position, part.Quaternion)
        : null;

    private static readonly Color SnapGold = new("#f7cb52");
    private MeshInstance3D? _snapMarker;
    /// <summary>The marker ring's radius beyond the opening's bore (m): it clears the 0.13 m rim of a collar.</summary>
    private const float SnapRingClearance = .21f;
    private const float SnapRingThickness = .05f;
    /// <summary>A gold ring around the opening the preview or drag would snap to; presentation only, never a World part.</summary>
    private void ShowSnap(SnapJoin? snap)
    {
        if (snap is not { } joined) { if (_snapMarker != null) _snapMarker.Visible = false; return; }
        var radius = joined.Bore + SnapRingClearance;
        _snapMarker ??= WorkshopArtwork.Ring(this, radius, SnapRingThickness, SnapGold);
        if (((TorusMesh)_snapMarker.Mesh).OuterRadius != radius + SnapRingThickness)
            _snapMarker.Mesh = WorkshopArtwork.RingMesh(radius, SnapRingThickness);
        _snapMarker.Name = "SnapSocketMarker";
        _snapMarker.Position = joined.Joint;
        // The ring is symmetric: an axis pointing straight down needs no turn.
        _snapMarker.Quaternion = joined.Axis.Dot(Vector3.Up) > -.999f ? new Quaternion(Vector3.Up, joined.Axis.Normalized()) : Quaternion.Identity;
        _snapMarker.Visible = true;
    }

    private void ClearPreview()
    {
        ShowSnap(null);
        if (_preview == null) return;
        _search.Stop();
        RemoveChild(_preview);
        _preview.Free();
        _preview = null;
        EndFinishing(false); // Last, because what waits for it goes on at once.
    }

    internal void CancelTool()
    {
        _tool = null;
        _tools.PutAway();
        _reason = null;
        GiveUpPose();
        _orbiting = false;
        ClearPreview();
        Select(null);
        RefreshLayerAppearance();
        if (_status != null && CanEdit) _status.Text = RestingWords;
    }

    public override void _Process(double delta) => ProcessFrame(FrameDelta(delta));

    private static float FrameDelta(double delta)
    {
        if (!double.IsFinite(delta) || delta < 0)
            throw new ArgumentOutOfRangeException(nameof(delta));
        // Camera motion already limits a frame to 0.1 seconds; clamp before narrowing.
        return (float)Math.Min(delta, .1);
    }

    private void ProcessFrame(float delta)
    {
        RefreshPhysicsObservation();
        RefreshConnectionArtwork(World.ShownRopes);
        // The clock shows the moment that the parts and ropes are drawn at.
        _time.Text = $"{World.DisplaySimulationTime.SecondsSince(default):00.00} s";
        _slowRun.Visible = _speed.Observe(World.WorkshopPhase, World.WorkshopRead.Tick, World.Construction.Settings.SimulationRate, FrameClock());
        ApplyUiBindings();
        PanCamera(delta);
        RefreshPlacementPreview();
        RefreshToolVisibility();
        RefreshToolBar();
        ShowButtonWords();
        FitPanels();
        RefreshStrands();
        PlaceSlowRun();
    }

    /// <summary>The time in one frame for the search for a free place: with it a frame stays under 33 ms on the page.</summary>
    internal TimeSpan SearchTime { get; set; } = TimeSpan.FromMilliseconds(8);

    /// <summary>The time in one frame for the search of a click or a release. The part stands still then, so longer frames are not seen, and the
    /// answer comes sooner.</summary>
    internal TimeSpan FinishTime { get; set; } = TimeSpan.FromMilliseconds(50);

    /// <summary>The clock that tells how long a part in hand has waited for its place.</summary>
    internal TimeProvider SearchClock { set => _search.Clock = value; }

    private ComposedPlacement? SearchPlace(SnapMover mover, float raised, Quaternion rotation) =>
        _search.Continue(at => World.Placement.PutDown(World.Registry.Definitions, World.Construction.Instances, mover, at, raised, rotation,
            _search.Finishing ? FinishTime : SearchTime));

    private void RefreshPlacementPreview()
    {
        if (_finishing is { } finishing)
        {
            if (finishing.Look()) EndFinishing(true);
            return;
        }
        if (_preview == null)
        {
            if (_dragging && _search.Open && _selected is { Locked: false } dragged && CanEdit) FollowPointer(dragged);
            // A part moved by the pointer shows the joint it would snap to on release.
            var moved = _rotationGizmo is { Shown: PartHandles.Move, HasPointerChange: true } ? _selected : MovedPointerTarget();
            ShowSnap(moved is null || _search.Unjudged is not null ? null : MoveSnap(moved));
            return;
        }
        if (!CanEdit) { ShowPreviewAt(null); return; }
        if (!_lifting && GetViewport().GuiGetHoveredControl() == null) _previewScreen = GetViewport().GetMousePosition();
        ShowPreviewAt(_previewScreen);
    }

    private void RefreshToolVisibility()
    {
        var target = _preview ?? _selected;
        _cancelButton.Visible = !_inRun && _tool is not null;
        RefreshWayOut();
        _connectionChoices.Visible = (Builds && _selected is not null) ||
            (_selected?.Definition?.PartId is { } selectedPart && (DeclaredPhysics.RunControls(_bundle, selectedPart).Count != 0 ||
                World.Registry.Ports.HasRopeAttachment(selectedPart)) &&
                MachineTakesCommands);
        _removeButton.Visible = _preview == null && _selected is { Locked: false };
        _partTools.Visible = !_inRun && _preview is null && _selected is { Locked: false } && !_rotationGizmo.Dragging && !_optionsPanel.Visible;
        _rotationGizmo.Follow(_selected, !_inRun && _tool is null, _camera);
        _placementShadows.Follow(World.Parts, _preview, _selected, !_inRun);
        _detail.Visible = target != null;
        _time.Visible = _inRun;
        _resizeModeButton.Visible = _preview == null && _selected is IResizablePart resizable && resizable.ResizableAxes != ResizeAxes.None && !_selected.Locked;
        _resizeModeButton.ButtonPressed = _rotationGizmo.Shown == PartHandles.Resize;
        _moveModeButton.ButtonPressed = _rotationGizmo.Shown == PartHandles.Move;
        _rotateModeButton.ButtonPressed = _rotationGizmo.Shown == PartHandles.Turn;
    }

    /// <summary>The placement preview at a screen point: the composed pose the click would place, hidden when the pointer is off the
    /// bench or the composed pose is refused (the click refuses the same pose). While the search for a place goes on the preview
    /// stays as it was, or, when that takes long, goes with the pointer in a paler look. Presentation only: it issues no command.</summary>
    private void ShowPreviewAt(Vector2? screen)
    {
        if (_preview == null) return;
        if (!CanEdit || screen is not { } at || _tool is not { } tool)
        {
            _search.Stop();
            _preview.Visible = false;
            ShowSnap(null);
            return;
        }
        var (mover, aim) = (NewMover(tool), AimAt(at));
        if (BenchUnder(mover, aim) is { } pointed)
        {
            _search.PointAt(pointed);
            SearchPreview(mover);
            return;
        }
        _search.Stop();
        ShowPreview(PointerPlacement(mover, aim));
    }

    /// <summary>Goes on with the search for the new part's place, and shows its answer or, when that takes long, the part unjudged.</summary>
    private ComposedPlacement? SearchPreview(SnapMover mover)
    {
        var found = SearchPlace(mover, (float)_placementRise.Value, PreviewRotation());
        if (found is { } composed) ShowPreview(composed);
        else if (_search.Unjudged is { } aim)
        {
            var place = World.Placement.Aim(World.Construction.Instances, mover, aim, (float)_placementRise.Value, PreviewRotation());
            ShowPreview(new(place, PreviewRotation(), null, PlacementRefusal.None), UnjudgedOpacity);
        }
        return found;
    }

    private void ShowPreview(ComposedPlacement composed, float opacity = PreviewOpacity)
    {
        if (_preview == null) return;
        _preview.SetOpacity(opacity);
        _preview.Visible = composed.Refusal == PlacementRefusal.None;
        if (_preview.Visible) (_preview.Position, _preview.Quaternion) = (composed.Position, composed.Rotation);
        ShowSnap(_preview.Visible ? composed.Snap : null);
    }

    private void OrbitQuarter(int direction)
    {
        CancelPosePreview();
        _buildView = false;
        _azimuth += direction * Mathf.Pi / 4;
        _elevation = Mathf.Max(.35f, _elevation);
        UpdateCamera();
        RefreshLayerAppearance();
    }

    private Task<bool> LiftStep(float amount)
    {
        var target = _preview ?? _selected;
        if (target is not { Locked: false }) { Refuse("Choose a part to place, or select a movable part first."); return Task.FromResult(true); }
        if (_preview is not null) { RaisePreview(_placementRise.Value + amount); return Task.FromResult(true); }
        CancelPosePreview();
        return CommitSelectedPosition(target, target.Position with { Y = Mathf.Clamp(target.Position.Y + amount, Lowest(target), 9) });
    }

    private void RaisePreview(float rise)
    {
        _placementRise = new(Mathf.Clamp(rise, 0f, 9f));
        ShowPreviewAt(_previewScreen);
    }

    private void BeginLift(Vector2 screen)
    {
        if (!CanEdit) return;
        var target = _preview ?? _selected;
        if (target is not { Locked: false }) return;
        _lifting = true;
        _dragging = _orbiting = false;
        _liftStartMouse = screen;
        _pointerStart = target.Transform;
        _liftStartRise = _placementRise;
        _liftScreenAxis = _camera.UnprojectPosition(target.Position + Vector3.Up) - _camera.UnprojectPosition(target.Position);
    }

    private void ClearCameraMotion() => _cameraKeys.Clear();

    /// <summary>A window without the focus hears of no key or button that is let go. What the player held is given up; a click or a release
    /// that waits for its place goes on.</summary>
    private void LoseFocus()
    {
        ClearCameraMotion();
        _orbiting = false;
        if (_rotationGizmo is not null) CancelPosePreview();
    }

    public override void _EnterTree()
    {
        _cameraFocusWindow = GetWindow();
        _cameraFocusWindow.FocusExited += LoseFocus;
    }

    public override void _ExitTree()
    {
        _workshopUiRemoved = true;
        _observation?.Retire("Workshop scene removed.");
        _gpuPending = true;
        RemoveUiAnimations();
        ClearCameraMotion();
        if (_cameraFocusWindow is { } window)
        {
            _cameraFocusWindow = null;
            if (GodotObject.IsInstanceValid(window)) window.FocusExited -= LoseFocus;
        }
    }

    private void PanCamera(float delta)
    {
        if (_cameraKeys.Count == 0 || _rotationGizmo.Dragging || _dragging || _lifting || TypesInAField) return;
        var step = Mathf.Clamp(delta, 0, .1f);
        var turn = (_cameraKeys.Contains(Key.Q) ? 1 : 0) - (_cameraKeys.Contains(Key.E) ? 1 : 0);
        var direction = new Vector2(
            (_cameraKeys.Contains(Key.D) ? 1 : 0) - (_cameraKeys.Contains(Key.A) ? 1 : 0),
            (_cameraKeys.Contains(Key.W) ? 1 : 0) - (_cameraKeys.Contains(Key.S) ? 1 : 0));
        if (turn == 0 && direction == Vector2.Zero) return;
        if (turn != 0)
        {
            // Match the existing orbit controls; Q looks left and E looks right.
            _azimuth = Mathf.Wrap(_azimuth + turn * 1.2f * step, -Mathf.Pi, Mathf.Pi);
            if (_buildView)
            {
                _buildView = false;
                _elevation = Mathf.Max(.35f, _elevation);
                RefreshLayerAppearance();
            }
        }
        // FPS-style movement stays on the ground plane, relative to the current
        // heading. W goes forward rather than raising the camera along screen-up.
        var right = new Vector3(Mathf.Cos(_azimuth), 0, -Mathf.Sin(_azimuth));
        var forward = new Vector3(-Mathf.Sin(_azimuth), 0, -Mathf.Cos(_azimuth));
        direction = direction.Normalized(); // Diagonals must not move faster.
        var offset = (right * direction.X + forward * direction.Y) * (_zoom * .4f * step);
        _cameraPan = (_cameraPan + offset).Clamp(Vector3.One * -12, Vector3.One * 12);
        UpdateCamera();
    }

    private void EndGizmo(bool cancel)
    {
        if (_rotationGizmo == null) return;
        if (!cancel && _rotationGizmo.HasPointerChange)
            CommitSelected(() => _rotationGizmo.End(true), dock: _rotationGizmo.Shown == PartHandles.Move);
        else
            _rotationGizmo.End(cancel);
        RefreshLayers();
    }

    /// <summary>The pose from which the pointer slides or lifts the selected part.</summary>
    private Transform3D _pointerStart;

    private MachinePart? MovedPointerTarget()
    {
        if (_preview is not null || _selected is not { Locked: false } part) return null;
        if (!_lifting && !(_dragging && _dragMoved) && _finishing is null) return null;
        return part.Transform != _pointerStart ? part : null;
    }

    /// <summary>Gives up what the player holds: a part, its lift or one of its handles. A click or a release that still looks for its place goes
    /// on, whatever the player looks at meanwhile.</summary>
    private void CancelPosePreview()
    {
        if (_finishing is null) GiveUpPose();
    }

    /// <summary>Puts a part that the pointer moved back where it stood, also one that was let go and still looks for its place.</summary>
    private void GiveUpPose()
    {
        if (MovedPointerTarget() is { } part) part.Transform = _pointerStart;
        _dragging = _lifting = false;
        if (_rotationGizmo.Dragging) EndGizmo(true);
        ShowSnap(null);
        if (_preview is not null) return;
        StopSearch();
        EndFinishing(false); // Last, because what waits for it goes on at once.
    }

    /// <summary>The part goes where the pointer is, also when the search for a place there takes some more frames.</summary>
    private void CompletePointerEdit()
    {
        if (_finishing is not null) return; // This release ends a press on something else, while the part let go before still looks for its place.
        if (_dragging && _search.Open && _selected is { Locked: false } dragged && CanEdit)
        {
            // Without room there, a part that was shown unjudged, before the release or after it, goes back to its start: the player no longer
            // sees an older place.
            if (_search.Unjudged is not null) _judgedDrag = _pointerStart;
            _search.Finish();
            FollowPointer(dragged);
            if (_search.Open)
            {
                _judgedDrag = _pointerStart;
                if (_line.IsEmpty) { Join(new(nameof(CompletePointerEdit), () => FinishDragAsync(dragged))); return; }
                StopSearch();
            }
        }
        if (MovedPointerTarget() is not { } moved) return;
        var start = _pointerStart;
        CommitSelected(() => moved.Transform = start, dock: true);
    }

    /// <summary>False when there is no room at the place of the release, so that nothing goes on that was asked for before the player could
    /// read it.</summary>
    private async Task<bool> FinishDragAsync(MachinePart dragged)
    {
        var start = _pointerStart;
        var (fits, moves) = (true, false);
        var found = await FinishSearch(() =>
        {
            if (_selected != dragged || FollowPointer(dragged) is not { } place || _search.Open) return false;
            (fits, moves) = (place.Refusal == PlacementRefusal.None, dragged.Transform != start);
            return true;
        });
        if (!found) return true;
        return fits && (!moves || await CommitSelectedAsync(() => dragged.Transform = start, dock: true));
    }

    /// <summary>What an input does while the player holds a handle of the selected part, and whether it is for that handle alone.</summary>
    private bool HoldsHandle(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            EndGizmo(true);
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (input is InputEventMouseMotion rotate)
        {
            try
            {
                if (!_rotationGizmo.Drag(_camera, rotate.Position, rotate.ShiftPressed)) return false;
            }
            // The drag ends and the placement is unchanged either way; a declared refusal shows its message, and
            // any other ArgumentException subtype (an out-of-range pose) is reported as a fault.
            catch (ArgumentException error)
            {
                EndGizmo(true);
                var failure = WorkshopUiFailure.Report(error, Diagnostics);
                Refuse(WorkshopUiFailure.IsRejection(error) ? "Placement unchanged: " + failure : failure);
            }
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
        {
            EndGizmo(false);
            GetViewport().SetInputAsHandled();
        }
        return false;
    }

    // Release must be seen even when the pointer ends a drag over a UI panel.
    public override void _Input(InputEvent @event)
    {
        NumbersHear(@event);
        if (@event is InputEventMouse pointer) _pointer = pointer.Position;
        HearWhereAsked(@event);
        if (@event is InputEventKey { Pressed: false } released)
            _cameraKeys.Remove(released.PhysicalKeycode != Key.None ? released.PhysicalKeycode : released.Keycode);
        // A press while the player holds a part, its lift button or one of its handles means that the browser lost the release.
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } && (_dragging || _lifting || _rotationGizmo is { Dragging: true }))
            CancelPosePreview();
        if (_rotationGizmo is { Dragging: true } && HoldsHandle(@event)) return;
        if (@event is InputEventMouseMotion motion && _lifting && CanEdit)
        {
            var target = _preview ?? _selected;
            if (target is { Locked: false } && _liftScreenAxis.LengthSquared() > 1)
            {
                var rise = (motion.Position - _liftStartMouse).Dot(_liftScreenAxis) / _liftScreenAxis.LengthSquared();
                var start = _pointerStart.Origin;
                if (_preview is not null) RaisePreview(_liftStartRise.Value + rise);
                else target.Position = start with { Y = Mathf.Clamp(start.Y + rise, Mathf.Min(start.Y, Lowest(target)), 9) };
            }
        }
        if (@event is InputEventMouseButton { Pressed: false } mouse)
        {
            if (mouse.ButtonIndex == MouseButton.Left)
            {
                CompletePointerEdit();
                _dragging = _lifting = false;
            }
            if (mouse.ButtonIndex == MouseButton.Right) _orbiting = false;
        }
    }
}
