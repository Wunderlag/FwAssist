// The app's shell, kept on the device. Every file of the build is fetched when this worker is
// installed, into a cache named after the build, and from then on the app is answered from that
// cache alone: a bad network cannot hold up a start. A new build installs beside the old one and
// takes over only once all of its files are stored; a download that breaks off leaves the old one.
const BUILD = '__BUILD__';
const CACHE = 'fwassist-shell-' + BUILD;
const SCOPE = new URL('./', self.location.href);

self.addEventListener('install', event => event.waitUntil((async () => {
  const list = await (await fetch(new URL('precache.json?b=' + BUILD, SCOPE), { cache: 'no-store' })).json();
  const cache = await caches.open(CACHE);
  await cache.addAll(list.map(path => new Request(new URL(path, SCOPE), { cache: 'no-store' })));
  await self.skipWaiting();
})()));

self.addEventListener('activate', event => event.waitUntil((async () => {
  for (const name of await caches.keys()) {
    if (name.startsWith('fwassist-shell-') && name !== CACHE) await caches.delete(name);
  }
  await self.clients.claim();
})()));

self.addEventListener('message', event => {
  if (event.data === 'build') event.source.postMessage({ build: BUILD });
});

self.addEventListener('fetch', event => {
  const url = new URL(event.request.url);
  if (event.request.method !== 'GET' || url.origin !== SCOPE.origin || !url.pathname.startsWith(SCOPE.pathname)) return;
  const path = url.pathname.slice(SCOPE.pathname.length);
  // Kartenpakete are data, not part of the shell: they go to the network and are stored by the app.
  if (path.startsWith('packs/')) return;
  event.respondWith((async () => {
    const cache = await caches.open(CACHE);
    const key = new URL(path === '' ? 'index.html' : path, SCOPE);
    return await cache.match(key) ?? fetch(event.request);
  })());
});
