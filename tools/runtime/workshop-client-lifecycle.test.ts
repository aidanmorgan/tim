import * as poseRing from '../../CuriousContraptions.web/wwwroot/pose-ring.js';
import { pathToFileURL } from 'node:url';
import type { TestContext } from 'node:test';
import type { ClockRing } from './worker-contracts.js';
type ClientApi = typeof import('../../CuriousContraptions.web/wwwroot/workshop-client.js');
interface Timer { callback(): void; delay: number; }
interface Posted { clockRing?: SharedArrayBuffer; animationControl?: Uint8Array; [key: string]: unknown; }
interface HarnessWorker { terminated: boolean; onmessage(event: { data: unknown }): void; onerror(event: { message: string }): void; onmessageerror(event: unknown): void; }
type Harness = Awaited<ReturnType<typeof clientHarness>>;
// Deterministic controls for the actual JS client at its native-clock, Worker,
// timer and managed-delegate boundaries. No browser/GPU qualification is claimed.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import nodeTest from 'node:test';
// Every case is bounded: a harness that can never settle (a creation that fails before its workers exist, a leaked port or timer)
// fails here within the bound instead of hanging the run.
const TestBoundMilliseconds = 10_000;
const test = (name: string, body: (context: TestContext) => void | Promise<void>) => nodeTest(name, { timeout: TestBoundMilliseconds }, body);
import vm from 'node:vm';
import * as clockRing from '../../CuriousContraptions.web/wwwroot/clock-ring.js';
import { EventRingCursor, eventDelivery } from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import { AnimationOutputKind, AnimationProperty, NativeClockProfile, WorkshopCaptureMode, WorkshopRuntimeRole } from '../e2e/.wire/curious-contraptions/wire.js';
import { WorkshopTransportState } from '../e2e/.enums/mirrored.js';
import { LoadingStage } from '../../CuriousContraptions.web/wwwroot/workshop-isolation.js';
/** These two stand for the page's own classes: their module needs a page to load. */
class FileFailure extends Error {}
class MemoryFailure extends Error { constructor(cause?: unknown) { super('not enough memory', { cause }); } }

const path = pathToFileURL('CuriousContraptions.web/wwwroot/workshop-client.js');
const source = readFileSync(path, 'utf8');

