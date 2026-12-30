using System;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Abstractions;

/// <summary>Why admission refuses a declaration value the row kernel cannot carry (story ENGINE-ROW-KERNEL). A closed set: each
/// member names one admission rule of the design text, so a test and a caller compare the reason itself, never its message.</summary>
public enum AdmissionRefusal : byte
{
    /// <summary>A shaft-paid airflow source with positive force and power whose coordinate input declares no shaft torque rating
    /// τ_max or no shaft power rating P_shaft: its shaft-paid row would be bounded at zero and the jet could never be paid
    /// (Multi-Domain §4, Airflow source).</summary>
    ShaftRatingsMissing = 1,

    /// <summary>A <c>ContactWork</c> or <c>FiniteWorkActuator</c> <c>TargetSpeed</c> below 0 (Multi-Domain §1, the TargetSpeed rule;
    /// 0 itself is admitted and acts as off).</summary>
    NegativeTargetSpeed = 20,

    /// <summary>A <c>ContactWork</c> or <c>FiniteWorkActuator</c> <c>TargetSpeed</c> above the 64 m/s linear speed clamp (Multi-Domain
    /// §1, the TargetSpeed rule; Physics Core §7, Max Speeds): a release would be paid for speed the clamp removes.</summary>
    TargetSpeedAboveClamp = 21,

    /// <summary>A non-finite <c>ContactWork</c> or <c>FiniteWorkActuator</c> <c>TargetSpeed</c> (Multi-Domain §1, the TargetSpeed
    /// rule), refused and never clamped.</summary>
    NonFiniteTargetSpeed = 22,

    /// <summary>A rotary capture response g at or below 0 (Multi-Domain §4, rotary capture: g is an open bound, g &gt; 0), refused and
    /// never clamped into it.</summary>
    NonPositiveCaptureResponse = 23,

    /// <summary>A non-finite rotary capture response g (Multi-Domain §4, rotary capture), refused and never clamped.</summary>
    NonFiniteCaptureResponse = 24,

    /// <summary>An energy store capacity below 0 (Multi-Domain §1, conservative settlement; capacity 0 is admitted and inert).</summary>
    NegativeStoreCapacity = 25,

    /// <summary>A non-finite energy store capacity (Multi-Domain §1, conservative settlement), refused and never clamped.</summary>
    NonFiniteStoreCapacity = 26,

    /// <summary>A collider radius below its kind's floor: a sphere radius below 1/32 m, a cylinder's radius or a tube's or frustum's
    /// outer radius below 1/16 m, or a torus centreline radius below 1/16 m (Physics Core §3.1, Thinnest Admitted Solid: each kind's
    /// own range).</summary>
    ColliderRadiusBelowKindFloor = 40,

    /// <summary>A collider bore radius below its kind's floor: a tube's bore, or a frustum's bore at either end, below 1/64 m, or a
    /// hollow torus tube's bore below 1/256 m (Physics Core §3.1, Thinnest Admitted Solid).</summary>
    ColliderBoreBelowKindFloor = 41,

    /// <summary>A box, cylinder or clipped-extrusion half-extent, a tube or frustum half-height, or a solid torus tube radius below the
    /// half-extent floor <c>ColliderDeclaration.MinimumHalfExtent</c>, 1/512 m (Physics Core §3.1, Thinnest Admitted Solid).</summary>
    ColliderHalfExtentBelowFloor = 42,

    /// <summary>A tube, frustum or hollow-torus wall thinner than the wall floor <c>ColliderDeclaration.MinimumWall</c>, 1/256 m
    /// (Physics Core §3.1, Thinnest Admitted Solid).</summary>
    ColliderWallBelowFloor = 43,

    /// <summary>A partial torus whose sweep is below the sweep floor <c>ColliderDeclaration.MinimumSweep</c>, 1/1024 rad (Physics Core
    /// §3.1, Thinnest Admitted Solid).</summary>
    ColliderSweepBelowFloor = 44,

    /// <summary>A partial torus whose inner arc (R − r_o)·θ is shorter than the wall floor, 1/256 m (Physics Core §3.1, Thinnest
    /// Admitted Solid).</summary>
    ColliderInnerArcBelowFloor = 45,

    /// <summary>A clipped extrusion whose remaining thickness over its coordinate travel falls below the wall floor, 1/256 m (Physics
    /// Core §3.1, Thinnest Admitted Solid).</summary>
    ExtrusionRemainingThicknessBelowFloor = 46,

    /// <summary>A frustum whose end radii are equal, a tube without a taper (Physics Core §3.1, the hollow kinds: a frustum's two end
    /// radii differ), and a parameter-driven frustum whose taper r_0 − r_1 reaches zero anywhere in its parameters' declared ranges.</summary>
    FrustumWithoutTaper = 47,

    /// <summary>A non-finite revolute drive maximum speed v_max (Multi-Domain §1, drive request: v_max sizes the drive's request
    /// T_max·(v_max + ε_v)), refused and never clamped.</summary>
    NonFiniteDriveMaxSpeed = 48,

