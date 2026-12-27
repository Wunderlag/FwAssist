'use strict';
// Plan test 8: what the app says and asks for around an update, and what a reset leaves alone.

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { Phone, SITE, artifact, tempDir, until } = require('./lib/app');
const { loadMapPack, openStatus, ownRequests, storedFiles } = require('./lib/flows');
const { largestRuntimeFile, makeVariant } = require('./lib/variant');

test('right after an app update STATUS asks for a restart and does not call the phone unready', async t => {
  const b = makeVariant();
  const phone = new Phone();
  await phone.start();
  t.after(async () => {
    await phone.dispose();
    fs.rmSync(b.dir, { recursive: true, force: true });
  });
  await phone.install();
  await phone.close();

  phone.server.siteDir = b.dir;
  const page = await phone.open();
  await until('the new build to have taken over', () => page.evaluate(async next =>
    (await caches.keys()).join() === 'fwassist-shell-' + next, b.next), 120000, 500);

  const { build, lines } = await page.evaluate(() => globalThis.fwassistStatus());
  assert.equal(build, b.build, 'the page still runs the old build');
  assert.ok(lines.some(l => l.level === 'hint' && l.title === 'Neue Version geladen'), JSON.stringify(lines));
  assert.deepEqual(lines.filter(l => l.level === 'bad'), []);
});

// What the update block of STATUS says and offers.
const updateBlock = page => page.evaluate(() => ({
  text: document.getElementById('update-text').textContent,
  button: document.getElementById('update-button').textContent,
}));
const offered = (page, button, timeout = 120000) => until(`the button ${button}`,
  async () => (await updateBlock(page)).button === button, timeout);

test('a new version is loaded and started from STATUS without closing the app, and the maps stay', async t => {
  const b = makeVariant();
  const phone = new Phone();
  await phone.start();
  t.after(async () => {
    await phone.dispose();
    fs.rmSync(b.dir, { recursive: true, force: true });
  });
  await loadMapPack(phone, await phone.install());
  const page = await phone.open();
  const maps = Object.keys(await storedFiles(page)).sort();
  assert.notDeepEqual(maps, []);
  await openStatus(page);
  await offered(page, 'AUF NEUE VERSION PRÜFEN', 5000);

  await page.click('#update-button');
  await offered(page, 'NOCH EINMAL PRÜFEN');
  assert.match((await updateBlock(page)).text, /^Keine neuere Version gefunden/);

  phone.server.siteDir = b.dir;
  await page.evaluate(() => {
    globalThis.progress = [];
    navigator.serviceWorker.addEventListener('message', () => progress.push(document.getElementById('update-progress').value));
  });
  await page.click('#update-button');
  await offered(page, 'NEU STARTEN');
  const progress = await page.evaluate(() => globalThis.progress);
  assert.ok(progress.length > 10 && progress.at(-1) === 1, `progress: ${progress}`);
  assert.equal(await page.title(), 'FwAssist', 'nothing restarts without a tap');

  // The new version is whole on the device: the network may be gone by now.
  await phone.goOffline();
  const mark = phone.server.mark();
  await page.click('#update-button');
  await until('the new version to run', async () =>
    (await page.evaluate(async () => (await globalThis.fwassistStatus?.())?.build).catch(() => null)) === b.next, 90000);
  assert.equal(await page.title(), 'FwAssist B');
  assert.deepEqual(ownRequests(phone, mark), []);
  await until('the maps to be back', async () =>
    (await page.evaluate(async () => (await globalThis.fwassistStatus()).state.restoredFiles)) === maps.length, 60000);
  assert.deepEqual(Object.keys(await storedFiles(page)).sort(), maps);
});

test('without a network or with a download that breaks off the search says so and the version stays', async t => {
  const b = makeVariant();
  const phone = new Phone();
  await phone.start();
  t.after(async () => {
    await phone.dispose();
    fs.rmSync(b.dir, { recursive: true, force: true });
  });
  const page = await phone.install();
  await openStatus(page);
  await phone.goOffline();
  await page.click('#update-button');
  await offered(page, 'NOCH EINMAL PRÜFEN');
  assert.match((await updateBlock(page)).text, /^Keine Verbindung/);

  await phone.goOnline();
  const broken = largestRuntimeFile(b.dir);
  phone.server.siteDir = b.dir;
  phone.server.aborts = [{ match: new RegExp(broken.name.replaceAll('.', '\\.') + '$'), afterBytes: Math.floor(broken.size / 2) }];
  await page.click('#update-button');
  await offered(page, 'NOCH EINMAL VERSUCHEN');
  const { build, lines } = await page.evaluate(() => globalThis.fwassistStatus());
  assert.equal(build, b.build);
  assert.ok(lines.some(l => l.level === 'ok' && l.title === 'App ist vollständig auf dem Gerät'), JSON.stringify(lines));

  // The next try gets it whole.
  phone.server.aborts = [];
  await page.click('#update-button');
  await offered(page, 'NEU STARTEN');
});

