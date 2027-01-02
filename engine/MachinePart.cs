using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Frozen;
using System.Linq;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions;

/// <summary>Render/input node only. Durable construction and motion are canonical worker values.</summary>
public sealed partial class MachinePart : Node3D, IResizablePart
{

    /// <summary>Moves native authored artwork onto an explicitly owned runtime node without changing child paths.</summary>
    internal static MachinePart InstantiateArtwork(PackedScene scene)
    {
        var artwork = scene.Instantiate<Node3D>();
        try
        {
            var renderMeshes = CaptureArtworkMeshes(artwork);
            var part = new MachinePart
            {
                Name = artwork.Name, Transform = artwork.Transform, Visible = artwork.Visible,
                _authoredRenderMeshes = renderMeshes
            };
            try
            {
                artwork.ReplaceBy(part, keepGroups: true);
                return part;
            }
            catch
            {
                part.Free();
                throw;
            }
        }
        finally { artwork.Free(); }
    }

    private MeshInstance3D[] _authoredRenderMeshes = [];
    internal ReadOnlySpan<MeshInstance3D> AuthoredRenderMeshes => _authoredRenderMeshes;

    private static MeshInstance3D[] CaptureArtworkMeshes(Node3D artwork)
    {
        var meshes = new List<MeshInstance3D>();
        var visual = artwork.GetNodeOrNull<Node3D>("Visual");
        for (var i = 0; i < artwork.GetChildCount(); i++)
        {
            var child = artwork.GetChild(i);
            if (child == visual || child is MeshInstance3D)
                CaptureRenderMeshes(child, meshes, child == visual);
        }
        return meshes.ToArray();
    }

    private static void CaptureRenderMeshes(Node node, List<MeshInstance3D> meshes, bool includeDescendants)
    {
        // The authored scene's collider proxy naming and shape rules also apply to its render-mesh view.
        if (node is CollisionShape3D or CollisionPolygon3D || node.Name.ToString().StartsWith("col_", StringComparison.OrdinalIgnoreCase)) return;
        if (node is MeshInstance3D mesh) meshes.Add(mesh);
        if (!includeDescendants) return;
        for (var i = 0; i < node.GetChildCount(); i++)
            CaptureRenderMeshes(node.GetChild(i), meshes, true);
    }

