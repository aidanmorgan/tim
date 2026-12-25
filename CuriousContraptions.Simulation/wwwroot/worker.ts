import { TickRingWriter } from '../tick-ring.js';
import type { ManagedHost } from '../../tools/runtime/worker-contracts.js';
// Schema const enums: their members are inlined, so this shipped module keeps no runtime import of the wire module.
import { ClockDerivationOutcome, EventPublicationPreparation, TickRingPreparation, WorkshopCaptureMode, WorkshopRuntimeRole } from '../../tools/e2e/.wire/curious-contraptions/wire.js';
declare const self: { postMessage(message: unknown, transfer?: Transferable[]): void; close(): void; onmessage: ((event: MessageEvent<unknown>) => void) | null; };
import { dotnet } from './_framework/dotnet.js';
import { admitNativeClock, nativeNow, nativeClockEvidence } from '../native-clock.js';
import { attachClockRing, deriveExchange, qualifyDerivation, writeDerivation, encodeDerivationExchange, decodeDerivationCorrection, nanoseconds } from '../clock-ring.js';
import { EventRingMemory } from '../event-ring-cursor.js';

// A rejected module evaluation raises no error event on the page, so a runtime that cannot load reports itself.
function loadFailed(error: unknown): never {
    self.postMessage({ failure: true, detail: 'The simulation could not load. ' + String(error) });
    self.close();
    throw error;
}
await admitNativeClock().catch(loadFailed);
// The loading screen shows how many files have arrived; the runtime finds its files as it loads, so there is no true total.
const runtime = await dotnet.withModuleConfig({ onDownloadResourceProgress: loaded => self.postMessage({ filesLoaded: loaded }) }).create().catch(loadFailed);
let host: ManagedHost;
let activeRequests = 0, observationPending = false;
let animationPort: MessagePort | undefined, clockMaster: Worker | undefined;
let derivationCheck: ReturnType<typeof setInterval> | undefined, idleBeat: ReturnType<typeof setInterval> | undefined;
let lifetime = 0, disposed = false;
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

function prepareEvents(batch: Uint8Array): EventPublicationPreparation {
    if (disposed || candidateEvents) throw new Error('No available event candidate owner.');
    if (batch.length < EVENT_HEADER_BYTES || (batch.length - EVENT_HEADER_BYTES) % EVENT_SLOT_BYTES !== 0)
        throw new Error('An event publication requires a header and whole records.');
    const view = new DataView(batch.buffer, batch.byteOffset, batch.byteLength);
    const capacity = view.getUint32(EVENT_CAPACITY_OFFSET, true), epoch = view.getBigUint64(EVENT_EPOCH_OFFSET, true);
    const sequence = view.getBigUint64(EVENT_WRITE_SEQUENCE_OFFSET, true);
    const count = (batch.length - EVENT_HEADER_BYTES) / EVENT_SLOT_BYTES;
    if (capacity === 0 || view.getUint32(4, true) !== EVENT_SLOT_BYTES || epoch === 0n || count > capacity)
        throw new Error('Unsupported event publication layout.');
    for (let word = 3; word < EVENT_HEADER_BYTES / 8; word++)
        if (view.getBigUint64(word * 8, true) !== 0n) throw new Error('Event header reserved words must be zero.');
    const sameEpoch = eventRing !== undefined && eventRing.epoch === epoch;
    const prior = sameEpoch ? eventRing!.loadWriteSequence() : 0n;
    if (sameEpoch && capacity < eventRing!.capacity || sequence < prior || sequence - prior !== BigInt(count))
        throw new Error('An event publication cannot shrink, rewind or omit records.');
    for (let index = 0; index < count; index++)
        if (view.getBigUint64(EVENT_HEADER_BYTES + index * EVENT_SLOT_BYTES, true) !== prior + BigInt(index) + 1n)
            throw new Error('Event sequences must be contiguous.');
    const replaces = !sameEpoch || eventRing!.capacity !== capacity;
    let ring: EventRingMemory, words: BigUint64Array<ArrayBuffer>;
    // Packet validation is complete. Only allocation failures map to storage refusal.
    try {
        const copy = new Uint8Array(batch);
        words = new BigUint64Array(copy.buffer);
        ring = replaces ? EventRingMemory.allocate(capacity, epoch) : eventRing!;
    } catch (error) {
        if (error instanceof RangeError) return EventPublicationPreparation.StorageUnavailable;
        throw error;
    }
    if (sameEpoch && replaces) {
        const old = eventRing!;
        const first = prior > BigInt(old.capacity) ? prior - BigInt(old.capacity) + 1n : 1n;
        for (let record = first; record <= prior; record++) {
            if (old.loadSequence(record) !== record) throw new Error('Retained event history is incomplete.');
            for (let word = 1; word < EVENT_SLOT_BYTES / 8; word++)
                ring.storePayload(record, word, old.loadPayload(record, word));
            if (old.loadSequence(record) !== record) throw new Error('Event history changed during preparation.');
            ring.publishSequence(record, record);
        }
        ring.storeWriteSequence(prior);
    }
    candidateEvents = { ring, words, sequence, replaces };
    return EventPublicationPreparation.Ready;
}
function commitEvents() {
    if (!candidateEvents || disposed) throw new Error('No prepared event candidate.');
    committedEvents = candidateEvents; candidateEvents = undefined;
}
function discardEvents() { candidateEvents = undefined; }
function disposeEvents() { candidateEvents = committedEvents = undefined; eventRing = undefined; }
function publishEvents() {
    const ready = committedEvents;
    if (!ready || disposed) return;
    for (let offset = EVENT_HEADER_BYTES / 8; offset < ready.words.length; offset += EVENT_SLOT_BYTES / 8) {
        const sequence = ready.words[offset];
        ready.ring.publishSequence(sequence, 0n);
        for (let word = 1; word < EVENT_SLOT_BYTES / 8; word++)
            ready.ring.storePayload(sequence, word, ready.words[offset + word]);
        ready.ring.publishSequence(sequence, sequence);
    }
    ready.ring.storeWriteSequence(ready.sequence);
    eventRing = ready.ring; committedEvents = undefined;
    if (ready.replaces) {
        eventRing.postTo(self);
        if (animationPort) eventRing.postTo(animationPort);
    }
}

