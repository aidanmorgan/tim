import assert from 'node:assert/strict';
import test from 'node:test';
import { Worker } from 'node:worker_threads';
import { EventRingCursor, EventRingMemory, eventDelivery } from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import { eventWorker } from './event-worker-harness.js';
import { HarnessPort } from './harness-port.js';
import { present } from '../present.js';
import { publication, publish, sequences, hasExpectedFields, StressRole, StressMessage } from './event-ring-fixture.js';
import type { StressData, StressReply, StressResult } from './event-ring-fixture.js';

test('prepared rings are advertised to browser and Animation only after commit and publication', async () => {
    const worker = await eventWorker(), port = new HarnessPort(); await worker.seatAnimationPort(port);
    // The seated port first carries the ring of ticks; the event rings follow it.
    const rings = (): unknown[] => port.messages.filter(message => !(typeof message === 'object' && message !== null && 'tickRing' in message));
    worker.imports.prepareEvents(publication(3n, 3, 0n, 2n));
    assert.equal(worker.posted.length, 0); assert.equal(rings().length, 0);
    worker.imports.commitEvents(); assert.equal(worker.posted.length, 0);
    worker.imports.publishEvents();
    assert.equal(worker.posted.length, 1);
    assert.deepEqual(rings(), [{ eventRing: worker.posted[0] }]);
    const ring = EventRingMemory.attach(worker.posted[0]);
    assert.equal(ring.capacity, 3); assert.equal(ring.epoch, 3n); assert.equal(ring.loadWriteSequence(), 2n);
    assert.equal(ring.loadSequence(1n), 1n); assert.equal(ring.loadSequence(2n), 2n);
    publish(worker.imports, publication(3n, 3, 2n, 4n));
    assert.equal(worker.posted.length, 1); assert.equal(ring.loadSequence(4n), 4n);
    worker.imports.dispose();
});

test('growth copies history and preserves two different cursors across successive replacements', async () => {
    const worker = await eventWorker(), fast = new EventRingCursor(), slow = new EventRingCursor();
    publish(worker.imports, publication(5n, 2, 0n, 2n));
    fast.attach(worker.posted[0]); slow.attach(worker.posted[0]);
    assert.deepEqual(sequences(fast.read(5n)), [1n, 2n]);
    for (const [capacity, from, to] of [[4, 2n, 4n], [8, 4n, 6n]] as const) {
        publish(worker.imports, publication(5n, capacity, from, to));
        const replacement = present(worker.posted.at(-1)); fast.attach(replacement); slow.attach(replacement);
        assert.deepEqual(sequences(fast.read(5n)), [from + 1n, to]);
    }
    assert.deepEqual(sequences(slow.read(5n)), [1n, 2n, 3n, 4n, 5n, 6n]);
    assert.equal(fast.lapped, 0n); assert.equal(slow.lapped, 0n);
    assert.throws(() => fast.attach(worker.posted[0]), /shrink or rewind/u);
    worker.imports.dispose();
});

test('discard never overwrites unread live slots, both without growth and with growth', async () => {
    const worker = await eventWorker();
    publish(worker.imports, publication(3n, 3, 0n, 3n));
    for (const capacity of [3, 8]) {
        worker.imports.prepareEvents(publication(3n, capacity, 3n, 5n));
        const cursor = new EventRingCursor(); cursor.attach(worker.posted[0]);
        assert.deepEqual(sequences(cursor.read(3n)), [1n, 2n, 3n]);
        assert.equal(worker.posted.length, 1);
        worker.imports.discardEvents(); worker.imports.publishEvents();
        assert.equal(EventRingMemory.attach(worker.posted[0]).loadWriteSequence(), 3n);
    }
    publish(worker.imports, publication(3n, 8, 3n, 5n));
    const cursor = new EventRingCursor(); cursor.attach(worker.posted[1]);
    assert.deepEqual(sequences(cursor.read(3n)), [1n, 2n, 3n, 4n, 5n]);
    worker.imports.dispose();
});

test('malformed packets and removed producer-loss header fields refuse before publication', async () => {
    const worker = await eventWorker();
    publish(worker.imports, publication(9n, 4, 0n, 1n));
    const reserved = publication(9n, 4, 1n, 2n); new DataView(reserved.buffer).setBigUint64(24, 1n, true);
    for (const batch of [reserved, publication(9n, 2, 1n, 4n), publication(9n, 4, 2n, 3n),
        publication(9n, 4, 1n, 2n).subarray(0, 100), new Uint8Array(0)]) {
        assert.throws(() => worker.imports.prepareEvents(batch));
        assert.equal(worker.posted.length, 1);
        assert.equal(EventRingMemory.attach(worker.posted[0]).loadWriteSequence(), 1n);
    }
    publish(worker.imports, publication(9n, 4, 1n, 2n));
    assert.equal(EventRingMemory.attach(worker.posted[0]).loadWriteSequence(), 2n);
    worker.imports.dispose();
});

