using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    internal const int RichmondGisPrototypeTrackId = 49;
    // Keep the rendered grass clear of asphalt on the shared infield datum.
    private const float RichmondGisGrassSurfaceClearance = .02f;
    private const string RichmondGisGeometryResource = "Startup/RichmondGisPrototypeGeometry";
    // Pit-facing wall trace from Henrico's native orthophoto, in the catalog's source coordinates.
    private static readonly Vector2[] RichmondDividerAerialTrace =
    {
        new(-185.8182f, -74.2841f), new(-183.3182f, -77.2841f), new(-180.8182f, -80.0341f),
        new(-178.3182f, -82.5341f), new(-175.8182f, -84.7841f), new(-173.3182f, -86.7841f),
        new(-170.8182f, -88.7841f), new(-165.8182f, -92.2841f), new(-160.8182f, -95.5341f),
        new(-155.8182f, -98.0341f), new(-150.8182f, -100.2841f), new(-145.8182f, -102.2841f),
        new(-140.8182f, -104.0341f), new(-135.8182f, -105.5341f), new(-130.8182f, -106.7841f),
        new(-125.8182f, -108.2841f), new(-120.8182f, -109.7841f), new(-115.8182f, -111.2841f),
        new(-110.8182f, -112.0341f), new(-105.8182f, -112.0341f), new(-100.8182f, -111.7841f)
    };

    private AnimationCurve richmondDividerInset;
    private float richmondDividerStart;
    private float richmondDividerEnd;

    private bool UsesRichmondGisPrototype => definition?.id == RichmondGisPrototypeTrackId;

    private float RichmondPitExitApronBlend(float distance)
    {
        float station = Mathf.Repeat(distance, lapLength) / lapLength;
        // Match the level connector at the bottom of the apron, then ease back
        // into the normal crossfall as the pit-exit route clears Turn 2.
        float lead = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(700f / 3960f, 740f / 3960f, station));
        float tail = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(1050f / 3960f, 1210f / 3960f, station));
        return lead * tail;
    }

    private static float RichmondApronCrossfall(float fraction, float blend) =>
        Mathf.Lerp(fraction, fraction * fraction * fraction * (3f - 2f * fraction), blend);

    private float RichmondGisApronHeight(float station, float raceEdgeHeight, float offset, float width, out float slope)
    {
        float fraction = Mathf.Clamp01(1f - offset / width);
        float blend = RichmondPitExitApronBlend(station);
        float height = RichmondApronCrossfall(fraction, blend);
        float derivative = Mathf.Lerp(1f, fraction * fraction * (9f - 8f * fraction), blend);
        slope = offset <= width ? (LevelOvalGroundElevation - raceEdgeHeight) / width * derivative : 0f;
        return Mathf.Lerp(LevelOvalGroundElevation, raceEdgeHeight, height);
    }

    private Vector3 RichmondGisApronPoint(float station, Vector3 raceEdge, Vector3 forward, float laneOffset,
        float inside, float width, out Vector3 up)
    {
        Vector3 across = Vector3.Cross(Vector3.up, forward).normalized;
        Vector3 point = raceEdge + across * laneOffset;
        point.y = RichmondGisApronHeight(station, raceEdge.y, laneOffset * inside, width, out float slope);
        up = Vector3.Cross(forward, across + Vector3.up * (slope * inside)).normalized;
        return point;
    }

    private void AddRichmondGisApron(Material pavement, Vector3[] infieldEdge, Vector3[] raceEdge)
    {
        const int strips = 16;
        const int stride = strips + 1;
        int rows = infieldEdge.Length;
        var vertices = new Vector3[rows * stride];
        var triangles = new List<int>(rows * strips * 6);
        for (int row = 0; row < rows; row++)
        {
            float blend = RichmondPitExitApronBlend(customLayout.SampleDistance(row));
            for (int column = 0; column < stride; column++)
            {
                float fraction = column / (float)strips;
                Vector3 point = Vector3.Lerp(infieldEdge[row], raceEdge[row], fraction);
                point.y = Mathf.Lerp(infieldEdge[row].y, raceEdge[row].y, RichmondApronCrossfall(fraction, blend));
                vertices[row * stride + column] = point;
            }
        }
        for (int row = 0; row < rows; row++)
        {
            int first = row * stride;
            int next = (row + 1) % rows * stride;
            for (int column = 0; column < strips; column++)
            {
                int a = first + column, b = next + column;
                AddIndianapolisPavingFace(vertices, triangles, a, b, a + 1);
                AddIndianapolisPavingFace(vertices, triangles, a + 1, b, b + 1);
            }
        }
        AddRoadMesh("Apron asphalt", pavement, vertices, triangles.ToArray());
    }

    [Serializable]
    private sealed class RichmondGisGeometry
    {
        public RichmondGisWallRun[] infieldWalls;
        public RichmondGisRoad[] infieldRoads;
    }

    [Serializable]
    private sealed class RichmondGisWallRun
    {
        public TrackPitPoint[] points;
    }

    [Serializable]
    private sealed class RichmondGisRoad
    {
        public string name;
        public float widthMeters;
        public TrackPitPoint[] points;
    }

    private void AddRichmondGisPitWalls(TrackPitSpline spline, TrackPitRoad pit, float startHeight, float endHeight)
    {
        var (first, last) = RichmondGisPitWallFrontage(spline, pit);
        if (last <= first)
            return;

        DrawPitWall(spline, pit.widthMeters, startHeight, endHeight, first, last);
        DrawPitWall(spline, pit.widthMeters, startHeight, endHeight, first, last, trackSideDivider: true);
        AddRichmondTurnFourDivider(spline, pit.widthMeters, startHeight, endHeight, first);
    }

    private void AddRichmondTurnFourDivider(TrackPitSpline through, float width, float startHeight,
        float endHeight, float frontageStart)
    {
        if (!prototypePitRibbons.TryGetValue(through, out var ribbon))
            return;

        float inside = customLayout.InsideSign;
        Vector3 join = SamplePitRibbon(ribbon, frontageStart, -pitWallSide * width * .5f);
        Vector3 throughForward = PitTangent(through, frontageStart, startHeight, endHeight);
        Vector3 throughOutward = Vector3.Cross(Vector3.up, throughForward).normalized * -pitWallSide;
        richmondDividerEnd = ProjectRichmondDividerStation(join, inside);
        var points = new Vector2[RichmondDividerAerialTrace.Length + 1];
        const float throughJoinBlend = 16f;
        for (int i = 0; i < RichmondDividerAerialTrace.Length; i++)
        {
            Vector2 source = RichmondDividerAerialTrace[i];
            Vector3 traced = customLayout.ToTrackSpace(new Vector3(source.x, 0f, source.y));
            float station = ProjectRichmondDividerStation(traced, inside);
            Vector3 stripe = TrackPoint(station, inside * RoadWidths(station).x * .5f, out var forward, out _);
            Vector3 inward = Vector3.Cross(Vector3.up, forward).normalized * inside;
            float inset = Vector3.Dot(traced - stripe, inward);
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(richmondDividerEnd - throughJoinBlend,
                richmondDividerEnd, station));
            points[i] = new Vector2(station, Mathf.Lerp(inset, ThroughWallInset(station), blend));
        }
        richmondDividerStart = points[0].x;
        if (richmondDividerEnd <= points[^2].x)
            return;

        points[^1] = new Vector2(richmondDividerEnd, ThroughWallInset(richmondDividerEnd));
        const float tangentStep = .25f;
        float joinSlope = (ThroughWallInset(richmondDividerEnd + tangentStep) -
            ThroughWallInset(richmondDividerEnd - tangentStep)) / (2f * tangentStep);
        var keys = new Keyframe[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            float slope = i == 0 ? (points[1].y - points[0].y) / (points[1].x - points[0].x) :
                i == points.Length - 1 ? joinSlope : RichmondDividerControlSlope(points[i - 1], points[i], points[i + 1]);
            keys[i] = new Keyframe(points[i].x, points[i].y, slope, slope);
        }
        richmondDividerInset = new AnimationCurve(keys);

        const float maximumStep = .35f;
        int segments = Mathf.CeilToInt((richmondDividerEnd - richmondDividerStart) / maximumStep);
        var pitFace = new Vector3[segments + 1];
        var solid = new Vector3[segments + 1];
        for (int i = 0; i < segments; i++)
        {
            float station = Mathf.Lerp(richmondDividerStart, richmondDividerEnd, i / (float)segments);
            float lane = inside * (RoadWidths(station).x * .5f + richmondDividerInset.Evaluate(station));
            pitFace[i] = TrackPoint(station, lane, out _, out _);
        }
        pitFace[^1] = join;
        for (int i = 0; i < segments; i++)
            solid[i] = RichmondGisPathSide(pitFace, i) * -inside;
        solid[^1] = throughOutward;

        AddIndianapolisWall("Richmond Turn 4 pit divider extension", MakeMaterial(new Color32(177, 173, 163, 255)),
            pitFace, solid, PitWallThickness, -.06f, .95f, loop: false);

        Vector3 nose = pitFace[0] + solid[0] * (PitWallThickness * .5f);
        Vector3 noseForward = pitFace[1] - pitFace[0];
        noseForward.y = 0f;
        Vector3 downhillRim = -solid[0] * .44f;
        AddRichmondImpactBarrels("Richmond Turn 4 pit divider", nose, noseForward.normalized, -solid[0],
            centerInset: 0f, baseHeight: point => RichmondDividerApronHeight(point + downhillRim) - .025f);

        float ThroughWallInset(float station)
        {
            Vector3 stripe = TrackPoint(station, inside * RoadWidths(station).x * .5f, out var forward, out _);
            Vector3 inward = Vector3.Cross(Vector3.up, forward).normalized * inside;
            return Vector3.Dot(join - stripe, throughOutward) / Vector3.Dot(inward, throughOutward);
        }
    }

    private float ProjectRichmondDividerStation(Vector3 point, float inside)
    {
        float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, point);
        // Refine the polyline projection onto the actual track cross section.
        for (int i = 0; i < 3; i++)
        {
            Vector3 stripe = TrackPoint(station, inside * RoadWidths(station).x * .5f, out var forward, out _);
            forward.y = 0f;
            station += Vector3.Dot(point - stripe, forward.normalized);
        }
        return station;
    }

    private static float RichmondDividerControlSlope(Vector2 a, Vector2 b, Vector2 c)
    {
        float leftSpan = b.x - a.x;
        float rightSpan = c.x - b.x;
        float leftSlope = (b.y - a.y) / leftSpan;
        float rightSlope = (c.y - b.y) / rightSpan;
        if (leftSlope * rightSlope <= 0f)
            return 0f;
        float leftWeight = 2f * rightSpan + leftSpan;
        float rightWeight = rightSpan + 2f * leftSpan;
        return (leftWeight + rightWeight) / (leftWeight / leftSlope + rightWeight / rightSlope);
    }

    private float LimitRichmondGisDividerApron(float distance, float offset, bool vehicleCenter)
    {
        if (richmondDividerInset == null)
            return offset;
        float station = Mathf.Repeat(distance, lapLength);
        float start = richmondDividerStart;
        const float approach = 18f;
        if (station < start - approach || station > richmondDividerEnd)
            return offset;

        // Preserve the wide crossover before the divider and keep pace and
        // coasting cars on the racing side after the first row of barrels.
        const float barrelReach = 2.8f;
        float inset = richmondDividerInset.Evaluate(station) - PitWallThickness;
        float margin = vehicleCenter ? 1.25f : .10f;
        float boundary = inset - margin;
        if (station < start)
            boundary -= .60f;
        float transition = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start - approach, start - barrelReach, station));
        return Mathf.Lerp(offset, Mathf.Min(offset, boundary), transition);
    }

    private float RichmondDividerApronHeight(Vector3 point)
    {
        float inside = customLayout.InsideSign;
        float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, point);
        Vector2 widths = RoadWidths(station);
        Vector3 stripe = TrackPoint(station, inside * widths.x * .5f, out var forward, out _);
        Vector3 inward = Vector3.Cross(Vector3.up, forward).normalized * inside;
        return RichmondGisApronHeight(station, stripe.y, Vector3.Dot(point - stripe, inward), widths.y, out _);
    }

    private (float Start, float End) RichmondGisPitWallFrontage(TrackPitSpline spline, TrackPitRoad pit)
    {
        const float endClearance = 1.5f;
        const float frontageBeyondStalls = PitStallHalfLength + 1.0f;
        float scale = Vector3.Distance(customLayout.ToTrackSpace(Vector3.zero),
            customLayout.ToTrackSpace(Vector3.right));
        float length = spline.Length * scale;
        if (length <= 2f * endClearance)
            return default;

        float minimumFraction = endClearance / length;
        float first = .035f;
        float last = .965f;
        foreach (var stall in pit.stalls ?? Array.Empty<TrackPitPoint>())
        {
            float centered = spline.ClosestFraction(TrackPitSpline.Position(stall));
            first = Mathf.Min(first, centered - frontageBeyondStalls / length);
            last = Mathf.Max(last, centered + frontageBeyondStalls / length);
        }
        return (Mathf.Max(first, minimumFraction), Mathf.Min(last, 1f - minimumFraction));
    }

    private void AddRichmondPitEntryApronBlend(Material pavement, Vector3[] ribbon, float[] clearance, int strips)
    {
        const float apronOverlap = .12f;
        const float overlapDepth = .001f;
        float inside = customLayout.InsideSign;
        int stride = strips + 1;
        int apronSide = inside < 0f ? strips : 0;
        int rows = ribbon.Length / stride;
        var apron = new Vector3[rows];
        var entrance = new Vector3[rows];
        for (int row = 0; row < rows; row++)
        {
            int index = row * stride + apronSide;
            Vector3 shoulder = ribbon[index];
            entrance[row] = apron[row] = shoulder;
            float reach = clearance[index] + apronOverlap;
            if (reach <= 0f)
                continue;

            // Use the same cross section as the grade fitter and tuck the join below the apron.
            float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, shoulder);
            customLayout.Sample(station, out var forward, out _);
            Vector3 inward = Vector3.Cross(Vector3.up, forward).normalized * inside;
            apron[row] = shoulder - inward * reach;
            apron[row].y = LevelOvalGroundElevation - overlapDepth;
        }

        AddIndianapolisStrip("Richmond pit entry apron blend", pavement, apron, entrance, loop: false);
    }

    private void AddRichmondGisInfieldGeometry(Material infieldPavement, Material apronPavement)
    {
        var source = Resources.Load<TextAsset>(RichmondGisGeometryResource);
        var geometry = source != null ? JsonUtility.FromJson<RichmondGisGeometry>(source.text) : null;
        if (geometry?.infieldRoads is { Length: > 0 } roads)
            AddRichmondGisInfieldRoads(roads, infieldPavement);
        if (geometry?.infieldWalls is { Length: > 0 } walls)
            AddRichmondGisInfieldWalls(walls, apronPavement);
        AddRichmondGisBuildings(infieldPavement);
    }

    private void AddRichmondGisInfieldRoads(RichmondGisRoad[] roads, Material pavement)
    {
        const float lift = .015f;
        for (int index = 0; index < roads.Length; index++)
        {
            var road = roads[index];
            if (road?.points is not { Length: >= 2 } points ||
                !float.IsFinite(road.widthMeters) || road.widthMeters <= 0f)
                continue;

            var center = SampleRichmondGisPath(points);
            if (center.Count < 2)
                continue;

            var firstEdge = new Vector3[center.Count];
            var secondEdge = new Vector3[center.Count];
            float halfWidth = road.widthMeters * .5f;
            for (int i = 0; i < center.Count; i++)
            {
                Vector3 raised = center[i];
                raised.y = LevelOvalGroundElevation + lift;
                Vector3 across = RichmondGisPathSide(center, i) * halfWidth;
                firstEdge[i] = raised - across;
                secondEdge[i] = raised + across;
            }

            string label = string.IsNullOrWhiteSpace(road.name) ? $"route {index + 1}" : road.name;
            AddIndianapolisStrip($"Richmond infield asphalt {label}", pavement, firstEdge, secondEdge,
                loop: false, castShadows: false);
        }
    }

    private void AddRichmondGisInfieldWalls(RichmondGisWallRun[] runs, Material apronPavement)
    {
        const float wallHeight = .87f;
        const float wallThickness = .36f;
        Material concrete = MakeMaterial(new Color32(222, 223, 218, 255));
        Material steel = MakeMaterial(new Color32(95, 104, 111, 255));
        float inside = customLayout.InsideSign;
        for (int index = 0; index < runs.Length; index++)
        {
            if (runs[index]?.points is not { Length: >= 2 } points)
                continue;

            // Wall paths follow race direction so the fence curves over the apron.
            var wall = SampleRichmondGisPath(points);
            if (wall.Count < 2)
                continue;

            bool joinsPitEntry = index == 3;
            bool joinsPitExit = index == 0;
            Vector3 pitWallInward = joinsPitEntry || joinsPitExit
                ? JoinRichmondInfieldWallToPitRoad(wall, joinsPitEntry) : Vector3.zero;
            int pitWallRow = joinsPitEntry ? wall.Count - 1 : 0;
            var sides = new Vector3[wall.Count];
            var fence = new (Vector3 Edge, Vector3 Outside, Vector3 Up)[wall.Count];
            for (int i = 0; i < wall.Count; i++)
            {
                sides[i] = RichmondGisPathSide(wall, i) * inside;
                if (i == pitWallRow && pitWallInward != Vector3.zero)
                    sides[i] = pitWallInward;
                fence[i] = (wall[i], sides[i], Vector3.up);
            }
            AddRichmondApronWallTie(index + 1, wall, sides, apronPavement,
                taperAtPitExit: joinsPitExit && pitWallInward != Vector3.zero);
            AddIndianapolisWall($"Infield perimeter wall {index + 1}", concrete, wall.ToArray(), sides,
                wallThickness, -.06f, wallHeight, loop: false);
            if (joinsPitEntry)
            {
                Vector3 nose = wall[0] + sides[0] * (wallThickness * .5f);
                AddRichmondImpactBarrels("Richmond Turn 4", nose, (wall[1] - wall[0]).normalized, sides[0],
                    centerInset: .38f, baseHeight: _ => LevelOvalGroundElevation - RichmondGisGrassSurfaceClearance - .003f);
            }
            AddDaytonaCatchFence(fence, wallHeight, inside, steel, loop: false, capOffset: .24f,
                meshName: $"Richmond infield catch fence {index + 1}");
        }
    }

    private void AddRichmondImpactBarrels(string name, Vector3 nose, Vector3 forward, Vector3 inward,
        float centerInset, Func<Vector3, float> baseHeight)
    {
        const float radius = .44f;
        const float bodyHeight = .92f;
        const float lidHeight = .045f;
        const float spacing = .90f;
        const float firstRow = .52f;
        const int sides = 16;
        var bodies = new IowaPitWorkMesh();
        var lids = new IowaPitWorkMesh();
        var colorSlot = IowaPitWorkMesh.Part.Primary;

        Vector3 center = nose + inward * centerInset;
        for (int row = 0; row < 2; row++)
        {
            Vector3 rowCenter = center - forward * (firstRow + row * spacing);
            AddBarrel(rowCenter - inward * (.5f * spacing));
            AddBarrel(rowCenter + inward * (.5f * spacing));
        }
        AddBarrel(center - forward * (firstRow + 2f * spacing));

        AddBatch($"{name} yellow sand barrels", bodies, new Color32(245, 199, 26, 255));
        AddBatch($"{name} black barrel lids", lids, new Color32(25, 26, 27, 255));

        void AddBarrel(Vector3 bottom)
        {
            bottom.y = baseHeight(bottom);
            Vector3 top = bottom + Vector3.up * bodyHeight;
            bodies.Cylinder(bottom, top, .39f, .43f, colorSlot, sides);
            lids.Cylinder(top - Vector3.up * .002f, top + Vector3.up * lidHeight,
                radius, radius, colorSlot, sides);
        }

        void AddBatch(string name, IowaPitWorkMesh geometry, Color32 color)
        {
            Mesh mesh = geometry.Build(name, 0, 1);
            roadMeshes.Add(mesh);
            GameObject batch = CreateObject(name, transform);
            batch.AddComponent<MeshFilter>().sharedMesh = mesh;
            batch.AddComponent<MeshRenderer>().sharedMaterial = MakeMaterial(color);
        }
    }

    private Vector3 JoinRichmondInfieldWallToPitRoad(List<Vector3> wall, bool joinsPitEntry)
    {
        if (pitRoute is not { Length: >= 2 } || !prototypePitRibbons.TryGetValue(pitRoute[1], out var ribbon))
            return Vector3.zero;

        TrackPitSpline through = pitRoute[1];
        TrackPitRoad pit = definition.pitRoad;
        var (first, last) = RichmondGisPitWallFrontage(through, pit);
        if (last <= first)
            return Vector3.zero;

        // Share the stall-side endpoint and follow the through road heading.
        float fraction = joinsPitEntry ? first : last;
        Vector3 pitFace = SamplePitRibbon(ribbon, fraction, pitWallSide * pit.widthMeters * .5f);
        Vector3 pitTangent = PitTangent(through, fraction, pitHeights[1], pitHeights[2]);
        Vector3 start = joinsPitEntry ? wall[^1] : pitFace;
        Vector3 end = joinsPitEntry ? pitFace : wall[0];
        Vector3 startTangent = joinsPitEntry ? (wall[^1] - wall[^2]).normalized : pitTangent;
        Vector3 endTangent = joinsPitEntry ? pitTangent : (wall[1] - wall[0]).normalized;
        float length = Vector3.Distance(start, end);
        if (length < .01f)
            return Vector3.zero;

        // Use the endpoint headings and keep the wall on the protected side.
        Vector3 startHandle = start + startTangent * (length * .28f);
        Vector3 endHandle = end - endTangent * (length * .26f);
        const float maximumStep = .5f;
        int segments = Mathf.CeilToInt(length / maximumStep);
        var extension = new Vector3[segments];
        int firstSegment = joinsPitEntry ? 1 : 0;
        for (int i = 0; i < segments; i++)
        {
            float t = (i + firstSegment) / (float)segments;
            float u = 1f - t;
            extension[i] = u * u * u * start + 3f * u * u * t * startHandle +
                3f * u * t * t * endHandle + t * t * t * end;
        }
        if (joinsPitEntry)
            wall.AddRange(extension);
        else
            wall.InsertRange(0, extension);
        return Vector3.Cross(Vector3.up, pitTangent).normalized * pitWallSide;
    }

    private void AddRichmondApronWallTie(int run, IReadOnlyList<Vector3> wall, IReadOnlyList<Vector3> inward,
        Material pavement, bool taperAtPitExit)
    {
        const float apronOverlap = .12f;
        const float wallOverlap = .06f;
        const float pitExitTaper = 1.75f;
        var apronEdge = new Vector3[wall.Count];
        var wallEdge = new Vector3[wall.Count];
        float inside = customLayout.InsideSign;
        for (int i = 0; i < wall.Count; i++)
        {
            Vector3 face = wall[i];
            apronEdge[i] = wallEdge[i] = face;
            float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, face);
            bool taper = taperAtPitExit && i == 0;
            if (taper)
                station = Mathf.Repeat(station - pitExitTaper, lapLength);
            var widths = RoadWidths(station);
            Vector3 rim = TrackPoint(station, inside * (widths.x * .5f + widths.y), out var forward, out _);
            Vector3 across = Vector3.Cross(Vector3.up, forward).normalized * inside;
            float reach = Vector3.Dot(face - rim, across) + apronOverlap;
            if (reach <= 0f)
                continue;

            // Pave to the wall face on the common datum. Sink the join by one
            // millimetre so the coplanar overlap stays below the visible apron.
            // Start the pit-out tie slightly upstream on the apron to taper the paved opening.
            apronEdge[i] = taper ? rim - across * apronOverlap : face - across * reach;
            wallEdge[i] = face + inward[i] * wallOverlap;
            apronEdge[i].y = wallEdge[i].y = LevelOvalGroundElevation - .001f;
        }

        AddIndianapolisStrip($"Richmond apron wall tie {run}", pavement, apronEdge, wallEdge, loop: false);
    }

    private List<Vector3> SampleRichmondGisPath(TrackPitPoint[] points)
    {
        const float maximumStep = 2f;
        var samples = new List<Vector3>();
        foreach (var point in points)
        {
            if (point == null || !float.IsFinite(point.x) || !float.IsFinite(point.z))
                continue;
            Vector3 end = customLayout.ToTrackSpace(TrackPitSpline.Position(point));
            if (samples.Count > 0)
            {
                Vector3 start = samples[^1];
                int steps = Mathf.CeilToInt(Vector3.Distance(start, end) / maximumStep);
                if (steps == 0)
                    continue;
                for (int step = 1; step < steps; step++)
                    samples.Add(Vector3.Lerp(start, end, step / (float)steps));
            }
            samples.Add(end);
        }
        return samples;
    }

    private static Vector3 RichmondGisPathSide(IReadOnlyList<Vector3> points, int i)
    {
        Vector3 forward = points[Mathf.Min(i + 1, points.Count - 1)] - points[Mathf.Max(i - 1, 0)];
        return Vector3.Cross(Vector3.up, forward).normalized;
    }
}
