// Keeps the app itself on the device, so that it opens without a network. Data is never stored here:
// what the scan page needs offline is kept by the page.
const CACHE = 'floor-1';

self.addEventListener('install', (event) => {
  event.waitUntil((async () => {
    const cache = await caches.open(CACHE);
    const page = await fetch('/', { cache: 'reload' });
    const html = await page.clone().text();
    await cache.put('/', page);
    await cache.addAll([...html.matchAll(/(?:src|href)="(\/assets\/[^"]+)"/g)].map((m) => m[1]));
    await self.skipWaiting();
  })());
});
self.addEventListener('activate', (event) => event.waitUntil(self.clients.claim()));

self.addEventListener('fetch', (event) => {
  const url = new URL(event.request.url);
  if (event.request.method !== 'GET' || url.origin !== location.origin || /^\/(api|hub|health)/.test(url.pathname)) return;
  if (event.request.mode === 'navigate') {
    event.respondWith((async () => {
      const cache = await caches.open(CACHE);
      try {
        const page = await fetch(event.request);
        if (page.ok && (page.headers.get('content-type') ?? '').includes('text/html')) await cache.put('/', page.clone());
        return page;
      } catch { return (await cache.match('/')) ?? Response.error(); }
    })());
  } else if (url.pathname.startsWith('/assets/')) {
    // File names change with their content, so a stored file can never be out of date.
    event.respondWith((async () => {
      const cache = await caches.open(CACHE);
      const known = await cache.match(event.request);
      if (known) return known;
      const file = await fetch(event.request);
      if (file.ok) await cache.put(event.request, file.clone());
      return file;
    })());
  }
});
