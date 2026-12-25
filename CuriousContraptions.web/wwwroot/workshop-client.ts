import { PoseReader, createPoseRing } from './pose-ring.js';
import type { ClockRing } from '../../tools/runtime/worker-contracts.js';
interface Client {
    id: number; worker: Worker; animation?: Worker; animationPort?: MessagePort;
    pending: Map<bigint, { resolve(): void; reject(error: unknown): void; arrived(): void; started: number }>;
    acknowledgements: Map<bigint, { bytes: Uint8Array; started: number; taken: boolean }>;
    failure: unknown; state: WorkshopTransportState;
    serviceCallback(): void; clockReplyCallback(): void;
    observationCallback(): void; observationUnavailableCallback(detail: string): void;
    retiredCallback(detail: string): void; animationRetiredCallback(detail: string): void; pendingObservations: Uint8Array[];
    service?: ReturnType<typeof setInterval>; retirement?: ReturnType<typeof setTimeout>;
    clockRing?: SharedArrayBuffer; clock?: ClockRing; identity?: Uint8Array;
    clockAbi: { peerBytes: number; probeBytes: number; replyBytes: number };
    captureMode: number; events?: EventRingCursor;
    poses?: PoseReader;
    eventObservers: Map<number, EventRingCursor>; nextEventObserver: number;
    displayRate?: [number, number]; unwatchIsolation?: () => void;
    bootstrapReject?: ((error: unknown) => void) | null; animationReady?: boolean; animationQualified?: boolean;
    hintPending?: boolean;
    workerProfile?: Float64Array; silence?: { beats: number; milliseconds: number; seen: number };
    /** When this page began to match its clock to the simulation's, until its first command; and whether the loading screen says so. */
    matchingSince?: number; matchingShown?: boolean;
    eventBytes?: Uint8Array;
    eventReadIdentity?: Uint8Array; eventReceived?: number;
}
function envelope(value: unknown): Record<string, unknown> {
    if (value === null || typeof value !== 'object') throw new Error('Worker envelope must be an object.');
    return value as Record<string, unknown>;
}

import { admitNativeClock, nativeNow } from './native-clock.js';
import { requireIsolation, watchIsolation, stopIsolation, reportStage, FileFailure, MemoryFailure, LoadingStage } from './workshop-isolation.js';
import { createClockRing, attachClockRing, requestReply, heartbeat } from './clock-ring.js';
// Generated const enums (schema and [MirroredToTypeScript]): their members are inlined, so this shipped module keeps no runtime import.
import { AnimationOutputKind, NativeClockProfile, WorkshopCaptureMode, WorkshopRuntimeRole } from '../../tools/e2e/.wire/curious-contraptions/wire.js';
import { WorkshopTransportState } from '../../tools/e2e/.enums/mirrored.js';
import { EventRingCursor, eventDelivery } from './event-ring-cursor.js';

// The Animation output record fields this client reads, owned by WorkshopAnimationWire (WorkerAbiTests pins each one).
const ANIMATION_OUTPUT_BYTES = 104;            // WorkshopAnimationWire.OutputBytes
const ANIMATION_OUTPUT_KIND_OFFSET = 60;       // WorkshopAnimationWire.OutputKindOffset

