using System.Collections.Immutable;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Contact-row declarations for law scenes (ENGINE-CONTACT-OBSERVATIONS): integrity observers and touch rows on any owner,
/// and a collider's stress concentration.</summary>
internal sealed partial class LawScene
{
    private readonly List<ContactIntegrityDeclaration> _integrityObservers = [];
    private readonly List<ContactTouchDeclaration> _contactTouches = [];

    /// <summary>An integrity observer with no outlet on <paramref name="owner"/>: on the listed colliders, or on every collider of the
    /// body when none is listed.</summary>
    public IntegrityObservationId IntegrityObserver(GpuBodyId owner, float threshold, float minimumApproach,
        params GpuColliderId[] colliders)
    {
        var id = new IntegrityObservationId(_next++);
        ImmutableArray<GpuColliderId> set = colliders.Length == 0
            ? [.. _colliders.Where(c => c.Body == owner).Select(c => c.Id).OrderBy(c => c.Value)]
            : [.. colliders.OrderBy(c => c.Value)];
        _integrityObservers.Add(new(id, owner, set, null, threshold, minimumApproach));
        return id;
    }

    /// <summary>A touch row on every collider of <paramref name="owner"/>, admitting <paramref name="targets"/>, with a gap tolerance
    /// of <paramref name="tolerance"/> (m).</summary>
    public ContactTouchId ContactTouch(GpuBodyId owner, BodyTargetSet targets, float tolerance = 0f)
    {
        var id = new ContactTouchId(_next++);
        _contactTouches.Add(new(id, owner, [.. _colliders.Where(c => c.Body == owner).Select(c => c.Id).OrderBy(c => c.Value)], targets,
            tolerance));
        return id;
    }

    /// <summary>Declares <paramref name="collider"/>'s stress concentration.</summary>
    public void Concentrate(GpuColliderId collider, float concentration)
    {
        var index = _colliders.FindIndex(value => value.Id == collider);
        _colliders[index] = _colliders[index] with { StressConcentration = concentration };
    }
}
