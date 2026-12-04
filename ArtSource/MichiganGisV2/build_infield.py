"""Digitize the Michigan infield from the 2022 NAIP export and build flat meshes."""
import json
import math
import sys
from pathlib import Path

import numpy as np
from shapely.geometry import LineString, Point, Polygon
from shapely.geometry.polygon import orient
from shapely.ops import triangulate, unary_union
from scipy.interpolate import CubicHermiteSpline
from PIL import Image, ImageDraw, ImageFont

from fit_procedural_layout import arc, catmull, normalized, normals, pixels, world
from revise_pit_and_line import array, encode, spline_profile

# Centerline observations in the saved georeferenced aerial, followed by widths in metres.
ROADS = [
    (8.5, [(646, 355), (711, 340), (784, 349), (842, 367), (893, 380), (957, 399)]),
    (8.0, [(605, 587), (658, 599), (726, 614), (786, 635), (849, 662), (914, 680)]),
    (8.0, [(646, 355), (627, 411), (612, 466), (597, 531), (605, 587)]),
    (7.5, [(711, 340), (698, 392), (685, 450), (672, 522), (658, 599)]),
    (7.0, [(842, 367), (824, 414), (807, 469), (790, 526), (769, 580), (750, 622)]),
    (7.0, [(917, 389), (900, 443), (884, 497), (868, 551), (848, 611), (826, 653)]),
    (7.5, [(784, 349), (802, 324), (837, 310), (871, 306), (910, 317), (957, 335)]),
    (7.0, [(786, 635), (757, 675), (726, 717), (688, 754), (644, 756), (605, 728)]),
    (7.0, [(849, 662), (825, 699), (802, 739), (774, 774), (737, 799), (693, 805), (659, 786), (644, 756)]),
]

BUILDINGS = [
    ("North garage footprint", [(636,396), (681,402), (678,413), (632,407)]),
    ("Center garage footprint", [(621,441), (667,448), (664,460), (618,452)]),
    ("South garage footprint", [(611,473), (656,480), (653,492), (608,485)]),
    ("Pit building footprint", [(591,510), (606,514), (593,558), (579,554)]),
    ("Infield service building footprint", [(822,458), (838,461), (832,475), (818,472)]),
    ("North service building footprint", [(747,274), (770,279), (765,292), (743,287)]),
]


def partition_triangles(footprint, depth=0):
    """Clip triangulation to the surveyed outline, including landscaped holes."""
    if footprint.geom_type != "Polygon":
        for part in getattr(footprint, "geoms", ()):
            yield from partition_triangles(part, depth)
        return
    if footprint.area < 1e-8:
        return
    if len(footprint.exterior.coords) == 4 and not footprint.interiors:
        yield footprint
        return
    if depth > 8:
        raise ValueError("Could not partition the clipped pavement")
    for tile in triangulate(footprint):
        if footprint.covers(tile):
            yield tile
        else:
            yield from partition_triangles(tile.intersection(footprint), depth+1)


def mesh(name, footprint, building=False, concrete=False):
    vertices, indices, lookup = [], [], {}
    covered = 0.0
    for triangle in partition_triangles(footprint):
        covered += triangle.area
        # Unity +Y corresponds to clockwise order in X/Z.
        row = np.round(np.asarray(orient(triangle, sign=-1).exterior.coords)[:3], 5)
        if np.cross(row[1]-row[0], row[2]-row[0]) >= -1e-8:
            continue
        for coordinate in row:
            key = tuple(coordinate)
            if key not in lookup:
                lookup[key] = len(vertices)
                vertices.append(key)
            indices.append(lookup[key])
    if footprint.area - covered > .05:
        raise ValueError(f"{name}: triangulation leaves {footprint.area-covered:.2f} square metres uncovered")
    if not indices:
        raise ValueError(f"Empty footprint: {name}")
    return {"name": name, "building": building, "concrete": concrete, "points": encode(vertices), "triangles": indices}


