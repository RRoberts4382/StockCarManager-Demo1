"""Join the Turn 4 infield wall to the stall wall around the emergency crossing."""
import hashlib
import json
import math
from pathlib import Path
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree


def world_vertices(obj):
    return [obj.matrix_world @ v.co for v in obj.data.vertices]


def tree(obj):
    return BVHTree.FromPolygons(world_vertices(obj), [tuple(p.vertices) for p in obj.data.polygons])


def ray_height(surface, x, y):
    hit = surface.ray_cast((x, y, 6), (0, 0, -1), 7)[0]
    return hit.z if hit is not None else None


def geometry_signature():
    groups = ("Driving surfaces", "Race and pit markings", "Runtime scenery anchors")
    content = [(obj.name, tuple(tuple(row) for row in obj.matrix_world),
                [tuple(v.co) for v in obj.data.vertices] if obj.type == "MESH" else [])
               for group in groups for obj in bpy.data.collections[group].objects]
    return hashlib.sha256(repr(content).encode()).hexdigest()


def extend():
    existing = bpy.data.objects["Inside apron wall 04"]
    pit = bpy.data.objects["Pit continuous stall-side wall"]
    start = world_vertices(existing)[-4:]
    finish = world_vertices(pit)[:4]
    first, last = start[0], finish[0]
    before = world_vertices(existing)[-12]
    after = world_vertices(pit)[8]
    slope_a = (first.y - before.y) / (first.x - before.x)
    slope_b = (after.y - last.y) / (after.x - last.x)
    span = last.x - first.x
    gate_west, gate_east = -257., -233.
    flare_length, flare_offset = 11., 4.8

    def plan(x, bent=False):
        t = (x - first.x) / span
        y = (first.y * (1 + 2*t) * (1-t)**2 + slope_a * span * t * (1-t)**2
             + last.y * t*t * (3-2*t) + slope_b * span * t*t * (t-1))
        if bent:
            flare = max(0, 1 - (x - gate_east) / flare_length)
            y += flare_offset * flare**3
        return Vector((x, y))

    def section(x, bent):
        point = plan(x, bent)
        tangent = (plan(x + .005, bent) - plan(x - .005, bent)).normalized()
        protected = Vector((-tangent.y, tangent.x))
        far = point + protected * .37
        t = (x - first.x) / span
        top = (1-t) * start[1].z + t * finish[1].z
        return [(*point, -.04), (*point, top), (*far, top), (*far, -.04)]

    def make_wall(name, x0, x1, bent):
        intervals = math.ceil((x1 - x0) / .35)
        rows = [section(x0 + (x1 - x0) * i / intervals, bent) for i in range(intervals + 1)]
        if x0 == first.x:
            rows[0] = start
        if x1 == last.x:
            rows[-1] = finish
        vertices = [tuple(p) for row in rows for p in row]
        faces = [(0, 1, 2, 3)]
        for i in range(intervals):
            for j in range(4):
                k = (j + 1) % 4
                faces.append((4*i+j, 4*(i+1)+j, 4*(i+1)+k, 4*i+k))
        faces.append(tuple(range(len(vertices)-1, len(vertices)-5, -1)))
        geometry = bpy.data.meshes.new(name)
        geometry.from_pydata(vertices, [], faces)
        geometry.update()
        bm = bmesh.new()
        bm.from_mesh(geometry)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        assert all(edge.is_manifold for edge in bm.edges)
        bm.to_mesh(geometry)
        bm.free()
        obj = bpy.data.objects.new(name, geometry)
        existing.users_collection[0].objects.link(obj)
        geometry.materials.append(existing.data.materials[0])
        return obj, rows

    west, west_rows = make_wall("Inside apron wall Turn 4 approach", first.x, gate_west, False)
    east, east_rows = make_wall("Inside apron wall Turn 4 pit tie", gate_east, last.x, True)
    road = tree(bpy.data.objects["Infield asphalt Turn 4 pit road tie-in"])
    # Measure the paved gate at the wall alignment. The extended wall must
    # leave a continuous paved opening, rather than relying on the raw cap gap.
    usable = []
    for i in range(241):
        x = gate_west + (gate_east - gate_west) * i / 240
        y = plan(x).y
        if ray_height(road, x, y) is not None:
            usable.append(x)
    assert usable and len(usable) == round((usable[-1]-usable[0]) * 10) + 1
    opening = (plan(usable[-1]) - plan(usable[0])).length
    assert opening >= 7.3, opening

    # Ensure the return to the pit wall never crosses the drivable pit or
    # the race surface, including along the full thickness of the wall.
    traffic = [tree(bpy.data.objects[name]) for name in
               ("Racing surface", "Pit entrance asphalt", "Pit road asphalt", "Pit exit asphalt")]
    for row in (*west_rows[1:], *east_rows[:-1]):
        for x, y, _ in (row[0], row[3]):
            assert all(ray_height(surface, x, y) is None for surface in traffic), (x, y)
    return dict(wall_objects=[west.name, east.name],
                cap_gap_feet=round((plan(gate_east, True)-plan(gate_west)).length / .3048, 2),
                continuous_paved_opening_feet=round(opening / .3048, 2),
                incoming_end_infield_return_feet=round(flare_offset/.3048, 2),
                turn_wall_join_gap_inches=0, pit_wall_join_gap_inches=0)


if __name__ == "__main__":
    output = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
    before = geometry_signature()
    report = extend()
    assert geometry_signature() == before
    (output / "Wall clearance.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    bpy.context.preferences.filepaths.save_version = 0
    bpy.context.preferences.filepaths.file_preview_type = "NONE"
    bpy.ops.wm.save_as_mainfile(filepath=str(output / "LasVegasSpeedway.blend"))
    bpy.ops.export_scene.fbx(filepath=str(output / "LasVegasSpeedway.fbx"), object_types={"MESH", "EMPTY"},
                            axis_forward="-Z", axis_up="Y", apply_unit_scale=True,
                            bake_anim=False, add_leaf_bones=False)
