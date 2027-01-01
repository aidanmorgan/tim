import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';
import type * as BootstrapModule from '../../CuriousContraptions.web/wwwroot/workshop-bootstrap.js';
import type * as IsolationModule from '../../CuriousContraptions.web/wwwroot/workshop-isolation.js';
import { LoadingStage } from '../../CuriousContraptions.web/wwwroot/workshop-isolation.js';
import { realmExports } from './realm-exports.js';

type Isolation = Pick<typeof IsolationModule, 'FileError' | 'isolationQualified' | 'reportStage' | 'stopIsolation'>;
type Bootstrap = Pick<typeof BootstrapModule, 'BootstrapError' | 'BootstrapFailureReason'>;
const isolationSource = readFileSync('CuriousContraptions.web/wwwroot/workshop-isolation.js', 'utf8');
const bootstrapSource = readFileSync('CuriousContraptions.web/wwwroot/workshop-bootstrap.js', 'utf8');
const startSource = readFileSync('CuriousContraptions.web/wwwroot/workshop-start.js', 'utf8');
enum Scenario { Ready = 0, Waiting = 1, WrongController = 2, EngineFailure = 3, HttpFailure = 4, NetworkFailure = 5, InvalidJson = 6, InvalidManifest = 7, GameRefusal = 8,
    UnhandledRejection = 9, UncaughtError = 10, WasmTrap = 11, UncaughtWasmTrap = 12, EngineExit = 13, EngineStartExit = 14, ForeignFailure = 15, LateRejection = 16, PackFailure = 17, SimulationFailure = 18, BrokenEngineScript = 19, MissingEngineScript = 20, UnreadableEngineScript = 21, UnfitGameFile = 22 }
interface PageEvent { reason?: unknown; error?: unknown; message?: string; filename?: string; }
function failureFrom(address: string, message = 'Failed to fetch dotnet.native.wasm'): Error {
    const error = new Error(message);
    error.stack = `Error: ${error.message}\n    at load (${address}:1:1)`;
    return error;
}
// What the page hears when the engine fails and its init never settles, with the reason the player reads.
const wasmTrap = (): WebAssembly.RuntimeError => new WebAssembly.RuntimeError('unreachable');
const lostFailures = new Map<Scenario, { event: string; failure: () => PageEvent; reason: RegExp }>([
    [Scenario.UnhandledRejection, { event: 'unhandledrejection', failure: () => ({ reason: failureFrom('https://game.test/godot.js') }), reason: /Failed to fetch dotnet\.native\.wasm/u }],
    [Scenario.UncaughtError, { event: 'error', failure: () => ({ error: failureFrom('https://game.test/godot.js') }), reason: /Failed to fetch dotnet\.native\.wasm/u }],
    [Scenario.WasmTrap, { event: 'unhandledrejection', failure: () => ({ reason: wasmTrap() }), reason: /unreachable/u }],
    [Scenario.UncaughtWasmTrap, { event: 'error', failure: () => ({ error: wasmTrap() }), reason: /unreachable/u }],
    [Scenario.EngineExit, { event: 'unhandledrejection', failure: () => ({ reason: { name: 'ExitStatus', message: 'Program terminated with exit(1)', status: 1 } }),
        reason: /engine stopped: Program terminated with exit\(1\)/u }]
]);
const unfit = (file: string): PageEvent => ({ error: new SyntaxError('Unexpected end of input'), message: 'Unexpected end of input', filename: `https://game.test/${file}` });
const gameRefusal = "The element bundle is invalid: 'res://elements/Fixture/icon.svg' does not exist.";
/** Where the site's answer about its build stops until the test lets it go on: before its start, or after its first part. */
enum Silence { Answer = 0, Body = 1 }
/** What the isolation worker says of the two large files, and how far the engine then counts, in unpacked bytes. When late, godot.wasm answers only
 * after every timer of the start has run out. A worker of the previous version says nothing of the files (untold). Another tab may hold the same
 * download: it finishes when the timers have run out, or goes on. The simulation then loads its number of files. In a slow start the player may have to
 * close other tabs first (closeTabs). */
interface Files { wasm: Arrival; pck: Arrival; counted: number[]; late?: boolean; untold?: boolean; otherTab?: OtherTab; simulation?: number; closeTabs?: boolean; }
enum OtherTab { Finishes = 0, GoesOn = 1 }
interface Arrival { bytes: number | null; fromStore: boolean; }
const unpacked = { 'godot.wasm': 40_000_000, 'godot.pck': 13_400_458 }, allUnpacked = 53_400_458;
const travelling: Files = { wasm: { bytes: 22_000_000, fromStore: false }, pck: { bytes: 4_000_000, fromStore: false }, counted: [12_100_000, 26_700_229, allUnpacked] };
const stored: Files = { ...travelling, wasm: { bytes: 22_000_000, fromStore: true }, pck: { bytes: 4_000_000, fromStore: true } };
/** What a deployment does to a start: this page's mark, the mark that the site then shows (null: it cannot be asked), where its answer goes silent,
 * whether this start is already the restarted one or what an earlier page left about it, how the files arrive, whether the browser refuses the game
 * its storage, and the reason why the start fails. */