const clients = new Map<number, Client>();
let nextClient = 1, retiredSession = false, creating = false;
function owner(id: number) {
    const client = clients.get(id);
    if (!client) throw new Error('Workshop worker client is disposed.');
    return client;
}
// A command's receipt key: the 8-byte little-endian sequence C# hands over with the command and the worker returns with its
// acknowledgement (Story 9A.2: no script parses a FlatBuffers buffer).
function sequence(bytes: unknown) {
    if (!(bytes instanceof Uint8Array) || bytes.length !== 8) throw new Error('Invalid command identity.');
    return new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength).getBigUint64(0, true);
}
// The age of the oldest command still pending or unconsumed: the player's Backpressure and TimedOut state only. The browser posts
// nothing about it, and a withheld read receipt never stops a run (ENGINE-ONE-WAY-INSTALL D3).
function oldestCommandAge(client: Client, current: number) {
    let oldest = 0;
    for (const pending of client.pending.values()) oldest = Math.max(oldest, current - pending.started);
    for (const receipt of client.acknowledgements.values()) oldest = Math.max(oldest, current - receipt.started);
    return oldest;
}
function failureDetail(error: unknown, seen = new Set<unknown>()): string {
    if (seen.has(error)) return '[circular cause]';
    if (!(error instanceof Error)) return String(error);
    seen.add(error);
    const heading = error.name + ': ' + error.message;
    const detail = error.stack ? heading + '\\n' + error.stack : heading;
    return error.cause === undefined ? detail : detail + '\\nCaused by: ' + failureDetail(error.cause, seen);
}
function fail(client: Client, error: unknown, retiring = false) {
    if (client.failure) return;
    client.failure = error;
    client.state = WorkshopTransportState.Indeterminate;
    retiredSession = true;
    client.unwatchIsolation?.(); client.unwatchIsolation = undefined;
    clearInterval(client.service);
    if (client.silence) showSilenceNotice(false);
    client.worker.onmessage = null;
    client.worker.onerror = null;
    client.worker.terminate();
    if (client.animation) { client.animation.onmessage = client.animation.onerror = null; client.animation.terminate(); }
    client.animationPort?.close(); client.animationPort = undefined;
    // The session clock ring is detached with its workers (dispose goes through here): nothing probes or reads it again.
    client.clock = client.clockRing = undefined;
    client.pendingObservations.length = 0;
    client.events?.close(); client.events = undefined;
    client.eventObservers.clear();
    client.poses?.dispose(); client.poses = undefined;
    for (const pending of client.pending.values()) pending.reject(error);
    client.pending.clear();
    client.acknowledgements.clear();
    try { if (!retiring) client.retiredCallback(failureDetail(error)); }
    finally {
        client.bootstrapReject?.(error);
        client.bootstrapReject = null;
        client.retirement = setTimeout(() => { client.state = WorkshopTransportState.RecoveryBlocked; }, 1000);
        if (!retiring) stopIsolation(error);
    }
}
/** A worker's own error has a message. A worker whose script did not arrive raises an event without one. */
function workerError(event: ErrorEvent, notLoaded: string) {
    return event.message?.trim() ? new Error(event.message) : new FileFailure(notLoaded);
}
/** The failure that a worker reports of itself. Only the worker knows whether a file or the memory for its program was the cause. */
function reportedFailure(message: Record<string, unknown>, unnamed: string) {
    const detail = typeof message.detail === 'string' ? message.detail : unnamed;
    if (message.memoryFailure === true) return new MemoryFailure(detail);
    return message.fileFailure === true ? new FileFailure(detail) : new Error(detail);
}
// ENGINE-ONE-WAY-INSTALL D7: once qualified, the Animation worker is a cosmetic consumer. Its failure retires only that consumer (the
// worker is terminated, declared animation stops, the session and pose rendering continue) and is reported as a presentation fault.
// Before qualification it fails the session, so creation never waits on a worker that will not qualify.
function failAnimation(client: Client, error: unknown) {
    if (!client.animationQualified) { fail(client, error); return; }
    const animation = client.animation;
    if (!animation || client.failure) return;
    animation.onmessage = animation.onerror = null;
    animation.terminate();
    client.animation = undefined; client.hintPending = false;
    client.animationRetiredCallback(failureDetail(error));
}
// A device that answers slowly can take long to match its clocks. After this long the loading screen says so; nothing stops.
const MatchingClocksMilliseconds = 3000;
function showMatching(client: Client, matching: boolean) {
    if ((client.matchingShown ?? false) === matching) return;
    client.matchingShown = matching;
    reportStage(matching ? LoadingStage.MatchingClocks : LoadingStage.StartingWorkshop);
}
function deliver(client: Client, bytes: Uint8Array, received: number, callback: () => void) {
    if (client.eventBytes) throw new Error('Reentrant worker delivery is unsupported.');
    client.eventBytes = bytes; client.eventReceived = received;
    try { callback(); }
    finally { client.eventBytes = undefined; client.eventReceived = undefined; }
}
function receiveWorkerResponse(client: Client, worker: Worker, message: Record<string, unknown>,
    received: number, physicalRead: () => void) {
    if (Object.keys(message).length !== 2) throw new Error('Invalid Workshop response envelope.');
    if (message.acknowledgement instanceof Uint8Array) {
        const key = sequence(message.sequence);
        const pending = client.pending.get(key);
        if (!pending) throw new Error('Unexpected worker acknowledgement.');
        deliver(client, message.acknowledgement, received, pending.arrived);
        if (client.failure) return;
        client.pending.delete(key);
        client.acknowledgements.set(key, { bytes: message.acknowledgement, started: pending.started, taken: false });
        pending.resolve();
        return;
    }
    if (!(message.read instanceof Uint8Array) || !(message.readIdentity instanceof Uint8Array) ||
        message.readIdentity.length !== 24)
        throw new Error('A physical read arrived without its receipt identity.');
    client.eventReadIdentity = message.readIdentity;
    try { deliver(client, message.read, received, physicalRead); }
    finally { client.eventReadIdentity = undefined; }
    if (!client.failure) worker.postMessage({ readAcknowledged: message.readIdentity }, [message.readIdentity.buffer]);
}

