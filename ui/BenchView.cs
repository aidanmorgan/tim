using Godot;

namespace CuriousContraptions;

/// <summary>Where the camera shows a place of the bench on the page. The camera has no perspective, so this is one sum; asking the engine
/// for each corner of every part would take far longer.</summary>
internal readonly record struct BenchView(Vector2 Origin, Vector2 X, Vector2 Y, Vector2 Z, Vector3 Forward)
{
    public static BenchView Of(Camera3D camera)
    {
        var origin = camera.UnprojectPosition(Vector3.Zero);
        return new(origin, camera.UnprojectPosition(Vector3.Right) - origin, camera.UnprojectPosition(Vector3.Up) - origin,
            camera.UnprojectPosition(Vector3.Back) - origin, -camera.GlobalBasis.Z);
    }

    public Vector2 On(Vector3 place) => Origin + X * place.X + Y * place.Y + Z * place.Z;

    /// <summary>Less for a place nearer to the player.</summary>
    public float Depth(Vector3 place) => Forward.Dot(place);
}
