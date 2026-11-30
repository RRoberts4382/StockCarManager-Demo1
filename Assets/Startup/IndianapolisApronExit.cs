using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float IndianapolisApronHandoffLength = 30f;
    private IndianapolisApronProfile indianapolisApronProfile;

    private sealed class IndianapolisApronProfile
    {
        internal readonly TrackLayout Layout;
        internal float HandoffOffset;
        internal float HandoffSlope;
        private readonly float[] stations, lanes, slopes;
        private readonly float length;

        internal IndianapolisApronProfile(TrackLayout layout, int controls, float lap, Func<float, float> laneAt)
        {
            Layout = layout;
            length = lap;
            stations = new float[controls + 1];
            lanes = new float[controls + 1];
            slopes = new float[controls + 1];
            for (int i = 0; i < controls; i++)
            {
                stations[i] = layout.ControlFraction(i) * lap;
                lanes[i] = laneAt(stations[i]);
            }
            stations[controls] = lap;
            lanes[controls] = lanes[0];

            // Match adjacent slopes without overshooting either sampled apron center.
            for (int i = 0; i < controls; i++)
            {
                int previous = i == 0 ? controls - 1 : i - 1;
                float before = i == 0 ? lap - stations[previous] : stations[i] - stations[previous];
                float after = stations[i + 1] - stations[i];
                float left = (lanes[i] - lanes[previous]) / before;
                float right = (lanes[i + 1] - lanes[i]) / after;
                if (left * right > 0f)
                {
                    float leftWeight = 2f * after + before;
                    float rightWeight = after + 2f * before;
                    slopes[i] = (leftWeight + rightWeight) / (leftWeight / left + rightWeight / right);
                }
            }
            slopes[controls] = slopes[0];
        }

        internal float Lane(float distance, out float slope)
        {
            float station = Mathf.Repeat(distance, length);
            int index = Array.BinarySearch(stations, station);
            if (index >= 0)
            {
                slope = slopes[index];
                return lanes[index];
            }
            int low = ~index - 1;
            int high = low + 1;
            float span = stations[high] - stations[low];
            float t = (station - stations[low]) / span;
            float change = (lanes[high] - lanes[low]) / span;
            float quadratic = (3f * change - 2f * slopes[low] - slopes[high]) * span;
            float cubic = (slopes[low] + slopes[high] - 2f * change) * span;
            slope = slopes[low] + (2f * quadratic + 3f * cubic * t) * t / span;
            return lanes[low] + (span * slopes[low] + (quadratic + cubic * t) * t) * t;
        }
    }

    private static float IndianapolisPlanCross(Vector3 a, Vector3 b) => a.x * b.z - a.z * b.x;

    private IndianapolisApronProfile GetIndianapolisApronProfile()
    {
        if (indianapolisApronProfile?.Layout == customLayout)
            return indianapolisApronProfile;

        var profile = new IndianapolisApronProfile(customLayout, definition.layoutPoints.Length, lapLength, ApronLane);
        float station = pitTraffic.ExitDistance;
        float lane = pitExitTrackLane;
        float center = profile.Lane(station, out float slope);
        const float probe = .25f;
        Vector3 longitudinal = (TrackPoint(station + probe, lane, out _, out _) -
            TrackPoint(station - probe, lane, out _, out _)) / (2f * probe);
        Vector3 lateral = TrackPoint(station, lane + .5f, out _, out _) -
            TrackPoint(station, lane - .5f, out _, out _);
        Vector3 exitTangent = PitDrivingPosition(pitRoute[2], 1f, 0f, pitHeights[2], pitHeights[3]) -
            PitDrivingPosition(pitRoute[2], 1f - probe / pitLengths[2], 0f, pitHeights[2], pitHeights[3]);
        float divisor = IndianapolisPlanCross(lateral, exitTangent);
        profile.HandoffOffset = lane - center;
        if (Mathf.Abs(divisor) > .0001f)
            profile.HandoffSlope = IndianapolisPlanCross(exitTangent, longitudinal) / divisor - slope;
        indianapolisApronProfile = profile;
        return profile;
    }

    private float IndianapolisApronHoldLane(float distance, float exit)
    {
        var profile = GetIndianapolisApronProfile();
        float lane = profile.Lane(distance, out _);
        // Preserve the position and plan tangent of the authored connector at touchdown.
        float t = Mathf.Clamp01((distance - exit) / IndianapolisApronHandoffLength);
        float remaining = 1f - t;
        return lane + remaining * remaining *
            ((1f + 2f * t) * profile.HandoffOffset + t * IndianapolisApronHandoffLength * profile.HandoffSlope);
    }

    private float IndianapolisApronMergeLane(float distance, TrackPitTraffic.Car car, float departureLane)
    {
        if (!car.ApronMergeGranted)
            return departureLane;
        float t = Mathf.InverseLerp(car.ApronMergeStart, car.ApronMergeEnd, distance);
        float blend = t * t * t * (10f + t * (-15f + 6f * t));
        return Mathf.LerpUnclamped(departureLane, LowestLane(distance), blend);
    }

    private float LimitIndianapolisApronFollowingSpeed(int index, TrackPitTraffic.Car car, float speed, float seconds)
    {
        if (car.InPit ? car.PitDistance < pitTraffic.RoadEnd : !car.ApronExitActive)
            return speed;

        // Include the final pit connector in the following distance. A car
        // accelerating out of it needs to brake before reaching an apron queue.
        float exit = car.InPit ? pitTraffic.ExitDistance : car.LastExit;
        float station = car.InPit ? exit : car.TrackDistance;
        float remaining = car.InPit ? Mathf.Max(0f, pitTraffic.RouteLength - car.PitDistance) : 0f;
        float currentSpeed = SessionRun.CurrentSpeed(index);
        const float minimumGap = VehicleCollision001.ContactLength + 1.2f;
        const float reactionTime = .35f;
        float lookAhead = minimumGap + currentSpeed * reactionTime + currentSpeed * currentSpeed /
            (2f * TrackPitTraffic.PitApproachDeceleration);
        if (remaining >= lookAhead)
            return speed;

        for (int i = 0; i < trafficCars.Length; i++)
        {
            if (i == index || trafficCars[i] is not { InPit: false, InGarage: false } leader || !cars[i].gameObject.activeSelf)
                continue;
            float ahead = Mathf.Repeat(leader.TrackDistance - station, lapLength);
            float gap = remaining + ahead;
            if (gap <= 0f || gap >= lookAhead)
                continue;

            float lane = IndianapolisApronHoldLane(station + ahead, exit);
            if (!car.InPit)
                lane = IndianapolisApronMergeLane(station + ahead, car, lane);
            float lateralClearance = VehicleCollision001.TrackContactWidth(raceCarHalfWidths, index, i) + .25f;
            if (Mathf.Abs(drivingLanes[i] - lane) > lateralClearance)
                continue;

            float leaderSpeed = SessionRun.CurrentSpeed(i);
            float closingDistance = Mathf.Max(0f, currentSpeed - leaderSpeed) * reactionTime;
            if (gap < minimumGap)
                leaderSpeed = Mathf.Max(0f, leaderSpeed - 1.5f * (minimumGap - gap));
            speed = Mathf.Min(speed, TrackPitTraffic.ApproachLimit(leaderSpeed, gap - minimumGap - closingDistance, seconds));
        }
        return speed;
    }

    private float IndianapolisApronExitTarget(int index, float distance, TrackPitTraffic.Car car)
    {
        float departureLane = IndianapolisApronHoldLane(distance, car.LastExit);
        if (!car.ApronMergeGranted)
        {
            float speed = Mathf.Max(1f, SessionRun.CurrentSpeed(index));
            float seconds = Mathf.Abs(departureLane - LowestLane(distance)) / ApronMergeLateralSpeed + .75f;
            float end = distance + speed * seconds;
            if (end > car.ApronMergeEnd)
                FindApronStraight(car, car.ApronMergeEnd + 5f);
            if (distance >= car.ApronMergeStart && end <= car.ApronMergeEnd && ApronGapClear(index, distance, seconds))
            {
                car.ApronMergeStart = distance;
                car.ApronMergeEnd = end;
                car.ApronMergeGranted = true;
            }
        }
        return IndianapolisApronMergeLane(distance, car, departureLane);
    }
}
