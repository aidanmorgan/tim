import * as poseRing from '../../CuriousContraptions.web/wwwroot/pose-ring.js';
import { Builder } from 'flatbuffers';
import { ClockStamp, CommandKind, CommandOutcome, NativeClockProfile, PhysicalCommitRevisionRecord, SimulationPhase, WireRootIdentifier, WorkshopCaptureMode,
    WorkshopRejection, WorkshopResponse, WorkshopRuntimeRole } from '../e2e/.wire/curious-contraptions/wire.js';
import { ClockProbeOutcome, WorkshopDiagnosticCategory, WorkshopObservationRefusal } from '../e2e/.enums/mirrored.js';
import { openFrame, rootIdentifier } from './wire-frame.js';
import type { ManagedHost, ManagedImports, ClockRing } from './worker-contracts.js';
// Supplemental control of the actual shipped worker module; no gameplay outcomes are fabricated.
import assert from 'node:assert/strict';
import test from 'node:test';
import { once } from 'node:events';
import vm from 'node:vm';
import { readFile } from 'node:fs/promises';
import { MessagePort, MessageChannel } from 'node:worker_threads';
import { pathToFileURL } from 'node:url';
const clockRing = await import(pathToFileURL('CuriousContraptions.web/wwwroot/clock-ring.js').href) as typeof import('../../CuriousContraptions.web/wwwroot/clock-ring.js');
import { EventRingMemory } from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import * as committedReadSlot from '../../CuriousContraptions.web/wwwroot/committed-read-slot.js';

interface Posted {
    awaitingBootstrap?: boolean; ready?: boolean; read?: Uint8Array; readIdentity?: Uint8Array; acknowledgement?: Uint8Array; sequence?: Uint8Array;
    failure?: boolean; fileFailure?: boolean; rejected?: boolean; detail?: string; clockReply?: Uint8Array; scheduleControl?: Uint8Array; matchingClocks?: boolean;
}

const source = await readFile('CuriousContraptions.Simulation/wwwroot/worker.js', 'utf8');
const workerUrl = pathToFileURL('CuriousContraptions.Simulation/wwwroot/worker.js').href;
const ringSource = await readFile('CuriousContraptions.web/wwwroot/clock-ring.js', 'utf8');
// Production's WorkshopClockDerivation profile: one check every 100 ms, of at most 4 exchanges that together share one 2 ms
// budget (the exchanges of a check never block the worker loop for longer than that in total).
const ExchangeTimeoutMilliseconds = 2, CheckIntervalMilliseconds = 100, CheckExchanges = 4;
// The master reading the stand-in master stamps into every derivation reply (native milliseconds, before correction).
const MasterReading = 1;
// How far the stub native clock moves per read; a clock that stood still would keep the worker watching for an answer for ever.
const ClockStepMilliseconds = 1 / 64;
const tickingClock = () => { let reading = 1; return () => (reading += ClockStepMilliseconds); };
// The Simulation-owned clock master context, made deterministic: no thread races the worker's blocking exchange. The worker
// reads the shipped clock-ring.js, evaluated in its own context, whose Atomics.wait first lets this master serve every
// request already posted in the ring, as a master scheduled at once would; the shipped wait then finds the reply and returns
// without blocking. A slow master (`answering` returns false) serves nothing, so the shipped wait runs its whole timeout and
// the exchange is missed. `waited` hears the timeout of every ring wait, so a test can tell until when the worker would block.
function clockMaster() {
    let ring: ClockRing | undefined;
    const master = {
        answering: () => true, waited: (_timeout: number) => {},
        /** The clock context stops with an error, as the browser reports it. */
        fail: (_message: string) => {},
        /** The master serves every request now posted in the ring (a slow master's late answer). */
        serve() { clockRing.serveRequests(ring!, {}, () => BigInt(MasterReading * 1_000_000)); },
        atomics: Object.create(Atomics, { wait: { value(words: Int32Array<SharedArrayBuffer>, index: number, value: number, timeout: number) {
            if (ring && words.buffer === ring.buffer) { master.waited(timeout); if (master.answering()) master.serve(); }
            return Atomics.wait(words, index, value, timeout);
        } } }),
        // The context the worker starts; its bootstrap handshake as clock-master.js answers it.
        Worker: class {
            onmessage?: (event: { data: unknown }) => void;
            onerror?: (event: unknown) => void;
            constructor() { master.fail = message => this.onerror?.({ message }); queueMicrotask(() => this.onmessage?.({ data: { awaitingBootstrap: true } })); }
            postMessage(bootstrap: { ring: SharedArrayBuffer }) {
                ring = clockRing.attachClockRing(bootstrap.ring);
                queueMicrotask(() => this.onmessage?.({ data: { ready: true } }));
            }
            terminate() { ring = undefined; }
        }
    };
    return master;
}
// The worker's managed derivation check (WorkshopClockDerivation), recorded. Every check's installation is empty, so no
// correction beyond the startup one is ever adopted.
function derivationHost() {
    const record = { qualified: 0, startupMissed: 0, checks: 0, missed: 0, adopted: 0, narrowQueries: 0, retried: 0 };
    return {
        record,
        // [exchange timeout ms, check interval ms, exchanges per check]: production's profile.
        ClockDerivationProfile: () => [ExchangeTimeoutMilliseconds, CheckIntervalMilliseconds, CheckExchanges],
        ClockDerivationQualified: () => record.qualified === 16,
        QualifyClockDerivation: (exchange: Uint8Array) => {
            const view = new DataView(exchange.buffer, exchange.byteOffset, exchange.byteLength);
            const before = view.getBigInt64(0, true), master = view.getBigInt64(8, true), after = view.getBigInt64(16, true), epoch = view.getUint32(24, true);
            assert.ok(after >= before && master === BigInt(MasterReading * 1_000_000) && epoch === 0, 'a consistent startup exchange');
            record.qualified++;
        },
        ClockDerivationQualificationMissed: () => { record.startupMissed++; },
        // The derived startup offset is zero.
        ClockDerivationStartupCorrection: () => new Uint8Array(16),
        // An empty installation: the check was consistent, so nothing is written to the ring.
        CheckClockDerivation: () => { record.checks++; return new Uint8Array(); },
        AdoptClockDerivation: () => { record.adopted++; },
        ClockDerivationMissed: () => { record.missed++; },
        // The first exchange of every check reads as wide, so each check retries exactly once before its narrow one.
        ClockDerivationExchangeNarrow: () => (record.narrowQueries++ % 2) === 1,
        ClockDerivationRetried: () => { record.retried++; }
    };
}
// The worker's run-loop yield channel, unreferenced so the harness process can exit once its checks complete.
class HarnessMessageChannel {
    port1: { onmessage: ((event: { data: unknown }) => void) | null; close(): void };
    port2: MessagePort;
    constructor() {
        const channel = new MessageChannel();
        channel.port2.unref();
        this.port2 = channel.port2;
        let handler: ((event: { data: unknown }) => void) | null = null;
        channel.port1.on('message', (data: unknown) => handler?.({ data }));
        channel.port1.unref();
        this.port1 = { set onmessage(value) { handler = value; },
            get onmessage() { return handler; }, close: () => channel.port1.close() };
    }
}
// Node's ports implement MessageEvent transfer at runtime. Their ambient types omit the DOM callback properties.
function workerEvent(data: unknown, ports: readonly MessagePort[] = []) {
    return new MessageEvent('message', { data, ports: [...ports] as unknown as globalThis.MessagePort[] });
}

// `nativeNow` is the stub native clock the worker reads.
async function loadWorker(host: Partial<ManagedHost>, additionalGlobals: Record<string, unknown> = {}, { nativeNow = tickingClock() }: { nativeNow?: () => number } = {}) {
    let imports: ManagedImports | undefined;
    const master = clockMaster();
    const messages: Posted[] = [];
    let closed = 0;
    let signalReady!: () => void;
    const ready = new Promise<void>(resolve => { signalReady = resolve; });
    const intervals = new Map<number, () => void>(); let nextInterval = 0;
    const runtime = {
        setModuleImports: (_: string, methods: ManagedImports) => { imports = methods; },
        getAssemblyExports: async () => ({ CuriousContraptions: { Simulation: { Program: host } } }),
        getConfig: () => ({ mainAssemblyName: 'BoundaryControl' })
    };
    const self: { onmessage: (event: Pick<MessageEvent, 'data' | 'ports'>) => Promise<void>; postMessage(message: Posted, transfer?: Transferable[]): void; close(): void } = {
        onmessage: async () => { throw new Error('Worker has not installed its message handler.'); },
        postMessage: (message, transfer = []) => { messages.push(structuredClone(message, { transfer })); if (message.ready) signalReady(); },
        close: () => { closed++; }
    };
    const context = vm.createContext({ self, Uint8Array, Float64Array, ArrayBuffer, DataView,
        MessagePort, MessageChannel: HarnessMessageChannel, console, setTimeout, clearTimeout, Promise, Error, URL, SharedArrayBuffer, Atomics: master.atomics, performance,
        // The derivation check interval, unreferenced so the harness process can exit.
        setInterval: (callback: () => void) => { const id = ++nextInterval; intervals.set(id, callback); return id; }, clearInterval: (id: number) => intervals.delete(id),
        Worker: master.Worker, ...additionalGlobals });
    const dotnet = new vm.SyntheticModule(['dotnet'], function () {
        this.setExport('dotnet', { withModuleConfig() { return this; }, create: async () => runtime });
    }, { context });
    // The shipped clock ring, evaluated in the worker's context so its blocking waits go through the stand-in master.
    const ring = new vm.SourceTextModule(ringSource, { context });
    const clock = new vm.SyntheticModule(['admitNativeClock', 'nativeNow', 'nativeClockEvidence'], function () {
        this.setExport('admitNativeClock', async () => {});
        this.setExport('nativeNow', nativeNow);
        this.setExport('nativeClockEvidence', () => [NativeClockProfile.IsolatedWitnessedPerformanceNow, 1, 1, 1, .005, 1, 1]);
    }, { context });
    const eventRing = new vm.SyntheticModule(['EventRingMemory'], function () { this.setExport('EventRingMemory', EventRingMemory); }, { context });
    const readSlot = new vm.SyntheticModule(Object.keys(committedReadSlot), function () {
        for (const [key, value] of Object.entries(committedReadSlot)) this.setExport(key, value); }, { context });
    const module = new vm.SourceTextModule(source, { context, initializeImportMeta: meta => { meta.url = workerUrl; } });
    await module.link(name => {
        if (name === '../pose-ring.js') return new vm.SyntheticModule(Object.keys(poseRing), function () { for (const [key, value] of Object.entries(poseRing)) this.setExport(key, value); }, { context });
        if (name === './_framework/dotnet.js') return dotnet;
        if (name === '../native-clock.js') return clock;
        if (name === '../clock-ring.js') return ring;
        if (name === '../event-ring-cursor.js') return eventRing;
        if (name === '../committed-read-slot.js') return readSlot;
        throw Error('Unexpected worker import');
    });
    await module.evaluate();
    const ingress = ({ data, ports = [] }: { data: unknown; ports?: readonly MessagePort[] }) =>
        self.onmessage(workerEvent(data, ports));
    return { self: { ...self, onmessage: ingress }, messages, master, ready, get closed() { return closed; }, tick: () => { for (const callback of intervals.values()) callback(); }, get imports() { assert.ok(imports); return imports; } };
}

