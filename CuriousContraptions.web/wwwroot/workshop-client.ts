import { OrderedTickReader } from './tick-ring.js';
interface Client {
    id: number; worker: Worker; animation?: Worker;
    pending: Map<bigint, { resolve(): void; reject(error: unknown): void; arrived(): void; started: number }>;
    acknowledgements: Map<bigint, { bytes: Uint8Array; started: number; taken: boolean }>;
    failure: unknown; state: WorkshopTransportState;
    observationCallback(): void; observationUnavailableCallback(detail: string): void;
    retiredCallback(detail: string): void; animationRetiredCallback(detail: string): void; pendingObservations: Uint8Array[];
    service?: ReturnType<typeof setInterval>; retirement?: ReturnType<typeof setTimeout>;
    captureMode: number; events?: EventRingCursor;
    ticks: OrderedTickReader;
    eventObservers: Map<number, EventRingCursor>; nextEventObserver: number;
    displayRate?: [number, number]; unwatchIsolation?: () => void;
    bootstrapReject?: ((error: unknown) => void) | null; animationReady?: boolean;
    hintPending?: boolean;
    ready?: boolean; silence?: { beats: number; milliseconds: number; seen: number };
    eventBytes?: Uint8Array;
}
function envelope(value: unknown): Record<string, unknown> {
    if (value === null || typeof value !== 'object') throw new Error('Worker envelope must be an object.');
    return value as Record<string, unknown>;
}

