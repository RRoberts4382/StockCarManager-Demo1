"""Fit a pre-bake Michigan detail plan in the procedural track's native frame."""
import hashlib
import json
import sys
from collections import Counter
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from shapely.geometry import LineString, Point, Polygon, box
from shapely.ops import unary_union

from fit_procedural_layout import arc, catmull, normalized, normals, pixels, world
from revise_pit_and_line import array


ROOT = Path(__file__).resolve().parents[2]
RESEARCH = Path(sys.argv[1])
TRACK = ROOT / "Tracks/50.json"
INFIELD = ROOT / "Assets/Startup/Resources/Startup/MichiganGisInfield.json"
track = json.loads(TRACK.read_text(encoding="utf-8"))
infield = json.loads(INFIELD.read_text(encoding="utf-8"))
pit = track["pitRoad"]
course = catmull(array(track["layoutPoints"]))
stations = arc(np.vstack((course, course[0])))
scale = 3218.688 / stations[-1]
inward = normals(course)
road_half = np.interp(np.arange(len(course))/24, np.arange(len(track["layoutPoints"])+1),
                      [p["widthMeters"]/2 for p in track["layoutPoints"]] + [track["layoutPoints"][0]["widthMeters"]/2])
outer = course - inward * road_half[:,None]/scale
race = Polygon(outer)
pit_center = LineString(np.vstack((array(pit["entrance"]), array(pit["exit"]))))
pit_clear = pit_center.buffer((pit["widthMeters"]/2 + 1.5)/scale)
garage_roads = []
buildings = []
for surface in infield["pavements"]:
    coordinates = array(surface["points"])
    triangles = np.array(surface["triangles"]).reshape(-1,3)
    footprint = unary_union([Polygon(coordinates[t]) for t in triangles])
    if surface["building"]:
        buildings.append(footprint)
    elif not surface["concrete"]:
        garage_roads.append(footprint)
road_footprint = unary_union(garage_roads)
building_footprint = unary_union(buildings)
wall = Polygon(array(infield["wall"])).buffer(0)
footprints = {}
groups = {}
stats = {}
rng = np.random.default_rng(50)
north = np.array([0.,1.])
east = np.array([1.,0.])


def xy(p):
    return {"x": round(float(p[0]),5), "z": round(float(p[1]),5)}


def rectangle(center, forward, width_feet, length_feet):
    side = np.array([-forward[1],forward[0]]) * width_feet*.3048/(2*scale)
    depth = forward * length_feet*.3048/(2*scale)
    return Polygon([center-depth-side, center-depth+side, center+depth+side, center+depth-side])


def place(group, kind, label, center, forward, width, length, *, zone, session="all", metadata=None,
          protect=False, avoid_road=False, reserve=True, allowed=None):
    forward = normalized(forward)
    footprint = rectangle(center,forward,width,length)
    if allowed is not None and not allowed.covers(footprint):
        return
    if protect and not wall.buffer(-.4/scale).covers(footprint):
        return
    if avoid_road and (road_footprint.intersects(footprint) or building_footprint.intersects(footprint)):
        return
    if reserve and any(footprint.intersects(old) for old in footprints.values()):
        return
    record = {"kind": kind,"name": label,"zone": zone,"sessions": session,
              "position": xy(center),"forward": xy(forward),"widthFeet": width,"lengthFeet": length,
              "outline": [xy(p) for p in list(footprint.exterior.coords)[:-1]]}
    if metadata:
        record.update(metadata)
    groups.setdefault(group,[]).append(record)
    if reserve:
        footprints[label] = footprint
    return record


def grid(x0,x1,y0,y1,xstep,ystep):
    return [(x,y) for y in np.arange(y0,y1,ystep) for x in np.arange(x0,x1,xstep)]


def sample(fraction):
    i = min(np.searchsorted(stations,fraction%1*stations[-1]),len(course)-1)
    return course[i], inward[i], outer[i]


def near_outer(group, kind, name, fraction, setback, width, length, **kwargs):
    p, n, edge = sample(fraction)
    return place(group,kind,name,edge-n*setback*.3048/scale,n,width,length,**kwargs)


