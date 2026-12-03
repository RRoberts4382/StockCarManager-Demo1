using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const int KansasGisPrototypeTrackId = 47;
    private const float KansasGisGroundElevation = 0f;

    private bool UsesKansasGisPrototype => definition?.id == KansasGisPrototypeTrackId;

    private static float KansasGisApronHeight(float raceEdgeHeight, float inwardOffset, float apronWidth) =>
        Mathf.Lerp(raceEdgeHeight, KansasGisGroundElevation, inwardOffset / apronWidth);

    private static Vector3 KansasGisApronPoint(Vector3 raceEdge, Vector3 forward, float laneOffset,
        float inside, float apronWidth, out Vector3 up)
    {
        Vector3 across = Vector3.Cross(Vector3.up, forward).normalized;
        float inwardOffset = laneOffset * inside;
        Vector3 point = raceEdge + across * laneOffset;
        point.y = KansasGisApronHeight(raceEdge.y, inwardOffset, apronWidth);
        float crossSlope = inwardOffset <= apronWidth
            ? (KansasGisGroundElevation - raceEdge.y) / apronWidth * inside : 0f;
        up = Vector3.Cross(forward, across + Vector3.up * crossSlope).normalized;
        return point;
    }

    private Vector3 KansasPitExitUp(float fraction, Vector3 position)
    {
        // The connector is already on the banked apron here. Settle on its
        // crossfall before the traffic state switches to the regular track pose.
        const float blendStartMetres = 48f;
        const float blendEndMetres = 16f;
        float remaining = (1f - fraction) * pitLengths[2];
        if (remaining >= blendStartMetres)
            return Vector3.up;

        float station = pitTraffic.ExitDistance - remaining;
        Vector3 center = customLayout.Sample(Mathf.Repeat(station, lapLength), out var tangent, out _);
        tangent.y = 0f;
        station += Vector3.Dot(position - center, tangent.normalized);
        SampleTrackCarPose(station, pitExitTrackLane, out _, out var apronUp);
        float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(blendStartMetres, blendEndMetres, remaining));
        return Vector3.Slerp(Vector3.up, apronUp, weight);
    }

    private void AddKansasGisBankShoulder(Material grass)
    {
        const int sections = 6;
        const int columns = sections + 1;
        int samples = customLayout.Samples;
        var vertices = new Vector3[samples * columns];
        var triangles = new List<int>(samples * sections * 6);
        for (int row = 0; row < samples; row++)
        {
            float station = customLayout.SampleDistance(row);
            Vector3 edge = IndianapolisOuterEdge(station, out var outward);
            float rise = Mathf.Abs(edge.y - KansasGisGroundElevation);
            // Join the banked outside wall to the level exterior over a short local slope.
            float reach = Mathf.Max(2f, rise * 3f);
            for (int column = 0; column < columns; column++)
            {
                float t = column / (float)sections;
                Vector3 point = edge + outward * (reach * t);
                point.y = Mathf.SmoothStep(edge.y, KansasGisGroundElevation, t);
                vertices[row * columns + column] = point;
            }
        }

        for (int row = 0; row < samples; row++)
        {
            int first = row * columns;
            int next = (row + 1) % samples * columns;
            for (int column = 0; column < sections; column++)
            {
                int a = first + column;
                int b = next + column;
                AddIndianapolisPavingFace(vertices, triangles, a, b, a + 1);
                AddIndianapolisPavingFace(vertices, triangles, a + 1, b, b + 1);
            }
        }
        AddRoadMesh("Kansas outside banking tie-in", grass, vertices, triangles.ToArray());
    }
}
