import type { EventPublicationPreparation, TickRingPreparation, WorkshopCaptureMode, WorkshopRuntimeRole } from '../e2e/.wire/curious-contraptions/wire.js';

export interface ManagedHost {
    InitializeHost: () => void;
    FlushObservation: () => void;
    ReportObservationFailure: (detail: string) => void;
    ResumeTurn: (turn: number) => void;
    RejectUnknownEnvelope: (keys: string[]) => string;
    CaptureMode: () => WorkshopCaptureMode;
    Bootstrap: (bytes: Uint8Array) => void;
    PrepareGpu: () => Promise<void>;
    RejectSaturatedCommand: () => string;
    Dispatch: (bytes: Uint8Array) => Promise<string>;
}
export interface ManagedImports {
    observation: (bytes: Uint8Array) => void;
    now: () => number;
    beat: () => void;
    scheduleTurn: (turn: number, delayMilliseconds: number) => void;
    scheduleControl: (bytes: Uint8Array, recipient: WorkshopRuntimeRole) => void;
    reserveAcknowledgement: (bytes: Uint8Array, sequenceBytes: Uint8Array, pending: boolean) => void;
    failedAttempt: (bytes: Uint8Array) => void;
    observationReady: (ready: boolean) => void;
    retire: (detail: string) => void;
    prepareEvents: (batch: Uint8Array) => EventPublicationPreparation;
    commitEvents: () => void;
    discardEvents: () => void;
    publishEvents: () => void;
    disposeEvents: () => void;
    reserveTicks: (payloadBytes: number, depth: number) => TickRingPreparation;
    publish: (bytes: Uint8Array, world: number, tick: number, depth: number) => void;
    dispose: () => void;
}
export interface AnimationImports {
    observation: (bytes: Uint8Array) => void;
    now: () => number;
    reply: (bytes: Uint8Array) => void;
    batch: (bytes: Uint8Array) => void;
}
export interface ManagedRuntime {
    setModuleImports: (name: string, imports: ManagedImports | AnimationImports) => void;
    getAssemblyExports: <T = { CuriousContraptions: { Simulation: { Program: ManagedHost } } }>(name: string) => Promise<T>;
    getConfig: () => { mainAssemblyName: string };
}
