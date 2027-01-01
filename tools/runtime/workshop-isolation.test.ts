// Controls exercise the shipped isolation boundary; no browser qualification claim.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';
import type * as IsolationModule from '../../CuriousContraptions.web/wwwroot/workshop-isolation.js';
import { LoadingStage } from '../../CuriousContraptions.web/wwwroot/workshop-isolation.js';
import { realmExports } from './realm-exports.js';

const startSource = readFileSync(new URL('../../CuriousContraptions.web/wwwroot/workshop-start.js', import.meta.url), 'utf8');
const source = readFileSync(new URL('../../CuriousContraptions.web/wwwroot/workshop-isolation.js', import.meta.url), 'utf8');
const isolationExports = ['FileError', 'prepareIsolation', 'requireIsolation', 'watchIsolation', 'isolationQualified', 'waitForQualification',
    'stopIsolation', 'startupMilliseconds'] as const;
type IsolationApi = Pick<typeof IsolationModule, typeof isolationExports[number]>;
interface Port { close: () => void; onmessage?: ((event: { data: unknown }) => void) | null; }
/** What a changed worker does when it is asked: it takes over and activates, takes over and is then replaced, takes over and is stopped before it
 * answers, must wait, is replaced before it answers, or answers as the worker of the previous version does. */
enum Changed { TakesOver = 0, ReplacedAfterwards = 1, StoppedAfterwards = 2, Waits = 3, Replaced = 4, PreviousVersion = 5 }
/** How the present worker goes when another tab lets the changed one take over: before it has answered this page, or just after. */
enum Leaves { Unanswered = 0, Answered = 1 }
/** A silent worker does not answer the policy question before answerLate. */
interface Options { leaves?: Leaves; silent?: boolean; isolated?: boolean; heldRegistration?: boolean; storage?: Map<string, string>; origin?: number; reply?: unknown; waiting?: Changed; installing?: Changed; published?: Changed; wrongController?: boolean; waitingOnReply?: boolean; initiallyControlled?: boolean; hardReload?: boolean; serviceWorkers?: boolean; site?: Site; refuseStorage?: boolean; }
type Site = () => { ok: boolean; page: string };
/** A service worker as the page sees it: its state, who listens for a change of it, and its end of the handshake. */
interface StandInWorker {
    scriptURL?: string; state: string;
    addEventListener: (name: string, callback: () => void) => void;
    removeEventListener: (name: string, callback: () => void) => void;
    postMessage: (message: { policyRequest?: boolean }, ports: { peer: Port }[]) => void;
}
interface ScreenElement { style: object; textContent: string; hidden: boolean; }
interface Harness {
    /** The start fails; what the player then reads, and whether the page loads itself again. */
    fail: (missingFile?: boolean) => Promise<{ reads: string; restarts: boolean }>;
    /** An error as the browser itself makes it for the page. */
    errorOfPage: (name: 'TypeError' | 'Error') => unknown;
    api: IsolationApi; timers: Map<number, () => void>; failures: Error[]; stages: LoadingStage[]; storage: Map<string, string>;
    admitRegistration: () => void; refuseRegistration: (error: unknown) => void;
    readonly reloads: number;
    prepare: () => Promise<boolean>; advance: (value: number) => void; expire: () => void;
    closeOtherTab: () => void; answerLate: () => void; changeController: () => void;
}
const page = (build: string): string => `<head>\n    <meta name="build" content="${build}">\n</head>`;
const changedWorker = (changed: Changed | undefined, alone = () => false): StandInWorker | null => {
    if (changed === undefined) return null;
    const listeners = new Set<() => void>();
    const worker: StandInWorker = { state: 'installed', addEventListener(_name: string, callback: () => void) { listeners.add(callback); },
        removeEventListener(_name: string, callback: () => void) { listeners.delete(callback); },
        postMessage(_request: unknown, ports: { peer: Port }[]) {
            // As in a browser, those who listen when an event comes hear it: a list of its own, because a callback may add or remove one.
            const become = (state: string): NodeJS.Immediate => setImmediate(() => { worker.state = state; const now = [...listeners]; for (const callback of now) callback(); });
            if (changed === Changed.Replaced) { become('redundant'); return; }
            if (changed === Changed.StoppedAfterwards) { become('activated'); return; }
            if (changed === Changed.PreviousVersion) { queueMicrotask(() => ports[0].peer.onmessage?.({ data: { policyReady: true } })); return; }
            const takesOver = changed !== Changed.Waits || alone();
            queueMicrotask(() => ports[0].peer.onmessage?.({ data: { policyReady: true, takesOver } }));
            if (takesOver) become(changed === Changed.ReplacedAfterwards ? 'redundant' : 'activated');
        } };
    return worker;
};

