const CACHE_PREFIX = 'yike-focus-web-';
const CACHE = `${CACHE_PREFIX}v0.10.6`;
const root = new URL('./', self.location.href);
const page = new URL('index.html', root);
const resources = [page.href, new URL('manifest.webmanifest', root).href, new URL('assets/yike-icon.png', root).href];

self.addEventListener('install', (event) => {
  event.waitUntil(caches.open(CACHE).then((cache) => cache.addAll(resources)).then(() => self.skipWaiting()));
});

self.addEventListener('activate', (event) => {
  event.waitUntil(caches.keys().then((keys) => Promise.all(keys
    .filter((key) => key.startsWith(CACHE_PREFIX) && key !== CACHE)
    .map((key) => caches.delete(key)))).then(() => self.clients.claim()));
});

self.addEventListener('fetch', (event) => {
  const request = event.request;
  const url = new URL(request.url);
  if (request.method !== 'GET' || url.origin !== root.origin) return;
  if (request.mode === 'navigate' && (url.pathname === root.pathname || url.pathname === page.pathname)) {
    event.respondWith((async () => {
      const cache = await caches.open(CACHE);
      try {
        const response = await fetch(request);
        if (response.ok) {
          await cache.put(page.href, response.clone()).catch(() => {});
          return response;
        }
        return (await cache.match(page.href)) ?? response;
      } catch {
        return (await cache.match(page.href)) ?? Response.error();
      }
    })());
  } else if (resources.includes(url.href)) {
    event.respondWith(caches.open(CACHE).then((cache) => cache.match(request)).then((hit) => hit ?? fetch(request)));
  }
});
