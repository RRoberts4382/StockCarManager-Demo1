using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float IndianapolisInfieldWallThickness = .28f;
    private const float IndianapolisInfieldWallCap = .79f;
    private const float IndianapolisInfieldWallStep = .40f;
    private const float IndianapolisInfieldRoadClearance = .95f;

    private static bool IsIndianapolisPerimeterAccess(string name) => name is
        "North infield diagonal service road" or "East infield crossing" or "South infield access spur";

    private void AddIndianapolisInfieldWall(Func<float, float, float> terrainHeight,
        Vector3[] sourcePitEntry, List<Vector2[]> accessRoads)
    {
        if (pitRoute == null || pitLengths[1] <= IndianapolisStallWallStartMeters)
            return;

        var pit = pitRoute[1];
        float northFraction = IndianapolisStallWallStartMeters / pitLengths[1];
        Vector3 south = PitFace(1f, out Vector3 southNormal);
        Vector3 north = PitFace(northFraction, out Vector3 northNormal);
        float start = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, south);
        float finish = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, north);
        if (finish < start)
            finish += lapLength;
        Vector3 northEdge = RaceInnerEdge(finish, out Vector3 northInward);
        float setback = Vector3.Dot(north - northEdge, northInward);
        const float southJoinLength = 32f;
        const float pitGroundBlend = 6f;
        const float pitWallBlend = .65f;
        const float returnLength = 10f;
        float sourceScale = (customLayout.ToTrackSpace(Vector3.right) -
            customLayout.ToTrackSpace(Vector3.zero)).x;
        float roadClearance = IndianapolisInfieldRoadClearance / sourceScale;

        // Continue the south stall wall tangentially onto the reference setback.
        Vector3 southJoin = Reference(southJoinLength);
        Vector3 southHandle = south + FlatPitTangent(1f) * (southJoinLength / 3f);
        Vector3 trackHandle = southJoin - (Reference(southJoinLength + .5f) -
            Reference(southJoinLength - .5f)) * (southJoinLength / 3f);
        var pitApproach = BuildPitApproach();
        float length = finish - start;
        int rows = Mathf.CeilToInt(length / IndianapolisInfieldWallStep) + 1;
        var line = new Vector3[rows];
        var inward = new Vector3[rows];
        var open = new bool[rows];
        for (int i = 0; i < rows; i++)
        {
            float distance = length * i / (rows - 1);
            Vector3 edge = RaceInnerEdge(start + distance, out inward[i]);
            Vector3 point = edge + inward[i] * setback;
            float gradeBlend = 0f;
            float pavementGrade = 0f;
            if (distance < southJoinLength)
            {
                float t = distance / southJoinLength;
                Vector3 a = Vector3.Lerp(south, southHandle, t);
                Vector3 b = Vector3.Lerp(southHandle, trackHandle, t);
                Vector3 c = Vector3.Lerp(trackHandle, southJoin, t);
                point = Vector3.Lerp(Vector3.Lerp(a, b, t), Vector3.Lerp(b, c, t), t);
                gradeBlend = 1f - Mathf.SmoothStep(0f, 1f, distance / pitGroundBlend);
                pavementGrade = south.y;
            }
            else if (length - distance < 165f && ApproachAt(point, inward[i], out Vector3 approach))
            {
                // Keep the nominal setback until it intersects the wide pit entry. Blend
                // onto its stall-side edge, so the wall leaves the entire flare usable.
                float offset = Vector3.Dot(approach - point, inward[i]);
                float blend = Mathf.Clamp01(.5f + .5f * offset / pitWallBlend);
                float join = 1f - Mathf.SmoothStep(0f, 1f, (length - distance) / pitGroundBlend);
                float softOffset = offset * blend + pitWallBlend * blend * (1f - blend);
                point += inward[i] * Mathf.Lerp(softOffset, offset, join);
                gradeBlend = Mathf.Max(blend, join);
                pavementGrade = approach.y;
            }
            point.y = Mathf.Lerp(GroundAt(point), pavementGrade, gradeBlend);
            line[i] = point;
            open[i] = !RoadsClear(point);
        }
        line[0] = south;
        line[rows - 1] = north;
        if (open[0] || open[rows - 1])
            throw new InvalidOperationException("An Indianapolis access road overlaps an infield wall tie-in.");

        // Sweep the downstream end toward the infield as far as the paved road permits.
        // One depth per opening keeps the curve smooth even for an oblique road.
        for (int i = 1; i < rows - 1; i++)
        {
            if (open[i] || !open[i - 1])
                continue;
            int previous = i - 1;
            while (previous > 0 && open[previous])
                previous--;
            float step = length / (rows - 1);
            float depth = Mathf.Clamp((i - previous - 1) * step * .22f, 1.6f, 3.5f);
            int count = Mathf.Min(rows - 1 - i, Mathf.CeilToInt(returnLength / step));
            while (depth > .15f && !ReturnClear(i, count, step, depth))
                depth *= .75f;
            if (depth <= .15f)
                continue;
            for (int offset = 0; offset < count && !open[i + offset]; offset++)
            {
                int row = i + offset;
                Vector3 point = ReturnPoint(row, offset * step, depth);
                point.y = Mathf.Lerp(line[row].y, GroundAt(point), ReturnBlend(offset * step));
                line[row] = point;
            }
        }

        Material concrete = MakeMaterial(new Color32(222, 223, 218, 255));
        Material galvanized = MakeMaterial(new Color32(130, 139, 146, 255));
        int section = 0;
        for (int first = 0; first < rows;)
        {
            if (open[first])
            {
                first++;
                continue;
            }
            int end = first + 1;
            while (end < rows && !open[end])
                end++;
            if (end - first >= 2)
            {
                var edge = new Vector3[end - first];
                var solid = new Vector3[edge.Length];
                Array.Copy(line, first, edge, 0, edge.Length);
                for (int i = 0; i < solid.Length; i++)
                {
                    Vector3 tangent = edge[Mathf.Min(i + 1, edge.Length - 1)] - edge[Mathf.Max(0, i - 1)];
                    solid[i] = Vector3.Cross(Vector3.up, tangent).normalized * customLayout.InsideSign;
                }
                if (first == 0)
                    solid[0] = southNormal;
                if (end == rows)
                    solid[solid.Length - 1] = northNormal;
                // The cap follows the paved tie-ins, while the footing reaches the
                // finished grass on both sides of the concrete.
                var footing = new float[edge.Length];
                for (int i = 0; i < footing.Length; i++)
                {
                    Vector3 thickness = solid[i] * IndianapolisInfieldWallThickness;
                    float lower = Mathf.Min(GroundAt(edge[i]), GroundAt(edge[i] + thickness * .5f));
                    footing[i] = Mathf.Min(lower, GroundAt(edge[i] + thickness)) - .09f;
                }
                AddIndianapolisWall($"Infield perimeter wall {++section}", concrete, edge, solid,
                    IndianapolisInfieldWallThickness, -.09f, IndianapolisInfieldWallCap, false, footing: footing);
                AddIndianapolisInfieldCatchFence(section, galvanized, edge, solid);
            }
            first = end;
        }

        Vector3 FlatPitTangent(float fraction)
        {
            Vector3 tangent = PitTangent(pit, fraction, pitHeights[1], pitHeights[2]);
            tangent.y = 0f;
            return tangent.normalized;
        }

        Vector3 PitFace(float fraction, out Vector3 normal)
        {
            normal = Vector3.Cross(Vector3.up, FlatPitTangent(fraction)) * pitWallSide;
            return PitPosition(pit, fraction, pitHeights[1], pitHeights[2]) +
                normal * IndianapolisPitWallOffset;
        }

        Vector3 RaceInnerEdge(float distance, out Vector3 normal)
        {
            float side = customLayout.InsideSign;
            Vector3 edge = TrackPoint(distance, side * RoadWidths(distance).x * .5f, out Vector3 forward, out _);
            normal = Vector3.Cross(Vector3.up, forward).normalized * side;
            return edge;
        }

        Vector3 Reference(float distance)
        {
            Vector3 edge = RaceInnerEdge(start + distance, out Vector3 normal);
            return edge + normal * setback;
        }

        Vector3[] BuildPitApproach()
        {
            const int stride = IndianapolisPitRibbonStrips + 1;
            int entryRows = sourcePitEntry.Length / stride;
            int throughSteps = Mathf.CeilToInt(IndianapolisStallWallStartMeters / IndianapolisInfieldWallStep);
            var approach = new Vector3[entryRows + throughSteps + 1];
            int rim = pitWallSide < 0 ? 0 : stride - 1;
            for (int i = 0; i < entryRows; i++)
            {
                Vector3 edge = customLayout.ToTrackSpace(sourcePitEntry[i * stride + rim]);
                Vector3 middle = customLayout.ToTrackSpace(sourcePitEntry[i * stride + (stride - 1) / 2]);
                Vector3 underlap = middle - edge;
                underlap.y = 0f;
                approach[i] = edge + underlap.normalized * IndianapolisPitPavementOverhang;
            }
            // The entry and the pit road share this heading, including the stall deck.
            Vector3 joinTangent = IndianapolisPitJoinTangent();
            for (int i = 0; i <= throughSteps; i++)
            {
                float fraction = northFraction * i / throughSteps;
                Vector3 heading = IndianapolisPitRibbonHeading(FlatPitTangent(fraction), joinTangent,
                    fraction * pitLengths[1]);
                Vector3 side = Vector3.Cross(Vector3.up, heading) * pitWallSide;
                approach[entryRows + i] = PitPosition(pit, fraction, pitHeights[1], pitHeights[2]) +
                    side * IndianapolisPitWallOffset;
            }
            return approach;
        }

        bool ApproachAt(Vector3 point, Vector3 normal, out Vector3 result)
        {
            Vector3 along = Vector3.Cross(normal, Vector3.up);
            float closest = float.NegativeInfinity;
            result = default;
            for (int i = 1; i < pitApproach.Length; i++)
            {
                Vector3 a = pitApproach[i - 1], b = pitApproach[i];
                float before = Vector3.Dot(a - point, along), after = Vector3.Dot(b - point, along);
                if (before * after > 0f || Mathf.Abs(before - after) < .00001f)
                    continue;
                Vector3 intersection = Vector3.Lerp(a, b, before / (before - after));
                float inwardOffset = Vector3.Dot(intersection - point, normal);
                if (inwardOffset > closest)
                {
                    result = intersection;
                    closest = inwardOffset;
                }
            }
            return !float.IsNegativeInfinity(closest);
        }

        bool RoadsClear(Vector3 point)
        {
            Vector3 source = customLayout.ToSourceSpace(point);
            var location = new Vector2(source.x, source.z);
            foreach (var road in accessRoads)
            {
                if (InsideIndianapolisOutline(road, location))
                    return false;
                for (int i = 0; i < road.Length; i++)
                {
                    Vector2 delta = location - road[i];
                    Vector2 side = road[(i + 1) % road.Length] - road[i];
                    if (side.sqrMagnitude < .000001f)
                        continue;
                    Vector2 nearest = side * Mathf.Clamp01(Vector2.Dot(delta, side) / side.sqrMagnitude);
                    if ((delta - nearest).sqrMagnitude < roadClearance * roadClearance)
                        return false;
                }
            }
            return true;
        }

        float ReturnBlend(float distance)
        {
            // Both the slope and the curvature reach zero at the main wall.
            float t = Mathf.Clamp01(distance / returnLength);
            return 1f - t * t * t * (10f + t * (6f * t - 15f));
        }

        Vector3 ReturnPoint(int row, float distance, float depth) =>
            line[row] + inward[row] * (depth * ReturnBlend(distance));

        bool ReturnClear(int begin, int count, float step, float depth)
        {
            for (int offset = 0; offset < count && !open[begin + offset]; offset++)
                if (!RoadsClear(ReturnPoint(begin + offset, offset * step, depth)))
                    return false;
            return true;
        }

        float GroundAt(Vector3 point)
        {
            Vector3 source = customLayout.ToSourceSpace(point);
            return terrainHeight(source.x, source.z);
        }
    }

    private void AddIndianapolisInfieldCatchFence(int section, Material steel, Vector3[] edge, Vector3[] solid)
    {
        const float postHalfWidth = .035f;
        const float fenceTop = 3.17f;
        const float railWidth = .022f;
        float center = IndianapolisInfieldWallThickness * .5f;
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var rails = new Vector3[edge.Length];
        for (int i = 0; i < rails.Length; i++)
            rails[i] = edge[i] + solid[i] * (center - railWidth * .5f);
        float[] levels = { .98f, 1.32f, 1.83f, 2.36f, 2.90f, 3.15f };
        foreach (float height in levels)
            AppendIndianapolisSolidStrip(vertices, triangles, rails, solid, railWidth, height, height + railWidth, false);

        int posts = Mathf.Max(2, Mathf.CeilToInt((edge.Length - 1) * IndianapolisInfieldWallStep / 6.2f) + 1);
        var faces = new Vector3[2];
        var normals = new Vector3[2];
        for (int i = 0; i < posts; i++)
        {
            float row = Mathf.Lerp(.35f, edge.Length - 1.35f, i / (float)(posts - 1));
            int a = Mathf.FloorToInt(row);
            Vector3 normal = Vector3.Lerp(solid[a], solid[a + 1], row - a).normalized;
            Vector3 along = Vector3.Cross(normal, Vector3.up);
            Vector3 face = Vector3.Lerp(edge[a], edge[a + 1], row - a) + normal * (center - postHalfWidth);
            faces[0] = face - along * postHalfWidth;
            faces[1] = face + along * postHalfWidth;
            normals[0] = normals[1] = normal;
            AppendIndianapolisSolidStrip(vertices, triangles, faces, normals, postHalfWidth * 2f,
                IndianapolisInfieldWallCap - .015f, fenceTop, false);
        }
        AddRoadMesh($"IRP infield catch fence {section}", steel, vertices.ToArray(), triangles.ToArray(),
            castShadows: false);
    }
}
