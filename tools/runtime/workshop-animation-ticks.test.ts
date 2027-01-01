// The Animation worker's inputs, run against the shipped worker.js: the event ring, the ring of ticks and the controls.
import assert from 'node:assert/strict';
import test from 'node:test';
import { once } from 'node:events';
import { MessageChannel } from 'node:worker_threads';
import { TickRingWriter } from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import type { AnimationWorkerHarness } from './animation-worker-harness.js';
import { animationWorker } from './animation-worker-harness.js';

// Story 9A.23 D1/D5: the Simulation worker posts each event ring on the master port; every turn first takes the whole records
// committed since this worker's own cursor (the shared reader), only while the ring's epoch is the installed one, then services.
function eventRing(epoch: bigint, sequences: bigint[]): SharedArrayBuffer {
    const buffer = new SharedArrayBuffer(64 + 4 * 64), view = new DataView(buffer);
    view.setUint32(0, 4, true); view.setUint32(4, 64, true); view.setBigUint64(8, epoch, true);
    for (const sequence of sequences) view.setBigUint64(64 + Number((sequence - 1n) % 4n) * 64, sequence, true);
    view.setBigUint64(16, sequences.at(-1) ?? 0n, true);
    return buffer;
}
test('each turn first delivers the new records of the installed epoch, once', async () => {
    const worker = await animationWorker();
    worker.send({ eventRing: eventRing(5n, [1n, 2n]) });
    assert.equal(worker.failures(), 0, 'the ring envelope is the master port\'s own');
    assert.equal(worker.attachments, 1);
    worker.turn();
    assert.equal(worker.deliveries.length, 0, 'no world installed (epoch 0): the ring is held unread');
    worker.installed.epoch = 5;
    worker.turn();
    assert.equal(worker.deliveries.length, 1);
    const records = worker.deliveries[0];
    const delivery = new DataView(records.buffer, records.byteOffset, records.byteLength);
    assert.deepEqual([delivery.getBigUint64(0, true), delivery.getBigUint64(8, true), records.length,
        delivery.getBigUint64(16, true), delivery.getBigUint64(80, true)], [5n, 0n, 16 + 128, 1n, 2n]);
    worker.turn();
    assert.deepEqual(worker.served.deliveriesBefore, [0, 1, 1], 'nothing new: no record is delivered twice');
    worker.close();
});

// Review F2: a ring older than the installed epoch (its world was replaced, and the new ring is not yet posted) is ignored by the
// worker: nothing reaches EventRecords, so AcceptEvents never sees a foreign epoch, and every turn still services.
test('a ring older than the installed epoch is ignored: no delivery, no foreign-epoch fault, and the turn still services', async () => {
    const worker = await animationWorker();
    worker.send({ eventRing: eventRing(5n, [1n, 2n]) });
    worker.installed.epoch = 6;
    worker.turn(); worker.turn();
    assert.deepEqual(worker.served.deliveriesBefore, [0, 0]);
    assert.equal(worker.failures(), 0, 'the worker is not faulted');
    worker.close();
});

for (const extraPort of [false, true]) {
    test(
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
        assert.equal(worker.failures(), 1);
    });
}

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
        assert.equal(worker.failures(), 1);
    } finally { transfer.close(); incoming.port2.close(); }
});

