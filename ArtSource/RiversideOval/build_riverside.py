"""Bake the fictionally located Riverside Oval model from the legacy game layout."""
from pathlib import Path
import json
import math
import sys

import bpy
import numpy as np
from mathutils import Vector

legacy_path, destination = map(Path, sys.argv[sys.argv.index("--") + 1:])
destination = destination.resolve()
legacy = json.loads(legacy_path.read_text(encoding="utf-8-sig"))
destination.mkdir(exist_ok=True, parents=True)
lap = legacy["lengthMiles"] * 1609.344
half_lap = lap / 2
straight = legacy["layoutPoints"][8]["x"] - legacy["layoutPoints"][0]["x"]
turn = half_lap - straight
transition = 24.0
bank_transition_length = 80.0
bank_entry_start = straight - 8.0
bank_exit_start = half_lap - bank_transition_length
width = float(legacy["widthMeters"])
apron = 3.6576
half_width = width / 2
pit = legacy["pitRoad"]
count = 192


def quintic(t):
    t = np.clip(t, 0, 1)
    return t**3 * (10 + t * (-15 + 6 * t))


def integral_rise(t):
    return 2.5*t**4 - 3*t**5 + t**6


def corner_heading(s):
    if s < transition:
        area = transition * integral_rise(s / transition)
    elif s > turn - transition:
        area = turn - transition - transition * integral_rise((turn - s) / transition)
    else:
        area = s - transition / 2
    return math.pi * area / (turn - transition)


def cumulative(points, closed=False):
    loop = np.vstack((points, points[0])) if closed else points
    return np.r_[0, np.cumsum(np.linalg.norm(np.diff(loop, axis=0), axis=1))]


def catmull(points, samples, closed):
    if closed:
        extended = np.vstack((points[-1], points, points[0], points[1]))
    else:
        extended = np.vstack((2 * points[0] - points[1], points, 2 * points[-1] - points[-2]))
    curve = []
    for i in range(len(points) if closed else len(points) - 1):
        a,b,c,d = extended[i:i+4]
        for j in range(samples):
            t = j / samples
            curve.append(.5 * (2*b + (c-a)*t + (2*a-5*b+4*c-d)*t*t + (-a+3*b-3*c+d)*t**3))
    if not closed:
        curve.append(points[-1])
    return np.array(curve)


stations = np.linspace(0, half_lap, 4201)
midpoints = (stations[1:] + stations[:-1]) / 2
angle = np.array([corner_heading(s-straight) if s > straight else 0 for s in midpoints])
half = np.vstack((np.zeros(2), np.cumsum(np.column_stack((np.cos(angle), np.sin(angle))) * np.diff(stations)[:,None], axis=0)))
origin = half[-1] * .5
half[:,0] -= origin[0]
half[:,1] -= origin[1]
control_points = []
for s in np.arange(count) * lap / count:
    point = np.array([np.interp(s % half_lap, stations, half[:,i]) for i in range(2)])
    control_points.append(point if s < half_lap else -point)
control_points = np.array(control_points)
samples = catmull(control_points, 24, True)
distances = cumulative(samples, True)
scale = lap / distances[-1]
distances *= scale
tangents = np.roll(samples,-1,axis=0) - np.roll(samples,1,axis=0)
tangents /= np.linalg.norm(tangents,axis=1)[:,None]
samples = np.vstack((samples,samples[0]))
tangents = np.vstack((tangents,tangents[0]))


def bank(station):
    s = station % half_lap
    rise = quintic((s - bank_entry_start) / bank_transition_length)
    fall = quintic((s - bank_exit_start) / bank_transition_length)
    return 5 + 15 * (rise - fall)


def section(station, lane, lift=0):
    s = station % lap
    center = np.array([np.interp(s, distances, samples[:,i]) for i in range(2)])
    forward = np.array([np.interp(s, distances, tangents[:,i]) for i in range(2)])
    forward /= np.linalg.norm(forward)
    outside = np.array((forward[1], -forward[0]))
    radians = math.radians(bank(s))
    race_lane = max(-half_width, lane)
    horizontal = (math.cos(radians) * race_lane + lane - race_lane) / scale
    x,z = center + outside * horizontal
    return x,z,(race_lane+half_width) * math.sin(radians) + lift


