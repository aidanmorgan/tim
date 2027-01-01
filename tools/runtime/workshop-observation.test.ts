import * as tickRing from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import { Builder } from 'flatbuffers';
import { AnimationDeferralCause, CommandKind, CommandOutcome, PhysicalCommitRevisionRecord, SimulationPhase, WireRootIdentifier, WorkshopCaptureMode,
    WorkshopRejection, WorkshopResponse, WorkshopRuntimeRole } from '../e2e/.wire/curious-contraptions/wire.js';
import { WorkshopDiagnosticCategory, WorkshopObservationRefusal } from '../e2e/.enums/mirrored.js';
import { present } from '../present.js';
import { openFrame, rootIdentifier } from './wire-frame.js';
import type { ManagedHost, ManagedImports } from './worker-contracts.js';
// Supplemental control of the actual shipped worker module; no gameplay outcomes are fabricated.
import assert from 'node:assert/strict';
import test from 'node:test';
import { once } from 'node:events';
import vm from 'node:vm';
import { readFile } from 'node:fs/promises';
import { setImmediate } from 'node:timers/promises';
import { MessagePort, MessageChannel } from 'node:worker_threads';
import { pathToFileURL } from 'node:url';
import { EventRingMemory } from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';

interface Posted {
    awaitingBootstrap?: boolean; ready?: boolean; tickRing?: SharedArrayBuffer; failedAttempt?: Uint8Array; acknowledgement?: Uint8Array; sequence?: Uint8Array;
    failure?: boolean; rejected?: boolean; detail?: string; scheduleControl?: Uint8Array;
}

