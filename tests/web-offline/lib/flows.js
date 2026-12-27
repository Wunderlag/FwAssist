'use strict';
// What a user does, in taps.

const assert = require('node:assert/strict');
const layout = require('./layout');
const png = require('./png');
const { artifact, scroll, settled, tap, until } = require('./app');

async function home(page, at = 'top') {
  await scroll(page, -10000);
  await settled(page);
  if (layout.scrolls[at] > 0) await scroll(page, layout.scrolls[at]);
  return settled(page);
}

/**
 * Opens each helper and comes back. Returns what went wrong, one line per helper, instead of
 * stopping at the first, so that the caller can still check what reached the network.
 */
async function openEveryHelper(t, page, { skip = [] } = {}) {
  const seen = [];
  const problems = [];
  const helpers = layout.helpers.filter(h => !skip.includes(h.name));
  for (const helper of helpers) {
    const errorsBefore = page.problems.pageErrors.length;
    const consoleBefore = page.problems.consoleErrors.length;
    const before = await home(page, helper.scroll);
    await tap(page, helper.tap);
    const opened = await settled(page);
    await artifact(page, `helper-${String(layout.helpers.indexOf(helper) + 1).padStart(2, '0')}`);
    const fail = what => problems.push(`${helper.name}: ${what}`);
    // The title bar, not the whole screen: a tile that only stays pressed is not a page.
    const isOpen = png.difference(before, opened, layout.titleBar) > 0.02;
    if (!isOpen) fail('tapping its tile did not open a page');
    for (const other of seen) {
      if (png.difference(other.image, opened) <= 0.005) fail(`shows the same page as ${other.name}`);
    }
    seen.push({ name: helper.name, image: opened });

    await tap(page, layout.back);
    const after = await settled(page);
    if (isOpen && png.difference(before, after, layout.titleBar) > 0.02) fail('the back arrow did not lead home');
    for (const error of page.problems.pageErrors.slice(errorsBefore)) fail('page error: ' + error.split('\n')[0]);
    for (const error of page.problems.consoleErrors.slice(consoleBefore)) fail('console error: ' + error.split('\n')[0]);
  }
  t.diagnostic(`opened ${seen.length} helpers`);
  return problems;
}

/** The files main.js lists as stored, path to { size, parts }; {} when there is no list. */
const storedFiles = page => page.evaluate(async () => {
  // main.js keeps two lists and writes them in turn; the one with the higher number is current.
  let best = null;
  for (const name of ['manifest-a.json', 'manifest-b.json']) {
    try {
      const root = await (await navigator.storage.getDirectory()).getDirectoryHandle('fwassist-data');
      const list = JSON.parse(await (await (await root.getFileHandle(name)).getFile()).text());
      if (!best || list.number > best.number) best = list;
    } catch {
      // Not there yet, or being written.
    }
  }

  return best?.files ?? {};
});

const stored = (page, ...suffixes) => until(`${suffixes.join(', ')} to be stored on the device`, async () => {
  const names = Object.keys(await storedFiles(page));
  return suffixes.every(s => names.some(n => n.startsWith('maps/') && n.endsWith('/' + s)));
}, 180000, 500);

/** Loads the Kartenpaket and its Straßennetz through the app, from the home screen at the top. */
async function loadMapPack(phone, page) {
  await settled(page);
  await tap(page, layout.hydrantenTile);
  await settled(page);
  await tap(page, layout.toMapPacks);
  await settled(page);
  const mark = phone.server.mark();
  await tap(page, layout.loadCatalog);
  await until('the pack catalogue to be fetched',
    () => phone.server.requestsSince(mark).some(r => r.path.endsWith('/packs.json') && r.outcome === 'sent'), 30000);
  await settled(page);
  await tap(page, layout.downloadPack);
  await stored(page, 'map.pmtiles', 'installed.json');
  await settled(page);
  await tap(page, layout.loadRoads);
  await stored(page, 'map.pmtiles', 'roads.gpkg', 'roads.json');
  return storedFiles(page);
}

/** STATUS, by the button that is always there. */
async function openStatus(page) {
  await page.click('#diag-open');
  await page.waitForSelector('#diag.open', { timeout: 10000 });
}

/** A page of the site's origin without the app running, to change what is stored. */
async function withStorage(phone, action, argument) {
  await phone.close();
  const page = await phone.newPage();
  await page.goto(phone.server.url + 'build.json');
  const result = await page.evaluate(action, argument);
  await phone.close();
  return result;
}

/** Requests that reached the server, without the browser's own check for a new sw.js. */
const ownRequests = (phone, mark) => phone.server.requestsSince(mark)
  // The one request allowed offline: the browser looks for a newer service worker by itself on
  // every navigation. The app has no say in it and does not wait for it.
  .filter(r => !/\/sw\.js(\?|$)/.test(r.path))
  .map(r => `${r.method} ${r.path} (${r.outcome})`);

const failedRequests = page => page.problems.requestFailed.filter(r => !/\/sw\.js(\?| )/.test(r));

module.exports = { failedRequests, home, loadMapPack, openEveryHelper, openStatus, ownRequests, storedFiles, withStorage };
