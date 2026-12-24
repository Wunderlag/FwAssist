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
  keptBytes: 0,
  adopted: false,
  migrated: false,
  listsDamaged: 0,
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

// Something went wrong that the app can go on without: kept for the report, not shown at the start.
function note(what, error) {
  const text = `${what}: ${error?.stack || error?.message || error}`;
  if (state.errors.length < 20) state.errors.push(text);
}

function fail(what, error) {
  note(what, error);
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
//
// Two lists of the stored files are kept and written in turn, each with a number that counts up.
// A write cut off half-way damages one of them at most, and the other still names every file.
// Each file is listed with its size and, where it is read back into memory, its SHA-256.
//
// A Wehr's documents are "cold": up to a gigabyte that must not fill the page's memory. Once a
// document is stored, its copy under /data is cut to an empty file of the same name, which is all
// the app needs to know that it has it; the viewer reads the stored copy (services.js).

const LISTS = ['manifest-a.json', 'manifest-b.json'];
const isCold = path => path.startsWith('documents/') && !path.endsWith('.json');
// What the app is still writing: its downloads and staging folders, and files before their rename.
const isUnfinished = name => name.startsWith('.') || name.endsWith('.tmp');

const worker = new Worker('opfs-worker.js');
const waiting = new Map();
let nextId = 1;
worker.onmessage = ({ data }) => {
  const { resolve, reject } = waiting.get(data.id);
  waiting.delete(data.id);
  if (data.error) reject(new Error(data.error)); else resolve(data);
};
worker.onerror = e => note('Speicher', e.message);

function store(message, transfer = []) {
  return new Promise((resolve, reject) => {
    const id = nextId++;
    waiting.set(id, { resolve, reject });
    worker.postMessage({ ...message, id }, transfer);
  });
}

let FS;
let saved = new Map(); // path under /data -> { size, sha, stamp, cold }
let listNumber = 0;

const hex = buffer => [...new Uint8Array(buffer)].map(b => b.toString(16).padStart(2, '0')).join('');
const sha256 = async buffer => hex(await crypto.subtle.digest('SHA-256', buffer));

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

// The newer of the two lists that can be read; null when neither can.
async function readList(root) {
  let best = null;
  let damaged = 0;
  let found = 0;
  for (const name of LISTS) {
    let text;
    try {
      text = await (await fileAt(root, name)).text();
    } catch (e) {
      if (e.name !== 'NotFoundError') damaged++;
      continue;
    }

    found++;
    try {
      const list = JSON.parse(text);
      if (typeof list.number !== 'number' || typeof list.files !== 'object' || list.files === null) throw new Error('unvollständig');
      if (!best || list.number > best.number) best = list;
    } catch {
      damaged++;
    }
  }

  state.listsDamaged = damaged;
  return { list: best, found };
}

async function restore() {
  const begun = performance.now();
  try { FS.mkdir(DATA); } catch { /* exists */ }
  let root;
  let files;
  let listed = null;
  try {
    root = await (await navigator.storage.getDirectory()).getDirectoryHandle(STORE, { create: true });
    files = await root.getDirectoryHandle('files', { create: true });
    const { list } = await readList(root);
    if (list) {
      listNumber = list.number;
      listed = list.files;
    } else {
      // The first builds kept one list, of sizes only; it is replaced by the two at the next write.
      try {
        const first = JSON.parse(await (await fileAt(root, 'manifest.json')).text()).files;
        listed = Object.fromEntries(Object.entries(first).map(([path, size]) => [path, { size, sha: null }]));
        state.migrated = true;
      } catch { /* none, or not readable: handled below */ }
    }
  } catch (e) {
    note('Gespeicherte Daten lesen', e);
  }

  let onDevice = [];
  if (files) {
    try { onDevice = await listStored(files, '', []); } catch (e) { note('Gespeicherte Daten lesen', e); }
  }

  // Neither list can be read, yet files are there: they are taken as they are instead of thrown
  // away. Without a network they could not be fetched again, and each is checked again where it
  // is used: a Kartenpaket against its own pack.json, a document against its Wehr's index.
  if (!listed && onDevice.length > 0) {
    state.adopted = true;
    listed = Object.fromEntries(onDevice.map(path => [path, null]));
  }

  for (const [path, entry] of Object.entries(listed ?? {})) {
    try {
      const file = await fileAt(root, 'files/' + path);
      if (entry && file.size !== entry.size) throw new Error(`${file.size} statt ${entry.size} Bytes`);
      const target = `${DATA}/${path}`;
      makeFolders(target);
      const cold = isCold(path);
      let sha = entry?.sha ?? null;
      if (cold) {
        FS.writeFile(target, new Uint8Array(0));
      } else {
        const buffer = await file.arrayBuffer();
        const found = await sha256(buffer);
        if (sha && sha !== found) throw new Error('Prüfsumme stimmt nicht');
        sha = found;
        FS.writeFile(target, new Uint8Array(buffer));
        state.restoredBytes += file.size;
      }

      saved.set(path, { size: file.size, sha, stamp: +FS.stat(target).mtime, cold });
      state.restoredFiles++;
      state.keptBytes += file.size;
    } catch (e) {
      state.dropped.push(`${path} (${e.message})`);
    }
  }

  state.restoreMs = performance.now() - begun;

  // What a copy that was cut off left behind is not on the list; it only takes up room. A file that
  // failed its check goes too: kept, it would fail again at every start and never be loaded anew.
  for (const path of onDevice) {
    if (!saved.has(path)) await store({ op: 'remove', path: 'files/' + path }).catch(e => note('Speicher aufräumen', e));
  }

  // Both lists are written anew wherever one was missing or unreadable, so the next damage
  // meets two good ones again.
  if (state.dropped.length > 0 || state.adopted || state.migrated || state.listsDamaged > 0) {
    await writeList().then(writeList).catch(e => note('Sichern auf dem Gerät', e));
    if (state.migrated) await store({ op: 'remove', path: 'manifest.json' }).catch(() => {});
  }

  if (state.dropped.length > 0 || state.adopted) toast('Gespeicherte Daten waren beschädigt. Siehe STATUS.');
}

function walk(folder, prefix, out) {
  for (const name of FS.readdir(folder)) {
    if (name === '.' || name === '..' || isUnfinished(name)) continue;
    const path = `${folder}/${name}`;
    const stat = FS.stat(path);
    if (FS.isDir(stat.mode)) walk(path, prefix + name + '/', out);
    else out.set(prefix + name, { size: stat.size, stamp: +stat.mtime });
  }
  return out;
}

async function writeList() {
  listNumber++;
  const list = { number: listNumber, files: Object.fromEntries([...saved].map(([path, f]) => [path, { size: f.size, sha: f.sha }])) };
  const buffer = new TextEncoder().encode(JSON.stringify(list)).buffer;
  await store({ op: 'write', path: LISTS[listNumber % LISTS.length], buffer }, [buffer]);
}

async function save() {
  if (state.saving || !FS) return;
  const now = walk(DATA, '', new Map());
  // A cold file is known by its time alone: its copy here is empty, and the app writes a new
  // version of a document under a new name.
  const changed = [...now].filter(([path, f]) => {
    const old = saved.get(path);
    return !old || old.stamp !== f.stamp || (!old.cold && old.size !== f.size);
  });
  const removed = [...saved.keys()].filter(path => !now.has(path));
  if (changed.length === 0 && removed.length === 0) return;

  state.saving = true;
  try {
    let bytes = 0;
    for (const [path, f] of changed) {
      const target = `${DATA}/${path}`;
      const data = FS.readFile(target);
      const buffer = data.byteLength === data.buffer.byteLength ? data.buffer : data.slice().buffer;
      bytes += data.byteLength;
      const cold = isCold(path);
      const { sha } = await store({ op: 'write', path: 'files/' + path, buffer }, [buffer]);
      let stamp = f.stamp;
      if (cold) {
        FS.truncate(target, 0);
        stamp = +FS.stat(target).mtime;
      }

      saved.set(path, { size: f.size, sha, stamp, cold });
    }

    for (const path of removed) {
      await store({ op: 'remove', path: 'files/' + path });
      saved.delete(path);
    }

    await writeList();
    state.savedAt = new Date();
    toast(changed.length > 0 ? `Auf dem Gerät gesichert (${mb(bytes)})` : 'Auf dem Gerät gelöscht');
  } catch (e) {
    note('Sichern auf dem Gerät', e);
    toast('Sichern fehlgeschlagen. Siehe STATUS.');
  } finally {
    state.saving = false;
  }
}

// For the document viewer in services.js: a file that is not stored yet is read from memory.
globalThis.fwassistData = {
  store: STORE,
  read(path) {
    const entry = saved.get(path);
    if (entry?.cold || !FS) return null;
    try { return FS.readFile(`${DATA}/${path}`); } catch { return null; }
  },
};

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
  // The five files that took longest, as the page saw them and as the service worker answered
  // them: the two together say whether the time went into the cache, the worker or the page.
  const short = name => name.split('/').pop().replace(/\.[a-z0-9]{10}\./, '.');
  const slowest = [...files].sort((x, y) => y.duration - x.duration).slice(0, 5);
  if (slowest.length > 0) {
    add('Langsamste Dateien', slowest.map(r => `${short(r.name)} ab ${sec(r.startTime - started)} für ${sec(r.duration)}`).join('; '));
  }
  try {
    const stats = await new Promise((resolve, reject) => {
      const controller = navigator.serviceWorker?.controller;
      if (!controller) return reject(new Error('keine'));
      const channel = new MessageChannel();
      channel.port1.onmessage = e => resolve(e.data);
      setTimeout(() => reject(new Error('keine Antwort')), 2000);
      controller.postMessage('stats', [channel.port2]);
    });
    const from = performance.timeOrigin + started;
    const during = stats.answered.filter(a => a.at >= from - 2000 && a.at <= from + (state.runtimeMs ?? 0) + 2000);
    const sum = key => during.reduce((total, a) => total + a[key], 0);
    const worst = [...during].sort((x, y) => (y.open + y.match) - (x.open + x.match)).slice(0, 3);
    const span = during.length > 0 ? during[during.length - 1].at - during[0].at : 0;
    add('Hülle beim Start', `${during.length} Antworten über ${sec(span)}, Cache öffnen zusammen ${sec(sum('open'))}, Lesen zusammen ${sec(sum('match'))}, nicht im Cache ${stats.missed}`
      + (worst.length > 0 ? `; längste: ${worst.map(a => `${short(a.path)} ${sec(a.open + a.match)}`).join(', ')}` : ''));
  } catch (e) {
    add('Hülle beim Start', 'unbekannt (' + e.message + ')');
  }
  try { add('Offline-Hülle', await shellStatus()); } catch (e) { add('Offline-Hülle', 'Fehler: ' + e.message); }
  try {
    const persisted = await navigator.storage?.persisted?.();
    add('Dauerhafter Speicher', persisted === undefined ? 'unbekannt' : persisted ? 'gewährt' : 'nicht gewährt');
    const estimate = await navigator.storage?.estimate?.();
    if (estimate) add('Speicher der Seite', `${mb(estimate.usage ?? 0)} belegt von ${mb(estimate.quota ?? 0)}`);
  } catch (e) {
    add('Speicher', 'Fehler: ' + e.message);
  }
  add('Beim Start zurückgeholt', `${state.restoredFiles} Dateien, ${mb(state.keptBytes)}, davon ${mb(state.restoredBytes)} geprüft in den Arbeitsspeicher, in ${state.restoreMs === null ? '?' : sec(state.restoreMs)}`);
  if (state.dropped.length > 0) add('Verworfen (beschädigt)', state.dropped.join(', '));
  if (state.adopted) add('Dateiliste', 'beide Listen unlesbar, vorhandene Dateien übernommen');
  else if (state.listsDamaged > 0) add('Dateiliste', `${state.listsDamaged} von 2 unlesbar, die andere benutzt`);
  let total = 0;
  for (const f of saved.values()) total += f.size;
  add('Gesichert', `${saved.size} Dateien, ${mb(total)}${state.savedAt ? ', zuletzt ' + state.savedAt.toLocaleTimeString('de-DE') : ''}${state.saving ? ' (läuft gerade)' : ''}`);
  for (const path of [...saved.keys()].sort()) lines.push(`  ${path} (${mb(saved.get(path).size)})`);
  let settings = 0;
  try { settings = (localStorage.getItem('fwassist.settings') ?? '').length + (localStorage.getItem('fwassist.device-only') ?? '').length; } catch { /* blocked */ }
  add('Einstellungen', `${settings} Zeichen`);
  const { follow, frames } = state;
  add('Scrollen', frames.count === 0 ? 'noch nicht gemessen (erst mit dem Finger scrollen)'
    : `${Math.round(frames.count / frames.ms * 1000)} Bilder je Sekunde über ${sec(frames.ms)}, ${frames.late} von ${frames.count} verspätet, längste Pause ${Math.round(frames.worst)} ms`);
  add('Finger folgen', (follow.on ? 'im selben Bild' : 'ein Bild später (aus)')
    + (follow.moves > 0 ? `, ${follow.moves} Bewegungen, im Mittel ${(follow.ms / follow.moves).toFixed(1).replace('.', ',')} ms, längste ${Math.round(follow.worst)} ms` : '')
    + (follow.error ? ', ' + follow.error : ''));
  add('Fehler', state.errors.length === 0 ? 'keine' : '\n' + state.errors.join('\n'));
  add('Gerät', navigator.userAgent);
  add('Bildschirm', `${innerWidth} × ${innerHeight}, Faktor ${devicePixelRatio}`);
  add('Zeit', new Date().toLocaleString('de-DE'));
  return lines.join('\n');
}

