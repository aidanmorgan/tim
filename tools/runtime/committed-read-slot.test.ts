// ENGINE-ONE-WAY-INSTALL D5 and D6 (OW-6, OW-7): the shipped Simulation and Animation workers joined by the latest-read slot. The
// Simulation worker writes each committed read into the slot and posts nothing per read; the Animation worker copies the newest read in
// its own Service turn. Both workers run their shipped worker.js with a managed export boundary, never a game solver.
import assert from 'node:assert/strict';
import test from 'node:test';
import { eventWorker, HarnessPort } from './event-worker-harness.js';
import { animationWorker } from './animation-worker-harness.js';
import { CommittedReadAdmission } from '../e2e/.enums/mirrored.js';
import { WorkshopRuntimeRole } from '../e2e/.wire/curious-contraptions/wire.js';

const PublicationsPerSecond = 120;
const session = 0x5eedn;

function identity(publication: number) {
    const bytes = new Uint8Array(24), view = new DataView(bytes.buffer);
    view.setBigUint64(0, session, true); view.setBigUint64(8, session + 1n, true); view.setBigUint64(16, BigInt(publication), true);
    return bytes;
}
// A read whose every byte names its publication, so a replayed or torn copy is visible.
function read(publication: number, length = 96) {
    const bytes = new Uint8Array(length).fill(publication & 0xff);
    new DataView(bytes.buffer).setUint32(0, publication, true);
    return bytes;
}
// Bytes the port holds: every shared buffer and byte array its messages carry.
function retainedBytes(port: HarnessPort) {
    let total = 0;
    for (const message of port.messages)
        for (const value of Object.values(message as Record<string, unknown>))
            if (value instanceof SharedArrayBuffer || value instanceof Uint8Array) total += value.byteLength;
    return total;
}
const carrying = (port: HarnessPort, key: string) => port.messages.filter(message => key in (message as object)).length;

async function joinedWorkers() {
    const simulation = await eventWorker();
    const port = new HarnessPort();
    await simulation.seatAnimationPort(port);
    const owner = new Uint8Array(16), view = new DataView(owner.buffer);
    view.setBigUint64(0, 1n, true); view.setBigUint64(8, 1n, true);
    simulation.imports.preparePose(owner, 0, 16);
    simulation.imports.commitPose(owner);
    const animation = await animationWorker();
    let carried = 0;
    // The browser's structured clone carries each port message to the Animation worker's master port.
    const carry = async () => {
        for (; carried < port.messages.length; carried++) animation.send(port.messages[carried]);
        await animation.settled();
    };
    let published = 0;
    const publish = (length?: number) => {
        published++;
        simulation.imports.publish(read(published, length), identity(published), new Uint8Array(16), false, true);
        return published;
    };
    return { simulation, port, animation, carry, publish };
}

test('a throttled Animation worker holds one read', async () => {
    const { port, animation, carry, publish } = await joinedWorkers();
    await carry();
    for (let tick = 0; tick < PublicationsPerSecond; tick++) publish();
    await carry();
    const atOneSecond = retainedBytes(port);
    for (let tick = PublicationsPerSecond; tick < 10 * PublicationsPerSecond; tick++) publish();
    await carry();
    assert.equal(carrying(port, 'committedRead'), 0, 'no committed read is posted on the port');
    assert.equal(carrying(port, 'committedReadSlot'), 1, 'the port carries the one slot');
    assert.equal(animation.reads.length, 0, 'a throttled worker is handed nothing');
    assert.equal(retainedBytes(port), atOneSecond, 'the retained read bytes at 10 s equal those at 1 s');
    assert.equal(animation.messages.filter(message => message.failure).length, 0);
    animation.close();
});

test('release draws the newest committed read', async () => {
    const { animation, carry, publish } = await joinedWorkers();
    await carry();
    let last = 0;
    for (let tick = 0; tick < 10 * PublicationsPerSecond; tick++) last = publish();
    animation.turn();
    assert.equal(animation.reads.length, 1, 'the first Service turn hands the host exactly one read');
    assert.deepEqual(Array.from(animation.reads[0]), Array.from(read(last)), 'the read is the last published');
    animation.turn();
    assert.equal(animation.reads.length, 1, 'no read is offered twice');
    animation.close();
});

