# Offline tests for the browser head

Black-box tests of the site `scripts/web-spike/build.sh` builds: does the installed web app start
and work with no network? They drive a real browser against a local HTTPS server that can cut,
slow down and break the network. Nothing in them reaches into `sw.js` or `main.js`.

## Run

```bash
make web-offline-test                     # build into out/web-offline-site, then test
make web-offline-test WEB_BUILD=0 SITE_DIR=/path/to/site
SITE_DIR=/path/to/site node --test --test-concurrency=1 tests/web-offline/1-*.test.js
```

Needs Node 22, `openssl`, and a Playwright that `require('playwright')` finds (installed globally,
with `NODE_PATH` set) with its browser. There is no `package.json` and no npm dependency. The
build needs `dotnet`, the `wasm-tools` workload and, for the Kartenpaket, access to GitHub
Releases; the tests themselves talk to `localhost` only. A run takes about six minutes. The files
share port 8743 (`PORT=`), so they must run one at a time (`--test-concurrency=1`).

| Variable | Default | |
|---|---|---|
| `SITE_DIR` | `out/web-spike/site` | the built site (`make` passes `out/web-offline-site/site`) |
| `BROWSER` | `chromium` | or `webkit` |
| `PORT` | `8743` | the server rewrites the addresses in `packs/packs.json` to it |
| `ARTIFACTS` | `out/web-offline-shots` | screenshots of the last run |
| `START_TIMEOUT` | `90000` | ms to wait for the app |

Tests 2, 4 and 5 need a site built with a Kartenpaket (not `PACK=`).

## What each test proves

| File | Proves |
|---|---|
| `1-offline-helpers` | After one visit online, a cold start opens all 17 helpers and returns home, with no request to the server and no failed one. Once in flight mode, once with a dead network the browser believes in. |
| `2-offline-map` | A Kartenpaket and Straßennetz loaded through the app are restored after a cold start offline and the map is drawn. |
| `3-interrupted-update` | A new build whose download breaks off leaves the old one complete; once the network is whole the new one is active after a cold start. |
| `4-damaged-storage` | A cut-off map file or an unreadable file list does not stop the start, and the TEST panel says so. |
| `5-evicted-data` | With the stored data deleted but the shell cached, the app starts and the map page opens. |
| `6-bad-network-start` | On 3 kB/s with every second response broken off, also with a new build waiting, the start takes no more than 1.5 × the offline start + 1 s. |
| `7-interrupted-save` | An app ended in the middle of saving a map has a whole map at the next start, a file that cannot be read once is kept, and a setting the browser refuses to store is named under STATUS. |
| `8-updates` | STATUS finds, loads and starts a new version without closing the app and the maps stay; without a network or with a broken download the version stays; one found at the start is offered on a bar; the restart waits for a Kartenpaket still loading; after an app update STATUS asks for a restart; the reset leaves the other pages of the origin alone. |
| `9-platform` | The browser can mark the texts of STATUS, not the app; a position that takes long to find is waited for. |

A "cold start" closes the browser and opens it again with the same profile. The one request
allowed without a network is the browser's own check for a newer `sw.js`.

Known failures are findings about the app, not about the tests. A `todo` test in the output is an
expected failure with its reason; remove the `todo` once it passes.

The second build of tests 3 and 6 is not built: `lib/variant.js` copies the site, appends `-b` to
the build stamp, changes the page title to `FwAssist B` and rewrites any hash of `index.html` in
the top-level files.

## The canvas

The app's own UI is one `<canvas>`, so the tests tap by position and compare screenshots. All
positions are in `lib/layout.js`. A change to the home screen's order, a tile's text, a font or
the settings tabs moves them; take the screenshots in `ARTIFACTS` and correct that file.

## What they cannot prove

- Anything about Safari or iOS: installing from the share sheet, the standalone web app, eviction
  of storage after disuse, `navigator.storage.persist`, memory limits, a phone restart, suspend and
  resume. Those stay a manual test on a device.
- That the map is *correct*: test 2 only sees that the map area is not blank.
- What a helper does beyond opening: no input, no calculation, no Schlauchweg.
- Position, compass, camera, wake lock, tone, dialler.
- Requests made by a service worker that Chromium's offline emulation swallows are seen only in
  the dead-network variant of test 1.

## WebKit (CI)

`BROWSER=webkit` selects Playwright's WebKit, which must be installed where it runs
(`playwright install --with-deps webkit`). **The suite has never been run on it.** What leans on
Chromium and may need work there:

- All of them: the service worker behind a self-signed certificate is allowed by Chromium's
  `--ignore-certificate-errors`. WebKit gets only `ignoreHTTPSErrors`, which may not cover the
  service worker; a certificate trusted by the runner (e.g. `mkcert`) is the likely way out.
- `lib/app.js` turns off Chromium's `ServiceWorkerAutoPreload`, which would add a navigation
  request of the browser's own to the log.
- 1, 2, 3, 5: `context.setOffline` with a service worker behaves differently between engines.
- 4: damages files with `FileSystemFileHandle.createWritable`, which only newer WebKit has.
- 1 to 6: OPFS and service worker storage surviving a restart of a persistent context is checked
  in Chromium only.

Playwright's WebKit is not iOS Safari.