async function clientHarness(loadRuntimes = true, failAnimationConstructor = false, captureMode: WorkshopCaptureMode = WorkshopCaptureMode.Production) {
    const intervals = new Map<number, Timer>(), timers = new Map<number, Timer>(), workers: HarnessWorker[] = [], errors: unknown[][] = [], probes: number[] = [], messages: Posted[] = [];
    let timerId = 0, milliseconds = 0, publishedId = 0, calls = 0, outputCalls = 0, clockReplies = 0, simulationRuns = true;
    let outputCallback: (() => void) | undefined, readCallback: (() => void) | undefined;
    let observationCallback: (() => void) | undefined, resolveWorker!: () => void;
    let retiredCallback: (() => void) | undefined;
    const stops: unknown[] = []; // the reasons handed to the page to show
    const stages: { stage: LoadingStage; done?: number }[] = []; // what the loading screen is told
    // Every clock reply wait the client starts (the real ring's Atomics.waitAsync). A test awaits these waits themselves, not a
    // wall-clock pause: the client's own continuation is attached first, so once a wait has settled its reply was delivered
    // or dropped.
    const replyWaits: ReturnType<typeof clockRing.requestReply>[] = [];
    const workerCreated = new Promise<void>(resolve => { resolveWorker = resolve; });
    const profile = new Float64Array([NativeClockProfile.IsolatedWitnessedPerformanceNow, 1, 1, 0, 0.001, 1, 1]);
    let isolationFailure: Error | undefined;
    let isolationChecksBeforeFailure = 0;
    const notice = { hidden: true };
    const page = { baseURI: 'http://127.0.0.1:8060/', hidden: false, getElementById: (name: string) => name === 'silence-notice' ? notice : null };
    const context = {
        Uint8Array, Float64Array, DataView, URL, Map, Error, Array, Promise, Math,
        SharedArrayBuffer, BigInt64Array, Float32Array, Atomics,
        createClockRing: clockRing.createClockRing, attachClockRing: clockRing.attachClockRing,
        // The harness clock moves only when a test moves it, so the short watch before the wait reads one that moves by itself.
        requestReply: (clock: Parameters<typeof clockRing.requestReply>[0], role: WorkshopRuntimeRole, probe: Uint8Array) => {
            let watched = 0;
            const wait = clockRing.requestReply(clock, role, probe, () => milliseconds + (watched += 0.25));
            replyWaits.push(wait); return wait;
        },
        heartbeat: clockRing.heartbeat, EventRingCursor, eventDelivery,
        document: page,
        nativeNow: () => milliseconds,
        nativeClockEvidence: () => Array.from(profile), admitNativeClock: async () => {},
        requireIsolation: () => { if (isolationFailure && isolationChecksBeforeFailure-- <= 0) throw isolationFailure; }, watchIsolation: () => () => {}, isolationQualified: () => {},
        isolationEvidence: () => ({}), stopIsolation: (error: unknown) => { stops.push(error); },
        console: { error: (...args: unknown[]) => errors.push(args) },
        setInterval: (callback: () => void, delay: number) => {
            const id = ++timerId; intervals.set(id, { callback, delay }); return id;
        },
        clearInterval: (id: number) => intervals.delete(id),
        setTimeout: (callback: () => void, delay: number) => {
            const id = ++timerId; timers.set(id, { callback, delay }); return id;
        },
        clearTimeout: (id: number) => timers.delete(id),
        MessageChannel: class { port1: { close(): void }; port2: { close(): void }; constructor() { this.port1 = { close() {} }; this.port2 = { close() {} }; } },
        Worker: class implements HarnessWorker {
            terminated = false;
            onmessage: HarnessWorker['onmessage'] = () => {};
            onerror: HarnessWorker['onerror'] = () => {};
            onmessageerror: HarnessWorker['onmessageerror'] = () => {};
            constructor() { if (failAnimationConstructor && workers.length === 1) throw new Error('Animation constructor failed'); workers.push(this); resolveWorker(); }
            postMessage(message: Posted) { messages.push(message); }
            terminate() { this.terminated = true; }
        }
    };
    const realm = vm.createContext(context);
    const module = new vm.SourceTextModule(source, { context: realm });
    await module.link(name => {
        const values: Record<string, unknown> = name.includes('pose-ring') ? poseRing
            : name.includes('clock-ring') ? { ...clockRing, requestReply: context.requestReply }
            : name.includes('event-ring') ? { EventRingCursor, eventDelivery }
            : name.includes('native-clock') ? { admitNativeClock: context.admitNativeClock, nativeNow: context.nativeNow, nativeClockEvidence: context.nativeClockEvidence }
            : { FileFailure, MemoryFailure, requireIsolation: context.requireIsolation, watchIsolation: context.watchIsolation, isolationQualified: context.isolationQualified, isolationEvidence: context.isolationEvidence, stopIsolation: context.stopIsolation, reportStage: (stage: LoadingStage, done?: number) => { stages.push({ stage, done }); } };
        return new vm.SyntheticModule(Object.keys(values), function () { for (const [key, value] of Object.entries(values)) this.setExport(key, value); }, { context: realm });
    });
    await module.evaluate();
    const api = module.namespace as unknown as ClientApi;
    const session = new Uint8Array(16); session[0] = 1;
    const peer = new Uint8Array(64), view = new DataView(peer.buffer);
    view.setUint32(4, NativeClockProfile.IsolatedWitnessedPerformanceNow, true); peer.set(session, 8); // bytes 0..3: zero padding
    view.setBigUint64(24, 1n, true); view.setBigUint64(40, 1n, true); view.setBigUint64(48, 100000n, true);
    view.setUint32(56, WorkshopRuntimeRole.Browser, true); view.setUint32(60, WorkshopRuntimeRole.Simulation, true);
    // The managed service sends one owned probe per tick and a stand-in clock master answers it through the ring, as the
    // Simulation-owned master context does; the reply is delivered to the managed callback when the wait resolves.
    let probeSequence = 0n;
    const service = () => {
        calls++; probes.push(publishedId);
        const probe = new Uint8Array(clockRing.ProbeBytes), probeView = new DataView(probe.buffer);
        probe.set(peer, 0); probeView.setBigUint64(64, ++probeSequence, true); probeView.setBigInt64(72, 0n, true);
        api.probe(publishedId, probe);
        const ringBuffer = messages.find(message => message.clockRing)?.clockRing;
        if (!ringBuffer) return;
        const clock = clockRing.attachClockRing(ringBuffer);
        clockRing.serveRequests(clock, { [WorkshopRuntimeRole.Browser]: peer }, () => clockRing.nanoseconds(milliseconds));
        // A running Simulation beats the ring between its tick turns (worker.js); a hung one stops.
        if (simulationRuns) clockRing.beat(clock);
    };
    const creation = api.create(session, [64, 72, 96], captureMode, false,
        () => { clockReplies++; }, () => readCallback?.(), () => {}, () => { outputCalls++; outputCallback?.(); }, service, () => observationCallback?.(),
        detail => errors.push(['observation', detail]), detail => { errors.push(['retired', detail]); retiredCallback?.(); },
        detail => errors.push(['animationRetired', detail]));
    creation.catch(() => {});
    // A creation that rejects before constructing its workers (e.g. a missing module binding) fails the harness with its own error;
    // waiting only for the first Worker left the test pending forever with an idle event loop.
    await Promise.race([workerCreated, creation.then(() => { throw new Error('Creation settled before its workers existed.'); })]);
    await Promise.resolve();
    assert.equal(intervals.size, 0, 'creation must not schedule managed service');
    if (!failAnimationConstructor) assert.equal(workers.length, 2, 'both runtime loads start concurrently');
    const runtimeReady = (index: number) => workers[index].onmessage({ data: { awaitingBootstrap: true } });
    if (loadRuntimes && !failAnimationConstructor) { runtimeReady(0); runtimeReady(1); }
    return {
        api, creation, intervals, timers, workers, errors, probes, messages, runtimeReady, stops, stages,
        onRetired: (callback: () => void) => { retiredCallback = callback; },
        failIsolation: (error: Error, after = 0) => { isolationFailure = error; isolationChecksBeforeFailure = after; },
        onOutput: (callback: () => void) => { outputCallback = callback; },
        onRead: (callback: () => void) => { readCallback = callback; },
        onObservation: (callback: () => void) => { observationCallback = callback; },
        calls: () => calls, outputCalls: () => outputCalls, clockReplies: () => clockReplies, publish: (id: number) => { publishedId = id; },
        /** The outcomes of every reply wait, including any started while settling, once each has settled and the client has
         * handled it. */
        replyWaitsSettled: async () => {
            const outcomes = [];
            while (replyWaits.length) outcomes.push(...await Promise.allSettled(replyWaits.splice(0)));
            return outcomes;
        },
        peer,
        /** The stand-in master answers whatever is requested in the ring now (a reply that lands late). */
        serveRing: () => {
            const ringBuffer = messages.find(message => message.clockRing)?.clockRing;
            clockRing.serveRequests(clockRing.attachClockRing(ringBuffer!), { [WorkshopRuntimeRole.Browser]: peer }, () => clockRing.nanoseconds(milliseconds));
        },
        clock: (value: number) => { milliseconds = value; },
        hangSimulation: () => { simulationRuns = false; }, resumeSimulation: () => { simulationRuns = true; },
        notice, hide: (hidden: boolean) => { page.hidden = hidden; },
        ready: async () => {
            workers[0].onmessage({ data: { ready: true, captureMode, nativeClock: profile, masterPeer: peer } });
            return await creation;
        },
        tick: () => {
            assert.equal(intervals.size, 1);
            const interval = [...intervals.values()][0];
            assert.equal(interval.delay, 10);
            interval.callback();
        }
    };
}

test('normal publication activates exactly one service', async () => {
    const h = await clientHarness(), id = await h.ready();
    assert.equal(id, 1); h.publish(id); h.api.activate(id); h.tick();
    assert.deepEqual(h.probes, [id]); assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    assert.equal(h.errors.length, 0);
    assert.equal(h.messages.length, 2, 'the probe travels through the clock ring, never as a Simulation worker message');
    h.api.dispose(id);
    assert.equal(h.intervals.size, 0);
});

// Story 9A.1 (F.10): bytes 0..3 of the master peer are zero padding where the clock wire version stood. The retired version 4,
// or any non-zero byte there, is not the authoritative bootstrap and the session is refused; the test above is the zero control.
for (const [label, offset, value] of [['the retired clock wire version 4', 0, 4], ['a non-zero high padding byte', 3, 1]] as const) {
    test('a master peer whose leading padding holds ' + label + ' is refused', async () => {
        const h = await clientHarness();
        h.peer[offset] = value;
        await assert.rejects(h.ready(), /Invalid authoritative master bootstrap/);
    });
}