def line_curvature(points, step):
    a = points - np.roll(points,step,axis=0)
    b = np.roll(points,-step,axis=0) - points
    cross = a[:,0]*b[:,1]-a[:,1]*b[:,0]
    return np.arctan2(cross, (a*b).sum(axis=1)) / np.linalg.norm(a+b,axis=1) * 2


line_stations = np.arange(1600) * lap / 1600
line = None
for lead in (30, 24, 18, 12):
    for easing in (120, 112, 104, 96, 88):
        local = line_stations % half_lap
        onset = (local - (straight-lead)) % half_lap
        curved = quintic(onset/easing) * quintic((turn+2*lead-onset)/easing)
        offsets = 3.42 - 6.96*curved
        shape = np.array([section(s,l)[:2] for s,l in zip(line_stations,offsets)])
        metrics = {str(k): float(line_curvature(shape,k).min()) for k in (4,12)}
        if min(metrics.values()) >= -1e-7:
            line = offsets
            break
    if line is not None:
        break
if line is None:
    raise ValueError(f"Could not fit a left-only line: {metrics}")


def xy(point):
    return dict(x=round(float(point[0]),8),z=round(float(point[1]),8))


pit_z = float(np.median([p["z"] for p in pit["points"]])) + (85.230927 + half[0,1])
lim = 67.8
road = np.array(((-lim,pit_z), (lim,pit_z)))
lead_station = lap - 59
start = np.array(section(lead_station, -6.2)[:2])
start_tangent = np.array(section(lead_station+0.2, -6.2)[:2]) - start
start_tangent /= np.linalg.norm(start_tangent)
p0,p3 = start, road[0]
p1,p2 = p0 + 23*start_tangent, p3 - (21,0)
pit_entry = np.array([(1-t)**3*p0 + 3*(1-t)**2*t*p1+3*(1-t)*t*t*p2+t**3*p3 for t in np.linspace(0,1,25)])
pit_exit = pit_entry[::-1] * (-1,1)
new = dict(legacy)
new.update(id=37, name="Riverside Oval",
           layoutPoints=[dict(xy(p),banking=round(float(bank(s)),5),apronWidthMeters=apron)
                         for p,s in zip(control_points,np.arange(count)*lap/count)],
           preferredLineLaneMetres=[round(float(value),8) for value in line])
new["bankingTransitions"] = [
    dict(start=(s+offset)/lap,end=(e+offset)/lap,fromDegrees=a,toDegrees=b)
    for offset in (0,half_lap)
    for s,e,a,b in ((bank_entry_start,bank_entry_start+bank_transition_length,5,20),
                    (bank_exit_start,half_lap,20,5))
]
new["pitRoad"] = dict(pit, points=[xy(p) for p in road], entrance=[xy(p) for p in pit_entry],
                      exit=[xy(p) for p in pit_exit],
                      stalls=[xy((p["x"],pit_z+2.8)) for p in pit["stalls"]])
(destination/"37.json").write_text(json.dumps(new,indent=2)+"\n", encoding="utf-8")

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.unit_settings.system = "METRIC"
scene["Source"] = "Fictional Riverside Oval, Stock Car Manager catalog ID 1"
scene["Qualifying reference"] = "17.734 s at 101.499944 mph (estimated from New Smyrna)"
scene["Direction"] = "Counterclockwise in the authored plan"
scene["Stages"] = "Driving geometry candidate; verify shared layout preflight before scenery"


def material(name, rgb):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*rgb,1)
    mat.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value = (*rgb,1)
    return mat


asphalt = material("Riverside Asphalt",(.105,.112,.12))
pit_asphalt = material("Riverside Pit Asphalt",(.14,.147,.15))
paint = material("Riverside White Paint",(.9,.90,.83))
yellow = material("Riverside Yellow Paint",(.96,.68,.085))
black = material("Riverside Black Checker",(.017,.02,.024))
concrete = material("Riverside Wall Concrete",(.68,.66,.60))
ground = material("Riverside Turf",(.20,.30,.13))


