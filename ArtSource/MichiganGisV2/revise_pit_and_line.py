"""Fit Michigan pit connectors and the wall-side preferred line for Test Practice."""
import json
from pathlib import Path
import sys

import numpy as np
import osqp
from scipy import sparse
from scipy.interpolate import BPoly, CubicHermiteSpline

from fit_procedural_layout import arc, catmull, normalized, normals


def spline_profile(station, values):
    intervals = np.diff(station)
    delta = np.diff(np.r_[values, values[0]]) / intervals
    previous = np.roll(delta, 1)
    before = np.roll(intervals, 1)
    a = 2 * intervals + before
    b = intervals + 2 * before
    slopes = np.zeros_like(values)
    mask = previous * delta > 0
    slopes[mask] = (a[mask] + b[mask]) / (a[mask] / previous[mask] + b[mask] / delta[mask])
    return CubicHermiteSpline(station, np.r_[values, values[0]], np.r_[slopes, slopes[0]])


def array(rows):
    return np.array([(point["x"], point["z"]) for point in rows])


def encode(points):
    return [{"x": round(float(x), 5), "z": round(float(z), 5)} for x, z in points]


def fit_connectors(pit, station, center, normal, half, apron, scale):
    start, end = array(pit["points"])
    heading = normalized(end - start)
    across = np.array([-heading[1], heading[0]])
    origin = start
    through_length = np.linalg.norm(end - start)
    # Place both handoffs near the intersection of the straight pit axis and the
    # apron. The short bends align the car with the apron before it changes routes.
    entry_station, exit_station = .837, .149
    results = {}
    for name, fraction, road_x in (("entrance", entry_station, 0), ("exit", exit_station, through_length)):
        i = np.argmin(np.abs(station[:-1] / station[-1] - fraction))
        handoff = (center[i] + normal[i] * (half[i] + .6 * apron[i])) / scale
        direction = normalized(center[(i + 1) % len(center)] - center[i - 1])
        x = (handoff - origin) @ heading
        y = (handoff - origin) @ across
        slope = (direction @ across) / (direction @ heading)
        # Use a short tangent-aligned blend next to the apron, then follow the
        # straight pit axis. Expand the blend enough to avoid an S-shaped overshoot.
        blend = min(abs(x - road_x), max(35, 1.7 * abs(y / slope)))
        if name == "entrance":
            knots, boundary = [x, x + blend], [[y, slope, 0], [0, 0, 0]]
            low, high = x, road_x
        else:
            knots, boundary = [x - blend, x], [[0, 0, 0], [y, slope, 0]]
            low, high = road_x, x
        curve = BPoly.from_derivatives(knots, boundary, extrapolate=False)
        along = np.unique(np.r_[np.linspace(low, high, int((high - low) / 2) + 1), knots])
        lateral = np.nan_to_num(curve(along), nan=0)
        route = origin + along[:, None] * heading + lateral[:, None] * across
        assert np.max(np.abs(lateral)) <= abs(y) + .1
        results[name] = {
            "length_ft": float(arc(route)[-1] * scale * 3.28084),
            "straight_ft": float(max(0, high - low - blend) * scale * 3.28084),
            "handoff_fraction": fraction,
        }
        pit[name] = encode(route)
    return results