test('delayed managed publication has no callback until explicit activation', async () => {
    const h = await clientHarness(), id = await h.ready();
    await Promise.resolve(); await Promise.resolve();
    assert.equal(h.intervals.size, 0);
    assert.equal(h.calls(), 0); assert.deepEqual(h.probes, []);
    h.publish(id); h.api.activate(id); h.tick();
    assert.deepEqual(h.probes, [id]); assert.equal(h.errors.length, 0);
    h.api.dispose(id);
});

test('default and missing IDs reject without scheduling or changing the ready owner', async () => {
    const h = await clientHarness(), id = await h.ready();
    for (const invalid of [0, 2]) assert.throws(() => h.api.activate(invalid), /disposed/);
    assert.equal(h.intervals.size, 0); assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    h.publish(id); h.api.activate(id); h.tick();
    assert.deepEqual(h.probes, [id]); h.api.dispose(id);
});

test('pre-ready activation rejects atomically and subsequent legitimate activation succeeds', async () => {
    const h = await clientHarness();
    assert.throws(() => h.api.activate(1), /one ready owner/);
    assert.equal(h.intervals.size, 0); assert.equal(h.calls(), 0);
    const id = await h.ready(); h.publish(id); h.api.activate(id); h.tick();
    assert.deepEqual(h.probes, [id]); h.api.dispose(id);
});

test('duplicate activation preserves the one original timer and owner state', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.publish(id); h.api.activate(id);
    const timer = [...h.intervals.values()][0];
    assert.throws(() => h.api.activate(id), /one ready owner/);
    assert.equal(h.intervals.size, 1); assert.equal([...h.intervals.values()][0], timer);
    h.tick(); assert.deepEqual(h.probes, [id]); assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    h.api.dispose(id);
});

// Defect: a slow device or connection is refused because time has passed. Correct: only a reported failure ends a start.
test('a start that takes three hours completes with no error', async () => {
    const h = await clientHarness(false), hour = 60 * 60 * 1000;
    const expire = () => { for (const timer of [...h.timers.values()]) timer.callback(); };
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
// Defect: a device on which the clocks take long shows "Starting the workshop" without a reason, and the player reloads in vain.
test('the loading screen says when the clocks take long to match, and that the start goes on once they do', async () => {
    const h = await clientHarness();
    const shown = () => h.stages.map(({ stage }) => stage).filter(stage => stage !== LoadingStage.LoadingSimulation);
    assert.deepEqual(shown(), [LoadingStage.StartingWorkshop]);
    h.workers[0].onmessage({ data: { matchingClocks: true } }); // the Simulation's own clocks
    assert.deepEqual(shown(), [LoadingStage.StartingWorkshop, LoadingStage.MatchingClocks]);
    const id = await h.ready();
    assert.equal(shown().at(-1), LoadingStage.StartingWorkshop);
    h.clock(1000); h.publish(id); h.api.activate(id);
    h.clock(3900); h.tick();
    assert.equal(shown().at(-1), LoadingStage.StartingWorkshop, 'control: a start of ordinary length says nothing');
    h.clock(4100); h.tick(); h.tick();
    assert.equal(shown().at(-1), LoadingStage.MatchingClocks);
    const sequence = new Uint8Array(8); sequence[0] = 1;
    h.api.send(id, new Uint8Array(8), sequence, () => {}).catch(() => {});
    h.clock(9000); h.tick();
    assert.deepEqual(shown(), [LoadingStage.StartingWorkshop, LoadingStage.MatchingClocks, LoadingStage.StartingWorkshop,
        LoadingStage.MatchingClocks, LoadingStage.StartingWorkshop]);
    h.api.dispose(id);
});
test('a simulation that is silent while the game starts is not taken for hung', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.clock(1000); h.publish(id); h.api.activate(id); h.hangSimulation();
    serviceFor(h, 1010, 5000);
    assert.equal(h.api.status(id), WorkshopTransportState.Ready); assert.deepEqual(h.errors, []);
    h.api.dispose(id);
});
// Defect: the page cannot tell a file that did not arrive from a worker that refuses the browser, and gives the wrong advice.
for (const index of [0, 1]) for (const fileFailure of [true, false]) test(`worker ${index} that reports a failed load rejects the start with its reason (a file: ${fileFailure})`, async () => {
    const h = await clientHarness(false);
    h.workers[index].onmessage({ data: { failure: true, fileFailure, detail: 'The runtime could not load. Error: download failed' } });
    await assert.rejects(h.creation, /could not load.*download failed/);
    assert.equal(h.stops[0] instanceof FileFailure, fileFailure);
    assert.ok(h.workers.every(worker => worker.terminated));
});
for (const index of [0, 1]) test(`worker ${index} that gets no memory rejects the start for that reason and not for a missing file`, async () => {
    const h = await clientHarness(false);
    h.workers[index].onmessage({ data: { failure: true, memoryFailure: true, detail: 'The runtime could not load. RangeError: Out of memory' } });
    await assert.rejects(h.creation, /not enough memory/);
    assert.ok(h.stops[0] instanceof MemoryFailure);
});
for (const index of [0, 1]) for (const [message, fileFailure] of [['', true], ['A line of the worker threw.', false]] as const)
    test(`worker ${index} whose error ${fileFailure ? 'has no message did not arrive' : 'has a message is no missing file'}`, async () => {
        const h = await clientHarness(false); h.workers[index].onerror({ message });
        await assert.rejects(h.creation, fileFailure ? /worker could not be loaded/ : /A line of the worker threw/); assert.equal(h.stops[0] instanceof FileFailure, fileFailure);
    });

test('worker failure rejects activation without invoking managed service', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.workers[0].onerror({ message: 'controlled worker failure' });
    assert.throws(() => h.api.activate(id), /controlled worker failure/);
    assert.equal(h.intervals.size, 0); assert.equal(h.calls(), 0);
    h.api.dispose(id);
});

test('disposal before managed publication prevents later activation', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.api.dispose(id); h.publish(id);
    assert.throws(() => h.api.activate(id), /disposed/);
    assert.equal(h.calls(), 0); assert.equal(h.intervals.size, 0);
    assert.equal(h.workers[0].terminated, true);
});

test('disposal after activation makes a captured late callback inert', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.publish(id); h.api.activate(id);
    const late = [...h.intervals.values()][0].callback;
    h.api.dispose(id); late();
    assert.equal(h.calls(), 0); assert.equal(h.intervals.size, 0);
    assert.throws(() => h.api.activate(id), /disposed/);
    assert.equal(h.errors.length, 0);
});

