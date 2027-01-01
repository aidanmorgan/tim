using Godot;
using System;

namespace CuriousContraptions;

/// <summary>What the player can do with the handles around a selected part.</summary>
public enum PartHandles { None, Move, Turn, Resize }

// Visual editing handles only. Fixed world axes, no physics bodies or Euler-angle drag math.
public partial class RotationGizmo : Node3D
{
    private static readonly Vector3[] Axes = [Vector3.Right, Vector3.Up, Vector3.Back];
    private static readonly Vector3[] U = [Vector3.Up, Vector3.Back, Vector3.Right];
    private static readonly Vector3[] V = [Vector3.Back, Vector3.Right, Vector3.Up];
    private static readonly Color[] Colors = [new("#de7058"), new("#62aa78"), new("#5b9cdb")];
    private readonly MeshInstance3D[] _rings = new MeshInstance3D[3], _handles = new MeshInstance3D[3];
    private readonly float[] _angles = [.6f, 2.2f, 3.8f];
    private readonly MeshInstance3D[] _shafts = new MeshInstance3D[3], _arrows = new MeshInstance3D[3];
    private MachinePart? _target;
    private Vector3 _startPosition;
    private Vector2 _moveScreenAxis, _startMouse;
    /// <summary>What the player has chosen to do with the selected part. The handles show only then (player-experience.md, rule 1.6).</summary>
    public PartHandles Shown { get; private set; }
    private bool ResizeMode => Shown == PartHandles.Resize;
    private bool MoveMode => Shown == PartHandles.Move;
    private Vector3 _startDimensions;
    private Action? _restoreResize;
    private bool _previewedResize;
    private Vector3 Direction(int axis) => ResizeMode && _target != null ? _target.GlobalBasis * Axes[axis] : Axes[axis];
    /// <summary>Chooses the handles. They show, and can be taken, once <see cref="Follow"/> has put them around the part chosen now.</summary>
    public void Show(PartHandles handles)
    {
        End(true);
        Shown = handles;
        Visible = false;
    }
    private Quaternion _start;
    private Vector2 _lastMouse;
    private float _lastAngle, _totalAngle, _radius = 1;
    private bool _droppedRingSample;
    public bool Dragging => ActiveAxis >= 0;
    public int ActiveAxis { get; private set; } = -1;

