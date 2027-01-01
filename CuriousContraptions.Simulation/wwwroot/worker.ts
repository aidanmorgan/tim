import { TickRingWriter } from '../tick-ring.js';
import type { ManagedHost } from '../../tools/runtime/worker-contracts.js';
// Schema const enums: their members are inlined, so this shipped module keeps no runtime import of the wire module.
import { EventPublicationPreparation, TickRingPreparation, WorkshopCaptureMode, WorkshopRuntimeRole } from '../../tools/e2e/.wire/curious-contraptions/wire.js';

declare const self: { postMessage: (message: unknown, transfer?: Transferable[]) => void; close: () => void; onmessage: ((event: MessageEvent<unknown>) => void) | null; };
import { dotnet } from './_framework/dotnet.js';
import { EventRingMemory } from '../event-ring-cursor.js';

// A rejected module evaluation raises no error event on the page, so a runtime that cannot load reports itself, and what the cause is.
function loadFailed(error: unknown, cause: { fileFailure?: boolean; memoryFailure?: boolean }): never {
    self.postMessage({ failure: true, ...cause, detail: `The simulation could not load. ${String(error)}` });
    self.close();
    throw error;
}
// The runtime loads its files and reserves the memory of its program. So a file is the cause, unless the browser refused the memory, which it says
// with a RangeError, or the program has itself stopped.
const runtimeFailed = (error: unknown): never => loadFailed(error, error instanceof RangeError ? { memoryFailure: true }
    : { fileFailure: !(error instanceof WebAssembly.RuntimeError) });
// The loading screen shows how many files have arrived; the runtime finds its files as it loads, so there is no true total.
const runtime = await dotnet.withModuleConfig({ onDownloadResourceProgress: loaded => self.postMessage({ filesLoaded: loaded }) }).create().catch(runtimeFailed);
let activeRequests = 0, observationPending = false;
let animationPort: MessagePort | undefined, idleBeat:ReturnType<typeof setInterval> | undefined;
let disposed = false;
// Scheduler turns (Program.NextTurn): declared before anything that can dispose the session.
const turnChannel = new MessageChannel(), queuedTurns: number[] = [], turnTimers = new Set<ReturnType<typeof setTimeout>>();
// ENGINE-ONE-TICK: every committed tick, once, for the page and the Animation worker. The first installation gives it its size.
const ticks = new TickRingWriter(2);
// A bench that stands makes no ticks, so a timer counts its sign of work.
const IdleBeatMilliseconds = 1000;
// What the page must learn in order goes by message: answers, installations and attempts that failed. A message has its number from the
// moment at which it is handed over, and a tick names the last one before it, so the page can put the two in order again. The queue is
// bounded by construction: installs need commands, whose acknowledgement reservations are capped at two, plus one autonomous completion
// or failed attempt per Run.
interface PlainEgress { envelope: { scheduleControl: Uint8Array<ArrayBuffer> } | { failedAttempt: Uint8Array<ArrayBuffer> }; bytes: Uint8Array<ArrayBuffer> }
interface AcknowledgementEgress { bytes: Uint8Array<ArrayBuffer>; sequence: Uint8Array<ArrayBuffer>; ready: boolean }
const egress: (PlainEgress | AcknowledgementEgress)[] = [];
let messages = 0;
const acknowledgements = new Map<string, AcknowledgementEgress>();

// Prepare owns private storage until the managed candidate commits. Publication
// changes advertised memory only after Commit, through atomic whole-word accessors.
const EVENT_HEADER_BYTES = 64;
const EVENT_SLOT_BYTES = 64;
const EVENT_CAPACITY_OFFSET = 0;
const EVENT_EPOCH_OFFSET = 8;
const EVENT_WRITE_SEQUENCE_OFFSET = 16;
interface PreparedEvents {
    ring: EventRingMemory;
    words: BigUint64Array<ArrayBuffer>;
    sequence: bigint;
    replaces: boolean;
}
let eventRing: EventRingMemory | undefined;
let candidateEvents: PreparedEvents | undefined, committedEvents: PreparedEvents | undefined;

interface EventBatch { view: DataView; capacity: number; epoch: bigint; sequence: bigint; count: number }

function readEventHeader(batch: Uint8Array): EventBatch {
    if (batch.length < EVENT_HEADER_BYTES || (batch.length - EVENT_HEADER_BYTES) % EVENT_SLOT_BYTES !== 0) {
        throw new Error('An event publication requires a header and whole records.');
    }
    const view = new DataView(batch.buffer, batch.byteOffset, batch.byteLength);
    const capacity = view.getUint32(EVENT_CAPACITY_OFFSET, true), epoch = view.getBigUint64(EVENT_EPOCH_OFFSET, true);
    const sequence = view.getBigUint64(EVENT_WRITE_SEQUENCE_OFFSET, true);
    const count = (batch.length - EVENT_HEADER_BYTES) / EVENT_SLOT_BYTES;
    if (capacity === 0 || view.getUint32(4, true) !== EVENT_SLOT_BYTES || epoch === 0n || count > capacity) {
        throw new Error('Unsupported event publication layout.');
    }
    for (let word = 3; word < EVENT_HEADER_BYTES / 8; word++) {
        if (view.getBigUint64(word * 8, true) !== 0n) throw new Error('Event header reserved words must be zero.');
    }
    return { view, capacity, epoch, sequence, count };
}