def walls_and_pits(q, center, scale, inward, half, apron):
    pit = q["pitRoad"]
    through = array(pit["points"])
    forward = normalized(through[1] - through[0])
    side = np.array([-forward[1], forward[0]])
    half_pit = pit["widthMeters"] / (2*scale)
    length = np.linalg.norm(through[1]-through[0])
    full_pit = np.vstack((array(pit["entrance"]), array(pit["exit"])))
    apron_edge = center + inward * (half+apron)[:,None] / scale
    grass_setback = 30.49 / scale  # Allow for chord sampling between wall vertices.
    grass_limit = Polygon(apron_edge).buffer(-grass_setback)
    # Keep the wall to the infield side of the pit corridor and apron runouts.
    # The longer 30-metre tangent clearance at both mouths allows for the new blends.
    tail = 36 / scale
    extended = np.vstack((full_pit[0] - normalized(full_pit[1]-full_pit[0])*tail,
                          full_pit,
                          full_pit[-1] + normalized(full_pit[-1]-full_pit[-2])*tail))
    exclusion = LineString(extended).buffer(half_pit + 3.8/scale)
    interior = grass_limit.difference(exclusion)
    inner = max(getattr(interior, "geoms", [interior]), key=lambda poly: poly.area)
    ring = LineString(orient(inner, sign=1).exterior.coords)
    # The protected perimeter runs from the south stall-wall end around Turns
    # 1 and 2, down the backstretch, then around Turns 3 and 4 to the north end.
    south = through[0]+forward*(.965*length)+side*half_pit
    north = through[0]+forward*(.035*length)+side*half_pit
    start = ring.project(Point(south))
    end = ring.project(Point(north))
    span = (end-start) % ring.length
    if span < ring.length/2:
        ring = LineString(list(ring.coords)[::-1])
        start = ring.project(Point(south))
        end = ring.project(Point(north))
        span = (end-start) % ring.length
    blend = 24/scale
    middle = np.array([ring.interpolate(at % ring.length).coords[0]
                       for at in np.linspace(start+blend, start+span-blend, math.ceil(span/2))])
    first = tangent_join(south, middle[0], forward, normalized(middle[1]-middle[0]))
    last = tangent_join(middle[-1], north, normalized(middle[-1]-middle[-2]), forward)
    wall = np.vstack((first[:-1],middle,last[1:]))
    return wall, apron_edge, full_pit, inner, through, forward, side, length, half_pit


def tangent_join(start, end, heading_start, heading_end):
    length = np.linalg.norm(end-start)
    curve = CubicHermiteSpline([0, 1], [start,end], [length*heading_start,length*heading_end])
    return curve(np.linspace(0,1,25))


