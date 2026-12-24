// Controls exercise the shipped isolation boundary; no browser qualification claim.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';
import { LoadingStage, NewBuild } from '../../CuriousContraptions.web/wwwroot/workshop-isolation.js';

const source = readFileSync(new URL('../../CuriousContraptions.web/wwwroot/workshop-isolation.js', import.meta.url), 'utf8');
type IsolationApi = typeof import('../../CuriousContraptions.web/wwwroot/workshop-isolation.js');
interface Port { close(): void; onmessage?: ((event: { data: unknown }) => void) | null; }
/** What a changed worker answers: that it takes over and loads the window again, or that it must wait. */
enum Changed { TakesOver, Waits }
interface Options { isolated?: boolean; heldRegistration?: boolean; storage?: Map<string, string>; origin?: number; reply?: unknown; waiting?: Changed; installing?: Changed; wrongController?: boolean; waitingOnReply?: boolean; initiallyControlled?: boolean; hardReload?: boolean; site?: () => { ok: boolean; page: string }; }
const page = (build: string) => `<head>\n    <meta name="build" content="${build}">\n</head>`;
const changedWorker = (changed: Changed | undefined) => changed === undefined ? null : { state: 'installed',
    postMessage(_request: unknown, ports: { peer: Port }[]) { queueMicrotask(() => ports[0].peer.onmessage?.({ data: { policyReady: true, takesOver: changed === Changed.TakesOver } })); } };

async function harness({ isolated = true, heldRegistration = false, storage = new Map(), origin = 100000,
    reply = { policyReady: true }, waiting = undefined, installing = undefined, wrongController = false, waitingOnReply = false, initiallyControlled = true, hardReload = false,
    site = () => ({ ok: true, page: page('A') }) }: Options = {}) {
    let elapsed = 0, nextTimer = 0, reloads = 0;
    const stages: LoadingStage[] = [];
    let admitRegistration = () => {}, refuseRegistration: (error: Error) => void = () => {};
    const registrationHeld = new Promise<void>((resolve, reject) => { admitRegistration = resolve; refuseRegistration = reject; });
    const registration = { scope: 'https://example.test/tim/', update: async () => {}, installing: changedWorker(installing), waiting: changedWorker(waiting),
        active: initiallyControlled ? { state: 'activated' } : undefined };
    const timers = new Map<number, () => void>(), listeners = new Map<string, Set<() => void>>(), failures: Error[] = [];
    const controller = {
        scriptURL: wrongController ? 'https://example.test/foreign.js' : 'https://example.test/tim/workshop-isolation-worker.js',
        postMessage(message: { policyRequest?: boolean }, ports: { peer: Port }[]) { if (message?.policyRequest === true) queueMicrotask(() => { if (waitingOnReply) registration.waiting = changedWorker(Changed.TakesOver); ports[0].peer.onmessage?.({ data: reply }); }); }
    };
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
        document: { baseURI: 'https://example.test/tim/', querySelector: () => ({ content: 'A' }) },
        navigator: { serviceWorker, locks: { request: () => {} } },
        fetch: async () => { const answer = site(); return { ok: answer.ok, text: async () => answer.page }; },
        isSecureContext: true, crossOriginIsolated: isolated,
        performance: { timeOrigin: origin, now: () => elapsed },
        sessionStorage: {
            getItem: (key: string) => storage.get(key) ?? null,
            setItem: (key: string, value: string) => storage.set(key, value),
            removeItem: (key: string) => storage.delete(key)
        },
        location: { reload() { reloads++; } },
        MessageChannel: class {
            port1: Port; port2: Port & { peer: Port };
            constructor() {
                this.port1 = { close() {} }; this.port2 = { close() {}, peer: this.port1 };
            }
        },
        setTimeout: (callback: () => void) => { const id = ++nextTimer; timers.set(id, callback); return id; },
        clearTimeout: (id: number) => timers.delete(id)
    });
    const module = new vm.SourceTextModule(source, { context });
    await module.link(() => { throw new Error('Unexpected isolation dependency.'); });
    await module.evaluate();
    const api = module.namespace as unknown as IsolationApi;
    return {
        api, timers, failures, stages, storage, admitRegistration, refuseRegistration, get reloads() { return reloads; },
        prepare: () => api.prepareIsolation(error => failures.push(error instanceof Error ? error : new Error(String(error))), stage => stages.push(stage)),
        advance: (value: number) => { elapsed = value; },
        expire: () => { for (const callback of [...timers.values()]) callback(); },
        changeController: () => { serviceWorker.controller = {}; for (const callback of listeners.get('controllerchange') ?? []) callback(); }
    };
}

