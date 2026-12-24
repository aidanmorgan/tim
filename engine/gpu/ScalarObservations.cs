using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>The rows of one candidate world that a threshold may observe, with the declarations that give their limits.
/// <see cref="StandingDraws"/> holds one row per declared binding, in binding order.</summary>
public readonly record struct ObservedWorld(IPhysicsSceneDeclaration Scene, PhysicsPresentationRead Presentation,
    PhysicsElectricalRead Electrical, PhysicsEnergyStoreRead EnergyStores, PhysicsGasRead GasStores, StandingDrawRead[] StandingDraws,
    DurationSeconds Tick);

/// <summary>The scalar observation table: one row per <see cref="ScalarObservationKind"/>, giving the body that holds an observed row and
/// the row's value in one world. Scene admission and the tick read it; a threshold node knows neither the kinds nor their rows.</summary>
public static class ScalarObservations
{
    private sealed record Route(Func<IPhysicsSceneDeclaration, ulong, GpuBodyId?> Holder, Func<ObservedWorld, ulong, float?> Value);

    // Read every tick by each threshold, so the rows are stored densely.
    private static readonly DenseRoutes<ScalarObservationKind, Route> Routes = new(new Dictionary<ScalarObservationKind, Route>
    {
        [ScalarObservationKind.ContactLoad] = new(static (scene, id) => Holder(scene.ContactLoadSensors, id, static row => row.Id.Value, static row => row.Frame),
            static (world, id) => LoadMass(world.Presentation.Loads, new(id))),
        [ScalarObservationKind.PrismaticTravel] = Slider(static drive => drive.Coordinate),
        [ScalarObservationKind.PrismaticFromLower] = Slider(static drive => drive.Coordinate - drive.Lower),
        [ScalarObservationKind.PrismaticFromUpper] = Slider(static drive => drive.Upper - drive.Coordinate),
        [ScalarObservationKind.RevoluteAngle] = new(static (scene, id) => Holder(scene.Revolutes, id, static row => row.Id.Value, static row => row.BodyB),
            static (world, id) => Drive(world.Presentation.Actuators, SupplyConsumer.Revolute(new(id)))?.Coordinate),
        [ScalarObservationKind.GasPressure] = new(static (scene, id) => Holder(scene.GasStores, id, static row => row.Id.Value, static row => row.Body), GasPressure),
        [ScalarObservationKind.StoreFraction] = new(static (scene, id) => Holder(scene.EnergyStores, id, static row => row.Id.Value, static row => row.Owner), StoreFraction),
        [ScalarObservationKind.SourceFraction] = new(
            static (scene, id) => Holder(scene.Electrical.Sources, id, static row => ElectricalSourcePayments.Of(row.Payment).HoldsBalance ? row.Id.Value : 0, static row => row.Owner),
            SourceFraction),
        [ScalarObservationKind.ConsumerGrant] = new(
            static (scene, id) => Holder(scene.SupplyGraph.Nodes, id, static row => row.StandingDraw.Value > 0f ? row.Id.Value : 0, static row => row.Owner),
            static (world, id) => ConsumerGrant(world, new(id))),
    });

    /// <summary>The body that holds the observed row; none when the scene declares no such row.</summary>
    public static GpuBodyId? Holder(IPhysicsSceneDeclaration scene, ScalarObservation observation) =>
        observation.IsValid && Routes.TryGet(observation.Kind, out var route) ? route.Holder(scene, observation.Target) : null;

    /// <summary>The value of each threshold's scalar in one world, in node order.</summary>
    public static ObservationRead[] Read(ReadOnlySpan<ActivationNodeDeclaration> nodes, in ObservedWorld world)
    {
        var count = 0;
        foreach (var node in nodes) if (node.Threshold.HasValue) count++;
        if (count == 0) return [];
        var reads = new ObservationRead[count];
        var next = 0;
        foreach (var node in nodes)
            if (node.Threshold is { } threshold)
                reads[next++] = new(node.Id, Routes.TryGet(threshold.Observation.Kind, out var route) &&
                    route.Value(world, threshold.Observation.Target) is { } value
                    ? value : throw new ArgumentException("A threshold observes no row of its world."));
        return reads;
    }

    private static Route Slider(Func<ActuatorDriveRead, float> measure) => new(
        static (scene, id) => Holder(scene.Prismatics, id, static row => row.Id.Value, static row => row.BodyB),
        (world, id) => Drive(world.Presentation.Actuators, SupplyConsumer.Prismatic(new(id))) is { } drive ? measure(drive) : null);

    private static GpuBodyId? Holder<TRow>(ReadOnlySpan<TRow> rows, ulong id, Func<TRow, ulong> identity, Func<TRow, GpuBodyId> holder)
    {
        foreach (var row in rows) if (identity(row) == id) return holder(row);
        return null;
    }

    private static ActuatorDriveRead? Drive(ReadOnlySpan<ActuatorDriveRead> drives, SupplyConsumer joint)
    {
        foreach (var drive in drives) if (drive.Drive == joint) return drive;
        return null;
    }

    private static float? LoadMass(ReadOnlySpan<ContactLoadSensorRead> loads, GpuContactLoadSensorId id)
    {
        foreach (var load in loads) if (load.Sensor == id) return load.MeasuredMass;
        return null;
    }

    /// <summary>A charged envelope stands at its boundary pressure plus its declared gauge pressure; an empty one at the boundary's.</summary>
    private static float? GasPressure(ObservedWorld world, ulong id)
    {
        foreach (var store in world.Scene.GasStores)
            if (store.Id.Value == id)
                return world.GasStores.TryGet(store.Id, out var gas)
                    ? store.BoundaryPressure + (gas.State.Phase == GasInventoryPhase.Charged ? store.GaugePressure : 0f) : null;
        return null;
    }

    private static float? StoreFraction(ObservedWorld world, ulong id)
    {
        foreach (var store in world.Scene.EnergyStores)
            if (store.Id.Value == id)
                for (var i = 0; i < world.EnergyStores.Count; i++)
                    if (world.EnergyStores[i].Id == store.Id) return Fraction(world.EnergyStores[i].Energy, store.Capacity);
        return null;
    }

    /// <summary>A store of no capacity is inert and never holds charge, so it reads empty.</summary>
    private static float Fraction(Joules balance, Joules capacity) => capacity.Value > 0f ? balance.Value / capacity.Value : 0f;

    /// <summary>The power a standing draw was granted: its rated power times the share of its tick's request that was granted. The request
    /// is formed as the supply step forms it, so a draw granted in full reads exactly its rating. A draw that no source reaches has no binding
    /// and is granted nothing.</summary>
    private static float? ConsumerGrant(ObservedWorld world, SupplyNodeId consumer)
    {
        var draws = world.Scene.Electrical.StandingDraws;
        for (var i = 0; i < draws.Length; i++)
        {
            if (draws[i].Route != consumer) continue;
            var draw = world.StandingDraws[i];
            return draw.Power.Value * (draw.Debit.Value / (draw.Power.Value * world.Tick.Value));
        }
        return 0f;
    }

    private static float? SourceFraction(ObservedWorld world, ulong id)
    {
        for (var i = 0; i < world.Electrical.Count; i++)
            if (world.Electrical[i].Id.Value == id) return Fraction(world.Electrical[i].Remaining, world.Electrical[i].Capacity);
        return null;
    }
}
