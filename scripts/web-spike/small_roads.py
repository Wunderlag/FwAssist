#!/usr/bin/env python3
"""The road graph of a Kartenpaket without what FwAssist never reads.

roads.gpkg is the largest file of a pack, 123 MB for München, and the web app holds it in the page's
memory. RoadGraphFile reads the edges with their geometry, length, name and access, their R*Tree, and
of a node only whether it is blocked. The rest, a fifth of the file, is emptied here: where a node lies
(an edge's geometry has its ends), what kind of road an edge is, and the numbers in OpenStreetMap.
"""
import contextlib
import pathlib
import sqlite3
import tempfile

EMPTIED = ("UPDATE edges SET osm = '', highway = ''", "UPDATE nodes SET osm = '', geom = NULL")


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
            db.commit()
            db.execute("VACUUM")
        return path.read_bytes()
