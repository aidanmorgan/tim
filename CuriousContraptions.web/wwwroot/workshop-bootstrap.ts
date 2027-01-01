import { prepareIsolation, waitForQualification, stopIsolation, requireIsolation, reportStage, serviceWorkers, startupMilliseconds, FileError, MemoryError, LoadingStage } from './workshop-isolation.js';
// The game asks for these two itself later. Named here, they are missed at once and by the page's first script, as every start script is.
import './workshop-client.js';
import './workshop-observation.js';

interface EngineConfiguration { args: string[]; canvasResizePolicy: number; ensureCrossOriginIsolationHeaders: boolean; executable: string; experimentalVK: boolean; focusCanvas: boolean; gdextensionLibs: string[]; fileSizes?: Record<string, number>; onProgress?: (current: number, total: number) => void; }
interface GameEngine { requestQuit: () => void; init: (executable: string) => Promise<void>; preloadFile: (source: string, destination: string) => Promise<void>; start: (options: { args: string[] }) => Promise<void>; }
declare const Engine: { new(config: EngineConfiguration): GameEngine; getMissingFeatures: (options: { threads: boolean }) => string[]; unload: () => void; };
enum StatusMode { Initial = 0, Hidden = 1, Progress = 2, Notice = 3 }
export enum BootstrapFailureReason { ManifestUnavailable = 1, ManifestInvalid = 2 }
export class BootstrapError extends FileError {
    readonly reason: BootstrapFailureReason;
    constructor(reason: BootstrapFailureReason, message: string, cause?: unknown) {
        super(message, cause); this.name = 'BootstrapError'; this.reason = reason;
    }
}
async function loadManifest(): Promise<Record<string, number>> {
    let response: Response;
    try { response = await fetch('twodog.sizes.json'); }
    catch (error) { throw new BootstrapError(BootstrapFailureReason.ManifestUnavailable, 'StartupFailed: download manifest is unavailable.', error); }
    if (!response.ok) throw new BootstrapError(BootstrapFailureReason.ManifestUnavailable, 'StartupFailed: download manifest is unavailable.');
    let value: unknown;
    try { value = await response.json(); }
    catch (error) { throw new BootstrapError(BootstrapFailureReason.ManifestInvalid, 'StartupFailed: download manifest is invalid.', error); }
    if (value === null || typeof value !== 'object' || Array.isArray(value) || Object.keys(value).length === 0) {
        throw new BootstrapError(BootstrapFailureReason.ManifestInvalid, 'StartupFailed: download manifest is invalid.');
    }
    const sizes: Record<string, number> = {};
    for (const [name, size] of Object.entries(value)) {
        if (name.length === 0 || typeof size !== 'number' || !Number.isSafeInteger(size) || size < 0) {
            throw new BootstrapError(BootstrapFailureReason.ManifestInvalid, 'StartupFailed: download manifest is invalid.');
        }
        sizes[name] = size;
    }
    return sizes;
}
const STAGE_WORDS: Readonly<Record<LoadingStage, string>> = {
    [LoadingStage.Preparing]: 'Preparing your browser',
    [LoadingStage.PreparingWithReload]: 'Preparing your browser (the page reloads once)',
    [LoadingStage.Reloaded]: 'Preparing your browser (the page has reloaded)',
    [LoadingStage.LoadingGame]: 'Loading the game',
    [LoadingStage.DownloadingGame]: 'Downloading the game',
    [LoadingStage.LoadingEngine]: 'Loading the game engine',
    [LoadingStage.UnpackingParts]: 'Unpacking the parts',
    [LoadingStage.LoadingSimulation]: 'Getting the simulation ready',
    [LoadingStage.StartingWorkshop]: 'Starting the workshop',
    [LoadingStage.FetchingMachine]: 'Fetching your machine from this browser',
    [LoadingStage.NewBuild]: workshopStart.loadingNewBuild,
    [LoadingStage.OtherTabs]: 'Close the other tabs of this game. The updated game then starts here by itself'
};
/** What the isolation worker says of a file that it passes on: its packed size, null when the site does not name it, and whether the browser's own
 * store has it. */
interface Arrival { file: string; bytes: number | null; fromStore: boolean; }
const isArrival = (value: unknown): value is Arrival => value !== null && typeof value === 'object' && 'file' in value && typeof value.file === 'string'
    && 'bytes' in value && (value.bytes === null || typeof value.bytes === 'number') && 'fromStore' in value && typeof value.fromStore === 'boolean';
