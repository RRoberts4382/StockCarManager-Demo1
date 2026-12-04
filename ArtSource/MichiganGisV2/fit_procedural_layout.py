"""Build the review candidate from Michigan NAIP and the matching 3DEP export."""
import csv
import json
import math
import sys
from pathlib import Path

import numpy as np
import tifffile
from PIL import Image, ImageDraw, ImageFont
from scipy.interpolate import CubicSpline, PchipInterpolator, splprep, splev
from scipy.ndimage import gaussian_filter1d, map_coordinates
from scipy.optimize import LinearConstraint, minimize

ROOT = Path(sys.argv[1])
SITE_ORIGIN = np.array([780, 520])
PIXEL_SIZE = np.array([111319.49 * math.cos(math.radians(42.066)) / 64000,
                       -111073.5 / 64000])
LAP = 3218.688
# Outside wall stations, read from the public NAIP digitizing grid.
WALL = [
    (505, 469), (495, 510), (487, 550), (484, 594), (484, 640),
    (487, 690), (495, 730), (510, 775), (535, 813), (571, 845),
    (618, 869), (669, 884), (726, 890), (782, 883), (834, 862),
    (877, 832), (907, 797), (931, 756), (953, 705), (973, 650),
    (993, 595), (1013, 540), (1033, 485), (1053, 430), (1070, 380),
    (1077, 335), (1074, 285), (1061, 245), (1038, 208), (1003, 178),
    (958, 154), (910, 142), (859, 139), (808, 145), (756, 164),
    (712, 187), (669, 215), (628, 250), (592, 290), (563, 328),
    (539, 367), (524, 405), (513, 439),
]


def world(pixels):
    return (np.asarray(pixels) - SITE_ORIGIN) * PIXEL_SIZE


def pixels(position):
    return np.asarray(position) / PIXEL_SIZE + SITE_ORIGIN


def arc(points):
    return np.r_[0, np.cumsum(np.linalg.norm(np.diff(points, axis=0), axis=1))]


def normalized(vector):
    return vector / np.linalg.norm(vector, axis=-1, keepdims=True)


def normals(points):
    tangent = normalized(np.roll(points, -1, axis=0) - np.roll(points, 1, axis=0))
    return np.column_stack((-tangent[:, 1], tangent[:, 0]))


def nearest(points, target):
    return np.argmin(np.linalg.norm(points - world(target), axis=1))


def periodic_profile(points, specs):
    stations, values = zip(*sorted((nearest(points, at), value) for at, value in specs))
    x = np.asarray(stations)
    y = np.asarray(values)
    n = len(points)
    return PchipInterpolator(np.r_[x[-1] - n, x, x[0] + n], np.r_[y[-1], y, y[0]])(
        np.arange(n))


def sample_dem(dem, points):
    xy = pixels(points) - 0.5
    return map_coordinates(dem, [xy[:, 1], xy[:, 0]], order=1)


def catmull(controls):
    a, b, c, d = (np.roll(controls, shift, axis=0)[:, None, :]
                  for shift in (1, 0, -1, -2))
    t = np.arange(24)[None, :, None] / 24
    return (0.5 * (2*b + (c-a)*t + (2*a-5*b+4*c-d)*t*t
                   + (-a+3*b-3*c+d)*t*t*t)).reshape(-1, controls.shape[1])


def connector(start, end, start_direction, end_direction):
    length = np.linalg.norm(end - start)
    spline = CubicSpline([0, 1], [start, end], axis=0, bc_type=(
        (1, start_direction * length), (1, end_direction * length)))
    return spline(np.linspace(0, 1, math.ceil(length / 2) + 1))


def remove_control_reversals(controls):
    """Nudge the aerial fit within its uncertainty at the tangent transitions."""
    n = len(controls)
    across = normals(controls)
    # Catmull-Rom acceleration is affine within each segment. Check both
    # endpoints against the local inward normal to tame between-control bowing.
    d2 = np.zeros((2*n, n))
    inward_change = np.zeros(2*n)
    for i in range(n):
        indices = [(i-1) % n, i, (i+1) % n, (i+2) % n]
        for end, weights in enumerate(([2, -5, 4, -1], [-1, 4, -5, 2])):
            normal = across[(i+end) % n]
            row = 2*i + end
            inward_change[row] = (np.asarray(weights) @ controls[indices]) @ normal
            d2[row, indices] = np.asarray(weights) * (across[indices] @ normal)

    fit = minimize(lambda x: 0.5*(x@x), np.zeros(n), jac=lambda x: x,
                   bounds=[(-3, 3)]*n,
                   constraints=LinearConstraint(d2, -inward_change, np.inf),
                   method="SLSQP", options={"ftol": 1e-9, "maxiter": 100})
    if not fit.success:
        raise RuntimeError(fit.message)
    return controls + across*fit.x[:, None], float(np.max(np.abs(fit.x)))


