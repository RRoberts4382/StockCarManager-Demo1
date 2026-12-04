using UnityEngine;

public sealed partial class TrackPreview
{
    private const string RichmondGisPaceStallResource = "Startup/RichmondGisPaceStall";

    [System.Serializable]
    private sealed class RichmondGisPaceStallLayout
    {
        public Vector3 position;
        public float approachLength, departureLength;
    }

    private RichmondGisPaceStallLayout richmondGisPaceStall;
    private float richmondGisPaceStallLane;

    private void ConfigureRichmondGisPaceStall()
    {
        richmondGisPaceStall = null;
        if (!(UsesRichmondGisPrototype || UsesMichiganGisPrototype) || !importedTrackGeometry || pitTraffic == null)
            return;

        pitTraffic.PaceBayParkingDistance = null;
        RichmondGisPaceStallLayout layout;
        if (UsesMichiganGisPrototype)
        {
            float bay = pitTraffic.RoadStart + 11f;
            layout = new RichmondGisPaceStallLayout
            {
                position = customLayout.ToSourceSpace(SamplePacePitPoint(bay, pitWallSide * 4.25f)),
                approachLength = 10f,
                departureLength = 11f
            };
        }
        else
        {
            var asset = Resources.Load<TextAsset>(RichmondGisPaceStallResource);
            layout = asset == null ? null : JsonUtility.FromJson<RichmondGisPaceStallLayout>(asset.text);
        }
        if (layout == null || !float.IsFinite(layout.position.sqrMagnitude) ||
            !(layout.approachLength > 0f && layout.departureLength > 0f))
        {
            Debug.LogWarning($"{definition.name}: fitted pace-car stall is missing or invalid.", this);
            return;
        }

        TrackPitSpline road = pitRoute[1];
        float fraction = road.ClosestFraction(layout.position);
        float parkingDistance = pitTraffic.RoadStart + fraction * pitTraffic.RoadLength;
        Vector3 position = customLayout.ToTrackSpace(layout.position);
        Vector3 center = SamplePacePitPoint(parkingDistance, 0f);
        Vector3 forward = PitTangent(road, fraction, pitHeights[1], pitHeights[2]);
        Vector3 across = Vector3.Cross(Vector3.up, forward).normalized;
        float lane = Vector3.Dot(position - center, across);
        if (parkingDistance - layout.approachLength < pitTraffic.RoadStart ||
            parkingDistance + layout.departureLength > pitTraffic.RoadEnd ||
            !(lane * pitWallSide > 0f && Mathf.Abs(lane) < definition.pitRoad.widthMeters * .5f))
        {
            Debug.LogWarning($"{definition.name}: pace-car stall and travel path need to fit inside straight pit road.", this);
            return;
        }

        richmondGisPaceStall = layout;
        richmondGisPaceStallLane = lane;
        pitTraffic.PaceBayParkingDistance = parkingDistance;
    }

    private bool PositionRichmondGisPaceStall(float distance, bool formation, bool returning)
    {
        if (richmondGisPaceStall == null)
            return false;

        float parking = pitTraffic.ParkingDistance;
        if (formation)
        {
            const float rollFromRest = 2f;
            float travel = Mathf.Max(0f, distance - parking);
            float blend = Mathf.Clamp01(travel / rollFromRest);
            distance = parking + travel * (blend * (2f - blend));
        }
        if (returning)
            distance = Mathf.Min(distance, parking);
        if (distance < parking - richmondGisPaceStall.approachLength ||
            distance > parking + richmondGisPaceStall.departureLength)
        {
            PositionPitCar(paceCar, distance, isRaceFormation: formation);
            return true;
        }

        var pose = SampleRichmondGisPaceStallPose(distance);
        paceCar.SetLocalPositionAndRotation(pose.position, pose.rotation);
        if (SupportsIowaVenueLighting)
            ApplyIowaVehicleLighting(paceCar, IowaPitLightingLayer);
        return true;
    }

    private Pose SampleRichmondGisPaceStallPose(float distance)
    {
        Vector3 point = CautionPacePitPoint(distance);
        Vector3 forward = CautionPacePitPoint(distance + .2f) - CautionPacePitPoint(distance - .2f);
        return new Pose(point, Quaternion.LookRotation(forward, Vector3.up));
    }

    private float RichmondGisPaceLaneAt(float distance)
    {
        float offset = distance - pitTraffic.ParkingDistance;
        float length = offset < 0f ? richmondGisPaceStall.approachLength : richmondGisPaceStall.departureLength;
        float t = Mathf.Clamp01(1f - Mathf.Abs(offset) / length);
        // Zero slope and curvature at the stall and at both through-lane joins.
        return richmondGisPaceStallLane * (t * t * t * (10f + t * (-15f + 6f * t)));
    }

    private float RichmondGisPaceStallSpeedLimit(float distance, bool returning)
    {
        const float bayTurnSpeed = 3.4f;
        const float initialSpeed = 2.2f;
        const float braking = 2.5f;
        float toStall = pitTraffic.ParkingDistance - distance;
        if (returning)
        {
            float beforeTurn = Mathf.Max(0f, toStall - richmondGisPaceStall.approachLength);
            float approach = Mathf.Sqrt(bayTurnSpeed * bayTurnSpeed + 2f * braking * beforeTurn);
            float stop = Mathf.Sqrt(2f * braking * Mathf.Max(0f, toStall));
            return Mathf.Max(.35f, Mathf.Min(approach, stop));
        }

        if (-toStall >= richmondGisPaceStall.departureLength)
            return float.PositiveInfinity;
        float fromRest = Mathf.Sqrt(initialSpeed * initialSpeed + 2f * braking * Mathf.Abs(toStall));
        return toStall >= 0f ? fromRest : Mathf.Min(bayTurnSpeed, fromRest);
    }
}
