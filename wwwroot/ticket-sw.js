const CACHE_NAME = "stageup-ticket-v1";
const CORE_ASSETS = [
    "/lib/bootstrap/dist/css/bootstrap.min.css",
    "/js/ticket.js"
];

self.addEventListener("install", event => {
    event.waitUntil(
        caches.open(CACHE_NAME)
            .then(cache => cache.addAll(CORE_ASSETS))
            .then(() => self.skipWaiting())
    );
});

self.addEventListener("activate", event => {
    event.waitUntil(
        caches.keys()
            .then(keys => Promise.all(keys
                .filter(key => key.startsWith("stageup-ticket-") && key !== CACHE_NAME)
                .map(key => caches.delete(key))))
            .then(() => self.clients.claim())
    );
});

self.addEventListener("message", event => {
    if (event.data?.type !== "CACHE_TICKET") return;

    const { token, pageUrl, qrUrl, logoUrl } = event.data;
    const urls = [pageUrl, qrUrl, logoUrl].filter(Boolean);

    event.waitUntil((async () => {
        let ok = true;
        try {
            const cache = await caches.open(CACHE_NAME);
            for (const url of urls) {
                const request = new Request(url, { credentials: "same-origin" });
                const response = await fetch(request);
                if (!response.ok) throw new Error(`Could not cache ${url}`);
                await cache.put(request, response);
            }
        } catch (error) {
            ok = false;
            console.error("Ticket cache failed:", error);
        }

        event.source?.postMessage({ type: "TICKET_CACHED", token, ok });
    })());
});

self.addEventListener("fetch", event => {
    const request = event.request;
    if (request.method !== "GET") return;

    const url = new URL(request.url);
    if (url.origin !== self.location.origin) return;

    const isTicketPage = request.mode === "navigate" && /^\/Ticket\/[^/]+\/?$/i.test(url.pathname);
    const isTicketQr = /^\/Ticket\/QrImage\/[^/]+\/?$/i.test(url.pathname);
    const isTicketAsset = CORE_ASSETS.includes(url.pathname);
    if (!isTicketPage && !isTicketQr && !isTicketAsset) return;

    event.respondWith((async () => {
        const cache = await caches.open(CACHE_NAME);

        if (isTicketAsset) {
            const cachedAsset = await cache.match(request);
            if (cachedAsset) return cachedAsset;
        }

        try {
            const response = await fetch(request);
            if (response.ok) await cache.put(request, response.clone());
            return response;
        } catch (_) {
            const cachedResponse = await cache.match(request);
            if (cachedResponse) return cachedResponse;
            throw _;
        }
    })());
});