// Information only: nothing stops when this line appears.
const SLOW_START_MILLISECONDS = 20000;
const SLOW_START_WORDS = 'This can take a few minutes on a slow connection or a busy device. You can leave this page open.';
// Once the engine runs, it works only while the browser draws the page.
const SLOW_ENGINE_WORDS = 'This can take a few minutes on a slow connection or a busy device. It goes on only while you look at this tab.';
// The browser gives one tab a file that another tab is still downloading only when that download has ended. The page says so once a large file has
// not answered for this long and another tab holds the download.
const NO_ANSWER_MILLISECONDS = 5000;
const NO_ANSWER_WORDS = 'The game is also opening in another tab. This tab waits for that download.';
const GODOT_CONFIG: EngineConfiguration = {
    'args': [],
    'canvasResizePolicy': 2,
    'ensureCrossOriginIsolationHeaders': false,
    'executable': 'godot',
    'experimentalVK': false,
    'focusCanvas': true,
    'gdextensionLibs': []
};
const GODOT_THREADS_ENABLED = false;
function amountWords(stage: LoadingStage, done: number, total: number): string {
    if (done === 0) return '';
    if (stage === LoadingStage.LoadingSimulation) return ` (${done} ${done === 1 ? 'file' : 'files'} so far)`;
    const megabytes = (bytes: number): number => Math.round(bytes / 1000000);
    return total > 0 ? `: ${megabytes(done)} of ${megabytes(total)} MB` : `: ${megabytes(done)} MB so far`;
}
/** Without a known total the bar only shows that something goes on. */
function showAmount(bar: HTMLProgressElement, done: number, total: number): void {
    if (done > 0 && total > 0) {
        bar.value = done;
        bar.max = total;
    } else {
        bar.removeAttribute('value');
        bar.removeAttribute('max');
    }
}
/** A file that the engine counts while it loads: its address and its unpacked size. */
interface LargeFile { file: string; size: number; }
/** The engine counts the unpacked bytes of all files. The player reads the bytes that travel: the same share of the packed files. */
function reportDownload(files: LargeFile[], arrivals: ReadonlyMap<string, Arrival>, current: number, total: number): void {
    let packed: number | null = 0, held = 0, travelling = 0, unknown = total <= 0;
    for (const { file, size } of files) {
        const arrival = arrivals.get(file);
        if (!arrival) unknown = true;
        else if (arrival.fromStore) held += size;
        else { travelling += size; packed = packed === null || arrival.bytes === null ? null : packed + arrival.bytes; }
    }
    if (travelling === 0) reportStage(LoadingStage.LoadingGame);
    else if (unknown || packed === null) reportStage(LoadingStage.DownloadingGame);
    // What the browser holds arrives first, and is not counted.
    else reportStage(LoadingStage.DownloadingGame, packed * Math.max(0, current - held) / travelling, packed);
}
function reportTimings(downloadsDone: boolean): void {
    performance.mark('2dog:first-frame');
    const total = performance.measure('2dog:total', '2dog:boot', '2dog:first-frame').duration;
    let text = `2dog: first frame ${Math.round(total)} ms after boot`;
    if (downloadsDone) {
        const tail = performance.measure('2dog:tail', '2dog:downloads-done', '2dog:first-frame').duration;
        text += ` (${Math.round(total - tail)} ms downloading, ${Math.round(tail)} ms starting)`;
    }
    console.log(text);
    // Detail table on demand (?2dog-timing). transferSize reads 0
    // for memory-cache hits - measure with caching disabled.
    if (!new URLSearchParams(location.search).has('2dog-timing')) {
        return;
    }
    const files = performance.getEntriesByType('resource')
        .filter((entry) => entry instanceof PerformanceResourceTiming)
        .filter((entry) => entry.transferSize > 100000);
    files.sort((a, b) => b.transferSize - a.transferSize);
    const rows = files.map((entry) => ({
        file: entry.name.replace(/.*\//u, ''),
        'wire kB': Math.round(entry.transferSize / 1000),
        ms: Math.round(entry.duration),
    }));
    if (rows.length > 0) console.table(rows);
}
function reasonOf(err: unknown): string {
    const description = err instanceof Error ? err.message : String(err);
    return typeof description === 'string' && description.trim().length > 0
        ? description : 'Workshop stopped because an error did not include a description. Reload the page to try again.';
}
// The engine's loader never settles its init promise when a download or the .NET runtime fails: the browser only reports an
// unhandled rejection. So until the loader settles, an unhandled rejection is a failed start, and until the game is ready so is an
// uncaught error. Neither counts when it is not an error, or when its stack names a browser extension and not this site.
const site = new URL('./', location.href).href;
function startFailure(value: unknown): Error | undefined {
    // The engine reports its own exit with an object that is not an Error.
    if (value !== null && typeof value === 'object' && 'name' in value && value.name === 'ExitStatus') {
        return new Error(`The engine stopped: ${'message' in value ? String(value.message) : 'no reason given'}`, { cause: value });
    }
    if (!(value instanceof Error)) return undefined;
    const stack = value.stack ?? '';
    return stack.includes('-extension://') && !stack.includes(site) ? undefined : value;
}
/** What failed while the engine's loader worked. It loads the files and reserves the memory of the program. So a file is the cause, unless the
 * browser refused the memory, which it says with a RangeError, or the program has itself stopped. */
function loaderFailure(value: unknown): Error | undefined {
    const failure = startFailure(value);
    if (failure === undefined || failure !== value || failure instanceof WebAssembly.RuntimeError) return failure;
    return failure instanceof RangeError ? new MemoryError(failure) : new FileError(failure.message, failure);
}
/** The page has one progress bar, that of the loading screen. */
function progressBar(): HTMLProgressElement {
    const bar = document.querySelector('progress');
    if (!bar) throw new Error('The page has no progress bar.');
    return bar;
}
(async function startGame() {
    performance.mark('2dog:boot');

    const statusOverlay = workshopStart.element('status');
    const statusSplash = workshopStart.element('status-splash');
    const statusProgress = progressBar();
    const statusNotice = workshopStart.element('status-notice');
    const statusReload = workshopStart.element('status-reload');
    const statusText = workshopStart.element('status-text');
    const statusStage = workshopStart.element('status-stage');
    const statusAmount = workshopStart.element('status-amount');
    const statusSlow = workshopStart.element('status-slow');

    let initializing = true;
    let statusMode = StatusMode.Initial;
    let slowStart: ReturnType<typeof setTimeout> | undefined;
    let takesLong = false, noAnswer = false, downloadsDone = false, engineLoaded = false, waitsForPlayer = false;
    // The tab that downloads a build holds a lock of the browser with its name. It holds nobody up: the other tabs only learn of the download.
    let otherTabDownloads = true;
    let endDownload = (): void => {};
    const download = new Promise<void>(resolve => { endDownload = resolve; });
    function noOtherTabDownloads(): void { otherTabDownloads = false; showExplanations(); }
    function nameDownload(): void {
        navigator.locks.request(`workshop-download:${document.baseURI}`, () => { noOtherTabDownloads(); return download; })
            .catch(noOtherTabDownloads); // The browser does not tell, so the page says nothing of other tabs.
    }
    /** The lines below the stage. They only explain; nothing stops. */
    function showExplanations(): void {
        const slowWords = engineLoaded ? SLOW_ENGINE_WORDS : SLOW_START_WORDS;
        const words = waitsForPlayer ? '' : [noAnswer && otherTabDownloads ? NO_ANSWER_WORDS : '', takesLong ? slowWords : '']
            .filter(line => line !== '').join(' ');
        if (statusSlow.textContent !== words) statusSlow.textContent = words;
    }

    // A new stage is announced politely. The amount beside it changes often and is not announced; the progress bar carries it.
    function showStage(stage: LoadingStage, done = 0, total = 0): void {
        if (!initializing) return;
        slowStart ??= setTimeout(() => { takesLong = true; showExplanations(); }, Math.max(0, SLOW_START_MILLISECONDS - startupMilliseconds()));
        waitsForPlayer = stage === LoadingStage.OtherTabs;
        showExplanations();
        if (statusStage.textContent !== STAGE_WORDS[stage]) statusStage.textContent = STAGE_WORDS[stage];
        statusAmount.textContent = amountWords(stage, done, total);
        showAmount(statusProgress, done, total);
    }

    function setStatusMode(mode: StatusMode): void {
        if (statusMode === mode || !initializing) {
            return;
        }
        clearTimeout(slowStart);
        if (mode === StatusMode.Hidden) {
            statusOverlay.remove();
            initializing = false;
            return;
        }
        statusText.style.display = mode === StatusMode.Notice ? 'none' : 'block';
        statusSplash.style.display = mode === StatusMode.Notice ? 'none' : 'block';
        statusProgress.style.display = mode === StatusMode.Progress ? 'block' : 'none';
        statusNotice.style.display = mode === StatusMode.Notice ? 'block' : 'none';
        statusReload.hidden = mode !== StatusMode.Notice;
        statusMode = mode;
    }

    function displayFailureNotice(err: unknown): void {
        console.error(err);
        // The loading screen leaves only when the game has started, so a failure under it is a failed start.
        const starting = statusOverlay.isConnected;
        if (!starting) document.body.append(statusOverlay);
        initializing = true;
        statusMode = StatusMode.Initial;
        const reason = reasonOf(err);
        statusNotice.textContent = starting ? `The game could not start.\n${reason}` : reason;
        setStatusMode(StatusMode.Notice);
        initializing = false;
    }

    /** What has answered, by address. */
    const arrivals = new Map<string, Arrival>();
    const largeFiles = (): LargeFile[] => Object.entries(GODOT_CONFIG.fileSizes ?? {}).map(([name, size]) => ({ file: new URL(name, document.baseURI).href, size }));
    function explainNoAnswer(): void {
        noAnswer = largeFiles().some(({ file }) => !arrivals.has(file));
        showExplanations();
    }
    serviceWorkers()?.addEventListener('message', ({ data }: MessageEvent<unknown>) => {
        if (!isArrival(data)) return;
        arrivals.set(data.file, data);
        if (noAnswer) explainNoAnswer();
    });

    function reportProgress(current: number, total: number): void {
        if (!downloadsDone && total > 0 && current >= total) {
            downloadsDone = true;
            performance.mark('2dog:downloads-done');
        }
        if (engineLoaded) return;
        if (total > 0 && current >= total) { reportStage(LoadingStage.LoadingEngine); return; }
        reportDownload(largeFiles(), arrivals, current, total);
    }

    const missing = Engine.getMissingFeatures({
        threads: GODOT_THREADS_ENABLED,
    });

    if (missing.length > 0) {
        const missingMsg = 'Error\nThe following features required to run Godot projects on the Web are missing:\n';
        displayFailureNotice(missingMsg + missing.join('\n'));
        return;
    }

    let activeEngine: GameEngine | undefined;
    function failStartup(error: unknown): void {
        const retiring = activeEngine;
        activeEngine = undefined;
        endDownload();
        try { retiring?.requestQuit(); } catch (cleanupError) { console.error(cleanupError); }
        try { Engine.unload(); } catch (cleanupError) { console.error(cleanupError); }
        if (statusOverlay.isConnected) { failLoading(error); return; }
        displayFailureNotice(error);
        void nameNewBuild();
    }
    /** The loading screen ends, and the page's first script says why, unless it has named an earlier failure already. */
    function failLoading(error: unknown): void {
        const fileFailure = error instanceof FileError;
        console.error(error);
        clearTimeout(slowStart);
        initializing = false;
        void workshopStart.recover(reasonOf(error), fileFailure, fileFailure ? workshopStart.notArrived : '');
    }
    // A game that has stopped needs the page loaded again. If that brings another build, the player hears of it first.
    async function nameNewBuild(): Promise<void> {
        if (await workshopStart.newBuildPublished()) statusNotice.textContent += `\n${workshopStart.reloadForNewBuild}`;
    }
    const rejected = (event: PromiseRejectionEvent): void => { const failure = loaderFailure(event.reason); if (failure) stopIsolation(failure); };
    const thrown = (event: ErrorEvent): void => { const failure = startFailure(event.error); if (failure) stopIsolation(failure); };
    addEventListener('unhandledrejection', rejected);
    addEventListener('error', thrown);
    setStatusMode(StatusMode.Progress);
    if (!await prepareIsolation(failStartup, showStage)) return;

    // Published uncompressed sizes define the one download-progress path.
    loadManifest()
        .then(async (fileSizes) => {
            requireIsolation();
            GODOT_CONFIG['fileSizes'] = fileSizes;
            GODOT_CONFIG['onProgress'] = reportProgress;
            const engine = new Engine(GODOT_CONFIG);
            activeEngine = engine;
            reportStage(LoadingStage.LoadingGame);
            nameDownload();
            const silence = setTimeout(explainNoAnswer, NO_ANSWER_MILLISECONDS);
            // Use the public manual initialization boundary so a failed start cannot callMain later.
            try {
                await Promise.all([engine.init(GODOT_CONFIG['executable']), engine.preloadFile('godot.pck', 'godot.pck')]);
            } catch (error) {
                throw loaderFailure(error) ?? error;
            } finally {
                clearTimeout(silence);
                endDownload();
                removeEventListener('unhandledrejection', rejected);
            }
            requireIsolation();
            noAnswer = false; engineLoaded = true; showExplanations();
            reportStage(LoadingStage.UnpackingParts);
            await engine.start({ 'args': ['--main-pack', 'godot.pck', ...GODOT_CONFIG['args']] });
            requireIsolation();
            await waitForQualification();
            removeEventListener('error', thrown);
            reportTimings(downloadsDone);
            setStatusMode(StatusMode.Hidden);
        })
        .catch((error: unknown) => stopIsolation(startFailure(error) ?? error));
}()).catch((error: unknown) => {
    // The start broke before anything listened for its failures.
    console.error(error);
    return workshopStart.recover(reasonOf(error), error instanceof FileError);
});