def main():
    definition_file, asset_file, out = map(Path, sys.argv[1:])
    q = json.loads(definition_file.read_text(encoding="utf-8"))
    controls = q["layoutPoints"]
    center = catmull(array(controls))
    station = arc(np.vstack((center,center[0])))
    scale = 3218.688/station[-1]
    inward = normals(center)
    half = spline_profile(station[::24],np.array([p["widthMeters"] for p in controls]))(station[:-1])/2
    half *= np.cos(np.radians(spline_profile(station[::24],np.array([p["banking"] for p in controls]))(station[:-1])))
    fraction = np.arange(len(center))/24
    i = np.floor(fraction)
    f = fraction-i
    apron_values = [p["apronWidthMeters"] for p in controls]
    apron = np.interp(i+f*f*(3-2*f), np.arange(len(controls)+1), apron_values+apron_values[:1])
    wall, apron_edge, pit_line, interior, through, forward, side, length, half_pit = walls_and_pits(
        q,center,scale,inward,half,apron)

    openings = [.22, .74]
    half_gap = 8/(scale*length)
    intervals = [(0.035,openings[0]-half_gap,7),
                 (openings[0]+half_gap,openings[1]-half_gap,23),
                 (openings[1]+half_gap,.965,10)]
    centres = []
    for start,end,count in intervals:
        first = start + 4.7/(length*scale)
        last = end - 4.7/(length*scale)
        centres.extend(np.linspace(first,last,count))
    assert len(centres)==40
    assert min(np.diff(centres))*length*scale > 7.4
    q["pitRoad"]["stalls"] = encode(through[0]+np.asarray(centres)[:,None]*length*forward
                                      +side*(half_pit-2.9/scale))

    road_parts = []
    for width,trace in ROADS:
        line = world(trace)
        road_station = arc(line)
        smooth = CubicHermiteSpline(road_station,line,normalized(np.gradient(line,axis=0)))
        road_parts.append(LineString(smooth(np.linspace(0,road_station[-1],math.ceil(road_station[-1]/2)))).buffer(width/(2*scale)))
    roads = unary_union(road_parts).intersection(interior.buffer(-.7/scale))
    connections = []
    for fraction, target in zip(openings, [(643,407),(612,554)]):
        pit_edge = through[0]+forward*(fraction*length)+side*(half_pit-.1/scale)
        infield = world([target])[0]
        # The mouth crosses the pit wall at right angles and opens into the
        # surveyed garage service pavement.
        line = tangent_join(pit_edge,infield,side,normalized(infield-pit_edge))
        connections.append(LineString(line).buffer(4.5/scale,cap_style=2))
    team_hardstand = Polygon(world([(641,365),(706,373),(681,565),(612,588),(590,562)]))
    roads = unary_union([roads,team_hardstand,*connections])
    road_polys = list(getattr(roads,"geoms",[roads]))
    pavements = [mesh(f"Michigan infield asphalt {i+1}", polygon) for i,polygon in enumerate(road_polys)
                 if polygon.area > 15]
    perimeter = LineString(wall)
    if not perimeter.is_simple:
        raise ValueError("The infield wall crosses itself")
    apron_boundary = LineString(np.vstack((apron_edge, apron_edge[0])))
    # Exclude the two deliberate ties from the grass setback measurement.
    setback_wall = perimeter.difference(LineString(pit_line).buffer(46/scale))
    assert not setback_wall.is_empty
    minimum_setback = setback_wall.distance(apron_boundary)*scale
    if minimum_setback < 30.46:
        raise ValueError(f"Infield wall leaves only {minimum_setback*3.28084:.2f} feet of grass")
    if roads.intersection(perimeter).length > .03:
        raise ValueError("Infield asphalt crosses the perimeter wall outside the garage approaches")
    for label, trace in BUILDINGS:
        footprint = Polygon(world(trace))
        if footprint.intersection(perimeter).length > .03:
            raise ValueError(f"{label} crosses the perimeter wall")
        pavements.append(mesh(label, footprint, building=True))
    lap_fraction = station[:-1]/station[-1]
    run = (lap_fraction >= .403) & (lap_fraction <= .575)
    s = lap_fraction[run]
    # The pale paved backstretch panel seen in the aerial fills the local
    # apron-to-wall band. Ease its ends out into the surrounding grass.
    t = np.clip(np.minimum((s-.403)/.024, (.575-s)/.026), 0, 1)
    reach = (30.56/scale) * t*t*(3-2*t)
    edge = apron_edge[run]
    toward_wall = inward[run]
    outer_edge = edge - toward_wall*(.10/scale)
    inner_edge = edge + toward_wall*reach[:,None]
    backstretch_pad = Polygon(np.vstack((outer_edge, inner_edge[::-1])))
    assert backstretch_pad.is_valid
    pavements.append(mesh("Michigan backstretch concrete pad",backstretch_pad,concrete=True))
    data = {"wall": encode(wall[1:-1]), "garageOpenings": openings, "pavements": pavements}
    asset_file.write_text(json.dumps(data,indent=2)+"\n",encoding="utf-8")
    definition_file.write_text(json.dumps(q,indent=2)+"\n",encoding="utf-8")
    lanes = np.asarray(q["preferredLineLaneMetres"])
    plan_lanes = np.interp(station[:-1]/station[-1], np.linspace(0,1,len(lanes)+1), np.r_[lanes,lanes[0]])
    bank_cos = np.cos(np.radians(spline_profile(station[::24],np.array([p["banking"] for p in controls]))(station[:-1])))
    preferred = center - inward * (plan_lanes*bank_cos/scale)[:,None]
    fraction = station[:-1]/station[-1]
    front = np.flatnonzero((fraction >= .96) | (fraction <= .04))
    apex = preferred[front[np.argmin((half + plan_lanes*bank_cos)[front])]]
    preview(out, apron_edge, pit_line, wall, through, forward, side, length, half_pit, intervals, road_polys, preferred, apex, backstretch_pad)
    checks = {"wall_continuation_ft": arc(wall)[-1]*scale*3.28084,
              "minimum_grass_setback_away_from_pit_ties_ft": round(minimum_setback*3.28084, 3),
              "pit_wall_openings_ft": 16*3.28084, "backed_stalls": len(centres),
              "shortest_stall_spacing_ft": min(np.diff(centres))*length*scale*3.28084,
              "asphalt_components": len(road_polys), "building_footprints": len(BUILDINGS),
              "backstretch_concrete_pad_length_ft": float((s[-1]-s[0])*station[-1]*scale*3.28084),
              "backstretch_concrete_pad_area_sq_ft": float(backstretch_pad.area*scale**2*3.28084**2),
              "wall_to_pit_centerline_min_ft": LineString(wall).distance(LineString(pit_line))*scale*3.28084}
    (out/"Infield footprint checks.json").write_text(json.dumps(checks,indent=2)+"\n",encoding="utf-8")
    print(json.dumps(checks,indent=2))


