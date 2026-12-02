using System;
using UnityEngine;

internal sealed partial class TrackPitTraffic
{
    private const float BayEntrySpeed = 2.8f;
    private const float BayReverseSpeed = 2.2f;
    private const float BayAcceleration = 2.5f;
    private const float BayGap = 3.6f;
    private const float BayGateTolerance = .003f;
    private PitBay[] pitBays;

    internal enum BayPhase { None, Entering, Parked, Reversing, Aligned }

    private sealed class PitBay
    {
        internal PerpendicularPitPath Arrival;
        internal PerpendicularPitPath Reverse;
    }

    private PitBay BayFor(Car car) =>
        pitBays != null && (uint)car.FieldIndex < (uint)pitBays.Length ? pitBays[car.FieldIndex] : null;

    internal bool AtServiceStall(Car car, float station) => car.InPit &&
        (BayFor(car) != null ? car.StallPhase == BayPhase.Parked : car.PitDistance == station);

    internal bool PassedServiceStall(Car car, float station) => BayFor(car) is { } bay && station == stalls[car.FieldIndex]
        ? car.StallPhase is BayPhase.Reversing or BayPhase.Aligned ||
            car.StallPhase == BayPhase.None && car.PitDistance > bay.Arrival.StartDistance + BayGateTolerance
        : car.PitDistance > station;

    private float BayApproachTarget(Car car, PitBay bay) =>
        car.PitDistance > bay.Arrival.StartDistance + BayGateTolerance
            ? float.PositiveInfinity : bay.Arrival.StartDistance;

    internal void ConfigurePerpendicularStalls(PerpendicularPitStalls layout)
    {
        if (layout?.enabled != true) return;
        pitBays = new PitBay[field.Length];
        for (int i = 0; i < field.Length; i++)
        {
            var specific = layout.OverrideFor(i);
            if (specific?.parallel == true) continue;
            float station = stalls[i];
            float lane = stallLanes[i];
            float travelLane = ThroughLaneAt(station);
            float arrivalRadius = specific?.arrivalRadiusMeters > 0f ? specific.arrivalRadiusMeters : layout.turnRadiusMeters;
            float reverseRadius = specific?.reverseRadiusMeters > 0f ? specific.reverseRadiusMeters : layout.turnRadiusMeters;
            var bay = new PitBay
            {
                Arrival = new PerpendicularPitPath(station, lane, travelLane, arrivalRadius),
                Reverse = new PerpendicularPitPath(station, lane, travelLane, reverseRadius)
            };
            if (Mathf.Abs(lane - travelLane) <= RearAxleHeading.CenterToRearAxle ||
                bay.Arrival.StartDistance < PitRoadStart(field[i]) || bay.Reverse.StartDistance < PitRoadStart(field[i]) ||
                station >= RoadEnd)
                throw new ArgumentException($"Perpendicular stall {i + 1} needs more paved approach or stall depth.");
            pitBays[i] = bay;
            Car car = field[i];
            if (car.InPit && car.PitDistance == station)
            {
                car.StallPhase = BayPhase.Parked;
                car.BayTravel = bay.Arrival.Length;
                car.PitYaw = bay.Arrival.Sample(car.BayTravel).Yaw;
                car.BayScoringFloor = station;
            }
        }
    }

    private bool TryAdvanceBay(Car car, float seconds, float trackSpeed, float stopAt, Action beforeMovement)
    {
        var bay = BayFor(car);
        if (bay == null) return false;
        float stall = stalls[car.FieldIndex];
        bool startingReverse = false;
        switch (car.StallPhase)
        {
            case BayPhase.None:
                if (stopAt != stall || Mathf.Abs(car.PitDistance - bay.Arrival.StartDistance) > BayGateTolerance)
                    return false;
                if (!BayWindowClear(car, bay.Arrival, reverse: false)) return true;
                car.StallPhase = BayPhase.Entering;
                car.BayTravel = 0f;
                break;
            case BayPhase.Parked:
                if (stopAt == stall) return true;
                car.WaitingForStallDeparture = !BayWindowClear(car, bay.Reverse, reverse: true);
                if (car.WaitingForStallDeparture) return true;
                car.StallPhase = BayPhase.Reversing;
                car.BayTravel = bay.Reverse.Length;
                startingReverse = true;
                break;
            case BayPhase.Aligned:
                car.StallPhase = BayPhase.None;
                return false;
        }

        bool reversing = car.StallPhase == BayPhase.Reversing;
        var path = reversing ? bay.Reverse : bay.Arrival;
        float remaining = reversing ? car.BayTravel : path.Length - car.BayTravel;
        float limit = Mathf.Min(trackSpeed, reversing ? BayReverseSpeed : BayEntrySpeed);
        float speed = Mathf.Min(Mathf.MoveTowards(car.ActualPitSpeed, limit, BayAcceleration * seconds),
            ApproachLimit(0f, remaining, seconds));
        float travel = Mathf.Min(remaining, speed * seconds);
        if (remaining - travel < .001f) travel = remaining;
        float next = car.BayTravel + (reversing ? -travel : travel);

        for (int i = 1; i <= 4; i++)
        {
            float fraction = i * .25f;
            var point = path.Sample(Mathf.Lerp(car.BayTravel, next, fraction));
            if (BayPoseClear(car, path.Sample(car.BayTravel), point, predictionOffset + seconds * fraction)) continue;
            car.ActualPitSpeed = 0f;
            if (startingReverse)
            {
                car.StallPhase = BayPhase.Parked;
                car.BayTravel = bay.Arrival.Length;
                car.WaitingForStallDeparture = true;
            }
            return true;
        }

        if (startingReverse) beforeMovement?.Invoke();
        var pose = path.Sample(next);
        car.BayTravel = next;
        car.PitDistance = pose.Distance;
        car.PitLane = pose.Lane;
        car.PitYaw = pose.Yaw;
        car.BayScoringFloor = Mathf.Max(car.BayScoringFloor, pose.Distance);
        car.Odometer += travel;
        car.ActualPitSpeed = travel < remaining ? speed : 0f;
        if (travel >= remaining)
            car.StallPhase = reversing ? BayPhase.Aligned : BayPhase.Parked;
        return true;
    }

