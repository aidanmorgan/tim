using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>A row's target selector, decoded once a tick: the route of its target kind, its stored argument (the named body slot or
/// the class set slot, by kind) and the world's decoded class region, which a class-selecting kind reads (D13).</summary>
internal readonly record struct ContactRowTarget(BodyTargetRoute Route, uint Argument, TargetClassRegion Classes);

/// <summary>The one qualification of a contact for a contact row (ENGINE-CONTACT-OBSERVATIONS D2). The row's owner may be static or
/// dynamic and sit on either side of the contact; the other body is the target. A selector-bearing row (trigger, work, touch) admits a
/// target that is not its owner and that its selector admits (a dynamic body, by <see cref="PhysicsGpuAbi.TargetAdmits"/>); a
/// speed-gated row (trigger, work) further requires the contact's approach at substep start to reach its threshold, inclusive.
/// Integrity keeps its own strict impulse comparison (<see cref="ContactIntegrity.Ruptures"/>).</summary>
internal static class ContactQualification
{
    /// <summary>Whether <paramref name="target"/>, the body across a contact from a row owned by body slot <paramref name="owner"/>,
    /// is one the row's <paramref name="selector"/> admits.</summary>
    public static bool Admits(in ContactRowTarget selector, int owner, SimBody target) =>
        target.BodySlot != owner && PhysicsGpuAbi.TargetAdmits(selector.Route, selector.Argument, (uint)target.BodySlot, target.Motion,
            new(target.Id),
            selector.Route.Classes ? selector.Classes.Set(selector.Argument) : default,
            selector.Route.Classes ? selector.Classes.Body((uint)target.BodySlot) : default);

    /// <summary>Whether a contact approaching at <paramref name="approach"/> (m/s, at substep start) reaches a row's
    /// <paramref name="threshold"/>: at or above it.</summary>
    public static bool Reaches(float approach, float threshold) => approach >= threshold;
}
