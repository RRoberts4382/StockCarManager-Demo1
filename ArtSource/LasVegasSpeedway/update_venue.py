"""Update the approved Las Vegas bake in Blender without rebuilding its layout."""
import hashlib
import json
import math
from pathlib import Path
import random
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

ART = Path(__file__).resolve().parent
PROJECT = ART.parents[1]
sys.dont_write_bytecode = True
sys.path.insert(0, str(ART.parent / "MichiganSpeedway"))
from build_michigan import collection, material, mesh, wire_mesh


def vertices(obj):
    return [obj.matrix_world @ vertex.co for vertex in obj.data.vertices]


def digest(obj):
    return hashlib.sha256(repr(([tuple(p) for p in vertices(obj)],
                                [tuple(p.vertices) for p in obj.data.polygons])).encode()).hexdigest()


def update_layout():
    wall = bpy.data.objects["Outside continuous concrete wall"]
    race = bpy.data.objects["Racing surface"]
    protected = {obj.name: digest(obj) for group in ("Driving surfaces", "Race and pit markings")
                 for obj in bpy.data.collections[group].objects}
    race_points = vertices(race)
    count = len(race_points) // 2
    nearest = KDTree(count)
    for i in range(count):
        nearest.insert(race_points[2 * i + 1], i)
    nearest.balance()
    wall_points = vertices(wall)
    frames = []
    for i in range(0, len(wall_points), 4):
        base, top, outer_top, outer_base = wall_points[i:i + 4]
        _, row, _ = nearest.find(base)
        across = (race_points[2 * row + 1] - race_points[2 * row]).normalized()
        tangent = wall_points[(i + 4) % len(wall_points)] - wall_points[i - 4]
        up = across.cross(tangent).normalized()
        if up.z < 0:
            up.negate()
        ground = base + Vector((0, 0, .04))
        inner_cap = ground + up * (top.z - ground.z)
        outer_cap = inner_cap + across * (outer_top - top).length
        bottom = ground - up * .04
        for j, p in enumerate((bottom, inner_cap, outer_cap, bottom + outer_cap - inner_cap)):
            wall.data.vertices[i + j].co = wall.matrix_world.inverted() @ p
        frames.append(((inner_cap + outer_cap) / 2, across, up))
    wall.data.update()

    fence = bpy.data.objects["Outside steel catch fence"]
    steel = fence.data.materials[0]
    barriers = fence.users_collection[0]
    bpy.data.objects.remove(fence, do_unlink=True)
    profiles = [(0, 0), (2.15, 0)]
    for j in range(1, 9):
        angle = math.radians(55) * j / 8
        profiles.append((2.15 + 1.2 * math.sin(angle), 1.2 * (1 - math.cos(angle))))
    rows = [[cap + up * h - across * offset for h, offset in profiles]
            for cap, across, up in frames]
    sections = rows[::2]
    posts, wires = [], []
    for i, a in enumerate(sections):
        b = sections[(i + 1) % len(sections)]
        posts.extend(zip(a, a[1:]))
        wires.extend(zip(a[1:], b[1:]))
        for height in (.40, .82, 1.24, 1.66):
            wires.append((a[0].lerp(a[1], height / 2.15), b[0].lerp(b[1], height / 2.15)))
        for j in range(4):
            points = [p.lerp(q, j / 4) for p, q in zip(a, b)]
            wires.extend(zip(points, points[1:]))
    wire_mesh("Catch fence Las Vegas arched posts", posts, .031, steel, barriers)
    wire_mesh("Catch fence Las Vegas cables and mesh", wires, .009, steel, barriers)

    bpy.data.objects.remove(bpy.data.objects["Pit track divider"], do_unlink=True)
    paving = bpy.data.materials["Las Vegas track asphalt"]
    for group in ("Driving surfaces", "Infield and perimeter paving"):
        for obj in bpy.data.collections[group].objects:
            for i, slot in enumerate(obj.data.materials):
                if slot and slot.name.endswith(" asphalt"):
                    obj.data.materials[i] = paving
    assert all(digest(bpy.data.objects[name]) == expected for name, expected in protected.items())
    return len(frames)