const source = await readFile('CuriousContraptions.Simulation/wwwroot/worker.js', 'utf8');
const workerUrl = pathToFileURL('CuriousContraptions.Simulation/wwwroot/worker.js').href;
// The worker's run-loop yield channel, unreferenced so the harness process can exit once its checks complete.
class HarnessMessageChannel {
    port1: { onmessage: ((event: { data: unknown }) => void) | null; close: () => void };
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
interface WorkerEvent { data: unknown; ports?: readonly MessagePort[] }
/** The worker has done everything that it can do before something else happens. */
const settled = (): Promise<void> => setImmediate();

interface LoadedWorker {
    /** The worker's ring of ticks, as the page finds it. */
    ticks: () => tickRing.TickRingReader;
    /** The worker gets the message at once, and gives nothing back; the promise ends when it has settled. */
    self: { onmessage: (event: WorkerEvent) => Promise<void> };
    messages: Posted[]; ready: Promise<void>; readonly closed: number; readonly imports: ManagedImports;
}
async function loadWorker(host: Partial<ManagedHost>, additionalGlobals: Record<string, unknown> = {}): Promise<LoadedWorker> {
    let imports: ManagedImports | undefined;
    const messages: Posted[] = [];
    let closed = 0;
    let signalReady!: () => void;
    const ready = new Promise<void>(resolve => { signalReady = resolve; });
    const runtime = {
        setModuleImports: (_: string, methods: ManagedImports) => { imports = methods; },
        getAssemblyExports: () => Promise.resolve({ CuriousContraptions: { Simulation: { Program: host } } }),
        getConfig: () => ({ mainAssemblyName: 'BoundaryControl' })
    };
    const self: { onmessage: (event: Required<WorkerEvent>) => void; postMessage: (message: Posted, transfer?: Transferable[]) => void; close: () => void } = {
        onmessage: () => { throw new Error('Worker has not installed its message handler.'); },
        postMessage: (message, transfer = []) => { messages.push(structuredClone(message, { transfer })); if (message.ready) signalReady(); },
        close: () => { closed++; }
    };
    const context = vm.createContext({ self, Uint8Array, Float64Array, ArrayBuffer, DataView,
        MessagePort, MessageChannel: HarnessMessageChannel, console, setTimeout, clearTimeout, queueMicrotask, Promise, Error, URL, SharedArrayBuffer, Atomics, performance,
        // The worker's one interval never fires by itself, so the harness process can exit.
        setInterval: () => 1, clearInterval: () => {}, ...additionalGlobals });
    const builder: { withModuleConfig: () => object; create: () => Promise<object> } = { withModuleConfig: () => builder, create: () => Promise.resolve(runtime) };
    const dotnet = new vm.SyntheticModule(['dotnet'], function setExports() { this.setExport('dotnet', builder); }, { context });
    const eventRing = new vm.SyntheticModule(['EventRingMemory'], function setExports() { this.setExport('EventRingMemory', EventRingMemory); }, { context });
    const module = new vm.SourceTextModule(source, { context, initializeImportMeta: meta => { meta.url = workerUrl; } });
    await module.link(name => {
        if (name === '../tick-ring.js') return new vm.SyntheticModule(Object.keys(tickRing), function setExports() { for (const [key, value] of Object.entries(tickRing)) this.setExport(key, value); }, { context });
        if (name === './_framework/dotnet.js') return dotnet;
        if (name === '../event-ring-cursor.js') return eventRing;
        throw new Error('Unexpected worker import');
    });
    await module.evaluate();
    const ingress = async ({ data, ports = [] }: WorkerEvent): Promise<void> => {
        self.onmessage({ data, ports });
        await settled();
    };
    const ticks = (): tickRing.TickRingReader => {
        const reader = new tickRing.TickRingReader();
        reader.attach(present(messages.flatMap(message => message.tickRing ?? []).at(-1)));
        return reader;
    };
    return { ticks, self: { ...self, onmessage: ingress }, messages, ready, get closed() { return closed; }, get imports() { assert.ok(imports); return imports; } };
}

// Story 9A.3: the worker refuses every envelope no handler owns through the managed typed rejection, which names its keys
// (WorkerEnvelopeRejectedException); these stand-ins return the same detail the managed one does.
const envelopeRejections = (record: (string[] | string)[]): Pick<ManagedHost, 'RejectUnknownEnvelope' | 'RejectSaturatedCommand'> => ({
    RejectUnknownEnvelope: keys => { record.push([...keys]); return `Unsupported worker envelope: ${keys.length > 0 ? [...keys].join(', ') : '(no keys)'}`; },
    RejectSaturatedCommand: () => { record.push('saturated'); return 'The Workshop command transport already holds its two outstanding commands.'; }
});

for (const captureMode of [WorkshopCaptureMode.Production, WorkshopCaptureMode.Diagnostic]) {
    test(`capture mode ${captureMode}: preparation, trace output, output failure, retired envelopes and disposal`,
        async () => {
        let flushes = 0, preparations = 0, throwOutput = false;
        let initialized = false, bootstrapped = false;
        let release!: (sequence: string) => void, releasePreparation!: () => void;
        const rejectedEnvelopes: (string[] | string)[] = [], logged: string[] = [];
        const host = {
            ...envelopeRejections(rejectedEnvelopes),
            InitializeHost: () => { assert.equal(initialized, false); initialized = true; },
            CaptureMode: () => { assert.equal(initialized, true); assert.equal(bootstrapped, false); return captureMode; },
            Bootstrap: () => { assert.equal(initialized, true); bootstrapped = true; },
            PrepareGpu: () => { preparations++; return new Promise<void>(resolve => { releasePreparation = resolve; }); },
            Dispatch: () => new Promise<string>(resolve => { release = resolve; }),
            FlushObservation: () => { flushes++; if (throwOutput) throw new Error('Output unavailable'); },
            ReportObservationFailure: (detail: string) => logged.push(detail)
        };
        const recordingConsole = { ...console, error: (...items: unknown[]) => { logged.push(items.map(String).join(' ')); } };
        const boundary = await loadWorker(host, { console: recordingConsole });
        const { self, messages, imports } = boundary;
        void self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode } });
        await boundary.ready;
        assert.equal(preparations, 1);
        assert.equal(messages.filter(item => item.acknowledgement).length, 0, 'preparation cannot publish a world');
        assert.equal(boundary.ticks().newest, 0);
        releasePreparation();
        await settled();
        const afterTheTick = (): Promise<void> => Promise.resolve();
        imports.reserveTicks(64, 4); // as the installation of a machine does before its first tick
        const postedBefore = messages.length;
        for (let tick = 0; tick < 8; tick++) {
            imports.publish(new Uint8Array(64), 1, tick + 1, 4); imports.observationReady(false);
            await afterTheTick();
        }
        assert.equal(messages.length, postedBefore, 'a committed tick posts nothing');
        assert.equal(boundary.ticks().newest, 8);
        assert.equal(flushes, 0, 'ordinary ticks never call the observation export');
        imports.observationReady(true);
        assert.equal(flushes, 0, 'the tick itself does not wait for the trace');
        await afterTheTick();
        assert.equal(flushes, 1);
        void self.onmessage({ data: { bytes: new Uint8Array(72) } });
        imports.observationReady(true);
        await afterTheTick();
        assert.equal(flushes, 1, 'active command suppresses observation flush');
        release('');
        await settled();
        assert.equal(flushes, 2);
        throwOutput = true;
        const failuresBefore = messages.filter(item => item.failure).length;
        imports.observationReady(true);
        await afterTheTick();
        assert.equal(flushes, 3);
        assert.equal(messages.filter(item => item.failure).length, failuresBefore, 'observation failure is contained');
        assert.deepEqual(logged, ['Error: Output unavailable'], 'and logged, never swallowed');
        throwOutput = false;
        void self.onmessage({ data: { bytes: new Uint8Array(72) } });
        const sequence = new Uint8Array([1, 0, 0, 0, 0, 0, 0, 0]);
        imports.reserveAcknowledgement(new Uint8Array(64), sequence, true);
        assert.equal(messages.filter(message => message.acknowledgement).length, 0, 'a formed reply cannot appear before dispatch releases');
        assert.equal(flushes, 3);
        release('1');
        await settled();
        assert.equal(messages.at(-1)?.sequence?.length, 8, 'an acknowledgement carries the 8-byte sequence C# handed over');
        assert.equal(flushes, 4, 'the trace of a run that a command ended follows its answer');
        void self.onmessage({ data: { bytes: new Uint8Array(72) } });
        release('');
        await settled();
        assert.equal(messages.filter(item => item.failure).length, failuresBefore, 'the recovered transport accepts the next Run');

        // Story 9A.3 negative control: the deleted raw stall flag, the raw memory channel and the receipt of a read are unknown envelopes,
        // refused by name through the typed rejection; nothing reaches the dispatcher or a stall setter.
        for (const [data, detail] of [[{ reliableStalled: true }, 'reliableStalled'], [{ reliableStalled: false }, 'reliableStalled'],
            [{ memoryRequest: new Uint8Array(64) }, 'memoryRequest'], [{ memoryResult: new Uint8Array(128) }, 'memoryResult'],
            [{ readAcknowledged: new Uint8Array(24) }, 'readAcknowledged']] as const) {
            await self.onmessage({ data });
            assert.equal(messages.at(-1)?.rejected, true);
            assert.equal(messages.at(-1)?.detail, `Unsupported worker envelope: ${detail}`);
        }
        imports.dispose();
        assert.equal(rejectedEnvelopes.filter(item => item !== 'saturated').length, 5, 'one typed rejection per unknown envelope');
        console.log(JSON.stringify({ captureMode, passed: true, controls: ['noEarlyWorld', 'ticksPostNothing',
            'activeCommand', 'outputFailureLogged', 'ordinaryTickNoExport', 'acknowledgementOnlyReset', 'retiredEnvelopesRejected', 'dispose'] }));
    });
}

