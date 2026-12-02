using System;
using System.IO;
using UnityEngine;

public sealed partial class TrackPreview
{
    internal const int AceSpeedwayTrackId = 43;
    private const int AceSpeedwayBakedTrackId = 44;
    private const float AcePitApproachBraking = .9f * 9.80665f;
    private const string AcePitStallDeck = "Pit stall deck asphalt";
    private const string AceEmergencyPavement = "Ace emergency access asphalt";
    private const float AcePitDeckOverlap = .045f;
    private AceSpeedwayLayout aceSpeedwayLayout;

    internal static bool IsAceSpeedway(int trackId) => trackId is AceSpeedwayTrackId or AceSpeedwayBakedTrackId;

    private bool UsesAceSpeedwayLayout => customLayout != null && IsAceSpeedway(definition.id);

    [Serializable]
    private sealed class AceSpeedwayLayout
    {
        public float stallDeckWidthMeters;
        public float pitApproachStartLapFraction;
        public AceSpeedwayWallSection[] stallWallSections;
        public AceSpeedwayWallSection[] dividerSections;
        public AceSpeedwayWallSection[] outerWallOpenings;
        public AceSpeedwayWallSection[] infieldWallSections;
        public AceSpeedwayAccessRoad[] emergencyAccessRoads;
    }

    [Serializable]
    private sealed class AceSpeedwayWallSection
    {
        public float start;
        public float end;
        public float offsetFromApronMeters;
    }

    [Serializable]
    private sealed class AceSpeedwayAccessRoad
    {
        public bool meetOutsideEdge;
        public TrackLayoutPoint[] points;
    }

    private AceSpeedwayLayout GetAceSpeedwayLayout()
    {
        if (aceSpeedwayLayout != null)
            return aceSpeedwayLayout;
        var data = Resources.Load<TextAsset>("Startup/AceSpeedwayLayout");
        var layout = data == null ? null : JsonUtility.FromJson<AceSpeedwayLayout>(data.text);
        if (layout == null || !(layout.stallDeckWidthMeters > 0f) || !float.IsFinite(layout.stallDeckWidthMeters))
            throw new InvalidDataException("Ace Speedway is missing its measured pit deck and barrier layout.");
        CheckAceWallSections(layout.stallWallSections, "pit stall wall", required: true);
        CheckAceWallSections(layout.dividerSections, "pit divider", required: true);
        CheckAceWallSections(layout.outerWallOpenings, "outside wall openings");
        CheckAceWallSections(layout.infieldWallSections, "infield wall");
        aceSpeedwayLayout = layout;
        return layout;
    }

    private static void CheckAceWallSections(AceSpeedwayWallSection[] sections, string name, bool required = false)
    {
        if (required && (sections == null || sections.Length == 0))
            throw new InvalidDataException($"Ace Speedway has no {name} sections.");
        if (sections == null)
            return;
        float previous = 0f;
        foreach (var run in sections)
        {
            if (run == null || !(run.start >= previous && run.end > run.start && run.end <= 1f))
                throw new InvalidDataException($"Ace Speedway {name} sections must be ordered, disjoint fractions.");
            previous = run.end;
        }
    }

    private void ConfigureAcePitApproach(float entryDistance)
    {
        float start = GetAceSpeedwayLayout().pitApproachStartLapFraction * lapLength;
        if (!(start > 0f && start < entryDistance))
            throw new InvalidDataException("Ace Speedway pit approach must start at the backstretch tangent before pit entry.");
        pitTraffic.EntryApproachStart = start;
        pitTraffic.EntryAlignmentSpeed = AcePitAlignmentSpeed;
    }

    private float AcePitAlignmentSpeed(TrackPitTraffic.Car car, float seconds)
    {
        int index = car.FieldIndex;
        if (index < 0)
            return float.PositiveInfinity;
        float entry = car.NextEntry;
        float crossing = Mathf.Abs(drivingLanes[index] - PitApproachLane(index, car.TrackDistance, entry));
        if (crossing <= .25f)
            return float.PositiveInfinity;

        // Brake early enough to reserve the distance needed to cross the racing lanes,
        // with room left to settle on the apron before reaching the pit mouth.
        const float settlingRoom = 3f;
        const float minimumRollingSpeed = 3f;
        float remaining = entry - car.TrackDistance;
        float crossingSeconds = crossing / VehicleBehavior003.MaximumLateralSpeed + .35f;
        float crossingSpeed = Mathf.Max(minimumRollingSpeed, (remaining - settlingRoom) / crossingSeconds);
        return Mathf.Min(crossingSpeed, TrackPitTraffic.ApproachLimit(0f, remaining, seconds));
    }