test('established isolation permits delayed runtime loading and records actual usable time', async () => {
    const h = await harness();
    assert.equal(await h.prepare(), true);
    let retired = 0; h.api.watchIsolation(() => retired++);
    h.advance(9000); h.expire();
    assert.doesNotThrow(() => h.api.requireIsolation());
    assert.equal(retired, 0); assert.equal(h.failures.length, 0);
    h.api.isolationQualified();
    assert.equal(h.api.isolationEvidence().navigationToUsableMilliseconds, 9000);
    assert.equal(h.api.isolationEvidence().phase, 2);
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
    await first.prepare(); assert.equal(first.reloads, 1);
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

test('the reason is shown even when the transport cleanup throws', async () => {
    const h = await harness(); assert.equal(await h.prepare(), true);
    h.api.watchIsolation(() => { throw new Error('cleanup failed'); });
    assert.throws(() => h.api.stopIsolation(new Error('The simulation stopped.')), /cleanup failed/);
    assert.deepEqual(h.failures.map(failure => failure.message), ['The simulation stopped.']);
});

for (const qualified of [false, true]) {
    test('controller replacement retires ' + (qualified ? 'qualified' : 'booting') + ' ownership', async () => {
        const h = await harness(); assert.equal(await h.prepare(), true);
        let retired = 0; h.api.watchIsolation(() => retired++);
        if (qualified) h.api.isolationQualified();
        h.advance(9000); h.changeController();
        assert.equal(retired, 1); assert.equal(h.failures.length, 1);
        assert.throws(() => h.api.requireIsolation(), /unavailable or changed/);
    });
}

test('at most one isolation reload remains permitted', async () => {
    const storage = new Map();
    const first = await harness({ isolated: false, storage });
    assert.equal(await first.prepare(), false); assert.equal(first.reloads, 1);
    const second = await harness({ isolated: false, storage, origin: 101000 });
    assert.equal(await second.prepare(), false); assert.equal(second.reloads, 0);
    assert.match(second.failures[0].message, /isolated reload did not establish isolation/);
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
    assert.match(again.failures[0].message, /loaded without its isolation worker.*Reload the page/);
});
const settled = () => new Promise(resolve => setImmediate(resolve));

// Defect: a deployment that changes the worker tells every returning player to close all game windows, or leaves the page on old files.
const takingOver: [string, Options][] = [['installs while the page starts', { installing: Changed.TakesOver }], ['already waits', { waiting: Changed.TakesOver }],
    ['begins to wait during the handshake', { waitingOnReply: true }], ['waits behind a hard reload', { waiting: Changed.TakesOver, hardReload: true, isolated: false }]];
for (const [name, options] of takingOver)
    test(`a changed worker that ${name} takes over, and the page says that a new version loads`, async () => {
        const h = await harness(options); let ended = false;
        void h.prepare().then(() => { ended = true; }); await settled();
        assert.equal(h.stages.at(-1), LoadingStage.NewBuild);
        assert.equal(ended, false, 'the page waits for the worker to load it again'); assert.equal(h.failures.length, 0); assert.equal(h.reloads, 0);
    });
const held: [string, Options][] = [['waits', { waiting: Changed.Waits }], ['installs', { installing: Changed.Waits }]];
for (const [name, options] of held)
    test(`a changed worker that ${name} beside another game window is refused with the reason`, async () => {
        const h = await harness(options); assert.equal(await h.prepare(), false); assert.equal(h.reloads, 0);
        assert.match(h.failures[0].message, /requires closing all game tabs/);
    });

// Defect: a deployment during a start gives the page files of two builds.
test('a start whose build is no longer on the site starts again once and says so', async () => {
    const storage = new Map();
    const first = await harness({ storage, site: () => ({ ok: true, page: page('B') }) });
    await first.prepare(); first.advance(4000);
    assert.equal(await first.api.restartForNewBuild(), NewBuild.Restarting); assert.equal(first.reloads, 1);
    const second = await harness({ storage, origin: 105000, site: () => ({ ok: true, page: page('C') }) });
    assert.equal(await second.prepare(), true); assert.deepEqual(second.stages, [LoadingStage.NewBuild]);
    assert.equal(second.api.startupMilliseconds(), 5000); assert.equal(second.api.restartedForNewBuild(), true);
    assert.equal(await second.api.restartForNewBuild(), NewBuild.Arriving, 'the site still changes: no loop'); assert.equal(second.reloads, 0);
    const later = await harness({ storage, origin: 200000, site: () => ({ ok: true, page: page('D') }) });
    await later.prepare(); assert.equal(await later.api.restartForNewBuild(), NewBuild.Restarting, 'a later start has its restart again');
});
const noNews: [string, () => { ok: boolean; page: string }][] = [['the same build', () => ({ ok: true, page: page('A') })], ['a page without a mark', () => ({ ok: true, page: '<html>' })],
    ['an error', () => ({ ok: false, page: page('B') })], ['no answer', () => { throw new Error('offline'); }]];
for (const [name, site] of noNews)
    test(`a site that gives ${name} is no reason to start again`, async () => {
        const h = await harness({ site }); await h.prepare();
        assert.equal(await h.api.restartForNewBuild(), NewBuild.None); assert.equal(h.reloads, 0);
    });
test('the isolation reload, the hard-reload repair and the new-build restart each have their own single use', async () => {
    const storage = new Map(), site = () => ({ ok: true, page: page('B') });
    const hard = await harness({ storage, hardReload: true, isolated: false }); await hard.prepare(); assert.equal(hard.reloads, 1);
    const unisolated = await harness({ storage, isolated: false, origin: 101000 }); await unisolated.prepare(); assert.equal(unisolated.reloads, 1);
    const old = await harness({ storage, origin: 102000, site }); assert.equal(await old.prepare(), true);
    assert.equal(await old.api.restartForNewBuild(), NewBuild.Restarting);
    const fresh = await harness({ storage, origin: 103000, isolated: false, site }); await fresh.prepare(); assert.equal(fresh.reloads, 1);
    const last = await harness({ storage, origin: 104000, site }); assert.equal(await last.prepare(), true);
    assert.equal(await last.api.restartForNewBuild(), NewBuild.Arriving);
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
    assert.match(h.failures[0].message, /Unsupported Workshop isolation policy/);
});

test('unexpected controller identifies ownership without claiming an update is waiting', async () => {
 const h = await harness({ wrongController: true }); assert.equal(await h.prepare(), false);
 assert.match(h.failures[0].message, /unexpected service worker/); assert.doesNotMatch(h.failures[0].message, /waiting/);
});

test('first uncontrolled navigation claims the policy and spends one isolated reload', async () => {
    const h = await harness({ initiallyControlled: false, isolated: false });
    assert.equal(await h.prepare(), false); assert.equal(h.reloads, 1); assert.equal(h.failures.length, 0);
});
