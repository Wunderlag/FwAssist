'use strict';
// Plan test 7: the app is ended, or the phone runs short, while a map is stored or read. Whatever
// the moment, a whole map is on the device afterwards.

const test = require('node:test');
const assert = require('node:assert/strict');
const { Phone, until } = require('./lib/app');
const { loadMapPack } = require('./lib/flows');

const NEW_SIZE = 3000000;

async function provisioned(t) {
  const phone = new Phone();
  await phone.start();
  t.after(() => phone.dispose());
  const files = await loadMapPack(phone, await phone.install());
  const path = Object.keys(files).find(name => name.endsWith('/map.pmtiles'));
  return { phone, path, size: files[path].size };
}

const status = page => page.evaluate(() => globalThis.fwassistStatus());

/** Replaces the map in the app's memory and lets only `lists` writes of the file list through. */
async function updateMapAndStop(phone, path, lists) {
  const page = await phone.open();
  await page.evaluate(([allowed, file, size]) => {
    globalThis.heldBack = 0;
    const post = Worker.prototype.postMessage;
    let seen = 0;
    Worker.prototype.postMessage = function (message, ...rest) {
      if (message?.op === 'write' && message.path.startsWith('manifest') && ++seen > allowed) {
        globalThis.heldBack++;
        return;
      }
      post.call(this, message, ...rest);
    };
    globalThis.getDotnetRuntime(0).Module.FS.writeFile('/data/' + file, new Uint8Array(size).fill(7));
  }, [lists, path, NEW_SIZE]);
  await until('the write of the list to be held back', () => page.evaluate(() => globalThis.heldBack > 0));
  await phone.close();
}

for (const [lists, what] of [[0, 'before the list is written'], [1, 'right after the list was written']]) {
  test(`an app ended during a map update, ${what}, has a whole map at the next start`, async t => {
    const { phone, path, size } = await provisioned(t);
    await phone.goOffline();
    await updateMapAndStop(phone, path, lists);

    for (const start of ['next', 'one after']) {
      const { files, state } = await status(await phone.open());
      assert.deepEqual(state.dropped, [], `${start} start`);
      assert.equal(files[path]?.size, lists === 0 ? size : NEW_SIZE, `${start} start`);
    }
  });
}

test('a file that cannot be read at one start is kept for the next', async t => {
  const { phone, path, size } = await provisioned(t);
  await phone.goOffline();

  const context = await phone.close().then(() => phone.launch());
  await context.addInitScript(() => {
    const read = Blob.prototype.arrayBuffer;
    Blob.prototype.arrayBuffer = function () {
      return this.size > 1000000 ? Promise.reject(new RangeError('Array buffer allocation failed')) : read.call(this);
    };
  });
  const page = await phone.newPage();
  await page.goto(phone.server.url);
  await until('the app to be up', () => page.evaluate(() => !!document.querySelector('#out canvas') && !!globalThis.fwassistStatus));
  const short = await status(page);
  assert.ok(short.state.unreadable.includes(path));
  assert.deepEqual(short.state.dropped, []);
  assert.ok(short.lines.some(l => l.level === 'bad' && l.title === 'Gespeicherte Dateien gerade nicht lesbar'), JSON.stringify(short.lines));

  // Something else is stored in the meantime, which writes the list anew.
  await page.evaluate(() => globalThis.getDotnetRuntime(0).Module.FS.writeFile('/data/other.json', '{}'));
  await until('the other file to be stored', async () => 'other.json' in (await status(page)).files);
  await phone.close();

  const healthy = await status(await phone.open());
  assert.deepEqual(healthy.state.unreadable, []);
  assert.deepEqual(healthy.state.dropped, []);
  assert.equal(healthy.files[path]?.size, size);
});

test('a setting the browser refuses to store is named under STATUS', async t => {
  const phone = new Phone();
  await phone.start();
  t.after(() => phone.dispose());
  await (await phone.launch()).addInitScript(() => {
    Storage.prototype.setItem = () => { throw new DOMException('full', 'QuotaExceededError'); };
  });
  const page = await phone.newPage();
  await page.goto(phone.server.url);
  await phone.firstStart(page);
  const { lines } = await status(page);
  assert.ok(lines.some(l => l.level === 'bad' && l.title === 'Einstellungen werden nicht gespeichert.'), JSON.stringify(lines));
});