// ---- STATUS: is this phone ready for an Einsatz without a network? ----

function readJson(path) {
  try { return JSON.parse(FS.readFile(`${DATA}/${path}`, { encoding: 'utf8' })); } catch { return null; }
}

function folders(path) {
  try {
    return FS.readdir(`${DATA}/${path}`).filter(n => !n.startsWith('.') && FS.isDir(FS.stat(`${DATA}/${path}/${n}`).mode));
  } catch {
    return [];
  }
}

const sizeUnder = prefix => [...saved].reduce((sum, [path, f]) => path.startsWith(prefix) ? sum + f.size : sum, 0);

// Each line: 'ok', 'hint' (works, but worth knowing) or 'bad' (not ready), a title and what to do.
async function readiness() {
  const lines = [];
  const add = (level, title, detail) => lines.push({ level, title, detail });

  let shell = null;
  try {
    const expected = await fetch('precache.json').then(r => r.json()).then(j => Object.keys(j.files).length);
    const names = await caches.keys();
    const name = names.find(n => n === 'fwassist-shell-' + BUILD);
    const stored = name ? (await (await caches.open(name)).keys()).length : 0;
    shell = { expected, stored, controlled: !!navigator.serviceWorker?.controller };
  } catch { /* no list, no cache: not installed */ }
  if (shell && shell.controlled && shell.stored >= shell.expected) {
    add('ok', 'App ist vollständig auf dem Gerät', `Version ${BUILD}, ${shell.stored} Dateien. Sie startet ohne Netz.`);
  } else if (shell && shell.stored >= shell.expected) {
    add('hint', 'App ist geladen, aber noch nicht aktiv', 'App einmal schließen und neu öffnen, dann startet sie ohne Netz.');
  } else {
    add('bad', 'App ist nicht vollständig auf dem Gerät', 'Mit Netz öffnen und warten, bis „App ist jetzt ohne Netz startbar“ erscheint.');
  }

  const standalone = matchMedia('(display-mode: standalone)').matches || navigator.standalone === true;
  if (standalone) add('ok', 'Vom Home-Bildschirm geöffnet', 'So behält das Telefon die Daten am zuverlässigsten.');
  else add('hint', 'Im Browser geöffnet, nicht als App', 'Teilen → „Zum Home-Bildschirm“. Karten und Dokumente danach in der App laden: sie hat ihren eigenen Speicher.');

  let persisted = null;
  try { persisted = await navigator.storage?.persisted?.(); } catch { /* unknown */ }
  if (persisted) add('ok', 'Dauerhafter Speicher gewährt', 'Das Telefon löscht die Daten nicht von sich aus.');
  else add('hint', 'Dauerhafter Speicher nicht gewährt', 'Bei Platzmangel oder langer Pause darf das Telefon die Daten löschen. Vom Home-Bildschirm öffnen und regelmäßig benutzen.');

  if (state.dropped.length > 0) {
    add('bad', 'Gespeicherte Dateien waren beschädigt', `Entfernt: ${state.dropped.join(', ')}. Mit Netz neu laden: Karten unter Einstellungen → KARTENPAKETE, Dokumente unter Dokumente → AKTUALISIEREN.`);
  } else if (state.adopted) {
    add('hint', 'Dateiliste war beschädigt', 'Die vorhandenen Dateien wurden übernommen. Bitte Karte und Dokumente einmal öffnen und prüfen.');
  }

  const packs = folders('maps');
  if (packs.length === 0) {
    add('hint', 'Kein Kartenpaket auf dem Gerät', 'Die Hydrantenkarte braucht eines: Einstellungen → KARTENPAKETE, mit Netz. Alle anderen Helfer arbeiten ohne.');
  }
  for (const pack of packs) {
    const info = readJson(`maps/${pack}/installed.json`);
    const name = info?.Name ?? info?.name ?? pack;
    const whole = saved.has(`maps/${pack}/map.pmtiles`) && info !== null;
    const roads = saved.has(`maps/${pack}/roads.gpkg`);
    if (!whole) add('bad', `Kartenpaket ${name} ist unvollständig`, 'Mit Netz neu laden: Einstellungen → KARTENPAKETE.');
    else if (roads) add('ok', `Kartenpaket ${name}`, `${mb(sizeUnder(`maps/${pack}/`))}, mit Straßennetz für den Schlauchweg. Geprüft beim Start.`);
    else add('hint', `Kartenpaket ${name} ohne Straßennetz`, `${mb(sizeUnder(`maps/${pack}/`))}. Für den Schlauchweg über die Straße fehlt das Straßennetz: Einstellungen → KARTENPAKETE.`);
  }

  for (const wehr of folders('documents')) {
    const index = readJson(`documents/${wehr}/index.json`);
    if (!index) continue;
    const documents = index.Documents ?? index.documents ?? [];
    const missing = documents.filter(d => !saved.has(`documents/${wehr}/${d.LocalFile ?? d.localFile}`)).length;
    const name = index.Name ?? index.name ?? 'Wehr';
    if (missing > 0) add('bad', `Dokumente ${name}: ${missing} von ${documents.length} fehlen`, 'Mit Netz: Dokumente → AKTUALISIEREN.');
    else add('ok', `Dokumente ${name}`, `${documents.length} Dateien, ${mb(sizeUnder(`documents/${wehr}/`))}.`);
  }

  return lines;
}