// Defect: a bench that stands makes no ticks, so after ten seconds the page would call a healthy Simulation silent.
test('a Simulation with nothing to do gives a sign of work at least every second, until it is disposed', async () => {
    const intervals = new Map<number, { callback: () => void; delay: number }>();
    const boundary = await loadWorker({ InitializeHost: () => {}, CaptureMode: () => WorkshopCaptureMode.Production,
        Bootstrap: () => {}, PrepareGpu: async () => {} },
        { setInterval: (callback: () => void, delay: number) => { intervals.set(intervals.size, { callback, delay }); return intervals.size - 1; },
            clearInterval: (id: number) => intervals.delete(id) });
    await boundary.self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Production } });
    const signs = boundary.ticks();
    const working = [...intervals.values()].filter(interval => {
        const before = signs.beats;
        interval.callback();
        return signs.beats > before;
    });
    assert.equal(working.length, 1);
    assert.ok(working[0].delay <= 1000);
    boundary.imports.dispose();
    assert.equal(intervals.size, 0);
});

test('host provider refusal closes owned startup channels without registering handlers or readiness', async () => {
    let initialized = 0, bootstrapped = 0;
    const turns = manualTurns();
    const host = {
        InitializeHost: () => { initialized++; throw new Error('Core: ProviderUnavailable'); },
        Bootstrap: () => { bootstrapped++; }
    };
    const boundary = await loadWorker(host, turns.globals);
    assert.equal(initialized, 1);
    assert.equal(bootstrapped, 0);
    assert.equal(boundary.closed, 1);
    assert.deepEqual(turns.closed.toSorted(), ['port1', 'port2']);
    assert.equal(boundary.messages.filter(message => [message.awaitingBootstrap, message.ready].some(Boolean)).length, 0);
    assert.equal(boundary.messages.filter(message => message.failure).length, 1);
    assert.match(present(boundary.messages.find(message => message.failure)?.detail), /Core: ProviderUnavailable/u);
    await assert.rejects(boundary.self.onmessage({ data: {} }), /Worker has not installed its message handler/u);
});

test('capture metadata mismatch refuses before session bootstrap', async () => {
    let initialized = 0, captures = 0, bootstrapped = 0;
    const host = {
        InitializeHost: () => { initialized++; },
        CaptureMode: () => { assert.equal(initialized, 1); captures++; return WorkshopCaptureMode.Production; },
        Bootstrap: () => { bootstrapped++; }
    };
    const boundary = await loadWorker(host);
    await boundary.self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Diagnostic } });
    assert.equal(captures, 1);
    assert.equal(bootstrapped, 0);
    assert.equal(boundary.messages.filter(message => message.ready).length, 0);
    assert.match(present(boundary.messages.find(message => message.failure)?.detail), /capture modes differ/u);
});

// Defect: a worker whose clock stands still, or runs hours apart from the page's, never becomes ready. Correct: a start asks no clock.
for (const [name, reading] of [['stands still', () => 0], ['is hours ahead', () => 6 * 3_600_000 + performance.now()]] as const) {
    test(`a Simulation whose clock ${name} is ready as soon as its session is known`, async () => {
        const sessions: number[] = [];
        const boundary = await loadWorker({ InitializeHost: () => {}, CaptureMode: () => WorkshopCaptureMode.Production,
            Bootstrap: bytes => { sessions.push(bytes.length); }, PrepareGpu: () => new Promise<void>(() => {}) }, { performance: { now: reading } });
        void boundary.self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Production } });
        assert.deepEqual(sessions, [16]);
        assert.equal(boundary.messages.filter(message => message.ready).length, 1);
        assert.equal(boundary.messages.filter(message => message.failure).length, 0);
        const before = boundary.ticks().beats;
        boundary.imports.beat(); boundary.imports.beat();
        assert.equal(boundary.ticks().beats - before, 2, 'each sign of work reaches the page');
        boundary.imports.dispose();
    });
}

enum TerminalRoute { DuplicatePort = 0, Good = 1 }

for (const route of Object.values(TerminalRoute).filter(member => typeof member === 'number')) {
    test(`one worker terminal action for ${TerminalRoute[route]}`, async () => {
        let commandCalls = 0;
        const worker = await loadWorker({
            InitializeHost: () => {},
            ...envelopeRejections([]),
            Dispatch: () => { commandCalls++; return Promise.resolve(''); }
        });
        const channel = new MessageChannel();
        const attached = structuredClone({ animationPort: channel.port1 }, { transfer: [channel.port1] });
        await worker.self.onmessage({ data: attached, ports: [attached.animationPort] });
        // Node's MessagePort implements this browser event slot, although its ambient type omits it.
        assert.equal(Reflect.get(attached.animationPort, 'onmessage'), null,'one-way: the Simulation never listens on the Animation port');
        const closing = once(attached.animationPort, 'close', { signal: AbortSignal.timeout(5000) });
        try {
            if (route === TerminalRoute.Good) {
                const delivered = nextScheduleControl(channel.port2);
                worker.imports.scheduleControl(new Uint8Array([1]), WorkshopRuntimeRole.Animation);
                assert.deepEqual([...await delivered], [1]);
                assert.equal(worker.messages.filter(item => item.failure).length, 0);
                assert.equal(worker.closed, 0);
                return;
            }
            const incoming = new MessageChannel();
            const moved = structuredClone({ animationPort: incoming.port1 }, { transfer: [incoming.port1] });
            try {
                const incomingClosed = once(moved.animationPort, 'close', { signal: AbortSignal.timeout(5000) });
                await worker.self.onmessage({ data: moved, ports: [moved.animationPort] });
                await incomingClosed;
            } finally { moved.animationPort.close(); incoming.port2.close(); }

            await closing;
            const late = new MessageChannel();
            const transferred = structuredClone({ unexpected: late.port1 }, { transfer: [late.port1] });
            try {
                const lateClosing = once(transferred.unexpected, 'close', { signal: AbortSignal.timeout(5000) });
                await worker.self.onmessage({ data: transferred, ports: [transferred.unexpected] });
                await lateClosing;
            } finally { transferred.unexpected.close(); late.port2.close(); }

            await worker.self.onmessage({ data: { bytes: new Uint8Array([2]) } });
            assertLateWorkerOutputIsClosed(worker);
            assert.equal(commandCalls, 0);
            assert.equal(worker.messages.filter(item => item.failure).length, 1);
            assert.equal(worker.closed, 1);
        } finally {
            worker.imports.dispose();
            channel.port2.close();
            await closing;
        }
    });
}

