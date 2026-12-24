// The shipped isolation worker in a scripted browser: whom it answers, which files it passes on, and when it takes over from an older one.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';

const source = readFileSync('CuriousContraptions.web/wwwroot/workshop-isolation-worker.js', 'utf8');
const game = 'https://example.test/tim/';
interface Browser { windows?: string[]; replacesOlder?: boolean; playing?: string[]; }

function worker({ windows = [game], replacesOlder = true, playing = [] }: Browser = {}) {
    const handlers = new Map<string, (event: unknown) => void>(), navigated: string[] = [], requested: RequestInit[] = [];
    let tookOver = 0, claimed = 0;
    const context = vm.createContext({ URL, Headers, Response, Error,
        console: { error() {} }, navigator: { locks: { query: async () => ({ held: playing.map(name => ({ name })) }) } },
        fetch: async (address: unknown, options: RequestInit) => {
            // Chrome may answer the page's own request object with a copy from its cache, so only an address reaches the site.
            assert.equal(typeof address, 'string'); requested.push(options);
            const response = new Response('body', { headers: { 'Cache-Control': 'max-age=600' } });
            Object.defineProperty(response, 'url', { value: address });
            return response;
        },
        self: { registration: { scope: game, active: replacesOlder ? {} : null }, skipWaiting: async () => { tookOver++; },
            addEventListener: (name: string, callback: (event: unknown) => void) => handlers.set(name, callback),
            clients: { claim: async () => { claimed++; }, matchAll: async () => windows.map(url => ({ url, navigate: async (target: string) => { navigated.push(target); } })) } } });
    new vm.Script(source).runInContext(context); // registered as a classic service worker
    const raise = async (name: string, event: object = {}) => {
        let task: Promise<unknown> = Promise.resolve();
        handlers.get(name)?.({ ...event, waitUntil: (promise: Promise<unknown>) => { task = promise; } });
        await task;
    };
    return { raise, navigated, requested, get tookOver() { return tookOver; }, get claimed() { return claimed; },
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
test('a changed worker takes over from an older one and loads the only window again', async () => {
    const h = worker({ windows: [game + '?lesson=2#top'] });
    await h.raise('install'); assert.equal(h.tookOver, 1);
    await h.raise('activate'); assert.equal(h.claimed, 1);
    assert.deepEqual(h.navigated, [game + '?lesson=2']);
});
const held: [string, Browser][] = [['another game window is open', { windows: [game, game + 'index.html'] }], ['the game is being played', { playing: ['workshop-playing:/tim/'] }]];
for (const [name, browser] of held)
    test(`a changed worker waits while ${name}`, async () => {
        const h = worker(browser);
        await h.raise('install'); assert.equal(h.tookOver, 0);
        assert.deepEqual(await h.ask({ policyRequest: true }), [{ policyReady: true, takesOver: false }]);
    });
test('a window of another site does not hold a changed worker back', async () => {
    const h = worker({ windows: [game, 'https://example.test/other/'] });
    await h.raise('install'); assert.equal(h.tookOver, 1);
});
test('the first worker of a new player loads no window again: the page does that itself', async () => {
    const h = worker({ replacesOlder: false });
    await h.raise('install'); await h.raise('activate');
    assert.equal(h.claimed, 1); assert.deepEqual(h.navigated, []);
});
