using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class TrackPreview
{
    // Southern National's independent through lanes share this driving elevation.
    private const float IndependentPitInfieldHeight = .53f;
    private const float IndependentPitStallHeight = .58f;
    private const float IndependentPitSectionSeparation = 1f;
    private float alternatePitRoadHeight;
    private (Vector3 Center, Vector3 Forward)[] independentPitStallSetups;

    private void DrawIndependentPitRoads(TrackPitRoad back, Material pavement)
    {
        TrackPitRoadSection front = back.frontstretch;
        var backEntrance = new TrackPitSpline(back.entrance);
        var backRoad = new TrackPitSpline(back.points);
        var backDeparture = new TrackPitSpline(back.exit);
        var frontEntrance = new TrackPitSpline(front.entrance);
        var frontRoad = new TrackPitSpline(front.points);
        var frontDeparture = new TrackPitSpline(front.exit);

        // Keep separate physical samples. The small gap separates the two station ranges in the pit controller.
        var roads = new TrackPitSpline(backRoad, frontRoad, IndependentPitSectionSeparation);
        float scale = Vector3.Distance(customLayout.ToTrackSpace(Vector3.zero), customLayout.ToTrackSpace(Vector3.right));
        float backEntryStation = PitAttachment(backEntrance.Sample(0f));
        float frontEntryStation = PitAttachment(frontEntrance.Sample(0f));
        float backExitStation = PitAttachment(backDeparture.Sample(1f));
        float frontExitStation = PitAttachment(frontDeparture.Sample(1f));
        float roadHeight = IndependentPitInfieldHeight - PitSurfaceLift;
        float backEntryHeight = ApronHeight(backEntryStation);
        float frontExitHeight = ApronHeight(frontExitStation);

        pitRoute = new[] { backEntrance, roads, frontDeparture };
        pitLengths = new[] { backEntrance.Length * scale, roads.Length * scale, frontDeparture.Length * scale };
        pitHeights = new[] { backEntryHeight, roadHeight, roadHeight, frontExitHeight };
        pitRoadOutside = false;
        alternatePitRoadHeight = roadHeight;
        bristolFrontEntry = frontEntrance;
        bristolBackExit = backDeparture;
        bristolFrontEntryHeight = ApronHeight(frontEntryStation);
        bristolBackExitHeight = ApronHeight(backExitStation);
        bristolFrontEntryLane = ApronLane(frontEntryStation);
        bristolBackExitLane = ApronLane(backExitStation);
        bristolBackExitTrackDistance = backExitStation;
        bristolBackExitLength = backDeparture.Length * scale;
        pitEntryTrackLane = ApronLane(backEntryStation);
        pitExitTrackLane = ApronLane(frontExitStation);
        bristolBackLeave = pitLengths[0] + backRoad.Length * scale;
        bristolFrontJoin = bristolBackLeave + IndependentPitSectionSeparation * scale;

        pitTraffic = new TrackPitTraffic(lapLength, backEntryStation, frontExitStation,
            pitLengths[0], pitLengths[1], pitLengths[2], back, recoverStoppedQueueOverlap: true);
        pitTraffic.ConfigureSplitRoad(frontEntryStation, bristolFrontJoin, bristolBackLeave, backExitStation,
            bristolBackExitLength, frontEntrance.Length * scale, independentRoads: true);

        const int progressSamples = 128;
        var backProgress = new float[progressSamples + 1];
        var frontProgress = new float[progressSamples + 1];
        for (int i = 0; i <= progressSamples; i++)
        {
            float fraction = i / (float)progressSamples;
            float backDistance = bristolBackLeave * fraction;
            var backPoint = backDistance <= pitLengths[0]
                ? backEntrance.Sample(backDistance / pitLengths[0])
                : backRoad.Sample((backDistance - pitLengths[0]) / (backRoad.Length * scale));
            backProgress[i] = PitAttachment(backPoint);

            float frontRoadLength = frontRoad.Length * scale;
            float frontDistance = (frontRoadLength + pitLengths[2]) * fraction;
            var frontPoint = frontDistance <= frontRoadLength
                ? frontRoad.Sample(frontDistance / frontRoadLength)
                : frontDeparture.Sample((frontDistance - frontRoadLength) / pitLengths[2]);
            frontProgress[i] = PitAttachment(frontPoint);
        }
        pitTraffic.SetIndependentRoadProgress(backProgress, frontProgress);

        // Blender supplies the actual pavement. These ribbons supply the map outlines.
        DrawPitRibbon("Backstretch pit entrance", backEntrance, back.widthMeters, pavement, backEntryHeight,
            roadHeight, useDrivingPath: true, mapEntryStation: backEntryStation);
        DrawPitRibbon("Backstretch pit road", backRoad, back.widthMeters, pavement, roadHeight, roadHeight);
        DrawPitRibbon("Backstretch pit exit", backDeparture, back.widthMeters, pavement, roadHeight,
            bristolBackExitHeight, useDrivingPath: true, mapExitStation: backExitStation);
        DrawPitRibbon("Frontstretch pit entrance", frontEntrance, back.widthMeters, pavement, bristolFrontEntryHeight,
            roadHeight, useDrivingPath: true, mapEntryStation: frontEntryStation);
        DrawPitRibbon("Frontstretch pit road", frontRoad, back.widthMeters, pavement, roadHeight, roadHeight);
        DrawPitRibbon("Frontstretch pit exit", frontDeparture, back.widthMeters, pavement, roadHeight,
            frontExitHeight, useDrivingPath: true, mapExitStation: frontExitStation);

        practiceStallPositions = new Vector3[cars.Length];
        practiceStallDistances = new float[cars.Length];
        trafficCars = new TrackPitTraffic.Car[cars.Length];
        for (int i = 0; i < cars.Length; i++)
            trafficCars[i] = pitTraffic.CreateTrackCar(lapLength * i / cars.Length);

        float ApronHeight(float station) => TrackPoint(station, ApronLane(station), out _, out _).y - PitSurfaceLift;
    }

    private void AssignIndependentPracticeStalls(IReadOnlyList<SessionCarResult> entries)
    {
        var back = definition.pitRoad;
        if (!IndependentPitTeamAssignment.TryAssign(back, entries, out bool[] frontByCar))
            throw new InvalidOperationException("The practice teams do not fit the two pit roads.");

        // The team's equipment and crew use the original setup path through the fixed stalls.
        TrackPitSpline setupPath = back.stallSetupPath is { Length: > 1 } &&
            back.frontstretch.stallSetupPath is { Length: > 1 }
            ? new TrackPitSpline(new TrackPitSpline(back.stallSetupPath),
                new TrackPitSpline(back.frontstretch.stallSetupPath), IndependentPitSectionSeparation)
            : null;
        independentPitStallSetups = setupPath == null ? null : new (Vector3, Vector3)[cars.Length];

        int backIndex = 0, frontIndex = 0;
        for (int i = 0; i < cars.Length; i++)
        {
            bool usesFront = frontByCar[i];
            TrackPitPoint mark = usesFront ? back.frontstretch.stalls[frontIndex++] : back.stalls[backIndex++];
            Vector3 source = TrackPitSpline.Position(mark);
            float fraction = pitRoute[1].ClosestFraction(source);
            practiceStallDistances[i] = pitLengths[0] + fraction * pitLengths[1];
            Vector3 position = customLayout.ToTrackSpace(source);
            position.y = setupPath == null ? IndependentPitInfieldHeight : IndependentPitStallHeight;
            practiceStallPositions[i] = position;
            if (setupPath != null)
            {
                float setupFraction = setupPath.ClosestFraction(source);
                Vector3 center = customLayout.ToTrackSpace(setupPath.Sample(setupFraction));
                center.y = IndependentPitStallHeight;
                Vector3 forward = (setupPath.Sample(setupFraction + .005f) -
                    setupPath.Sample(setupFraction - .005f)).normalized;
                independentPitStallSetups[i] = (center, forward);
            }
        }
    }

    private Vector3 IndependentPitStallApproachHeight(Vector3 position, TrackPitTraffic.Car traffic, float lane)
    {
        if (independentPitStallSetups == null || traffic == null || stallLanes == null ||
            (uint)traffic.FieldIndex >= (uint)stallLanes.Length)
            return position;

        float stallLane = stallLanes[traffic.FieldIndex];
        float laneEdge = Mathf.Sign(stallLane) * definition.pitRoad.widthMeters * .5f;
        float blend = Mathf.InverseLerp(laneEdge, stallLane, lane);
        position.y = Mathf.SmoothStep(position.y, IndependentPitStallHeight, blend);
        return position;
    }
}

