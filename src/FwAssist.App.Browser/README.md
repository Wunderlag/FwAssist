# FwAssist.App.Browser (spike)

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
| `wwwroot/main.js` | Copies the site's private storage (OPFS) into .NET's in-memory `/data` before the app starts and copies changes back while it runs; shows the TEST panel with what the browser granted. |
| `wwwroot/opfs-worker.js` | The writes to OPFS, through sync access handles, which every Safari with OPFS has. |

The Kartenpaket comes from the site itself (`packs/`), not from GitHub Releases: those send no CORS
header. `scripts/web-spike/make_web_pack.py` rebuilds the published zip without the terrain model
and the address index, which FwAssist never unpacks, from 114 MB to 22 MB.

## Build and publish

```bash
dotnet workload install wasm-tools
SITE_URL=https://<owner>.github.io/<repo>/ scripts/web-spike/build.sh   # writes out/web-spike/site
```

`.github/workflows/web-spike.yml` runs that on every push to the spike's branch and force-pushes the
site to `gh-pages`. GitHub Pages serves it once the repository's Pages source is set to that branch.

## Checked so far

In headless Chromium at 390 × 844: first start, Kartenpaket and Straßennetz loaded and stored
(70 MB), then, with the server stopped, a cold start with the settings, the map, the vehicle's
position and a Schlauchweg over the road graph. Not checked anywhere: Safari.
