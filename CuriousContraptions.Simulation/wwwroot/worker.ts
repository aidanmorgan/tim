import { PoseProducer } from '../pose-ring.js';
import type { ManagedHost } from '../../tools/runtime/worker-contracts.js';
// Schema const enums: their members are inlined, so this shipped module keeps no runtime import of the wire module.
import { ClockDerivationOutcome, EventPublicationPreparation, WorkshopCaptureMode, WorkshopRuntimeRole } from '../../tools/e2e/.wire/curious-contraptions/wire.js';
declare const self: { postMessage(message: unknown, transfer?: Transferable[]): void; close(): void; onmessage: ((event: MessageEvent<unknown>) => void) | null; };
import { dotnet } from './_framework/dotnet.js';
import { admitNativeClock, nativeNow, nativeClockEvidence } from '../native-clock.js';
import { attachClockRing, deriveExchange, qualifyDerivation, writeDerivation, beat, encodeDerivationExchange, decodeDerivationCorrection, nanoseconds } from '../clock-ring.js';
import { EventRingMemory } from '../event-ring-cursor.js';
import { CommittedReadSlotWriter, readIdentityPublication } from '../committed-read-slot.js';

// A rejected module evaluation raises no error event on the page, so a runtime that cannot load reports itself, and what the cause is.
function loadFailed(error: unknown, cause: { fileFailure?: boolean; memoryFailure?: boolean } = {}): never {
    self.postMessage({ failure: true, ...cause, detail: 'The simulation could not load. ' + String(error) });
    self.close();
    throw error;
}
// The runtime loads its files and reserves the memory of its program. So a file is the cause, unless the browser refused the memory, which it says
// with a RangeError, or the program has itself stopped.
const runtimeFailed = (error: unknown) => loadFailed(error, error instanceof RangeError ? { memoryFailure: true }
    : { fileFailure: !(error instanceof WebAssembly.RuntimeError) });
await admitNativeClock().catch(error => loadFailed(error));
// The loading screen shows how many files have arrived; the runtime finds its files as it loads, so there is no true total.
const runtime = await dotnet.withModuleConfig({ onDownloadResourceProgress: loaded => self.postMessage({ filesLoaded: loaded }) }).create().catch(runtimeFailed);
let host: ManagedHost;
let activeRequests = 0, observationPending = false;
let animationPort: MessagePort | undefined, clockMaster: Worker | undefined;
let sessionClock: ReturnType<typeof attachClockRing> | undefined;
let derivationCheck: ReturnType<typeof setInterval> | undefined;
let lifetime = 0, disposed = false;
// Scheduler turns (Program.NextTurn): declared before anything that can dispose the session.
const turnChannel = new MessageChannel(), queuedTurns: number[] = [], turnTimers = new Set<ReturnType<typeof setTimeout>>();
const poses = new PoseProducer(message => self.postMessage(message));
// ENGINE-ONE-WAY-INSTALL D5: the newest committed read for the Animation worker, which copies it in its own Service turn.
const latestRead = new CommittedReadSlotWriter();
// One in-flight Read. Each reliable barrier partitions the bounded queue into coalesced physical snapshots.
let readInFlight: Uint8Array | undefined;
interface ReadEgress { bytes: Uint8Array<ArrayBuffer>; identity: Uint8Array<ArrayBuffer>; committed: boolean }
// Browser-bound schedule controls stay ordered with reads and acknowledgements. The queue is bounded by construction:
// installs need commands, whose acknowledgement reservations are capped at two, plus one autonomous completion per Run.
interface ScheduleEgress { bytes: Uint8Array<ArrayBuffer> }
interface AcknowledgementEgress { bytes: Uint8Array<ArrayBuffer>; sequence: Uint8Array<ArrayBuffer>; ready: boolean }
const egress: (ReadEgress | ScheduleEgress | AcknowledgementEgress)[] = [];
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
    latestRead.detach();
    if (animationPort) { animationPort.onmessage = null; animationPort.close(); animationPort = undefined; }
    if (clockMaster) { clockMaster.onmessage = clockMaster.onerror = null; clockMaster.terminate(); clockMaster = undefined; }
    if (derivationCheck !== undefined) { clearInterval(derivationCheck); derivationCheck = undefined; }
    // Scheduler turns end with the session: no queued or timed turn resumes a disposed run loop.
    turnChannel.port1.onmessage = null; turnChannel.port1.close(); turnChannel.port2.close();
    for (const timer of turnTimers) clearTimeout(timer);
    turnTimers.clear(); queuedTurns.length = 0;
    poses.dispose();
    disposeEvents();
    egress.length = 0;
    acknowledgements.clear();
    readInFlight = undefined;
}

