using UnityEngine;

public sealed partial class TrackPreview
{
    private const float MichiganApronMergeStart = .4125f;
    private const float MichiganApronMergeEnd = .55f;
    private const float MichiganApronMergeMeters = 110f;

    private void SetMichiganApronMergeWindow(TrackPitTraffic.Car car, float start)
    {
        // Open the window as the Turn 2 transition settles onto the backstretch.
        float first = start + Mathf.Repeat(MichiganApronMergeStart * lapLength - start, lapLength);
        car.ApronMergeStart = first;
        car.ApronMergeEnd = first + (MichiganApronMergeEnd - MichiganApronMergeStart) * lapLength;
    }

    private float MichiganApronExitTarget(int index, float distance, TrackPitTraffic.Car car)
    {
        float departure = PitApronLane(distance, car.LastExit);
        if (!car.ApronMergeGranted && distance >= car.ApronMergeStart &&
            distance + MichiganApronMergeMeters <= car.ApronMergeEnd &&
            MichiganApronGapClear(index, distance, Mathf.Abs(departure - LowestLane(distance))))
        {
            car.ApronMergeStart = distance;
            car.ApronMergeEnd = distance + MichiganApronMergeMeters;
            car.ApronMergeGranted = true;
        }

        return MichiganApronMergeLane(distance, car, departure);
    }

    private float MichiganApronMergeLane(float distance, TrackPitTraffic.Car car, float departure)
    {
        if (!car.ApronMergeGranted)
            return departure;
        float progress = (distance - car.ApronMergeStart) / MichiganApronMergeMeters;
        return Mathf.Lerp(departure, LowestLane(distance), QuinticPitBlend(progress));
    }

    private bool MichiganApronGapClear(int index, float distance, float departureInset)
    {
        float speed = SessionRun.CurrentSpeed(index);
        float inside = customLayout.InsideSign;
        for (int other = 0; other < cars.Length; other++)
        {
            if (other == index || !cars[other].gameObject.activeSelf ||
                trafficCars[other] is not { InGarage: false, InPit: false } traffic ||
                traffic is { ApronExitActive: true, ApronMergeGranted: false })
                continue;

            float receiver = LowestLane(traffic.TrackDistance);
            float currentInset = (drivingLanes[other] - receiver) * inside;
            float targetInset = traffic.ApronExitActive ? 0f : (targetLanes[other] - receiver) * inside;
            float clearance = VehicleCollision001.TrackContactWidth(raceCarHalfWidths, index, other) + .35f;
            float inwardEdge = Mathf.Max(currentInset, targetInset) + clearance;
            float outwardEdge = Mathf.Min(currentInset, targetInset) - clearance;
            if (inwardEdge < 0f || outwardEdge > departureInset)
                continue;

            // The racing lane only needs to be free once the car's swept envelope reaches it.
            float overlapDistance = MichiganApronOverlapDistance(departureInset, inwardEdge);
            float gap = Mathf.Repeat(traffic.TrackDistance - distance + lapLength * .5f, lapLength) - lapLength * .5f;
            if (!MichiganApronLongitudinalGapClear(gap, speed, SessionRun.CurrentSpeed(other), overlapDistance))
                return false;
        }
        return true;
    }

    private static float MichiganApronOverlapDistance(float departureInset, float inwardEdge)
    {
        float before = 0f;
        float after = 1f;
        for (int sample = 0; sample < 6; sample++)
        {
            float middle = (before + after) * .5f;
            if (departureInset * (1f - QuinticPitBlend(middle)) > inwardEdge)
                before = middle;
            else
                after = middle;
        }
        return before * MichiganApronMergeMeters;
    }

    private static bool MichiganApronLongitudinalGapClear(float gap, float speed, float trafficSpeed, float overlapDistance)
    {
        // Bound the arrival time across the overlap so a rolling or stopped car can take a gap.
        const float fastAcceleration = 8f;
        const float slowAcceleration = 3.5f;
        const float settleSeconds = .5f;
        const float clearance = 6f;
        speed = Mathf.Clamp(speed, 0f, PrototypeApronSpeed);
        float earlyStart = MichiganApronTravelTime(speed, fastAcceleration, overlapDistance);
        float earlyEnd = MichiganApronTravelTime(speed, fastAcceleration, MichiganApronMergeMeters);
        float fastEndSpeed = Mathf.Min(PrototypeApronSpeed, speed + fastAcceleration * earlyEnd);
        float earlyGap = gap + trafficSpeed * earlyStart - overlapDistance;
        float settledEarlyGap = gap + trafficSpeed * earlyEnd - MichiganApronMergeMeters +
            Mathf.Min(0f, trafficSpeed - fastEndSpeed) * settleSeconds;
        if (Mathf.Min(earlyGap, settledEarlyGap) > clearance)
            return true;

        float lateStart = MichiganApronTravelTime(speed, slowAcceleration, overlapDistance);
        float lateEnd = MichiganApronTravelTime(speed, slowAcceleration, MichiganApronMergeMeters);
        float slowEndSpeed = Mathf.Min(PrototypeApronSpeed, speed + slowAcceleration * lateEnd);
        float lateGap = gap + trafficSpeed * lateStart - overlapDistance;
        float settledLateGap = gap + trafficSpeed * lateEnd - MichiganApronMergeMeters +
            Mathf.Max(0f, trafficSpeed - slowEndSpeed) * settleSeconds;
        // The closest point for a car coming from behind can be inside the crossing.
        float matchGap = lateGap;
        if (trafficSpeed < PrototypeApronSpeed)
        {
            float matchTime = Mathf.Clamp((trafficSpeed - speed) / slowAcceleration, lateStart, lateEnd);
            matchGap = gap + (trafficSpeed - speed - .5f * slowAcceleration * matchTime) * matchTime;
        }
        return Mathf.Max(lateGap, Mathf.Max(settledLateGap, matchGap)) < -clearance;
    }

    private static float MichiganApronTravelTime(float speed, float acceleration, float distance)
    {
        float finalSpeed = Mathf.Sqrt(speed * speed + 2f * acceleration * distance);
        if (finalSpeed <= PrototypeApronSpeed)
            return 2f * distance / Mathf.Max(.01f, speed + finalSpeed);
        float accelerationTime = (PrototypeApronSpeed - speed) / acceleration;
        float accelerationDistance = .5f * (speed + PrototypeApronSpeed) * accelerationTime;
        return accelerationTime + (distance - accelerationDistance) / PrototypeApronSpeed;
    }
}
