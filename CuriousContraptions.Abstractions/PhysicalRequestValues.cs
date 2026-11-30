using System.Text.Json.Serialization;
using System.Collections.Frozen;
using System.Collections.Generic;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

public enum PhysicalRequestTargetKind : byte { None, Retention, FiniteWorkActuator }

internal static class PhysicalRequestIdentity
{
    private static readonly FrozenDictionary<PhysicalRequestTargetKind, (bool Retention, bool Actuator)> Shapes =
        new Dictionary<PhysicalRequestTargetKind, (bool Retention, bool Actuator)>
        {
            [PhysicalRequestTargetKind.Retention] = (true, false),
            [PhysicalRequestTargetKind.FiniteWorkActuator] = (false, true),
        }.ToFrozenDictionary();

    public static bool Admits(PhysicalRequestTargetKind kind, bool retention, bool actuator) =>
        Shapes.TryGetValue(kind, out var shape) && shape == (retention, actuator);
}

/// <summary>Exact local capability selection. Inactive identity lanes must be zero.</summary>
public readonly record struct LocalPhysicalRequestTarget(
    [property: JsonRequired] PhysicalRequestTargetKind Kind,
    [property: JsonRequired] LocalPrismaticRetentionId Retention,
    [property: JsonRequired] LocalFiniteWorkActuatorId Actuator)
{
    public bool IsValid => PhysicalRequestIdentity.Admits(Kind, Retention.Value != 0, Actuator.Value != 0);
    public static LocalPhysicalRequestTarget ForRetention(LocalPrismaticRetentionId id) => new(PhysicalRequestTargetKind.Retention, id, default);
    public static LocalPhysicalRequestTarget ForActuator(LocalFiniteWorkActuatorId id) => new(PhysicalRequestTargetKind.FiniteWorkActuator, default, id);
}

/// <summary>Resolved request target; kind and exact identity remain typed through routing and execution.</summary>
public readonly record struct PhysicalRequestTarget(PhysicalRequestTargetKind Kind, PrismaticRetentionId Retention, FiniteWorkActuatorId Actuator)
{
    public bool IsValid => PhysicalRequestIdentity.Admits(Kind, Retention.Value != 0, Actuator.Value != 0);
    public static PhysicalRequestTarget ForRetention(PrismaticRetentionId id) => new(PhysicalRequestTargetKind.Retention, id, default);
    public static PhysicalRequestTarget ForActuator(FiniteWorkActuatorId id) => new(PhysicalRequestTargetKind.FiniteWorkActuator, default, id);
}
