// The policy handshake is structural: every worker that answers it serves the files of any build, and the browser re-fetches the worker script on
// every update (updateViaCache 'none'). Another deploy's changed worker takes over when this page asks it, and the page loads itself again; beside
// another game window it goes on waiting, and the page starts with the present one. A controller answering in any other shape is refused.
enum Phase { waiting = 0, booting = 1, qualified = 2, failed = 3 }
// What the loading screen says is happening. A start has no time limit: a slow one is explained, and only a reported failure ends it.
export const enum LoadingStage { Preparing = 0, PreparingWithReload = 1, Reloaded = 2, LoadingGame = 3, DownloadingGame = 4, LoadingEngine = 5, UnpackingParts = 6, LoadingSimulation = 7, StartingWorkshop = 8, FetchingMachine = 9, NewBuild = 10, OtherTabs = 11 }
export type ShowStage = (stage: LoadingStage, done?: number, total?: number) => void;
/** A file of the game did not arrive, or does not fit the others. Raised where the file is loaded: every browser words it differently, so nobody
 * can tell it from the text later. */
export class FileError extends Error {
    constructor(message: string, cause?: unknown) { super(message, { cause }); this.name = 'FileError'; }
}
/** The browser refused the game the memory that it needs. */
export class MemoryError extends Error {
    constructor(cause?: unknown) {
        super('This device does not have enough free memory for the game. Close other tabs or programs, then reload the page.', { cause });
        this.name = 'MemoryError';
    }
}
// The page and its worker lie beside the folders of the builds; document.baseURI names this build's own folder.
const scope = new URL('./', location.href);
const script = new URL('./workshop-isolation-worker.js', scope);
// Information only: nothing stops when this many seconds have passed without an answer.
const SILENT_SECONDS = 5;
const unsupportedPolicyMessage = 'Unsupported Workshop isolation policy.';
let phase = Phase.waiting, controller: ServiceWorker | undefined, lastNavigation = workshopStart.attempt.lastNavigation;
let pendingCleanup: ((error?: unknown) => void) | undefined;
let showStage: ShowStage | undefined;
/** Tells the loading screen what the start is doing now. */
export const reportStage: ShowStage = (stage, done, total) => { if (phase === Phase.waiting || phase === Phase.booting) showStage?.(stage, done, total); };
/** The game waits for what the browser has kept. Without a loading screen the game says it itself. */
export function fetchingMachine(): void { reportStage(LoadingStage.FetchingMachine); }
/** The time since the player opened the page, including the part before the planned reload. */
export function startupMilliseconds(): number { return navigationTime() - workshopStart.attempt.startedAt; }
let showFailure: ((error: unknown) => void) | undefined, retire: ((error: unknown) => void) | undefined;
let qualify = (): void => {}, refuse: (error: unknown) => void = () => {};
const failure = new Promise<never>((_resolve, reject) => { refuse = reject; });
const qualification = bounded(new Promise<void>(resolve => { qualify = resolve; }));
qualification.catch(() => {}); failure.catch(() => {});
function navigationTime(): number {
    const value = performance.timeOrigin + performance.now();
    if (!Number.isFinite(value) || value <= 0 || value < lastNavigation) {
        throw new Error('Navigation clock is unavailable or reversed.');
    }
    lastNavigation = value;
    return value;
}
/** The browser has none on a page that is not secure, which its types do not say. */
export function serviceWorkers(): ServiceWorkerContainer | undefined { return navigator.serviceWorker; }
export function stopIsolation(error: unknown): void {
    if (phase === Phase.failed) return;
    phase = Phase.failed;
    serviceWorkers()?.removeEventListener('controllerchange', changedController);
    const cleanup = pendingCleanup; pendingCleanup = undefined; cleanup?.(error);
    workshopStart.forget();
    refuse(error);
    const callback = retire; retire = undefined;
    // The player sees the reason even if the transport's own cleanup throws.
    try { callback?.(error); } finally { showFailure?.(error); }
}
function requireStarting(): void {
    if (phase === Phase.failed) throw new Error('Workshop isolation startup is retired.');
}
function changedController(): void {
    if (phase !== Phase.waiting && navigator.serviceWorker.controller !== controller) {
        stopIsolation(new Error('Workshop isolation controller changed; reload is required.'));
    }
}
function bounded<T>(operation: Promise<T>): Promise<Awaited<T>> { return Promise.race([operation, failure]); }
function waitForController(): Promise<ServiceWorker> {
    const present = navigator.serviceWorker.controller;
    if (present) return Promise.resolve(present);
    return new Promise<ServiceWorker>((resolve, reject) => {
        const stop = (): void => {
            navigator.serviceWorker.removeEventListener('controllerchange', changed);
            pendingCleanup = undefined;
        };
        const changed = (): void => {
            const arrived = navigator.serviceWorker.controller;
            if (arrived) { stop(); resolve(arrived); }
        };
        pendingCleanup = error => { stop(); reject(error); };
        navigator.serviceWorker.addEventListener('controllerchange', changed);
        changed();
    });
}
function waitForInstall(worker: ServiceWorker | null): Promise<void> {
    if (!worker || worker.state === 'installed' || worker.state === 'activated') return Promise.resolve();
    return new Promise<void>((resolve, reject) => {
        const stop = (): void => {
            worker.removeEventListener('statechange', changed);
            pendingCleanup = undefined;
        };
        const changed = (): void => {
            if (worker.state === 'redundant') { stop(); reject(new Error('Workshop isolation worker installation failed.')); }
            else if (worker.state === 'installed' || worker.state === 'activated') { stop(); resolve(); }
        };
        pendingCleanup = error => { stop(); reject(error); };
        worker.addEventListener('statechange', changed);
        changed();
    });
}
function ask(worker: ServiceWorker): Promise<object> {
    return new Promise<object>((resolve, reject) => {
        const channel = new MessageChannel();
        const stop = (): void => {
            channel.port1.onmessage = null;
            channel.port1.onmessageerror = null;
            channel.port1.close(); channel.port2.close();
            pendingCleanup = undefined;
        };
        const fail = (error: unknown): void => { stop(); reject(error); };
        pendingCleanup = fail;
        channel.port1.onmessage = (event: MessageEvent<unknown>) => {
            if (event.data !== null && typeof event.data === 'object' && 'policyReady' in event.data && event.data.policyReady === true) {
                stop(); resolve(event.data);
            } else fail(new Error(unsupportedPolicyMessage));
        };
        channel.port1.onmessageerror = () => fail(new Error('Invalid isolation policy response.'));
        try { worker.postMessage({ policyRequest: true }, [channel.port2]); }
        catch (error) { fail(error); }
    });
}
/** Whether another tab has let a changed worker take over from this one meanwhile. Then the browser gives the page the new one. */
async function replaced(worker: ServiceWorker): Promise<boolean> {
    if (worker.state === 'redundant') {
        await new Promise<void>(resolve => {
            const changed = (): void => {
                if (navigator.serviceWorker.controller === worker) return;
                navigator.serviceWorker.removeEventListener('controllerchange', changed);
                resolve();
            };
            navigator.serviceWorker.addEventListener('controllerchange', changed);
            changed();
        });
    }
    return navigator.serviceWorker.controller !== worker;
}
function reached(worker: ServiceWorker, ...states: ServiceWorkerState[]): Promise<void> {
    return new Promise<void>(resolve => {
        const changed = (): void => {
            if (!states.includes(worker.state)) return;
            worker.removeEventListener('statechange', changed);
            resolve();
        };
        worker.addEventListener('statechange', changed);
        changed();
    });
}
/** A changed worker, if there is one, takes over, and this window loads itself again. While another game window is open it goes on waiting. */
async function admitChangedWorker(attempt: StartAttempt, changed: ServiceWorker | null): Promise<boolean> {
    // The site can serve two workers by turns for some minutes. A start follows one change; another waits for a later start.
    if (!changed || attempt.workerChange) return false;
    // The browser can stop the worker after it has taken over and before it answers: then only its state tells.
    const answer = await Promise.race([ask(changed), reached(changed, 'activated', 'redundant')]);
    // It waits, or a newer worker has replaced it: the present one still serves.
    if (answer ? !('takesOver' in answer && answer.takesOver === true) : changed.state === 'redundant') return false;
    reportStage(LoadingStage.NewBuild);
    await reached(changed, 'activated', 'redundant');
    reload({ ...attempt, workerChange: true });
    return true;
}
function reload(attempt: StartAttempt): void {
    if (!workshopStart.remember(attempt)) {
        throw new Error('The page has to load itself again, and this browser does not let it remember that it did: its storage is refused or full. Reload the page.');
    }
    location.reload();
}
/** One of the planned reloads of a start. A start that has already spent it ends with the reason. */
function reloadOnce(attempt: StartAttempt, kind: 'isolationReload' | 'workerReload', spentReason: string): boolean {
    if (attempt[kind]) throw new Error(spentReason);
    reload({ ...attempt, [kind]: true });
    return false;
}
/** A browser that blocks site data refuses the page its storage too, and throws at the first look at it. */
function blocksSiteData(): boolean {
    try { void sessionStorage.getItem(''); return false; } catch { return true; }
}
const needsSiteData = 'The game needs site data, and this browser blocks it. Allow site data for this page, then reload.';
/** The browser refuses a worker whose script did not arrive with a TypeError, and one that it does not allow with another error. */
function scriptFailure(error: unknown): never {
    if (blocksSiteData()) throw new Error(needsSiteData, { cause: error });
    throw error instanceof TypeError ? new FileError(error.message, error) : error;
}
/** What the loading screen says first: why the page has loaded itself again, or whether it still has to. */
function openingStage(attempt: StartAttempt): LoadingStage.Preparing | LoadingStage.PreparingWithReload | LoadingStage.Reloaded | LoadingStage.NewBuild {
    if (attempt.newBuildRestart || attempt.workerChange) return LoadingStage.NewBuild;
    if (attempt.isolationReload || attempt.workerReload) return LoadingStage.Reloaded;
    return globalThis.crossOriginIsolated ? LoadingStage.Preparing : LoadingStage.PreparingWithReload;
}
/** Waits for the present worker's answer. True when a changed worker has taken over instead, and this window loads itself again. */
async function replacedBeforeAnswer(present: ServiceWorker, attempt: StartAttempt, registration: ServiceWorkerRegistration): Promise<boolean> {
    const answered = Promise.race([ask(present), reached(present, 'redundant')]).then(() => true);
    // While the present worker stays silent, the changed one is asked again every second: no event tells the page that the player has closed
    // the last other tab.
    for (let second = 1; !await bounded(Promise.race([answered, new Promise<boolean>(resolve => { setTimeout(() => resolve(false), 1000); })])); second++) {
        if (await bounded(admitChangedWorker(attempt, registration.waiting))) return true;
        if (second >= SILENT_SECONDS && registration.waiting) reportStage(LoadingStage.OtherTabs);
    }
    return false;
}
export async function prepareIsolation(displayFailure: (error: unknown) => void, displayStage: ShowStage): Promise<boolean> {
    showFailure = displayFailure; showStage = displayStage;
    try {
        const attempt = workshopStart.attempt;
        if (!globalThis.isSecureContext || !serviceWorkers()) {
            throw new Error(globalThis.isSecureContext && blocksSiteData() ? needsSiteData : 'Unsupported: secure service-worker isolation is required.');
        }
        reportStage(openingStage(attempt));
        navigator.serviceWorker.addEventListener('controllerchange', changedController);
        const registration = await bounded(navigator.serviceWorker.register(script.href,
            { scope: scope.href, updateViaCache: 'none' }).catch(scriptFailure));
        if (registration.scope !== scope.href) throw new Error('Unsupported isolation registration scope.');
        // First the site's present worker, so that one which has waited since an earlier visit is asked only if it is still that one.
        const returning = Boolean(registration.active);
        if (returning) await bounded(registration.update().catch(scriptFailure));
        const installing = registration.installing;
        await bounded(waitForInstall(installing));
        if (returning && await bounded(admitChangedWorker(attempt, installing ?? registration.waiting))) return false;
        // A hard reload (Shift+Reload) loads the page without its worker. That worker is already active and claims no page
        // again, so only an ordinary reload brings it back.
        if (!navigator.serviceWorker.controller && registration.active?.state === 'activated') {
            return reloadOnce(attempt, 'workerReload', 'Unsupported: this page was loaded without its isolation worker. Reload the page in the ordinary way.');
        }
        do {
            controller = await bounded(waitForController());
            if (controller.scriptURL !== script.href) {
                throw new Error('An unexpected service worker controls this game. Close all game tabs and windows, including this one, then reopen the game.');
            }
            if (await replacedBeforeAnswer(controller, attempt, registration)) return false;
            requireStarting();
            if (await bounded(admitChangedWorker(attempt, registration.waiting))) return false;
        } while (await bounded(replaced(controller)));
        if (!globalThis.crossOriginIsolated) return reloadOnce(attempt, 'isolationReload', 'Unsupported: the isolated reload did not establish isolation.');
        workshopStart.forget();
        phase = Phase.booting;
        return true;
    } catch (error) { stopIsolation(error); return false; }
}
export function requireIsolation(): void {
    if ((phase !== Phase.booting && phase !== Phase.qualified) || !globalThis.crossOriginIsolated ||
        navigator.serviceWorker.controller !== controller) {
        throw new Error('Workshop isolation policy is unavailable or changed.');
    }
}
export function watchIsolation(callback: (error: unknown) => void): () => void {
    requireIsolation();
    if (retire) throw new Error('Workshop isolation already has a transport owner.');
    retire = callback;
    return () => { if (retire === callback) retire = undefined; };
}
export function isolationQualified(): void {
    requireIsolation();
    phase = Phase.qualified;
    qualify();
}
export function waitForQualification(): Promise<void> { return qualification; }