// Story 9A.3: the worker refuses every envelope no handler owns through the managed typed rejection, which names its keys
// (WorkerEnvelopeRejectedException); these stand-ins return the same detail the managed one does.
const envelopeRejections = (record: (string[] | string)[]) => ({
    RejectUnknownEnvelope: (keys: string[]) => { record.push(Array.from(keys)); return 'Unsupported worker envelope: ' + (keys.length ? Array.from(keys).join(', ') : '(no keys)'); },
    RejectSaturatedCommand: () => { record.push('saturated'); return 'The Workshop command transport already holds its two outstanding commands.'; }
});
const receiptIdentity = (bytes: Uint8Array) => {
    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    return { sessionHigh: view.getBigUint64(0, true), sessionLow: view.getBigUint64(8, true), publication: view.getBigUint64(16, true) };
};

for (const captureMode of [WorkshopCaptureMode.Production, WorkshopCaptureMode.Diagnostic]) test(`capture mode ${captureMode}: preparation, receipts, queued terminal, output failure, retired envelopes and disposal`,
    async () => {
    let flushes = 0, preparations = 0, throwOutput = false;
    let initialized = false, bootstrapped = false;
    let release!: (sequence: string) => void, releasePreparation!: () => void;
    const receipts: ReturnType<typeof receiptIdentity>[] = [], rejectedEnvelopes: (string[] | string)[] = [], logged: string[] = [];
    const derivation = derivationHost();
    const host = {
        ...derivation,
        ...envelopeRejections(rejectedEnvelopes),
        InitializeHost: () => { assert.equal(initialized, false); initialized = true; },
        CaptureMode: () => { assert.equal(initialized, true); assert.equal(bootstrapped, false); return captureMode; },
        Bootstrap: () => { assert.equal(initialized, true); bootstrapped = true; return new Uint8Array(16); },
        AnimationPeer: () => new Uint8Array(64),
        PrepareGpu: () => { preparations++; return new Promise<void>(resolve => { releasePreparation = resolve; }); },
        Dispatch: () => new Promise<string>(resolve => { release = resolve; }),
        FlushObservation: () => { flushes++; if (throwOutput) throw Error('Output unavailable'); },
        ReportObservationFailure: (detail: string) => logged.push(detail),
        // The managed reliable-read ledger: every receipt reaches it, unparsed (it accepts all here; refusals are below).
        AcknowledgeRead: (receipt: Uint8Array) => { receipts.push(receiptIdentity(receipt)); }
    };
    const recordingConsole = { ...console, error: (...items: unknown[]) => { logged.push(items.map(String).join(' ')); } };
    let nativeReading = 1;
    const boundary = await loadWorker(host, { console: recordingConsole }, { nativeNow: () => (nativeReading += ClockStepMilliseconds) });
    const deadlines: number[] = [];
    boundary.master.waited = timeout => { deadlines.push(nativeReading + timeout); };
    const { self, messages, imports } = boundary;
    const sessionClock = clockRing.createClockRing();
    const preparing = self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode, clockRing: sessionClock,
        poseRing: new SharedArrayBuffer(3 * (16 + 16 * 64)) } });
    await boundary.ready;
    assert.equal(derivation.record.qualified, 16, 'every startup exchange qualified the derivation before ready');
    deadlines.length = 0;
    const checkStarted = nativeReading;
    boundary.tick(); assert.ok(derivation.record.checks > 0);
    // One adoption: the startup correction installed under the initial epoch; no running check needed another.
    assert.deepEqual([derivation.record.missed, derivation.record.adopted], [0, 1]);
    assert.equal(derivation.record.retried, derivation.record.checks,
        'a wide first exchange is retried within its check, and the check rests on the narrow one');
    // The shared budget: whatever a check watches and waits, and however often it asks, it holds the worker loop for one exchange
    // timeout (and the few clock reads in between).
    assert.equal(deadlines.length, 2);
    for (const deadline of deadlines)
        assert.ok(deadline <= checkStarted + ExchangeTimeoutMilliseconds + 5 * ClockStepMilliseconds, `blocks until ${deadline - checkStarted} ms`);
    assert.ok(clockRing.heartbeat(clockRing.attachClockRing(sessionClock)) >= derivation.record.checks,
        'every check turn also beats the Simulation heartbeat the Browser watches');
    assert.equal(preparations, 1);
    // The Simulation worker no longer answers clock probes itself (Story 9.4b): the deleted raw probe envelope is
    // now an unknown envelope, refused by name without dispatch.
    await self.onmessage({ data: { clockProbe: new Uint8Array(80) } });
    assert.equal(messages.at(-1)!.rejected, true, 'a raw clock probe envelope has no handler in the Simulation worker');
    assert.equal(messages.at(-1)!.detail, 'Unsupported worker envelope: clockProbe');
    assert.equal(messages.filter(item => item.clockReply).length, 0, 'the Simulation worker never posts a clock reply');
    assert.equal(messages.filter(item => item.read || item.acknowledgement).length, 0, 'preparation cannot publish a world');
    releasePreparation();
    await preparing;
    // A published read as C# hands it to the worker (Story 9A.2): its bytes, its 24-byte receipt identity (session, then
    // publication) and its composed pose slot. The worker never parses the bytes.
    function publication(identity: bigint) {
        const bytes = new Uint8Array(64); new DataView(bytes.buffer).setBigUint64(0, identity, true);
        const receipt = new Uint8Array(24); receipt.fill(7, 0, 16);
        new DataView(receipt.buffer).setBigUint64(16, identity, true);
        return { bytes, identity: receipt };
    }
    const receipt = (read: { identity: Uint8Array }) => read.identity.slice();
    const publish = (read: { bytes: Uint8Array; identity: Uint8Array }, pending: boolean) => imports.publish(read.bytes, read.identity, new Uint8Array(16), pending, true);
    const posted = () => messages.filter(item => item.read).at(-1)!;
    const first = publication(1n), final = publication(2n);
    for (let index = 0; index < 8; index++) {
        const running = publication(BigInt(index + 10));
        publish(running, false);
        await self.onmessage({ data: { readAcknowledged: receipt(running) } });
    }
    assert.equal(flushes, 0, 'ordinary Running reads never call the observation export');
    assert.deepEqual(receipts, Array.from({ length: 8 }, (_, index) => receiptIdentity(publication(BigInt(index + 10)).identity)),
        'every receipt reaches the managed ledger unparsed, in order');
    publish(first, false);
    assert.equal(Object.hasOwn(posted(), 'dispatchReadbackMs'), false);
    publish(final, true);
    assert.equal(flushes, 0);
    await self.onmessage({ data: { readAcknowledged: receipt(first) } });
    assert.equal(flushes, 0, 'queued terminal is pending before observation flush');
    const command = self.onmessage({ data: { bytes: new Uint8Array(72) } });
    await Promise.resolve();
    await self.onmessage({ data: { readAcknowledged: receipt(final) } });
    assert.equal(flushes, 0, 'active command suppresses observation flush');
    release('');
    await command;
    assert.equal(flushes, 1);
    throwOutput = true;
    const last = publication(3n);
    publish(last, true);
    const failuresBefore = messages.filter(item => item.failure).length;
    await self.onmessage({ data: { readAcknowledged: receipt(last) } });
    assert.equal(flushes, 2);
    assert.equal(messages.filter(item => item.failure).length, failuresBefore, 'observation failure is contained');
    assert.deepEqual(logged, ['Error: Output unavailable'], 'and logged, never swallowed');
    throwOutput = false;
    const beforeReset = publication(4n), afterReset = publication(5n);
    publish(beforeReset, false);
    const reset = self.onmessage({ data: { bytes: new Uint8Array(72) } });
    await Promise.resolve();
    const sequence = new Uint8Array([1, 0, 0, 0, 0, 0, 0, 0]);
    imports.reserveAcknowledgement(new Uint8Array(64), sequence, true, false);
    assert.equal(messages.filter(message => message.acknowledgement).length, 0, 'a formed reply cannot appear before dispatch releases');
    assert.equal(flushes, 2);
    release('1');
    await reset;
    assert.equal(messages.at(-1)!.sequence!.length, 8, 'an acknowledgement carries the 8-byte sequence C# handed over');
    assert.equal(flushes, 2, 'Reset cannot flush while its earlier read remains in flight');
    publish(afterReset, true);
    assert.deepEqual(receiptIdentity(posted().readIdentity!), receiptIdentity(beforeReset.identity), 'Reset keeps the in-flight publication');
    await self.onmessage({ data: { readAcknowledged: receipt(beforeReset) } });
    assert.deepEqual(receipts.at(-1), receiptIdentity(beforeReset.identity), 'the delayed pre-Reset receipt reaches managed accounting');
    assert.deepEqual(receiptIdentity(posted().readIdentity!), receiptIdentity(afterReset.identity), 'the post-Reset publication drains afterwards');
    await self.onmessage({ data: { readAcknowledged: receipt(afterReset) } });
    assert.equal(flushes, 3, 'Reset observation flushes once both reads retire');
    const nextRun = self.onmessage({ data: { bytes: new Uint8Array(72) } });
    await Promise.resolve();
    release('');
    await nextRun;
    assert.equal(messages.filter(item => item.failure).length, failuresBefore, 'the recovered transport accepts the next Run');

    // Story 9A.3 negative control: the deleted raw stall flag and raw memory channel are unknown envelopes, refused by name
    // through the typed rejection; nothing reaches the ledger, the dispatcher or a stall setter.
    const receiptsBefore = receipts.length;
    for (const [data, detail] of [[{ reliableStalled: true }, 'reliableStalled'], [{ reliableStalled: false }, 'reliableStalled'],
        [{ memoryRequest: new Uint8Array(64) }, 'memoryRequest'], [{ memoryResult: new Uint8Array(128) }, 'memoryResult']]) {
        await self.onmessage({ data });
        assert.equal(messages.at(-1)!.rejected, true);
        assert.equal(messages.at(-1)!.detail, 'Unsupported worker envelope: ' + detail);
    }
    assert.equal(receipts.length, receiptsBefore);
    assert.equal('SetReliableStall' in host, false, 'no stall setter exists to forward to');
    // Story 9A.23 D9: no read is reliable or retained (every one-shot occurrence is an event ring record), so the occurrence-read
    // reservation is gone and the reads behind the one in flight coalesce to the latest; an installation still waits behind it.
    assert.equal('reserveOccurrenceRead' in imports, false, 'the occurrence-read reservation is deleted');
    assert.equal('releaseOccurrenceRead' in imports, false, 'the occurrence-read release is deleted');
    const held = publication(100n), latest = publication(105n);
    publish(held, false);
    for (const skipped of [101n, 102n, 103n, 104n]) publish(publication(skipped), false);
    publish(latest, false);
    const controlsBefore = messages.filter(item => item.scheduleControl).length;
    imports.scheduleControl(new Uint8Array([7]), WorkshopRuntimeRole.Browser);
    assert.equal(messages.filter(item => item.scheduleControl).length, controlsBefore);
    assert.equal(posted().readIdentity!.length, 24, 'the worker posts the C# receipt identity with its read');
    await self.onmessage({ data: { readAcknowledged: posted().readIdentity } });
    assert.equal(new DataView(posted().read!.buffer).getBigUint64(0, true), 105n, 'the reads behind the one in flight coalesce to the latest');
    assert.equal(messages.filter(item => item.scheduleControl).length, controlsBefore,
        'installation cannot overtake the final endpoint');
    await self.onmessage({ data: { readAcknowledged: receipt(latest) } });
    assert.equal(messages.filter(item => item.scheduleControl).length, controlsBefore + 1);
    imports.dispose();
    const receiptsAtDisposal = receipts.length;
    await self.onmessage({ data: { readAcknowledged: receipt(publication(300n)) } });
    assert.equal(receipts.length, receiptsAtDisposal, 'a disposed worker forwards no receipt');
    assert.equal(rejectedEnvelopes.filter(item => item !== 'saturated').length, 5, 'one typed rejection per unknown envelope');
    console.log(JSON.stringify({ captureMode, passed: true, controls: ['preparationClockOverlap', 'noEarlyWorld', 'pending', 'receiptsToLedger',
        'queuedTerminal', 'activeCommand', 'matchingReceipt', 'outputFailureLogged', 'ordinaryReadNoExport', 'acknowledgementOnlyReset',
        'retiredEnvelopesRejected', 'dispose'] }));
});