test('new epoch resets sequence; a replacement waits for matching installed epoch', async () => {
    const worker = await eventWorker(), cursor = new EventRingCursor();
    publish(worker.imports, publication(7n, 4, 0n, 2n)); cursor.attach(worker.posted[0]);
    assert.deepEqual(sequences(cursor.read(7n)), [1n, 2n]);
    publish(worker.imports, publication(8n, 1, 0n, 1n)); cursor.attach(worker.posted[1]);
    assert.equal(cursor.cursor, 0n); assert.equal(cursor.read(7n).records.length, 0);
    assert.deepEqual(sequences(cursor.read(8n)), [1n]);
    assert.equal(cursor.read(6n).records.length, 0);
    worker.imports.dispose();
});

test('dispose releases prepared storage and a fresh host starts its own epoch', async () => {
    const first = await eventWorker();
    publish(first.imports, publication(7n, 4, 0n, 1n));
    first.imports.prepareEvents(publication(7n, 8, 1n, 3n)); first.imports.dispose();
    first.imports.publishEvents(); assert.equal(first.posted.length, 1);
    assert.throws(() => first.imports.commitEvents()); assert.throws(() => first.imports.prepareEvents(publication(7n, 4, 1n, 2n)));
    const second = await eventWorker(); publish(second.imports, publication(7n, 1, 0n, 1n));
    assert.notEqual(first.posted[0], second.posted[0]); second.imports.dispose();
});

test('a reader keeping pace receives every record exactly once with no torn payload', async () => {
    const worker = await eventWorker(), cursor = new EventRingCursor(); let written = 0n;
    publish(worker.imports, publication(3n, 8, 0n, 0n)); cursor.attach(worker.posted[0]);
    const delivered: bigint[] = [];
    for (const size of [1, 3, 8, 2, 5, 7]) {
        publish(worker.imports, publication(3n, 8, written, written + BigInt(size))); written += BigInt(size);
        const read = cursor.read(3n); assert.equal(read.skipped, 0n); assert.ok(hasExpectedFields(read)); delivered.push(...sequences(read));
    }
    assert.deepEqual(delivered, Array.from({ length: Number(written) }, (_, i) => BigInt(i + 1)));
    assert.equal(cursor.read(3n).records.length, 0); assert.equal(cursor.lapped, 0n); worker.imports.dispose();
});

test('slow readers account for ordinary overwritten history without replay', async () => {
    const worker = await eventWorker(), cursor = new EventRingCursor();
    publish(worker.imports, publication(4n, 4, 0n, 0n)); cursor.attach(worker.posted[0]);
    for (let from = 0n; from < 9n; from += 3n) publish(worker.imports, publication(4n, 4, from, from + 3n));
    const read = cursor.read(4n);
    assert.equal(read.skipped, 5n); assert.deepEqual(sequences(read), [6n, 7n, 8n, 9n]); assert.ok(hasExpectedFields(read));
    // A burst now grows before publication; the already counted loss never repeats.
    publish(worker.imports, publication(4n, 16, 9n, 15n)); cursor.attach(worker.posted[1]);
    assert.deepEqual(sequences(cursor.read(4n)), [10n, 11n, 12n, 13n, 14n, 15n]); assert.equal(cursor.lapped, 5n);
    worker.imports.dispose();
});

test('uncommitted slots are skipped through the defined atomic accessor', async () => {
    const worker = await eventWorker(), cursor = new EventRingCursor();
    publish(worker.imports, publication(6n, 4, 0n, 3n)); cursor.attach(worker.posted[0]);
    EventRingMemory.attach(worker.posted[0]).publishSequence(2n, 0n);
    const read = cursor.read(6n); assert.deepEqual(sequences(read), [1n, 3n]); assert.equal(read.skipped, 1n);
    worker.imports.dispose();
});