    private bool BayWindowClear(Car car, PerpendicularPitPath path, bool reverse)
    {
        float start = path.StartDistance;
        float end = stalls[car.FieldIndex];
        foreach (var other in field)
        {
            if (SameCar(other, car) || !SamePitRoute(car, other) || ParkedInStall(other) || other.InGarage)
                continue;
            var otherPath = ReservedBayPath(other);
            bool aheadOrReversing = other.StallPhase != BayPhase.Entering || other.PitDistance >= car.PitDistance;
            if (otherPath != null && (reverse || aheadOrReversing) &&
                otherPath.StartDistance <= end + BayGap && stalls[other.FieldIndex] >= start - BayGap)
                return false;

            // Give through traffic, including cars that just aligned after
            // reversing, priority before granting a new reverse maneuver.
            float gap = start - other.PitDistance;
            float approach = PredictedSpeed(other);
            if (reverse && other.PitDistance <= end + BayGap &&
                (gap <= BayGap || approach > .1f && gap <= BayGap + approach * (path.Length / BayReverseSpeed + 1.5f)))
                return false;
        }

        // Check stationary neighbors for the whole maneuver. A gap between
        // stripe centres is insufficient when the nose swings across a box.
        int samples = Mathf.CeilToInt(path.Length / .15f);
        for (int sample = 0; sample <= samples; sample++)
        {
            var point = path.Sample(path.Length * sample / samples);
            foreach (var other in field)
            {
                if (SameCar(other, car) || !SamePitRoute(car, other) || !ParkedInStall(other)) continue;
                if (PitFootprint.Overlaps(other.PitDistance - point.Distance, other.PitLane - point.Lane,
                    point.Yaw, other.PitYaw, .12f)) return false;
            }
        }
        return true;
    }

    private PerpendicularPitPath ReservedBayPath(Car car) => car.StallPhase switch
    {
        BayPhase.Entering => BayFor(car)?.Arrival,
        BayPhase.Reversing => BayFor(car)?.Reverse,
        _ => null
    };

    private float LimitForBayReservation(Car car, float speed, float seconds)
    {
        if (pitBays == null) return speed;
        foreach (var other in field)
        {
            if (SameCar(other, car) || !SamePitRoute(car, other) || ReservedBayPath(other) is not { } path ||
                car.PitDistance >= other.PitDistance) continue;
            float hold = (other.StallPhase == BayPhase.Entering ? other.PitDistance : path.StartDistance) - BayGap;
            speed = Mathf.Min(speed, ApproachLimit(0f, Mathf.Max(0f, hold - car.PitDistance), seconds));
        }
        return speed;
    }

    private bool BayPoseClear(Car car, (float Distance, float Lane, float Yaw) previous,
        (float Distance, float Lane, float Yaw) point, float seconds)
    {
        var before = BayWorldPose(car, previous);
        var pose = BayWorldPose(car, point);
        foreach (var other in AvoidanceField)
        {
            if (SameCar(other, car) || other.InGarage) continue;
            // Bay maneuvers share a short, clearance-checked step. Use the
            // committed pose of a neighboring maneuver so two yielding cars
            // cannot block each other on movement neither has made.
            bool bayPose = TryPredictBayPose(field[other.FieldIndex], 0f, out var prediction);
            Vector3 position = bayPose ? prediction.Position : PredictFromStepStart(other, seconds);
            Vector3 delta = position - pose.Position;
            if (Mathf.Abs(delta.y) >= 1.5f || delta.sqrMagnitude > 16f) continue;
            float heading = bayPose ? prediction.Heading : HeadingAtStepStart(other);
            float clearance = PitFootprint.Clearance(delta.z, delta.x, pose.Heading, heading, .10f);
            if (clearance >= 0f) continue;
            if (PitFootprint.Overlaps(delta.z, delta.x, pose.Heading, heading)) return false;
            Vector3 old = position - before.Position;
            float previousClearance = PitFootprint.Clearance(old.z, old.x, before.Heading, heading, .10f);
            if (clearance <= previousClearance) return false;
        }
        return true;
    }

    internal bool TryPredictBayPose(Car car, float seconds, out (Vector3 Position, float Heading) pose)
    {
        pose = default;
        if (!car.InPit || car.StallPhase == BayPhase.None || BayFor(car) is not { } bay || RoutePosition == null)
            return false;
        var path = car.StallPhase is BayPhase.Reversing or BayPhase.Aligned ? bay.Reverse : bay.Arrival;
        float travel = car.StallPhase switch
        {
            BayPhase.Entering => car.BayTravel + BayEntrySpeed * seconds,
            BayPhase.Reversing => car.BayTravel - BayReverseSpeed * seconds,
            _ => car.BayTravel
        };
        pose = BayWorldPose(car, path.Sample(travel));
        return true;
    }

    private (Vector3 Position, float Heading) BayWorldPose(Car car, (float Distance, float Lane, float Yaw) point)
    {
        Vector3 tangent = RoutePosition(car, point.Distance + .05f, point.Lane) -
            RoutePosition(car, point.Distance - .05f, point.Lane);
        return (RoutePosition(car, point.Distance, point.Lane), Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg + point.Yaw);
    }
}