function clockNow() {
    try { return nativeNow(); }
    catch (error) { retire(String(error)); throw error; }
}

function disposeOwned() {
    disposed = true; lifetime++;
    ticks.detach();
    if (idleBeat !== undefined) { clearInterval(idleBeat); idleBeat = undefined; }
    if (animationPort) { animationPort.onmessage = null; animationPort.close(); animationPort = undefined; }
    if (clockMaster) { clockMaster.onmessage = clockMaster.onerror = null; clockMaster.terminate(); clockMaster = undefined; }
    if (derivationCheck !== undefined) { clearInterval(derivationCheck); derivationCheck = undefined; }
    // Scheduler turns end with the session: no queued or timed turn resumes a disposed run loop.
    turnChannel.port1.onmessage = null; turnChannel.port1.close(); turnChannel.port2.close();
    for (const timer of turnTimers) clearTimeout(timer);
    turnTimers.clear(); queuedTurns.length = 0;
    disposeEvents();
    egress.length = 0;
    acknowledgements.clear();
}

// A device that answers slowly can take long to match its clocks. After this long the loading screen says so; nothing stops.
const MatchingClocksMilliseconds = 3000;
// The clock master context answers every requester's probe through the clock ring; this worker never does (Story 9.4b).
// Its stamps derive the Simulation's native time from the shared isolated time origin plus the derivation correction,
// so this worker runs bounded synchronous exchanges with it (WorkshopClockDerivation): all startup exchanges must hold
// before the session is admitted, then one exchange every check interval, always between tick turns of this event
// loop. A small measured drift is slewed under the same epoch; a large one installs a new correction under a new epoch
// (each requester mapping recalibrates as counted telemetry); an unanswered or inconclusive check is counted.
async function startClockMaster(ringBuffer: SharedArrayBuffer, browserPeer: Uint8Array<ArrayBuffer>, animationPeer: Uint8Array<ArrayBuffer>) {
    const clock = attachClockRing(ringBuffer);
    const [exchangeTimeout, checkInterval, checkExchanges] = Array.from(host.ClockDerivationProfile());
    const context = new Worker(new URL('./clock-master.js', import.meta.url), { type: 'module' });
    clockMaster = context;
    await new Promise<void>((resolve, reject) => {
        context.onerror = event => reject(new Error(event.message || 'The clock master context failed to load.'));
        context.onmessage = (message: MessageEvent<Record<string, unknown>>) => {
            if (message.data?.awaitingBootstrap === true)
                context.postMessage({ ring: ringBuffer, simulationOrigin: performance.timeOrigin, browserPeer, animationPeer });
            else if (message.data?.ready === true) resolve();
            else reject(new Error(String(message.data?.detail ?? 'The clock master context rejected its bootstrap.')));
        };
    });
    if (disposed) return;
    context.onmessage = (message: MessageEvent<Record<string, unknown>>) =>
        retire('Clock master failed: ' + (message.data?.detail ?? 'unknown envelope'));
    context.onerror = event => retire('Clock master failed: ' + (event.message || 'context error'));
    // Slow and missing answers are counted and tried again without limit; a master that failed is heard in a turn between them.
    const started = clockNow();
    let told = false;
    await qualifyDerivation(clock, clockNow, exchangeTimeout, {
        qualified: () => host.ClockDerivationQualified(),
        qualify: exchange => host.QualifyClockDerivation(encodeDerivationExchange(exchange)),
        missed: () => host.ClockDerivationQualificationMissed(),
        turn: () => {
            if (!told && clockNow() - started > MatchingClocksMilliseconds) { told = true; self.postMessage({ matchingClocks: true }); }
            return new Promise(resolve => setTimeout(resolve));
        },
        retired: () => disposed
    });
    if (disposed) return;
    // The derived offset between the contexts' time origins is installed under the initial epoch before any requester
    // qualifies its mapping (this worker reports ready only after this returns).
    const startup = decodeDerivationCorrection(host.ClockDerivationStartupCorrection());
    host.AdoptClockDerivation(writeDerivation(clock, startup.correction, startup.uncertainty, false));
    derivationCheck = setInterval(() => {
        if (disposed) return;
        try {
            // The first exchange wakes a master context asleep since the last check and is often wide; a wide one is
            // retried back to back, so the check rests on a narrow exchange when the attempts allow. All exchanges of
            // one check share a single exchange timeout, so a check blocks this loop for at most that long; the check
            // uses the narrowest one answered.
            const started = nanoseconds(clockNow());
            let exchange = deriveExchange(clock, clockNow, exchangeTimeout);
            for (let attempt = 1; exchange && attempt < checkExchanges &&
                !host.ClockDerivationExchangeNarrow(encodeDerivationExchange(exchange)); attempt++) {
                const remainingNanoseconds = BigInt(exchangeTimeout * 1_000_000) - (nanoseconds(clockNow()) - started);
                const remaining = Number(remainingNanoseconds) / 1_000_000;
                if (remaining <= 0) break;
                host.ClockDerivationRetried();
                const next = deriveExchange(clock, clockNow, remaining);
                if (!next) break;
                if (next.after - next.before < exchange.after - exchange.before) exchange = next;
            }
            if (!exchange) { host.ClockDerivationMissed(); return; }
            const installation = host.CheckClockDerivation(encodeDerivationExchange(exchange));
            if (installation.length !== 0) {
                const candidate = decodeDerivationCorrection(installation);
                host.AdoptClockDerivation(writeDerivation(clock, candidate.correction, candidate.uncertainty, candidate.outcome === ClockDerivationOutcome.Rederived));
            }
        } catch (error) { retire('Clock derivation check failed: ' + String(error)); }
    }, checkInterval);
}

