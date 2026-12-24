import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';
type Isolation = typeof import('../../CuriousContraptions.web/wwwroot/workshop-isolation.js');
const isolationSource = readFileSync('CuriousContraptions.web/wwwroot/workshop-isolation.js', 'utf8');
const bootstrapSource = readFileSync('CuriousContraptions.web/wwwroot/workshop-bootstrap.js', 'utf8');
enum Scenario { Ready, Waiting, WrongController, EngineFailure, HttpFailure, NetworkFailure, InvalidJson, InvalidManifest, GameRefusal,
    UnhandledRejection, UncaughtError, ForeignFailure }
interface PageEvent { reason?: unknown; error?: unknown; message?: string; }
function failureFrom(address: string) {
    const error = new Error('Failed to fetch dotnet.native.wasm');
    error.stack = `Error: ${error.message}\n    at load (${address}:1:1)`;
    return error;
}
const gameRefusal = "The element bundle is invalid: 'res://elements/Fixture/icon.svg' does not exist.";
async function boot(scenario: Scenario) {
    let resolveDone!: () => void, started = 0, quitted = 0, loaded = 0, failure: unknown, receivedSizes: unknown;
    const done = new Promise<void>(resolve => { resolveDone = resolve; });
    const overlay = { isConnected: true, remove() { this.isConnected = false; resolveDone(); } };
    const splash = { style: { display: '' } };
    const progress = { style: { display: '' }, value: 0, max: 0, removeAttribute() {} };
    const notice = { style: { display: '' }, value: '', set textContent(value: string) { this.value = value; resolveDone(); } };
    const listeners = new Map<string, Set<(event: PageEvent) => void>>();
    const raise = (name: string, event: PageEvent) => { for (const listener of [...listeners.get(name) ?? []]) listener(event); };
    const controller = { scriptURL: scenario === Scenario.WrongController ? 'https://game.test/wrong.js' : 'https://game.test/workshop-isolation-worker.js',
        postMessage(_request: unknown, ports: { peer: { onmessage?: (event: { data: unknown }) => void } }[]) {
            queueMicrotask(() => ports[0].peer.onmessage?.({ data: { policyReady: true } }));
        } };
    class Port { onmessage?: (event: { data: unknown }) => void; close() {} }
    const context = vm.createContext({
        URL, URLSearchParams, Error, Promise, performance: { timeOrigin: 1000, now: () => 1, mark() {}, measure: () => ({ duration: 1 }), getEntriesByType: () => [] },
        document: { baseURI: 'https://game.test/', getElementById: (id: string) => id === 'status' ? overlay : id === 'status-splash' ? splash :
            id === 'status-progress' ? progress : notice,
            body: { appendChild() { overlay.isConnected = true; } } },
        location: { search: '', reload() { throw Error('unexpected reload'); } },
        sessionStorage: { getItem: () => null, setItem() {}, removeItem() {} },
        isSecureContext: true, crossOriginIsolated: true,
        navigator: { serviceWorker: { controller, addEventListener() {}, removeEventListener() {}, register: async () => ({
            scope: 'https://game.test/', update: async () => {}, installing: null, waiting: scenario === Scenario.Waiting ? {} : null }) } },
        MessageChannel: class { port1 = new Port(); port2 = { peer: this.port1, close() {} }; },
        setTimeout: () => 1, clearTimeout() {},
        addEventListener(name: string, listener: (event: PageEvent) => void) { listeners.set(name, (listeners.get(name) ?? new Set()).add(listener)); },
        removeEventListener(name: string, listener: (event: PageEvent) => void) { listeners.get(name)?.delete(listener); },
        console: { error(value: unknown) { failure = value; }, log() {} },
        fetch: async () => {
            if (scenario === Scenario.NetworkFailure) throw Error('network unavailable');
            return { ok: scenario !== Scenario.HttpFailure, json: async () => {
                if (scenario === Scenario.InvalidJson) throw new SyntaxError('invalid JSON');
                return scenario === Scenario.InvalidManifest ? { 'godot.wasm': -1 } : { 'godot.wasm': 100, 'godot.pck': 200 };
            } };
        },
        Engine: class {
            static getMissingFeatures() { return []; } static unload() { loaded--; }
            constructor(config: { fileSizes: unknown; onProgress(current: number, total: number): void }) { receivedSizes = config.fileSizes; loaded++; config.onProgress(5, 10); }
            requestQuit() { quitted++; }
            async init() {
                if (scenario === Scenario.EngineFailure) throw Error('engine initialization failed');
                // The engine's loader drops its own rejection: init never settles and only the page hears of the failure.
                const own = failureFrom('https://game.test/godot.js'), foreign = failureFrom('chrome-extension://wallet/inject.js');
                if (scenario === Scenario.UnhandledRejection) { setImmediate(() => raise('unhandledrejection', { reason: own })); await new Promise(() => {}); }
                if (scenario === Scenario.UncaughtError) { setImmediate(() => raise('error', { error: own })); await new Promise(() => {}); }
                if (scenario === Scenario.ForeignFailure) {
                    raise('unhandledrejection', { reason: foreign }); raise('error', { error: foreign });
                    raise('error', { message: 'ResizeObserver loop completed with undelivered notifications.', error: null });
                }
            }
            async preloadFile() {}
            async start() {
                started++;
                // The engine starts, and only then does the game itself refuse: nothing will ever qualify the start.
                if (scenario === Scenario.GameRefusal) setImmediate(() => api.stopIsolation(gameRefusal));
                else api.isolationQualified();
            }
        }
    });
    const isolation = new vm.SourceTextModule(isolationSource, { context });
    await isolation.link(() => { throw Error('unexpected dependency'); }); await isolation.evaluate();
    const api = isolation.namespace as unknown as Isolation;
    const bootstrap = new vm.SourceTextModule(bootstrapSource, { context });
    await bootstrap.link(() => isolation); await bootstrap.evaluate(); await done;
    return { overlay, splash, progress, notice, started, quitted, loaded, failure, receivedSizes, raise,
        bootstrap: bootstrap.namespace as unknown as typeof import('../../CuriousContraptions.web/wwwroot/workshop-bootstrap.js') };
}
test('actual bootstrap isolates before start, renders progress and hides after qualification', async () => {
    const h = await boot(Scenario.Ready); assert.equal(h.started, 1); assert.equal(h.overlay.isConnected, false);
    assert.deepEqual(JSON.parse(JSON.stringify(h.receivedSizes)), { 'godot.wasm': 100, 'godot.pck': 200 });
    assert.equal(h.progress.value, 5); assert.equal(h.progress.max, 10); assert.equal(h.failure, undefined);
});
for (const scenario of [Scenario.Waiting, Scenario.WrongController]) test('actual bootstrap displays isolation refusal ' + scenario, async () => {
    const h = await boot(scenario); assert.equal(h.started, 0); assert.equal(h.loaded, -1); assert.equal(h.overlay.isConnected, true);
    assert.match(h.notice.value, scenario === Scenario.Waiting ? /waiting.*including this one/ : /unexpected service worker/);
});
test('engine failure retires startup and displays the cause', async () => {
    const h = await boot(Scenario.EngineFailure); assert.equal(h.started, 0); assert.equal(h.quitted, 1);
    assert.match(h.notice.value, /engine initialization failed/); assert.equal(h.overlay.isConnected, true);
});
// Defect: the loading screen stays up for ever over the reason. Correct: it stops and the player reads the reason.
test('a game that refuses to start after the engine has started replaces the loading screen with the reason', async () => {
    const h = await boot(Scenario.GameRefusal); assert.equal(h.started, 1); assert.equal(h.quitted, 1);
    assert.equal(h.overlay.isConnected, true); assert.equal(h.notice.style.display, 'block');
    assert.equal(h.splash.style.display, 'none'); assert.equal(h.progress.style.display, 'none');
    assert.match(h.notice.value, /could not start/); assert.ok(h.notice.value.includes(gameRefusal));
    assert.equal(h.failure, gameRefusal);
});

