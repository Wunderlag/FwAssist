#!/usr/bin/env python3
"""Makes Kartenpakete of CodeForFire/lagebuch-geodata loadable from a browser.

    make_web_pack.py <slug>[,<slug>...]|all <out-dir> <base-url>

The published zip cannot be used as it is: GitHub Releases send no CORS header, and most of the
zip is a terrain model FwAssist never reads, more than a phone's browser should hold in memory.
This writes the same zip with the two files FwAssist skips (elevation.tif, addresses.sqlite)
emptied, the road graph zip without what FwAssist never reads (small_roads.py), and a packs.json
that lists the packs at <base-url>. FwAssist checks the files it unpacks against pack.json and
roads.json. Only what the latter says of the graph is changed, so the map, the water points and the
boundary are still verified byte for byte as published.

The published road graph zip lies beside the smaller one: a phone that loaded its pack from an
earlier build of the site remembers that address and asks for it until it has loaded the list anew.
"""
import hashlib
import json
import pathlib
import sys
import urllib.request
import zipfile

import small_roads

CATALOG = "https://raw.githubusercontent.com/CodeForFire/lagebuch-geodata/main/packs.json"
EMPTIED = {"elevation.tif", "addresses.sqlite"}
CACHE = pathlib.Path.home() / ".cache" / "fwassist-web-spike"


def sha256(path):
    digest = hashlib.sha256()
    with open(path, "rb") as file:
        for block in iter(lambda: file.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


def fetch(url, expected_sha256):
    if not url.startswith("https://github.com/CodeForFire/lagebuch-geodata/releases/download/"):
        raise SystemExit(f"unexpected download address: {url}")
    CACHE.mkdir(parents=True, exist_ok=True)
    path = CACHE / url.rsplit("/", 1)[1]
    if not path.exists() or sha256(path) != expected_sha256:
        print(f"downloading {url}")
        urllib.request.urlretrieve(url, path)
    if sha256(path) != expected_sha256:
        raise SystemExit(f"checksum of {path.name} does not match the catalogue")
    return path


# The Open Database License asks for a word about a change.
ROADS_CHANGED = """
## Änderung für die Webversion von FwAssist

Weggelassen sind die Lage der Knoten, die Rahmen um die Straßen, die Art der
Straßen und die Nummern in OpenStreetMap. Die Datei steht weiter unter der ODbL 1.0.
"""


def make_roads(source, web_zip):
    with zipfile.ZipFile(source) as original, zipfile.ZipFile(web_zip, "w", zipfile.ZIP_DEFLATED) as smaller:
        graph = small_roads.small(original.read("roads.gpkg"))
        manifest = json.loads(original.read("roads.json"))
        manifest["files"]["roads.gpkg"] = {"bytes": len(graph), "sha256": hashlib.sha256(graph).hexdigest()}
        changed = {
            "roads.gpkg": graph,
            "roads.json": json.dumps(manifest, ensure_ascii=False, indent=2).encode(),
            "ATTRIBUTION.md": original.read("ATTRIBUTION.md") + ROADS_CHANGED.encode(),
        }
        for entry in original.infolist():
            smaller.writestr(entry.filename, changed.get(entry.filename) or original.read(entry))


def make(pack, out, base_url):
    slug = pack["slug"]
    source = fetch(pack["downloadUrl"], pack["sha256"])
    web_zip = out / f"{slug}-v{pack['version']}-web.zip"
    with zipfile.ZipFile(source) as original, zipfile.ZipFile(web_zip, "w", zipfile.ZIP_DEFLATED) as small:
        for entry in original.infolist():
            if entry.filename in EMPTIED:
                small.writestr(entry.filename, b"")
            else:
                with original.open(entry) as data, small.open(entry.filename, "w") as target:
                    while block := data.read(1 << 20):
                        target.write(block)

    pack["downloadUrl"] = base_url + web_zip.name
    pack["sizeBytes"] = web_zip.stat().st_size
    pack["sha256"] = sha256(web_zip)
    sizes = [web_zip.stat().st_size]

    if roads := pack.get("roads"):
        # A new name whenever small_roads.py changes: a browser may still hold the file of the old one.
        roads_zip = out / f"{slug}-roads-v{pack['version']}-web2.zip"
        published = fetch(roads["downloadUrl"], roads["sha256"])
        (out / published.name).write_bytes(published.read_bytes())
        sizes.append(published.stat().st_size)
        make_roads(published, roads_zip)
        roads["downloadUrl"] = base_url + roads_zip.name
        roads["sizeBytes"] = roads_zip.stat().st_size
        roads["sha256"] = sha256(roads_zip)
        sizes.append(roads_zip.stat().st_size)

    print(f"{slug}: map {sizes[0] / 1e6:.1f} MB (published zip: {source.stat().st_size / 1e6:.1f} MB)"
          + (f", roads {sizes[2] / 1e6:.1f} MB (published zip: {sizes[1] / 1e6:.1f} MB)" if len(sizes) > 1 else ""))
    return sizes


def main():
    slugs, out, base_url = sys.argv[1], pathlib.Path(sys.argv[2]), sys.argv[3]
    with urllib.request.urlopen(CATALOG) as response:
        catalog = json.load(response)
    wanted = None if slugs == "all" else slugs.split(",")
    packs = [p for p in catalog["packs"] if wanted is None or p["slug"] in wanted]
    if missing := set(wanted or []) - {p["slug"] for p in packs}:
        raise SystemExit(f"not in the catalogue: {', '.join(sorted(missing))}")

    out.mkdir(parents=True, exist_ok=True)
    sizes = [size for pack in packs for size in make(pack, out, base_url)]
    catalog["packs"] = packs
    (out / "packs.json").write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    # GitHub Pages: no file over 100 MB, and a site of at most 1 GB with the app's 30 MB beside these.
    print(f"{len(packs)} packs, {sum(sizes) / 1e6:.0f} MB in all, largest file {max(sizes) / 1e6:.0f} MB")
    if max(sizes) > 100e6 or sum(sizes) > 900e6:
        raise SystemExit("too large for GitHub Pages: pick fewer packs with PACK=, or host them elsewhere")


if __name__ == "__main__":
    main()