p0,p1 = array(pit["points"])
along = normalized(p1-p0)
protected = np.array([-along[1],along[0]])
half_pit = pit["widthMeters"]/(2*scale)
stall_points = array(pit["stalls"])
pit_length = np.linalg.norm(p1-p0)
zone = "Pit promenade"
# Markings use saved anchors; generated paint must be draped after the surface bake.
groups["pavementMarkings"] = [
    {"kind":"startFinish","lapFraction":track["raceMarkers"]["startFinish"],"surface":"racing pavement"},
    {"kind":"restartStart","lapFraction":track["raceMarkers"]["restartZoneStart"],"surface":"racing pavement","survey":"provisional"},
    {"kind":"restartEnd","lapFraction":track["raceMarkers"]["restartZoneEnd"],"surface":"racing pavement","survey":"provisional"},
    {"kind":"insideStripe","lapRange":[0,1],"surface":"race-apron seam"},
    {"kind":"laneDashes","lapRange":[0,1],"surface":"racing pavement","review":"Confirm lane divisions against aerial and race footage."},
    {"kind":"pitSpeedStart","fraction":pit["speedLimitStart"],"surface":"pit through lane"},
    {"kind":"pitSpeedEnd","fraction":pit["speedLimitEnd"],"surface":"pit through lane"},
    {"kind":"chooseCone","lapFraction":.975,"surface":"racing pavement","survey":"reserved; confirm timing and side"},
] + [{"kind":"pitStall","slot":i+1,"position":xy(p),"forward":xy(along),"surface":"pit road"}
     for i,p in enumerate(stall_points)]

# Reserve the aerial grandstand frontage before selecting billboard sightlines.
grandstands = []
for low, high, label in [(.925, .999,"Turn 4 frontstretch"),(0,.102,"Frontstretch"),(.106,.151,"Turn 1")]:
    points = []
    rear = []
    for f in np.linspace(low,high,32):
        _, n, edge = sample(f)
        points.append(edge-n*11*.3048/scale)
        rear.append(edge-n*85*.3048/scale)
    frontage = Polygon(np.vstack((points,rear[::-1])))
    grandstands.append(frontage)
    groups.setdefault("grandstands",[]).append({"kind":"standRun","name":label,
        "lapRange":[low,high],"frontage":[xy(p) for p in points],
        "walkwayFeet":8,"sundayOnly":label=="Turn 1",
        "occupancy":{"race":1,"qualifying":.5},"footprint":[xy(p) for p in frontage.exterior.coords]})
stands = unary_union(grandstands)
for n,f in enumerate(np.r_[np.linspace(.22,.36,5), np.linspace(.435,.55,6),np.linspace(.635,.78,6)],1):
    near_outer("billboards","billboard",f"Billboard {n}",float(f),23,30,7,
               zone="Outside wall",allowed=race.buffer(130*.3048/scale).difference(race.buffer(8*.3048/scale)),
               metadata={"artwork":"existing sponsor catalog","panelBottomAboveWallFeet":.5})

# All rows in the hauler yard face their aisle. The retained garage roads and
# structures are exclusion polygons when selecting the existing flat hardstands.
hauler_zone = Polygon(world([(722,389),(796,392),(754,615),(681,591)]))
bank = 0
for x in (728, 751, 773, 797):
    for y in np.arange(391,615,5.4):
        offset = -.19*(y-391)
        if place("vehicles","teamHauler",f"Team bay {bank+1}",world([(x+offset,y)])[0],east,
                 12,76,zone="Team paddock",protect=True,avoid_road=True,allowed=hauler_zone,
                 metadata={"livery":"assigned participant","rearLiftClearanceFeet":12}):
            bank += 1
        if bank == 40:
            break
    if bank == 40:
        break

