(() => {
    interface GameWindow { url: string; navigate(url: string): Promise<unknown>; }
    interface PolicyMessage { data: unknown; source: { url: string } | null; ports: MessagePort[]; waitUntil(task: Promise<unknown>): void; }
    interface PolicyFetch { request: Request; respondWith(response: Promise<Response>): void; }
    interface PolicyLifecycle { waitUntil(task: Promise<unknown>): void; }
    const workerScope = self as unknown as {
        registration: { scope: string; active: object | null }; skipWaiting(): Promise<void>;
        clients: { claim(): Promise<void>; matchAll(options: { type: 'window'; includeUncontrolled?: boolean }): Promise<GameWindow[]> };
        addEventListener(type: 'install' | 'activate', callback: (event: PolicyLifecycle) => void): void;
        addEventListener(type: 'message', callback: (event: PolicyMessage) => void): void;
        addEventListener(type: 'fetch', callback: (event: PolicyFetch) => void): void;
    };
    // One scoped streaming policy: the isolation headers, and no file from the browser's cache without asking the site.
    const scope = new URL(workerScope.registration.scope);
    let replaces = false;
    function eligible(url: URL) {
        return url.origin === scope.origin && url.pathname.startsWith(scope.pathname);
    }
    // A changed worker takes over at once when only one starting window is open. Otherwise it waits, because taking over would end
    // the machine that runs in a window: a window that plays holds the lock, and pages from before the lock can only be counted.
    async function takeOver() {
        const windows = await workerScope.clients.matchAll({ type: 'window', includeUncontrolled: true });
        if (windows.filter(window => eligible(new URL(window.url))).length > 1) return false;
        if ((await navigator.locks.query()).held?.some(lock => lock.name === 'workshop-playing:' + scope.pathname)) return false;
        replaces = workerScope.registration.active !== null;
        await workerScope.skipWaiting();
        return true;
    }
    workerScope.addEventListener('install', event => event.waitUntil(takeOver()));
    workerScope.addEventListener('activate', event => event.waitUntil((async () => {
        await workerScope.clients.claim();
        if (!replaces) return;
        // The window has files that came past the old worker, so it loads again through this one. The navigation is not awaited: its
        // own request is held until this activation ends.
        for (const window of await workerScope.clients.matchAll({ type: 'window' })) {
            const url = new URL(window.url); url.hash = '';
            window.navigate(url.href).catch((error: unknown) => console.error(error));
        }
    })()));
    workerScope.addEventListener('message', event => event.waitUntil((async () => {
        const port = event.ports[0];
        try {
            if (event.ports.length !== 1 || (event.data === null || typeof event.data !== 'object' || !('policyRequest' in event.data) || event.data.policyRequest !== true) ||
                !event.source || !eligible(new URL(event.source.url))) return;
            port.postMessage({ policyReady: true, takesOver: await takeOver() });
        } finally { for (const owned of event.ports) owned.close(); }
    })()));
    workerScope.addEventListener('fetch', event => {
        const request = event.request;
        if (request.method !== 'GET' || !eligible(new URL(request.url))) return;
        event.respondWith((async () => {
            // A deployment replaces files under the same names, and Pages lets a browser keep them for ten minutes. Asking each time
            // costs a short answer when nothing has changed, and keeps the files of two builds apart. The address is asked for, not the
            // request itself: Chrome may answer that one with a copy that it took from its cache while this worker started.
            const response = await fetch(request.url, { redirect: 'error', cache: 'no-cache', signal: request.signal });
            if (response.redirected || !response.url || !eligible(new URL(response.url)) ||
                response.type === 'opaque' || response.type === 'opaqueredirect' || response.type === 'error')
                throw new Error('Unsupported Workshop isolation response.');
            if (!response.ok) return response;
            const headers = new Headers(response.headers);
            headers.set('Cache-Control', 'no-cache');
            headers.set('Cross-Origin-Opener-Policy', 'same-origin');
            headers.set('Cross-Origin-Embedder-Policy', 'require-corp');
            headers.set('Cross-Origin-Resource-Policy', 'same-origin');
            return new Response(response.body, { status: response.status, statusText: response.statusText, headers });
        })());
    });
})();
