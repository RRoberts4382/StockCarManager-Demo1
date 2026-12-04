"""Fit the Michigan pit promenade to the baked work pads and protected infield."""

import json
from pathlib import Path

import numpy as np
from shapely import constrained_delaunay_triangles
from shapely.geometry import LineString, Polygon
from shapely.ops import unary_union


ASSETS = Path(__file__).resolve().parents[2] / "Assets/Startup/Resources/Startup"
WALK_WIDTH = 3.048
WORK_DEPTH = 10.0


def read(name):
    return json.loads((ASSETS / f"{name}.json").read_text(encoding="utf-8-sig"))


def xy(point):
    return np.array((point["x"], point["z"]))


def pack(point):
    return {"x": round(float(point[0]), 5), "z": round(float(point[1]), 5)}


def mesh_polygon(mesh):
    points = [xy(point) for point in mesh["points"]]
    indices = mesh["triangles"]
    return unary_union([
        Polygon([points[j] for j in indices[i:i + 3]]) for i in range(0, len(indices), 3)
    ])


def mesh_data(name, geometry):
    points, slots, indices = [], {}, []
    for triangle in constrained_delaunay_triangles(geometry).geoms:
        corners = list(triangle.exterior.coords)[:3]
        if triangle.exterior.is_ccw:
            corners.reverse()
        for corner in corners:
            if corner not in slots:
                slots[corner] = len(points)
                points.append(pack(corner))
            indices.append(slots[corner])
    return {"name": name, "points": points, "triangles": indices}


