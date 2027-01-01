using System;
using System.Collections.Generic;
using System.Collections.Frozen;
using System.Buffers.Binary;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private readonly HashSet<PhysicalRequestTarget> _requestTargets = new(4);

    private delegate bool RequestExists(WorkshopPhysicsEngine engine, PhysicalRequestTarget target,
        ReadOnlySpan<byte> world, PhysicsWorldLayout layout);

    private delegate void RequestEffect(WorkshopPhysicsEngine engine, PhysicalRequestTarget target,
        Span<byte> world, PhysicsWorldLayout layout);

    /// <summary>A request target's route: whether its target exists, and its effect before the tick's substeps, if any. A
    /// <c>FiniteWorkActuator</c> request has none: the tick's first substep admits it at the head of L2S (<see cref="AdmitFiniteWork"/>).</summary>
    private readonly record struct RequestRoute(RequestExists Exists, RequestEffect? BeforeSolve);

    private static readonly FrozenDictionary<PhysicalRequestTargetKind, RequestRoute> RequestRoutes =
        new Dictionary<PhysicalRequestTargetKind, RequestRoute>
        {
            [PhysicalRequestTargetKind.Retention] = new(
                static (engine, target, _, _) => engine.HasRetention(target.Retention),
                static (engine, target, _, _) => engine.ReleaseRetention(target.Retention)),
            [PhysicalRequestTargetKind.FiniteWorkActuator] = new(
                static (_, target, world, layout) => FiniteWorkSlot(world, layout, target.Actuator) >= 0,
                null),
            [PhysicalRequestTargetKind.GasOutlet] = new(
                static (_, target, world, layout) => GasStoreSlot(world, layout, target.GasStore) >= 0,
                static (_, target, world, layout) => WriteU32(world, layout.GasStoreOffset(GasStoreSlot(world, layout, target.GasStore)) +
                    PhysicsGpuAbi.GasOutletOffset, (uint)GasOutletPhase.Open)),
        }.ToFrozenDictionary();

    private void PreparePhysicalRequests(PhysicsTickInputs inputs, Span<byte> world, PhysicsWorldLayout layout)
    {
        if (inputs.PhysicalRequests is null) throw new ArgumentException("Missing physical request collection.");
        _requestTargets.Clear();
        foreach (var request in inputs.PhysicalRequests)
        {
            request.Occurrence.Validate();
            if (!request.Target.IsValid || !ClosedSet.IsDefined(request.Operation) || !_requestTargets.Add(request.Target))
                throw new ArgumentException("Invalid or duplicate physical request.");
            if (!RequestRoutes.TryGetValue(request.Target.Kind, out var route) || !route.Exists(this, request.Target, world, layout))
                throw new ArgumentException("Unknown physical request target.");
        }
        foreach (var request in inputs.PhysicalRequests)
            RequestRoutes[request.Target.Kind].BeforeSolve?.Invoke(this, request.Target, world, layout);
        CollectFiniteWorkRequests(world, layout, inputs);
    }

    private void ReleaseRetention(PrismaticRetentionId id)
    {
        foreach (var transmission in _transmissions)
            if (transmission.Retention?.Id == id) transmission.Retention.Request();
    }

    private bool HasRetention(PrismaticRetentionId id)
    {
        foreach (var transmission in _transmissions)
            if (transmission.Retention?.Id == id) return true;
        return false;
    }

    private static int GasStoreSlot(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, GasStoreId id)
    {
        for (var index = 0; index < layout.GasStores; index++)
            if (BinaryPrimitives.ReadUInt64LittleEndian(world[layout.GasStoreOffset(index)..]) == id.Value) return index;
        return -1;
    }

    private static int FiniteWorkSlot(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, FiniteWorkActuatorId id)
    {
        for (var index = 0; index < layout.FiniteWorkActuators; index++)
            if (BinaryPrimitives.ReadUInt64LittleEndian(world[layout.FiniteWorkActuatorOffset(index)..]) == id.Value) return index;
        return -1;
    }
}