    private void AddAceSpeedwayPitWorkArea(TrackPitSpline spline, TrackPitRoad pit, Material asphalt,
        float roadStart, float roadEnd)
    {
        var layout = GetAceSpeedwayLayout();
        var near = new Vector3[PitRibbonSegments + 1];
        var far = new Vector3[PitRibbonSegments + 1];
        float edge = pit.widthMeters * .5f;
        float stallEdge = edge + layout.stallDeckWidthMeters;
        for (int i = 0; i <= PitRibbonSegments; i++)
        {
            float fraction = i / (float)PitRibbonSegments;
            var (center, side) = PitCrossSection(fraction);
            // Both strips use this through-lane cross section at the shared edge.
            near[i] = center + side * edge;
            far[i] = center + side * (stallEdge + AcePitDeckOverlap);
        }
        AddIndianapolisStrip(AcePitStallDeck, asphalt, near, far, loop: false);
        if (UsesAcePerpendicularStalls)
            AddAcePerpendicularPitPads(spline, asphalt, roadStart, roadEnd, stallEdge);

        if (UsesAceApprovedLayout)
            return;

        Material wall = MakeMaterial(new Color32(222, 223, 218, 255));
        AddWalls("Pit stall side wall", layout.stallWallSections, stallEdge);
        AddWalls("Pit road apron divider", layout.dividerSections, -edge);

        (Vector3 Center, Vector3 Side) PitCrossSection(float fraction) =>
            (PitPosition(spline, fraction, roadStart, roadEnd), Vector3.Cross(Vector3.up,
                PitTangent(spline, fraction, roadStart, roadEnd)).normalized * pitWallSide);

        void AddWalls(string name, AceSpeedwayWallSection[] sections, float offset)
        {
            for (int section = 0; section < sections.Length; section++)
            {
                var run = sections[section];
                string meshName = sections.Length == 1 ? name : $"{name} {section + 1}";
                AddAceWallRun(meshName, wall, run.start, run.end, pitLengths[1], .28f, .82f, fraction =>
                {
                    var (center, side) = PitCrossSection(fraction);
                    return (center + side * offset, side * Mathf.Sign(offset));
                });
            }
        }
    }

    private bool AceOutsideWallOpenAt(float station)
    {
        float fraction = Mathf.Repeat(station, lapLength) / lapLength;
        return Array.Exists(GetAceSpeedwayLayout().outerWallOpenings ?? Array.Empty<AceSpeedwayWallSection>(),
            opening => fraction > opening.start && fraction < opening.end);
    }

    private void AddAceSpeedwayOutsideWall(Material concrete)
    {
        float start = 0f;
        foreach (var opening in GetAceSpeedwayLayout().outerWallOpenings)
        {
            AddRun(start, opening.start);
            if (UsesAceApprovedLayout)
            {
                Vector3 first = IndianapolisOuterEdge(opening.start * lapLength, out var firstOutward);
                Vector3 last = IndianapolisOuterEdge(opening.end * lapLength, out var lastOutward);
                // Centre the gate posts on the thickness of the adjacent wall.
                AddAceServiceGate("Ace outer backstretch gate", first + firstOutward * .20f,
                    last + lastOutward * .20f);
            }
            start = opening.end;
        }
        AddRun(start, 1f);

        void AddRun(float first, float last) =>
            AddAceWallRun("Outside track wall", concrete, first, last, lapLength, .40f, .87f, fraction =>
            {
                Vector3 point = IndianapolisOuterEdge(fraction * lapLength, out var outward);
                return (point, outward);
            });
    }

