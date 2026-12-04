"""Fit the runtime display, fan, sponsor and lighting fixtures to the Vegas bake."""
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ART = Path(__file__).resolve().parent
RESOURCES = ART.parents[1] / "Assets/Startup/Resources/Startup"
BOARD_WIDTH = 15.5


def points(obj):
    return [obj.matrix_world @ vertex.co for vertex in obj.data.vertices]


def tree(objects):
    verts, faces = [], []
    for obj in objects:
        if obj.type != "MESH":
            continue
        offset = len(verts)
        verts.extend(points(obj))
        faces.extend(tuple(i + offset for i in face.vertices) for face in obj.data.polygons)
    return BVHTree.FromPolygons(verts, faces)


def sample(surface, x, y, height=55.):
    return surface.ray_cast((x, y, height), (0, 0, -1), height + .1)[0]


def v(x, y, z):
    return {"x": round(x, 4), "y": round(z, 4), "z": round(y, 4)}


scene = bpy.context.scene
groups = bpy.data.collections
paving = list(groups["Infield and perimeter paving"].objects)
ground = tree([*paving, bpy.data.objects["Las Vegas grass"]])
routes = tree([*groups["Driving surfaces"].objects, *groups["Frontstretch quarter-mile oval"].objects,
               *(p for p in paving if any(s in p.name.lower() for s in
                 ("service road", "access", "concourse", "walkway", "tie-in")))])
board_routes = tree([*groups["Driving surfaces"].objects,
                     *(p for p in paving if "access" in p.name.lower())])
solids = tree([*groups["Las Vegas architectural details"].objects,
               *(o for o in groups["Infield garages and buildings"].objects if "paved surround" not in o.name),
               *groups["Concessions and campground fixtures"].objects,
               *groups["Frontstretch grandstand and press box"].objects])
camp = json.loads((RESOURCES / "LasVegasCampgrounds.json").read_text(encoding="utf-8"))
occupied = [(s["x"], s["z"], 6.0) for s in camp["campers"]]
occupied.extend((s["x"], s["z"], 4.0) for s in camp["campPods"])
markers = list(groups["Runtime scenery anchors"].objects)
occupied.extend((m.location.x, m.location.y, 11.5 if "hauler stall" in m.name else 3.0)
                for m in markers if any(k in m.name for k in ("hauler stall", "tow bay", "ambulance bay", "street lamp")))
proxy = bpy.data.collections.new("Verification only - Vegas runtime fixtures")
scene.collection.children.link(proxy)


def box(name, x, y, z, dims, angle=0):
    a, b, c = (d * .5 for d in dims)
    verts = [(-a,-b,-c), (a,-b,-c), (a,b,-c), (-a,b,-c),
             (-a,-b,c), (a,-b,c), (a,b,c), (-a,b,c)]
    faces = [(3,2,1,0), (4,5,6,7), (0,1,5,4), (1,2,6,5), (2,3,7,6), (3,0,4,7)]
    data = bpy.data.meshes.new(name)
    data.from_pydata(verts, [], faces)
    data.update()
    obj = bpy.data.objects.new(name, data)
    obj.location = (x, y, z)
    obj.rotation_euler.z = angle
    proxy.objects.link(obj)


def grade(x, y):
    floor = sample(ground, x, y)
    assert floor is not None, (x, y)
    return floor.z


def clear(x, y, half_x, half_y, gap=0.0):
    for i in range(-4, 5):
        for j in range(-4, 5):
            px, py = x + i * half_x / 4, y + j * half_y / 4
            if sample(routes, px, py) is not None or sample(solids, px, py) is not None:
                return False
    return all(math.hypot(max(0, abs(x - ox) - half_x), max(0, abs(y - oy) - half_y))
               >= r + gap for ox, oy, r in occupied)


def fit(x, y, half_x, half_y, search=14):
    offsets = sorted(((dx, dy) for dx in range(-search, search + 1, 2)
                      for dy in range(-search, search + 1, 2)), key=lambda p: p[0]**2 + p[1]**2)
    for dx, dy in offsets:
        if clear(x + dx, y + dy, half_x, half_y):
            p = x + dx, y + dy
            occupied.append((*p, math.hypot(half_x, half_y)))
            return *p, grade(*p)
    raise ValueError(f"No clear fixture site near {(x, y)}")


screens = []
for label, x, y, width in (("Turn 4 side pit road", -43, -162, 12.8),
                           ("Turn 1 side pit road", 43, -162, 12.8),
                           ("central infield", 2, 61, 9.6)):
    height = width * 9 / 16
    x, y, floor = fit(x, y, width / 2 + .55, 2.0, search=24)
    center = floor + height / 2 + .92
    name = f"Las Vegas {label} video board"
    screens.append(dict(name=name, position=v(x, y, center), outward=v(0, 1, 0), width=width, height=height,
                        leftSupportBase=grade(x + width*.30, y + .9),
                        rightSupportBase=grade(x - width*.30, y + .9)))
    box(name, x, y + .63, center, (width + .8, 1.24, height + .8))

