'use strict';
// The page as a user sees it: start a browser with a profile that survives, open the app, wait
// for it, read the diagnostics panel. Nothing here reaches into the app's own code.

const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const playwright = require('playwright');
const png = require('./png');
const { SiteServer } = require('./server');
const layout = require('./layout');

const BROWSER = process.env.BROWSER || 'chromium';
const PORT = Number(process.env.PORT || 8743);
const SITE = path.resolve(process.env.SITE_DIR || path.join(__dirname, '../../../out/web-spike/site'));
const ARTIFACTS = path.resolve(process.env.ARTIFACTS || path.join(__dirname, '../../../out/web-offline-shots'));
const START_TIMEOUT = Number(process.env.START_TIMEOUT || 90000);

// --ignore-certificate-errors: without it Chromium registers no service worker behind a
// self-signed certificate. ServiceWorkerAutoPreload off: with it Chromium sends every navigation
// to the network beside starting the service worker, a request that is the browser's own, not
// the app's, and would hide a real one in the request log.
const CHROMIUM_ARGS = ['--ignore-certificate-errors', '--disable-features=ServiceWorkerAutoPreload'];

if (!['chromium', 'webkit'].includes(BROWSER)) throw new Error(`BROWSER must be chromium or webkit, not '${BROWSER}'`);

function requireSite() {
  if (!fs.existsSync(path.join(SITE, 'precache.json'))) {
    throw new Error(`No built site at ${SITE}. Build it with scripts/web-spike/build.sh and set SITE_DIR to its 'site' folder.`);
  }
}

const tempDir = what => fs.mkdtempSync(path.join(os.tmpdir(), `web-offline-${what}-`));
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

async function until(what, check, timeout = 60000, every = 200) {
  const end = Date.now() + timeout;
  for (;;) {
    const value = await check();
    if (value) return value;
    if (Date.now() > end) throw new Error(`Timed out after ${timeout} ms waiting for ${what}`);
    await sleep(every);
  }
}

/** One phone: a server for one site and a browser profile that keeps its storage. */
class Phone {
  constructor(site = SITE) {
    requireSite();
    this.server = new SiteServer(site, PORT);
    this.profile = tempDir('profile');
    this.context = null;
    this.offline = false;
  }

  async start() { await this.server.start(); }

  async dispose() {
    await this.close();
    await this.server.stop();
    fs.rmSync(this.profile, { recursive: true, force: true });
  }

  async launch() {
    if (this.context) return this.context;
    this.context = await playwright[BROWSER].launchPersistentContext(this.profile, {
      viewport: layout.viewport,
      deviceScaleFactor: 1,
      locale: 'de-DE',
      ignoreHTTPSErrors: true,
      serviceWorkers: 'allow',
      args: BROWSER === 'chromium' ? CHROMIUM_ARGS : [],
    });
    if (this.offline) await this.context.setOffline(true);
    return this.context;
  }

  /** Ends the browser, as a phone restart does; caches, OPFS and localStorage stay. */
  async close() {
    await this.context?.close();
    this.context = null;
  }

  async goOffline() {
    this.offline = true;
    this.server.goOffline();
    await this.context?.setOffline(true);
  }

  async goOnline() {
    this.offline = false;
    this.server.reset();
    await this.context?.setOffline(false);
  }

  /** A new page with everything that can go wrong written down. Does not wait for the app. */
  async newPage() {
    const context = await this.launch();
    const page = await context.newPage();
    page.problems = { pageErrors: [], consoleErrors: [], requestFailed: [] };
    page.on('pageerror', e => page.problems.pageErrors.push(String(e.stack || e)));
    page.on('console', m => { if (m.type() === 'error') page.problems.consoleErrors.push(m.text()); });
    context.on('requestfailed', r => {
      if (!page.isClosed()) page.problems.requestFailed.push(`${r.method()} ${r.url()} ${r.failure()?.errorText}`);
    });
    return page;
  }

