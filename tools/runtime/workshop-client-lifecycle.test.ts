// Deterministic controls for the actual JS client at its clock, Worker, timer and managed-delegate boundaries. No browser/GPU qualification is claimed.
import * as tickRing from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import { pathToFileURL } from 'node:url';
import type { TestContext } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import nodeTest from 'node:test';
import vm from 'node:vm';
import { EventRingCursor, eventDelivery } from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import { AnimationOutputKind, WorkshopCaptureMode } from '../e2e/.wire/curious-contraptions/wire.js';
import { WorkshopTransportState } from '../e2e/.enums/mirrored.js';
import { LoadingStage } from '../../CuriousContraptions.web/wwwroot/workshop-isolation.js';
import type * as ClientModule from '../../CuriousContraptions.web/wwwroot/workshop-client.js';
import { realmExports } from './realm-exports.js';

const clientExports = ['create', 'activate', 'status', 'dispose', 'send', 'now', 'acknowledgement', 'completeAcknowledgement', 'animationControl',
    'animationReady', 'eventBytes', 'newestTick', 'readTick'] as const;
type ClientApi = Pick<typeof ClientModule, typeof clientExports[number]>;
interface Timer { callback: () => void; delay: number; }
interface Posted { animationControl?: Uint8Array; [key: string]: unknown; }
interface HarnessWorker { terminated: boolean; onmessage: (event: { data: unknown }) => void; onerror: (event: { message: string }) => void; onmessageerror: (event: unknown) => void; }
interface Stage { stage: LoadingStage; done?: number; }
/** The client under test, and the page, clock, workers and Simulation that stand around it. Each `on…` names what the page does when it is called back. */
interface Harness {
    api: ClientApi; creation: Promise<number>;
    intervals: Map<number, Timer>; timers: Map<number, Timer>; workers: HarnessWorker[];
    errors: unknown[][]; messages: Posted[]; stops: unknown[]; stages: Stage[]; notice: { hidden: boolean };
    runtimeReady: (index: number) => void; ready: () => Promise<number>; failIsolation: (error: Error) => void;
    onRetired: (callback: () => void) => void; onOutput: (callback: () => void) => void; onBatch: (callback: () => void) => void;
    onRead: (callback: () => void) => void; onControl: (callback: () => void) => void; onObservation: (callback: () => void) => void;
    /** The Simulation commits a tick of `world`, after it has handed over `message` messages for the page. */
    commitTick: (tick: number, world: number, message?: number) => void;
    /** How often the page has read its clock; every turn of its service does. */
    clockReads: () => number; outputCalls: () => number;
    clock: (value: number) => void; hangSimulation: () => void; resumeSimulation: () => void;
    removeNotice: () => void; hide: (hidden: boolean) => void;
    /** One turn of the page's service. A running Simulation has given its sign of work before it; a hung one gives none. */
    tick: () => void;
}
// Every case is bounded: a harness that can never settle (a creation that fails before its workers exist, a leaked port or timer)
// fails here within the bound instead of hanging the run.
const TestBoundMilliseconds = 10_000;
const test = (name: string, body: (context: TestContext) => void | Promise<void>): void => { nodeTest(name, { timeout: TestBoundMilliseconds }, body); };
/** These two stand for the page's own classes: their module needs a page to load. */
class FileError extends Error { override name = 'FileError'; }
class MemoryError extends Error { override name = 'MemoryError'; constructor(cause?: unknown) { super('not enough memory', { cause }); } }

const path = pathToFileURL('CuriousContraptions.web/wwwroot/workshop-client.js');
const source = readFileSync(path, 'utf8');

