using Godot;
using System;
using System.Collections.Generic;

namespace CuriousContraptions;

/// <summary>How far one part's artwork is seen through. The renderer of this project draws what a material says and ignores a node's own
/// transparency, so the part draws with its own copy of every material, made once, whose alpha is scaled. Declared colours keep
/// reaching the copies: the part tells their writers when its meshes draw with other materials.</summary>
internal sealed class PartOpacity
{
    private readonly record struct Surface(StandardMaterial3D Material, float Alpha, BaseMaterial3D.TransparencyEnum Transparency,
        BaseMaterial3D.DepthDrawModeEnum DepthDraw);

    private readonly List<Surface> _surfaces = [];
    private float _shown = 1f;

    /// <summary>Shows the meshes with <paramref name="opacity"/> times their own opacity; 1 is exactly their own look. Says whether the meshes
    /// draw with other materials from now on.</summary>
    public bool Show(ReadOnlySpan<MeshInstance3D> meshes, float opacity)
    {
        if (!(opacity > 0f && opacity <= 1f)) throw new ArgumentOutOfRangeException(nameof(opacity));
        if (opacity == _shown) return false;
        var copied = _surfaces.Count == 0;
        if (copied) CopyMaterials(meshes);
        foreach (var surface in _surfaces) Draw(surface, opacity);
        _shown = opacity;
        return copied;
    }

    /// <summary>Lets go of the copies while the part that draws them is freed. Left to the garbage collector, a copy is freed on another thread
    /// while the renderer may still have a change of it to take up.</summary>
    public void Release()
    {
        foreach (var surface in _surfaces) surface.Material.Dispose();
        _surfaces.Clear();
    }

    private static void Draw(Surface surface, float opacity)
    {
        var material = surface.Material;
        // A solid surface still hides what lies behind it in the same part, so that its inside does not show.
        var solid = surface.Transparency == BaseMaterial3D.TransparencyEnum.Disabled && opacity < 1f;
        material.Transparency = solid ? BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass : surface.Transparency;
        material.DepthDrawMode = solid ? BaseMaterial3D.DepthDrawModeEnum.Always : surface.DepthDraw;
        material.AlbedoColor = material.AlbedoColor with { A = surface.Alpha * opacity };
    }

    private void CopyMaterials(ReadOnlySpan<MeshInstance3D> meshes)
    {
        foreach (var mesh in meshes)
        {
            if (mesh.MaterialOverride is { } whole)
            {
                mesh.MaterialOverride = Copy(whole);
                continue;
            }
            for (var i = 0; i < mesh.GetSurfaceOverrideMaterialCount(); i++)
            {
                var drawn = mesh.GetActiveMaterial(i);
                if (drawn is null && !mesh.Visible) continue; // The shape of a collider, never drawn.
                mesh.SetSurfaceOverrideMaterial(i, Copy(drawn));
            }
        }
    }

    private StandardMaterial3D Copy(Material? drawn)
    {
        if (drawn is not StandardMaterial3D standard) throw new InvalidOperationException("Part artwork needs a standard material on every surface.");
        var copy = (StandardMaterial3D)standard.Duplicate();
        _surfaces.Add(new(copy, copy.AlbedoColor.A, copy.Transparency, copy.DepthDrawMode));
        return copy;
    }
}
