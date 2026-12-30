using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>What one frame draws: one <paramref name="Moment"/> of one world. The latches and levels are those of the tick that the picture
/// has reached; <paramref name="Following"/> is the tick after it and <paramref name="Part"/> the part of the way there, for a belt's wheel
/// angle and a rope's ends.</summary>
public readonly record struct WorkshopPresentationSample(SimulationEpoch World, PresentedBodySet Bodies, PhysicalTime Moment,
    PhysicsCaptureRead Captures = default, PhysicsActivationRead Activations = default, PhysicsTimerRead Timers = default,
    PhysicsIntegrityRead IntegrityObservers = default, PhysicsPresentationRead Presentation = default,
    PhysicsPresentationRead? Following = null, float Part = 0f);
