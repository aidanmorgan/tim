interface EngineConfiguration { args: string[]; canvasResizePolicy: number; ensureCrossOriginIsolationHeaders: boolean; executable: string; experimentalVK: boolean; focusCanvas: boolean; gdextensionLibs: string[]; fileSizes?: Record<string, number>; onProgress?: (current: number, total: number) => void; }
interface GameEngine { requestQuit(): void; init(executable: string): Promise<void>; preloadFile(source: string, destination: string): Promise<void>; start(options: { args: string[] }): Promise<void>; }
declare const Engine: { new(config: EngineConfiguration): GameEngine; getMissingFeatures(options: { threads: boolean }): string[]; unload(): void; };
enum StatusMode { Initial, Hidden, Progress, Notice }
export enum BootstrapFailureReason { ManifestUnavailable = 1, ManifestInvalid }
export class BootstrapFailure extends FileFailure {
    constructor(readonly reason: BootstrapFailureReason, message: string, cause?: unknown) {
        super(message, cause); this.name = 'BootstrapFailure';
    }
}
async function loadManifest(): Promise<Record<string, number>> {
    let response: Response;
    try { response = await fetch('twodog.sizes.json'); }
    catch (cause) { throw new BootstrapFailure(BootstrapFailureReason.ManifestUnavailable, 'StartupFailed: download manifest is unavailable.', cause); }
    if (!response.ok) throw new BootstrapFailure(BootstrapFailureReason.ManifestUnavailable, 'StartupFailed: download manifest is unavailable.');
    let value: unknown;
    try { value = await response.json(); }
    catch (cause) { throw new BootstrapFailure(BootstrapFailureReason.ManifestInvalid, 'StartupFailed: download manifest is invalid.', cause); }
    if (value === null || typeof value !== 'object' || Array.isArray(value) || Object.keys(value).length === 0)
        throw new BootstrapFailure(BootstrapFailureReason.ManifestInvalid, 'StartupFailed: download manifest is invalid.');
    const sizes: Record<string, number> = {};
    for (const [name, size] of Object.entries(value)) {
        if (name.length === 0 || typeof size !== 'number' || !Number.isSafeInteger(size) || size < 0)
            throw new BootstrapFailure(BootstrapFailureReason.ManifestInvalid, 'StartupFailed: download manifest is invalid.');
        sizes[name] = size;
    }
    return sizes;
}
import { prepareIsolation, waitForQualification, stopIsolation, requireIsolation, reportStage, startupMilliseconds, FileFailure, MemoryFailure, LoadingStage } from './workshop-isolation.js';
// The game asks for these two itself later. Named here, they are missed at once and by the page's first script, as every start script is.
import './workshop-client.js';
import './workshop-observation.js';
const STAGE_WORDS: Readonly<Record<LoadingStage, string>> = {
    [LoadingStage.Preparing]: 'Preparing your browser',
    [LoadingStage.PreparingWithReload]: 'Preparing your browser (the page reloads once)',
    [LoadingStage.Reloaded]: 'Preparing your browser (the page has reloaded)',
    [LoadingStage.LoadingGame]: 'Loading the game',
    [LoadingStage.DownloadingGame]: 'Downloading the game',
    [LoadingStage.LoadingEngine]: 'Loading the game engine',
    [LoadingStage.UnpackingParts]: 'Unpacking the parts',
    [LoadingStage.LoadingSimulation]: 'Loading the simulation',
    [LoadingStage.DownloadingSimulation]: 'Downloading the simulation',
    [LoadingStage.StartingWorkshop]: 'Starting the workshop',
    [LoadingStage.MatchingClocks]: 'Matching the clocks of the game\'s parts. This device is busy and answers slowly. The game goes on as soon as they agree; '
        + 'reloading the page does not help',
    [LoadingStage.NewBuild]: workshopStart.loadingNewBuild
};
/** What the isolation worker says of a file that it passes on: its packed size, null when the site does not name it, and whether the browser's own
 * store has it. */
interface Arrival { file: string; bytes: number | null; fromStore: boolean; }
const isArrival = (value: unknown): value is Arrival => value !== null && typeof value === 'object' && 'file' in value && typeof value.file === 'string'
    && 'bytes' in value && (value.bytes === null || typeof value.bytes === 'number') && 'fromStore' in value && typeof value.fromStore === 'boolean';
