'use strict';
// Plan test 2: the Kartenpaket and Straßennetz loaded once are there after a cold start offline.

const test = require('node:test');
const assert = require('node:assert/strict');
const layout = require('./lib/layout');
const png = require('./lib/png');
const { Phone, artifact, diagnostics, reportedErrors, settled, tap } = require('./lib/app');
const { failedRequests, loadMapPack, ownRequests } = require('./lib/flows');

test('the map and road graph loaded online are shown after a cold start offline', async t => {
  const phone = new Phone();
  await phone.start();
  t.after(() => phone.dispose());

  const online = await phone.install();
  const files = await loadMapPack(phone, online);
  assert.deepEqual(online.problems.pageErrors, []);
  await phone.close();
  await phone.goOffline();
  const mark = phone.server.mark();

  const page = await phone.open();
  await settled(page);
  await tap(page, layout.hydrantenTile);
  const image = await settled(page);
  await artifact(page, 'offline-map');
  const variety = png.variety(image, layout.mapArea);
  t.diagnostic(`map area: ${variety.colours} colours, ${(variety.notDominant * 100).toFixed(0)} % not the main one`);
  assert.ok(variety.colours > 30 && variety.notDominant > 0.2, 'the map area is blank: ' + JSON.stringify(variety));

  const report = await diagnostics(page);
  assert.match(report, new RegExp(`Beim Start zurückgeholt: ${Object.keys(files).length} Dateien`), report);
  for (const name of Object.keys(files)) assert.ok(report.includes(name), `${name} is not in the report:\n${report}`);
  assert.doesNotMatch(report, /Verworfen/);
  assert.equal(reportedErrors(report), 'keine', report);
  assert.deepEqual(ownRequests(phone, mark), []);
  assert.deepEqual(failedRequests(page), []);
  assert.deepEqual(page.problems.pageErrors, []);
  assert.deepEqual(page.problems.consoleErrors, []);
});
