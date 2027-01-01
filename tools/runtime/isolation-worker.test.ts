// The shipped isolation worker in a scripted browser: whom it answers, which files it passes on, and when it takes over from another one.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';

const source = readFileSync('CuriousContraptions.web/wwwroot/workshop-isolation-worker.js', 'utf8');
const game = 'https://example.test/tim/', build = `${game}build-1/`;
interface Kept { status: number; }

const namedLength = { 'Content-Length': '22451753' };
interface Requested { address: string; cache?: RequestCache; }
interface IsolationWorkerHarness {
    raise: (name: string, event?: object) => Promise<void>;
    ask: (data: unknown, url?: string) => Promise<unknown[]>;
    load: (url: string, clientId?: string) => Promise<Response | undefined>;
    requested: Requested[];
    readonly told: unknown[]; readonly tookOver: number; readonly claimed: number;
}
/** The worker, the windows of the site that are open, what the browser's own store holds, and what an answer says of its length. */
function worker(windows = [game], store = new Map<string, Kept>(), length: Record<string, string> = namedLength): IsolationWorkerHarness {
    const handlers = new Map<string, (event: unknown) => void>(), requested: Requested[] = [], told: unknown[] = [];
    let tookOver = 0, claimed = 0;
    const context = vm.createContext({ URL, Headers, Response, Error,
        fetch: (address: unknown, options: RequestInit) => {
            // Chrome may answer the page's own request object with a copy from its cache, so only an address reaches the site.
            assert.ok(typeof address === 'string');
            const kept = store.get(address), fromStore = options.cache === 'only-if-cached';
            if (fromStore) assert.equal(options.mode, 'same-origin', 'a browser refuses the question in any other mode');
            else requested.push({ address, cache: options.cache });
            if (fromStore && !kept) return Promise.reject(new TypeError('Failed to fetch'));
            const response = new Response('body', { status: fromStore ? kept?.status : 200, headers: { 'Cache-Control': 'max-age=600', ...length } });
            Object.defineProperty(response, 'url', { value: address });
            return Promise.resolve(response);
        },
        // As in a browser, the worker's global object is its scope.
        registration: { scope: game }, skipWaiting: () => { tookOver++; return Promise.resolve(); },
        addEventListener: (name: string, callback: (event: unknown) => void) => handlers.set(name, callback),
        // The starting page has no worker yet after a hard reload, so only a question about all windows finds it.
        clients: {
            get: (id: string) => {
                if (id === 'unknown') return Promise.reject(new TypeError('no such client'));
                return Promise.resolve(id === 'page' ? { type: 'window', postMessage: (message: unknown) => told.push(message) } : { type: 'worker', postMessage() { assert.fail('a worker cannot hear this'); } });
            },
            claim: () => { claimed++; return Promise.resolve(); },
            matchAll: (options: { includeUncontrolled?: boolean }) => Promise.resolve(options.includeUncontrolled ? windows.map(url => ({ url, postMessage: (message: unknown) => told.push(message) })) : []) } });
    new vm.Script(source).runInContext(context); // registered as a classic service worker
    const raise = async (name: string, event: object = {}): Promise<void> => {
        let task: Promise<unknown> = Promise.resolve();
        handlers.get(name)?.({ ...event, waitUntil: (promise: Promise<unknown>) => { task = promise; } });
        await task;
    };
    return { raise, requested, get told() { return structuredClone(told); }, get tookOver() { return tookOver; }, get claimed() { return claimed; },
        async ask(data: unknown, url = `${game}index.html`) {
            const replies: unknown[] = [];
            await raise('message', { data, source: { url }, ports: [{ postMessage: (reply: unknown) => replies.push(reply), close() {} }] });
            return structuredClone(replies); // the replies were built in the worker's realm
        },
        async load(url: string, clientId = 'page') {
            let answer: Promise<Response> | undefined;
            handlers.get('fetch')?.({ clientId, request: { url, method: 'GET' }, respondWith: (response: Promise<Response>) => { answer = response; } });
            const response = await answer;
            await new Promise(resolve => { setImmediate(resolve); }); // the page has been told of the file
            return response;
        } };
}