def fit():
    manifest = read("MichiganGisV2BakedRenderData")
    ribbons = read("MichiganGisV2BakedPitRibbons")
    infield = read("MichiganGisInfield")
    recovery = read("MichiganGisV2Recovery")
    scale = manifest["sourceMetresPerUnityTrackMetre"]
    origin = np.array(manifest["unityOriginInSourceMetres"][:2])
    # The first ribbon column is the east, stall-side edge of this straight pit road.
    edge = xy(ribbons["road"][0])
    last_edge = xy(ribbons["road"][-ribbons["columns"]])
    length = np.linalg.norm(last_edge - edge)
    along = (last_edge - edge) / length
    inward = np.array((-along[1], along[0]))
    assert np.dot(inward, edge - xy(ribbons["road"][ribbons["columns"] - 1])) > 14

    def point(fraction, depth):
        return origin + scale * (edge + along * (length * fraction) + inward * depth)

    def box(fraction, depth, width, reach):
        half = width / (2 * length)
        return Polygon([
            point(fraction - half, depth - reach / 2), point(fraction + half, depth - reach / 2),
            point(fraction + half, depth + reach / 2), point(fraction - half, depth + reach / 2),
        ])

    def named_site(kind, number, fraction, depth, **values):
        return {"kind": kind, "name": f"Michigan promenade {kind} {number:02}",
                "position": pack(point(fraction, depth)), "forward": pack(-inward), **values}

    paved = [(item, mesh_polygon(item)) for item in infield["pavements"]]
    buildings = unary_union([shape for item, shape in paved if item["building"]])
    recovery_vertices = recovery["pavement"]
    recovery_pavement = unary_union([
        Polygon([xy(p) for p in recovery_vertices[i:i + 3]])
        for i in range(0, len(recovery_vertices), 3)
    ])
    routes = unary_union([
        LineString([xy(p) for p in route[direction]]).buffer(3.7 * scale)
        for route in recovery["routes"] for direction in ("outbound", "homebound")
    ])
    recovery_clearance = unary_union((recovery_pavement, routes)).buffer(.35 * scale)
    protected = Polygon([xy(p) for p in infield["wall"]]).buffer(0)
    if protected.geom_type != "Polygon":
        protected = max(protected.geoms, key=lambda shape: shape.area)

    center_depth = WORK_DEPTH + WALK_WIDTH / 2
    walks = []
    for index, span in enumerate(ribbons["wallRanges"]):
        margin = .6 / length
        anchors = [(span["start"] + margin, center_depth)]
        if index == 1:
            # Go around the back of the pit building instead of squeezing past the pit boxes.
            anchors += [(.493, center_depth), (.493, 34), (.665, 34), (.665, center_depth)]
        anchors.append((span["end"] - margin, center_depth))
        walk = LineString([point(*anchor) for anchor in anchors]).buffer(
            WALK_WIDTH * scale / 2, cap_style="flat", join_style="mitre"
        )
        assert not walk.intersects(buildings.buffer(.45 * scale)), "Walkway clips a building"
        assert protected.covers(walk), "Walkway leaves the protected pit frontage"
        walks.append(walk.difference(recovery_clearance))

    walk = unary_union(walks)
    assert walk.intersection(recovery_clearance).area < 1e-8
    original_sites = read("MichiganGisV2Details")["sites"]
    camps = read("MichiganGisV2FenceCamping")["sites"]
    occupied_camps = unary_union([Polygon([xy(p) for p in camp["outline"]]) for camp in camps])
    for site in original_sites:
        if site["kind"] != "canopy":
            continue
        outline = Polygon([xy(p) for p in site["outline"]])
        assert not outline.intersects(occupied_camps.union(buildings).union(recovery_clearance))
        assert site["zone"] == "Exterior fan area" or protected.covers(outline)
    occupied = unary_union([
        *[shape for _, shape in paved],
        mesh_polygon(read("MichiganGisV2HaulerPavement")), recovery_clearance, walk,
        *[Polygon([xy(p) for p in site["outline"]]) for site in original_sites + camps
          if site.get("outline") and site["kind"] not in ("promenadeAmenity", "infieldRV", "southInfieldRV")],
    ]).buffer(.30 * scale)

    pavements = [mesh_data("Michigan pit promenade walkway", walk)]
    sites, bays, bay_stations = [], [], []
    # Reuse the stall-side frontage instead of taking space from garage approaches.
    for kind, desired, width, depth in (
        ("concession", .687, 4.9, 5.1), ("canopy", .785, 5.2, 5.5),
        ("concession", .826, 4.9, 5.1), ("rest area", .86, 4.8, 5.0),
        ("canopy", .896, 5.2, 5.5), ("concession", .934, 4.9, 5.1),
    ):
        for adjustment in (0, -.006, .006, -.012, .012, -.018, .018):
            station = desired + adjustment
            bay_depth = WORK_DEPTH + WALK_WIDTH + .40 + depth / 2
            bay = box(station, bay_depth, width, depth)
            if (occupied.intersects(bay) or not protected.covers(bay) or
                any(bay.distance(other) < 2 * scale for other in bays)):
                continue
            # A short, level spur joins each accessory bay to the walking strip.
            spur = box(station, WORK_DEPTH + WALK_WIDTH + .2, 1.55, .42)
            assert not spur.intersects(buildings) and not spur.intersects(recovery_clearance)
            bays.append(bay)
            bay_stations.append(station)
            number = len(bays)
            pavements.append(mesh_data(f"Michigan pit promenade fixture bay {number:02}", bay.union(spur).difference(walk)))
            sites.append(named_site(kind, number, station, bay_depth))
            break
        else:
            raise ValueError(f"No clear pit promenade bay for {kind} at {desired:.3f}")

    # Small standing groups fit in the remaining safe verge pockets, outside the walking strip.
    for station in np.arange(.423, .94, .016):
        depth = WORK_DEPTH + WALK_WIDTH + 1.0
        pocket = box(station, depth, 2.0, 1.0)
        if (any(abs(station - used) * length < 6 for used in bay_stations) or
            occupied.intersects(pocket) or not protected.covers(pocket)):
            continue
        sites.append(named_site("fans", len(sites) + 1, station, depth))

    data = {"pavements": pavements, "sites": sites}
    output = ASSETS / "MichiganGisV2Promenade.json"
    output.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
    print(f"Walkway: {walk.area / (WALK_WIDTH * scale**2) / .3048:,.0f} feet of equivalent 10-foot frontage.")
    print(f"Fixture bays: {len(bays)}. Additional standing fan pockets: {len(sites) - len(bays)}.")


if __name__ == "__main__":
    fit()