    /// <summary>A revolute drive maximum speed at or below 0 (Multi-Domain §1, drive request): the drive would request no supply.</summary>
    NonPositiveDriveMaxSpeed = 49,

    /// <summary>A revolute drive maximum speed above the 128 rad/s angular speed clamp (Physics Core §7, Max Speeds): a request paid
    /// for spin the clamp removes.</summary>
    DriveMaxSpeedAboveClamp = 50,

    /// <summary>A revolute drive maximum speed below the drive's |target speed| (Multi-Domain §1, drive request): a rating that cannot
    /// pay for the speed the drive is told to reach.</summary>
    DriveMaxSpeedBelowTarget = 51,

    /// <summary>A shaft torque rating τ_max below 0 on an airflow source's work input (Multi-Domain §4, Airflow source).</summary>
    NegativeShaftTorque = 52,

    /// <summary>A non-finite shaft torque rating τ_max on an airflow source's work input (Multi-Domain §4, Airflow source), refused and
    /// never clamped.</summary>
    NonFiniteShaftTorque = 53,

    /// <summary>A shaft power rating P_shaft below 0 on an airflow source's work input (Multi-Domain §4, Airflow source).</summary>
    NegativeShaftPower = 54,

    /// <summary>A non-finite shaft power rating P_shaft on an airflow source's work input (Multi-Domain §4, Airflow source), refused and
    /// never clamped.</summary>
    NonFiniteShaftPower = 55,

    /// <summary>A declared spring or damper (a prismatic's or revolute's stiffness k and damping c) whose compliant row mass h·(h·k + c)
    /// is not finite and positive (Physics Core §5.5, <c>Declared(k, c, vTarget)</c>): it overflows or underflows f32 and the kernel
    /// would divide by it, so it is refused; zero k and c declare no row.</summary>
    CompliantMassNotFinitePositive = 56,

    /// <summary>Two colliders that start interpenetrating by more than the 0.1 mm placement tolerance, where both bodies are dynamic or
    /// one is dynamic and the other a static hollow fixture (Scene Graph &amp; Compilation §1, Building Edits &amp; Initial Overlap
    /// Rejection; Hollow SDF §1, Scratch &amp; Placement Guard): the solver would push them apart at Run start and fling what they touch.
    /// Exempt are exactly the pairs the engine never collides (one body, a disabled collider, the two bodies of a joint whose connected
    /// collision is disabled) and the two bodies of a declared revolute or prismatic within one part, both resolving to the same
    /// <c>Owner</c> root (a constrained mechanism child and the body its declared joint attaches it to within its own part).</summary>
    InitialInterpenetration = 57,

    /// <summary>An energy store initial energy below 0 (Multi-Domain §1, conservative settlement), refused and never clamped.</summary>
    NegativeStoreInitialEnergy = 27,

    /// <summary>A non-finite energy store initial energy (Multi-Domain §1, conservative settlement), refused and never clamped.</summary>
    NonFiniteStoreInitialEnergy = 28,

    /// <summary>An energy store initial energy above its capacity (Multi-Domain §1, conservative settlement): a store cannot start
    /// holding more than it can hold, and is refused, never clamped to its capacity.</summary>
    StoreInitialEnergyAboveCapacity = 29,

    /// <summary>A <c>ContactWork</c> with no store whose <c>TargetSpeed</c> can exceed 0 (Multi-Domain §1, contact work: a store-less
    /// work is the repeating qualified hit, which pays nothing and so can release no speed).</summary>
    StorelessWorkWithTargetSpeed = 30,

    /// <summary>A collider stress concentration below 1 (Sensors §3, integrity measure: it scales the impulse a collider delivers and
    /// never weakens it), refused and never clamped.</summary>
    StressConcentrationBelowOne = 31,

    /// <summary>A non-finite collider stress concentration (Sensors §3, integrity measure), refused and never clamped.</summary>
    NonFiniteStressConcentration = 32,

    /// <summary>A touch row's gap tolerance below 0, above 1/256 m or non-finite (Sensors §3, begin and end touch).</summary>
    TouchToleranceOutsideRange = 33,

    /// <summary>A contact row whose owner form names an empty collider set (Sensors §3): it would observe nothing.</summary>
    EmptyContactColliderSet = 34,

    /// <summary>A contact row naming a collider that is not its owner body's (Sensors §3: a row observes only its owner's colliders).</summary>
    ContactColliderOutsideOwner = 35,

    /// <summary>An integrity observer whose repeat is not a defined <c>IntegrityRepeat</c> (Sensors §3): whether it publishes once or
    /// for every strike would be unknown.</summary>
    UndefinedIntegrityRepeat = 36,

    /// <summary>A residence sensor whose occupancy is not a defined <c>ResidenceOccupancy</c> (Sensors §3): whether a body occupies
    /// its volume by shape or by centre would be unknown.</summary>
    UndefinedResidenceOccupancy = 58,

    /// <summary>A capture speed limit below 1.125 m/s (Sensors §3, capture admission): a solver hop the envelope allows could lift a
    /// body resting in the volume over its limit, so it would never qualify or would lose its dwell.</summary>
    CaptureSpeedLimitBelowFloor = 59,

