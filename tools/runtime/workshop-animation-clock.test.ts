// Murdoch-2 R2-F2 (Story 9.4b): the Animation worker's clock-ring cleanup, run against the shipped worker.js. A disposed
// worker holds no clock ring (it refuses to probe it), and a reply the master writes after disposal (the probe was already
// waiting) never reaches the managed host.
import assert from 'node:assert/strict';
import test from 'node:test';
import { once } from 'node:events';
import { MessageChannel } from 'node:worker_threads';
import * as clockRing from '../../CuriousContraptions.web/wwwroot/clock-ring.js';
import { TickRingWriter } from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import { CommittedReadAdmission } from '../e2e/.enums/mirrored.js';
import { animationPeer, animationWorker } from './animation-worker-harness.js';

function probe(sequence: number) {
    const bytes = new Uint8Array(clockRing.ProbeBytes), view = new DataView(bytes.buffer);
    bytes.set(animationPeer, 0); view.setBigUint64(64, BigInt(sequence), true); view.setBigInt64(72, 0n, true);
    return bytes;
}

test('a served Animation probe reaches the host (control)', async () => {
    const worker = await animationWorker();
    worker.imports.probe(probe(1));
    worker.serve(); await worker.settled();
    assert.equal(worker.replies.length, 1);
    worker.close();
});

test('a disposed Animation worker holds no clock ring and refuses to probe it', async () => {
    const worker = await animationWorker();
    worker.receive({ dispose: true });
    assert.throws(() => worker.imports.probe(probe(1)), /clock ring is retired/);
    worker.close();
});

test('a clock reply landing after the Animation worker was disposed never reaches the host', async () => {
    const worker = await animationWorker();
    worker.imports.probe(probe(1)); // the master has not answered it yet
    worker.receive({ dispose: true });
    worker.serve(); await worker.settled();  // the master answers the waiting probe after disposal
    assert.equal(worker.replies.length, 0);
    assert.equal(worker.messages.filter(message => message.failure).length, 0, 'a late reply is discarded, not a failure');
    worker.close();
});

// Story 9A.23 D1/D5: the Simulation worker posts each event ring on the master port; every Service turn first takes the whole records
// committed since this worker's own cursor (the shared reader), only while the ring's epoch is the installed one, then services.
function eventRing(epoch: bigint, sequences: bigint[]) {
    const buffer = new SharedArrayBuffer(64 + 4 * 64), view = new DataView(buffer);
    view.setUint32(0, 4, true); view.setUint32(4, 64, true); view.setBigUint64(8, epoch, true);
    for (const sequence of sequences) view.setBigUint64(64 + Number((sequence - 1n) % 4n) * 64, sequence, true);
    view.setBigUint64(16, sequences.at(-1) ?? 0n, true);
    return buffer;
}
test('each Service turn first delivers the new records of the installed epoch, once', async () => {
    const worker = await animationWorker();
    worker.send({ eventRing: eventRing(5n, [1n, 2n]) }); await worker.settled();
    assert.equal(worker.messages.filter(message => message.failure).length, 0, 'the ring envelope is the master port\'s own');
    assert.equal(worker.attachments, 1);
    worker.turn();
    assert.equal(worker.deliveries.length, 0, 'no world installed (epoch 0): the ring is held unread');
    worker.installed.epoch = 5;
    worker.turn();
    assert.equal(worker.deliveries.length, 1);
    const records: unknown = worker.deliveries[0]; assert.ok(records instanceof Uint8Array);
    const delivery = new DataView(records.buffer, records.byteOffset, records.byteLength);
    assert.deepEqual([delivery.getBigUint64(0, true), delivery.getBigUint64(8, true), records.length,
        delivery.getBigUint64(16, true), delivery.getBigUint64(80, true)], [5n, 0n, 16 + 128, 1n, 2n]);
    worker.turn();
    assert.deepEqual(worker.messages.filter(message => message.animationOutput).map(message =>
        new DataView(message.animationOutput.buffer).getBigUint64(40, true)), [0n, 1n, 1n]);
    assert.equal(worker.deliveries.length, 1, 'nothing new: no record is delivered twice');
    worker.close();
});

