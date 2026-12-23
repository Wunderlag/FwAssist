// Starts FwAssist in the browser and keeps its files on the device.
//
// .NET in the browser has a file system in memory only, so what the app writes under /data would
// be gone with the page. Before the app starts, everything stored in the site's private storage
// (OPFS) is copied into /data; while it runs, what changed there is copied back. A list of the
// stored files with their sizes is written last, and only what that list names is taken back at
// the next start, so a copy cut off half-way is never taken for a whole file.
import { dotnet } from './_framework/dotnet.js';

// build.json is written by scripts/web-spike/build.sh; this file is named in the import map with
// its hash, so the build cannot be stamped into it.
const BUILD = await fetch('build.json').then(r => r.json()).then(j => j.build).catch(() => 'unbekannt');
const DATA = '/data';
const STORE = 'fwassist-data';
const started = performance.now();

const state = {
  errors: [],
  restoredFiles: 0,
  restoredBytes: 0,
  restoreMs: null,
  dropped: [],
  runtimeMs: null,
  appMs: null,
  persisted: null,
  savedAt: null,
  saving: false,
  hadShell: !!navigator.serviceWorker?.controller,
};

const $ = id => document.getElementById(id);
const mb = bytes => (bytes / 1048576).toFixed(1).replace('.', ',') + ' MB';
const sec = ms => (ms / 1000).toFixed(1).replace('.', ',') + ' s';

function fail(what, error) {
  const text = `${what}: ${error?.stack || error?.message || error}`;
  if (state.errors.length < 20) state.errors.push(text);
  if ($('boot').style.display !== 'none') {
    $('boot-status').textContent = 'Start fehlgeschlagen. Bitte den Text unten melden.';
    $('boot-error').textContent = state.errors.join('\n\n');
  }
}

addEventListener('error', e => fail('Fehler', e.error ?? e.message));
addEventListener('unhandledrejection', e => fail('Fehler', e.reason));

let toastTimer;
function toast(text) {
  $('toast').textContent = text;
  $('toast').style.display = 'block';
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { $('toast').style.display = 'none'; }, 3000);
}

// ---- The shell: the app's own files, kept by the service worker ----

if ('serviceWorker' in navigator) {
  navigator.serviceWorker.register('sw.js').catch(e => fail('Offline-Hülle', e));
  if (!state.hadShell) {
    navigator.serviceWorker.ready.then(() => toast('App ist jetzt ohne Netz startbar'));
  } else {
    // A newer build has been stored whole and has taken over; this page still runs the old one.
    navigator.serviceWorker.addEventListener('controllerchange', () => toast('Neue Version geladen. App schließen und neu öffnen.'));
  }
}

async function shellStatus() {
  if (!('serviceWorker' in navigator)) return 'nicht verfügbar (kein Service Worker)';
  const registration = await navigator.serviceWorker.getRegistration();
  if (!registration) return 'nicht eingerichtet';
  const names = (await caches.keys()).filter(n => n.startsWith('fwassist-shell-'));
  const parts = [];
  for (const name of names) {
    parts.push(`${name.slice('fwassist-shell-'.length)}: ${(await (await caches.open(name)).keys()).length} Dateien`);
  }
  const worker = registration.active ? 'aktiv' : registration.installing ? 'wird geladen' : 'wartet';
  const controlled = navigator.serviceWorker.controller ? 'ja' : 'nein (erst nach dem nächsten Öffnen)';
  return `${worker}, steuert diese Seite: ${controlled}\n  gespeichert: ${parts.join('; ') || 'nichts'}`;
}

// ---- The data: /data in memory, copied from and to OPFS ----

const worker = new Worker('opfs-worker.js');
const waiting = new Map();
let nextId = 1;
worker.onmessage = ({ data }) => {
  const { resolve, reject } = waiting.get(data.id);
  waiting.delete(data.id);
  if (data.error) reject(new Error(data.error)); else resolve();
};
worker.onerror = e => fail('Speicher', e.message);

function store(message, transfer = []) {
  return new Promise((resolve, reject) => {
    const id = nextId++;
    waiting.set(id, { resolve, reject });
    worker.postMessage({ ...message, id }, transfer);
  });
}

let FS;
let saved = new Map(); // path under /data -> { size, stamp }

function makeFolders(path) {
  let at = '';
  for (const part of path.split('/').slice(1, -1)) {
    at += '/' + part;
    try { FS.mkdir(at); } catch { /* exists */ }
  }
}

async function fileAt(dir, path) {
  const parts = path.split('/');
  const name = parts.pop();
  for (const part of parts) dir = await dir.getDirectoryHandle(part);
  return (await dir.getFileHandle(name)).getFile();
}