test('an older attachment preserves the live cursor and unread occurrence', async () => {
    const worker = await eventWorker(), cursor = new EventRingCursor();
    publish(worker.imports, publication(7n, 2, 0n, 2n));
    const retired = worker.posted[0];
    publish(worker.imports, publication(8n, 4, 0n, 2n));
    cursor.attach(present(worker.posted.at(-1)));
    const follower = cursor.fork();
    assert.deepEqual(sequences(cursor.read(8n)), [1n, 2n]);
    assert.deepEqual(sequences(follower.read(8n)), [1n, 2n]);
    publish(worker.imports, publication(8n, 4, 2n, 3n));
    cursor.attach(retired);
    for (const reader of [cursor, follower]) {
        assert.deepEqual([reader.epoch, reader.cursor, reader.lapped], [8n, 2n, 0n]);
        const live = reader.read(8n);
        assert.deepEqual(sequences(live), [3n]);
        assert.ok(hasExpectedFields(live));
    }
    publish(worker.imports, publication(8n, 8, 3n, 4n));
    cursor.attach(present(worker.posted.at(-1)));
    assert.deepEqual(sequences(cursor.read(8n)), [4n]);
    assert.deepEqual(sequences(follower.read(8n)), [4n]);
    publish(worker.imports, publication(9n, 2, 0n, 1n));
    cursor.attach(present(worker.posted.at(-1)));
    assert.deepEqual(sequences(cursor.read(9n)), [1n]);
    assert.deepEqual(sequences(follower.read(9n)), [1n]);
    cursor.close();
    worker.imports.dispose();
});

test('equal-capacity attachments preserve the live ring and its next occurrence', async () => {
    const worker = await eventWorker(), other = await eventWorker();
    const cursor = new EventRingCursor();
    publish(worker.imports, publication(11n, 4, 0n, 1n));
    const live = worker.posted[0];
    cursor.attach(live);
    const follower = cursor.fork();
    for (const reader of [cursor, follower]) assert.deepEqual(sequences(reader.read(11n)), [1n]);
    const atomicLoad = Atomics.load;
    const writeSequenceWord = 16 / BigUint64Array.BYTES_PER_ELEMENT;
    let advanced = false;
    Atomics.load = new Proxy(atomicLoad, {
        apply(target, receiver, args) {
            const sampled: unknown = Reflect.apply(target, receiver, args);
            if (!advanced && args[0] instanceof BigUint64Array && args[0].buffer === live && args[1] === writeSequenceWord) {
                advanced = true;
                assert.equal(sampled, 1n);
                publish(worker.imports, publication(11n, 4, 1n, 2n));
            }
            return sampled;
        }
    });
    try { cursor.attach(live); }
    finally { Atomics.load = atomicLoad; }
    assert.equal(advanced, true);
    assert.equal(EventRingMemory.attach(live).loadWriteSequence(), 2n);
    publish(other.imports, publication(11n, 4, 0n, 1n));
    assert.throws(() => cursor.attach(other.posted[0]), /shrink or rewind/u);
    assert.deepEqual([cursor.cursor, follower.cursor], [1n, 1n]);
    const conflicting = await eventWorker();
    const conflict = publication(11n, 4, 0n, 2n);
    new DataView(conflict.buffer).setBigUint64(64 + 64 + 24, 999n, true);
    publish(conflicting.imports, conflict);
    const otherCursor = new EventRingCursor();
    otherCursor.attach(conflicting.posted[0]);
    const wrong = otherCursor.read(11n);
    assert.deepEqual(sequences(wrong), [1n, 2n]);
    assert.equal(new DataView(wrong.records.buffer, wrong.records.byteOffset + 64, 64).getBigUint64(24, true), 999n);
    cursor.attach(conflicting.posted[0]);

    for (const reader of [cursor, follower]) {
        assert.deepEqual([reader.epoch, reader.cursor, reader.lapped], [11n, 1n, 0n]);
        const received = reader.read(11n);
        assert.deepEqual(sequences(received), [2n]);
        assert.ok(hasExpectedFields(received), 'The live occurrence keeps its actual kind and owner.');
    }
    publish(worker.imports, publication(11n, 8, 2n, 3n));
    cursor.attach(present(worker.posted.at(-1)));
    for (const reader of [cursor, follower]) assert.deepEqual(sequences(reader.read(11n)), [3n]);
    publish(worker.imports, publication(12n, 4, 0n, 1n));
    cursor.attach(present(worker.posted.at(-1)));
    for (const reader of [cursor, follower]) assert.deepEqual(sequences(reader.read(12n)), [1n]);
    cursor.close(); otherCursor.close();
    worker.imports.dispose(); other.imports.dispose(); conflicting.imports.dispose();
});

