// ENGINE-ONE-TICK: the shipped tick ring. A record's bytes all follow from its number, so a torn, stale or misplaced copy shows itself.
import assert from 'node:assert/strict';
import { once } from 'node:events';
import test from 'node:test';
import { Worker } from 'node:worker_threads';
import { OrderedTickReader, TickRingReader, TickRingWriter } from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import { payload, whole } from './tick-ring-fixture.js';

interface Joined { writer: TickRingWriter; reader: TickRingReader; posted: SharedArrayBuffer[]; write: (record: number, length?: number, deep?: number) => void; }
function joined(depth: number): Joined {
    const writer = new TickRingWriter(depth), reader = new TickRingReader(), posted: SharedArrayBuffer[] = [];
    writer.attach({ postMessage: message => { posted.push(message.tickRing); reader.attach(message.tickRing); } });
    const write = (record: number, length = 40, deep = depth): void => writer.write(payload(record, length), { world: 1, tick: record, message: 0, depth: deep });
    return { writer, reader, posted, write };
}

test('a reader finds every record that the ring still holds, and none that it has lost', () => {
    const { reader, write } = joined(5);
    assert.equal(reader.newest, 0);
    assert.equal(reader.read(1), undefined, 'nothing is there before the first record');
    for (let record = 1; record <= 12; record++) write(record);
    assert.equal(reader.newest, 12);
    for (let record = 8; record <= 12; record++) {
        const found = reader.read(record);
        assert.ok(found && whole(found, record), `record ${record} is there, whole`);
    }
    assert.equal(reader.read(7), undefined, 'an overwritten record is not another one');
    assert.equal(reader.read(13), undefined, 'a record that is not written yet is not an old one');
});

// A tick is as long as its own motion. Defect excluded: a short record in the slot of a longer one keeps that one's length or its end.
test('records of different lengths follow each other in a slot, each with its own length and bytes', () => {
    const { reader, write } = joined(4), lengths = [40, 9, 400, 16, 123];
    const lengthOf = (record: number): number => lengths[record % lengths.length];
    for (let record = 1; record <= 40; record++) {
        write(record, lengthOf(record));
        for (let held = Math.max(1, record - 3); held <= record; held++) {
            const found = reader.read(held);
            assert.equal(found?.length, lengthOf(held));
            assert.ok(whole(found, held), `record ${held} is whole`);
        }
        assert.equal(reader.read(record - 4), undefined, 'the one before them is overwritten');
    }
});

// Reset and a second Run: the numbers of the ticks begin again, and the first Run's are still in the ring.
test('a tick is found by its number in its own world', () => {
    const { writer, reader } = joined(5);
    const write = (record: number, world: number, tick: number): void => writer.write(payload(record, 40), { world, tick, message: 0, depth: 5 });
    write(1, 1, 1); write(2, 1, 2); write(3, 1, 3); write(4, 2, 1); write(5, 2, 2);
    assert.deepEqual([1, 2, 3].map(world => reader.newestTick(world)), [3, 2, undefined]);
    assert.ok(whole(reader.readTick(1, 2), 2));
    assert.ok(whole(reader.readTick(2, 2), 5));
    assert.equal(reader.readTick(2, 3), undefined, 'not written yet');
    for (let record = 6; record <= 9; record++) write(record, 2, record - 3);
    assert.equal(reader.readTick(2, 1), undefined, 'overwritten');
    assert.ok(whole(reader.readTick(2, 2), 5));
    assert.equal(reader.newestTick(1), undefined);
});

test('a machine that grows during a run keeps the records being drawn', () => {
    const { reader, posted, write } = joined(4);
    for (let record = 1; record <= 6; record++) write(record);
    write(7, 9000);
    assert.equal(posted.length, 2, 'the ring that replaces it is posted once');
    for (let record = 4; record <= 7; record++) {
        const found = reader.read(record);
        assert.ok(found && whole(found, record), `record ${record} survives`);
    }
    assert.equal(reader.read(7)?.length, 9000);
});

test('room reserved for a machine is there before its first tick', () => {
    const { writer, posted, write } = joined(4);
    assert.ok(writer.reserve(9000, 8));
    const reserved = posted.length;
    for (let record = 1; record <= 8; record++) write(record, 9000, 8);
    assert.equal(posted.length, reserved, 'no tick of the run replaces the ring');
});

