"""Apply the reviewed Riverside layout to an original layout and venue build."""
from pathlib import Path
from bisect import bisect_right
import json
from math import atan2, ceil, cos, pi, sin
from random import Random
import sys
import bpy
from mathutils import Vector
from mathutils.geometry import delaunay_2d_cdt

source, catalog, output = (Path(arg).resolve() for arg in sys.argv[sys.argv.index("--")+1:])
bpy.ops.wm.open_mainfile(filepath=str(source), load_ui=False, use_scripts=False)
scene = bpy.context.scene
bpy.context.preferences.filepaths.save_version = 0
venue_collection = bpy.data.collections["Riverside venue"]
original_names = set(scene.objects.keys())
pit = json.loads(catalog.read_text(encoding="utf-8"))["pitRoad"]
pit_y = pit["points"][0]["z"]

replaced = (
    "standing fan back wall",
    "west service access", "east service access", "garage south motor court",
    "garage north motor court", "infield truck paddock", "recovery court",
    "ordinary parking", "infield RV access", "response outbound pavement",
    "response staging", "recovery entry pavement", "recovery exit pavement",
    "protected pace bay", "pace parking pavement", "pace departure pavement",
)
retired_venue_objects = []
for obj in venue_collection.objects:
    if any(obj.name.startswith("Riverside " + name) for name in replaced):
        obj.hide_render = True
        retired_venue_objects.append(obj)

vertices, outlines = [], []

def add_outline(points):
    points = [tuple(p) for p in points]
    area = sum(a[0]*b[1] - b[0]*a[1] for a,b in zip(points, points[1:]+points[:1]))
    if area < 0:
        points.reverse()
    start = len(vertices)
    vertices.extend(Vector(point) for point in points)
    outlines.append(tuple(range(start,len(vertices))))

def pad(x0,x1,y0,y1):
    add_outline([(x0,y0),(x1,y0),(x1,y1),(x0,y1)])

def rounded_rect(x0,x1,y0,y1,r):
    import math
    points=[]
    for x,y,deg in [(x1-r,y0+r,-90),(x1-r,y1-r,0),(x0+r,y1-r,90),(x0+r,y0+r,180)]:
        for i in range(9):
            a=math.radians(deg+i*90/8)
            points.append((x+r*math.cos(a), y+r*math.sin(a)))
    add_outline(points)

def rounded_path(points,ease=10):
    points=[Vector(p) for p in points]
    center=[points[0]]
    for prev,at,after in zip(points,points[1:],points[2:]):
        back=(prev-at).normalized()
        forward=(after-at).normalized()
        trim=min(ease,(at-prev).length*.44,(after-at).length*.44)
        a,b=at+back*trim,at+forward*trim
        for step in range(17):
            t=step/16
            center.append((1-t)**2*a+2*(1-t)*t*at+t*t*b)
    center.append(points[-1])
    return center

def ribbon_outline(center,width):
    left,right=[],[]
    for i,point in enumerate(center):
        heading=(center[min(i+1,len(center)-1)]-center[max(i-1,0)]).normalized()
        edge=Vector((-heading.y,heading.x))*(width/2)
        left.append(point+edge)
        right.append(point-edge)
    return right+left[::-1]

def road(points,width,ease=10):
    add_outline(ribbon_outline(rounded_path(points,ease), width))

# A shared spine and one flush apron per parking court remove the short
# driveway-to-pad jogs, while keeping the larger landscaped islands.
for side in (-1,1):
    pit_throat_x = -69 if side == -1 else 63
    road([(pit_throat_x,pit_y-1),(side*74,pit_y+15),(side*74,44),
          (side*61,56),(side*46,56)],9.5,13)
    x0,x1=sorted((side*71,side*118))
    rounded_rect(x0,x1,-9,43,3)
    x0,x1=sorted((side*113,side*118))
    pad(x0,x1,1,28)
    # Keep the campers' concrete pads and use the parking court as their shared aisle.

pad(-74,74,-39,-30)
pad(-74,74,-15,-3)
rounded_rect(-58,58,-4,64,3)
pad(-46,46,53,64)