// Review F2: a ring older than the installed epoch (its world was replaced, and the new ring is not yet posted) is ignored by the
// worker: nothing reaches EventRecords, so AcceptEvents never sees a foreign epoch, and every turn still services.
test('a ring older than the installed epoch is ignored: no delivery, no foreign-epoch fault, and the turn still services', async () => {
    const worker = await animationWorker();
    worker.send({ eventRing: eventRing(5n, [1n, 2n]) }); await worker.settled();
    worker.installed.epoch = 6;
    worker.turn(); worker.turn();
    assert.deepEqual(worker.messages.filter(message => message.animationOutput).map(message =>
        new DataView(message.animationOutput.buffer).getBigUint64(40, true)), [0n, 0n]);
    assert.equal(worker.deliveries.length, 0, 'no delivery of the older epoch');
    assert.equal(worker.messages.filter(message => message.failure).length, 0, 'the worker is not faulted');
    worker.close();
});

for (const extraPort of [false, true]) test(
    `Animation outer control refuses an unowned ${extraPort ? 'port' : 'field'} before managed delivery`, async () => {
    const worker = await animationWorker();
    worker.receive({ animationControl: new Uint8Array([1]) });
    assert.equal(worker.browserControls, 1);
    if (extraPort) {
        const pair = new MessageChannel();
        const transferred = structuredClone(pair.port1, { transfer: [pair.port1] });
        try {
            const closed = once(transferred, 'close', { signal: AbortSignal.timeout(5000) });
            worker.receive({ animationControl: new Uint8Array([2]) }, [transferred]);
            await closed;
        } finally { transferred.close(); pair.port2.close(); }
    } else worker.receive({ animationControl: new Uint8Array([2]), unexpected: true });
    worker.receive({ animationControl: new Uint8Array([3]) });
    assert.equal(worker.browserControls, 1);
    assert.equal(worker.ownedClosed, 1);
    assert.equal(worker.closed, 1);
    assert.equal(worker.messages.filter(message => message.failure).length, 1);
});

test('an unreferenced transfer cannot attach an Animation event ring', async () => {
    const worker = await animationWorker();
    const incoming = new MessageChannel();
    const transfer = structuredClone(incoming.port1, { transfer: [incoming.port1] });
    try {
        const closed = once(transfer, 'close', { signal: AbortSignal.timeout(5000) });
        worker.send({ eventRing: eventRing(5n, [1n]) }, [transfer]);
        await closed;
        assert.equal(worker.attachments, 0);
        assert.equal(worker.deliveries.length, 0);
        assert.equal(worker.ownedClosed, 1);
        assert.equal(worker.closed, 1);

        const late = new MessageChannel();
        const transferred = structuredClone(late.port1, { transfer: [late.port1] });
        try {
            const lateClosed = once(transferred, 'close', { signal: AbortSignal.timeout(5000) });
            worker.send({ scheduleControl: new Uint8Array([1]) }, [transferred]);
            await lateClosed;
        } finally { transferred.close(); late.port2.close(); }
        assert.equal(worker.controls.length, 0);
        assert.equal(worker.ownedClosed, 1);
        assert.equal(worker.closed, 1);
        assert.equal(worker.messages.filter(message => message.failure).length, 1);
    } finally { transfer.close(); incoming.port2.close(); }
});

