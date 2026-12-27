// The browser side of the platform services: position, compass, signal, screen wake lock, dialler,
// links, screen reader announcements and the QR scanner's camera. Imported by .NET as
// "fwassist-services" (BrowserServicesModule.cs). Nothing here makes a network request.

// ---- Checksums of downloaded files, which main.js holds ----

export function sha256OfFile(path) {
  return globalThis.fwassistData.sha256OfFile(path);
}

// ---- Position: navigator.geolocation ----

// A first position older than this is of no use; the same limit as on Android.
const FRESH_MS = 30000;

const loc = { granted: false, wanted: false, watch: null, run: 0, pending: null, settle: null, onFix: null };

export async function initLocation() {
  try {
    const status = await navigator.permissions?.query({ name: 'geolocation' });
    if (!status) return;
    loc.granted = status.state === 'granted';
    status.addEventListener('change', () => { loc.granted = status.state === 'granted'; });
  } catch {
    // No Permissions API for geolocation: granted only once a fix has arrived.
  }
}

export function locationGranted() {
  return loc.granted;
}

function answerStart(answer) {
  const settle = loc.settle;
  loc.settle = null;
  loc.pending = null;
  settle?.(answer);
}

function clearWatch() {
  loc.run++;
  if (loc.watch !== null) navigator.geolocation.clearWatch(loc.watch);
  loc.watch = null;
}

function watch() {
  clearWatch();
  const run = loc.run;
  const since = Date.now();
  const hand = position => {
    // A one-off position cannot be cancelled, so one that answers after a stop is dropped here.
    if (run !== loc.run) return;
    loc.granted = true;
    const taken = position.timestamp;
    const earlier = taken < since - 1000;
    const age = earlier ? Math.min(Math.max(Date.now() - taken, 0), FRESH_MS) : 0;
    answerStart('granted');
    loc.onFix?.({
      latitude: position.coords.latitude,
      longitude: position.coords.longitude,
      accuracy: position.coords.accuracy,
      age,
      earlier,
    });
  };

  loc.watch = navigator.geolocation.watchPosition(hand, error => {
    if (error.code === error.PERMISSION_DENIED) {
      loc.granted = false;
      clearWatch();
      answerStart('denied');
    } else {
      // "Unavailable" is what Safari says while the GPS has found nothing yet, which takes minutes
      // without a SIM card or indoors. The permission is given and the watch goes on.
      loc.granted = true;
      answerStart('granted');
    }
  }, { enableHighAccuracy: true, maximumAge: 0 });

  // As on Android, a recent position is handed out at once as well, where the browser still has one.
  // It is only a head start: the watch alone says what is wrong, and a still phone gets a new fix.
  navigator.geolocation.getCurrentPosition(hand, () => {}, { enableHighAccuracy: true, maximumAge: FRESH_MS, timeout: 0 });
}

// Resolves with 'granted', 'denied' or, in a browser without positions, 'off'. While the permission dialog is open it stays pending.
export function startLocation(onFix) {
  if (!navigator.geolocation) return Promise.resolve('off');
  loc.onFix = onFix;
  loc.wanted = true;
  if (loc.pending) return loc.pending;
  if (loc.granted) {
    watch();
    return Promise.resolve('granted');
  }

  const pending = new Promise(resolve => { loc.settle = resolve; });
  loc.pending = pending;
  watch();
  return pending;
}

export function stopLocation() {
  loc.wanted = false;
  // A start that still waits for its answer keeps its watch, or it would never be answered.
  if (!loc.pending && navigator.geolocation) clearWatch();
}

document.addEventListener('visibilitychange', () => {
  if (loc.pending || !loc.wanted) return;
  if (document.hidden) clearWatch(); else if (loc.watch === null) watch();
});

// ---- Compass: deviceorientation ----

const COMPASS_INTERVAL_MS = 60;
const compass = { onHeading: null, asking: false, allowed: false, last: 0 };

const screenAngle = () => screen.orientation?.angle ?? window.orientation ?? 0;