test('a new version found at the start offers the restart on a bar, which leaves by itself', async t => {
  const b = makeVariant();
  const phone = new Phone();
  await phone.start();
  t.after(async () => {
    await phone.dispose();
    fs.rmSync(b.dir, { recursive: true, force: true });
  });
  await phone.install();
  phone.server.siteDir = b.dir;
  const page = await phone.open();
  await page.waitForSelector('#update-bar.open', { timeout: 120000 });
  await artifact(page, 'update-bar');
  await page.waitForSelector('#update-bar', { state: 'hidden', timeout: 20000 });
  assert.equal(await page.title(), 'FwAssist');

  await openStatus(page);
  assert.equal((await updateBlock(page)).button, 'NEU STARTEN');
  await artifact(page, 'update-status');
});

test('the restart waits for a Kartenpaket that is still loading', async t => {
  const b = makeVariant();
  const phone = new Phone();
  await phone.start();
  t.after(async () => {
    await phone.dispose();
    fs.rmSync(b.dir, { recursive: true, force: true });
  });
  await phone.install();
  phone.server.siteDir = b.dir;
  const page = await phone.open();
  await offered(page, 'NEU STARTEN');

  const mark = phone.server.mark();
  phone.server.aborts = [];
  const loaded = loadMapPack(phone, page);
  await until('the Kartenpaket to be asked for', () => {
    if (!phone.server.requestsSince(mark).some(r => r.path.endsWith('/packs.json'))) return false;
    phone.server.bytesPerSecond = 3000000;
    return phone.server.requestsSince(mark).some(r => r.path.endsWith('-web.zip'));
  }, 60000, 20);
  await page.evaluate(() => document.getElementById('update-button').click());
  await page.waitForSelector('#diag.open', { timeout: 10000 });
  await until('the reason to be named', async () => /^Karten oder Dokumente werden gerade geladen/.test((await updateBlock(page)).text), 10000);
  assert.equal(await page.title(), 'FwAssist');

  await page.click('#diag-close');
  phone.server.bytesPerSecond = 0;
  await loaded;
  const maps = Object.keys(await storedFiles(page)).length;
  await page.evaluate(() => document.getElementById('update-button').click());
  await until('the new version to run with the map', async () =>
    (await page.evaluate(async () => (await globalThis.fwassistStatus?.())?.state.restoredFiles).catch(() => null)) === maps, 90000);
  assert.equal(await page.title(), 'FwAssist B');
});

test('the reset removes the app and leaves the other pages of the same address alone', async t => {
  const site = tempDir('site-shared');
  fs.cpSync(SITE, site, { recursive: true });
  fs.mkdirSync(path.join(site, 'docs'));
  fs.writeFileSync(path.join(site, 'docs/sw.js'), '');
  const phone = new Phone(site);
  await phone.start();
  t.after(async () => {
    await phone.dispose();
    fs.rmSync(site, { recursive: true, force: true });
  });
  const page = await phone.install();
  await page.evaluate(async () => {
    localStorage.setItem('docs.theme', 'dark');
    await (await caches.open('docs')).put('/docs/page', new Response('page'));
    await navigator.serviceWorker.register('docs/sw.js', { scope: 'docs/' });
  });
  assert.ok(await page.evaluate(() => Object.keys(localStorage).some(k => k.startsWith('fwassist.'))));

  // Cut off, so that the page does not come up again and store everything anew.
  phone.server.goOffline();
  page.on('dialog', dialog => dialog.accept());
  await page.click('#diag-open');
  await page.click('#diag-reset');
  await until('the page to have reloaded into the dead network', () => page.url().startsWith('chrome-error:') || page.evaluate(() => !globalThis.fwassistStatus).catch(() => false));
  await phone.close();

  phone.server.reset();
  const after = await phone.newPage();
  await after.goto(phone.server.url + 'build.json');
  const left = await after.evaluate(async () => ({
    keys: Object.keys(localStorage),
    caches: await caches.keys(),
    scopes: (await navigator.serviceWorker.getRegistrations()).map(r => new URL(r.scope).pathname),
    folders: await Array.fromAsync((await navigator.storage.getDirectory()).keys()),
  }));
  assert.deepEqual(left, { keys: ['docs.theme'], caches: ['docs'], scopes: ['/docs/'], folders: [] });
});