test('failure after activation makes a captured late callback inert', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.publish(id); h.api.activate(id);
    const late = [...h.intervals.values()][0].callback;
    h.workers[0].onerror({ message: 'controlled worker failure' }); late();
    assert.equal(h.calls(), 0); assert.equal(h.intervals.size, 0);
    assert.throws(() => h.api.activate(id), /controlled worker failure/); h.api.dispose(id);
});

// Murdoch-2 R2-F2 (Story 9.4b): the BH10 cleanup, proved. A failed client holds no clock ring, and a clock reply that the
// master writes after the failure (the probe was already waiting) is never delivered to the retired managed client.
function ownedProbe(h: Harness, sequence: number) {
    const probe = new Uint8Array(clockRing.ProbeBytes), view = new DataView(probe.buffer);
    probe.set(h.peer, 0); view.setBigUint64(64, BigInt(sequence), true); view.setBigInt64(72, 0n, true);
    return probe;
}
test('a failed client detaches its clock ring', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.publish(id); h.api.activate(id);
    assert.doesNotThrow(() => h.api.probe(id, ownedProbe(h, 1)));
    h.workers[0].onerror({ message: 'controlled worker failure' });
    assert.throws(() => h.api.probe(id, ownedProbe(h, 2)), /clock ring|failure|retired/);
    h.api.dispose(id);
});
/** Exactly one reply wait was pending, and it settled with the master's answer (not the 250 ms release, which is null). */
function assertOneAnsweredWait(outcomes: PromiseSettledResult<clockRing.ClockAnswer | null>[], label: string) {
    assert.equal(outcomes.length, 1, `${label}: exactly one reply wait was pending`);
    assert.equal(outcomes[0].status, 'fulfilled', `${label}: the wait settled without error`);
    assert.notEqual(outcomes[0].value, null, `${label}: the master answered it`);
}
test('a clock reply landing after the client failed is never delivered', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.publish(id); h.api.activate(id);
    h.tick();
    assertOneAnsweredWait(await h.replyWaitsSettled(), 'control');
    assert.equal(h.clockReplies(), 1, 'control: an answered probe is delivered');
    h.api.probe(id, ownedProbe(h, 100)); // the master has not answered it yet
    h.workers[0].onerror({ message: 'controlled worker failure' });
    h.serveRing(); // the master answers the waiting probe after the failure
    assertOneAnsweredWait(await h.replyWaitsSettled(), 'after the failure');
    assert.equal(h.clockReplies(), 1, 'the failed client dropped the answered reply');
    assert.deepEqual(h.errors.filter(([kind]) => kind !== 'retired'), []);
    h.api.dispose(id);
});
test('a clock reply landing after disposal is never delivered', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.publish(id); h.api.activate(id);
    h.api.probe(id, ownedProbe(h, 100));
    h.api.dispose(id);
    h.serveRing();
    assertOneAnsweredWait(await h.replyWaitsSettled(), 'after disposal');
    assert.equal(h.clockReplies(), 0, 'the disposed client dropped the answered reply');
});

// Story 9.4b (game-grade envelope): a clock reply missing for longer than the former 1000 ms liveness bound never faults
// the session. The C# mapping recalibrates as counted telemetry (WorkshopClockDerivationTests,
// ALapsedMappingLifetimeIsACountedRecalibration); the service keeps running and keeps probing.
test('a clock reply missing beyond 1000ms never faults the session and the service keeps probing', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.clock(1000); h.publish(id); h.api.activate(id); h.tick();
    assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    const probes = h.probes.length;
    h.clock(1000.001); h.tick(); h.clock(5000); h.tick();
    assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    assert.deepEqual(h.errors, []);
    assert.equal(h.intervals.size, 1, 'the service interval still runs');
    assert.ok(h.probes.length > probes, 'the C# service callback keeps probing');
    h.api.dispose(id);
});

// The owner's rule: a game is never stopped for being slow. A silent Simulation keeps its session and its machine for as long as the
// player waits; after ten seconds of silence the page says so, and the next beat takes the notice away.
function serviceFor(h: Harness, from: number, milliseconds: number) {
    for (let at = from; at <= from + milliseconds; at += 10) { h.clock(at); h.tick(); }
}
function assertAlive(h: Harness, id: number) {
    assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    assert.deepEqual(h.errors, []);
    assert.ok(h.workers.every(worker => !worker.terminated), 'no worker is stopped');
}
test('a Simulation silent for a second and a half goes on without a word', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.clock(1000); h.publish(id); h.api.activate(id); h.tick();
    h.hangSimulation(); serviceFor(h, 1010, 1500);
    h.resumeSimulation(); serviceFor(h, 2520, 100);
    assertAlive(h, id);
    assert.equal(h.notice.hidden, true);
    h.api.dispose(id);
});

test('a long silence shows the notice, ends nothing, and the next beat takes the notice away', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.clock(1000); h.publish(id); h.api.activate(id); h.tick();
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

test('time in which the page slept or was hidden is no silence of the Simulation', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.clock(1000); h.publish(id); h.api.activate(id); h.tick();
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
    h.clock(1000); h.publish(id); h.api.activate(id); h.tick();
    h.hangSimulation(); serviceFor(h, 1010, 10_100);
    assert.equal(h.notice.hidden, false, 'precondition: the notice is shown');
    h.workers[0].onerror({ message: 'out of memory' });
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    assert.match(String(h.errors[0][1]), /out of memory/);
    assert.equal(h.notice.hidden, true);
    h.api.dispose(id);
});


