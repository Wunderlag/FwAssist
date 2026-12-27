# FwAssist.App.Browser

A second head beside `FwAssist.App.Android`: the same helpers, compiled to WebAssembly with
Avalonia Browser and served as a static site. It exists to answer one question before anything is
built properly: do the app, its storage and a start without a network hold in Safari on an iPhone,
installed from the share sheet as a web app?

It is a spike. The project is in neither `FwAssist.sln` nor `FwAssist.Host.slnf`, has the
analyzers off and no lock file, and carries no tests.

## What is in it

| File | Job |
|---|---|
| `Program.cs` | Wires `HelperServices` by hand, as `MainActivity` does. Everything but the documents is there. |
| `Browser*.cs`, `wwwroot/services.js` | Position, compass, signal, screen wake lock, dialler, links, screen reader and QR scanner over browser APIs. |
| `LocalStorageSettings.cs` | `IHelperSettings` over `localStorage`, all values under one key so a write of several is all or nothing. |
| `wwwroot/sw.js` | Fetches every file of the build at install and answers the app from that cache alone. A new build takes over only once it is stored whole. |
| `wwwroot/main.js` | Copies the site's private storage (OPFS) into .NET's in-memory `/data` before the app starts and copies changes back while it runs, both in parts of 4 MB; shows STATUS with what the browser granted. |
| `wwwroot/opfs-worker.js` | The writes to OPFS, through sync access handles, which every Safari with OPFS has. |

The Kartenpaket comes from the site itself (`packs/`), not from GitHub Releases: those send no CORS
header. `scripts/web-spike/make_web_pack.py` rebuilds the published zip without the terrain model
and the address index, which FwAssist never unpacks, from 114 MB to 22 MB.
The road graph goes without what the app never reads (`small_roads.py`): München's shrinks from 123 MB
to 80 MB unpacked.

Everything under `/data` is in the page's memory, and an iPhone ends a page that takes too much. An
iPhone 8 did so while loading München's road graph. So a file gets its full size before it is filled
(`RegionPackLibrary`), no file is copied as a whole, and the browser computes the SHA-256 of what was
downloaded: .NET's own in a browser first collects all of it in memory. In Chromium the most memory
the page took while loading that graph fell from 1.26 GB to 0.56 GB. At 0.73 GB, before the last of
these, the iPhone 8 still ended the page; it has not been tried again since.

## Build and publish

```bash
dotnet workload install wasm-tools
SITE_URL=https://<owner>.github.io/<repo>/ scripts/web-spike/build.sh   # writes out/web-spike/site
```

`.github/workflows/web-spike.yml` runs that on every push to one of the browser head's two branches and force-pushes the
site to `gh-pages`. GitHub Pages serves it once the repository's Pages source is set to that branch.

## Offline rules

- `sw.js` stores a build only whole: every file is checked against the SHA-256 in `precache.json`
  before it is kept, and a build that fails stays out while the old one goes on serving.
- A new build is looked for at every start and by AUF NEUE VERSION PRÜFEN in STATUS. Once it is stored
  whole the app offers NEU STARTEN, for 15 seconds on a bar and in STATUS until it is used. It never
  restarts by itself, and not while a Kartenpaket or a document is loading or not yet stored.
- `main.js` keeps two lists of the stored files and writes them in turn, with each file's size and
  SHA-256. A file that fails its check at the start is dropped and named under STATUS; with both
  lists unreadable the files on the device are kept as they are, since only a network brings them back.
- A Wehr's documents stay in the site's private storage (OPFS). Their copies under `/data` are
  cut to empty files once stored, and `BrowserDocumentViewer` reads the stored copy. A sync is
  still held in memory until it is whole, hence the tighter caps in `Program.cs`.
- STATUS (`#diag-open`) says in plain German whether the phone is ready without a network and
  what to do if not; `globalThis.fwassistStatus()` gives the same as data.

`tests/web-offline` holds these rules to account; run it with `make web-offline-test`.

## Checked so far

In headless Chromium, by `tests/web-offline`: a cold start in flight mode through all 17 helpers,
the map and road graph from the device, an update cut off or tampered with, damaged lists and
files, evicted data and a start on a crawling network. On an iPhone 15 Pro (iOS 18.7, by hand, the
spike's build): start from the home screen in flight mode and after a restart, the map, the
vehicle's position and typing. Not checked on an iPhone yet: the position, compass, tone, QR
scanner, number keyboard, document viewer and a sync from a Nextcloud, which needs the server to
allow the site's origin (CORS).
