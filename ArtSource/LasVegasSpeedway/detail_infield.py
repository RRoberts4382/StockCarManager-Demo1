"""Detail the existing Las Vegas infield and bake the frontstretch short oval."""
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "MichiganSpeedway"))
from build_michigan import box, collection, material, mesh, ribbon


def detail_buildings():
    target = collection("Las Vegas architectural details")
    metal = material("Vegas silver metal cladding", (.61, .65, .68))
    pale = material("Vegas pale limestone", (.69, .65, .56))
    trim = material("Vegas graphite fascia", (.105, .13, .16))
    glass = material("Vegas blue curtain wall", (.048, .105, .16))
    glass_light = material("Vegas blue vision glass", (.074, .16, .22))
    teal = material("Vegas garage teal accent", (.055, .25, .29))
    copper = material("Vegas copper accent", (.49, .24, .105))
    roof = material("Vegas light roof membrane", (.48, .50, .49))
    prefix = "Las Vegas infield hospitality"
    for obj in list(bpy.data.objects):
        if obj.name.startswith(prefix) and not obj.name.endswith("paved surround"):
            bpy.data.objects.remove(obj, do_unlink=True)

    def piece(name, x, y, z, width, depth, height, mat):
        return box("Digital Center " + name, (x, y, z), (width, depth, height), mat, target)

    def wing(side):
        # Faceted ends follow the curved silver wings in the pit-facing photo.
        outline = [(14, -155), (35, -155.1), (47, -153.6), (55, -150),
                   (56, -142), (51, -135), (39, -132), (14, -132)]
        if side < 0:
            outline = [(-x, y) for x, y in reversed(outline)]
        n = len(outline)
        for name, bottom, top, mat in (("clad wing", .02, 10.3, metal),
                                        ("wing parapet", 10.3, 10.92, pale)):
            points = [(x, y, z) for z in (bottom, top) for x, y in outline]
            faces = [tuple(reversed(range(n))), tuple(range(n, 2 * n))]
            faces += [(i, (i + 1) % n, (i + 1) % n + n, i + n) for i in range(n)]
            mesh("Digital Center " + name, points, faces, mat, target)
        for i in range(3):
            ax, ay = outline[i if side > 0 else n - 1 - i]
            bx, by = outline[i + 1 if side > 0 else n - 2 - i]
            angle = math.atan2(by - ay, bx - ax)
            length = math.hypot(bx - ax, by - ay)
            for z in (3.0, 6.3, 8.35):
                box("Digital Center wing ribbon glazing", ((ax + bx) / 2, (ay + by) / 2 - .08, z),
                    (length * .89, .23, .58), glass, target, angle)
        piece("wing mechanical screen", side * 35, -142.5, 11.48, 12, 4, 1.12, trim)
        for x in (25, 29, 41, 45):
            piece("wing skylight", side * x, -140, 11.09, 1.6, 2.5, .33, glass_light)

    wing(-1)
    wing(1)
    piece("recessed base", 0, -143.2, 2, 33.4, 22.8, 4, trim)
    piece("central blue glass volume", 0, -147.7, 7.65, 32.6, 19.2, 11.25, glass)
    piece("rear service core", 0, -135, 5.4, 28, 7, 10.8, pale)
    for floor, z in enumerate((2.15, 5.53, 8.9, 11.85)):
        for pane in range(12):
            x = (pane - 5.5) * 2.64
            pane_material = glass_light if (pane + floor) % 4 else glass
            piece("curtain wall panel", x, -157.34, z, 2.53, .16, 2.42, pane_material)
        piece("horizontal curtain wall frame", 0, -157.43, z - 1.28, 32.55, .23, .16, trim)
    for pane in range(13):
        piece("vertical curtain wall mullion", (pane - 6) * 2.64, -157.45, 7, .10, .20, 12.3, trim)
    piece("cantilevered silver roof", 0, -147.2, 13.45, 38.5, 24.2, .82, metal)
    piece("shadow reveal under roof", 0, -147.2, 12.96, 36.5, 23.7, .20, trim)
    piece("lower trackside entry canopy", 0, -159.45, 3.77, 24, 4.1, .35, metal)
    for x in (-10.5, -4.5, 4.5, 10.5):
        piece("entry canopy column", x, -161.0, 1.82, .26, .26, 3.64, trim)
    for x in (-19.3, 19.3):
        piece("terrace slab", x, -155.3, 9.95, 5.6, 5, .26, pale)
        piece("terrace glass balustrade", x, -157.75, 10.57, 5.6, .12, .98, glass_light)

    bpy.ops.object.text_add(location=(0, -159.34, 13.46), rotation=(math.pi / 2, 0, 0))
    sign = bpy.context.object
    sign.name = "Digital Center roof lettering"
    sign.data.body, sign.data.align_x, sign.data.align_y = "DIGITAL CENTER", "CENTER", "CENTER"
    sign.data.size, sign.data.extrude = .63, .013
    sign.data.materials.append(trim)
    bpy.ops.object.convert(target="MESH")
    for group in list(sign.users_collection):
        group.objects.unlink(sign)
    target.objects.link(sign)

    walls = [obj for obj in bpy.data.objects
             if obj.name.endswith(" siding") and obj.name.startswith(
                 ("Las Vegas infield building ", "Las Vegas inspection and garage wing "))]
    for index, obj in enumerate(sorted(walls, key=lambda obj: obj.name)):
        verts = [obj.matrix_world @ vertex.co for vertex in obj.data.vertices]
        center = sum(verts, Vector()) / len(verts)
        along = verts[1] - verts[0]
        side = verts[3] - verts[0]
        w, d, top = along.length, side.length, max(p.z for p in verts)
        along, side = along.normalized(), side.normalized()
        angle = math.atan2(along.y, along.x)
        garage = "garage wing" in obj.name
        obj.data.materials[0] = metal if garage else (pale, metal, pale, copper)[index % 4]
        accent = (teal, copper, trim)[index % 3]

        def detail(name, x, y, z, size, mat):
            p = center + along * x + side * y
            box(obj.name.removesuffix(" siding") + " " + name, (p.x, p.y, z), size, mat, target, angle)

        for y in (-d / 2, d / 2):
            direction = math.copysign(1, y)
            detail("upper cladding band", 0, y + direction * .10, top - .46, (w, .25, .48), accent)
            detail("projecting roof fascia", 0, y + direction * .66, top + .14, (w + .75, .24, .47), trim)
            if not garage:
                detail("recessed-look window ribbon", 0, y + direction * .14, top * .62,
                       (w * .71, .11, .95), glass)
                for j in range(1, 8):
                    detail("window mullion", w * (.71 * j / 8 - .355), y + direction * .21,
                           top * .62, (.075, .10, 1.0), metal)
                detail("entry shade", -w * .24, y + direction * .7, 2.63, (3.0, 1.65, .17), trim)
        for x in (-w / 2 + .24, w / 2 - .24):
            for y in (-d / 2, d / 2):
                detail("corner pilaster", x, y, top / 2, (.45, .45, top), roof)
        for x in (-w * .24, w * .17):
            detail("roof service unit", x, 0, top + .7, (2.5, 1.55, .86), roof)
            detail("roof unit grille", x, -.79, top + .66, (1.95, .1, .48), trim)