# Retain the existing apron openings and responder/pace areas. The west
# turnout shares one broad paved throat in place of the small triangular island.
entry=(pit["entrance"][0]["x"],pit["entrance"][0]["z"])
exit_pt=(pit["exit"][-1]["x"],pit["exit"][-1]["z"])
road([entry,(-106,-41),(-96,-32),(-89,-30),(-75,-34)],9,11)
rounded_rect(-105,-81,-38,-24,3)
road([entry,(-107,-39),(-100,-31),(-84,-22),(-74,-11)],8.5,10)
road([(45,59.5),(62,59.5),(76,48),(86,30),(86,-24),(99,-42),exit_pt],8,13)
rounded_rect(53,72,-39,-30,2.5)
pace_exit=(pit["exit"][9]["x"],pit["exit"][9]["z"])
road([(55,pit_y),(66,pit_y),(70,pit_y+9),(69,-40),(59,-34)],6.5,8)
road([(59,-34),(70,-34),(81,-43),pace_exit],6.5,11)
road([(-74,44),(-66,59),(70,59),(87,46),(102,48)],7.4,10)

add_outline([(70,-63),(71,-57),(76,-50),(84,-51),(90,-64)])
# Blend the Turn 2 pad's return bend into the connecting road across the
# small pocket left by their two local pavement edges.
add_outline([(100.3,46.9),(103.7,46.9),(105.0,50.2),(103.0,52.6),(100.6,50.7)])
rounded_rect(99.5,104.5,45.5,50.5,2.49)

def cubic(start, control_a, control_b, end):
    a,b,c,d=map(Vector,(start,control_a,control_b,end))
    return [(1-t)**3*a+3*(1-t)**2*t*b+3*(1-t)*t*t*c+t**3*d
            for t in (i/32 for i in range(33))]

# Carry the outer edge of the responder turnout through the northbound
# approach as one flowing edge instead of showing the rim of its old pad.
west_outer = cubic((-115,-46),(-112,-34),(-108,-23.4),(-98,-23.4))
west_outer += cubic((-98,-23.4),(-90,-23.4),(-83,-17),(-76,-9))[1:]
add_outline(west_outer + [(-73,-24),(-91,-34),(-106,-44),(-113,-47)])

# Sweep the inside of the turnout into the southbound service lane.
west_inner = cubic((-91,-38),(-80,-38),(-79,-42),(-75,-51))
add_outline(west_inner + [(-74,-48),(-73,-34),(-91,-35)])

# Triangulate the overlapping outlines as a union, then fill small enclosed
# gaps without paving the large islands or the land outside the network.
coords,edges,faces,_,_,orig=delaunay_2d_cdt(vertices,[],outlines,0,.00001)
outside={i for i,ids in enumerate(orig) if not ids}
neighbors={}
for i,face in enumerate(faces):
    for a,b in zip(face,face[1:]+face[:1]):
        neighbors.setdefault(tuple(sorted((a,b))),[]).append(i)
fill=set()
while outside:
    current={outside.pop()}
    todo=list(current)
    exterior=False
    while todo:
        i=todo.pop()
        face=faces[i]
        for a,b in zip(face,face[1:]+face[:1]):
            linked=neighbors[tuple(sorted((a,b)))]
            exterior |= len(linked)==1
            for other in linked:
                if other in outside:
                    outside.remove(other)
                    current.add(other)
                    todo.append(other)
    area=sum(abs((coords[faces[i][1]]-coords[faces[i][0]]).cross(
        coords[faces[i][2]]-coords[faces[i][0]]))/2 for i in current)
    if not exterior and area < 100:
        fill.update(current)

mesh=bpy.data.meshes.new("Joined infield pavement preview")
mesh.from_pydata([(v.x,v.y,.009) for v in coords],[],[face for i,face in enumerate(faces) if orig[i] or i in fill])
mesh.update()
pavement=bpy.data.objects.new("Riverside service road network",mesh)
scene.collection.objects.link(pavement)
mesh.materials.append(bpy.data.materials["Riverside service-road asphalt"])
print(f"Rendered a single pavement union from {len(outlines)} outlines; filled {len(fill)} gap triangles.")

from mathutils.bvhtree import BVHTree
tree = BVHTree.FromPolygons([v.co for v in mesh.vertices], [tuple(f.vertices) for f in mesh.polygons])
for i in range(46):
    for j in range(52):
        point=Vector((71.8+i*.1,-60.6+j*.1,2))
        assert tree.ray_cast(point,Vector((0,0,-1)),3)[0] is not None, point
