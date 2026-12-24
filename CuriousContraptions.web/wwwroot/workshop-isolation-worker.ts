(() => {
    interface PolicyMessage { data: unknown; source: { url: string } | null; ports: MessagePort[]; waitUntil(task: Promise<unknown>): void; }
    interface PolicyFetch { request: Request; respondWith(response: Promise<Response>): void; }
    interface PolicyLifecycle { waitUntil(task: Promise<unknown>): void; }
    const workerScope = self as unknown as {
        registration: { scope: string }; skipWaiting(): Promise<void>;
        clients: { claim(): Promise<void>; matchAll(options: { type: 'window'; includeUncontrolled: true }): Promise<{ url: string }[]> };
        addEventListener(type: 'activate', callback: (event: PolicyLifecycle) => void): void;
        addEventListener(type: 'message', callback: (event: PolicyMessage) => void): void;
        addEventListener(type: 'fetch', callback: (event: PolicyFetch) => void): void;
    };
    // One scoped streaming policy: the isolation headers, and no file from the browser's cache without asking the site.
    const scope = new URL(workerScope.registration.scope);
    function eligible(url: URL) {
        return url.origin === scope.origin && url.pathname.startsWith(scope.pathname);
    }
    // A changed worker waits until a starting page asks for it; that page then loads itself again. Taking over ends the machine that
    // runs in another window, so the worker goes on waiting while there are two.
    async function takeOver() {
        const windows = await workerScope.clients.matchAll({ type: 'window', includeUncontrolled: true });
        if (windows.filter(window => eligible(new URL(window.url))).length > 1) return false;
        await workerScope.skipWaiting();
        return true;
    }
    workerScope.addEventListener('activate', event => event.waitUntil(workerScope.clients.claim()));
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