def mesh(name, verts, faces, mat, pavement=False):
    if pavement:
        for a,b,c in faces:
            normal = np.cross(np.asarray(verts[b])-verts[a],np.asarray(verts[c])-verts[a])
            if normal[2] <= 1e-9:
                raise ValueError(f"{name} has inverted or collapsed pavement {a,b,c}.")
    data=bpy.data.meshes.new(name)
    data.from_pydata(verts,[],faces)
    data.update()
    obj=bpy.data.objects.new(name,data)
    scene.collection.objects.link(obj)
    if mat:
        data.materials.append(mat)
        if mat.name.lower().endswith(("asphalt","concrete")):
            uv=data.uv_layers.new(name="Surface")
            for polygon in data.polygons:
                vertical=abs(polygon.normal.z)<.5
                for i in polygon.loop_indices:
                    v=verts[data.loops[i].vertex_index]
                    x,y,z=v
                    if vertical:
                        along=y if abs(polygon.normal.x)>abs(polygon.normal.y) else x
                        uv.data[i].uv=(along/6,z/6)
                    else:
                        uv.data[i].uv=(x/16,y/16)
    return obj


def ribbon(name, stations, offsets, mat, lift=0, closed=True):
    verts=[section(s,lane,lift) for s in stations for lane in offsets]
    stride=len(offsets)
    faces=[]
    for i in range(len(stations) if closed else len(stations)-1):
        for j in range(stride-1):
            a=i*stride+j
            b=((i+1)%len(stations))*stride+j
            faces.extend(((a,a+1,b),(a+1,b+1,b)))
    return mesh(name,verts,faces,mat,pavement=True)


dense = np.arange(2048)*lap/2048
ribbon("Racing surface",dense,np.linspace(-half_width,half_width,13),asphalt)
ribbon("Apron asphalt",dense,[-half_width-apron,-half_width],asphalt)
ribbon("Inside white stripe",dense,[-4.47,-4.36],paint,.012)
ribbon("Outside white stripe",dense,[4.36,4.47],paint,.012)


def pit_mesh(name, pts, mode, mat):
    center=catmull(pts,16,False)
    d=cumulative(center)
    tang=np.vstack((center[1]-center[0],center[2:]-center[:-2],center[-1]-center[-2]))
    tang/=np.linalg.norm(tang,axis=1)[:,None]
    if mode=="entry":
        tang[-1]=(1,0)
    elif mode=="exit":
        tang[0]=(1,0)
    else:
        center[0,0]-=.025
        center[-1,0]+=.025
    side=np.column_stack((-tang[:,1],tang[:,0]))
    fan = quintic(d/d[-1]) if mode=="entry" else quintic(1-d/d[-1]) if mode=="exit" else np.ones(len(d))
    half_pavement=0.9+3.1*fan
    verts=[]
    for p,v,w,f in zip(center,side,half_pavement,fan):
        for sign in (-1,1):
            x,y=p+v*w*sign/scale
            verts.append((x,y,.02*f))
    faces=[]
    for a in range(0,len(verts)-2,2):
        faces.extend(((a,a+2,a+1),(a+1,a+2,a+3)))
    mesh(name,verts,faces,mat,pavement=True)


pit_mesh("Pit entrance asphalt",pit_entry,"entry",asphalt)
pit_mesh("Pit road asphalt",road,"road",asphalt)
pit_mesh("Pit exit asphalt",pit_exit,"exit",asphalt)


def rectangle(name,x,y,w,h,z,mat):
    verts=[(x-w/2,y-h/2,z),(x+w/2,y-h/2,z),(x+w/2,y+h/2,z),(x-w/2,y+h/2,z)]
    return mesh(name,verts,[(0,1,2),(0,2,3)],mat,pavement=True)


def track_wall(name, stations, low, high, height, closed):
    vert=[]
    for s in stations:
        for side in (low,high):
            p=section(s,side)
            vert.extend((p,(p[0],p[1],p[2]+height)))
    faces=[]
    for i in range(len(stations) if closed else len(stations)-1):
        a=4*i
        b=4*((i+1)%len(stations))
        for j,k in ((0,1),(1,3),(3,2),(2,0)):
            faces.append((a+j,b+j,b+k,a+k))
    if not closed:
        faces.extend(((0,1,3,2),tuple(len(vert)-4+i for i in (2,3,1,0))))
    return mesh(name,vert,[tuple(reversed(face)) for face in faces],concrete)


track_wall("Outside continuous concrete wall",dense,4.55,5.0,1.12,True)
# The inside barrier follows the non-pit frontage. Separate caps leave broad
# access at the ends while keeping the paved frontstretch connectors clear.
track_wall("Inside apron wall backstretch and turns",np.linspace(straight+75,lap-78,840),
           -10.2,-9.75,.95,False)


