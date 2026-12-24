'use strict';
// Plan test 5: the stored data is gone (as when iOS evicts it) but the shell is still cached.

const test = require('node:test');
const assert = require('node:assert/strict');
const layout = require('./lib/layout');
const png = require('./lib/png');
const { Phone, artifact, diagnostics, reportedErrors, settled, tap } = require('./lib/app');
const { failedRequests, loadMapPack, ownRequests, withStorage } = require('./lib/flows');

test('with the stored data gone the app still starts offline', async t => {
  const phone = new Phone();
  await phone.start();
  t.after(() => phone.dispose());
  await loadMapPack(phone, await phone.install());

  await withStorage(phone, async () =>
    (await navigator.storage.getDirectory()).removeEntry('fwassist-data', { recursive: true }));
  await phone.goOffline();
  const mark = phone.server.mark();

  const page = await phone.open();
  const home = await settled(page);
  await tap(page, layout.hydrantenTile);
  const map = await settled(page);
  await artifact(page, 'evicted-data');
  assert.ok(png.difference(home, map) > 0.03, 'the Hydrantenkarte does not open');

  const report = await diagnostics(page);
  assert.match(report, /Beim Start zurückgeholt: 0 Dateien/, report);
  assert.equal(reportedErrors(report), 'keine', report);
  assert.deepEqual(ownRequests(phone, mark), []);
  assert.deepEqual(failedRequests(page), []);
  assert.deepEqual(page.problems.pageErrors, []);
  assert.deepEqual(page.problems.consoleErrors, []);
});
