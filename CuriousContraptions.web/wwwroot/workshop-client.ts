import { OrderedTickReader } from './tick-ring.js';
import { requireIsolation, watchIsolation, stopIsolation, reportStage, FileError, MemoryError, LoadingStage } from './workshop-isolation.js';
// Generated const enums (schema and [MirroredToTypeScript]): their members are inlined, so this shipped module keeps no runtime import.
import { WorkshopCaptureMode } from '../../tools/e2e/.wire/curious-contraptions/wire.js';
import { WorkshopTransportState } from '../../tools/e2e/.enums/mirrored.js';
import { EventRingCursor, eventDelivery } from './event-ring-cursor.js';

/** The page's watch over the Simulation: where it says that nothing has been heard for long, and the sign of work that it saw last. */
interface Silence { readonly notice: HTMLElement; beats: number; milliseconds: number; seen: number; }
interface Client {
    id: number; worker: Worker; animation?: Worker | undefined;
    pending: Map<bigint, { resolve: () => void; reject: (error: unknown) => void; arrived: () => void; started: number }>;
    acknowledgements: Map<bigint, { bytes: Uint8Array; started: number; taken: boolean }>;
    failure: unknown; state: WorkshopTransportState;
    observationCallback: () => void; observationUnavailableCallback: (detail: string) => void;
    retiredCallback: (detail: string) => void; animationRetiredCallback: (detail: string) => void; pendingObservations: Uint8Array[];
    service?: ReturnType<typeof setInterval>; retirement?: ReturnType<typeof setTimeout>;
    events?: EventRingCursor | undefined;
    ticks: OrderedTickReader;
    eventObservers: Map<number, EventRingCursor>; nextEventObserver: number;
    displayRate: [number, number] | undefined; unwatchIsolation?: (() => void) | undefined;
    bootstrapReject?: ((error: unknown) => void) | null; animationReady?: boolean;
    hintPending?: boolean;
    ready?: boolean; silence?: Silence;
    eventBytes?: Uint8Array | undefined;
}
/** What a worker may send. Nothing is known of a value until the page has looked at it. */
interface WorkerMessage {
    acknowledgement?: unknown; sequence?: unknown; scheduleControl?: unknown; failedAttempt?: unknown;
    filesLoaded?: unknown; awaitingBootstrap?: unknown; ready?: unknown; captureMode?: unknown;
    tickRing?: unknown; eventRing?: unknown; observation?: unknown; animationBatch?: unknown; animationOutput?: unknown;
    failure?: unknown; rejected?: unknown; detail?: unknown; memoryFailure?: unknown; fileFailure?: unknown;
}
function envelope(value: unknown): WorkerMessage {
    if (value === null || typeof value !== 'object') throw new Error('Worker envelope must be an object.');
    return value;
}

