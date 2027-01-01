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

    /// <summary>How many units of the page show one metre that lies across the view.</summary>
    public float Scale => Mathf.Sqrt((X.LengthSquared() + Y.LengthSquared() + Z.LengthSquared()) / 2);

    /// <summary>Less for a place nearer to the player.</summary>
    public float Depth(Vector3 place) => Forward.Dot(place);
}

/// <summary>What a press points at, in the view and on the page of that moment. A press that waits its turn keeps it, so that a view turned or
/// a panel opened in the meantime does not move its place.</summary>
/// <param name="At">The place on the page.</param>
/// <param name="Origin">Where the straight way through that place begins, in front of the bench.</param>
/// <param name="Layer">The depth in use in the front view; null in the angled view.</param>
internal readonly record struct BenchAim(Vector2 At, Vector3 Origin, Vector3 Direction, BenchView View, BenchPage Page, float? Layer)
{
    /// <summary>The point on the upright plane at this depth.</summary>
    public Vector3? On(float depth) => new Plane(Vector3.Back, depth).IntersectsRay(Origin, Direction);
}
