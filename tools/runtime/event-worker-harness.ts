import * as tickRing from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import fs from 'node:fs/promises';
import path from 'node:path';
import { setImmediate } from 'node:timers/promises';
import vm from 'node:vm';
import assert from 'node:assert/strict';
import { EventRingMemory } from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import type { ManagedImports } from './worker-contracts.js';
import { CommandKind, CommandOutcome, SimulationPhase, WireRootIdentifier, WorkshopCommand,
    WorkshopRejection, WorkshopResponse, WorkshopRuntimeRole } from '../e2e/.wire/curious-contraptions/wire.js';
import { HarnessPort } from './harness-port.js';
import { present } from '../present.js';
import { openFrame } from './wire-frame.js';

class HarnessMessageChannel {
    port1 = new HarnessPort();
    port2 = new HarnessPort();
}
type OrderedMessage = { scheduleControl: Uint8Array } | { failedAttempt: Uint8Array } | { acknowledgement: Uint8Array; sequence: Uint8Array };
export interface EventWorkerHarness {
    imports: ManagedImports;
    posted: SharedArrayBuffer[];
    egress: OrderedMessage[];
    deliverCommand: (identity: Uint8Array) => Promise<void>;
    seatAnimationPort: (port: HarnessPort) => Promise<void>;
}
export async function eventWorker(dispatch = (identity: Uint8Array): Promise<string> =>
    Promise.resolve(new DataView(identity.buffer, identity.byteOffset, 8).getBigUint64(0, true).toString())): Promise<EventWorkerHarness> {
    const posted: SharedArrayBuffer[] = [];
    // What the page must learn in order, as the worker posts it.
    const egress: OrderedMessage[] = [];
    let imports: ManagedImports | undefined;
    const scope: {
        onmessage: ((event: { data: unknown; ports: readonly HarnessPort[] }) => void) | null;
        postMessage: (message: unknown) => void;
        close: () => void;
    } = {
        onmessage: null,
        postMessage(message) {
            if (message === null || typeof message !== 'object') return;
            assert.ok(!('failure' in message), 'Emitted worker retired during physical egress.');
            if ('eventRing' in message && message.eventRing instanceof SharedArrayBuffer) posted.push(message.eventRing);
            if ('scheduleControl' in message && message.scheduleControl instanceof Uint8Array) {
                egress.push({ scheduleControl: message.scheduleControl });
            }
            if ('failedAttempt' in message && message.failedAttempt instanceof Uint8Array) {
                egress.push({ failedAttempt: message.failedAttempt });
            }
            if ('acknowledgement' in message && message.acknowledgement instanceof Uint8Array &&
                'sequence' in message && message.sequence instanceof Uint8Array) {
                egress.push({ acknowledgement: message.acknowledgement, sequence: message.sequence });
            }
        },
        close() {}
    };
    const context = vm.createContext({ self: scope, console, performance,
        Uint8Array, Uint32Array, Float32Array, Float64Array, ArrayBuffer, SharedArrayBuffer,
        BigInt64Array, BigUint64Array, DataView, Atomics, MessageChannel: HarnessMessageChannel,
        MessagePort: HarnessPort, setTimeout, clearTimeout, setInterval, clearInterval, queueMicrotask });
    const runtime = {
        setModuleImports(_name: string, value: ManagedImports) { imports = value; },
        getAssemblyExports: () => Promise.resolve({ CuriousContraptions: { Simulation: { Program: {
            InitializeHost: () => {}, Dispatch: dispatch
        } } } }),
        getConfig: () => ({ mainAssemblyName: 'EventRingControl' })
    };
    const builder: { withModuleConfig: () => object; create: () => Promise<object> } = { withModuleConfig: () => builder, create: () => Promise.resolve(runtime) };
    const source = await fs.readFile(path.join(process.cwd(), 'CuriousContraptions.Simulation/wwwroot/worker.js'), 'utf8');
    const worker = new vm.SourceTextModule(source, { context });
    await worker.link(name => {
        if (name === '../tick-ring.js') {
            return new vm.SyntheticModule(Object.keys(tickRing), function setExports() {
                for (const [key, value] of Object.entries(tickRing)) this.setExport(key, value); }, { context });
        }
        if (name === '../event-ring-cursor.js') {
            return new vm.SyntheticModule(['EventRingMemory'], function setExports() { this.setExport('EventRingMemory', EventRingMemory); }, { context });
        }
        assert.ok(name.includes('dotnet'), `Unexpected worker import ${name}`);
        return new vm.SyntheticModule(['dotnet'], function setExports() { this.setExport('dotnet', builder); }, { context });
    });
    await worker.evaluate();
    assert.ok(imports);
    /** The worker gets the message at once, and gives nothing back; the promise ends when it has done what it can. */
    const deliver = async (data: unknown, ports: readonly HarnessPort[]): Promise<void> => {
        assert.ok(scope.onmessage);
        scope.onmessage({ data, ports });
        await setImmediate();
    };
    return { imports, posted, egress, deliverCommand: (identity: Uint8Array) => deliver({ bytes: identity }, []),
        seatAnimationPort: (port: HarnessPort) => deliver({ animationPort: port }, [port]) };
}