// ENGINE-ONE-TICK: the master port carries the ring of ticks, never a tick; the worker reads from it the ticks that its host asks for.
const Depth = 4, InstalledWorld = 1, NoTick = -1;
interface SimulationTicks { ring: SharedArrayBuffer; write: (tick: number, world: number) => void; }
function simulationTicks(): SimulationTicks {
    const posted: SharedArrayBuffer[] = [], writer = new TickRingWriter(Depth);
    writer.attach({ postMessage: message => { posted.push(message.tickRing); } });
    return { ring: posted[0], write: (tick: number, world: number) =>
        writer.write(new Uint8Array([world, tick]), { world, tick, message: 0, depth: Depth }) };
}
function ringWithTick(): SharedArrayBuffer {
    const simulation = simulationTicks();
    simulation.write(1, InstalledWorld);
    return simulation.ring;
}
async function listening(): Promise<{ worker: AnimationWorkerHarness; simulation: SimulationTicks; heard: () => number[][] }> {
    const worker = await animationWorker(), simulation = simulationTicks();
    worker.installed.epoch = InstalledWorld;
    worker.send({ tickRing: simulation.ring });
    return { worker, simulation, heard: () => Array.from(worker.reads, bytes => [...bytes]) };
}
// Defect excluded: only the newest tick is read, so a lamp that flashes in one tick of three stays dark.
test('every tick is read once and in order, however many arrive between two turns', async () => {
    const { worker, simulation, heard } = await listening();
    simulation.write(1, 1); worker.turn(); worker.turn();
    simulation.write(2, 1); simulation.write(3, 1); simulation.write(4, 1); worker.turn();
    assert.deepEqual(heard(), [[1, 1], [1, 2], [1, 3], [1, 4]]);
    worker.close();
});
// Reset, and a second Run, while ticks of the first Run are still unread. The numbers begin again at 1.
test('a tick of a world that is not installed never reaches the Animation host, and the new world is heard at once', async () => {
    const { worker, simulation, heard } = await listening();
    simulation.write(1, 1); worker.turn();
    simulation.write(2, 1); simulation.write(1, 3);
    worker.installed.epoch = 2; worker.wanted.tick = 1; worker.turn();
    assert.deepEqual(heard(), [[1, 1]], 'the first Run is over, and the installation of the second is still on its way');
    worker.installed.epoch = 3; worker.turn();
    assert.deepEqual(heard(), [[1, 1], [3, 1]]);
    assert.equal(worker.failures(), 0);
    worker.close();
});
test('ticks wait in the ring while the host waits for an installation', async () => {
    const { worker, simulation, heard } = await listening();
    worker.wanted.tick = NoTick;
    simulation.write(1, 1); simulation.write(2, 1); worker.turn();
    assert.deepEqual(heard(), []);
    worker.wanted.tick = 1; worker.turn();
    assert.deepEqual(heard(), [[1, 1], [1, 2]]);
    worker.close();
});
// Pause, or the end of a Run, comes before the worker's next turn. Defect excluded: the last ticks are passed over, so a lamp that
// switches in one of them does not start its clip.
test('the ticks before a message of the schedule are heard before it', async () => {
    const { worker, simulation, heard } = await listening();
    simulation.write(1, 1); simulation.write(2, 1);
    worker.send({ scheduleControl: new Uint8Array([1]) });
    assert.deepEqual(heard(), [[1, 1], [1, 2]]);
    assert.deepEqual(worker.served.readsBeforeControl, [2]);
    worker.close();
});
// A worker that slept: the tick after its last one is overwritten. The host asks for a newer one in its next turn.
test('a tick that the ring has lost ends the turn without a failure', async () => {
    const { worker, simulation, heard } = await listening();
    for (let tick = 1; tick <= Depth + 2; tick++) simulation.write(tick, 1);
    worker.turn();
    assert.deepEqual(heard(), []);
    assert.equal(worker.failures(), 0);
    assert.equal(worker.served.turns, 1, 'the turn still serves the interface');
    worker.wanted.tick = Depth + 1; worker.turn();
    assert.deepEqual(heard(), [[1, Depth + 1], [1, Depth + 2]]);
    worker.close();
});
for (const name of ['scheduleControl', 'tickRing']) {
    test(`owned master-port accepts exactly one ${name} payload`, async () => {
        const worker = await animationWorker();
        worker.installed.epoch = InstalledWorld;
        worker.send({ [name]: name === 'scheduleControl' ? new Uint8Array([1, 2, 3]) : ringWithTick() });
        assert.equal(worker.controls.length, name === 'scheduleControl' ? 1 : 0);
        assert.equal(worker.reads.length, 0, 'no tick reaches the host from the port');
        worker.turn();
        assert.equal(worker.reads.length, name === 'tickRing' ? 1 : 0, 'the tick reaches the host in the turn');
        assert.equal(worker.failures(), 0);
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
        worker.send(envelope);
        assert.equal(worker.controls.length, 0); assert.equal(worker.reads.length, 0);
        assert.equal(worker.failures(), 1);
        worker.close();
    });
}