    /// <summary>A capture margin below 1/64 m (Sensors §3, capture admission): it would not cover the Launch rise and Creep bounds,
    /// so a resting body could hop out of the volume's mouth.</summary>
    CaptureMarginBelowFloor = 60,

    /// <summary>A residence sensor whose frame is its own named target (Sensors §3): a body never resides in a volume it carries, so
    /// the sensor could never qualify.</summary>
    ResidenceFrameIsTarget = 61,

    /// <summary>A passage minimum crossing speed below 0 or above the 64 m/s linear speed clamp (Sensors §3, passage): no crossing
    /// could reach a minimum above the clamp, and a negative minimum has no meaning.</summary>
    PassageMinimumSpeedOutsideRange = 62,

    /// <summary>A non-finite passage minimum crossing speed (Sensors §3, passage), refused and never clamped.</summary>
    NonFinitePassageMinimumSpeed = 63,

    /// <summary>A Captured goal on an owner that declares more than one residence sensor (ENGINE-CAPABILITY-INSTANCES D11): the goal
    /// names no sensor, so which one must capture would be unknown.</summary>
    AmbiguousCaptureSensor = 64,

    /// <summary>A Captured goal whose owner's one residence sensor rides another of the owner's bodies (Sensors §3, Capture Target
    /// Selection): the goal can be satisfied only when the sensor's frame body is the goal's target, so it would never be solved.</summary>
    CaptureFrameIsNotGoalTarget = 65,

    /// <summary>A shaft-paid supply source whose maximum braking torque τ_max is not finite and positive (ENGINE-SUPPLY-SHAFT-SOURCE
    /// S5): its brake could not absorb the work it delivers.</summary>
    ShaftSourceTorqueOutsideRange = 66,

    /// <summary>A shaft-paid supply source whose cut-in speed is not positive or lies above the 128 rad/s angular speed clamp (S5): no
    /// turning shaft could reach it, or a shaft at rest would supply.</summary>
    ShaftSourceCutInOutsideRange = 67,

    /// <summary>A shaft-paid supply source whose efficiency η lies outside (0, 1] (S5): it would deliver more than its shaft gave up,
    /// or nothing.</summary>
    ShaftSourceEfficiencyOutsideRange = 68,

    /// <summary>A level whose declared Run length is not a finite number.</summary>
    NonFiniteRunLength = 69,

    /// <summary>A level whose declared Run length is absent, not above zero, or longer than the longest admitted Run.</summary>
    RunLengthOutsideRange = 70,

    /// <summary>A goal that must hold for at least the level's whole Run: the Run ends first, so it would never be solved.</summary>
    GoalHoldNotShorterThanRun = 71,

    /// <summary>A threshold node that names no defined observation (Sensors §2, Threshold Node).</summary>
    UndefinedThresholdObservation = 72,

    /// <summary>A threshold node whose sense or crossing polarity is not a defined member (Sensors §2, Threshold Node).</summary>
    UndefinedThresholdRule = 73,

    /// <summary>A threshold node with a non-finite level, an off level past its on level, or a re-arm level past its off level (Sensors
    /// §2, Threshold Node): one value could both assert and release it.</summary>
    ThresholdLevelsOutOfOrder = 74,

    /// <summary>A threshold over a contact load whose release hold is shorter than 0.1 s, the game-grade envelope's Launch window
    /// (Sensors §2, Threshold Node): a resting body's hop would release its load.</summary>
    ContactLoadReleaseBelowFloor = 75,

    /// <summary>A threshold hold that is unreadable, negative or longer than the longest admitted Run: no Run could ever complete it.</summary>
    ThresholdHoldOutsideRange = 76,

    /// <summary>A shape-overlap residence sensor and a body it can count whose surfaces are both too large for one region question
    /// (Physics Core §3.3): the sensor could miss a real overlap, and no one would see why.</summary>
    ResidenceRegionTooLarge = 77,
}

/// <summary>Admission's typed refusal: the declaration is refused before any state changes, with its <see cref="AdmissionRefusal"/>.
/// It is an <see cref="ArgumentException"/>, so every admission caller that refuses an invalid declaration refuses this one the same
/// way.</summary>
public sealed class AdmissionRefusedException : ArgumentException
{
    public AdmissionRefusedException(AdmissionRefusal reason)
        : base($"Admission refused: {(ClosedSet.IsDefined(reason) ? reason : throw new ArgumentOutOfRangeException(nameof(reason)))}.") =>
        Reason = reason;

    /// <summary>The initial overlap rule's refusal (<see cref="AdmissionRefusal.InitialInterpenetration"/>), with the pair it found.</summary>
    public AdmissionRefusedException(OverlappingBodies overlap) : this(AdmissionRefusal.InitialInterpenetration) => Overlap = overlap;

    public AdmissionRefusal Reason { get; }

    /// <summary>The two bodies that start inside each other; null for every other refusal.</summary>
    public OverlappingBodies? Overlap { get; }
}

/// <summary>Two bodies that start inside each other, each named by its <c>Owner</c> root (the authored instance it belongs to).</summary>
public readonly record struct OverlappingBodies(GpuBodyId First, GpuBodyId Second);
