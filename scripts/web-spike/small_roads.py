#!/usr/bin/env python3
"""The road graph of a Kartenpaket without what FwAssist never reads.

roads.gpkg is the largest file of a pack, 123 MB for München, and the web app holds it in the page's
memory. RoadGraphFile reads the edges with their geometry, length, name and access, their R*Tree, and
of a node only whether it is blocked. The rest, a third of the file, is emptied here: where a node lies
(an edge's geometry has its ends), the box around each edge (the R*Tree has it), what kind of road an edge is, and the numbers in OpenStreetMap.
"""
import contextlib
import pathlib
import sqlite3
import struct
import tempfile

EMPTIED = ("UPDATE edges SET osm = '', highway = ''", "UPDATE nodes SET osm = '', geom = NULL")


def without_envelope(blob):
    """A GeoPackage geometry without the box its header may carry (GeoPackage 1.2, 2.1.3)."""
    size = (0, 32, 48, 48, 64)[blob[3] >> 1 & 7]
    return blob[:3] + struct.pack("B", blob[3] & ~0b1110) + blob[4:8] + blob[8 + size:]


def small(data):
    with tempfile.TemporaryDirectory() as folder:
        path = pathlib.Path(folder) / "roads.gpkg"
        path.write_bytes(data)
        with contextlib.closing(sqlite3.connect(path)) as db:
            # They keep the GeoPackage's own bookkeeping, with functions only a GIS brings along.
            for (name,) in db.execute("SELECT name FROM sqlite_master WHERE type = 'trigger'").fetchall():
                db.execute('DROP TRIGGER "{}"'.format(name.replace('"', '""')))
            for statement in EMPTIED:
                db.execute(statement)
            db.create_function("without_envelope", 1, without_envelope, deterministic=True)
            db.execute("UPDATE edges SET geom = without_envelope(geom) WHERE geom IS NOT NULL")
            db.commit()
            db.execute("VACUUM")
        return path.read_bytes()