async function clientHarness(loadRuntimes = true, failAnimationConstructor = false, captureMode: WorkshopCaptureMode = WorkshopCaptureMode.Production): Promise<Harness> {
    const intervals = new Map<number, Timer>(), timers = new Map<number, Timer>(), workers: HarnessWorker[] = [], errors: unknown[][] = [], messages: Posted[] = [];
    let timerId = 0, milliseconds = 0, clockReads = 0, outputCalls = 0, simulationRuns = true;
    let outputCallback: (() => void) | undefined, batchCallback: (() => void) | undefined, readCallback: (() => void) | undefined;
    let observationCallback: (() => void) | undefined, resolveWorker!: () => void;
    let retiredCallback: (() => void) | undefined, controlCallback: (() => void) | undefined;
    // The stand-in Simulation's ring of ticks, with its sign of work.
    const ticks = new tickRing.TickRingWriter(4);
    const stops: unknown[] = []; // the reasons handed to the page to show
    const stages: Stage[] = []; // what the loading screen is told
    const workerCreated = new Promise<void>(resolve => { resolveWorker = resolve; });
    let isolationFailure: Error | undefined;
    const notice = { hidden: true }; let hasNotice = true;
    const page = { baseURI: 'http://127.0.0.1:8060/', hidden: false, getElementById: (name: string) => name === 'silence-notice' && hasNotice ? notice : null };
    const context = {
        Uint8Array, Float64Array, DataView, URL, Map, Error, Array, Promise, Math,
        SharedArrayBuffer, BigInt64Array, Float32Array, Atomics,
        EventRingCursor, eventDelivery,
        document: page,
        // The harness clock moves only when a test moves it.
        performance: { now: () => { clockReads++; return milliseconds; } },
        requireIsolation: () => { if (isolationFailure) throw isolationFailure; }, watchIsolation: () => () => {}, isolationQualified: () => {},
        stopIsolation: (error: unknown) => { stops.push(error); },
        console: { error: (...args: unknown[]) => errors.push(args) },
        setInterval: (callback: () => void, delay: number) => {
            const id = ++timerId; intervals.set(id, { callback, delay }); return id;
        },
        clearInterval: (id: number) => intervals.delete(id),
        setTimeout: (callback: () => void, delay: number) => {
            const id = ++timerId; timers.set(id, { callback, delay }); return id;
        },
        clearTimeout: (id: number) => timers.delete(id),
        MessageChannel: class { port1: { close: () => void }; port2: { close: () => void }; constructor() { this.port1 = { close() {} }; this.port2 = { close() {} }; } },
        Worker: class implements HarnessWorker {
            terminated = false;
            onmessage: HarnessWorker['onmessage'] = () => {};
            onerror: HarnessWorker['onerror'] = () => {};
            onmessageerror: HarnessWorker['onmessageerror'] = () => {};
            constructor() { if (failAnimationConstructor && workers.length === 1) throw new Error('Animation constructor failed'); workers.push(this); resolveWorker(); }
            postMessage(message: Posted): void { messages.push(message); }
            terminate(): void { this.terminated = true; }
        }
    };
    const realm = vm.createContext(context);
    const module = new vm.SourceTextModule(source, { context: realm });
    const clientImports = (name: string): Record<string, unknown> => {
        if (name.includes('tick-ring')) return tickRing;
        if (name.includes('event-ring')) return { EventRingCursor, eventDelivery };
        return { FileError, MemoryError, requireIsolation: context.requireIsolation, watchIsolation: context.watchIsolation, isolationQualified: context.isolationQualified, stopIsolation: context.stopIsolation, reportStage: (stage: LoadingStage, done?: number) => { stages.push({ stage, done }); } };
    };
    await module.link(name => {
        const values = clientImports(name);
        return new vm.SyntheticModule(Object.keys(values), function setExports() { for (const [key, value] of Object.entries(values)) this.setExport(key, value); }, { context: realm });
    });
    await module.evaluate();
    const api = realmExports<ClientApi>(module.namespace, clientExports);
    const session = new Uint8Array(16); session[0] = 1;
    const creation = api.create(session, captureMode, false,
        () => readCallback?.(), () => controlCallback?.(), () => { outputCalls++; outputCallback?.(); }, () => batchCallback?.(), () => observationCallback?.(),
        detail => { errors.push(['observation', detail]); }, detail => { errors.push(['retired', detail]); retiredCallback?.(); },
        detail => { errors.push(['animationRetired', detail]); });
    creation.catch(() => {});
    // A creation that rejects before constructing its workers (e.g. a missing module binding) fails the harness with its own error;
    // waiting only for the first Worker left the test pending forever with an idle event loop.
    await Promise.race([workerCreated, creation.then(() => { throw new Error('Creation settled before its workers existed.'); })]);
    await Promise.resolve();
    assert.equal(intervals.size, 0, 'creation must not schedule managed service');
    if (!failAnimationConstructor) assert.equal(workers.length, 2, 'both runtime loads start concurrently');
    const runtimeReady = (index: number): void => workers[index].onmessage({ data: { awaitingBootstrap: true } });
    if (loadRuntimes && !failAnimationConstructor) { runtimeReady(0); runtimeReady(1); }
    return {
        api, creation, intervals, timers, workers, errors, messages, runtimeReady, stops, stages,
        onRetired: (callback: () => void) => { retiredCallback = callback; },
        failIsolation: (error: Error) => { isolationFailure = error; },
        onOutput: (callback: () => void) => { outputCallback = callback; },
        onBatch: (callback: () => void) => { batchCallback = callback; },
        onRead: (callback: () => void) => { readCallback = callback; },
        onControl: (callback: () => void) => { controlCallback = callback; },
        commitTick: (tick: number, world: number, message = 0) => ticks.write(new Uint8Array([tick]), { world, tick, message, depth: 4 }),
        onObservation: (callback: () => void) => { observationCallback = callback; },
        clockReads: () => clockReads, outputCalls: () => outputCalls,
        clock: (value: number) => { milliseconds = value; },
        hangSimulation: () => { simulationRuns = false; }, resumeSimulation: () => { simulationRuns = true; },
        notice, removeNotice: () => { hasNotice = false; }, hide: (hidden: boolean) => { page.hidden = hidden; },
        ready: () => {
            ticks.attach({ postMessage: message => workers[0].onmessage({ data: message }) });
            workers[0].onmessage({ data: { ready: true, captureMode } });
            return creation;
        },
        tick: () => {
            assert.equal(intervals.size, 1);
            const interval = [...intervals.values()][0];
            assert.ok(interval.delay <= 1000, 'a notice comes and goes within a second of its cause');
            if (simulationRuns) ticks.beat();
            interval.callback();
        }
    };
}

// Defect: a page whose clock never agrees with its workers' stays on the loading screen for ever. Correct: a start needs no clock.
test('a start sends each worker its session and one end of their channel, and no clock takes part in it', async () => {
    const h = await clientHarness(), id = await h.ready();
    assert.deepEqual(h.messages.map(message => Object.keys(message)), [['bootstrap', 'captureMode'], ['animationPort'], ['bootstrap', 'masterPort']]);
    h.workers[1].onmessage({ data: { ready: true } });
    assert.equal(h.api.animationReady(id), true);
    assert.equal(h.clockReads(), 0);
    h.api.activate(id); h.tick();
    assert.equal(h.api.status(id), WorkshopTransportState.Ready); assert.deepEqual(h.errors, []);
    h.api.dispose(id);
    assert.equal(h.intervals.size, 0);
});

test('delayed managed publication has no callback until explicit activation', async () => {
    const h = await clientHarness(), id = await h.ready();
    await Promise.resolve(); await Promise.resolve();
    assert.equal(h.intervals.size, 0);
    h.api.activate(id); h.tick();
    assert.equal(h.api.status(id), WorkshopTransportState.Ready); assert.equal(h.errors.length, 0);
    h.api.dispose(id);
});

