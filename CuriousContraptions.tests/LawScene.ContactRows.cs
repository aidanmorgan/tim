using System.Collections.Immutable;
using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Contact-row declarations for law scenes (ENGINE-CONTACT-OBSERVATIONS): triggers, contact loads, integrity observers and
/// touch rows on any owner, and a collider's stress concentration.</summary>
internal sealed partial class LawScene
{
    private readonly List<ContactTriggerDeclaration> _triggers = [];
    private readonly List<ContactLoadSensorDeclaration> _contactLoads = [];
    private readonly List<ContactIntegrityDeclaration> _integrityObservers = [];
    private readonly List<ContactTouchDeclaration> _contactTouches = [];

    /// <summary>A contact trigger on <paramref name="owner"/> admitting <paramref name="targets"/> at or above
    /// <paramref name="threshold"/> (m/s).</summary>
    public GpuContactTriggerId Trigger(GpuBodyId owner, BodyTargetSet targets, float threshold)
    {
        var id = new GpuContactTriggerId(_next++);
        _triggers.Add(new(id, owner, targets, new(threshold)));
        return id;
    }

    /// <summary>A contact-load row on <paramref name="frame"/>: its sensing face and only supporting collider is the frame's box
    /// collider of half extents <paramref name="half"/>, facing local +y, admitting any point over the face's x–z footprint at a gap of
    /// at most 2 mm, aligned within cos 0.9, loaded from <paramref name="minimumMass"/> (kg).</summary>
    public GpuContactLoadSensorId ContactLoad(GpuBodyId frame, Vector3 half, float minimumMass)
    {
        var id = new GpuContactLoadSensorId(_next++);
        var face = ColliderOf(frame);
        _contactLoads.Add(new(id, frame, face, -half.X, half.X, -half.Z, half.Z, Vector3.UnitY, .9f, .002f, minimumMass, [face]));
        return id;
    }

    /// <summary>An integrity observer with no outlet on <paramref name="owner"/>, publishing as <paramref name="repeat"/> says: on the
    /// listed colliders, or on every collider of the body when none is listed.</summary>
    public IntegrityObservationId IntegrityObserver(GpuBodyId owner, float threshold, float minimumApproach, IntegrityRepeat repeat,
        params GpuColliderId[] colliders)
    {
        var id = new IntegrityObservationId(_next++);
        ImmutableArray<GpuColliderId> set = colliders.Length == 0
            ? [.. _colliders.Where(c => c.Body == owner).Select(c => c.Id).OrderBy(c => c.Value)]
            : [.. colliders.OrderBy(c => c.Value)];
        _integrityObservers.Add(new(id, owner, set, threshold, minimumApproach, repeat));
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

/// <summary>The signal wire from an integrity observer to a gas outlet, for law scenes, which run no activation network.</summary>
internal static class WiredOutlet
{
    /// <summary>The <c>edit</c> of a <see cref="LawWorld.Step"/> whose first observer is wired to the outlet of
    /// <paramref name="store"/>: a release request in the tick after the observer's first occurrence, as the network delivers it.</summary>
    public static Func<int, byte[], PhysicsTickInputs, PhysicsTickInputs> OpensOnBreak(GasStoreId store)
    {
        var opened = false;
        return (_, committed, inputs) =>
        {
            if (opened || PhysicsGpuAbi.ReadIntegrity(committed)[0].Phase != IntegrityPhase.Broken) return inputs;
            opened = true;
            var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(1, 0f),
                new(new(1), new(1), new(1), new(1, 0f), new(0f), ActivationCauseKind.Physical));
            return inputs with { PhysicalRequests = [new(PhysicalRequestTarget.ForGasOutlet(store), PhysicalRequestOperation.Release, occurrence)] };
        };
    }
}