async function harness({ isolated = true, heldRegistration = false, storage = new Map(), origin = 100000,
    reply = { policyReady: true }, waiting, installing, published, wrongController = false, waitingOnReply = false, initiallyControlled = true, hardReload = false, serviceWorkers = true,
    site = () => ({ ok: true, page: page('A') }), refuseStorage = false, leaves, silent = false }: Options = {}): Promise<Harness> {
    const refusal = (): never => { throw new Error('Access is denied for this document.'); };
    const elements = new Map<string, ScreenElement>();
    const element = (id: string): ScreenElement => { const found = elements.get(id) ?? { style: {}, textContent: '', hidden: true }; elements.set(id, found); return found; };
    let elapsed = 0, nextTimer = 0, reloads = 0, otherTabOpen = true, answerLate = (): void => {};
    const stages: LoadingStage[] = [];
    let admitRegistration = (): void => {}, refuseRegistration: (error: unknown) => void = () => {};
    const registrationHeld = new Promise<void>((resolve, reject) => { admitRegistration = resolve; refuseRegistration = reject; });
    const registration = { scope: 'https://example.test/tim/', installing: changedWorker(installing), waiting: changedWorker(waiting, () => !otherTabOpen),
        update: () => { if (published !== undefined) registration.waiting = changedWorker(published); return Promise.resolve(); },
        active: initiallyControlled ? { state: 'activated' } : undefined };
    const timers = new Map<number, () => void>(), listeners = new Map<string, Set<() => void>>(), failures: Error[] = [];
    /** The present worker, or the one that another tab has let take over from it. */
    const servingWorker = (goes?: Leaves): StandInWorker => {
        const watching = new Set<() => void>();
        const worker: StandInWorker = { scriptURL: wrongController ? 'https://example.test/foreign.js' : 'https://example.test/tim/workshop-isolation-worker.js', state: 'activated',
            addEventListener(_name: string, callback: () => void) { watching.add(callback); }, removeEventListener(_name: string, callback: () => void) { watching.delete(callback); },
            postMessage(message, ports) { if (message.policyRequest === true) {
                queueMicrotask(() => {
                    if (silent) { answerLate = () => ports[0].peer.onmessage?.({ data: reply }); return; }
                    if (waitingOnReply) registration.waiting = changedWorker(Changed.TakesOver);
                    if (goes !== undefined) { worker.state = 'redundant'; setImmediate(() => replaceController(servingWorker())); }
                    if (goes === Leaves.Unanswered) { const now = [...watching]; for (const callback of now) callback(); }
                    else ports[0].peer.onmessage?.({ data: reply });
                });
            } } };
        return worker;
    };
    const controller = servingWorker(leaves);
    const replaceController = (next: object): void => { serviceWorker.controller = next; const now = [...listeners.get('controllerchange') ?? []]; for (const callback of now) callback(); };
    const serviceWorker = {
        controller: (initiallyControlled && !hardReload ? controller : null) as object | null,
        addEventListener(name: string, callback: () => void) { const callbacks = listeners.get(name) ?? new Set<() => void>(); callbacks.add(callback); listeners.set(name, callbacks); },
        removeEventListener(name: string, callback: () => void) { listeners.get(name)?.delete(callback); },
        register: async () => {
            if (heldRegistration) await registrationHeld;
            // An active worker claims its pages once, when it activates: never the page of a hard reload.
            if (!serviceWorker.controller && !hardReload) queueMicrotask(() => { serviceWorker.controller = controller; for (const callback of listeners.get('controllerchange') ?? []) callback(); });
            return registration;
        }
    };
    const context = vm.createContext({
        URL, Map, Promise, Error, Array, Number, Math, JSON,
        document: { baseURI: 'https://example.test/tim/build-A/', querySelector: () => ({ content: 'A' }), getElementById: element },
        navigator: { serviceWorker: serviceWorkers ? serviceWorker : undefined }, addEventListener() {},
        fetch: () => { const answer = site(); return Promise.resolve({ ok: answer.ok, text: () => Promise.resolve(answer.page) }); },
        isSecureContext: true, crossOriginIsolated: isolated,
        performance: { timeOrigin: origin, now: () => elapsed },
        sessionStorage: refuseStorage ? { getItem: refusal, setItem: refusal, removeItem: refusal } : {
            getItem: (key: string) => storage.get(key) ?? null,
            setItem: (key: string, value: string) => storage.set(key, value),
            removeItem: (key: string) => storage.delete(key)
        },
        location: { href: 'https://example.test/tim/', reload() { reloads++; } },
        MessageChannel: class {
            port1: Port; port2: Port & { peer: Port };
            constructor() {
                this.port1 = { close() {} }; this.port2 = { close() {}, peer: this.port1 };
            }
        },
        setTimeout: (callback: () => void) => { const id = ++nextTimer; timers.set(id, callback); return id; },
        clearTimeout: (id: number) => timers.delete(id)
    });
    vm.runInContext(startSource, context);
    const module = new vm.SourceTextModule(source, { context });
    await module.link(() => { throw new Error('Unexpected isolation dependency.'); });
    await module.evaluate();
    const api = realmExports<IsolationApi>(module.namespace, isolationExports);
    return {
        fail: async (missingFile = true) => {
            const before = reloads;
            await realmExports<Pick<typeof workshopStart, 'recover'>>(vm.runInContext('workshopStart', context), ['recover']).recover('It failed.', missingFile);
            return { reads: element('status-notice').textContent, restarts: reloads > before };
        },
        errorOfPage: (name: 'TypeError' | 'Error'): unknown => vm.runInContext(`new ${name}('The script did not come.')`, context),
        api, timers, failures, stages, storage, admitRegistration, refuseRegistration, get reloads() { return reloads; },
        prepare: () => api.prepareIsolation(error => { failures.push(error instanceof Error ? error : new Error(String(error))); }, stage => { stages.push(stage); }),
        advance: (value: number) => { elapsed = value; },
        // Only the timers that are set now: a callback may set another one.
        expire: () => { const due = [...timers]; for (const [id, callback] of due) { timers.delete(id); callback(); } },
        closeOtherTab: () => { otherTabOpen = false; }, answerLate: () => answerLate(),
        changeController: () => replaceController({})
    };
}