test('default and missing IDs reject without scheduling or changing the ready owner', async () => {
    const h = await clientHarness(), id = await h.ready();
    for (const invalid of [0, 2]) assert.throws(() => h.api.activate(invalid), /disposed/u);
    assert.equal(h.intervals.size, 0); assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    h.api.activate(id); h.tick();
    assert.equal(h.api.status(id), WorkshopTransportState.Ready); assert.deepEqual(h.errors, []); h.api.dispose(id);
});

test('pre-ready activation rejects atomically and subsequent legitimate activation succeeds', async () => {
    const h = await clientHarness();
    assert.throws(() => h.api.activate(1), /one ready owner/u);
    assert.equal(h.intervals.size, 0);
    const id = await h.ready(); h.api.activate(id); h.tick();
    assert.equal(h.api.status(id), WorkshopTransportState.Ready); assert.deepEqual(h.errors, []); h.api.dispose(id);
});

test('duplicate activation preserves the one original timer and owner state', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.api.activate(id);
    const timer = [...h.intervals.values()][0];
    assert.throws(() => h.api.activate(id), /one ready owner/u);
    assert.equal(h.intervals.size, 1); assert.equal([...h.intervals.values()][0], timer);
    h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    h.api.dispose(id);
});

// Defect: a slow device or connection is refused because time has passed. Correct: only a reported failure ends a start.
test('a start that takes three hours completes with no error', async () => {
    const h = await clientHarness(false), hour = 60 * 60 * 1000;
    // Only the timers that are set now: a callback may set another one.
    const expire = (): void => { const due = [...h.timers.values()]; for (const timer of due) timer.callback(); };
    h.clock(hour); expire(); h.runtimeReady(0);
    h.clock(2 * hour); expire(); h.runtimeReady(1);
    h.clock(3 * hour); expire();
    const id = await h.ready();
    assert.equal(h.api.status(id), WorkshopTransportState.Ready); assert.deepEqual(h.stops, []);
    h.api.dispose(id);
});
test('the loading screen hears of the simulation files as they arrive, then of the start of the workshop', async () => {
    const h = await clientHarness(false);
    h.workers[0].onmessage({ data: { filesLoaded: 3 } }); h.workers[1].onmessage({ data: { filesLoaded: 4 } });
    h.runtimeReady(0); h.runtimeReady(1);
    h.workers[0].onmessage({ data: { filesLoaded: 5 } }); // a late file does not take the screen back a stage
    assert.deepEqual(h.stages, [
        { stage: LoadingStage.LoadingSimulation, done: 0 }, { stage: LoadingStage.LoadingSimulation, done: 3 },
        { stage: LoadingStage.LoadingSimulation, done: 7 }, { stage: LoadingStage.StartingWorkshop, done: undefined }]);
    h.api.dispose(1); await assert.rejects(h.creation);
});
test('a simulation that is silent while the game starts is not taken for hung', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.clock(1000); h.api.activate(id); h.hangSimulation();
    serviceFor(h, 1010, 5000);
    assert.equal(h.api.status(id), WorkshopTransportState.Ready); assert.deepEqual(h.errors, []);
    h.api.dispose(id);
});
// Defect: the page cannot tell a file that did not arrive from a worker that refuses the browser, and gives the wrong advice.
for (const index of [0, 1]) {
    for (const fileFailure of [true, false]) {
        test(`worker ${index} that reports a failed load rejects the start with its reason (a file: ${fileFailure})`, async () => {
            const h = await clientHarness(false);
            h.workers[index].onmessage({ data: { failure: true, fileFailure, detail: 'The runtime could not load. Error: download failed' } });
            await assert.rejects(h.creation, /could not load.*download failed/u);
            assert.equal(h.stops[0] instanceof FileError, fileFailure);
            assert.ok(h.workers.every(worker => worker.terminated));
        });
    }
}
for (const index of [0, 1]) {
    test(`worker ${index} that gets no memory rejects the start for that reason and not for a missing file`, async () => {
        const h = await clientHarness(false);
        h.workers[index].onmessage({ data: { failure: true, memoryFailure: true, detail: 'The runtime could not load. RangeError: Out of memory' } });
        await assert.rejects(h.creation, /not enough memory/u);
        assert.ok(h.stops[0] instanceof MemoryError);
    });
}
for (const index of [0, 1]) {
    for (const [message, fileFailure] of [['', true], ['A line of the worker threw.', false]] as const) {
        test(`worker ${index} whose error ${fileFailure ? 'has no message did not arrive' : 'has a message is no missing file'}`, async () => {
            const h = await clientHarness(false); h.workers[index].onerror({ message });
            await assert.rejects(h.creation, fileFailure ? /worker could not be loaded/u : /A line of the worker threw/u); assert.equal(h.stops[0] instanceof FileError, fileFailure);
        });
    }
}

test('worker failure rejects activation without invoking managed service', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.workers[0].onerror({ message: 'controlled worker failure' });
    assert.throws(() => h.api.activate(id), /controlled worker failure/u);
    assert.equal(h.intervals.size, 0);
    h.api.dispose(id);
});

test('disposal before managed publication prevents later activation', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.api.dispose(id);
    assert.throws(() => h.api.activate(id), /disposed/u);
    assert.equal(h.intervals.size, 0);
    assert.equal(h.workers[0].terminated, true);
});

test('disposal after activation makes a captured late callback inert', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.api.activate(id);
    const late = [...h.intervals.values()][0].callback, before = h.clockReads();
    h.api.dispose(id); late();
    assert.equal(h.clockReads(), before, 'the service does nothing any more'); assert.equal(h.intervals.size, 0);
    assert.throws(() => h.api.activate(id), /disposed/u);
    assert.equal(h.errors.length, 0);
});

