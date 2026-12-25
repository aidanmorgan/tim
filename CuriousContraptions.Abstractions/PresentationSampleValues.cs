using CuriousContraptions.Abstractions;
using System;

namespace CuriousContraptions.Gpu;

public enum PresentationBoundary { Continuous, Seed, Run, Completed }
public enum PresentationQuality { AwaitingHistory, Interpolated, ClockInvalid, Stale, Terminal, Faulted, Retired }
public readonly record struct PresentationSimulationTime(PhysicalTime Time);
/// <summary>What one frame draws. <c>Following</c> is the later one of the two ticks around the drawn moment and <c>Part</c> the part of the
/// way to it: a belt's wheel angle lies between the two.</summary>
public readonly record struct WorkshopPresentationSample(PresentedBodySet Bodies, MonotonicNanoseconds? DisplayWall,
    PresentationSimulationTime SimulationTime, PresentationQuality Quality, WorkshopPresentationEvidence Evidence = default, PhysicsCaptureRead Captures = default, WorkshopClockStamp? FeedbackCapture = null, PhysicsActivationRead Activations = default, PhysicsTimerRead Timers = default, PhysicsIntegrityRead IntegrityObservers = default, PhysicsPresentationRead Presentation = default,
    PhysicsPresentationRead? Following = null, float Part = 0f);
public readonly record struct PresentationEndpoint(SimulationTick Tick, WorkshopClockStamp Capture, MappedCapture? Mapped);
public readonly record struct WorkshopPresentationEvidence(MonotonicNanoseconds SelectedAt, ulong ClockEpoch, ulong DisplayEpoch,
    SimulationEpoch WorldEpoch, PresentationEndpoint? Latest, PresentationEndpoint? Before, PresentationEndpoint? After);