function onOrientation(event) {
  let heading;
  if (typeof event.webkitCompassHeading === 'number') {
    // iOS: clockwise from magnetic north already; a negative accuracy marks an unusable reading.
    if (event.webkitCompassAccuracy < 0) return;
    heading = event.webkitCompassHeading;
  } else if (event.absolute && typeof event.alpha === 'number') {
    heading = 360 - event.alpha;
  } else {
    return;
  }

  const now = performance.now();
  if (now - compass.last < COMPASS_INTERVAL_MS) return;
  compass.last = now;
  compass.onHeading?.(((heading + screenAngle()) % 360 + 360) % 360);
}

const compassEvent = () => 'ondeviceorientationabsolute' in window ? 'deviceorientationabsolute' : 'deviceorientation';

// iOS only answers from within a user gesture. The position is awaited before the compass starts, so
// the tap that opened the arrow may be over; then the next tap asks.
const GESTURES = ['click', 'touchend', 'pointerup'];

async function askForCompass() {
  if (compass.asking || compass.allowed || !compass.onHeading) return;
  compass.asking = true;
  try {
    const answer = await DeviceOrientationEvent.requestPermission();
    // 'denied' is the user's answer: asking again in this page shows no dialog.
    compass.allowed = answer === 'granted';
    stopAsking();
  } catch {
    // Not a gesture: ask again with the next one.
  } finally {
    compass.asking = false;
  }
}

function stopAsking() {
  for (const type of GESTURES) document.removeEventListener(type, askForCompass, true);
}

export function startCompass(onHeading) {
  if (!('DeviceOrientationEvent' in window)) return false;
  stopCompass();
  compass.onHeading = onHeading;
  compass.last = 0;
  window.addEventListener(compassEvent(), onOrientation);
  if (typeof DeviceOrientationEvent.requestPermission === 'function' && !compass.allowed) {
    for (const type of GESTURES) document.addEventListener(type, askForCompass, true);
    askForCompass();
  }

  return true;
}

export function stopCompass() {
  compass.onHeading = null;
  stopAsking();
  window.removeEventListener(compassEvent(), onOrientation);
}

// ---- Attention signal: Web Audio and navigator.vibrate ----

const BEEP_HZ = 1200;
const BEEP_SECONDS = 0.1;
const GAP_SECONDS = 0.1;
const VIBRATION_MS = 400;
let audio = null;

function audioContext() {
  const Context = window.AudioContext ?? window.webkitAudioContext;
  if (!audio && Context) audio = new Context();
  return audio;
}

// Safari keeps audio shut until a gesture, and shuts it again after the app was in the background.
function unlockAudio() {
  const context = audioContext();
  if (context && context.state !== 'running') context.resume().catch(() => {});
}

for (const type of ['pointerdown', 'pointerup', 'touchend', 'click', 'keydown']) {
  document.addEventListener(type, unlockAudio, true);
}

function beep(context, at) {
  const tone = context.createOscillator();
  const gain = context.createGain();
  tone.frequency.value = BEEP_HZ;
  gain.gain.setValueAtTime(0, at);
  gain.gain.linearRampToValueAtTime(0.8, at + 0.01);
  gain.gain.setValueAtTime(0.8, at + BEEP_SECONDS - 0.01);
  gain.gain.linearRampToValueAtTime(0, at + BEEP_SECONDS);
  tone.connect(gain).connect(context.destination);
  tone.start(at);
  tone.stop(at + BEEP_SECONDS);
}

function doubleBeep(context) {
  const at = context.currentTime;
  beep(context, at);
  beep(context, at + BEEP_SECONDS + GAP_SECONDS);
}

export function playSignal() {
  // Chrome refuses, with a console message, to vibrate a page nobody has touched yet.
  if (navigator.userActivation?.hasBeenActive !== false) navigator.vibrate?.(VIBRATION_MS);

  const context = audioContext();
  if (!context) return;
  if (context.state === 'running') {
    doubleBeep(context);
    return;
  }

  // A signal that could only sound much later, at the next tap, is left out.
  const asked = performance.now();
  context.resume().then(() => { if (performance.now() - asked < 1000) doubleBeep(context); }).catch(() => {});
}

// ---- Screen awake: Screen Wake Lock API ----

const wake = { wanted: false, lock: null, asking: false };

