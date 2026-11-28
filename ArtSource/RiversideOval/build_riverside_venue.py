"""Supplement Riverside's preflighted layout with venue geometry and runtime markers."""
from pathlib import Path
import json
import math
import random
import sys
import bpy
from mathutils import Vector

src, catalog_file, out = map(lambda p: Path(p).resolve(),sys.argv[sys.argv.index("--")+1:])
track=json.loads(catalog_file.read_text(encoding="utf-8"))
bpy.ops.wm.open_mainfile(filepath=str(src),load_ui=False,use_scripts=False)
bpy.context.preferences.filepaths.save_version=0
scene=bpy.context.scene
venue=bpy.data.collections.new("Riverside venue")
scene.collection.children.link(venue)
colors={}
groups={}
randomizer=random.Random(37)

def material(name,color):
    if name not in colors:
        colors[name]=bpy.data.materials.new(name)
        colors[name].diffuse_color=(*color,1)
        colors[name].node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value=(*color,1)
    return colors[name]

paving=material("Riverside service-road asphalt",(.115,.122,.128))
concrete=material("Riverside concourse concrete",(.45,.44,.40))
steel=material("Riverside galvanized framing",(.27,.29,.30))
navy=material("Riverside grandstand blue",(.044,.15,.25))
light=material("Riverside light lens",(.81,.84,.88))
paint=material("Riverside parking stripe",(.76,.75,.67))
grass=material("Riverside camping turf",(.21,.29,.14))
glass=material("Riverside vehicle glazing",(.06,.085,.11))
tire=material("Riverside tire rubber",(.031,.032,.034))
white=material("Riverside motorhome white",(.81,.79,.73))
teal=material("Riverside camper teal",(.11,.33,.33))

def mesh(name,vertices,faces,mats,indices=None):
    data=bpy.data.meshes.new(name)
    data.from_pydata(vertices,[],faces)
    data.update()
    obj=bpy.data.objects.new(name,data)
    venue.objects.link(obj)
    for mat in mats:
        data.materials.append(mat)
    if any(mat.name.lower().endswith(("asphalt","concrete")) for mat in mats):
        uv=data.uv_layers.new(name="Surface")
        for i,loop in enumerate(data.loops):
            x,y,_=vertices[loop.vertex_index]
            uv.data[i].uv=(x/16,y/16)
    if indices:
        for polygon,index in zip(data.polygons,indices):
            polygon.material_index=index
    return obj

def cuboid(name,center,size,mat,yaw=0,independent=False):
    # Build collections as consolidated meshes while leaving fixture lenses and bench markers distinct.
    x,y,z=center
    dx,dy,dz=(v/2 for v in size)
    c,s=math.cos(yaw),math.sin(yaw)
    verts=[(x+c*a-s*b,y+s*a+c*b,z+d) for d in (-dz,dz)
           for a,b in ((-dx,-dy),(dx,-dy),(dx,dy),(-dx,dy))]
    faces=[(3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)]
    if independent:
        obj=mesh(name,[(a-x,b-y,c-z) for a,b,c in verts],faces,[mat])
        obj.location=center
        return obj
    v,f,slots,indices=groups.setdefault(name,([],[],[],[]))
    base=len(v)
    v.extend(verts)
    f.extend(tuple(base+i for i in face) for face in faces)
    if mat not in slots:
        slots.append(mat)
    indices.extend((slots.index(mat),)*6)

def marker(name,p,yaw=0):
    obj=bpy.data.objects.new("Riverside "+name,None)
    venue.objects.link(obj)
    obj.location=p
    obj.rotation_euler.z=yaw

def pad(name,x0,x1,y0,y1,mat=paving,z=.005):
    mesh("Riverside "+name,[(x0,y0,z),(x1,y0,z),(x1,y1,z),(x0,y1,z)],[(0,1,2,3)],[mat])