test('host provider refusal closes owned startup channels without registering handlers or readiness', async () => {
    let initialized = 0, bootstrapped = 0;
    const turns = manualTurns();
    const host = {
        InitializeHost: () => { initialized++; throw new Error('Core: ProviderUnavailable'); },
        Bootstrap: () => { bootstrapped++; return new Uint8Array(16); }
    };
    const boundary = await loadWorker(host, turns.globals);
    assert.equal(initialized, 1);
    assert.equal(bootstrapped, 0);
    assert.equal(boundary.closed, 1);
    assert.deepEqual(turns.closed.sort(), ['port1', 'port2']);
    assert.equal(boundary.messages.filter(message => message.awaitingBootstrap || message.ready).length, 0);
    assert.equal(boundary.messages.filter(message => message.failure).length, 1);
    assert.match(boundary.messages.find(message => message.failure)!.detail!, /Core: ProviderUnavailable/);
    await assert.rejects(boundary.self.onmessage({ data: {} }), /Worker has not installed its message handler/);
});

test('capture metadata mismatch refuses before session bootstrap', async () => {
    let initialized = 0, captures = 0, bootstrapped = 0;
    const host = {
        InitializeHost: () => { initialized++; },
        CaptureMode: () => { assert.equal(initialized, 1); captures++; return WorkshopCaptureMode.Production; },
        Bootstrap: () => { bootstrapped++; return new Uint8Array(16); }
    };
    const boundary = await loadWorker(host);
    await boundary.self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Diagnostic,
        clockRing: clockRing.createClockRing(), poseRing: new SharedArrayBuffer(3 * (16 + 16 * 64)) } });
    assert.equal(captures, 1);
    assert.equal(bootstrapped, 0);
    assert.equal(boundary.messages.filter(message => message.ready).length, 0);
    assert.match(boundary.messages.find(message => message.failure)!.detail!, /capture modes differ/);
});

// A slow clock master: a running check it does not answer within the shared budget is counted as missed, never a failure. The
// session keeps beating and checking, and once the master serves the stale request, the next check consumes that late answer
// unread and completes on its own exchange.
test('a slow clock master costs counted missed checks, never a failure, and the session continues', async () => {
    const derivation = derivationHost();
    const host = { ...derivation, InitializeHost: () => {}, CaptureMode: () => WorkshopCaptureMode.Production, Bootstrap: () => new Uint8Array(16),
        AnimationPeer: () => new Uint8Array(64), PrepareGpu: () => new Promise<void>(() => {}) };
    const boundary = await loadWorker(host);
    const { self, messages, master } = boundary;
    // The master answers every startup exchange, then no running one.
    master.answering = () => derivation.record.qualified < 16;
    const sessionClock = clockRing.createClockRing(), beats = () => clockRing.heartbeat(clockRing.attachClockRing(sessionClock));
    self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Production, clockRing: sessionClock, poseRing: new SharedArrayBuffer(3 * (16 + 16 * 64)) } });
    await boundary.ready;
    boundary.tick(); boundary.tick(); assert.equal(derivation.record.missed, 2);
    assert.ok(derivation.record.missed > 0);
    assert.equal(derivation.record.checks, 0, 'no check completed without its master');
    assert.equal(messages.filter(message => message.failure).length, 0, 'a missed check is never a session failure');
    const beatsWhileSlow = beats();
    assert.ok(beatsWhileSlow >= derivation.record.missed, 'every missed check turn still beats the heartbeat');
    master.answering = () => true;
    master.serve();
    boundary.tick(); assert.ok(derivation.record.checks > 0);
    assert.ok(beats() > beatsWhileSlow, 'the worker loop kept running its check turns');
    const beforeTicks = beats();
    boundary.imports.beat(); boundary.imports.beat();
    assert.equal(beats() - beforeTicks, 2, 'each beat of the run loop reaches the page, also while no check turn runs');
    assert.equal(messages.filter(message => message.failure).length, 0);
    boundary.imports.dispose();
    console.log(JSON.stringify({ slowMasterMissesAreCounted: true }));
});

// Defect: a check that rests on its last answer, not its best one, measures the clock with a slow exchange although it had a fast one.
for (const [name, slow] of [['first', 0], ['second', 1]] as const)
test(`a check whose ${name} answer is the slower one rests on the other`, async () => {
    const derivation = derivationHost(), widths: number[] = [];
    let reading = 1;
    const boundary = await loadWorker({ ...derivation, InitializeHost: () => {}, CaptureMode: () => WorkshopCaptureMode.Production,
        Bootstrap: () => new Uint8Array(16), AnimationPeer: () => new Uint8Array(64), PrepareGpu: () => new Promise<void>(() => {}),
        CheckClockDerivation: exchange => {
            const view = new DataView(exchange.buffer, exchange.byteOffset, exchange.byteLength);
            widths.push(Number(view.getBigInt64(16, true) - view.getBigInt64(0, true)) / 1e6); return new Uint8Array();
        } }, {}, { nativeNow: () => (reading += ClockStepMilliseconds) });
    void boundary.self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Production,
        clockRing: clockRing.createClockRing(), poseRing: new SharedArrayBuffer(3 * (16 + 16 * 64)) } });
    await boundary.ready;
    let asked = 0;
    boundary.master.waited = () => { if (asked++ === slow) reading += 0.5; };
    boundary.tick();
    assert.equal(asked, 2);
    assert.equal(widths.length, 1);
    assert.ok(widths[0] < 1.3, `the check rests on an exchange of ${widths[0]} ms`);
    boundary.imports.dispose();
});

// Defect: a device on which the clocks take long shows "Starting the workshop" without a reason, and the player reloads in vain.
test('a start that waits long for its clocks says so once and then completes', async () => {
    const derivation = derivationHost();
    let answersInTime = false;
    const boundary = await loadWorker({ ...derivation, QualifyClockDerivation: exchange => { if (answersInTime) derivation.QualifyClockDerivation(exchange); },
        InitializeHost: () => {}, CaptureMode: () => WorkshopCaptureMode.Production,
        Bootstrap: () => new Uint8Array(16), AnimationPeer: () => new Uint8Array(64), PrepareGpu: () => new Promise<void>(() => {}) });
    const told = () => boundary.messages.filter(message => message.matchingClocks).length;
    void boundary.self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Production,
        clockRing: clockRing.createClockRing(), poseRing: new SharedArrayBuffer(3 * (16 + 16 * 64)) } });
    assert.equal(told(), 0);
    while (told() === 0) await new Promise(resolve => setImmediate(resolve));
    for (let turn = 0; turn < 100; turn++) await new Promise(resolve => setImmediate(resolve));
    assert.equal(told(), 1);
    answersInTime = true;
    await boundary.ready;
    assert.deepEqual(boundary.messages.filter(message => message.failure), []);
    boundary.imports.dispose();
});