  /** Cold start: the browser is closed, opened again, and the app loaded. */
  async open({ timeout = START_TIMEOUT } = {}) {
    await this.close();
    const page = await this.newPage();
    const begun = Date.now();
    await page.goto(this.server.url, { timeout, waitUntil: 'commit' });
    await appUp(page, timeout);
    page.startMs = Date.now() - begun;
    return page;
  }

  /** First visit: online, until every file of precache.json is in a cache and the worker runs. */
  async install() {
    const page = await this.open();
    await shellStored(page);
    await this.firstStart(page);
    return page;
  }

  /** Until the app is up and at rest after a start that nothing was stored for. */
  async firstStart(page) {
    await appUp(page);
    await settled(page);
  }
}

// Up means: the canvas is there and the #boot overlay is gone. An error on the boot screen does
// not end the wait at once, since main.js can report one and still start; page.bootError keeps it.
async function appUp(page, timeout = START_TIMEOUT) {
  let failedAt = null;
  await until('the app to be up', async () => {
    const state = await page.evaluate(() => {
      const boot = document.getElementById('boot');
      return {
        error: document.getElementById('boot-error')?.textContent ?? '',
        up: !!document.querySelector('#out canvas') && (!boot || getComputedStyle(boot).display === 'none'),
      };
    }).catch(() => null);
    if (state?.error) {
      page.bootError = state.error;
      failedAt ??= Date.now();
    }
    if (state?.up) return true;
    if (failedAt && Date.now() - failedAt > 15000) throw new Error('The app did not start: ' + page.bootError);
    return false;
  }, timeout, 100);
}

async function shellStored(page) {
  await until('the service worker to hold every file of precache.json', () => page.evaluate(async () => {
    const registration = await navigator.serviceWorker.getRegistration();
    if (registration?.active?.state !== 'activated' || registration.installing) return false;
    const list = await (await fetch('precache.json')).json();
    for (const file of Object.keys(list.files)) {
      if (!await caches.match(new URL(file, location.href).href)) return false;
    }
    return true;
  }), 120000, 500);
}

const HIDE_OVERLAYS = '#toast, #diag-open { visibility: hidden !important; }';

async function screenshot(page) {
  return png.decode(await page.screenshot({ style: HIDE_OVERLAYS }));
}

/** A screenshot once three in a row show the same: the page has finished drawing. */
async function settled(page, timeout = 20000) {
  let last = await screenshot(page);
  let same = 0;
  return until('the page to stop changing', async () => {
    await sleep(250);
    const next = await screenshot(page);
    same = png.difference(last, next) < 0.0005 ? same + 1 : 0;
    last = next;
    return same >= 2 ? next : null;
  }, timeout, 0);
}

async function tap(page, [x, y]) {
  await page.mouse.click(x, y);
}

async function scroll(page, dy) {
  await page.mouse.move(layout.viewport.width / 2, layout.viewport.height / 2);
  await page.mouse.wheel(0, dy);
}

/** The text of the TEST panel. */
async function diagnostics(page) {
  await page.click('#diag-open');
  const text = await until('the diagnostics report', () => page.evaluate(() => {
    const value = document.getElementById('diag-text').textContent;
    return value.includes('\n') ? value : null;
  }));
  await page.click('#diag-close');
  return text;
}

/** The "Fehler:" part of the report, "keine" when all is well. */
const reportedErrors = report => report.match(/^Fehler: ([\s\S]*?)\nGerät:/m)?.[1].trim() ?? '(no Fehler line in the report)';

async function artifact(page, name) {
  fs.mkdirSync(ARTIFACTS, { recursive: true });
  await page.screenshot({ path: path.join(ARTIFACTS, `${BROWSER}-${name}.png`) }).catch(() => {});
}

module.exports = {
  ARTIFACTS, BROWSER, SITE, Phone, START_TIMEOUT, appUp, artifact, diagnostics, reportedErrors, screenshot,
  scroll, settled, shellStored, sleep, tap, tempDir, until,
};
