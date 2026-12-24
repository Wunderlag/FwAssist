'use strict';
// Plan test 3: an update whose download breaks off leaves the old build whole; a complete one
// takes over.

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const { Phone, diagnostics, reportedErrors, until } = require('./lib/app');
const { failedRequests, openEveryHelper, ownRequests } = require('./lib/flows');
const { largestRuntimeFile, makeVariant } = require('./lib/variant');

// No update is on its way any more, whether the last one was stored or given up.
const updateSettled = page => page.evaluate(async () =>
  !(await navigator.serviceWorker.getRegistration())?.installing);

test('a broken update keeps the old build, a whole one takes over at the next cold start', async t => {
  const b = makeVariant();
  const phone = new Phone();
  await phone.start();
  t.after(async () => {
    await phone.dispose();
    fs.rmSync(b.dir, { recursive: true, force: true });
  });

  await phone.install();
  await phone.close();

  // B is out, and one of its files never arrives whole.
  const broken = largestRuntimeFile(b.dir);
  phone.server.siteDir = b.dir;
  phone.server.aborts = [{ match: new RegExp(broken.name.replaceAll('.', '\\.') + '$'), afterBytes: Math.floor(broken.size / 2) }];
  let mark = phone.server.mark();
  let page = await phone.open();
  await until(`the download of ${broken.name} to break off`,
    () => phone.server.requestsSince(mark).some(r => r.outcome.startsWith('aborted')), 60000);
  await until('the failed update to be given up', () => updateSettled(page), 60000);
  await phone.close();

  await phone.goOffline();
  mark = phone.server.mark();
  page = await phone.open();
  assert.equal(await page.title(), 'FwAssist', 'the old page is served');
  const afterBreak = await openEveryHelper(t, page);
  assert.deepEqual(afterBreak, [], 'helpers that did not open cleanly');
  let report = await diagnostics(page);
  assert.ok(report.includes(`Version: ${b.build}\n`), report);
  assert.equal(reportedErrors(report), 'keine', report);
  assert.deepEqual(ownRequests(phone, mark), []);
  assert.deepEqual(failedRequests(page), []);
  await phone.close();

  // The network is whole again.
  await phone.goOnline();
  page = await phone.open();
  await until('the new build to be stored', () => page.evaluate(async next => {
    const registration = await navigator.serviceWorker.getRegistration();
    if (registration.installing) return false;
    if (registration.waiting) return true;
    return (await (await fetch('build.json')).json()).build === next;
  }, b.next).catch(() => false), 120000, 500);
  await phone.close();

  await phone.goOffline();
  mark = phone.server.mark();
  page = await phone.open();
  report = await diagnostics(page);
  assert.ok(report.includes(`Version: ${b.next}\n`), report);
  assert.equal(await page.title(), 'FwAssist B');
  assert.equal(reportedErrors(report), 'keine', report);
  assert.deepEqual(ownRequests(phone, mark), []);
  assert.deepEqual(failedRequests(page), []);
  assert.deepEqual(page.problems.pageErrors, []);
});

test('an update with a file that is not what its list says is refused, and the old build stays', async t => {
  const b = makeVariant();
  const phone = new Phone();
  await phone.start();
  t.after(async () => {
    await phone.dispose();
    fs.rmSync(b.dir, { recursive: true, force: true });
  });

  await phone.install();
  await phone.close();

  // B arrives whole, but one file was changed on the way: same size, one byte different.
  const changed = largestRuntimeFile(b.dir);
  const file = `${b.dir}/_framework/${changed.name}`;
  const bytes = fs.readFileSync(file);
  bytes[bytes.length >> 1] ^= 0xff;
  fs.writeFileSync(file, bytes);
  phone.server.siteDir = b.dir;
  const mark = phone.server.mark();
  let page = await phone.open();
  await until(`${changed.name} to have been fetched`,
    () => phone.server.requestsSince(mark).some(r => r.path.endsWith(changed.name)), 60000);
  await until('the update to be given up', () => updateSettled(page), 60000);
  await phone.close();

  await phone.goOffline();
  page = await phone.open();
  assert.equal(await page.title(), 'FwAssist', 'the old page is served');
  const report = await diagnostics(page);
  assert.ok(report.includes(`Version: ${b.build}\n`), report);
  assert.equal(reportedErrors(report), 'keine', report);
  assert.deepEqual(page.problems.pageErrors, []);
});