def layout():
    dem = tifffile.imread(str(ROOT / "USGS-3DEP-elevation.tif"))
    wall_trace = world(WALL + WALL[:1])
    spline, _ = splprep(wall_trace.T, per=True, s=len(WALL) * 1.9**2)
    wall = np.array(splev(np.linspace(0, 1, 1800, endpoint=False), spline)).T
    # Constrain the surveyed backstretch to a tangent with a gradual blend at both ends.
    line_start, line_end = world([(950, 713), (1056, 421)])
    baseline = line_end - line_start
    station = (wall-line_start) @ baseline / (baseline @ baseline)
    projection = line_start + station[:, None]*baseline
    blend = np.clip(np.minimum((station+0.16)/0.16, (1.16-station)/0.16), 0, 1)
    blend *= (pixels(wall)[:, 0] > 910)
    blend = blend**3 * (10 + blend*(-15 + 6*blend))
    wall += blend[:, None] * (projection-wall)

    width_specs = [((505,469),13.72), ((484,640),17), ((535,813),22.25),
                   ((834,862),22.25), ((931,756),19), ((993,595),13.72),
                   ((1053,430),14), ((1061,245),22.25), ((808,145),22.25),
                   ((628,250),19), ((539,367),14)]
    # Edge observations use the boundary stripe for the race/apron split and the
    # grass break for the apron; open paved handoffs use the adjacent apron baseline.
    apron_specs = [((505,469),4.5), ((484,640),3.7), ((535,813),6),
                   ((726,890),7), ((907,797),7), ((993,595),15),
                   ((1053,430),16), ((1077,335),10), ((1061,245),4),
                   ((859,139),4), ((669,215),5.5), ((539,367),5)]
    bank_specs = [((505,469),12), ((484,640),12), ((510,775),17),
                  ((669,884),18), ((834,862),18), ((931,756),11),
                  ((973,650),5), ((1033,485),5), ((1070,380),10),
                  ((1061,245),18), ((910,142),18), ((756,164),18),
                  ((628,250),16), ((539,367),12)]
    width = periodic_profile(wall, width_specs)
    apron = periodic_profile(wall, apron_specs)
    bank_reference = periodic_profile(wall, bank_specs)
    inside = normals(wall)
    measured_bank = np.degrees(np.arctan2(
        sample_dem(dem, wall + inside*2) - sample_dem(dem, wall + inside*(width-2)[:, None]),
        width-4))
    measured_bank = gaussian_filter1d(measured_bank, 12, mode="wrap")
    bank = bank_reference + 0.35*np.clip(measured_bank-bank_reference, -6, 6)
    width_horizontal = width*np.cos(np.radians(bank))
    center = wall + inside*(width_horizontal/2)[:, None]
    raw_arc = arc(np.vstack((center, center[0])))
    targets = np.linspace(0, raw_arc[-1], 160, endpoint=False)

    def resample(values):
        return np.interp(targets, raw_arc, np.r_[values, values[0]])

    controls = np.column_stack([resample(center[:, axis]) for axis in (0, 1)])
    width, apron, bank, measured_bank = (resample(values) for values in
                                         (width, apron, bank, measured_bank))
    controls, tangent_correction = remove_control_reversals(controls)
    seam = nearest(controls, (521,477))
    controls, width, apron, bank, measured_bank = (
        np.roll(values, -seam, axis=0) for values in (controls, width, apron, bank, measured_bank))
    sampled = catmull(controls)
    distance = arc(np.vstack((sampled, sampled[0])))
    scale = LAP/distance[-1]
    inside = normals(sampled)
    theta = np.radians(bank)
    half_width = width * np.cos(theta)/2
    # 3DEP is sampled on the driving surfaces. The apron grass edge shares
    # the chosen level infield plane and grades toward the race-side seam.
    apron_edge = controls + inside[::24]*(half_width + apron)[:, None]
    pit = world([(630, 361), (531, 653)])
    pit_dem = sample_dem(dem, pit)
    datum = float(np.median(sample_dem(dem, apron_edge)))
    race_dem = sample_dem(dem, controls)
    inner_dem = gaussian_filter1d(sample_dem(dem, controls + inside[::24]*half_width[:, None]),
                                 3, mode="wrap")
    seam_grade = np.clip(inner_dem-datum, -0.035*apron, 0.035*apron)
    center_grade = seam_grade + width*np.sin(theta)/2
    pit_heading = normalized(pit[1]-pit[0])
    pit_width = 14.5

    def handoff(at):
        i = nearest(sampled, at)
        segment = i//24
        return (sampled[i] + inside[i]*(half_width[segment] + 0.6*apron[segment]),
                normalized(sampled[(i+1)%len(sampled)]-sampled[i-1]))

    entry_start, entry_heading = handoff((640,260))
    exit_end, exit_heading = handoff((541,784))
    entry = connector(entry_start, pit[0], entry_heading, pit_heading)
    exit_lane = connector(pit[1], exit_end, pit_heading, exit_heading)

    def points(positions):
        return [{"x": round(float(x), 5), "z": round(float(z), 5)} for x, z in positions]

    restart = [nearest(sampled, point) for point in [(565,356), (539,408)]]
    marker_fraction = [round(float(distance[i]/distance[-1]), 8) for i in restart]
    config = {
        "id": 11, "name": "Michigan International Speedway (GIS review)",
        "location": {"city": "Brooklyn", "state": "MI"},
        "lengthMiles": 2, "majorStyle": "Oval", "minorStyle": "D-Oval", "surface": "Asphalt",
        "qualifyingReferenceMph": 206.558, "widthMeters": 18, "pitStalls": 40,
        "raceLaps": 200, "practicePrototype": True, "smoothLayoutBanking": True,
        "banking": {"turns12": 18, "turns34": 18, "frontStraight": 12, "backStraight": 5},
        "layoutPoints": [
            {**point, "banking": round(float(b), 4), "widthMeters": round(float(w), 4),
             "apronWidthMeters": round(float(a), 4), "elevationMeters": round(float(h), 5)}
            for point, b, w, a, h in zip(points(controls), bank, width, apron, center_grade)
        ],
        "raceMarkers": {"hasStartFinish": True, "startFinish": 0, "hasRestartZone": True,
                        "restartZoneStart": marker_fraction[0], "restartZoneEnd": marker_fraction[1]},
        "pitRoad": {"enabled": True, "widthMeters": pit_width, "speedLimitMph": 55,
                    "speedLimitStart": 0.0, "speedLimitEnd": 1.0,
                    "hasAuthoredElevation": True, "startElevationMeters": 0,
                    "endElevationMeters": 0, "smoothConnectorEnds": True,
                    "useAuthoredConnectorPlan": True, "useLateEntryBraking": True,
                    "points": points(pit), "entrance": points(entry), "exit": points(exit_lane)}
    }
    assert 0 < restart[0] < restart[1] < len(sampled)
    assert np.all(width > 0) and np.all(apron > 0) and np.isfinite(center_grade).all()
    assert np.allclose(entry[-1], pit[0]) and np.allclose(exit_lane[0], pit[1])
    (ROOT/"11-procedural-review.json").write_text(json.dumps(config, indent=2)+"\n", encoding="utf-8")
    with (ROOT/"Pavement fit stations.csv").open("w", encoding="utf-8", newline="") as output:
        writer = csv.writer(output)
        writer.writerow(["Station ft", "Race width ft", "Apron ft", "DEM crossfall deg",
                         "Fitted bank deg", "Race center DEM ft", "Fitted center above datum ft"])
        writer.writerows(np.round(np.column_stack((
            distance[:-1:24]*scale, width, apron, measured_bank, bank, race_dem, center_grade
        )) * [3.28084, 3.28084, 3.28084, 1, 1, 3.28084, 3.28084], 3))
    print(json.dumps({"source_lap_miles": distance[-1]/1609.344, "tangent_fit_max_shift_ft": tangent_correction*3.28084, "runtime_plan_scale": scale,
                      "datum_ft": datum*3.28084, "bank_range": [bank.min(),bank.max()],
                      "pit_straight_ft": np.linalg.norm(pit[1]-pit[0])*3.28084*scale,
                      "pit_dem_ft": (pit_dem*3.28084).tolist(),
                      "restart_length_ft": (distance[restart[1]]-distance[restart[0]])*scale*3.28084,
                      "entry_ft": arc(entry)[-1]*scale*3.28084, "exit_ft": arc(exit_lane)[-1]*scale*3.28084},
                     indent=2))
    render(sampled, inside, distance, width, apron, bank, pit, entry, exit_lane, restart, scale)


