// The policy handshake is structural: one bundle ships the page and its worker, and the browser re-fetches the worker script on
// every update (updateViaCache 'none'). Another deploy's changed worker takes over and loads this window again, or is refused below
// while another game window is open. A controller answering in any other shape is refused by the handshake.
enum Phase { waiting, booting, qualified, failed }
// What the loading screen says is happening. A start has no time limit: a slow one is explained, and only a reported failure ends it.
export const enum LoadingStage { Preparing, PreparingWithReload, Reloaded, DownloadingGame, LoadingEngine, UnpackingParts, DownloadingSimulation, StartingWorkshop, NewBuild }
/** What the site's build mark says about this page: the same build (or no answer), a newer one that is now loading, or a newer one
 * again straight after that restart, because the site still serves files of both. */
export const enum NewBuild { None, Restarting, Arriving }
export type ShowStage = (stage: LoadingStage, done?: number, total?: number) => void;
const scope = new URL('./', document.baseURI);
const script = new URL('workshop-isolation-worker.js', scope);
const waitingUpdateMessage = 'A waiting isolation policy requires closing all game tabs and windows, including this one, then reopening the game.';
const unsupportedPolicyMessage = 'Unsupported Workshop isolation policy.';
const markerKey = 'workshop-start:' + scope.pathname;
// The start that this page belongs to, kept across its reloads. Each kind of reload can be spent once; a new start has them all.
interface StartAttempt { startedAt: number; lastNavigation: number; isolationReload: boolean; workerReload: boolean; workerChange: boolean; newBuildRestart: boolean; }
let phase = Phase.waiting, controller: ServiceWorker | undefined, startedAt = performance.timeOrigin, lastNavigation = 0, restarted = false;
let pendingCleanup: ((error?: unknown) => void) | undefined;
let showStage: ShowStage | undefined;
/** Tells the loading screen what the start is doing now. */
export const reportStage: ShowStage = (stage, done, total) => { if (phase === Phase.waiting || phase === Phase.booting) showStage?.(stage, done, total); };
/** The time since the player opened the page, including the part before the planned reload. */
export function startupMilliseconds() { return navigationTime() - startedAt; }
let showFailure: ((error: unknown) => void) | undefined, retire: ((error: unknown) => void) | undefined;
let navigationToUsableMilliseconds: number | undefined;
let resolveQualified!: () => void, rejectQualified!: (error: unknown) => void, rejectFailure!: (error: unknown) => void;
const qualification = new Promise<void>((resolve, reject) => { resolveQualified = resolve; rejectQualified = reject; });
const failure = new Promise<never>((_, reject) => { rejectFailure = reject; });
qualification.catch(() => {}); failure.catch(() => {});
function navigationTime() {
    const value = performance.timeOrigin + performance.now();
    if (!Number.isFinite(value) || value <= 0 || value < lastNavigation)
        throw new Error('Navigation clock is unavailable or reversed.');
    lastNavigation = value;
    return value;
}
export function stopIsolation(error: unknown) {
    if (phase === Phase.failed) return;
    phase = Phase.failed;
    navigator.serviceWorker?.removeEventListener('controllerchange', changedController);
    const cleanup = pendingCleanup; pendingCleanup = undefined; cleanup?.(error);
    try { sessionStorage.removeItem(markerKey); } catch { /* Preserve the original terminal cause. */ }
    rejectFailure(error); rejectQualified(error);
    const callback = retire; retire = undefined;
    // The player sees the reason even if the transport's own cleanup throws.
    try { callback?.(error); } finally { showFailure?.(error); }
}
function requireStarting() {
    if (phase === Phase.failed) throw new Error('Workshop isolation startup is retired.');
}
function changedController() {
    if (phase !== Phase.waiting && navigator.serviceWorker.controller !== controller)
        stopIsolation(new Error('Workshop isolation controller changed; reload is required.'));
}
function bounded<T>(operation: Promise<T>) { return Promise.race([operation, failure]); }
function waitForController() {
    if (navigator.serviceWorker.controller) return Promise.resolve(navigator.serviceWorker.controller!);
    return new Promise<ServiceWorker>((resolve, reject) => {
        const finish = (error?: unknown) => {
            navigator.serviceWorker.removeEventListener('controllerchange', changed);
            pendingCleanup = undefined;
            if (error) reject(error); else resolve(navigator.serviceWorker.controller!);
        };
        const changed = () => { if (navigator.serviceWorker.controller) finish(); };
        pendingCleanup = finish;
        navigator.serviceWorker.addEventListener('controllerchange', changed);
        changed();
    });
}
function waitForInstall(worker: ServiceWorker | null) {
    if (!worker || worker.state === 'installed' || worker.state === 'activated') return Promise.resolve();
    return new Promise<void>((resolve, reject) => {
        const finish = (error?: unknown) => {
            worker.removeEventListener('statechange', changed);
            pendingCleanup = undefined;
            if (error) reject(error); else resolve();
        };
        const changed = () => {
            if (worker.state === 'redundant') finish(new Error('Workshop isolation worker installation failed.'));
            else if (worker.state === 'installed' || worker.state === 'activated') finish();
        };
        pendingCleanup = finish;
        worker.addEventListener('statechange', changed);
        changed();
    });
}
function ask(worker: ServiceWorker) {
    return new Promise<object>((resolve, reject) => {
        const channel = new MessageChannel();
        const finish = (error?: unknown, answer: object = {}) => {
            channel.port1.onmessage = null;
            channel.port1.onmessageerror = null;
            channel.port1.close(); channel.port2.close();
            pendingCleanup = undefined;
            if (error) reject(error); else resolve(answer);
        };
        pendingCleanup = finish;
        channel.port1.onmessage = (event: MessageEvent<unknown>) => {
            if (event.data !== null && typeof event.data === 'object' && 'policyReady' in event.data && event.data.policyReady === true) finish(undefined, event.data);
            else finish(new Error(unsupportedPolicyMessage));
        };
        channel.port1.onmessageerror = () => finish(new Error('Invalid isolation policy response.'));
        try { worker.postMessage({ policyRequest: true }, [channel.port2]); }
        catch (error) { finish(error); }
    });
}
async function handshake(expected: ServiceWorker) {
    await ask(expected);
    if (navigator.serviceWorker.controller !== expected) throw new Error(unsupportedPolicyMessage);
}
function reached(worker: ServiceWorker, ...states: ServiceWorkerState[]) {
    return new Promise<void>(resolve => {
        const changed = () => {
            if (!states.includes(worker.state)) return;
            worker.removeEventListener('statechange', changed);
            resolve();
        };
        worker.addEventListener('statechange', changed);
        changed();
    });
}
/** A changed worker, if there is one, takes over, and this window loads itself again. While another game window is open it does not. */
async function admitChangedWorker(attempt: StartAttempt, changed: ServiceWorker | null) {
    // The site can serve two workers by turns for some minutes. A start follows one change; another waits for a later start.
    if (!changed || attempt.workerChange) return false;
    const answer = await Promise.race([ask(changed), reached(changed, 'redundant')]);
    if (!answer) return false; // a newer worker has replaced it, and the present one still serves
    if (!('takesOver' in answer) || answer.takesOver !== true) throw new Error(waitingUpdateMessage);
    reportStage(LoadingStage.NewBuild);
    await reached(changed, 'activated', 'redundant');
    reload({ ...attempt, workerChange: true });
    return true;
}
/** Held until the page closes. It tells a changed worker that this page asks it to take over and loads itself again. */
function holdPageLock() {
    return new Promise<void>((held, refused) => {
        navigator.locks.request('workshop-page:' + scope.pathname, { mode: 'shared' }, () => { held(); return new Promise<never>(() => {}); }).catch(refused);
    });
}
function reload(attempt: StartAttempt) {
    sessionStorage.setItem(markerKey, JSON.stringify({ ...attempt, lastNavigation: navigationTime() }));
    location.reload();
}
/** One of the planned reloads of a start. A start that has already spent it ends with the reason. */
function reloadOnce(attempt: StartAttempt, kind: 'isolationReload' | 'workerReload', spentReason: string) {
    if (attempt[kind]) throw new Error(spentReason);
    reload({ ...attempt, [kind]: true });
    return false;
}
function readAttempt(): StartAttempt {
    const saved = sessionStorage.getItem(markerKey);
    const fresh = { startedAt: performance.timeOrigin, lastNavigation: performance.timeOrigin, isolationReload: false, workerReload: false, workerChange: false, newBuildRestart: false };
    if (saved === null) return fresh;
    const attempt = JSON.parse(saved) as Partial<StartAttempt> | null;
    if (typeof attempt?.startedAt !== 'number' || typeof attempt.lastNavigation !== 'number' || attempt.startedAt <= 0 || attempt.lastNavigation < attempt.startedAt ||
        typeof attempt.isolationReload !== 'boolean' || typeof attempt.workerReload !== 'boolean' || typeof attempt.workerChange !== 'boolean' || typeof attempt.newBuildRestart !== 'boolean')
        throw new Error('Invalid isolation startup attempt.');
    // A planned reload opens the next page at once. An older marker is of a start that has ended: after a hard reload Chrome can still
    // give the page one that the isolated page, in another process, has removed.
    if (performance.timeOrigin - attempt.lastNavigation > 3000) return fresh;
    return attempt as StartAttempt;
}
const pageMark = () => document.querySelector<HTMLMetaElement>('meta[name="build"]')?.content;
/** Whether this start is the one that a new build restarted. */
export function restartedForNewBuild() { return restarted; }
/** Whether this page was published so recently that the site may still serve some files of the build before it. */
export function publishedRecently() {
    // The mark is the time of publishing, in 0.1 microseconds since the year 1.
    const published = Number(pageMark()) / 10000 - 62135596800000;
    return Math.abs(Date.now() - published) < 30 * 60 * 1000;
}
/** Starts again, once, with the site's build if it is no longer this page's. Without an answer nothing is claimed, and a game that has
 * loaded does not wait for one longer than five seconds. */