// Defect: the engine's init never settles after a failed download, so the loading screen stays for ever.
for (const scenario of [Scenario.UnhandledRejection, Scenario.UncaughtError])
    test('a failure the engine does not pass on replaces the loading screen with the reason: ' + Scenario[scenario], async () => {
        const h = await boot(scenario); assert.equal(h.started, 0); assert.equal(h.quitted, 1);
        assert.equal(h.notice.style.display, 'block'); assert.equal(h.splash.style.display, 'none');
        assert.match(h.notice.value, /could not start[^]*Failed to fetch dotnet\.native\.wasm/);
    });
test('a failure in a browser extension or a browser notice does not stop the start', async () => {
    const h = await boot(Scenario.ForeignFailure); assert.equal(h.started, 1);
    assert.equal(h.overlay.isConnected, false); assert.equal(h.failure, undefined);
});
test('once the game has started, an unhandled failure no longer counts as a failed start', async () => {
    const h = await boot(Scenario.Ready);
    h.raise('unhandledrejection', { reason: failureFrom('https://game.test/godot.js') });
    h.raise('error', { error: failureFrom('https://game.test/godot.js') });
    assert.equal(h.quitted, 0); assert.equal(h.overlay.isConnected, false);
});
// Defect: a start script that does not download runs nothing, so nothing replaces the loading screen.
test('a start script that cannot be loaded replaces the loading screen with the reason', () => {
    const page = readFileSync('CuriousContraptions.web/wwwroot/index.html', 'utf8');
    const scripts = [...page.matchAll(/<script\b([^>]*)>([^]*?)<\/script>/g)];
    const loaded = scripts.filter(script => script[1].includes('src='));
    assert.deepEqual(loaded.map(script => /src="([^"]*)"/.exec(script[1])?.[1]), ['godot.js', 'workshop-bootstrap.js']);
    for (const script of loaded) {
        const source = /src="([^"]*)"/.exec(script[1])![1], handler = /onerror="([^"]*)"/.exec(script[1]);
        assert.ok(handler, source + ' has no failure handler');
        const elements = new Map(['status-splash', 'status-progress', 'status-notice'].map(id => [id, { style: { display: '' }, textContent: '' }]));
        const errors: string[] = [];
        const context = vm.createContext({ document: { getElementById: (id: string) => elements.get(id) }, console: { error: (text: string) => errors.push(text) },
            element: { getAttribute: () => source } });
        for (const inline of scripts.filter(candidate => !candidate[1].includes('src='))) vm.runInContext(inline[2], context);
        vm.runInContext(`(function () { ${handler[1]} }).call(element)`, context);
        assert.equal(elements.get('status-splash')!.style.display, 'none'); assert.equal(elements.get('status-progress')!.style.display, 'none');
        assert.equal(elements.get('status-notice')!.style.display, 'block');
        assert.ok(elements.get('status-notice')!.textContent.startsWith('The game could not start.\n' + source));
        assert.equal(errors.length, 1);
    }
});

for (const scenario of [Scenario.HttpFailure, Scenario.NetworkFailure, Scenario.InvalidJson, Scenario.InvalidManifest])
    test('manifest refusal stops startup with typed visible cause ' + scenario, async () => {
        const h = await boot(scenario);
        assert.equal(h.started, 0); assert.equal(h.receivedSizes, undefined);
        assert.ok(h.failure instanceof h.bootstrap.BootstrapFailure);
        assert.equal(h.failure.reason, scenario === Scenario.HttpFailure || scenario === Scenario.NetworkFailure
            ? h.bootstrap.BootstrapFailureReason.ManifestUnavailable : h.bootstrap.BootstrapFailureReason.ManifestInvalid);
        assert.match(h.notice.value, /StartupFailed: download manifest is (unavailable|invalid)/);
        assert.equal(h.overlay.isConnected, true);
    });
