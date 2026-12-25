import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';
import { LoadingStage } from '../../CuriousContraptions.web/wwwroot/workshop-isolation.js';
type Isolation = typeof import('../../CuriousContraptions.web/wwwroot/workshop-isolation.js');
const isolationSource = readFileSync('CuriousContraptions.web/wwwroot/workshop-isolation.js', 'utf8');
const bootstrapSource = readFileSync('CuriousContraptions.web/wwwroot/workshop-bootstrap.js', 'utf8');
enum Scenario { Ready, Waiting, WrongController, EngineFailure, HttpFailure, NetworkFailure, InvalidJson, InvalidManifest, GameRefusal,
    UnhandledRejection, UncaughtError, WasmTrap, UncaughtWasmTrap, EngineExit, EngineStartExit, ForeignFailure, LateRejection }
interface PageEvent { reason?: unknown; error?: unknown; message?: string; }
function failureFrom(address: string, message = 'Failed to fetch dotnet.native.wasm') {
    const error = new Error(message);
    error.stack = `Error: ${error.message}\n    at load (${address}:1:1)`;
    return error;
}
// What the page hears when the engine fails and its init never settles, with the reason the player reads.
const wasmTrap = () => failureFrom('wasm://wasm/00a1b2c3:wasm-function[42]:0x1f', 'unreachable');
const lostFailures = new Map<Scenario, { event: string; failure(): PageEvent; reason: RegExp }>([
    [Scenario.UnhandledRejection, { event: 'unhandledrejection', failure: () => ({ reason: failureFrom('https://game.test/godot.js') }), reason: /Failed to fetch dotnet\.native\.wasm/ }],
    [Scenario.UncaughtError, { event: 'error', failure: () => ({ error: failureFrom('https://game.test/godot.js') }), reason: /Failed to fetch dotnet\.native\.wasm/ }],
    [Scenario.WasmTrap, { event: 'unhandledrejection', failure: () => ({ reason: wasmTrap() }), reason: /unreachable/ }],
    [Scenario.UncaughtWasmTrap, { event: 'error', failure: () => ({ error: wasmTrap() }), reason: /unreachable/ }],
    [Scenario.EngineExit, { event: 'unhandledrejection', failure: () => ({ reason: { name: 'ExitStatus', message: 'Program terminated with exit(1)', status: 1 } }),
        reason: /engine stopped: Program terminated with exit\(1\)/ }]
]);
const gameRefusal = "The element bundle is invalid: 'res://elements/Fixture/icon.svg' does not exist.";
/** How the site's answer about its build goes silent: from the start, or after its first part. */
enum Silence { Answer, Body }
/** What a deployment does to a start: this page's mark, the mark that the site then shows (null: it cannot be asked), how its answer goes silent,
 * whether this start is already the restarted one or what an earlier page left about it, whether the browser holds the files, and the reason why it fails. */