    public PartDefinition Definition { get; private set; } = null!;
    public PartId PartId => Definition?.PartId ?? default;
    public GpuBodyId AuthoredId { get; internal set; }
    public bool Locked { get; internal set; }
    internal Node3D Visual { get; private set; } = null!;
    private float _pickRadius;
    internal float PickRadius
    {
        get => _pickRadius;
        set
        {
            if (!float.IsFinite(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            _pickRadius = value;
            if (_highlight is null) return;
            using var ring = WorkshopArtwork.RingMesh(value, HighlightThickness);
            _highlight.Mesh = ring;
        }
    }
    private const float HighlightThickness = .025f;
    private MeshInstance3D? _highlight;
    private bool _built;
    private IPresentationServices _presentation = null!;
    public Vector3 Dimensions { get; private set; } = Vector3.One;
    /// <summary>Counts the changes of the part's artwork within the part: its parameters, its bodies, its spans and its animated properties.</summary>
    internal ulong ArtworkChanges { get; private set; }
    internal void MoveArtwork(Node3D node, Transform3D pose) { if (WorkshopPhysicalPresentation.Move(node, pose)) ArtworkChanges++; }
    public ResizeAxes ResizableAxes => Definition is null ? ResizeAxes.None :
        (Definition.Presentation.ResizeAxes.HasFlag(PresentationAxes.X) ? ResizeAxes.X : ResizeAxes.None) |
        (Definition.Presentation.ResizeAxes.HasFlag(PresentationAxes.Y) ? ResizeAxes.Y : ResizeAxes.None) |
        (Definition.Presentation.ResizeAxes.HasFlag(PresentationAxes.Z) ? ResizeAxes.Z : ResizeAxes.None);
    public void SetDimensions(Vector3 dimensions)
    {
        if (!dimensions.IsFinite()) throw new ArgumentException("Nonfinite presentation dimensions.");
        var sizing = Definition.Presentation.Sizing ?? throw new ArgumentException("This package declares no resizing.");
        var values = new Dictionary<string, float>(_presentationParameters, StringComparer.Ordinal);
        foreach (var parameter in sizing.Parameters)
        {
            var descriptor = Definition.Parameters.Single(p => p.Key == parameter.Parameter);
            var input = parameter.Axis switch
            {
                PresentationAxes.X => dimensions.X, PresentationAxes.Y => dimensions.Y, PresentationAxes.Z => dimensions.Z,
                PresentationAxes.None or PresentationAxes.XZ or PresentationAxes.All or _ =>
                    throw new ArgumentException($"A resize parameter must select one axis, not {parameter.Axis}.")
            };
            // A graphical drag has no discrete text entry. Midpoints round away from zero before clipping to authored bounds.
            if (descriptor.Kind == ParameterKind.WholeNumber) input = MathF.Round(input, MidpointRounding.AwayFromZero);
            values[parameter.Parameter] = Math.Clamp(input, descriptor.Minimum, descriptor.Maximum);
        }
        ApplyPresentationParameters(values);
    }

    internal Action CaptureResizeRestoration()
    {
        var parameters = _presentationParameters;
        var collapsedBases = _physicalSpans.CaptureCollapsedBases();
        return () => ApplyPresentationParameters(parameters, collapsedBases);
    }

    internal void ApplyPresentationParameters(IReadOnlyDictionary<string, float> values) =>
        ApplyPresentationParameters(values, null);

    private void ApplyPresentationParameters(IReadOnlyDictionary<string, float> values, Basis?[]? collapsedBases)
    {
        var parameters = StageParameters(Definition, _presentation, _writers, values, _activeDeclaredBindings);
        var transforms = StageParameterTransforms(parameters.Writes);
        var (live, rest) = StageMovedBodies(parameters.Values);
        foreach (var (target, transform) in transforms) live.Add(target, transform.Frame);
        _physicalSpans.Stage(live, collapsedBases: collapsedBases);
        ApplyTransforms(rest);
        ApplyParameterTransforms(transforms);
        ApplyParameters(parameters);
        _physicalSpans.Apply();
    }

    /// <summary>The bodies that start elsewhere at these settings than at the drawn ones. Every other body keeps the pose its machine gave it.</summary>
    private (Dictionary<Node3D, Transform3D> Live, Dictionary<Node3D, Transform3D> Authored) StageMovedBodies(IReadOnlyDictionary<string, float> values)
    {
        var artwork = _artwork ?? throw new InvalidOperationException("The part has no artwork to resize yet.");
        var drawn = StageBodies(this, Definition, artwork, _presentationParameters).Live;
        var (live, rest, _) = StageBodies(this, Definition, artwork, values);
        foreach (var (target, pose) in drawn)
        {
            if (live[target] != pose) continue;
            live.Remove(target);
            rest.Remove(target);
        }
        return (live, rest);
    }

    private sealed record ParameterPlan(FrozenDictionary<string, float> Values, Vector3 Dimensions, float Radius,
        Dictionary<int, WorkshopVisualBinding> Active, List<(WorkshopVisualBinding Binding, AnimationValue Value)> Writes);

    private static ParameterPlan StageParameters(PartDefinition definition, IPresentationServices services, VisualWriters writers,
        IReadOnlyDictionary<string, float> values, IReadOnlyDictionary<int, WorkshopVisualBinding> previous)
    {
        var presentation = definition.Presentation;
        var projected = ProjectParameters(definition, services, values);
        var writes = new List<(WorkshopVisualBinding Binding, AnimationValue Value)>(writers.Parameters.Length);
        for (var i = 0; i < writers.Parameters.Length; i++)
            writes.Add((writers.Parameters[i], projected.Values[i]));
        var selected = new Dictionary<int, WorkshopVisualBinding>(writers.Committed.Length);
        for (var i = 0; i < writers.Committed.Length; i++)
        {
            var declaration = presentation.Bindings[i];
            if (!declaration.IsSelected(values)) continue;
            selected.Add(i, writers.Committed[i]);
            if (!previous.ContainsKey(i))
                writes.Add((writers.Committed[i], InitialSample(services, declaration)));
        }
        return new(values.ToFrozenDictionary(StringComparer.Ordinal), projected.Dimensions, projected.Radius, selected, writes);
    }



    private readonly record struct ParameterProjection(Vector3 Dimensions, float Radius, AnimationValue[] Values);

    private static ParameterProjection ProjectParameters(PartDefinition definition, IPresentationServices services,
        IReadOnlyDictionary<string, float> values)
    {
        ValidatePresentationParameters(definition, values);
        var presentation = definition.Presentation;
        var (dimensions, radius) = StageSizing(presentation, values);
        var projected = new AnimationValue[presentation.Parameters.Count];
        for (var i = 0; i < projected.Length; i++)
        {
            var parameter = presentation.Parameters[i];
            var scalar = float.FusedMultiplyAdd(parameter.Multiplier, values[parameter.Parameter], parameter.Offset);
            projected[i] = services.ValueFor(parameter.Property, scalar);
        }
        return new(dimensions, radius, projected);
    }

    private static (Vector3 Dimensions, float Radius) StageSizing(ElementPresentation presentation, IReadOnlyDictionary<string, float> values)
    {
        if (presentation.Sizing is not { } size) return (Vector3.One, presentation.PickRadius);
        var dimensions = new Vector3(size.Dimensions.X, size.Dimensions.Y, size.Dimensions.Z);
        foreach (var parameter in size.Parameters)
        {
            var value = values[parameter.Parameter];
            switch (parameter.Axis)
            {
                case PresentationAxes.X: dimensions.X = value; break;
                case PresentationAxes.Y: dimensions.Y = value; break;
                case PresentationAxes.Z: dimensions.Z = value; break;
                case PresentationAxes.None:
                case PresentationAxes.XZ:
                case PresentationAxes.All:
                default: throw new ArgumentException($"A resize parameter must select one axis, not {parameter.Axis}.");
            }
        }
        var vector = new Vector3(size.RadiusScale.X, size.RadiusScale.Y, size.RadiusScale.Z) * dimensions +
            new Vector3(size.RadiusOffset.X, size.RadiusOffset.Y, size.RadiusOffset.Z);
        var radius = vector.Length();
        if (!float.IsFinite(radius) || radius <= 0) throw new ArgumentException("Invalid declared pick radius.");
        return (dimensions, radius);
    }

    private void ApplyParameters(ParameterPlan plan)
    {
        ArtworkChanges++;
        foreach (var (binding, value) in plan.Writes)
            if (!binding.IsTransform) binding.ApplyValue(value);
        _presentationParameters = plan.Values;
        _activeDeclaredBindings = plan.Active;
        Dimensions = plan.Dimensions;
        if (PickRadius != plan.Radius) PickRadius = plan.Radius;
    }

    private IReadOnlyDictionary<string, float> _presentationParameters = FrozenDictionary<string, float>.Empty;

    private static void ValidatePresentationParameters(PartDefinition definition, IReadOnlyDictionary<string, float> values)
    {
        foreach (var parameter in definition.Parameters)
            if (!values.TryGetValue(parameter.Key, out var input) || !float.IsFinite(input) ||
                input < parameter.Minimum || input > parameter.Maximum ||
                (parameter.Kind != ParameterKind.Real && input != MathF.Truncate(input)))
                throw new ArgumentException("Missing or invalid declared presentation parameter.");
        if (values.Keys.Any(key => !definition.Parameters.Any(p => p.Key == key)))
            throw new ArgumentException("Undeclared presentation parameter.");
    }

    public void Configure(IPresentationServices presentation, PartDefinition definition)
    {
        if (_built || Definition is not null) throw new InvalidOperationException("Part is already configured.");
        _presentation = presentation;
        Definition = definition;
        Name = definition.Id; // Godot resource/node-name boundary only.
    }
    public override void _Ready() => EnsureConstructed();
    internal void EnsureConstructed()
    {
        if (_built) return;
        if (Definition is null) throw new InvalidOperationException("Part requires an admitted definition.");
        var artwork = ResolveArtwork(this, Definition);
        var parameters = StageParameters(Definition, _presentation, artwork.Writers, DefaultParameters(Definition), NoActiveWriters);
        var (live, rest, parentFrame) = StageBodies(this, Definition, artwork, parameters.Values);
        PreparePresentation(artwork, parameters, rest, [], live, parentFrame)();
    }

    internal void PreparePreview() => EnsureConstructed();

    private readonly record struct NativeBody(Node3D Target, Vector3 RestOffset);
    private NativeArtwork? _artwork;
    private Dictionary<GpuBodyId, Node3D> _physicalBodies = [];
    private NativeSpans _physicalSpans = NativeSpans.Empty;
    private Action? _restoreAuthored;

    internal Action StageInstalledPresentation(IWorkshopInstance instance, CompiledIdentityMap identities,
        IReadOnlyDictionary<GpuBodyId, RigidBodyDeclaration> compiled, Transform3D worldFrame)
    {
        if (instance.Id != AuthoredId || instance.PartId != Definition.PartId)
            throw new ArgumentException("Compiled construction does not own the native part.");
        var artwork = _artwork ?? ResolveArtwork(this, Definition);
        var rootPose = RootInitialPose(instance, compiled);
        var parameters = StageParameters(Definition, _presentation, artwork.Writers, DeclaredPhysics.Parameters(instance),
            CommittedSampleWriters(Definition, artwork.Writers));
        var live = new Dictionary<Node3D, Transform3D>(artwork.Bodies.Length + 1) { [this] = rootPose };
        var rest = new Dictionary<Node3D, Transform3D>(artwork.Bodies.Length + 1) { [this] = rootPose };
        var targets = new Dictionary<GpuBodyId, Node3D>(artwork.Bodies.Length);
        foreach (var (slot, body) in artwork.Bodies)
        {
            var id = identities.Body(instance.Id, slot);
            var row = RequireOwnedBody(compiled, id, instance.Id);
            targets.Add(id, body.Target);
            var desired = worldFrame * WorkshopPhysicalPresentation.BodyTransform(row.Cell, row.Local, row.Rotation);
            StageBody(body, desired, this, worldFrame, live, Vector3.Zero);
            StageBody(body, desired, this, worldFrame, rest, body.RestOffset);
        }

        return PreparePresentation(artwork, parameters, rest, targets, live, worldFrame);
    }

    /// <summary>The installed part's writers that MachineWorld draws from the endpoint's first committed samples (ENGINE-ONE-WAY-INSTALL
    /// D8). Installed staging, and its replay at Reset, write the construction projection only to bindings without committed state.</summary>
    private static Dictionary<int, WorkshopVisualBinding> CommittedSampleWriters(PartDefinition definition, VisualWriters writers)
    {
        var drawn = new Dictionary<int, WorkshopVisualBinding>(writers.Committed.Length);
        for (var i = 0; i < writers.Committed.Length; i++)
        {
            var declaration = definition.Presentation.Bindings[i];
            if (PresentationDriverRules.HasCommittedSample(declaration.Driver, declaration.Curve))
                drawn.Add(i, writers.Committed[i]);
        }
        return drawn;
    }

    private Transform3D RootInitialPose(IWorkshopInstance instance, IReadOnlyDictionary<GpuBodyId, RigidBodyDeclaration> compiled)
    {
        if (!Definition.HasPhysicalRoot)
            return WorkshopPhysicalPresentation.BodyTransform(instance.Cell, instance.Local, instance.Rotation);
        var row = RequireOwnedBody(compiled, instance.Id, instance.Id);
        return WorkshopPhysicalPresentation.BodyTransform(row.Cell, row.Local, row.Rotation);
    }

    private static RigidBodyDeclaration RequireOwnedBody(IReadOnlyDictionary<GpuBodyId, RigidBodyDeclaration> compiled,
        GpuBodyId id, GpuBodyId owner) =>
        compiled.TryGetValue(id, out var body) && body.Id == id && body.Owner == owner ? body :
            throw new ArgumentException("Compiled body is absent from its native presentation owner.");

    /// <summary>The part's moving bodies as they stand on the bench at these settings.</summary>
    private static (Dictionary<Node3D, Transform3D> Live, Dictionary<Node3D, Transform3D> Authored, Transform3D ParentFrame) StageBodies(
        Node3D root, PartDefinition definition, NativeArtwork artwork, IReadOnlyDictionary<string, float> values)
    {
        var poses = definition.BodyPoses(values);
        var parent = root.GetParent() as Node3D;
        var rootParent = parent is null ? Transform3D.Identity : WorkshopPhysicalPresentation.ProspectiveFrame(parent, null);
        var ownerFrame = WorkshopPhysicalPresentation.ProspectiveFrame(root, null);
        var live = new Dictionary<Node3D, Transform3D>(artwork.Bodies.Length);
        var rest = new Dictionary<Node3D, Transform3D>(artwork.Bodies.Length);
        foreach (var (slot, body) in artwork.Bodies)
        {
            var pose = poses[slot.Value];
            var desired = ownerFrame * WorkshopPhysicalPresentation.BodyTransform(pose.Cell, pose.Local, pose.Rotation);
            StageBody(body, desired, root, rootParent, live, Vector3.Zero);
            StageBody(body, desired, root, rootParent, rest, body.RestOffset);
        }
        return (live, rest, rootParent);
    }

    private static void StageBody(NativeBody body, Transform3D desired, Node3D root, Transform3D rootParent,
        Dictionary<Node3D, Transform3D> frames, Vector3 restOffset) =>
        frames.Add(body.Target, WorkshopPhysicalPresentation.LocalPose(body.Target, desired, frames, root, rootParent, restOffset));

    private Action PreparePresentation(NativeArtwork artwork, ParameterPlan parameters, Dictionary<Node3D, Transform3D> rest,
        Dictionary<GpuBodyId, Node3D> targets, Dictionary<Node3D, Transform3D> live, Transform3D parentFrame)
    {
        var transforms = StageInitialSpans(artwork, parameters, rest, live, this, parentFrame);
        var spans = artwork.Spans.Capture();
        var materials = _built ? [] : artwork.Materials.Select(PrepareMaterialCopy).ToArray();

        void Install()
        {
            if (!_built) InstallArtwork(artwork, materials);
            _physicalBodies = targets;
            ApplyTransforms(rest);
            ApplyParameterTransforms(transforms);
            ApplyParameters(parameters);
            artwork.Spans.Apply(spans);
            EnsureHighlight();
            _restoreAuthored = Install;
        }
        return Install;
    }

    private static Dictionary<Node3D, NativeParameterTransform> StageInitialSpans(NativeArtwork artwork, ParameterPlan parameters,
        Dictionary<Node3D, Transform3D> rest, Dictionary<Node3D, Transform3D> live, Node3D root, Transform3D parentFrame)
    {
        var transforms = StageParameterTransforms(parameters.Writes);
        foreach (var (target, transform) in transforms)
        {
            live.Add(target, transform.Frame);
            rest.Add(target, transform.Frame);
        }
        artwork.Spans.Stage(live, root, parentFrame);
        artwork.Spans.Stage(rest, root, parentFrame);
        foreach (var target in transforms.Keys) rest.Remove(target);
        return transforms;
    }

    private void InstallArtwork(NativeArtwork artwork, (MeshInstance3D Mesh, StandardMaterial3D Copy)[] materials)
    {
        foreach (var (mesh, copy) in materials) mesh.MaterialOverride = copy;
        Visual = artwork.Visual;
        _artwork = artwork;
        _writers = artwork.Writers;
        _physicalSpans = artwork.Spans;
        _drawn = FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().ToArray();
        _animated = [.. materials.Select(own => own.Mesh)];
        _built = true;
    }

    private void EnsureHighlight()
    {
        if (_highlight is not null) return;
        _highlight = WorkshopArtwork.Ring(this, PickRadius, HighlightThickness,new("#efffbd"), new(0, 0, .02f));
        _highlight.RotationDegrees = new(90, 0, 0);
        _highlight.Visible = false;
    }

    internal IEnumerable<GpuBodyId> BodyIds => _physicalBodies.Keys.Prepend(AuthoredId);

    internal Node3D? PhysicalVisual(GpuBodyId id)
    {
        if (id.Value == 0) return null;
        return id == AuthoredId ? this : _physicalBodies.GetValueOrDefault(id);
    }

    internal void ResetPhysicalVisuals() => _restoreAuthored?.Invoke();

    private static void ApplyTransforms(IReadOnlyDictionary<Node3D, Transform3D> frames)
    {
        foreach (var (node, pose) in frames) node.Transform = pose;
    }

    private readonly record struct NativeEuler(EulerOrder Order, Vector3 Rotation, Vector3 Scale)
    {
        public static NativeEuler Capture(Node3D node) => new(node.RotationOrder, node.Rotation, node.Scale);

        public void Apply(Node3D node)
        {
            node.RotationOrder = Order;
            node.Rotation = Rotation;
            node.Scale = Scale;
        }
    }

    private readonly record struct NativeParameterTransform(Transform3D Frame, NativeEuler? Euler)
    {
        public void Apply(Node3D target)
        {
            target.Position = Frame.Origin;
            Euler?.Apply(target);
        }
    }

    private static void ApplyParameterTransforms(Dictionary<Node3D, NativeParameterTransform> transforms)
    {
        foreach (var (target, transform) in transforms) transform.Apply(target);
    }

    private static Dictionary<Node3D, NativeParameterTransform> StageParameterTransforms(
        List<(WorkshopVisualBinding Binding, AnimationValue Value)> writes)
    {
        var frames = new Dictionary<Node3D, NativeParameterTransform>();
        foreach (var group in writes.Where(write => write.Binding.IsTransform).GroupBy(write => write.Binding.Target))
            frames.Add(group.Key, ProjectParameterTransform(group.Key, group));
        return frames;
    }

    private static NativeParameterTransform ProjectParameterTransform(Node3D target,
        IEnumerable<(WorkshopVisualBinding Binding, AnimationValue Value)> writes)
    {
        var scratch = new Node3D { RotationOrder = target.RotationOrder, Transform = target.Transform };
        try
        {
            var usesEuler = writes.Any(write => write.Binding.UsesRotationScale);
            if (usesEuler) NativeEuler.Capture(target).Apply(scratch);
            foreach (var (binding, value) in writes) binding.ProjectTransform(scratch, value);
            var transform = scratch.Transform;
            if (!transform.IsFinite()) throw new ArgumentException("Unrepresentable native parameter transform.");
            return new(transform, usesEuler ? NativeEuler.Capture(scratch) : null);
        }
        finally { scratch.Free(); }
    }

    private static AnimationValue InitialSample(IPresentationServices services, PresentationBinding declaration) =>
        services.ValueFor(declaration.Property, PresentationDriverRules.InitialValue(declaration));


    internal void StagePhysicalSpans(IReadOnlyDictionary<Node3D, Transform3D>? frames) => _physicalSpans.Stage(frames);
    internal void PublishPhysicalSpans() { if (_physicalSpans.Apply()) ArtworkChanges++; }

    private readonly record struct NativeSpan(Node3D Moving, Vector3 MovingAnchor, Node3D Target,
        Vector3 FixedAnchor, float RestLength);

    private readonly record struct SpanPose(Transform3D Transform)
    {
        public static SpanPose Project(NativeSpan binding, Transform3D frame, Basis? collapsedBasis)
        {
            if (binding.Target.IsScaleDisabled())
                throw new ArgumentException("Scale-disabled native span output cannot represent its authored length.");
            var end = frame * binding.MovingAnchor;
            var sum = end + binding.FixedAnchor;
            var midpoint = sum.IsFinite() ? sum * .5f : end * .5f + binding.FixedAnchor * .5f;
            if (!midpoint.IsFinite())
                throw new WorkshopEditRejectedException(WorkshopEditRejection.OutOfRange, "Unrepresentable native physical span.");

            var delta = end - binding.FixedAnchor;
            var factor = 1f;
            if (!delta.IsFinite())
            {
                delta = end * .5f - binding.FixedAnchor * .5f;
                factor = 2f;
            }
            var extent = MaxComponent(delta);
            var basis = extent == 0f ? collapsedBasis ?? CollapsedBasis(binding.Target.Basis) : SpanBasis(delta, extent, binding.RestLength, factor);
            if (!basis.IsFinite())
                throw new WorkshopEditRejectedException(WorkshopEditRejection.OutOfRange, "Unrepresentable native physical span.");
            return new(new Transform3D(basis, midpoint));
        }

        private static Basis SpanBasis(Vector3 delta, float extent, float restLength, float factor)
        {
            // Normalize before taking the norm. Form the ratio without overflowing an intermediate distance.
            var scaled = delta / extent;
            var norm = scaled.Length();
            var scale = extent / restLength * (norm * factor);
            var orientation = new Basis(new Quaternion(Vector3.Up, scaled / norm));
            return new(orientation.X, orientation.Y * scale, orientation.Z);
        }

        private static Basis CollapsedBasis(Basis previous) => new(UnitAxis(previous.X), Vector3.Zero, UnitAxis(previous.Z));

        private static Vector3 UnitAxis(Vector3 axis)
        {
            var extent = MaxComponent(axis);
            return extent == 0f ? axis : (axis / extent).Normalized();
        }

        private static float MaxComponent(Vector3 value) =>
            MathF.Max(MathF.Abs(value.X), MathF.Max(MathF.Abs(value.Y), MathF.Abs(value.Z)));

        // Publish the whole local transform. Asking Godot to recover a quaternion from the previous zero-length basis
        // while setting one property at a time can otherwise lose the staged orientation.
        public bool Apply(Node3D target) => WorkshopPhysicalPresentation.Move(target, Transform);
    }

    private sealed class NativeSpans(NativeSpan[] bindings)
    {
        public static readonly NativeSpans Empty = new([]);
        private readonly SpanPose[] _staged = new SpanPose[bindings.Length];

        public void Stage(IReadOnlyDictionary<Node3D, Transform3D>? frames = null,
            Node3D? detachedRoot = null, Transform3D rootParent = default, Basis?[]? collapsedBases = null)
        {
            for (var i = 0; i < bindings.Length; i++)
            {
                var binding = bindings[i];
                var frame = MovingFrame(binding.Moving, frames, detachedRoot, rootParent);
                _staged[i] = SpanPose.Project(binding, frame, collapsedBases?[i]);
            }
        }

        private static Transform3D MovingFrame(Node3D moving, IReadOnlyDictionary<Node3D, Transform3D>? frames,
            Node3D? detachedRoot, Transform3D rootParent)
        {
            var local = frames is not null && frames.TryGetValue(moving, out var pose) ? pose : moving.Transform;
            if (!moving.IsScaleDisabled()) return local;
            var parent = (Node3D)moving.GetParent();
            var commonBasis = WorkshopPhysicalPresentation.ProspectiveFrame(parent, frames, detachedRoot, rootParent, basisOnly: true).Basis;
            var effective = WorkshopPhysicalPresentation.ApplyScalePolicy(moving, commonBasis * local.Basis);
            // Scale disabling changes only the basis. Keep the exact common-parent origin.
            return new(WorkshopPhysicalPresentation.InverseBasis(commonBasis) * effective, local.Origin);
        }

        public SpanPose[] Capture() => (SpanPose[])_staged.Clone();

        // Keep the entry transverse axes only if the current endpoints still coincide on restoration.
        public Basis?[] CaptureCollapsedBases() => bindings.Select(binding =>
        {
            var basis = binding.Target.Basis;
            return basis.Y == Vector3.Zero ? (Basis?)basis : null;
        }).ToArray();

        public bool Apply() => Apply(_staged);
        public bool Apply(SpanPose[] poses)
        {
            var moved = false;
            for (var i = 0; i < bindings.Length; i++) moved |= poses[i].Apply(bindings[i].Target);
            return moved;
        }
    }
    private readonly record struct VisualWriters(WorkshopVisualBinding[] Committed, WorkshopVisualBinding[] Parameters);
    private VisualWriters _writers = new([], []);
    private Dictionary<int, WorkshopVisualBinding> _activeDeclaredBindings = new(16);

    internal void ApplyDeclaredProperty(int index, AnimationValue value)
    {
        if (!_activeDeclaredBindings.TryGetValue(index, out var binding))
            throw new ArgumentException("Unowned declared property.");
        if (binding.ApplyValue(value)) ArtworkChanges++;
    }
    private readonly record struct MaterialDependency(MeshInstance3D Mesh, StandardMaterial3D Authored, bool Emission);
    private sealed record NativeArtwork(Node3D Visual, (PackageBodyIndex Slot, NativeBody Body)[] Bodies, VisualWriters Writers,
        MaterialDependency[] Materials, NativeSpans Spans);
    private static readonly FrozenDictionary<int, WorkshopVisualBinding> NoActiveWriters = FrozenDictionary<int, WorkshopVisualBinding>.Empty;

    internal static void ValidateArtwork(PackedScene scene, PartDefinition definition, IPresentationServices services)
    {
        var artwork = scene.Instantiate();
        try
        {
            if (artwork is not Node3D root) throw new ArgumentException("Declared scene requires a Node3D root.");
            var prepared = ResolveArtwork(root, definition);
            var parameters = StageParameters(definition, services, prepared.Writers, DefaultParameters(definition), NoActiveWriters);
            var (live, rest, parentFrame) = StageBodies(root, definition, prepared, parameters.Values);
            _ = StageInitialSpans(prepared, parameters, rest, live, root, parentFrame);
        }
        finally { artwork.Free(); }
    }

    private static Dictionary<string, float> DefaultParameters(PartDefinition definition) =>
        definition.Parameters.ToDictionary(parameter => parameter.Key, parameter => parameter.Default, StringComparer.Ordinal);

    private static NativeArtwork ResolveArtwork(Node3D root, PartDefinition definition)
    {
        var visual = root.GetNodeOrNull<Node3D>("Visual") ?? throw new ArgumentException("Declared scene requires an authored Visual node.");
        var presentation = definition.Presentation;
        var paths = presentation.Bindings.Select(binding => binding.Node)
            .Concat(presentation.Parameters.Select(binding => binding.Node))
            .Concat(presentation.Bodies.Select(binding => binding.Node))
            .Concat(presentation.Spans.SelectMany(binding => new[] { binding.MovingNode, binding.SpanNode }));
        var targets = paths.Distinct(StringComparer.Ordinal).ToDictionary(path => path, path => ResolveOwnedTarget(root, path), StringComparer.Ordinal);
        PresentationSelection.Validate(presentation, definition.Parameters, path => targets[path].GetInstanceId());
        ValidateResolvedOwnership(root, presentation, targets);

        var writers = presentation.Bindings.Select(binding => (Target: targets[binding.Node], binding.Property))
            .Concat(presentation.Parameters.Select(binding => (Target: targets[binding.Node], binding.Property)));
        var materials = ResolveMaterialDependencies(writers);
        var committed = presentation.Bindings.Select(binding =>
            new WorkshopVisualBinding(targets[binding.Node], binding.Property, binding.From, binding.To)).ToArray();
        var parameters = presentation.Parameters.Select(binding =>
            new WorkshopVisualBinding(targets[binding.Node], binding.Property)).ToArray();
        var bodies = presentation.Bodies.OrderBy(binding => binding.Body.Value)
            .Select(binding => (binding.Body, new NativeBody(targets[binding.Node], NativeVector(binding.RestOffset)))).ToArray();
        return new(visual, bodies, new(committed, parameters), materials, ResolveNativeSpans(presentation, targets));
    }

    private static NativeSpans ResolveNativeSpans(ElementPresentation presentation, Dictionary<string, Node3D> targets)
    {
        if (presentation.Spans.Count == 0) return NativeSpans.Empty;
        return new(presentation.Spans.Select(binding => new NativeSpan(targets[binding.MovingNode], NativeVector(binding.MovingAnchor),
            targets[binding.SpanNode], NativeVector(binding.FixedAnchor), binding.RestLength)).ToArray());
    }

    private static Vector3 NativeVector(System.Numerics.Vector3 value) => new(value.X, value.Y, value.Z);

    private static Node3D ResolveOwnedTarget(Node3D root, string path)
    {
        var target = root.GetNodeOrNull<Node3D>(path);
        if (target is null || (target != root && !root.IsAncestorOf(target)))
            throw new ArgumentException($"Declared visual target '{path}' is absent or outside its part.");
        return target;
    }

    private static void ValidateResolvedOwnership(Node3D root, ElementPresentation presentation, Dictionary<string, Node3D> targets)
    {
        // Committed poses write first, spans read local endpoints and write next, and declared samples write last.
        var poseFrames = ValidatePoseFrames(root, presentation.Bodies, targets);
        var (inputs, basisInputs, outputs) = ValidateSpanTargets(root, presentation.Spans, targets, poseFrames);
        foreach (var binding in presentation.Bindings)
        {
            var target = targets[binding.Node];
            ValidateRootVisibility(root, target, binding.Property);
            var property = PresentationPropertyRules.Channel(binding.Property);
            if (!WorkshopVisualBinding.WritesTransform(property)) continue;
            var id = target.GetInstanceId();
            ValidateTransformWriter(id, poseFrames, outputs);
            if (inputs.Contains(id) || WorkshopVisualBinding.WritesBasis(property) && basisInputs.Contains(id))
                throw new ArgumentException("A committed transform cannot write a physical span input after it is sampled.");
        }
        foreach (var binding in presentation.Parameters)
        {
            var target = targets[binding.Node];
            ValidateRootVisibility(root, target, binding.Property);
            if (WritesTransform(binding.Property))
                ValidateTransformWriter(target.GetInstanceId(), poseFrames, outputs);
        }
    }

    private static void ValidateRootVisibility(Node3D root, Node3D target, PresentationProperty property)
    {
        if (target == root && property == PresentationProperty.Visible)
            throw new ArgumentException("Declared visibility cannot gate its owning part.");
    }

    private static HashSet<ulong> ValidatePoseFrames(Node3D root, IReadOnlyList<PresentationBodyBinding> bodies,
        Dictionary<string, Node3D> targets)
    {
        var claimed = new Dictionary<ulong, PackageBodyIndex>(bodies.Count);
        foreach (var binding in bodies)
        {
            var target = targets[binding.Node];
            if (target == root || target.TopLevel || target.GetParent() is not Node3D ||
                !claimed.TryAdd(target.GetInstanceId(), binding.Body))
                throw new ArgumentException("Invalid owned physical visual binding.");
        }
        var frames = claimed.Keys.ToHashSet();
        frames.Add(root.GetInstanceId());
        foreach (var binding in bodies)
            AddPoseAncestors(root, targets[binding.Node], binding.Body, claimed, frames);
        return frames;
    }

    private static void AddPoseAncestors(Node3D root, Node3D target, PackageBodyIndex slot,
        Dictionary<ulong, PackageBodyIndex> claimed, HashSet<ulong> frames)
    {
        // A top-level ancestor contributes its own transform and cuts the chain above itself.
        var spatialParent = (Node3D)target.GetParent();
        for (var parent = spatialParent; parent is not null; parent = parent.GetParent() as Node3D)
        {
            var id = parent.GetInstanceId();
            if (claimed.TryGetValue(id, out var ancestor) && ancestor.Value > slot.Value)
                throw new ArgumentException("Invalid owned physical visual binding.");
            frames.Add(id);
            if (parent == root || parent.TopLevel) break;
        }

        var frame = WorkshopPhysicalPresentation.ProspectiveFrame(spatialParent, null, root, Transform3D.Identity);
        _ = WorkshopPhysicalPresentation.InverseFrame(frame);
    }

    private static (HashSet<ulong> Inputs, HashSet<ulong> BasisInputs, HashSet<ulong> Outputs) ValidateSpanTargets(Node3D root,
        IReadOnlyList<PresentationSpanBinding> spans, Dictionary<string, Node3D> targets, HashSet<ulong> poseFrames)
    {
        var inputs = new HashSet<ulong>();
        var basisInputs = new HashSet<ulong>();
        var outputs = new HashSet<ulong>();
        foreach (var span in spans)
        {
            var moving = targets[span.MovingNode];
            var target = targets[span.SpanNode];
            var targetId = target.GetInstanceId();
            if (moving == root || moving.TopLevel || target.TopLevel ||
                moving.GetParent() is not Node3D parent || parent != target.GetParent() ||
                poseFrames.Contains(targetId) || !outputs.Add(targetId))
                throw new ArgumentException("Invalid physical span binding.");
            inputs.Add(moving.GetInstanceId());
            if (moving.IsScaleDisabled()) AddSpanBasisInputs(root, parent, basisInputs);
        }
        if (inputs.Overlaps(outputs) || basisInputs.Overlaps(outputs))
            throw new ArgumentException("Invalid physical span binding.");
        return (inputs, basisInputs, outputs);
    }

    private static void AddSpanBasisInputs(Node3D root, Node3D parent, HashSet<ulong> basisInputs)
    {
        for (Node3D? frame = parent; frame is not null; frame = WorkshopPhysicalPresentation.ContributingParent(frame))
        {
            basisInputs.Add(frame.GetInstanceId());
            if (frame == root) break;
        }
    }

    private static bool WritesTransform(PresentationProperty property) =>
        WorkshopVisualBinding.WritesTransform(PresentationPropertyRules.Channel(property));

    private static void ValidateTransformWriter(ulong id, HashSet<ulong> poseFrames, HashSet<ulong> spanOutputs)
    {
        if (poseFrames.Contains(id))
            throw new ArgumentException("Declared transform overlaps an owned physical pose.");
        if (spanOutputs.Contains(id))
            throw new ArgumentException("Invalid physical span binding.");
    }

    private static MaterialDependency[] ResolveMaterialDependencies(IEnumerable<(Node3D Target, PresentationProperty Property)> writers)
    {
        var dependencies = new Dictionary<ulong, (MeshInstance3D Mesh, bool Emission)>();
        foreach (var (target, property) in writers)
        {
            var material = WorkshopVisualBinding.MaterialFor(property);
            if (material == WorkshopVisualBinding.MaterialUse.None) continue;
            if (target is not MeshInstance3D mesh)
                throw new ArgumentException("Declared colour target lacks its material.");
            var id = mesh.GetInstanceId();
            dependencies[id] = (mesh, dependencies.GetValueOrDefault(id).Emission || material == WorkshopVisualBinding.MaterialUse.Emission);
        }
        return dependencies.Values.Select(item =>
            new MaterialDependency(item.Mesh, item.Mesh.GetActiveMaterial(0) as StandardMaterial3D ??
                throw new ArgumentException("Declared colour target lacks its material."), item.Emission)).ToArray();
    }

    private static (MeshInstance3D Mesh, StandardMaterial3D Copy) PrepareMaterialCopy(MaterialDependency dependency)
    {
        var copy = (StandardMaterial3D)dependency.Authored.Duplicate();
        if (dependency.Emission) copy.EmissionEnabled = true;
        return (dependency.Mesh, copy);
    }

    private readonly PartOpacity _opacity = new();
    /// <summary>Everything that the artwork draws, without the ring of a selected part.</summary>
    private MeshInstance3D[] _drawn = [];
    /// <summary>Those that draw with a material of this part alone, because its colour is animated.</summary>
    private HashSet<MeshInstance3D> _animated = [];
    /// <summary>The pale materials that this part shares with the others of its catalogue.</summary>
    internal PaleMaterials Pale { get; set; } = new();

    /// <summary>Shows the artwork with this much of its own opacity; 1 is its own look.</summary>
    internal void SetOpacity(float opacity) => _opacity.Show(_drawn, _animated, Pale, opacity);

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete) _opacity.Release();
    }