async function listStored(dir, prefix, out) {
  for await (const [name, handle] of dir.entries()) {
    if (handle.kind === 'directory') await listStored(handle, prefix + name + '/', out);
    else out.push(prefix + name);
  }
  return out;
}

async function restore() {
  const begun = performance.now();
  try { FS.mkdir(DATA); } catch { /* exists */ }
  let root;
  let listed = {};
  try {
    root = await (await navigator.storage.getDirectory()).getDirectoryHandle(STORE, { create: true });
    listed = JSON.parse(await (await fileAt(root, 'manifest.json')).text()).files ?? {};
  } catch (e) {
    if (e.name !== 'NotFoundError') fail('Gespeicherte Daten lesen', e);
  }

  for (const [path, size] of Object.entries(listed)) {
    try {
      const file = await fileAt(root, 'files/' + path);
      if (file.size !== size) throw new Error(`${file.size} statt ${size} Bytes`);
      const target = `${DATA}/${path}`;
      makeFolders(target);
      FS.writeFile(target, new Uint8Array(await file.arrayBuffer()));
      const stat = FS.stat(target);
      saved.set(path, { size, stamp: +stat.mtime });
      state.restoredFiles++;
      state.restoredBytes += size;
    } catch (e) {
      state.dropped.push(`${path} (${e.message})`);
    }
  }

  state.restoreMs = performance.now() - begun;

  // What a copy that was cut off left behind is not on the list; it only takes up room.
  if (root) {
    try {
      const files = await root.getDirectoryHandle('files', { create: true });
      for (const path of await listStored(files, '', [])) {
        if (!(path in listed)) await store({ op: 'remove', path: 'files/' + path });
      }
    } catch (e) {
      fail('Speicher aufräumen', e);
    }
  }
}

// Names with a leading dot are the app's downloads and staging folders: not yet checked, so not kept.
function walk(folder, prefix, out) {
  for (const name of FS.readdir(folder)) {
    if (name.startsWith('.')) continue;
    const path = `${folder}/${name}`;
    const stat = FS.stat(path);
    if (FS.isDir(stat.mode)) walk(path, prefix + name + '/', out);
    else out.set(prefix + name, { size: stat.size, stamp: +stat.mtime });
  }
  return out;
}

async function save() {
  if (state.saving) return;
  const now = walk(DATA, '', new Map());
  const changed = [...now].filter(([path, f]) => {
    const old = saved.get(path);
    return !old || old.size !== f.size || old.stamp !== f.stamp;
  });
  const removed = [...saved.keys()].filter(path => !now.has(path));
  if (changed.length === 0 && removed.length === 0) return;

  state.saving = true;
  try {
    let bytes = 0;
    for (const [path] of changed) {
      const data = FS.readFile(`${DATA}/${path}`);
      const buffer = data.byteLength === data.buffer.byteLength ? data.buffer : data.slice().buffer;
      bytes += data.byteLength;
      await store({ op: 'write', path: 'files/' + path, buffer }, [buffer]);
    }
    for (const path of removed) await store({ op: 'remove', path: 'files/' + path });

    const list = JSON.stringify({ files: Object.fromEntries([...now].map(([path, f]) => [path, f.size])) });
    const buffer = new TextEncoder().encode(list).buffer;
    await store({ op: 'write', path: 'manifest.json', buffer }, [buffer]);
    saved = now;
    state.savedAt = new Date();
    toast(changed.length > 0 ? `Auf dem Gerät gesichert (${mb(bytes)})` : 'Auf dem Gerät gelöscht');
  } catch (e) {
    fail('Sichern auf dem Gerät', e);
    toast('Sichern fehlgeschlagen, siehe TEST');
  } finally {
    state.saving = false;
  }
}

// ---- Diagnose: what Safari gave this site, readable without a Mac ----

