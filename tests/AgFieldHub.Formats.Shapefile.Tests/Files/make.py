"""Makes the test files with pyshp and PROJ (pip install pyshp pyproj), independently of the code under test.

expected.json holds the true positions, calculated by PROJ in the datum of each file.
"""
import datetime, io, json, os, zipfile
import shapefile
from pyproj import CRS, Transformer

os.chdir(os.path.dirname(os.path.abspath(__file__)))


def pack(name, files):
    with zipfile.ZipFile(name + ".zip", "w", zipfile.ZIP_DEFLATED) as z:
        for file, content in files.items():
            z.writestr(zipfile.ZipInfo(file, (2026, 1, 1, 0, 0, 0)), content)


def write(shape_type, encoding, fields, rows):
    shp, shx, dbf = io.BytesIO(), io.BytesIO(), io.BytesIO()
    with shapefile.Writer(shp=shp, shx=shx, dbf=dbf, shapeType=shape_type, encoding=encoding) as w:
        for f in fields:
            w.field(*f)
        for kind, shape, record in rows:
            getattr(w, kind)(*([shape] if kind != "point" else shape) if shape else [])
            w.record(*record)
    return shp.getvalue(), dbf.getvalue()


# Coordinate systems: name, EPSG code, a position. The refused ones have no expected positions.
CASES = [
    ("wgs84", 4326, -93.62, 42.03), ("nad83", 4269, -93.62, 42.03), ("utm15", 26915, -93.62, 42.03),
    ("utm15_edge", 26915, -90.05, 42.03), ("utm32_etrs", 25832, 9.1, 48.7), ("iowa_n_ft", 3417, -93.62, 42.6),
    ("illinois_e_ft", 3435, -88.2, 40.1), ("webmerc", 3857, -93.62, 42.03), ("lambert93", 2154, 2.3, 48.1),
    ("utm55s", 32755, 147.2, -35.1), ("vicgrid", 3111, 145.0, -36.5), ("albers", 5070, -93.62, 42.03),
    ("albers_au", 3577, 147.2, -35.1), ("gda2020", 7855, 147.2, -35.1),
    ("swiss", 2056, 8.1, 47.1), ("gk3_dhdn", 31467, 9.1, 48.7), ("rd_nl", 28992, 5.4, 52.1), ("bng", 27700, -1.2, 52.2),
    ("nad27", 26715, -93.62, 42.03),
]
REFUSED = {"swiss", "gk3_dhdn", "rd_nl", "bng", "nad27"}
D = 0.004
expected = {}
for name, epsg, lon, lat in CASES:
    crs = CRS.from_epsg(epsg)
    to = Transformer.from_crs(crs.geodetic_crs, crs, always_xy=True)
    ring = [(lon, lat), (lon, lat + D), (lon + D * 0.6, lat + D * 1.1), (lon + D, lat + D), (lon + D * 1.1, lat), (lon, lat)]
    xy = [to.transform(*p) for p in ring]
    back = Transformer.from_crs(crs, crs.geodetic_crs, always_xy=True)
    if name not in REFUSED:
        expected[name] = [back.transform(*p) for p in xy[:-1]]
    shp, dbf = write(shapefile.POLYGON, "utf-8", [("NAME", "C", 40)], [("poly", [[list(p) for p in xy]], [name])])
    pack("crs_" + name, {"field.shp": shp, "field.dbf": dbf, "field.prj": crs.to_wkt("WKT1_ESRI")})
    if name in ("iowa_n_ft", "albers", "utm15", "lambert93"):
        # The spelling of GDAL.
        pack("crs_" + name + "_gdal", {"field.shp": shp, "field.dbf": dbf, "field.prj": crs.to_wkt("WKT1_GDAL", pretty=True)})
        expected[name + "_gdal"] = expected[name]
json.dump(expected, open("expected.json", "w"), indent=1)

