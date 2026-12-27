// The app's shell, kept on the device. precache.json lists every file of the build with its
// SHA-256. At install each one is fetched and checked against the list before it is stored, into a
// cache named after the build; a file that is missing, cut off or changed on the way fails the
// install, and the build already on the device stays in charge. From then on the app is answered
// from that cache alone: a bad network cannot hold up a start. A new build takes over only once
// all of its files are stored and checked.
const BUILD = '20261227-2032-849b79c';
const CACHE = 'fwassist-shell-' + BUILD;
const SCOPE = new URL('./', self.location.href);
// How many files are fetched side by side; a phone's browser does not take a hundred at once well.
const PARALLEL = 6;

const hex = buffer => [...new Uint8Array(buffer)].map(b => b.toString(16).padStart(2, '0')).join('');

// Tells the open pages how far the download is. That is for show only: it never fails an install.
async function tell(done, total) {
  const pages = await self.clients.matchAll({ includeUncontrolled: true }).catch(() => []);
  for (const page of pages) page.postMessage({ type: 'install', build: BUILD, done, total });
}

async function fetchChecked(cache, path, sha) {
  const response = await fetch(new Request(new URL(path, SCOPE), { cache: 'no-store' }));
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
  const body = await response.arrayBuffer();
  if (hex(await crypto.subtle.digest('SHA-256', body)) !== sha) throw new Error(`${path}: Prüfsumme stimmt nicht`);
  const headers = new Headers();
  for (const name of ['content-type', 'cross-origin-embedder-policy', 'cross-origin-opener-policy']) {
    if (response.headers.has(name)) headers.set(name, response.headers.get(name));
  }

  await cache.put(new URL(path, SCOPE), new Response(body, { status: 200, headers }));
}

self.addEventListener('install', event => event.waitUntil((async () => {
  const listed = await fetch(new URL('precache.json?b=' + BUILD, SCOPE), { cache: 'no-store' });
  if (!listed.ok) throw new Error(`precache.json: ${listed.status}`);
  const text = await listed.text();
  const list = JSON.parse(text);
  if (list.build !== BUILD) throw new Error('precache.json gehört zu einer anderen Version');

  // Started over each time: what an install that broke off left behind is not trusted.
  await caches.delete(CACHE);
  const cache = await caches.open(CACHE);
  try {
    const todo = Object.entries(list.files);
    const total = todo.length;
    let done = 0;
    await Promise.all(Array.from({ length: PARALLEL }, async () => {
      for (let next = todo.pop(); next; next = todo.pop()) {
        await fetchChecked(cache, next[0], next[1]);
        await tell(++done, total);
      }
    }));
    // Last, so that a cache holding the list is a whole one.
    await cache.put(new URL('precache.json', SCOPE), new Response(text, { headers: { 'content-type': 'application/json' } }));
  } catch (e) {
    await caches.delete(CACHE);
    throw e;
  }

  await self.skipWaiting();
})()));

self.addEventListener('activate', event => event.waitUntil((async () => {
  for (const name of await caches.keys()) {
    if (name.startsWith('fwassist-shell-') && name !== CACHE) await caches.delete(name);
  }
  await self.clients.claim();
})()));

// Opened once for as long as this worker lives, not once per request: a start asks for a hundred
// files, and after the phone was restarted each of them took Safari a long time to answer.
let shell;
const openShell = () => shell ??= caches.open(CACHE).catch(e => { shell = undefined; throw e; });

// What answering took, for the TEST panel: a slow start has to be told apart from a slow phone.
const answered = [];
let missed = 0;

self.addEventListener('message', event => {
  if (event.data === 'build') event.source.postMessage({ build: BUILD });
  if (event.data === 'stats') event.ports[0]?.postMessage({ answered, missed });
});

self.addEventListener('fetch', event => {
  const url = new URL(event.request.url);
  if (event.request.method !== 'GET' || url.origin !== SCOPE.origin || !url.pathname.startsWith(SCOPE.pathname)) return;
  const path = url.pathname.slice(SCOPE.pathname.length);
  // Kartenpakete are data, not part of the shell: they go to the network and are stored by the app.
  if (path.startsWith('packs/')) return;
  event.respondWith((async () => {
    const begun = performance.now();
    const cache = await openShell();
    const opened = performance.now();
    const key = new URL(path === '' ? 'index.html' : path, SCOPE);
    const hit = await cache.match(key);
    if (answered.length < 400) answered.push({ path, at: Date.now(), open: opened - begun, match: performance.now() - opened });
    if (!hit) missed++;
    return hit ?? fetch(event.request);
  })());
});