/** The worker's present ring of ticks. It is one ring for the page and the Animation worker, so the Animation port shows it. */
async function presentTickRing(worker: EventWorkerHarness): Promise<() => SharedArrayBuffer> {
    const port = new HarnessPort();
    await worker.seatAnimationPort(port);
    return () => present(port.messages.flatMap(message => message !== null && typeof message === 'object' && 'tickRing' in message &&
        message.tickRing instanceof SharedArrayBuffer ? [message.tickRing] : []).at(-1));
}

const bytes = (hex: string): Uint8Array<ArrayBuffer> => new Uint8Array(Buffer.from(hex, 'hex'));
const hex = (value: Uint8Array): string => Buffer.from(value).toString('hex');

function heardMessage(message: OrderedMessage): EgressItem {
    if ('failedAttempt' in message) return { failedAttempt: hex(message.failedAttempt) };
    if ('scheduleControl' in message) return { control: hex(message.scheduleControl) };
    return { acknowledgement: hex(message.acknowledgement), sequence: hex(message.sequence) };
}

/** One thing that the managed Simulation hands to its worker script, or that the page hears of: a tick with its world and the depth its
 * rate needs, or one of the ordered messages. Bytes are in hexadecimal. */
export interface EgressItem {
    tick?: string; world?: number; number?: number; depth?: number;
    failedAttempt?: string; control?: string; acknowledgement?: string; sequence?: string;
}

/** Sends what the managed Simulation produced through the emitted worker while the page does not run at all, and then says what the page
 * meets when it comes back: each message, and the newest tick that it may show whenever that is another one. */
export async function replayManagedEgress(input: { world: number; rows: readonly EgressItem[] }): Promise<void> {
    const worker = await eventWorker(), ring = await presentTickRing(worker);
    for (const row of input.rows) {
        if (row.tick !== undefined) worker.imports.publish(bytes(row.tick), present(row.world), present(row.number), present(row.depth));
        else if (row.failedAttempt !== undefined) worker.imports.failedAttempt(bytes(row.failedAttempt));
        else if (row.control === undefined) {
            assert.ok(row.acknowledgement !== undefined && row.sequence !== undefined);
            worker.imports.reserveAcknowledgement(bytes(row.acknowledgement), bytes(row.sequence), false);
            await worker.deliverCommand(bytes(row.sequence));
        } else worker.imports.scheduleControl(bytes(row.control), WorkshopRuntimeRole.Browser);
    }
    const heard: EgressItem[] = [];
    const page = new tickRing.OrderedTickReader();
    page.ring.attach(ring());
    let shown: number | undefined;
    const look = (): void => {
        const newest = page.newestTick(input.world);
        if (newest !== undefined && newest !== shown) heard.push({ tick: hex(present(page.ring.readTick(input.world, newest))) });
        shown = newest;
    };
    look();
    for (const message of worker.egress) {
        page.countMessage();
        heard.push(heardMessage(message));
        look();
    }
    process.stdout.write(JSON.stringify(heard));
}

