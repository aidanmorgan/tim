import * as tickRing from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import * as clockRing from '../../CuriousContraptions.web/wwwroot/clock-ring.js';
import fs from 'node:fs/promises';
import path from 'node:path';
import vm from 'node:vm';
import assert from 'node:assert/strict';
import { EventRingMemory } from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import type { ManagedImports } from './worker-contracts.js';
import { CommandKind, CommandOutcome, SimulationPhase, WireRootIdentifier, WorkshopCommand,
    WorkshopRejection, WorkshopResponse, WorkshopRuntimeRole } from '../e2e/.wire/curious-contraptions/wire.js';
import { openFrame } from './wire-frame.js';

export class HarnessPort {
    readonly messages: unknown[] = [];
    onmessage: ((event: MessageEvent<unknown>) => void) | null = null;
    postMessage(message: unknown) { this.messages.push(message); }
    start() {}
    close() { this.onmessage = null; }
}
class HarnessMessageChannel {
    port1 = new HarnessPort();
    port2 = new HarnessPort();
}
type OrderedMessage = { scheduleControl: Uint8Array } | { failedAttempt: Uint8Array } | { acknowledgement: Uint8Array; sequence: Uint8Array };
export async function eventWorker(dispatch = async (identity: Uint8Array) =>
    new DataView(identity.buffer, identity.byteOffset, 8).getBigUint64(0, true).toString()) {
    const posted: SharedArrayBuffer[] = [];
    // What the page must learn in order, as the worker posts it.
    const egress: OrderedMessage[] = [];
    let imports: ManagedImports | undefined;
    const scope: {
        onmessage: ((event: { data: unknown; ports: readonly HarnessPort[] }) => Promise<void>) | null;
        postMessage(message: unknown): void;
        close(): void;
    } = {
        onmessage: null,
        postMessage(message) {
            if (message === null || typeof message !== 'object') return;
            assert.ok(!('failure' in message), 'Emitted worker retired during physical egress.');
            if ('eventRing' in message && message.eventRing instanceof SharedArrayBuffer) posted.push(message.eventRing);
            if ('scheduleControl' in message && message.scheduleControl instanceof Uint8Array)
                egress.push({ scheduleControl: message.scheduleControl });
            if ('failedAttempt' in message && message.failedAttempt instanceof Uint8Array)
                egress.push({ failedAttempt: message.failedAttempt });
            if ('acknowledgement' in message && message.acknowledgement instanceof Uint8Array &&
                'sequence' in message && message.sequence instanceof Uint8Array)
                egress.push({ acknowledgement: message.acknowledgement, sequence: message.sequence });
        },
        close() {}
    };
    const context = vm.createContext({ self: scope, console, performance,
        Uint8Array, Uint32Array, Float32Array, Float64Array, ArrayBuffer, SharedArrayBuffer,
        BigInt64Array, BigUint64Array, DataView, Atomics, MessageChannel: HarnessMessageChannel,
        MessagePort: HarnessPort, setTimeout, clearTimeout, setInterval, clearInterval, queueMicrotask });
    const runtime = {
        setModuleImports(_name: string, value: ManagedImports) { imports = value; },
        getAssemblyExports: async () => ({ CuriousContraptions: { Simulation: { Program: {
            InitializeHost: () => {}, AnimationPeer: () => new Uint8Array(0),
            Dispatch: dispatch
        } } } }),
        getConfig: () => ({ mainAssemblyName: 'EventRingControl' })
    };
    const source = await fs.readFile(path.join(process.cwd(), 'CuriousContraptions.Simulation/wwwroot/worker.js'), 'utf8');
    const worker = new vm.SourceTextModule(source, { context });
    await worker.link(async name => {
        if (name === '../tick-ring.js') return new vm.SyntheticModule(Object.keys(tickRing), function () {
            for (const [key, value] of Object.entries(tickRing)) this.setExport(key, value); }, { context });
        if (name === '../event-ring-cursor.js')
            return new vm.SyntheticModule(['EventRingMemory'], function () { this.setExport('EventRingMemory', EventRingMemory); }, { context });
        if (name === '../clock-ring.js') return new vm.SyntheticModule(Object.keys(clockRing), function () {
            for (const [key, value] of Object.entries(clockRing)) this.setExport(key, value);
        }, { context });
        const names = name.includes('dotnet') ? ['dotnet'] : ['admitNativeClock', 'nativeNow', 'nativeClockEvidence'];
        return new vm.SyntheticModule(names, function () {
            for (const name of names) this.setExport(name,
                name === 'dotnet' ? { withModuleConfig() { return this; }, create: async () => runtime } :
                name === 'admitNativeClock' ? async () => {} :
                name === 'nativeNow' ? () => 0 : () => { throw new Error('Unused event harness boundary.'); });
        }, { context });
    });
    await worker.evaluate();
    assert.ok(imports);
    return { imports, posted, egress, async deliverCommand(identity: Uint8Array) {
        assert.ok(scope.onmessage);
        await scope.onmessage({ data: { bytes: identity }, ports: [] });
    }, async seatAnimationPort(port: HarnessPort) {
        assert.ok(scope.onmessage);
        await scope.onmessage({ data: { animationPort: port }, ports: [port] });
    } };
}

