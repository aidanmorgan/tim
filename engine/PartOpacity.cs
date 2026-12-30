using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace CuriousContraptions;

/// <summary>How a material is drawn with its own opacity, and how it is drawn pale. The renderer of this project draws what a material says and
/// ignores a node's own transparency.</summary>
internal readonly record struct MaterialLook(float Alpha, BaseMaterial3D.TransparencyEnum Transparency, BaseMaterial3D.DepthDrawModeEnum DepthDraw)
{
    public static MaterialLook Of(StandardMaterial3D material) => new(material.AlbedoColor.A, material.Transparency, material.DepthDrawMode);

    /// <summary>Gives the material <paramref name="opacity"/> times this look's opacity; 1 is exactly this look. Its colour stays.</summary>
    public void Give(StandardMaterial3D material, float opacity)
    {
        // A solid surface still hides what lies behind it in the same part, so that its inside does not show.
        var solid = Transparency == BaseMaterial3D.TransparencyEnum.Disabled && opacity < 1f;
        material.Transparency = solid ? BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass : Transparency;
        material.DepthDrawMode = solid ? BaseMaterial3D.DepthDrawModeEnum.Always : DepthDraw;
        material.AlbedoColor = material.AlbedoColor with { A = Alpha * opacity };
    }
}

/// <summary>The pale twins of the materials that parts share. Each is made once, however many parts are pale.</summary>
internal sealed class PaleMaterials
{
    private readonly Dictionary<(ulong Material, float Opacity), StandardMaterial3D> _twins = [];

    public StandardMaterial3D TwinOf(StandardMaterial3D material, float opacity)
    {
        var key = (material.GetInstanceId(), opacity);
        if (_twins.TryGetValue(key, out var twin)) return twin;
        twin = (StandardMaterial3D)material.Duplicate();
        MaterialLook.Of(material).Give(twin, opacity);
        _twins.Add(key, twin);
        return twin;
    }

    /// <summary>Lets go of the twins with the world whose parts draw with them. Left to the garbage collector, one is freed on another thread
    /// while the renderer may still have a change of it to take up.</summary>
    public void Release()
    {
        foreach (var twin in _twins.Values) twin.Dispose();
        _twins.Clear();
    }

    /// <summary>The kinds of pale material that solid artwork needs. The renderer makes a shader for each kind when it first draws one, which
    /// takes it longer than a frame, and throws the shader away with its last material. So the bench draws these from its first
    /// picture on, and no press has to wait for a shader.</summary>
    public static readonly ImmutableArray<(BaseMaterial3D.CullModeEnum Cull, bool Glows)> Kinds =
        [(BaseMaterial3D.CullModeEnum.Back, false), (BaseMaterial3D.CullModeEnum.Back, true), (BaseMaterial3D.CullModeEnum.Disabled, false)];

    public static StandardMaterial3D OfKind(BaseMaterial3D.CullModeEnum cull, bool glows)
    {
        var kind = new StandardMaterial3D { CullMode = cull, EmissionEnabled = glows };
        MaterialLook.Of(kind).Give(kind, .5f);
        return kind;
    }
}

/// <summary>How far one part's artwork is seen through. A material that it shares with other parts is exchanged for its pale twin. One that is
/// the part's own, because its colour is animated, is made pale itself, so that the colour goes on reaching it.</summary>
internal sealed class PartOpacity
{
    private readonly record struct SharedSurface(MeshInstance3D Mesh, int? Index, Material? Before, StandardMaterial3D Material)
    {
        public void Draw(Material? material)
        {
            if (Index is { } index) Mesh.SetSurfaceOverrideMaterial(index, material);
            else Mesh.MaterialOverride = material;
        }
    }

    private readonly List<SharedSurface> _shared = [];
    private readonly List<(StandardMaterial3D Material, MaterialLook Look)> _own = [];
    private bool _known;
    private float _shown = 1f;

    /// <summary>Shows the meshes with <paramref name="opacity"/> times their own opacity; 1 is exactly their own look.</summary>
    /// <param name="own">Those of the meshes that draw with a material of this part alone.</param>
    public void Show(ReadOnlySpan<MeshInstance3D> meshes, IReadOnlySet<MeshInstance3D> own, PaleMaterials pale, float opacity)
    {
        if (!(opacity > 0f && opacity <= 1f)) throw new ArgumentOutOfRangeException(nameof(opacity));
        if (opacity == _shown) return;
        if (!_known) Know(meshes, own);
        foreach (var surface in _shared) surface.Draw(opacity == 1f ? surface.Before : pale.TwinOf(surface.Material, opacity));
        foreach (var (material, look) in _own) look.Give(material, opacity);
        _shown = opacity;
    }

    /// <summary>Lets go of the part's own materials while the part is freed, for the same reason as <see cref="PaleMaterials.Release"/>.</summary>
    public void Release()
    {
        foreach (var (material, _) in _own) material.Dispose();
        _own.Clear();
    }

    private void Know(ReadOnlySpan<MeshInstance3D> meshes, IReadOnlySet<MeshInstance3D> own)
    {
        foreach (var mesh in meshes)
        {
            if (mesh.MaterialOverride is { } whole)
            {
                var material = Standard(whole);
                if (own.Contains(mesh)) _own.Add((material, MaterialLook.Of(material)));
                else _shared.Add(new(mesh, null, whole, material));
                continue;
            }
            for (var i = 0; i < mesh.GetSurfaceOverrideMaterialCount(); i++)
            {
                var drawn = mesh.GetActiveMaterial(i);
                if (drawn is null && !mesh.Visible) continue; // The shape of a collider, never drawn.
                _shared.Add(new(mesh, i, mesh.GetSurfaceOverrideMaterial(i), Standard(drawn)));
            }
        }
        _known = true;
    }

    private static StandardMaterial3D Standard(Material? drawn) =>
        drawn as StandardMaterial3D ?? throw new InvalidOperationException("Part artwork needs a standard material on every surface.");
}
