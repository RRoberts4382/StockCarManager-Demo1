using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float MichiganFirstWallStation = .035f;
    private const float MichiganLastWallStation = .965f;
    private const float MichiganGarageOpeningHalfWidth = 8f;

    private void AddMichiganPitApronRunout(string name, Material pavement, Vector3[] ribbon,
        float[] clearance, int strips, bool entry)
    {
        const float reach = 38f;
        const int rows = 77;
        int stride = strips + 1;
        int terminal = entry ? 0 : ribbon.Length - stride;
        int adjacent = terminal + (entry ? stride : -stride);
        float direction = entry ? -1f : 1f;
        var vertices = new Vector3[rows * stride];
        var distances = new float[vertices.Length];
        var triangles = new List<int>((rows - 1) * strips * 6);

        for (int column = 0; column <= strips; column++)
        {
            int index = terminal + column;
            Vector3 end = ribbon[index];
            float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, end);
            Vector3 startEdge = MichiganApronEdge(station, out var startInward);
            Vector3 correction = Vector3.ProjectOnPlane(end - startEdge, Vector3.up) - startInward * clearance[index];
            float segmentLength = Vector3.ProjectOnPlane(end - ribbon[adjacent + column], Vector3.up).magnitude;
            float slope = (clearance[index] - clearance[adjacent + column]) / Mathf.Max(.01f, segmentLength);
            for (int row = 0; row < rows; row++)
            {
                int vertex = row * stride + column;
                float t = row / (float)(rows - 1);
                float u = 1f - t;
                Vector3 edge = MichiganApronEdge(station + direction * reach * t, out var inward);
                // Continue the exposed shoulder with its current heading and
                // finish against the apron edge with zero lateral slope.
                float inset = clearance[index] * u * u * (1f + 2f * t)
                    + slope * reach * t * u * u;
                vertices[vertex] = row == 0 ? end : edge + inward * inset + correction * (u * u * (1f + 2f * t));
                distances[vertex] = inset;
            }
        }

        for (int row = 0; row < rows - 1; row++)
            for (int column = 0; column < strips; column++)
            {
                int a = row * stride + column;
                int b = a + stride;
                AddIndianapolisPavingFace(vertices, triangles, a, b, a + 1);
                AddIndianapolisPavingFace(vertices, triangles, a + 1, b, b + 1);
            }

        var (pavedVertices, pavedTriangles) = ClipPitRibbonToInfield(vertices, triangles, distances, LevelOvalGroundElevation);
        if (pavedTriangles.Length > 0)
        {
            AddRoadMesh(name + " apron runout", pavement, pavedVertices, pavedTriangles);
            RecordPitRibbonMap(vertices, strips, null, null);
        }
    }

    private Vector3 MichiganApronEdge(float station, out Vector3 inward)
    {
        Vector2 widths = RoadWidths(station);
        float inside = customLayout.InsideSign;
        Vector3 edge = TrackPoint(station, inside * (widths.x * .5f + widths.y), out var forward, out _);
        inward = Vector3.Cross(Vector3.up, forward).normalized * inside;
        return edge;
    }

    [Serializable]
    private sealed class MichiganFootprints
    {
        public MichiganPavement[] pavements;
        public TrackPitPoint[] wall;
        public float[] garageOpenings;
    }

    [Serializable]
    private sealed class MichiganPavement
    {
        public string name;
        public bool building;
        public bool concrete;
        public TrackPitPoint[] points;
        public int[] triangles;
    }

    private void AddMichiganInfield(TrackPitSpline spline, TrackPitRoad pit, Material pavement,
        float roadStart, float roadEnd)
    {
        var resource = Resources.Load<TextAsset>("Startup/MichiganGisInfield");
        var layout = resource == null ? null : JsonUtility.FromJson<MichiganFootprints>(resource.text);
        if (layout == null)
        {
            DrawPitWall(spline, pit.widthMeters, roadStart, roadEnd);
            return;
        }

        float halfOpening = MichiganGarageOpeningHalfWidth / pitLengths[1];
        float start = MichiganFirstWallStation;
        foreach (float opening in layout.garageOpenings)
        {
            DrawPitWall(spline, pit.widthMeters, roadStart, roadEnd, start, opening - halfOpening);
            start = opening + halfOpening;
        }
        DrawPitWall(spline, pit.widthMeters, roadStart, roadEnd, start, MichiganLastWallStation);

        Material concrete = MakeMaterial(new Color32(177, 173, 163, 255));
        Material padConcrete = MakeMaterial(new Color32(195, 191, 181, 255));
        Material foundations = MakeMaterial(new Color32(132, 137, 139, 255));
        foreach (var feature in layout.pavements)
        {
            // The concrete underlaps the apron slightly to close its seam.
            float lift = feature.building ? .01f : feature.concrete ? -.002f : 0f;
            var vertices = Array.ConvertAll(feature.points, point => customLayout.ToTrackSpace(
                new Vector3(point.x, LevelOvalGroundElevation + lift, point.z)));
            Material surface = feature.building ? foundations : feature.concrete ? padConcrete : pavement;
            AddRoadMesh(feature.name, surface, vertices, feature.triangles);
        }

        var edge = new Vector3[layout.wall.Length + 2];
        var solid = new Vector3[edge.Length];
        (edge[0], solid[0]) = WallEnd(MichiganLastWallStation);
        (edge[edge.Length - 1], solid[edge.Length - 1]) = WallEnd(MichiganFirstWallStation);
        for (int i = 0; i < layout.wall.Length; i++)
        {
            var point = layout.wall[i];
            edge[i + 1] = customLayout.ToTrackSpace(new Vector3(point.x, LevelOvalGroundElevation, point.z));
        }
        for (int i = 1; i < edge.Length - 1; i++)
            solid[i] = -Vector3.Cross(Vector3.up, edge[i + 1] - edge[i - 1]).normalized;
        const float wallHeight = .95f;
        AddIndianapolisWall("Infield perimeter wall Michigan", concrete, edge, solid, PitWallThickness,
            -.06f, wallHeight, loop: false);

        var fence = new (Vector3 Edge, Vector3 Outside, Vector3 Up)[edge.Length];
        for (int i = 0; i < fence.Length; i++)
            fence[i] = (edge[i], solid[i], Vector3.up);
        Material steel = MakeMaterial(new Color32(95, 104, 111, 255));
        AddDaytonaCatchFence(fence, wallHeight, customLayout.InsideSign, steel, loop: false,
            capOffset: PitWallThickness * .5f, meshName: "Michigan infield catch fence");

        (Vector3 Edge, Vector3 Solid) WallEnd(float fraction)
        {
            Vector3 across = Vector3.Cross(Vector3.up, PitTangent(spline, fraction, roadStart, roadEnd)).normalized;
            Vector3 point = SamplePitRibbon(prototypePitRibbons[spline], fraction, pitWallSide * pit.widthMeters * .5f);
            return (point, across * pitWallSide);
        }
    }
}