test('established isolation permits delayed runtime loading and records actual usable time', async () => {
    const h = await harness();
    assert.equal(await h.prepare(), true);
    let retired = 0; h.api.watchIsolation(() => { retired++; });
    h.advance(9000); h.expire();
    assert.doesNotThrow(() => h.api.requireIsolation());
    assert.equal(retired, 0); assert.equal(h.failures.length, 0);
    h.api.isolationQualified();
    assert.equal(h.api.startupMilliseconds(), 9000);
    await h.api.waitForQualification();
});

// Defect: a slow connection, whose downloads hold the handshake up, is refused because time has passed.
test('a handshake that takes three hours still completes with no error', async () => {
    const h = await harness({ heldRegistration: true });
    const preparing = h.prepare();
    h.advance(3 * 60 * 60 * 1000); h.expire(); h.admitRegistration();
    assert.equal(await preparing, true);
    assert.equal(h.failures.length, 0);
});

test('the loading stage and the time already spent carry across the planned reload', async () => {
    const storage = new Map();
    const first = await harness({ isolated: false, storage });
    first.advance(6900); await first.prepare(); assert.equal(first.reloads, 1);
    assert.deepEqual(first.stages, [LoadingStage.PreparingWithReload]);
    const second = await harness({ storage, origin: 107000 });
    assert.equal(await second.prepare(), true);
    assert.deepEqual(second.stages, [LoadingStage.Reloaded]);
    assert.equal(second.api.startupMilliseconds(), 7000);
    const visit = await harness({ storage, origin: 200000 });
    await visit.prepare(); assert.deepEqual(visit.stages, [LoadingStage.Preparing]);
});