// The records must follow the ones that the ring of the same epoch already holds; a new epoch has none.
function requireContinuation({ view, capacity, sequence, count }: EventBatch, current: EventRingMemory | undefined, prior: bigint): void {
    if (current && capacity < current.capacity || sequence < prior || sequence - prior !== BigInt(count)) {
        throw new Error('An event publication cannot shrink, rewind or omit records.');
    }
    for (let index = 0; index < count; index++) {
        if (view.getBigUint64(EVENT_HEADER_BYTES + index * EVENT_SLOT_BYTES, true) !== prior + BigInt(index) + 1n) {
            throw new Error('Event sequences must be contiguous.');
        }
    }
}

function copyRetainedEvents(old: EventRingMemory, ring: EventRingMemory, prior: bigint): void {
    const first = prior > BigInt(old.capacity) ? prior - BigInt(old.capacity) + 1n : 1n;
    for (let record = first; record <= prior; record++) {
        if (old.loadSequence(record) !== record) throw new Error('Retained event history is incomplete.');
        for (let word = 1; word < EVENT_SLOT_BYTES / 8; word++) {
            ring.storePayload(record, word, old.loadPayload(record, word));
        }
        if (old.loadSequence(record) !== record) throw new Error('Event history changed during preparation.');
        ring.publishSequence(record, record);
    }
    ring.storeWriteSequence(prior);
}

function prepareEvents(batch: Uint8Array): EventPublicationPreparation {
    if (disposed || candidateEvents) throw new Error('No available event candidate owner.');
    const header = readEventHeader(batch), { capacity, epoch, sequence } = header;
    const current = eventRing?.epoch === epoch ? eventRing : undefined;
    const prior = current ? current.loadWriteSequence() : 0n;
    requireContinuation(header, current, prior);
    const kept = current?.capacity === capacity ? current : undefined;
    let ring: EventRingMemory, words: BigUint64Array<ArrayBuffer>;
    // Packet validation is complete. Only allocation failures map to storage refusal.
    try {
        const copy = new Uint8Array(batch);
        words = new BigUint64Array(copy.buffer);
        ring = kept ?? EventRingMemory.allocate(capacity, epoch);
    } catch (error) {
        if (error instanceof RangeError) return EventPublicationPreparation.StorageUnavailable;
        throw error;
    }
    if (current && !kept) copyRetainedEvents(current, ring, prior);
    candidateEvents = { ring, words, sequence, replaces: !kept };
    return EventPublicationPreparation.Ready;
}
function commitEvents(): void {
    if (!candidateEvents || disposed) throw new Error('No prepared event candidate.');
    committedEvents = candidateEvents; candidateEvents = undefined;
}
function discardEvents(): void { candidateEvents = undefined; }
function disposeEvents(): void { candidateEvents = undefined; committedEvents = undefined; eventRing = undefined; }
function publishEvents(): void {
    const ready = committedEvents;
    if (!ready || disposed) return;
    for (let offset = EVENT_HEADER_BYTES / 8; offset < ready.words.length; offset += EVENT_SLOT_BYTES / 8) {
        const [sequence, ...payload] = ready.words.subarray(offset, offset + EVENT_SLOT_BYTES / 8);
        if (sequence === undefined) throw new Error('An event record has no sequence.');
        ready.ring.publishSequence(sequence, 0n);
        for (const [index, word] of payload.entries()) ready.ring.storePayload(sequence, index + 1, word);
        ready.ring.publishSequence(sequence, sequence);
    }
    ready.ring.storeWriteSequence(ready.sequence);
    eventRing = ready.ring; committedEvents = undefined;
    if (ready.replaces) {
        eventRing.postTo(self);
        if (animationPort) eventRing.postTo(animationPort);
    }
}

function disposeOwned(): void {
    disposed = true;
    ticks.detach();
    if (idleBeat !== undefined) { clearInterval(idleBeat); idleBeat = undefined; }
    if (animationPort) { animationPort.onmessage = null; animationPort.close(); animationPort = undefined; }
    // Scheduler turns end with the session: no queued or timed turn resumes a disposed run loop.
    turnChannel.port1.onmessage = null; turnChannel.port1.close(); turnChannel.port2.close();
    for (const timer of turnTimers) clearTimeout(timer);
    turnTimers.clear(); queuedTurns.length = 0;
    disposeEvents();
    egress.length = 0;
    acknowledgements.clear();
}