const MARK = { ok: '✓', hint: '!', bad: '✗' };

async function showStatus() {
  $('status-verdict').textContent = 'Wird geprüft …';
  $('status-list').replaceChildren();
  $('diag-text').textContent = 'Wird gelesen …';
  $('diag').classList.add('open');
  let lines = [];
  try { lines = await readiness(); } catch (e) { note('Status', e); }
  const bad = lines.filter(l => l.level === 'bad').length;
  const hints = lines.filter(l => l.level === 'hint').length;
  const verdict = $('status-verdict');
  verdict.textContent = bad > 0 ? 'NICHT EINSATZBEREIT' : hints > 0 ? 'EINSATZBEREIT, MIT HINWEISEN' : 'EINSATZBEREIT';
  verdict.className = bad > 0 ? 'bad' : hints > 0 ? 'hint' : 'ok';
  for (const line of lines) {
    const item = document.createElement('li');
    item.className = line.level;
    const mark = document.createElement('span');
    mark.className = 'mark';
    mark.textContent = MARK[line.level];
    mark.setAttribute('aria-label', line.level === 'ok' ? 'In Ordnung' : line.level === 'hint' ? 'Hinweis' : 'Fehlt');
    const text = document.createElement('div');
    const title = document.createElement('strong');
    title.textContent = line.title;
    const detail = document.createElement('div');
    detail.textContent = line.detail;
    text.append(title, detail);
    item.append(mark, text);
    $('status-list').append(item);
  }

  $('diag-text').textContent = await report();
}

