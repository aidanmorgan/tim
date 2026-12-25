// The shipped isolation worker in a scripted browser: whom it answers, which files it passes on, and when it takes over from another one.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';

const source = readFileSync('CuriousContraptions.web/wwwroot/workshop-isolation-worker.js', 'utf8');
const game = 'https://example.test/tim/';

/** The worker, and the windows of the site that are open. */
function worker(windows = [game]) {
    const handlers = new Map<string, (event: unknown) => void>(), requested: RequestInit[] = [];
    let tookOver = 0, claimed = 0;
    const context = vm.createContext({ URL, Headers, Response, Error,
        fetch: async (address: unknown, options: RequestInit) => {
            // Chrome may answer the page's own request object with a copy from its cache, so only an address reaches the site.
            assert.equal(typeof address, 'string'); requested.push(options);
            const response = new Response('body', { headers: { 'Cache-Control': 'max-age=600' } });
            Object.defineProperty(response, 'url', { value: address });
            return response;
        },
        self: { registration: { scope: game }, skipWaiting: async () => { tookOver++; },
            addEventListener: (name: string, callback: (event: unknown) => void) => handlers.set(name, callback),
            // The starting page has no worker yet after a hard reload, so only a question about all windows finds it.
            clients: { claim: async () => { claimed++; }, matchAll: async (options: { includeUncontrolled?: boolean }) => options.includeUncontrolled ? windows.map(url => ({ url })) : [] } } });
    new vm.Script(source).runInContext(context); // registered as a classic service worker
    const raise = async (name: string, event: object = {}) => {
        let task: Promise<unknown> = Promise.resolve();
        handlers.get(name)?.({ ...event, waitUntil: (promise: Promise<unknown>) => { task = promise; } });
        await task;
    };
    return { raise, requested, get tookOver() { return tookOver; }, get claimed() { return claimed; },
        async ask(data: unknown, url = game + 'index.html') {
            const replies: unknown[] = [];
            await raise('message', { data, source: { url }, ports: [{ postMessage: (reply: unknown) => replies.push(reply), close() {} }] });
            return JSON.parse(JSON.stringify(replies)) as unknown; // the replies were built in the worker's realm
        },
        async load(url: string) {
            let answer: Promise<Response> | undefined;
            handlers.get('fetch')?.({ request: { url, method: 'GET' }, respondWith: (response: Promise<Response>) => { answer = response; } });
            return await answer;
        } };
}

test('the worker answers only the structural policy request from an eligible client', async () => {
    const h = worker();
    assert.deepEqual(await h.ask({ policyRequest: true }), [{ policyReady: true, takesOver: true }]);
    assert.deepEqual(await h.ask({ policyRequest: 1 }), [], 'the retired numbered request');
    assert.deepEqual(await h.ask({ policyRequest: true }, 'https://other.test/tim/'), [], 'an ineligible client');
});
// Defect: the browser keeps a file for ten minutes, so after a deployment a start mixes the files of two builds.
test('every file of the game is checked with the site, and no cache may keep it unchecked', async () => {
    const h = worker();
    for (const file of ['', 'index.html', '_framework/dotnet.boot.js', '_framework/CuriousContraptions.wasm', 'godot.pck']) {
        const response = await h.load(game + file);
        assert.equal(response?.headers.get('Cache-Control'), 'no-cache'); assert.equal(h.requested.at(-1)?.cache, 'no-cache');
        assert.equal(response?.headers.get('Cross-Origin-Embedder-Policy'), 'require-corp');
    }
    assert.equal(await h.load('https://example.test/other/index.html'), undefined, 'another site of the same owner');
});
// Defect: a changed worker that a deployment installs ends the game that is being played.
test('a changed worker takes over only when a page asks for it', async () => {
    const h = worker(); await h.raise('install'); assert.equal(h.tookOver, 0, 'the page may be playing');
    assert.deepEqual(await h.ask({ policyRequest: true }), [{ policyReady: true, takesOver: true }]); assert.equal(h.tookOver, 1);
});
test('a changed worker waits while another game window is open', async () => {
    const h = worker([game, game + 'index.html']);
    assert.deepEqual(await h.ask({ policyRequest: true }), [{ policyReady: true, takesOver: false }]); assert.equal(h.tookOver, 0);
});
test('a window of another site does not hold a changed worker back', async () => {
    const h = worker([game, 'https://example.test/other/']);
    assert.deepEqual(await h.ask({ policyRequest: true }), [{ policyReady: true, takesOver: true }]); assert.equal(h.tookOver, 1);
});
// Defect: the page of a new player, or one that asked for a changed worker, waits for ever to be controlled.
test('a worker that becomes active serves the pages that are already open', async () => {
    const h = worker(); await h.raise('activate'); assert.equal(h.claimed, 1);
});
