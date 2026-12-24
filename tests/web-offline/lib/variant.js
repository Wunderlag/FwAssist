'use strict';
// A second build for the update tests, without building twice: a copy of the site under another
// build stamp with one visible change (the page title gets a "B"). Hashes of index.html that the
// site's own lists may carry are rewritten too, so a shell that verifies its files takes it.

const crypto = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');
const { SITE, tempDir } = require('./app');

function makeVariant() {
  const dir = tempDir('site-b');
  fs.cpSync(SITE, dir, { recursive: true });
  const build = JSON.parse(fs.readFileSync(path.join(dir, 'build.json'), 'utf8')).build;
  const next = build + '-b';

  const index = path.join(dir, 'index.html');
  const before = fs.readFileSync(index);
  const changed = before.toString('utf8').replace('<title>FwAssist</title>', '<title>FwAssist B</title>');
  if (changed === before.toString('utf8')) throw new Error('index.html has no <title>FwAssist</title> to change');
  fs.writeFileSync(index, changed);

  const swaps = [[build, next]];
  for (const algorithm of ['sha256', 'sha384', 'sha512']) {
    for (const encoding of ['base64', 'hex']) {
      const hash = data => crypto.createHash(algorithm).update(data).digest(encoding);
      swaps.push([hash(before), hash(changed)]);
    }
  }
  // Only the top level: the site's own scripts and lists, not the .NET runtime.
  for (const name of fs.readdirSync(dir)) {
    if (!/\.(js|json|html|webmanifest)$/.test(name)) continue;
    const file = path.join(dir, name);
    let text = fs.readFileSync(file, 'utf8');
    for (const [from, to] of swaps) text = text.split(from).join(to);
    fs.writeFileSync(file, text);
  }
  // The worker checks every file against the SHA-256 the list gives for it, and the build stamp
  // above changed more files than index.html: the list is made anew, as the build script makes it.
  const listPath = path.join(dir, 'precache.json');
  const list = JSON.parse(fs.readFileSync(listPath, 'utf8'));
  if (list.files && !Array.isArray(list.files)) {
    for (const file of Object.keys(list.files)) {
      list.files[file] = crypto.createHash('sha256').update(fs.readFileSync(path.join(dir, file))).digest('hex');
    }
    fs.writeFileSync(listPath, JSON.stringify(list));
  }

  return { dir, build, next };
}

/** The largest file of the .NET runtime, as the file whose download breaks off. */
function largestRuntimeFile(dir) {
  const folder = path.join(dir, '_framework');
  return fs.readdirSync(folder)
    .map(name => ({ name, size: fs.statSync(path.join(folder, name)).size }))
    .sort((a, b) => b.size - a.size)[0];
}

module.exports = { largestRuntimeFile, makeVariant };
