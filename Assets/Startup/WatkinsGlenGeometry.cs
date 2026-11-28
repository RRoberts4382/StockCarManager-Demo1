using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    private const int WatkinsGlenTrackId = 22;
    private bool UsesWatkinsGlenGeometry => definition?.id == WatkinsGlenTrackId && customLayout != null;
    private readonly Dictionary<TrackPitSpline, float[]> watkinsPitGrades = new();
    private float[] watkinsTerrain;
    private int watkinsTerrainWidth, watkinsTerrainDepth;
    private float watkinsTerrainX, watkinsTerrainZ, watkinsTerrainStep, watkinsTerrainBase;
    private Material watkinsFenceMaterial;
    private Material watkinsFencePostSteel;
    private Vector2[] watkinsFenceRacePath;
    private Vector3[] watkinsBypassCenters = System.Array.Empty<Vector3>();
    private Vector3[] watkinsInsideFenceCenters, watkinsInsideFenceAcross;
    private bool[] watkinsInsideFencePanels;
    private const float WatkinsTrackBarrierOffset = 1.6f;
    private const float WatkinsInfieldWallMove = 40f * TrackDefinition.MetersPerFoot;
    private Bounds watkinsPitExitFanBounds;
    private Vector2[] watkinsPitExitFanExclusion;
    private const float WatkinsSteelHalfWidth = .10f;
    private const float WatkinsExitHoldSetback = 48f;
    private const float WatkinsRailHeight = .805f;
    private const float WatkinsKerbWidth = .70f;
    private const float WatkinsKerbHeight = .055f;
    private (float Start, float End, float Side, bool Blue)[] watkinsKerbs =
        System.Array.Empty<(float, float, float, bool)>();

    private void AddWatkinsRaceSignals()
    {
        // Estimated placements on the NASCAR short course, including both
        // approaches to the Inner Loop and the active chicane itself.
        var sites = new (string Name, float Station)[]
        {
            ("Frontstretch exit", .0741f), ("Turn 1 midpoint", .0886f),
            ("Turn 1 chute entrance", .1063f), ("Turn 1 chute exit", .1545f),
            ("Turn 2 midpoint", .185f), ("Turn 3 midpoint", .242f), ("Turn 4 midpoint", .316f),
            ("Backstretch entrance", .350f), ("Backstretch exit", .4827f),
            ("Inner Loop midpoint", .510f), ("Outer Loop approach entrance", .5441f),
            ("Outer Loop approach exit", .573f), ("Turn 5 midpoint", .603f),
            ("Short chute entrance", .6363f), ("Short chute exit", .8031f),
            ("Turn 6 midpoint", .820f), ("Final chute entrance", .840f),
            ("Final chute exit", .884f), ("Turn 7 midpoint", .902f),
            ("Frontstretch entrance", .925f)
        };
        BuildIowaFlagArmRig(AddIowaFlagStandScenery(3.08f));
        AddIowaSafetyLightFixtures(sites, SampleWatkinsCatchFence, WatkinsRailHeight);
    }

    private bool WatkinsExitGapClear(TrackPitTraffic.Car car, bool backExit)
    {
        float distance = Mathf.Max(0f, pitTraffic.RouteLength - car.PitDistance);
        float speed = Mathf.Max(0f, car.ActualPitSpeed);
        for (int i = 0; i < trafficCars.Length; i++)
        {
            var other = trafficCars[i];
            if (other == car || other.InPit || other.InGarage || other.Retired ||
                !cars[i].gameObject.activeSelf)
                continue;
            float signedGap = Mathf.Repeat(other.TrackDistance - pitTraffic.ExitDistance + lapLength * .5f, lapLength) -
                lapLength * .5f;
            float trafficSpeed = SessionRun.CurrentSpeed(i);
            for (int ahead = 0; ahead <= 90; ahead += 15)
            {
                float eta = PitMergeWindow.TimeToDistance(distance + ahead, speed, 4f);
                float predicted = signedGap + trafficSpeed * eta;
                float margin = 8f + trafficSpeed * .65f;
                if (Mathf.Abs(predicted - ahead) < margin)
                    return false;
            }
        }
        return true;
    }

    private (Vector3 Position, Vector3 Outward) SampleWatkinsStandWall(float station)
    {
        var edge = SampleOutsideEdge(station);
        return (edge.Position + edge.Outward * (WatkinsTrackBarrierOffset + WatkinsSteelHalfWidth), edge.Outward);
    }

    private float WatkinsPitHeight(TrackPitSpline spline, float fraction)
    {
        const int segments = 256;
        if (!watkinsPitGrades.TryGetValue(spline, out var profile))
        {
            profile = new float[segments + 1];
            for (int i = 0; i <= segments; i++)
                profile[i] = customLayout.Sample(PitAttachment(spline.Sample(i / (float)segments)), out _, out _).y;
            // The exit bypasses the inside of Turn 1. Its closest point can
            // jump across the turn while the car moves a fraction of a meter.
            float step = spline.Length / segments;
            int margin = Mathf.CeilToInt(18f / step);
            for (int i = 1; i < segments; i++)
            {
                if (Mathf.Abs(profile[i] - profile[i - 1]) <= step * .22f)
                    continue;
                int first = Mathf.Max(0, i - margin);
                int last = Mathf.Min(segments, i + margin);
                float startSlope = first > 0 ? profile[first] - profile[first - 1] : profile[1] - profile[0];
                float endSlope = last < segments ? profile[last + 1] - profile[last] : profile[last] - profile[last - 1];
                float span = last - first;
                for (int j = first + 1; j < last; j++)
                {
                    float t = (j - first) / span;
                    float u = 1f - t;
                    float blend = t * t * (3f - 2f * t);
                    profile[j] = Mathf.Lerp(profile[first], profile[last], blend) +
                        span * t * u * (u * startSlope - t * endSlope);
                }
                i = last;
            }
            watkinsPitGrades.Add(spline, profile);
        }
        float sample = Mathf.Clamp01(fraction) * segments;
        int index = Mathf.Min(segments - 1, Mathf.FloorToInt(sample));
        return Mathf.Lerp(profile[index], profile[index + 1], sample - index);
    }

    private void DrawWatkinsTerrain(Material grass)
    {
        var resource = Resources.Load<TextAsset>("Startup/WatkinsGlenTerrain");
        if (resource == null) return;
        using var reader = new BinaryReader(new MemoryStream(resource.bytes));
        watkinsTerrainWidth = reader.ReadInt32();
        watkinsTerrainDepth = reader.ReadInt32();
        watkinsTerrainX = reader.ReadSingle();
        watkinsTerrainZ = reader.ReadSingle();
        watkinsTerrainStep = reader.ReadSingle();
        watkinsTerrainBase = reader.ReadSingle();
        watkinsTerrain = new float[watkinsTerrainWidth * watkinsTerrainDepth];
        var vertices = new Vector3[watkinsTerrain.Length];
        var triangles = new int[(watkinsTerrainWidth - 1) * (watkinsTerrainDepth - 1) * 6];
        int next = 0;
        for (int z = 0; z < watkinsTerrainDepth; z++)
        for (int x = 0; x < watkinsTerrainWidth; x++)
        {
            int i = z * watkinsTerrainWidth + x;
            watkinsTerrain[i] = reader.ReadSingle();
            vertices[i] = customLayout.ToTrackSpace(new Vector3(watkinsTerrainX + x * watkinsTerrainStep,
                watkinsTerrain[i], watkinsTerrainZ + z * watkinsTerrainStep));
            if (x == 0 || z == 0) continue;
            int a = i - watkinsTerrainWidth - 1;
            int b = i - 1;
            triangles[next++] = a;
            triangles[next++] = b;
            triangles[next++] = i;
            triangles[next++] = a;
            triangles[next++] = i;
            triangles[next++] = a + 1;
        }
        var mesh = new Mesh { name = "Watkins Glen graded terrain", indexFormat = IndexFormat.UInt32 };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        roadMeshes.Add(mesh);
        var terrain = CreateObject(mesh.name, transform);
        terrain.AddComponent<MeshFilter>().sharedMesh = mesh;
        terrain.AddComponent<MeshRenderer>().sharedMaterial = grass;
    }

    private float WatkinsTerrainHeight(Vector3 point)
    {
        Vector3 source = customLayout.ToSourceSpace(point);
        float x = Mathf.Clamp((source.x - watkinsTerrainX) / watkinsTerrainStep, 0f, watkinsTerrainWidth - 1);
        float z = Mathf.Clamp((source.z - watkinsTerrainZ) / watkinsTerrainStep, 0f, watkinsTerrainDepth - 1);
        int col = Mathf.Min((int)x, watkinsTerrainWidth - 2);
        int row = Mathf.Min((int)z, watkinsTerrainDepth - 2);
        int i = row * watkinsTerrainWidth + col;
        return Mathf.Lerp(
            Mathf.Lerp(watkinsTerrain[i], watkinsTerrain[i + 1], x - col),
            Mathf.Lerp(watkinsTerrain[i + watkinsTerrainWidth], watkinsTerrain[i + watkinsTerrainWidth + 1], x - col),
            z - row);
    }

    private void DrawWatkinsGlenBarriers(TrackPitRoad pit, Material asphalt, Material grass)
    {
        if (pitRoute == null) return;
        watkinsBypassCenters = DrawWatkinsBypass(asphalt);
        DrawWatkinsRunoff(asphalt);
        DrawWatkinsKerbs();
        foreach (var route in pitRoute)
        {
            const int vergeSamples = 97;
            var vergeCenter = new Vector3[vergeSamples];
            var vergeAcross = new Vector3[vergeSamples];
            var vergeClear = new bool[vergeSamples];
            for (int i = 0; i < vergeSamples; i++)
            {
                float f = i / (float)(vergeSamples - 1);
                vergeCenter[i] = PitPosition(route, f, 0f, 0f);
                vergeAcross[i] = Vector3.Cross(Vector3.up, PitTangent(route, f, 0f, 0f)).normalized;
                vergeClear[i] = MainTrackClearance(vergeCenter[i]) > pit.widthMeters * .5f + .6f;
            }
            DrawWatkinsVerge("Pit verge", grass, vergeCenter, vergeAcross, vergeClear, pit.widthMeters * .5f);
        }
        var steel = MakeWatkinsBarrierSteel();
        const int count = 801;
        var center = new Vector3[count];
        var right = new Vector3[count];
        var clear = new bool[count];
        var bootPoints = System.Array.ConvertAll(definition.visualCoursePoints ?? System.Array.Empty<TrackLayoutPoint>(), p =>
            new Vector2(p.x, p.z));
        float pitClearance = pit.widthMeters * .5f + 2.6f;
        float bootClearance = roadHalfWidth + 3.4f;
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < count; i++)
            {
                float station = i * lapLength / (count - 1);
                bool insideWall = side == customLayout.InsideSign;
                float setback = WatkinsTrackBarrierOffset + (insideWall ? WatkinsInfieldWallMove : 0f);
                center[i] = TrackPoint(station, side * (RoadWidths(station).x * .5f + setback), out var forward, out _);
                right[i] = Vector3.Cross(Vector3.up, forward).normalized;
                var runoff = WatkinsRunoff(station);
                if (side == runoff.Side)
                    center[i] += right[i] * (side * runoff.Width);
                if (side == -customLayout.InsideSign)
                {
                    var fence = SampleWatkinsCatchFence(station);
                    center[i] = fence.Position;
                    right[i] = fence.Outward * side;
                }
                if (insideWall)
                    center[i].y = WatkinsInfieldTerrainHeight(center[i]);
                Vector3 source = customLayout.ToSourceSpace(center[i]);
                source.y = 0f;
                clear[i] = true;
                foreach (var route in pitRoute)
                    if ((route.Sample(route.ClosestFraction(source)) - source).sqrMagnitude < pitClearance * pitClearance)
                        clear[i] = false;
                var plan = new Vector2(source.x, source.z);
                foreach (var p in bootPoints)
                    if ((p - plan).sqrMagnitude < bootClearance * bootClearance)
                        clear[i] = false;
                // Leave the separator to the concrete divider along the full pit road.
                if (side == customLayout.InsideSign &&
                    (pitRoute[1].Sample(pitRoute[1].ClosestFraction(source)) - source).sqrMagnitude < 18f * 18f)
                    clear[i] = false;
            }
            for (int i = 1; i < count; i++)
                if (clear[i - 1] && clear[i] && WatkinsBypassFenceCrossesPavement(center[i - 1], center[i]))
                    clear[i] = false;
            DrawWatkinsSteel("Short course steel barrier", steel, center, right, clear, 0f, catchFence: true,
                recordInside: side == customLayout.InsideSign);
        }

        var pitRoad = pitRoute[1];
        const int dividerSamples = 129;
        var divider = new Vector3[dividerSamples];
        var across = new Vector3[dividerSamples];
        var active = new bool[dividerSamples];
        var infill = new Vector3[dividerSamples * 2];
        for (int i = 0; i < dividerSamples; i++)
        {
            float f = i / (float)(dividerSamples - 1);
            Vector3 pitCenter = PitPosition(pitRoad, f, 0f, 0f);
            float station = PitAttachment(pitRoad.Sample(f));
            Vector3 trackEdge = TrackPoint(station, customLayout.InsideSign * RoadWidths(station).x * .5f,
                out var forward, out _);
            across[i] = Vector3.Cross(Vector3.up, PitTangent(pitRoad, f, 0f, 0f)).normalized;
            float towardTrack = Mathf.Sign(Vector3.Dot(trackEdge - pitCenter, across[i]));
            Vector3 pitEdge = pitCenter + across[i] * (towardTrack * pit.widthMeters * .5f);
            divider[i] = pitEdge + across[i] * (towardTrack * .22f);
            active[i] = Vector3.Dot(trackEdge - pitEdge, across[i]) * towardTrack > .55f;
            trackEdge.y += .006f;
            pitEdge.y += .006f;
            bool trackOnLeft = Vector3.Dot(pitEdge - trackEdge, Vector3.Cross(Vector3.up, forward)) > 0;
            infill[i * 2] = trackOnLeft ? trackEdge : pitEdge;
            infill[i * 2 + 1] = trackOnLeft ? pitEdge : trackEdge;
        }
        DrawWatkinsStrip("Paved concrete divider median", asphalt, infill, active);
        var concrete = MakeMaterial(new Color32(178, 174, 165, 255));
        DrawWatkinsRail("Frontstretch concrete pit divider", concrete, divider, across, active, 0f, .20f, -.03f, .92f);
        DrawWatkinsStallsAndEntry(pit, asphalt, concrete);

        var exit = pitRoute[2];
        const int exitSamples = 97;
        BuildWatkinsPitExitFanExclusion(pitRoute[1], exit);
        var exitCenter = new Vector3[exitSamples];
        var exitRight = new Vector3[exitSamples];
        var exitClear = new bool[exitSamples];
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < exitSamples; i++)
            {
                float f = i / (float)(exitSamples - 1);
                exitRight[i] = Vector3.Cross(Vector3.up, PitTangent(exit, f, 0f, 0f)).normalized;
                exitCenter[i] = PitPosition(exit, f, 0f, 0f) + exitRight[i] * (side * (pit.widthMeters * .5f + .28f));
                exitClear[i] = MainTrackClearance(exitCenter[i]) > 1.1f;
            }
            DrawWatkinsSteel("Pit exit steel barrier", steel, exitCenter, exitRight, exitClear, 0f);
        }
    }

    private bool TryWatkinsInsideWallLane(float station, out float lane)
    {
        lane = 0f;
        if (watkinsInsideFencePanels == null || watkinsInsideFenceCenters == null)
            return false;
        var centers = watkinsInsideFenceCenters;
        float panel = Mathf.Repeat(station, lapLength) / lapLength * (centers.Length - 1);
        int i = Mathf.Min((int)panel, centers.Length - 2);
        if (!watkinsInsideFencePanels[i])
            return false;
        Vector3 fence = Vector3.Lerp(centers[i], centers[i + 1], panel - i);
        Vector3 center = TrackPoint(station, 0f, out var forward, out _);
        var right = Vector3.Cross(Vector3.up, forward).normalized;
        lane = Vector3.Dot(fence - center, right) * customLayout.InsideSign - WatkinsSteelHalfWidth;
        return lane > 0f;
    }

    private void BuildWatkinsPitExitFanExclusion(TrackPitSpline road, TrackPitSpline exit)
    {
        // Trace the enclosed strip once. Nearest-point tests can jump around
        // Turn 1 and leave pockets of spectators on the wrong side of the exit.
        const float leadInMetres = 12f;
        const int samples = 128;
        float roadStart = Mathf.Max(0f, 1f - leadInMetres / road.Length);
        float courseStart = PitAttachment(road.Sample(roadStart));
        float courseEnd = PitAttachment(exit.Sample(1f));
        float length = Mathf.Repeat(courseEnd - courseStart, lapLength);
        var polygon = new List<Vector2>(2 * samples + 12);
        Vector3 first = TrackPoint(courseStart, 0f, out _, out _);
        watkinsPitExitFanBounds = new Bounds(first, Vector3.zero);
        for (int i = 0; i <= samples; i++)
            Add(TrackPoint(courseStart + length * i / samples, 0f, out _, out _));
        for (int i = samples; i >= 0; i--)
            Add(PitPosition(exit, i / (float)samples, 0f, 0f));
        for (int i = 7; i >= 0; i--)
            Add(PitPosition(road, Mathf.Lerp(roadStart, 1f, i / 8f), 0f, 0f));
        watkinsPitExitFanExclusion = polygon.ToArray();
        watkinsPitExitFanBounds.Expand(new Vector3(3f, 60f, 3f));

        void Add(Vector3 p)
        {
            polygon.Add(new Vector2(p.x, p.z));
            watkinsPitExitFanBounds.Encapsulate(p);
        }
    }

    private bool WatkinsBetweenPitExitAndTrack(Vector3 point) =>
        watkinsPitExitFanExclusion != null && watkinsPitExitFanBounds.Contains(point) &&
        PolygonDistance(new Vector2(point.x, point.z), watkinsPitExitFanExclusion) >= -1.25f;

    private void DrawWatkinsKerbs()
    {
        var ranges = new List<(float Start, float End, float Side, bool Blue)>
        {
            (.084f, .099f, 1f, false),  // Turn 1
            (.178f, .196f, 1f, false),  // Turn 2
            (.231f, .250f, -1f, false), // Turn 3
            (.485f, .494f, 1f, false),  // Inner Loop entry
            (.496f, .504f, -1f, false),
            (.517f, .525f, -1f, false),
            (.527f, .536f, 1f, false),
            (.583f, .619f, 1f, true),   // Carousel apex
            (.63186518f, .65286518f, -1f, false), // Carousel track-out
            (.807f, .836f, -1f, false), // Turn 6 left-hand apex
            (.837f, .855f, 1f, false),  // Turn 6 track-out
            (.888f, .913f, 1f, false),  // Turn 7
            (.913f, .936f, -1f, false)  // Turn 7 track-out
        };
        // Runoff seams follow their own placement, independent of the apex side.
        var runoff = definition.runoffPoints;
        if (runoff != null)
            for (int i = 0; i < runoff.Length - 1; i++)
            {
                if (runoff[i].widthMeters != 0f || runoff[i + 1].widthMeters <= 0f)
                    continue;
                int end = i + 1;
                while (end < runoff.Length - 1 && runoff[end].widthMeters > 0f)
                    end++;
                float side = runoff[i].inside ? customLayout.InsideSign : -customLayout.InsideSign;
                ranges.Add((runoff[i].lapFraction, runoff[end].lapFraction, side, false));
            }

        watkinsKerbs = ranges.ToArray();
        var red = MakeMaterial(new Color32(193, 38, 29, 255));
        var blue = MakeMaterial(new Color32(28, 84, 178, 255));
        var yellow = MakeMaterial(new Color32(239, 185, 25, 255));
        float[] crossSection = { 0f, .22f, .68f, 1f };
        var vertices = new List<Vector3>();
        var redFaces = new List<int>();
        var blueFaces = new List<int>();
        var yellowFaces = new List<int>();
        foreach (var range in watkinsKerbs)
        {
            float start = range.Start * lapLength;
            float end = range.End * lapLength;
            int panels = Mathf.CeilToInt((end - start) / 3f);
            int rows = panels * 4;
            int firstVertex = vertices.Count;
            for (int i = 0; i <= rows; i++)
            {
                float station = Mathf.Lerp(start, end, i / (float)rows);
                float side = range.Side;
                float edge = RoadWidths(station).x * .5f;
                float width = WatkinsKerbWidthAt(station, side);
                for (int j = 0; j < crossSection.Length; j++)
                {
                    float across = crossSection[side > 0f ? j : crossSection.Length - 1 - j];
                    Vector3 p = TrackPoint(station, side * (edge + across * width), out _, out _);
                    p.y += .009f + WatkinsKerbProfile(station, start, end, across);
                    vertices.Add(p);
                }
                if (i == 0) continue;
                var triangles = (i - 1) / 4 % 2 == 0 ? (range.Blue ? blueFaces : redFaces) : yellowFaces;
                for (int j = 0; j < crossSection.Length - 1; j++)
                {
                    int a = firstVertex + (i - 1) * crossSection.Length + j;
                    int b = a + crossSection.Length;
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(b + 1);
                    triangles.Add(a);
                    triangles.Add(b + 1);
                    triangles.Add(a + 1);
                }
            }
        }
        AddRoadMesh("Watkins Glen red kerbs", red, vertices.ToArray(), redFaces.ToArray());
        AddRoadMesh("Watkins Glen blue kerbs", blue, vertices.ToArray(), blueFaces.ToArray());
        AddRoadMesh("Watkins Glen yellow kerbs", yellow, vertices.ToArray(), yellowFaces.ToArray());
    }

    private float WatkinsKerbWidthAt(float station, float side)
    {
        if (side >= 0f)
            return WatkinsKerbWidth;

        float fromStart = station - .815f * lapLength;
        float fromEnd = .836f * lapLength - station;
        float taper = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(fromStart, fromEnd) / 8f));
        return WatkinsKerbWidth + .35f * taper;
    }

    private static float WatkinsKerbProfile(float station, float start, float end, float across)
    {
        if (across < 0f || across > 1f || station < start || station > end)
            return 0f;
        float crossSlope = Mathf.Min(Mathf.Clamp01(across / .22f), Mathf.Clamp01((1f - across) / .32f));
        float ends = Mathf.Clamp01(Mathf.Min(station - start, end - station) / 2f);
        return WatkinsKerbHeight * crossSlope * ends;
    }

    private float WatkinsKerbTireHeight(float carStation, Vector3 contact)
    {
        float station = Mathf.Repeat(carStation, lapLength);
        Vector3 center = TrackPoint(station, 0f, out var forward, out _);
        forward.y = 0f;
        station = Mathf.Repeat(station + Vector3.Dot(contact - center, forward.normalized), lapLength);
        float lift = 0f;
        foreach (var kerb in watkinsKerbs)
        {
            float start = kerb.Start * lapLength;
            float end = kerb.End * lapLength;
            if (station < start || station > end) continue;
            float side = kerb.Side;
            Vector3 edge = TrackPoint(station, side * RoadWidths(station).x * .5f, out var tangent, out _);
            Vector3 across = Vector3.Cross(Vector3.up, tangent).normalized * side;
            float lateral = Vector3.Dot(contact - edge, across) / WatkinsKerbWidthAt(station, side);
            if (lateral >= 0f && lateral <= 1f)
                lift = Mathf.Max(lift, .009f + WatkinsKerbProfile(station, start, end, lateral));
        }
        return lift;
    }

    private void PresentWatkinsKerbContacts()
    {
        if (SessionRun == null || watkinsKerbs.Length == 0)
            return;
        for (int i = 0; i < cars.Length; i++)
        {
            var visual = carVisualLods[i]?.Current;
            var wheels = visual?.Wheels;
            if (wheels == null) continue;
            var traffic = isQualifying ? (i == 0 ? qualifying?.Car : null) : trafficCars?[i];
            float distance = traffic?.TrackDistance ?? sessionDistances[i];
            float fraction = Mathf.Repeat(distance, lapLength) / lapLength;
            bool nearKerb = false;
            foreach (var kerb in watkinsKerbs)
                nearKerb |= fraction >= kerb.Start - .001f && fraction <= kerb.End + .001f;
            if (nearKerb && cars[i].gameObject.activeSelf && traffic?.InPit != true &&
                traffic?.InGarage != true && (raceStart == null || raceReleased))
            {
                var lift = wheels.PresentSurfaceLift(world =>
                    WatkinsKerbTireHeight(distance, transform.InverseTransformPoint(world)));
                if (!visual.SupportsBodyTravel || !wheels.HasFourCorners)
                    continue;

                Vector3 fl = wheels.TireContact(true, -1f).Value;
                Vector3 fr = wheels.TireContact(true, 1f).Value;
                Vector3 rl = wheels.TireContact(false, -1f).Value;
                Vector3 rr = wheels.TireContact(false, 1f).Value;
                float front = (lift.FrontLeft + lift.FrontRight) * .5f;
                float rear = (lift.RearLeft + lift.RearRight) * .5f;
                float left = (lift.FrontLeft + lift.RearLeft) * .5f;
                float right = (lift.FrontRight + lift.RearRight) * .5f;
                float width = Mathf.Max(.1f, ((fr.x - fl.x) + (rr.x - rl.x)) * .5f);
                float wheelbase = Mathf.Max(.1f, ((fl.z - rl.z) + (fr.z - rr.z)) * .5f);
                float roll = Mathf.Atan2(right - left, width) * Mathf.Rad2Deg;
                float pitch = Mathf.Atan2(rear - front, wheelbase) * Mathf.Rad2Deg;
                visual.Body.localPosition += visual.Root.InverseTransformVector(Vector3.up * ((front + rear) * .5f));
                visual.Body.localRotation *= Quaternion.Euler(pitch, 0f, roll);
            }
            else
            {
                wheels.PresentSurfaceLift(null);
            }
        }
    }

    private Material MakeWatkinsBarrierSteel()
    {
        var steel = MakeMaterial(new Color32(94, 151, 181, 255));
        steel.SetFloat("_Metallic", .55f);
        steel.SetFloat("_Smoothness", .43f);
        return steel;
    }

    private bool WatkinsBypassFenceCrossesPavement(Vector3 from, Vector3 to)
    {
        var bypass = watkinsBypassCenters;
        if (bypass.Length < 2)
            return false;
        Vector3 start = bypass[0];
        Vector3 direction = bypass[bypass.Length - 1] - start;
        direction.y = 0f;
        float length = direction.magnitude;
        direction /= length;
        float fromStation = Vector3.Dot(from - start, direction);
        float toStation = Vector3.Dot(to - start, direction);
        const float joinBuffer = 16f;
        if (Mathf.Max(fromStation, toStation) < -joinBuffer ||
            Mathf.Min(fromStation, toStation) > length + joinBuffer)
            return false;

        Vector3 across = Vector3.Cross(Vector3.up, direction);
        if (Mathf.Abs(Vector3.Dot((from + to) * .5f - start, across)) > 55f)
            return false;
        for (int i = 0; i <= 8; i++)
        {
            Vector3 sample = Vector3.Lerp(from, to, i / 8f);
            Vector3 offset = sample - start;
            float along = Vector3.Dot(offset, direction);
            if (MainTrackClearance(sample) < WatkinsSteelHalfWidth ||
                (along >= 0f && along <= length &&
                 Mathf.Abs(Vector3.Dot(offset, across)) < roadHalfWidth + WatkinsSteelHalfWidth))
                return true;
        }
        return false;
    }

    private (Vector3 Position, Vector3 Outward) SampleWatkinsCatchFence(float station)
    {
        var edge = SampleOutsideEdge(station);
        var runoff = WatkinsRunoff(station);
        float outsideWidth = runoff.Side == -customLayout.InsideSign ? runoff.Width : 0f;
        Vector3 rail = edge.Position + edge.Outward * (WatkinsTrackBarrierOffset + outsideWidth);
        var bypass = watkinsBypassCenters;
        if (bypass.Length < 2)
            return (rail, edge.Outward);

        Vector3 delta = bypass[bypass.Length - 1] - bypass[0];
        delta.y = 0f;
        float fraction = Vector3.Dot(rail - bypass[0], delta) / delta.sqrMagnitude;
        if (fraction < 0f || fraction > 1f)
            return (rail, edge.Outward);
        float sample = fraction * (bypass.Length - 1);
        int index = Mathf.Min((int)sample, bypass.Length - 2);
        Vector3 outside = -customLayout.InsideSign * Vector3.Cross(Vector3.up, delta.normalized);
        Vector3 continued = Vector3.Lerp(bypass[index], bypass[index + 1], sample - index) +
            outside * (roadHalfWidth + WatkinsTrackBarrierOffset);
        return Vector3.Dot(continued - rail, outside) > 0f ? (continued, outside) : (rail, edge.Outward);
    }

    private (float Width, float Side) WatkinsRunoff(float station)
    {
        var keys = definition.runoffPoints;
        if (keys == null || keys.Length < 2)
            return (0f, 0f);
        float fraction = Mathf.Repeat(station, lapLength) / lapLength;
        for (int i = 1; i < keys.Length; i++)
        {
            var a = keys[i - 1];
            var b = keys[i];
            if (fraction >= a.lapFraction && fraction <= b.lapFraction)
                return (Mathf.Lerp(a.widthMeters, b.widthMeters, Mathf.InverseLerp(a.lapFraction, b.lapFraction, fraction)),
                    a.inside ? customLayout.InsideSign : -customLayout.InsideSign);
        }
        return (0f, 0f);
    }

    private void DrawWatkinsRunoff(Material asphalt)
    {
        var keys = definition.runoffPoints;
        if (keys == null || keys.Length < 2)
            return;
        int runoff = 0;
        for (int first = 0; first < keys.Length - 1; first++)
        {
            if (keys[first].widthMeters != 0f || keys[first + 1].widthMeters <= 0f)
                continue;
            int last = first + 1;
            while (last < keys.Length - 1 && keys[last].widthMeters > 0f)
                last++;
            float start = keys[first].lapFraction * lapLength;
            float end = keys[last].lapFraction * lapLength;
            int count = Mathf.CeilToInt((end - start) / 2f) + 1;
            var vertices = new Vector3[count * 2];
            var clear = new bool[count];
            float side = keys[first].inside ? customLayout.InsideSign : -customLayout.InsideSign;
            for (int i = 0; i < count; i++)
            {
                float station = Mathf.Lerp(start, end, i / (float)(count - 1));
                Vector3 edge = TrackPoint(station, side * RoadWidths(station).x * .5f, out var forward, out _);
                Vector3 outward = Vector3.Cross(Vector3.up, forward).normalized * side;
                Vector3 seam = edge - outward * .04f + Vector3.up * .004f;
                Vector3 outer = edge + outward * WatkinsRunoff(station).Width + Vector3.up * .004f;
                vertices[i * 2] = side < 0f ? outer : seam;
                vertices[i * 2 + 1] = side < 0f ? seam : outer;
                clear[i] = true;
            }
            DrawWatkinsStrip($"Watkins Glen asphalt runoff {++runoff}", asphalt, vertices, clear);
            first = last - 1;
        }
    }

    private Vector3[] DrawWatkinsBypass(Material asphalt)
    {
        var points = definition.visualBypassPoints;
        if (points == null || points.Length < 2)
            return System.Array.Empty<Vector3>();

        var center = System.Array.ConvertAll(points, point =>
            customLayout.ToTrackSpace(new Vector3(point.x, point.elevationMeters - .04f, point.z)));
        Vector3 right = Vector3.Cross(Vector3.up, center[center.Length - 1] - center[0]).normalized;
        var vertices = new Vector3[center.Length * 2];
        var paved = new bool[center.Length];
        for (int i = 0; i < center.Length; i++)
        {
            paved[i] = true;
            vertices[i * 2] = Edge(center[i] - right * roadHalfWidth);
            vertices[i * 2 + 1] = Edge(center[i] + right * roadHalfWidth);
        }
        DrawWatkinsStrip("Inner Loop bypass asphalt (visual only)", asphalt, vertices, paved);
        return center;

        Vector3 Edge(Vector3 point)
        {
            // Keep the racing surface above any overlap at the two joins.
            if (MainTrackClearance(point) < 0f)
            {
                float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, point);
                point.y = Mathf.Min(point.y, customLayout.Sample(station, out _, out _).y - .02f);
            }
            return point;
        }
    }

    private void DrawWatkinsStallsAndEntry(TrackPitRoad pit, Material asphalt, Material concrete)
    {
        var entrance = pitRoute[0];
        const int samples = 129;
        var fill = new Vector3[samples * 2];
        var fillActive = new bool[samples];
        var wall = new Vector3[samples];
        var right = new Vector3[samples];
        var wallActive = new bool[samples];
        var road = pitRoute[1];
        for (int i = 0; i < samples; i++)
        {
            float fraction = i / (float)(samples - 1);
            Vector3 entry = PitPosition(entrance, fraction, 0f, 0f);
            Vector3 side = Vector3.Cross(Vector3.up, PitTangent(entrance, fraction, 0f, 0f)).normalized;
            float station = PitAttachment(entrance.Sample(fraction));
            Vector3 trackEdge = TrackPoint(station, customLayout.InsideSign * RoadWidths(station).x * .5f,
                out _, out _);
            float towardsTrack = Mathf.Sign(Vector3.Dot(trackEdge - entry, side));
            Vector3 pitEdge = entry + side * (towardsTrack * pit.widthMeters * .5f);
            float gap = Vector3.Dot(trackEdge - pitEdge, side) * towardsTrack;
            fillActive[i] = gap > 0 && gap < 12f;
            fill[i * 2] = towardsTrack < 0 ? trackEdge : pitEdge;
            fill[i * 2 + 1] = towardsTrack < 0 ? pitEdge : trackEdge;

            fraction = Mathf.Lerp(.012f, .988f, fraction);
            right[i] = Vector3.Cross(Vector3.up, PitTangent(road, fraction, 0f, 0f)).normalized;
            wall[i] = PitPosition(road, fraction, 0f, 0f) +
                right[i] * pitWallSide * (pit.widthMeters * .5f + PitWallThickness * .5f);
            wallActive[i] = true;
        }
        DrawWatkinsStrip("Paved pit entry gap", asphalt, fill, fillActive);
        DrawWatkinsRail("Concrete pit toolbox wall", concrete, wall, right, wallActive, 0f,
            PitWallThickness * .5f, -.03f, .95f);

        var paint = MakeMaterial(new Color32(230, 229, 216, 255));
        const float halfLength = 3.7f;
        const float halfWidth = 1.50f;
        const float stripe = .09f;
        var vertices = new List<Vector3>(pit.stalls.Length * 16);
        var triangles = new List<int>(pit.stalls.Length * 24);
        foreach (var stall in pit.stalls)
        {
            Vector3 source = TrackPitSpline.Position(stall);
            float f = road.ClosestFraction(source);
            Vector3 center = customLayout.ToTrackSpace(source);
            Vector3 tangent = PitTangent(road, f, 0f, 0f);
            tangent.y = 0;
            tangent.Normalize();
            Vector3 across = Vector3.Cross(Vector3.up, tangent);
            Paint(-halfWidth, -halfWidth + stripe, -halfLength, halfLength);
            Paint(halfWidth - stripe, halfWidth, -halfLength, halfLength);
            Paint(-halfWidth + stripe, halfWidth - stripe, -halfLength, -halfLength + stripe);
            Paint(-halfWidth + stripe, halfWidth - stripe, halfLength - stripe, halfLength);

            void Paint(float left, float rightEdge, float start, float end)
            {
                int i = vertices.Count;
                Add(left, start);
                Add(left, end);
                Add(rightEdge, end);
                Add(rightEdge, start);
                triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }

            void Add(float lane, float distance)
            {
                Vector3 vertex = center + across * lane + tangent * distance;
                vertex.y = WatkinsPitHeight(road, Mathf.Clamp01(f + distance / pitLengths[1])) + .018f;
                vertices.Add(vertex);
            }
        }
        if (triangles.Count > 0)
            AddRoadMesh("White rectangular pit stall outlines", paint, vertices.ToArray(), triangles.ToArray());
    }

    private void DrawWatkinsBootCones(Vector3[] centers, Vector3[] across)
    {
        var orange = MakeMaterial(new Color32(255, 103, 21, 255));
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (int direction = 1; direction >= -1; direction -= 2)
        {
            Vector3 left = FindWallCrossing(-roadHalfWidth, direction);
            Vector3 right = FindWallCrossing(roadHalfWidth, direction);
            int count = Mathf.Max(2, Mathf.CeilToInt(Vector3.Distance(left, right) / 1.15f) + 1);
            for (int i = 0; i < count; i++)
            {
                const int sides = 8;
                Vector3 p = Vector3.Lerp(left, right, i / (float)(count - 1));
                if (MainTrackClearance(p) < .65f) continue;
                int start = vertices.Count;
                for (int j = 0; j < sides; j++)
                {
                    float angle = j * Mathf.PI * 2f / sides;
                    var axis = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    vertices.Add(p + axis * .21f);
                    vertices.Add(p + axis * .047f + Vector3.up * .68f);
                }
                for (int j = 0; j < sides; j++)
                {
                    int a = start + j * 2;
                    int b = start + (j + 1) % sides * 2;
                    triangles.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                    if (j > 0 && j < sides - 1)
                        triangles.AddRange(new[] { start + 1, b + 1, a + 1 });
                }
            }
        }
        AddRoadMesh("Orange Boot closure cones", orange, vertices.ToArray(), triangles.ToArray());

        Vector3 FindWallCrossing(float lane, int direction)
        {
            int first = direction > 0 ? 0 : centers.Length - 1;
            Vector3 previous = centers[first] + across[first] * lane;
            float previousGap = MainTrackClearance(previous);
            for (int i = first + direction; i >= 0 && i < centers.Length; i += direction)
            {
                Vector3 point = centers[i] + across[i] * lane;
                float gap = MainTrackClearance(point);
                if (gap >= WatkinsTrackBarrierOffset)
                    return Vector3.Lerp(previous, point, Mathf.InverseLerp(previousGap, gap, WatkinsTrackBarrierOffset));
                previous = point;
                previousGap = gap;
            }
            return previous;
        }
    }

    private void DrawWatkinsVerge(string name, Material grass, Vector3[] centers, Vector3[] across,
        bool[] clear, float halfWidth)
    {
        if (watkinsTerrain == null) return;
        for (int side = -1; side <= 1; side += 2)
        {
            var vertices = new Vector3[centers.Length * 2];
            for (int i = 0; i < centers.Length; i++)
            {
                Vector3 edge = centers[i] + across[i] * (side * halfWidth);
                edge.y -= .01f;
                Vector3 ground = edge + across[i] * (side * 3f);
                ground.y = WatkinsTerrainHeight(ground) - .025f;
                vertices[i * 2] = side < 0 ? ground : edge;
                vertices[i * 2 + 1] = side < 0 ? edge : ground;
            }
            DrawWatkinsStrip(name, grass, vertices, clear);
        }
    }

    private void DrawWatkinsSteel(string name, Material steel, Vector3[] centers, Vector3[] across, bool[] clear,
        float offset, bool catchFence = false, bool recordInside = false)
    {
        bool[] spans = null;
        if (catchFence)
        {
            spans = new bool[centers.Length];
            for (int i = 0; i < centers.Length - 1; i++)
            {
                if (!clear[i] || !clear[i + 1])
                    continue;
                Vector3 from = centers[i] + across[i] * offset;
                Vector3 to = centers[i + 1] + across[i + 1] * offset;
                spans[i] = Vector3.Distance(from, to) <= 12f && !WatkinsFencePanelOverRoad(from, to);
            }
        }

        if (recordInside && spans != null)
        {
            watkinsInsideFenceCenters = (Vector3[])centers.Clone();
            watkinsInsideFenceAcross = (Vector3[])across.Clone();
            watkinsInsideFencePanels = spans;
        }

        for (int i = 0; i < 3; i++)
        {
            float baseY = .13f + i * .235f;
            DrawWatkinsRail(name, steel, centers, across, clear, offset, WatkinsSteelHalfWidth, baseY, baseY + .205f,
                castShadows: false, spans: spans);
        }
        if (catchFence)
            DrawWatkinsCatchFence(name + " catch fence", centers, across, spans, offset);
    }

    private void DrawWatkinsCatchFence(string name, Vector3[] centers, Vector3[] across,
        bool[] panelAfter, float offset)
    {
        const float bottom = WatkinsRailHeight;
        const float height = 2.62f;
        const float tile = .52f;
        var vertices = new List<Vector3>((centers.Length - 1) * 4);
        var uv = new List<Vector2>((centers.Length - 1) * 4);
        var faces = new List<int>((centers.Length - 1) * 6);
        var posts = new List<Vector3>();
        var postFaces = new List<int>();
        var feet = new Vector3[centers.Length];
        for (int i = 0; i < centers.Length; i++)
            feet[i] = centers[i] + across[i] * offset + Vector3.up * bottom;

        float distance = 0f;
        for (int i = 0; i < centers.Length - 1; i++)
        {
            Vector3 from = feet[i];
            Vector3 to = feet[i + 1];
            float nextDistance = distance + Vector3.Distance(from, to);
            if (panelAfter[i])
            {
                int start = vertices.Count;
                vertices.Add(from);
                vertices.Add(from + Vector3.up * height);
                vertices.Add(to + Vector3.up * height);
                vertices.Add(to);
                uv.Add(new Vector2(distance / tile, 0f));
                uv.Add(new Vector2(distance / tile, height / tile));
                uv.Add(new Vector2(nextDistance / tile, height / tile));
                uv.Add(new Vector2(nextDistance / tile, 0f));
                AddPanel(faces, start, start + 1, start + 2, start + 3);
            }
            distance = nextDistance;
        }
        for (int i = 0; i < centers.Length; i++)
        {
            bool before = i > 0 && panelAfter[i - 1];
            bool after = panelAfter[i];
            if (!(before || after) || (before && after && i % 2 != 0))
                continue;
            Vector3 foot = feet[i];
            Vector3 tangent = Vector3.Cross(across[i], Vector3.up);
            AddPostFace(across[i]);
            AddPostFace(tangent);

            void AddPostFace(Vector3 axis)
            {
                int start = posts.Count;
                posts.Add(foot - axis * .055f);
                posts.Add(foot - axis * .055f + Vector3.up * height);
                posts.Add(foot + axis * .055f + Vector3.up * height);
                posts.Add(foot + axis * .055f);
                AddPanel(postFaces, start, start + 1, start + 2, start + 3);
                posts.Add(posts[start + 3]);
                posts.Add(posts[start + 2]);
                posts.Add(posts[start + 1]);
                posts.Add(posts[start]);
                AddPanel(postFaces, start + 4, start + 5, start + 6, start + 7);
            }
        }
        if (faces.Count == 0)
            return;
        watkinsFenceMaterial ??= MakeTrackFenceMaterial("Watkins Glen chain-link opacity");
        if (watkinsFencePostSteel == null)
        {
            watkinsFencePostSteel = MakeMaterial(new Color32(156, 160, 162, 255));
            watkinsFencePostSteel.SetFloat("_Metallic", .55f);
            watkinsFencePostSteel.SetFloat("_Smoothness", .43f);
        }
        AddRoadMesh(name, watkinsFenceMaterial, vertices.ToArray(), faces.ToArray(), uv.ToArray(), castShadows: false);
        AddRoadMesh(name + " posts", watkinsFencePostSteel, posts.ToArray(), postFaces.ToArray(), castShadows: false);

        static void AddPanel(List<int> indices, int a, int b, int c, int d)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
            indices.Add(a);
            indices.Add(c);
            indices.Add(d);
        }
    }

    private bool WatkinsFencePanelOverRoad(Vector3 start, Vector3 end)
    {
        // Evaluate the whole span, including the panels terminating at alternate-route junctions.
        if (watkinsFenceRacePath == null)
        {
            int count = Mathf.CeilToInt(lapLength / 2f) + 1;
            watkinsFenceRacePath = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 p = customLayout.Sample(i * lapLength / (count - 1), out _, out _);
                watkinsFenceRacePath[i] = new Vector2(p.x, p.z);
            }
        }

        var a = new Vector2(start.x, start.z);
        var b = new Vector2(end.x, end.z);
        float clearance = roadHalfWidth + .16f;
        var pad = Vector2.one * clearance;
        Vector2 low = Vector2.Min(a, b) - pad;
        Vector2 high = Vector2.Max(a, b) + pad;
        float radiusSquared = clearance * clearance;
        for (int i = 1; i < watkinsFenceRacePath.Length; i++)
        {
            Vector2 p = watkinsFenceRacePath[i - 1];
            Vector2 q = watkinsFenceRacePath[i];
            if (Mathf.Max(p.x, q.x) < low.x || Mathf.Min(p.x, q.x) > high.x ||
                Mathf.Max(p.y, q.y) < low.y || Mathf.Min(p.y, q.y) > high.y)
                continue;
            Vector2 u = b - a;
            Vector2 v = q - p;
            float determinant = u.x * v.y - u.y * v.x;
            if (Mathf.Abs(determinant) > 1e-5f)
            {
                Vector2 delta = p - a;
                float alongFence = (delta.x * v.y - delta.y * v.x) / determinant;
                float alongRoad = (delta.x * u.y - delta.y * u.x) / determinant;
                if (alongFence >= 0f && alongFence <= 1f && alongRoad >= 0f && alongRoad <= 1f)
                    return true;
            }
            if (DistanceSquared(a, p, q) < radiusSquared || DistanceSquared(b, p, q) < radiusSquared ||
                DistanceSquared(p, a, b) < radiusSquared || DistanceSquared(q, a, b) < radiusSquared)
                return true;
        }
        return false;

        static float DistanceSquared(Vector2 point, Vector2 from, Vector2 to)
        {
            Vector2 direction = to - from;
            float lengthSquared = direction.sqrMagnitude;
            float fraction = lengthSquared > 0f
                ? Mathf.Clamp01(Vector2.Dot(point - from, direction) / lengthSquared) : 0f;
            return (point - from - direction * fraction).sqrMagnitude;
        }
    }

    private void DrawWatkinsRail(string name, Material material, Vector3[] centers, Vector3[] across, bool[] clear,
        float offset, float halfWidth, float bottom, float top, bool castShadows = true, bool[] spans = null)
    {
        // Cap and both faces share the same sampled rail, including its openings.
        for (int face = 0; face < 3; face++)
        {
            var vertices = new Vector3[centers.Length * 2];
            for (int i = 0; i < centers.Length; i++)
            {
                Vector3 left = centers[i] + across[i] * (offset - halfWidth);
                Vector3 right = centers[i] + across[i] * (offset + halfWidth);
                vertices[i * 2] = (face == 2 ? right : left) + Vector3.up * (face == 1 ? bottom : top);
                vertices[i * 2 + 1] = (face == 1 ? left : right) + Vector3.up * (face == 2 ? bottom : top);
            }
            DrawWatkinsStrip(name, material, vertices, clear, castShadows, spans);
        }
    }

    private void DrawWatkinsStrip(string name, Material material, Vector3[] vertices, bool[] clear,
        bool castShadows = true, bool[] spans = null)
    {
        var triangles = new List<int>((clear.Length - 1) * 6);
        for (int i = 1; i < clear.Length; i++)
        {
            if (!clear[i - 1] || !clear[i] || (spans != null && !spans[i - 1])) continue;
            int a = i * 2 - 2;
            triangles.Add(a);
            triangles.Add(a + 2);
            triangles.Add(a + 3);
            triangles.Add(a);
            triangles.Add(a + 3);
            triangles.Add(a + 1);
        }
        if (triangles.Count > 0)
            AddRoadMesh(name, material, vertices, triangles.ToArray(), castShadows: castShadows);
    }
}