// ENGINE-ONE-TICK: the master port carries the ring of ticks, never a tick; the ring's newest tick reaches the host in a Service turn.
function simulationTicks() {
    const posted: SharedArrayBuffer[] = [], writer = new TickRingWriter(4);
    writer.attach({ postMessage: message => posted.push(message.tickRing) });
    return { ring: posted[0], write: (tick: number, world: number) => writer.write(new Uint8Array([tick, 0, 0]), { world, message: 0, depth: 4 }) };
}
const InstalledWorld = 1;
function ringWithTick() {
    const simulation = simulationTicks();
    simulation.write(1, InstalledWorld);
    return simulation.ring;
}
// Reset, and a second Run, while ticks of the first Run are still unread.
test('a tick of a world that is not installed never reaches the Animation host, and the new world is heard at once', async () => {
    const worker = await animationWorker(), simulation = simulationTicks();
    const heard = () => worker.reads.map(bytes => bytes[0]);
    worker.installed.epoch = 1;
    worker.send({ tickRing: simulation.ring });
    simulation.write(1, 1); worker.turn(); worker.turn();
    assert.deepEqual(heard(), [1], 'a tick is offered once');
    simulation.write(2, 1);
    worker.installed.epoch = 2; worker.turn();
    assert.deepEqual(heard(), [1], 'the first Run is over');
    simulation.write(3, 3); worker.turn();
    assert.deepEqual(heard(), [1], 'the second Run already ticks, its installation is still on the way');
    worker.installed.epoch = 3; worker.turn();
    assert.deepEqual(heard(), [1, 3]);
    assert.equal(worker.messages.filter(message => message.failure).length, 0);
    worker.close();
});
// The Simulation installs and ticks on while its control is still on its way: the tick is of the installed world, but its installation is not here.
test('a tick held for its installation is offered again only after the next schedule control', async () => {
    const worker = await animationWorker(), simulation = simulationTicks();
    const heard = () => worker.reads.map(bytes => bytes[0]);
    worker.installed.epoch = InstalledWorld;
    worker.send({ tickRing: simulation.ring });
    worker.admission.value = CommittedReadAdmission.Held;
    simulation.write(1, InstalledWorld); worker.turn(); worker.turn();
    assert.deepEqual(heard(), [1], 'the held tick is not asked about again');
    simulation.write(2, InstalledWorld); worker.turn();
    assert.deepEqual(heard(), [1], 'nor is a later one');
    worker.admission.value = CommittedReadAdmission.Adopted;
    worker.turn();
    assert.deepEqual(heard(), [1], 'precondition: time alone releases nothing');
    worker.send({ scheduleControl: new Uint8Array([1]) }); worker.turn(); worker.turn();
    assert.deepEqual(heard(), [1, 2], 'the control releases it, and the newest tick is taken once');
    assert.equal(worker.messages.filter(message => message.failure).length, 0);
    worker.close();
});
for (const name of ['scheduleControl', 'tickRing']) {
    test('owned master-port accepts exactly one ' + name + ' payload', async () => {
        const worker = await animationWorker();
        worker.installed.epoch = InstalledWorld;
        worker.send({ [name]: name === 'scheduleControl' ? new Uint8Array([1, 2, 3]) : ringWithTick() }); await worker.settled();
        assert.equal(worker.controls.length, name === 'scheduleControl' ? 1 : 0);
        assert.equal(worker.reads.length, 0, 'no tick reaches the host from the port');
        worker.turn();
        assert.equal(worker.reads.length, name === 'tickRing' ? 1 : 0, 'the newest tick reaches the host in the Service turn');
        assert.equal(worker.messages.filter(message => message.failure).length, 0);
        worker.close();
    });
}
for (const envelope of [
    { scheduleControl: new Uint8Array(1), tickRing: ringWithTick() },
    { tickRing: ringWithTick(), unexpected: true },
    { committedRead: new Uint8Array(1) },
    { scheduleControl: new Uint8Array(1), unexpected: true },
    { unexpected: new Uint8Array(1) }
]) {
    test('mixed, retired or unknown master-port envelope calls neither managed entry', async () => {
        const worker = await animationWorker();
        worker.send(envelope); await worker.settled();
        assert.equal(worker.controls.length, 0); assert.equal(worker.reads.length, 0);
        assert.equal(worker.messages.filter(message => message.failure).length, 1);
        worker.close();
    });
}