// Defect: answers that come in time but do not agree leave the event loop no turn, so the player reads no reason and nothing else is heard.
test('a start whose clocks do not agree for long says so once and then completes', async () => {
    const derivation = derivationHost();
    let agree = false, asked = 0;
    const boundary = await loadWorker({ ...derivation, QualifyClockDerivation: exchange => {
        assert.ok(++asked < 200_000, 'the start left the event loop no turn');
        if (agree) derivation.QualifyClockDerivation(exchange);
    }, InitializeHost: () => {}, CaptureMode: () => WorkshopCaptureMode.Production,
        Bootstrap: () => new Uint8Array(16), AnimationPeer: () => new Uint8Array(64), PrepareGpu: () => new Promise<void>(() => {}) });
    const told = () => boundary.messages.filter(message => message.matchingClocks).length;
    const failures = () => boundary.messages.filter(message => message.failure);
    void boundary.self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Production,
        clockRing: clockRing.createClockRing(), poseRing: new SharedArrayBuffer(3 * (16 + 16 * 64)) } });
    while (told() === 0 && failures().length === 0) await new Promise(resolve => setImmediate(resolve));
    for (let turn = 0; turn < 100; turn++) await new Promise(resolve => setImmediate(resolve));
    assert.deepEqual(failures(), []);
    assert.equal(told(), 1);
    agree = true;
    await boundary.ready;
    assert.deepEqual(failures(), []);
    boundary.imports.dispose();
});

// Defect: a start without a time limit waits for ever on a clock context that has failed. Correct: its error ends the start.
for (const [name, answering] of [['before it answers', false], ['after only slow answers', true]] as const)
test(`a clock context that fails ${name} ends the start with its reason`, async () => {
    const derivation = derivationHost();
    let slowAnswers = 0;
    const boundary = await loadWorker({ ...derivation, QualifyClockDerivation: () => { slowAnswers++; },
        InitializeHost: () => {}, CaptureMode: () => WorkshopCaptureMode.Production,
        Bootstrap: () => new Uint8Array(16), AnimationPeer: () => new Uint8Array(64) });
    boundary.master.answering = () => answering;
    const starting = boundary.self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Production,
        clockRing: clockRing.createClockRing(), poseRing: new SharedArrayBuffer(3 * (16 + 16 * 64)) } });
    while (slowAnswers + derivation.record.startupMissed < 1000) await new Promise(resolve => setImmediate(resolve));
    const failures = () => boundary.messages.filter(message => message.failure).map(message => message.detail);
    assert.deepEqual(failures(), [], 'slowness alone is not a failure');
    boundary.master.fail('the clock context ran out of memory');
    await starting;
    assert.deepEqual(failures(), ['Clock master failed: the clock context ran out of memory']);
    assert.equal(boundary.closed, 1);
});
// Defect: the script of the clock does not arrive, and the player gets no advice for a missing file. The page takes the first reason that it hears.
for (const [name, message, fileFailure] of [['whose script does not arrive is a missing file', undefined, true], ['that throws is not', 'A line of the clock threw.', false]] as const)
    test(`a clock context ${name}`, async () => {
        const LostWorker = class {
            onerror?: (event: unknown) => void;
            constructor() { queueMicrotask(() => this.onerror?.({ message })); }
            postMessage() {}
            terminate() {}
        };
        const boundary = await loadWorker({ ...derivationHost(), InitializeHost: () => {}, CaptureMode: () => WorkshopCaptureMode.Production,
            Bootstrap: () => new Uint8Array(16), AnimationPeer: () => new Uint8Array(64) }, { Worker: LostWorker });
        await boundary.self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Production,
            clockRing: clockRing.createClockRing(), poseRing: new SharedArrayBuffer(3 * (16 + 16 * 64)) } });
        const first = boundary.messages.find(posted => posted.failure);
        assert.ok(first); assert.equal(first.fileFailure === true, fileFailure);
        assert.ok(first.detail?.includes(message ?? 'clock of the simulation could not be loaded'));
        assert.equal(boundary.closed, 1);
    });

// Story 9A.3: a receipt the managed ledger refuses (a mismatched, duplicate or unpublished one) is a typed rejection reported
// through the failure envelope, never a silent return; the session is retired, so no later read or receipt is handled.
test('a receipt the managed ledger refuses is a failure and retires the session', async () => {
    const forwarded: ReturnType<typeof receiptIdentity>[] = [];
    const host = {
        InitializeHost: () => {}, ...envelopeRejections([]),
        AcknowledgeRead: (receipt: Uint8Array) => {
            forwarded.push(receiptIdentity(receipt));
            throw new Error('ReadReceiptRejectedException: Publication 1 was never published in the managed ledger.');
        }
    };
    const { self, messages, imports } = await loadWorker(host);
    const identity = new Uint8Array(24); identity.fill(7, 0, 16); identity[16] = 1;
    const poseOwner = new Uint8Array(16); new DataView(poseOwner.buffer).setBigUint64(0, 1n, true); new DataView(poseOwner.buffer).setBigUint64(8, 1n, true);
    imports.preparePose(poseOwner, 0, 16); imports.commitPose(poseOwner);
    imports.publish(new Uint8Array(8), identity, new Uint8Array(16), false, true);
    assert.equal(messages.filter(item => item.read).length, 1);
    await self.onmessage({ data: { readAcknowledged: identity.slice() } });
    const failure = messages.find(item => item.failure);
    assert.match(failure?.detail ?? '', /ReadReceiptRejectedException: Publication 1 was never published/);
    await self.onmessage({ data: { readAcknowledged: identity.slice() } });
    assert.equal(forwarded.length, 1, 'the retired session forwards no later receipt');
    console.log(JSON.stringify({ refusedReceiptIsAFailure: true }));
});

enum FlightReceipt { Exact, Queued, ForeignSession, BlockedQueued, BlockedForeign }
for (const kind of Object.values(FlightReceipt).filter(kind => typeof kind === 'number')) {
    test('worker binds the receipt to its posted flight ' + FlightReceipt[kind], async () => {
        const forwarded: ReturnType<typeof receiptIdentity>[] = [];
        const dispatched: number[] = [], rejected: (string[] | string)[] = [];
        let readyWriter!: (key: string) => void;
        const { self, messages, imports } = await loadWorker({
            InitializeHost: () => {}, ...envelopeRejections(rejected),
            AcknowledgeRead: receipt => forwarded.push(receiptIdentity(receipt)),
            Dispatch: bytes => {
                dispatched.push(bytes[0]);
                return bytes[0] === 3 ? new Promise<string>(resolve => { readyWriter = resolve; }) : Promise.resolve('');
            }
        });
        const pose = new Uint8Array(16); pose[0] = 1; pose[8] = 1;
        imports.preparePose(pose, 0, 16); imports.commitPose(pose);
        const identity = new Uint8Array(24);
        new DataView(identity.buffer).setBigUint64(0, 41n, true);
        const sequence = 9_007_199_254_740_992n;
        new DataView(identity.buffer).setBigUint64(16, sequence, true);
        const queued = identity.slice();
        new DataView(queued.buffer).setBigUint64(16, sequence + 1n, true);
        const foreign = identity.slice(); foreign[8] = 1;
        const blocked = kind === FlightReceipt.BlockedQueued || kind === FlightReceipt.BlockedForeign;
        const writer = blocked ? self.onmessage({ data: { bytes: new Uint8Array([3]) } }) : undefined;
        if (blocked) imports.reserveAcknowledgement(new Uint8Array([3]), new Uint8Array([3, 0, 0, 0, 0, 0, 0, 0]), false, true);
        else imports.publish(new Uint8Array([1]), identity, new Uint8Array(16), false, true);
        imports.publish(new Uint8Array([2]), queued, new Uint8Array(16), false, true);
        imports.scheduleControl(new Uint8Array([3]), WorkshopRuntimeRole.Browser);
        const fixtures = {
            [FlightReceipt.Exact]: identity, [FlightReceipt.Queued]: queued, [FlightReceipt.ForeignSession]: foreign,
            [FlightReceipt.BlockedQueued]: queued, [FlightReceipt.BlockedForeign]: foreign
        } satisfies Record<FlightReceipt, Uint8Array>;
        const reads = () => messages.flatMap(item => item.readIdentity ? [receiptIdentity(item.readIdentity)] : []);
        const controls = () => messages.filter(item => item.scheduleControl).length;
        await self.onmessage({ data: { readAcknowledged: fixtures[kind] } });
        if (kind === FlightReceipt.Exact) {
            assert.deepEqual(forwarded, [receiptIdentity(identity)]);
            assert.deepEqual(reads(), [receiptIdentity(identity), receiptIdentity(queued)]);
            assert.equal(controls(), 0);
            await self.onmessage({ data: { readAcknowledged: queued } });
            assert.deepEqual(forwarded, [receiptIdentity(identity), receiptIdentity(queued)]);
            assert.equal(controls(), 1);
            assert.equal(messages.filter(item => item.failure).length, 0);
        } else {
            assert.deepEqual(forwarded, []);
            assert.deepEqual(reads(), blocked ? [] : [receiptIdentity(identity)]);
            assert.equal(controls(), 0);
            assert.match(messages.at(-1)?.detail ?? '', /does not own the posted flight/);
            await self.onmessage({ data: { bytes: new Uint8Array([4]) } });
            await self.onmessage({ data: { readAcknowledged: identity } });
            await self.onmessage({ data: { retired: new Uint8Array(1) } });
            readyWriter?.('3');
            await writer;
            assert.deepEqual(dispatched, blocked ? [3] : []);
            assert.deepEqual(rejected, []);
            assert.deepEqual(forwarded, []);
            assert.deepEqual(reads(), blocked ? [] : [receiptIdentity(identity)]);
            assert.equal(messages.filter(item => item.acknowledgement || item.scheduleControl).length, 0);
            assert.equal(messages.filter(item => item.failure).length, 1);
        }
        imports.dispose();
    });
}