// For the offline tests and for anyone looking from a console: the same facts, not as German text.
globalThis.fwassistStatus = async () => ({ build: BUILD, lines: await readiness(), state: { ...state }, files: Object.fromEntries(saved) });

$('diag-open').addEventListener('click', showStatus);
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

// ---- A list that keeps up with the finger ----

// Avalonia reads a finger's move in a task of its own. The browser runs that task after it has
// drawn the frame, so the list is one frame behind the finger. Here the move is read and laid out
// at once, before the frame. Both calls go into Avalonia's and the app's .NET side; when
// Avalonia renames its own, this does nothing and the list trails as before.
state.follow = { on: false, moves: 0, ms: 0, worst: 0 };

// What STATUS says about scrolling: the frames the browser gave while a finger was on the glass
// and for a second and a half after, which covers the run-out.
state.frames = { count: 0, ms: 0, late: 0, worst: 0 };
{
  let until = 0;
  let last = null;
  const frame = now => {
    if (last !== null) {
      const gap = now - last;
      state.frames.count++;
      state.frames.ms += gap;
      if (gap > 25) state.frames.late++;
      state.frames.worst = Math.max(state.frames.worst, gap);
    }
    last = now;
    if (performance.now() < until) requestAnimationFrame(frame);
    else last = null;
  };
  const watch = e => {
    if (e.pointerType !== 'touch') return;
    const running = performance.now() < until;
    until = e.type === 'pointerdown' ? Infinity : performance.now() + 1500;
    if (!running) requestAnimationFrame(frame);
  };
  for (const type of ['pointerdown', 'pointerup', 'pointercancel']) addEventListener(type, watch, true);
}