def path(name,points,width,mat=paving):
    vertices=[]
    for i,p in enumerate(points):
        a=Vector(points[max(i-1,0)])
        b=Vector(points[min(i+1,len(points)-1)])
        axis=(b-a).normalized()
        across=Vector((-axis.y,axis.x,0))*width*.5
        vertices.extend(tuple(Vector(p)+across*sign) for sign in (-1,1))
    faces=[(k,k+2,k+3,k+1) for k in range(0,len(vertices)-2,2)]
    for face in faces:
        a,b,c=(Vector(vertices[i]) for i in face[:3])
        assert (b-a).cross(c-a).z>0,(name,face)
    mesh("Riverside "+name,vertices,faces,[mat])

pit=track["pitRoad"]
pz=pit["points"][0]["z"]
inside_walk=pz+15.4
pad("pit work concrete",-62,62,pz+4.45,inside_walk,concrete)
pad("protected pit walkway",-62,62,inside_walk,inside_walk+3.048,concrete)
pad("pit support strip",-62,62,inside_walk+3.048,inside_walk+7,concrete)
for i,x in enumerate((-53,-39,-25,-11,11,25,39,53),1):
    for j in range(3):
        marker(f"standing fan walkway {i}-{j}",(x+j*.65,inside_walk+3.75,.006))
    cuboid("Riverside pit amenities",(x+4,inside_walk+4.65,.54),(.50,.50,1.08),navy)
    if i%2==1:
        cuboid("Riverside pit amenities",(x-3,inside_walk+5.3,1.12),(1.15,1.3,2.24),teal)
    else:
        cuboid("Riverside concession stands",(x-3,inside_walk+5.35,1.18),(2.5,1.6,2.36),white)
        cuboid("Riverside concession stands",(x-3,inside_walk+5.35,2.43),(2.9,1.95,.24),navy)
for i,(a,b) in enumerate(((-55,-24),(-21,21),(24,55)),1):
    marker(f"pedestrian walk pit {i} start",(a,inside_walk+1.52,.006))
    marker(f"pedestrian walk pit {i} end",(b,inside_walk+1.52,.006))

# The front and back stands sit on the straight, leave a clear flag-stand
# opening at the line, and include concrete access outside the wall.
rail_y=abs(track["layoutPoints"][0]["z"])+5.02
for sign,stretch in ((-1,"frontstretch"),(1,"backstretch")):
    outer=lambda offset: sign*(rail_y+offset)
    a,b=sorted((outer(0),outer(9)))
    pad(stretch+" concrete frontage",-72,72,a,b,concrete,.012)
    for station in (-60,-36,-12,12,36,60):
        block=f"Riverside grandstand {stretch} {station:+03d}"
        for row in range(9):
            depth=7.8+row*.82
            top=.33+row*.41
            cuboid(block,(station,outer(depth),top/2),(20.6,.82,top),concrete if row%3==0 else navy)
            for n,offset in enumerate((-5.28,5.28)):
                cuboid(f"Riverside grandstand bench {stretch}-{station:+03d}-{row:02d}-{n}",
                       (station+offset,outer(depth),top+.021),(9.55,.24,.024),navy,independent=True)
        for end in (-1,0,1):
            for row in range(9):
                depth=7.8+row*.82
                top=.33+row*.41
                cuboid(block,(station+end*10.1,outer(depth),top+.014),(.84,.80,.026),concrete)
        cuboid(block,(station,outer(14.85),3.43),(21.0,.13,.14),steel)
    a,b=sorted((outer(15.4),outer(20)))
    pad(stretch+" spectator concourse",-137,137,a,b,concrete,.006)
    for x in (-117,-85,85,117):
        a,b=sorted((outer(20),outer(35)))
        pad(stretch+f" RV hardstand {x}",x-14,x+14,a,b,concrete,.008)
        for j in range(5):
            cx=x-10+j*5
            cy=outer(25)
            cuboid("Riverside exterior motorhomes",(cx,cy,1.42),(2.65,8.8,2.76),white)
            cuboid("Riverside exterior motorhome windows",(cx,cy-sign*4.425,1.85),(2.36,.044,.71),glass)
            cuboid("Riverside exterior motorhomes",(cx,cy,2.84),(2.10,2.5,.19),teal if j%2 else white)

