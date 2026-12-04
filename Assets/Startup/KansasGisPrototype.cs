using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const int KansasGisPrototypeTrackId = 47;
    internal const int MichiganGisPrototypeTrackId = 50;
    private const float LevelOvalGroundElevation = 0f;
    private const float KansasGisGroundElevation = LevelOvalGroundElevation;

    private bool UsesKansasGisPrototype => definition?.id == KansasGisPrototypeTrackId;
    private bool UsesMichiganGisPrototype => definition?.id == MichiganGisPrototypeTrackId;
    private bool UsesLevelApronOval => UsesKansasGisPrototype || UsesRichmondGisPrototype || UsesMichiganGisPrototype;

    private static float LevelOvalApronHeight(float raceEdgeHeight, float inwardOffset, float apronWidth) =>
        Mathf.Lerp(raceEdgeHeight, LevelOvalGroundElevation, inwardOffset / apronWidth);

    private static Vector3 LevelOvalApronPoint(Vector3 raceEdge, Vector3 forward, float laneOffset,
        float inside, float apronWidth, out Vector3 up)
    {
        Vector3 across = Vector3.Cross(Vector3.up, forward).normalized;
        float inwardOffset = laneOffset * inside;
        Vector3 point = raceEdge + across * laneOffset;
        point.y = LevelOvalApronHeight(raceEdge.y, inwardOffset, apronWidth);
        float crossSlope = inwardOffset <= apronWidth
            ? (LevelOvalGroundElevation - raceEdge.y) / apronWidth * inside : 0f;
        up = Vector3.Cross(forward, across + Vector3.up * crossSlope).normalized;
        return point;
    }

    private Vector3 LevelOvalPitExitUp(float fraction, Vector3 position)
    {
        // The connector is already on the banked apron here. Settle on its
        // crossfall before the traffic state switches to the regular track pose.
        float blendStartMetres = UsesRichmondGisPrototype ? Mathf.Min(48f, pitLengths[2] * .8f) : 48f;
        float blendEndMetres = blendStartMetres / 3f;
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

    private void AddLevelOvalBankShoulder(Material grass, System.Func<float, float, float> adjustReach = null)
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
            float rise = Mathf.Abs(edge.y - LevelOvalGroundElevation);
            // Join the banked outside wall to the level exterior over a short local slope.
            float reach = Mathf.Max(2f, rise * 3f);
            if (adjustReach != null)
                reach = adjustReach(station, reach);
            for (int column = 0; column < columns; column++)
            {
                float t = column / (float)sections;
                Vector3 point = edge + outward * (reach * t);
                point.y = Mathf.SmoothStep(edge.y, LevelOvalGroundElevation, t);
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
        string name = UsesKansasGisPrototype ? "Kansas outside banking tie-in" : "Outside banking tie-in";
        AddRoadMesh(name, grass, vertices, triangles.ToArray());
    }
}