for kind,region,count,dimensions in [
    ("supportHauler",(735,805,460,560,16,7),5,(12,70)),
    ("parkedCar",(411,472,121,241,10,5),18,(8,18)),
    ("pickup",(1120,1200,185,238,11,7),8,(9,21)),
    ("infieldRV",(700,982,206,342,14,9),30,(19,45)),
    ("southInfieldRV",(594,850,685,817,13,9),26,(19,45)),
    ("exteriorRV",(1108,1220,164,292,14,9),24,(19,45)),
    ("golfCart",(679,740,382,445,8,5),8,(6,10))]:
    placed = 0
    for anchor in grid(*region):
        center = world([anchor])[0]
        exterior = kind in ("exteriorRV","parkedCar","pickup")
        direction = normalized(course[np.argmin(np.linalg.norm(course-center,axis=1))]-center) if exterior else east
        allowed = race.buffer(35*.3048/scale)
        if exterior and (allowed.intersects(Point(center)) or stands.intersects(Point(center))):
            continue
        placed += place("vehicles",kind,f"{kind} {placed+1}",center,direction,*dimensions,
                        zone="Exterior" if exterior else "Infield",
                        protect=not exterior,avoid_road=not exterior,
                        metadata={"roofSpectators":"race and qualifying" if kind.endswith("RV") else "none"}) is not None
        if placed == count:
            break

# Service openings and pedestrian paths remain free of props and spectators.
for region,total,name in [((715,882,207,307,12,10),20,"North campground"),
                          ((629,824,711,788,12,11),16,"South campground"),
                          ((1117,1196,230,291,12,10),14,"Exterior fan area")]:
    placed = 0
    for anchor in grid(*region):
        center=world([anchor])[0]
        exterior=name.startswith("Exterior")
        if exterior and race.buffer(35*.3048/scale).intersects(Point(center)):
            continue
        kind=("rvTent","grill","canopy","concession","toilet","trashBarrel")[placed%6]
        width,length={"rvTent":(10,10),"grill":(4,5),"canopy":(14,14),"concession":(11,14),
                      "toilet":(5,7),"trashBarrel":(3,3)}[kind]
        placed += place("fanAreas",kind,f"{name} {kind} {placed+1}",center,-east,width,length,zone=name,
                        protect=not exterior,avoid_road=not exterior) is not None
        if placed==total:
            break

# Each pit work group is laid out from its actual stall and wall normal.
for i,p in enumerate(stall_points):
    longitudinal = np.dot(p-p0,along)
    position = p0+longitudinal*along+protected*(half_pit+3.2/scale)
    place("pitBoxesAndCrew","pitWorkGroup",f"Pit box and crew {i+1}",position,-protected,
          9,7,zone=zone,protect=True,metadata={"stall":i+1,"box":"Startup/TeamPitBox",
              "teamAppearance":"assigned team","crewPoses":["standing","tire carrier","fueler"]})

for i,group in enumerate(grandstands):
    groups.setdefault("spectatorsAndStaff",[]).append({"kind":"seatedAttendance","zone":f"Grandstand {i+1}",
        "countPolicy":{"race":1,"qualifying":.5,"practice":"existing attendance system"},
        "rules":"Use generated seat rows; preserve aisles and access."})
for i,f in enumerate(np.linspace(.23,.78,84)):
    p,n,edge=sample(f)
    observer=edge+n*235*.3048/scale
    place("spectatorsAndStaff","spectatorGroup",f"Infield viewing group {i+1}",observer,-n,6,4,
          zone="Protected infield frontage",protect=True,avoid_road=True,
          session="base groups all sessions; add race-only density",metadata={"raceDensityMultiplier":5})
for i,anchor in enumerate([(755,288),(854,290),(711,731),(787,757),(692,365)]):
    place("spectatorsAndStaff","venueStaff",f"Venue staff point {i+1}",world([anchor])[0],east,
          3,3,zone="Infield services",protect=True,avoid_road=True)

for i,p in enumerate(stall_points):
    point=p0+np.dot(p-p0,along)*along+protected*(half_pit+5.1/scale)
    place("lighting","pitLight",f"Pit light {i+1}",point,-protected,1.5,1.5,zone=zone,
          reserve=False,metadata={"aim":xy(p),"stall":i+1,"circuit":"pit"})
for i,f in enumerate(np.linspace(.035,.92,12)):
    near_outer("lighting","warningPanel",f"Fence warning panel {i+1}",float(f),1.1,3,1,
               zone="Outside fence",reserve=False,metadata={"circuit":"race flag state"})