for (const order of [[0, 1], [1, 0]]) {
    test(`both runtimes must be ready before the one bootstrap (${order})`, async () => {
        const h = await clientHarness(false);
        h.clock(12000); h.runtimeReady(order[0]);
        assert.equal(h.messages.length, 0);
        h.runtimeReady(order[1]);
        assert.equal(h.messages.length, 1);
        const id = await h.ready();
        h.workers[0].onmessage({ data: { animationPeer: new Uint8Array(64) } });
        assert.ok(h.messages.at(-1)!.masterPort);
        assert.ok(h.messages.at(-1)!.clockRing instanceof SharedArrayBuffer, 'the Animation runtime receives the session clock ring');
        h.workers[1].onmessage({ data: { ready: true, nativeClock: new Float64Array([NativeClockProfile.IsolatedWitnessedPerformanceNow, 1, 1, 0, .001, 1, 1]) } });
        h.workers[1].onmessage({ data: { qualified: true } });
        assert.equal(h.errors.length, 0); h.api.dispose(id);
        assert.ok(h.workers.every(worker => worker.terminated));
    });
}
for (const index of [0, 1]) {
    test(`duplicate runtime readiness rejects worker ${index}`, async () => {
        const h = await clientHarness(false);
        h.runtimeReady(index); h.runtimeReady(index);
        await assert.rejects(h.creation, /Duplicate/);
        assert.ok(h.workers.every(worker => worker.terminated));
    });
    test(`early ready rejects worker ${index}`, async () => {
        const h = await clientHarness(false);
        h.workers[index].onmessage({ data: { ready: true } });
        await assert.rejects(h.creation, /Invalid/);
        assert.ok(h.workers.every(worker => worker.terminated));
    });
}
test('early Animation qualification rejects before bootstrap', async () => {
    const h = await clientHarness(false);
    h.workers[1].onmessage({ data: { qualified: true } });
    await assert.rejects(h.creation, /qualification/);
    assert.ok(h.workers.every(worker => worker.terminated));
});
test('duplicate authoritative Animation peer rejects without a second transfer', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.workers[0].onmessage({ data: { animationPeer: new Uint8Array(64) } });
    const count = h.messages.length;
    h.workers[0].onmessage({ data: { animationPeer: new Uint8Array(64) } });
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
    await assert.rejects(h.creation, /constructor failed/);
    assert.ok(h.workers.every(worker => worker.terminated));
});

test('premature Animation output fails without delivering to the managed consumer', async () => {
    const h = await clientHarness(false);
    h.workers[1].onmessage({ data: { animationOutput: new Uint8Array(104) } });
    await assert.rejects(h.creation, /precedes admission/);
    assert.equal(h.outputCalls(), 0); assert.ok(h.workers.every(worker => worker.terminated));
});

enum ResponseFixture { Mixed, ObsoleteAcknowledgement, ObsoleteRead, ShortRead }
for (const kind of [ResponseFixture.Mixed, ResponseFixture.ObsoleteAcknowledgement, ResponseFixture.ObsoleteRead, ResponseFixture.ShortRead]) {
    test('worker client refuses ' + ResponseFixture[kind] + ' response before dispatching a receipt', async () => {
        const h = await clientHarness(), id = await h.ready();
        h.publish(id); h.api.activate(id);
        const sequence = commandIdentity(1n);
        let arrivals = 0;
        const pending = h.api.send(id, sequence, sequence, () => { arrivals++; });
        const read = { read: new Uint8Array(4), readIdentity: new Uint8Array(24) };
        const acknowledgement = { acknowledgement: sequence, sequence };
        const fixtures = {
            [ResponseFixture.Mixed]: { ...acknowledgement, ...read },
            [ResponseFixture.ObsoleteAcknowledgement]: { ...acknowledgement, dispatchReadbackMs: 0 },
            [ResponseFixture.ObsoleteRead]: { ...read, dispatchReadbackMs: 0 },
            [ResponseFixture.ShortRead]: { ...read, readIdentity: new Uint8Array(23) }
        } satisfies Record<ResponseFixture, Record<string, unknown>>;
        const data = fixtures[kind];
        h.workers[0].onmessage({ data });
        await assert.rejects(pending, kind === ResponseFixture.ShortRead ? /receipt identity/ : /Invalid Workshop response envelope/);
        assert.equal(arrivals, 0);
        assert.equal(h.messages.filter(message => message.readAcknowledged).length, 0);
        h.api.dispose(id);
    });
}

test('the exact physical read identity is available to managed admission before its echo', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.publish(id); h.api.activate(id);
    const read = new Uint8Array([73]), readIdentity = new Uint8Array(24);
    const publication = 9_007_199_254_740_993n;
    const posted = () => h.messages.filter(message => message.readAcknowledged instanceof Uint8Array);
    new DataView(readIdentity.buffer).setBigUint64(16, publication, true);
    let admitted = false;
    h.onRead(() => {
        assert.equal(posted().length, 0);
        assert.equal(h.api.eventBytes(id)[0], 73);
        const receipt = h.api.eventReadIdentity(id);
        assert.equal(new DataView(receipt.buffer, receipt.byteOffset, receipt.byteLength).getBigUint64(16, true), publication);
        admitted = true;
    });
    h.workers[0].onmessage({ data: { read, readIdentity } });
    assert.ok(admitted);
    const receipt = posted()[0].readAcknowledged;
    assert.ok(receipt instanceof Uint8Array);
    assert.equal(new DataView(receipt.buffer, receipt.byteOffset, receipt.byteLength).getBigUint64(16, true), publication);
    assert.throws(() => h.api.eventReadIdentity(id), /No current physical read identity/);
    h.onRead(() => { throw new Error('managed receipt mismatch'); });
    h.workers[0].onmessage({ data: { read, readIdentity } });
    assert.equal(posted().length, 1);
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    h.api.dispose(id);
});

function commandIdentity(sequence: bigint) {
    // The 8-byte little-endian sequence C# hands the transport with a command (and the worker returns with its acknowledgement).
    const bytes = new Uint8Array(8);
    new DataView(bytes.buffer).setBigUint64(0, sequence, true);
    return bytes;
}
// Story 9A.3: the browser posts no stall flag, and a withheld read receipt never stops a run (ENGINE-ONE-WAY-INSTALL D3);
// the browser's command ages drive only the player's Backpressure and TimedOut state.
function stallFlags(h: Harness) { return h.messages.filter(item => Object.hasOwn(item, 'reliableStalled')).length; }

test('delayed valid ACK keeps Backpressure until managed validation completes, and posts no stall flag', async () => {
    const h = await clientHarness(), id = await h.ready(); h.publish(id); h.api.activate(id);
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
    assert.throws(() => h.api.completeAcknowledgement(id, bytes), /not leased/);
    assert.equal(stallFlags(h), 0, 'no stall flag is ever posted');
    h.api.dispose(id);
});

test('a command older than two seconds is TimedOut for the player, still without a stall flag', async () => {
    const h = await clientHarness(), id = await h.ready(); h.publish(id); h.api.activate(id);
    const bytes = commandIdentity(1n), pending = h.api.send(id, bytes, bytes, () => {}); pending.catch(() => {});
    h.clock(2000); h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Backpressure);
    h.clock(2001); h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.TimedOut);
    assert.equal(stallFlags(h), 0); h.api.dispose(id);
});