interface Deployment { mark?: string; site?: string | null; silence?: Silence; restarted?: boolean; marker?: string; fromStore?: boolean; reason?: Error; }
const restartMarker = JSON.stringify({ startedAt: 1, lastNavigation: 1, isolationReload: false, workerReload: false, workerChange: false, newBuildRestart: true });
async function boot(scenario: Scenario, { mark = 'A', site = mark, silence, restarted = false, marker = restarted ? restartMarker : undefined, fromStore = false, reason }: Deployment = {}) {
    let resolveDone!: () => void, started = 0, quitted = 0, loaded = 0, reloads = 0, failure: unknown, receivedSizes: unknown;
    const done = new Promise<void>(resolve => { resolveDone = resolve; });
    const overlay = { isConnected: true, remove() { this.isConnected = false; resolveDone(); } };
    const splash = { style: { display: '' } };
    const progress = { style: { display: '' }, value: 0, max: 0, removeAttribute() {} };
    const notice = { style: { display: '' }, value: '', get textContent() { return this.value; }, set textContent(value: string) { this.value = value; resolveDone(); } };
    // The loading text as the player reads it, one entry for each change, and what a screen reader is told.
    const shown: string[] = [], announced: string[] = [], timers: (() => void)[] = [];
    const text = { style: { display: '' } }, slow = { textContent: '' }, reload = { hidden: true };
    const stage = { value: 'Preparing your browser', get textContent() { return this.value; }, set textContent(value: string) { this.value = value; announced.push(value); } };
    const amount = { set textContent(value: string) { const line = stage.value + value; if (shown.at(-1) !== line) shown.push(line); } };
    const elements: Record<string, object> = { 'status': overlay, 'status-splash': splash, 'status-progress': progress, 'status-notice': notice,
        'status-text': text, 'status-stage': stage, 'status-amount': amount, 'status-slow': slow, 'status-reload': reload };
    const listeners = new Map<string, Set<(event: PageEvent) => void>>();
    const hears: ((event: { data: unknown }) => void)[] = [];
    const raise = (name: string, event: PageEvent) => { for (const listener of [...listeners.get(name) ?? []]) listener(event); };
    const controller = { scriptURL: scenario === Scenario.WrongController ? 'https://game.test/wrong.js' : 'https://game.test/workshop-isolation-worker.js', addEventListener() {},
        postMessage(_request: unknown, ports: { peer: { onmessage?: (event: { data: unknown }) => void } }[]) {
            queueMicrotask(() => ports[0].peer.onmessage?.({ data: { policyReady: true, takesOver: false } }));
        } };
    class Port { onmessage?: (event: { data: unknown }) => void; close() {} }
    const context = vm.createContext({
        AbortSignal: { timeout: (milliseconds: number) => { assert.ok(milliseconds <= 10_000, 'a player hardly notices the wait'); const limit = new AbortController(); setImmediate(() => limit.abort()); return limit.signal; } },
        URL, URLSearchParams, Error, Promise, performance: { timeOrigin: 1000, now: () => 1, mark() {}, measure: () => ({ duration: 1 }), getEntriesByType: () => [] },
        document: { baseURI: 'https://game.test/build-A/', getElementById: (id: string) => elements[id], querySelector: () => ({ content: mark }),
            body: { appendChild() { overlay.isConnected = true; } } },
        location: { href: 'https://game.test/', search: '', reload() { reloads++; resolveDone(); } },
        sessionStorage: { getItem: () => marker ?? null, setItem() {}, removeItem() {} },
        isSecureContext: true, crossOriginIsolated: true,
        navigator: { serviceWorker: { controller, removeEventListener() {},
            addEventListener(name: string, listener: (event: { data: unknown }) => void) { if (name === 'message') hears.push(listener); }, register: async () => ({
            scope: 'https://game.test/', update: async () => {}, installing: null, active: controller, waiting: scenario === Scenario.Waiting ? controller : null }) } },
        MessageChannel: class { port1 = new Port(); port2 = { peer: this.port1, close() {} }; },
        setTimeout: (callback: () => void) => timers.push(callback), clearTimeout() {},
        addEventListener(name: string, listener: (event: PageEvent) => void) { listeners.set(name, (listeners.get(name) ?? new Set()).add(listener)); },
        removeEventListener(name: string, listener: (event: PageEvent) => void) { listeners.get(name)?.delete(listener); },
        console: { error(value: unknown) { failure = value; }, log() {} },
        fetch: async (address: string, options?: { signal?: AbortSignal }) => {
            if (address === 'https://game.test/') {
                if (site === null) throw Error('network unavailable');
                const silent = () => new Promise<never>((_, reject) => options?.signal?.addEventListener('abort', () => reject(new Error('timed out'))));
                if (silence === Silence.Answer) return await silent();
                return { ok: true, text: async () => silence === Silence.Body ? await silent() : `<meta name="build" content="${site}">` };
            }
            if (scenario === Scenario.NetworkFailure) throw Error('network unavailable');
            return { ok: scenario !== Scenario.HttpFailure, json: async () => {
                if (scenario === Scenario.InvalidJson) throw new SyntaxError('invalid JSON');
                return scenario === Scenario.InvalidManifest ? { 'godot.wasm': -1 } : { 'godot.wasm': 100, 'godot.pck': 200 };
            } };
        },
        Engine: class {
            static getMissingFeatures() { return []; } static unload() { loaded--; }
            constructor(private readonly config: { fileSizes: unknown; onProgress(current: number, total: number): void }) { receivedSizes = config.fileSizes; loaded++; }
            requestQuit() { quitted++; }
            async init() {
                this.config.onProgress(12_100_000, 0); // before the engine knows the total
                // The isolation worker passes the two large files on, packed: 26 MB of the 53 MB that the engine counts.
                for (const [file, bytes] of [['godot.wasm', 22_000_000], ['godot.pck', 4_000_000]] as const)
                    for (const hear of hears) hear({ data: { file: 'https://game.test/build-A/' + file, bytes, fromStore } });
                for (const bytes of [12_100_000, 26_700_229, 53_400_458]) this.config.onProgress(bytes, 53_400_458);
                for (const expired of timers.splice(0)) expired(); // a very slow download: every timer of the start has run out
                if (scenario === Scenario.EngineFailure) throw reason ?? Error('engine initialization failed');
                // The engine's loader drops its own rejection: init never settles and only the page hears of the failure.
                const lost = lostFailures.get(scenario);
                if (lost) { setImmediate(() => raise(lost.event, lost.failure())); await new Promise(() => {}); }
                if (scenario === Scenario.ForeignFailure) {
                    const foreign = failureFrom('chrome-extension://wallet/inject.js');
                    raise('unhandledrejection', { reason: foreign }); raise('error', { error: foreign });
                    raise('unhandledrejection', { reason: { code: 4001, message: 'The wallet is locked.' } }); raise('unhandledrejection', { reason: undefined });
                    raise('error', { message: 'ResizeObserver loop completed with undelivered notifications.', error: null });
                }
            }
            async preloadFile() {}
            async start() {
                started++;
                // The engine's own exit is an object that is not an Error.
                if (scenario === Scenario.EngineStartExit) throw { name: 'ExitStatus', message: 'Program terminated with exit(1)', status: 1 };
                this.config.onProgress(53_400_458, 53_400_458); // the engine's last progress report does not take the screen back a stage
                api.reportStage(LoadingStage.LoadingSimulation, 34); api.reportStage(LoadingStage.StartingWorkshop);
                // The engine is running: an audio file that does not load rejects without an address and must not end the start.
                const late = new Error('Unable to load a worklet module.'); late.stack = undefined;
                if (scenario === Scenario.LateRejection) raise('unhandledrejection', { reason: late });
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
    await new Promise(resolve => setImmediate(resolve)); // the site has been asked for its build
    return { overlay, splash, progress, notice, text, slow, reload, reloads, shown, announced, started, quitted, loaded, failure, receivedSizes, raise, stop: api.stopIsolation,
        bootstrap: bootstrap.namespace as unknown as typeof import('../../CuriousContraptions.web/wwwroot/workshop-bootstrap.js') };
}
test('actual bootstrap isolates before start, renders progress and hides after qualification', async () => {
    const h = await boot(Scenario.Ready); assert.equal(h.started, 1); assert.equal(h.overlay.isConnected, false);
    assert.deepEqual(JSON.parse(JSON.stringify(h.receivedSizes)), { 'godot.wasm': 100, 'godot.pck': 200 });
    assert.equal(h.progress.value / h.progress.max, 0.5, 'half of the files has arrived'); assert.equal(h.failure, undefined);
});
test('the loading screen names each stage in order, with the real amounts, and a slow start only adds a line', async () => {
    const h = await boot(Scenario.Ready);
    assert.deepEqual(h.shown, ['Preparing your browser', 'Loading the game', 'Downloading the game: 6 of 26 MB', 'Downloading the game: 13 of 26 MB',
        'Loading the game engine', 'Unpacking the parts', 'Loading the simulation (34 files so far)', 'Starting the workshop']);
    assert.deepEqual(h.announced, ['Loading the game', 'Downloading the game', 'Loading the game engine', 'Unpacking the parts', 'Loading the simulation', 'Starting the workshop'],
        'a screen reader hears each stage once and no amounts');
    assert.match(h.slow.textContent, /few minutes.*leave this page open/);
    assert.equal(h.overlay.isConnected, false); assert.equal(h.failure, undefined);
});
// Defect: a return visit says "Downloading the game: 53 MB" although nothing travels.
test('a game that the browser holds is loaded and not downloaded', async () => {
    const h = await boot(Scenario.Ready, { fromStore: true });
    assert.deepEqual(h.shown.slice(0, 3), ['Preparing your browser', 'Loading the game', 'Loading the game engine']);
});
for (const scenario of [Scenario.Waiting, Scenario.WrongController]) test('actual bootstrap displays isolation refusal ' + scenario, async () => {
    const h = await boot(scenario); assert.equal(h.started, 0); assert.equal(h.loaded, -1); assert.equal(h.overlay.isConnected, true);
    assert.match(h.notice.value, scenario === Scenario.Waiting ? /waiting.*including this one/ : /unexpected service worker/);
});
test('engine failure retires startup and displays the cause', async () => {
    const h = await boot(Scenario.EngineFailure); assert.equal(h.started, 0); assert.equal(h.quitted, 1);
    assert.match(h.notice.value, /engine initialization failed/); assert.equal(h.overlay.isConnected, true); assert.equal(h.reload.hidden, false);
});
const newBuild = 'A new version of the game has been published: loading it';
// Defect: a player whose files have all arrived has to load the next build before the first game.
test('a game whose files have all arrived starts, although a newer build is on the site', async () => {
    const h = await boot(Scenario.Ready, { site: 'B' }); assert.equal(h.reloads, 0);
    assert.equal(h.overlay.isConnected, false); assert.equal(h.failure, undefined);
});
// Defect: an open game needs a file of a build that is gone, and stops without telling the player what helps.
for (const [name, site, offered] of [['after a new build was published says so', 'B', true], ['while its build is still published shows only its reason', 'A', false],
    ['without a connection shows only its reason', null, false]] as const)
    test(`a running game that stops ${name}, and never reloads by itself`, async () => {
        const h = await boot(Scenario.Ready, { site }); h.stop(new Error('The simulation stopped.')); await new Promise(resolve => setImmediate(resolve));
        assert.match(h.notice.value, /^The simulation stopped\./); assert.equal(/new version of the game has been published\. Reload the page/.test(h.notice.value), offered);
        assert.equal(h.reload.hidden, false); assert.equal(h.reloads, 0);
    });
test('a start that fails because of a deployment starts again with the new build and says so', async () => {
    const h = await boot(Scenario.EngineFailure, { site: 'B' }); assert.equal(h.reloads, 1);
    assert.equal(h.notice.value, newBuild); assert.equal(h.reload.hidden, true);
});
const lostFile = new TypeError('Failed to fetch');
// GitHub's edge caches can serve files of two builds side by side for some minutes.
const mixed: [string, Scenario, string, RegExp][] = [['whose files do not fit together', Scenario.EngineFailure, 'A', /\(Failed to fetch\)$/],
    ['that fails while the site changes again', Scenario.EngineFailure, 'C', /\(Failed to fetch\)$/]];
for (const [name, scenario, site, ending] of mixed)
    test(`a restarted game ${name} asks the player to reload in a minute, without a loop`, async () => {
        const h = await boot(scenario, { site, restarted: true, reason: lostFile }); assert.equal(h.reloads, 0);
        assert.match(h.notice.value, /^The game has just been updated.*Wait a minute/); assert.match(h.notice.value, ending); assert.equal(h.reload.hidden, false);
    });
// Defect: the calm sentence hides what the player can do.
const instructions = ['A waiting isolation policy requires closing all game tabs and windows, including this one, then reopening the game.',
    'Unsupported native clock: its steps are too coarse.'];
for (const instruction of instructions) for (const site of ['A', 'C'])
    test(`a restarted game shows its own reason when that is no missing file (${instruction.slice(0, 24)}, site ${site})`, async () => {
        const h = await boot(Scenario.EngineFailure, { site, restarted: true, reason: new Error(instruction) }); assert.equal(h.reloads, 0);
        assert.equal(h.notice.value, 'The game could not start.\n' + instruction);
    });
// Defect: minutes after a deployment an edge cache still serves one old file to the new page, and the player reads only "Failed to fetch".
// A build's mark is the time of publishing: 639337055511216000 is 24 December 2026, 10:39:11.121 UTC, in 0.1 microseconds since the year 1.
const markOf = (minutesAgo: number) => String(639337055511216000n + BigInt(Date.now() - minutesAgo * 60000 - Date.UTC(2026, 11, 24, 10, 39, 11, 121)) * 10000n);
test('a download that fails just after the game was published asks the player to reload in a minute', async () => {
    const h = await boot(Scenario.EngineFailure, { mark: markOf(5), reason: lostFile }); assert.equal(h.reloads, 0);
    assert.match(h.notice.value, /^The game has just been updated.*Wait a minute[^]*\(Failed to fetch\)$/); assert.equal(h.reload.hidden, false);
});
for (const [name, minutesAgo, reason] of [['a download that fails hours after the game was published', 300, lostFile],
    ['another failure just after the game was published', 5, new Error('This browser is not supported.')]] as const)
    test(name + ' shows its own reason', async () => {
        const h = await boot(Scenario.EngineFailure, { mark: markOf(minutesAgo), reason }); assert.equal(h.reloads, 0);
        assert.equal(h.notice.value, 'The game could not start.\n' + reason.message);
    });
// Defect: a start that fails on a dead connection hides its reason, or waits for the site for ever.
for (const [name, deployment] of [['never answers', { silence: Silence.Answer }], ['stops in its answer', { silence: Silence.Body }], ['cannot be reached', { site: null }]] as const)
    test(`a failed start shows its reason when the site ${name}`, async () => {
        const h = await boot(Scenario.EngineFailure, deployment); assert.equal(h.reloads, 0); assert.equal(h.notice.value, 'The game could not start.\nengine initialization failed');
    });
// Defect: the loading screen stays up for ever over the reason. Correct: it stops and the player reads the reason.
test('a game that refuses to start after the engine has started replaces the loading screen with the reason', async () => {
    const h = await boot(Scenario.GameRefusal); assert.equal(h.started, 1); assert.equal(h.quitted, 1);
    assert.equal(h.overlay.isConnected, true); assert.equal(h.notice.style.display, 'block');
    assert.equal(h.splash.style.display, 'none'); assert.equal(h.progress.style.display, 'none'); assert.equal(h.text.style.display, 'none');
    assert.match(h.notice.value, /could not start/); assert.ok(h.notice.value.includes(gameRefusal));
    assert.equal(h.failure, gameRefusal);
});

test('an engine that exits while it starts shows why it stopped', async () => {
    const h = await boot(Scenario.EngineStartExit); assert.equal(h.quitted, 1);
    assert.match(h.notice.value, /could not start\.\nThe engine stopped: Program terminated with exit\(1\)/);
});

// Defect: the engine's init never settles after a failed download, so the loading screen stays for ever.
for (const [scenario, lost] of lostFailures)
    test('a failure the engine does not pass on replaces the loading screen with the reason: ' + Scenario[scenario], async () => {
        const h = await boot(scenario); assert.equal(h.started, 0); assert.equal(h.quitted, 1);
        assert.equal(h.notice.style.display, 'block'); assert.equal(h.splash.style.display, 'none');
        assert.match(h.notice.value, /could not start/); assert.match(h.notice.value, lost.reason);
    });
for (const [name, scenario] of [['a failure in a browser extension, a stray object or a browser notice', Scenario.ForeignFailure],
    ['a rejection after the engine has loaded', Scenario.LateRejection]] as const)
    test(name + ' does not stop the start', async () => {
        const h = await boot(scenario); assert.equal(h.started, 1);
        assert.equal(h.overlay.isConnected, false); assert.equal(h.failure, undefined);
    });
test('once the game has started, an unhandled failure no longer counts as a failed start', async () => {
    const h = await boot(Scenario.Ready);
    h.raise('unhandledrejection', { reason: failureFrom('https://game.test/godot.js') });
    h.raise('error', { error: failureFrom('https://game.test/godot.js') });
    assert.equal(h.quitted, 0); assert.equal(h.overlay.isConnected, false);
});
// Defect: a start script that does not download runs nothing, so nothing replaces the loading screen.
const startScripts = ['godot.js', 'workshop-bootstrap.js'];
for (const [name, site] of [['on the same build', 'A'], ['without a connection', null]] as const) for (const source of startScripts)
    test(`a start script that cannot be loaded ${name} replaces the loading screen with the reason (${source})`, async () => {
        const h = inlineScript({ site }); await h.miss(source);
        assert.equal(h.element('status-splash').style.display, 'none'); assert.equal(h.element('status-progress').style.display, 'none');
        assert.equal(h.element('status-text').style.display, 'none');
        assert.equal(h.element('status-notice').style.display, 'block'); assert.equal(h.element('status-reload').hidden, false);
        assert.ok(h.element('status-notice').textContent.startsWith('The game could not start.\n' + source));
        assert.equal(h.errors.length, 1); assert.equal(h.reloads, 0);
    });
// Defect: the browser holds the page for ten minutes, and after a deployment that page names a folder that is gone.
test('a page of an earlier build asks for the new page once, says so and starts again', async () => {
    const h = inlineScript({ site: 'B' }); for (const source of startScripts) await h.miss(source);
    assert.deepEqual(h.asked, [{ address: 'https://game.test/', cache: 'reload' }], 'past the browser\'s store'); assert.equal(h.reloads, 1);
    assert.equal(h.element('status-stage').textContent, newBuild); assert.equal(h.errors.length, 0);
    const next = await boot(Scenario.Ready, { mark: 'B', marker: h.storage.get('workshop-start:/') });
    assert.equal(next.shown.includes(newBuild), true, 'the next page knows why it was loaded'); assert.equal(next.overlay.isConnected, false);
});
test('a page that was loaded anew and still misses its files asks the player to wait, without a loop', async () => {
    const first = inlineScript({ site: 'B' }); await first.miss('godot.js');
    const next = inlineScript({ site: 'C', storage: first.storage }); for (const source of startScripts) await next.miss(source);
    assert.equal(next.reloads, 0); assert.match(next.element('status-notice').textContent, /has just been updated.*Wait a minute, then reload the page/);
    assert.equal(next.element('status-reload').hidden, false);
    const later = inlineScript({ site: 'C', storage: next.storage }); await later.miss('godot.js'); assert.equal(later.reloads, 1, 'a later start has its restart again');
});
// Defect: scripts of two builds do not link, so no code of the game runs and nothing replaces the loading screen.
test('start scripts that do not fit together replace the loading screen with the reason', () => {
    const h = inlineScript();
    const mismatch: unknown = vm.runInContext(`new SyntaxError("no export named 'x'")`, h.context);
    h.raise({ error: mismatch, message: "no export named 'x'", filename: 'chrome-extension://wallet/inject.js' });
    assert.equal(h.element('status-notice').style.display, '', 'an extension is not the game');
    h.raise({ error: mismatch, message: "no export named 'x'", filename: 'https://game.test/workshop-bootstrap.js' });
    assert.equal(h.element('status-notice').style.display, 'block'); assert.match(h.element('status-notice').textContent, /do not fit together.*Reload the page/);
});
/** Runs the page's own inline script over scripted elements. The page is of build A, and the site shows the given build (null: it cannot be asked). */
function inlineScript({ site = 'A', storage = new Map<string, string>() }: { site?: string | null; storage?: Map<string, string> } = {}) {
    const page = readFileSync('CuriousContraptions.web/wwwroot/index.html', 'utf8');
    const elements = new Map(['status-splash', 'status-progress', 'status-text', 'status-stage', 'status-notice', 'status-reload'].map(id => [id, { style: { display: '' }, textContent: '', hidden: true }]));
    const element = (id: string) => { const found = elements.get(id); assert.ok(found, id); return found; };
    const errors: string[] = []; let raise: (event: { error: unknown; message: string; filename: string }) => void = () => {};
    const asked: { address: string; cache?: RequestCache }[] = []; let reloads = 0;
    const context = vm.createContext({ URL, document: { baseURI: 'https://game.test/build-A/', getElementById: element, querySelector: () => ({ content: 'A' }) },
        console: { error: (text: string) => errors.push(text) }, location: { href: 'https://game.test/', reload: () => { reloads++; } }, performance: { timeOrigin: 1000, now: () => 1 },
        AbortSignal: { timeout: () => undefined }, sessionStorage: { getItem: (key: string) => storage.get(key) ?? null, setItem: (key: string, value: string) => storage.set(key, value), removeItem: (key: string) => storage.delete(key) },
        fetch: async (address: string, options: RequestInit) => {
            asked.push({ address, cache: options.cache });
            if (site === null) throw new TypeError('Failed to fetch');
            return { ok: true, text: async () => `<meta name="build" content="${site}">` };
        },
        addEventListener: (_name: string, listener: typeof raise) => { raise = listener; } });
    for (const inline of page.matchAll(/<script>([^]*?)<\/script>/g)) vm.runInContext(inline[1], context);
    /** The browser reports that a start script did not arrive. */
    const miss = async (source: string) => {
        const script = [...page.matchAll(/<script\b([^>]*)>/g)].find(tag => tag[1].includes(`src="${source}"`)), handler = /onerror="([^"]*)"/.exec(script?.[1] ?? '');
        assert.ok(handler, source + ' has no failure handler');
        vm.runInContext(handler[1], context); await new Promise(resolve => setImmediate(resolve));
    };
    return { element, errors, asked, storage, context, miss, get reloads() { return reloads; }, raise: (event: Parameters<typeof raise>[0]) => raise(event) };
}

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