    private void AddAceSpeedwayInfieldBarriers(IndianapolisTerrainGrid terrain)
    {
        if (UsesAceApprovedLayout)
        {
            AddAceApprovedWallsAndGate(terrain);
            return;
        }
        var runs = GetAceSpeedwayLayout().infieldWallSections;
        if (runs == null || runs.Length == 0)
            return;
        Material concrete = MakeMaterial(new Color32(222, 223, 218, 255));
        foreach (var run in runs)
        {
            if (!(run.offsetFromApronMeters >= 0f) || !float.IsFinite(run.offsetFromApronMeters))
                throw new InvalidDataException("Ace Speedway infield barrier offsets must be beyond the apron.");
            AddAceWallRun("Infield perimeter wall", concrete, run.start, run.end, lapLength, .28f, .82f, fraction =>
            {
                float station = fraction * lapLength;
                float side = customLayout.InsideSign;
                Vector2 widths = RoadWidths(station);
                Vector3 apronEdge = TrackPoint(station, side * (widths.x * .5f + widths.y), out var forward, out _);
                Vector3 inward = Vector3.Cross(Vector3.up, forward).normalized * side;
                Vector3 point = apronEdge + inward * run.offsetFromApronMeters;
                Vector3 source = customLayout.ToSourceSpace(point);
                point.y = terrain.HeightAt(source.x, source.z);
                return (point, inward);
            });
        }
    }

    private void AddAceWallRun(string name, Material material, float start, float end, float length, float thickness,
        float height, Func<float, (Vector3 Center, Vector3 Side)> crossSection)
    {
        if (end <= start)
            return;

        int samples = Mathf.Max(2, Mathf.CeilToInt((end - start) * length / .4f) + 1);
        var line = new Vector3[samples];
        var normals = new Vector3[samples];
        for (int i = 0; i < samples; i++)
        {
            float station = Mathf.Lerp(start, end, i / (float)(samples - 1));
            (line[i], normals[i]) = crossSection(station);
        }
        AddIndianapolisWall(name, material, line, normals, thickness, -.09f, height, loop: false);
    }

    private void AddAceSpeedwayEmergencyAccess(Material asphalt)
    {
        var roads = GetAceSpeedwayLayout().emergencyAccessRoads;
        if (roads == null)
            return;
        foreach (var road in roads)
        {
            var points = road?.points;
            if (points == null || points.Length < 2)
                throw new InvalidDataException("Ace Speedway emergency access needs at least two pavement sections.");
            var centers = new Vector3[points.Length];
            var left = new Vector3[points.Length];
            var right = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var point = points[i];
                if (point == null || !(point.widthMeters > 0f) || !float.IsFinite(point.widthMeters) ||
                    !float.IsFinite(point.x) || !float.IsFinite(point.z) || !float.IsFinite(point.elevationMeters))
                    throw new InvalidDataException("Ace Speedway emergency access contains an invalid pavement section.");
                centers[i] = customLayout.ToTrackSpace(new Vector3(point.x, point.elevationMeters, point.z));
            }
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 heading = centers[Mathf.Min(i + 1, points.Length - 1)] - centers[Mathf.Max(i - 1, 0)];
                Vector3 halfWidth = Vector3.Cross(Vector3.up, heading).normalized * (points[i].widthMeters * .5f);
                left[i] = centers[i] - halfWidth;
                right[i] = centers[i] + halfWidth;
            }
            if (road.meetOutsideEdge)
            {
                JoinAceOuterAccessEdge(centers, left);
                JoinAceOuterAccessEdge(centers, right);
            }
            AddIndianapolisStrip(AceEmergencyPavement, asphalt, left, right, loop: false);
        }
    }

    private void JoinAceOuterAccessEdge(Vector3[] centers, Vector3[] edge)
    {
        // Join the banked outside edge across the full approach width, then recover the site grade.
        float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, edge[0]);
        float lane = -customLayout.InsideSign * (RoadWidths(station).x * .5f + IndianapolisWallOverlap);
        Vector3 seam = TrackPoint(station, lane, out _, out _);
        float heightChange = seam.y - edge[0].y;
        edge[0] = seam;
        float distance = 0f;
        for (int row = 1; row < edge.Length; row++)
        {
            Vector3 step = centers[row] - centers[row - 1];
            distance += new Vector2(step.x, step.z).magnitude;
            edge[row].y += heightChange * (1f - Mathf.SmoothStep(0f, 1f, distance / 18f));
        }
    }
}