test('completing an older ACK cannot clear another aged request or exceed two leases', async () => {
    const h = await clientHarness(), id = await h.ready(); h.publish(id); h.api.activate(id);
    const a = commandIdentity(1n), b = commandIdentity(2n), c = commandIdentity(3n);
    const pa = h.api.send(id, a, a, () => {}), pb = h.api.send(id, b, b, () => {});
    h.clock(1001); h.tick();
    h.workers[0].onmessage({ data: { acknowledgement: a, sequence: a } }); await pa;
    h.api.acknowledgement(id, a);
    await assert.rejects(h.api.send(id, c, c, () => {}), /capacity/);
    h.api.completeAcknowledgement(id, a); h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Backpressure);
    h.workers[0].onmessage({ data: { acknowledgement: b, sequence: b } }); await pb;
    assert.throws(() => h.api.completeAcknowledgement(id, b), /not leased/);
    h.api.acknowledgement(id, b); h.api.completeAcknowledgement(id, b);
    h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    assert.equal(stallFlags(h), 0); h.api.dispose(id);
});

test('taken but invalid ACK cannot release capacity or report healthy without completion', async () => {
    const h = await clientHarness(), id = await h.ready(); h.publish(id); h.api.activate(id);
    const a = commandIdentity(1n), b = commandIdentity(2n), c = commandIdentity(3n);
    const pa = h.api.send(id, a, a, () => {});
    h.clock(1001); h.tick();
    h.workers[0].onmessage({ data: { acknowledgement: a, sequence: a } }); await pa;
    h.api.acknowledgement(id, a); // Managed rejection never calls completeAcknowledgement.
    assert.throws(() => h.api.acknowledgement(id, a), /not available/);
    assert.throws(() => h.api.completeAcknowledgement(id, c), /not leased/);
    const pb = h.api.send(id, b, b, () => {}); pb.catch(() => {});
    await assert.rejects(h.api.send(id, c, c, () => {}), /capacity/);
    h.clock(1002); h.tick(); assert.equal(h.api.status(id), WorkshopTransportState.Backpressure);
    const handler = h.workers[0].onmessage;
    h.api.dispose(id);
    handler({ data: { acknowledgement: b, sequence: b } });
    assert.throws(() => h.api.completeAcknowledgement(id, a), /disposed/);
    assert.equal(stallFlags(h), 0);
});

test('observation delivery failure reports its diagnostic while the command stays live', async () => {
    const h = await clientHarness(), id = await h.ready(); h.publish(id); h.api.activate(id);
    const command = commandIdentity(24n);
    h.onObservation(() => { throw new Error('Observation sink unavailable.'); });
    let arrivals = 0;
    const pending = h.api.send(id, command, command, () => { arrivals++; });
    h.workers[0].onmessage({ data: { observation: new Uint8Array(1) } });
    assert.equal(h.api.status(id), WorkshopTransportState.Ready);
    assert.equal(h.workers[0].terminated, false);
    assert.equal(arrivals, 0);
    assert.equal(h.errors.at(-1)?.[0], 'observation');
    assert.match(String(h.errors.at(-1)?.[1]), /Observation sink unavailable/);
    h.workers[0].onmessage({ data: { acknowledgement: command, sequence: command } });
    await pending;
    h.api.acknowledgement(id, command);
    h.api.completeAcknowledgement(id, command);
    assert.equal(arrivals, 1);
    h.api.dispose(id);
});

test('an observation interrupted by a native clock fault retires exactly once', async () => {
    const h = await clientHarness(), id = await h.ready(); h.publish(id); h.api.activate(id);
    h.onObservation(() => assert.fail('The clock fault must precede the observation callback.'));
    h.failIsolation(new Error('Observation clock lost isolation.'), 1);
    h.workers[0].onmessage({ data: { observation: new Uint8Array(1) } });
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    assert.deepEqual(h.errors.map(([kind]) => kind), ['retired']);
    assert.match(String(h.errors[0][1]), /Observation clock lost isolation/);
    h.api.dispose(id);
});

test('a duplicate refused ACK retires two charged seats and prevents a third send', async () => {
    const h = await clientHarness(), id = await h.ready(); h.publish(id); h.api.activate(id);
    const first = commandIdentity(21n), second = commandIdentity(22n), third = commandIdentity(23n);
    const handler = h.workers[0].onmessage;
    let arrivals = 0;
    for (const identity of [first, second]) {
        const sent = h.api.send(id, identity, identity, () => { arrivals++; });
        handler({ data: { acknowledgement: identity, sequence: identity } });
        await sent;
        h.api.acknowledgement(id, identity);
    }
    await assert.rejects(h.api.send(id, third, third, () => assert.fail('Unexpected third arrival.')), /capacity/);
    const before = h.messages.length;
    handler({ data: { acknowledgement: first, sequence: first } });
    for (const identity of [first, second])
        assert.throws(() => h.api.acknowledgement(id, identity), /Unexpected worker acknowledgement/);
    await assert.rejects(h.api.send(id, third, third, () => assert.fail('Retirement must prevent a third send.')),
        /Unexpected worker acknowledgement/);
    assert.equal(h.messages.length, before);
    assert.equal(arrivals, 2);
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    assert.deepEqual(h.errors.map(([kind]) => kind), ['retired']);
    h.api.dispose(id);
});

test('a duplicate original ACK retires its failed seat after the other seat is reused', async () => {
    const h = await clientHarness(), id = await h.ready(); h.publish(id); h.api.activate(id);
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
    const refused = assert.rejects(next, /Unexpected worker acknowledgement/);
    handler({ data: { acknowledgement: first, sequence: first } });
    await refused;
    handler({ data: { acknowledgement: later, sequence: later } });
    assert.equal(originalArrivals, 1);
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    assert.equal(h.workers[0].terminated, true);
    assert.equal(h.errors.filter(entry => entry[0] === 'retired').length, 1);
    h.api.dispose(id);
});

for (const duplicate of [false, true]) test(`unmatched or duplicate ACK faults the session (${duplicate})`, async () => {
    const h = await clientHarness(), id = await h.ready(); h.publish(id); h.api.activate(id);
    const a = commandIdentity(1n), pending = h.api.send(id, a, a, () => {}); pending.catch(() => {});
    h.clock(501); h.tick();
    if (duplicate) { h.workers[0].onmessage({ data: { acknowledgement: a, sequence: a } }); await pending; }
    h.workers[0].onmessage({ data: { acknowledgement: duplicate ? a : commandIdentity(2n), sequence: duplicate ? a : commandIdentity(2n) } });
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    assert.equal(h.workers[0].terminated, true);
    assert.equal(stallFlags(h), 0); h.api.dispose(id);
});