test('failure after activation makes a captured late callback inert', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.api.activate(id);
    const late = [...h.intervals.values()][0].callback, before = h.clockReads();
    h.workers[0].onerror({ message: 'controlled worker failure' }); late();
    assert.equal(h.clockReads(), before, 'the service does nothing any more'); assert.equal(h.intervals.size, 0);
    assert.throws(() => h.api.activate(id), /controlled worker failure/u); h.api.dispose(id);
});

// The owner's rule: a game is never stopped for being slow. A silent Simulation keeps its session and its machine for as long as the
// player waits; after ten seconds of silence the page says so, and the next beat takes the notice away.
function serviceFor(h: Harness, from: number, milliseconds: number): void {
    for (let at = from; at <= from + milliseconds; at += 10) { h.clock(at); h.tick(); }
}
function assertAlive(h: Harness, id: number): void {
    assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    assert.deepEqual(h.errors, []);
    assert.ok(h.workers.every(worker => !worker.terminated), 'no worker is stopped');
}
test('a Simulation silent for a second and a half goes on without a word', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.clock(1000); h.api.activate(id); h.tick();
    h.hangSimulation(); serviceFor(h, 1010, 1500);
    h.resumeSimulation(); serviceFor(h, 2520, 100);
    assertAlive(h, id);
    assert.equal(h.notice.hidden, true);
    h.api.dispose(id);
});

test('a long silence shows the notice, ends nothing, and the next beat takes the notice away', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.clock(1000); h.api.activate(id); h.tick();
    h.hangSimulation();
    serviceFor(h, 1010, 9900);
    assert.equal(h.notice.hidden, true, 'nothing is said before ten seconds');
    serviceFor(h, 10920, 200);
    assert.equal(h.notice.hidden, false);
    serviceFor(h, 11130, 60_000);
    assert.equal(h.notice.hidden, false);
    assertAlive(h, id);
    h.resumeSimulation(); serviceFor(h, 71_200, 10);
    assert.equal(h.notice.hidden, true);
    h.api.dispose(id);
});

// Defect: nobody learns that the page lacks its notice before a Simulation is silent, and then the session ends for it.
test('a page without the silence notice refuses the session when it starts, and names what is missing', async () => {
    const h = await clientHarness(), id = await h.ready(); h.removeNotice();
    assert.throws(() => h.api.activate(id), /The page has no element silence-notice\./u); assert.equal(h.intervals.size, 0);
    h.api.dispose(id);
});

test('time in which the page slept or was hidden is no silence of the Simulation', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.clock(1000); h.api.activate(id); h.tick();
    h.hangSimulation();
    h.clock(61_000); h.tick(); // the page itself did not run for a minute
    assert.equal(h.notice.hidden, true);
    h.hide(true); serviceFor(h, 61_010, 20_000);
    assert.equal(h.notice.hidden, true);
    h.hide(false); serviceFor(h, 81_020, 9_100);
    assert.equal(h.notice.hidden, false, 'control: the same silence in a page that runs and is seen');
    h.api.dispose(id);
});

test('a worker that dies ends the session at once and takes the notice with it', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.clock(1000); h.api.activate(id); h.tick();
    h.hangSimulation(); serviceFor(h, 1010, 10_100);
    assert.equal(h.notice.hidden, false, 'precondition: the notice is shown');
    h.workers[0].onerror({ message: 'out of memory' });
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    assert.match(String(h.errors[0][1]), /out of memory/u);
    assert.equal(h.notice.hidden, true);
    h.api.dispose(id);
});


for (const order of [[0, 1], [1, 0]]) {
    test(`both runtimes must be ready before the one bootstrap (${order.join(',')})`, async () => {
        const h = await clientHarness(false);
        h.clock(12000); h.runtimeReady(order[0]);
        assert.equal(h.messages.length, 0);
        h.runtimeReady(order[1]);
        assert.equal(h.messages.length, 1);
        const id = await h.ready();
        assert.equal(h.api.animationReady(id), false);
        h.workers[1].onmessage({ data: { ready: true } });
        assert.equal(h.api.animationReady(id), true);
        assert.equal(h.errors.length, 0); h.api.dispose(id);
        assert.ok(h.workers.every(worker => worker.terminated));
    });
}
for (const index of [0, 1]) {
    test(`duplicate runtime readiness rejects worker ${index}`, async () => {
        const h = await clientHarness(false);
        h.runtimeReady(index); h.runtimeReady(index);
        await assert.rejects(h.creation, /Duplicate/u);
        assert.ok(h.workers.every(worker => worker.terminated));
    });
    test(`early ready rejects worker ${index}`, async () => {
        const h = await clientHarness(false);
        h.workers[index].onmessage({ data: { ready: true } });
        await assert.rejects(h.creation, /Invalid/u);
        assert.ok(h.workers.every(worker => worker.terminated));
    });
}
test('Animation channels before the bootstrap reject the creation', async () => {
    const h = await clientHarness(false);
    h.workers[1].onmessage({ data: { animationBatch: new Uint8Array(1) } });
    await assert.rejects(h.creation, /precede admission/u);
    assert.ok(h.workers.every(worker => worker.terminated));
});
test('a second ready of the Simulation ends the session without a second channel', async () => {
    const h = await clientHarness(), id = await h.ready();
    const count = h.messages.length;
    h.workers[0].onmessage({ data: { ready: true, captureMode: WorkshopCaptureMode.Production } });
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate); assert.equal(h.messages.length, count);
    assert.ok(h.workers.every(worker => worker.terminated)); h.api.dispose(id);
});
test('disposal during asset loading prevents late readiness from rearming', async () => {
    const h = await clientHarness(false);
    const late = h.workers.map(worker => worker.onmessage);
    h.api.dispose(1);
    await assert.rejects(h.creation);
    for (const callback of late) callback({ data: { awaitingBootstrap: true } });
    assert.equal(h.messages.length, 0);
    assert.ok(h.workers.every(worker => worker.terminated));
});
test('Animation constructor failure closes the already owned Simulation worker', async () => {
    const h = await clientHarness(false, true);
    await assert.rejects(h.creation, /constructor failed/u);
    assert.ok(h.workers.every(worker => worker.terminated));
});