# Physical lanes are kept independent of the runtime route anchors. Their
# flat ends meet the asphalt apron or the existing crew and stall surfaces.
west=[(-65,pz,.02),(-70,pz+7,.013),(-73,-39,.009),(-74,-20,.006),(-74,47,.006)]
east=[(65,pz,.02),(70,pz+7,.013),(73,-39,.009),(74,-20,.006),(74,47,.006)]
path("west service access",west,8)
path("east service access",east,8)
pad("garage south motor court",-73,73,-39,-30)
pad("garage north motor court",-73,73,-15,-3)
pad("garage slab",-50,50,-32,-13,concrete,.01)
pad("infield truck paddock",-58,58,-3,47)
pad("recovery court",-55,55,46,64)
for row,y in enumerate((3,28)):
    for col in range(20):
        x=(col-9.5)*5.35
        marker(f"hauler stall {row*20+col+1:02d}",(x,y,.03))
        cuboid("Riverside paddock bay stripes",(x-2.5,y,.017),(.11,17,.006),paint)
for i in range(20):
    x=(i-9.5)*4.6
    marker(f"recovery approach {i+1:02d}",(x,47,.008))
    marker(f"recovery bay {i+1:02d}",(x,52,.008))
    marker(f"recovery depart {i+1:02d}",(x,62,.008))
    cuboid("Riverside recovery slot paint",(x-2.05,53,.017),(.13,8,.007),paint)

# Put the compact paddock on the east. Separate ordinary cars from the
# responder and recovery lane and point noses toward the parking aisle.
for sign,x in ((-1,-101),(1,101)):
    link=sorted((sign*74,sign*115))
    for y in (-3,16,35):
        pad(f"ordinary parking entry {x} {y}",*link,y+3.5,y+8.5)
        pad(f"ordinary parking {x} {y}",x-15,x+15,y-6,y+5)
        for col in range(10):
            cx=x+(col-4.5)*2.65
            rgb=tuple(randomizer.uniform(.085,.58) for _ in range(3))
            body=material(f"Riverside parking paint {sign} {y} {col}",rgb)
            shape=(col+int(y))%3
            shell_h=(.81,.96,1.04)[shape]
            shell_length=(4.25,4.65,4.55)[shape]
            cabin_length=(2.0,1.55,2.92)[shape]
            cabin_y=(.14,.62,.0)[shape]
            cuboid("Riverside parked cars",(cx,y,.14+shell_h/2),(1.85,shell_length,shell_h),body)
            cuboid("Riverside parked cars",(cx,y+cabin_y,.24+shell_h),
                   (1.54,cabin_length,.42 if shape else .34),glass)
            if shape==1:
                cuboid("Riverside pickup beds",(cx,y-1.48,.17+shell_h),(1.52,1.33,.052),tire)
            for dx in (-.88,.88):
                for dy in (-1.38,1.38):
                    cuboid("Riverside parked tires",(cx+dx,y+dy,.31),(.20,.68,.61),tire)
    pad(f"infield RV access {sign}",*(sorted((sign*111,sign*118))),1,28)
    for row,y in enumerate((5,13,21)):
        x=sign*124
        pad(f"RV service pad {sign} {row}",x-7,x+7,y-2.7,y+2.7,concrete)
        cuboid("Riverside infield motorhomes",(x,y,1.38),(8.8,2.58,2.74),white)
        cuboid("Riverside infield motorhomes",(x-sign*4.425,y,1.85),(.045,2.32,.73),glass)
        cuboid("Riverside infield camp grills",(x+sign*4.8,y+1.7,.66),(.61,.56,.35),steel)
        cuboid("Riverside infield camp grills",(x+sign*4.8,y+1.7,.31),(.08,.08,.63),steel)
        cuboid("Riverside infield golf carts",(x+sign*1.4,y+1.8,.59),(1.7,.84,.53),teal)
        cuboid("Riverside infield golf carts",(x+sign*1.4,y+1.8,1.25),(1.43,.81,.07),white)
        for part in (-.62,.62):
            cuboid("Riverside infield golf carts",(x+sign*1.4+part,y+1.8,.91),(.043,.043,.64),steel)
        marker(f"standing fan infield camp {sign} {row}",(x+sign*4.6,y-1.45,.008))