enum TerminalReceipt { Read, DuplicatePort, TransferClockRegression, Good }

for (const route of Object.values(TerminalReceipt).filter(route => typeof route === 'number')) {
    test('one worker terminal action for ' + TerminalReceipt[route], async () => {
        let readCalls = 0, commandCalls = 0, registered = 0;
        let clockReversed = false;
        const worker = await loadWorker({
            InitializeHost: () => {},
            AnimationPeer: () => { registered++; return new Uint8Array([1]); },
            ...envelopeRejections([]),
            Dispatch: async () => { commandCalls++; return ''; },
            AcknowledgeRead: () => { readCalls++; }
        }, {}, { nativeNow: () => {
            if (clockReversed) throw new Error('Native clock reversed.');
            return 1;
        } });
        const channel = new MessageChannel();
        const attached = structuredClone({ animationPort: channel.port1 }, { transfer: [channel.port1] });
        await worker.self.onmessage({ data: attached, ports: [attached.animationPort] });
        // Node's MessagePort implements this browser event slot, although its ambient type omits it.
        const port = attached.animationPort as MessagePort & { onmessage: ((event: MessageEvent) => void) | null };
        assert.equal(port.onmessage, null, 'one-way: the Simulation never listens on the Animation port');
        const closing = once(attached.animationPort, 'close', { signal: AbortSignal.timeout(5000) });
        try {
            if (route === TerminalReceipt.Good) {
                const delivered = nextScheduleControl(channel.port2);
                worker.imports.scheduleControl(new Uint8Array([1]), WorkshopRuntimeRole.Animation);
                const data = await delivered as { scheduleControl: Uint8Array };
                assert.deepEqual(Array.from(data.scheduleControl), [1]);
                assert.equal(worker.messages.filter(item => item.failure).length, 0);
                assert.equal(worker.closed, 0);
                return;
            }
            if (route === TerminalReceipt.Read)
                await worker.self.onmessage({ data: { readAcknowledged: new Uint8Array(24) } });
            else {
                const incoming = new MessageChannel();
                const moved = structuredClone({ animationPort: incoming.port1 }, { transfer: [incoming.port1] });
                try {
                    const incomingClosed = once(moved.animationPort, 'close', { signal: AbortSignal.timeout(5000) });
                    clockReversed = route === TerminalReceipt.TransferClockRegression;
                    await worker.self.onmessage({ data: moved, ports: [moved.animationPort] });
                    await incomingClosed;
                } finally { moved.animationPort.close(); incoming.port2.close(); }
            }

            await closing;
            const late = new MessageChannel();
            const transferred = structuredClone({ unexpected: late.port1 }, { transfer: [late.port1] });
            try {
                const lateClosing = once(transferred.unexpected, 'close', { signal: AbortSignal.timeout(5000) });
                await worker.self.onmessage({ data: transferred, ports: [transferred.unexpected] });
                await lateClosing;
            } finally { transferred.unexpected.close(); late.port2.close(); }

            await worker.self.onmessage({ data: { bytes: new Uint8Array([2]) } });
            await worker.self.onmessage({ data: { readAcknowledged: new Uint8Array(24) } });
            assert.equal(registered, 1);
            assertLateWorkerOutputIsClosed(worker);
            assert.equal(commandCalls, 0);
            assert.equal(readCalls, 0);
            assert.equal(worker.messages.filter(item => item.failure).length, 1);
            assert.equal(worker.closed, 1);
        } finally {
            worker.imports.dispose();
            channel.port2.close();
            await closing;
        }
    });
}

// The next schedule control on the Animation side of the port; the committed read slot posted when the port is seated comes first
// (ENGINE-ONE-WAY-INSTALL D5).
function nextScheduleControl(port: MessagePort) {
    const timeout = AbortSignal.timeout(5000);
    return new Promise<unknown>((resolve, reject) => {
        const listener = (value: unknown) => {
            if (value === null || typeof value !== 'object' || !('scheduleControl' in value)) return;
            port.off('message', listener); resolve(value);
        };
        port.on('message', listener);
        timeout.addEventListener('abort', () => { port.off('message', listener); reject(timeout.reason); }, { once: true });
    });
}

enum UnexpectedTransfer { UnknownKey, MixedEnvelope, AllowedKeys }

for (const form of [UnexpectedTransfer.UnknownKey, UnexpectedTransfer.MixedEnvelope, UnexpectedTransfer.AllowedKeys]) test(
    `unexpected transfer closes only unowned ports for ${UnexpectedTransfer[form]}`, async () => {
    const rejected: (string[] | string)[] = [];
    const worker = await loadWorker({
        InitializeHost: () => {}, AnimationPeer: () => new Uint8Array([1]),
        ...envelopeRejections(rejected)
    });
    const incumbent = new MessageChannel();
    const attached = structuredClone({ animationPort: incumbent.port1 }, { transfer: [incumbent.port1] });
    const incoming = Array.from({ length: form === UnexpectedTransfer.UnknownKey ? 1 : 2 }, () => new MessageChannel());
    const transfers = incoming.map(channel => channel.port1);
    const payload = form === UnexpectedTransfer.AllowedKeys ? { readAcknowledged: new Uint8Array(24) }
        : form === UnexpectedTransfer.MixedEnvelope ? { animationPort: transfers[0], unexpected: transfers[1] }
        : { unexpected: transfers[0] };
    const refusedKey = form === UnexpectedTransfer.AllowedKeys ? 'readAcknowledged' : 'unexpected';
    const event = structuredClone({ data: payload, ports: transfers }, { transfer: transfers });
    try {
        await worker.self.onmessage({ data: attached, ports: [attached.animationPort] });
        const closed = event.ports.map(port => once(port, 'close', { signal: AbortSignal.timeout(5000) }));
        await worker.self.onmessage(event);
        await Promise.all(closed);
        assert.deepEqual(rejected, [[refusedKey]]);
        assert.deepEqual(worker.messages.filter(item => item.rejected), [
            { rejected: true, detail: 'Unsupported worker envelope: ' + refusedKey }
        ]);

        // The incumbent Animation port still carries the Simulation's one-way controls.
        const delivered = nextScheduleControl(incumbent.port2);
        worker.imports.scheduleControl(new Uint8Array([7]), WorkshopRuntimeRole.Animation);
        const data = await delivered as { scheduleControl: Uint8Array };
        assert.deepEqual(Array.from(data.scheduleControl), [7]);
        assert.equal(worker.messages.filter(item => item.failure).length, 0);
        assert.equal(worker.closed, 0);
    } finally {
        worker.imports.dispose();
        incumbent.port2.close();
        for (const port of event.ports) port.close();
        for (const channel of incoming) channel.port2.close();
    }
});

function assertLateWorkerOutputIsClosed(worker: Awaited<ReturnType<typeof loadWorker>>) {
    const posted = worker.messages.length;
    worker.imports.retire('late terminal notification');
    worker.imports.observation(new Uint8Array([1]));
    worker.imports.publish(new Uint8Array([1]), new Uint8Array(24), new Uint8Array(16), false, true);
    worker.imports.scheduleControl(new Uint8Array([1]), WorkshopRuntimeRole.Browser);
    assert.equal(worker.messages.length, posted);
}

// Story 9A.3: the memory query travels the command transport like every command (one typed buffer for the managed decoder, its
// acknowledgement keyed by its sequence); a third outstanding command is refused with its typed reason, never dispatched.
test('the memory query travels the command transport and a third outstanding command is refused', async () => {
    const dispatched: { length: number; first: number }[] = [], rejected: (string[] | string)[] = [], releases: ((sequence: string) => void)[] = [];
    const host = {
        InitializeHost: () => {}, ...envelopeRejections(rejected),
        Dispatch: (bytes: Uint8Array) => {
            dispatched.push({ length: bytes.length, first: bytes[0] });
            return new Promise<string>(resolve => { releases.push(resolve); });
        }
    };
    const { self, messages, imports } = await loadWorker(host);
    const query = new Uint8Array([0x51, 0x4d, 0x0c, 0x00]), other = new Uint8Array([1, 2, 3]);
    const first = self.onmessage({ data: { bytes: query } });
    const second = self.onmessage({ data: { bytes: other } });
    await self.onmessage({ data: { bytes: new Uint8Array([9]) } });
    assert.deepEqual(dispatched, [{ length: 4, first: 0x51 }, { length: 3, first: 1 }], 'the query buffer reaches the managed decoder unchanged');
    assert.equal(messages.at(-1)!.detail, 'The Workshop command transport already holds its two outstanding commands.');
    assert.deepEqual(rejected, ['saturated']);
    const sequence = new Uint8Array(8); sequence[0] = 1;
    imports.reserveAcknowledgement(new Uint8Array(16), sequence, false, false);
    releases[0]('1');
    await first;
    assert.equal(new DataView(messages.at(-1)!.sequence!.buffer).getBigUint64(0, true), 1n, 'its acknowledgement carries its sequence');
    releases[1]('');
    await second;
    console.log(JSON.stringify({ memoryQueryOnCommandTransport: true }));
});