def preview(out, apron, pit, wall, through, forward, side, length, half_pit, intervals, road_polys, preferred, apex, backstretch_pad):
    im = Image.open(out/"NAIP-2022.jpg").crop((413,112,1108,907)).resize((695,1070))
    draw = ImageDraw.Draw(im,"RGBA")
    draw.rectangle((0,0,*im.size),fill=(14,20,28,95))
    def screen(path):
        return list(map(tuple,(pixels(path)-[413,112])*[1,1070/795]))
    overlay = Image.new("RGBA", im.size)
    fill = ImageDraw.Draw(overlay)
    for polygon in road_polys:
        fill.polygon(screen(polygon.exterior.coords), fill=(80,162,225,160))
        for hole in polygon.interiors:
            fill.polygon(screen(hole.coords), fill=(0,0,0,0))
    fill.polygon(screen(backstretch_pad.exterior.coords),fill=(242,238,225,210))
    im.paste(overlay, (0,0), overlay)
    for _, trace in BUILDINGS:
        draw.polygon(screen(world(trace)),fill=(245,207,124,235))
    draw.line(screen(np.vstack((apron,apron[0]))),fill="#97ed99",width=2)
    draw.line(screen(pit),fill="#83d9ff",width=2)
    draw.line(screen(np.vstack((preferred,preferred[0]))),fill="#ee84e8",width=3)
    draw.line(screen(wall),fill="#ff8877",width=3)
    for a,b,_ in intervals:
        draw.line(screen(through[0]+np.array([a,b])[:,None]*length*forward+side*half_pit),fill="#ff8877",width=3)
    ax, ay = screen([apex])[0]
    draw.ellipse((ax-5,ay-5,ax+5,ay+5), fill="#ee84e8", outline="white", width=2)
    canvas = Image.new("RGB",(1015,1125),"#10151e")
    canvas.paste(im,(12,44))
    draw = ImageDraw.Draw(canvas)
    font = ImageFont.truetype("C:/Windows/Fonts/arialbd.ttf",20)
    draw.text((12,10),"Michigan GIS V2  /  Infield setback and preferred line",font=font,fill="white")
    for y,label,color in ((75,"Infield and pit walls","#ff8877"),(115,"Apron edge","#97ed99"),
                          (155,"Pit centerline","#83d9ff"),(195,"Roads and hardstand","#50a2e1"),
                          (235,"Building footprints","#f5cf7c"),(275,"Preferred line","#ee84e8"),(315,"Concrete pad","#f2eee1")):
        draw.line((725,y+9,755,y+9),fill=color,width=3)
        draw.text((768,y),label,font=font,fill=color)
    draw.text((725,366),"White circle marks the apex",font=font,fill="white")
    canvas.save(out/"Michigan backstretch concrete pad.png")


if __name__ == "__main__":
    main()
