// The browser-facing port receives already decoded, managed-admitted DTOs.
// No command, wire decoder, shared view or presentation consumer is reachable through it.
// Numeric interop identifiers are the schema enums (flatc) and the generated mirrors of marked C# enums (tools/EnumMirror);
// C# validates them before projection. Both are const enums imported as types, so this shipped module has no runtime import.
import type { ActivationNodeKind, ActivationOccurrenceKind, ActivationPhase, ActivationTimerPhase, AnimationCadence, AnimationDeferralCause,
    AnimationOutputKind, AnimationProperty, CaptureLatchPhase, ClockDerivationOutcome, ClockDerivationReport, ClockMappingState,
    ClockRecalibrationCause, CommandKind, CommandOutcome, ContactLoadPhase, ElectricalEnable, ExpectedRevisionKind,
    FaultSite, OscillatorPhase, PhysicalStepProfile, PresentationCadence, SimulationCadence, SimulationDomain, SimulationEventKind,
    SimulationPhase, SupplyConsumerKind, TraceEnd, TraceTimingStatus, TransmissionEngagementPhase, WorkshopCaptureKind, WorkshopCaptureStage,
    WorkshopClockDomain, WorkshopConnectionDomain, WorkshopFaultKind, WorkshopGoalKind, WorkshopPlacementMode, WorkshopRejection,
    WorkshopRuntimeRole } from '../../tools/e2e/.wire/curious-contraptions/wire.js';
import type { ClockProbeOutcome, PresentationQuality } from '../../tools/e2e/.enums/mirrored.js';
export enum ObservationRefusal { None, Retired, ForeignSession, UnknownQuery, NotCommitted, ClosedCursor, InvalidCursor }
export enum ObservationQuery { Committed }
// Event/cause phases are fractional time quantities, not closed state sets.
export type ObservationValue = null | boolean | number | string | ObservationObject | readonly ObservationValue[];
export interface ObservationObject { readonly [field: string]: ObservationValue; }
export interface ObservationResult<T> { readonly refusal: ObservationRefusal; readonly value?: T; }
export interface ObservationVector { readonly x: number; readonly y: number; readonly z: number; }
export interface ObservationRotation extends ObservationVector { readonly w: number; }
export interface ObservedBody {
    readonly id: string; readonly cell: ObservationVector; readonly local: ObservationVector;
    readonly velocity: ObservationVector; readonly rotation: ObservationRotation;
    readonly angularVelocity: ObservationVector; readonly localCentreOfMass: ObservationVector;
}
export interface ObservedCapture {
    readonly sensor: string; readonly target: string; readonly phase: CaptureLatchPhase;
    readonly ordinal: number; readonly eventPhase: number;
}
export interface ObservedElectrical {
    readonly id: string; readonly owner: string; readonly remaining: number; readonly debit: number; readonly enabled: ElectricalEnable;
}
export interface CommittedObservation {
    readonly epoch: string; readonly tick: string; readonly revision: string; readonly phase: SimulationPhase;
    readonly cadence: string; readonly projection: string;
    readonly bodies: readonly ObservedBody[]; readonly captures: readonly ObservedCapture[];
    readonly electrical: readonly ObservedElectrical[];
    readonly sequence: string; readonly publication: string; readonly masterGeneration: string; readonly sourcePulse: string;
    readonly outcome: CommandOutcome; readonly reason: WorkshopRejection; readonly capture?: ObservedClockStamp;
    readonly activations: readonly ObservedActivation[]; readonly timers: readonly ObservedTimer[];
    readonly contactWorks: readonly ObservedContactWork[]; readonly memory: readonly ObservedMemory[];
    readonly actuators: readonly ObservedActuator[]; readonly loads: readonly ObservedLoad[]; readonly logic: readonly ObservedLogic[];
    readonly guides: readonly ObservedGuideRead[];
    readonly surfaces: readonly ObservedCompliantSurface[];
    readonly transmissions: readonly ObservedMechanicalTransmission[];
}
export interface CommandReceiptObservation {
    readonly ordinal: string; readonly sequence: string; readonly kind: CommandKind;
    readonly outcome: CommandOutcome; readonly reason: WorkshopRejection; readonly appliedToPresentation: boolean;
}
export interface EventObservation {
    readonly sequence: string; readonly tick: string; readonly kind: SimulationEventKind; readonly domain: SimulationDomain;
    readonly source: string; readonly other: string; readonly ordinal: number; readonly phase: number;
    readonly magnitude: number; readonly count: number; readonly level: number;
}
export interface EventDeliveryObservation {
    readonly epoch: string; readonly skipped: string; readonly records: readonly EventObservation[];
}