test('a machine too large for the memory is refused, and the ring goes on', () => {
    const { writer, reader, write } = joined(4);
    write(1);
    assert.equal(writer.reserve(Number.MAX_SAFE_INTEGER, 4), false);
    write(2);
    assert.ok(whole(reader.read(1), 1) && whole(reader.read(2), 2));
});

test('a faster tick rate deepens the ring and keeps its records', () => {
    const { reader, write } = joined(3);
    for (let record = 1; record <= 3; record++) write(record);
    for (let record = 4; record <= 8; record++) write(record, 40, 8);
    for (let record = 1; record <= 8; record++) assert.ok(whole(reader.read(record), record));
});

test('a reader that holds the replaced ring still reads it whole', () => {
    const { writer, reader, write } = joined(4);
    const late = new TickRingReader();
    writer.attach({ postMessage: message => { if (late.newest === 0) late.attach(message.tickRing); } });
    write(1);
    write(2, 9000);
    assert.equal(reader.newest, 2);
    assert.equal(late.newest, 1, 'precondition: the new ring has not reached it');
    assert.ok(whole(late.read(1), 1));
});

test('the sign of work goes on when the ring is replaced', () => {
    const { writer, reader, write } = joined(4);
    writer.beat(); writer.beat();
    const before = reader.beats;
    write(1, 9000);
    assert.equal(reader.beats, before);
    writer.beat();
    assert.notEqual(reader.beats, before);
});

/** A page that reads the ring, and the writer beside it: `message` is the last message that the writer sent before the tick. */
function page(depth: number): { reader: OrderedTickReader; write: (tick: number, message: number, world?: number) => void } {
    const writer = new TickRingWriter(depth), reader = new OrderedTickReader();
    writer.attach({ postMessage: message => reader.ring.attach(message.tickRing) });
    return { reader, write: (tick: number, message: number, world = 1) => writer.write(Uint8Array.of(tick), { world, tick, message, depth }) };
}

test('ticks after a message wait until the page has handled it, and those before it do not', () => {
    const { reader, write } = page(8);
    write(1, 0); write(2, 0); write(3, 1); write(4, 1);
    assert.equal(reader.newestTick(1), 2, 'the message is still on its way');
    reader.countMessage();
    assert.equal(reader.newestTick(1), 4);
    assert.deepEqual([1, 2, 3, 4].map(tick => reader.ring.readTick(1, tick)?.[0]), [1, 2, 3, 4], 'a page that is behind reads on through it');
});

test('after a reset the numbers begin again, and each world keeps its own ticks', () => {
    const { reader, write } = page(8);
    write(1, 0); write(2, 0); write(1, 1, 2);
    assert.deepEqual([reader.newestTick(1), reader.newestTick(2)], [2, undefined]);
    reader.countMessage();
    assert.deepEqual([reader.newestTick(1), reader.newestTick(2)], [2, 1]);
});

test('a page that slept past the whole ring finds the newest tick, and says that its own is gone', () => {
    const { reader, write } = page(3);
    write(1, 0);
    for (let tick = 2; tick <= 9; tick++) write(tick, 0);
    assert.equal(reader.newestTick(1), 9);
    assert.equal(reader.ring.readTick(1, 2), undefined);
    assert.equal(reader.ring.readTick(1, 7)?.[0], 7);
});

// Two real threads. The writer never pauses and the ring is short, so the reader is overtaken in the middle of a copy.
test('a reader on another thread never gets a torn record', { timeout: 120000 }, async () => {
    const records = 60000;
    const thread = new Worker(new URL('./tick-ring-thread.js', import.meta.url), { workerData: { records, depth: 3, length: 4000 } });
    try {
        const received: unknown[] = await once(thread, 'message');
        const [message] = received;
        assert.ok(typeof message === 'object' && message !== null && 'tickRing' in message && message.tickRing instanceof SharedArrayBuffer);
        const reader = new TickRingReader();
        reader.attach(message.tickRing);
        thread.postMessage(null);
        let copies = 0, last = 0;
        while (last < records) {
            const newest = reader.newest, found = reader.read(newest);
            assert.ok(newest >= last, 'the newest record never goes back');
            if (!found) continue;
            assert.ok(whole(found, newest), `record ${newest} is torn`);
            if (newest > last) copies++;
            last = newest;
        }
        assert.ok(copies > 10, `precondition: the two ran at the same time (${copies} records copied)`);
    } finally { await thread.terminate(); }
});
