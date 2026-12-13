using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Bundle;

/// <summary>An energy store's bundle checks: its identity, owner and selection, and that each amount is bound in its unit. The
/// amounts' values (capacity, initial energy and charge power) have one rule, the admission-time refusal
/// (<see cref="EnergyStoreDeclaration.Validate"/>, typed for capacity), checked where the declaration is admitted and never compared
/// here.</summary>
internal static class EnergyStoreValidation
{
    public static IEnumerable<BundleError> Validate(BundleEntry entry)
    {
        if (entry.Mechanical is not { } mechanical) yield break;
        var path = entry.Metadata.Id + ".EnergyStores";
        if (mechanical.EnergyStores is null)
        {
            yield return new(BundleErrorCode.DeclarationCount, path);
            yield break;
        }
        var identities = new HashSet<LocalEnergyStoreId>();
        foreach (var store in mechanical.EnergyStores)
        {
            if (store.Id.Value == 0 || !identities.Add(store.Id))
                yield return new(BundleErrorCode.DuplicateId, path);
            if (store.Owner.Value < 0 || store.Owner.Value >= entry.Footprint.Bodies)
                yield return new(BundleErrorCode.UnresolvedReference, path + ".Owner");
            if (!ValidSelection(entry, store))
                yield return new(BundleErrorCode.UnresolvedReference, path + ".Selection");
            if (!AmountsBound(store, entry.Metadata.Parameters))
                yield return new(BundleErrorCode.UnresolvedReference, path + ".Amounts");
        }
    }

    private static bool ValidSelection(BundleEntry entry, EnergyStoreDescriptor store)
    {
        if (store.Selection is not { } selection) return true;
        try { _ = ChoiceDomain.Parameter(entry, selection); }
        catch (ArgumentException) { return false; }
        var mechanical = entry.Mechanical!;
        // These consumers have no selection predicate and therefore cannot refer to an absent store.
        if (mechanical.ContactWorks.Any(work => work.Store == store.Id) ||
            mechanical.FiniteWorkActuators?.Any(work => work.Store == store.Id) == true ||
            (entry.Electrical?.SupplyGraph?.Nodes.OfType<CuriousContraptions.Abstractions.Electrical.SupplyConsumerDescriptor>()
                .Any(node => node.Targets.OfType<CuriousContraptions.Abstractions.Electrical.SupplyEnergyStoreTarget>()
                    .Any(target => target.Store == store.Id)) ?? false)) return false;
        return mechanical.AirflowSources.SelectMany(source => source.Inputs).OfType<StoredAirflowInput>()
            .Where(input => input.Store == store.Id).All(input => input.Selection == selection);
    }

    /// <summary>Whether each amount names a constant or one real parameter of its unit: joules for an energy, kilograms and metres per
    /// second for a launch balance's mass and speed, watts for the charge power. Admission evaluates the values and never their
    /// units.</summary>
    private static bool AmountsBound(EnergyStoreDescriptor store, IReadOnlyList<ParameterDescriptor> parameters) =>
        Bound(store.Capacity, parameters) && Bound(store.InitialEnergy, parameters) &&
        MechanicalValueDomain.TryRange(store.MaximumChargePower, parameters, ParameterUnit.Watt, out _, out _);

    private static bool Bound(EnergyExpression expression, IReadOnlyList<ParameterDescriptor> parameters) => expression.Kind switch
    {
        EnergyExpressionKind.Direct => expression.Speed == MechanicalValue.Fixed(0f) &&
            MechanicalValueDomain.TryRange(expression.Value, parameters, ParameterUnit.Joule, out _, out _),
        EnergyExpressionKind.Launch =>
            MechanicalValueDomain.TryRange(expression.Value, parameters, ParameterUnit.Kilogram, out _, out _) &&
            MechanicalValueDomain.TryRange(expression.Speed, parameters, ParameterUnit.MetrePerSecond, out _, out _),
        _ => false
    };
}