test('pins an exact terminal arrival before resolving its send lease', async () => {
    const h = await clientHarness(), id = await h.ready(); h.publish(id); h.api.activate(id);
    const a = commandIdentity(1n), b = commandIdentity(2n), c = commandIdentity(3n);
    const received: string[] = [];
    const arrival = (identity: Uint8Array, name: string, expected: bigint) => {
        const bytes = h.api.eventBytes(id);
        assert.equal(new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength).getBigUint64(0, true), expected);
        assert.throws(() => h.api.acknowledgement(id, identity), /not available/);
        received.push(name + ' arrived');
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
    await assert.rejects(h.api.send(id, c, c, () => {}), /capacity/);
    h.api.acknowledgement(id, b); h.api.completeAcknowledgement(id, b);
    const pc = h.api.send(id, c, c, () => { received.push('C arrived'); });
    h.workers[0].onmessage({ data: { acknowledgement: c, sequence: c } }); await pc;
    assert.deepEqual(received, ['B arrived', 'B resolved', 'A arrived', 'A resolved', 'C arrived']);
    assert.throws(() => h.api.acknowledgement(id, a), /not available/);
    h.api.dispose(id);
});

test('Dispose ACK completes its exact browser lease before an unacknowledged Step retires', async () => {
    const h = await clientHarness(), id = await h.ready(); h.publish(id); h.api.activate(id);
    const step = commandIdentity(9_007_199_254_740_993n), dispose = commandIdentity(9_007_199_254_740_994n);
    const arrivals: bigint[] = [];
    const stepping = h.api.send(id, step, step, () => { arrivals.push(9_007_199_254_740_993n); });
    const indeterminate = assert.rejects(stepping, /unacknowledged operations are Indeterminate/);
    const disposing = h.api.send(id, dispose, dispose, () => { arrivals.push(9_007_199_254_740_994n); });
    h.workers[0].onmessage({ data: { acknowledgement: dispose, sequence: dispose } });
    await disposing;
    assert.deepEqual(arrivals, [9_007_199_254_740_994n]);
    assert.throws(() => h.api.acknowledgement(id, step), /not available/);
    const reply = h.api.acknowledgement(id, dispose);
    assert.equal(new DataView(reply.buffer, reply.byteOffset, reply.byteLength).getBigUint64(0, true), 9_007_199_254_740_994n);
    h.api.completeAcknowledgement(id, dispose);
    assert.equal(h.errors.length, 0);
    h.api.dispose(id);
    await indeterminate;
    assert.deepEqual(arrivals, [9_007_199_254_740_994n]);
});

for (const retired of ['memoryResult', 'candidateTimedOut'])
    test(`the deleted worker channel ${retired} is an unknown envelope that faults the session`, async () => {
        const h = await clientHarness(), id = await h.ready(); h.publish(id); h.api.activate(id);
        h.workers[0].onmessage({ data: { [retired]: retired === 'memoryResult' ? new Uint8Array(128) : true } });
        assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
        assert.match(String(h.errors.find(entry => entry[0] === 'retired')?.[1]), /Unknown worker transport envelope/);
        h.api.dispose(id);
    });


test('two animation owners send sequential controls only after managed ACK delivery returns', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.workers[0].onmessage({ data: { animationPeer: new Uint8Array(64) } });
    h.workers[1].onmessage({ data: { ready: true, nativeClock: new Float64Array([NativeClockProfile.IsolatedWitnessedPerformanceNow, 1, 1, 0, .001, 1, 1]) } });
    h.workers[1].onmessage({ data: { qualified: true } });
    const first = new Uint8Array(104), second = new Uint8Array(104);
    new DataView(first.buffer).setBigUint64(56, 4n, true);
    new DataView(second.buffer).setBigUint64(56, 5n, true);
    h.api.animationControl(id, first);
    h.onOutput(() => assert.throws(() => h.api.animationControl(id, second), /pending/));
    const ack = new Uint8Array(104); new DataView(ack.buffer).setUint32(60, AnimationOutputKind.Acknowledgement, true);
    h.workers[1].onmessage({ data: { animationOutput: ack } });
    assert.equal(h.errors.length, 0);
    h.onOutput(() => {}); h.api.animationControl(id, second);
    h.workers[1].onmessage({ data: { animationOutput: ack } });
    assert.equal(h.messages.filter(message => message.animationControl).length, 2);
    assert.equal(h.errors.length, 0); h.api.dispose(id);
});

// ENGINE-ONE-WAY-INSTALL D7 (OW-3): a qualified Animation worker that fails is retired alone; the session keeps its Simulation worker,
// stays ready and keeps delivering reads, the managed client hears of it once, and later Animation controls post nothing.
function qualifyAnimation(h: Harness, id: number) {
    h.workers[0].onmessage({ data: { animationPeer: new Uint8Array(64) } });
    h.workers[1].onmessage({ data: { ready: true, nativeClock: new Float64Array([NativeClockProfile.IsolatedWitnessedPerformanceNow, 1, 1, 0, .001, 1, 1]) } });
    h.workers[1].onmessage({ data: { qualified: true } });
}
for (const failure of ['failure envelope', 'onerror'] as const) {
    test(`an Animation failure retires only the Animation consumer (${failure})`, async () => {
        const h = await clientHarness(), id = await h.ready();
        h.publish(id); h.api.activate(id);
        qualifyAnimation(h, id);
        if (failure === 'onerror') h.workers[1].onerror({ message: 'Animation worker crashed.' });
        else h.workers[1].onmessage({ data: { failure: true, detail: 'Animation host faulted.' } });
        assert.equal(h.workers[1].terminated, true, 'the Animation worker is retired');
        assert.equal(h.workers[0].terminated, false, 'the Simulation worker is not terminated');
        assert.equal(h.api.status(id), WorkshopTransportState.Ready, 'the session stays ready');
        assert.equal(h.errors.length, 1, 'one report, and no session retirement');
        assert.equal(h.errors[0][0], 'animationRetired');
        assert.match(String(h.errors[0][1]), failure === 'onerror' ? /Animation worker crashed/ : /Animation host faulted/);
        let reads = 0;
        h.onRead(() => { reads++; });
        h.workers[0].onmessage({ data: { read: new Uint8Array(4), readIdentity: new Uint8Array(24) } });
        assert.equal(reads, 1, 'reads keep reaching the managed client');
        h.api.animationControl(id, new Uint8Array(104));
        assert.equal(h.messages.filter(message => message.animationControl).length, 0, 'a later Animation control posts nothing');
        assert.equal(h.errors.length, 1);
        h.api.dispose(id);
    });
}
test('an Animation failure before qualification still rejects creation', async () => {
    const h = await clientHarness();
    h.workers[1].onerror({ message: 'Animation worker crashed.' });
    await assert.rejects(h.creation, /Animation worker crashed/);
    assert.ok(h.workers.every(worker => worker.terminated), 'startup never waits on a worker that will not qualify');
});
test('an Animation failure after creation but before qualification fails the session', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.workers[1].onerror({ message: 'Animation worker crashed.' });
    assert.equal(h.api.status(id), WorkshopTransportState.Indeterminate);
    assert.deepEqual(h.errors.map(entry => entry[0]), ['retired']);
    assert.ok(h.workers.every(worker => worker.terminated));
    h.api.dispose(id);
});