// No time limit: a hidden tab draws no frames, so the measurement waits until the player looks at the page.
async function admitDisplayRate() {
    return await new Promise<[number, number]>((resolve, reject) => {
        const intervals: number[] = [];
        let previous: number | undefined;
        const sample = (timestamp: number) => {
            if (previous !== undefined) intervals.push(timestamp - previous);
            previous = timestamp;
            if (intervals.length < 20) { requestAnimationFrame(sample); return; }
            intervals.sort((a, b) => a - b);
            const milliseconds = (intervals[9] + intervals[10]) / 2;
            let numerator = Math.round(1000000 / milliseconds), denominator = 1000;
            if (!Number.isFinite(milliseconds) || milliseconds <= 0 || numerator < 30000 || numerator > 240000) {
                reject(new Error('Unsupported display cadence.')); return;
            }
            let a = numerator, b = denominator;
            while (b) { const remainder = a % b; a = b; b = remainder; }
            resolve([numerator / a, denominator / a]);
        };
        requestAnimationFrame(sample);
    });
}
export function displayRate(id: number) { return owner(id).displayRate; }
export async function create(bootstrapBytes: Uint8Array, clockAbi: number[], captureMode: number, admitDisplay: boolean, clockReply: () => void, physicalRead: () => void, scheduleControl: () => void, animationOutput: () => void, service: () => void, observation: () => void, observationUnavailable: (detail: string) => void, retired: (detail: string) => void, animationRetired: (detail: string) => void) {
    if (clients.size !== 0 || retiredSession || creating) throw new Error('RecoveryBlocked: reload the page before creating another worker.');
    creating = true;
    let id: number | undefined;
    try {
        if (captureMode !== WorkshopCaptureMode.Production && captureMode !== WorkshopCaptureMode.Diagnostic) throw new Error('Unknown Workshop capture mode.');
        requireIsolation();
        await admitNativeClock();
        requireIsolation();
        if (typeof admitDisplay !== 'boolean') throw new Error('Invalid display admission selection.');
        const displayRate = admitDisplay ? await admitDisplayRate() : undefined;
        const session = new Uint8Array(bootstrapBytes);
        if (session.length !== 16 || !session.some(value => value !== 0) || clockAbi.length !== 3)
            throw new Error('Unsupported session bootstrap.');
        const [peerBytes, probeBytes, replyBytes] = clockAbi;
        id = nextClient++;
        // Cross-origin isolation is required before any client exists (requireIsolation), so the shared rings always exist.
        const poseRing = createPoseRing();
        const clockRing = createClockRing();
        const worker = new Worker(new URL('./simulation/worker.js', document.baseURI), { type: 'module' });
        const client: Client = { id, displayRate, worker, pending: new Map(), acknowledgements: new Map(),
            failure: null,
            serviceCallback: service, service: undefined, clockReplyCallback: clockReply,
            observationCallback: observation, observationUnavailableCallback: observationUnavailable,
            retiredCallback: retired, animationRetiredCallback: animationRetired, pendingObservations: [],
            clockRing, clock: attachClockRing(clockRing),
            state: WorkshopTransportState.Ready,
            identity: undefined, clockAbi: { peerBytes, probeBytes, replyBytes }, captureMode,
            events: new EventRingCursor(), eventObservers: new Map(), nextEventObserver: 0 };
        client.poses = new PoseReader(poseRing);
        client.worker = worker;
        clients.set(id, client);
        client.unwatchIsolation = watchIsolation(error => fail(client, error));
        await new Promise<void>((resolve, reject) => {
            client.bootstrapReject = reject;
            let readyReceived = false, simulationAwaiting = false, animationAwaiting = false;
            let bootstrapStarted = false, animationBootstrapped = false;
            const animation = new Worker(new URL('./animation/worker.js', document.baseURI), { type: 'module' });
            client.animation = animation;
            // No time limit on the downloads or on the bootstrap: each worker reports its own failure.
            const filesLoaded = { simulation: 0, animation: 0 };
            const reportFiles = () => { if (!bootstrapStarted) reportStage(LoadingStage.LoadingSimulation, filesLoaded.simulation + filesLoaded.animation); };
            reportFiles();
            function beginBootstrap() {
                if (client.failure || !clients.has(client.id) || bootstrapStarted || !simulationAwaiting || !animationAwaiting) return;
                bootstrapStarted = true;
                // The handshake starts once both runtimes have loaded and can take part.
                reportStage(LoadingStage.StartingWorkshop);
                const bootstrap = new Uint8Array(bootstrapBytes);
                const postData = { bootstrap, captureMode, clockRing: client.clockRing, poseRing };
                worker.postMessage(postData, [bootstrap.buffer]);
            }
            animation.onerror = event => failAnimation(client, workerError(event, 'The animation worker could not be loaded.'));
            animation.onmessage = incoming => {
                if (client.failure || !clients.has(client.id)) return;
                try {
                    const item = envelope(incoming.data);
                    if (typeof item.filesLoaded === 'number') {
                        filesLoaded.animation = item.filesLoaded; reportFiles();
                    } else if (item.awaitingBootstrap === true) {
                        if (animationAwaiting) throw new Error('Duplicate Animation runtime readiness.');
                        animationAwaiting = true;
                        beginBootstrap();
                    } else if (item.ready === true) {
                        if (!animationBootstrapped || client.animationReady || !(item.nativeClock instanceof Float64Array) ||
                            item.nativeClock.length !== 7 || item.nativeClock[0] !== NativeClockProfile.IsolatedWitnessedPerformanceNow ||
                            item.nativeClock[1] !== 1 || item.nativeClock[2] !== 1)
                            throw new Error('Invalid Animation native-clock admission.');
                        client.animationReady = true;
                    } else if (item.qualified === true) {
                        if (!client.animationReady || client.animationQualified) throw new Error('Duplicate Animation qualification.');
                        client.animationQualified = true;
                    } else if (item.observation instanceof Uint8Array) {
                        receiveObservation(client, item.observation);
                    } else if (item.animationOutput instanceof Uint8Array) {
                        if (!animationBootstrapped || !client.animationReady) throw new Error('Animation output precedes admission.');
                        if (item.animationOutput.length < ANIMATION_OUTPUT_BYTES) throw new Error('Wrong Animation output length.');
                        const output = new DataView(item.animationOutput.buffer, item.animationOutput.byteOffset, ANIMATION_OUTPUT_BYTES);
                        const outputKind = output.getUint32(ANIMATION_OUTPUT_KIND_OFFSET, true);
                        if (outputKind !== AnimationOutputKind.Geometry && item.animationOutput.length !== ANIMATION_OUTPUT_BYTES)
                            throw new Error('Wrong scalar Animation output length.');
                        deliver(client, item.animationOutput, now(), animationOutput);
                        const kind = output.getUint32(ANIMATION_OUTPUT_KIND_OFFSET, true);
                        if (kind === AnimationOutputKind.Sample || kind === AnimationOutputKind.Geometry) {
                            const animationAcknowledged = item.animationOutput.slice();
                            animation.postMessage({ animationAcknowledged }, [animationAcknowledged.buffer]);
                        } else if (kind === AnimationOutputKind.Acknowledgement || kind === AnimationOutputKind.Rejected) {
                            if (!client.hintPending) throw new Error('Unsolicited hint acknowledgement.');
                            client.hintPending = false;
                        } else throw new Error('Unknown Animation output.');
                    } else throw reportedFailure(item, 'Unknown Animation envelope.');
                } catch (error) { failAnimation(client, error); }
            };
            worker.onmessage = event => {
                if (client.failure || !clients.has(client.id)) return;
                try {
                    const received = now(), message = envelope(event.data);
                    if (Object.hasOwn(message, 'acknowledgement') || Object.hasOwn(message, 'read')) {
                        receiveWorkerResponse(client, worker, message, received, physicalRead);
                    } else if (typeof message.filesLoaded === 'number') {
                        filesLoaded.simulation = message.filesLoaded; reportFiles();
                    } else if (message.matchingClocks === true) {
                        showMatching(client, true);
                    } else if (message.awaitingBootstrap === true) {
                        if (simulationAwaiting) throw new Error('Duplicate Simulation runtime readiness.');
                        simulationAwaiting = true;
                        beginBootstrap();
                    } else if (message.ready === true) {
                        if (!bootstrapStarted || readyReceived) throw new Error('Invalid worker bootstrap.');
                        if (message.captureMode !== captureMode) throw new Error('Worker capture mode differs from the browser build.');
                        const profile = message.nativeClock;
                        if (!(profile instanceof Float64Array) || profile.length !== 7 || !profile.every(Number.isFinite) ||
                            profile[0] !== NativeClockProfile.IsolatedWitnessedPerformanceNow || profile[1] !== 1 || profile[2] !== 1 ||
                            profile[3] < 0 || profile[4] <= 0 || profile[4] > 0.007 ||
                            !Number.isSafeInteger(profile[5]) || profile[5] <= 0 || profile[6] < profile[3])
                            throw new Error('Worker native clock profile is unproven.');
                        const masterPeer = message.masterPeer;
                        if (!(masterPeer instanceof Uint8Array) || masterPeer.length !== peerBytes)
                            throw new Error('Missing authoritative master bootstrap.');
                        const declared = new DataView(masterPeer.buffer, masterPeer.byteOffset, masterPeer.byteLength);
                        if (declared.getUint32(0, true) !== 0 || declared.getUint32(4, true) !== NativeClockProfile.IsolatedWitnessedPerformanceNow || // bytes 0..3: zero padding
                            !session.every((value, index) => value === masterPeer[index + 8]) ||
                            declared.getBigUint64(24, true) !== 1n || declared.getBigInt64(32, true) < 0n ||
                            declared.getBigUint64(40, true) !== 1n || declared.getBigUint64(48, true) !== 100000n ||
                            declared.getUint32(56, true) !== WorkshopRuntimeRole.Browser || declared.getUint32(60, true) !== WorkshopRuntimeRole.Simulation)
                            throw new Error('Invalid authoritative master bootstrap.');
                        client.identity = masterPeer;
                        const channel = new MessageChannel();
                        client.animationPort = channel.port2;
                        worker.postMessage({ animationPort: channel.port1 }, [channel.port1]);
                        client.workerProfile = profile;
                        readyReceived = true;
                        showMatching(client, false);
                        client.bootstrapReject = null;
                        resolve();
                    } else if (message.animationPeer instanceof Uint8Array) {
                        if (!readyReceived || animationBootstrapped || !animationAwaiting || !client.animationPort)
                            throw new Error('Invalid Animation ownership.');
                        const bootstrap = message.animationPeer;
                        const masterPort = client.animationPort;
                        client.animationPort = undefined;
                        animationBootstrapped = true;
                        animation.postMessage({ bootstrap, masterPort, clockRing: client.clockRing }, [bootstrap.buffer, masterPort]);
                    } else if (message.poseRing instanceof SharedArrayBuffer) {
                        // The worker committed the logical population within reserved storage for the newly admitted epoch.
                        if (!readyReceived) throw new Error('A pose ring arrived before the session was ready.');
                        const reader = new PoseReader(message.poseRing);
                        client.poses?.dispose(); client.poses = reader;
                    } else if (message.observation instanceof Uint8Array) {
                        receiveObservation(client, message.observation);
                    } else if (message.eventRing instanceof SharedArrayBuffer) {
                        // Story 9A.23: the session's event ring for an admitted epoch, read by the main thread's own cursor.
                        if (!readyReceived) throw new Error('An event ring arrived before the session was ready.');
                        client.events!.attach(message.eventRing);
                    } else if (message.scheduleControl instanceof Uint8Array) {
                        deliver(client, message.scheduleControl, received, scheduleControl);
                    } else if (message.failure || message.rejected) {
                        throw reportedFailure(message, 'Worker rejected its transport envelope.');
                    } else throw new Error('Unknown worker transport envelope.');
                } catch (error) { fail(client, error); }
            };
            worker.onerror = event => fail(client, workerError(event, 'The simulation worker could not be loaded.'));
        });
        return id;
    } catch (error) {
        retiredSession = true;
        if (id !== undefined) dispose(id);
        stopIsolation(error);
        throw error;
    } finally { creating = false; }
}
export function animationQualified(id: number) { return owner(id).animationQualified === true; }
export function animationControl(id: number, bytes: Uint8Array) {
    const client = owner(id);
    if (client.failure) throw client.failure;
    if (client.animationQualified && !client.animation) return; // D7: a retired Animation consumer takes no controls.
    if (!client.animationQualified || client.hintPending) throw new Error('Animation control is unavailable or pending.');
    const animationControl = new Uint8Array(bytes);
    if (animationControl.length !== 104) throw new Error('Invalid animation command.');
    client.hintPending = true;
    client.animation!.postMessage({ animationControl }, [animationControl.buffer]);
}
export function bootstrap(id: number) {
    const client = owner(id);
    if (!client.identity) throw new Error('Master bootstrap is not available.');
    return client.identity;
}
// Time alone never ends a session: a slow device and a hung one look the same from here. The Simulation beats the clock ring before each
// tick and between its turns. After a long silence the page says so and offers a reload; the player decides, and the next beat takes the
// notice away. One look counts for a second at most, so the time in which the page itself slept does not count as silence.
const SilenceNoticeMilliseconds = 10000, LongestLookMilliseconds = 1000;
function watchSimulation(client: Client, current: number) {
    const silence = client.silence!, beats = heartbeat(client.clock!);
    if (beats !== silence.beats) { silence.beats = beats; silence.milliseconds = 0; }
    else if (!document.hidden) silence.milliseconds += Math.min(current - silence.seen, LongestLookMilliseconds);
    silence.seen = current;
    showSilenceNotice(silence.milliseconds >= SilenceNoticeMilliseconds);
}
function showSilenceNotice(shown: boolean) {
    const notice = document.getElementById('silence-notice')!;
    if (notice.hidden === shown) notice.hidden = !shown;
}
function receiveObservation(client: Client, bytes: Uint8Array) {
    if (client.service === undefined) { client.pendingObservations.push(bytes); return; }
    try { deliver(client, bytes, now(), client.observationCallback); }
    catch (error) { if (!client.failure) client.observationUnavailableCallback(failureDetail(error)); }
}
export function activate(id: number) {
    const client = owner(id);
    if (client.failure) throw client.failure;
    if (!client.workerProfile || client.service !== undefined)
        throw new Error('Workshop service activation requires one ready owner.');
    const started = now();
    client.silence = { beats: heartbeat(client.clock!), milliseconds: 0, seen: started };
    client.matchingSince = started;
    client.service = setInterval(() => {
        if (client.failure) return;
        try {
            const current = now();
            // A missing clock reply never faults the session: the C# mapping recalibrates on its lifetime and recovery
            // bounds as counted telemetry (Story 9.4b, game-grade envelope).
            client.serviceCallback();
            watchSimulation(client, current);
            if (client.matchingSince !== undefined && current - client.matchingSince > MatchingClocksMilliseconds) showMatching(client, true);
            // Words for the player only: neither state ends or refuses anything.
            const oldest = oldestCommandAge(client, current);
            client.state = oldest > 2000 ? WorkshopTransportState.TimedOut
                : oldest > 1000 ? WorkshopTransportState.Backpressure : WorkshopTransportState.Ready;
        } catch (error) { fail(client, error); }
    }, 10);
    for (const bytes of client.pendingObservations) receiveObservation(client, bytes);
    client.pendingObservations.length = 0;
}
export function eventReadIdentity(id: number) {
    const identity = owner(id).eventReadIdentity;
    if (!identity) throw new Error('No current physical read identity.');
    return identity;
}

