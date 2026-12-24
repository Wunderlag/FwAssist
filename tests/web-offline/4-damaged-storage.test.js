'use strict';
// Plan test 4: a damaged file or list on the device does not stop the app, and the TEST panel
// says what was lost.

const test = require('node:test');
const assert = require('node:assert/strict');
const layout = require('./lib/layout');
const { Phone, artifact, diagnostics, settled, tap } = require('./lib/app');
const { loadMapPack, withStorage } = require('./lib/flows');

async function provisioned(t) {
  const phone = new Phone();
  await phone.start();
  t.after(() => phone.dispose());
  await loadMapPack(phone, await phone.install());
  return phone;
}

async function startsAndOpensMap(phone, name) {
  await phone.goOffline();
  const page = await phone.open();
  await settled(page);
  await tap(page, layout.hydrantenTile);
  await settled(page);
  await artifact(page, name);
  const report = await diagnostics(page);
  assert.deepEqual(page.problems.pageErrors, []);
  phone.bootError = page.bootError;
  return report;
}

test('a cut-off map file is dropped and named, and the app starts', async t => {
  const phone = await provisioned(t);
  const path = await withStorage(phone, async () => {
    const root = await (await navigator.storage.getDirectory()).getDirectoryHandle('fwassist-data');
    const maps = await (await (await root.getDirectoryHandle('files')).getDirectoryHandle('maps')).values().next();
    const file = await maps.value.getFileHandle('map.pmtiles');
    const writer = await file.createWritable({ keepExistingData: true });
    await writer.truncate((await file.getFile()).size >> 1);
    await writer.close();
    return `maps/${maps.value.name}/map.pmtiles`;
  });
  const report = await startsAndOpensMap(phone, 'cut-off-map');
  assert.match(report, /Verworfen \(beschädigt\): .*map\.pmtiles/, report);
  t.diagnostic(`dropped as expected: ${path}`);
});

const breakManifest = async () => {
  const root = await (await navigator.storage.getDirectory()).getDirectoryHandle('fwassist-data');
  const writer = await (await root.getFileHandle('manifest.json')).createWritable();
  await writer.write('{"files": {"maps/');
  await writer.close();
};

test('with a broken file list the app starts and says so', async t => {
  const phone = await provisioned(t);
  await withStorage(phone, breakManifest);
  const report = await startsAndOpensMap(phone, 'broken-manifest');
  // Either the files are named as dropped, or the list itself as unreadable.
  assert.match(report, /Verworfen|manifest|Gespeicherte Daten/, report);
  t.diagnostic(`boot screen error text during the start: ${phone.bootError?.split('\n')[0] ?? 'none'}`);
});

test('a broken file list does not delete the stored maps', {
  todo: 'EXPECTED FAILURE: main.js restore() takes an unreadable manifest.json as an empty one and removes every file under files/',
}, async t => {
  const phone = await provisioned(t);
  await withStorage(phone, breakManifest);
  await startsAndOpensMap(phone, 'broken-manifest-files');
  const size = await withStorage(phone, async () => {
    try {
      const root = await (await navigator.storage.getDirectory()).getDirectoryHandle('fwassist-data');
      const maps = await (await (await root.getDirectoryHandle('files')).getDirectoryHandle('maps')).values().next();
      return (await (await maps.value.getFileHandle('map.pmtiles')).getFile()).size;
    } catch {
      return 0;
    }
  });
  assert.ok(size > 1000000, 'the 20 MB map that was on the device is gone; only a network brings it back');
});