    public void SetSelected(bool selected)
    {
        _highlight?.Visible = selected;
    }
}


/// <summary>The complete committed-pose visual application used by the Workshop.
/// Resolve ownership and parents for the whole set before any visual is written.</summary>
public sealed class WorkshopPhysicalPresentation
{
    private InstalledBody[] _targets = new InstalledBody[16];
    private readonly Dictionary<Node3D, Transform3D> _frames = new(16);
    public int Capacity => _targets.Length;

    internal static Dictionary<GpuBodyId, RigidBodyDeclaration> IndexInitialBodies(IPhysicsSceneDeclaration scene)
    {
        var bodies = new Dictionary<GpuBodyId, RigidBodyDeclaration>(scene.Bodies.Length);
        foreach (var body in scene.Bodies) bodies.Add(body.Id, body);
        return bodies;
    }

    /// <summary>Gives a node its pose and says whether that is a new one. Godot takes every write for a change of the picture, so an equal
    /// pose is not written.</summary>
    internal static bool Move(Node3D node, Transform3D pose)
    {
        if (node.Transform == pose) return false;
        node.Transform = pose;
        return true;
    }

    internal static Transform3D BodyTransform(CellOrigin cell, LocalPosition local, CanonicalRotation q) =>
        new(new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)),
            new((cell.X + local.X) / 16f, (cell.Y + local.Y) / 16f, (cell.Z + local.Z) / 16f));

    internal static Transform3D ProspectiveFrame(Node3D node, IReadOnlyDictionary<Node3D, Transform3D>? frames,
        Node3D? detachedRoot = null, Transform3D rootParent = default, bool basisOnly = false)
    {
        var local = frames is not null && frames.TryGetValue(node, out var staged) ? staged : node.Transform;
        if (basisOnly) local.Origin = Vector3.Zero;
        var frame = local;
        if (node == detachedRoot && !node.TopLevel) frame = ComposeFrame(rootParent, local, basisOnly);
        else if (ContributingParent(node) is { } parent)
            frame = ComposeFrame(ProspectiveFrame(parent, frames, detachedRoot, rootParent, basisOnly), local, basisOnly);
        return new(ApplyScalePolicy(node, frame.Basis), frame.Origin);
    }

    private static Transform3D ComposeFrame(Transform3D parent, Transform3D local, bool basisOnly) =>
        basisOnly ? new(parent.Basis * local.Basis, Vector3.Zero) : parent * local;

    internal static Node3D? ContributingParent(Node3D node) => node.TopLevel ? null : node.GetParent() as Node3D;

    internal static Basis ApplyScalePolicy(Node3D node, Basis basis) =>
        node.IsScaleDisabled() ? basis.Orthonormalized() : basis;

    internal static Transform3D LocalPose(Node3D target, Transform3D desired,
        IReadOnlyDictionary<Node3D, Transform3D> frames, Node3D? detachedRoot = null,
        Transform3D rootParent = default, Vector3 restOffset = default)
    {
        var parent = target.GetParent() as Node3D ?? throw new ArgumentException("Presented body has no spatial parent.");
        return LocalPose(ProspectiveFrame(parent, frames, detachedRoot, rootParent), desired, restOffset);
    }

    private static Transform3D LocalPose(Transform3D parentFrame, Transform3D desired, Vector3 restOffset = default)
    {
        var pose = InverseFrame(parentFrame) * desired;
        if (restOffset != Vector3.Zero) pose.Origin += restOffset;
        if (!pose.IsFinite()) throw new ArgumentException("Unrepresentable native physical pose.");
        return pose;
    }

    internal static Transform3D InverseFrame(Transform3D frame)
    {
        var basis = InverseBasis(frame.Basis);
        var origin = basis * -frame.Origin;
        if (!origin.IsFinite()) throw new ArgumentException("Invalid owned physical pose frame.");
        return new(basis, origin);
    }

    internal static Basis InverseBasis(Basis basis)
    {
        var determinant = basis.Determinant();
        if (!basis.IsFinite() || !float.IsFinite(determinant) || determinant == 0f)
            throw new ArgumentException("Invalid owned physical pose frame.");
        var inverse = basis.Inverse();
        if (!inverse.IsFinite()) throw new ArgumentException("Invalid owned physical pose frame.");
        return inverse;
    }

    public void Apply(InstalledParts installed, Transform3D worldTransform, PresentedBodySet poses)
    {
        var parts = installed.Parts;
        GrowTargets(poses.Count);
        try
        {
            // The parts of a machine hang in one node, whose frame is worked out once for a picture.
            (Node3D? Node, Transform3D Frame) above = (null, Transform3D.Identity);
            for (var index = 0; index < poses.Count; index++)
            {
                var pose = poses[index];
                var body = installed.Body(pose.Id);
                _targets[index] = body;
                if (body.Above != above.Node) above = (body.Above, body.Above is { } node ? ProspectiveFrame(node, null) : Transform3D.Identity);
                var desired = worldTransform * BodyTransform(pose.Cell, pose.Local, pose.Rotation);
                _frames.Add(body.Node, LocalPose(body.ParentFrame(above.Frame, _frames), desired));
            }
            for (var i = 0; i < parts.Count; i++) parts[i].StagePhysicalSpans(_frames);
            for (var i = 0; i < poses.Count; i++) _targets[i].Part.MoveArtwork(_targets[i].Node, _frames[_targets[i].Node]);
            for (var i = 0; i < parts.Count; i++) parts[i].PublishPhysicalSpans();
        }
        finally
        {
            Array.Clear(_targets, 0, poses.Count);
            _frames.Clear();
        }
    }

    private void GrowTargets(int count)
    {
        if (count > Array.MaxLength) throw new WorkshopStorageException("Presentation target storage is not representable.");
        if (count <= 3L * _targets.Length / 4) return;
        var capacity = (int)Math.Min(Array.MaxLength, Math.Max(2L * _targets.Length, (4L * count + 2) / 3));
        if (capacity != _targets.Length) _targets = new InstalledBody[capacity];
        _frames.EnsureCapacity(capacity);
    }

}