test('premature Animation output fails without delivering to the managed consumer', async () => {
    const envelopes = [
        { data: { animationBatch: new Uint8Array(8) }, refusal: /precede admission/u },
        { data: { animationOutput: new Uint8Array(96) }, refusal: /Unsolicited animation reply/u },
    ];
    for (const { data, refusal } of envelopes) {
        const h = await clientHarness(false);
        h.workers[1].onmessage({ data });
        await assert.rejects(h.creation, refusal);
        assert.equal(h.outputCalls(), 0); assert.ok(h.workers.every(worker => worker.terminated));
    }
});

enum ResponseFixture { Mixed = 0, ObsoleteAcknowledgement = 1 }
for (const kind of [ResponseFixture.Mixed, ResponseFixture.ObsoleteAcknowledgement]) {
    test(`worker client refuses ${ResponseFixture[kind]} response before the managed client hears of it`, async () => {
        const h = await clientHarness(), id = await h.ready();
        h.api.activate(id);
        const sequence = commandIdentity(1n);
        let arrivals = 0;
        const pending = h.api.send(id, sequence, sequence, () => { arrivals++; });
        const acknowledgement = { acknowledgement: sequence, sequence };
        const fixtures = {
            [ResponseFixture.Mixed]: { ...acknowledgement, failedAttempt: new Uint8Array(4) },
            [ResponseFixture.ObsoleteAcknowledgement]: { ...acknowledgement, dispatchReadbackMs: 0 }
        } satisfies Record<ResponseFixture, Record<string, unknown>>;
        const data = fixtures[kind];
        h.workers[0].onmessage({ data });
        await assert.rejects(pending, /Invalid Workshop response envelope/u);
        assert.equal(arrivals, 0);
        h.api.dispose(id);
    });
}

// Reset and a second Run while ticks of the first Run are still unread.
test('a page that comes back late keeps the worlds apart, and nothing ends', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.api.activate(id);
    const install = (): void => h.workers[0].onmessage({ data: { scheduleControl: new Uint8Array(1) } });
    const newest = (): number[] => [1, 2, 3].map(world => h.api.newestTick(id, world));
    install();
    h.commitTick(1, 1, 1); h.commitTick(2, 1, 1); h.commitTick(3, 1, 1);
    // The Simulation has posted the Reset and the second Run, and that Run ticks; the page has met neither message.
    h.commitTick(4, 3, 3);
    assert.deepEqual(newest(), [3, -1, -1], 'a tick waits for the installation of its world');
    install();
    assert.deepEqual(newest(), [3, -1, -1]);
    install();
    assert.deepEqual(newest(), [3, -1, 4]);
    assert.equal(h.api.readTick(id, 3, 4)?.[0], 4);
    assert.equal(h.api.readTick(id, 2, 4), null, 'no world gives the tick of another');
    assertAlive(h, id);
    h.api.dispose(id);
});

test('a failed attempt reaches the managed client, and the ticks after it wait for it', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.api.activate(id);
    const heard: number[] = [];
    h.onRead(() => { heard.push(h.api.eventBytes(id)[0]); });
    h.commitTick(1, 1); h.commitTick(2, 1); h.commitTick(3, 1, 1);
    assert.equal(h.api.newestTick(id, 1), 2);
    h.workers[0].onmessage({ data: { failedAttempt: new Uint8Array([101]) } });
    assert.deepEqual(heard, [101]);
    assert.equal(h.api.newestTick(id, 1), 3);
    assertAlive(h, id);
    h.api.dispose(id);
});

test('a message that the managed client refuses ends the session with its reason', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.api.activate(id);
    h.onRead(() => { throw new Error('The tick names another session.'); });
    h.workers[0].onmessage({ data: { failedAttempt: new Uint8Array(1) } });
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    assert.match(String(h.errors[0][1]), /names another session/u);
    h.api.dispose(id);
});

function commandIdentity(sequence: bigint): Uint8Array<ArrayBuffer> {
    // The 8-byte little-endian sequence C# hands the transport with a command (and the worker returns with its acknowledgement).
    const bytes = new Uint8Array(8);
    new DataView(bytes.buffer).setBigUint64(0, sequence, true);
    return bytes;
}
// Story 9A.3: the browser posts no stall flag; its command ages drive only the player's Backpressure and TimedOut state.
function stallFlags(h: Harness): number { return h.messages.filter(item => Object.hasOwn(item, 'reliableStalled')).length; }

test('delayed valid ACK keeps Backpressure until managed validation completes, and posts no stall flag', async () => {
    const h = await clientHarness(), id = await h.ready(); h.api.activate(id);
    const bytes = commandIdentity(1n), pending = h.api.send(id, bytes, bytes, () => {});
    h.clock(1000); h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Ready, 'a second of waiting is not worth a word');
    h.clock(1001); h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Backpressure);
    h.workers[0].onmessage({ data: { acknowledgement: bytes, sequence: bytes } }); await pending;
    h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Backpressure, 'arrival is not validated completion');
    const acknowledgement = h.api.acknowledgement(id, bytes);
    assert.equal(new DataView(acknowledgement.buffer, acknowledgement.byteOffset, acknowledgement.byteLength).getBigUint64(0, true), 1n);
    h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Backpressure, 'leased but unvalidated remains unresolved');
    // Represents return from the actual C# decode/cursor/admission boundary, including valid inapplicable receipts.
    h.api.completeAcknowledgement(id, bytes);
    h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    assert.throws(() => h.api.completeAcknowledgement(id, bytes), /not leased/u);
    assert.equal(stallFlags(h), 0, 'no stall flag is ever posted');
    h.api.dispose(id);
});

