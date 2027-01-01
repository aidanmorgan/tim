// The page's own first script. The publish writes it into the page itself (AssemblePublishedSite), because a page whose build is gone can
// load no file of that build. It alone decides what follows a start that failed: the game starts again with a new build, or the player reads
// why it cannot. MSBuild would turn a backslash into a slash, so this file holds none.

/** The start that a page belongs to, kept across its reloads. Each kind of reload can be spent once; a new start has them all. */
interface StartAttempt { startedAt: number; lastNavigation: number; isolationReload: boolean; workerReload: boolean; workerChange: boolean; newBuildRestart: boolean; }
const isStartAttempt = (value: unknown): value is StartAttempt => value !== null && typeof value === 'object'
    && 'startedAt' in value && typeof value.startedAt === 'number' && 'lastNavigation' in value && typeof value.lastNavigation === 'number'
    && 'isolationReload' in value && typeof value.isolationReload === 'boolean' && 'workerReload' in value && typeof value.workerReload === 'boolean'
    && 'workerChange' in value && typeof value.workerChange === 'boolean' && 'newBuildRestart' in value && typeof value.newBuildRestart === 'boolean';

const workshopStart = (() => {
    const site = new URL('./', location.href), markerKey = `workshop-start:${site.pathname}`;
    const loadingNewBuild = 'A new version of the game has been published: loading it';
    const reloadForNewBuild = 'A new version of the game has been published. Reload the page to load it.';
    const newLine = `
`;
    const waitThenCheck = 'Wait a minute, then reload the page. If that does not help, check the connection.';
    /** What helps when a file did not arrive. The site's own caches can still serve a page whose build is gone, so the mark that the site shows does
     * not say that this build is still there. */
    const notArrived = `${newLine}A new version of the game may be on its way to the site. ${waitThenCheck}`;
    function element(id: string): HTMLElement {
        const found = document.getElementById(id);
        if (!found) throw new Error(`The page has no element ${id}.`);
        return found;
    }
    const pageMark = (): string | undefined => document.querySelector<HTMLMetaElement>('meta[name="build"]')?.content;

    function readAttempt(): StartAttempt {
        const fresh = { startedAt: performance.timeOrigin, lastNavigation: performance.timeOrigin, isolationReload: false, workerReload: false, workerChange: false, newBuildRestart: false };
        try {
            const saved: unknown = JSON.parse(sessionStorage.getItem(markerKey) ?? 'null');
            // A planned reload opens the next page at once. An older marker is of a start that has ended: after a hard reload Chrome can still
            // give the page one that the isolated page, in another process, has removed.
            return isStartAttempt(saved) && performance.timeOrigin - saved.lastNavigation <= 3000 ? saved : fresh;
        } catch { return fresh; } // The browser refuses the storage, or something else wrote there.
    }
    const attempt = readAttempt();
    /** Keeps the start for the next page. False when the browser refuses the storage: then the page must not reload by itself, because the next
     * page could not know that it did. */
    function remember(next: StartAttempt): boolean {
        try { sessionStorage.setItem(markerKey, JSON.stringify({ ...next, lastNavigation: performance.timeOrigin + performance.now() })); return true; }
        catch { return false; }
    }
    function forget(): void { try { sessionStorage.removeItem(markerKey); } catch { /* Nothing was kept. */ } }

    /** Whether this page was published so recently that the site may still lack some of its files. */
    function publishedRecently(): boolean {
        // The mark is the time of publishing, in 0.1 microseconds since the year 1.
        return Math.abs(Date.now() - (Number(pageMark()) / 10000 - 62135596800000)) < 30 * 60 * 1000;
    }
    /** Whether the site has published another build since this page was loaded: asked past the browser's store, which keeps a page for ten minutes. */
    async function newBuildPublished(): Promise<boolean> {
        try {
            const answer = await fetch(site.href, { cache: 'reload' });
            const published = answer.ok ? /<meta name="build" content="(?<build>[^"]*)">/u.exec(await answer.text())?.groups?.['build'] : undefined;
            return published !== undefined && published !== pageMark();
        } catch { return false; } // No connection: a failed start shows its own reason.
    }

    /** Replaces the loading screen with these words. */
    function show(words: string, offerReload = true): void {
        for (const id of ['status-splash', 'status-progress', 'status-text']) element(id).style.display = 'none';
        const notice = element('status-notice');
        notice.textContent = words;
        notice.style.display = 'block';
        element('status-reload').hidden = !offerReload;
    }
    let failed = false;
    /** What follows a start that failed. A deployment may be the cause, so the site is asked for its build, for as long as it takes to answer. If
     * it has another one, the game starts again with that, once. A file that is missing or does not fit soon after a deployment asks for patience.
     * Any other reason stays, with the advice that goes with it. A start fails once: what else breaks after the first failure follows from it, and
     * would take the place of the right reason. */
    async function recover(reason: string, missingFile: boolean, advice = ''): Promise<void> {
        if (failed) return;
        failed = true;
        const words = `The game could not start.${newLine}${reason}`;
        forget();
        show(`${words}${newLine}Asking the site whether a new version of the game has been published.`);
        const changed = await newBuildPublished();
        if (changed && !attempt.newBuildRestart) {
            if (remember({ ...attempt, isolationReload: false, workerReload: false, workerChange: false, newBuildRestart: true })) {
                show(loadingNewBuild, false);
                location.reload();
            } else show(reloadForNewBuild);
        } else if (missingFile && (changed || attempt.newBuildRestart || publishedRecently())) {
            show(`The game has just been updated, and some of its new files may not have arrived yet. ${waitThenCheck}${newLine}(${reason})`);
        } else show(words + advice);
    }

    // The start scripts lie in the same folder, so after a deployment they are missing together: the first one tells.
    function fail(reason: string, advice: string): void {
        console.error(reason);
        void recover(reason, true, advice);
    }
    // No code of the game runs when its scripts are of two builds, so nothing else would replace the loading screen.
    addEventListener('error', event => {
        if (event.error instanceof SyntaxError && event.filename.startsWith(site.href)) {
            fail(`Its files do not fit together: ${event.message}.`, ' Reload the page.');
        }
    });
    return { element, attempt, remember, forget, recover, newBuildPublished, loadingNewBuild, reloadForNewBuild, notArrived,
        /** A start script did not arrive. */
        missing(file: string) { fail(`${file} could not be loaded.`, notArrived); } };
})();