// The next schedule control on the Animation side of the port; the ring of ticks posted when the port is seated comes first.
function nextScheduleControl(port: MessagePort): Promise<Uint8Array> {
    const timeout = AbortSignal.timeout(5000);
    return new Promise<Uint8Array>((resolve, reject) => {
        const listener = (value: unknown): void => {
            if (value === null || typeof value !== 'object' || !('scheduleControl' in value)) return;
            assert.ok(value.scheduleControl instanceof Uint8Array);
            port.off('message', listener); resolve(value.scheduleControl);
        };
        port.on('message', listener);
        timeout.addEventListener('abort', () => { port.off('message', listener); const reason: unknown = timeout.reason; reject(reason); }, { once: true });
    });
}

// Defect: the program fails while it refuses a message, nobody hears of it, and the player goes on with a worker that has stopped working.
test('a worker whose program fails on a message that it refuses ends with its reason', async () => {
    const worker = await loadWorker({ InitializeHost: () => {}, RejectUnknownEnvelope: () => { throw new Error('The program has stopped.'); } });
    await worker.self.onmessage({ data: { unexpected: true } });
    assert.deepEqual(worker.messages.filter(item => item.failure), [{ failure: true, detail: 'Error: The program has stopped.' }]);
    assert.equal(worker.closed, 1);
});

enum UnexpectedTransfer { UnknownKey = 0, MixedEnvelope = 1, AllowedKeys = 2 }
function unexpectedPayload(form: UnexpectedTransfer, transfers: readonly MessagePort[]): object {
    if (form === UnexpectedTransfer.AllowedKeys) return { bytes: new Uint8Array(24) };
    return form === UnexpectedTransfer.MixedEnvelope ? { animationPort: transfers[0], unexpected: transfers[1] } : { unexpected: transfers[0] };
}

for (const form of [UnexpectedTransfer.UnknownKey, UnexpectedTransfer.MixedEnvelope, UnexpectedTransfer.AllowedKeys]) {
    test(
        `unexpected transfer closes only unowned ports for ${UnexpectedTransfer[form]}`, async () => {
        const rejected: (string[] | string)[] = [];
        const worker = await loadWorker({
            InitializeHost: () => {},
            ...envelopeRejections(rejected)
        });
        const incumbent = new MessageChannel();
        const attached = structuredClone({ animationPort: incumbent.port1 }, { transfer: [incumbent.port1] });
        const incoming = Array.from({ length: form === UnexpectedTransfer.UnknownKey ? 1 : 2 }, () => new MessageChannel());
        const transfers = incoming.map(channel => channel.port1);
        const payload = unexpectedPayload(form, transfers);
        const refusedKey = form === UnexpectedTransfer.AllowedKeys ? 'bytes' : 'unexpected';
        const event = structuredClone({ data: payload, ports: transfers }, { transfer: transfers });
        try {
            await worker.self.onmessage({ data: attached, ports: [attached.animationPort] });
            const closed = event.ports.map(port => once(port, 'close', { signal: AbortSignal.timeout(5000) }));
            await worker.self.onmessage(event);
            await Promise.all(closed);
            assert.deepEqual(rejected, [[refusedKey]]);
            assert.deepEqual(worker.messages.filter(item => item.rejected), [
                { rejected: true, detail: `Unsupported worker envelope: ${refusedKey}` }
            ]);

            // The incumbent Animation port still carries the Simulation's one-way controls.
            const delivered = nextScheduleControl(incumbent.port2);
            worker.imports.scheduleControl(new Uint8Array([7]), WorkshopRuntimeRole.Animation);
            assert.deepEqual([...await delivered], [7]);
            assert.equal(worker.messages.filter(item => item.failure).length, 0);
            assert.equal(worker.closed, 0);
        } finally {
            worker.imports.dispose();
            incumbent.port2.close();
            for (const port of event.ports) port.close();
            for (const channel of incoming) channel.port2.close();
        }
    });
}

function assertLateWorkerOutputIsClosed(worker: LoadedWorker): void {
    const posted = worker.messages.length;
    worker.imports.retire('late terminal notification');
    worker.imports.observation(new Uint8Array([1]));
    worker.imports.publish(new Uint8Array([1]), 1, 1, 4);
    worker.imports.failedAttempt(new Uint8Array([1]));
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
    const query = new Uint8Array([0x51, 0x4D, 0x0C, 0x00]), other = new Uint8Array([1, 2, 3]);
    void self.onmessage({ data: { bytes: query } });
    void self.onmessage({ data: { bytes: other } });
    await self.onmessage({ data: { bytes: new Uint8Array([9]) } });
    assert.deepEqual(dispatched, [{ length: 4, first: 0x51 }, { length: 3, first: 1 }], 'the query buffer reaches the managed decoder unchanged');
    assert.equal(messages.at(-1)?.detail, 'The Workshop command transport already holds its two outstanding commands.');
    assert.deepEqual(rejected, ['saturated']);
    const sequence = new Uint8Array(8); sequence[0] = 1;
    imports.reserveAcknowledgement(new Uint8Array(16), sequence, false);
    releases[0]('1');
    await settled();
    assert.equal(new DataView(present(messages.at(-1)?.sequence).buffer).getBigUint64(0, true), 1n, 'its acknowledgement carries its sequence');
    releases[1]('');
    await settled();
    console.log(JSON.stringify({ memoryQueryOnCommandTransport: true }));
});