def render(center, inside, distance, width, apron, bank, pit, entry, exit_lane, restart, scale):
    image = Image.new("RGB", (1260, 1170), "#10151e")
    photo = Image.open(ROOT/"NAIP-2022.jpg").crop((370,110,1220,914))
    factor = 1000/804
    aspect = abs(PIXEL_SIZE[0]/PIXEL_SIZE[1])
    xscale = factor*aspect
    photo = photo.resize((round(850*xscale), 1000))
    image.paste(photo, (32,90))
    draw = ImageDraw.Draw(image, "RGBA")
    draw.rectangle((32,90,32+photo.width,1089),fill=(12,20,30,68))
    font = Path("C:/Windows/Fonts")
    title = ImageFont.truetype(str(font/"arialbd.ttf"), 32)
    label = ImageFont.truetype(str(font/"arialbd.ttf"), 16)
    body = ImageFont.truetype(str(font/"arial.ttf"), 15)

    def screen(path):
        return [tuple(pair) for pair in (pixels(path)-[370,110])*[xscale,factor]+[32,90]]

    def closed(path, color, width):
        p = screen(path)
        draw.line(p+[p[0]], fill=color, width=width, joint="curve")

    def note(pixel, text, color):
        at = screen(world([pixel]))[0]
        draw.text(at, text, font=label, fill=color, stroke_width=2, stroke_fill="#10151e")

    control_i = np.arange(len(center))/24
    controls = np.arange(len(width)+1)
    half = width * np.cos(np.radians(bank)) / (2*scale)
    half = np.interp(control_i, controls, np.r_[half,half[0]])
    apron = np.interp(control_i, controls, np.r_[apron,apron[0]])/scale
    outer = center-inside*half[:,None]
    inner = center+inside*half[:,None]
    apron_edge = inner+inside*apron[:,None]
    closed(outer,"#ffe077",3)
    closed(inner,"#ffb963",3)
    closed(apron_edge,"#a3f094",3)
    pit_path = np.vstack((entry,pit,exit_lane))
    heading = normalized(np.gradient(pit_path,axis=0))
    across = np.column_stack((-heading[:,1],heading[:,0]))
    for side in (-1,1):
        draw.line(screen(pit_path+across*side*(14.5/2/scale)),fill="#79e1ff",width=2)
    draw.line(screen(pit_path),fill="#d0f5ff",width=1)
    # Mark the entire proposed zone and its two provisional stripe stations.
    a,b = restart
    draw.line(screen(center[a:b+1]),fill="#f991ef",width=4)
    for i in restart:
        draw.line(screen([outer[i],inner[i]]),fill="#f991ef",width=4)
    draw.line(screen([outer[0],inner[0]]),fill="#ffffff",width=4)
    note((441,475),"Start / finish","#ffffff")
    note((540,348),"Restart zone (estimated)","#f991ef")
    note((666,271),"Pit entry","#79e1ff")
    note((573,766),"Pit exit to apron","#79e1ff")
    note((475,795),"Turns 1–2","#ffffff")
    note((935,174),"Turns 3–4","#ffffff")
    note((1043,552),"Backstretch","#ffffff")
    draw.text((30,21),"Michigan International Speedway",font=title,fill="white")
    draw.text((32,62),"GIS Oval V2   /   Procedural layout review   /   North up",font=label,fill="#b9cfe0")
    for y,text,color in ((125,"Outside race edge","#ffe077"),(161,"Inside race edge","#ffb963"),
                         (197,"Apron edge","#a3f094"),(233,"Pit pavement edges","#79e1ff"),
                         (269,"Restart zone estimate","#f991ef"),(305,"Start / finish","#ffffff")):
        draw.line((846,y+8,877,y+8),fill=color,width=3)
        draw.text((889,y),text,font=label,fill=color)
    draw.text((846,369),"Banking fit",font=label,fill="white")
    x0,y0 = 846,520
    bank_by_sample = np.interp(control_i,controls,np.r_[bank,bank[0]])
    xy = [(x0+distance[i]/distance[-1]*360,y0-bank_by_sample[i]*6)
          for i in range(0,len(center),12)]
    for level in (5,12,18):
        y=y0-level*6
        draw.line((x0,y,x0+360,y),fill="#42516a",width=1)
        draw.text((1210,y-8),f"{level}°",font=body,fill="#b9cfe0")
    draw.line(xy,fill="#ffe077",width=3)
    draw.text((x0,529),"Start / finish",font=body,fill="#b9cfe0")
    draw.text((1115,529),"2-mile lap",font=body,fill="#b9cfe0")
    for y,line in enumerate(("Source: Michigan NAIP 2022 and USGS 3DEP",
                              "Pit handoffs and marker endpoints are provisional.",
                              "The overlay uses exported procedural controls.")):
        draw.text((32,1100+y*20),line,font=body,fill="#b9cfe0")
    image.save(ROOT/"Michigan procedural layout review.png")


if __name__ == "__main__":
    layout()