export async function restartForNewBuild(): Promise<NewBuild> {
    let published: string | undefined;
    try {
        const response = await fetch(scope.href, { cache: 'no-cache', signal: AbortSignal.timeout(5000) });
        if (response.ok) published = /<meta name="build" content="([^"]*)">/.exec(await response.text())?.[1];
    } catch { return NewBuild.None; } // No connection: a failed start shows its own reason, and a loaded game can be played.
    if (published === undefined || published === pageMark()) return NewBuild.None;
    if (restarted) return NewBuild.Arriving;
    reload({ startedAt, lastNavigation, isolationReload: false, workerReload: false, workerChange: false, newBuildRestart: true });
    return NewBuild.Restarting;
}
export async function prepareIsolation(displayFailure: (error: unknown) => void, displayStage: ShowStage) {
    showFailure = displayFailure; showStage = displayStage;
    try {
        const attempt = readAttempt();
        lastNavigation = attempt.lastNavigation;
        startedAt = attempt.startedAt;
        restarted = attempt.newBuildRestart;
        if (!globalThis.isSecureContext || !navigator.serviceWorker)
            throw new Error('Unsupported: secure service-worker isolation is required.');
        sessionStorage.setItem(markerKey, JSON.stringify({ ...attempt, lastNavigation: navigationTime() }));
        reportStage(restarted || attempt.workerChange ? LoadingStage.NewBuild : attempt.isolationReload || attempt.workerReload ? LoadingStage.Reloaded
            : globalThis.crossOriginIsolated ? LoadingStage.Preparing : LoadingStage.PreparingWithReload);
        navigator.serviceWorker.addEventListener('controllerchange', changedController);
        await bounded(holdPageLock());
        const registration = await bounded(navigator.serviceWorker.register(script.href,
            { scope: scope.href, updateViaCache: 'none' }));
        if (registration.scope !== scope.href) throw new Error('Unsupported isolation registration scope.');
        if (registration.active && await bounded(admitChangedWorker(attempt, registration.waiting))) return false;
        // A hard reload (Shift+Reload) loads the page without its worker. That worker is already active and claims no page
        // again, so only an ordinary reload brings it back.
        if (!navigator.serviceWorker.controller && registration.active?.state === 'activated')
            return reloadOnce(attempt, 'workerReload', 'Unsupported: this page was loaded without its isolation worker. Reload the page in the ordinary way.');
        const updating = navigator.serviceWorker.controller !== null;
        if (updating) await bounded(registration.update());
        const installing = registration.installing;
        await bounded(waitForInstall(installing));
        if (updating && await bounded(admitChangedWorker(attempt, installing ?? registration.waiting))) return false;
        controller = await bounded(waitForController());
        if (controller.scriptURL !== script.href)
            throw new Error('An unexpected service worker controls this game. Close all game tabs and windows, including this one, then reopen the game.');
        await bounded(handshake(controller));
        requireStarting();
        if (await bounded(admitChangedWorker(attempt, registration.waiting))) return false;
        if (!globalThis.crossOriginIsolated) return reloadOnce(attempt, 'isolationReload', 'Unsupported: the isolated reload did not establish isolation.');
        sessionStorage.removeItem(markerKey);
        phase = Phase.booting;
        return true;
    } catch (error) { stopIsolation(error); return false; }
}
export function requireIsolation() {
    if ((phase !== Phase.booting && phase !== Phase.qualified) || !globalThis.crossOriginIsolated ||
        navigator.serviceWorker.controller !== controller)
        throw new Error('Workshop isolation policy is unavailable or changed.');
}
export function watchIsolation(callback: (error: unknown) => void) {
    requireIsolation();
    if (retire) throw new Error('Workshop isolation already has a transport owner.');
    retire = callback;
    return () => { if (retire === callback) retire = undefined; };
}
export function isolationQualified() {
    requireIsolation();
    navigationToUsableMilliseconds ??= startupMilliseconds();
    phase = Phase.qualified;
    resolveQualified();
}
export function waitForQualification() { return qualification; }
export function isolationEvidence() {
    return { phase, isolated: globalThis.crossOriginIsolated === true,
        controlled: navigator.serviceWorker.controller === controller, scope: scope.href,
        navigationToUsableMilliseconds };
}
