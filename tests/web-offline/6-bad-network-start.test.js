'use strict';
// Plan test 6: once installed, the start never waits for the network, however bad it is.

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const { Phone } = require('./lib/app');
const { makeVariant } = require('./lib/variant');

const median = values => [...values].sort((a, b) => a - b)[values.length >> 1];

async function startTime(phone) {
  const page = await phone.open();
  assert.deepEqual(page.problems.pageErrors, []);
  return page.startMs;
}

async function installedWithBaseline(t) {
  const phone = new Phone();
  await phone.start();
  t.after(() => phone.dispose());
  await phone.install();
  await phone.close();
  await phone.goOffline();
  const offline = [];
  for (let i = 0; i < 3; i++) offline.push(await startTime(phone));
  await phone.close();
  await phone.goOnline();
  phone.server.bytesPerSecond = 3000;
  phone.server.abortEvery = 2;
  return { phone, baseline: median(offline), limit: 1.5 * median(offline) + 1000 };
}

async function within(t, phone, baseline, limit) {
  const slow = [];
  for (let i = 0; i < 3; i++) slow.push(await startTime(phone));
  t.diagnostic(`offline ${baseline} ms, on the bad network ${slow.join(', ')} ms, limit ${Math.round(limit)} ms`);
  for (const ms of slow) assert.ok(ms <= limit, `start took ${ms} ms, offline ${baseline} ms`);
}

test('a crawling, breaking network does not slow the start', async t => {
  const { phone, baseline, limit } = await installedWithBaseline(t);
  await within(t, phone, baseline, limit);
});

test('a new build waiting on a crawling network does not slow the start', async t => {
  const b = makeVariant();
  t.after(() => fs.rmSync(b.dir, { recursive: true, force: true }));
  const { phone, baseline, limit } = await installedWithBaseline(t);
  phone.server.siteDir = b.dir;
  await within(t, phone, baseline, limit);
});