test('authority reservation brackets coalesced reads and controls drain only earlier reads', async () => {
    const ready = new Map<number, (sequence: string) => void>();
    const { self, messages, imports } = await loadWorker({
        InitializeHost: () => {}, ...envelopeRejections([]),
        AcknowledgeRead: () => {}, Dispatch: bytes => new Promise<string>(resolve => { ready.set(bytes[0], resolve); })
    });
    const pose = new Uint8Array(16); pose[0] = 1; pose[8] = 1;
    imports.preparePose(pose, 0, 16); imports.commitPose(pose);
    const identity = (n: bigint) => {
        const key = new Uint8Array(24);
        new DataView(key.buffer).setBigUint64(16, n, true);
        return key;
    };
    const publish = (n: bigint) => imports.publish(new Uint8Array([Number(n)]), identity(n), new Uint8Array(16), false, true);
    const seen = () => messages.flatMap(message => message.readIdentity
        ? ['read ' + new DataView(message.readIdentity.buffer).getBigUint64(16, true)]
        : message.acknowledgement ? ['ack ' + message.acknowledgement[0]]
        : message.scheduleControl ? ['control ' + message.scheduleControl[0]] : []);
    const drain = (n: bigint) => self.onmessage({ data: { readAcknowledged: identity(n) } });
    publish(1n); publish(2n); publish(3n);
    const dispatch = self.onmessage({ data: { bytes: new Uint8Array([1]) } });
    imports.reserveAcknowledgement(new Uint8Array([8]), new Uint8Array([1, 0, 0, 0, 0, 0, 0, 0]), false, true);
    publish(4n); publish(5n);
    imports.scheduleControl(new Uint8Array([9]), WorkshopRuntimeRole.Browser);
    publish(6n); publish(7n);
    const refusal = self.onmessage({ data: { bytes: new Uint8Array([2]) } });
    imports.reserveAcknowledgement(new Uint8Array([10]), new Uint8Array([2, 0, 0, 0, 0, 0, 0, 0]), false, false);
    ready.get(2)!('2');
    await refusal;
    assert.deepEqual(seen(), ['read 1']);
    await drain(1n);
    assert.deepEqual(seen(), ['read 1', 'read 3']);
    await drain(3n);
    assert.deepEqual(seen(), ['read 1', 'read 3'], 'later snapshots cannot cross an unready writer');
    ready.get(1)!('1');
    await dispatch;
    assert.deepEqual(seen(), ['read 1', 'read 3', 'ack 8', 'read 5']);
    await drain(5n);
    const beforeLateRead = ['read 1', 'read 3', 'ack 8', 'read 5', 'control 9', 'ack 10', 'read 7'];
    assert.deepEqual(seen(), beforeLateRead);
    publish(8n); publish(9n);
    const busy = self.onmessage({ data: { bytes: new Uint8Array([3]) } });
    imports.reserveAcknowledgement(new Uint8Array([11]), new Uint8Array([3, 0, 0, 0, 0, 0, 0, 0]), false, false);
    ready.get(3)!('3');
    await busy;
    assert.deepEqual(seen(), [...beforeLateRead, 'ack 11'], 'a no-write reply can overtake a queued Read but neither barrier');
    await drain(7n);
    assert.deepEqual(seen(), [...beforeLateRead, 'ack 11', 'read 9']);
    await drain(9n);
    imports.dispose();
});

test('a failed tick keeps only its latest successful physical witness ahead of the successor control', async () => {
    const { self, messages, imports } = await loadWorker({
        InitializeHost: () => {}, ...envelopeRejections([]), AcknowledgeRead: () => {}
    });
    const pose = new Uint8Array(16); pose[0] = 1; pose[8] = 1;
    imports.preparePose(pose, 0, 16); imports.commitPose(pose);
    const identity = (n: number) => {
        const key = new Uint8Array(24);
        new DataView(key.buffer).setBigUint64(16, BigInt(n), true);
        return key;
    };
    const publish = (n: number, committed: boolean) =>
        imports.publish(new Uint8Array([n]), identity(n), new Uint8Array(16), false, committed);
    const seen = () => messages.flatMap(message => message.readIdentity
        ? ['read ' + new DataView(message.readIdentity.buffer).getBigUint64(16, true)]
        : message.scheduleControl ? ['control ' + message.scheduleControl[0]] : []);
    const drain = (n: number) => self.onmessage({ data: { readAcknowledged: identity(n) } });
    publish(1, true); publish(2, true); publish(3, true); publish(4, false); publish(5, false);
    imports.scheduleControl(new Uint8Array([6]), WorkshopRuntimeRole.Browser);
    publish(7, true); publish(8, true);
    assert.deepEqual(seen(), ['read 1']);
    await drain(1);
    assert.deepEqual(seen(), ['read 1', 'read 3']);
    await drain(3);
    assert.deepEqual(seen(), ['read 1', 'read 3', 'read 5']);
    await drain(5);
    assert.deepEqual(seen(), ['read 1', 'read 3', 'read 5', 'control 6', 'read 8']);
    await drain(8);
    imports.dispose();
});

test('command acknowledgements keep their producing schedule through read drainage', async () => {
    const releases = new Map<number, (sequence: string) => void>();
    const host = {
        InitializeHost: () => {},
        ...envelopeRejections([]), AcknowledgeRead: () => {},
        Dispatch: (bytes: Uint8Array) => new Promise<string>(resolve => { releases.set(bytes[0], resolve); })
    };
    const { self, messages, imports } = await loadWorker(host);
    const dispatch = (command: number) => self.onmessage({ data: { bytes: new Uint8Array([command]) } });
    const sequence = (command: number) => new Uint8Array([command, 0, 0, 0, 0, 0, 0, 0]);
    const reserve = (command: number, owner: number) => imports.reserveAcknowledgement(new Uint8Array([owner]), sequence(command), false, false);
    const delivery = () => messages.flatMap(message => message.acknowledgement
        ? [{ command: message.sequence![0], owner: message.acknowledgement[0] }]
        : message.scheduleControl ? [{ owner: message.scheduleControl[0] }] : []);
    const first = dispatch(1);
    reserve(1, 10);
    const second = dispatch(2);
    imports.scheduleControl(new Uint8Array([20]), WorkshopRuntimeRole.Browser);
    await dispatch(3);
    assert.equal(messages.at(-1)!.rejected, true);
    assert.deepEqual(delivery(), []);

    releases.get(1)!('1');
    await first;
    assert.deepEqual(delivery(), [{ command: 1, owner: 10 }, { owner: 20 }]);
    const third = dispatch(3);
    assert.ok(releases.has(3), 'the exact original dispatch slot is reusable while the second remains unresolved');

    const pose = new Uint8Array(16); pose[0] = 1; pose[8] = 1;
    imports.preparePose(pose, 0, 16); imports.commitPose(pose);
    const readIdentity = new Uint8Array(24); readIdentity[0] = 7; readIdentity[16] = 1;
    imports.publish(new Uint8Array(8), readIdentity, new Uint8Array(16), false, true);
    imports.scheduleControl(new Uint8Array([30]), WorkshopRuntimeRole.Browser);
    reserve(3, 30);
    releases.get(3)!('3');
    await third;
    assert.deepEqual(delivery(), [{ command: 1, owner: 10 }, { owner: 20 }]);
    await self.onmessage({ data: { readAcknowledged: readIdentity } });
    assert.deepEqual(delivery(), [{ command: 1, owner: 10 }, { owner: 20 }, { owner: 30 }, { command: 3, owner: 30 }]);
    releases.get(2)!('');
    await second;
    const settled = delivery();
    const retiring = dispatch(4);
    reserve(4, 40);
    imports.dispose();
    releases.get(4)!('4');
    await retiring;
    assert.deepEqual(delivery(), settled, 'retirement discards the reservation before its delivery');
    assert.equal(messages.filter(message => message.failure).length, 0);
});

enum ReservationOrder { Fifo, RetirementBeforeDispose, DisposeBeforeRetirement }
for (const order of [ReservationOrder.Fifo, ReservationOrder.RetirementBeforeDispose, ReservationOrder.DisposeBeforeRetirement])
test(`ordered terminal reservations and disposal retirement (${ReservationOrder[order]})`, async () => {
    const ready = new Map<number, (key: string) => void>();
    const host = {
        InitializeHost: () => {}, ...envelopeRejections([]),
        Dispatch: (bytes: Uint8Array) => new Promise<string>(resolve => { ready.set(bytes[0], resolve); })
    };
    const { self, messages, imports } = await loadWorker(host);
    const dispatch = (key: number) => self.onmessage({ data: { bytes: new Uint8Array([key]) } });
    function reserve(sequence: bigint, outcome: CommandOutcome, phase: SimulationPhase, projection: bigint) {
        const identity = new Uint8Array(8);
        new DataView(identity.buffer).setBigUint64(0, sequence, true);
        const builder = new Builder(64);
        const session = WorkshopResponse.createSessionVector(builder, new Uint8Array(16).fill(1));
        WorkshopResponse.startWorkshopResponse(builder);
        WorkshopResponse.addSequence(builder, sequence);
        WorkshopResponse.addOutcome(builder, outcome);
        WorkshopResponse.addPhase(builder, phase);
        WorkshopResponse.addProjection(builder, projection);
        WorkshopResponse.addEpoch(builder, 1n);
        WorkshopResponse.addCadence(builder, 1n);
        WorkshopResponse.addMasterGeneration(builder, 1n);
        WorkshopResponse.addSession(builder, session);
        if (outcome === CommandOutcome.Rejected) WorkshopResponse.addReason(builder, 9); // StaleGeneration at the wire boundary.
        WorkshopResponse.addCapture(builder, ClockStamp.createClockStamp(builder, 0n, 0n, 2)); // SimulationMonotonic.
        WorkshopResponse.addPhysicalCommit(builder, PhysicalCommitRevisionRecord.createPhysicalCommitRevisionRecord(builder, 0n));
        builder.finish(WorkshopResponse.endWorkshopResponse(builder), rootIdentifier(WireRootIdentifier.WorkshopResponse), true);
        imports.reserveAcknowledgement(builder.asUint8Array(), identity, false, false);
    }
    const a = 9_007_199_254_740_993n, b = a + 1n;
    const first = dispatch(1);
    if (order === ReservationOrder.Fifo) reserve(a, CommandOutcome.Applied, SimulationPhase.Running, 3n);
    const second = dispatch(2);
    if (order === ReservationOrder.Fifo) reserve(b, CommandOutcome.Rejected, SimulationPhase.Building, 4n);
    else reserve(b, CommandOutcome.Applied, SimulationPhase.Disposed, 3n);
    const delivered = () => messages.flatMap(message => {
        if (!message.acknowledgement || !message.sequence) return [];
        const response = WorkshopResponse.getRootAsWorkshopResponse(openFrame(message.acknowledgement, WireRootIdentifier.WorkshopResponse));
        const key = new DataView(message.sequence.buffer, message.sequence.byteOffset, message.sequence.byteLength).getBigUint64(0, true);
        return [{ key, sequence: response.sequence(), outcome: response.outcome(), phase: response.phase(), projection: response.projection() }];
    });
    if (order === ReservationOrder.Fifo) {
        ready.get(2)!(b.toString());
        await second;
        assert.deepEqual(delivered(), []);
        ready.get(1)!(a.toString());
        await first;
        assert.deepEqual(delivered(), [
            { key: a, sequence: a, outcome: CommandOutcome.Applied, phase: SimulationPhase.Running, projection: 3n },
            { key: b, sequence: b, outcome: CommandOutcome.Rejected, phase: SimulationPhase.Building, projection: 4n }
        ]);
    } else {
        // Managed dispatch returns no reservation for the Step retired by Dispose.
        if (order === ReservationOrder.RetirementBeforeDispose) {
            ready.get(1)!('');
            await first;
            assert.deepEqual(delivered(), []);
        }
        ready.get(2)!(b.toString());
        await second;
        const disposed = { key: b, sequence: b, outcome: CommandOutcome.Applied, phase: SimulationPhase.Disposed, projection: 3n };
        assert.deepEqual(delivered(), [disposed], 'the exact Dispose ACK posts while the Step dispatch can still be held');
        if (order === ReservationOrder.DisposeBeforeRetirement) {
            ready.get(1)!('');
            await first;
        }
        assert.deepEqual(delivered(), [disposed]);
    }
    assert.equal(messages.filter(message => message.failure).length, 0);
    assert.ok(messages.filter(message => message.acknowledgement).every(message => !Object.hasOwn(message, 'dispatchReadbackMs')));
    imports.dispose();
});