test('memory exposes only atomic accessors and its posted adoption message', () => {
    const memory = EventRingMemory.allocate(3, 3n), messages: { eventRing: SharedArrayBuffer }[] = [];
    assert.equal('buffer' in memory, false); assert.deepEqual(Object.keys(memory), []);
    memory.postTo({ postMessage: message => { messages.push(message); } });
    assert.deepEqual(Object.keys(messages[0]), ['eventRing']);
    const cursor = new EventRingCursor(); cursor.attach(messages[0].eventRing);
    assert.equal('ring' in cursor, false); assert.deepEqual(Object.keys(cursor).toSorted(), ['cursor', 'epoch', 'lapped']);
    assert.equal(cursor.epoch, 3n);
    assert.throws(() => Reflect.apply(cursor.read.bind(cursor), undefined, [8]), /installed epoch/u);
    assert.throws(() => Reflect.apply(cursor.attach.bind(cursor), undefined, [new ArrayBuffer(64)]), /must be shared/u);
});

test('delivery carries its epoch and skipped count before the records', () => {
    const records = new Uint8Array(64); records[0] = 9;
    const delivery = eventDelivery({ records, skipped: 2n, epoch: 11n }); const view = new DataView(delivery.buffer);
    assert.deepEqual([view.getBigUint64(0, true), view.getBigUint64(8, true), delivery.length, delivery[16]], [11n, 2n, 80, 9]);
});

function start(data: StressData): Worker {
    return new Worker(new URL('./event-ring-thread.js', import.meta.url), { workerData: data,
        execArgv: ['--experimental-vm-modules', '--no-warnings'] });
}
function next(worker: Worker, kind: StressMessage): Promise<StressReply> {
    return new Promise((resolve, reject) => {
        const receive = (message: StressReply): void => {
            if (message.kind === StressMessage.Error) { worker.off('message', receive); reject(new Error(message.error)); }
            else if (message.kind === kind) { worker.off('message', receive); resolve(message); }
        };
        worker.on('message', receive); worker.once('error', reject);
    });
}
async function stress(capacity: number, total: number, seed: number): Promise<StressResult[]> {
    const data: StressData = { role: StressRole.Writer, capacity, total, seed, epoch: 5, control: new SharedArrayBuffer(4), readers: 2 };
    const writer = start(data);
    try {
        const initial = await next(writer, StressMessage.Ring); assert.equal(initial.kind, StressMessage.Ring);
        const done = next(writer, StressMessage.Done);
        const results = await Promise.all(Array.from({ length: data.readers }, async () => {
            const reader = start({ ...data, role: StressRole.Reader, ring: initial.ring });
            try { const result = await next(reader, StressMessage.Result); assert.equal(result.kind, StressMessage.Result); return result.result; }
            finally { await reader.terminate(); }
        }));
        const complete = await done; assert.equal(complete.kind, StressMessage.Done); assert.equal(complete.written, BigInt(total));
        return results;
    } finally { await writer.terminate(); }
}
test('concurrent smoke: over a million records through shipped writer never deliver a torn payload', { timeout: 120000 }, async () => {
    let records = 0;
    for (const [capacity, total, seed] of [[4, 260000, 1], [16, 260000, 2], [128, 260000, 3], [1024, 260000, 4]]) {
        for (const result of await stress(capacity, total, seed)) {
            assert.equal(result.torn, 0); assert.equal(result.delivered + result.skipped, BigInt(total));
            assert.equal(result.lapped, result.skipped); assert.ok(result.delivered > 0n);
        }
        records += total;
    }
    assert.ok(records >= 1_000_000);
});

test('forked observation readers follow growth and Reset independently of the UI and close explicitly', async () => {
    const worker = await eventWorker(), ui = new EventRingCursor();
    publish(worker.imports, publication(5n, 2, 0n, 2n));
    ui.attach(worker.posted[0]);
    const fast = ui.fork(), slow = ui.fork();
    assert.deepEqual(sequences(fast.read(5n)), [1n, 2n]);
    assert.deepEqual(sequences(ui.read(5n)), [1n, 2n]);
    publish(worker.imports, publication(5n, 4, 2n, 4n));
    ui.attach(present(worker.posted.at(-1)));
    assert.deepEqual(sequences(fast.read(5n)), [3n, 4n]);
    assert.deepEqual(sequences(slow.read(5n)), [1n, 2n, 3n, 4n]);
    assert.deepEqual(sequences(ui.read(5n)), [3n, 4n]);
    publish(worker.imports, publication(6n, 2, 0n, 2n));
    ui.attach(present(worker.posted.at(-1)));
    assert.deepEqual(sequences(slow.read(5n)), []);
    assert.deepEqual(sequences(slow.read(6n)), [1n, 2n]);
    ui.release(fast);
    assert.throws(() => fast.read(6n), /retired/u);
    ui.close();
    assert.throws(() => slow.read(6n), /retired/u);
    worker.imports.dispose();
});