export interface ObservedClockStamp { readonly domain: WorkshopClockDomain; readonly generation: string; readonly time: string; readonly uncertainty: string; }
export interface ObservedOccurrence {
    readonly kind?: ActivationOccurrenceKind; readonly emitter: string; readonly ordinal: number; readonly eventPhase: number;
    readonly source: string; readonly body: string; readonly collider: string; readonly causeOrdinal: number;
    readonly causePhase: number; readonly approachSpeed: number;
}
export interface ObservedActivation extends ObservedOccurrence { readonly node: string; readonly owner: string; readonly phase: ActivationPhase; }
export interface ObservedTimer { readonly node: string; readonly phase: ActivationTimerPhase; readonly startedTick: string; readonly dueTick: string; readonly input: ObservedOccurrence; }
export interface ObservedContactWork { readonly id: string; readonly owner: string; readonly count: number; readonly remaining: number; readonly supplied: number; }
export interface ObservedMemory { readonly node: string; readonly kind: ActivationNodeKind; readonly count: number; readonly ordinal: number; readonly eventPhase: number; readonly phase: OscillatorPhase; readonly dueTick: string; }
/** Which joint table a drive slot names: prismatic slots precede revolute slots. */
/** One drive slot. A revolute slot's coordinate is its committed signed travel (rad, unwrapped: a Continuous hinge's travel exceeds
 * its reported ±π limits) and its speed its relative spin (rad/s). */