// A device that answers slowly can take long to match its clocks. After this long the loading screen says so; nothing stops.
const MatchingClocksMilliseconds = 3000;
// The clock master context answers every requester's probe through the clock ring; this worker never does (Story 9.4b).
// Its stamps derive the Simulation's native time from the shared isolated time origin plus the derivation correction,
// so this worker runs bounded synchronous exchanges with it (WorkshopClockDerivation): all startup exchanges must hold
// before the session is admitted, then one exchange every check interval, always between tick turns of this event
// loop. A small measured drift is slewed under the same epoch; a large one installs a new correction under a new epoch
// (each requester mapping recalibrates as counted telemetry); an unanswered or inconclusive check is counted. Each
// check turn also beats the ring heartbeat, as every tick does; the page tells the player when the beats stay away.
async function startClockMaster(ringBuffer: SharedArrayBuffer, browserPeer: Uint8Array<ArrayBuffer>, animationPeer: Uint8Array<ArrayBuffer>) {
    const clock = sessionClock = attachClockRing(ringBuffer);
    const [exchangeTimeout, checkInterval, checkExchanges] = Array.from(host.ClockDerivationProfile());
    const context = new Worker(new URL('./clock-master.js', import.meta.url), { type: 'module' });
    clockMaster = context;
    await new Promise<void>((resolve, reject) => {
        context.onerror = event => {
            const detail = event.message || 'The clock of the simulation could not be loaded.';
            // An event without a message: its script did not arrive. The page hears that first; the retirement that follows says no more.
            if (!event.message) self.postMessage({ failure: true, fileFailure: true, detail });
            reject(new Error(detail));
        };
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
            // The run loop beats before each tick; this beat covers the times without ticks.
            beat(clock);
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

function flushEgress() {
    while (egress.length) {
        const item = egress[0];
        if ('identity' in item) {
            if (readInFlight) return;
            egress.shift();
            readInFlight = item.identity.slice();
            self.postMessage({ read: item.bytes, readIdentity: item.identity }, [item.bytes.buffer, item.identity.buffer]);
        } else if (!('sequence' in item)) {
            if (readInFlight) return;
            egress.shift();
            self.postMessage({ scheduleControl: item.bytes }, [item.bytes.buffer]);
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
    if (!observationPending || activeRequests !== 0 || readInFlight || egress.length !== 0) return;
    observationPending = false;
    try { host.FlushObservation(); }
    catch (error) { host.ReportObservationFailure(String(error)); }
}

// Story 9A.3: C# matches every receipt in its own reliable-read accounting (WorkshopReliableReadLedger); a withheld receipt never
// stops a run (ENGINE-ONE-WAY-INSTALL D3). A receipt it refuses is a typed rejection reported as a transport failure, never ignored.
function acknowledgeRead(receipt: Uint8Array) {
    if (disposed) return;
    try {
        if (!readInFlight || receipt.length !== readInFlight.length ||
            !readInFlight.every((value, index) => value === receipt[index]))
            throw new Error('Read acknowledgement does not own the posted flight.');
        host.AcknowledgeRead(receipt);
        readInFlight = undefined;
        flushEgress();
        flushObservation();
    } catch (error) { retire(String(error)); }
}

function retire(detail: string) {
    if (disposed) return;
    disposeOwned();
    try { self.postMessage({ failure: true, detail }); }
    finally { self.close(); }
}

// Scheduler turns of the run loop (Program.NextTurn). A zero delay is an immediate macrotask through a MessageChannel, so
// queued commands, receipts and schedule controls run between tick batches without the 4 ms clamp a chained timer would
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
    beat() { beat(sessionClock!); },
    scheduleTurn(turn, delayMilliseconds) {
        if (disposed) return;
        if (delayMilliseconds === 0) { queuedTurns.push(turn); turnChannel.port2.postMessage(0); }
        else { const timer = setTimeout(() => { turnTimers.delete(timer); resumeTurn(turn); }, delayMilliseconds); turnTimers.add(timer); }
    },
    scheduleControl(bytes, recipient) {
        if (disposed) return;
        const control = new Uint8Array(bytes);
        if (recipient === WorkshopRuntimeRole.Browser) {
            egress.push({ bytes: control });
            flushEgress();
        } else if (recipient === WorkshopRuntimeRole.Animation) {
            // Animation-bound controls never wait behind the browser read flight.
            if (!animationPort) throw new Error('Animation schedule control precedes its port.');
            animationPort.postMessage({ scheduleControl: control }, [control.buffer]);
        } else throw new Error('Unknown schedule recipient.');
    },
    reserveAcknowledgement(bytes, sequenceBytes, pending, requiresEarlierRead) {
        if (disposed) return;
        const sequence = new Uint8Array(sequenceBytes), key = acknowledgementKey(sequence);
        if (acknowledgements.size >= 2 || acknowledgements.has(key))
            throw new Error('Acknowledgement reservation capacity or identity violation.');
        const item: AcknowledgementEgress = { bytes: new Uint8Array(bytes), sequence, ready: false };
        acknowledgements.set(key, item);
        const latest = egress.at(-1);
        // Phase-only replies can report a queued tick. A fault or authority effect follows earlier physical reads.
        if (!requiresEarlierRead && latest && 'identity' in latest) egress.splice(egress.length - 1, 0, item);
        else egress.push(item);
        observationPending = pending;
    },
    retire,
    preparePose: (identity: Uint8Array, bodies: number, capacity: number) => poses.prepare(identity, bodies, capacity),
    commitPose: (identity: Uint8Array) => poses.commit(identity), discardPose: (identity: Uint8Array) => poses.discard(identity),
    prepareEvents, commitEvents, discardEvents, publishEvents, disposeEvents,
    publish(bytes, identity, poseSlot, pending, committed) {
        if (disposed) return;
        observationPending = pending;
        const res = { bytes: new Uint8Array(bytes), identity: new Uint8Array(identity), committed };
        if (res.identity.length !== 24) throw new Error('A physical read requires its 24-byte receipt identity.');
        poses.publish(new Uint8Array(poseSlot));
        // Only a committed read changes what Animation draws; an unsuccessful one restates the committed endpoint.
        if (committed) latestRead.write(res.bytes, readIdentityPublication(res.identity));
        const latest = egress.at(-1);
        // A failed advance describes the previous commit. Keep its queued successful witness until it can be delivered.
        if (latest && 'identity' in latest && (committed || !latest.committed)) egress[egress.length - 1] = res;
        else egress.push(res);
        flushEgress();
    },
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

const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName).catch(runtimeFailed);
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
        const allowed = data?.bootstrap instanceof Uint8Array ? ['bootstrap', 'captureMode', 'clockRing', 'poseRing']
            : data?.animationPort instanceof MessagePort ? ['animationPort']
            : data?.readAcknowledged instanceof Uint8Array ? ['readAcknowledged']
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
                if (!(data.poseRing instanceof SharedArrayBuffer)) throw new Error('Bootstrap requires the session pose ring.');
                poses.attach(data.poseRing);
                if ((captureMode !== WorkshopCaptureMode.Production && captureMode !== WorkshopCaptureMode.Diagnostic) || captureMode !== host.CaptureMode())
                    throw new Error('Browser and simulation capture modes differ.');
                if (!(data.clockRing instanceof SharedArrayBuffer)) throw new Error('Bootstrap requires the session clock ring.');
                const masterPeer = new Uint8Array(host.Bootstrap(bootstrap));
                await startClockMaster(data.clockRing, masterPeer.slice(), new Uint8Array(host.AnimationPeer()));
                if (disposed) return;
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
                // A ring allocated before the port arrived reaches the Animation worker's reader too, and so does the read slot.
                if (eventRing) eventRing.postTo(animationPort);
                latestRead.attach(animationPort);
                self.postMessage({ animationPeer }, [animationPeer.buffer]);
            } catch (error) { retire(String(error)); }
            return;
        }
        const receipt = data.readAcknowledged;
        if (receipt instanceof Uint8Array) {
            acknowledgeRead(receipt);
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