import { requireIsolation, watchIsolation, stopIsolation, reportStage, FileFailure, MemoryFailure, LoadingStage } from './workshop-isolation.js';
// Generated const enums (schema and [MirroredToTypeScript]): their members are inlined, so this shipped module keeps no runtime import.
import { WorkshopCaptureMode } from '../../tools/e2e/.wire/curious-contraptions/wire.js';
import { WorkshopTransportState } from '../../tools/e2e/.enums/mirrored.js';
import { EventRingCursor, eventDelivery } from './event-ring-cursor.js';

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
// nothing about it.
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
    client.pendingObservations.length = 0;
    client.events?.close(); client.events = undefined;
    client.eventObservers.clear();
    client.ticks.ring.detach();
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
// ENGINE-ONE-WAY-INSTALL D7: once ready, the Animation worker is a cosmetic consumer. Its failure retires only that consumer (the
// worker is terminated, declared animation stops, the session and pose rendering continue) and is reported as a presentation fault.
// Before that it fails the session, so creation never waits on a worker that will not be ready.
function failAnimation(client: Client, error: unknown) {
    if (!client.animationReady) { fail(client, error); return; }
    const animation = client.animation;
    if (!animation || client.failure) return;
    animation.onmessage = animation.onerror = null;
    animation.terminate();
    client.animation = undefined; client.hintPending = false;
    client.animationRetiredCallback(failureDetail(error));
}
function deliver(client: Client, bytes: Uint8Array, callback: () => void) {
    if (client.eventBytes) throw new Error('Reentrant worker delivery is unsupported.');
    client.eventBytes = bytes;
    try { callback(); }
    finally { client.eventBytes = undefined; }
}
function receiveAcknowledgement(client: Client, message: Record<string, unknown>) {
    if (Object.keys(message).length !== 2 || !(message.acknowledgement instanceof Uint8Array)) throw new Error('Invalid Workshop response envelope.');
    const key = sequence(message.sequence);
    const pending = client.pending.get(key);
    if (!pending) throw new Error('Unexpected worker acknowledgement.');
    deliver(client, message.acknowledgement, pending.arrived);
    if (client.failure) return;
    client.pending.delete(key);
    client.acknowledgements.set(key, { bytes: message.acknowledgement, started: pending.started, taken: false });
    pending.resolve();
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
export async function create(bootstrapBytes: Uint8Array, captureMode: number, admitDisplay: boolean, physicalRead: () => void, scheduleControl: () => void, animationOutput: () => void, animationBatch: () => void, observation: () => void, observationUnavailable: (detail: string) => void, retired: (detail: string) => void, animationRetired: (detail: string) => void) {
    if (clients.size !== 0 || retiredSession || creating) throw new Error('RecoveryBlocked: reload the page before creating another worker.');
    creating = true;
    let id: number | undefined;
    try {
        if (captureMode !== WorkshopCaptureMode.Production && captureMode !== WorkshopCaptureMode.Diagnostic) throw new Error('Unknown Workshop capture mode.');
        requireIsolation();
        if (typeof admitDisplay !== 'boolean') throw new Error('Invalid display admission selection.');
        const displayRate = admitDisplay ? await admitDisplayRate() : undefined;
        const session = new Uint8Array(bootstrapBytes);
        if (session.length !== 16 || !session.some(value => value !== 0)) throw new Error('Unsupported session bootstrap.');
        id = nextClient++;
        const worker = new Worker(new URL('./simulation/worker.js', document.baseURI), { type: 'module' });
        const client: Client = { id, displayRate, worker, pending: new Map(), acknowledgements: new Map(),
            failure: null,
            observationCallback: observation, observationUnavailableCallback: observationUnavailable,
            retiredCallback: retired, animationRetiredCallback: animationRetired, pendingObservations: [],
            state: WorkshopTransportState.Ready, captureMode,
            ticks: new OrderedTickReader(),
            events: new EventRingCursor(), eventObservers: new Map(), nextEventObserver: 0 };
        client.worker = worker;
        clients.set(id, client);
        client.unwatchIsolation = watchIsolation(error => fail(client, error));
        await new Promise<void>((resolve, reject) => {
            client.bootstrapReject = reject;
            let simulationAwaiting = false, animationAwaiting = false, bootstrapStarted = false;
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
                worker.postMessage({ bootstrap, captureMode }, [bootstrap.buffer]);
            }
            function admitSimulation(reportedMode: unknown) {
                if (!bootstrapStarted || client.ready) throw new Error('Invalid worker bootstrap.');
                if (reportedMode !== captureMode) throw new Error('Worker capture mode differs from the browser build.');
                // The two workers get the ends of one channel; the Simulation has its end before any command reaches it.
                const channel = new MessageChannel(), bootstrap = session.slice();
                worker.postMessage({ animationPort: channel.port1 }, [channel.port1]);
                animation.postMessage({ bootstrap, masterPort: channel.port2 }, [bootstrap.buffer, channel.port2]);
                client.ready = true;
                client.bootstrapReject = null;
                resolve();
            }
            function attachTickRing(ring: SharedArrayBuffer) {
                if (!bootstrapStarted) throw new Error('A tick ring arrived before the session began.');
                client.ticks.ring.attach(ring);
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
                        if (!client.ready || client.animationReady) throw new Error('Invalid Animation bootstrap.');
                        client.animationReady = true;
                    } else if (item.observation instanceof Uint8Array) {
                        receiveObservation(client, item.observation);
                    } else if (item.animationBatch instanceof Uint8Array) {
                        if (!client.animationReady) throw new Error('Animation channels precede admission.');
                        deliver(client, item.animationBatch, animationBatch);
                    } else if (item.animationOutput instanceof Uint8Array) {
                        if (!client.hintPending) throw new Error('Unsolicited animation reply.');
                        deliver(client, item.animationOutput, animationOutput);
                        client.hintPending = false;
                    } else throw reportedFailure(item, 'Unknown Animation envelope.');
                } catch (error) { failAnimation(client, error); }
            };
            worker.onmessage = event => {
                if (client.failure || !clients.has(client.id)) return;
                try {
                    const message = envelope(event.data);
                    // The messages that the Simulation numbers: a tick after one of them is not shown before it is handled.
                    if ((message.acknowledgement ?? message.scheduleControl ?? message.failedAttempt) instanceof Uint8Array)
                        client.ticks.countMessage();
                    if (Object.hasOwn(message, 'acknowledgement')) {
                        receiveAcknowledgement(client, message);
                    } else if (message.failedAttempt instanceof Uint8Array) {
                        deliver(client, message.failedAttempt, physicalRead);
                    } else if (typeof message.filesLoaded === 'number') {
                        filesLoaded.simulation = message.filesLoaded; reportFiles();
                    } else if (message.awaitingBootstrap === true) {
                        if (simulationAwaiting) throw new Error('Duplicate Simulation runtime readiness.');
                        simulationAwaiting = true;
                        beginBootstrap();
                    } else if (message.ready === true) {
                        admitSimulation(message.captureMode);
                    } else if (message.tickRing instanceof SharedArrayBuffer) {
                        attachTickRing(message.tickRing);
                    } else if (message.observation instanceof Uint8Array) {
                        receiveObservation(client, message.observation);
                    } else if (message.eventRing instanceof SharedArrayBuffer) {
                        // Story 9A.23: the session's event ring for an admitted epoch, read by the main thread's own cursor.
                        if (!client.ready) throw new Error('An event ring arrived before the session was ready.');
                        client.events!.attach(message.eventRing);
                    } else if (message.scheduleControl instanceof Uint8Array) {
                        deliver(client, message.scheduleControl, scheduleControl);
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
export function animationReady(id: number) { return owner(id).animationReady === true; }
export function animationControl(id: number, bytes: Uint8Array) {
    const client = owner(id);
    if (client.failure) throw client.failure;
    if (client.animationReady && !client.animation) return; // D7: a retired Animation consumer takes no controls.
    if (!client.animationReady || client.hintPending) throw new Error('Animation control is unavailable or pending.');
    const animationControl = new Uint8Array(bytes);
    if (animationControl.length !== 96) throw new Error('Invalid animation command.');
    client.hintPending = true;
    client.animation!.postMessage({ animationControl }, [animationControl.buffer]);
}
// Time alone never ends a session: a slow device and a hung one look the same from here. The Simulation counts a sign of work in the
// tick ring before each tick and once a second besides. After a long silence the page says so and offers a reload; the player decides, and the next beat takes the
// notice away. One look counts for a second at most, so the time in which the page itself slept does not count as silence.
const SilenceNoticeMilliseconds = 10000, LongestLookMilliseconds = 1000;
function watchSimulation(client: Client, current: number) {
    const silence = client.silence!, beats = client.ticks.ring.beats;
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
    try { deliver(client, bytes, client.observationCallback); }
    catch (error) { if (!client.failure) client.observationUnavailableCallback(failureDetail(error)); }
}
// How often the page looks for the Simulation's sign of work and at the age of its own commands.
const WatchMilliseconds = 100;
export function activate(id: number) {
    const client = owner(id);
    if (client.failure) throw client.failure;
    if (!client.ready || client.service !== undefined)
        throw new Error('Workshop service activation requires one ready owner.');
    client.silence = { beats: client.ticks.ring.beats, milliseconds: 0, seen: now() };
    client.service = setInterval(() => {
        if (client.failure) return;
        try {
            const current = now();
            watchSimulation(client, current);
            // Words for the player only: neither state ends or refuses anything.
            const oldest = oldestCommandAge(client, current);
            client.state = oldest > 2000 ? WorkshopTransportState.TimedOut
                : oldest > 1000 ? WorkshopTransportState.Backpressure : WorkshopTransportState.Ready;
        } catch (error) { fail(client, error); }
    }, WatchMilliseconds);
    for (const bytes of client.pendingObservations) receiveObservation(client, bytes);
    client.pendingObservations.length = 0;
}
/** The number of the newest tick of a world that the page may show, or -1. */
export function newestTick(id: number, world: number) { return owner(id).ticks.newestTick(world) ?? -1; }
/** A copy of one tick, or null when the ring no longer holds it. */
export function readTick(id: number, world: number, tick: number) { return owner(id).ticks.ring.readTick(world, tick) ?? null; }

export function eventBytes(id: number) {
    const bytes = owner(id).eventBytes;
    if (!bytes) throw new Error('No synchronous worker delivery is active.');
    return bytes;
}
export function now() {
    try { requireIsolation(); return performance.now(); }
    catch (error) {
        for (const client of clients.values()) fail(client, error);
        stopIsolation(error);
        throw error;
    }
}
export function status(id: number) { return owner(id).state; }
export function captureMode(id: number) { return owner(id).captureMode; }

export function send(id: number, bytes: Uint8Array, sequenceBytes: Uint8Array, arrived: () => void) {
    const client = owner(id);
    if (client.failure) return Promise.reject(client.failure);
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


// The player's own save has one slot. What the page keeps by itself stands beside it under names of its own.
// Completion is the transaction boundary, not request success.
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
/** The text of a stored value that is not this game's or cannot be read (IWorkshopSaveStore.Unreadable). It is no base64. */
const unreadable = '?';
/** The stored bytes as base64, empty when there are none. */
function textOf(bytes: unknown) {
    if (bytes === undefined) return '';
    return bytes instanceof Uint8Array ? btoa(Array.from(bytes, value => String.fromCharCode(value)).join('')) : unreadable;
}
/** Reads what is stored under the key. A read that fails ends the transaction, except for the player's own save: he is asked before that one is
 * replaced, and the page replaces what it keeps itself unasked. */
function readText(store: IDBObjectStore, key: string | number, found: (text: string) => void) {
    const request = store.get(key);
    request.onsuccess = () => found(textOf(request.result));
    if (key === constructionSlot) request.onerror = event => { event.preventDefault(); found(unreadable); };
}
/** Stores the bytes as what the page keeps under a name, or without a name as the player's own save. With known texts it replaces only one of
 * those. The look and the write are one transaction, so no other tab comes between them. The answer: whether it has stored them. */
export async function saveConstruction(bytes: Uint8Array, kept: string | null, known: string[] | null) {
    const value = new Uint8Array(bytes);
    const database = await openConstructionStorage();
    try {
        return await new Promise<boolean>((resolve, reject) => {
            const transaction = database.transaction(constructionStore, 'readwrite');
            const store = transaction.objectStore(constructionStore), key = kept ?? constructionSlot;
            let stores = known === null;
            if (known === null) store.put(value, key);
            else readText(store, key, text => {
                stores = text === '' || known.includes(text);
                if (stores) store.put(value, key);
            });
            transaction.oncomplete = () => resolve(stores);
            transaction.onabort = () => reject(transaction.error ?? new Error('Construction was not stored.'));
        });
    } finally { database.close(); }
}
export async function loadConstruction(kept: string | null) {
    const database = await openConstructionStorage();
    try {
        return await new Promise<string>((resolve, reject) => {
            const transaction = database.transaction(constructionStore, 'readonly');
            let stored = '';
            readText(transaction.objectStore(constructionStore), kept ?? constructionSlot, text => { stored = text; });
            transaction.onabort = () => reject(transaction.error ?? new Error('Construction could not be loaded.'));
            transaction.oncomplete = () => resolve(stored);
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