test('a refused handshake reports at once', async () => {
    const h = await harness({ heldRegistration: true });
    const preparing = h.prepare();
    h.refuseRegistration(new Error('The isolation worker was refused.'));
    assert.equal(await preparing, false);
    assert.deepEqual(h.failures.map(failure => failure.message), ['The isolation worker was refused.']);
    assert.equal(h.timers.size, 0, 'nothing is left waiting');
});

// The browser's own error for a worker script that did not arrive is a TypeError; for a worker that it does not allow it is another one.
for (const [name, fileFailure] of [['TypeError', true], ['Error', false]] as const) {
    test(`an isolation worker refused with a ${name} is ${fileFailure ? '' : 'not '}a missing file`, async () => {
        const h = await harness({ heldRegistration: true }), preparing = h.prepare(); h.refuseRegistration(h.errorOfPage(name));
        assert.equal(await preparing, false); assert.equal(h.failures[0] instanceof h.api.FileError, fileFailure);
    });
}

// Defect: the player reads of a ServiceWorker and a scope, and pressing Reload never helps. Control, above: a browser that does keep site data.
test('a browser that blocks site data is told apart, and the player reads what to allow', async () => {
    const h = await harness({ heldRegistration: true, refuseStorage: true }), preparing = h.prepare(); h.refuseRegistration(h.errorOfPage('Error'));
    assert.equal(await preparing, false);
    assert.equal(h.failures[0].message, 'The game needs site data, and this browser blocks it. Allow site data for this page, then reload.');
    // Some browsers then have no service workers at all.
    const without = await harness({ serviceWorkers: false, refuseStorage: true });
    assert.equal(await without.prepare(), false);
    assert.equal(without.failures[0].message, h.failures[0].message);
});

test('the reason is shown even when the transport cleanup throws', async () => {
    const h = await harness(); assert.equal(await h.prepare(), true);
    h.api.watchIsolation(() => { throw new Error('cleanup failed'); });
    assert.throws(() => h.api.stopIsolation(new Error('The simulation stopped.')), /cleanup failed/u);
    assert.deepEqual(h.failures.map(failure => failure.message), ['The simulation stopped.']);
});

for (const qualified of [false, true]) {
    test(`controller replacement retires ${qualified ? 'qualified' : 'booting'} ownership`, async () => {
        const h = await harness(); assert.equal(await h.prepare(), true);
        let retired = 0; h.api.watchIsolation(() => { retired++; });
        if (qualified) h.api.isolationQualified();
        h.advance(9000); h.changeController();
        assert.equal(retired, 1); assert.equal(h.failures.length, 1);
        assert.throws(() => h.api.requireIsolation(), /unavailable or changed/u);
    });
}

test('at most one isolation reload remains permitted', async () => {
    const storage = new Map();
    const first = await harness({ isolated: false, storage });
    assert.equal(await first.prepare(), false); assert.equal(first.reloads, 1);
    const second = await harness({ isolated: false, storage, origin: 101000 });
    assert.equal(await second.prepare(), false); assert.equal(second.reloads, 0);
    assert.match(second.failures[0].message, /isolated reload did not establish isolation/u);
});

