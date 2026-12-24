using System;
using System.Text.Json.Serialization;
using System.Collections.Frozen;
using System.Collections.Generic;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

public enum PhysicalRequestTargetKind : byte { None, Retention, FiniteWorkActuator, GasOutlet }

/// <summary>The identity lanes of a request target.</summary>
[Flags]
internal enum PhysicalRequestLane : byte { None = 0, Retention = 1, Actuator = 2, GasStore = 4 }

internal static class PhysicalRequestIdentity
{
    private static readonly FrozenDictionary<PhysicalRequestTargetKind, PhysicalRequestLane> Shapes =
        new Dictionary<PhysicalRequestTargetKind, PhysicalRequestLane>
        {
            [PhysicalRequestTargetKind.Retention] = PhysicalRequestLane.Retention,
            [PhysicalRequestTargetKind.FiniteWorkActuator] = PhysicalRequestLane.Actuator,
            [PhysicalRequestTargetKind.GasOutlet] = PhysicalRequestLane.GasStore,
        }.ToFrozenDictionary();

    /// <summary>Whether exactly the lane of <paramref name="kind"/> carries an identity.</summary>
    public static bool Admits(PhysicalRequestTargetKind kind, bool retention, bool actuator, bool gasStore) =>
        Shapes.TryGetValue(kind, out var shape) && shape == ((retention ? PhysicalRequestLane.Retention : 0) |
            (actuator ? PhysicalRequestLane.Actuator : 0) | (gasStore ? PhysicalRequestLane.GasStore : 0));
}

/// <summary>Exact local capability selection. Inactive identity lanes must be zero.</summary>
public readonly record struct LocalPhysicalRequestTarget(
    [property: JsonRequired] PhysicalRequestTargetKind Kind,
    [property: JsonRequired] LocalPrismaticRetentionId Retention,
    [property: JsonRequired] LocalFiniteWorkActuatorId Actuator,
    [property: JsonRequired] LocalGasStoreId GasStore)
{
    public bool IsValid => PhysicalRequestIdentity.Admits(Kind, Retention.Value != 0, Actuator.Value != 0, GasStore.Value != 0);
    public static LocalPhysicalRequestTarget ForRetention(LocalPrismaticRetentionId id) => new(PhysicalRequestTargetKind.Retention, id, default, default);
    public static LocalPhysicalRequestTarget ForActuator(LocalFiniteWorkActuatorId id) => new(PhysicalRequestTargetKind.FiniteWorkActuator, default, id, default);
    public static LocalPhysicalRequestTarget ForGasOutlet(LocalGasStoreId id) => new(PhysicalRequestTargetKind.GasOutlet, default, default, id);
}

/// <summary>Resolved request target; kind and exact identity remain typed through routing and execution. A gas outlet is named by the
/// store it empties.</summary>
public readonly record struct PhysicalRequestTarget(PhysicalRequestTargetKind Kind, PrismaticRetentionId Retention, FiniteWorkActuatorId Actuator,
    GasStoreId GasStore)
{
    public bool IsValid => PhysicalRequestIdentity.Admits(Kind, Retention.Value != 0, Actuator.Value != 0, GasStore.Value != 0);
    public static PhysicalRequestTarget ForRetention(PrismaticRetentionId id) => new(PhysicalRequestTargetKind.Retention, id, default, default);
    public static PhysicalRequestTarget ForActuator(FiniteWorkActuatorId id) => new(PhysicalRequestTargetKind.FiniteWorkActuator, default, id, default);
    public static PhysicalRequestTarget ForGasOutlet(GasStoreId id) => new(PhysicalRequestTargetKind.GasOutlet, default, default, id);
}
