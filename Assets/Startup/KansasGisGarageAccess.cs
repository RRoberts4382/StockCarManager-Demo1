using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    // Masonry ends measured in the Kansas GIS v2 metric orthophoto chart.
    private static readonly (float Start, float End)[] KansasPitWallOpenings =
    {
        (-282f, -275f),
        (-183f, -174f),
        (-82f, -73f),
        (19f, 27f),
        (119f, 128f)
    };

    private void AddKansasGisGarageAccess(TrackPitSpline spline, float width, float roadStart, float roadEnd,
        Material pavement)
    {
        float sectionStart = .035f;
        foreach (var (start, end) in KansasPitWallOpenings)
        {
            DrawPitWall(spline, width, roadStart, roadEnd, sectionStart, PitFraction(start));
            sectionStart = PitFraction(end);
        }
        DrawPitWall(spline, width, roadStart, roadEnd, sectionStart, .965f);

        // The infield side of the openings leads to one surveyed frontage aisle.
        const float frontageStart = -298f;
        const float frontageEnd = 142f;
        const float frontageNear = -72f;
        const float frontageFar = -62f;
        const float pavingHeight = KansasGisGroundElevation + .02f;
        const int gradeRows = 6;
        const float apronFlare = 2f;

        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        prototypePitRibbons.TryGetValue(spline, out var ribbon);
        foreach (var (openingStart, openingEnd) in KansasPitWallOpenings)
        {
            float from = PitFraction(openingStart);
            float to = PitFraction(openingEnd);
            var stations = new List<float> { from };
            for (int row = Mathf.FloorToInt(from * PitRibbonSegments) + 1; row < to * PitRibbonSegments; row++)
                stations.Add(row / (float)PitRibbonSegments);
            stations.Add(to);

            int first = vertices.Count;
            foreach (float fraction in stations)
            {
                float acrossOpening = Mathf.InverseLerp(from, to, fraction);
                float shoulderU = Mathf.Lerp(openingStart - apronFlare, openingEnd + apronFlare, acrossOpening);
                Vector3 edge = PitEdge(fraction);
                Vector3 shoulder = PavingPoint(shoulderU, frontageNear);
                for (int row = 0; row <= gradeRows; row++)
                {
                    float t = row / (float)gradeRows;
                    // Keep the flare clear of the wall caps and make the grade flush at both ends.
                    var point = Vector3.Lerp(edge, shoulder, t);
                    point.x = Mathf.Lerp(edge.x, shoulder.x, t * t);
                    point.y = Mathf.SmoothStep(edge.y, pavingHeight, t);
                    vertices.Add(point);
                }
            }

            int stride = gradeRows + 1;
            for (int column = 0; column < stations.Count - 1; column++)
            {
                for (int row = 0; row < gradeRows; row++)
                {
                    int a = first + column * stride + row;
                    AddQuad(a, a + stride, a + stride + 1, a + 1);
                }
            }
        }

        int frontage = vertices.Count;
        vertices.Add(PavingPoint(frontageStart, frontageNear));
        vertices.Add(PavingPoint(frontageEnd, frontageNear));
        vertices.Add(PavingPoint(frontageEnd, frontageFar));
        vertices.Add(PavingPoint(frontageStart, frontageFar));
        AddQuad(frontage, frontage + 1, frontage + 2, frontage + 3);
        AddRoadMesh("Kansas pit garage access road", pavement, vertices.ToArray(), triangles.ToArray());

        float PitFraction(float station) => spline.ClosestFraction(new Vector3(station, 0f, -92f));

        Vector3 PavingPoint(float u, float v) => customLayout.ToTrackSpace(new Vector3(u, pavingHeight, v));

        Vector3 PitEdge(float fraction)
        {
            float lane = pitWallSide * width * .5f;
            if (ribbon != null)
                return SamplePitRibbon(ribbon, fraction, lane);

            Vector3 across = Vector3.Cross(Vector3.up, PitTangent(spline, fraction, roadStart, roadEnd)).normalized;
            return PitPosition(spline, fraction, roadStart, roadEnd) + across * lane;
        }

        void AddQuad(int a, int b, int c, int d)
        {
            AddIndianapolisPavingFace(vertices, triangles, a, b, c);
            AddIndianapolisPavingFace(vertices, triangles, a, c, d);
        }
    }
}
