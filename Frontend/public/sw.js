/*
 * Koala's service worker. It does two things:
 * 1. Shows Koala's own offline page instead of the browser's when there's no internet.
 * 2. Keeps that offline page in the board's color, by caching the favicon and theme color.
 *
 * It deliberately doesn't cache the app itself: pages always come from the network, so a
 * new deploy is never hidden behind an old cached version.
 */

const CACHE = "koala-offline-v2";
const OFFLINE_URL = "/offline.html";
const THEME_URL = "/offline-theme.css";
const REFRESH_INTERVAL_MS = 60 * 60 * 1000;
/** What the offline page itself loads; served from the cache when there's no network. */
const OFFLINE_ASSETS = [OFFLINE_URL, "/favicon.svg"];

let lastRefresh = 0;

/** Caches the offline page, the favicon and the board color it is shown in. */
async function refreshOfflineAssets() {
  lastRefresh = Date.now();
  const cache = await caches.open(CACHE);
  await cache.addAll(OFFLINE_ASSETS);

  try {
    const manifest = await (await fetch("/manifest.webmanifest")).json();
    if (/^#[0-9a-f]{3,8}$/i.test(manifest.theme_color)) {
      await cache.put(
        THEME_URL,
        new Response(`:root{--board-primary:${manifest.theme_color}}`, {
          headers: { "Content-Type": "text/css" },
        }),
      );
    }
  } catch {
    // Keep the color cached last time, or the default in the offline page.
  }
}

self.addEventListener("install", (event) => {
  event.waitUntil(refreshOfflineAssets());
  self.skipWaiting();
});

self.addEventListener("activate", (event) => {
  event.waitUntil(
    (async () => {
      const keys = await caches.keys();
      await Promise.all(
        keys.filter((key) => key !== CACHE).map((key) => caches.delete(key)),
      );
      await self.clients.claim();
    })(),
  );
});

self.addEventListener("fetch", (event) => {
  const { request } = event;
  const url = new URL(request.url);
  if (url.origin !== self.location.origin) return;

  if (url.pathname === THEME_URL) {
    event.respondWith(
      caches
        .match(THEME_URL)
        .then(
          (cached) =>
            cached ??
            new Response("", { headers: { "Content-Type": "text/css" } }),
        ),
    );
    return;
  }

  // The koala image on the offline page: from the network when possible, else from the cache.
  if (request.mode !== "navigate") {
    if (request.method === "GET" && OFFLINE_ASSETS.includes(url.pathname)) {
      event.respondWith(
        fetch(request).catch(async () => {
          const cached = await caches.match(url.pathname);
          return cached ?? Response.error();
        }),
      );
    }
    return;
  }

  event.respondWith(
    (async () => {
      try {
        const response = await fetch(request);
        if (Date.now() - lastRefresh > REFRESH_INTERVAL_MS) {
          event.waitUntil(refreshOfflineAssets().catch(() => {}));
        }
        return response;
      } catch {
        return (
          (await caches.match(OFFLINE_URL)) ??
          new Response("Offline", { status: 503 })
        );
      }
    })(),
  );
});