export interface ObservedActuator { readonly kind: SupplyConsumerKind; readonly joint: string; readonly owner: string; readonly supplyClosed: boolean; readonly movingContact: boolean; readonly coordinate: number; readonly speed: number; readonly lower: number; readonly upper: number; readonly blocked: boolean; }
export interface ObservedLoad { readonly sensor: string; readonly frame: string; readonly region: string; readonly mass: number; readonly phase: ContactLoadPhase; }
/** One logic node's committed read: its declared input count and powered words, input i at bit i % 32 of word i / 32. */
export interface ObservedLogic {
    readonly owner: string; readonly inputCount: number; readonly powered: readonly { readonly bits: number }[];
    readonly supplied: boolean; readonly active: boolean;
}
export interface ObservedGuideRead { readonly guide: string; readonly travel: number; readonly angle: number; }
/** A compliant surface's committed bed deflection (Story 10.5): its frame body and the depth in metres of its deepest OnTop sample. */
export interface ObservedCompliantSurface { readonly frame: string; readonly deflection: number; }
export interface ObservedMechanicalTransmission { readonly transmission: string; readonly owner: string; readonly closure: number; readonly phase: TransmissionEngagementPhase; }
export enum DiagnosticCategory { Fault, Rejection, AfterRetirement, ClockRecalibrated, ClockReplyRejected, ClockRenewedLate, ClockOffsetWide, ClockDerivation, AnimationControlDeferred, DebtFault, TickFailed, BalanceTransfer, Capture, ClockSample, AnimationSample, Presentation }
export interface ObservedInterval { readonly lower: string; readonly upper: string; }
export interface ObservedPeer { readonly sessionLow: string; readonly sessionHigh: string; readonly generation: string; readonly requesterGeneration: string; readonly role: WorkshopRuntimeRole; readonly origin: string; readonly uncertainty: string; }
export interface ObservedProbe { readonly sessionLow: string; readonly sessionHigh: string; readonly generation: string; readonly requesterGeneration: string; readonly role: WorkshopRuntimeRole; readonly sequence: string; readonly sent: string; }
export interface ObservedReply { readonly probe: ObservedProbe; readonly masterReceived: string; readonly masterSent: string; readonly received: string; readonly derivation: number; }
export interface ObservedClockSlot extends ObservedInterval { readonly receipt: string; readonly sequence: string; }
export interface FaultDiagnostic { readonly category: DiagnosticCategory.Fault | DiagnosticCategory.Rejection | DiagnosticCategory.AfterRetirement; readonly kind: WorkshopFaultKind; readonly site: FaultSite; readonly exceptionType: string; readonly detail: string; }
export interface RecalibrationDiagnostic { readonly category: DiagnosticCategory.ClockRecalibrated; readonly peer: ObservedPeer; readonly cause: ClockRecalibrationCause; readonly count: string; readonly stateBefore: ClockMappingState; readonly derivation?: number; readonly displayEpoch: string; readonly at: string; readonly recoveryStarted: string; readonly recoverySends: number; readonly pending?: ObservedProbe; readonly reply?: ObservedReply; readonly slots: readonly ObservedClockSlot[]; }
export interface RejectedClockDiagnostic { readonly category: DiagnosticCategory.ClockReplyRejected; readonly role: WorkshopRuntimeRole; readonly count: string; readonly length: number; readonly received: string; readonly detail: string; }
export interface LateRenewalDiagnostic { readonly category: DiagnosticCategory.ClockRenewedLate; readonly role: WorkshopRuntimeRole; readonly count: string; readonly lapseAge: string; readonly exchanges: number; readonly renewedAt: string; readonly retained: ObservedInterval; readonly fresh: ObservedInterval; readonly derivation?: number; readonly displayEpoch: string; }
export interface WideOffsetDiagnostic { readonly category: DiagnosticCategory.ClockOffsetWide; readonly offset: string; readonly admittedLower: string; readonly admittedUpper: string; readonly declaredUncertainty: string; readonly count: string; }
export interface DerivationDiagnostic {
    readonly category: DiagnosticCategory.ClockDerivation; readonly report: ClockDerivationReport; readonly outcome: ClockDerivationOutcome; readonly epoch: number;
    readonly correction: string; readonly pendingCorrection?: string; readonly admittedLower?: string; readonly admittedUpper?: string;
    readonly exchange?: { readonly before: string; readonly master: string; readonly after: string; readonly epoch: number };
    readonly qualified: number; readonly startupAttempts: number; readonly startupOutliers: number; readonly startupInconclusive: number;
    readonly startupUnanswered: number; readonly checks: string; readonly slews: string; readonly rederivations: string;
    readonly inconclusive: string; readonly unanswered: string; readonly checkRetries: string;
}
export interface DeferralDiagnostic { readonly category: DiagnosticCategory.AnimationControlDeferred; readonly cause: AnimationDeferralCause; readonly count: string; }
export interface DebtDiagnostic { readonly category: DiagnosticCategory.DebtFault; readonly tick: string; }
export interface TickFailureDiagnostic { readonly category: DiagnosticCategory.TickFailed; readonly outcome: CommandOutcome; readonly reason: WorkshopRejection; readonly fault: WorkshopRejection; }
export interface TransferDiagnostic { readonly category: DiagnosticCategory.BalanceTransfer; readonly response: CommittedObservation; }
export interface ObservedAssistanceKnot {
    readonly precision: number; readonly positionWindow: number; readonly rotationWindowDegrees: number;
    readonly maximumPositionCorrection: number; readonly maximumRotationCorrectionDegrees: number; readonly blend: number;
    readonly captureMargin: number; readonly captureSpeed: number; readonly captureDwell: number; readonly guideAcceleration: number; readonly triggerThreshold: number;
}
export interface ObservedAssistance { readonly forgiving: ObservedAssistanceKnot; readonly balanced: ObservedAssistanceKnot; readonly precise: ObservedAssistanceKnot; }
export interface ObservedPuzzle {
    readonly id: string | null; readonly placement: WorkshopPlacementMode; readonly precision: number;
    readonly inventoryPart: string | null; readonly inventoryCount: number;
    readonly goal: { readonly kind: WorkshopGoalKind; readonly body: string; readonly target: string; readonly sourceNode: string; readonly targetNode: string; readonly minimumDuration: number };
    readonly primary: ObservedAssistance; readonly target: ObservedAssistance; readonly placementAssistance: ObservedAssistance;
}
export interface ObservedConstruction {
    readonly sessionLow: string; readonly sessionHigh: string; readonly epoch: string; readonly projection: string; readonly cadence: string;
    readonly sequence: string; readonly kind: CommandKind; readonly expectedRevision: ExpectedRevisionKind; readonly authorityRevision: string;
    readonly puzzle: ObservedPuzzle;
    readonly revision: string; readonly simulation: SimulationCadence; readonly physical: PhysicalStepProfile; readonly animation: AnimationCadence; readonly presentation: PresentationCadence;
    readonly presentationNumerator: number; readonly presentationDenominator: number;
    readonly instances: readonly { readonly id: string; readonly part: string; readonly locked: boolean; readonly cell: ObservationVector;
        readonly local: ObservationVector; readonly rotation: ObservationRotation;
        readonly parameters: readonly { readonly id: string; readonly value: number }[] }[];
    readonly connections: readonly { readonly source: string; readonly output: string; readonly target: string; readonly input: string; readonly domain: WorkshopConnectionDomain }[];
}
export interface ObservedTraceSample {
    readonly epoch: string; readonly tick: string;
    readonly bodies: CommittedObservation["bodies"]; readonly captures: CommittedObservation["captures"];
}
export interface CaptureDiagnostic {
    readonly category: DiagnosticCategory.Capture; readonly kind: WorkshopCaptureKind; readonly stage: WorkshopCaptureStage; readonly identity: string; readonly epoch: string;
    readonly cadence: SimulationCadence; readonly physical: PhysicalStepProfile; readonly revision: string; readonly end: TraceEnd; readonly status: TraceTimingStatus;
    readonly expectedCount: number; readonly count: number; readonly chunk: number; readonly chunks: number; readonly first: number;
    readonly samples: readonly ObservedTraceSample[]; readonly durations: readonly { readonly milliseconds: number }[];
    readonly construction?: ObservedConstruction;
}
export interface ClockSampleDiagnostic { readonly category: DiagnosticCategory.ClockSample; readonly probe: ObservedProbe; readonly reply?: ObservedReply; readonly outcome: ClockProbeOutcome; readonly offset: ObservedInterval; readonly received: string; }
export interface AnimationSampleDiagnostic {
    readonly category: DiagnosticCategory.AnimationSample; readonly cadence: string; readonly kind: AnimationOutputKind;
    readonly target: string; readonly world: string; readonly generation: string; readonly pulse: string; readonly appliedAt: string;
    readonly value: number; readonly ordinal: number; readonly eventPhase: number; readonly property: AnimationProperty;
}
export interface ObservedEndpoint { readonly tick: string; readonly capture: ObservedClockStamp; readonly interval?: ObservedInterval; readonly receipt?: string; readonly probe?: string; }
export interface PresentationDiagnostic {
    readonly category: DiagnosticCategory.Presentation; readonly cadence: string; readonly pulse: string; readonly selected: boolean; readonly appliedAt: string;
    readonly quality: PresentationQuality; readonly frame: string; readonly positionWrites: number; readonly partCount: number;
    readonly simulationOrdinal: string; readonly simulationPhase: number; readonly sampleOrdinal: string; readonly samplePhase: number;
    readonly displayWall?: string; readonly selectedAt: string; readonly clockEpoch: string; readonly displayEpoch: string; readonly world: string;
    readonly position: ObservationVector; readonly rotation: ObservationRotation;
    readonly latest?: ObservedEndpoint; readonly before?: ObservedEndpoint; readonly after?: ObservedEndpoint;
    readonly bodies: readonly { readonly id: string; readonly cell: ObservationVector; readonly local: ObservationVector; readonly rotation: ObservationRotation }[];
}
export type DiagnosticObservation = FaultDiagnostic | RecalibrationDiagnostic | RejectedClockDiagnostic | LateRenewalDiagnostic |
    WideOffsetDiagnostic | DerivationDiagnostic | DeferralDiagnostic | DebtDiagnostic | TickFailureDiagnostic | TransferDiagnostic | CaptureDiagnostic | ClockSampleDiagnostic | AnimationSampleDiagnostic | PresentationDiagnostic;