# Awkward shapes in UTM 15N. Outer rings are clockwise, as the format asks.
X, Y = 450000, 4650000


def sq(x, y, s, cw=True):
    r = [[X + x, Y + y], [X + x, Y + y + s], [X + x + s, Y + y + s], [X + x + s, Y + y], [X + x, Y + y]]
    return r if cw else r[::-1]


def ring(*p):
    return [[X + x, Y + y] for x, y in (*p, p[0])]


SHAPES = [
    ("simple", [sq(0, 0, 400)]),
    ("hole", [sq(500, 0, 400), sq(600, 100, 50, False)]),
    ("two parts", [sq(1000, 0, 100), sq(1200, 0, 100)]),
    ("island in hole", [sq(1500, 0, 400), sq(1550, 50, 300, False), sq(1650, 150, 100)]),
    ("hole first", [sq(2100, 100, 50, False), sq(2000, 0, 400)]),
    ("null", None),
    ("deleted", [sq(2500, 0, 400)]),
    ("bow tie", [ring((3000, 0), (3400, 400), (3400, 0), (3000, 400))]),
    ("wrong direction", [sq(3500, 0, 400, False)]),
    ("double points", [[p for p in sq(4000, 0, 400) for _ in (0, 1)]]),
    ("Müller Ñandú", [sq(4500, 0, 400)]),
    ("touches itself", [ring((5000, 0), (5000, 400), (5200, 400), (5200, 200), (5400, 400), (5400, 0), (5200, 200), (5200, 0))]),
    ("tiny loop", [ring((6000, 0), (6000, 400), (6200, 400), (6200.5, 401), (6200.5, 400), (6200, 401), (6201, 400), (6400, 400), (6400, 0))]),
    ("overlapping parts", [sq(7000, 0, 400), sq(7200, 200, 400)]),
    ("a line", [ring((8000, 0), (8100, 0), (8200, 0))]),
]
FIELDS = [("FARMNBR", "C", 10), ("TRACTNBR", "N", 10, 0), ("CLUNBR", "N", 10, 0), ("CALCACRES", "N", 16, 3), ("UPDATED", "D"),
          ("HEL", "L"), ("NOTE", "C", 60)]
utm = CRS.from_epsg(26915).to_wkt("WKT1_ESRI")
for name, encoding, cpg in (("shapes", "utf-8", "UTF-8"), ("shapes_utf8_unnamed", "utf-8", None), ("shapes_1252", "cp1252", None),
                            ("shapes_latin1", "latin-1", "ISO 88591")):
    shp, dbf = write(shapefile.POLYGON, encoding, FIELDS, [
        ("poly" if p else "null", p, ["0012%d" % i, 1000 + i, None if n == "hole" else i, 39.5, datetime.date(2026, 5, 1), True, n])
        for i, (n, p) in enumerate(SHAPES)])
    dbf = bytearray(dbf)
    head, size = int.from_bytes(dbf[8:10], "little"), int.from_bytes(dbf[10:12], "little")
    dbf[head + 6 * size] = ord("*")
    files = {"export/Fields.SHP": shp, "export/fields.dbf": bytes(dbf), "export/fields.prj": utm, "__MACOSX/export/._Fields.SHP": b"x"}
    if cpg:
        files["export/fields.cpg"] = cpg
    pack(name, files)
z = [[[X, Y, 300], [X, Y + 400, 301], [X + 400, Y + 400, 302], [X + 400, Y, 303], [X, Y, 300]]]
shp, dbf = write(shapefile.POLYGONZ, "utf-8", [("NAME", "C", 10)], [("polyz", z, ["z"])])
pack("heights", {"f.shp": shp, "f.dbf": dbf, "f.prj": utm})
shp, dbf = write(shapefile.POINT, "utf-8", [("NAME", "C", 10)], [("point", (X, Y), ["p"])])
pack("points", {"f.shp": shp, "f.dbf": dbf, "f.prj": utm})