export function eventBytes(id: number) {
    const bytes = owner(id).eventBytes;
    if (!bytes) throw new Error('No synchronous worker delivery is active.');
    return bytes;
}
export function eventMilliseconds(id: number) {
    const received = owner(id).eventReceived;
    if (received === undefined) throw new Error('No synchronous worker delivery is active.');
    return received;
}
export function now() {
    try { requireIsolation(); return nativeNow(); }
    catch (error) {
        for (const client of clients.values()) fail(client, error);
        stopIsolation(error);
        throw error;
    }
}
export function probe(id: number, bytes: Uint8Array) {
    const client = owner(id);
    if (client.failure) throw client.failure;
    // The Simulation-owned clock master answers through the clock ring, never the Simulation's busy event loop.
    // The reply is received when its answer is seen and is delivered under the same clock lease as before.
    requestReply(client.clock!, WorkshopRuntimeRole.Browser, new Uint8Array(bytes), now).then(reply => {
        if (!reply || client.failure || !clients.has(client.id)) return;
        try { deliver(client, reply.bytes, reply.received, client.clockReplyCallback); }
        catch (error) { fail(client, error); }
    }, error => {
        if (client.failure || !clients.has(client.id)) return;
        fail(client, error);
    });
}
export function status(id: number) { return owner(id).state; }
export function captureMode(id: number) { return owner(id).captureMode; }