// Defect: a hard reload (Shift+Reload) loads the page without its worker, which never claims it, so the start waits for ever.
test('a hard reload uses the one planned reload and then starts', async () => {
    const storage = new Map();
    const hard = await harness({ hardReload: true, isolated: false, storage });
    assert.equal(await hard.prepare(), false); assert.equal(hard.reloads, 1); assert.equal(hard.failures.length, 0);
    const reloaded = await harness({ storage, origin: 101000 });
    assert.equal(await reloaded.prepare(), true); assert.equal(reloaded.reloads, 0);
});
test('a hard reload whose planned reload is spent is refused with the reason', async () => {
    const storage = new Map();
    await (await harness({ hardReload: true, isolated: false, storage })).prepare();
    const again = await harness({ hardReload: true, isolated: false, storage, origin: 101000 });
    assert.equal(await again.prepare(), false); assert.equal(again.reloads, 0);
    assert.match(again.failures[0].message, /loaded without its isolation worker.*Reload the page/u);
});
// Defect: after a hard reload Chrome gives the page the marker of its first visit, which the isolated page had removed in another process.
// The page then has no reload left, and refuses to start.
test('a marker that an earlier start left behind takes no reload from a later start', async () => {
    const storage = new Map();
    await (await harness({ initiallyControlled: false, isolated: false, storage })).prepare();
    const hard = await harness({ initiallyControlled: false, isolated: false, storage, origin: 160000 });
    assert.equal(await hard.prepare(), false); assert.equal(hard.failures.length, 0); assert.equal(hard.reloads, 1);
    const reloaded = await harness({ storage, origin: 160100 });
    assert.equal(await reloaded.prepare(), true); assert.equal(reloaded.api.startupMilliseconds(), 100);
});

// Defect: a marker of which one part is missing is believed, and the page thinks that its planned reload is spent.
test('a marker with a part missing is ignored whole', async () => {
    const storage = new Map([['workshop-start:/tim/', JSON.stringify({ startedAt: 1, lastNavigation: 99999, isolationReload: true })]]);
    const h = await harness({ isolated: false, storage });
    assert.equal(await h.prepare(), false); assert.equal(h.failures.length, 0); assert.equal(h.reloads, 1);
});

// Defect: a deployment that changes the worker tells every returning player to close all game windows, or the page waits for ever for the
// worker to load it again: the browser may stop that worker, and may refuse its navigation. So the page loads itself again.
const takingOver: [string, Options][] = [['installs while the page starts', { installing: Changed.TakesOver }], ['already waits', { waiting: Changed.TakesOver }],
    ['begins to wait during the handshake', { waitingOnReply: true }], ['is itself replaced at once', { waiting: Changed.ReplacedAfterwards }], ['waits behind a hard reload', { waiting: Changed.TakesOver, hardReload: true, isolated: false }],
    ['replaces one of the previous version that waited', { waiting: Changed.PreviousVersion, published: Changed.TakesOver }]];
for (const [name, options] of takingOver) {
    test(`a changed worker that ${name} takes over, and the page says so and loads itself again once`, async () => {
        const storage = new Map(), h = await harness({ ...options, storage }); assert.equal(await h.prepare(), false);
        assert.equal(h.stages.at(-1), LoadingStage.NewBuild); assert.equal(h.failures.length, 0); assert.equal(h.reloads, 1);
        const next = await harness({ storage, origin: 101000 }); assert.equal(await next.prepare(), true);
        assert.equal(next.stages[0], LoadingStage.NewBuild); assert.equal(next.reloads, 0);
    });
}
// Defect: while the site serves two workers by turns, every load finds a changed one and the page loads again and again.
test('a start follows one changed worker, and the next one waits for a later start', async () => {
    const storage = new Map(); let reloads = 0;
    for (let load = 0; load < 6; load++) {
        const h = await harness({ storage, installing: Changed.TakesOver, origin: 100000 + load * 1000 });
        const started = await h.prepare(); reloads += h.reloads; if (started) break;
    }
    assert.equal(reloads, 1);
    const later = await harness({ storage, waiting: Changed.TakesOver, origin: 200000 }); assert.equal(await later.prepare(), false); assert.equal(later.reloads, 1);
});
test('a changed worker that is replaced before it answers does not hold the start up', async () => {
    const h = await harness({ waiting: Changed.Replaced }); assert.equal(await h.prepare(), true); assert.equal(h.failures.length, 0);
});
// Defect: the browser stops the worker between its takeover and its answer, and the page waits for ever.
test('a changed worker that is stopped before it answers still loads the page again once', async () => {
    const storage = new Map(), h = await harness({ waiting: Changed.StoppedAfterwards, storage }); assert.equal(await h.prepare(), false);
    assert.equal(h.failures.length, 0); assert.equal(h.reloads, 1);
    const next = await harness({ storage, origin: 101000 }); assert.equal(await next.prepare(), true); assert.equal(next.reloads, 0);
});
// Defect: without a service worker the page forgets that a new build has restarted it, and two builds by turns restart it without end.
test('a browser without service workers starts again for a new build only once', async () => {
    const storage = new Map(), site: Site = () => ({ ok: true, page: page('B') });
    const first = await harness({ storage, site, serviceWorkers: false }); assert.equal(await first.prepare(), false);
    assert.equal((await first.fail()).restarts, true);
    const second = await harness({ storage, site, serviceWorkers: false, origin: 101000 }); await second.prepare();
    assert.equal((await second.fail()).restarts, false);
});
// Defect: two tabs that open just after a deployment refuse each other the changed worker, and both stop. While the site still serves the worker of
// the previous version, a start stops as well.
const held: [string, Options][] = [['waits beside another game window', { waiting: Changed.Waits }], ['installs beside another game window', { installing: Changed.Waits }],
    ['is still the one of the previous version', { installing: Changed.PreviousVersion }]];
