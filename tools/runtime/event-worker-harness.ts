import * as poseRing from '../../CuriousContraptions.web/wwwroot/pose-ring.js';
import * as clockRing from '../../CuriousContraptions.web/wwwroot/clock-ring.js';
import fs from 'node:fs/promises';
import path from 'node:path';
import vm from 'node:vm';
import assert from 'node:assert/strict';
import { EventRingMemory } from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import * as committedReadSlot from '../../CuriousContraptions.web/wwwroot/committed-read-slot.js';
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
export async function eventWorker(dispatch = async (identity: Uint8Array) =>
    new DataView(identity.buffer, identity.byteOffset, 8).getBigUint64(0, true).toString()) {
    const posted: SharedArrayBuffer[] = [], posePosted: SharedArrayBuffer[] = [];
    const egress: Array<{ readIdentity: Uint8Array; read: Uint8Array } |
        { scheduleControl: Uint8Array } | { acknowledgement: Uint8Array; sequence: Uint8Array }> = [];
    let imports: ManagedImports | undefined;
    const scope: {
        onmessage: ((event: { data: unknown; ports: readonly HarnessPort[] }) => Promise<void>) | null;
        postMessage(message: unknown): void;
        close(): void;
    } = {
        onmessage: null,
        postMessage(message) {
            if (message !== null && typeof message === 'object' && 'eventRing' in message && message.eventRing instanceof SharedArrayBuffer)
                posted.push(message.eventRing);
            if (message !== null && typeof message === 'object' && 'poseRing' in message && message.poseRing instanceof SharedArrayBuffer)
                posePosted.push(message.poseRing);
            if (message !== null && typeof message === 'object') {
                assert.ok(!('failure' in message), 'Emitted worker retired during physical egress.');
                if ('readIdentity' in message && message.readIdentity instanceof Uint8Array && 'read' in message && message.read instanceof Uint8Array)
                    egress.push({ readIdentity: message.readIdentity, read: message.read });
                if ('scheduleControl' in message && message.scheduleControl instanceof Uint8Array)
                    egress.push({ scheduleControl: message.scheduleControl });
                if ('acknowledgement' in message && message.acknowledgement instanceof Uint8Array &&
                    'sequence' in message && message.sequence instanceof Uint8Array)
                    egress.push({ acknowledgement: message.acknowledgement, sequence: message.sequence });
            }
        },
        close() {}
    };
    const context = vm.createContext({ self: scope, console, performance,
        Uint8Array, Uint32Array, Float32Array, Float64Array, ArrayBuffer, SharedArrayBuffer,
        BigInt64Array, BigUint64Array, DataView, Atomics, MessageChannel: HarnessMessageChannel,
        MessagePort: HarnessPort, setTimeout, clearTimeout, setInterval, clearInterval });
    const runtime = {
        setModuleImports(_name: string, value: ManagedImports) { imports = value; },
        getAssemblyExports: async () => ({ CuriousContraptions: { Simulation: { Program: {
            InitializeHost: () => {}, ScheduleRoles: () => [WorkshopRuntimeRole.Browser, WorkshopRuntimeRole.Animation], AnimationPeer: () => new Uint8Array(0),
            AcknowledgeRead: () => {},
            Dispatch: dispatch
        } } } }),
        getConfig: () => ({ mainAssemblyName: 'EventRingControl' })
    };
    const source = await fs.readFile(path.join(process.cwd(), 'CuriousContraptions.Simulation/wwwroot/worker.js'), 'utf8');
    const worker = new vm.SourceTextModule(source, { context });
    await worker.link(async name => {
        if (name.includes('pose-ring')) return new vm.SyntheticModule(Object.keys(poseRing), function () { for (const [key, value] of Object.entries(poseRing)) this.setExport(key, value); }, { context });
        if (name === '../event-ring-cursor.js')
            return new vm.SyntheticModule(['EventRingMemory'], function () { this.setExport('EventRingMemory', EventRingMemory); }, { context });
        if (name === '../committed-read-slot.js') return new vm.SyntheticModule(Object.keys(committedReadSlot), function () {
            for (const [key, value] of Object.entries(committedReadSlot)) this.setExport(key, value); }, { context });
        if (name === '../clock-ring.js') return new vm.SyntheticModule(Object.keys(clockRing), function () {
            for (const [key, value] of Object.entries(clockRing)) this.setExport(key, value);
        }, { context });
        const names = name.includes('dotnet') ? ['dotnet'] : ['admitNativeClock', 'nativeNow', 'nativeClockEvidence'];
        return new vm.SyntheticModule(names, function () {
            for (const name of names) this.setExport(name,
                name === 'dotnet' ? { create: async () => runtime } :
                name === 'admitNativeClock' ? async () => {} :
                name === 'nativeNow' ? () => 0 : () => { throw new Error('Unused event harness boundary.'); });
        }, { context });
    });
    await worker.evaluate();
    assert.ok(imports);
    return { imports, posted, posePosted, egress, async acknowledgeRead(readIdentity: Uint8Array) {
        assert.ok(scope.onmessage);
        await scope.onmessage({ data: { readAcknowledged: readIdentity }, ports: [] });
    }, async deliverCommand(identity: Uint8Array) {
        assert.ok(scope.onmessage);
        await scope.onmessage({ data: { bytes: identity }, ports: [] });
    }, async seatAnimationPort(port: HarnessPort) {
        assert.ok(scope.onmessage);
        await scope.onmessage({ data: { animationPort: port }, ports: [port] });
    } };
}