test('incumbent publication retirement wins over its draining dispatch failure', async () => {
    let failPause!: (error: Error) => void;
    const { self, messages, imports } = await loadWorker({
        InitializeHost: () => {}, ...envelopeRejections([]),
        Dispatch: () => new Promise<string>((_, reject) => { failPause = reject; })
    });
    const pause = self.onmessage({ data: { bytes: new Uint8Array([1]) } });
    imports.retire('incumbent publication failed');
    failPause(new Error('pause could not drain the publication'));
    await pause;
    const failure = messages.filter(message => message.failure);
    assert.equal(failure.length, 1);
    assert.equal(failure[0].detail, 'incumbent publication failed');
    assert.equal(messages.filter(message => message.acknowledgement || message.scheduleControl).length, 0);
});

test('a genuine managed dispatcher failure still retires the worker', async () => {
    const { self, messages } = await loadWorker({
        InitializeHost: () => {}, ...envelopeRejections([]),
        Dispatch: async () => { throw new Error('Managed execution failed'); }
    });
    await self.onmessage({ data: { bytes: new Uint8Array([1]) } });
    assert.equal(messages.filter(message => message.acknowledgement).length, 0);
    assert.match(messages.find(message => message.failure)!.detail!, /Managed execution failed/);
});

// The worker owns no WebGPU device since the pure C# WASM engine (Story 9.2b), so startup has only preparation
// rejection to control; the former device-loss control was deleted with that device path (Story 9.4b).
enum StartupControl { Reject, DisposeThenReject }
for (const control of [StartupControl.Reject, StartupControl.DisposeThenReject]) test(`startup control ${control}: a rejected preparation`, async () => {
    let rejectPreparation!: (error: Error) => void;
    const host = {
        ...derivationHost(),
        InitializeHost: () => {},
        CaptureMode: () => WorkshopCaptureMode.Production, Bootstrap: () => new Uint8Array(16),
        AnimationPeer: () => new Uint8Array(64),
        PrepareGpu: () => new Promise<void>((_, reject) => { rejectPreparation = reject; })
    };
    const boundary = await loadWorker(host);
    const pending = boundary.self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Production, clockRing: clockRing.createClockRing(),
        poseRing: new SharedArrayBuffer(3 * (16 + 16 * 64)) } });
    await boundary.ready;
    assert.equal(boundary.messages.filter(item => item.ready).length, 1);
    if (control === StartupControl.DisposeThenReject) boundary.imports.dispose();
    rejectPreparation(Error('fixture preparation rejection'));
    await pending;
    const expected = control === StartupControl.Reject ? 1 : 0;
    assert.equal(boundary.closed, expected);
    assert.equal(boundary.messages.filter(item => item.failure).length, expected);
    assertLateWorkerOutputIsClosed(boundary);
    assert.equal(boundary.messages.filter(item => item.read || item.acknowledgement).length, 0);
    console.log(JSON.stringify({ startupControl: control, passed: true }));
});

// Story 9A.2: the worker reads no command width or layout. Every byte buffer goes to the one managed decoder, which admits or
// refuses its exact framed shape; only a non-buffer envelope is the transport's own rejection.
test('every byte buffer reaches the one managed decoder', async () => {
    let dispatched = 0;
    const host = { InitializeHost: () => {}, ...envelopeRejections([]), Dispatch: async () => { dispatched++; return ''; } };
    const { self, messages } = await loadWorker(host);
    for (const width of [0, 7, 72, 70000]) await self.onmessage({ data: { bytes: new Uint8Array(width) } });
    assert.equal(dispatched, 4);
    await self.onmessage({ data: { bytes: [1, 2, 3] } });
    assert.equal(dispatched, 4);
    assert.equal(messages.filter(message => message.rejected).length, 1);
    console.log(JSON.stringify({ commandsReachTheManagedDecoder: true, dispatched: [0, 7, 72, 70000], rejected: ['array'] }));
});

// Deterministic scheduler turns for the absence controls: the worker's turn channel delivers only when the test pumps it, and its
// turn timers fire only when the test runs them, on a virtual clock. "No turn resumed" is asserted at a quiescence point, after
// every posted turn message was delivered (or dropped by a closed port, as a MessagePort drops it) and every live timer has
// fired, never after a wall-clock pause. A run that never quiesces (a delivery or timer that keeps scheduling more) fails at
// QuiescenceLimit steps instead of hanging.
const QuiescenceLimit = 1000;
function manualTurns() {
    const deliveries: number[] = [], timers = new Map<number, { callback(): void; due: number }>(), cleared = new Set<number>(), closed: string[] = [];
    let handler: ((event: { data: number }) => void) | null = null;
    let receiving = true, sending = true, nextTimer = 0, now = 0;
    class ManualTurnChannel {
        port1: { onmessage: ((event: { data: number }) => void) | null; close(): void };
        port2: { postMessage(data: number): void; close(): void };
        constructor() {
            this.port1 = { set onmessage(value) { handler = value; }, get onmessage() { return handler; },
                close: () => { receiving = false; closed.push('port1'); } };
            this.port2 = { postMessage: (data: number) => { if (sending) deliveries.push(data); }, close: () => { sending = false; closed.push('port2'); } };
        }
    }
    return {
        cleared, closed, timers,
        globals: {
            MessageChannel: ManualTurnChannel,
            setTimeout: (callback: () => void, milliseconds: number) => { const id = ++nextTimer; timers.set(id, { callback, due: now + milliseconds }); return id; },
            clearTimeout: (id: number) => { cleared.add(id); timers.delete(id); }
        },
        /** Every turn message posted so far is delivered in order, including any a delivery posts. */
        pump() {
            for (let delivered = 0; deliveries.length; delivered++) {
                assert.ok(delivered < QuiescenceLimit, 'the turn channel quiesces: deliveries keep posting turns');
                const data = deliveries.shift()!;
                if (receiving && handler) handler({ data });
            }
        },
        /** The quiescence point: every posted turn message is delivered, then every live timer fires in due-time order (the
         * virtual clock advancing to each), pumping after each. */
        quiesce() {
            this.pump();
            for (let fired = 0; timers.size; fired++) {
                assert.ok(fired < QuiescenceLimit, 'the turn timers quiesce: firing keeps arming timers');
                const [id, timer] = [...timers].sort((a, b) => a[1].due - b[1].due || a[0] - b[0])[0];
                timers.delete(id); now = timer.due; timer.callback(); this.pump();
            }
        }
    };
}

// Blind hunter 10 (Story 9.4b final round): a scheduler turn that cannot resume is reported through the failure envelope,
// never as an uncaught worker error; a disposed session resumes no queued or timed turn.
test('a scheduler turn that cannot resume is a failure envelope', async () => {
    const resumed: number[] = [];
    const host = {
        InitializeHost: () => {},
        ResumeTurn: (turn: number) => { resumed.push(turn); if (turn === 7) throw new Error('Scheduler turn 7 was never requested.'); }
    };
    const turns = manualTurns();
    const boundary = await loadWorker(host, turns.globals);
    const { messages, imports } = boundary;
    imports.scheduleTurn(7, 0);
    turns.pump();
    assert.match(messages.find(message => message.failure)?.detail ?? 'no failure envelope', /Scheduler turn failed: Error: Scheduler turn 7/);
    imports.scheduleTurn(8, 0);
    turns.quiesce();
    assert.deepEqual(resumed, [7], 'a failed session resumes no later turn');
    assert.equal(boundary.closed, 1);
    assert.equal(messages.filter(item => item.failure).length, 1);
    assertLateWorkerOutputIsClosed(boundary);
    console.log(JSON.stringify({ schedulerTurnFailureEnvelope: true }));
});
test('disposal cancels the timed and the queued scheduler turn', async () => {
    const resumed: number[] = [];
    const host = { InitializeHost: () => {}, ResumeTurn: (turn: number) => resumed.push(turn) };
    // Manual timers and turn channel: disposal must cancel the timed turn and close the channel, not merely rely on the
    // disposed guard (reviewer mutation: delete the cleanup and only the guard remains).
    const turns = manualTurns();
    const { imports } = await loadWorker(host, turns.globals);
    imports.scheduleTurn(1, 0);
    turns.pump();
    assert.deepEqual(resumed, [1], 'control: an immediate turn resumes');
    imports.scheduleTurn(2, 5); imports.scheduleTurn(3, 0);
    const timed = [...turns.timers.keys()];
    imports.dispose();
    turns.quiesce();
    assert.deepEqual(resumed, [1], 'disposal cancels the timed and the queued turn');
    assert.equal(timed.length, 1);
    assert.ok(turns.cleared.has(timed[0]), 'disposal clears the timed turn instead of leaving it to fire');
    assert.deepEqual(turns.closed.sort(), ['port1', 'port2'], 'disposal closes both ends of the turn channel');
    console.log(JSON.stringify({ disposalCancelsSchedulerTurns: true }));
});

