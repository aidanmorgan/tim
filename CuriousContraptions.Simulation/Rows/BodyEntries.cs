using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>L4's reading of a source body (Physics Core §5.5 <c>bodies</c>): a body's handle is its L1 body slot, fixed for a Run; a
/// static body contributes no velocity column, so only a dynamic body gets a (body, Jacobian) entry.</summary>
internal static class BodyEntries
{
    public static uint Handle(SimBody body) => (uint)body.BodySlot;

    public static bool IsDynamic(SimBody body) => body.Motion == RigidMotionKind.Dynamic;

    /// <summary>Appends <paramref name="body"/>'s entry to the last row opened, when the body is dynamic.</summary>
    public static void Add(RowTable table, SimBody body, Vector3 linear, Vector3 angular)
    {
        if (IsDynamic(body)) table.AddEntry(Handle(body), linear, angular);
    }

    /// <summary>Appends the entry of the body with handle <paramref name="handle"/> to the last row opened, when the body is dynamic: in
    /// the substep's dynamic body table <paramref name="bodies"/>. The same rule for a source that names its bodies by handle (an L2S
    /// row-source record).</summary>
    public static void Add(RowTable table, RowBodyTable bodies, uint handle, Vector3 linear, Vector3 angular)
    {
        if (bodies.IndexOf(handle) >= 0) table.AddEntry(handle, linear, angular);
    }

    /// <summary>The row velocity J·v of a (body, linear, angular) term at the body's current velocity; 0 for a static body.</summary>
    public static float Velocity(SimBody body, Vector3 linear, Vector3 angular) =>
        IsDynamic(body) ? Vector3.Dot(linear, body.LinearVelocity) + Vector3.Dot(angular, body.AngularVelocity) : 0f;

    /// <summary>The row velocity J·v of a (body, translation, angular) term at the body's substep-start velocity, before the substep's loads
    /// (<see cref="SimBody.V0"/>, <see cref="SimBody.W0"/>); 0 for a static body. A contact's approach speed is read here.</summary>
    public static float StartVelocity(SimBody body, Vector3 translation, Vector3 angular) =>
        IsDynamic(body) ? Vector3.Dot(translation, body.V0) + Vector3.Dot(angular, body.W0) : 0f;
}
