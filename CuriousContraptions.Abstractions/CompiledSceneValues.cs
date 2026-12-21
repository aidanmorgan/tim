using CuriousContraptions.Abstractions.Signal;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

public readonly record struct CompiledSceneId(ulong Value);

/// <summary>The compiled supply socket a presentation binding reads: a terminal of its logic node and, for an
/// <see cref="CuriousContraptions.Abstractions.Electrical.SupplyTerminal.Input"/>, that input's position in the node's declared inputs
/// (0 on every other terminal).</summary>
public readonly record struct CompiledSupplySocket(CuriousContraptions.Abstractions.Electrical.SupplyTerminal Terminal, int Input);

public readonly record struct CompiledPresentationBinding(PresentationProperty Property, PresentationDriver Driver, PresentationValueMapping Mapping,
    float From, float To, PresentationCurve Curve, float Duration, PresentationOverlap Overlap, float Threshold,
    float Response, CompiledSupplySocket? Socket,
    SimulationEventKind Event, PresentationEventMagnitude EventMagnitude, PresentationStateValues? StateValues = null,
    PresentationFourStateValues? FourStateValues = null, PrismaticPhaseValues? PrismaticValues = null,
    PresentationFiniteWorkValues? FiniteWorkValues = null, AnimationPeakPhase? ImpulsePeak = null,
    AnimationImpulseVisibility? ImpulseVisibility = null, AnimationImpulseTiming? ImpulseTiming = null);
public readonly record struct CompiledPresentationTrack(AnimationTargetId Target, GpuBodyId Owner, int Binding,
    CompiledPresentationBinding Declaration, ActivationNodeDeclaration Activation, float SourceCapacity,
    SupplyConsumer? Actuator = null, RopeGuideId Guide = default, ElectricalSourceId Source = default,
    SupplyNodeId SupplyNode = default, MechanicalTransmissionId Transmission = default, PrismaticRetentionId Retention = default, FiniteWorkActuatorId FiniteWork = default, EnergyStoreId Store = default,
    GpuColliderId GasShape = default, IntegrityObservationId Integrity = default, AirflowSourceId Airflow = default);