fence_steel = material("Riverside Fence Steel",(.24,.25,.25))


def catch_fence(name, stations, base, wall_height, height, closed):
    vertices=[]
    faces=[]
    for s in stations:
        x,y,z=section(s,base,wall_height)
        post=len(vertices)
        for q in ((-.045,-.045),(.045,-.045),(.045,.045),(-.045,.045)):
            vertices.extend(((x+q[0],y+q[1],z),(x+q[0],y+q[1],z+height)))
        for j in range(4):
            a=post+2*j
            b=post+2*((j+1)%4)
            faces.append((a,b,b+1,a+1))
    for fraction in (.1,.3,.5,.7,.9,1.):
        start=len(vertices)
        for s in stations:
            x,y,z=section(s,base,wall_height)
            vertices.extend(((x,y,z+height*fraction-.009),(x,y,z+height*fraction+.009)))
        for i in range(len(stations) if closed else len(stations)-1):
            a=start+2*i
            b=start+2*((i+1)%len(stations))
            faces.extend(((a,b,b+1,a+1),(a,a+1,b+1,b)))
    mesh(name,vertices,faces,fence_steel)


catch_fence("Catch fence outside",np.arange(268)*lap/268,4.82,1.12,3.08,True)
catch_fence("Catch fence inside retaining",np.linspace(straight+75,lap-78,175),-9.98,.95,2.65,False)


def box(name,dimensions,location,mat):
    bpy.ops.mesh.primitive_cube_add(size=1,location=location)
    obj=bpy.context.object
    obj.name=name
    obj.dimensions=dimensions
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    obj.data.materials.append(mat)
    return obj


box("Pit continuous stall-side wall",(124,.38,.88),(0,pit_z+4.25,.44),concrete)
box("Pit track divider",(122,.38,.88),(0,pit_z-5.15,.44),concrete)
for i,stall in enumerate(new["pitRoad"]["stalls"],1):
    x,y=stall["x"],stall["z"]
    for suffix,di,dj,w,h in (("entry",-2.85,0,.11,2.35),("exit",2.85,0,.11,2.35),("back",0,1.17,5.7,.11),("front",0,-1.17,5.7,.11)):
        rectangle(f"Pit stall {i:02d} {suffix}",x+di,y+dj,w,h,.032,paint)
for label,fraction in (("start",pit["speedLimitStart"]),("end",pit["speedLimitEnd"])):
    rectangle("Pit speed-limit "+label,-lim+2*lim*fraction,pit_z,.35,8,.032,yellow)
finish=new["raceMarkers"]["startFinish"]*lap
for r in range(2):
    for c in range(18):
        ribbon(f"Start finish checker {r:02d}-{c:02d}",[finish-.21+r*.21,finish+r*.21],
               [-4.5+c*.5,-4.5+(c+1)*.5],paint if (r+c)%2==0 else black,.016,False)
for label,key in (("Start","restartZoneStart"),("End","restartZoneEnd")):
    s=new["raceMarkers"][key]*lap
    ribbon("Restart zone "+label,[s-.15,s+.15],[2.12,4.24],yellow,.018,False)
orientation=bpy.data.objects.new("Riverside import orientation",None)
orientation.location=(32,21,0)
scene.collection.objects.link(orientation)
rectangle("Preview terrain",0,0,440,330,-.095,ground)

# A separate review object carries the proposed path and is excluded from FBX.
curve=bpy.data.curves.new("Preferred line review", "CURVE")
curve.dimensions="3D"
curve.bevel_depth=.095
spline=curve.splines.new("POLY")
spline.points.add(len(line)-1)
for point,s,lane in zip(spline.points,line_stations,line):
    point.co=(*section(s,lane,.025),1)
spline.use_cyclic_u=True
line_obj=bpy.data.objects.new("Preferred line review",curve)
line_obj.data.materials.append(material("Preferred Line Preview",(.91,.04,.56)))
scene.collection.objects.link(line_obj)

bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(destination/"RiversideOval.blend"))
bpy.ops.object.select_all(action="DESELECT")
for obj in scene.objects:
    if obj.type in {"MESH","EMPTY"} and obj.name != "Preview terrain":
        obj.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(destination/"RiversideOval.fbx"),use_selection=True,
                         object_types={"MESH","EMPTY"},axis_forward="-Z",axis_up="Y",
                         use_triangles=True,add_leaf_bones=False,bake_anim=False)

