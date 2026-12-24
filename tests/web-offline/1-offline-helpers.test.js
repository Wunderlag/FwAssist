'use strict';
// Plan test 1: installed once, the app opens every helper without a network and never asks for one.

const test = require('node:test');
const assert = require('node:assert/strict');
const { Phone, diagnostics, reportedErrors } = require('./lib/app');
const { failedRequests, openEveryHelper, ownRequests } = require('./lib/flows');

async function walk(t, phone, goDark) {
  const installer = await phone.install();
  assert.deepEqual(installer.problems.pageErrors, []);
  await phone.close();
  await goDark();
  const mark = phone.server.mark();

  const page = await phone.open();
  const broken = await openEveryHelper(t, page);
  const report = await diagnostics(page);

  assert.deepEqual(ownRequests(phone, mark), [], 'requests that reached the server without a network');
  assert.deepEqual(failedRequests(page), [], 'requests the page tried and that failed');
  // Last, so that a helper that does not open does not hide what the network saw.
  assert.deepEqual(broken, [], 'helpers that did not open cleanly');
  assert.equal(reportedErrors(report), 'keine', report);
}

async function withPhone(run) {
  const phone = new Phone();
  await phone.start();
  try {
    await run(phone);
  } finally {
    await phone.dispose();
  }
}

test('every helper opens in flight mode, and nothing is asked of the network', t =>
  withPhone(phone => walk(t, phone, () => phone.goOffline())));

// The browser believes it is online (bars, but nothing gets through), and the server sees every
// request the app or its service worker would make, which the emulated flight mode may swallow.
test('every helper opens with a dead network the browser believes in, and nothing is asked of it', t =>
  withPhone(phone => walk(t, phone, () => phone.server.goOffline())));