export async function replayManagedPauseEgress(input: {
    tick: string; world: number; number: number; depth: number;
    command: string; ready: string; controls: readonly string[];
    acknowledgement: string; sequence: string;
}): Promise<void> {
    const { pageClient } = await import('./page-client-harness.js');
    const decodeCommand = (data: Uint8Array): WorkshopCommand => WorkshopCommand.getRootAsWorkshopCommand(openFrame(data, WireRootIdentifier.WorkshopCommand));
    const decodeResponse = (data: Uint8Array): WorkshopResponse => WorkshopResponse.getRootAsWorkshopResponse(openFrame(data, WireRootIdentifier.WorkshopResponse));
    const session = (data: Uint8Array | null): bigint[] => {
        assert.ok(data?.length === 16);
        const view = new DataView(data.buffer, data.byteOffset, data.byteLength);
        return [view.getBigUint64(0, true), view.getBigUint64(8, true)];
    };
    const sent = bytes(input.command), sequence = bytes(input.sequence);
    const expected = decodeCommand(sent), bootstrap = new Uint8Array(present(expected.sessionArray()));
    assert.equal(input.controls.length, 2);
    const worker: EventWorkerHarness = await eventWorker(command => {
        const actual = decodeCommand(command);
        assert.equal(actual.kind(), CommandKind.Pause);
        assert.equal(actual.sequence(), expected.sequence());
        assert.equal(actual.epoch(), expected.epoch());
        assert.equal(actual.revision(), expected.revision());
        assert.equal(actual.revisionKind(), expected.revisionKind());
        assert.equal(actual.cadence(), expected.cadence());
        assert.equal(actual.projection(), expected.projection());
        assert.deepEqual(session(actual.sessionArray()), session(bootstrap));
        worker.imports.publish(bytes(input.tick), input.world, input.number, input.depth);
        for (const control of input.controls) worker.imports.scheduleControl(bytes(control), WorkshopRuntimeRole.Browser);
        worker.imports.reserveAcknowledgement(bytes(input.acknowledgement), sequence, false);
        return Promise.resolve(input.ready);
    });
    const ring = await presentTickRing(worker);
    const assertPaused = (response: WorkshopResponse): void => {
        assert.equal(response.phase(), SimulationPhase.Paused);
        assert.equal(response.outcome(), CommandOutcome.Applied);
        assert.equal(response.reason(), WorkshopRejection.None);
    };
    let dispatch: Promise<void> | undefined;
    const arrivals: WorkshopResponse[] = [];
    const delivered: EgressItem[] = [];
    const client = await pageClient({
        bootstrap,
        toWorker(data) {
            assert.ok('bytes' in data && data.bytes instanceof Uint8Array, 'The page sends commands only.');
            assert.equal(dispatch, undefined);
            dispatch = worker.deliverCommand(new Uint8Array(data.bytes));
        },
        schedule(control) { delivered.push({ control: hex(control) }); }
    });
    try {
        const { api, id } = client;
        const settled = api.send(id, sent, sequence, () => {
            assert.equal(delivered.length, 3, 'The answer arrives after the last tick, Prepare and Commit.');
            const ordered = decodeResponse(api.eventBytes(id));
            assertPaused(ordered);
            assert.equal(ordered.sequence(), expected.sequence());
            assert.deepEqual(session(ordered.sessionArray()), session(bootstrap));
            arrivals.push(ordered);
        });
        assert.ok(dispatch);
        await dispatch;
        assert.equal(worker.egress.length, 3, 'Nothing waits for the page.');
        assert.equal(arrivals.length, 0);
        assert.throws(() => api.acknowledgement(id, sequence), /not available/u);
        client.deliver({ tickRing: ring() });
        const last = api.readTick(id, input.world, api.newestTick(id, input.world));
        assert.ok(last, 'The last tick before the Pause needs no message.');
        delivered.push({ tick: hex(last) });
        for (const message of worker.egress) client.deliver(message);
        await settled;
        assert.equal(arrivals.length, 1);
        const [ordered] = arrivals;
        assert.throws(() => api.completeAcknowledgement(id, sequence), /not leased/u);
        const taken = api.acknowledgement(id, sequence);
        const takenResponse = decodeResponse(taken);
        assertPaused(takenResponse);
        assert.equal(takenResponse.sequence(), ordered.sequence());
        assert.equal(takenResponse.projection(), ordered.projection());
        assert.deepEqual(session(takenResponse.sessionArray()), session(bootstrap));
        assert.throws(() => api.acknowledgement(id, sequence), /not available/u);
        api.completeAcknowledgement(id, sequence);
        assert.throws(() => api.completeAcknowledgement(id, sequence), /not leased/u);
        delivered.push({ acknowledgement: hex(taken), sequence: hex(sequence) });
        process.stdout.write(JSON.stringify(delivered));
    } finally { client.dispose(); }
}