test('a held read is offered again only after the next schedule control', async () => {
    const { simulation, animation, carry, publish } = await joinedWorkers();
    await carry();
    const pending = publish();
    animation.admission.value = CommittedReadAdmission.Held;
    animation.turn(); animation.turn();
    assert.equal(animation.reads.length, 1, 'a held read waits for a control, not for every turn');
    simulation.imports.scheduleControl(new Uint8Array([7]), WorkshopRuntimeRole.Animation);
    await carry();
    assert.equal(animation.controls.length, 1);
    animation.admission.value = CommittedReadAdmission.Adopted;
    animation.turn();
    assert.equal(animation.reads.length, 2);
    assert.deepEqual(Array.from(animation.reads[1]), Array.from(read(pending)), 'the held read is offered again');
    animation.turn();
    assert.equal(animation.reads.length, 2, 'an adopted read is not offered again');
    animation.close();
});

test('a read that outgrows the slot reaches the reader through the grown slot', async () => {
    const { port, animation, carry, publish } = await joinedWorkers();
    await carry();
    publish();
    const large = publish(5000);
    await carry();
    assert.equal(carrying(port, 'committedReadSlot'), 2, 'growth posts the grown slot once');
    animation.turn();
    assert.equal(animation.reads.length, 1);
    assert.deepEqual(Array.from(animation.reads[0]), Array.from(read(large, 5000)));
    animation.close();
});

// The slot the Simulation worker posted on the port, as 32-bit words; word 0 is the writer's sequence.
function postedSlot(port: HarnessPort) {
    const message = port.messages.find(item => 'committedReadSlot' in (item as object)) as { committedReadSlot: SharedArrayBuffer };
    return new Int32Array(message.committedReadSlot);
}

test('a read the writer is still storing is not offered', async () => {
    const { port, animation, carry, publish } = await joinedWorkers();
    await carry();
    const written = publish();
    const words = postedSlot(port);
    const sequence = Atomics.load(words, 0);
    assert.equal(sequence % 2, 0, 'precondition: the writer finished its store');
    // A writer that stopped between making the sequence odd and making it even again.
    Atomics.store(words, 0, sequence + 1);
    animation.turn();
    assert.equal(animation.reads.length, 0, 'an odd sequence offers no read');
    Atomics.store(words, 0, sequence + 2);
    animation.turn();
    assert.equal(animation.reads.length, 1, 'control: the finished store is offered');
    assert.deepEqual(Array.from(animation.reads[0]), Array.from(read(written)));
    animation.close();
});

test('a copy the writer overtook is refused and the next turn reads again', async () => {
    const { port, animation, carry, publish } = await joinedWorkers();
    await carry();
    const written = publish();
    const words = postedSlot(port);
    const load = Atomics.load;
    let sequenceLoads = 0;
    // A writer completes another store between the reader's first sequence load and its re-check after the copy.
    const overtaking = ((array: Int32Array, index: number) => {
        if (array.buffer === words.buffer && index === 0 && ++sequenceLoads === 2) Atomics.store(array, 0, load(array, 0) + 2);
        return load(array, index);
    }) as typeof Atomics.load;
    Atomics.load = overtaking;
    try { animation.turn(); } finally { Atomics.load = load; }
    assert.equal(sequenceLoads, 2, 'precondition: the reader loaded the sequence before and after its copy');
    assert.equal(animation.reads.length, 0, 'a copy whose sequence changed is refused');
    animation.turn();
    assert.equal(animation.reads.length, 1, 'control: the next turn copies the read');
    assert.deepEqual(Array.from(animation.reads[0]), Array.from(read(written)));
    animation.close();
});

// D6: Animation-bound controls never wait behind the browser read flight, and browser-bound controls queue behind it in order.
test('controls reach the Animation port at once and the main thread in order after the read receipt', async () => {
    const { simulation, port, publish } = await joinedWorkers();
    publish();
    const [flight] = simulation.egress;
    assert.ok(flight && 'readIdentity' in flight, 'the read is in flight to the main thread, unreceipted');
    const before = carrying(port, 'scheduleControl');
    simulation.imports.scheduleControl(new Uint8Array([1]), WorkshopRuntimeRole.Animation);
    simulation.imports.scheduleControl(new Uint8Array([2]), WorkshopRuntimeRole.Animation);
    assert.equal(carrying(port, 'scheduleControl') - before, 2, 'the Prepare and Commit bound for Animation reach the port at once');
    // Two commands' installs and an autonomous completion: a Prepare and a Commit each, bound for the main thread.
    const queued = [11, 12, 21, 22, 31, 32];
    for (const control of queued) simulation.imports.scheduleControl(new Uint8Array([control]), WorkshopRuntimeRole.Browser);
    assert.equal(simulation.egress.length, 1, 'browser-bound controls queue behind the unreceipted read');
    await simulation.acknowledgeRead(flight.readIdentity);
    const delivered = simulation.egress.slice(1).map(item => {
        assert.ok('scheduleControl' in item);
        return item.scheduleControl[0];
    });
    assert.deepEqual(delivered, queued, 'on the receipt every queued item reaches the main thread in its queued order');
});