test('a command older than two seconds is TimedOut for the player, still without a stall flag', async () => {
    const h = await clientHarness(), id = await h.ready(); h.api.activate(id);
    const bytes = commandIdentity(1n), pending = h.api.send(id, bytes, bytes, () => {}); pending.catch(() => {});
    h.clock(2000); h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Backpressure);
    h.clock(2001); h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.TimedOut);
    assert.equal(stallFlags(h), 0); h.api.dispose(id);
});

test('completing an older ACK cannot clear another aged request or exceed two leases', async () => {
    const h = await clientHarness(), id = await h.ready(); h.api.activate(id);
    const a = commandIdentity(1n), b = commandIdentity(2n), c = commandIdentity(3n);
    const pa = h.api.send(id, a, a, () => {}), pb = h.api.send(id, b, b, () => {});
    h.clock(1001); h.tick();
    h.workers[0].onmessage({ data: { acknowledgement: a, sequence: a } }); await pa;
    h.api.acknowledgement(id, a);
    await assert.rejects(h.api.send(id, c, c, () => {}), /capacity/u);
    h.api.completeAcknowledgement(id, a); h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Backpressure);
    h.workers[0].onmessage({ data: { acknowledgement: b, sequence: b } }); await pb;
    assert.throws(() => h.api.completeAcknowledgement(id, b), /not leased/u);
    h.api.acknowledgement(id, b); h.api.completeAcknowledgement(id, b);
    h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    assert.equal(stallFlags(h), 0); h.api.dispose(id);
});

test('taken but invalid ACK cannot release capacity or report healthy without completion', async () => {
    const h = await clientHarness(), id = await h.ready(); h.api.activate(id);
    const a = commandIdentity(1n), b = commandIdentity(2n), c = commandIdentity(3n);
    const pa = h.api.send(id, a, a, () => {});
    h.clock(1001); h.tick();
    h.workers[0].onmessage({ data: { acknowledgement: a, sequence: a } }); await pa;
    h.api.acknowledgement(id, a); // Managed rejection never calls completeAcknowledgement.
    assert.throws(() => h.api.acknowledgement(id, a), /not available/u);
    assert.throws(() => h.api.completeAcknowledgement(id, c), /not leased/u);
    const pb = h.api.send(id, b, b, () => {}); pb.catch(() => {});
    await assert.rejects(h.api.send(id, c, c, () => {}), /capacity/u);
    h.clock(1002); h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Backpressure);
    const handler = h.workers[0].onmessage;
    h.api.dispose(id);
    handler({ data: { acknowledgement: b, sequence: b } });
    assert.throws(() => h.api.completeAcknowledgement(id, a), /disposed/u);
    assert.equal(stallFlags(h), 0);
});

test('observation delivery failure reports its diagnostic while the command stays live', async () => {
    const h = await clientHarness(), id = await h.ready(); h.api.activate(id);
    const command = commandIdentity(24n);
    h.onObservation(() => { throw new Error('Observation sink unavailable.'); });
    let arrivals = 0;
    const pending = h.api.send(id, command, command, () => { arrivals++; });
    h.workers[0].onmessage({ data: { observation: new Uint8Array(1) } });
    assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    assert.equal(h.workers[0].terminated, false);
    assert.equal(arrivals, 0);
    assert.equal(h.errors.at(-1)?.[0], 'observation');
    assert.match(String(h.errors.at(-1)?.[1]), /Observation sink unavailable/u);
    h.workers[0].onmessage({ data: { acknowledgement: command, sequence: command } });
    await pending;
    h.api.acknowledgement(id, command);
    h.api.completeAcknowledgement(id, command);
    assert.equal(arrivals, 1);
    h.api.dispose(id);
});

test('an observation during which the page loses its isolation retires exactly once', async () => {
    const h = await clientHarness(), id = await h.ready(); h.api.activate(id);
    h.onObservation(() => { h.api.now(); });
    h.failIsolation(new Error('Observation clock lost isolation.'));
    h.workers[0].onmessage({ data: { observation: new Uint8Array(1) } });
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    assert.deepEqual(h.errors.map(([kind]) => kind), ['retired']);
    assert.match(String(h.errors[0][1]), /Observation clock lost isolation/u);
    h.api.dispose(id);
});

test('a duplicate refused ACK retires two charged seats and prevents a third send', async () => {
    const h = await clientHarness(), id = await h.ready(); h.api.activate(id);
    const first = commandIdentity(21n), second = commandIdentity(22n), third = commandIdentity(23n);
    const handler = h.workers[0].onmessage;
    let arrivals = 0;
    const arrived = (): void => { arrivals++; };
    for (const identity of [first, second]) {
        const sent = h.api.send(id, identity, identity, arrived);
        handler({ data: { acknowledgement: identity, sequence: identity } });
        await sent;
        h.api.acknowledgement(id, identity);
    }
    await assert.rejects(h.api.send(id, third, third, () => assert.fail('Unexpected third arrival.')), /capacity/u);
    const before = h.messages.length;
    handler({ data: { acknowledgement: first, sequence: first } });
    for (const identity of [first, second]) {
        assert.throws(() => h.api.acknowledgement(id, identity), /Unexpected worker acknowledgement/u);
    }
    await assert.rejects(h.api.send(id, third, third, () => assert.fail('Retirement must prevent a third send.')),
        /Unexpected worker acknowledgement/u);
    assert.equal(h.messages.length, before);
    assert.equal(arrivals, 2);
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    assert.deepEqual(h.errors.map(([kind]) => kind), ['retired']);
    h.api.dispose(id);
});

