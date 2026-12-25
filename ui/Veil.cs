using Godot;

namespace CuriousContraptions;

/// <summary>Draws parts and strands at a third of their strength, by a thin veil of the background's colour over them. Their own colours
/// stay as they are, so whatever changes those need not know of it.</summary>
internal static class Veil
{
    private static StandardMaterial3D? _over;

    /// <summary>The veil to lay over a mesh, or none.</summary>
    public static Material? Over(bool veiled)
    {
        if (!veiled) return null;
        if (_over is null || !GodotObject.IsInstanceValid(_over))
            _over = new StandardMaterial3D
            {
                AlbedoColor = new(new Color("#e4e9e6"), 2 / 3f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            };
        return _over;
    }

    /// <summary>Lays the veil over everything that is drawn of a part, or takes it away. What can be seen through is faint already, and a
    /// veil would hide what is behind it.</summary>
    public static void Lay(MachinePart part, bool veiled)
    {
        foreach (var mesh in part.AuthoredRenderMeshes)
            mesh.MaterialOverlay = Over(veiled && mesh.GetActiveMaterial(0) is not BaseMaterial3D { Transparency: not BaseMaterial3D.TransparencyEnum.Disabled });
    }
}
