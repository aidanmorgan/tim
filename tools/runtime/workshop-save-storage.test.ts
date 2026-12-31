import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';
import { setImmediate } from 'node:timers/promises';
import * as tickRing from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import * as eventRing from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
type Api = typeof import('../../CuriousContraptions.web/wwwroot/workshop-client.js');
class StorageRequest extends EventTarget {
    onsuccess: ((event: Event) => void) | null = null;
    onerror: ((event: Event) => void) | null = null;
    constructor(readonly result?: unknown) { super(); }
    succeed() { const event = new Event('success'); this.dispatchEvent(event); this.onsuccess?.(event); }
    /** Whether the transaction goes on, as it does only when the page has dealt with the error. */
    fail() { const event = new Event('error', { cancelable: true }); this.onerror?.(event); return event.defaultPrevented; }
}
/** What stands in the store and cannot be read, as after its file on the disk is gone. */
const lostFile = Symbol('lost file');
interface Transaction { readonly request: StorageRequest; oncomplete?: () => void; onabort?: () => void; error?: Error; requestSuccess(): void; commit(): void; abort(): void; }
// The key under which the saves of today's players are stored.
const ownSlot = 1;
async function harness(initial?: unknown, slot: string | number = ownSlot) {
    const durable = new Map<string | number, unknown>(initial === undefined ? [] : [[slot, initial]]);
    let current!: Transaction, closed = 0;
    let opened!: () => void;
    let transactionOpened = new Promise<void>(resolve => { opened = resolve; });
    const database = {
        close() { closed++; },
        transaction(_store: string, mode: string) {
            let pending: [string | number, Uint8Array] | undefined, request: StorageRequest | undefined;
            const transaction = {
                oncomplete: undefined as (() => void) | undefined, onabort: undefined as (() => void) | undefined, error: undefined as Error | undefined,
                objectStore() { return {
                    put(value: Uint8Array, key: string | number) { pending = [key, new Uint8Array(value)]; request = new StorageRequest(); return request; },
                    get(key: string | number) { const found = durable.get(key); request = new StorageRequest(found instanceof Uint8Array ? new Uint8Array(found) : found); return request; }
                }; },
                get request() { assert.ok(request); return request; },
                requestSuccess() { this.request.succeed(); },
                // Every request of a transaction has its answer before the transaction completes.
                commit() { if (this.request.result !== lostFile) this.request.succeed(); else if (!this.request.fail()) { this.abort(); return; } if (mode === 'readwrite' && pending) durable.set(...pending); this.oncomplete?.(); },
                abort() { this.error = new Error('controlled transaction abort'); this.onabort?.(); }
            };
            current = transaction; opened(); return transaction;
        }
    };
    const context = vm.createContext({
        Uint8Array, Map, Set, Array, Promise, Error, btoa: (value: string) => Buffer.from(value, 'binary').toString('base64'),
        indexedDB: { open() { const request = { result: database, onsuccess: undefined as (() => void) | undefined }; queueMicrotask(() => request.onsuccess?.()); return request; } }
    });
    const module = new vm.SourceTextModule(readFileSync('CuriousContraptions.web/wwwroot/workshop-client.js', 'utf8'), { context });
    await module.link(name => {
        const values: Record<string, unknown> = name.includes('tick-ring') ? tickRing : name.includes('event-ring') ? eventRing
            : { FileFailure: class extends Error {}, MemoryFailure: class extends Error {}, requireIsolation: () => {}, watchIsolation: () => () => {}, isolationQualified: () => {}, isolationEvidence: () => ({}), stopIsolation: () => {}, reportStage: () => {} };
        return new vm.SyntheticModule(Object.keys(values), function () { for (const [key, value] of Object.entries(values)) this.setExport(key, value); }, { context });
    });
    await module.evaluate();
    return { api: module.namespace as unknown as Api, get current() { return current; }, get durable() { return durable.get(ownSlot); }, get closed() { return closed; },
        async opened() { await transactionOpened; transactionOpened = new Promise<void>(resolve => { opened = resolve; }); } };
}
// The production save codec belongs to C#. This opaque-storage fixture gives its consumer
// meaningful fields without pretending to encode the game's save format. Reserved bytes
// are intentionally unobserved: storage tests compare the decoded values, not byte identity.
interface StoredFixture { revision: number; massKg: number; bodyId: bigint; }
const FixtureBytes = 24;
function fixture(value: StoredFixture): Uint8Array {
    const bytes = new Uint8Array(FixtureBytes), data = new DataView(bytes.buffer);
    data.setUint32(0, value.revision, true);
    data.setFloat32(4, value.massKg, true);
    data.setBigUint64(8, value.bodyId, true);
    return bytes;
}
function decodeFixture(bytes: unknown): StoredFixture {
    assert.ok(bytes instanceof Uint8Array);
    const data = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    return { revision: data.getUint32(0, true), massKg: data.getFloat32(4, true), bodyId: data.getBigUint64(8, true) };
}
test('request success cannot complete Save; transaction abort preserves prior values', async () => {
    const previous = { revision: 7, massKg: 2.5, bodyId: 4294967297n };
    const h = await harness(fixture(previous));
    let settled = false, requestSucceeded = false;
    const pending = h.api.saveConstruction(fixture({ revision: 8, massKg: 4, bodyId: 81n }), null, null);
    pending.then(() => { settled = true; }, () => { settled = true; });
    await h.opened();
    const putRequest = h.current.request;
    putRequest.addEventListener('success', event => { requestSucceeded = event.target === putRequest; });
    h.current.requestSuccess();
    // A request-success handler may resolve the client's nested promises. Drain their
    // microtasks before the next event-loop turn, without using a wall-clock delay.
    await setImmediate();
    assert.equal(requestSucceeded, true, 'the put request dispatched its success event');
    assert.equal(settled, false, 'request success does not commit the transaction');
    assert.deepEqual(decodeFixture(h.durable), previous);
    h.current.abort(); await assert.rejects(pending, /transaction abort/);
    assert.deepEqual(decodeFixture(h.durable), previous); assert.equal(h.closed, 1);
});
test('committed Save owns caller input and Load returns independent values', async () => {
    const saved = { revision: 42, massKg: 0.25, bodyId: 18446744073709551615n };
    const h = await harness(), input = fixture(saved);
    const pending = h.api.saveConstruction(input, null, null); input.fill(4);
    await h.opened(); h.current.commit(); await pending;
    assert.deepEqual(decodeFixture(h.durable), saved);
    const loaded = h.api.loadConstruction(null); await h.opened(); h.current.commit();
    const result = Uint8Array.from(Buffer.from(await loaded, 'base64'));
    assert.deepEqual(decodeFixture(result), saved);
    result.fill(5);
    assert.deepEqual(decodeFixture(h.durable), saved); assert.equal(h.closed, 2);
});
// failure: two tabs store at the same moment, and the machine of one of them is gone unseen.
test('a write that finds what the page does not know leaves it, and says so', async () => {
    const mine = { revision: 7, massKg: 2.5, bodyId: 4n }, other = { revision: 8, massKg: 4, bodyId: 81n }, next = { revision: 9, massKg: 1, bodyId: 5n };
    const text = (value: StoredFixture) => Buffer.from(fixture(value)).toString('base64');
    const write = async (stored: StoredFixture | undefined, known: string[] | null) => {
        const h = await harness(stored && fixture(stored)), answer = h.api.saveConstruction(fixture(next), null, known);
        await h.opened(); h.current.commit();
        return { written: await answer, holds: decodeFixture(h.durable) };
    };
    assert.deepEqual(await write(other, [text(mine)]), { written: false, holds: other });
    assert.deepEqual(await write(mine, ['', text(mine)]), { written: true, holds: next });
    assert.deepEqual(await write(undefined, [text(mine)]), { written: true, holds: next });
    assert.deepEqual(await write(other, null), { written: true, holds: next });
});
// failure: one damaged value in the place of the save, and the player can never save again in this browser. Control: a page that has not read the
// damaged value does not replace it.
for (const [damage, stored] of [['no bytes', { of: 'another program' }], ['a lost file', lostFile]] as const) {
    test('a save that cannot be read (' + damage + ') has a text of its own, and can be replaced by the page that knows it', async () => {
        const next = { revision: 9, massKg: 1, bodyId: 5n }, h = await harness(stored);
        const look = h.api.loadConstruction(null); await h.opened(); h.current.commit();
        const text = await look;
        assert.equal(text, '?');
        const write = async (known: string[]) => { const answer = h.api.saveConstruction(fixture(next), null, known); await h.opened(); h.current.commit(); return answer; };
        assert.equal(await write(['']), false);
        assert.equal(await write([text]), true);
        assert.deepEqual(decodeFixture(h.durable), next);
    });
}
// failure: one read that goes wrong costs a kept machine, which the page replaces without asking.
test('a kept machine that cannot be read just now is refused, and stays', async () => {
    const h = await harness(lostFile, 'kept/one');
    const look = h.api.loadConstruction('kept/one'), write = async () => { await h.opened(); h.current.commit(); };
    await write(); await assert.rejects(look);
    const stored = h.api.saveConstruction(fixture({ revision: 1, massKg: 1, bodyId: 1n }), 'kept/one', ['', '?']);
    await write(); await assert.rejects(stored);
});
test('what the page keeps stands beside the own save, and what was never stored is empty', async () => {
    const own = { revision: 3, massKg: 8, bodyId: 17n }, machines = { 'kept/one': { revision: 4, massKg: 1, bodyId: 5n }, 'kept/two': { revision: 9, massKg: 2, bodyId: 6n } };
    const h = await harness(fixture(own));
    const read = async (kept: string | null) => { const answer = h.api.loadConstruction(kept); await h.opened(); h.current.commit(); return answer; };
    assert.equal(await read('kept/one'), '');
    for (const [name, machine] of Object.entries(machines)) {
        const written = h.api.saveConstruction(fixture(machine), name, null);
        await h.opened(); h.current.commit(); await written;
    }
    // failure: the page writes one machine over another, and a lesson opens with the parts of another lesson.
    for (const [name, machine] of Object.entries({ ...machines, own }))
        assert.deepEqual(decodeFixture(Uint8Array.from(Buffer.from(await read(name === 'own' ? null : name), 'base64'))), machine);
});
