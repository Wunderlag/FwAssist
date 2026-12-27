'use strict';
// Plan test 9: what a long press can mark, and a GPS that takes its time.

const test = require('node:test');
const assert = require('node:assert/strict');
const { Phone } = require('./lib/app');

async function started(t, prepare = async () => {}) {
  const phone = new Phone();
  await phone.start();
  t.after(() => phone.dispose());
  const page = await phone.newPage();
  await prepare(page);
  await page.goto(phone.server.url);
  await phone.firstStart(page);
  return page;
}

// The effect of a long press shows only on an iPhone; this holds the styles that decide it.
test('the browser can mark the texts of STATUS and of an input, not the app itself', async t => {
  const page = await started(t);
  const styles = await page.evaluate(() => {
    const input = document.querySelector('.avalonia-input-element') ?? document.querySelector('#out').appendChild(document.createElement('input'));
    const of = element => getComputedStyle(element).userSelect;
    return { app: of(document.querySelector('#out canvas')), input: of(input), status: of(document.querySelector('#diag .scroll')) };
  });
  assert.deepEqual(styles, { app: 'none', input: 'text', status: 'text' });
});

// Safari reports "unavailable" while the GPS of a phone without a SIM card is still searching.
test('a position that takes long to find is waited for, not taken for switched off', async t => {
  const page = await started(t, p => p.addInitScript(() => {
    globalThis.watches = new Map();
    Object.defineProperty(navigator, 'geolocation', { value: {
      watchPosition: (found, failed) => { watches.set(watches.size + 1, { found, failed }); return watches.size; },
      clearWatch: id => watches.delete(id),
      getCurrentPosition: () => {},
    } });
  }));

  const seen = await page.evaluate(async () => {
    const services = await import('./services.js');
    const fixes = [];
    const answer = services.startLocation(fix => fixes.push(fix.accuracy));
    const watch = [...watches.values()].at(-1);
    watch.failed({ code: 2, PERMISSION_DENIED: 1 });
    const result = { answer: await answer };
    await new Promise(resolve => setTimeout(resolve, 11000));
    result.watching = watches.size;
    watch.found({ timestamp: Date.now(), coords: { latitude: 48.1, longitude: 11.5, accuracy: 900 } });
    services.stopLocation();
    return { ...result, fixes, after: watches.size };
  });
  assert.deepEqual(seen, { answer: 'granted', watching: 1, fixes: [900], after: 0 });
});