// An answer has its place from the moment it is formed, although it is posted only when its command has ended; ticks go on meanwhile.
test('messages keep their order, wait for no reader, and every tick names the last message handed over before it', async () => {
    const ready = new Map<number, (sequence: string) => void>();
    const { self, messages, imports, ticks } = await loadWorker({
        InitializeHost: () => {}, CaptureMode: () => WorkshopCaptureMode.Production,
        Bootstrap: () => {}, PrepareGpu: async () => {},
        Dispatch: bytes => new Promise<string>(resolve => { ready.set(bytes[0], resolve); })
    });
    await self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Production } });
    const publish = (tick: number): void => imports.publish(new Uint8Array([tick]), 1, tick, 8);
    const seen = (): string[] => messages.flatMap(message => {
        if (message.acknowledgement) return [`answer ${message.acknowledgement[0]}`];
        if (message.failedAttempt) return [`failed attempt ${message.failedAttempt[0]}`];
        return message.scheduleControl ? [`control ${message.scheduleControl[0]}`] : [];
    });
    publish(1);
    void self.onmessage({ data: { bytes: new Uint8Array([1]) } });
    imports.reserveAcknowledgement(new Uint8Array([11]), new Uint8Array([1, 0, 0, 0, 0, 0, 0, 0]), false);
    publish(2); publish(3);
    imports.scheduleControl(new Uint8Array([12]), WorkshopRuntimeRole.Browser);
    publish(4);
    void self.onmessage({ data: { bytes: new Uint8Array([2]) } });
    imports.reserveAcknowledgement(new Uint8Array([13]), new Uint8Array([2, 0, 0, 0, 0, 0, 0, 0]), false);
    present(ready.get(2))('2');
    await settled();
    imports.failedAttempt(new Uint8Array([14]));
    publish(5);
    assert.deepEqual(seen(), [], 'nothing passes an answer that is not ready');
    present(ready.get(1))('1');
    await settled();
    assert.deepEqual(seen(), ['answer 11', 'control 12', 'answer 13', 'failed attempt 14']);
    const ring = ticks();
    assert.deepEqual([1, 2, 3, 4, 5].map(tick => [ring.read(tick)?.[0], ring.header(tick)]), [0, 1, 1, 2, 4].map((message, index) =>
        [index + 1, { world: 1, tick: index + 1, message }]));
    assert.equal(ring.newest, 5, 'an attempt that failed is no tick');
    imports.dispose();
});

test('command acknowledgements keep their producing schedule', async () => {
    const releases = new Map<number, (sequence: string) => void>();
    const host = {
        InitializeHost: () => {},
        ...envelopeRejections([]),
        Dispatch: (bytes: Uint8Array) => new Promise<string>(resolve => { releases.set(bytes[0], resolve); })
    };
    const { self, messages, imports } = await loadWorker(host);
    const dispatch = (command: number): Promise<void> => self.onmessage({ data: { bytes: new Uint8Array([command]) } });
    const sequence = (command: number): Uint8Array<ArrayBuffer> => new Uint8Array([command, 0, 0, 0, 0, 0, 0, 0]);
    const reserve = (command: number, owner: number): void => imports.reserveAcknowledgement(new Uint8Array([owner]), sequence(command), false);
    const delivery = (): { command?: number; owner: number }[] => messages.flatMap(message => {
        if (message.acknowledgement) return [{ command: message.sequence?.[0], owner: message.acknowledgement[0] }];
        return message.scheduleControl ? [{ owner: message.scheduleControl[0] }] : [];
    });
    void dispatch(1);
    reserve(1, 10);
    void dispatch(2);
    imports.scheduleControl(new Uint8Array([20]), WorkshopRuntimeRole.Browser);
    await dispatch(3);
    assert.equal(messages.at(-1)?.rejected, true);
    assert.deepEqual(delivery(), []);

    present(releases.get(1))('1');
    await settled();
    assert.deepEqual(delivery(), [{ command: 1, owner: 10 }, { owner: 20 }]);
    void dispatch(3);
    assert.ok(releases.has(3), 'the exact original dispatch slot is reusable while the second remains unresolved');

    imports.scheduleControl(new Uint8Array([30]), WorkshopRuntimeRole.Browser);
    reserve(3, 30);
    assert.deepEqual(delivery(), [{ command: 1, owner: 10 }, { owner: 20 }, { owner: 30 }]);
    present(releases.get(3))('3');
    await settled();
    assert.deepEqual(delivery(), [{ command: 1, owner: 10 }, { owner: 20 }, { owner: 30 }, { command: 3, owner: 30 }]);
    present(releases.get(2))('');
    await settled();
    const before = delivery();
    void dispatch(4);
    reserve(4, 40);
    imports.dispose();
    present(releases.get(4))('4');
    await settled();
    assert.deepEqual(delivery(), before, 'retirement discards the reservation before its delivery');
    assert.equal(messages.filter(message => message.failure).length, 0);
});

