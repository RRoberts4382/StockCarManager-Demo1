"""Fit dispatch and return paths against the approved Michigan asphalt and bay plan."""
import heapq
import json
import math
from pathlib import Path
import sys

import numpy as np
from shapely import contains_xy
from shapely.geometry import LineString, Point, Polygon, box
from shapely.ops import triangulate, unary_union
from shapely.prepared import prep

ROOT = Path(__file__).resolve().parents[2]
RESOURCES = ROOT / "Assets/Startup/Resources/Startup"
BAKE = Path(sys.argv[1])
capture = json.loads((BAKE / "Capture/Michigan.json").read_text(encoding="utf-8"))
sites = json.loads((RESOURCES / "MichiganGisV2Details.json").read_text(encoding="utf-8"))["sites"]
bays = [s for s in sites if s["kind"] in {"towBay", "ambulanceBay"}]


def shape(surface):
    vertices = [(p["x"], p["y"]) for p in surface["vertices"]]
    faces = (slot["triangles"] for slot in surface["submeshes"])
    return unary_union([Polygon([vertices[t] for t in indices[i:i+3]])
                        for indices in faces for i in range(0, len(indices), 3)])


def xy(point):
    return point["x"], point["z"]


def vector(point):
    return dict(x=round(point[0], 4), y=0.0, z=round(point[1], 4))


def footprint(site):
    return Polygon([xy(point) for point in site["outline"]])


yard = box(-55, -145, 19, -45)
road = shape(next(s for s in capture["surfaces"] if s["name"] == "Michigan infield asphalt 1"))
pit = shape(next(s for s in capture["surfaces"] if s["name"] == "Pit road"))
structures = unary_union([shape(s) for s in capture["surfaces"] if s["category"] == "Structures"])
walls = unary_union([shape(s) for s in capture["surfaces"] if s["name"] == "Concrete pit wall"])
# The GIS garage access stops at the wall opening; close the missing paving between its curb and pit road.
gate = Polygon([(-291, -115), (-294, -97), (-257, -93), (-259, -105), (-273, -112)])
paving = unary_union([road, yard, gate, pit]).difference(structures.union(walls))
added = unary_union([yard, gate]).difference(unary_union([road, pit, structures, walls]))
spacing = 1.54


def route(start, goal, region, heading_start=None, heading_end=None):
    """Search paved space and round corners only where the vehicle still fits."""
    allowed = prep(region)
    corners = [start]
    a = (start[0] + heading_start, start[1]) if heading_start else start
    b = (goal[0] - heading_end, goal[1]) if heading_end else goal
    corners.append(a)

    xmin, ymin, xmax, ymax = region.bounds
    x0, y0 = math.floor(xmin), math.floor(ymin)
    xs, ys = np.meshgrid(np.arange(x0, xmax + 1), np.arange(y0, ymax + 1))
    mask = contains_xy(region, xs, ys)

    def near(point):
        x, y = map(round, point)
        candidates = [(i, j) for i in range(x-2, x+3) for j in range(y-2, y+3)
                      if allowed.covers(LineString([point, (i, j)]))]
        if not candidates:
            raise ValueError(f"No paved approach near {point}")
        return min(candidates, key=lambda p: math.dist(point, p))

    source, target = near(a), near(b)
    queue, cost, parent = [(0, source)], {source: 0}, {}
    steps = [(dx, dy, math.hypot(dx, dy)) for dx in (-1, 0, 1) for dy in (-1, 0, 1) if dx or dy]
    while queue:
        _, p = heapq.heappop(queue)
        if p == target:
            break
        for dx, dy, length in steps:
            q = p[0] + dx, p[1] + dy
            x, y = q[0] - x0, q[1] - y0
            if not (0 <= y < mask.shape[0] and 0 <= x < mask.shape[1] and mask[y, x]):
                continue
            if dx and dy and not (mask[y, x-dx] and mask[y-dy, x]):
                continue
            value = cost[p] + length
            if value < cost.get(q, float("inf")):
                cost[q], parent[q] = value, p
                heapq.heappush(queue, (value + math.dist(q, target), q))
    if target not in cost:
        raise ValueError(f"No paved route from {start} to {goal}")
    path = [target]
    while path[-1] != source:
        path.append(parent[path[-1]])
    path = [a, *reversed(path), b]
    cursor = 0
    while cursor < len(path) - 1:
        stop = next((k for k in range(len(path)-1, cursor, -1)
                     if allowed.covers(LineString([path[cursor], path[k]]))), cursor + 1)
        corners.append(path[stop])
        cursor = stop
    corners.append(goal)
    corners = list(dict.fromkeys(corners))
    for _ in range(3):
        rounded = [corners[0]]
        for i, (p, q) in enumerate(zip(corners, corners[1:])):
            rounded.extend([tuple(.78*u + .22*v for u,v in zip(p,q)),
                            tuple(.22*u + .78*v for u,v in zip(p,q))])
        rounded.append(corners[-1])
        if allowed.covers(LineString(rounded)):
            corners = rounded
    line = LineString(corners)
    if not allowed.covers(line):
        raise ValueError(f"Route leaves usable pavement from {start} to {goal}")
    distances = sorted({0, line.length, *np.arange(.75, line.length, .75),
                        *[line.project(Point(p)) for p in corners]})
    points = []
    for d in distances:
        point = line.interpolate(d).coords[0]
        if not points or math.dist(points[-1], point) > .015:
            points.append(point)
    points[-1] = goal
    return points


transfer = (-44, -141)
handoff = (-274, -101)
region = paving.buffer(-spacing)
mainward = route(transfer, handoff, region)
routes = []
for site in bays:
    center = xy(site["position"])
    parking_obstacles = unary_union([footprint(other) for other in bays if other is not site])
    available = region.difference(parking_obstacles.buffer(spacing))
    outbound = route(center, transfer, available, heading_start=3.25)
    homebound = route(transfer, center, available, heading_end=3.25)
    routes.append(dict(name=site["name"], ambulance=site["kind"] == "ambulanceBay",
                       outbound=[vector(p) for p in outbound + mainward[1:]],
                       homebound=[vector(p) for p in list(reversed(mainward)) + homebound[1:]]))

triangles = [list(t.exterior.coords)[:3] for t in triangulate(added) if added.covers(t)]
data = dict(routes=routes, pavement=[vector(p) for triangle in triangles for p in triangle])
(RESOURCES / "MichiganGisV2Recovery.json").write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
report = {"routes": len(routes), "centerlineClearanceFeet": spacing * .3048**-1,
          "commonGate": [vector(p) for p in mainward],
          "shortestRouteFeet": min(LineString([xy(p) for p in r["outbound"]]).length for r in routes) / .3048,
          "longestRouteFeet": max(LineString([xy(p) for p in r["outbound"]]).length for r in routes) / .3048}
(BAKE / "Verification/Michigan recovery fit.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