// Story 9A.44 (D7): the Animation worker writes the channel value as f32 at 56 and the property as u16 at 96; the client records
// exactly those, so a value no half-precision lane holds (0.34) and the declared property are read back unchanged.
test('an Animation sample records the f32 channel value at 56 and the u16 property at 96', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.workers[0].onmessage({ data: { animationPeer: new Uint8Array(64) } });
    h.workers[1].onmessage({ data: { ready: true, nativeClock: new Float64Array([NativeClockProfile.IsolatedWitnessedPerformanceNow, 1, 1, 0, .001, 1, 1]) } });
    h.workers[1].onmessage({ data: { qualified: true } });
    const sample = new Uint8Array(104), view = new DataView(sample.buffer);
    view.setUint32(60, AnimationOutputKind.Sample, true);   // the sample kind
    view.setBigUint64(64, 7n, true);        // its target
    view.setBigUint64(40, 9n, true);        // its ordinal
    view.setFloat32(56, 0.34, true);        // the f32 channel value
    view.setUint16(96, AnimationProperty.ColourBlend, true); // the animated property
    h.onOutput(() => {
        const recorded = h.api.eventBytes(id);
        const value = new DataView(recorded.buffer, recorded.byteOffset, recorded.byteLength);
        assert.equal(value.getFloat32(56, true), Math.fround(0.34), 'f32 reaches managed admission');
        assert.equal(value.getUint16(96, true), AnimationProperty.ColourBlend, 'property reaches managed admission');
        assert.equal(value.getBigUint64(40, true), 9n);
    });
    h.workers[1].onmessage({ data: { animationOutput: sample } });
    assert.equal(h.outputCalls(), 1);
    assert.equal(h.messages.filter(message => message.animationAcknowledged).length, 1);
    assert.equal(h.errors.length, 0); h.api.dispose(id);
});

test('the page is given the reason even when the game throws while it hears of the failure', async () => {
    const h = await clientHarness(); await h.ready();
    h.onRetired(() => { throw new Error('the game is already gone'); });
    assert.throws(() => h.workers[0].onerror({ message: 'The simulation crashed.' }), /already gone/);
    assert.equal(h.stops.length, 1); assert.match(String(h.stops[0]), /The simulation crashed/);
});

test('transport retirement retains error name message stack and nested cause', async () => {
    const h = await clientHarness(), id = await h.ready();
    const cause = new Error('underlying transport cause'); cause.name = 'TransportCause'; cause.stack = 'cause-stack-marker';
    const error = new Error('outer transport failure', { cause }); error.name = 'TransportFailure'; error.stack = 'outer-stack-marker';
    h.failIsolation(error);
    assert.throws(() => h.api.now(), /outer transport failure/);
    const detail = h.errors.find(entry => entry[0] === 'retired')?.[1];
    assert.equal(typeof detail, 'string');
    for (const fragment of ['TransportFailure', 'outer transport failure', 'outer-stack-marker',
        'TransportCause', 'underlying transport cause', 'cause-stack-marker'])
        assert.ok(String(detail).includes(fragment), fragment);
    h.api.dispose(id);
});

test('variable geometry reaches managed admission intact and acknowledges before subsequent output', async () => {
    const h = await clientHarness(), id = await h.ready();
    h.workers[0].onmessage({ data: { animationPeer: new Uint8Array(64) } });
    h.workers[1].onmessage({ data: { ready: true, nativeClock: new Float64Array([NativeClockProfile.IsolatedWitnessedPerformanceNow, 1, 1, 0, .001, 1, 1]) } });
    h.workers[1].onmessage({ data: { qualified: true } });
    for (const [ordinal, count] of [[1, 5], [2, 37]]) {
        const payload = new Uint8Array(128 + count * 12), data = new DataView(payload.buffer);
        data.setUint32(60, AnimationOutputKind.Geometry, true);
        data.setBigUint64(64, 6n << 32n, true);
        data.setBigUint64(40, BigInt(ordinal), true);
        data.setBigUint64(80, BigInt(ordinal * 2), true);
        data.setInt32(88, count, true);
        data.setFloat32(104, .25 * ordinal, true); data.setFloat32(116, -.5 * ordinal, true);
        for (let i = 0; i < count - 1; i++) data.setFloat32(128 + 12 * i, i * .125, true);
        h.onOutput(() => {
            assert.equal(h.messages.filter(message => message.animationAcknowledged).length, ordinal - 1,
                'managed admission completes before transport acknowledgement');
            const bytes = h.api.eventBytes(id);
            assert.equal(bytes.byteLength, 128 + count * 12);
            const delivered = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
            assert.equal(delivered.getBigUint64(64, true), 6n << 32n);
            assert.equal(delivered.getBigUint64(40, true), BigInt(ordinal));
            assert.equal(delivered.getBigUint64(80, true), BigInt(ordinal * 2));
            assert.equal(delivered.getInt32(88, true), count);
            assert.equal(delivered.getFloat32(104, true), .25 * ordinal);
            assert.equal(delivered.getFloat32(116, true), -.5 * ordinal);
            for (let i = 0; i < count; i++)
                assert.equal(delivered.getFloat32(128 + 12 * i, true), i == count - 1 ? 0 : i * .125);
        });
        h.workers[1].onmessage({ data: { animationOutput: payload } });
        assert.equal(h.outputCalls(), ordinal);
        assert.equal(h.messages.filter(message => message.animationAcknowledged).length, ordinal);
    }
    assert.equal(h.errors.length, 0); h.api.dispose(id);
});