export function send(id: number, bytes: Uint8Array, sequenceBytes: Uint8Array, arrived: () => void) {
    const client = owner(id);
    if (client.failure) return Promise.reject(client.failure);
    client.matchingSince = undefined; // C# sends its first command only once every clock is matched.
    showMatching(client, false);
    const key = sequence(new Uint8Array(sequenceBytes));
    if (client.pending.size + client.acknowledgements.size >= 2 || client.pending.has(key) || client.acknowledgements.has(key))
        return Promise.reject(new Error('Workshop transport capacity or identity violation.'));
    return new Promise<void>((resolve, reject) => {
        client.pending.set(key, { resolve, reject, arrived, started: now() });
        const owned = new Uint8Array(bytes);
        client.worker.postMessage({ bytes: owned }, [owned.buffer]);
    });
}
export function acknowledgement(id: number, identity: Uint8Array) {
    const client = owner(id), key = sequence(identity);
    if (client.failure) throw client.failure;
    const receipt = client.acknowledgements.get(key);
    if (!receipt || receipt.taken) throw new Error('The command acknowledgement is not available.');
    receipt.taken = true;
    return receipt.bytes;
}
export function completeAcknowledgement(id: number, identity: Uint8Array) {
    const client = owner(id), key = sequence(identity);
    if (client.failure) throw client.failure;
    const receipt = client.acknowledgements.get(key);
    if (!receipt?.taken) throw new Error('The command acknowledgement is not leased.');
    // C# has validated the complete response and its command/session identity.
    client.acknowledgements.delete(key);
}
export function dispose(id: number) {
    const client = clients.get(id);
    if (!client) return;
    fail(client, new Error('Worker session retired; unacknowledged operations are Indeterminate.'), true);
    clearTimeout(client.retirement);
    client.state = WorkshopTransportState.RecoveryBlocked;
    clients.delete(id);
}


