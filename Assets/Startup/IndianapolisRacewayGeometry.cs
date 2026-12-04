using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float IndianapolisWallOverlap = .12f;
    private const float IndianapolisPitPavementOverhang = .045f;
    private const float IndianapolisPitDividerSetback = 1.5f;
    private const float IndianapolisPitWallOffset = 10.66802f;
    private const int IndianapolisPitRibbonStrips = 12;
    private const float IndianapolisStallWallStartMeters = 18f;
    private const float IndianapolisPitJoinTangentReach = 2f;
    // Keep a short wall beyond the south access to join the infield perimeter.
    private static readonly (float North, float South)[] IndianapolisStallWallOpenings =
        { (75f, 54f), (11f, -15f), (-77f, -98.75f) };
    // The original north end of the surveyed straight frontage still bounds the stall pads.
    private static readonly Vector3 IndianapolisStallFrontageStartSource = new(-87.721615f, 0f, 99.97460f);
    private float indianapolisPitStallFrontageStart;

    private bool UsesIndianapolisLayout => customLayout != null &&
        definition?.id is LucasOilRacewayParkTrackId or IndianapolisBakedTrackId;

    private bool UsesIndianapolisProceduralGeometry => UsesIndianapolisLayout && definition.id == LucasOilRacewayParkTrackId;

    private Vector3 IndianapolisOuterEdge(float station, out Vector3 outward)
    {
        float side = -customLayout.InsideSign;
        Vector3 edge = TrackPoint(station, side * RoadWidths(station).x * .5f, out var forward, out _);
        outward = Vector3.Cross(Vector3.up, forward).normalized * side;
        return edge;
    }

    private void AddBankedOvalDrivingGeometry(Material pavement, Material markings)
    {
        bool indianapolisTrim = UsesIndianapolisProceduralGeometry;
        bool paintInsideEdge = indianapolisTrim || UsesGradedOvalPrototype || UsesLevelApronOval;
        int rows = customLayout.Samples;
        float inside = customLayout.InsideSign;
        var wallEdge = new Vector3[rows];
        var outward = new Vector3[rows];
        var raceInside = new Vector3[rows];
        var raceOutside = new Vector3[rows];
        var apronInside = new Vector3[rows];
        var stripeInside = paintInsideEdge ? new Vector3[rows] : null;
        var stripeOutside = paintInsideEdge ? new Vector3[rows] : null;
        for (int i = 0; i < rows; i++)
        {
            float station = customLayout.SampleDistance(i);
            Vector2 widths = RoadWidths(station);
            float half = widths.x * .5f;
            wallEdge[i] = IndianapolisOuterEdge(station, out outward[i]);
            raceInside[i] = TrackPoint(station, inside * half, out _, out _);
            raceOutside[i] = TrackPoint(station, -inside * (half + IndianapolisWallOverlap), out _, out _);
            apronInside[i] = TrackPoint(station, inside * (half + widths.y), out _, out _);
            if (paintInsideEdge)
            {
                stripeInside[i] = raceInside[i] + Vector3.up * .018f;
                stripeOutside[i] = TrackPoint(station, inside * (half - .10f), out _, out _) + Vector3.up * .018f;
            }
        }

        AddIndianapolisStrip("Racing surface", pavement, raceInside, raceOutside, true);
        if (UsesRichmondGisPrototype)
            AddRichmondGisApron(pavement, apronInside, raceInside);
        else
            AddIndianapolisStrip("Apron asphalt", pavement, apronInside, raceInside, true);
        if (paintInsideEdge)
        {
            string name = indianapolisTrim ? "IRP interior oval boundary paint" : "Inside edge paint";
            Material paint = indianapolisTrim ? MakeMaterial(new Color32(216, 180, 58, 255)) : markings;
            AddIndianapolisStrip(name, paint, stripeInside, stripeOutside, true, castShadows: false);
        }
        Material concrete = MakeMaterial(new Color32(222, 223, 218, 255));
        if (UsesLevelApronOval)
            AddBankedOutsideWall(curvedFence: true, concrete: concrete);
        else if (UsesAceSpeedwayLayout && GetAceSpeedwayLayout().outerWallOpenings is { Length: > 0 })
            AddAceSpeedwayOutsideWall(concrete);
        else
            AddIndianapolisWall("Outside track wall", concrete, wallEdge, outward, .40f, -.09f, .87f, true);
        if (paintInsideEdge && !UsesLevelApronOval)
            AddIndianapolisCatchFence(wallEdge, outward, indianapolisTrim ? "IRP catch fence" : "Catch fence");
        AddBankedOvalRaceMarkers(markings);
    }

    private void AddIndianapolisCatchFence(Vector3[] edge, Vector3[] outward, string name)
    {
        Material galvanized = MakeMaterial(new Color32(130, 139, 146, 255));
        const int railRows = 600;
        var rail = new Vector3[railRows];
        var solid = new Vector3[railRows];
        for (int i = 0; i < railRows; i++)
        {
            int sample = i * edge.Length / railRows;
            rail[i] = edge[sample] + outward[sample] * .36f;
            solid[i] = outward[sample];
        }
        float[] heights = { 1.06f, 1.40f, 1.91f, 2.44f, 2.98f, 3.23f };
        for (int i = 0; i < heights.Length; i++)
            AddIndianapolisWall($"{name} rail {i + 1}", galvanized, rail, solid,
                .021f, heights[i], heights[i] + .023f, true, castShadows: false);

        const int posts = 170;
        for (int i = 0; i < posts; i++)
        {
            int sample = i * edge.Length / posts;
            var post = Box(name + " post", transform,
                edge[sample] + outward[sample] * .38f + Vector3.up * 1.905f,
                new Vector3(.07f, 2.75f, .07f), galvanized);
            post.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    private void AddBankedOvalRaceMarkers(Material markings, bool includeRestart = true)
    {
        float finish = definition.StartFinishFraction * lapLength;
        for (int shade = 0; shade < 2; shade++)
        {
            var vertices = new List<Vector3>(320);
            var triangles = new List<int>(480);
            for (int row = 0; row < 4; row++)
                for (int lane = 0; lane < 40; lane++)
                    if ((row + lane) % 2 == shade)
                        AddPaintPatch(vertices, triangles, finish + (row - 2) * .18f, .18f,
                            -.5f + lane / 40f, -.5f + (lane + 1) / 40f);
            Material material = shade == 0 ? markings : MakeMaterial(new Color32(35, 36, 37, 255));
            AddRoadMesh($"Start finish checker {shade}", material, vertices.ToArray(), triangles.ToArray(), castShadows: false);
        }

        if (includeRestart && (!UsesLevelApronOval || UsesMichiganGisPrototype) && definition.raceMarkers?.hasRestartZone == true)
        {
            float restartStart = definition.raceMarkers.restartZoneStart * lapLength;
            if (UsesGradedOvalPrototype)
            {
                const float stripeOffset = .28f;
                AddRestart("Restart zone Start", restartStart - stripeOffset, .26f);
                AddRestart("Restart zone Start", restartStart + stripeOffset, .26f);
            }
            else
                AddRestart("Restart zone Start", restartStart);
            AddRestart("Restart zone End", definition.raceMarkers.restartZoneEnd * lapLength);
        }

        void AddRestart(string name, float station, float depth = .37f)
        {
            var vertices = new List<Vector3>(4);
            var triangles = new List<int>(6);
            AddPaintPatch(vertices, triangles, station - depth * .5f, depth, -.49f, .49f);
            AddRoadMesh(name, markings, vertices.ToArray(), triangles.ToArray(), castShadows: false);
        }

        void AddPaintPatch(List<Vector3> vertices, List<int> triangles, float station, float depth, float left, float right)
        {
            int row = vertices.Count;
            float startWidth = RoadWidths(station).x;
            float endWidth = RoadWidths(station + depth).x;
            vertices.Add(TrackPoint(station, startWidth * left, out _, out _) + Vector3.up * .018f);
            vertices.Add(TrackPoint(station, startWidth * right, out _, out _) + Vector3.up * .018f);
            vertices.Add(TrackPoint(station + depth, endWidth * left, out _, out _) + Vector3.up * .018f);
            vertices.Add(TrackPoint(station + depth, endWidth * right, out _, out _) + Vector3.up * .018f);
            AddIndianapolisPavingFace(vertices, triangles, row, row + 2, row + 1);
            AddIndianapolisPavingFace(vertices, triangles, row + 1, row + 2, row + 3);
        }
    }

    private void DrawIndianapolisPitRibbon(string objectName, TrackPitSpline spline, float width, Material asphalt,
        float startHeight, float endHeight, float? mapEntryStation, float? mapExitStation)
    {
        const int strips = IndianapolisPitRibbonStrips;
        const int stride = strips + 1;
        bool through = !mapEntryStation.HasValue && !mapExitStation.HasValue;
        bool entry = mapEntryStation.HasValue;
        float inside = customLayout.InsideSign;
        Vector3 joinTangent = IndianapolisPitJoinTangent();
        float worldLength = spline.Length * Vector3.Distance(customLayout.ToTrackSpace(Vector3.zero), customLayout.ToTrackSpace(Vector3.right));
        int segments = Mathf.Max(2, Mathf.CeilToInt(worldLength / .48f));
        int rows = segments + (through ? 3 : 1);
        var vertices = new Vector3[rows * stride];
        var outline = new Vector2[rows * 2];
        for (int row = 0; row < rows; row++)
        {
            int step = row - (through ? 1 : 0);
            float fraction = Mathf.Clamp01(step / (float)segments);
            Vector3 center = PitPosition(spline, fraction, startHeight, endHeight);
            Vector3 tangent = PitTangent(spline, fraction, startHeight, endHeight);
            tangent.y = 0f;
            tangent.Normalize();
            if (through || entry)
            {
                // Identical cross-sections where the flared entry meets the pit road.
                float joinDistance = (through ? fraction : 1f - fraction) * worldLength;
                tangent = IndianapolisPitRibbonHeading(tangent, joinTangent, joinDistance);
            }
            if (step < 0 || step > segments)
                center += tangent * (step < 0 ? -.11f : .11f) - Vector3.up * .002f;
            Vector3 across = Vector3.Cross(Vector3.up, tangent);
            float progress = through ? 1f : entry ? fraction : 1f - fraction;
            float shoulderScale = entry ? Mathf.Lerp(.32f, 1f, progress * (2f - progress)) :
                Mathf.Max(Mathf.SmoothStep(.36f, 1f, progress), Mathf.Lerp(.32f, 1f, progress));
            float half = width * .5f * shoulderScale + IndianapolisPitPavementOverhang;
            // Grow the infield half toward the entire stall deck. The apron-side
            // edge and the driving centerline keep their original alignment.
            float infieldHalf = entry
                ? Mathf.SmoothStep(half, IndianapolisPitWallOffset + IndianapolisPitPavementOverhang, progress)
                : half;
            int first = row * stride;
            for (int j = 0; j <= strips; j++)
            {
                float crossSection = 2f * j / strips - 1f;
                float lateral = crossSection * (inside * crossSection > 0f ? infieldHalf : half);
                Vector3 point = center + across * lateral;
                vertices[first + j] = through ? point : GradeIndianapolisPitShoulder(point, Mathf.Abs(lateral), half);
            }
            outline[row] = MapPoint(vertices[first]);
            outline[outline.Length - 1 - row] = MapPoint(vertices[first + strips]);
        }
        mapPitRibbons.Add(outline);
        if (mapEntryStation.HasValue)
            AddMapPitJoin(outline[0], outline[outline.Length - 1], mapEntryStation.Value);
        if (mapExitStation.HasValue)
            AddMapPitJoin(outline[rows - 1], outline[rows], mapExitStation.Value);
        if (!UsesIndianapolisProceduralGeometry)
            return;

        var triangles = new List<int>((rows - 1) * strips * 6);
        for (int row = 0; row < rows - 1; row++)
        {
            int start = row * stride;
            for (int j = 0; j < strips; j++)
            {
                int a = start + j;
                AddIndianapolisPavingFace(vertices, triangles, a, a + stride, a + 1);
                AddIndianapolisPavingFace(vertices, triangles, a + 1, a + stride, a + stride + 1);
            }
        }
        AddRoadMesh(objectName + " asphalt", asphalt, vertices, triangles.ToArray());
    }

    private Vector3 IndianapolisPitJoinTangent()
    {
        var pit = definition.pitRoad;
        Vector3 tangent = TrackPitSpline.Position(pit.points[1]) -
            TrackPitSpline.Position(pit.entrance[pit.entrance.Length - 2]);
        tangent.y = 0f;
        return tangent.normalized;
    }

    private static Vector3 IndianapolisPitRibbonHeading(Vector3 tangent, Vector3 joinTangent, float joinDistance) =>
        Vector3.Lerp(joinTangent, tangent, Mathf.SmoothStep(0f, 1f, joinDistance / IndianapolisPitJoinTangentReach)).normalized;

    private Vector3 GradeIndianapolisPitShoulder(Vector3 point, float lateral, float halfWidth)
    {
        float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, point);
        Vector2 widths = RoadWidths(station);
        float inside = customLayout.InsideSign;
        Vector3 apron = TrackPoint(station, inside * (widths.x * .5f + widths.y), out var forward, out _);
        Vector3 inward = Vector3.Cross(Vector3.up, forward).normalized * inside;
        float separation = Vector3.Dot(point - apron, inward);
        const float shoulderBlend = 2.2f;
        if (separation < shoulderBlend)
        {
            // A narrow median between converging ribbons cannot take the full banking change.
            // Share the apron edge grade here and feather into the existing pit road profile.
            float nearApron = 1f - Mathf.SmoothStep(0f, 1f, separation / shoulderBlend);
            float drivingLane = Mathf.Min(1.08f, halfWidth * .75f);
            float towardShoulder = Mathf.InverseLerp(drivingLane, halfWidth, lateral);
            float acrossLane = Mathf.SmoothStep(.4f, 1f, towardShoulder);
            point.y = Mathf.Lerp(point.y, apron.y - .004f, nearApron * acrossLane);
        }
        return point;
    }

    private void AddIndianapolisPitWorkArea(TrackPitSpline spline, TrackPitRoad pit, Material pavement,
        Material markings, float startHeight, float endHeight)
    {
        float half = pit.widthMeters * .5f;
        float frontageStart = spline.ClosestFraction(IndianapolisStallFrontageStartSource);
        float stallStart = IndianapolisStallWallStartMeters / pitLengths[1];
        int padRows = Mathf.Max(2, Mathf.CeilToInt(pitLengths[1] / .5f) + 1);
        var padInside = new Vector3[padRows];
        var padOutside = new Vector3[padRows];
        Vector3 joinTangent = IndianapolisPitJoinTangent();
        for (int i = 0; i < padRows; i++)
        {
            float fraction = i / (float)(padRows - 1);
            Vector3 center = PitPosition(spline, fraction, startHeight, endHeight);
            Vector3 tangent = PitTangent(spline, fraction, startHeight, endHeight);
            tangent.y = 0f;
            Vector3 heading = IndianapolisPitRibbonHeading(tangent.normalized, joinTangent, fraction * pitLengths[1]);
            Vector3 side = Vector3.Cross(Vector3.up, heading) * pitWallSide;
            // Share the entry's last planar section with a small overlap beneath the asphalt.
            if (i == 0)
                center -= heading * .01f;
            float beyondWall = Mathf.SmoothStep(IndianapolisPitPavementOverhang, .9f, fraction / stallStart);
            padInside[i] = center + side * (half - .025f) - Vector3.up * .003f;
            padOutside[i] = center + side * (IndianapolisPitWallOffset + beyondWall) - Vector3.up * .003f;
        }

        int rows = Mathf.Max(2, Mathf.CeilToInt((pitLengths[1] - indianapolisPitStallFrontageStart) / .5f) + 1);
        var frontage = new List<Vector3>();
        var frontageTriangles = new List<int>();
        for (int i = 0; i < rows; i++)
        {
            float fraction = Mathf.Lerp(frontageStart, 1f, i / (float)(rows - 1));
            Vector3 center = PitPosition(spline, fraction, startHeight, endHeight);
            Vector3 stallSide = StallSide(fraction);
            Vector3 pitEdge = center - stallSide * half;
            float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, pitEdge);
            Vector2 widths = RoadWidths(station);
            Vector3 apronEdge = TrackPoint(station, customLayout.InsideSign * (widths.x * .5f + widths.y), out _, out _);
            float gap = Vector3.Dot(pitEdge - apronEdge, stallSide);
            int start = frontage.Count;
            frontage.Add(pitEdge + stallSide * .018f - Vector3.up * .002f);
            frontage.Add((gap > 0f ? apronEdge - stallSide * .020f : pitEdge) - Vector3.up * .002f);
            if (i > 0)
            {
                AddIndianapolisPavingFace(frontage, frontageTriangles, start - 2, start, start - 1);
                AddIndianapolisPavingFace(frontage, frontageTriangles, start - 1, start, start + 1);
            }
        }
        AddRoadMesh("Pit apron frontage asphalt", pavement, frontage.ToArray(), frontageTriangles.ToArray());
        AddIndianapolisStrip("Pit stall working concrete", pavement, padInside, padOutside, false);

        Material wall = MakeMaterial(new Color32(222, 223, 218, 255));
        Vector3 frontageFirst = spline.Sample(frontageStart);
        Vector3 frontageLast = spline.Sample(1f);
        int wallSection = 1;
        float wallStart = stallStart;
        foreach (var (north, south) in IndianapolisStallWallOpenings)
        {
            AddWallRun($"Pit stall side wall {wallSection++}", wallStart, WallGapFraction(north),
                IndianapolisPitWallOffset, -.09f);
            wallStart = WallGapFraction(south);
        }
        AddWallRun($"Pit stall side wall {wallSection}", wallStart, 1f, IndianapolisPitWallOffset, -.09f);
        // Keep the full pit width clear and carry the divider around the new approach.
        float setback = IndianapolisPitDividerSetback / pitLengths[1];
        AddWallRun("Pit road apron divider", setback, 1f - setback,
            -(half + IndianapolisPitPavementOverhang), -.12f);

        var paintVertices = new List<Vector3>(pit.stalls.Length * 16);
        var paintTriangles = new List<int>(pit.stalls.Length * 24);
        foreach (var stall in pit.stalls)
        {
            Vector3 source = TrackPitSpline.Position(stall);
            float fraction = spline.ClosestFraction(source);
            Vector3 center = customLayout.ToTrackSpace(source);
            center.y = PitHeight(startHeight, endHeight, fraction) + .023f;
            Vector3 along = PitTangent(spline, fraction, startHeight, endHeight);
            along.y = 0f;
            along = along.normalized * 2.435f;
            Vector3 side = StallSide(fraction) * 2.15f;
            Vector3[] corners = { center - along - side, center + along - side, center + along + side, center - along + side };
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 a = corners[i], b = corners[(i + 1) % corners.Length];
                Vector3 cross = Vector3.Cross(Vector3.up, b - a).normalized * .045f;
                int first = paintVertices.Count;
                paintVertices.Add(a - cross);
                paintVertices.Add(a + cross);
                paintVertices.Add(b - cross);
                paintVertices.Add(b + cross);
                AddIndianapolisPavingFace(paintVertices, paintTriangles, first, first + 2, first + 1);
                AddIndianapolisPavingFace(paintVertices, paintTriangles, first + 1, first + 2, first + 3);
            }
        }
        AddRoadMesh("IRP painted pit boxes", markings, paintVertices.ToArray(), paintTriangles.ToArray(), castShadows: false);

        Vector3 StallSide(float fraction) =>
            Vector3.Cross(Vector3.up, PitTangent(spline, fraction, startHeight, endHeight)).normalized * pitWallSide;

        float WallGapFraction(float northing)
        {
            float position = Mathf.InverseLerp(frontageFirst.z, frontageLast.z, northing);
            return spline.ClosestFraction(Vector3.Lerp(frontageFirst, frontageLast, position));
        }

        void AddWallRun(string name, float start, float end, float offset, float bottom)
        {
            if (end <= start) return;
            int count = Mathf.Max(2, Mathf.CeilToInt((end - start) * spline.Length / .5f) + 1);
            var faces = new Vector3[count];
            var normals = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float fraction = Mathf.Lerp(start, end, i / (float)(count - 1));
                Vector3 stallSide = StallSide(fraction);
                normals[i] = stallSide * Mathf.Sign(offset);
                faces[i] = PitPosition(spline, fraction, startHeight, endHeight) + stallSide * offset;
            }
            AddIndianapolisWall(name, wall, faces, normals, .28f, bottom, .79f, false);
        }
    }

    private void AddIndianapolisStrip(string name, Material material, Vector3[] left, Vector3[] right, bool loop,
        bool castShadows = true)
    {
        int rows = left.Length;
        var vertices = new Vector3[rows * 2];
        var triangles = new List<int>(rows * 6);
        for (int i = 0; i < rows; i++)
        {
            vertices[i * 2] = left[i];
            vertices[i * 2 + 1] = right[i];
        }
        for (int i = 0; i < (loop ? rows : rows - 1); i++)
        {
            int a = i * 2, b = (i + 1) % rows * 2;
            AddIndianapolisPavingFace(vertices, triangles, a, b, a + 1);
            AddIndianapolisPavingFace(vertices, triangles, a + 1, b, b + 1);
        }
        AddRoadMesh(name, material, vertices, triangles.ToArray(), castShadows: castShadows);
    }

    private static void AddIndianapolisPavingFace(IReadOnlyList<Vector3> vertices, List<int> triangles, int a, int b, int c)
    {
        float facing = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).y;
        if (Mathf.Abs(facing) <= .000001f) return;
        triangles.Add(a);
        triangles.Add(facing > 0f ? b : c);
        triangles.Add(facing > 0f ? c : b);
    }

    private void AddIndianapolisWall(string name, Material material, Vector3[] edge, Vector3[] solid,
        float thickness, float bottom, float top, bool loop, bool castShadows = true, float[] footing = null)
    {
        var vertices = new List<Vector3>(edge.Length * 4);
        var triangles = new List<int>(edge.Length * 24 + (loop ? 0 : 12));
        AppendIndianapolisSolidStrip(vertices, triangles, edge, solid, thickness, bottom, top, loop, footing);
        AddRoadMesh(name, material, vertices.ToArray(), triangles.ToArray(), castShadows: castShadows);
    }

    private static void AppendIndianapolisSolidStrip(List<Vector3> vertices, List<int> triangles,
        Vector3[] edge, Vector3[] solid, float thickness, float bottom, float top, bool loop, float[] footing = null)
    {
        int rows = edge.Length;
        int offset = vertices.Count;
        for (int i = 0; i < rows; i++)
        {
            Vector3 outer = edge[i] + solid[i] * thickness;
            float baseOffset = footing == null ? bottom : Mathf.Min(bottom, footing[i] - edge[i].y);
            vertices.Add(edge[i] + Vector3.up * baseOffset);
            vertices.Add(outer + Vector3.up * baseOffset);
            vertices.Add(outer + Vector3.up * top);
            vertices.Add(edge[i] + Vector3.up * top);
        }
        bool flip = Vector3.Dot(Vector3.Cross(edge[1] - edge[0], Vector3.up), solid[0]) < 0f;
        for (int i = 0; i < (loop ? rows : rows - 1); i++)
        {
            int start = i * 4, next = (i + 1) % rows * 4;
            for (int side = 0; side < 4; side++)
            {
                int end = (side + 1) % 4;
                Face(start + side, next + side, next + end, start + end);
            }
        }
        if (!loop)
        {
            Face(0, 1, 2, 3);
            int last = (rows - 1) * 4;
            Face(last + 3, last + 2, last + 1, last);
        }
        void Face(int a, int b, int c, int d)
        {
            triangles.Add(offset + a);
            triangles.Add(offset + (flip ? c : b));
            triangles.Add(offset + (flip ? b : c));
            triangles.Add(offset + a);
            triangles.Add(offset + (flip ? d : c));
            triangles.Add(offset + (flip ? c : d));
        }
    }
}
