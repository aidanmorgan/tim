import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';
import { setImmediate } from 'node:timers/promises';
import * as tickRing from '../../CuriousContraptions.web/wwwroot/tick-ring.js';
import * as eventRing from '../../CuriousContraptions.web/wwwroot/event-ring-cursor.js';
import type * as ClientModule from '../../CuriousContraptions.web/wwwroot/workshop-client.js';
import { realmExports } from './realm-exports.js';

type Api = Pick<typeof ClientModule, 'saveConstruction' | 'loadConstructions' | 'deleteConstructions'>;
class StorageRequest extends EventTarget {
    onsuccess: ((event: Event) => void) | null = null;
    result: unknown;
    readonly work: () => unknown;
    constructor(work: () => unknown) { super(); this.work = work; }
    succeed(): void { this.result = this.work(); const event = new Event('success'); this.dispatchEvent(event); this.onsuccess?.(event); }
}
interface Entry { place: string; time: number; bytes: unknown; }
interface Transaction { readonly request: StorageRequest; oncomplete?: () => void; onabort?: () => void; error?: Error; requestSuccess: () => void; commit: () => void; abort: () => void; }
/** What a browser does with the page's request to open its database. */
interface Opening { result: unknown; error: Error | null; onupgradeneeded?: () => void; onblocked?: () => void; onerror?: () => void; onsuccess?: () => void; }
const own = 'saved';
interface StorageHarness {
    api: Api; stores: string[]; deletedDatabases: string[];
    readonly current: Transaction; readonly durable: unknown; readonly closed: number;
    /** Ends when the page has opened its next transaction. */
    opened: () => Promise<void>;
}
/** What the page's client imports. The start of the page is not under test here. */
function clientImports(name: string): Record<string, unknown> {
    if (name.includes('tick-ring')) return tickRing;
    if (name.includes('event-ring')) return eventRing;
    return { FileError: class extends Error {}, MemoryError: class extends Error {}, requireIsolation: () => {}, watchIsolation: () => () => {}, isolationQualified: () => {}, stopIsolation: () => {}, reportStage: () => {} };
}
async function harness(initial?: unknown, open = (request: Opening): void => { request.onsuccess?.(); }, time = 0): Promise<StorageHarness> {
    const stores: string[] = [], deletedDatabases: string[] = [];
    let durable = new Map<number, Entry>(initial === undefined ? [] : [[1, { place: own, time, bytes: initial }]]);
    let current!: Transaction, closed = 0, last = durable.size;
    let opened!: () => void;
    let transactionOpened = new Promise<void>(resolve => { opened = resolve; });
    const database = {
        close() { closed++; },
        createObjectStore(name: string) { stores.push(name); return { createIndex() {} }; },
        transaction(_store: string, mode: string) {
            const draft = new Map(durable), waiting: StorageRequest[] = [];
            const ask = (work: () => unknown): StorageRequest => { const request = new StorageRequest(work); waiting.push(request); return request; };
            const numbers = (place: string): number[] => [...draft].filter(([, entry]) => entry.place === place).map(([number]) => number).toSorted((a, b) => a - b);
            const transaction = {
                oncomplete: undefined as (() => void) | undefined, onabort: undefined as (() => void) | undefined, error: undefined as Error | undefined,
                objectStore() { return {
                    add(entry: Entry) { const copy = structuredClone(entry); return ask(() => { draft.set(++last, copy); return last; }); },
                    delete(number: number) { return ask(() => { draft.delete(number); }); },
                    index() { return {
                        getAllKeys(place: string) { return ask(() => numbers(place)); },
                        openCursor(place: string, direction: string) {
                            assert.equal(direction, 'prev');
                            let at = 0;
                            const request = ask(() => {
                                const primaryKey = numbers(place).toReversed().at(at++);
                                return primaryKey === undefined ? null
                                    : { primaryKey, value: structuredClone(draft.get(primaryKey)), continue() { waiting.push(request); } };
                            });
                            return request;
                        }
                    }; }
                }; },
                get request() { const [request] = waiting; assert.ok(request); return request; },
                requestSuccess() { this.request.succeed(); },
                commit() {
                    for (let request = waiting.shift(); request; request = waiting.shift()) request.succeed();
                    if (mode === 'readwrite') durable = draft;
                    this.oncomplete?.();
                },
                abort() { this.error = new Error('controlled transaction abort'); this.onabort?.(); }
            };
            current = transaction; opened(); return transaction;
        }
    };
    const context = vm.createContext({
        Uint8Array, Map, Set, Array, Promise, Error, btoa: (value: string) => Buffer.from(value, 'binary').toString('base64'),
        indexedDB: {
            open() { const request: Opening = { result: database, error: null }; queueMicrotask(() => { open(request); }); return request; },
            deleteDatabase(name: string) { deletedDatabases.push(name); }
        }
    });
    const module = new vm.SourceTextModule(readFileSync('CuriousContraptions.web/wwwroot/workshop-client.js', 'utf8'), { context });
    await module.link(name => {
        const values = clientImports(name);
        return new vm.SyntheticModule(Object.keys(values), function setExports() { for (const [key, value] of Object.entries(values)) this.setExport(key, value); }, { context });
    });
    await module.evaluate();
    return { api: realmExports<Api>(module.namespace, ['saveConstruction', 'loadConstructions', 'deleteConstructions']), stores, deletedDatabases, get current() { return current; }, get durable() { return durable.get(1)?.bytes; }, get closed() { return closed; },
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
/** The machines in the list that the page hands to the game, in its order. */
function listed(text: string): Uint8Array<ArrayBuffer>[] {
    const machines: unknown = JSON.parse(text);
    assert.ok(Array.isArray(machines));
    return machines.map((machine: unknown) => {
        assert.ok(typeof machine === 'object' && machine !== null && 'bytes' in machine && typeof machine.bytes === 'string');
        return Uint8Array.from(Buffer.from(machine.bytes, 'base64'));
    });
}
test('request success cannot complete Save; transaction abort preserves prior values', async () => {
    const previous = { revision: 7, massKg: 2.5, bodyId: 4294967297n };
    const h = await harness(fixture(previous));
    let settled = false, requestSucceeded = false;
    const pending = h.api.saveConstruction(own, fixture({ revision: 8, massKg: 4, bodyId: 81n }), 1, 20);
    const watch = async (): Promise<void> => { await Promise.allSettled([pending]); settled = true; }, watched = watch();
    await h.opened();
    const { request } = h.current;
    request.addEventListener('success', event => { requestSucceeded = event.target === request; });
    h.current.requestSuccess();
    // A request-success handler may resolve the client's nested promises. Drain their
    // microtasks before the next event-loop turn, without using a wall-clock delay.
    await setImmediate();
    assert.equal(requestSucceeded, true, 'the request dispatched its success event');
    assert.equal(settled, false, 'request success does not commit the transaction');
    assert.deepEqual(decodeFixture(h.durable), previous);
    h.current.abort(); await assert.rejects(pending, /transaction abort/u);
    await watched; assert.equal(settled, true, 'control: the watch does see the end of the Save');
    assert.deepEqual(decodeFixture(h.durable), previous); assert.equal(h.closed, 1);
});
test('committed Save owns caller input and Load returns independent values', async () => {
    const saved = { revision: 42, massKg: 0.25, bodyId: 18446744073709551615n };
    const h = await harness(), input = fixture(saved);
    const pending = h.api.saveConstruction(own, input, null, 20); input.fill(4);
    await h.opened(); h.current.commit(); await pending;
    assert.deepEqual(decodeFixture(h.durable), saved);
    const loaded = h.api.loadConstructions(own, 1); await h.opened(); h.current.commit();
    const [result] = listed(await loaded);
    assert.ok(result);
    assert.deepEqual(decodeFixture(result), saved);
    result.fill(5);
    assert.deepEqual(decodeFixture(h.durable), saved); assert.equal(h.closed, 2);
});
test('a database that another tab blocks refuses the save, and is closed if it opens after all', async () => {
    let blocked!: Opening;
    const h = await harness(undefined, request => { blocked = request; request.onblocked?.(); });
    // failure: the page is never told, and its save waits for the other tab.
    await assert.rejects(h.api.saveConstruction(own, fixture({ revision: 1, massKg: 1, bodyId: 1n }), null, 20), /blocked/u);
    assert.equal(h.closed, 0);
    // failure: the database stays open unused, and blocks other tabs in turn.
    blocked.onsuccess?.();
    assert.equal(h.closed, 1);
});
test('a database that does not open refuses with the reason of the browser', async () => {
    const h = await harness(undefined, request => { request.error = new Error('controlled refusal'); request.onerror?.(); });
    await assert.rejects(h.api.loadConstructions(own, 1), /controlled refusal/u);
});
// Defect: one damaged entry hides every save, stops Save, which reads the list first, and cannot be deleted. The game counts an entry of no
// bytes as a save that cannot be opened, and can delete it by its number.
for (const [name, bytes, time] of [['holds something else than a machine', 'no machine', 1], ['has no usable time', fixture({ revision: 1, massKg: 1, bodyId: 1n }), Number.NaN]] as const) {
    test(`an entry that ${name} is handed on without bytes, beside the others, and can be deleted`, async () => {
        const h = await harness(bytes, undefined, time);
        const done = async <T>(answer: Promise<T>): Promise<T> => { await h.opened(); h.current.commit(); return answer; };
        await done(h.api.saveConstruction(own, fixture({ revision: 2, massKg: 1, bodyId: 5n }), null, 20));
        const text = await done(h.api.loadConstructions(own, 20)), [good, damaged] = listed(text);
        assert.equal(decodeFixture(good).revision, 2); assert.equal(damaged.length, 0);
        assert.match(text, /\{"id":1,"time":0,"bytes":""\}\]$/u, 'a number and a time that the game can read');
        await done(h.api.deleteConstructions([1]));
        assert.deepEqual(listed(await done(h.api.loadConstructions(own, 20))).map(machine => decodeFixture(machine).revision), [2]);
    });
}
test('the first opening makes room for the machines and deletes the database of the single save', async () => {
    const h = await harness(undefined, request => { request.onupgradeneeded?.(); request.onsuccess?.(); });
    const loaded = h.api.loadConstructions(own, 1); await h.opened(); h.current.commit(); await loaded;
    assert.deepEqual([h.stores, h.deletedDatabases], [['machines'], ['curious-contraptions-workshop']]);
});
test('each place has its own entries, the newest first, and keeps no more than its room', async () => {
    const h = await harness();
    const done = async <T>(answer: Promise<T>): Promise<T> => { await h.opened(); h.current.commit(); return answer; };
    const store = (place: string, revision: number, replaces: number | null = null, room = 2): Promise<number> =>
        done(h.api.saveConstruction(place, fixture({ revision, massKg: 1, bodyId: 5n }), replaces, room));
    const read = async (place: string, most = 20): Promise<number[]> => listed(await done(h.api.loadConstructions(place, most))).map(bytes => decodeFixture(bytes).revision);
    assert.deepEqual(await read(own), []);
    const saved = await store(own, 1);
    await store('kept/one', 10);
    // failure: a level opens with an older machine, or with the machine of another level.
    const changed = await store('kept/one', 11);
    await store('kept/two', 20);
    assert.deepEqual([await read('kept/one'), await read('kept/one', 1), await read('kept/two')], [[11, 10], [11], [20]]);
    // failure: every change of one machine takes a place, and the machines before it are dropped.
    await store('kept/one', 12, changed);
    assert.deepEqual(await read('kept/one'), [12, 10]);
    await store('kept/one', 13);
    assert.deepEqual([await read('kept/one'), await read(own)], [[13, 12], [1]]);
    await done(h.api.deleteConstructions([saved]));
    assert.deepEqual([await read(own), await read('kept/one')], [[], [13, 12]]);
});