enum ReservationOrder { Fifo = 0, RetirementBeforeDispose = 1, DisposeBeforeRetirement = 2 }
for (const order of [ReservationOrder.Fifo, ReservationOrder.RetirementBeforeDispose, ReservationOrder.DisposeBeforeRetirement]) {
    test(`ordered terminal reservations and disposal retirement (${ReservationOrder[order]})`, async () => {
        const ready = new Map<number, (key: string) => void>();
        const host = {
            InitializeHost: () => {}, ...envelopeRejections([]),
            Dispatch: (bytes: Uint8Array) => new Promise<string>(resolve => { ready.set(bytes[0], resolve); })
        };
        const { self, messages, imports } = await loadWorker(host);
        const dispatch = (key: number): Promise<void> => self.onmessage({ data: { bytes: new Uint8Array([key]) } });
        function reserve(sequence: bigint, outcome: CommandOutcome, phase: SimulationPhase, projection: bigint): void {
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
            WorkshopResponse.addSession(builder, session);
            if (outcome === CommandOutcome.Rejected) WorkshopResponse.addReason(builder, 9); // StaleGeneration at the wire boundary.
            WorkshopResponse.addPhysicalCommit(builder, PhysicalCommitRevisionRecord.createPhysicalCommitRevisionRecord(builder, 0n));
            builder.finish(WorkshopResponse.endWorkshopResponse(builder), rootIdentifier(WireRootIdentifier.WorkshopResponse), true);
            imports.reserveAcknowledgement(builder.asUint8Array(), identity, false);
        }
        const a = 9_007_199_254_740_993n, b = a + 1n;
        void dispatch(1);
        if (order === ReservationOrder.Fifo) reserve(a, CommandOutcome.Applied, SimulationPhase.Running, 3n);
        void dispatch(2);
        if (order === ReservationOrder.Fifo) reserve(b, CommandOutcome.Rejected, SimulationPhase.Building, 4n);
        else reserve(b, CommandOutcome.Applied, SimulationPhase.Disposed, 3n);
        const delivered = (): { key: bigint; sequence: bigint; outcome: CommandOutcome; phase: SimulationPhase; projection: bigint }[] => messages.flatMap(message => {
            if (!message.acknowledgement || !message.sequence) return [];
            const response = WorkshopResponse.getRootAsWorkshopResponse(openFrame(message.acknowledgement, WireRootIdentifier.WorkshopResponse));
            const key = new DataView(message.sequence.buffer, message.sequence.byteOffset, message.sequence.byteLength).getBigUint64(0, true);
            return [{ key, sequence: response.sequence(), outcome: response.outcome(), phase: response.phase(), projection: response.projection() }];
        });
        if (order === ReservationOrder.Fifo) {
            present(ready.get(2))(b.toString());
            await settled();
            assert.deepEqual(delivered(), []);
            present(ready.get(1))(a.toString());
            await settled();
            assert.deepEqual(delivered(), [
                { key: a, sequence: a, outcome: CommandOutcome.Applied, phase: SimulationPhase.Running, projection: 3n },
                { key: b, sequence: b, outcome: CommandOutcome.Rejected, phase: SimulationPhase.Building, projection: 4n }
            ]);
        } else {
            // Managed dispatch returns no reservation for the Step retired by Dispose.
            if (order === ReservationOrder.RetirementBeforeDispose) {
                present(ready.get(1))('');
                await settled();
                assert.deepEqual(delivered(), []);
            }
            present(ready.get(2))(b.toString());
            await settled();
            const disposed = { key: b, sequence: b, outcome: CommandOutcome.Applied, phase: SimulationPhase.Disposed, projection: 3n };
            assert.deepEqual(delivered(), [disposed], 'the exact Dispose ACK posts while the Step dispatch can still be held');
            if (order === ReservationOrder.DisposeBeforeRetirement) {
                present(ready.get(1))('');
                await settled();
            }
            assert.deepEqual(delivered(), [disposed]);
        }
        assert.equal(messages.filter(message => message.failure).length, 0);
        assert.ok(messages.filter(message => message.acknowledgement).every(message => !Object.hasOwn(message, 'dispatchReadbackMs')));
        imports.dispose();
    });
}

test('incumbent publication retirement wins over its draining dispatch failure', async () => {
    let failPause!: (error: Error) => void;
    const { self, messages, imports } = await loadWorker({
        InitializeHost: () => {}, ...envelopeRejections([]),
        Dispatch: () => new Promise<string>((_resolve, reject) => { failPause = reject; })
    });
    void self.onmessage({ data: { bytes: new Uint8Array([1]) } });
    imports.retire('incumbent publication failed');
    failPause(new Error('pause could not drain the publication'));
    await settled();
    const failure = messages.filter(message => message.failure);
    assert.equal(failure.length, 1);
    assert.equal(failure[0].detail, 'incumbent publication failed');
    assert.equal(messages.filter(message => message.acknowledgement ?? message.scheduleControl).length, 0);
});

test('a genuine managed dispatcher failure still retires the worker', async () => {
    const { self, messages } = await loadWorker({
        InitializeHost: () => {}, ...envelopeRejections([]),
        Dispatch: () => Promise.reject(new Error('Managed execution failed'))
    });
    await self.onmessage({ data: { bytes: new Uint8Array([1]) } });
    assert.equal(messages.filter(message => message.acknowledgement).length, 0);
    assert.match(present(messages.find(message => message.failure)?.detail), /Managed execution failed/u);
});