for (const [name, options] of held) {
    test(`a page whose changed worker ${name} starts with the present one, without a reload`, async () => {
        const h = await harness(options); assert.equal(await h.prepare(), true); assert.equal(h.reloads, 0); assert.equal(h.failures.length, 0);
        assert.doesNotThrow(() => h.api.requireIsolation());
    });
}
const seconds = async (h: Harness, count: number): Promise<void> => { for (let second = 0; second <= count; second++) { await new Promise(resolve => { setImmediate(resolve); }); h.expire(); } };
// Defect: a worker from before 21 October 2026 never answers. Beside another tab the page then waits for ever without a word.
test('a page whose worker stays silent beside another tab asks the player to close that one, and goes on by itself when it is closed', async () => {
    const storage = new Map(), h = await harness({ silent: true, waiting: Changed.Waits, storage }), preparing = h.prepare();
    await seconds(h, 1); assert.equal(h.stages.at(-1), LoadingStage.Preparing, 'the worker may only be slow');
    await seconds(h, 10); assert.equal(h.stages.at(-1), LoadingStage.OtherTabs); assert.equal(h.reloads, 0);
    h.closeOtherTab(); await seconds(h, 1); assert.equal(await preparing, false); assert.equal(h.reloads, 1); assert.equal(h.failures.length, 0);
    assert.equal(await (await harness({ storage, origin: 101000 })).prepare(), true);
});
// Defect: the page has given a slow worker up, and the player closes a running game for nothing.
test('a page whose worker answers late starts with it, although the other tab stays open', async () => {
    const h = await harness({ silent: true, waiting: Changed.Waits }), preparing = h.prepare();
    await seconds(h, 10); h.answerLate(); assert.equal(await preparing, true); assert.equal(h.reloads, 0); assert.equal(h.failures.length, 0);
});
// Defect: another tab lets the changed worker take over in the middle of this start. The start then waits for ever for the worker that has gone, or
// goes on with it and stops as soon as it is replaced.
for (const [name, leaves] of [['before it answers', Leaves.Unanswered], ['just after its answer', Leaves.Answered]] as const) {
    test(`a start whose worker is replaced ${name} goes on with the new one`, async () => {
        const h = await harness({ leaves }); assert.equal(await h.prepare(), true);
        await new Promise(resolve => { setImmediate(resolve); }); // the browser has given the page the new worker by now
        assert.equal(h.failures.length, 0); assert.equal(h.reloads, 0);
        assert.doesNotThrow(() => h.api.requireIsolation());
    });
}

