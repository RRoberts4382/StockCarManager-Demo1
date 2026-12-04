using UnityEngine;

public sealed partial class TrackPreview
{
    private readonly System.Collections.Generic.Dictionary<int, IowaResponseTrip> daytonaResponseGates = new();

    [System.Serializable]
    private sealed class DaytonaResponseSpace
    {
        public int gate;
        public bool ambulance;
        public Vector3[] outbound;
    }

    private void AddDaytonaResponseParking(DaytonaResponseSpace[] spaces)
    {
        if (spaces is not { Length: > 0 })
        {
            Debug.LogWarning("Daytona emergency parking placements are missing.", this);
            return;
        }

        for (int i = 0; i < spaces.Length; i++)
        {
            var space = spaces[i];
            if (space?.outbound is not { Length: > 2 } points)
                continue;

            var access = System.Array.ConvertAll(points, customLayout.ToTrackSpace);
            Vector3 forward = access[1] - access[0];
            string label = space.ambulance ? "Daytona staged ambulance" : $"Daytona tow truck {i + 1:00}";
            var vehicle = CreateResponseVehicle(label, access[0], Quaternion.LookRotation(forward, Vector3.up),
                ambulance: space.ambulance, parkedAmbulance: space.ambulance);
            if (space.ambulance)
                continue;

            float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, access[^1]);
            iowaResponseUnits.Add(new IowaResponseUnit(vehicle, space.gate, false, access, station));
        }
    }

    private void BuildDaytonaTowDeliveryTrips(IowaResponseCall response)
    {
        float roadOffset = UsesKansasGisPrototype ? KansasRecoveryRoadOffset : .016f;
        const float rolloutMetres = 10f;
        float apronTransition = UsesKansasGisPrototype ? KansasRecoveryPitTransition
            : UsesRichmondGisRecovery ? RichmondRecoveryPitTransition
            : UsesMichiganGisRecovery ? MichiganRecoveryPitTransition : 0f;
        var pickup = response.Tow;
        var unit = pickup.Unit;
        int car = response.Incident.CarIndex;
        float stall = practiceStallDistances[car];
        // Begin the Kansas turn-in later to clear parked cars in the preceding stall.
        float approachMetres = UsesRoutedPitRecovery ? 14f : 24f;
        float approach = Mathf.Max(0f, stall - approachMetres);
        float entry = pitTraffic.EntryDistance;
        float exit = pitTraffic.ExitDistance;
        float pitEnd = pitTraffic.RouteLength;

        var loaded = new IowaTowPolyline();
        loaded.Add(TrackPoint(pickup.CourseStation - unit.TowVehicleSpacing, pickup.CourseLane, out _, out var tailUp)
            + Vector3.up * roadOffset, tailUp);
        loaded.Add(unit.Vehicle.localPosition, unit.Vehicle.localRotation * Vector3.up);
        bool needsLaneChange = Mathf.Abs(pickup.CourseLane - ApronLane(pickup.CourseStation)) > .3f;
        AppendIowaTowCourse(loaded, pickup.CourseStation, entry - apronTransition, pickup.CourseLane, roadOffset,
            minimumRunUp: needsLaneChange ? 25f : 0f, ignoredWreck: car);
        response.LoadedYardAt = loaded.Length;
        if (UsesRoutedPitRecovery)
            AppendRecoveryPitTransition(loaded, entry, apronTransition, entering: true);

        int arrivalSteps = Mathf.CeilToInt(stall / .5f);
        for (int i = 0; i <= arrivalSteps; i++)
        {
            float distance = stall * i / arrivalSteps;
            float lateral = Mathf.SmoothStep(0f, stallLanes[car], Mathf.InverseLerp(approach, stall - 2f, distance));
            loaded.Add(SamplePacePitPoint(distance, lateral), Vector3.up);
        }

        // Place the trailing car on its assigned stall center when the truck stops.
        float drop = loaded.Length;
        float stopDistance = stall;
        Vector3 stop = SamplePacePitPoint(stall, stallLanes[car]);
        while (loaded.Length - drop < unit.TowVehicleSpacing && stopDistance < pitEnd)
        {
            float target = Mathf.Min(pitEnd, stopDistance + .25f);
            Vector3 next = LeavingStall(target);
            float fraction = Mathf.Clamp01((unit.TowVehicleSpacing - (loaded.Length - drop)) /
                Mathf.Max(.001f, Vector3.Distance(stop, next)));
            stop = Vector3.Lerp(stop, next, fraction);
            stopDistance = Mathf.Lerp(stopDistance, target, fraction);
            loaded.Add(stop, Vector3.up);
            if (fraction < 1f)
                break;
        }
        response.LoadedTow = loaded.Trip(unit);
        response.LoadedTow.Traveled = response.LoadedTow.FirstSegmentLength;

        var empty = new IowaTowPolyline();
        empty.Add(stop, Vector3.up);
        int exitSteps = Mathf.CeilToInt((pitEnd - stopDistance) / .5f);
        for (int i = 1; i <= exitSteps; i++)
        {
            float distance = Mathf.Lerp(stopDistance, pitEnd, i / (float)exitSteps);
            empty.Add(LeavingStall(distance), Vector3.up);
        }
        response.EmptyCourseAt = empty.Length;
        if (UsesRoutedPitRecovery)
        {
            AppendRecoveryPitTransition(empty, exit, apronTransition, entering: false);
            float apron = exit + apronTransition;
            response.EmptyHomeAt = UsesMichiganGisRecovery
                ? AppendMichiganResponseHome(empty, unit, apron, ApronLane(apron))
                : AppendKansasResponseHome(empty, unit, apron, ApronLane(apron));
        }
        else
            response.EmptyHomeAt = AppendDaytonaResponseHome(empty, unit, exit, ApronLane(exit));
        response.EmptyTow = empty.Trip(unit);

        Vector3 LeavingStall(float distance) => SamplePacePitPoint(distance,
            Mathf.SmoothStep(stallLanes[car], 0f, Mathf.InverseLerp(stall, stall + rolloutMetres, distance)));
    }

    private float AppendDaytonaResponseHome(IowaTowPolyline route, IowaResponseUnit unit, float start, float lane)
    {
        float station = unit.ApronStation - 12f;
        AppendIowaTowCourse(route, start, station, lane, .016f);
        float turn = route.Length;
        TrackPoint(station, ApronLane(station), out var forward, out _);

        var access = unit.Access;
        int join = access.Length - 2;
        while (join > 1 && Vector3.Distance(access[join], access[^1]) < 8f)
            join--;
        route.Join(access[join], forward * 13f, (access[join - 1] - access[join]).normalized * 9f);
        for (int i = join - 1; i >= 0; i--)
            route.Add(access[i], Vector3.up);
        return turn;
    }

    private float LimitDaytonaGateTravel(IowaResponseTrip trip, IowaResponseCall response,
        bool returningHome, float stopAt)
    {
        if (!returningHome && trip.AccessLength <= 0f)
            return stopAt;

        float homeAt = (UsesRichmondGisRecovery || UsesMichiganGisRecovery) && trip == response.AmbulanceReturn
            ? response.AmbulanceHomeAt : response.EmptyHomeAt;
        float entry = returningHome ? Mathf.Max(0f, homeAt - 12f) : 0f;
        float leave = AuthoredGateEnd(trip, returningHome);
        if (trip.Traveled >= leave)
            return stopAt;
        if ((!returningHome && stopAt < leave) || trip.Traveled < entry ||
            (daytonaResponseGates.TryGetValue(trip.Unit.GateIndex, out var owner) && owner != trip))
            return Mathf.Min(stopAt, entry);
        daytonaResponseGates[trip.Unit.GateIndex] = trip;
        return stopAt;
    }

    private void ReleaseDaytonaGate(IowaResponseTrip trip, bool returningHome)
    {
        if (trip.Traveled >= AuthoredGateEnd(trip, returningHome) &&
            daytonaResponseGates.TryGetValue(trip.Unit.GateIndex, out var owner) && owner == trip)
            daytonaResponseGates.Remove(trip.Unit.GateIndex);
    }
}