internal static class IndependentPitTeamAssignment
{
    internal static bool TryAssign(TrackPitRoad back, IReadOnlyList<SessionCarResult> entries, out bool[] frontByCar)
    {
        frontByCar = new bool[entries.Count];
        int frontCapacity = back.frontstretch.stalls.Length;
        int backCapacity = back.stalls.Length;
        var teams = entries.Select((entry, index) => (entry.teamName, Index: index))
            .GroupBy(entry => entry.teamName, StringComparer.OrdinalIgnoreCase)
            .Select(team => team.Select(entry => entry.Index).ToArray()).ToArray();
        if (teams.Length == 0 || teams[0].Length > frontCapacity) return false;

        // Prefer the player team's frontstretch bay and the earliest rostered teams that fit with it.
        // Search by team size so a team's entries can never be split between the two roads.
        var remaining = new Dictionary<(int Team, int Front), bool>();
        if (!Fits(1, teams[0].Length)) return false;
        foreach (int car in teams[0]) frontByCar[car] = true;
        int frontCount = teams[0].Length;
        for (int team = 1; team < teams.Length; team++)
        {
            int next = frontCount + teams[team].Length;
            if (next > frontCapacity || !Fits(team + 1, next)) continue;
            foreach (int car in teams[team]) frontByCar[car] = true;
            frontCount = next;
        }
        return true;

        bool Fits(int team, int used)
        {
            if (team == teams.Length) return entries.Count - used <= backCapacity;
            if (remaining.TryGetValue((team, used), out bool found)) return found;
            int next = used + teams[team].Length;
            bool fits = next <= frontCapacity && Fits(team + 1, next) || Fits(team + 1, used);
            remaining[(team, used)] = fits;
            return fits;
        }
    }

}
