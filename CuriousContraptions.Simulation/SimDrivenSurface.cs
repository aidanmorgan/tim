using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Simulation;

internal sealed class SimDrivenSurface
{
    public required SimCollider Collider { get; init; }
    public required SimRevoluteJoint Source { get; init; }
    public required BoxFace Face { get; init; }
    public required Vector3 LocalDirection { get; init; }
    public required float TravelPerRadian { get; init; }

    /// <summary>Whether a contact side is this surface: on its collider, and classified on its face (<paramref name="face"/>, the
    /// contact's <c>FaceA</c> or <c>FaceB</c>: the box face its outward normal's dominant axis names in the collider's frame), the one
    /// face rule every contact reader uses. A carrier tilted by its own motion keeps its face.</summary>
    public bool Owns(SimCollider collider, BoxFace? face) => ReferenceEquals(Collider, collider) && face == Face;
}
