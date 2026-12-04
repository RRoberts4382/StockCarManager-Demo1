"""Fit Michigan's protected infield RV rows and six perimeter woodland rows."""
import json
import math
import sys
from pathlib import Path

import numpy as np
from shapely import constrained_delaunay_triangles
from shapely.geometry import LineString, Point, Polygon
from shapely.ops import unary_union
from shapely.prepared import prep

ROOT = Path(__file__).resolve().parents[2]
RES = ROOT / "Assets/Startup/Resources/Startup"
BAKE = Path(sys.argv[1])
plan = json.loads((RES / "MichiganGisV2Details.json").read_text(encoding="utf-8"))["sites"]
infield = json.loads((RES / "MichiganGisInfield.json").read_text(encoding="utf-8"))
capture = json.loads((BAKE / "Capture/Michigan.json").read_text(encoding="utf-8"))
recovery = json.loads((RES / "MichiganGisV2Recovery.json").read_text(encoding="utf-8"))
team_haulers = json.loads((RES / "MichiganGisV2TeamHaulers.json").read_text(encoding="utf-8"))["sites"]
scale = capture["sourceMetersPerTrackMeter"]
six_rows = [116, 130, 145, 170, 193, 218]
rng = np.random.default_rng(50161)


def xy(point):
    return np.asarray([point["x"], point["z"]])


def pack(point):
    return dict(x=round(float(point[0]), 5), z=round(float(point[1]), 5))


def surface(p):
    points = [xy(x) for x in p["points"]]
    indices = p["triangles"]
    return unary_union([Polygon([points[j] for j in indices[i:i+3]]) for i in range(0, len(indices), 3)])


def rectangle(center, forward, width, length):
    side = np.array([-forward[1], forward[0]]) * width * .5
    end = forward * length * .5
    return Polygon([center-end-side, center-end+side, center+end+side, center+end-side])


def footprint(site):
    return Polygon([xy(point) for point in site["outline"]])


def hauler_pavement(road, buildings, existing_service_pad):
    pads = []
    for site in team_haulers:
        heading = math.radians(site["heading"])
        forward = np.array([math.sin(heading), math.cos(heading)])
        center = xy(site) + forward * 3.0 * scale
        pads.append(rectangle(center, forward, 6.0 * scale, 38.0 * scale))
    pads.extend(footprint(site).buffer(3.5 * scale, join_style="mitre")
                for site in plan if site["kind"] == "supportHauler")
    apron = unary_union(pads).convex_hull.buffer(2.4 * scale, join_style="mitre")
    # Connect the lot's access aisle to the road on the garage side.
    drive = LineString([(-200, 24), (-58, 24)])
    road_edge = road.intersection(drive).bounds[2]
    lot_edge = apron.intersection(drive).bounds[0]
    aisle = LineString([(road_edge - 1.0, 24), (lot_edge + 6.0, 24)]).buffer(3.6 * scale, cap_style="flat")
    joined = apron.union(aisle)
    assert joined.geom_type == "Polygon" and joined.is_valid
    assert joined.intersection(road).area > 3.0
    assert not joined.intersects(buildings)
    assert all(joined.covers(pad) for pad in pads)
    pavement = joined.difference(road.union(existing_service_pad))
    points, index, indices = [], {}, []
    for triangle in constrained_delaunay_triangles(pavement).geoms:
        corners = list(triangle.exterior.coords)[:3]
        if triangle.exterior.is_ccw:
            corners.reverse()
        for corner in corners:
            if corner not in index:
                index[corner] = len(points)
                points.append(pack(corner))
            indices.append(index[corner])
    return joined, dict(name="Michigan hauler parking asphalt", points=points, triangles=indices)


rv_categories = {"infieldRV", "southInfieldRV"}
reserved = [footprint(site) for site in plan
            if site.get("outline") and site["kind"] not in rv_categories | {"woodland"}]
protected = Polygon([xy(p) for p in infield["wall"]]).buffer(0)
if protected.geom_type != "Polygon":
    protected = max(protected.geoms, key=lambda p: p.area)
wall = LineString([xy(p) for p in infield["wall"]])
obstacles = [surface(p) for p in infield["pavements"]]
recovery_points = recovery["pavement"]
recovery_pad = unary_union([Polygon([xy(q) for q in recovery_points[i:i+3]])
                           for i in range(0, len(recovery_points), 3)])
lot, lot_mesh = hauler_pavement(obstacles[0], unary_union(
    [shape for shape, feature in zip(obstacles, infield["pavements"]) if feature["building"]]), recovery_pad)
obstacles.append(lot)
for route in recovery["routes"]:
    obstacles.append(LineString([xy(p) for p in route["outbound"]]).buffer(3.7 / scale))
