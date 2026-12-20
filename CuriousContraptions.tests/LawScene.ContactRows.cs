using System.Collections.Immutable;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Contact-row declarations for law scenes (ENGINE-CONTACT-OBSERVATIONS): integrity observers on any owner, and a collider's
/// stress concentration.</summary>
internal sealed partial class LawScene
{
    private readonly List<ContactIntegrityDeclaration> _integrityObservers = [];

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

    /// <summary>Declares <paramref name="collider"/>'s stress concentration.</summary>
    public void Concentrate(GpuColliderId collider, float concentration)
    {
        var index = _colliders.FindIndex(value => value.Id == collider);
        _colliders[index] = _colliders[index] with { StressConcentration = concentration };
    }
}
