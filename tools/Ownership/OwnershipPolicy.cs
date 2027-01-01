using System.Collections.Frozen;

namespace Ownership;

// Bounded current semantic examples from docs/design/worker-transport-and-lifecycle.md#ownership-and-assemblies.
// These guards do not assign or qualify the complete member inventory.
public static class OwnershipPolicy
{
    public static readonly IReadOnlyDictionary<MemberId, AssemblyOwner> Expected =
        new Dictionary<MemberId, AssemblyOwner>
        {
            [new("F:CuriousContraptions.Presentation.AnimationBatch._slots")] = AssemblyOwner.AnimationKernel,
            [new("F:CuriousContraptions.Presentation.AnimationBatch._free")] = AssemblyOwner.AnimationKernel,
            [new("F:CuriousContraptions.Gpu.WorkshopSimulation._operation")] = AssemblyOwner.SimulationHost,
            [new("F:CuriousContraptions.MachineWorld._parts")] = AssemblyOwner.GodotPresenter
        };

    private static readonly MemberId AnimationFree = new("F:CuriousContraptions.Presentation.AnimationBatch._free");
    private static readonly FrozenSet<CallerId> AnimationFreeCallers = new HashSet<CallerId>
    {
        new("M:CuriousContraptions.Presentation.AnimationBatch.#ctor(System.Int32)"),
        new("M:CuriousContraptions.Presentation.AnimationBatch.RegisterSlot(CuriousContraptions.Presentation.AnimationBinding,CuriousContraptions.Presentation.AnimationBatch.Slot,CuriousContraptions.Presentation.AnimationValue,CuriousContraptions.Presentation.AnimationValue)~CuriousContraptions.Presentation.AnimationBatch.Handle"),
        new("M:CuriousContraptions.Presentation.AnimationBatch.Remove(CuriousContraptions.Presentation.IAnimationHandle)"),
        new("M:CuriousContraptions.Presentation.AnimationBatch.FillFree"),
        // Story 9R.5b (reviewed): the registry's own growth resizes the free stack and pushes the new slots; the Animation kernel
        // still owns the storage and no reference leaves AnimationBatch.
        new("M:CuriousContraptions.Presentation.AnimationBatch.EnsureCapacity(System.Int32)")
    }.ToFrozenSet();

    /// <summary>Refuses a policy that names a member the source no longer declares, and says which.</summary>
    public static void RequireDeclared(IEnumerable<MemberId> declared)
    {
        var missing = Expected.Keys.Except(declared).Select(member => member.Value).ToArray();
        if (missing.Length != 0)
            throw new InvalidDataException($"The ownership policy names members that the source does not declare: {string.Join(", ", missing)}.");
    }

    public static void Validate(StateMember member, OwnershipAssignment assignment)
    {
        if (Expected.TryGetValue(member.Id, out var owner) && assignment.Owner != owner)
            throw new InvalidDataException("Source-derived ownership policy rejects this otherwise valid placement.");
        if (member.Id != AnimationFree) return;
        if (member.Mutability != StorageMutability.ReferencedStorage)
            throw new InvalidDataException("Readonly animation free-list array still has mutable contents.");
        if (member.Uses.Any(site => !AnimationFreeCallers.Contains(site.Caller)))
            throw new InvalidDataException("Animation free-list storage has an unreviewed caller or reference recipient.");
    }
}