obstacles.append(recovery_pad)
available = prep(protected.buffer(-.7 / scale).difference(unary_union(obstacles + reserved).buffer(1.15 / scale)))
near_wall = []
occupied = []
setbacks = (5.95, 22.95, 33.45, 50.45, 60.95, 77.95, 88.45)
# Each opposing pair shares a 24-foot aisle. Leave breaks for roads and access.
for row, setback in enumerate(setbacks):
    for at in np.arange(90 / scale, wall.length - 90 / scale, 6.75 / scale):
        if not any(lo < at / wall.length < hi for lo, hi in ((.049, .36), (.40, .649), (.70, .951))):
            continue
        station = at + (row % 2 * 2.25 + rng.uniform(-.5, .5)) / scale
        a = np.array(wall.interpolate(station - 1.1).coords[0])
        b = np.array(wall.interpolate(station + 1.1).coords[0])
        tangent = (b - a) / np.linalg.norm(b - a)
        inward = np.array([-tangent[1], tangent[0]])
        point = np.array(wall.interpolate(station).coords[0])
        if not protected.covers(Point(point + inward * 2)):
            inward *= -1
        center = point + inward * (setback + rng.uniform(-.30, .30)) / scale
        forward = inward * (-1 if row % 2 else 1)
        yaw = rng.uniform(-.045, .045)
        forward = forward * math.cos(yaw) + tangent * math.sin(yaw)
        pocket = rectangle(center, forward, 5.85 / scale, 9.75 / scale)
        if not available.contains(pocket) or any(pocket.intersects(other) for other in occupied):
            continue

        variant = (len(near_wall) + row) % 3
        if row and not any(abs(site["station"] - station) < 13 / scale and site["row"] == row - 1
                           for site in near_wall):
            continue
        near_wall.append(dict(kind="fenceRV", name=f"Michigan fence RV {len(near_wall)+1:03}",
                              position=pack(center), forward=pack(forward), variant=variant, row=row,
                              station=float(station), outline=[pack(p) for p in list(pocket.exterior.coords)[:-1]]))
        occupied.append(pocket)

assert all(available.contains(rectangle(xy(s["position"]), xy(s["forward"]), 5.82/scale, 9.72/scale))
           for s in near_wall)
assert len(near_wall) > 417 and {rv["row"] for rv in near_wall} == set(range(len(setbacks)))
for name, data in (("MichiganGisV2FenceCamping", {"sites": near_wall}),
                   ("MichiganGisV2HaulerPavement", lot_mesh)):
    (RES / f"{name}.json").write_text(json.dumps(data, separators=(",", ":")) + "\n", encoding="utf-8")
print("Fitted camps by row:", [sum(rv["row"] == row for rv in near_wall) for row in range(len(setbacks))])
print(f"Hauler asphalt and road connector: {lot.area / scale**2 / .3048**2:,.0f} square feet.")
if "--camping-only" in sys.argv:
    sys.exit(0)

# Blend existing stands with a deterministic belt around the entire outer edge.
outer_mesh = next(s for s in capture["surfaces"] if s["name"] == "Racing surface")
samples = outer_mesh["vertices"]
# The outer edge is represented by the convex envelope of the surveyed racing mesh.
outer = Polygon([(p["x"], p["y"]) for p in samples]).convex_hull.exterior
track_area = Polygon(outer)
existing_wood = [xy(s["position"]) for s in plan if s["kind"] == "woodland"]
external = prep(unary_union(reserved).buffer(5.0 / scale))
trees = []
for row, offset in enumerate(six_rows):
    ring = track_area.buffer(offset / scale).exterior
    count = round(ring.length * scale / (10 if row < 3 else 9.4))
    for index in range(count):
        if rng.random() < .11:
            continue
        s = (index + .5 * (row % 2) + rng.uniform(-.27, .27)) * ring.length / count
        point = np.array(ring.interpolate(s % ring.length).coords[0])
        toward = np.array(outer.interpolate(outer.project(Point(point))).coords[0])
        outward = (point - toward) / np.linalg.norm(point - toward)
        point += outward * rng.uniform(-3.0, 3.0) / scale
        radius = rng.uniform(2.5, 5.15)
        if external.intersects(Point(point).buffer(radius / scale)) or any(
            np.linalg.norm(point - other) < 6.0 / scale for other in existing_wood):
            continue
        trees.append(dict(position=dict(x=round(point[0], 4), y=0.0, z=round(point[1], 4)),
                          radius=round(radius / scale, 2), height=round(rng.uniform(10, 20), 2),
                          yaw=round(rng.uniform(0, 360), 1), variant=int(rng.integers(0, 3 if row < 3 else 4)),
                          distant=row >= 3))

assert len(trees) >= 1200, len(trees)
(RES / "MichiganGisV2WoodlandExpansion.json").write_text(json.dumps({"trees": trees}, separators=(",", ":")) + "\n",
                                                       encoding="utf-8")
print("Additional woodland:", len(trees))