test('a duplicate original ACK retires its failed seat after the other seat is reused', async () => {
    const h = await clientHarness(), id = await h.ready(); h.api.activate(id);
    const first = commandIdentity(21n), other = commandIdentity(22n), later = commandIdentity(23n);
    let originalArrivals = 0;
    const handler = h.workers[0].onmessage;
    const failed = h.api.send(id, first, first, () => { originalArrivals++; });
    handler({ data: { acknowledgement: first, sequence: first } });
    await failed;
    h.api.acknowledgement(id, first); // An invalid managed response remains taken without completion.
    const independent = h.api.send(id, other, other, () => {});
    handler({ data: { acknowledgement: other, sequence: other } });
    await independent;
    h.api.acknowledgement(id, other);
    h.api.completeAcknowledgement(id, other);

    const next = h.api.send(id, later, later, () => assert.fail('Retirement must prevent this arrival.'));
    const refused = assert.rejects(next, /Unexpected worker acknowledgement/u);
    handler({ data: { acknowledgement: first, sequence: first } });
    await refused;
    handler({ data: { acknowledgement: later, sequence: later } });
    assert.equal(originalArrivals, 1);
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    assert.equal(h.workers[0].terminated, true);
    assert.equal(h.errors.filter(entry => entry[0] === 'retired').length, 1);
    h.api.dispose(id);
});

for (const duplicate of [false, true]) {
    test(`unmatched or duplicate ACK faults the session (${duplicate})`, async () => {
        const h = await clientHarness(), id = await h.ready(); h.api.activate(id);
        const a = commandIdentity(1n), pending = h.api.send(id, a, a, () => {}); pending.catch(() => {});
        h.clock(501); h.tick();
        if (duplicate) { h.workers[0].onmessage({ data: { acknowledgement: a, sequence: a } }); await pending; }
        h.workers[0].onmessage({ data: { acknowledgement: duplicate ? a : commandIdentity(2n), sequence: duplicate ? a : commandIdentity(2n) } });
        assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
        assert.equal(h.workers[0].terminated, true);
        assert.equal(stallFlags(h), 0); h.api.dispose(id);
    });
}

test('pins an exact terminal arrival before resolving its send lease', async () => {
    const h = await clientHarness(), id = await h.ready(); h.api.activate(id);
    const a = commandIdentity(1n), b = commandIdentity(2n), c = commandIdentity(3n);
    const received: string[] = [];
    const arrival = (identity: Uint8Array, name: string, expected: bigint): void => {
        const bytes = h.api.eventBytes(id);
        assert.equal(new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength).getBigUint64(0, true), expected);
        assert.throws(() => h.api.acknowledgement(id, identity), /not available/u);
        received.push(`${name} arrived`);
    };
    const pa = h.api.send(id, a, a, () => arrival(a, 'A', 1n)).then(() => received.push('A resolved'));
    const pb = h.api.send(id, b, b, () => arrival(b, 'B', 2n)).then(() => received.push('B resolved'));
    h.workers[0].onmessage({ data: { acknowledgement: b, sequence: b } });
    assert.deepEqual(received, ['B arrived']);
    await pb;
    h.workers[0].onmessage({ data: { acknowledgement: a, sequence: a } });
    assert.deepEqual(received, ['B arrived', 'B resolved', 'A arrived']);
    await pa;
    h.api.acknowledgement(id, a);
    await assert.rejects(h.api.send(id, c, c, () => {}), /capacity/u);
    h.api.acknowledgement(id, b); h.api.completeAcknowledgement(id, b);
    const pc = h.api.send(id, c, c, () => { received.push('C arrived'); });
    h.workers[0].onmessage({ data: { acknowledgement: c, sequence: c } }); await pc;
    assert.deepEqual(received, ['B arrived', 'B resolved', 'A arrived', 'A resolved', 'C arrived']);
    assert.throws(() => h.api.acknowledgement(id, a), /not available/u);
    h.api.dispose(id);
});

test('Dispose ACK completes its exact browser lease before an unacknowledged Step retires', async () => {
    const h = await clientHarness(), id = await h.ready(); h.api.activate(id);
    const step = commandIdentity(9_007_199_254_740_993n), dispose = commandIdentity(9_007_199_254_740_994n);
    const arrivals: bigint[] = [];
    const stepping = h.api.send(id, step, step, () => { arrivals.push(9_007_199_254_740_993n); });
    const indeterminate = assert.rejects(stepping, /unacknowledged operations are Indeterminate/u);
    const disposing = h.api.send(id, dispose, dispose, () => { arrivals.push(9_007_199_254_740_994n); });
    h.workers[0].onmessage({ data: { acknowledgement: dispose, sequence: dispose } });
    await disposing;
    assert.deepEqual(arrivals, [9_007_199_254_740_994n]);
    assert.throws(() => h.api.acknowledgement(id, step), /not available/u);
    const reply = h.api.acknowledgement(id, dispose);
    assert.equal(new DataView(reply.buffer, reply.byteOffset, reply.byteLength).getBigUint64(0, true), 9_007_199_254_740_994n);
    h.api.completeAcknowledgement(id, dispose);
    assert.equal(h.errors.length, 0);
    h.api.dispose(id);
    await indeterminate;
    assert.deepEqual(arrivals, [9_007_199_254_740_994n]);
});

for (const retired of ['memoryResult', 'candidateTimedOut']) {
    test(`the deleted worker channel ${retired} is an unknown envelope that faults the session`, async () => {
        const h = await clientHarness(), id = await h.ready(); h.api.activate(id);
        h.workers[0].onmessage({ data: { [retired]: retired === 'memoryResult' ? new Uint8Array(128) : true } });
        assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
        assert.match(String(h.errors.find(entry => entry[0] === 'retired')?.[1]), /Unknown worker transport envelope/u);
        h.api.dispose(id);
    });
}