// The worker owns no WebGPU device since the pure C# WASM engine (Story 9.2b), so startup has only preparation
// rejection to control; the former device-loss control was deleted with that device path (Story 9.4b).
enum StartupControl { Reject = 0, DisposeThenReject = 1 }
for (const control of [StartupControl.Reject, StartupControl.DisposeThenReject]) {
    test(`startup control ${control}: a rejected preparation`, async () => {
        let rejectPreparation!: (error: Error) => void;
        const host = {
            InitializeHost: () => {},
            CaptureMode: () => WorkshopCaptureMode.Production, Bootstrap: () => {},
            PrepareGpu: () => new Promise<void>((_resolve, reject) => { rejectPreparation = reject; })
        };
        const boundary = await loadWorker(host);
        void boundary.self.onmessage({ data: { bootstrap: new Uint8Array(16), captureMode: WorkshopCaptureMode.Production } });
        await boundary.ready;
        assert.equal(boundary.messages.filter(item => item.ready).length, 1);
        if (control === StartupControl.DisposeThenReject) boundary.imports.dispose();
        rejectPreparation(new Error('fixture preparation rejection'));
        await settled();
        const expected = control === StartupControl.Reject ? 1 : 0;
        assert.equal(boundary.closed, expected);
        assert.equal(boundary.messages.filter(item => item.failure).length, expected);
        assertLateWorkerOutputIsClosed(boundary);
        assert.equal(boundary.messages.filter(item => item.acknowledgement ?? item.failedAttempt).length, 0);
        console.log(JSON.stringify({ startupControl: control, passed: true }));
    });
}

