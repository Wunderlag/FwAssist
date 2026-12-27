'use strict';
// Plan test 8: what the app says and asks for around an update, and what a reset leaves alone.

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { Phone, SITE, tempDir, until } = require('./lib/app');
const { makeVariant } = require('./lib/variant');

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