def campsite_data():
    old_rvs = [obj for obj in bpy.data.objects if obj.name.startswith("Camping motorhome ")]
    campers, pods, carts = [], [], []
    rng = random.Random(26071)
    bodies = []

    def site(p, heading, row=0):
        return dict(x=round(p.x, 4), y=round(p.z, 4), z=round(p.y, 4),
                    heading=round(math.degrees(math.atan2(heading.x, heading.y)), 4), campRow=row)

    # Match one low, wide body to each headlight bar to recover its pose
    # from the existing tiled geometry before replacing the baked vehicles.
    for obj in old_rvs:
        points = vertices(obj)
        for i in range(0, len(points), 8):
            box = points[i:i + 8]
            if abs(box[0].z - .215) < .001 and (box[1] - box[0]).length > 9:
                center = sum(box, Vector()) / 8
                center.z = .005
                bodies.append(center)
    aliases = KDTree(len(bodies))
    for i, center in enumerate(bodies):
        aliases.insert(center, i)
    aliases.balance()
    for obj in old_rvs:
        if not obj.name.endswith("pale parking markings"):
            continue
        points = vertices(obj)
        for i in range(0, len(points), 8):
            box = points[i:i + 8]
            forward = (box[1] - box[0]).normalized()
            center = sum(box, Vector()) / 8 - forward * (10.825 * .503)
            center.z = .005
            exact, _, error = aliases.find(center)
            assert error < .5, f"Could not match an existing RV body near {center}"
            campers.append(site(exact, forward, row=2))
    assert len({(s["x"], s["z"]) for s in campers}) == len(campers) == len(bodies)

    blockers = []
    for group in ("Infield and perimeter paving", "Infield garages and buildings",
                  "Concessions and campground fixtures", "Walls and catch fence"):
        for obj in bpy.data.collections[group].objects:
            if obj.name.startswith(("Outside", "Catch fence")) or obj.type != "MESH":
                continue
            blockers.append(BVHTree.FromPolygons(vertices(obj), [tuple(p.vertices) for p in obj.data.polygons]))

    occupied = [Vector((s["x"], s["z"])) for s in campers]
    # The front row backs up to the protected side of the straight wall.
    for row, y, sign in ((1, 228, -1), (2, 202, 1)):
        for x in range(-106, 112, 10):
            p = Vector((x + rng.uniform(-.55, .55), y + rng.uniform(-.45, .45), .005))
            nose = Vector((rng.uniform(-.07, .07), sign, 0)).normalized()
            pod = p + Vector((4.9, 0, 0))
            if any((p.xy - other).length < 9 or (pod.xy - other).length < 5 for other in occupied):
                continue
            if any(tree.ray_cast(Vector((p.x + dx, p.y + dy, 20)), Vector((0, 0, -1)), 21)[0]
                   is not None for dx in (-2, 0, 2, 4, 6, 7) for dy in range(-7, 8, 2)
                   for tree in blockers):
                continue
            campers.append(site(p, nose, row))
            occupied.append(p.xy)
            pods.append(site(pod, nose))
            if len(pods) % 3 == 0:
                carts.append(site(pod - nose * 4.6, nose))

    assert len(pods) >= 12, f"Only {len(pods)} backstretch sites fit"
    for obj in old_rvs:
        bpy.data.objects.remove(obj, do_unlink=True)
    data = {"campers": campers, "campPods": pods, "carts": carts}
    resource = PROJECT / "Assets/Startup/Resources/Startup/LasVegasCampgrounds.json"
    resource.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
    return len(campers) - len(pods), len(pods)


def mountains():
    scenery = collection("Distant desert skyline")
    colors = ((.30, .255, .209), (.36, .309, .257), (.41, .352, .296),
              (.42, .394, .373), (.46, .426, .404), (.50, .467, .448))
    materials = [material(f"Las Vegas desert ridge {i}", color) for i, color in enumerate(colors)]
    rng = random.Random(2619)
    for ridge, (depth, height) in enumerate(((1700, 265), (2740, 335))):
        rows, columns = 19, 217
        points, faces = [], []
        profile = []
        for col in range(columns):
            x = (col - (columns - 1) / 2) * 31
            envelope = max(0, 1 - (abs(x) / 3400) ** 2)
            broad = (.46 + .20 * math.sin(x / 460 + ridge)
                     + .13 * math.sin(x / 173 + 2 * ridge)
                     + .075 * math.cos(x / 82))
            profile.append((x, max(.03, broad) * height * envelope))
        for row in range(rows):
            t = row / (rows - 1)
            for x, peak in profile:
                crest = math.sin(math.pi * t) ** 1.55
                y = depth + (t - .5) * 1050 + 110 * math.sin(x / 620 + ridge)
                gullies = 10 * math.sin(x / 31 + t * 4) + 7 * math.cos(x / 17 - t * 8)
                z = -6 + (peak + gullies + rng.uniform(-6, 6)) * crest
                points.append((x, y + rng.uniform(-11, 11), z))
        for row in range(rows - 1):
            for col in range(columns - 1):
                i = row * columns + col
                faces.extend(((i, i + 1, i + columns), (i + 1, i + columns + 1, i + columns)))
        obj = mesh(f"Las Vegas desert mountain range {ridge + 1}", points, faces, materials[3 * ridge], scenery)
        for mat in materials[3 * ridge + 1:3 * ridge + 3]:
            obj.data.materials.append(mat)
        for polygon in obj.data.polygons:
            polygon.use_smooth = True
            polygon.material_index = 2 if polygon.center.z < 38 else 1 if polygon.center.z < 92 else 0


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    print(f"Layout geometry unchanged except for the walls and fence. Fence stations: {update_layout()}.")
    if "--layout-only" not in args:
        existing, new = campsite_data()
        print(f"Existing RV sites retained: {existing}. New backstretch RV sites: {new}.")
        mountains()
    bpy.context.preferences.filepaths.save_version = 0
    output = Path(args[0])
    bpy.ops.wm.save_as_mainfile(filepath=str(output / "LasVegasSpeedway.blend"))
    bpy.ops.export_scene.fbx(filepath=str(output / "LasVegasSpeedway.fbx"), object_types={"MESH", "EMPTY"},
                            axis_forward="-Z", axis_up="Y", apply_unit_scale=True, bake_anim=False,
                            add_leaf_bones=False)
