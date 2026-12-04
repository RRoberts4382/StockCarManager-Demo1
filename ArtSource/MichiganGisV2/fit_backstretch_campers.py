"""Fill the protected grass along the Michigan backstretch wall."""

import json

import numpy as np
from shapely.geometry import LineString, Point, Polygon
from shapely.ops import unary_union
from shapely.prepared import prep

from fit_pit_promenade import ASSETS, mesh_polygon, pack, read, xy


def fit():
    layout = read("MichiganGisInfield")
    recovery = read("MichiganGisV2Recovery")
    scale = read("MichiganGisV2BakedRenderData")["sourceMetresPerUnityTrackMetre"]
    wall = LineString([xy(point) for point in layout["wall"]])
    protected = Polygon(wall.coords).buffer(0)
    if protected.geom_type != "Polygon":
        protected = max(protected.geoms, key=lambda shape: shape.area)

    existing = read("MichiganGisV2FenceCamping")["sites"]
    scenery = read("MichiganGisV2Details")["sites"]
    recovery_vertices = recovery["pavement"]
    pavement_geometry = [mesh_polygon(piece) for piece in layout["pavements"]]
    pavement_geometry.append(mesh_polygon(read("MichiganGisV2HaulerPavement")))
    recovery_geometry = [
        Polygon([xy(p) for p in recovery_vertices[i:i + 3]])
        for i in range(0, len(recovery_vertices), 3)
    ] + [
        LineString([xy(p) for p in route[direction]]).buffer(3.7 * scale)
        for route in recovery["routes"] for direction in ("outbound", "homebound")
    ]
    occupied = [
        Polygon([xy(p) for p in site["outline"]]) for site in existing + scenery
        if site.get("outline") and site["kind"] not in
        ("infieldRV", "southInfieldRV", "promenadeAmenity", "billboard")
    ]
    # Crossings stay clear for recovery. A through road can serve the camping aisle.
    pads_clear = prep(protected.buffer(-.72 * scale).difference(
        unary_union(pavement_geometry + recovery_geometry + occupied).buffer(.32 * scale)))
    aisles_clear = prep(protected.difference(
        unary_union([*recovery_geometry, *occupied, *(
            mesh_polygon(piece) for piece in layout["pavements"] if piece["building"]
        )]).buffer(.10 * scale)))

    rng = np.random.default_rng(5061)
    sites = []
    footprints = []
    aisles = []
    # These stations cover the backstretch and its immediate Turn 2 and Turn 3 approaches.
    for station in np.arange(.362 * wall.length, .558 * wall.length, 6.65 * scale):
        here = station + rng.uniform(-.16, .16) * scale
        point = np.array(wall.interpolate(here).coords[0])
        a, b = [np.array(wall.interpolate(here + delta).coords[0]) for delta in (-1.0, 1.0)]
        along = (b - a) / np.linalg.norm(b - a)
        into_camp = np.array((-along[1], along[0]))
        if not protected.covers(Point(point + into_camp * 2)):
            into_camp *= -1

        center = point + into_camp * (5.85 + rng.uniform(-.08, .12)) * scale
        angle = rng.uniform(-.037, .037)
        forward = into_camp * np.cos(angle) + along * np.sin(angle)
        width_axis = np.array((-forward[1], forward[0]))
        pocket = Polygon([center + scale * (x * width_axis + z * forward)
                          for x, z in ((-2.91, -4.85), (2.91, -4.85), (2.91, 4.85), (-2.91, 4.85))])
        aisle = Polygon([point + scale * (x * along + z * into_camp)
                         for x, z in ((-3.325, 11.05), (3.325, 11.05), (3.325, 18.3652), (-3.325, 18.3652))])
        if not pads_clear.covers(pocket) or not aisles_clear.covers(aisle):
            continue
        if any(pocket.intersects(other) for other in footprints + aisles):
            continue
        if any(aisle.intersects(other) for other in footprints):
            continue
        footprints.append(pocket)
        aisles.append(aisle)
        sites.append({
            "kind": "fenceRV", "name": f"Michigan backstretch wall RV {len(sites) + 1:03}",
            "position": pack(center), "forward": pack(forward), "variant": len(sites) % 3,
            "row": 0, "station": round(float(here), 5),
            "outline": [pack(point) for point in list(pocket.exterior.coords)[:-1]],
        })

    assert sites and all(pads_clear.covers(pocket) for pocket in footprints)
    minimum = min(wall.distance(pocket) for pocket in footprints) / scale / .3048
    (ASSETS / "MichiganGisV2BackstretchCamping.json").write_text(
        json.dumps({"sites": sites}, separators=(",", ":")) + "\n", encoding="utf-8")
    print(f"{len(sites)} additional backstretch wall campers. Minimum footprint setback {minimum:.1f} feet.")
    print("Checked each RV footprint and its 24-foot access aisle.")


if __name__ == "__main__":
    fit()