export interface DiagnosticReceiptObservation { readonly ordinal: string; readonly record: DiagnosticObservation; }

export interface WorkshopObservationPort {
    readonly session: string;
    query(query?: ObservationQuery): ObservationResult<CommittedObservation>;
    receipts(after?: string): ObservationResult<readonly CommandReceiptObservation[]>;
    diagnostics(after?: string): ObservationResult<readonly DiagnosticReceiptObservation[]>;
    openEvents(): ObservationResult<string>;
    readEvents(cursor: string): ObservationResult<EventDeliveryObservation>;
    closeEvents(cursor: string): ObservationResult<never>;
    terminal(): ObservationResult<string>;
}
let current: WorkshopObservationPort | undefined;
function freeze<T>(value: T): T {
    if (value !== null && typeof value === 'object') {
        for (const child of Object.values(value)) freeze(child);
        Object.freeze(value);
    }
    return value;
}
export function discoverObservation(): WorkshopObservationPort | undefined { return current; }
export function registerObservation(session: string, query: (kind: number) => ObservationResult<CommittedObservation>,
    receipts: (after: string) => ObservationResult<readonly CommandReceiptObservation[]>,
    diagnostics: (after: string) => ObservationResult<readonly DiagnosticReceiptObservation[]>, open: () => ObservationResult<string>,
    read: (cursor: string) => ObservationResult<EventDeliveryObservation>, close: (cursor: string) => ObservationResult<never>,
    terminal: () => ObservationResult<string>) {
    current = Object.freeze({
        session,
        query: (kind = ObservationQuery.Committed) => freeze(query(kind)),
        receipts: (after = '0') => freeze(receipts(after)),
        diagnostics: (after = '0') => freeze(diagnostics(after)),
        openEvents: () => freeze(open()),
        readEvents: (cursor: string) => freeze(read(cursor)),
        closeEvents: (cursor: string) => freeze(close(cursor)),
        terminal: () => freeze(terminal())
    });
}
// Genuine managed interop construction operations, used only to project detached domain DTOs.
export function observationObject(): ObservationObject { return {}; }
export function observationArray(): readonly ObservationValue[] { return []; }
export function observationPush(array: ObservationValue[], value: ObservationValue) { array.push(value); }