async function lockScreen() {
  if (!wake.wanted || wake.lock || wake.asking || document.hidden || !navigator.wakeLock) return;
  wake.asking = true;
  try {
    const lock = await navigator.wakeLock.request('screen');
    if (wake.wanted) {
      wake.lock = lock;
      lock.addEventListener('release', () => { if (wake.lock === lock) wake.lock = null; });
    } else {
      await lock.release();
    }
  } catch {
    // Refused, such as with a low battery: tried again at the next tap or return to the page.
  } finally {
    wake.asking = false;
  }
}

export function setScreenAwake(wanted) {
  wake.wanted = wanted;
  if (wanted) {
    lockScreen();
  } else if (wake.lock) {
    const lock = wake.lock;
    wake.lock = null;
    lock.release().catch(() => {});
  }
}

document.addEventListener('visibilitychange', lockScreen);
document.addEventListener('pointerup', lockScreen, true);

// ---- Dialler and links ----

export function dial(telUri) {
  if (!telUri.startsWith('tel:')) return false;
  const link = document.createElement('a');
  link.href = telUri;
  link.click();
  return true;
}

export function openLink(url) {
  if (!/^https?:\/\//i.test(url)) return false;
  // With noopener, window.open returns null either way; without a gesture Safari would block it.
  if (navigator.userActivation?.isActive === false) return false;
  window.open(url, '_blank', 'noopener');
  return true;
}

// ---- Screen reader: an aria-live region ----

// Long enough for the next digit of a number being typed, as on Android.
const PAUSE_MS = 700;
const live = document.createElement('div');
live.id = 'fwassist-announcer';
live.setAttribute('aria-live', 'polite');
live.setAttribute('aria-atomic', 'true');
live.style.cssText = 'position:fixed;top:0;left:0;width:1px;height:1px;margin:-1px;padding:0;overflow:hidden;clip:rect(0 0 0 0);clip-path:inset(50%);white-space:nowrap;border:0;';
document.body.append(live);
let waiting;
let writing;

function say(text) {
  clearTimeout(writing);
  live.textContent = '';
  // Set a little later, so the same text again is a change and is read again.
  writing = setTimeout(() => { live.textContent = text; }, 50);
}

export function announce(text, atOnce) {
  if (atOnce) {
    say(text);
    return;
  }

  clearTimeout(waiting);
  waiting = setTimeout(() => say(text), PAUSE_MS);
}

// ---- QR scanner: getUserMedia, BarcodeDetector where there is one ----

// The side of the square handed to .NET's decoder: the middle of the picture, scaled down to this.
const FRAME_SIDE = 640;
const MAX_TEXT = 2048;
let scanner = null;

async function barcodeDetector() {
  try {
    if (!('BarcodeDetector' in window)) return null;
    const formats = await window.BarcodeDetector.getSupportedFormats();
    return formats.includes('qr_code') ? new window.BarcodeDetector({ formats: ['qr_code'] }) : null;
  } catch {
    return null;
  }
}

function overlay() {
  const root = document.createElement('div');
  root.id = 'fwassist-scanner';
  root.setAttribute('role', 'dialog');
  root.setAttribute('aria-modal', 'true');
  root.setAttribute('aria-label', 'QR-Code scannen');
  root.style.cssText = 'position:fixed;inset:0;z-index:100;background:#000;display:flex;flex-direction:column;';

  const video = document.createElement('video');
  video.setAttribute('playsinline', '');
  video.setAttribute('aria-hidden', 'true');
  video.muted = true;
  video.autoplay = true;
  video.style.cssText = 'flex:1;min-height:0;width:100%;object-fit:cover;';

  const bar = document.createElement('div');
  bar.style.cssText = 'padding:12px calc(env(safe-area-inset-right,0px) + 16px) calc(env(safe-area-inset-bottom,0px) + 12px) calc(env(safe-area-inset-left,0px) + 16px);';
  const hint = document.createElement('div');
  hint.textContent = 'QR-Code der Wehr in die Bildmitte halten.';
  hint.style.cssText = 'color:#fff;text-align:center;font:16px/1.4 -apple-system,system-ui,sans-serif;padding-bottom:12px;';
  const cancel = document.createElement('button');
  cancel.type = 'button';
  cancel.textContent = 'ABBRECHEN';
  cancel.style.cssText = 'display:block;width:100%;min-height:56px;border:1px solid #fff;border-radius:8px;background:#000;color:#fff;font:600 16px/1 -apple-system,system-ui,sans-serif;';
  bar.append(hint, cancel);
  root.append(video, bar);
  return { root, video, cancel };
}

function finish(current, text) {
  if (scanner !== current) return;
  scanner = null;
  for (const track of current.stream?.getTracks() ?? []) track.stop();
  current.video.srcObject = null;
  current.root.remove();
  document.removeEventListener('visibilitychange', current.onVisibility);
  current.done(text);
}

async function detect(current, detector) {
  while (scanner === current) {
    try {
      if (current.video.readyState >= 2) {
        const codes = await detector.detect(current.video);
        const code = codes.find(c => c.rawValue && c.rawValue.length <= MAX_TEXT);
        if (code) {
          finish(current, code.rawValue);
          return;
        }
      }
    } catch {
      // A frame the detector cannot read: the next one is tried.
    }

    await new Promise(resolve => setTimeout(resolve, 250));
  }
}

// Resolves with 'ok' (the camera runs), 'native' (and BarcodeDetector reads it), 'cancelled',
// 'denied', 'nocamera', 'failed' or 'unsupported'.
export async function openScanner() {
  if (!navigator.mediaDevices?.getUserMedia) return 'unsupported';
  if (scanner) return 'cancelled';

  const current = { ...overlay(), stream: null, canvas: null, done: null, result: null };
  current.result = new Promise(resolve => { current.done = resolve; });
  current.cancel.addEventListener('click', () => finish(current, null));
  current.onVisibility = () => { if (!document.hidden) current.video.play().catch(() => {}); };
  document.addEventListener('visibilitychange', current.onVisibility);
  scanner = current;
  lastResult = current.result;
  document.body.append(current.root);
  current.cancel.focus();

  try {
    const stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' }, audio: false });
    if (scanner !== current) {
      // ABBRECHEN while the permission dialog was open.
      for (const track of stream.getTracks()) track.stop();
      return 'cancelled';
    }

    current.stream = stream;
    current.video.srcObject = stream;
    await current.video.play();
    const detector = await barcodeDetector();
    if (detector) {
      detect(current, detector);
      return 'native';
    }

    return 'ok';
  } catch (error) {
    if (scanner !== current) return 'cancelled';
    finish(current, null);
    if (error.name === 'NotAllowedError' || error.name === 'SecurityError') return 'denied';
    return error.name === 'NotFoundError' || error.name === 'OverconstrainedError' ? 'nocamera' : 'failed';
  }
}

let lastResult = Promise.resolve(null);

// The text BarcodeDetector read, or null once the overlay closed without one.
export function scannerResult() {
  return lastResult;
}

// The middle square of the current frame as one byte of luminance per pixel; empty before there is one.
export function grabFrame() {
  const video = scanner?.video;
  if (!video || video.readyState < 2 || !video.videoWidth) return new Uint8Array(0);
  const crop = Math.min(video.videoWidth, video.videoHeight);
  const side = Math.min(crop, FRAME_SIDE);
  const canvas = scanner.canvas ??= document.createElement('canvas');
  if (canvas.width !== side) canvas.width = canvas.height = side;
  const context = canvas.getContext('2d', { willReadFrequently: true });
  context.drawImage(video, (video.videoWidth - crop) / 2, (video.videoHeight - crop) / 2, crop, crop, 0, 0, side, side);
  const rgba = context.getImageData(0, 0, side, side).data;
  const luminance = new Uint8Array(side * side);
  for (let i = 0, p = 0; i < luminance.length; i++, p += 4) {
    luminance[i] = (rgba[p] * 77 + rgba[p + 1] * 150 + rgba[p + 2] * 29) >> 8;
  }

  return luminance;
}

export function closeScanner() {
  if (scanner) finish(scanner, null);
}

// ---- Keyboard: which one the phone shows ----

// Avalonia types through hidden input elements of this class and leaves their inputmode alone.
// Set on those there are and kept for one made later, so the keyboard is right when it comes up.
let inputMode = 'text';

function applyInputMode() {
  for (const input of document.querySelectorAll('.avalonia-input-element')) {
    if (input.inputMode !== inputMode) input.inputMode = inputMode;
  }
}

// Going from one field to the next, Avalonia hides its input element and shows it again. Hidden,
// the element loses the focus and the phone takes the keyboard away; the focus Avalonia then asks
// for comes too late for iOS, which opens a keyboard only from within a tap, so the keyboard stayed
// away until the user left the fields and tapped one again. The element is therefore kept in the
// page whatever Avalonia sets, and the focus is taken from it here, a moment after it was hidden
// and only if it was not shown again: that is leaving the fields, and the keyboard goes.
const LEAVE_MS = 150;
const keep = document.createElement('style');
keep.textContent = '.avalonia-input-element { display: block !important; }';
document.head.append(keep);
const leaving = new WeakMap();

function watchHiding(input) {
  if (leaving.has(input)) return;
  leaving.set(input, null);
  new MutationObserver(() => {
    clearTimeout(leaving.get(input));
    if (input.style.display !== 'none') return;
    leaving.set(input, setTimeout(() => {
      if (input.style.display === 'none' && document.activeElement === input) input.blur();
    }, LEAVE_MS));
  }).observe(input, { attributes: true, attributeFilter: ['style'] });
}

function tendInputs() {
  for (const input of document.querySelectorAll('.avalonia-input-element')) watchHiding(input);
  applyInputMode();
}

// A second guard for the same trouble, as neither cause could be watched on an iPhone: iOS takes
// the focus from the input element when a tap lands on the canvas, and Avalonia, for which the
// next field has the focus by then, does not ask for it again. .NET says when a field was tapped
// (BrowserKeyboard), and for a moment after that the element is given the focus back: at once
// where it loses it, and in the tap's own events, from which iOS lets a keyboard open. Outside that
// moment nothing is forced, so the keyboard's own "Fertig" still closes it.
const WANTED_MS = 700;
let wantedUntil = 0;

function shownInput() {
  return [...document.querySelectorAll('.avalonia-input-element')].find(i => i.style.display !== 'none') ?? null;
}

function giveFocusBack() {
  if (performance.now() > wantedUntil) return;
  const input = shownInput();
  if (input && document.activeElement !== input) input.focus({ preventScroll: true });
}

export function fieldTapped() {
  wantedUntil = performance.now() + WANTED_MS;
  giveFocusBack();
}

for (const type of ['touchend', 'pointerup', 'mouseup', 'click']) document.addEventListener(type, giveFocusBack, true);
document.addEventListener('focusout', event => {
  if (event.target.classList?.contains('avalonia-input-element')) giveFocusBack();
}, true);

new MutationObserver(tendInputs).observe(document.body, { childList: true, subtree: true });
document.addEventListener('focusin', applyInputMode, true);
tendInputs();

export function setInputMode(mode) {
  inputMode = mode;
  applyInputMode();
}

// ---- Back: the swipe from the left edge ----
//
// The app has its own (BackSwipe in FwAssist.Ui): the page follows the finger. iOS has one too,
// at the same edge, in Safari and in a web app on the home screen: it slides the whole page
// away and goes back in the history, which Avalonia takes for a Back as well. A touch whose
// default is prevented as it lands never becomes that swipe. Only at the edge and only over the
// app: the pages laid over it, such as STATUS, scroll by that default. Pointer events, which are
// what the app reads, come all the same.
const BACK_EDGE = 24;

document.addEventListener('touchstart', event => {
  if (event.touches.length === 1 && event.touches[0].clientX <= BACK_EDGE && event.target.closest?.('#out')) event.preventDefault();
}, { capture: true, passive: false });

// ---- Settings that could not be read or written: STATUS names them ----

export function settingsProblem(key, problem) {
  globalThis.fwassistData?.settingsProblem(key, problem);
}

// ---- Document viewer: an overlay over the app ----

let viewer = null;

function closeViewer() {
  if (!viewer) return;
  const current = viewer;
  viewer = null;
  current.root.remove();
  if (current.url) URL.revokeObjectURL(current.url);
}

// The stored copy in the site's private storage; main.js cuts the copy in memory to nothing once
// it is stored. A document synced a moment ago may not be stored yet and is read from memory.
async function documentBlob(path, mime) {
  const waiting = globalThis.fwassistData?.read(path);
  if (waiting && waiting.byteLength > 0) return new Blob([waiting], { type: mime });
  let dir = await (await navigator.storage.getDirectory()).getDirectoryHandle(globalThis.fwassistData?.store ?? 'fwassist-data');
  const parts = (globalThis.fwassistData?.storedAt(path) ?? 'files/' + path).split('/');
  const name = parts.pop();
  for (const part of parts) dir = await dir.getDirectoryHandle(part);
  const file = await (await dir.getFileHandle(name)).getFile();
  // The stored file has a hashed name and no type; the type is the one the app allows for the name.
  return file.slice(0, file.size, mime);
}

const viewerButton = 'flex:1 1 40%;min-height:48px;border:1px solid #fff;border-radius:8px;background:#000;color:#fff;font:600 14px/1.2 -apple-system,system-ui,sans-serif;text-align:center;text-decoration:none;display:flex;align-items:center;justify-content:center;padding:0 8px;';

export function openDocument(path, displayName, mime) {
  closeViewer();
  const root = document.createElement('div');
  root.id = 'fwassist-viewer';
  root.setAttribute('role', 'dialog');
  root.setAttribute('aria-modal', 'true');
  root.setAttribute('aria-label', displayName);
  root.style.cssText = 'position:fixed;inset:0;z-index:90;background:#000;color:#fff;display:flex;flex-direction:column;font:16px/1.4 -apple-system,system-ui,sans-serif;';

  const title = document.createElement('div');
  title.textContent = displayName;
  title.style.cssText = 'padding:calc(env(safe-area-inset-top,0px) + 10px) 16px 10px;font-weight:600;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;';

  const stage = document.createElement('div');
  stage.style.cssText = 'flex:1;min-height:0;display:flex;align-items:center;justify-content:center;overflow:auto;background:#222;';
  stage.textContent = 'Wird geöffnet …';

  const bar = document.createElement('div');
  bar.style.cssText = 'display:flex;flex-wrap:wrap;gap:8px;padding:12px calc(env(safe-area-inset-right,0px) + 16px) calc(env(safe-area-inset-bottom,0px) + 12px) calc(env(safe-area-inset-left,0px) + 16px);';
  const close = document.createElement('button');
  close.type = 'button';
  close.textContent = 'SCHLIESSEN';
  close.style.cssText = viewerButton;
  close.addEventListener('click', closeViewer);
  bar.append(close);
  root.append(title, stage, bar);
  document.body.append(root);
  close.focus();

  const current = { root, url: null };
  viewer = current;
  documentBlob(path, mime).then(blob => {
    if (viewer !== current) return;
    current.url = URL.createObjectURL(blob);
    let shown;
    if (mime.startsWith('image/')) {
      shown = document.createElement('img');
      shown.alt = displayName;
      shown.style.cssText = 'max-width:100%;max-height:100%;object-fit:contain;';
    } else if (mime.startsWith('video/')) {
      shown = document.createElement('video');
      shown.controls = true;
      shown.setAttribute('playsinline', '');
      shown.style.cssText = 'max-width:100%;max-height:100%;';
    } else {
      shown = document.createElement('iframe');
      shown.title = displayName;
      shown.style.cssText = 'width:100%;height:100%;border:0;background:#fff;';
    }

    shown.addEventListener('error', () => { stage.textContent = 'Dieses Gerät kann die Datei nicht anzeigen.'; });
    shown.src = current.url;
    stage.textContent = '';
    stage.append(shown);

    // A real link, tapped by the user: the browser's own viewer shows every page of a PDF and can
    // share or print it, where a frame on an iPhone may show the first page only.
    const own = document.createElement('a');
    own.href = current.url;
    own.target = '_blank';
    own.rel = 'noopener';
    own.textContent = 'IM BROWSER ÖFFNEN';
    own.style.cssText = viewerButton;
    bar.prepend(own);
  }).catch(() => {
    if (viewer === current) stage.textContent = 'Die Datei ist auf diesem Gerät nicht mehr vorhanden. Mit Netz: Dokumente → AKTUALISIEREN.';
  });

  return true;
}
