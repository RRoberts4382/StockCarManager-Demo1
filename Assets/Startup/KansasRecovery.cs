using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string KansasRecoveryResource = "Startup/KansasGisRecoveryRoutes";
    private const float KansasRecoveryRoadOffset = .016f;
    private const float KansasRecoveryPitTransition = 42f;

    [Serializable]
    private sealed class KansasRecoveryLayout
    {
        public KansasRecoverySite[] sites;
    }

    [Serializable]
    private sealed class KansasRecoverySite
    {
        public string name;
        public int gate;
        public KansasRecoveryBay[] bays;
    }

    [Serializable]
    private sealed class KansasRecoveryBay
    {
        public bool ambulance;
        public Vector3[] outbound;
        public Vector3[] homebound;
    }

    private void AddKansasRecoveryStaging()
    {
        var asset = Resources.Load<TextAsset>(KansasRecoveryResource);
        var layout = asset == null ? null : JsonUtility.FromJson<KansasRecoveryLayout>(asset.text);
        if (!ValidKansasRecoveryLayout(layout))
        {
            Debug.LogError("Kansas recovery needs fifteen routed tow bays and one ambulance bay at the paved access sites.", this);
            return;
        }

        int truck = 0;
        foreach (var site in layout.sites)
        foreach (var bay in site.bays)
        {
            var outbound = Array.ConvertAll(bay.outbound, customLayout.ToTrackSpace);
            var forward = Vector3.ProjectOnPlane(outbound[1] - outbound[0], Vector3.up);
            var facing = Quaternion.LookRotation(forward, Vector3.up);
            string label = bay.ambulance ? "Kansas staged ambulance" : $"Kansas tow truck {++truck:00}";
            Transform vehicle = CreateResponseVehicle(label, outbound[0], facing,
                ambulance: bay.ambulance, parkedAmbulance: bay.ambulance);
            if (bay.ambulance)
                continue;
            var homebound = Array.ConvertAll(bay.homebound, customLayout.ToTrackSpace);
            float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, outbound[^1]);
            iowaResponseUnits.Add(new IowaResponseUnit(vehicle, site.gate, false, outbound, station, homebound));
        }
    }

    private static bool ValidKansasRecoveryLayout(KansasRecoveryLayout layout)
    {
        if (layout?.sites is not { Length: >= 3 })
            return false;

        var gates = new HashSet<int>();
        int trucks = 0, ambulances = 0;
        foreach (var site in layout.sites)
        {
            if (site?.bays is not { Length: > 0 } || string.IsNullOrWhiteSpace(site.name) ||
                site.gate <= 0 || !gates.Add(site.gate))
                return false;
            int siteTrucks = 0;
            foreach (var bay in site.bays)
            {
                if (bay == null || !ValidKansasRecoveryPath(bay.outbound) || !ValidKansasRecoveryPath(bay.homebound) ||
                    (bay.outbound[0] - bay.homebound[^1]).sqrMagnitude > .01f)
                    return false;
                if (bay.ambulance)
                    ambulances++;
                else
                    siteTrucks++;
            }
            if (siteTrucks == 0)
                return false;
            trucks += siteTrucks;
        }
        return trucks == 15 && ambulances == 1;
    }

    private static bool ValidKansasRecoveryPath(Vector3[] route)
    {
        if (route is not { Length: >= 3 })
            return false;
        for (int i = 0; i < route.Length; i++)
        {
            if (!float.IsFinite(route[i].sqrMagnitude) ||
                i > 0 && Vector3.ProjectOnPlane(route[i] - route[i - 1], Vector3.up).sqrMagnitude < .000001f)
                return false;
        }
        return true;
    }

    private float AppendKansasResponseHome(IowaTowPolyline route, IowaResponseUnit unit, float start, float lane)
    {
        Vector3[] road = unit.ReturnRoad;
        const float apronLead = 12f;
        float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, road[0]) - apronLead;
        AppendIowaTowCourse(route, start, station, lane, KansasRecoveryRoadOffset);
        float turn = route.Length;
        TrackPoint(station, ApronLane(station), out var forward, out _);
        route.Join(road[0], forward * 13f, (road[1] - road[0]).normalized * 9f);
        for (int i = 1; i < road.Length; i++)
            route.Add(road[i], Vector3.up);
        return turn;
    }

    private void AppendKansasRecoveryPitTransition(IowaTowPolyline route, float attachment, bool entering)
    {
        float pitDistance = entering ? 0f : pitTraffic.RouteLength;
        Vector3 endOfPit = SamplePacePitPoint(pitDistance, 0f);
        float attachmentLane = TrackLaneAtPoint(attachment, endOfPit);
        Vector2 attachmentWidths = RoadWidths(attachment);
        float inside = customLayout.InsideSign;
        float apronFraction = (attachmentLane * inside - attachmentWidths.x * .5f) / attachmentWidths.y;
        Vector3 seamCorrection = endOfPit - (TrackPoint(attachment, attachmentLane, out _, out _) +
            Vector3.up * KansasRecoveryRoadOffset);

        const int steps = 84;
        float start = entering ? attachment - KansasRecoveryPitTransition : attachment;
        for (int i = 1; i <= steps; i++)
        {
            float progress = i / (float)steps;
            float station = start + KansasRecoveryPitTransition * progress;
            float blend = Mathf.SmoothStep(0f, 1f, entering ? progress : 1f - progress);
            Vector2 widths = RoadWidths(station);
            float connectorLane = inside * (widths.x * .5f + apronFraction * widths.y);
            float lane = Mathf.Lerp(ApronLane(station), connectorLane, blend);
            Vector3 point = TrackPoint(station, lane, out _, out var up) + Vector3.up * KansasRecoveryRoadOffset;
            route.Add(point + seamCorrection * blend, Vector3.Lerp(up, Vector3.up, blend));
        }
    }
}
