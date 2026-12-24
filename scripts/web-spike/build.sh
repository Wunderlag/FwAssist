#!/usr/bin/env bash
# Builds the browser spike as a static site: the published app, the list of files its service
# worker keeps on the device, and one Kartenpaket made small enough for a phone's browser.
#
#   SITE_URL=https://<owner>.github.io/<repo>/ scripts/web-spike/build.sh [out-dir]
#
# SITE_URL is where the site will be served; the Kartenpaket catalogue needs absolute https
# addresses. PACK picks the Landkreise by slug, comma-separated (default all of the catalogue), PACK= builds
# the site without any.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
out="${1:-$root/out/web-spike}"
site_url="${SITE_URL:?SITE_URL is required, e.g. https://example.github.io/fwassist/}"
pack="${PACK-all}"
build="$(date -u +%Y%m%d-%H%M)-$(git -C "$root" rev-parse --short HEAD)"

rm -rf "$out"
mkdir -p "$out"
dotnet publish "$root/src/FwAssist.App.Browser" -c Release -o "$out/publish" \
  -p:InformationalVersion="web-$build"

site="$out/site"
mv "$out/publish/wwwroot" "$site"
rm -rf "$out/publish"

# GitHub Pages compresses by itself, and without this file it drops every folder that starts
# with an underscore, which is where the .NET runtime lives.
find "$site" -type f \( -name '*.br' -o -name '*.gz' \) -delete
touch "$site/.nojekyll"

sed -i "s/__BUILD__/$build/g" "$site/sw.js"
printf '{"build":"%s"}\n' "$build" > "$site/build.json"

# Everything the app needs to start, each file with its SHA-256, for the service worker to fetch
# and check at install.
(cd "$site" && find . -type f ! -name sw.js ! -name precache.json ! -name .nojekyll -printf '%P\n' \
  | LC_ALL=C sort | BUILD="$build" python3 -c '
import hashlib, json, os, sys
files = {}
for path in sys.stdin.read().split("\n"):
    if path:
        with open(path, "rb") as f:
            files[path] = hashlib.sha256(f.read()).hexdigest()
json.dump({"build": os.environ["BUILD"], "files": files}, sys.stdout)') > "$out/precache.json"
mv "$out/precache.json" "$site/precache.json"

if [ -n "$pack" ]; then
  python3 "$root/scripts/web-spike/make_web_pack.py" "$pack" "$site/packs" "${site_url%/}/packs/"
fi

echo "Built $build into $site ($(du -sh "$site" | cut -f1))"