# Outbound response and recovery transitions meet the open apron near
# the ends of the front straight. Every numbered bay has a straight drop.
first=pit["entrance"][0]
last=pit["exit"][-1]
e=(first["x"],first["z"],.011)
f=(last["x"],last["z"],.011)
response=[(-92,-33,.016),(-99,-38,.016),(-110,-42,.013),e]
recovery=[e,(-108,-33,.008),(-79,-15,.008),(-74,35,.008),(-65,48,.008),(-43,47,.008)]
depart=[(45,62,.008),(64,58,.008),(74,41,.008),(90,-26,.008),f]
for role,points in (("response outbound",response),("recovery entry",recovery),("recovery exit",depart)):
    path(role+" pavement",points,7.0)
    for i,point in enumerate(points,1):
        marker(f"{role} {i:02d}",point)
pad("response staging",-103,-82,-35,-24)
marker("ambulance bay 01",(-92,-30,.02),-math.pi/2)
for i in range(3):
    marker(f"tow bay {i+1:02d}",(-87-5*i,-27,.018),-math.pi/2)

# Use the two road-end openings for the pace bay. The shared pace controller
# inserts the actual pit-route positions at the ends of the marker chains.
bay=(59,-34,.014)
inbound=[(56,pz,.02),(65,pz,.02),(70,pz+9,.013),(69,-41,.012),bay]
outbound=[bay,(68,-32,.012),(80,-40,.011),(90,-52,.01),
          (pit["exit"][9]["x"],pit["exit"][9]["z"],.012)]
pad("protected pace bay",53,68,-37,-30)
path("pace parking pavement",inbound,5.6)
path("pace departure pavement",outbound,5.6)
for role,points in (("return",inbound),("departure",outbound)):
    for i,point in enumerate(points,1):
        marker(f"pace {role} {i:02d}",point)
marker("pace bay",bay)

# Place floodlight fixture lenses separately for the runtime light linker.
for i in range(28):
    p=track["layoutPoints"][i*len(track["layoutPoints"])//28]
    x,y=p["x"],p["z"]
    direction=Vector((x/1.8,y,0)).normalized()
    x+=direction.x*20
    y+=direction.y*20
    cuboid("Riverside mast structures",(x,y,8.05),(.27,.27,16.1),steel)
    cuboid(f"Riverside floodlight {i+1:02d}",(x,y,16.1),(1.34,.52,.42),light,independent=True)
for i,(x,y) in enumerate(((-68,-22),(68,-22),(-64,19),(64,19),(-62,44),(62,44),(-82,-33),(82,-33)),1):
    cuboid("Riverside service mast structures",(x,y,2.45),(.15,.15,4.9),steel)
    cuboid(f"Riverside street lamp {i:02d}",(x,y,4.9),(.70,.28,.20),light,independent=True)
for i,(x,y) in enumerate(((-61,64),(-45,64),(-25,64),(-7,64),(12,64),(30,64),(52,64)),1):
    for row in range(3):
        for j in range(5):
            marker(f"standing fan back wall {i}-{row}-{j}",(x+j*.65+row*.31,y-row*.47,.005))
for i,x in enumerate((-56,-24,8,40),1):
    marker(f"pedestrian walk back {i} start",(x,63.3,.009))
    marker(f"pedestrian walk back {i} end",(x+15,63.3,.009))
marker("Spotter camera",(22,-rail_y-10,11.8))
for i,x in enumerate((-52,-29,-6,18,41),1):
    marker(f"fireworks launch {i:02d}",(x,rail_y+14.3,4.0))
for name,(verts,faces,mats,indices) in groups.items():
    mesh(name,verts,faces,mats,indices)
bpy.ops.object.select_all(action="DESELECT")
for obj in venue.objects:
    obj.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(out/"RiversideVenue.fbx"),use_selection=True,object_types={"MESH","EMPTY"},
                         axis_forward="-Z",axis_up="Y",use_triangles=True,add_leaf_bones=False,bake_anim=False)
bpy.ops.wm.save_as_mainfile(filepath=str(out/"RiversideVenue.blend"))
print(f"Exported {len(venue.objects)} Riverside venue objects and anchors.")