export async function replayManagedOrderedEgress(input: {
    rows: readonly { response: string; identity: string; pose: string; committed: boolean }[];
    poseOwner: string;
    reservations: readonly { response: string; identity: string; observationPending: boolean; requiresEarlierRead: boolean }[];
}) {
    const worker = await eventWorker();
    const bytes = (hex: string) => new Uint8Array(Buffer.from(hex, 'hex'));
    const hex = (value: Uint8Array) => Buffer.from(value).toString('hex');
    const owner = bytes(input.poseOwner);
    worker.imports.preparePose(owner, 0, 16);
    worker.imports.commitPose(owner);
    for (const row of input.rows)
        worker.imports.publish(bytes(row.response), bytes(row.identity), bytes(row.pose), false, row.committed);
    assert.equal(worker.egress.length, 1);
    for (const reservation of input.reservations) {
        const identity = bytes(reservation.identity);
        worker.imports.reserveAcknowledgement(bytes(reservation.response), identity, reservation.observationPending, reservation.requiresEarlierRead);
        await worker.deliverCommand(identity);
    }
    assert.equal(worker.egress.length, 2, 'Only the ordinary refusal can pass an earlier queued physical read.');
    const [first, ordinary] = worker.egress;
    assert.ok('readIdentity' in first);
    assert.ok('acknowledgement' in ordinary);
    await worker.acknowledgeRead(first.readIdentity);
    assert.equal(worker.egress.length, 4);
    const [, , earlier, barrier] = worker.egress;
    assert.ok('readIdentity' in earlier);
    assert.ok('acknowledgement' in barrier);
    process.stdout.write(JSON.stringify([[hex(ordinary.sequence), hex(ordinary.acknowledgement)],
        [hex(earlier.readIdentity), hex(earlier.read)], [hex(barrier.sequence), hex(barrier.acknowledgement)]]));
}