function acknowledgementKey(bytes: Uint8Array): string {
    if (bytes.length !== 8) throw new Error('Invalid acknowledgement reservation identity.');
    return new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength).getBigUint64(0, true).toString();
}

function enqueue(item: PlainEgress | AcknowledgementEgress): void {
    messages++;
    egress.push(item);
}

function flushEgress(): void {
    for (let item = egress[0]; item; item = egress[0]) {
        if ('envelope' in item) {
            egress.shift();
            self.postMessage(item.envelope, [item.bytes.buffer]);
        } else {
            if (!item.ready) return;
            egress.shift();
            acknowledgements.delete(acknowledgementKey(item.sequence));
            self.postMessage({ acknowledgement: item.bytes, sequence: item.sequence },
                [item.bytes.buffer, item.sequence.buffer]);
        }
    }
}

function readyAcknowledgement(key: string): void {
    if (key === '') return; // This dispatch formed no original acknowledgement reservation.
    const item = acknowledgements.get(key);
    if (!item || item.ready) throw new Error('Unexpected acknowledgement readiness.');
    item.ready = true;
    flushEgress();
}

// The trace flush is diagnostic output: its failure never stops the session, its failure is a typed managed diagnostic.
function flushObservation(): void {
    if (disposed || !observationPending || activeRequests !== 0 || egress.length > 0) return;
    observationPending = false;
    try { host.FlushObservation(); }
    catch (error) { host.ReportObservationFailure(String(error)); }
}

function retire(detail: string): void {
    if (disposed) return;
    disposeOwned();
    try { self.postMessage({ failure: true, detail }); }
    finally { self.close(); }
}

// Scheduler turns of the run loop (Program.NextTurn). A zero delay is an immediate macrotask through a MessageChannel, so
// queued commands and schedule controls run between tick batches without the 4 ms clamp a chained timer would
// add to catch-up; a positive delay is the ordinary wake-up timer. Either task calls ResumeTurn itself, so the loop
// continues inside it: one macrotask per turn, never a second runtime hop behind other queued work.
// A turn that fails to resume is a worker fault reported through the failure envelope, never an uncaught error.
function resumeTurn(turn: number): void {
    if (disposed) return;
    try { host.ResumeTurn(turn); }
    catch (error) { retire(`Scheduler turn failed: ${String(error)}`); }
}
turnChannel.port1.onmessage = () => { const turn = queuedTurns.shift(); if (turn !== undefined) resumeTurn(turn); };

runtime.setModuleImports('workshopGpu', {
    observation(bytes) {
        if (disposed) return;
        const observation = new Uint8Array(bytes);
        self.postMessage({ observation }, [observation.buffer]);
    },
    now: () => performance.now(),
    beat() { ticks.beat(); },
    scheduleTurn(turn, delayMilliseconds) {
        if (disposed) return;
        if (delayMilliseconds === 0) { queuedTurns.push(turn); turnChannel.port2.postMessage(0); }
        else { const timer = setTimeout(() => { turnTimers.delete(timer); resumeTurn(turn); }, delayMilliseconds); turnTimers.add(timer); }
    },
    scheduleControl(bytes, recipient) {
        if (disposed) return;
        const control = new Uint8Array(bytes);
        if (recipient === WorkshopRuntimeRole.Browser) {
            enqueue({ envelope: { scheduleControl: control }, bytes: control });
            flushEgress();
        } else if (recipient === WorkshopRuntimeRole.Animation) {
            // Animation-bound controls never wait behind the page's messages.
            if (!animationPort) throw new Error('Animation schedule control precedes its port.');
            animationPort.postMessage({ scheduleControl: control }, [control.buffer]);
        } else throw new Error('Unknown schedule recipient.');
    },
    reserveAcknowledgement(bytes, sequenceBytes, pending) {
        if (disposed) return;
        const sequence = new Uint8Array(sequenceBytes), key = acknowledgementKey(sequence);
        if (acknowledgements.size >= 2 || acknowledgements.has(key)) {
            throw new Error('Acknowledgement reservation capacity or identity violation.');
        }
        const item: AcknowledgementEgress = { bytes: new Uint8Array(bytes), sequence, ready: false };
        acknowledgements.set(key, item);
        enqueue(item);
        observationPending = pending;
    },
    failedAttempt(bytes) {
        if (disposed) return;
        const failedAttempt = new Uint8Array(bytes);
        enqueue({ envelope: { failedAttempt }, bytes: failedAttempt });
        flushEgress();
    },
    observationReady(ready) {
        observationPending = ready;
        // The caller is still inside its tick; the trace is written after it.
        if (ready) queueMicrotask(flushObservation);
    },
    retire,
    prepareEvents, commitEvents, discardEvents, publishEvents, disposeEvents,
    reserveTicks: (payloadBytes, depth) => ticks.reserve(payloadBytes, depth) ? TickRingPreparation.Ready : TickRingPreparation.StorageUnavailable,
    publish(bytes, world, tick, depth) { if (!disposed) ticks.write(bytes, { world, tick, message: messages, depth }); },
    dispose: disposeOwned
});

