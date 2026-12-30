using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

internal sealed partial class LawScene
{
    private readonly List<AirflowSourceDeclaration> _airflowSources = [];
    private readonly List<AirflowReceiverDeclaration> _airflowTargets = [];
    private readonly List<RotaryAirflowCaptureDeclaration> _rotaryCaptures = [];

    public RotaryAirflowCaptureId RotaryCapture(GpuBodyId owner, GpuBodyId frame, RevoluteConstraintId coordinate,
        float response, float pitch = .4f, float cutIn = .05f, float maximumRate = 12,
        AirflowSample[]? samples = null, GpuColliderId[]? exclusions = null)
    {
        var id = new RotaryAirflowCaptureId(_next++);
        _rotaryCaptures.Add(new(id, owner, frame, coordinate,
            samples is null ? [new(Vector3.Zero, 1)] : [.. samples], exclusions is null ? [] : [.. exclusions],
            pitch, response, cutIn, maximumRate));
        return id;
    }

    public EnergyStoreId EnergyStore(GpuBodyId owner, float capacity, float initial, float chargePower = 0)
    {
        var id = new EnergyStoreId(_next++);
        _energyStores.Add(new(id, owner, new(capacity), new(initial), new(chargePower)));
        return id;
    }

    /// <summary>An airflow source on <paramref name="frame"/> along <paramref name="axis"/> (reach 5 m, outlet radius 0.05 m, the
    /// half-width of the nozzle boxes the scenes put it on, terminal radius 1 m), rated
    /// <paramref name="force"/> N at <paramref name="speed"/> m/s and <paramref name="power"/> W (force × speed when omitted).</summary>
    public AirflowSourceId Airflow(GpuBodyId frame, ContinuousWorkInput input, float force = 9, float speed = 12,
        float pressure = 1, bool enabled = true, Vector3? axis = null, float? power = null, params GpuColliderId[] exclusions)
    {
        var id = new AirflowSourceId(_next++);
        _airflowSources.Add(new(id, frame, frame, Vector3.Zero, axis ?? Vector3.UnitX, 5, .05f, 1, speed, force, power ?? force * speed,
            pressure, [ColliderOf(frame), .. exclusions], input, enabled));
        return id;
    }

    /// <summary>Gives airflow source <paramref name="id"/> an Enable latch on activation node <paramref name="enable"/>; the law
    /// harness refuses it (<see cref="SupplyRoutes.Compose"/>).</summary>
    public void Latch(AirflowSourceId id, ActivationNodeId enable)
    {
        var index = _airflowSources.FindIndex(source => source.Id == id);
        _airflowSources[index] = _airflowSources[index] with { Enable = enable };
    }

    /// <summary>A source of capacity <paramref name="energy"/> J rated <paramref name="power"/> W, holding
    /// <paramref name="initialFraction"/> of its capacity at admission (by default full).</summary>
    public ElectricalSourceDeclaration LimitedSource(GpuBodyId owner, float energy, float power, float initialFraction = 1f)
    {
        var source = Source(owner) with { Capacity = new(energy), MaximumPower = new(power), InitialFraction = initialFraction };
        _sources[^1] = source;
        return source;
    }

    /// <summary>An airflow source on <paramref name="frame"/> (as <see cref="Airflow"/>, rated <paramref name="power"/> W, force × speed
    /// when omitted, along <paramref name="axis"/>, +X when omitted) fed by <paramref name="supply"/> through a consumer node on the frame.</summary>
    public AirflowSourceId ElectricalAirflow(GpuBodyId frame, ElectricalSourceDeclaration supply, float force, float speed,
        float? power = null, Vector3? axis = null)
    {
        var consumer = new SupplyNodeId(_next++);
        var source = Airflow(frame, new(ContinuousWorkInputKind.Electrical, default, consumer, default, 0, true), force, speed,
            axis: axis, power: power);
        _supplyNodes.Add(new(consumer, frame, SupplyNodeKind.Consumer, ContinuousWork: [source]));
        var provider = _supplyNodes.Single(node => node.Source == supply.Id).Id;
        _supplyEdges.Add(new(provider, consumer, CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn));
        return source;
    }


    public void RevoluteSpring(RevoluteConstraintId coordinate, float stiffness)
    {
        var index = _revolutes.FindIndex(joint => joint.Id == coordinate);
        _revolutes[index] = _revolutes[index] with { Stiffness = stiffness };
    }


    public void ReverseResourceDeclarations()
    {
        _airflowSources.Reverse(); _airflowTargets.Reverse(); _rotaryCaptures.Reverse(); _sources.Reverse();
        _supplyNodes.Reverse(); _supplyEdges.Reverse(); _storageBindings.Reverse();
        _energyStores.Reverse(); _actuators.Reverse(); _chambers.Reverse();
    }

    public void AirflowTarget(GpuBodyId body, params AirflowSample[] samples) =>
        _airflowTargets.Add(new(new(_next++), body, ColliderOf(body), AirflowSampling.LocalPosition,
            samples.Length == 0 ? [new(Vector3.Zero, 1)] : [.. samples]));
}