// One construction slot. Completion is the transaction boundary, not request success.
const constructionDatabase = 'curious-contraptions-workshop';
const constructionStore = 'construction';
const constructionSlot = 1;
function openConstructionStorage() {
    return new Promise<IDBDatabase>((resolve, reject) => {
        const request = indexedDB.open(constructionDatabase, 1);
        let refused = false;
        request.onupgradeneeded = () => request.result.createObjectStore(constructionStore);
        request.onblocked = () => { refused = true; reject(new Error('Construction storage is blocked.')); };
        request.onerror = () => reject(request.error ?? new Error('Construction storage is unavailable.'));
        request.onsuccess = () => { if (refused) request.result.close(); else resolve(request.result); };
    });
}
export async function saveConstruction(bytes: Uint8Array) {
    const value = new Uint8Array(bytes);
    const database = await openConstructionStorage();
    try {
        await new Promise<void>((resolve, reject) => {
            const transaction = database.transaction(constructionStore, 'readwrite');
            transaction.objectStore(constructionStore).put(value, constructionSlot);
            transaction.oncomplete = () => resolve();
            transaction.onabort = () => reject(transaction.error ?? new Error('Construction was not stored.'));
        });
    } finally { database.close(); }
}
export async function loadConstruction(expectedBytes: number) {
    const database = await openConstructionStorage();
    try {
        return await new Promise<string>((resolve, reject) => {
            const transaction = database.transaction(constructionStore, 'readonly');
            const request = transaction.objectStore(constructionStore).get(constructionSlot);
            transaction.onabort = () => reject(transaction.error ?? new Error('Construction could not be loaded.'));
            transaction.oncomplete = () => {
                const bytes: unknown = request.result;
                if (bytes === undefined) { resolve(''); return; }
                if (!(bytes instanceof Uint8Array) || (expectedBytes > 0 && bytes.length !== expectedBytes)) {
                    reject(new Error('Unsupported construction save.')); return;
                }
                resolve(btoa(Array.from(bytes, value => String.fromCharCode(value)).join('')));
            };
        });
    } finally { database.close(); }
}


// Story 9A.23 D8: the main thread's event ring read, for the epoch C# has installed (the reader holds a newer ring and ignores an
// older one). C# decodes the delivery (EventRingDelivery); this script reads no record field.
export function readEvents(id: number, epoch: string) {
    const events = owner(id).events;
    if (!events) throw new Error('The event ring reader is retired.');
    return eventDelivery(events.read(BigInt(epoch)));
}


export function openObservationEvents(id: number) {
    const client = owner(id);
    if (!client.events) throw new Error('The event reader is retired.');
    const cursor = ++client.nextEventObserver;
    client.eventObservers.set(cursor, client.events.fork());
    return cursor;
}
export function readObservationEvents(id: number, cursor: number, epoch: string) {
    const observer = owner(id).eventObservers.get(cursor);
    if (!observer) throw new Error('The observation cursor is closed.');
    return eventDelivery(observer.read(BigInt(epoch)));
}
export function closeObservationEvents(id: number, cursor: number) {
    const client = clients.get(id);
    if (!client) return;
    const observer = client.eventObservers.get(cursor);
    if (!observer) return;
    client.events?.release(observer);
    client.eventObservers.delete(cursor);
}