interface Deployment { mark?: string; site?: string | null; silence?: Silence; restarted?: boolean; marker?: string; files?: Files; refuseStorage?: boolean; reason?: Error; }
/** What the page gives the engine. */
interface EngineConfig { fileSizes: unknown; onProgress: (current: number, total: number) => void; }
/** The engine's own exit, in the engine's own language: it throws an object that is not an Error. */
const engineExit = "throw { name: 'ExitStatus', message: 'Program terminated with exit(1)', status: 1 }";
const refusal = (): never => { throw new Error('Access is denied for this document.'); };
const settled = (): Promise<unknown> => new Promise(resolve => { setImmediate(resolve); });
const restartMarker = JSON.stringify({ startedAt: 1, lastNavigation: 1, isolationReload: false, workerReload: false, workerChange: false, newBuildRestart: true });
interface Shown { style: { display: string }; }
/** The page when its start has ended: what stands on it, what the player has read, and what the page did with the engine. */
interface Page {
    overlay: { isConnected: boolean }; splash: Shown; text: Shown; notice: Shown & { value: string }; progress: Shown & { value: number; max: number };
    slow: { readonly textContent: string }; reload: { hidden: boolean }; explained: string[]; shown: string[]; announced: string[];
    holdsDownload: boolean; saidWhenOtherTabFinished: string; saidBesideClosing: string | undefined;
    readonly reloads: number; started: number; quitted: number; loaded: number; failure: unknown; receivedSizes: unknown;
    letSiteAnswer: () => void; raise: (name: string, event: PageEvent) => void; stop: Isolation['stopIsolation']; bootstrap: Bootstrap;
}
async function boot(scenario: Scenario, { mark = 'A', site = mark, silence, restarted = false, marker = restarted ? restartMarker : undefined, files = travelling, refuseStorage = false, reason }: Deployment = {}): Promise<Page> {
    let letSiteAnswer!: () => void; const siteAnswers = new Promise<void>(resolve => { letSiteAnswer = resolve; });
    let letOtherTabFinish!: () => void; const otherTabFinishes = new Promise<void>(resolve => { letOtherTabFinish = resolve; });
    let holdsDownload = false, saidWhenOtherTabFinished = '', saidBesideClosing: string | undefined;
    let resolveDone!: () => void, started = 0, quitted = 0, loaded = 0, reloads = 0, failure: unknown, receivedSizes: unknown;
    const done = new Promise<void>(resolve => { resolveDone = resolve; });
    const overlay = { isConnected: true, remove() { this.isConnected = false; resolveDone(); } };
    const splash = { style: { display: '' } };
    const progress = { style: { display: '' }, value: 0, max: 0, removeAttribute() {} };
    const notice = { style: { display: '' }, value: '', get textContent() { return this.value; }, set textContent(value: string) { this.value = value; resolveDone(); } };
    // The loading text as the player reads it, one entry for each change, and what a screen reader is told.
    const shown: string[] = [], announced: string[] = [], timers: (() => void)[] = [];
    const text = { style: { display: '' } }, explained: string[] = [], reload = { hidden: true };
    // The lines below the stage, one entry for each change.
    const slow = { value: '', get textContent() { return this.value; }, set textContent(value: string) { this.value = value; explained.push(value); } };
    const stage = { value: 'Preparing your browser', get textContent() { return this.value; }, set textContent(value: string) { this.value = value; announced.push(value); } };
    const amount = { value: '', get textContent() { return this.value; }, set textContent(value: string) { this.value = value; const line = stage.value + value; if (shown.at(-1) !== line) shown.push(line); } };
    const elements: Record<string, object> = { 'status': overlay, 'status-splash': splash, 'status-progress': progress, 'status-notice': notice,
        'status-text': text, 'status-stage': stage, 'status-amount': amount, 'status-slow': slow, 'status-reload': reload };
    const listeners = new Map<string, Set<(event: PageEvent) => void>>();
    const hears: ((event: { data: unknown }) => void)[] = [];
    // A list of its own: a listener may add or remove one while the event is told.
    const raise = (name: string, event: PageEvent): void => { const now = [...listeners.get(name) ?? []]; for (const listener of now) listener(event); };
    const controller = { scriptURL: scenario === Scenario.WrongController ? 'https://game.test/wrong.js' : 'https://game.test/workshop-isolation-worker.js', addEventListener() {},
        postMessage(_request: unknown, ports: { peer: { onmessage?: (event: { data: unknown }) => void } }[]) {
            queueMicrotask(() => ports[0].peer.onmessage?.({ data: { policyReady: true, takesOver: false } }));
        } };
    class Port { onmessage?: (event: { data: unknown }) => void; close(): void {} }
    const context = vm.createContext({
        URL, URLSearchParams, Error, RangeError, SyntaxError, Promise, WebAssembly, performance: { timeOrigin: 1000, now: () => 1, mark() {}, measure: () => ({ duration: 1 }), getEntriesByType: () => [] },
        document: { baseURI: 'https://game.test/build-A/', getElementById: (id: string) => elements[id], querySelector: (selector: string) => selector === 'progress' ? progress : { content: mark },
            body: { append() { overlay.isConnected = true; } } },
        location: { href: 'https://game.test/', search: '', reload() { reloads++; resolveDone(); } },
        sessionStorage: refuseStorage ? { getItem: refusal, setItem: refusal, removeItem: refusal } : { getItem: () => marker ?? null, setItem() {}, removeItem() {} },
        isSecureContext: true, crossOriginIsolated: true,
        navigator: { locks: { async request(_name: string, granted: () => Promise<void>) {
            if (files.otherTab !== undefined) await otherTabFinishes;
            holdsDownload = true; await granted(); holdsDownload = false;
        } }, serviceWorker: { controller, removeEventListener() {},
            addEventListener(name: string, listener: (event: { data: unknown }) => void) { if (name === 'message') hears.push(listener); }, register: () => Promise.resolve({
            scope: 'https://game.test/', update: () => Promise.resolve(), installing: null, active: controller, waiting: scenario === Scenario.Waiting ? controller : null }) } },
        MessageChannel: class { port1 = new Port(); port2 = { peer: this.port1, close() {} }; },
        setTimeout: (callback: () => void) => timers.push(callback), clearTimeout() {},
        addEventListener(name: string, listener: (event: PageEvent) => void) { listeners.set(name, (listeners.get(name) ?? new Set()).add(listener)); },
        removeEventListener(name: string, listener: (event: PageEvent) => void) { listeners.get(name)?.delete(listener); },
        console: { error(value: unknown) { failure = value; }, log() {} },
        fetch: async (address: string) => {
            if (address === 'https://game.test/') {
                if (site === null) throw new Error('network unavailable');
                if (silence === Silence.Answer) await siteAnswers;
                return { ok: true, text: async () => { if (silence === Silence.Body) await siteAnswers; return `<meta name="build" content="${site}">`; } };
            }
            if (scenario === Scenario.NetworkFailure) throw new Error('network unavailable');
            return { ok: scenario !== Scenario.HttpFailure, json: () => scenario === Scenario.InvalidJson ? Promise.reject(new SyntaxError('invalid JSON'))
                : Promise.resolve(scenario === Scenario.InvalidManifest ? { 'godot.wasm': -1 } : unpacked) };
        },
        Engine: class {
            static getMissingFeatures(): never[] { if (scenario === Scenario.BrokenEngineScript) throw new TypeError('The engine script is not complete.'); return []; } static unload(): void { loaded--; }
            private readonly config: EngineConfig;
            constructor(config: EngineConfig) { this.config = config; receivedSizes = config.fileSizes; loaded++; }
            requestQuit(): void { quitted++; }
            async init(): Promise<void> {
                this.config.onProgress(12_100_000, 0); // before the engine knows the total
                await settled();
                const everyTimerRunsOut = (): void => { for (const expired of timers.splice(0)) expired(); };
                if (files.closeTabs) { everyTimerRunsOut(); api.reportStage(LoadingStage.OtherTabs); saidBesideClosing = slow.value; }
                // The isolation worker passes the two large files on, packed; the engine counts them unpacked.
                for (const [file, arrival] of [['godot.pck', files.pck], ['godot.wasm', files.wasm]] as const) {
                    if (files.late && file === 'godot.wasm') {
                        everyTimerRunsOut();
                        if (files.otherTab === OtherTab.Finishes) { letOtherTabFinish(); await settled(); saidWhenOtherTabFinished = slow.value; }
                    }
                    if (!files.untold) for (const hear of hears) hear({ data: { file: `https://game.test/build-A/${file}`, ...arrival } });
                }
                for (const bytes of files.counted) { this.config.onProgress(bytes, allUnpacked); await settled(); }
                everyTimerRunsOut(); // a very slow download
                if (scenario === Scenario.EngineFailure) throw reason ?? new Error('engine initialization failed');
                if (scenario === Scenario.UnfitGameFile) { raise('error', unfit('build-A/game.js')); await new Promise(() => {}); }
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
            preloadFile(): Promise<void> { return scenario === Scenario.PackFailure ? Promise.reject(reason ?? new Error('godot.pck failed')) : Promise.resolve(); }
            start(): Promise<void> {
                started++;
                if (scenario === Scenario.EngineStartExit) vm.runInContext(engineExit, context);
                this.config.onProgress(53_400_458, 53_400_458); // the engine's last progress report does not take the screen back a stage
                api.reportStage(LoadingStage.LoadingSimulation, files.simulation ?? 34);
                api.reportStage(LoadingStage.StartingWorkshop);
                // The engine is running: an audio file that does not load rejects without an address and must not end the start.
                const late = new Error('Unable to load a worklet module.'); late.stack = undefined;
                if (scenario === Scenario.LateRejection) raise('unhandledrejection', { reason: late });
                // The engine starts, and only then does the game itself refuse: nothing will ever qualify the start.
                if (scenario === Scenario.GameRefusal) setImmediate(() => api.stopIsolation(reason ?? gameRefusal));
                else if (scenario === Scenario.SimulationFailure) setImmediate(() => api.stopIsolation(new api.FileError('The simulation could not load. Its file broke off.')));
                else api.isolationQualified();
                return Promise.resolve();
            }
        }
    });
    vm.runInContext(startSource, context);
    const isolation = new vm.SourceTextModule(isolationSource, { context });
    await isolation.link(() => { throw new Error('unexpected dependency'); }); await isolation.evaluate();
    const api = realmExports<Isolation>(isolation.namespace, ['FileError', 'isolationQualified', 'reportStage', 'stopIsolation']);
    const bootstrap = new vm.SourceTextModule(bootstrapSource, { context });
    await bootstrap.link(() => isolation);
    // The browser runs the start script's answer to a broken godot.js first, and then the bootstrap, which finds no engine.
    if (scenario === Scenario.MissingEngineScript) vm.runInContext("delete globalThis.Engine; workshopStart.missing('godot.js')", context);
    if (scenario === Scenario.UnreadableEngineScript) { vm.runInContext('delete globalThis.Engine', context); raise('error', unfit('godot.js')); }
    await bootstrap.evaluate(); await done;
    await new Promise(resolve => { setImmediate(resolve); }); // the site has been asked for its build
    return { overlay, splash, progress, notice, text, slow, explained, holdsDownload, saidWhenOtherTabFinished, saidBesideClosing, reload, get reloads() { return reloads; }, letSiteAnswer, shown, announced, started, quitted, loaded, failure, receivedSizes, raise, stop: api.stopIsolation,
        bootstrap: realmExports<Bootstrap>(bootstrap.namespace, ['BootstrapError', 'BootstrapFailureReason']) };
}
test('actual bootstrap isolates before start, renders progress and hides after qualification', async () => {
    const h = await boot(Scenario.Ready); assert.equal(h.started, 1); assert.equal(h.overlay.isConnected, false);
    assert.deepEqual(structuredClone(h.receivedSizes), unpacked);
    assert.equal(h.progress.value / h.progress.max, 0.5, 'half of the files has arrived'); assert.equal(h.failure, undefined);
});
test('the loading screen names each stage in order, with the real amounts, and a slow start only adds a line', async () => {
    const h = await boot(Scenario.Ready);
    assert.deepEqual(h.shown, ['Preparing your browser', 'Loading the game', 'Downloading the game: 6 of 26 MB', 'Downloading the game: 13 of 26 MB',
        'Loading the game engine', 'Unpacking the parts', 'Getting the simulation ready (34 files so far)', 'Starting the workshop']);
    assert.deepEqual(h.announced, ['Loading the game', 'Downloading the game', 'Loading the game engine', 'Unpacking the parts', 'Getting the simulation ready', 'Starting the workshop'],
        'a screen reader hears each stage once and no amounts');
    assert.ok(h.explained.some(words => /few minutes.*leave this page open/u.test(words)));
    // Defect: the player leaves the tab, and the browser stops the engine until the tab is in front again.
    assert.match(h.slow.textContent, /few minutes.*only while you look at this tab/u); assert.doesNotMatch(h.slow.textContent, /leave this page/u);
    assert.equal(h.overlay.isConnected, false); assert.equal(h.failure, undefined);
});
// Defect: while only the player can help, the page says that a slow connection takes a few minutes and that it can stay open.
test('a page that needs the other tabs closed says so in plain words, and nothing else', async () => {
    const h = await boot(Scenario.Ready, { files: { ...travelling, closeTabs: true } });
    assert.ok(h.shown.some(words => words.startsWith('Close the other tabs of this game'))); assert.equal(h.saidBesideClosing, '');
});
// Defect: "1 files so far".
test('one file of the simulation is one file', async () => {
    assert.ok((await boot(Scenario.Ready, { files: { ...travelling, simulation: 1 } })).shown.includes('Getting the simulation ready (1 file so far)'));
});
// Defect: a return visit says "Downloading the game: 53 MB" although nothing travels.
test('a game that the browser holds is loaded and not downloaded', async () => {
    const h = await boot(Scenario.Ready, { files: stored });
    assert.deepEqual(h.shown.slice(0, 3), ['Preparing your browser', 'Loading the game', 'Loading the game engine']);
});
/** What the loading screen says between the first stage and the engine's own. */
const downloading = async (deployment: Deployment): Promise<string[]> => { const { shown } = await boot(Scenario.Ready, deployment); return shown.slice(1, shown.indexOf('Loading the game engine')); };
// Defect: the engine's file, which the browser holds, counts as downloaded bytes of the other one, so the number runs ahead.
test('only the file that travels is counted when the browser holds the other', async () => {
    const files = { ...travelling, wasm: stored.wasm, counted: [20_000_000, 46_700_229, allUnpacked] };
    assert.deepEqual(await downloading({ files }), ['Loading the game', 'Downloading the game', 'Downloading the game: 2 of 4 MB']);
});
// Defect: a site that does not name the length of the large file is counted as sending none of it: "1 of 1 MB" while 5 MB more travel.
test('a file of unknown length leaves the amounts out', async () => {
    assert.deepEqual(await downloading({ files: { ...travelling, wasm: { bytes: null, fromStore: false } } }), ['Loading the game', 'Downloading the game']);
});
// The browser keeps a second tab waiting until the first one has downloaded the file.
// Defect: the second tab counts bytes that do not travel to it, or stands still without a word.
const waits = 'opening in another tab. This tab waits for that download';
test('while another tab downloads a large file, the page says so without counting its bytes, and stops when the file answers', async () => {
    const h = await boot(Scenario.Ready, { files: { ...stored, late: true, otherTab: OtherTab.GoesOn } }); assert.equal(h.started, 1);
    assert.equal(h.shown.some(words => words.startsWith('Downloading')), false);
    assert.ok(h.explained.some(words => words.includes(waits)));
    assert.equal(h.slow.textContent.includes('another tab'), false); assert.match(h.slow.textContent, /few minutes/u, 'the other line stays');
});
// Defect: the page goes on naming a tab that has finished or was closed, because its worker, one of the previous version, tells nothing of the files.
test('a page stops speaking of another tab when that tab no longer downloads', async () => {
    const h = await boot(Scenario.Ready, { files: { ...stored, late: true, untold: true, otherTab: OtherTab.Finishes } });
    assert.ok(h.explained.some(words => words.includes(waits))); assert.match(h.saidWhenOtherTabFinished, /^This can take a few minutes/u);
});
// Defect: the page speaks of another tab although the site is only slow to answer.
for (const late of [false, true]) {
    test(`a page alone says nothing about another tab when its files answer ${late ? 'late' : 'in time'}`, async () => {
        assert.equal((await boot(Scenario.Ready, { files: { ...travelling, late } })).explained.some(words => words.includes('another tab')), false);
    });
}
// Defect: a tab that has failed, and stands open with its reason, lets every later tab say that it waits for that one's download.
for (const [name, scenario] of [['has started', Scenario.Ready], ['has failed', Scenario.EngineFailure], ['has failed without word from the loader', Scenario.UnhandledRejection]] as const) {
    test(`a page whose game ${name} no longer holds the download`, async () => { assert.equal((await boot(scenario)).holdsDownload, false); });
}
test('actual bootstrap displays the isolation refusal', async () => {
    const h = await boot(Scenario.WrongController); assert.equal(h.started, 0); assert.equal(h.loaded, -1); assert.equal(h.overlay.isConnected, true);
    assert.match(h.notice.value, /unexpected service worker/u);
});
// Defect: the second tab after a deployment, and with it the first, stops and asks the player to close every tab.
test('a game whose changed isolation worker waits beside another tab starts', async () => {
    const h = await boot(Scenario.Waiting); assert.equal(h.started, 1); assert.equal(h.overlay.isConnected, false); assert.equal(h.failure, undefined);
});
test('engine failure retires startup and displays the cause', async () => {
    const h = await boot(Scenario.EngineFailure); assert.equal(h.started, 0); assert.equal(h.quitted, 1);
    assert.match(h.notice.value, /engine initialization failed/u); assert.equal(h.overlay.isConnected, true); assert.equal(h.reload.hidden, false);
});
const newBuild = 'A new version of the game has been published: loading it';
// Defect: a player whose files have all arrived has to load the next build before the first game.
test('a game whose files have all arrived starts, although a newer build is on the site', async () => {
    const h = await boot(Scenario.Ready, { site: 'B' }); assert.equal(h.reloads, 0);
    assert.equal(h.overlay.isConnected, false); assert.equal(h.failure, undefined);
});
// Defect: an open game needs a file of a build that is gone, and stops without telling the player what helps.
for (const [name, site, offered] of [['after a new build was published says so', 'B', true], ['while its build is still published shows only its reason', 'A', false],
    ['without a connection shows only its reason', null, false]] as const) {
    test(`a running game that stops ${name}, and never reloads by itself`, async () => {
        const h = await boot(Scenario.Ready, { site }); h.stop(new Error('The simulation stopped.')); await new Promise(resolve => { setImmediate(resolve); });
        assert.match(h.notice.value, /^The simulation stopped\./u); assert.equal(h.notice.value.includes('new version of the game has been published. Reload the page'), offered);
        assert.equal(h.reload.hidden, false); assert.equal(h.reloads, 0);
    });
}
test('a start that fails because of a deployment starts again with the new build and says so', async () => {
    const h = await boot(Scenario.EngineFailure, { site: 'B' }); assert.equal(h.reloads, 1);
    assert.equal(h.notice.value, newBuild); assert.equal(h.reload.hidden, true);
});
const lostFile = new TypeError('Failed to fetch');
// GitHub's edge caches can serve files of two builds side by side for some minutes.
const mixed: [string, Scenario, string, RegExp][] = [['whose files do not fit together', Scenario.EngineFailure, 'A', /\(Failed to fetch\)$/u],
    ['that fails while the site changes again', Scenario.EngineFailure, 'C', /\(Failed to fetch\)$/u]];
for (const [name, scenario, site, ending] of mixed) {
    test(`a restarted game ${name} asks the player to reload in a minute, without a loop`, async () => {
        const h = await boot(scenario, { site, restarted: true, reason: lostFile }); assert.equal(h.reloads, 0);
        assert.match(h.notice.value, /^The game has just been updated.*Wait a minute/u); assert.match(h.notice.value, ending); assert.equal(h.reload.hidden, false);
    });
}
// Defect: the calm sentence hides what the player can do.
const instructions = ['An unexpected service worker controls this game. Close all game tabs and windows, including this one, then reopen the game.',
    'Unsupported: secure service-worker isolation is required.'];
for (const instruction of instructions) {
    for (const site of ['A', 'C']) {
        test(`a restarted game shows its own reason when that is no missing file (${instruction.slice(0, 24)}, site ${site})`, async () => {
            const h = await boot(Scenario.GameRefusal, { site, restarted: true, reason: new Error(instruction) }); assert.equal(h.reloads, 0);
            assert.equal(h.notice.value, `The game could not start.\n${instruction}`);
        });
    }
}
// Defect: minutes after a deployment an edge cache still serves one old file to the new page, and the player reads only "Failed to fetch".
// A build's mark is the time of publishing: 639337055511216000 is 24 December 2026, 10:39:11.121 UTC, in 0.1 microseconds since the year 1.
const markOf = (minutesAgo: number): string => String(639337055511216000n + BigInt(Date.now() - minutesAgo * 60000 - Date.UTC(2026, 11, 24, 10, 39, 11, 121)) * 10000n);
test('a download that fails just after the game was published asks the player to reload in a minute', async () => {
    const h = await boot(Scenario.EngineFailure, { mark: markOf(5), reason: lostFile }); assert.equal(h.reloads, 0);
    assert.match(h.notice.value, /^The game has just been updated.*Wait a minute[^]*\(Failed to fetch\)$/u); assert.equal(h.reload.hidden, false);
});
// Defect: the site's own cache serves a page whose build is long gone, and the player is told only to check the connection.
const bothCauses = /new version of the game may be on its way[^]*Wait a minute, then reload the page[^]*check the connection/u;
test('a download that fails hours after the game was published shows its reason and what can help', async () => {
    const h = await boot(Scenario.EngineFailure, { mark: markOf(300), reason: lostFile }); assert.equal(h.reloads, 0);
    assert.ok(h.notice.value.startsWith('The game could not start.\nFailed to fetch')); assert.match(h.notice.value, bothCauses);
});
test('another failure just after the game was published shows its own reason', async () => {
    const h = await boot(Scenario.GameRefusal, { mark: markOf(5), reason: new Error('This browser is not supported.') }); assert.equal(h.reloads, 0);
    assert.equal(h.notice.value, 'The game could not start.\nThis browser is not supported.');
});
// Defect: the advice hangs on the words of one browser, so a missing list of files, a file that breaks off, or another browser gets none.
const lostFiles: [string, Scenario, Error | undefined, RegExp][] = [
    ['the list of files', Scenario.HttpFailure, undefined, /manifest is unavailable/u], ['the list of files, without a connection', Scenario.NetworkFailure, undefined, /manifest is unavailable/u],
    ['godot.wasm', Scenario.EngineFailure, new Error("Failed loading file 'godot.wasm'"), /godot\.wasm/u], ['godot.wasm, cut in the middle', Scenario.EngineFailure, new TypeError('network error'), /network error/u],
    ['godot.wasm, in the words of another browser', Scenario.EngineFailure, new TypeError('Die Datei kam nicht an'), /kam nicht an/u],
    ['a file of .NET, whose failure only the page hears', Scenario.UnhandledRejection, undefined, /dotnet\.native\.wasm/u],
    ['godot.pck', Scenario.PackFailure, new TypeError('Load failed'), /Load failed/u], ['a file of the simulation', Scenario.SimulationFailure, undefined, /simulation could not load/u]];
for (const [file, scenario, reason, words] of lostFiles) {
    test(`an old page that cannot get ${file} shows the reason and names both causes`, async () => {
        const h = await boot(scenario, { mark: markOf(300), reason }); assert.equal(h.reloads, 0); assert.equal(h.reload.hidden, false);
        assert.match(h.notice.value, /^The game could not start\./u); assert.match(h.notice.value, words); assert.match(h.notice.value, bothCauses);
    });
}
// Defect: all files are there, the browser refuses the memory for the game, and the player is told to wait for a new version and check the connection.
for (const [age, minutes] of [['an old page', 300], ['a page published just now', 5]] as const) {
    test(`${age} on a device without enough memory says so and what helps`, async () => {
        const h = await boot(Scenario.EngineFailure, { mark: markOf(minutes), reason: new RangeError('Cannot allocate Wasm memory for new instance') });
        assert.equal(h.reloads, 0); assert.equal(h.reload.hidden, false);
        assert.match(h.notice.value, /^The game could not start\.\n[^]*not have enough free memory[^]*Close other tabs or programs, then reload the page/u);
        assert.equal(/new version|just been updated|connection/u.test(h.notice.value), false);
    });
    test(`${age} whose engine stops while it is prepared shows only that reason`, async () => {
        const h = await boot(Scenario.EngineFailure, { mark: markOf(minutes), reason: wasmTrap() });
        assert.equal(h.notice.value, 'The game could not start.\nunreachable'); assert.equal(h.reload.hidden, false);
    });
}
const failedStart = 'The game could not start.\nengine initialization failed';
test('a failed start shows its reason when the site cannot be reached', async () => {
    const h = await boot(Scenario.EngineFailure, { site: null }); assert.equal(h.reloads, 0); assert.ok(h.notice.value.startsWith(failedStart));
});
// Defect: a start that fails on a slow connection hides its reason, or gives up on the site's answer after some seconds and never loads the new build.
for (const [name, silence] of [['has not answered', Silence.Answer], ['stops in its answer', Silence.Body]] as const) {
    test(`while the site ${name}, a failed start shows its reason, what it waits for and the button`, async () => {
        const h = await boot(Scenario.EngineFailure, { silence, site: 'B' }); assert.equal(h.reloads, 0);
        assert.ok(h.notice.value.startsWith(failedStart)); assert.match(h.notice.value, /Asking the site/u); assert.equal(h.reload.hidden, false);
        h.letSiteAnswer(); await settled(); assert.equal(h.reloads, 1); assert.equal(h.notice.value, newBuild);
    });
}
test('a failed start whose build the site still shows, after a long silence, keeps its reason', async () => {
    const h = await boot(Scenario.EngineFailure, { silence: Silence.Answer }); h.letSiteAnswer(); await settled();
    assert.equal(h.reloads, 0); assert.ok(h.notice.value.startsWith(failedStart)); assert.equal(h.reload.hidden, false);
    assert.equal(h.notice.value.includes('Asking the site'), false);
});
// Defect: without its storage the page cannot know that it has already started again, so it must leave the reload to the player.
test('a failed start that may not remember its restart offers the new build and does not reload by itself', async () => {
    const h = await boot(Scenario.EngineFailure, { site: 'B', refuseStorage: true }); assert.equal(h.reloads, 0);
    assert.match(h.notice.value, /new version of the game has been published\. Reload the page/u); assert.equal(h.reload.hidden, false);
});
// Defect: the loading screen stays up for ever over the reason. Correct: it stops and the player reads the reason.
test('a game that refuses to start after the engine has started replaces the loading screen with the reason', async () => {
    const h = await boot(Scenario.GameRefusal); assert.equal(h.started, 1); assert.equal(h.quitted, 1);
    assert.equal(h.overlay.isConnected, true); assert.equal(h.notice.style.display, 'block');
    assert.equal(h.splash.style.display, 'none'); assert.equal(h.progress.style.display, 'none'); assert.equal(h.text.style.display, 'none');
    assert.match(h.notice.value, /could not start/u); assert.ok(h.notice.value.includes(gameRefusal));
    assert.equal(h.failure, gameRefusal);
});

// Defect: the page's own start ends with an error before it listens for failures, nobody hears of it, and the loading screen stays for ever.
test('a start that breaks before the engine is asked for replaces the loading screen with the reason', async () => {
    const h = await boot(Scenario.BrokenEngineScript); assert.equal(h.started, 0); assert.equal(h.reloads, 0);
    assert.equal(h.notice.value, 'The game could not start.\nThe engine script is not complete.');
    assert.equal(h.notice.style.display, 'block'); assert.equal(h.splash.style.display, 'none'); assert.equal(h.reload.hidden, false);
});

// Defect: the page's first script names the broken file and the advice, and the bootstrap then writes "Engine is not defined" over it.
for (const [scenario, notice] of [
    [Scenario.MissingEngineScript, /^The game could not start\.\ngodot\.js could not be loaded\.\n.*Wait a minute, then reload the page/u],
    [Scenario.UnreadableEngineScript, /^The game could not start\.\nIts files do not fit together: Unexpected end of input\. Reload the page\.$/u],
    [Scenario.UnfitGameFile, /^The game could not start\.\nIts files do not fit together: Unexpected end of input\. Reload the page\.$/u]] as const) {
    test(`the first failure of a start stays on the page (${Scenario[scenario]})`, async () => {
        const h = await boot(scenario);
        assert.match(h.notice.value, notice); assert.equal(h.reload.hidden, false); assert.equal(h.splash.style.display, 'none'); assert.equal(h.started, 0);
    });
}

test('an engine that exits while it starts shows why it stopped', async () => {
    const h = await boot(Scenario.EngineStartExit); assert.equal(h.quitted, 1);
    assert.match(h.notice.value, /could not start\.\nThe engine stopped: Program terminated with exit\(1\)/u);
});

// Defect: the engine's init never settles after a failed download, so the loading screen stays for ever.
for (const [scenario, lost] of lostFailures) {
    test(`a failure the engine does not pass on replaces the loading screen with the reason: ${Scenario[scenario]}`, async () => {
        const h = await boot(scenario); assert.equal(h.started, 0); assert.equal(h.quitted, 1);
        assert.equal(h.notice.style.display, 'block'); assert.equal(h.splash.style.display, 'none');
        assert.match(h.notice.value, /could not start/u); assert.match(h.notice.value, lost.reason);
        // The engine's loader loads files. A program that has itself stopped, or an error that nobody caught, is no missing file.
        assert.equal(bothCauses.test(h.notice.value), scenario === Scenario.UnhandledRejection);
    });
}
for (const [name, scenario] of [['a failure in a browser extension, a stray object or a browser notice', Scenario.ForeignFailure],
    ['a rejection after the engine has loaded', Scenario.LateRejection]] as const) {
    test(`${name} does not stop the start`, async () => {
        const h = await boot(scenario); assert.equal(h.started, 1);
        assert.equal(h.overlay.isConnected, false); assert.equal(h.failure, undefined);
    });
}
test('once the game has started, an unhandled failure no longer counts as a failed start', async () => {
    const h = await boot(Scenario.Ready);
    h.raise('unhandledrejection', { reason: failureFrom('https://game.test/godot.js') });
    h.raise('error', { error: failureFrom('https://game.test/godot.js') });
    assert.equal(h.quitted, 0); assert.equal(h.overlay.isConnected, false);
});
// Defect: a start script that does not download runs nothing, so nothing replaces the loading screen.
const startScripts = ['godot.js', 'workshop-bootstrap.js'];
/** What a browser refuses the page of its storage: all of it, or only writing, when the storage is full. */
enum Refused { Everything = 0, Writing = 1 }
for (const [name, site] of [['on the same build', 'A'], ['without a connection', null]] as const) {
    for (const source of startScripts) {
        test(`a start script that cannot be loaded ${name} replaces the loading screen with the reason (${source})`, async () => {
            const h = inlineScript({ site }); await h.miss(source);
            assert.equal(h.element('status-splash').style.display, 'none'); assert.equal(h.element('status-progress').style.display, 'none');
            assert.equal(h.element('status-text').style.display, 'none');
            assert.equal(h.element('status-notice').style.display, 'block'); assert.equal(h.element('status-reload').hidden, false);
            assert.ok(h.element('status-notice').textContent.startsWith(`The game could not start.\n${source}`));
            assert.equal(h.errors.length, 1); assert.equal(h.reloads, 0);
        });
    }
}
// Defect: the browser holds the page for ten minutes, and after a deployment that page names a folder that is gone.
test('a page of an earlier build asks for the new page once, says so and starts again', async () => {
    const h = inlineScript({ site: 'B' }); for (const source of startScripts) await h.miss(source);
    assert.deepEqual(h.asked, [{ address: 'https://game.test/', cache: 'reload' }], 'past the browser\'s store'); assert.equal(h.reloads, 1);
    assert.equal(h.element('status-notice').textContent, newBuild); assert.equal(h.element('status-reload').hidden, true);
    const next = await boot(Scenario.Ready, { mark: 'B', marker: h.storage.get('workshop-start:/') });
    assert.equal(next.shown.includes(newBuild), true, 'the next page knows why it was loaded'); assert.equal(next.overlay.isConnected, false);
});
test('a page that was loaded anew and still misses its files asks the player to wait, without a loop', async () => {
    const first = inlineScript({ site: 'B' }); await first.miss('godot.js');
    const next = inlineScript({ site: 'C', storage: first.storage }); for (const source of startScripts) await next.miss(source);
    assert.equal(next.reloads, 0); assert.match(next.element('status-notice').textContent, /has just been updated.*Wait a minute, then reload the page/u);
    assert.equal(next.element('status-reload').hidden, false);
    const later = inlineScript({ site: 'C', storage: next.storage }); await later.miss('godot.js'); assert.equal(later.reloads, 1, 'a later start has its restart again');
});
// Defect: the browser refuses the page its storage, or the storage is full; the page fails while it reads or writes its marker, and the loading screen stays.
for (const refused of [Refused.Everything, Refused.Writing]) {
    test(`a page that may not remember its restart offers the new build and does not reload by itself (${Refused[refused]})`, async () => {
        const h = inlineScript({ site: 'B', refused }); await h.miss('godot.js'); assert.equal(h.reloads, 0);
        assert.match(h.element('status-notice').textContent, /new version of the game has been published\. Reload the page/u); assert.equal(h.element('status-reload').hidden, false);
    });
}
// Defect: a slow site is taken for a broken connection after some seconds, and the player reads the wrong advice.
test('a page whose start script is missing says what it waits for, and goes on when the site answers', async () => {
    let answer!: () => void; const h = inlineScript({ site: 'B', until: new Promise(resolve => { answer = resolve; }) }); await h.miss('godot.js');
    assert.match(h.element('status-notice').textContent, /^The game could not start\.\ngodot\.js could not be loaded[^]*Asking the site/u); assert.equal(h.element('status-reload').hidden, false);
    assert.equal(h.reloads, 0); answer(); await settled(); assert.equal(h.reloads, 1);
});
// Defect: just after a deployment one server lacks the new folder, and the player is told to check the connection.
test('a new page whose folder has not arrived yet asks the player to wait a minute', async () => {
    const h = inlineScript({ mark: markOf(5) }); await h.miss('godot.js'); assert.equal(h.reloads, 0);
    assert.match(h.element('status-notice').textContent, /^The game has just been updated.*Wait a minute, then reload the page.*check the connection/u); assert.equal(h.element('status-reload').hidden, false);
});
for (const refused of [undefined, Refused.Everything]) {
    test(`an old page that the site still serves although its folder is gone names both causes (${refused === undefined ? 'storage allowed' : 'storage refused'})`, async () => {
        const h = inlineScript({ mark: markOf(300), refused }); await h.miss('godot.js'); assert.equal(h.reloads, 0);
        assert.ok(h.element('status-notice').textContent.startsWith('The game could not start.\ngodot.js')); assert.match(h.element('status-notice').textContent, bothCauses);
        assert.equal(h.element('status-reload').hidden, false);
    });
}
// Defect: scripts of two builds do not link, so no code of the game runs and nothing replaces the loading screen.
test('start scripts that do not fit together replace the loading screen with the reason', async () => {
    const h = inlineScript();
    const mismatch: unknown = vm.runInContext(`new SyntaxError("no export named 'x'")`, h.context);
    h.raise({ error: mismatch, message: "no export named 'x'", filename: 'chrome-extension://wallet/inject.js' });
    assert.equal(h.element('status-notice').style.display, '', 'an extension is not the game');
    h.raise({ error: mismatch, message: "no export named 'x'", filename: 'https://game.test/workshop-bootstrap.js' }); await settled();
    assert.equal(h.element('status-notice').style.display, 'block'); assert.match(h.element('status-notice').textContent, /do not fit together.*Reload the page/u);
});
interface OldPage { mark?: string; site?: string | null; until?: Promise<void>; storage?: Map<string, string>; refused?: Refused; }
interface PageElement extends Shown { textContent: string; hidden: boolean; }
interface ScriptEvent { error: unknown; message: string; filename: string; }
interface Asked { address: string; cache?: RequestCache; }
interface InlineScript {
    element: (id: string) => PageElement; errors: string[]; asked: Asked[]; storage: Map<string, string>; context: vm.Context;
    /** The browser reports that a start script did not arrive. */
    miss: (source: string) => Promise<void>;
    readonly reloads: number; raise: (event: ScriptEvent) => void;
}
/** Runs the page's own first script over scripted elements: a page with this mark, on a site that shows the given build (null: it cannot be asked)
 * and answers at the given time, in a browser that refuses the page some of its storage. */
function inlineScript({ mark = 'A', site = mark, until, storage = new Map<string, string>(), refused }: OldPage = {}): InlineScript {
    const page = readFileSync('CuriousContraptions.web/wwwroot/index.html', 'utf8');
    const elements = new Map(['status-splash', 'status-progress', 'status-text', 'status-stage', 'status-notice', 'status-reload'].map(id => [id, { style: { display: '' }, textContent: '', hidden: true }]));
    const element = (id: string): PageElement => { const found = elements.get(id); assert.ok(found, id); return found; };
    const errors: string[] = []; let raise: (event: ScriptEvent) => void = () => {};
    const asked: Asked[] = []; let reloads = 0;
    const context = vm.createContext({ URL, document: { baseURI: 'https://game.test/build-A/', getElementById: element, querySelector: () => ({ content: mark }) },
        console: { error: (text: string) => errors.push(text) }, location: { href: 'https://game.test/', reload: () => { reloads++; } }, performance: { timeOrigin: 1000, now: () => 1 },
        sessionStorage: refused === Refused.Everything ? { getItem: refusal, setItem: refusal, removeItem: refusal }
            : { getItem: (key: string) => storage.get(key) ?? null, setItem: refused === Refused.Writing ? refusal : (key: string, value: string) => storage.set(key, value), removeItem: (key: string) => storage.delete(key) },
        fetch: async (address: string, options: RequestInit) => {
            asked.push({ address, cache: options.cache }); await until;
            if (site === null) throw new TypeError('Failed to fetch');
            return { ok: true, text: () => Promise.resolve(`<meta name="build" content="${site}">`) };
        },
        addEventListener: (_name: string, listener: typeof raise) => { raise = listener; } });
    vm.runInContext(startSource, context);
    const miss = async (source: string): Promise<void> => {
        const script = page.match(/<script\b[^>]*>/gu)?.find(tag => tag.includes(`src="${source}"`)), handler = /onerror="(?<code>[^"]*)"/u.exec(script ?? '')?.groups?.code;
        assert.ok(handler !== undefined, `${source} has no failure handler`);
        vm.runInContext(handler, context); await new Promise(resolve => { setImmediate(resolve); });
    };
    return { element, errors, asked, storage, context, miss, get reloads() { return reloads; }, raise: (event: ScriptEvent) => raise(event) };
}

for (const scenario of [Scenario.HttpFailure, Scenario.NetworkFailure, Scenario.InvalidJson, Scenario.InvalidManifest]) {
    test(`manifest refusal stops startup with typed visible cause ${scenario}`, async () => {
        const h = await boot(scenario);
        assert.equal(h.started, 0); assert.equal(h.receivedSizes, undefined);
        assert.ok(h.failure instanceof h.bootstrap.BootstrapError);
        assert.equal(h.failure.reason, scenario === Scenario.HttpFailure || scenario === Scenario.NetworkFailure
            ? h.bootstrap.BootstrapFailureReason.ManifestUnavailable : h.bootstrap.BootstrapFailureReason.ManifestInvalid);
        assert.match(h.notice.value, /StartupFailed: download manifest is (?:unavailable|invalid)/u);
        assert.equal(h.overlay.isConnected, true);
    });
}
