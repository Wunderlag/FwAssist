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
    let file;
    for await (const [name, handle] of maps.value.entries()) if (name.startsWith('map.pmtiles')) file = handle;
    const writer = await file.createWritable({ keepExistingData: true });
    await writer.truncate((await file.getFile()).size >> 1);
    await writer.close();
    return `maps/${maps.value.name}/map.pmtiles`;
  });
  const report = await startsAndOpensMap(phone, 'cut-off-map');
  assert.match(report, /Verworfen \(beschädigt\): .*map\.pmtiles/, report);
  t.diagnostic(`dropped as expected: ${path}`);
});

// Cuts the lists of stored files off in the middle, as a write does that the phone interrupted.
const breakLists = async names => {
  const root = await (await navigator.storage.getDirectory()).getDirectoryHandle('fwassist-data');
  for (const name of names) {
    const writer = await (await root.getFileHandle(name, { create: true })).createWritable();
    await writer.write('{"number": 99, "files": {"maps/');
    await writer.close();
  }
};

const mapSize = phone => withStorage(phone, async () => {
  try {
    const root = await (await navigator.storage.getDirectory()).getDirectoryHandle('fwassist-data');
    const maps = await (await (await root.getDirectoryHandle('files')).getDirectoryHandle('maps')).values().next();
    for await (const [name, handle] of maps.value.entries()) {
      if (name.startsWith('map.pmtiles')) return (await handle.getFile()).size;
    }
    return 0;
  } catch {
    return 0;
  }
});

test('with one of the two file lists broken the other is used and nothing is lost', async t => {
  const phone = await provisioned(t);
  const before = await mapSize(phone);
  await withStorage(phone, breakLists, ['manifest-a.json']);
  const first = await startsAndOpensMap(phone, 'one-broken-list');
  await phone.close();
  await withStorage(phone, breakLists, ['manifest-b.json']);
  const second = await startsAndOpensMap(phone, 'other-broken-list');
  for (const report of [first, second]) {
    assert.doesNotMatch(report, /Verworfen/, report);
    assert.match(report, /Beim Start zurückgeholt: [1-9]/, report);
  }

  assert.equal(phone.bootError ?? '', '', 'a list that cannot be read is no failed start');
  assert.equal(await mapSize(phone), before);
});

test('with both file lists broken the stored maps are kept, and the app says so', async t => {
  const phone = await provisioned(t);
  const before = await mapSize(phone);
  assert.ok(before > 1000000, 'the map is on the device before the damage');
  await withStorage(phone, breakLists, ['manifest-a.json', 'manifest-b.json']);
  const report = await startsAndOpensMap(phone, 'both-lists-broken');
  assert.match(report, /Dateiliste: beide Listen unlesbar/, report);
  assert.match(report, /Beim Start zurückgeholt: [1-9]/, report);
  assert.equal(await mapSize(phone), before, 'only a network would bring the map back');
});