test('nested native-clock retirement during derivation reports once and posts no late output', async () => {
    let reversed = false;
    const derivation = derivationHost();
    const host = {
        ...derivation, InitializeHost: () => {},
        CaptureMode: () => WorkshopCaptureMode.Production, Bootstrap: () => new Uint8Array(16),
        AnimationPeer: () => new Uint8Array(64), PrepareGpu: async () => {}
    };
    const ticking = tickingClock();
    const worker = await loadWorker(host, {}, { nativeNow: () => {
        if (reversed) throw new Error('Native clock reversed inside the derivation check.');
        return ticking();
    } });
    await worker.self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Production, clockRing: clockRing.createClockRing(),
        poseRing: new SharedArrayBuffer(3 * (16 + 16 * 64)) } });
    assert.equal(worker.messages.filter(item => item.ready).length, 1);
    reversed = true;
    worker.tick();
    assert.equal(worker.closed, 1);
    const failure = worker.messages.filter(item => item.failure);
    assert.equal(failure.length, 1);
    assert.match(failure[0].detail ?? '', /Native clock reversed inside/);
    assert.equal(derivation.record.checks, 0);
    assertLateWorkerOutputIsClosed(worker);
});

// A recognized transport field never makes an unknown companion field legal. Rejection is atomic.
test('a mixed envelope is rejected atomically', async () => {
    let dispatches = 0, receipts = 0;
    const host = {
        InitializeHost: () => {}, ...envelopeRejections([]),
        Dispatch: async () => { dispatches++; return ''; },
        AcknowledgeRead: () => { receipts++; }
    };
    const { self, messages } = await loadWorker(host);
    for (const data of [
        { bytes: new Uint8Array(8), memoryRequest: true },
        { readAcknowledged: new Uint8Array(24), reliableStalled: true },
        { scheduleControl: new Uint8Array(8) }
    ]) {
        await self.onmessage({ data });
        assert.equal(messages.at(-1)!.rejected, true);
        assert.match(messages.at(-1)!.detail!, /Unsupported worker envelope: (memoryRequest|reliableStalled|scheduleControl)$/);
    }
    assert.deepEqual([dispatches, receipts], [0, 0], 'mixed envelopes and the retired inbound schedule control mutate no managed state');
    console.log(JSON.stringify({ mixedEnvelopesRejectedAtomically: true }));
});

test('the observation facade freezes every nested result and exposes no command capability', async () => {
    const { registerObservation, discoverObservation } =
        await import('../../CuriousContraptions.web/wwwroot/workshop-observation.js');
    let tick = '4';
    registerObservation('101:206',
        () => ({ refusal: WorkshopObservationRefusal.None, value: {
            epoch: '2', tick, revision: '3', phase: SimulationPhase.Running, cadence: '1', projection: '2', captures: [], electrical: [], sequence: '1', publication: '2', masterGeneration: '1', sourcePulse: '4',
            outcome: CommandOutcome.Applied, reason: WorkshopRejection.None, activations: [], timers: [], contactWorks: [], memory: [], actuators: [], loads: [], logic: [], guides: [], surfaces: [], transmissions: [],
            bodies: [{ id: '7', cell: { x: 0, y: 0, z: 0 }, local: { x: 1, y: 2, z: 3 },
                velocity: { x: 0, y: 0, z: 0 }, angularVelocity: { x: 0, y: 0, z: 0 }, localCentreOfMass: { x: 0, y: 0, z: 0 }, rotation: { x: 0, y: 0, z: 0, w: 1 } }] } }),
        () => ({ refusal: WorkshopObservationRefusal.None, value: [{ ordinal: '1', sequence: '3', kind: CommandKind.Run, outcome: CommandOutcome.Applied, reason: WorkshopRejection.None, appliedToPresentation: true }] }),
        () => ({ refusal: WorkshopObservationRefusal.None, value: [{ ordinal: '9007199254740993',
            record: { category: WorkshopDiagnosticCategory.ClockSample, probe: { sessionLow: '101', sessionHigh: '206',
                generation: '1', requesterGeneration: '1', role: WorkshopRuntimeRole.Browser, sequence: '9007199254740995', sent: '9007199254740997' },
                outcome: ClockProbeOutcome.Accepted, offset: { lower: '-18446744073709551617', upper: '18446744073709551617' }, received: '9007199254740999' } }] }),
        () => ({ refusal: WorkshopObservationRefusal.None, value: '1' }),
        () => ({ refusal: WorkshopObservationRefusal.None, value: { epoch: '2', skipped: '0', records: [] } }),
        () => ({ refusal: WorkshopObservationRefusal.None }),
        () => ({ refusal: WorkshopObservationRefusal.None }));
    const port = discoverObservation()!;
    assert.equal(Object.isFrozen(port), true);
    assert.equal('execute' in port, false);
    const before = port.query();
    const value = before.value!;
    assert.throws(() => { Object.defineProperty(value.bodies[0].local, 'x', { value: 99 }); }, TypeError);
    assert.throws(() => { Object.defineProperty(value.bodies, '0', { value: {} }); }, TypeError);
    tick = '5';
    assert.equal(value.tick, '4');
    assert.equal(port.query().value!.tick, '5');
    assert.equal(port.query().value!.bodies[0].local.x, 1);
    assert.equal(Object.isFrozen(port.receipts().value), true);
    const diagnostic = port.diagnostics().value![0];
    assert.equal(diagnostic.ordinal, '9007199254740993');
    assert.equal(diagnostic.record.category, WorkshopDiagnosticCategory.ClockSample);
    if (diagnostic.record.category !== WorkshopDiagnosticCategory.ClockSample) throw new Error('Expected a typed clock sample.');
    assert.equal(diagnostic.record.probe.sequence, '9007199254740995');
    assert.equal(diagnostic.record.offset.lower, '-18446744073709551617');
    const offset = diagnostic.record.offset;
    assert.throws(() => { Object.defineProperty(offset, 'lower', { value: '0' }); }, TypeError);
});

test('client observation event exports keep two observers independent from UI through growth and Reset', async () => {
    const { poseClient } = await import('./pose-client-harness.js');
    const { eventWorker } = await import('./event-worker-harness.js');
    const { publication, publish } = await import('./event-ring-fixture.js');
    const client = await poseClient(), worker = await eventWorker();
    const delivery = (bytes: Uint8Array) => {
        const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
        return { epoch: view.getBigUint64(0, true), skipped: view.getBigUint64(8, true),
            sequences: Array.from({ length: (bytes.length - 16) / 64 }, (_, i) => view.getBigUint64(16 + i * 64, true)) };
    };
    try {
        const fast = client.api.openObservationEvents(client.id), slow = client.api.openObservationEvents(client.id);
        publish(worker.imports, publication(5n, 2, 0n, 2n)); client.deliverEvents(worker.posted.at(-1)!);
        assert.deepEqual(delivery(client.api.readObservationEvents(client.id, fast, '5')).sequences, [1n, 2n]);
        publish(worker.imports, publication(5n, 4, 2n, 4n)); client.deliverEvents(worker.posted.at(-1)!);
        assert.deepEqual(delivery(client.api.readObservationEvents(client.id, fast, '5')).sequences, [3n, 4n]);
        assert.deepEqual(delivery(client.api.readEvents(client.id, '5')).sequences, [1n, 2n, 3n, 4n]);
        assert.deepEqual(delivery(client.api.readObservationEvents(client.id, slow, '5')).sequences, [1n, 2n, 3n, 4n]);
        publish(worker.imports, publication(6n, 2, 0n, 2n)); client.deliverEvents(worker.posted.at(-1)!);
        assert.deepEqual(delivery(client.api.readObservationEvents(client.id, fast, '6')).sequences, [1n, 2n]);
        assert.deepEqual(delivery(client.api.readEvents(client.id, '6')).sequences, [1n, 2n]);
        assert.deepEqual(delivery(client.api.readObservationEvents(client.id, slow, '6')).sequences, [1n, 2n]);
        client.api.closeObservationEvents(client.id, fast);
        assert.throws(() => client.api.readObservationEvents(client.id, fast, '6'), /closed/);
        client.dispose();
        assert.throws(() => client.api.readObservationEvents(client.id, slow, '6'), /retired|client/i);
    } finally { client.dispose(); worker.imports.dispose(); }
});

test('discovery retains the same startup port and exposes its terminal failure before a replacement session', async () => {
    const { registerObservation, discoverObservation } = await import('../../CuriousContraptions.web/wwwroot/workshop-observation.js');
    let detail: string | undefined;
    registerObservation('startup', () => ({ refusal: detail ? WorkshopObservationRefusal.Retired : WorkshopObservationRefusal.NotCommitted }),
        () => ({ refusal: WorkshopObservationRefusal.None, value: [] }), () => ({ refusal: WorkshopObservationRefusal.None, value: [] }),
        () => ({ refusal: WorkshopObservationRefusal.NotCommitted }), () => ({ refusal: WorkshopObservationRefusal.NotCommitted }),
        () => ({ refusal: WorkshopObservationRefusal.ClosedCursor }), () => ({ refusal: WorkshopObservationRefusal.None, value: detail }));
    const before = discoverObservation()!;
    assert.equal(before.query().refusal, WorkshopObservationRefusal.NotCommitted);
    detail = 'bundle resource unavailable';
    assert.equal(discoverObservation(), before);
    assert.equal(before.query().refusal, WorkshopObservationRefusal.Retired);
    assert.equal(before.terminal().value, detail);
});
