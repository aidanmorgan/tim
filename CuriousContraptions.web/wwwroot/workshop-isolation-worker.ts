(() => {
    interface PolicyMessage { data: unknown; source: { url: string } | null; ports: MessagePort[]; waitUntil: (task: Promise<unknown>) => void; }
    interface PolicyFetch { request: Request; clientId: string; respondWith: (response: Promise<Response>) => void; }
    interface PolicyLifecycle { waitUntil: (task: Promise<unknown>) => void; }
    interface PolicyScope {
        registration: { scope: string }; skipWaiting: () => Promise<void>;
        clients: { claim: () => Promise<void>; matchAll: (options: { type: 'window'; includeUncontrolled: true }) => Promise<{ url: string; postMessage: (message: unknown) => void }[]>;
            get: (id: string) => Promise<{ type: string; postMessage: (message: unknown) => void } | undefined> };
        addEventListener: <Name extends keyof PolicyEvents>(type: Name, callback: (event: PolicyEvents[Name]) => void) => void;
    }
    interface PolicyEvents { activate: PolicyLifecycle; message: PolicyMessage; fetch: PolicyFetch; }
    const isPolicyScope = (value: unknown): value is PolicyScope => value !== null && typeof value === 'object'
        && 'registration' in value && 'clients' in value && 'skipWaiting' in value;
    function serviceWorkerScope(): PolicyScope {
        const own: unknown = globalThis;
        if (!isPolicyScope(own)) throw new Error('The isolation policy runs only as a service worker.');
        return own;
    }
    const workerScope = serviceWorkerScope();
    // One scoped streaming policy: the isolation headers, and each file of a build from the site only once.
    const scope = new URL(workerScope.registration.scope);
    function eligible(url: URL): boolean {
        return url.origin === scope.origin && url.pathname.startsWith(scope.pathname);
    }
    // Each build has its own folder, so a file in it never changes and the browser's own store may answer for it. Asking the site whether it
    // has changed would not do: Pages' servers hold one file with different times, and send all of it again when another of them answers.
    // The few files beside the folders keep their addresses from build to build, so the site is asked for them each time.
    async function load(url: string, signal: AbortSignal): Promise<{ response: Response; fromStore: boolean }> {
        if (new URL(url).pathname.startsWith(`${scope.pathname}build-`)) {
            const stored = await fetch(url, { cache: 'only-if-cached', mode: 'same-origin', signal }).catch(() => null);
            // The store also keeps a "not found", which a server gives that does not have the new build yet.
            if (stored?.ok) return { response: stored, fromStore: true };
        }
        // The address is asked for, not the request itself: Chrome may answer that one with a copy that it took from its cache while this
        // worker started.
        return { response: await fetch(url, { redirect: 'error', cache: 'no-cache', signal }), fromStore: false };
    }
    /** Tells a page the packed size of a file that it asked for, if the site names it, and whether the browser's store has it, for its loading
     * screen. A file that a worker asked for is told to nobody: which page the worker belongs to is not known here. */
    async function announce(clientId: string, file: string, response: Response, fromStore: boolean): Promise<void> {
        try {
            const client = await workerScope.clients.get(clientId), length = response.headers.get('Content-Length');
            if (client?.type === 'window') client.postMessage({ file, bytes: length === null ? null : Number(length), fromStore });
        } catch { /* The file arrives all the same; only the loading screen says less. */ }
    }
    // A changed worker waits until a starting page asks for it; that page then loads itself again. Taking over ends the machine that
    // runs in another window, so the worker goes on waiting while there are two, and both use the present one. A page that opens during the
    // takeover hears of it.
    let takesOver = false;
    async function takeOver(): Promise<boolean> {
        if (!takesOver) {
            const windows = await workerScope.clients.matchAll({ type: 'window', includeUncontrolled: true });
            if (windows.filter(window => eligible(new URL(window.url))).length > 1) return false;
            takesOver = true;
            await workerScope.skipWaiting();
        }
        return true;
    }
    workerScope.addEventListener('activate', event => event.waitUntil(workerScope.clients.claim()));
    workerScope.addEventListener('message', event => event.waitUntil((async () => {
        const [port] = event.ports;
        try {
            if (!port || event.ports.length !== 1 || (event.data === null || typeof event.data !== 'object' || !('policyRequest' in event.data) || event.data.policyRequest !== true) ||
                !event.source || !eligible(new URL(event.source.url))) return;
            port.postMessage({ policyReady: true, takesOver: await takeOver() });
        } finally { for (const owned of event.ports) owned.close(); }
    })()));
    workerScope.addEventListener('fetch', event => {
        const request = event.request;
        if (request.method !== 'GET' || !eligible(new URL(request.url))) return;
        event.respondWith((async () => {
            const { response, fromStore } = await load(request.url, request.signal);
            if (response.redirected || !response.url || !eligible(new URL(response.url)) ||
                response.type === 'opaque' || response.type === 'opaqueredirect' || response.type === 'error') {
                throw new Error('Unsupported Workshop isolation response.');
            }
            if (!response.ok) return response;
            void announce(event.clientId, request.url, response, fromStore);
            const headers = new Headers(response.headers);
            headers.set('Cache-Control', 'no-cache');
            headers.set('Cross-Origin-Opener-Policy', 'same-origin');
            headers.set('Cross-Origin-Embedder-Policy', 'require-corp');
            headers.set('Cross-Origin-Resource-Policy', 'same-origin');
            return new Response(response.body, { status: response.status, statusText: response.statusText, headers });
        })());
    });
})();