for i,p in enumerate([(705,328),(770,337),(929,390),(838,611),(762,682),(700,760),(641,699),(1172,238),(1138,260)]):
    place("lighting","streetLight",f"Street light {i+1}",world([p])[0],east,2,2,
          zone="Service paths",avoid_road=True,metadata={"circuit":"street"})
groups["lighting"].append({"kind":"daylightPlan","floodlights":"hold pending night-race specification",
                           "fireworks":"hold pending authorized night-race presentation"})

near_outer("signsAndFlags","flagstand","Official start/finish stand",track["raceMarkers"]["startFinish"],7,6,6,zone="Start/finish",
           reserve=False,metadata={"bind":"official flags","face":"track"})
for kind,name,anchor in [("flagBank","Front gate flags",(453,418)),("venueSign","North tunnel sign",(736,266)),
                          ("wayfinding","Garage entrance signs",(650,421)),("flagBank","Paddock flags",(701,387))]:
    place("signsAndFlags",kind,name,world([anchor])[0],east,9,2,zone="Public and garage access",
          avoid_road=True)
groups["signsAndFlags"] += [{"kind":"rvBanner","parent":v["name"],"placement":"rear of RV",
                             "appearance":"assigned team number"}
                            for v in groups["vehicles"] if v["kind"].endswith("RV")]

for anchor in grid(1040,1190,465,756,12,11)+grid(377,482,727,931,13,12)+grid(984,1210,820,920,13,13):
    x,y=anchor
    forest=((1070<x<1190 and 466<y<690) or (377<x<479 and 755<y<937) or (1020<x<1180 and 824<y<900))
    if forest and rng.random()<.6:
        p=world([anchor])[0]
        place("trees","woodland",f"Woodland {len(groups.get('trees',[]))+1}",p,north,10,10,
              zone="Distant woodland", allowed=race.buffer(1000*.3048/scale).difference(race.buffer(115*.3048/scale)),
              metadata={"resource":"Startup/ScmWoodlandTrees","heightFeet":int(rng.integers(32,67))})
finish,finward,_=sample(0)
pylon=p0+np.dot(finish-p0,along)*along+protected*(half_pit+16/scale)
place("displays","scoringPylon","Four-face 20-position scoring pylon",pylon,-protected,10,10,
      zone=zone,protect=True,metadata={"faces":4,"positions":20,"practice":"best valid lap speed","race":"running order"})
place("displays","videoScreen","Frontstretch leader video screen",world([(838,471)])[0],-east,52,10,
      zone="Infield viewing",protect=True,avoid_road=True,
      metadata={"feed":"leader camera","aspect":"16:9","heightFeet":30})

# Vehicle staging candidates are outside paths and away from occupied plots.
for anchor in [(787,550),(770,551),(794,585),(748,565),(759,618),(807,561),(710,608)]:
    if place("recovery","ambulanceBay","Ambulance staging bay",world([anchor])[0],east,9,23,
             zone="Protected service yard",protect=True,avoid_road=True):
        break
for i,anchor in enumerate(grid(746,796,554,603,13,7)):
    place("recovery","towBay",f"Recovery tow bay {i+1}",world([anchor])[0],east,8,24,
          zone="Protected service yard",protect=True,avoid_road=True,metadata={"bind":"dispatch route pending"})
place("vehicles","paceCar","Protected pace car bay",world([(623,567)])[0],east,9,19,
      zone=zone,protect=True,metadata={"resource":"Startup/ExorcistPaceCar","link":"garage road"})

for fraction in (.33,.41,.53,.61,.69,.83):
    centre=p0+along*(fraction*pit_length)+protected*(half_pit+16.5/scale)
    place("fanAreas","promenadeAmenity",f"Protected promenade amenity {fraction:.2f}",
          centre,-protected,12,12,zone="Pit promenade",protect=True,avoid_road=True)

# Check authored footprints on this exact candidate; later loaders must repeat
# these tests using the actual models and evaluated geometry.
for group in ("billboards","vehicles","fanAreas","pitBoxesAndCrew","spectatorsAndStaff","trees","displays","recovery"):
    for item in groups[group]:
        if "outline" not in item:
            continue
        geometry=Polygon(array(item["outline"]))
        if group != "billboards" and geometry.intersects(pit_clear):
            raise ValueError(f"{item['name']} occupies the pit driving clearance")
        if group=="billboards" and geometry.intersects(stands):
            raise ValueError(f"{item['name']} occupies grandstand frontage")
        if group=="pitBoxesAndCrew":
            clearance=geometry.distance(LineString(array(pit["points"])))*scale-pit["widthMeters"]/2-.30
            if clearance<1.524:
                raise ValueError(f"{item['name']} misses the five-foot protected-side setback")