export async function replayManagedPauseEgress(input: {
    rows: readonly { response: string; identity: string; pose: string; committed: boolean }[];
    poseOwner: string;
    poseBodies: number;
    command: string;
    ready: string;
    controls: readonly string[];
    reservation: { response: string; identity: string; observationPending: boolean; requiresEarlierRead: boolean };
}) {
    const { poseClient } = await import('./pose-client-harness.js');
    const bytes = (hex: string) => new Uint8Array(Buffer.from(hex, 'hex'));
    const hex = (value: Uint8Array) => Buffer.from(value).toString('hex');
    const decodeCommand = (data: Uint8Array) => WorkshopCommand.getRootAsWorkshopCommand(openFrame(data, WireRootIdentifier.WorkshopCommand));
    const decodeResponse = (data: Uint8Array) => WorkshopResponse.getRootAsWorkshopResponse(openFrame(data, WireRootIdentifier.WorkshopResponse));
    const session = (data: Uint8Array | null) => {
        assert.ok(data?.length === 16);
        const view = new DataView(data.buffer, data.byteOffset, data.byteLength);
        return [view.getBigUint64(0, true), view.getBigUint64(8, true)];
    };
    const sent = bytes(input.command);
    const expected = decodeCommand(sent);
    const reservation = input.reservation;
    const sequence = bytes(reservation.identity);
    assert.equal(input.rows.length, 1);
    assert.equal(input.controls.length, 2);
    const read = input.rows[0];
    const identity = bytes(read.identity);
    const bootstrap = identity.slice(0, 16);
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
        assert.deepEqual(session(actual.sessionArray()), session(expected.sessionArray()));
        worker.imports.publish(bytes(read.response), identity, bytes(read.pose), false, read.committed);
        for (const control of input.controls) worker.imports.scheduleControl(bytes(control), WorkshopRuntimeRole.Browser);
        worker.imports.reserveAcknowledgement(bytes(reservation.response), sequence, reservation.observationPending, reservation.requiresEarlierRead);
        return input.ready;
    });
    const owner = bytes(input.poseOwner);
    worker.imports.preparePose(owner, input.poseBodies, 16);
    worker.imports.commitPose(owner);

    const assertPaused = (response: WorkshopResponse) => {
        assert.equal(response.phase(), SimulationPhase.Paused);
        assert.equal(response.outcome(), CommandOutcome.Applied);
        assert.equal(response.reason(), WorkshopRejection.None);
    };
    let dispatch: Promise<void> | undefined, echo: Promise<void> | undefined;
    let receipt: Uint8Array | undefined;
    const arrivals: WorkshopResponse[] = [];
    const delivered: string[][] = [];
    const client = await poseClient({
        bootstrap,
        toWorker(data) {
            if ('bytes' in data && data.bytes instanceof Uint8Array) {
                assert.equal(dispatch, undefined);
                dispatch = worker.deliverCommand(data.bytes.slice());
            } else if ('readAcknowledged' in data && data.readAcknowledged instanceof Uint8Array) {
                assert.equal(delivered.length, 1, 'The physical callback must run before the receipt.');
                assert.equal(echo, undefined);
                receipt = data.readAcknowledged;
                echo = worker.acknowledgeRead(receipt);
            } else assert.fail('Unexpected Browser egress during joined Pause.');
        },
        physical(readBytes, readIdentity) {
            assert.equal(echo, undefined);
            delivered.push([hex(readIdentity), hex(readBytes)]);
        },
        schedule(control) { delivered.push([hex(control)]); }
    });
    try {
        const { api, id } = client;
        api.qualified(id);
        const settled = api.send(id, sent, sequence, () => {
            assert.equal(delivered.length, 3, 'Browser arrives after its Read, Prepare and Commit callbacks.');
            const ordered = decodeResponse(api.eventBytes(id));
            assertPaused(ordered);
            assert.equal(ordered.sequence(), expected.sequence());
            assert.deepEqual(session(ordered.sessionArray()), session(bootstrap));
            arrivals.push(ordered);
        });
        assert.ok(dispatch);
        await dispatch;
        assert.equal(worker.egress.length, 1, 'The posted Read owns the flight before Pause controls and readiness.');
        assert.equal(arrivals.length, 0);
        assert.throws(() => api.acknowledgement(id, sequence), /not available/);
        client.deliver(worker.egress[0]);
        assert.ok(echo);
        await echo;
        assert.ok(receipt);
        assert.equal(worker.egress.length, 4);
        for (const message of worker.egress.slice(1)) client.deliver(message);
        await settled;
        assert.equal(arrivals.length, 1);
        const [ordered] = arrivals;
        assert.throws(() => api.completeAcknowledgement(id, sequence), /not leased/);
        const taken = api.acknowledgement(id, sequence);
        const takenResponse = decodeResponse(taken);
        assertPaused(takenResponse);
        assert.equal(takenResponse.sequence(), ordered.sequence());
        assert.equal(takenResponse.sequence(), expected.sequence());
        assert.equal(takenResponse.projection(), ordered.projection());
        assert.deepEqual(session(takenResponse.sessionArray()), session(bootstrap));
        assert.throws(() => api.acknowledgement(id, sequence), /not available/);
        api.completeAcknowledgement(id, sequence);
        assert.throws(() => api.completeAcknowledgement(id, sequence), /not leased/);
        delivered[0][0] = hex(receipt);
        delivered.push([hex(sequence), hex(taken)]);
        process.stdout.write(JSON.stringify(delivered));
    } finally { client.dispose(); }
}

export async function replayManagedPhysicalEgress(input: {
    rows: readonly { response: string; identity: string; pose: string; committed: boolean }[];
    poseOwner: string;
    control: string;
}) {
    const worker = await eventWorker();
    const bytes = (hex: string) => new Uint8Array(Buffer.from(hex, 'hex'));
    const hex = (value: Uint8Array) => Buffer.from(value).toString('hex');
    const owner = bytes(input.poseOwner);
    worker.imports.preparePose(owner, 0, 16);
    worker.imports.commitPose(owner);
    for (const row of input.rows)
        worker.imports.publish(bytes(row.response), bytes(row.identity), bytes(row.pose), false, row.committed);
    worker.imports.scheduleControl(bytes(input.control), WorkshopRuntimeRole.Browser);
    const delivered: string[][] = [];
    for (let i = 0; i < 3; i++) {
        assert.equal(worker.egress.length, i + 1);
        const item = worker.egress[i];
        assert.ok('readIdentity' in item);
        delivered.push([hex(item.readIdentity), hex(item.read)]);
        await worker.acknowledgeRead(item.readIdentity);
    }
    assert.equal(worker.egress.length, 4);
    const control = worker.egress[3];
    assert.ok('scheduleControl' in control);
    delivered.push([hex(control.scheduleControl)]);
    process.stdout.write(JSON.stringify(delivered));
}