def fit_line(station, center, normal, width_profile, bank_profile):
    count = 320
    grid = np.linspace(0, station[-1], count, endpoint=False)
    fraction = grid / station[-1]
    closed_center = np.vstack((center, center[0]))
    closed_normal = np.vstack((normal, normal[0]))
    base = np.column_stack([np.interp(grid, station, closed_center[:, i]) for i in range(2)])
    inward = normalized(np.column_stack([np.interp(grid, station, closed_normal[:, i]) for i in range(2)]))
    banking = np.cos(np.radians(bank_profile(grid)))
    outside = -inward * banking[:, None]
    width = width_profile(grid)

    targets = np.array([[0, .92], [.106, .72], [.24, -.86], [.335, -.6],
                        [.415, .99], [.555, .99], [.64, .7], [.756, -.84],
                        [.825, -.7], [.928, .9], [1, .92]])
    progress = np.interp(fraction, targets[:, 0], targets[:, 1])
    target = (width / 2 - 1.20) * progress
    # Fit one circle through the wall-side shoulders and the inside apex of
    # the D. Let the constrained fit ease onto and off the circle.
    front_start = int(round(.91 * count))
    front_end = int(round(.09 * count))
    front = np.r_[np.arange(front_start,count),np.arange(front_end+1)]
    chord = normalized(base[front_end]-base[front_start])
    cross_chord = np.array([-chord[1],chord[0]])
    apex = front[np.argmin((base[front]-base[front_start]) @ cross_chord)]
    apex_lane = -width[apex]/2 + 1.15
    first = base[front_start]+outside[front_start]*(width[front_start]/2-1.30)
    middle = base[apex]+outside[apex]*apex_lane
    last = base[front_end]+outside[front_end]*(width[front_end]/2-1.30)
    offsets = np.vstack((first-middle,last-middle))
    circle = middle + np.linalg.solve(2*offsets,np.sum(offsets**2,axis=1))
    radius = np.linalg.norm(circle-middle)
    origin = base[front]-circle
    outward_norm = normalized(outside[front])
    projection = np.sum(origin*outward_norm,axis=1)
    normal_distance_sq = np.sum(origin**2,axis=1)-projection**2
    radial = -projection+np.sqrt(np.maximum(0,radius**2-normal_distance_sq))
    target[front] = np.clip(radial/np.linalg.norm(outside[front],axis=1),
                            -width[front]/2+1.15,width[front]/2-1.15)

    # Pin a straight segment in world space to a wall-parallel regression.
    back = (fraction >= .425) & (fraction <= .55)
    wall = base[back] + outside[back] * (width[back] / 2)[:, None]
    heading = normalized(wall[-1]-wall[0])
    left = np.array([-heading[1], heading[0]])
    wall_station = np.median(wall @ left)
    lower = -width / 2 + 1.15
    upper = width / 2 - 1.15
    target_wall = (wall_station + 1.40 - base[back] @ left) / (outside[back] @ left)
    assert np.all(target_wall > 0) and np.all(target_wall < upper[back])
    lower[back] = upper[back] = target_wall
    lower[apex] = upper[apex] = apex_lane

    # A signed normal projection of the second difference constrains the
    # path to left turns. The second and third differences regularize the joins.
    diff = np.roll(np.eye(count), -1, axis=1) - np.eye(count)
    d2 = diff @ diff
    d3 = d2 @ diff
    basis = np.roll(d2, -1, axis=0)
    curvature = sum(inward[:, k, None] * basis * outside[:, k] for k in range(2))
    fixed_curvature = np.sum(inward * (basis @ base), axis=1)
    curvature_floor = np.where(back, -.002, .001)
    front_weight = np.clip((.105-np.minimum(fraction,1-fraction))/.025, 0, 1)
    front_regularizer = front_weight[:,None]*curvature
    desired_bend = grid[1]**2/radius
    bend_error = front_weight*(fixed_curvature-desired_bend)
    p = sparse.csc_matrix(np.eye(count) + 55 * d2.T @ d2 + 60 * d3.T @ d3
                          + 1700 * front_regularizer.T @ front_regularizer)
    constraints = sparse.csc_matrix(np.vstack((np.eye(count), curvature)))
    solver = osqp.OSQP()
    solver.setup(P=p, q=-target + 1700 * front_regularizer.T @ bend_error, A=constraints,
                 l=np.r_[lower, curvature_floor-fixed_curvature], u=np.r_[upper, np.full(count,np.inf)],
                 verbose=False, eps_abs=1e-7, eps_rel=1e-7, max_iter=20000, polish=True)
    solution = solver.solve()
    if solution.info.status_val not in (1, 2):
        raise RuntimeError(solution.info.status)
    # Export at approximately one metre so runtime linear lookup preserves the tangent.
    lane_curve = CubicHermiteSpline(np.r_[grid, station[-1]], np.r_[solution.x, solution.x[0]],
                                    np.r_[np.roll(solution.x,-1)-np.roll(solution.x,1),
                                          solution.x[1]-solution.x[-1]] / (2 * (grid[1]-grid[0])))
    divisions = 3200
    samples = station[-1] * np.arange(divisions) / divisions
    lanes = lane_curve(samples)
    sample_fraction = samples / station[-1]
    dense_back = (sample_fraction >= .43) & (sample_fraction <= .545)
    dense_center = np.column_stack([np.interp(samples, station, closed_center[:, i]) for i in range(2)])
    dense_out = -normalized(np.column_stack([np.interp(samples, station, closed_normal[:, i]) for i in range(2)]))
    dense_out *= np.cos(np.radians(bank_profile(samples)))[:, None]
    blend = np.clip(np.minimum((sample_fraction-.425)/.005, (.55-sample_fraction)/.005), 0, 1)
    blend = blend**2 * (3-2*blend)
    active = blend > 0
    straight_lane = (wall_station + 1.40 - dense_center[active] @ left) / (dense_out[active] @ left)
    lanes[active] += (straight_lane - lanes[active]) * blend[active]
    path = dense_center + dense_out * lanes[:, None]
    # Solve the wall tangent and its corner-side continuations in world space.
    for join, axis in (
        (np.flatnonzero((sample_fraction >= .395) & (sample_fraction <= .432))[::-1], -heading),
        (np.flatnonzero((sample_fraction >= .547) & (sample_fraction <= .585)), heading),
    ):
        x = path @ axis
        y = path @ left
        start, end = join[0], join[-1]
        reach = x[end] - x[start]
        height = y[end] - (wall_station + 1.40)
        end_slope = (y[end+1]-y[end-1])/(x[end+1]-x[end-1])
        power = reach * end_slope / height
        if not (height > 0 and power > 2):
            raise RuntimeError(f"Invalid convex backstretch transition: {height:.3f}, exponent {power:.3f}")
        for _ in range(6):
            u = np.clip((x[join]-x[start])/reach, 0, 1)
            target_y = wall_station + 1.40 + height * u**power
            lanes[join] += (target_y-y[join])/(dense_out[join]@left)
            path[join] = dense_center[join] + dense_out[join]*lanes[join,None]
            x[join], y[join] = path[join]@axis, path[join]@left
    inside_clearance = (width_profile(samples)/2 + lanes - .9)*3.28084
    outside_clearance = (width_profile(samples)/2 - lanes - .9)*3.28084
    span = 10
    incoming = path - np.roll(path, span, axis=0)
    outgoing = np.roll(path, -span, axis=0) - path
    turns = np.degrees(np.arctan2(np.cross(incoming, outgoing), np.sum(incoming*outgoing, axis=1)))
    metrics = {
        "backstretch_ft": float((samples[dense_back][-1] - samples[dense_back][0])*3.28084),
        "backstretch_tire_clearance_ft": [float(outside_clearance[dense_back].min()), float(outside_clearance[dense_back].max())],
        "frontstretch_design_radius_ft": float(radius*3.28084),
        "frontstretch_apex_lap_fraction": float(fraction[apex]),
        "frontstretch_apex_inside_tire_clearance_ft": float(inside_clearance[apex*10]),
        "frontstretch_peak_signed_turn_deg_at_33ft": float(max(turns[(sample_fraction >= .93) | (sample_fraction <= .07)])),
        "minimum_inside_tire_clearance_ft": float(min(inside_clearance)),
        "minimum_outside_tire_clearance_ft": float(min(outside_clearance)),
        "minimum_signed_turn_deg_at_33ft": float(min(turns)),
        "minimum_turn_station_ft": float(samples[np.argmin(turns)] * 3.28084),
        "right_turns_over_0_05_deg_at_33ft": int(np.sum(turns < -.05)),
    }
    return np.round(lanes, 6).tolist(), metrics