assert sum(item["kind"]=="teamHauler" for item in groups["vehicles"])==40
assert len(groups["pitBoxesAndCrew"])==40
assert len({item["stall"] for item in groups["pitBoxesAndCrew"]})==40
assert {item["kind"] for item in groups["displays"]}=={"scoringPylon","videoScreen"}

for key,rows in groups.items():
    stats[key] = dict(Counter(item["kind"] for item in rows))
plan = {"trackId":50,"frame":"TrackLayout source X/Z metres, level infield Y=0",
        "trackSHA256":hashlib.sha256(TRACK.read_bytes()).hexdigest(),
        "infieldSHA256":hashlib.sha256(INFIELD.read_bytes()).hexdigest(),
        "approval":"pre-bake layout review","groups":groups,"counts":stats,
        "references":["Michigan NAIP 2022 georeferenced image","https://www.mispeedway.com/maps/"]}
(ROOT/"ArtSource/MichiganGisV2/DetailPlan.json").write_text(json.dumps(plan,indent=2)+"\n",encoding="utf-8")
(RESEARCH/"Detail plan counts.json").write_text(json.dumps(stats,indent=2)+"\n",encoding="utf-8")

colors={"billboards":"#edb4ff","vehicles":"#7bcfff","fanAreas":"#69e4b1","pitBoxesAndCrew":"#ffee96",
        "spectatorsAndStaff":"#ffc3a8","lighting":"#ffce72","signsAndFlags":"#fff4cb",
        "trees":"#80ad71","displays":"#ff8d8d","grandstands":"#c4aeff","recovery":"#fa887b"}
photo=Image.open(RESEARCH.parent/"NAIP-2022.jpg").crop((360,92,1230,947)).resize((906,1190))
image=Image.new("RGB",(1320,1250),"#10151e")
image.paste(photo,(12,48))
draw=ImageDraw.Draw(image,"RGBA")
draw.rectangle((12,48,918,1238),fill=(9,14,20,100))
def screen(coordinates):
    return list(map(tuple,(pixels(coordinates)-[360,92])*[906/870,1190/855]+[12,48]))
def photo_path(line):
    return screen(array(line))
draw.line(screen(np.vstack((outer,outer[0]))),fill="#e5edf2",width=2)
draw.line(screen(array(infield["wall"])),fill="#8cb290",width=2)
for group,rows in groups.items():
    if group not in colors:
        continue
    for row in rows:
        footprint=row.get("outline") or row.get("footprint")
        if footprint:
            draw.polygon(photo_path(footprint),outline=colors[group],fill=colors[group])
        elif "position" in row:
            x,y=photo_path([row["position"]])[0]
            draw.ellipse((x-3,y-3,x+3,y+3),fill=colors[group])
font=Path("C:/Windows/Fonts")
display=ImageFont.truetype(str(font/"arialbd.ttf"),25)
label=ImageFont.truetype(str(font/"arial.ttf"),18)
draw.text((12,10),"Michigan International Speedway / Pre-bake detail fit",font=display,fill="white")
for i,(key,title) in enumerate([("grandstands","Grandstand frontage"),("billboards","Billboards"),
    ("vehicles","Vehicles and campsite bays"),("fanAreas","Fan fixtures and concessions"),("pitBoxesAndCrew","Pit boxes and crew"),
    ("spectatorsAndStaff","Spectators and staff"),("lighting","Light and warning fixtures"),("signsAndFlags","Signs and flags"),
    ("trees","Woodland"),("displays","Scoring and video"),("recovery","Recovery staging")]):
    y=80+i*36
    draw.rectangle((947,y+3,966,y+18),fill=colors[key])
    draw.text((977,y),title,font=label,fill="white")
image.save(RESEARCH/"Michigan pre-bake detail plan.png")
print(json.dumps(stats,indent=2))
