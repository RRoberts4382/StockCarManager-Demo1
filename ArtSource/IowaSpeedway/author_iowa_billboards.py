"""Author Iowa's Turn 2 billboard run and export its shared models and poses."""
import bisect
import gzip
import json
import math
from pathlib import Path
import struct

import bpy
from mathutils import Vector


OUT = Path(bpy.data.filepath).parent
SETBACK = 4.5
EDGE_GAP = 1.524
WIDTH = 15.5
HEIGHT = 3.8
THICKNESS = .27
GROUND = -.05
FINISHES = ('Iowa billboard face', 'Iowa billboard steel')


def model(name, boxes, color):
    vertices, faces = [], []
    for center, dimensions in boxes:
        lower = Vector(center) - Vector(dimensions) / 2
        upper = Vector(center) + Vector(dimensions) / 2
        i = len(vertices)
        vertices.extend((x, y, z) for z in (lower.z, upper.z)
                        for x, y in ((lower.x, lower.y), (upper.x, lower.y), (upper.x, upper.y), (lower.x, upper.y)))
        faces.extend(tuple(i + j for j in face) for face in (
            (3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    material = bpy.data.materials.new(name)
    material.diffuse_color = (*color, 1)
    mesh.materials.append(material)
    return mesh


def write_models(meshes):
    with (OUT / 'IowaBillboardModels.bytes').open('wb') as output, \
            gzip.GzipFile(filename='', fileobj=output, mode='wb', mtime=0) as stream:
        stream.write(struct.pack('<4sI', b'SCM1', len(meshes)))
        for mesh in meshes:
            mesh.calc_loop_triangles()
            vertex_count = len(mesh.loop_triangles) * 3
            stream.write(struct.pack('<I?H', vertex_count, False, 1))
            for tri in mesh.loop_triangles:
                for idx in (tri.vertices[0], tri.vertices[2], tri.vertices[1]):
                    x, y, z = mesh.vertices[idx].co
                    nx, ny, nz = tri.normal
                    stream.write(struct.pack('<6f', x, z, y, nx, nz, ny))
            stream.write(struct.pack('<I', vertex_count))
            stream.write(struct.pack(f'<{vertex_count}I', *range(vertex_count)))


def write_placements(placements):
    with (OUT / 'IowaBillboardPlacements.bytes').open('wb') as output, \
            gzip.GzipFile(filename='', fileobj=output, mode='wb', mtime=0) as stream:
        def name(value):
            encoded = value.encode('utf-8')
            stream.write(struct.pack('<H', len(encoded)) + encoded)

        stream.write(struct.pack('<4sI', b'SCP1', len(FINISHES)))
        for finish in FINISHES:
            name(finish)
        stream.write(struct.pack('<I', len(placements)))
        for obj, group, index, outward in placements:
            name(obj.name)
            name(group)
            x, y, z = obj.location
            stream.write(struct.pack('<I5f?HI', index, x, z, y, *outward, index != 0, index, 0))


wall = bpy.data.objects['Iowa continuous outside concrete wall'].data.vertices
wall_back = [wall[i + 1].co.copy() for i in range(0, len(wall), 4)]
outwards = [(wall[i + 1].co - wall[i].co).xy.normalized() for i in range(0, len(wall), 4)]
sites = [point.xy + outward * SETBACK for point, outward in zip(wall_back, outwards)]
stations = [0.]
for previous, point in zip(sites, sites[1:]):
    stations.append(stations[-1] + (point - previous).length)


def pose(station):
    i = bisect.bisect_right(stations, station) - 1
    amount = (station - stations[i]) / (stations[i + 1] - stations[i])
    return sites[i].lerp(sites[i + 1], amount), outwards[i].lerp(outwards[i + 1], amount).normalized()


def edge(point, outward, side):
    return point + Vector((-outward.y, outward.x)) * (side * WIDTH / 2)


# Center the five-board run on the existing Turn 2 exit frontage.
layout_scale = 1.2584012899481174
center = Vector(((246 - 374.5) * layout_scale, (222 - 381) * layout_scale))
middle = min(range(len(sites)), key=lambda i: (sites[i] - center).length_squared)
first_station = stations[middle] - 2 * (WIDTH + EDGE_GAP)
poses = [pose(first_station)]
station = first_station
for _ in range(4):
    previous_edge = edge(*poses[-1], 1)
    lo, hi = station + WIDTH, station + WIDTH + EDGE_GAP + 2
    for _ in range(28):
        trial = (lo + hi) / 2
        if (edge(*pose(trial), -1) - previous_edge).length < EDGE_GAP:
            lo = trial
        else:
            hi = trial
    station = (lo + hi) / 2
    poses.append(pose(station))

fence_top = max(point.z for point, s in zip(wall_back, stations)
                if first_station - WIDTH <= s <= station + WIDTH) + 3.725
panel_bottom = fence_top + 1.25
panel_y = panel_bottom + HEIGHT / 2
foot_height = panel_bottom + .18 - GROUND
meshes = (
    model(FINISHES[0], [((0, 0, 0), (WIDTH, THICKNESS, HEIGHT))], (.23, .31, .42)),
    model(FINISHES[1], [((side * 4.65, .20, foot_height / 2), (.31, .40, foot_height))
                       for side in (-1, 1)], (.25, .29, .33)),
)
collection_name = 'Iowa Turn 2 billboards (placed at load)'
previous = bpy.data.collections.get(collection_name)
if previous is not None:
    for obj in list(previous.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.collections.remove(previous)
collection = bpy.data.collections.new(collection_name)
bpy.context.scene.collection.children.link(collection)
placements = []
for number, (point, outward) in enumerate(poses, 1):
    for index, group, lift, suffix in ((0, 'Faces', panel_y, ''), (1, 'Supports', GROUND, ' supports')):
        obj = bpy.data.objects.new(f'Iowa billboard {number:02d}{suffix}', meshes[index])
        collection.objects.link(obj)
        obj.location = (*point, lift)
        obj.rotation_euler.z = math.atan2(-outward.x, outward.y)
        placements.append((obj, group, index, outward))

write_models(meshes)
write_placements(placements)
print('Iowa billboard plan', json.dumps(dict(
    faces=[list(point) for point, _ in poses], setback=SETBACK,
    faceEdgeGaps=[(edge(*a, 1) - edge(*b, -1)).length for a, b in zip(poses, poses[1:])],
    panelBottom=panel_bottom, highestFence=fence_top)))
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=bpy.data.filepath)