def main():
    definition_path, report_path = map(Path, sys.argv[1:])
    definition = json.loads(definition_path.read_text(encoding="utf-8"))
    controls = definition["layoutPoints"]
    source = catmull(array(controls))
    station = arc(np.vstack((source, source[0])))
    scale = 3218.688 / station[-1]
    station *= scale
    normal = normals(source)
    center = source * scale
    width_profile = spline_profile(station[::24], np.array([p["widthMeters"] for p in controls]))
    bank_profile = spline_profile(station[::24], np.array([p["banking"] for p in controls]))
    section = np.arange(len(center))/24
    index = np.arange(len(controls)+1)
    apron_controls = [p["apronWidthMeters"] for p in controls]
    left = np.floor(section).astype(int)
    f = section-left
    apron = np.interp(left + f*f*(3-2*f), index, apron_controls + apron_controls[:1])
    half = width_profile(station[:-1]) * np.cos(np.radians(bank_profile(station[:-1]))) / 2
    connectors = fit_connectors(definition["pitRoad"], station, center, normal, half, apron, scale)
    definition["preferredLineLaneMetres"], preferred = fit_line(station, center, normal, width_profile, bank_profile)
    definition_path.write_text(json.dumps(definition, indent=2)+"\n", encoding="utf-8")
    report_path.write_text(json.dumps({"pavement_width_ft": definition["pitRoad"]["widthMeters"]*3.28084,
                                      "connectors": connectors, "preferred": preferred}, indent=2)+"\n", encoding="utf-8")


if __name__ == "__main__":
    main()