async function followFinger(runtime) {
  try {
    const avalonia = (await runtime.getAssemblyExports('Avalonia.Browser.dll')).Avalonia?.Browser?.Interop?.InputHelper;
    const pump = (await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).FwAssist?.App?.Browser?.BrowserFramePump;
    if (typeof avalonia?.FlushInputSync !== 'function' || typeof pump?.Run !== 'function') return;
    state.follow.on = true;
    let pumped = false;
    let recent = 0;
    // On the window, so Avalonia's own listener on its element has queued the move already.
    addEventListener('pointermove', e => {
      // Once a frame: on a phone that cannot keep up, the moves in between wait for Avalonia's own
      // task and are laid out together, as before.
      if (e.pointerType !== 'touch' || !state.follow.on || pumped) return;
      pumped = true;
      requestAnimationFrame(() => { pumped = false; });
      const begun = performance.now();
      try {
        avalonia.FlushInputSync();
        pump.Run();
      } catch (error) {
        state.follow.on = false;
        state.follow.error = String(error);
      }
      const took = performance.now() - begun;
      state.follow.moves++;
      state.follow.ms += took;
      state.follow.worst = Math.max(state.follow.worst, took);
      // A phone that needs most of a frame for this loses frames instead of gaining one: back to
      // Avalonia's own way for the rest of this start.
      recent = recent * 0.9 + took * 0.1;
      if (state.follow.moves >= 30 && recent > 8) {
        state.follow.on = false;
        state.follow.error = 'abgeschaltet, das Gerät braucht dafür zu lange';
      }
    });
  } catch (error) {
    state.follow.error = String(error);
  }
}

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

  followFinger(runtime);

  $('boot-status').textContent = 'App startet …';
  await runtime.runMain(runtime.getConfig().mainAssemblyName, [location.origin + location.pathname]);
} catch (e) {
  fail('Start', e);
}
