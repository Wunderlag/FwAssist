'use strict';
// A local HTTPS server for a built site, with the faults the tests switch on.

const crypto = require('node:crypto');
const fs = require('node:fs');
const https = require('node:https');
const os = require('node:os');
const path = require('node:path');
const { execFileSync } = require('node:child_process');

const TYPES = {
  '.css': 'text/css', '.html': 'text/html; charset=utf-8', '.js': 'text/javascript',
  '.json': 'application/json', '.png': 'image/png', '.wasm': 'application/wasm',
  '.webmanifest': 'application/manifest+json', '.zip': 'application/zip',
};

function makeCertificate() {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'web-offline-cert-'));
  execFileSync('openssl', ['req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-days', '2',
    '-subj', '/CN=localhost', '-addext', 'subjectAltName=DNS:localhost,IP:127.0.0.1',
    '-keyout', path.join(dir, 'key.pem'), '-out', path.join(dir, 'cert.pem')], { stdio: 'ignore' });
  const pair = { key: fs.readFileSync(path.join(dir, 'key.pem')), cert: fs.readFileSync(path.join(dir, 'cert.pem')) };
  fs.rmSync(dir, { recursive: true, force: true });
  return pair;
}

class SiteServer {
  constructor(siteDir, port) {
    this.siteDir = siteDir;
    this.port = port;
    this.origin = `https://localhost:${port}`;
    this.url = this.origin + '/';
    this.log = [];
    this.reset();
  }

  /** Back to a healthy network. */
  reset() {
    this.offline = false;
    this.bytesPerSecond = 0;
    /** {match: RegExp, afterBytes: number}: the response breaks off after that many bytes. */
    this.aborts = [];
    /** 2 breaks every second response off half-way. */
    this.abortEvery = 0;
    this.counter = 0;
  }

  async start() {
    this.server = https.createServer(makeCertificate(), (req, res) => this.handle(req, res));
    await new Promise((resolve, reject) => {
      this.server.once('error', reject);
      this.server.listen(this.port, resolve);
    });
  }

  async stop() {
    if (!this.server) return;
    this.server.closeAllConnections();
    await new Promise(resolve => this.server.close(resolve));
    this.server = null;
  }

  /** Every connection is cut from now on; what still arrives is logged first. */
  goOffline() {
    this.offline = true;
    this.server.closeAllConnections();
  }

  /** A position in the log; requestsSince(mark) lists what arrived after it. */
  mark() { return this.log.length; }
  requestsSince(mark) { return this.log.slice(mark); }

  handle(req, res) {
    const url = new URL(req.url, this.origin);
    const name = decodeURIComponent(url.pathname).slice(1) || 'index.html';
    const entry = { method: req.method, path: url.pathname + url.search, offline: this.offline, outcome: 'pending' };
    this.log.push(entry);
    res.on('error', () => {});

    if (this.offline) {
      entry.outcome = 'refused';
      req.socket.destroy();
      return;
    }

    const file = path.resolve(this.siteDir, name);
    if (!file.startsWith(path.resolve(this.siteDir) + path.sep) || !fs.existsSync(file) || !fs.statSync(file).isFile()) {
      entry.outcome = '404';
      res.writeHead(404, { 'Cache-Control': 'no-store' }).end();
      return;
    }

    let body = fs.readFileSync(file);
    // The pack catalogue names absolute addresses of the SITE_URL it was built for.
    if (name === 'packs/packs.json') {
      body = Buffer.from(body.toString('utf8').replace(/https:\/\/[^"]*?\/packs\//g, this.url + 'packs/'));
    }

    // no-store: the browser's HTTP cache must not stand in for the service worker's.
    const headers = {
      'Content-Type': TYPES[path.extname(file)] ?? 'application/octet-stream',
      'Content-Length': body.length,
      'Cache-Control': 'no-store',
      ETag: '"' + crypto.createHash('sha1').update(body).digest('hex') + '"',
    };

    let cutAt = null;
    const rule = this.aborts.find(a => a.match.test(url.pathname));
    if (rule) cutAt = Math.min(rule.afterBytes, body.length - 1);
    else if (this.abortEvery && ++this.counter % this.abortEvery === 0) cutAt = Math.floor(body.length / 2);

    res.writeHead(200, headers);
    this.send(res, body, cutAt, entry);
  }

  send(res, body, cutAt, entry) {
    const end = cutAt ?? body.length;
    const finish = () => {
      if (cutAt === null) {
        entry.outcome = 'sent';
        res.end();
      } else {
        entry.outcome = `aborted after ${end} of ${body.length} bytes`;
        res.socket?.destroy();
      }
    };
    res.flushHeaders();
    if (!this.bytesPerSecond) {
      if (end > 0) res.write(body.subarray(0, end), finish);
      else finish();
      return;
    }

    const step = Math.max(1, Math.floor(this.bytesPerSecond / 10));
    let at = 0;
    const timer = setInterval(() => {
      if (res.destroyed) {
        clearInterval(timer);
        return;
      }
      const next = Math.min(end, at + step);
      if (next > at) res.write(body.subarray(at, next));
      at = next;
      if (at >= end) {
        clearInterval(timer);
        finish();
      }
    }, 100);
    res.on('close', () => clearInterval(timer));
  }
}

module.exports = { SiteServer };