wall = points(bpy.data.objects["Outside continuous concrete wall"])
rows = [wall[i + 1] for i in range(0, len(wall), 4)]
boards = []
last = None
for fraction_start, fraction_end in ((.282, .394), (.409, .598)):
    for i in range(round(len(rows) * fraction_start), round(len(rows) * fraction_end), 2):
        cap = rows[i]
        tangent = (rows[i+2] - rows[i-2]).xy.normalized()
        outward = Vector((tangent.y, -tangent.x))
        # Keep the narrow supports along the wall-side edge of the broad
        # concourse, leaving its outer walking lane and campground access clear.
        foot = cap.xy + outward * 1.65
        if last is not None and (foot - last).length < 18.75:
            continue
        if any(sample(board_routes, *p) is not None or sample(solids, *p) is not None or
               any((p - Vector((ox, oy))).length < r + .75 for ox, oy, r in occupied)
               for p in (foot + tangent * shift for shift in (-7.75, -4.65, 0, 4.65, 7.75))):
            continue
        samples = [point.z for point in rows[max(0, i-10):i+11]
                   if abs((point.xy - cap.xy).dot(tangent)) <= BOARD_WIDTH / 2 + .6]
        floor = grade(*foot)
        bottom = max(max(samples) + .16, floor + 2.45)
        boards.append(dict(position=v(*foot, floor), outward=v(*outward, 0),
                           panelBottom=round(bottom, 4), trackFraction=round(i / len(rows), 4)))
        box("Sponsor board", *foot, bottom + 1.9, (BOARD_WIDTH, .27, 3.8), math.atan2(tangent.y, tangent.x))
        last = foot

def fan_site(x, y, heading, size, label):
    x, y, z = fit(x, y, *size, search=20)
    box(label, x, y, z + .5, (*[2 * n for n in size], 1))
    return dict(v(x, y, z), heading=heading)


fans = {
    "canopies": [fan_site(x, y, heading, (5, 6), "Sponsored canopy and audience")
                 for x, y, heading in [(-78,-139,180), (78,-139,180), (-27,57,180), (40,53,180),
                                      (-125,-386,0), (0,-395,0), (125,-386,0)]],
    "concessions": [fan_site(x, y, heading, (3.5, 4.5), "Concessions and queue")
                    for x, y, heading in [(-77,-151,0), (73,-151,0), (-105,-389,180),
                                         (105,-389,180), (19,138,0)]],
    "toilets": [fan_site(x, y, heading, (1.1, 1.85), "Portable restroom and door clearance")
                for x, y, heading in [(-71,-136,0), (-68,-136,0), (71,-136,0), (68,-136,0),
                                     (-111,-401,180), (-108,-401,180), (110,-401,180), (113,-401,180),
                                     (-24,170,180), (-21,170,180), (128,340,0), (131,340,0)]],
    "tents": [fan_site(x, y, heading, (3.6, 4.5), "Camp tent and seating")
              for x, y, heading in [(-135,333,0), (-78,339,0), (8,338,0), (48,339,0)]],
}
signs = [dict(fan_site(x, y, heading, (1.4,.6), label), label=label)
         for x, y, heading, label in [(-66,-145,0,"DIGITAL CENTER"),(65,-131,180,"NEON GARAGE"),
                                      (-103,-396,180,"CONCESSIONS"),(108,-396,180,"FAN ZONE"),
                                      (102,186,180,"RV CAMPING")]]
signs = [dict(position={k: s[k] for k in ("x","y","z")}, heading=s["heading"], label=s["label"]) for s in signs]
fan_lamps = []
for x, y in ((-82, -144), (81, -144), (-112, -389), (112, -389), (23, 143)):
    x, y, z = fit(x, y, .6, .8, search=16)
    fan_lamps.append(v(x, y, z))
    box("Fan plaza lamp", x, y, z + 2.75, (.2, .2, 5.5))
fireworks = []
for x in (144, 70, -5, -80, -155):
    y = 363
    assert clear(x, y, 5, 5, gap=7), (x, y)
    fireworks.append(v(x, y, grade(x, y) + .07))
    box("Fireworks anchor clearance", x, y, grade(x, y) + .06, (10, 10, .12))

assert sum(b["trackFraction"] < .394 for b in boards) >= 3, boards
assert sum(b["trackFraction"] > .409 for b in boards) >= 5, boards
layout = dict(screens=screens, billboards=boards, fanAreas=fans, wayfinding=signs,
              fanLamps=fan_lamps, fireworks=fireworks)
output = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
(output / "LasVegasFixtures.json").write_text(json.dumps(layout, indent=2) + "\n", encoding="utf-8")
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(output / "LasVegas-Fixture-Review.blend"))