const clients = new Map<number, Client>();
let nextClient = 1, retiredSession = false, creating = false;
function owner(id: number): Client {
    const client = clients.get(id);
    if (!client) throw new Error('Workshop worker client is disposed.');
    return client;
}
function hasFailed(client: Client): boolean { return Boolean(client.failure); }
// A command's receipt key: the 8-byte little-endian sequence C# hands over with the command and the worker returns with its
// acknowledgement (Story 9A.2: no script parses a FlatBuffers buffer).
function sequence(bytes: unknown): bigint {
    if (!(bytes instanceof Uint8Array) || bytes.length !== 8) throw new Error('Invalid command identity.');
    return new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength).getBigUint64(0, true);
}
// The age of the oldest command still pending or unconsumed: the player's Backpressure and TimedOut state only. The browser posts
// nothing about it.
function oldestCommandAge(client: Client, current: number): number {
    let oldest = 0;
    for (const pending of client.pending.values()) oldest = Math.max(oldest, current - pending.started);
    for (const receipt of client.acknowledgements.values()) oldest = Math.max(oldest, current - receipt.started);
    return oldest;
}
/** Words for the player only: neither state ends or refuses anything. */
function waitingState(oldest: number): WorkshopTransportState {
    if (oldest > 2000) return WorkshopTransportState.TimedOut;
    return oldest > 1000 ? WorkshopTransportState.Backpressure : WorkshopTransportState.Ready;
}
function failureDetail(error: unknown, seen = new Set<unknown>()): string {
    if (seen.has(error)) return '[circular cause]';
    if (!(error instanceof Error)) return String(error);
    seen.add(error);
    const heading = `${error.name}: ${error.message}`;
    const detail = error.stack ? heading + String.raw`\n` + error.stack : heading;
    return error.cause === undefined ? detail : detail + String.raw`\nCaused by: ` + failureDetail(error.cause, seen);
}
function fail(client: Client, error: unknown, retiring = false): void {
    if (client.failure) return;
    client.failure = error;
    client.state = WorkshopTransportState.Indeterminate;
    retiredSession = true;
    client.unwatchIsolation?.(); client.unwatchIsolation = undefined;
    clearInterval(client.service);
    if (client.silence) showSilenceNotice(client.silence.notice, false);
    client.worker.onmessage = null;
    client.worker.onerror = null;
    client.worker.terminate();
    if (client.animation) { client.animation.onmessage = null; client.animation.onerror = null; client.animation.terminate(); }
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
function workerError(event: { readonly message?: string }, notLoaded: string): Error {
    return event.message?.trim() ? new Error(event.message) : new FileError(notLoaded);
}
/** The failure that a worker reports of itself. Only the worker knows whether a file or the memory for its program was the cause. */
function reportedFailure(message: WorkerMessage, unnamed: string): Error {
    const detail = typeof message.detail === 'string' ? message.detail : unnamed;
    if (message.memoryFailure === true) return new MemoryError(detail);
    return message.fileFailure === true ? new FileError(detail) : new Error(detail);
}
// ENGINE-ONE-WAY-INSTALL D7: once ready, the Animation worker is a cosmetic consumer. Its failure retires only that consumer (the
// worker is terminated, declared animation stops, the session and pose rendering continue) and is reported as a presentation fault.
// Before that it fails the session, so creation never waits on a worker that will not be ready.
function failAnimation(client: Client, error: unknown): void {
    if (!client.animationReady) { fail(client, error); return; }
    const animation = client.animation;
    if (!animation || client.failure) return;
    animation.onmessage = null;
    animation.onerror = null;
    animation.terminate();
    client.animation = undefined; client.hintPending = false;
    client.animationRetiredCallback(failureDetail(error));
}
function deliver(client: Client, bytes: Uint8Array, callback: () => void): void {
    if (client.eventBytes) throw new Error('Reentrant worker delivery is unsupported.');
    client.eventBytes = bytes;
    try { callback(); }
    finally { client.eventBytes = undefined; }
}
// Story 9A.23: the session's event ring for an admitted epoch, read by the main thread's own cursor.
function attachEventRing(client: Client, ring: SharedArrayBuffer): void {
    if (!client.ready) throw new Error('An event ring arrived before the session was ready.');
    if (!client.events) throw new Error('The event ring reader is retired.');
    client.events.attach(ring);
}
function receiveAcknowledgement(client: Client, message: WorkerMessage): void {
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
function admitDisplayRate(): Promise<[number, number]> {
    return new Promise<[number, number]>((resolve, reject) => {
        const intervals: number[] = [];
        let previous: number | undefined;
        const sample = (timestamp: number): void => {
            if (previous !== undefined) intervals.push(timestamp - previous);
            previous = timestamp;
            if (intervals.length < 20) { requestAnimationFrame(sample); return; }
            intervals.sort((a, b) => a - b);
            const [low = Number.NaN, high = Number.NaN] = intervals.slice(9, 11), milliseconds = (low + high) / 2;
            const numerator = Math.round(1000000 / milliseconds), denominator = 1000;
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
export function displayRate(id: number): [number, number] | undefined { return owner(id).displayRate; }
export async function create(bootstrapBytes: Uint8Array, captureMode: unknown, admitDisplay: boolean, physicalRead: () => void, scheduleControl: () => void, animationOutput: () => void, animationBatch: () => void, observation: () => void, observationUnavailable: (detail: string) => void, retired: (detail: string) => void, animationRetired: (detail: string) => void): Promise<number> {
    if (clients.size > 0 || retiredSession || creating) throw new Error('RecoveryBlocked: reload the page before creating another worker.');
    creating = true;
    let id: number | undefined;
    try {
        if (captureMode !== WorkshopCaptureMode.Production && captureMode !== WorkshopCaptureMode.Diagnostic) throw new Error('Unknown Workshop capture mode.');
        requireIsolation();
        if (typeof admitDisplay !== 'boolean') throw new TypeError('Invalid display admission selection.');
        const admittedRate = admitDisplay ? await admitDisplayRate() : undefined;
        const session = new Uint8Array(bootstrapBytes);
        if (session.length !== 16 || !session.some(value => value !== 0)) throw new Error('Unsupported session bootstrap.');
        id = nextClient++;
        const worker = new Worker(new URL('./simulation/worker.js', document.baseURI), { type: 'module' });
        const client: Client = { id, displayRate: admittedRate, worker, pending: new Map(), acknowledgements: new Map(),
            failure: null,
            observationCallback: observation, observationUnavailableCallback: observationUnavailable,
            retiredCallback: retired, animationRetiredCallback: animationRetired, pendingObservations: [],
            state: WorkshopTransportState.Ready,
            ticks: new OrderedTickReader(),
            events: new EventRingCursor(), eventObservers: new Map(), nextEventObserver: 0 };
        clients.set(id, client);
        client.unwatchIsolation = watchIsolation(error => fail(client, error));
        await new Promise<void>((resolve, reject) => {
            client.bootstrapReject = reject;
            let simulationAwaiting = false, animationAwaiting = false, bootstrapStarted = false;
            const animation = new Worker(new URL('./animation/worker.js', document.baseURI), { type: 'module' });
            client.animation = animation;
            // No time limit on the downloads or on the bootstrap: each worker reports its own failure.
            const filesLoaded = { simulation: 0, animation: 0 };
            const reportFiles = (): void => { if (!bootstrapStarted) reportStage(LoadingStage.LoadingSimulation, filesLoaded.simulation + filesLoaded.animation); };
            reportFiles();
            function beginBootstrap(): void {
                if (client.failure || !clients.has(client.id) || bootstrapStarted || !simulationAwaiting || !animationAwaiting) return;
                bootstrapStarted = true;
                // The handshake starts once both runtimes have loaded and can take part.
                reportStage(LoadingStage.StartingWorkshop);
                const bootstrap = new Uint8Array(bootstrapBytes);
                worker.postMessage({ bootstrap, captureMode }, [bootstrap.buffer]);
            }
            function admitSimulation(reportedMode: unknown): void {
                if (!bootstrapStarted || client.ready) throw new Error('Invalid worker bootstrap.');
                if (reportedMode !== captureMode) throw new Error('Worker capture mode differs from the browser build.');
                // The two workers get the ends of one channel; the Simulation has its end before any command reaches it.
                const channel = new MessageChannel(), bootstrap = new Uint8Array(session);
                worker.postMessage({ animationPort: channel.port1 }, [channel.port1]);
                animation.postMessage({ bootstrap, masterPort: channel.port2 }, [bootstrap.buffer, channel.port2]);
                client.ready = true;
                client.bootstrapReject = null;
                resolve();
            }
            function attachTickRing(ring: SharedArrayBuffer): void {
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
                    if ((message.acknowledgement ?? message.scheduleControl ?? message.failedAttempt) instanceof Uint8Array) {
                        client.ticks.countMessage();
                    }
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
                        attachEventRing(client, message.eventRing);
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
export function animationReady(id: number): boolean { return owner(id).animationReady === true; }
export function animationControl(id: number, bytes: Uint8Array): void {
    const client = owner(id);
    if (hasFailed(client)) throw client.failure;
    const { animation } = client;
    if (client.animationReady && !animation) return; // D7: a retired Animation consumer takes no controls.
    if (!animation || !client.animationReady || client.hintPending) throw new Error('Animation control is unavailable or pending.');
    const control = new Uint8Array(bytes);
    if (control.length !== 96) throw new Error('Invalid animation command.');
    client.hintPending = true;
    animation.postMessage({ animationControl: control }, [control.buffer]);
}
// Time alone never ends a session: a slow device and a hung one look the same from here. The Simulation counts a sign of work in the
// tick ring before each tick and once a second besides. After a long silence the page says so and offers a reload; the player decides, and the next beat takes the
// notice away. One look counts for a second at most, so the time in which the page itself slept does not count as silence.
const SilenceNoticeMilliseconds = 10000, LongestLookMilliseconds = 1000;
function watchSimulation(client: Client, silence: Silence, current: number): void {
    const beats = client.ticks.ring.beats;
    if (beats !== silence.beats) { silence.beats = beats; silence.milliseconds = 0; }
    else if (!document.hidden) silence.milliseconds += Math.min(current - silence.seen, LongestLookMilliseconds);
    silence.seen = current;
    showSilenceNotice(silence.notice, silence.milliseconds >= SilenceNoticeMilliseconds);
}
function showSilenceNotice(notice: HTMLElement, shown: boolean): void {
    if (notice.hidden === shown) notice.hidden = !shown;
}
function receiveObservation(client: Client, bytes: Uint8Array): void {
    if (client.service === undefined) { client.pendingObservations.push(bytes); return; }
    try { deliver(client, bytes, client.observationCallback); }
    catch (error) { if (!client.failure) client.observationUnavailableCallback(failureDetail(error)); }
}
// How often the page looks for the Simulation's sign of work and at the age of its own commands.
const WatchMilliseconds = 100;
export function activate(id: number): void {
    const client = owner(id);
    if (hasFailed(client)) throw client.failure;
    if (!client.ready || client.service !== undefined) {
        throw new Error('Workshop service activation requires one ready owner.');
    }
    const notice = document.getElementById('silence-notice');
    if (!notice) throw new Error('The page has no element silence-notice.');
    const silence: Silence = { notice, beats: client.ticks.ring.beats, milliseconds: 0, seen: now() };
    client.silence = silence;
    client.service = setInterval(() => {
        if (client.failure) return;
        try {
            const current = now();
            watchSimulation(client, silence, current);
            client.state = waitingState(oldestCommandAge(client, current));
        } catch (error) { fail(client, error); }
    }, WatchMilliseconds);
    for (const bytes of client.pendingObservations) receiveObservation(client, bytes);
    client.pendingObservations.length = 0;
}
/** The number of the newest tick of a world that the page may show, or -1. */
export function newestTick(id: number, world: number): number { return owner(id).ticks.newestTick(world) ?? -1; }
/** A copy of one tick, or null when the ring no longer holds it. */
export function readTick(id: number, world: number, tick: number): Uint8Array<ArrayBuffer> | null { return owner(id).ticks.ring.readTick(world, tick) ?? null; }

export function eventBytes(id: number): Uint8Array {
    const bytes = owner(id).eventBytes;
    if (!bytes) throw new Error('No synchronous worker delivery is active.');
    return bytes;
}
export function now(): number {
    try { requireIsolation(); return performance.now(); }
    catch (error) {
        for (const client of clients.values()) fail(client, error);
        stopIsolation(error);
        throw error;
    }
}
export function status(id: number): WorkshopTransportState { return owner(id).state; }

export function send(id: number, bytes: Uint8Array, sequenceBytes: Uint8Array, arrived: () => void): Promise<void> {
    const client = owner(id);
    if (hasFailed(client)) return Promise.reject(client.failure);
    const key = sequence(new Uint8Array(sequenceBytes));
    if (client.pending.size + client.acknowledgements.size >= 2 || client.pending.has(key) || client.acknowledgements.has(key)) {
        return Promise.reject(new Error('Workshop transport capacity or identity violation.'));
    }
    return new Promise<void>((resolve, reject) => {
        client.pending.set(key, { resolve, reject, arrived, started: now() });
        const owned = new Uint8Array(bytes);
        client.worker.postMessage({ bytes: owned }, [owned.buffer]);
    });
}
export function acknowledgement(id: number, identity: Uint8Array): Uint8Array {
    const client = owner(id), key = sequence(identity);
    if (hasFailed(client)) throw client.failure;
    const receipt = client.acknowledgements.get(key);
    if (!receipt || receipt.taken) throw new Error('The command acknowledgement is not available.');
    receipt.taken = true;
    return receipt.bytes;
}
export function completeAcknowledgement(id: number, identity: Uint8Array): void {
    const client = owner(id), key = sequence(identity);
    if (hasFailed(client)) throw client.failure;
    const receipt = client.acknowledgements.get(key);
    if (!receipt?.taken) throw new Error('The command acknowledgement is not leased.');
    // C# has validated the complete response and its command/session identity.
    client.acknowledgements.delete(key);
}
export function dispose(id: number): void {
    const client = clients.get(id);
    if (!client) return;
    fail(client, new Error('Worker session retired; unacknowledged operations are Indeterminate.'), true);
    clearTimeout(client.retirement);
    client.state = WorkshopTransportState.RecoveryBlocked;
    clients.delete(id);
}


// The player's saves and what the page keeps by itself. An entry is never changed, and a higher number is newer.
// Completion is the transaction boundary, not request success.
interface StoredConstruction { place: string; time: number; bytes: Uint8Array; }
// The game reads a time as whole milliseconds, and as a date from the year 1 on. This is as far back, and no clock is as far ahead.
const LongestTime = 62135596800000;
const isStoredConstruction = (value: unknown): value is StoredConstruction => value !== null && typeof value === 'object' && 'place' in value
    && typeof value.place === 'string' && 'time' in value && typeof value.time === 'number' && Number.isInteger(value.time) && Math.abs(value.time) <= LongestTime
    && 'bytes' in value && value.bytes instanceof Uint8Array;
const constructionDatabase = 'curious-contraptions-machines';
const constructionStore = 'machines';
const constructionPlace = 'place';
function openConstructionStorage(): Promise<IDBDatabase> {
    return new Promise<IDBDatabase>((resolve, reject) => {
        const request = indexedDB.open(constructionDatabase, 1);
        let refused = false;
        request.onupgradeneeded = () => {
            request.result.createObjectStore(constructionStore, { autoIncrement: true }).createIndex(constructionPlace, constructionPlace);
            indexedDB.deleteDatabase('curious-contraptions-workshop'); // It had one save, which nothing reads any more.
        };
        request.onblocked = () => { refused = true; reject(new Error('Construction storage is blocked.')); };
        request.onerror = () => reject(request.error ?? new Error('Construction storage is unavailable.'));
        request.onsuccess = () => { if (refused) request.result.close(); else resolve(request.result); };
    });
}
/** Does this work in one transaction. What the work gives back is called once all of it is stored. */
async function withConstructions<T>(mode: IDBTransactionMode, work: (machines: IDBObjectStore) => () => T): Promise<T> {
    const database = await openConstructionStorage();
    try {
        return await new Promise<T>((resolve, reject) => {
            const transaction = database.transaction(constructionStore, mode);
            const result = work(transaction.objectStore(constructionStore));
            transaction.oncomplete = () => resolve(result());
            transaction.onabort = () => reject(transaction.error ?? new Error('The storage did not do this.'));
        });
    } finally { database.close(); }
}
/** Stores the bytes as the newest entry of the place, takes away the entry that they replace, and drops the oldest ones beyond the room. */
export function saveConstruction(place: string, bytes: Uint8Array, replaces: number | null, room: number): Promise<number> {
    const entry: StoredConstruction = { place, time: Date.now(), bytes: new Uint8Array(bytes) };
    return withConstructions('readwrite', machines => {
        if (replaces !== null) machines.delete(replaces);
        const added = machines.add(entry);
        const all = machines.index(constructionPlace).getAllKeys(place);
        all.onsuccess = () => { for (const old of all.result.slice(0, -room)) machines.delete(old); };
        return () => Number(added.result);
    });
}
/** The newest entries of the place as JSON, the newest one first. A damaged entry has no bytes: the game counts it as a save that cannot be opened,
 * and the player can delete it. */
export async function loadConstructions(place: string, most: number): Promise<string> {
    const entries = await withConstructions('readonly', machines => {
        const found: { id: number; value: unknown }[] = [];
        const request = machines.index(constructionPlace).openCursor(place, 'prev');
        request.onsuccess = () => {
            const cursor = request.result;
            if (!cursor) return;
            found.push({ id: Number(cursor.primaryKey), value: cursor.value });
            if (found.length < most) cursor.continue();
        };
        return () => found;
    });
    return JSON.stringify(entries.map(({ id, value }) => {
        if (!isStoredConstruction(value)) return { id, time: 0, bytes: '' };
        return { id, time: value.time, bytes: btoa(Array.from(value.bytes, byte => String.fromCodePoint(byte)).join('')) };
    }));
}
export function deleteConstructions(entries: number[]): Promise<void> {
    return withConstructions('readwrite', machines => {
        for (const entry of entries) machines.delete(entry);
        return () => {};
    });
}


// Story 9A.23 D8: the main thread's event ring read, for the epoch C# has installed (the reader holds a newer ring and ignores an
// older one). C# decodes the delivery (EventRingDelivery); this script reads no record field.
export function readEvents(id: number, epoch: string): Uint8Array<ArrayBuffer> {
    const events = owner(id).events;
    if (!events) throw new Error('The event ring reader is retired.');
    return eventDelivery(events.read(BigInt(epoch)));
}


export function openObservationEvents(id: number): number {
    const client = owner(id);
    if (!client.events) throw new Error('The event reader is retired.');
    const cursor = ++client.nextEventObserver;
    client.eventObservers.set(cursor, client.events.fork());
    return cursor;
}
export function readObservationEvents(id: number, cursor: number, epoch: string): Uint8Array<ArrayBuffer> {
    const observer = owner(id).eventObservers.get(cursor);
    if (!observer) throw new Error('The observation cursor is closed.');
    return eventDelivery(observer.read(BigInt(epoch)));
}
export function closeObservationEvents(id: number, cursor: number): void {
    const client = clients.get(id);
    if (!client) return;
    const observer = client.eventObservers.get(cursor);
    if (!observer) return;
    client.events?.release(observer);
    client.eventObservers.delete(cursor);
}