def render(name, location, target, camera_scale):
    camera_data=bpy.data.cameras.new(name)
    camera=bpy.data.objects.new(name,camera_data)
    scene.collection.objects.link(camera)
    camera.location=location
    camera.rotation_euler=(Vector(target)-camera.location).to_track_quat("-Z","Y").to_euler()
    camera_data.type="ORTHO"
    camera_data.ortho_scale=camera_scale
    camera_data.clip_end=1200
    scene.camera=camera
    scene.render.engine="BLENDER_WORKBENCH"
    scene.render.resolution_x=1440
    scene.render.resolution_y=900
    scene.display.shading.light="STUDIO"
    scene.display.shading.color_type="MATERIAL"
    scene.display.shading.show_cavity=True
    scene.display.shading.show_backface_culling=True
    scene.render.filepath=str(destination/(name+".png"))
    bpy.ops.render.render(write_still=True)


render("Riverside plan",(0,0,420),(0,0,0),350)
render("Riverside oblique",(200,-265,210),(0,0,0),345)
(destination/"layout-metrics.json").write_text(json.dumps(dict(lapMeters=lap,catalogScale=scale,
    straightMeters=straight,apronMeters=apron,bankingDegrees=[5,20],minimumSignedCurvature=metrics,
    bankTransitionLengthMeters=bank_transition_length,
    leftTireApexClearanceMeters=float(half_width-.9+min(line)),rightTireWallClearanceMeters=float(half_width-.9-max(line)),
    lineLeadMeters=lead,lineBlendMeters=easing),indent=2)+"\n",encoding="utf-8")

# These are offline replicas of the TrackLayout and TrackPitSpline probe inputs.
# The shared Unity preflight creates its own sample report independently.
probe_samples = []

def point_dict(v):
    return dict(x=float(v[0]), y=float(v[2]), z=float(v[1]))

def probe(kind, station, position, height=1.6, tolerance=.055, clearance=False):
    x,y,z = position
    probe_samples.append(dict(feature=kind, station=station, point=point_dict((x,y,z+height)),
        rayDirection=dict(x=0,y=-1,z=0), rayLength=1.65 if clearance else 3.2,
        expectedDistance=height, tolerance=tolerance))

for s in np.arange(math.ceil(lap))*lap/math.ceil(lap):
    for lane in (-4.23,0,4.23):
        probe("race", float(s), section(s,lane))
    for fraction in (.15,1,1.8):
        probe("apron", float(s), section(s,-half_width-apron*.5*fraction))
    for lane in (-4.14,-2.7,-1.35,0,1.35,2.7,4.14,-half_width-apron*.5):
        probe("wall-clearance", float(s), section(s,lane), height=1.8, clearance=True)

for segment, route in enumerate((pit_entry,road,pit_exit)):
    points=catmull(route,16,False)
    arc=cumulative(points)
    for t in np.linspace(0,1,max(61,math.ceil(arc[-1])+1)):
        def pit_xy(f):
            return np.array([np.interp(np.clip(f,0,1)*arc[-1],arc,points[:,dim]) for dim in range(2)])
        center=pit_xy(t)
        f=pit_xy(t+.002)-pit_xy(t-.002)
        f/=np.linalg.norm(f)
        across=np.array((-f[1],f[0]))
        game_fan= (t*t*(3-2*t)) if segment==0 else ((1-t)**2*(1+2*t)) if segment==2 else 1
        for kind, test in (("paved",(-3,-1.5,0,1.5,3)),("wall-clearance",(-1.08,0,1.08))):
            for lane in test:
                x,y=center+across*lane*game_fan
                clearance=kind=="wall-clearance"
                probe(kind, float(segment+t), (x,y,.02*game_fan), height=1.8 if clearance else 1.6,clearance=clearance)

for lane in (-3.6,0,3.6):
    probe("start-finish",finish,section(finish,lane),tolerance=.1)
for feature,key in (("restart-start","restartZoneStart"),("restart-end","restartZoneEnd")):
    station=new["raceMarkers"][key]*lap
    probe(feature,station,section(station,3.15),tolerance=.1)
(destination/"offline-probes.json").write_text(json.dumps(dict(track=new["name"],lapMeters=lap,
  samples=probe_samples)),encoding="utf-8")