/** The worker's present ring of ticks. It is one ring for the page and the Animation worker, so the Animation port shows it. */
async function presentTickRing(worker: Awaited<ReturnType<typeof eventWorker>>) {
    const port = new HarnessPort();
    await worker.seatAnimationPort(port);
    return () => port.messages.flatMap(message => message !== null && typeof message === 'object' && 'tickRing' in message &&
        message.tickRing instanceof SharedArrayBuffer ? [message.tickRing] : []).at(-1)!;
}

const bytes = (hex: string) => new Uint8Array(Buffer.from(hex, 'hex'));
const hex = (value: Uint8Array) => Buffer.from(value).toString('hex');

/** One thing that the managed Simulation hands to its worker script, or that the page hears of: a tick with its world and the depth its
 * rate needs, or one of the ordered messages. Bytes are in hexadecimal. */
export interface EgressItem {
    tick?: string; world?: number; number?: number; depth?: number;
    failedAttempt?: string; control?: string; acknowledgement?: string; sequence?: string;
}

/** Sends what the managed Simulation produced through the emitted worker while the page does not run at all, and then says what the page
 * meets when it comes back: each message, and the newest tick that it may show whenever that is another one. */
export async function replayManagedEgress(input: { world: number; rows: readonly EgressItem[] }) {
    const worker = await eventWorker(), ring = await presentTickRing(worker);
    for (const row of input.rows) {
        if (row.tick !== undefined) worker.imports.publish(bytes(row.tick), row.world!, row.number!, row.depth!);
        else if (row.failedAttempt !== undefined) worker.imports.failedAttempt(bytes(row.failedAttempt));
        else if (row.control !== undefined) worker.imports.scheduleControl(bytes(row.control), WorkshopRuntimeRole.Browser);
        else {
            assert.ok(row.acknowledgement !== undefined && row.sequence !== undefined);
            worker.imports.reserveAcknowledgement(bytes(row.acknowledgement), bytes(row.sequence), false);
            await worker.deliverCommand(bytes(row.sequence));
        }
    }
    const heard: EgressItem[] = [];
    const page = new tickRing.OrderedTickReader();
    page.ring.attach(ring());
    let shown: number | undefined;
    const look = () => {
        const newest = page.newestTick(input.world);
        if (newest !== undefined && newest !== shown) heard.push({ tick: hex(page.ring.readTick(input.world, newest)!) });
        shown = newest;
    };
    look();
    for (const message of worker.egress) {
        page.countMessage();
        heard.push('failedAttempt' in message ? { failedAttempt: hex(message.failedAttempt) }
            : 'scheduleControl' in message ? { control: hex(message.scheduleControl) }
            : { acknowledgement: hex(message.acknowledgement), sequence: hex(message.sequence) });
        look();
    }
    process.stdout.write(JSON.stringify(heard));
}

export async function replayManagedPauseEgress(input: {
    tick: string; world: number; number: number; depth: number;
    command: string; ready: string; controls: readonly string[];
    acknowledgement: string; sequence: string;
}) {
    const { pageClient } = await import('./page-client-harness.js');
    const decodeCommand = (data: Uint8Array) => WorkshopCommand.getRootAsWorkshopCommand(openFrame(data, WireRootIdentifier.WorkshopCommand));
    const decodeResponse = (data: Uint8Array) => WorkshopResponse.getRootAsWorkshopResponse(openFrame(data, WireRootIdentifier.WorkshopResponse));
    const session = (data: Uint8Array | null) => {
        assert.ok(data?.length === 16);
        const view = new DataView(data.buffer, data.byteOffset, data.byteLength);
        return [view.getBigUint64(0, true), view.getBigUint64(8, true)];
    };
    const sent = bytes(input.command), sequence = bytes(input.sequence);
    const expected = decodeCommand(sent), bootstrap = expected.sessionArray()!.slice();
    assert.equal(input.controls.length, 2);
    const worker: Awaited<ReturnType<typeof eventWorker>> = await eventWorker(async command => {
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
        return input.ready;
    });
    const ring = await presentTickRing(worker);
    const assertPaused = (response: WorkshopResponse) => {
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
            dispatch = worker.deliverCommand(data.bytes.slice());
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
        assert.throws(() => api.acknowledgement(id, sequence), /not available/);
        client.deliver({ tickRing: ring() });
        const last = api.readTick(id, input.world, api.newestTick(id, input.world));
        assert.ok(last, 'The last tick before the Pause needs no message.');
        delivered.push({ tick: hex(last) });
        for (const message of worker.egress) client.deliver(message);
        await settled;
        assert.equal(arrivals.length, 1);
        const [ordered] = arrivals;
        assert.throws(() => api.completeAcknowledgement(id, sequence), /not leased/);
        const taken = api.acknowledgement(id, sequence);
        const takenResponse = decodeResponse(taken);
        assertPaused(takenResponse);
        assert.equal(takenResponse.sequence(), ordered.sequence());
        assert.equal(takenResponse.projection(), ordered.projection());
        assert.deepEqual(session(takenResponse.sessionArray()), session(bootstrap));
        assert.throws(() => api.acknowledgement(id, sequence), /not available/);
        api.completeAcknowledgement(id, sequence);
        assert.throws(() => api.completeAcknowledgement(id, sequence), /not leased/);
        delivered.push({ acknowledgement: hex(taken), sequence: hex(sequence) });
        process.stdout.write(JSON.stringify(delivered));
    } finally { client.dispose(); }
}