// Story 9A.2: the worker reads no command width or layout. Every byte buffer goes to the one managed decoder, which admits or
// refuses its exact framed shape; only a non-buffer envelope is the transport's own rejection.
test('every byte buffer reaches the one managed decoder', async () => {
    let dispatched = 0;
    const host = { InitializeHost: () => {}, ...envelopeRejections([]), Dispatch: () => { dispatched++; return Promise.resolve(''); } };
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
interface TurnTimer { callback: () => void; due: number; }
interface ManualTurns {
    cleared: Set<number>; closed: string[]; timers: Map<number, TurnTimer>;
    /** What the worker finds in the place of the browser's own. */
    globals: Record<string, unknown>;
    /** Every turn message posted so far is delivered in order, including any a delivery posts. */
    pump: () => void;
    /** The quiescence point: every posted turn message is delivered, then every live timer fires in due-time order (the
     * virtual clock advancing to each), pumping after each. */
    quiesce: () => void;
}
function manualTurns(): ManualTurns {
    const deliveries: number[] = [], timers = new Map<number, TurnTimer>(), cleared = new Set<number>(), closed: string[] = [];
    let handler: ((event: { data: number }) => void) | null = null;
    let receiving = true, sending = true, nextTimer = 0, now = 0;
    class ManualTurnChannel {
        port1: { onmessage: ((event: { data: number }) => void) | null; close: () => void };
        port2: { postMessage: (data: number) => void; close: () => void };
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
        pump() {
            for (let delivered = 0; deliveries.length > 0; delivered++) {
                assert.ok(delivered < QuiescenceLimit, 'the turn channel quiesces: deliveries keep posting turns');
                const data = present(deliveries.shift());
                if (receiving && handler) handler({ data });
            }
        },
        quiesce() {
            this.pump();
            for (let fired = 0; timers.size > 0; fired++) {
                assert.ok(fired < QuiescenceLimit, 'the turn timers quiesce: firing keeps arming timers');
                const [id, timer] = [...timers].toSorted((a, b) => a[1].due - b[1].due || a[0] - b[0])[0];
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
    assert.match(messages.find(message => message.failure)?.detail ?? 'no failure envelope', /Scheduler turn failed: Error: Scheduler turn 7/u);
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
    assert.deepEqual(turns.closed.toSorted(), ['port1', 'port2'], 'disposal closes both ends of the turn channel');
    console.log(JSON.stringify({ disposalCancelsSchedulerTurns: true }));
});

// A recognized transport field never makes an unknown companion field legal. Rejection is atomic.
test('a mixed envelope is rejected atomically', async () => {
    let dispatches = 0;
    const host = {
        InitializeHost: () => {}, ...envelopeRejections([]),
        Dispatch: () => { dispatches++; return Promise.resolve(''); }
    };
    const { self, messages } = await loadWorker(host);
    for (const data of [
        { bytes: new Uint8Array(8), memoryRequest: true },
        { bytes: new Uint8Array(24), reliableStalled: true },
        { scheduleControl: new Uint8Array(8) }
    ]) {
        await self.onmessage({ data });
        assert.equal(messages.at(-1)?.rejected, true);
        assert.match(present(messages.at(-1)?.detail), /Unsupported worker envelope: (?:memoryRequest|reliableStalled|scheduleControl)$/u);
    }
    assert.equal(dispatches, 0, 'mixed envelopes and the retired inbound schedule control mutate no managed state');
    console.log(JSON.stringify({ mixedEnvelopesRejectedAtomically: true }));
});

test('the observation facade freezes every nested result and exposes no command capability', async () => {
    const { registerObservation, discoverObservation } =
        await import('../../CuriousContraptions.web/wwwroot/workshop-observation.js');
    let tick = '4';
    registerObservation('101:206',
        () => ({ refusal: WorkshopObservationRefusal.None, value: {
            epoch: '2', tick, revision: '3', phase: SimulationPhase.Running, cadence: '1', projection: '2', captures: [], electrical: [], sequence: '1', publication: '2', sourcePulse: '4',
            outcome: CommandOutcome.Applied, reason: WorkshopRejection.None, activations: [], timers: [], contactWorks: [], memory: [], actuators: [], loads: [], logic: [], guides: [], surfaces: [], transmissions: [],
            bodies: [{ id: '7', cell: { x: 0, y: 0, z: 0 }, local: { x: 1, y: 2, z: 3 },
                velocity: { x: 0, y: 0, z: 0 }, angularVelocity: { x: 0, y: 0, z: 0 }, localCentreOfMass: { x: 0, y: 0, z: 0 }, rotation: { x: 0, y: 0, z: 0, w: 1 } }] } }),
        () => ({ refusal: WorkshopObservationRefusal.None, value: [{ ordinal: '1', sequence: '3', kind: CommandKind.Run, outcome: CommandOutcome.Applied, reason: WorkshopRejection.None, appliedToPresentation: true }] }),
        () => ({ refusal: WorkshopObservationRefusal.None, value: [{ ordinal: '9007199254740993',
            record: { category: WorkshopDiagnosticCategory.AnimationControlDeferred, cause: AnimationDeferralCause.Preparation, count: '9007199254740995' } }] }),
        () => ({ refusal: WorkshopObservationRefusal.None, value: '1' }),
        () => ({ refusal: WorkshopObservationRefusal.None, value: { epoch: '2', skipped: '0', records: [] } }),
        () => ({ refusal: WorkshopObservationRefusal.None }),
        () => ({ refusal: WorkshopObservationRefusal.None }));
    const port = present(discoverObservation());
    assert.equal(Object.isFrozen(port), true);
    assert.equal('execute' in port, false);
    const before = port.query();
    const value = present(before.value);
    assert.throws(() => { Object.defineProperty(value.bodies[0].local, 'x', { value: 99 }); }, TypeError);
    assert.throws(() => { Object.defineProperty(value.bodies, '0', { value: {} }); }, TypeError);
    tick = '5';
    assert.equal(value.tick, '4');
    assert.equal(port.query().value?.tick, '5');
    assert.equal(port.query().value?.bodies[0].local.x, 1);
    assert.equal(Object.isFrozen(port.receipts().value), true);
    const diagnostic = present(port.diagnostics().value)[0];
    assert.equal(diagnostic.ordinal, '9007199254740993');
    const record = diagnostic.record;
    if (record.category !== WorkshopDiagnosticCategory.AnimationControlDeferred) throw new Error('Expected a typed deferral.');
    assert.equal(record.count, '9007199254740995');
    assert.throws(() => { Object.defineProperty(record, 'count', { value: '0' }); }, TypeError);
});

test('client observation event exports keep two observers independent from UI through growth and Reset', async () => {
    const { pageClient } = await import('./page-client-harness.js');
    const { eventWorker } = await import('./event-worker-harness.js');
    const { publication, publish } = await import('./event-ring-fixture.js');
    const client = await pageClient(), worker = await eventWorker();
    const delivery = (bytes: Uint8Array): { epoch: bigint; skipped: bigint; sequences: bigint[] } => {
        const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
        return { epoch: view.getBigUint64(0, true), skipped: view.getBigUint64(8, true),
            sequences: Array.from({ length: (bytes.length - 16) / 64 }, (_, i) => view.getBigUint64(16 + i * 64, true)) };
    };
    try {
        const fast = client.api.openObservationEvents(client.id), slow = client.api.openObservationEvents(client.id);
        publish(worker.imports, publication(5n, 2, 0n, 2n)); client.deliverEvents(present(worker.posted.at(-1)));
        assert.deepEqual(delivery(client.api.readObservationEvents(client.id, fast, '5')).sequences, [1n, 2n]);
        publish(worker.imports, publication(5n, 4, 2n, 4n)); client.deliverEvents(present(worker.posted.at(-1)));
        assert.deepEqual(delivery(client.api.readObservationEvents(client.id, fast, '5')).sequences, [3n, 4n]);
        assert.deepEqual(delivery(client.api.readEvents(client.id, '5')).sequences, [1n, 2n, 3n, 4n]);
        assert.deepEqual(delivery(client.api.readObservationEvents(client.id, slow, '5')).sequences, [1n, 2n, 3n, 4n]);
        publish(worker.imports, publication(6n, 2, 0n, 2n)); client.deliverEvents(present(worker.posted.at(-1)));
        assert.deepEqual(delivery(client.api.readObservationEvents(client.id, fast, '6')).sequences, [1n, 2n]);
        assert.deepEqual(delivery(client.api.readEvents(client.id, '6')).sequences, [1n, 2n]);
        assert.deepEqual(delivery(client.api.readObservationEvents(client.id, slow, '6')).sequences, [1n, 2n]);
        client.api.closeObservationEvents(client.id, fast);
        assert.throws(() => client.api.readObservationEvents(client.id, fast, '6'), /closed/u);
        client.dispose();
        assert.throws(() => client.api.readObservationEvents(client.id, slow, '6'), /retired|client/iu);
    } finally { client.dispose(); worker.imports.dispose(); }
});

test('discovery retains the same startup port and exposes its terminal failure before a replacement session', async () => {
    const { registerObservation, discoverObservation } = await import('../../CuriousContraptions.web/wwwroot/workshop-observation.js');
    const startup: { detail?: string } = {};
    registerObservation('startup', () => ({ refusal: startup.detail ? WorkshopObservationRefusal.Retired : WorkshopObservationRefusal.NotCommitted }),
        () => ({ refusal: WorkshopObservationRefusal.None, value: [] }), () => ({ refusal: WorkshopObservationRefusal.None, value: [] }),
        () => ({ refusal: WorkshopObservationRefusal.NotCommitted }), () => ({ refusal: WorkshopObservationRefusal.NotCommitted }),
        () => ({ refusal: WorkshopObservationRefusal.ClosedCursor }), () => ({ refusal: WorkshopObservationRefusal.None, value: startup.detail }));
    const before = present(discoverObservation());
    assert.equal(before.query().refusal, WorkshopObservationRefusal.NotCommitted);
    startup.detail = 'bundle resource unavailable';
    assert.equal(discoverObservation(), before);
    assert.equal(before.query().refusal, WorkshopObservationRefusal.Retired);
    assert.equal(before.terminal().value, 'bundle resource unavailable');
});