print("Verified continuous pavement across 2,392 samples around the marked sliver.")

# Fit the review markup to the existing wall ends and the rebuilt pavement.
def world(pixel):
    scale = 340 / 1840
    return Vector(((pixel[0] - 920) * scale, (535 - pixel[1]) * scale))


def arc(*pixels):
    return cubic(*(world(pixel) for pixel in pixels))


inside = bpy.data.objects["Inside apron wall backstretch and turns"]
stall = bpy.data.objects["Pit continuous stall-side wall"]


def wall_section_center(index):
    a, b = (inside.matrix_world @ inside.data.vertices[index + i].co for i in (0, 2))
    return (a.xy + b.xy) / 2


west_end = wall_section_center(len(inside.data.vertices) - 4)
west_heading = (west_end - wall_section_center(len(inside.data.vertices) - 8)).normalized()
east_end = wall_section_center(0)
east_heading = (east_end - wall_section_center(4)).normalized()
stall_end = (stall.matrix_world @ Vector((-max(abs(p[0]) for p in stall.bound_box), 0, 0))).xy

runs = {
    "West turn continuation": cubic(
        west_end, west_end + 4 * west_heading, world((240, 807)), world((254, 816))
    ),
    "West access island with return": (
        arc((341, 812), (332, 824), (310, 843), (319, 849))
        + arc((319, 849), (343, 875), (447, 861), (502, 860))[1:]
    ),
    "West pit wall return": cubic(
        stall_end, stall_end + Vector((-3, 0)), world((577, 830)), world((566, 807))
    ),
    "East access island with road-following extension": (
        arc((1400, 794), (1406, 812), (1412, 830), (1418, 848))
        + arc((1418, 848), (1421, 857), (1424, 866), (1439, 867))[1:]
        + arc((1439, 867), (1469, 869), (1511, 865), (1527, 853))[1:]
    ),
    "East turn continuation with return": cubic(
        east_end, east_end + 5 * east_heading, world((1570, 820)), world((1549, 797))
    ),
}

# Locate openings on the existing wall and derive approach headings from
# its local race-direction tangent. Each new road ends on the drivable apron.
original_wall = inside.data
wall_vertices = [inside.matrix_world @ vertex.co for vertex in original_wall.vertices]
stations = [wall_section_center(i) for i in range(0, len(wall_vertices), 4)]
removed_stations = set()
cut_caps = []
fence_gaps = []
access_pavement = []
access_lanes = []
access_sites = []

def add_paved_area(name, corners, material, elevation):
    area = sum(a.cross(b) for a, b in zip(corners, corners[1:] + corners[:1]))
    if area < 0:
        corners.reverse()
    data = bpy.data.meshes.new(name)
    data.from_pydata([(p.x, p.y, elevation) for p in corners], [], [tuple(range(len(corners)))])
    data.update()
    data.materials.append(material)
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    return obj