test('the worker answers only the structural policy request from an eligible client', async () => {
    const h = worker();
    assert.deepEqual(await h.ask({ policyRequest: true }), [{ policyReady: true, takesOver: true }]);
    assert.deepEqual(await h.ask({ policyRequest: 1 }), [], 'the retired numbered request');
    assert.deepEqual(await h.ask({ policyRequest: true }, 'https://other.test/tim/'), [], 'an ineligible client');
});
// Defect: the browser keeps the page for ten minutes, so after a deployment it names a build that is no longer on the site.
test('the files whose addresses never change are checked with the site each time', async () => {
    const addresses = [game, `${game}index.html`, `${game}workshop-isolation-worker.js`], h = worker([game], new Map(addresses.map(address => [address, { status: 200 }])));
    for (const address of addresses) {
        const response = await h.load(address);
        assert.ok(response);
        assert.equal(response.headers.get('Cache-Control'), 'no-cache'); assert.deepEqual(h.requested.at(-1), { address, cache: 'no-cache' });
        assert.equal(response.headers.get('Cross-Origin-Embedder-Policy'), 'require-corp');
    }
    assert.equal(await h.load('https://example.test/other/index.html'), undefined, 'another site of the same owner');
});
// Defect: a return visit downloads the engine again, because the site's servers name different times for the same file.
test('a file of a build that the browser holds comes from its store, and the page hears that nothing travels', async () => {
    for (const file of ['godot.wasm', 'godot.pck', '_framework/CuriousContraptions.wasm', 'simulation/worker.js']) {
        const h = worker([game], new Map([[build + file, { status: 200 }]])), response = await h.load(build + file);
        assert.equal(response?.status, 200); assert.equal(response.headers.get('Cross-Origin-Embedder-Policy'), 'require-corp');
        assert.deepEqual(h.requested, [], 'the site is not asked');
        assert.deepEqual(h.told, [{ file: build + file, bytes: 22451753, fromStore: true }]);
    }
});
test('a file of a build that the browser does not hold comes from the site, and the page hears how many bytes travel', async () => {
    const h = worker(), response = await h.load(`${build}godot.wasm`); assert.equal(response?.status, 200);
    assert.deepEqual(h.requested, [{ address: `${build}godot.wasm`, cache: 'no-cache' }]);
    assert.deepEqual(h.told, [{ file: `${build}godot.wasm`, bytes: 22451753, fromStore: false }]);
});
// Defect: a site that does not name the length of a file is reported as sending none of it.
test('the page hears that the length of a file is not known', async () => {
    const h = worker([game], new Map(), {}); await h.load(`${build}godot.wasm`);
    assert.deepEqual(h.told, [{ file: `${build}godot.wasm`, bytes: null, fromStore: false }]);
});
// Defect: a page takes the files that the simulation of another tab asks for for its own.
test('no page hears of a file that a worker asks for, because nobody knows whose worker it is', async () => {
    const h = worker([game, `${game}index.html`]), response = await h.load(`${build}simulation/_framework/dotnet.native.wasm`, 'worker');
    assert.equal(response?.status, 200); assert.deepEqual(h.told, []);
});
// Defect: the browser does not say whose file it was, and the worker's failure is heard by nobody. The runner fails this test for an unseen rejection.
test('a file whose page cannot be found is served all the same', async () => {
    const h = worker(), response = await h.load(`${build}godot.wasm`, 'unknown');
    assert.equal(response?.status, 200); assert.deepEqual(h.told, []);
});
// Defect: a server that does not have a new build yet says "not found", the browser keeps that answer, and the game never starts again.
test('a stored "not found" is asked for again', async () => {
    const h = worker([game], new Map([[`${build}godot.pck`, { status: 404 }]])), response = await h.load(`${build}godot.pck`);
    assert.equal(response?.status, 200); assert.equal(h.requested.length, 1);
});
// Defect: a changed worker that a deployment installs ends the game that is being played.
test('a changed worker takes over only when a page asks for it', async () => {
    const h = worker(); await h.raise('install'); assert.equal(h.tookOver, 0, 'the page may be playing');
    assert.deepEqual(await h.ask({ policyRequest: true }), [{ policyReady: true, takesOver: true }]); assert.equal(h.tookOver, 1);
});
test('a changed worker waits while another game window is open', async () => {
    const h = worker([game, `${game}index.html`]);
    assert.deepEqual(await h.ask({ policyRequest: true }), [{ policyReady: true, takesOver: false }]); assert.equal(h.tookOver, 0);
});
// Defect: a tab that opens while the worker takes over hears that it waits, goes on with the worker that is leaving, and stops when that is gone.
test('a page that asks while the worker takes over hears that it does, although two windows are open by then', async () => {
    const windows = [game], h = worker(windows); await h.ask({ policyRequest: true }); windows.push(game);
    assert.deepEqual(await h.ask({ policyRequest: true }), [{ policyReady: true, takesOver: true }]);
});
test('a window of another site does not hold a changed worker back', async () => {
    const h = worker([game, 'https://example.test/other/']);
    assert.deepEqual(await h.ask({ policyRequest: true }), [{ policyReady: true, takesOver: true }]); assert.equal(h.tookOver, 1);
});
// Defect: the page of a new player, or one that asked for a changed worker, waits for ever to be controlled.
test('a worker that becomes active serves the pages that are already open', async () => {
    const h = worker(); await h.raise('activate'); assert.equal(h.claimed, 1);
});