test('two animation owners send sequential controls only after managed ACK delivery returns', async () => {
    const h = await clientHarness(), id = await h.ready();
    startAnimation(h);
    const first = new Uint8Array(96), second = new Uint8Array(96);
    new DataView(first.buffer).setBigUint64(48, 4n, true);
    new DataView(second.buffer).setBigUint64(48, 5n, true);
    h.api.animationControl(id, first);
    h.onOutput(() => assert.throws(() => h.api.animationControl(id, second), /pending/u));
    const ack = new Uint8Array(96); new DataView(ack.buffer).setUint32(52, AnimationOutputKind.Acknowledgement, true);
    h.workers[1].onmessage({ data: { animationOutput: ack } });
    assert.equal(h.errors.length, 0);
    h.onOutput(() => {}); h.api.animationControl(id, second);
    h.workers[1].onmessage({ data: { animationOutput: ack } });
    assert.equal(h.messages.filter(message => message.animationControl).length, 2);
    assert.equal(h.errors.length, 0); h.api.dispose(id);
});

// ENGINE-ONE-WAY-INSTALL D7 (OW-3): an Animation worker that is ready and then fails is retired alone; the session keeps its Simulation
// worker, stays ready and keeps delivering reads, the managed client hears of it once, and later Animation controls post nothing.
function startAnimation(h: Harness): void {
    h.workers[1].onmessage({ data: { ready: true } });
}
for (const failure of ['failure envelope', 'onerror'] as const) {
    test(`an Animation failure retires only the Animation consumer (${failure})`, async () => {
        const h = await clientHarness(), id = await h.ready();
        h.api.activate(id);
        startAnimation(h);
        if (failure === 'onerror') h.workers[1].onerror({ message: 'Animation worker crashed.' });
        else h.workers[1].onmessage({ data: { failure: true, detail: 'Animation host faulted.' } });
        assert.equal(h.workers[1].terminated, true, 'the Animation worker is retired');
        assert.equal(h.workers[0].terminated, false, 'the Simulation worker is not terminated');
        assert.equal(h.api.status(id), WorkshopTransportState.Ready, 'the session stays ready');
        assert.equal(h.errors.length, 1, 'one report, and no session retirement');
        assert.equal(h.errors[0][0], 'animationRetired');
        assert.match(String(h.errors[0][1]), failure === 'onerror' ? /Animation worker crashed/u : /Animation host faulted/u);
        h.commitTick(1, 1);
        assert.equal(h.api.newestTick(id, 1), 1, 'the page still finds the ticks');
        h.api.animationControl(id, new Uint8Array(96));
        assert.equal(h.messages.filter(message => message.animationControl).length, 0, 'a later Animation control posts nothing');
        assert.equal(h.errors.length, 1);
        h.api.dispose(id);
    });
}
test('an Animation failure before it is ready still rejects creation', async () => {
    const h = await clientHarness();
    h.workers[1].onerror({ message: 'Animation worker crashed.' });
    await assert.rejects(h.creation, /Animation worker crashed/u);
    assert.ok(h.workers.every(worker => worker.terminated), 'startup never waits on a worker that will not be ready');
});
test('an Animation failure after creation but before it is ready fails the session', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.workers[1].onerror({ message: 'Animation worker crashed.' });
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    assert.deepEqual(h.errors.map(entry => entry[0]), ['retired']);
    assert.ok(h.workers.every(worker => worker.terminated));
    h.api.dispose(id);
});

// The channels of one moment come as one batch of any size, and nothing is sent back for it.
test('every batch of Animation channels reaches managed admission whole and in order, and none is answered', async () => {
    const h = await clientHarness(), id = await h.ready();
    startAnimation(h);
    const sent = h.messages.length, admitted: number[][] = [];
    h.onBatch(() => { admitted.push([...h.api.eventBytes(id)]); });
    const batches = [[1, 2, 3], [4], [5, 6, 7, 8, 9]];
    for (const batch of batches) h.workers[1].onmessage({ data: { animationBatch: Uint8Array.from(batch) } });
    assert.deepEqual(admitted, batches);
    assert.equal(h.messages.length, sent);
    assert.equal(h.outputCalls(), 0, 'a batch is no answer to a control');
    assert.equal(h.errors.length, 0); h.api.dispose(id);
});
test('an answer to a control that was never sent retires the Animation consumer', async () => {
    const h = await clientHarness(), id = await h.ready();
    startAnimation(h);
    h.workers[1].onmessage({ data: { animationOutput: new Uint8Array(96) } });
    assert.equal(h.outputCalls(), 0);
    assert.deepEqual(h.errors.map(entry => entry[0]), ['animationRetired']);
    h.api.dispose(id);
});

test('the page is given the reason even when the game throws while it hears of the failure', async () => {
    const h = await clientHarness(); await h.ready();
    h.onRetired(() => { throw new Error('the game is already gone'); });
    assert.throws(() => h.workers[0].onerror({ message: 'The simulation crashed.' }), /already gone/u);
    assert.equal(h.stops.length, 1); assert.match(String(h.stops[0]), /The simulation crashed/u);
});

test('transport retirement retains error name message stack and nested cause', async () => {
    const h = await clientHarness(), id = await h.ready();
    const cause = new Error('underlying transport cause'); cause.name = 'TransportCause'; cause.stack = 'cause-stack-marker';
    const error = new Error('outer transport failure', { cause }); error.name = 'TransportFailure'; error.stack = 'outer-stack-marker';
    h.failIsolation(error);
    assert.throws(() => h.api.now(), /outer transport failure/u);
    const detail = h.errors.find(entry => entry[0] === 'retired')?.[1];
    assert.equal(typeof detail, 'string');
    for (const fragment of ['TransportFailure', 'outer transport failure', 'outer-stack-marker',
        'TransportCause', 'underlying transport cause', 'cause-stack-marker']) {
        assert.ok(String(detail).includes(fragment), fragment);
    }
    h.api.dispose(id);
});