for label, screen_x in (("Turn 2 exit", 1350), ("Turn 3 entry", 475)):
    target = world((screen_x, 168))
    i = min(
        (j for j, point in enumerate(stations) if point.y > 55),
        key=lambda j: (stations[j] - target).length,
    )
    center = stations[i]
    track_heading = (stations[i + 1] - stations[i - 1]).normalized()
    inward = Vector((-track_heading.y, track_heading.x))
    outbound = (track_heading - .46 * inward).normalized()
    left = Vector((-outbound.y, outbound.x))
    half_width = 3.2

    def offset(s, lateral):
        return center + s * outbound + lateral * left

    # The wall stays open for the full pavement width and the angled approach.
    limit = half_width + 1.65
    first = last = i
    while abs((stations[first - 1] - center).dot(left)) < limit:
        first -= 1
    while abs((stations[last + 1] - center).dot(left)) < limit:
        last += 1
    upstream, downstream = first - 1, last + 1
    removed_stations.update(range(first, last + 1))
    cut_caps.extend(((upstream, (2, 3, 1, 0)), (downstream, (0, 1, 3, 2))))
    fence_gaps.append((stations[downstream].x, stations[upstream].x, center.y - 3))

    road = add_paved_area(
        label + " emergency access road",
        [offset(8, -half_width), offset(8, half_width),
         offset(-15.2, half_width), offset(-15.2, -half_width)],
        pavement.data.materials[0], .013,
    )
    pad = add_paved_area(
        label + " emergency staging pad",
        [offset(-14.9, -4.4), offset(-14.9, 4.4),
         offset(-24, 4.4), offset(-24, -4.4)],
        pavement.data.materials[0], .014,
    )
    access_pavement.extend((road, pad))
    access_lanes.append((label, center, outbound, left, half_width))
    access_sites.append((label, center.copy(), outbound.copy(), left.copy()))
    paint = bpy.data.objects["Inside white stripe"].data.materials[0]
    for low_s, high_s, low_side, high_side in (
        (-23.5, -23.35, -3.85, 3.85),
        (-15.9, -15.75, -3.85, 3.85),
        (-23.5, -15.75, -3.85, -3.70),
        (-23.5, -15.75, 3.70, 3.85),
    ):
        add_paved_area(
            label + " staging bay stripe",
            [offset(low_s, low_side), offset(high_s, low_side),
             offset(high_s, high_side), offset(low_s, high_side)],
            paint, .035,
        )
    if label == "Turn 3 entry":
        # Blend the back of this pad into the central infield asphalt.
        infill = add_paved_area(
            label + " pad apron",
            [world(p) for p in ((595, 196), (617, 190), (622, 215), (590, 215))],
            pavement.data.materials[0], .012,
        )
        access_pavement.append(infill)


    endpoint = stations[downstream]
    back_along_wall = (stations[downstream - 1] - endpoint).normalized()
    extension = cubic(
        endpoint, endpoint + 2.4 * back_along_wall,
        offset(-7.0, 4.25), offset(-14.2, 4.25),
    )
    runs[label + " downstream wall extension"] = extension

    print(
        f"{label}: merge angle {outbound.angle(track_heading) * 180 / 3.14159:.1f} degrees, "
        f"opening width {(stations[upstream] - endpoint).length:.1f} m",
    )