function acknowledgementKey(bytes: Uint8Array) {
    if (bytes.length !== 8) throw new Error('Invalid acknowledgement reservation identity.');
    return new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength).getBigUint64(0, true).toString();
}

function enqueue(item: PlainEgress | AcknowledgementEgress) {
    messages++;
    egress.push(item);
}

function flushEgress() {
    while (egress.length) {
        const item = egress[0];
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

function readyAcknowledgement(key: string) {
    if (key === '') return; // This dispatch formed no original acknowledgement reservation.
    const item = acknowledgements.get(key);
    if (!item || item.ready) throw new Error('Unexpected acknowledgement readiness.');
    item.ready = true;
    flushEgress();
}

// The trace flush is diagnostic output: its failure never stops the session, its failure is a typed managed diagnostic.
function flushObservation() {
    if (disposed || !observationPending || activeRequests !== 0 || egress.length !== 0) return;
    observationPending = false;
    try { host.FlushObservation(); }
    catch (error) { host.ReportObservationFailure(String(error)); }
}

function retire(detail: string) {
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
function resumeTurn(turn: number) {
    if (disposed) return;
    try { host.ResumeTurn(turn); }
    catch (error) { retire('Scheduler turn failed: ' + String(error)); }
}
turnChannel.port1.onmessage = () => { const turn = queuedTurns.shift(); if (turn !== undefined) resumeTurn(turn); };

runtime.setModuleImports('workshopGpu', {
    observation(bytes) {
        if (disposed) return;
        const observation = new Uint8Array(bytes);
        self.postMessage({ observation }, [observation.buffer]);
    },
    now: clockNow,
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
        if (acknowledgements.size >= 2 || acknowledgements.has(key))
            throw new Error('Acknowledgement reservation capacity or identity violation.');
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

async function dispatchCommand(bytes: Uint8Array) {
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

function closeUnownedPorts(ports: readonly MessagePort[], incumbent = animationPort) {
    for (const port of ports) if (port !== incumbent) port.close();
}

function rejectEnvelope(keys: string[], ports: readonly MessagePort[]) {
    closeUnownedPorts(ports);
    self.postMessage({ rejected: true, detail: host.RejectUnknownEnvelope(keys) });
}

const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName).catch(loadFailed);
host = exports.CuriousContraptions.Simulation.Program;
try {
    host.InitializeHost();

    self.onmessage = async event => {
        const data: Record<string, unknown> = event.data !== null && typeof event.data === 'object' ? event.data as Record<string, unknown> : {};
        const transferredPort = data.animationPort instanceof MessagePort ? data.animationPort : undefined;
        const incumbent = animationPort;
        if (disposed) { closeUnownedPorts(event.ports); return; }
        try { clockNow(); }
        catch { closeUnownedPorts(event.ports, incumbent); return; } // clockNow already retired the session and its owned port.
        const keys = data !== null && typeof data === 'object' ? Object.keys(data) : [];
        const allowed = data?.bootstrap instanceof Uint8Array ? ['bootstrap', 'captureMode', 'clockRing']
            : data?.animationPort instanceof MessagePort ? ['animationPort']
            : data?.bytes instanceof Uint8Array ? ['bytes'] : [];
        const unsupported = keys.filter(key => !allowed.includes(key));
        const exactTransfer = transferredPort
            ? event.ports.length === 1 && event.ports[0] === transferredPort
            : event.ports.length === 0;
        if (unsupported.length || !exactTransfer) {
            rejectEnvelope(unsupported.length ? unsupported : keys, event.ports);
            return;
        }
        const bootstrap = data.bootstrap;
        if (bootstrap instanceof Uint8Array) {
            try {
                const captureMode = data.captureMode;
                if ((captureMode !== WorkshopCaptureMode.Production && captureMode !== WorkshopCaptureMode.Diagnostic) || captureMode !== host.CaptureMode())
                    throw new Error('Browser and simulation capture modes differ.');
                if (!(data.clockRing instanceof SharedArrayBuffer)) throw new Error('Bootstrap requires the session clock ring.');
                const masterPeer = new Uint8Array(host.Bootstrap(bootstrap));
                await startClockMaster(data.clockRing, masterPeer.slice(), new Uint8Array(host.AnimationPeer()));
                if (disposed) return;
                // The page has the ring before it is told that this worker is ready: there it finds the sign of work.
                ticks.attach(self);
                idleBeat = setInterval(() => ticks.beat(), IdleBeatMilliseconds);
                const nativeClock = new Float64Array(nativeClockEvidence());
                self.postMessage({ ready: true, nativeClock, captureMode, masterPeer }, [nativeClock.buffer, masterPeer.buffer]);
                await host.PrepareGpu();
            } catch (error) { retire(String(error)); }
            return;
        }
        if (transferredPort) {
            if (animationPort) {
                transferredPort.close();
                retire('Duplicate Animation port.');
                return;
            }
            animationPort = transferredPort;
            try {
                const animationPeer = new Uint8Array(host.AnimationPeer());
                // One-way: the Animation port carries Simulation controls and shared memory and has no inbound handler.
                // A ring allocated before the port arrived reaches the Animation worker's reader too, and so do the ticks.
                if (eventRing) eventRing.postTo(animationPort);
                ticks.attach(animationPort);
                self.postMessage({ animationPeer }, [animationPeer.buffer]);
            } catch (error) { retire(String(error)); }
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
    };
    self.postMessage({ awaitingBootstrap: true });
} catch (error) { retire(String(error)); }