/// <summary>The node that draws one body, and the nodes it hangs in. An installed part keeps its nodes and hangs them nowhere else, so they are
/// looked up once. Their places are read for each picture.</summary>
internal sealed class InstalledBody
{
    private readonly record struct Holder(Node3D Node, bool ScaleDisabled);
    // Up to the part itself, nearest first.
    private readonly List<Holder> _holders = new(2);
    private readonly bool _hangs;

    internal MachinePart Part { get; }
    internal Node3D Node { get; }
    /// <summary>What the part hangs in, or nothing where a node below it leaves the frames of its holders.</summary>
    internal Node3D? Above { get; }

    internal InstalledBody(MachinePart part, Node3D node)
    {
        (Part, Node) = (part, node);
        var above = part.GetParent();
        var holder = node.GetParent() as Node3D;
        _hangs = holder is not null;
        while (holder is not null && holder != above)
        {
            _holders.Add(new(holder, holder.IsScaleDisabled()));
            holder = WorkshopPhysicalPresentation.ContributingParent(holder);
        }
        Above = holder;
    }

    internal Transform3D ParentFrame(Transform3D above, IReadOnlyDictionary<Node3D, Transform3D> staged)
    {
        if (!_hangs) throw new ArgumentException("Presented body has no spatial parent.");
        var frame = above;
        for (var i = _holders.Count - 1; i >= 0; i--)
        {
            var (node, scaleDisabled) = _holders[i];
            frame *= staged.TryGetValue(node, out var pose) ? pose : node.Transform;
            if (scaleDisabled) frame.Basis = frame.Basis.Orthonormalized();
        }
        return frame;
    }
}

/// <summary>The parts of one installed construction and the node of each body, found once. The next construction gets its own.</summary>
public sealed class InstalledParts
{
    internal static readonly InstalledParts None = new([], []);
    private readonly Dictionary<GpuBodyId, InstalledBody> _nodes = [];
    internal IReadOnlyList<MachinePart> Parts { get; }

    /// <summary>Refuses a body that two nodes claim, and a moving one of <paramref name="bodies"/> that none does.</summary>
    internal InstalledParts(IReadOnlyList<MachinePart> parts, ReadOnlySpan<RigidBodyDeclaration> bodies)
    {
        Parts = parts;
        foreach (var part in parts)
            foreach (var id in part.BodyIds)
                if (part.PhysicalVisual(id) is { } node && !_nodes.TryAdd(id, new(part, node)))
                    throw new ArgumentException("Presented body has multiple owned visual bindings.");
        foreach (var body in bodies)
            if (body.Motion == RigidMotionKind.Dynamic) _ = Node(body.Id);
    }

    internal Node3D Node(GpuBodyId id) => Body(id).Node;

    internal InstalledBody Body(GpuBodyId id) => _nodes.TryGetValue(id, out var body) ? body :
        throw new ArgumentException("Presented body has no owned visual binding.");
}