async function dispatchCommand(bytes: Uint8Array): Promise<void> {
    activeRequests++;
    try {
        let key: string;
        try { key = await host.Dispatch(bytes); }
        finally { activeRequests--; }
        if (disposed) return;
        readyAcknowledgement(key);
        flushObservation();
    } catch (error) { retire(String(error)); }
}

function closeUnownedPorts(ports: readonly MessagePort[]): void {
    for (const port of ports) if (port !== animationPort) port.close();
}

function rejectEnvelope(keys: string[], ports: readonly MessagePort[]): void {
    closeUnownedPorts(ports);
    self.postMessage({ rejected: true, detail: host.RejectUnknownEnvelope(keys) });
}

/** What the page may send. Nothing is known of a value until this worker has looked at it. */
interface PageMessage { bootstrap?: unknown; captureMode?: unknown; animationPort?: unknown; bytes?: unknown }

// Each envelope is known by its one main field, and may hold no field that the kind does not name.
function allowedKeys(data: PageMessage): string[] {
    if (data.bootstrap instanceof Uint8Array) return ['bootstrap', 'captureMode'];
    if (data.animationPort instanceof MessagePort) return ['animationPort'];
    return data.bytes instanceof Uint8Array ? ['bytes'] : [];
}

async function bootstrapSession(bootstrap: Uint8Array, captureMode: unknown): Promise<void> {
    try {
        if ((captureMode !== WorkshopCaptureMode.Production && captureMode !== WorkshopCaptureMode.Diagnostic) || captureMode !== host.CaptureMode()) {
            throw new Error('Browser and simulation capture modes differ.');
        }
        host.Bootstrap(bootstrap);
        // The page has the ring before it is told that this worker is ready: there it finds the sign of work.
        ticks.attach(self);
        idleBeat = setInterval(() => ticks.beat(), IdleBeatMilliseconds);
        self.postMessage({ ready: true, captureMode });
        await host.PrepareGpu();
    } catch (error) { retire(String(error)); }
}

function attachAnimation(port: MessagePort): void {
    if (animationPort) {
        port.close();
        retire('Duplicate Animation port.');
        return;
    }
    animationPort = port;
    try {
        // One-way: the Animation port carries Simulation controls and shared memory and has no inbound handler.
        // A ring allocated before the port arrived reaches the Animation worker's reader too, and so do the ticks.
        if (eventRing) eventRing.postTo(animationPort);
        ticks.attach(animationPort);
    } catch (error) { retire(String(error)); }
}

async function receive(event: MessageEvent<unknown>): Promise<void> {
    const data: PageMessage = event.data !== null && typeof event.data === 'object' ? event.data : {};
    const transferredPort = data.animationPort instanceof MessagePort ? data.animationPort : undefined;
    if (disposed) { closeUnownedPorts(event.ports); return; }
    const keys = Object.keys(data), allowed = allowedKeys(data);
    const unsupported = keys.filter(key => !allowed.includes(key));
    const exactTransfer = transferredPort
        ? event.ports.length === 1 && event.ports[0] === transferredPort
        : event.ports.length === 0;
    if (unsupported.length > 0 || !exactTransfer) {
        rejectEnvelope(unsupported.length > 0 ? unsupported : keys, event.ports);
        return;
    }
    if (data.bootstrap instanceof Uint8Array) {
        await bootstrapSession(data.bootstrap, data.captureMode);
        return;
    }
    if (transferredPort) {
        attachAnimation(transferredPort);
        return;
    }
    // Every command and query (memory observation among them) is one typed buffer for the managed decoder. Any other envelope,
    // a retired channel name included, is refused by name with its typed reason and recorded in this worker's fault log.
    const bytes = data.bytes;
    if (!(bytes instanceof Uint8Array)) {
        rejectEnvelope(keys, event.ports);
        return;
    }
    if (activeRequests >= 2) {
        self.postMessage({ rejected: true, detail: host.RejectSaturatedCommand() });
        return;
    }
    await dispatchCommand(bytes);
}

const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName).catch(runtimeFailed);
const host: ManagedHost = exports.CuriousContraptions.Simulation.Program;
try {
    host.InitializeHost();

    // The browser drops what a handler gives back, so a message that fails ends the worker with its reason here.
    self.onmessage = event => { receive(event).catch((error: unknown) => retire(String(error))); };
    self.postMessage({ awaitingBootstrap: true });
} catch (error) { retire(String(error)); }