// Defect: a deployment during a start gives the page files of two builds.
test('a start whose build is no longer on the site starts again once and says so', async () => {
    const storage = new Map();
    const first = await harness({ storage, site: () => ({ ok: true, page: page('B') }) });
    await first.prepare(); first.advance(4000);
    assert.deepEqual(await first.fail(), { reads: 'A new version of the game has been published: loading it', restarts: true });
    const second = await harness({ storage, origin: 105000, site: () => ({ ok: true, page: page('C') }) });
    assert.equal(await second.prepare(), true); assert.deepEqual(second.stages, [LoadingStage.NewBuild]);
    assert.equal(second.api.startupMilliseconds(), 5000);
    const stillChanging = await second.fail(); assert.equal(stillChanging.restarts, false, 'the site still changes: no loop'); assert.match(stillChanging.reads, /Wait a minute/u);
    const later = await harness({ storage, origin: 200000, site: () => ({ ok: true, page: page('D') }) });
    await later.prepare(); assert.equal((await later.fail()).restarts, true, 'a later start has its restart again');
});
const noNews: [string, Site][] = [['the same build', () => ({ ok: true, page: page('A') })], ['a page without a mark', () => ({ ok: true, page: '<html>' })],
    ['an error', () => ({ ok: false, page: page('B') })], ['no connection', () => { throw new Error('offline'); }]];
for (const [name, site] of noNews) {
    test(`a site that gives ${name} is no reason to start again`, async () => {
        const h = await harness({ site }); await h.prepare();
        assert.deepEqual(await h.fail(), { reads: 'The game could not start.\nIt failed.', restarts: false });
    });
}
// Defect: a browser that refuses the page its storage would load it again and again, or leave the loading screen up without a reason.
test('a page that has to load itself again and may not remember it leaves the reload to the player', async () => {
    const h = await harness({ isolated: false, refuseStorage: true }); assert.equal(await h.prepare(), false); assert.equal(h.reloads, 0);
    assert.match(h.failures[0].message, /storage is refused or full\. Reload the page/u);
});
test('a page that needs no reload starts without storage', async () => {
    const h = await harness({ refuseStorage: true }); assert.equal(await h.prepare(), true); assert.equal(h.failures.length, 0);
});
test('the isolation reload, the hard-reload repair and the new-build restart each have their own single use', async () => {
    const storage = new Map(), site: Site = () => ({ ok: true, page: page('B') });
    const hard = await harness({ storage, hardReload: true, isolated: false }); await hard.prepare(); assert.equal(hard.reloads, 1);
    const unisolated = await harness({ storage, isolated: false, origin: 101000 }); await unisolated.prepare(); assert.equal(unisolated.reloads, 1);
    const old = await harness({ storage, origin: 102000, site }); assert.equal(await old.prepare(), true);
    assert.equal((await old.fail()).restarts, true);
    const fresh = await harness({ storage, origin: 103000, isolated: false, site }); await fresh.prepare(); assert.equal(fresh.reloads, 1);
    const last = await harness({ storage, origin: 104000, site }); assert.equal(await last.prepare(), true);
    assert.equal((await last.fail()).restarts, false);
});

test('manual navigation after slow runtime loading starts a fresh isolation attempt', async () => {
    const storage = new Map();
    const first = await harness({ storage });
    assert.equal(await first.prepare(), true);
    first.advance(9000);
    assert.equal(storage.size, 0, 'completed handshake marker is retired before runtime loading');
    const next = await harness({ storage, origin: 110000 });
    assert.equal(await next.prepare(), true);
    assert.equal(next.failures.length, 0);
    assert.equal(next.reloads, 0);
});

// Story 9A.1 (F.10): the handshake carries no policy number. A controller answering in another shape is refused.
test('a controller answering the handshake in another shape (the retired numbered reply) is refused', async () => {
    const h = await harness({ reply: { policyVersion: 1 } });
    assert.equal(await h.prepare(), false);
    assert.match(h.failures[0].message, /Unsupported Workshop isolation policy/u);
});

test('unexpected controller identifies ownership without claiming an update is waiting', async () => {
 const h = await harness({ wrongController: true }); assert.equal(await h.prepare(), false);
 assert.match(h.failures[0].message, /unexpected service worker/u); assert.doesNotMatch(h.failures[0].message, /waiting/u);
});

test('first uncontrolled navigation claims the policy and spends one isolated reload', async () => {
    const h = await harness({ initiallyControlled: false, isolated: false });
    assert.equal(await h.prepare(), false); assert.equal(h.reloads, 1); assert.equal(h.failures.length, 0);
});