wall_faces = [
    tuple(face.vertices) for face in original_wall.polygons
    if all(v // 4 not in removed_stations for v in face.vertices)
]
for station, order in cut_caps:
    wall_faces.append(tuple(4 * station + j for j in order))
wall_data = bpy.data.meshes.new("Inside wall with emergency access openings")
wall_data.from_pydata(wall_vertices, [], wall_faces)
wall_data.update()
wall_data.materials.append(original_wall.materials[0])
wall = bpy.data.objects.new("Inside apron wall with emergency access openings", wall_data)
scene.collection.objects.link(wall)
bpy.data.objects.remove(inside, do_unlink=True)

# Cut all retaining-fence panels and posts that project into either opening.
fence = bpy.data.objects["Catch fence inside retaining"]
fence_vertices = [fence.matrix_world @ vertex.co for vertex in fence.data.vertices]
fence_faces = []
for face in fence.data.polygons:
    points = [fence_vertices[v] for v in face.vertices]
    if any(
        max(p.y for p in points) >= lower_y and
        max(p.x for p in points) > west and min(p.x for p in points) < east
        for west, east, lower_y in fence_gaps
    ):
        continue
    fence_faces.append(tuple(face.vertices))
fence_data = bpy.data.meshes.new("Retaining fence with emergency access openings")
fence_data.from_pydata(fence_vertices, [], fence_faces)
fence_data.update()
fence_data.materials.append(fence.data.materials[0])
replacement_fence = bpy.data.objects.new(fence_data.name, fence_data)
scene.collection.objects.link(replacement_fence)
bpy.data.objects.remove(fence, do_unlink=True)

def pavement_tree(obj):
    return BVHTree.FromPolygons(
        [obj.matrix_world @ v.co for v in obj.data.vertices],
        [tuple(f.vertices) for f in obj.data.polygons],
    )


clearances = {
    name: pavement_tree(bpy.data.objects[name]) for name in (
        "Racing surface", "Apron asphalt", "Pit entrance asphalt", "Pit road asphalt",
        "Pit exit asphalt", pavement.name,
    )
}
clearances.update({obj.name: pavement_tree(obj) for obj in access_pavement})
down = Vector((0, 0, -1))
conflicts = []
layout_additions = [wall, replacement_fence]


def add_retaining_fence(name, line):
    """Continue the original six rails and posts along a new wall section."""
    points, faces = [], []
    cap, height = .95, 2.65
    spacing = 0.
    for i, p in enumerate(line):
        if i:
            spacing += (p - line[i - 1]).length
        if i == 0 or i == len(line) - 1 or spacing < 2.3:
            continue
        spacing = 0.
        start = len(points)
        for dx, dy in ((-.045,-.045),(.045,-.045),(.045,.045),(-.045,.045)):
            points.extend(((p.x + dx, p.y + dy, cap), (p.x + dx, p.y + dy, cap + height)))
        for side in range(4):
            a, b = start + side * 2, start + (side + 1) % 4 * 2
            faces.append((a, b, b + 1, a + 1))
    for fraction in (.1, .3, .5, .7, .9, 1.):
        start = len(points)
        z = cap + fraction * height
        for p in line:
            points.extend(((p.x, p.y, z - .009), (p.x, p.y, z + .009)))
        for i in range(len(line) - 1):
            a = start + 2 * i
            face = (a, a + 2, a + 3, a + 1)
            faces.extend((face, face[::-1]))
    data = bpy.data.meshes.new(name)
    data.from_pydata(points, [], faces)
    data.materials.append(fence_data.materials[0])
    rail = bpy.data.objects.new(name, data)
    scene.collection.objects.link(rail)
    return rail


for name, line in runs.items():
    vertices, panels = [], []
    for i, p in enumerate(line):
        head = (line[min(i + 1, len(line) - 1)] - line[max(i - 1, 0)]).normalized()
        normal = Vector((-head.y, head.x))
        for side in (-1, 1):
            xy = p + side * .225 * normal
            vertices.extend(((xy.x, xy.y, 0), (xy.x, xy.y, .95)))
    for i in range(0, len(vertices) - 4, 4):
        a, b, c, d = (Vector(vertices[j]) for j in (i, i+2, i+4, i+6))
        steps = max(1, ceil(max((a-c).length, (b-d).length) / .15))
        for step in range(steps + 1):
            left, right = a.lerp(c, step / steps), b.lerp(d, step / steps)
            for fraction in (0, .25, .5, .75, 1):
                point = left.lerp(right, fraction) + Vector((0, 0, 8))
                for pavement_name, collider in clearances.items():
                    if collider.ray_cast(point, down, 10)[0] is not None:
                        conflicts.append((name, i, pavement_name, (round(920+point.x*1840/340), round(535-point.y*1840/340))))
    for i in range(0, len(vertices) - 4, 4):
        j = i + 4
        for a, b in ((0, 1), (1, 3), (3, 2), (2, 0)):
            panels.append((i + a, i + b, j + b, j + a))
    end = len(vertices) - 4
    panels.extend(((0, 2, 3, 1), (end, end+1, end+3, end+2)))
    barrier_mesh = bpy.data.meshes.new(name)
    barrier_mesh.from_pydata(vertices, [], [face[::-1] for face in panels])
    barrier_mesh.update()
    barrier = bpy.data.objects.new("Infield wall " + name, barrier_mesh)
    scene.collection.objects.link(barrier)
    barrier_mesh.materials.append(wall_data.materials[0])
    layout_additions.append(barrier)
    if name != "West pit wall return":
        layout_additions.append(add_retaining_fence("Catch fence inside " + name, line))

if conflicts:
    print("WALL PAVEMENT CONFLICTS:", len(conflicts), conflicts[:20])
    raise RuntimeError("Preview walls must clear the pavement.")
print("Verified that all new wall runs clear racing, apron, pit, and access asphalt across the sampled full footprint.")

opening_structures = [pavement_tree(obj) for obj in (wall, replacement_fence)]
for label, center, outbound, left, half_width in access_lanes:
    for station_index in range(-60, 33):
        for lateral_fraction in (-1, -.75, -.5, -.25, 0, .25, .5, .75, 1):
            xy = center + .25 * station_index * outbound + lateral_fraction * half_width * left
            point = Vector((xy.x, xy.y, 8))
            assert all(
                structure.ray_cast(point, down, 10)[0] is None
                for structure in opening_structures
            ), (label, station_index, lateral_fraction)
print("Both emergency lanes clear the retained wall and fence at all sampled stations.")

# Set the clear width from the actual outer wall face to the front of each stand.
walkway_width = 8 * .3048
outer_wall = bpy.data.objects["Outside continuous concrete wall"]
outer_edge = [
    outer_wall.matrix_world @ outer_wall.data.vertices[i].co
    for i in range(2, len(outer_wall.data.vertices), 4)
]
wall_segments = list(zip(outer_edge, outer_edge[1:] + outer_edge[:1]))


def outer_wall_at(x, side):
    matches = []
    for a, b in wall_segments:
        if a.y * side > 0 and b.y * side > 0 and min(a.x, b.x) <= x <= max(a.x, b.x):
            if a.x != b.x:
                t = (x - a.x) / (b.x - a.x)
                matches.append((a.y + t * (b.y - a.y)) * side)
    return max(matches)


def bounds(obj, axis):
    values = [(obj.matrix_world @ Vector(corner))[axis] for corner in obj.bound_box]
    return min(values), max(values)


for side, stretch in ((-1, "frontstretch"), (1, "backstretch")):
    stands = [obj for obj in scene.objects if obj.name.startswith(f"Riverside grandstand {stretch} ")]
    benches = [obj for obj in scene.objects if obj.name.startswith(f"Riverside grandstand bench {stretch}-")]
    assert len(stands) == 6, (stretch, len(stands))

    measurements = []
    original_widths = []
    for stand in stands:
        xmin, xmax = bounds(stand, 0)
        xmid = (xmin + xmax) / 2
        front = min(y * side for y in bounds(stand, 1))
        required_front = outer_wall_at(xmid, side) + walkway_width
        movement = (required_front - front) * side
        original_widths.append(front - outer_wall_at(xmid, side))
        stand.location.y += movement
        for bench in benches:
            bench_xmin, bench_xmax = bounds(bench, 0)
            if xmin <= (bench_xmin + bench_xmax) / 2 <= xmax:
                bench.location.y += movement

        bpy.context.view_layer.update()
        new_front = min(y * side for y in bounds(stand, 1))
        for fraction in (0, .25, .5, .75, 1):
            x = xmin + fraction * (xmax - xmin)
            width = new_front - outer_wall_at(x, side)
            assert abs(width - walkway_width) < .02, (stretch, stand.name, x, width)
            measurements.append(width)

    frontage = bpy.data.objects[f"Riverside {stretch} concrete frontage"]
    frontage.hide_render = True
    retired_venue_objects.append(frontage)
    rear_concourse = bpy.data.objects[f"Riverside {stretch} spectator concourse"]
    x_start, x_end = bounds(frontage, 0)
    connection = min(y * side for y in bounds(rear_concourse, 1))
    edge = [
        Vector((x, side * outer_wall_at(x, side)))
        for x in (x_start + i * (x_end - x_start) / 144 for i in range(145))
    ]
    # Connect the narrower frontage and the rear of the stands to the
    # existing spectator concourse on a single continuous concrete surface.
    add_paved_area(
        stretch + " grandstand walkway and rear connection",
        edge + [Vector((x_end, side * connection)), Vector((x_start, side * connection))],
        frontage.data.materials[0], .012,
    )
    print(
        f"{stretch}: original walkway {min(original_widths):.3f}–{max(original_widths):.3f} m; "
        f"revised walkway {min(measurements):.3f}–{max(measurements):.3f} m "
        f"over {len(measurements)} measurements",
    )

# Keep the pit divider against the track-side pavement edge. The wall body
# remains outside the paved width, with its pit-facing face at the edge.
divider = bpy.data.objects["Pit track divider"]
pit_edge = pit_y - pit["widthMeters"] / 2
divider.location.y += pit_edge - max(bounds(divider, 1))
bpy.context.view_layer.update()
assert abs(max(bounds(divider, 1)) - pit_edge) < .001

dash_y = pit_y - .75
seam_material = bpy.data.objects["Inside white stripe"].data.materials[0]
dash_vertices, dash_faces = [], []
for start in range(-64, 64, 6):
    i = len(dash_vertices)
    dash_vertices.extend((x, y, .027) for x, y in (
        (start, dash_y - .075), (start + 3, dash_y - .075),
        (start + 3, dash_y + .075), (start, dash_y + .075),
    ))
    dash_faces.append((i, i + 1, i + 2, i + 3))
dashes = bpy.data.meshes.new("Pit travel-lane dashes")
dashes.from_pydata(dash_vertices, [], dash_faces)
dashes.materials.append(seam_material)
dash_object = bpy.data.objects.new(dashes.name, dashes)
scene.collection.objects.link(dash_object)
layout_additions.append(dash_object)


def marker(name, point, z=.009, facing=None):
    result = bpy.data.objects.new("Riverside " + name, None)
    scene.collection.objects.link(result)
    result.location = (*point, z)
    if facing is not None:
        result.rotation_euler.z = atan2(-facing.x, facing.y)
    return result


return_routes = []
for gate, (label, center, outbound, left) in enumerate(access_sites, 2):
    start = center - outbound * 19.7
    # Tow trucks nose out. The slot remains behind the wall as it leaves the pad.
    bay = bpy.data.objects[f"Riverside tow bay {gate:02d}"]
    bay.location = (*start, .014)
    bay.rotation_euler.z = atan2(-outbound.x, outbound.y)
    for index, along in enumerate((-19.7, -12, -5, 2, 7), 1):
        marker(f"response gate {gate} outbound {index:02d}", center + along * outbound)

    # Return through the existing west service opening, then approach the
    # staging pad from its infield side so the truck remains facing out.
    if gate == 2:
        yard = [(-74, -11), (-74, 44), (-66, 59), (70, 59), (87, 46), (102, 48)]
    else:
        yard = [(-74, -11), (-74, 45), (-69, 52)]
    last = Vector(yard[-1])
    ingress = (last - Vector(yard[-2])).normalized()
    join = cubic(last, last + 6 * ingress, start - 7 * outbound, start)
    join_road = add_paved_area(
        label + " parking pad connection",
        [*ribbon_outline(join, 6.8)], pavement.data.materials[0], .012,
    )
    access_pavement.append(join_road)
    return_path = rounded_path(yard, 10) + join[1:]
    return_routes.append((label, return_path))
    for index, point in enumerate(return_path, 1):
        marker(f"response gate {gate} return {index:02d}", point)

# Collect the actual paved footprint before fitting lamp bases and fan groups.
surface_objects = [
    obj for obj in scene.objects if obj.type == "MESH" and not obj.hide_render and
    (obj == pavement or obj in access_pavement or
     (obj in venue_collection.objects[:] and any(
         slot.material and slot.material.name.endswith(("asphalt", "concrete"))
         for slot in obj.material_slots
     ) and not obj.name.startswith("Riverside grandstand")))
]
surfaces = [pavement_tree(obj) for obj in surface_objects]


def paved(point, margin=0):
    points = [point]
    if margin:
        points.extend(point + Vector((cos(angle * pi / 4), sin(angle * pi / 4))) * margin
                      for angle in range(8))
    return any(tree.ray_cast(Vector((*sample, 4)), down, 6)[0] is not None
               for sample in points for tree in surfaces)


for label, points in return_routes:
    failures = []
    for a, b in zip(points, points[1:]):
        if (b - a).length < .001:
            continue
        normal = Vector((a.y - b.y, b.x - a.x)).normalized()
        samples = max(1, ceil((b - a).length / .5))
        for index in range(samples + 1):
            center = a.lerp(b, index / samples)
            if any(not paved(center + offset * normal) for offset in (-1.25, 0, 1.25)):
                failures.append(tuple(round(v, 2) for v in center))
    assert not failures, (label, len(failures), failures[:10])


mast = bpy.data.objects["Riverside service mast structures"]
for i in range(8):
    fixture = bpy.data.objects[f"Riverside street lamp {i + 1:02d}"]
    origin = fixture.location.xy.copy()
    if not paved(origin, .45):
        continue
    for step in range(1, 41):
        radius = step * .35
        sites = [origin + radius * Vector((cos(a * pi / 8), sin(a * pi / 8))) for a in range(16)]
        site = next((p for p in sites if not paved(p, .45)), None)
        if site is not None:
            break
    else:
        raise RuntimeError(f"No clearance beside the road for {fixture.name}")
    dx, dy = site - origin
    fixture.location.xy = site
    for vertex in mast.data.vertices[i * 8:(i + 1) * 8]:
        vertex.co.x += dx
        vertex.co.y += dy
    print(f"{fixture.name} moved {radius:.2f} m clear of pavement")

assert len(mast.data.vertices) == 64
assert all(not paved(bpy.data.objects[f"Riverside street lamp {i + 1:02d}"].location.xy, .45)
           for i in range(8))

# Sample each unbroken wall stretch by distance so the lead row has regular
# spacing through the turns. Keep the gaps at road openings and wall ends.
wall_distances = [0.]
for a, b in zip(stations, stations[1:]):
    wall_distances.append(wall_distances[-1] + (b - a).length)
wall_caps = sorted([0, len(stations) - 1, *(index for index, _ in cut_caps)])
crowd_random = Random(37)
row_counts = [0, 0]
front_gaps = []
for first, last in zip(wall_caps[::2], wall_caps[1::2]):
    low, high = wall_distances[first] + 4.5, wall_distances[last] - 4.5
    positions = []
    for row, (spacing, depth) in enumerate(((1.06, .86), (1.75, 1.69))):
        distance = low + row * .46
        while distance <= high:
            index = bisect_right(wall_distances, distance) - 1
            a, b = stations[index], stations[index + 1]
            t = (distance - wall_distances[index]) / (wall_distances[index + 1] - wall_distances[index])
            heading = (b - a).normalized()
            inward = Vector((-heading.y, heading.x))
            point = a.lerp(b, t) + inward * (depth + crowd_random.uniform(-.08, .08))
            if not paved(point, .35):
                row_counts[row] += 1
                marker(f"standing fan wall row {row + 1}-{row_counts[row]:03d}", point, .006)
                if row == 0:
                    positions.append(distance)
            distance += spacing + crowd_random.uniform(-.10, .10)
    assert positions, (first, last)
    front_gaps.extend(b - a for a, b in zip(positions, positions[1:]))
assert max(front_gaps) < 1.2, (row_counts, max(front_gaps))
print(f"Placed {sum(row_counts)} wall spectators, including {row_counts[0]} in the lead row. "
      f"Maximum lead-row gap within protected stretches: {max(front_gaps):.2f} m.")


def export_model(path, objects):
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, object_types={"MESH", "EMPTY"},
                             axis_forward="-Z", axis_up="Y", use_triangles=True,
                             add_leaf_bones=False, bake_anim=False)


