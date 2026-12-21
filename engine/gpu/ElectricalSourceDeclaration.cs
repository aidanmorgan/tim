using System;
using CuriousContraptions.Abstractions.Electrical;

namespace CuriousContraptions.Gpu;

/// <summary>Immutable direct electrical routes. Each storage input has one source; a source may fan out. Each standing draw (D5) has
/// one source and one consumer route. No source or route table has a fixed capacity (Story 9R.5b).</summary>
public sealed class ElectricalSupplyPlan : IElectricalSupplyPlan
{
    private readonly ElectricalSourceDeclaration[] _sources;
    private readonly ElectricalStorageBinding[] _bindings;
    private readonly StandingDrawBinding[] _standingDraws;
    public ReadOnlySpan<ElectricalSourceDeclaration> Sources => _sources;
    public ReadOnlySpan<ElectricalStorageBinding> Bindings => _bindings;
    public ReadOnlySpan<StandingDrawBinding> StandingDraws => _standingDraws;

    public ElectricalSupplyPlan(ReadOnlySpan<ElectricalSourceDeclaration> sources,
        ReadOnlySpan<ElectricalStorageBinding> bindings, ReadOnlySpan<StandingDrawBinding> standingDraws,
        ReadOnlySpan<RigidBodyDeclaration> bodies, ReadOnlySpan<EnergyStoreDeclaration> storages)
    {
        foreach (var store in storages) store.Validate();
        ValidateSources(sources, bodies);
        ValidateBindings(sources, bindings, storages);
        ValidateStandingDraws(sources, standingDraws);
        _sources = sources.ToArray();
        _bindings = bindings.ToArray();
        _standingDraws = standingDraws.ToArray();
    }

    private static void ValidateSources(ReadOnlySpan<ElectricalSourceDeclaration> sources, ReadOnlySpan<RigidBodyDeclaration> bodies)
    {
        for (var i = 0; i < sources.Length; i++)
        {
            var source = sources[i];
            source.Validate();
            var ownsBody = false;
            foreach (var body in bodies) if (body.Id == source.Owner) ownsBody = true;
            if (!ownsBody || (i > 0 && sources[i - 1].Id.Value >= source.Id.Value))
                throw new ArgumentException("Electrical source requires an owned body and ordered unique identity.");
        }
    }

    private static bool HasSource(ReadOnlySpan<ElectricalSourceDeclaration> sources, ElectricalSourceId id)
    {
        foreach (var source in sources) if (source.Id == id) return true;
        return false;
    }

    private static void ValidateBindings(ReadOnlySpan<ElectricalSourceDeclaration> sources, ReadOnlySpan<ElectricalStorageBinding> bindings,
        ReadOnlySpan<EnergyStoreDeclaration> storages)
    {
        for (var i = 0; i < bindings.Length; i++)
        {
            var binding = bindings[i];
            var storageFound = false;
            foreach (var storage in storages) if (storage.Id == binding.Storage) storageFound = true;
            if (!HasSource(sources, binding.Source) || !storageFound || binding.Route.Value == 0)
                throw new ArgumentException("Electrical route names a foreign source or storage.");
            for (var j = 0; j < i; j++)
                if (bindings[j].Storage == binding.Storage)
                    throw new ArgumentException("A storage input already has an electrical supplier.");
        }
    }

    private static void ValidateStandingDraws(ReadOnlySpan<ElectricalSourceDeclaration> sources, ReadOnlySpan<StandingDrawBinding> standingDraws)
    {
        for (var i = 0; i < standingDraws.Length; i++)
        {
            var draw = standingDraws[i];
            draw.Validate();
            if (!HasSource(sources, draw.Source)) throw new ArgumentException("A standing draw names a foreign source.");
            if (i > 0 && (standingDraws[i - 1].Source.Value, standingDraws[i - 1].Route.Value).CompareTo((draw.Source.Value, draw.Route.Value)) >= 0)
                throw new ArgumentException("Standing draws require ordered unique routes.");
            for (var j = 0; j < i; j++)
                if (standingDraws[j].Route == draw.Route)
                    throw new ArgumentException("A standing draw already has an electrical supplier.");
        }
    }
}