def short_oval():
    def tree(name):
        obj = bpy.data.objects[name]
        return BVHTree.FromPolygons([obj.matrix_world @ v.co for v in obj.data.vertices],
                                    [tuple(p.vertices) for p in obj.data.polygons])

    shared = [tree(name) for name in ("Apron asphalt", "Pit road asphalt", "Pit road asphalt wall shoulder")]
    def hit(x, y, surfaces):
        for surface in surfaces:
            pos = surface.ray_cast(Vector((x, y, 4)), Vector((0, 0, -1)), 5)[0]
            if pos is not None:
                return pos.z
        return None

    def straight(x, apron):
        surface = shared[0 if apron else 1]
        guess = (-264.3 if apron else -199.95) + x*x * (.00123 if apron else .00052)
        valid = [guess + i * .08 for i in range(-75, 76)
                 if hit(x, guess + i * .08, (surface,)) is not None]
        assert valid, (x, apron)
        return Vector((x, (valid[0] + valid[-1]) / 2))

    def outline(endpoint):
        # Fit the two shared straights directly to the baked pavement.
        front = [straight(-endpoint + 2 * endpoint * i / 120, True) for i in range(121)]
        rear = [straight(endpoint - 2 * endpoint * i / 120, False) for i in range(121)]
        turns = []
        for before, after in ((front, rear), (rear, front)):
            a, d = before[-1], after[0]
            scale = (d - a).length * 2 / 3
            b = a + (a - before[-4]).normalized() * scale
            c = d - (after[3] - d).normalized() * scale
            turns.append([a * (1-t)**3 + b * (3*t*(1-t)**2) + c * (3*t*t*(1-t)) + d*t**3
                          for t in (i / 120 for i in range(121))])
        lap = front + turns[0][1:] + rear[1:] + turns[1][1:]
        return lap, turns

    low, high = 34., 82.
    for _ in range(12):
        endpoint = (low + high) / 2
        lap, turns = outline(endpoint)
        length = sum((b-a).length for a, b in zip(lap, lap[1:]))
        if length < 402.336:
            low = endpoint
        else:
            high = endpoint
    assert abs(length - 402.336) < .12, length

    targets = collection("Frontstretch quarter-mile oval")
    asphalt = bpy.data.materials["Las Vegas track asphalt"]
    stripe = material("Las Vegas short oval weathered edge paint", (.48, .46, .39))
    seams = []
    for side, points in zip(("east", "west"), turns):
        rows, edges = [], [[], []]
        for i, point in enumerate(points):
            tangent = points[min(i + 1, 120)] - points[max(i - 1, 0)]
            normal = Vector((-tangent.y, tangent.x)).normalized()
            half = 2.10 + 1.95 * math.sin(math.pi * i / 120)**1.3
            row = []
            for direction in (-1, 1):
                edge = point + normal * (half * direction)
                source = hit(*edge, shared)
                height = .005 if source is None else source + .003
                row.append((*edge, height))
                inner = point + normal * ((half - .14) * direction)
                if 7 <= i <= 113:
                    edges[(direction + 1)//2].append(((*inner, height + .009), (*edge, height + .009)))
                if i in (0, 120):
                    assert source is not None, (side, i, edge)
                    seams.append(abs(height - source))
            rows.append(row)
        ribbon(f"Las Vegas quarter-mile {side} asphalt connector", rows, asphalt, targets)
        for label, data in zip(("inside", "outside"), edges):
            ribbon(f"Las Vegas quarter-mile {side} {label} edge paint", data, stripe, targets)
    return {"short_oval_centerline_feet": round(length / .3048, 2),
            "maximum_shared_pavement_join_lift_inches": round(max(seams) / .0254, 3)}


if __name__ == "__main__":
    output = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
    detail_buildings()
    report = short_oval()
    (output / "measurements.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(output / "LasVegasSpeedway.blend"))
    bpy.ops.export_scene.fbx(filepath=str(output / "LasVegasSpeedway.fbx"), object_types={"MESH", "EMPTY"},
                            axis_forward="-Z", axis_up="Y", apply_unit_scale=True, bake_anim=False, add_leaf_bones=False)
