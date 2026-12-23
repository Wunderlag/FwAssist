#!/usr/bin/env python3
"""Makes one Kartenpaket of CodeForFire/lagebuch-geodata loadable from a browser.

    make_web_pack.py <slug> <out-dir> <base-url>

The published zip cannot be used as it is: GitHub Releases send no CORS header, and most of the
zip is a terrain model FwAssist never reads, more than a phone's browser should hold in memory.
This writes the same zip with the two files FwAssist skips (elevation.tif, addresses.sqlite)
emptied, the road graph zip unchanged, and a packs.json that lists the pack at <base-url>.
FwAssist checks the files it unpacks against pack.json, which is kept as published, so the map,
the water points and the boundary are still verified byte for byte.
"""
import hashlib
import json
import pathlib
import sys
import urllib.request
import zipfile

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


def main():
    slug, out, base_url = sys.argv[1], pathlib.Path(sys.argv[2]), sys.argv[3]
    with urllib.request.urlopen(CATALOG) as response:
        catalog = json.load(response)
    pack = next((p for p in catalog["packs"] if p["slug"] == slug), None)
    if pack is None:
        raise SystemExit(f"no pack '{slug}' in the catalogue")

    out.mkdir(parents=True, exist_ok=True)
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

    if roads := pack.get("roads"):
        roads_zip = fetch(roads["downloadUrl"], roads["sha256"])
        (out / roads_zip.name).write_bytes(roads_zip.read_bytes())
        roads["downloadUrl"] = base_url + roads_zip.name

    catalog["packs"] = [pack]
    (out / "packs.json").write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"{web_zip.name}: {web_zip.stat().st_size / 1e6:.1f} MB (published zip: {source.stat().st_size / 1e6:.1f} MB)")


if __name__ == "__main__":
    main()
