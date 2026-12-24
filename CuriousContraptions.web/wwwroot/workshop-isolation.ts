// The policy handshake is structural: one bundle ships the page and its worker, and the browser re-fetches the worker script on
// every update (updateViaCache 'none'), so another deploy's changed worker installs as a waiting worker, which is refused below,
// and a controller answering in any other shape is refused by the handshake.
enum Phase { waiting, booting, qualified, failed }
// What the loading screen says is happening. A start has no time limit: a slow one is explained, and only a reported failure ends it.
export const enum LoadingStage { Preparing, PreparingWithReload, Reloaded, DownloadingGame, LoadingEngine, UnpackingParts, DownloadingSimulation, StartingWorkshop }
export type ShowStage = (stage: LoadingStage, done?: number, total?: number) => void;
const scope = new URL('./', document.baseURI);
const script = new URL('workshop-isolation-worker.js', scope);
const waitingUpdateMessage = 'A waiting isolation policy requires closing all game tabs and windows, including this one, then reopening the game.';
const markerKey = 'workshop-isolation:' + scope.pathname;
let phase = Phase.waiting, controller: ServiceWorker | undefined, startedAt = performance.timeOrigin, lastNavigation = 0;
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
function handshake(expected: ServiceWorker) {
    return new Promise<void>((resolve, reject) => {
        const channel = new MessageChannel();
        const finish = (error?: unknown) => {
            channel.port1.onmessage = null;
            channel.port1.onmessageerror = null;
            channel.port1.close(); channel.port2.close();
            pendingCleanup = undefined;
            if (error) reject(error); else resolve();
        };
        pendingCleanup = finish;
        channel.port1.onmessage = (event: MessageEvent<unknown>) => finish(
            (event.data === null || typeof event.data !== 'object' || !('policyReady' in event.data) || event.data.policyReady !== true) || navigator.serviceWorker.controller !== expected
                ? new Error('Unsupported Workshop isolation policy.') : undefined);
        channel.port1.onmessageerror = () => finish(new Error('Invalid isolation policy response.'));
        try { expected.postMessage({ policyRequest: true }, [channel.port2]); }
        catch (error) { finish(error); }
    });
}
/** The one planned reload of a start. A start that has already spent it ends with the reason. */
function reloadOnce(attempt: number[], spentReason: string) {
    if (attempt[1] !== 0) throw new Error(spentReason);
    sessionStorage.setItem(markerKey, JSON.stringify([attempt[0], 1, navigationTime()]));
    location.reload();
    return false;
}
export async function prepareIsolation(displayFailure: (error: unknown) => void, displayStage: ShowStage) {
    showFailure = displayFailure; showStage = displayStage;
    try {
        if (!globalThis.isSecureContext || !navigator.serviceWorker)
            throw new Error('Unsupported: secure service-worker isolation is required.');
        const saved = sessionStorage.getItem(markerKey);
        if (saved !== null && saved.length > 96) throw new Error('Invalid isolation startup attempt size.');
        // The startup attempt: its navigation origin, whether the isolated reload was spent, and the last navigation time.
        const attempt = saved === null ? [performance.timeOrigin, 0, performance.timeOrigin] : JSON.parse(saved);
        if (!Array.isArray(attempt) || attempt.length !== 3 ||
            !Number.isFinite(attempt[0]) || attempt[0] <= 0 || (attempt[1] !== 0 && attempt[1] !== 1) ||
            !Number.isFinite(attempt[2]) || attempt[2] < attempt[0]) throw new Error('Invalid isolation startup attempt.');
        lastNavigation = attempt[2];
        startedAt = attempt[0];
        attempt[2] = navigationTime();
        sessionStorage.setItem(markerKey, JSON.stringify(attempt));
        reportStage(attempt[1] === 1 ? LoadingStage.Reloaded : globalThis.crossOriginIsolated ? LoadingStage.Preparing : LoadingStage.PreparingWithReload);
        navigator.serviceWorker.addEventListener('controllerchange', changedController);
        const registration = await bounded(navigator.serviceWorker.register(script.href,
            { scope: scope.href, updateViaCache: 'none' }));
        if (registration.scope !== scope.href) throw new Error('Unsupported isolation registration scope.');
        if (registration.active && registration.waiting) throw new Error(waitingUpdateMessage);
        // A hard reload (Shift+Reload) loads the page without its worker. That worker is already active and claims no page
        // again, so only an ordinary reload brings it back.
        if (!navigator.serviceWorker.controller && registration.active?.state === 'activated')
            return reloadOnce(attempt, 'Unsupported: this page was loaded without its isolation worker. Reload the page in the ordinary way.');
        if (navigator.serviceWorker.controller) await bounded(registration.update());
        await bounded(waitForInstall(registration.installing));
        controller = await bounded(waitForController());
        if (controller.scriptURL !== script.href)
            throw new Error('An unexpected service worker controls this game. Close all game tabs and windows, including this one, then reopen the game.');
        if (registration.waiting) throw new Error(waitingUpdateMessage);
        await bounded(handshake(controller));
        requireStarting();
        if (registration.waiting) throw new Error(waitingUpdateMessage);
        if (!globalThis.crossOriginIsolated) return reloadOnce(attempt, 'Unsupported: the isolated reload did not establish isolation.');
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