for retired in retired_venue_objects:
    bpy.data.objects.remove(retired, do_unlink=True)
for obj in list(scene.objects):
    if obj.name not in original_names and obj not in layout_additions:
        scene.collection.objects.unlink(obj)
        venue_collection.objects.link(obj)

for obj in venue_collection.objects:
    if obj.type != "MESH" or obj.data.uv_layers or not any(
        slot.material and slot.material.name.endswith(("asphalt", "concrete")) for slot in obj.material_slots
    ):
        continue
    uv = obj.data.uv_layers.new(name="Surface")
    for loop in obj.data.loops:
        p = obj.matrix_world @ obj.data.vertices[loop.vertex_index].co
        uv.data[loop.index].uv = (p.x / 16, p.y / 16)

layout_objects = [obj for obj in scene.objects
                  if obj not in venue_collection.objects[:] and obj.name != "Preview terrain"]
export_model(output / "RiversideOvalModel.fbx", layout_objects)
export_model(output / "RiversideVenue.fbx", venue_collection.objects)
bpy.ops.wm.save_as_mainfile(filepath=str(output / "RiversideVenue.blend"))
for obj in scene.objects:
    if obj.name == "Preferred line review" or obj.name.startswith("Riverside grandstand bench "):
        obj.hide_render = True

camera=bpy.data.objects.new("Infield overhead",bpy.data.cameras.new("Infield overhead"))
scene.collection.objects.link(camera)
camera.location=(0,0,400)
camera.rotation_euler=(0,0,0)
camera.data.type="ORTHO"
camera.data.ortho_scale=340
camera.data.clip_end=1000
scene.camera=camera
scene.render.engine="BLENDER_WORKBENCH"
scene.render.resolution_x=1840
scene.render.resolution_y=1180
scene.render.resolution_percentage=100
shading=scene.display.shading
shading.light="STUDIO"
shading.color_type="MATERIAL"
shading.show_backface_culling=True
shading.show_cavity=True
scene.render.filepath=str(output/"Riverside revised overhead.png")
bpy.ops.render.render(write_still=True)
for obj in list(venue_collection.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
bpy.data.collections.remove(venue_collection)
bpy.data.objects["Preferred line review"].hide_render = False
bpy.ops.wm.save_as_mainfile(filepath=str(output / "RiversideOval.blend"))
