using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string DoverVenueName = "Dover";

    [Serializable]
    private sealed class DoverHaulerLayout { public DoverHaulerBay[] bays; }

    [Serializable]
    private sealed class DoverHaulerBay
    {
        public int stall;
        public float forwardShiftMeters;
        public float leftShiftMeters;
        public bool liftRaised;
    }
    private const float DoverPitCorridorWidth = 47f * 0.3048f;
    private const float DoverPitRearWallDepth = 2.4f * 0.335f;
    // The baked face closely follows the sampled edge. Allow for the measured
    // offset between them and the edge curvature across a full car length.
    private const float DoverWallClearance = .12f;

    private static readonly (string Name, Vector2 Position)[] DoverSafetySites =
    {
        ("Frontstretch exit", new Vector2(-163.98f, 151.75f)),
        ("Turn 1 midpoint", new Vector2(-271.28f, 107.30f)),
        ("Turn 2 midpoint", new Vector2(-271.28f, -107.30f)),
        ("Backstretch entrance", new Vector2(-163.98f, -151.75f)),
        ("Backstretch exit", new Vector2(163.98f, -151.75f)),
        ("Turn 3 midpoint", new Vector2(271.28f, -107.30f)),
        ("Turn 4 midpoint", new Vector2(271.28f, 107.30f)),
        ("Frontstretch entrance", new Vector2(163.98f, 151.75f))
    };

    private bool UsesDoverVenue => importedTrackGeometry && definition.id == DoverTrackId;
    private System.Func<int, float, float, float> doverContactLaneLimit;

    private float PitWorkWallBack => UsesDoverVenue
        ? DoverPitCorridorWidth - definition.pitRoad.widthMeters * .5f + DoverPitRearWallDepth
        : definition.pitRoad.widthMeters * .5f + PitWallThickness;

    private float DoverOuterLaneLimit(int index, float distance, float yaw)
    {
        float halfWidth = VehicleCollision001.TrackContactWidth(raceCarHalfWidths, index, index) * .5f;
        const float halfLength = VehicleCollision001.ContactLength * .5f;
        float angle = yaw * Mathf.Deg2Rad;
        float reach = halfWidth * Mathf.Abs(Mathf.Cos(angle)) + halfLength * Mathf.Abs(Mathf.Sin(angle));
        return Mathf.Max(0f, RoadWidths(distance).x * .5f - reach - DoverWallClearance);
    }

    private float LimitDoverLane(int index, float distance, float lane, float yaw)
    {
        float outside = -customLayout.InsideSign;
        return outside * Mathf.Min(lane * outside, DoverOuterLaneLimit(index, distance, yaw));
    }

    private float LimitDoverContactLane(int index, float distance, float lane)
    {
        var crash = crashes[index];
        return crash.Active && crash.Cause == CrashCause.FrontTireWear
            ? lane : LimitDoverLane(index, distance, lane, crash.Active ? crash.Yaw : 0f);
    }

    private void LimitDoverTrafficLanes()
    {
        for (int i = 0; i < cars.Length; i++)
        {
            var traffic = trafficCars?[i];
            if (!cars[i].gameObject.activeSelf || iowaRecoveredCars[i].HasValue || crashes[i].Active ||
                traffic?.InPit == true)
                continue;

            float distance = traffic?.TrackDistance ?? sessionDistances[i];
            drivingLanes[i] = LimitDoverLane(i, distance, drivingLanes[i], 0f);
        }
    }

    private void LimitDoverVisuals()
    {
        if (!UsesDoverVenue || SessionRun == null || (raceStart != null && !raceReleased))
            return;

        float outside = -customLayout.InsideSign;
        for (int i = 0; i < cars.Length; i++)
        {
            var car = cars[i];
            var visuals = carVisualLods[i];
            var traffic = isQualifying ? (i == 0 ? qualifying?.Car : null) : trafficCars?[i];
            if (visuals?.Current == null || !car.gameObject.activeSelf || iowaRecoveredCars[i].HasValue ||
                traffic?.InPit == true)
                continue;

            float distance = traffic?.TrackDistance ?? sessionDistances[i];
            Vector3 edge = TrackPoint(distance, outside * RoadWidths(distance).x * .5f, out var forward, out var up);
            Vector3 outward = Vector3.Cross(Vector3.up, forward).normalized * outside;
            Vector3 bankOutward = Vector3.Cross(up, forward).normalized * outside;
            Quaternion toCar = Quaternion.Inverse(car.localRotation);
            Vector3 normal = toCar * outward;
            // Convert horizontal wall clearance to motion along the banked surface.
            Vector3 shift = toCar * bankOutward / Vector3.Dot(bankOutward, outward);
            float wallDistance = Vector3.Dot(edge - car.localPosition, outward) - DoverWallClearance;
            LimitDoverVisual(visuals.Current, normal, shift, wallDistance);
            if (visuals.RearView != null && visuals.RearView.Root.gameObject.activeSelf)
                LimitDoverVisual(visuals.RearView, normal, shift, wallDistance);
        }
    }

    private static void LimitDoverVisual(CarVisual visual, Vector3 normal, Vector3 shift, float wallDistance)
    {
        // Project the suspension pose and each independently steered wheel.
        Vector3 rootNormal = Quaternion.Inverse(visual.Root.localRotation) * normal;
        Vector3 bodyNormal = Quaternion.Inverse(visual.Body.localRotation) * rootNormal;
        float reach = Vector3.Dot(visual.Body.localPosition, rootNormal) +
            DoverBoundsReach(visual.DoverBodyBounds, bodyNormal);
        Matrix4x4 toRoot = visual.Root.worldToLocalMatrix;
        foreach (var renderer in visual.DoverUnsprungRenderers)
        {
            Matrix4x4 meshToRoot = toRoot * renderer.transform.localToWorldMatrix;
            Vector3 meshNormal = meshToRoot.transpose.MultiplyVector(rootNormal);
            float wheelReach = Vector3.Dot(meshToRoot.MultiplyPoint3x4(Vector3.zero), rootNormal) +
                DoverBoundsReach(renderer.localBounds, meshNormal);
            reach = Mathf.Max(reach, wheelReach);
        }
        reach += Vector3.Dot(visual.Root.localPosition, normal);
        if (reach > wallDistance)
            visual.Root.localPosition -= shift * (reach - wallDistance);
    }

    private static float DoverBoundsReach(Bounds bounds, Vector3 normal)
    {
        Vector3 extents = bounds.extents;
        return Vector3.Dot(bounds.center, normal) + extents.x * Mathf.Abs(normal.x) +
            extents.y * Mathf.Abs(normal.y) + extents.z * Mathf.Abs(normal.z);
    }

    private void AdvanceDoverApronLanes()
    {
        if (!UsesDoverVenue || trafficCars == null)
            return;

        float inside = customLayout.InsideSign;
        for (int i = 0; i < trafficCars.Length; i++)
        {
            var car = trafficCars[i];
            if (!onTrack[i] || car.InPit || crashes[i].Active || car.FlatTireLaneBlend > 0f ||
                (!car.ApronEntryActive && !car.ApronExitActive))
                continue;

            float before = drivingDistances[i];
            float depth = inside * drivingLanes[i] - RoadWidths(before).x * .5f;
            // Carry the apron lane with the road width change. The steering limit
            // still governs a driver's move across the apron or onto the track.
            float follow = Mathf.SmoothStep(0f, 1f, depth);
            drivingLanes[i] += (ApronLane(car.TrackDistance) - ApronLane(before)) * follow;
        }
    }

    private void AddDoverVenue()
    {
        foreach (var marker in GetComponentsInChildren<Transform>(true))
        {
            if (marker.name == "Dover Spotter camera")
            {
                HideAuthoredVenueMarker(marker);
                var roof = transform.InverseTransformPoint(marker.position);
                float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, roof);
                var trackPosition = TrackPoint(station, 0f, out _, out _);
                var towardTrack = Vector3.ProjectOnPlane(trackPosition - roof, Vector3.up).normalized;
                iowaSpotterPosition = roof + towardTrack * 8f + Vector3.up;
            }
            else if (marker.name == "Dover scoring pylon")
            {
                HideAuthoredVenueMarker(marker);
                var position = transform.InverseTransformPoint(marker.position);
                var finish = TrackPoint(definition.StartFinishFraction * lapLength, 0f, out _, out _);
                var towardTrack = Vector3.ProjectOnPlane(finish - position, Vector3.up).normalized;
                BuildScoringPylon(position, towardTrack);
            }
        }

        var sites = new (string Name, float Station)[DoverSafetySites.Length];
        for (int i = 0; i < sites.Length; i++)
        {
            var site = DoverSafetySites[i];
            var point = customLayout.ToTrackSpace(new Vector3(site.Position.x, 0f, site.Position.y));
            float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, point);
            sites[i] = (site.Name, station / lapLength);
        }

        AddDoverTeamHaulers();
        AddAuthoredOvalVenue(DoverVenueName, sites, 36071);
    }

    private void AddDoverTeamHaulers()
    {
        const string stallPrefix = "Dover hauler stall ";
        const string garagePrefix = "Dover hauler garage bay ";
        const float seatAboveMarker = .02f;
        var markers = GetComponentsInChildren<Transform>(true);
        var stalls = markers.Where(item => item.name.StartsWith(stallPrefix, StringComparison.Ordinal))
            .ToDictionary(item => item.name.Substring(stallPrefix.Length), StringComparer.Ordinal);
        var garageBays = markers.Where(item => item.name.StartsWith(garagePrefix, StringComparison.Ordinal))
            .ToDictionary(item => item.name.Substring(garagePrefix.Length), StringComparer.Ordinal);
        var asset = Resources.Load<TextAsset>("Startup/DoverTeamHaulerLayout");
        var layout = asset == null ? null : JsonUtility.FromJson<DoverHaulerLayout>(asset.text);
        if (layout?.bays == null)
        {
            Debug.LogError("Dover's measured team-hauler layout is unavailable.");
            return;
        }

        var group = CreateObject("Dover parked haulers", transform).transform;
        var haulers = new List<Transform>(layout.bays.Length);
        var guestPaint = new List<(Color32, Color32)>(layout.bays.Length);
        var random = new System.Random(36);
        // The fit data alternates folded and raised sites for roster assignment
        // while retaining the first authored stall for solo testing.
        foreach (var site in layout.bays)
        {
            string slot = site.stall.ToString("00");
            if (!stalls.TryGetValue(slot, out var stall) || !garageBays.TryGetValue(slot, out var garage))
            {
                Debug.LogWarning($"Dover hauler bay {slot} is missing its baked alignment markers.");
                continue;
            }

            var center = transform.InverseTransformPoint(stall.position);
            var garagePoint = transform.InverseTransformPoint(garage.position);
            var nose = Vector3.ProjectOnPlane(center - garagePoint, Vector3.up).normalized;
            center += nose * site.forwardShiftMeters + Vector3.Cross(nose, Vector3.up) * site.leftShiftMeters;
            center.y += seatAboveMarker;
            var hauler = PlaceTeamHauler(group, site.stall - 1, center, Quaternion.LookRotation(nose), site.liftRaised);
            if (hauler == null)
                continue;
            hauler.name = $"Dover team hauler {slot}";
            haulers.Add(hauler);
            guestPaint.Add((RandomHaulerPaint(random), RandomHaulerPaint(random)));
            if (soloTestSession)
                break;
        }
        foreach (var stall in stalls.Values)
            HideAuthoredVenueMarker(stall);
        venueHaulers = haulers.ToArray();
        venueGuestHaulerPaint = guestPaint.ToArray();
    }

    private float DoverPacePitStation(Vector3 position)
    {
        var source = customLayout.ToSourceSpace(position);
        float bestError = float.PositiveInfinity;
        float bestDistance = 0f;
        float start = 0f;
        for (int i = 0; i < pitRoute.Length; i++)
        {
            var spline = pitRoute[i];
            float fraction = spline.ClosestFraction(source);
            float error = (source - spline.Sample(fraction)).sqrMagnitude;
            if (error < bestError)
            {
                bestError = error;
                bestDistance = start + fraction * pitLengths[i];
            }
            start += pitLengths[i];
        }
        return bestDistance;
    }
}