    public override void _Ready()
    {
        Name = "RotationGizmo";
        Visible = false;
        for (var axis = 0; axis < 3; axis++)
        {
            _rings[axis] = WorkshopArtwork.Ring(this, 1, .025f, Colors[axis]);
            _rings[axis].Name = "Ring" + axis;
            _rings[axis].Quaternion = new Quaternion(Vector3.Up, Axes[axis]);
            _handles[axis] = WorkshopArtwork.Sphere(this, .115f, Colors[axis]);
            _handles[axis].Name = "Handle" + axis;
            _shafts[axis] = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = .025f, BottomRadius = .025f, Height = 1 },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors[axis] },
                Quaternion = new Quaternion(Vector3.Up, Axes[axis]), Visible = false
            };
            _arrows[axis] = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0, BottomRadius = .13f, Height = .3f },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors[axis] },
                Quaternion = new Quaternion(Vector3.Up, Axes[axis]), Visible = false
            };
            AddChild(_shafts[axis]);
            AddChild(_arrows[axis]);
            foreach (var mesh in new[] { _rings[axis], _handles[axis], _shafts[axis], _arrows[axis] })
            {
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                var material = (StandardMaterial3D)mesh.MaterialOverride;
                material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
                material.NoDepthTest = true;
                material.RenderPriority = 10;
            }
        }
    }

    // All that the handles are drawn from. Godot takes every write for a change of the picture, so equal handles are not written again.
    private readonly record struct Drawn(Vector3 At, float Radius, PartHandles Handles, ResizeAxes Resizable, Basis Turn, int Active, Vector3 Angles);
    private Drawn _drawn;

    public void Follow(MachinePart? target, bool enabled, Camera3D camera)
    {
        if (target != _target || !enabled) End(false);
        _target = target;
        if (ResizeMode && target is not IResizablePart) Show(PartHandles.None);
        Visible = enabled && Shown != PartHandles.None && GodotObject.IsInstanceValid(target) && target is { Locked: false, Visible: true };
        if (!Visible) return;
        var at = target!.GlobalPosition;
        if (_drawn.At != at) GlobalPosition = at;
        if (!Dragging) _radius = ArtworkRadius(target, camera);
        var drawn = new Drawn(at, _radius, Shown,
            ResizeMode && target is IResizablePart resizable ? resizable.ResizableAxes : ResizeAxes.None,
            ResizeMode ? target.GlobalBasis : Basis.Identity, ActiveAxis, new(_angles[0], _angles[1], _angles[2]));
        if (drawn == _drawn) return;
        _drawn = drawn;
        for (var axis = 0; axis < 3; axis++)
        {
            _rings[axis].Scale = Vector3.One * _radius;
            _rings[axis].Visible = _handles[axis].Visible = !MoveMode && !ResizeMode;
            _shafts[axis].Visible = _arrows[axis].Visible = (MoveMode || ResizeMode) && AxisEnabled(axis);
            var direction = Direction(axis);
            _shafts[axis].Quaternion = _arrows[axis].Quaternion = new Quaternion(Vector3.Up, direction);
            _shafts[axis].Position = direction * _radius * .5f;
            _shafts[axis].Scale = new(1, _radius, 1);
            _arrows[axis].Position = direction * _radius;
            if (ResizeMode && _arrows[axis].Mesh is not BoxMesh)
                _arrows[axis].Mesh = new BoxMesh { Size = Vector3.One * .22f };
            else if (!ResizeMode && _arrows[axis].Mesh is BoxMesh)
                _arrows[axis].Mesh = new CylinderMesh { TopRadius = 0, BottomRadius = .13f, Height = .3f };
            _handles[axis].Position = Circle(axis, _angles[axis]) * _radius;
            var highlighted = ActiveAxis == axis;
            ((StandardMaterial3D)_rings[axis].MaterialOverride).AlbedoColor =
                highlighted ? Colors[axis].Lightened(.35f) : Colors[axis];
            _handles[axis].Scale = _arrows[axis].Scale = Vector3.One * (highlighted ? 1.4f : 1);
        }
    }

    private float ArtworkRadius(MachinePart target, Camera3D camera)
    {
        var bounds = PlacementShadows.ArtworkBounds(target);
        var radius = bounds is { } artwork ? Mathf.Clamp(artwork.Size.Length() * .55f, .85f, 2.5f) : .85f;
        // At least 65 screen pixels, so small parts remain easy to grab.
        var pixels = camera.UnprojectPosition(GlobalPosition + camera.GlobalBasis.X)
            .DistanceTo(camera.UnprojectPosition(GlobalPosition));
        return Mathf.Max(radius, 65 / Mathf.Max(1, pixels));
    }

    private static Vector3 Circle(int axis, float angle) => U[axis] * Mathf.Cos(angle) + V[axis] * Mathf.Sin(angle);
    public bool AxisEnabled(int axis) => !ResizeMode || _target is IResizablePart part
        && (part.ResizableAxes & (ResizeAxes)(1 << axis)) != ResizeAxes.None;
    public Vector3 HandlePosition(int axis) => GlobalPosition + (MoveMode || ResizeMode ? Direction(axis) : Circle(axis, _angles[axis])) * _radius;

    /// <summary>Whether a press at this screen point takes hold of a handle.</summary>
    public bool HasHandleAt(Camera3D camera, Vector2 screen) => HandleAt(camera, screen) is not null;

    /// <summary>The handle at a screen point, and where on its ring that is.</summary>
    private (int Axis, float Angle)? HandleAt(Camera3D camera, Vector2 screen)
    {
        if (!Visible || _target is not { Locked: false }) return null;
        var best = 18f;
        var picked = -1;
        var angle = 0f;
        // Spherical handles win over crossing rings.
        for (var axis = 0; axis < 3; axis++)
        {
            if (!AxisEnabled(axis)) continue;
            var distance = camera.UnprojectPosition(HandlePosition(axis)).DistanceTo(screen);
            if (distance >= best) continue;
            best = distance; picked = axis; angle = _angles[axis];
        }
        if (picked < 0 && !MoveMode && !ResizeMode)
        {
            best = 9;
            for (var axis = 0; axis < 3; axis++)
                for (var sample = 0; sample < 180; sample++)
                {
                    var at = sample * Mathf.Tau / 180;
                    var distance = camera.UnprojectPosition(GlobalPosition + Circle(axis, at) * _radius).DistanceTo(screen);
                    if (distance >= best) continue;
                    best = distance; picked = axis; angle = at;
                }
        }
        return picked < 0 ? null : (picked, angle);
    }

    private float _lowest;
    /// <summary>Takes hold of the handle at a screen point. An arrow moves the part no lower than <paramref name="lowest"/>.</summary>
    public bool Begin(Camera3D camera, Vector2 screen, float lowest)
    {
        if (HandleAt(camera, screen) is not var (picked, angle)) return false;
        _lowest = lowest;
        ActiveAxis = picked;
        _start = _target!.Quaternion;
        _startPosition = _target.Position;
        if (ResizeMode)
        {
            _startDimensions = _target.Dimensions;
            _restoreResize = _target.CaptureResizeRestoration();
        }
        _startMouse = screen;
        _moveScreenAxis = camera.UnprojectPosition(GlobalPosition + Direction(picked)) - camera.UnprojectPosition(GlobalPosition);
        // An axis pointing directly into the camera has no meaningful projected direction.
        // A vertical drag then moves along that axis, at the same scale as the other handles.
        if (_moveScreenAxis.LengthSquared() < 16)
            _moveScreenAxis = Vector2.Up * camera.UnprojectPosition(GlobalPosition + camera.GlobalBasis.Y).DistanceTo(camera.UnprojectPosition(GlobalPosition));
        _lastMouse = screen;
        _lastAngle = PlaneAngle(camera, screen) ?? angle;
        _totalAngle = 0;
        _droppedRingSample = false;
        return true;
    }

    private float? PlaneAngle(Camera3D camera, Vector2 screen)
    {
        var normal = Axes[ActiveAxis];
        var ray = camera.ProjectRayNormal(screen);
        if (Mathf.Abs(ray.Dot(normal)) < .15f) return null;
        var hit = new Plane(normal, normal.Dot(GlobalPosition))
            .IntersectsRay(camera.ProjectRayOrigin(screen), ray);
        if (hit is not { } point || !point.IsFinite() || point.DistanceSquaredTo(GlobalPosition) < .0001f) return null;
        var relative = point - GlobalPosition;
        var angle = Mathf.Atan2(relative.Dot(V[ActiveAxis]), relative.Dot(U[ActiveAxis]));
        return float.IsFinite(angle) ? angle : null;
    }

    public bool Drag(Camera3D camera, Vector2 screen, bool snap)
    {
        if (!Dragging || !GodotObject.IsInstanceValid(_target)) return false;
        if (ResizeMode && _target is IResizablePart resizable)
        {
            var amount = (screen - _startMouse).Dot(_moveScreenAxis) / Mathf.Max(1, _moveScreenAxis.LengthSquared());
            var size = _startDimensions;
            size[ActiveAxis] += amount * 2; // Both faces expand around the unchanged centre.
            if (snap) size[ActiveAxis] = Mathf.Snapped(size[ActiveAxis], .1f);
            resizable.SetDimensions(size);
            _previewedResize = true;
            return true;
        }
        if (MoveMode)
        {
            var amount = (screen - _startMouse).Dot(_moveScreenAxis) / Mathf.Max(1, _moveScreenAxis.LengthSquared());
            // Snap the chosen world coordinate, not the delta: an off-grid part can align too.
            if (snap) amount = Mathf.Snapped(_startPosition[ActiveAxis] + amount, .1f) - _startPosition[ActiveAxis];
            _target!.Position = (_startPosition + Axes[ActiveAxis] * amount).Clamp(new Vector3(-7, _lowest, -4), new Vector3(7, 9, 4));
            return true;
        }
        return DragRotation(camera, screen, snap);
    }

    private bool DragRotation(Camera3D camera, Vector2 screen, bool snap)
    {
        float delta;
        if (PlaneAngle(camera, screen) is { } angle)
        {
            var anchor = _droppedRingSample ? PlaneAngle(camera, _lastMouse) : _lastAngle;
            delta = anchor is { } prior ? Mathf.Wrap(angle - prior, -Mathf.Pi, Mathf.Pi) : 0f;
            _lastAngle = angle;
        }
        else
        {
            // Edge-on rings: use their visible screen tangent instead of an unstable ray intersection.
            var tangent = (camera.UnprojectPosition(GlobalPosition + Circle(ActiveAxis, _lastAngle + .02f) * _radius) -
                           camera.UnprojectPosition(GlobalPosition + Circle(ActiveAxis, _lastAngle - .02f) * _radius)) / .04f;
            var lengthSquared = tangent.LengthSquared();
            var projected = (screen - _lastMouse).Dot(tangent) / lengthSquared;
            if (lengthSquared < 4f || !float.IsFinite(lengthSquared) || !float.IsFinite(projected))
            {
                _droppedRingSample = true;
                _lastMouse = screen;
                return true;
            }
            delta = Mathf.Clamp(projected, -.5f, .5f);
            _lastAngle += delta;
        }
        _droppedRingSample = false;
        _totalAngle += delta;
        _lastMouse = screen;
        var rotation = snap ? Mathf.Snapped(_totalAngle, Mathf.DegToRad(15)) : _totalAngle;
        _target!.Quaternion = (new Quaternion(Axes[ActiveAxis], rotation) * _start).Normalized();
        _angles[ActiveAxis] = _lastAngle;
        return true;
    }

    internal bool HasPointerChange => Dragging && GodotObject.IsInstanceValid(_target) && _target is { } target && Changed(target);

    private bool Changed(MachinePart target)
    {
        if (ResizeMode) return target is IResizablePart resizable && resizable.Dimensions != _startDimensions;
        return MoveMode ? target.Position != _startPosition : target.Quaternion != _start;
    }

    public void End(bool cancel)
    {
        try
        {
            if (ResizeMode && _previewedResize && GodotObject.IsInstanceValid(_target))
                _restoreResize?.Invoke();
            else if (cancel && HasPointerChange && _target is { } target)
            {
                if (MoveMode) target.Position = _startPosition;
                else target.Quaternion = _start;
            }
        }
        finally
        {
            ActiveAxis = -1;
            _restoreResize = null;
            _previewedResize = false;
        }
    }
}