// Information only: nothing stops when this line appears.
const SLOW_START_MILLISECONDS = 20000;
const SLOW_START_WORDS = 'This can take a few minutes on a slow connection or a busy device. You can leave this page open.';
// The browser gives one tab a file that another tab is still downloading only when that download has ended. The page cannot see that, so it says
// what may be the case, once a large file has not answered for this long.
const NO_ANSWER_MILLISECONDS = 5000;
const NO_ANSWER_WORDS = 'If the game is also opening in another tab, this one waits for that download.';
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
(async function () {
    performance.mark('2dog:boot');

    const statusOverlay = document.getElementById('status')!;
    const statusSplash = document.getElementById('status-splash')!;
    const statusProgress = document.getElementById('status-progress') as HTMLProgressElement;
    const statusNotice = document.getElementById('status-notice')!;
    const statusReload = document.getElementById('status-reload')!;
    const statusText = document.getElementById('status-text')!;
    const statusStage = document.getElementById('status-stage')!;
    const statusAmount = document.getElementById('status-amount')!;
    const statusSlow = document.getElementById('status-slow')!;

    let initializing = true;
    let statusMode = StatusMode.Initial;
    let slowStart: ReturnType<typeof setTimeout> | undefined;
    let takesLong = false, noAnswer = false;
    /** The lines below the stage. They only explain; nothing stops. */
    function showExplanations() {
        const words = [noAnswer ? NO_ANSWER_WORDS : '', takesLong ? SLOW_START_WORDS : ''].filter(line => line !== '').join(' ');
        if (statusSlow.textContent !== words) statusSlow.textContent = words;
    }

    // The workers' files lie in folders of their own. The simulation is downloaded, and not only loaded, once one of them travels.
    const workerFolders = ['simulation/', 'animation/'].map(folder => new URL(folder, document.baseURI).href);
    let simulationTravels = false, simulationFiles: number | undefined;

    // A new stage is announced politely. The amount beside it changes often and is not announced; the progress bar carries it.
    function showStage(stage: LoadingStage, done = 0, total = 0) {
        if (!initializing) return;
        simulationFiles = stage === LoadingStage.LoadingSimulation ? done : undefined;
        if (simulationFiles !== undefined && simulationTravels) stage = LoadingStage.DownloadingSimulation;
        slowStart ??= setTimeout(() => { takesLong = true; showExplanations(); }, Math.max(0, SLOW_START_MILLISECONDS - startupMilliseconds()));
        if (statusStage.textContent !== STAGE_WORDS[stage]) statusStage.textContent = STAGE_WORDS[stage];
        const megabytes = (bytes: number) => Math.round(bytes / 1000000);
        statusAmount.textContent = done === 0 ? '' : simulationFiles !== undefined ? ` (${done} files so far)`
            : total > 0 ? `: ${megabytes(done)} of ${megabytes(total)} MB` : `: ${megabytes(done)} MB so far`;
        if (done > 0 && total > 0) {
            statusProgress.value = done;
            statusProgress.max = total;
        } else {
            statusProgress.removeAttribute('value');
            statusProgress.removeAttribute('max');
        }
    }

    function setStatusMode(mode: StatusMode) {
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

    function displayFailureNotice(err: unknown) {
        console.error(err);
        // The loading screen leaves only when the game has started, so a failure under it is a failed start.
        const starting = statusOverlay.isConnected;
        if (!starting) document.body.appendChild(statusOverlay);
        initializing = true;
        statusMode = StatusMode.Initial;
        const reason = reasonOf(err);
        statusNotice.textContent = starting ? 'The game could not start.\n' + reason : reason;
        setStatusMode(StatusMode.Notice);
        initializing = false;
    }
    function reasonOf(err: unknown) {
        const description = err instanceof Error ? err.message : String(err);
        return typeof description === 'string' && description.trim().length > 0
            ? description : 'Workshop stopped because an error did not include a description. Reload the page to try again.';
    }

    let downloadsDone = false, engineLoaded = false;
    /** What has answered, by address. */
    const arrivals = new Map<string, Arrival>();
    const largeFiles = () => Object.entries(GODOT_CONFIG.fileSizes ?? {}).map(([name, size]) => ({ file: new URL(name, document.baseURI).href, size }));
    function explainNoAnswer() {
        noAnswer = largeFiles().some(({ file }) => !arrivals.has(file));
        showExplanations();
    }
    navigator.serviceWorker?.addEventListener('message', ({ data }: MessageEvent<unknown>) => {
        if (!isArrival(data)) return;
        arrivals.set(data.file, data);
        if (noAnswer) explainNoAnswer();
        if (!data.fromStore && !simulationTravels && workerFolders.some(folder => data.file.startsWith(folder))) {
            simulationTravels = true;
            if (simulationFiles !== undefined) reportStage(LoadingStage.LoadingSimulation, simulationFiles);
        }
    });

    function reportProgress(current: number, total: number) {
        if (!downloadsDone && total > 0 && current >= total) {
            downloadsDone = true;
            performance.mark('2dog:downloads-done');
        }
        if (engineLoaded) return;
        if (total > 0 && current >= total) { reportStage(LoadingStage.LoadingEngine); return; }
        // The engine counts the unpacked bytes of all files. The player reads the bytes that travel: the same share of the packed files.
        let packed: number | null = 0, held = 0, travelling = 0, unknown = total <= 0;
        for (const { file, size } of largeFiles()) {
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

    function reportTimings() {
        performance.mark('2dog:first-frame');
        const total = performance.measure('2dog:total', '2dog:boot', '2dog:first-frame').duration;
        let text = '2dog: first frame ' + Math.round(total) + ' ms after boot';
        if (downloadsDone) {
            const tail = performance.measure('2dog:tail', '2dog:downloads-done', '2dog:first-frame').duration;
            text += ' (' + Math.round(total - tail) + ' ms downloading, ' + Math.round(tail) + ' ms starting)';
        }
        console.log(text);
        // Detail table on demand (?2dog-timing). transferSize reads 0
        // for memory-cache hits - measure with caching disabled.
        if (!new URLSearchParams(location.search).has('2dog-timing')) {
            return;
        }
        const rows = (performance.getEntriesByType('resource') as PerformanceResourceTiming[])
            .filter((entry) => entry.transferSize > 100000)
            .sort((a, b) => b.transferSize - a.transferSize)
            .map((entry) => ({
                file: entry.name.replace(/.*\//, ''),
                'wire kB': Math.round(entry.transferSize / 1000),
                ms: Math.round(entry.duration),
            }));
        if (rows.length) console.table(rows);
    }

    const missing = Engine.getMissingFeatures({
        threads: GODOT_THREADS_ENABLED,
    });

    if (missing.length !== 0) {
        const missingMsg = 'Error\nThe following features required to run Godot projects on the Web are missing:\n';
        displayFailureNotice(missingMsg + missing.join('\n'));
        return;
    }

    let activeEngine: GameEngine | undefined;
    function failStartup(error: unknown) {
        const retiring = activeEngine;
        activeEngine = undefined;
        try { retiring?.requestQuit(); } catch (cleanupError) { console.error(cleanupError); }
        try { Engine.unload(); } catch (cleanupError) { console.error(cleanupError); }
        const starting = statusOverlay.isConnected, fileFailure = error instanceof FileFailure;
        displayFailureNotice(error);
        if (starting) void workshopStart.recover(reasonOf(error), fileFailure, fileFailure ? workshopStart.notArrived : '');
        else void nameNewBuild();
    }
    // A game that has stopped needs the page loaded again. If that brings another build, the player hears of it first.
    async function nameNewBuild() {
        if (await workshopStart.newBuildPublished()) statusNotice.textContent += '\n' + workshopStart.reloadForNewBuild;
    }
    // The engine's loader never settles its init promise when a download or the .NET runtime fails: the browser only reports an
    // unhandled rejection. So until the loader settles, an unhandled rejection is a failed start, and until the game is ready so is an
    // uncaught error. Neither counts when it is not an error, or when its stack names a browser extension and not this site.
    const site = new URL('./', location.href).href;
    function startFailure(value: unknown): Error | undefined {
        // The engine reports its own exit with an object that is not an Error.
        if (value !== null && typeof value === 'object' && 'name' in value && value.name === 'ExitStatus')
            return new Error('The engine stopped: ' + ('message' in value ? String(value.message) : 'no reason given'), { cause: value });
        if (!(value instanceof Error)) return undefined;
        const stack = value.stack ?? '';
        return /-extension:\/\//.test(stack) && !stack.includes(site) ? undefined : value;
    }
    /** What failed while the engine's loader worked. It loads the files and reserves the memory of the program. So a file is the cause, unless the
     * browser refused the memory, which it says with a RangeError, or the program has itself stopped. */
    function loaderFailure(value: unknown) {
        const failure = startFailure(value);
        if (failure === undefined || failure !== value || failure instanceof WebAssembly.RuntimeError) return failure;
        return failure instanceof RangeError ? new MemoryFailure(failure) : new FileFailure(failure.message, failure);
    }
    const rejected = (event: PromiseRejectionEvent) => { const failure = loaderFailure(event.reason); if (failure) stopIsolation(failure); };
    const thrown = (event: ErrorEvent) => { const failure = startFailure(event.error); if (failure) stopIsolation(failure); };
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
            const silence = setTimeout(explainNoAnswer, NO_ANSWER_MILLISECONDS);
            // Use the public manual initialization boundary so a failed start cannot callMain later.
            try {
                await Promise.all([engine.init(GODOT_CONFIG['executable']), engine.preloadFile('godot.pck', 'godot.pck')]);
            } catch (error) {
                throw loaderFailure(error) ?? error;
            } finally {
                clearTimeout(silence);
                removeEventListener('unhandledrejection', rejected);
            }
            if (noAnswer) { noAnswer = false; showExplanations(); }
            requireIsolation();
            engineLoaded = true;
            reportStage(LoadingStage.UnpackingParts);
            await engine.start({ 'args': ['--main-pack', 'godot.pck'].concat(GODOT_CONFIG['args']) });
            requireIsolation();
            await waitForQualification();
            removeEventListener('error', thrown);
            reportTimings();
            setStatusMode(StatusMode.Hidden);
        })
        .catch(error => stopIsolation(startFailure(error) ?? error));
}());