async function report() {
  const lines = [];
  const add = (label, value) => lines.push(`${label}: ${value}`);
  const standalone = matchMedia('(display-mode: standalone)').matches || navigator.standalone === true;
  add('Version', BUILD);
  add('Adresse', location.origin + location.pathname);
  add('Geöffnet als', standalone ? 'App vom Home-Bildschirm' : 'Seite im Browser');
  add('Netz', navigator.onLine ? 'verbunden' : 'getrennt');
  add('Start', `Laufzeit nach ${state.runtimeMs === null ? '?' : sec(state.runtimeMs)}, App nach ${state.appMs === null ? '?' : sec(state.appMs)}`);
  // Where a slow start went: until this script ran, until the last file of the runtime had
  // arrived, and what is left of "Laufzeit" is the browser compiling and .NET starting.
  const files = performance.getEntriesByType('resource').filter(r => r.name.includes('/_framework/') && r.responseEnd <= started + (state.runtimeMs ?? Infinity));
  const loaded = files.reduce((latest, r) => Math.max(latest, r.responseEnd), started) - started;
  add('Start im Einzelnen', `Seite bis Skript ${sec(started)}, ${files.length} Dateien der Laufzeit da nach ${sec(loaded)}, danach Übersetzen und Starten ${state.runtimeMs === null ? '?' : sec(Math.max(0, state.runtimeMs - loaded))}`);
  try { add('Offline-Hülle', await shellStatus()); } catch (e) { add('Offline-Hülle', 'Fehler: ' + e.message); }
  try {
    const persisted = await navigator.storage?.persisted?.();
    add('Dauerhafter Speicher', persisted === undefined ? 'unbekannt' : persisted ? 'gewährt' : 'nicht gewährt');
    const estimate = await navigator.storage?.estimate?.();
    if (estimate) add('Speicher der Seite', `${mb(estimate.usage ?? 0)} belegt von ${mb(estimate.quota ?? 0)}`);
  } catch (e) {
    add('Speicher', 'Fehler: ' + e.message);
  }
  add('Beim Start zurückgeholt', `${state.restoredFiles} Dateien, ${mb(state.restoredBytes)}, in ${state.restoreMs === null ? '?' : sec(state.restoreMs)}`);
  if (state.dropped.length > 0) add('Verworfen (beschädigt)', state.dropped.join(', '));
  let total = 0;
  for (const f of saved.values()) total += f.size;
  add('Gesichert', `${saved.size} Dateien, ${mb(total)}${state.savedAt ? ', zuletzt ' + state.savedAt.toLocaleTimeString('de-DE') : ''}${state.saving ? ' (läuft gerade)' : ''}`);
  for (const path of [...saved.keys()].sort()) lines.push(`  ${path} (${mb(saved.get(path).size)})`);
  let settings = 0;
  try { settings = (localStorage.getItem('fwassist.settings') ?? '').length + (localStorage.getItem('fwassist.device-only') ?? '').length; } catch { /* blocked */ }
  add('Einstellungen', `${settings} Zeichen`);
  add('Fehler', state.errors.length === 0 ? 'keine' : '\n' + state.errors.join('\n'));
  add('Gerät', navigator.userAgent);
  add('Bildschirm', `${innerWidth} × ${innerHeight}, Faktor ${devicePixelRatio}`);
  add('Zeit', new Date().toLocaleString('de-DE'));
  return lines.join('\n');
}

$('diag-open').addEventListener('click', async () => {
  $('diag-text').textContent = 'Wird gelesen …';
  $('diag').classList.add('open');
  $('diag-text').textContent = await report();
});
$('diag-close').addEventListener('click', () => $('diag').classList.remove('open'));
$('diag-copy').addEventListener('click', async () => {
  try {
    await navigator.clipboard.writeText($('diag-text').textContent);
    toast('Kopiert');
  } catch {
    getSelection().selectAllChildren($('diag-text'));
    toast('Text ist markiert, bitte von Hand kopieren');
  }
});
$('diag-reset').addEventListener('click', async () => {
  if (!confirm('App, Karten und Einstellungen von diesem Gerät löschen? Danach lädt die Seite neu und braucht Netz.')) return;
  clearInterval(saveTimer);
  state.saving = true;
  try {
    for (const registration of await navigator.serviceWorker?.getRegistrations?.() ?? []) await registration.unregister();
    for (const name of await caches.keys()) await caches.delete(name);
    worker.terminate();
    await (await navigator.storage.getDirectory()).removeEntry(STORE, { recursive: true }).catch(() => {});
    localStorage.clear();
  } finally {
    location.reload();
  }
});

// ---- Start ----

let saveTimer;
try {
  try { state.persisted = await navigator.storage?.persist?.(); } catch { /* Safari decides by itself */ }

  const runtime = await dotnet.withDiagnosticTracing(false).create();
  FS = runtime.Module.FS;
  state.runtimeMs = performance.now() - started;

  $('boot-status').textContent = 'Gespeicherte Daten werden geholt …';
  await restore();

  saveTimer = setInterval(() => { save(); }, 1500);
  document.addEventListener('visibilitychange', () => { if (document.hidden) save(); });

  // Avalonia puts its canvas into #out once the first view is up.
  new MutationObserver((_, observer) => {
    if ($('out').querySelector('canvas')) {
      observer.disconnect();
      state.appMs = performance.now() - started;
      setTimeout(() => { $('boot').style.display = 'none'; }, 300);
    }
  }).observe($('out'), { childList: true, subtree: true });

  $('boot-status').textContent = 'App startet …';
  await runtime.runMain(runtime.getConfig().mainAssemblyName, [location.origin + location.pathname]);
} catch (e) {
  fail('Start', e);
}
