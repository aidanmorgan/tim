using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Bundle;

namespace CuriousContraptions.Gpu;

/// <summary>One declared run-time control of a part: its RunControl parameter and the one lane that parameter binds.</summary>
public readonly record struct DeclaredRunControl(CuriousContraptions.Abstractions.ParameterId Parameter, CuriousContraptions.Abstractions.RunControlLane Lane, LocalSupplyNodeId? SourceNode = null, CoordinateReference? Coordinate = null);

/// <summary>The immutable physical declarations baked into the process's element bundle.</summary>
public static class DeclaredPhysics
{
    private static ImmutableDictionary<PartId, BundleEntry>? _entries;
    private static string? _identity;
    private static readonly object Gate = new();

    public static IReadOnlyDictionary<PartId, BundleEntry> Entries => _entries ??
        throw new InvalidOperationException("The physical element bundle is not installed.");

    public static void Install(IBundleServices bundle, IReadOnlyList<BundleEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var errors = bundle.Validate(entries.Select(entry => new NamedEntry(entry.Metadata.Id, entry)).ToArray());
        if (errors.Count != 0) throw new ArgumentException(string.Join("; ", errors));
        var identity = bundle.WriteEntries(entries);
        var admitted = entries.ToImmutableDictionary(entry => new PartId(entry.Metadata.Id));
        lock (Gate)
        {
            if (_identity is not null && _identity != identity)
                throw new InvalidOperationException("A different physical element bundle is already installed.");
            _entries = admitted;
            _identity = identity;
        }
    }

    internal static IDisposable Scoped(IEnumerable<BundleEntry> additional)
    {
        ArgumentNullException.ThrowIfNull(additional);
        lock (Gate)
        {
            var previous = _entries;
            var builder = (_entries ?? ImmutableDictionary<PartId, BundleEntry>.Empty).ToBuilder();
            foreach (var entry in additional)
                builder[new PartId(entry.Metadata.Id)] = entry;
            _entries = builder.ToImmutable();
            return new Scope(previous);
        }
    }

    private sealed class Scope : IDisposable
    {
        private ImmutableDictionary<PartId, BundleEntry>? _previous;
        private bool _disposed;
        public Scope(ImmutableDictionary<PartId, BundleEntry>? previous) => _previous = previous;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (Gate)
            {
                _entries = _previous;
                _previous = null;
            }
        }
    }

    public static IReadOnlyDictionary<string, float> Parameters(IWorkshopInstance instance) =>
        ((WorkshopGenericInstance)instance).Parameters.ToBundleValues();

    public static IReadOnlyList<ExtractedCollider> Colliders(IBundleServices bundle, PartId part, IReadOnlyDictionary<string, float>? parameters = null) =>
        bundle.Colliders(Of(part), parameters).Select(ExtractedCollider.Admit).ToArray();

    public static bool Contains(PartId part) => _entries?.ContainsKey(part) == true;

    /// <summary>The part's declared run-time controls, in parameter order: each RunControl parameter with the one lane it binds.</summary>
    public static IReadOnlyList<DeclaredRunControl> RunControls(IBundleServices bundle, PartId part) => RunControls(bundle, Of(part));

    /// <summary>This declaration's run-time controls. The admitted bundle binds each RunControl parameter to exactly one lane.</summary>
    public static IReadOnlyList<DeclaredRunControl> RunControls(IBundleServices bundle, BundleEntry entry)
    {
        var controls = new List<DeclaredRunControl>();
        foreach (var parameter in entry.Metadata.Parameters)
        {
            if (parameter.RunEdit != ParameterRunEdit.RunControl) continue;
            var lanes = bundle.Lanes(entry, parameter.Key);
            if (lanes.Count != 1) continue;
            var lane = lanes[0];
            LocalSupplyNodeId? sourceNode = (entry.Electrical?.SupplyGraph?.Nodes ?? []).OfType<SupplySourceDescriptor>()
                .Where(source => source.Store.Enable.Value == parameter.Key).Select(source => (LocalSupplyNodeId?)source.Id).SingleOrDefault();
            CoordinateReference? coordinate = null;
            // Found from the declaration as the source node is: the binders counted exactly one lane for this parameter, so a hinge
            // drive targets it only when that lane is the hinge's.
            if (entry.Mechanical is { } mechanical)
            {
                for (var i = 0; i < mechanical.Hinges.Count; i++)
                {
                    if (mechanical.Hinges[i].Drive is { TargetSpeed: { Source: MechanicalValueSource.Parameter } target } && target.Parameter == parameter.Key)
                    {
                        coordinate = new CoordinateReference(CoordinateKind.Revolute, i);
                        break;
                    }
                }
            }
            controls.Add(new DeclaredRunControl(new(parameter.Key), lane, sourceNode, coordinate));
        }
        return controls;
    }
    /// <summary>Explicit package capability; collision geometry never determines capture eligibility.</summary>
    public static bool IsPayload(PartId part) => Of(part).Mechanical?.Payload == PayloadPolicy.CaptureTarget;

    public static BundleEntry Of(PartId part) =>
        _entries is { } entries && entries.TryGetValue(part, out var entry) ? entry
            : throw new InvalidOperationException($"No baked physics declaration exists for '{part}'.");
}
